using System.IO;
using System.Windows;
using System.Windows.Controls;
using Kasane.Import;
using Kasane.Import.DvorakJ;
using Kasane.Import.Kanata;
using Kasane.Import.Karabiner;
using Kasane.Import.Qmk;
using Kasane.Model;
using Kasane.Model.Portable;
using Microsoft.Win32;

namespace Kasane.Views;

/// <summary>ほかのキーリマップソフトの設定ファイルの形式。</summary>
public enum ExternalFormat { Kanata, Karabiner, Nodoka, DvorakJ, QmkJson, QmkC }

/// <summary>
/// Kanata（.kbd）・Karabiner-Elements（karabiner.json、complex_modifications のルールファイル）・DvorakJ（フォルダ一式か配列ファイル）の設定を読み込んで、kasane の設定に変換する。
/// のどかの取り込み（<see cref="NodokaImportWindow"/>）と同じく、ここでは変換して結果を見せるだけで、何も書き換えない。
/// ファイルやフォルダを選ぶと、すぐに変換する（選択肢を変えたら、変換し直す）。
/// 「この内容で取り込む」を押すと、変換結果を交換ファイルの形（<see cref="Result"/>）で返し、インポートの画面が、項目や行き先を選んで取り込む。
/// DvorakJ の日本語入力用配列のファイル 1 つのときは「かな配列として取り込む」になり（<see cref="AsKanaLayout"/>）、
/// インポートの画面は、項目を選ばずに、かな配列と Shift のキー置換と IME 連動だけを取り込む（2026-12-16）。
/// </summary>
public sealed class ExternalImportWindow : Window
{
    private sealed record ProfileItem(string? Name, string Text)
    {
        public override string ToString() => Text;
    }

    private readonly ExternalFormat _format;
    private readonly TextBox _path = new() { Name = "ExternalPath", MinWidth = 460, Margin = new Thickness(0, 4, 0, 0) };
    private readonly ComboBox _profiles = new() { Name = "KarabinerProfileCombo", MinWidth = 300, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel _karabinerPanel = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly RadioButton _cmdWin = new() { Name = "KarabinerCommandToWin", GroupName = "MacMods", IsChecked = true, Margin = new Thickness(0, 2, 0, 2),
        Content = Loc.T("command → Win、control → Ctrl(キーの名前のとおり)", "command → Win, control → Ctrl (as the keys are named)") };
    private readonly RadioButton _cmdCtrl = new() { Name = "KarabinerCommandToCtrl", GroupName = "MacMods", Margin = new Thickness(0, 2, 0, 2),
        Content = Loc.T("command → Ctrl、control → Win(入れ替え。Cmd+C を Ctrl+C にする)", "command → Ctrl, control → Win (swapped; Cmd+C becomes Ctrl+C)") };
    private readonly CheckBox _dvjImeLink = new() { Name = "DvorakJImeLinkCheck", IsChecked = true, Margin = new Thickness(0, 8, 0, 2),
        Content = Loc.T("IME 連動にする(日本語入力のときだけ、日本語入力用配列を使う)", "Link to the IME (use the Japanese input layout only during Japanese input)") };
    private readonly ComboBox _dvjLayer = new() { Name = "DvorakJLayerCombo", Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _convert = new() { Name = "ExternalConvertButton", Content = Loc.T("変換する", "Convert"), MinWidth = 100, Padding = new Thickness(8, 2, 8, 2), IsDefault = true, Margin = new Thickness(0, 8, 8, 0) };
    private readonly Button _accept = new() { Name = "ExternalAcceptButton", Content = AcceptText(false), MinWidth = 150, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 8, 8, 0), IsEnabled = false };
    private readonly TextBlock _summary = new() { Name = "ExternalSummary", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
    private readonly ConversionReportView _report = new("External");
    private ImportConversion? _conversion;
    private readonly QmkBoardMapPanel? _qmk;

    /// <summary>変換結果（「この内容で取り込む」か「かな配列として取り込む」を押したときだけ）。</summary>
    public PortableFile? Result { get; private set; }

    /// <summary>「かな配列として取り込む」を押した（DvorakJ の日本語入力用配列のファイル 1 つ）。</summary>
    public bool AsKanaLayout { get; private set; }
    private bool _kanaFile;

    private static string AcceptText(bool kana) => kana ? Loc.T("かな配列として取り込む", "Import as kana layout") : Loc.T("この内容で取り込む", "Import this");

    /// <summary>何の設定を変換したか（インポート画面に出す名前）。</summary>
    public string SourceLabel { get; private set; } = "";

    public static string FormatName(ExternalFormat f) => f switch
    {
        ExternalFormat.Kanata => "Kanata",
        ExternalFormat.Nodoka => Loc.T("のどか", "Nodoka"),
        ExternalFormat.DvorakJ => "DvorakJ",
        ExternalFormat.QmkJson => "QMK keymap.json",
        ExternalFormat.QmkC => "QMK keymap.c",
        _ => "Karabiner-Elements",
    };

    public ExternalImportWindow(ExternalFormat format)
    {
        _format = format;
        Title = Loc.T($"{FormatName(format)} の設定を取り込む", $"Import {FormatName(format)} settings");
        Width = 760;
        Height = 700;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var root = new DockPanel { Margin = new Thickness(10) };
        var top = new StackPanel();

        var pathLabel = new TextBlock
        {
            Text = format == ExternalFormat.Kanata
                ? Loc.T("設定ファイル(.kbd)", "Settings file (.kbd)")
                : format == ExternalFormat.DvorakJ
                ? Loc.T("DvorakJ のフォルダ、または配列ファイル(.txt)", "DvorakJ folder, or a layout file (.txt)")
                : format == ExternalFormat.QmkJson
                ? Loc.T("QMK の keymap.json(QMK Configurator で書き出したもの)", "QMK keymap.json (exported from QMK Configurator)")
                : Loc.T("設定ファイル(karabiner.json、または complex_modifications のルールファイル)", "Settings file (karabiner.json, or a complex_modifications rule file)"),
        };
        A11y.BindLabel(pathLabel, _path);
        top.Children.Add(pathLabel);
        var pathRow = new WrapPanel();
        pathRow.Children.Add(_path);
        var pick = new Button { Name = "ExternalPickButton", Content = Loc.T("ファイルを選ぶ...", "Browse..."), MinWidth = 120, Margin = new Thickness(8, 4, 0, 0) };
        pick.Click += (_, _) => PickFile();
        pathRow.Children.Add(pick);
        if (format == ExternalFormat.DvorakJ)
        {
            pick.Content = Loc.T("ファイルを選ぶ...", "File...");
            var folder = new Button { Name = "DvorakJPickFolderButton", Content = Loc.T("フォルダを選ぶ...", "Folder..."), MinWidth = 120, Margin = new Thickness(8, 4, 0, 0) };
            folder.Click += (_, _) => PickFolder();
            pathRow.Children.Insert(1, folder);
        }
        top.Children.Add(pathRow);

        if (format == ExternalFormat.DvorakJ)
        {
            top.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
                Text = Loc.T("フォルダを選ぶと、user\\setting.ini で選んでいる配列・無変換と変換・ショートカットキーなどをまとめて読みます。",
                             "Choosing the folder reads the layouts, Muhenkan/Henkan, shortcut keys and other settings selected in user\\setting.ini together."),
            });
            top.Children.Add(_dvjImeLink);
            var layerRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            var layerLabel = new TextBlock { Text = Loc.T("日本語入力用配列を置くレイヤー", "Layer for the Japanese input layout"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            A11y.BindLabel(layerLabel, _dvjLayer);
            layerRow.Children.Add(layerLabel);
            layerRow.Children.Add(_dvjLayer);
            for (int i = 1; i < Kasane.Interop.KbdLayerClient.MaxLayers; i++) _dvjLayer.Items.Add(i);
            _dvjLayer.SelectedIndex = 0;
            top.Children.Add(layerRow);
            // Click ではなく Checked・Unchecked で受ける（UI Automation の Toggle でも変換し直すように）。
            _dvjImeLink.Checked += (_, _) => ConvertAgain();
            _dvjImeLink.Unchecked += (_, _) => ConvertAgain();
            _dvjLayer.SelectionChanged += (_, _) => ConvertAgain();
        }

        if (format == ExternalFormat.Karabiner)
        {
            var profileLabel = new TextBlock { Text = Loc.T("プロファイル(karabiner.json のとき)", "Profile (for karabiner.json)") };
            A11y.BindLabel(profileLabel, _profiles);
            _karabinerPanel.Children.Add(profileLabel);
            _karabinerPanel.Children.Add(_profiles);
            _karabinerPanel.Children.Add(new TextBlock { Text = Loc.T("Mac の修飾キーの読み替え", "How to map the Mac modifier keys"), Margin = new Thickness(0, 8, 0, 0) });
            _karabinerPanel.Children.Add(_cmdWin);
            _karabinerPanel.Children.Add(_cmdCtrl);
            top.Children.Add(_karabinerPanel);
            _profiles.IsEnabled = false;
            _profiles.Items.Add(new ProfileItem(null, Loc.T("(ファイルを選ぶと出ます)", "(Shown after choosing a file)")));
            _profiles.SelectedIndex = 0;
            _path.LostFocus += (_, _) => LoadProfiles();
            _profiles.SelectionChanged += (_, _) => ConvertAgain();
            _cmdWin.Checked += (_, _) => ConvertAgain();
            _cmdCtrl.Checked += (_, _) => ConvertAgain();
        }

        if (format == ExternalFormat.QmkJson)
        {
            _qmk = new QmkBoardMapPanel(allowSelf: true, showExportOptions: false, showSpdx: false);
            top.Children.Add(_qmk);
            // テンプレートを選んだ直後は、まだ変換していない(_conversion が null)ので、ConvertAgain ではなく、ファイルがあれば直接変換する。
            _qmk.Changed += () => { if (IsLoaded && !_converting && _path.Text.Trim().Length > 0) Convert(); };
        }

        var buttons = new WrapPanel();
        _convert.Click += (_, _) => Convert();
        // パスを手で入れたときは、Enter で変換する（「ファイルを選ぶ...」「フォルダを選ぶ...」のあとは、すぐ変換する）。
        _path.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            if (_format == ExternalFormat.Karabiner) LoadProfiles();
            Convert();
        };
        _accept.Click += (_, _) => Accept();
        buttons.Children.Add(_convert);
        buttons.Children.Add(_accept);
        var cancel = new Button { Name = "ExternalCancelButton", Content = Loc.T("キャンセル", "Cancel"), IsCancel = true, MinWidth = 90, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(cancel);
        var help = HelpButton.Create(HelpTopics.Import);
        help.Margin = new Thickness(12, 8, 0, 0);
        buttons.Children.Add(help);
        HelpButton.AttachF1(this, () => HelpTopics.Import);
        top.Children.Add(buttons);
        top.Children.Add(_summary);
        A11y.SetLive(_summary);

        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(_report);
        Content = root;
    }

    private void PickFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc.T($"{FormatName(_format)} の設定ファイル", $"{FormatName(_format)} settings file"),
            InitialDirectory = DialogDefaults.ImportFolder(ExternalExportWindow.ExportFolderName(_format)),
            ClientGuid = _format switch { ExternalFormat.Kanata => DialogDefaults.Kanata, ExternalFormat.DvorakJ => DialogDefaults.DvorakJ, ExternalFormat.QmkJson => DialogDefaults.QmkImport, _ => DialogDefaults.Karabiner },
            Filter = _format == ExternalFormat.Kanata
                ? Loc.T("Kanata の設定 (*.kbd)|*.kbd|すべてのファイル|*.*", "Kanata settings (*.kbd)|*.kbd|All files|*.*")
                : _format == ExternalFormat.DvorakJ
                ? Loc.T("DvorakJ の配列ファイル・設定 (*.txt;*.ini)|*.txt;*.ini|すべてのファイル|*.*", "DvorakJ layout or settings files (*.txt;*.ini)|*.txt;*.ini|All files|*.*")
                : _format == ExternalFormat.QmkJson
                ? Loc.T("QMK の keymap.json (*.json)|*.json|すべてのファイル|*.*", "QMK keymap.json (*.json)|*.json|All files|*.*")
                : Loc.T("Karabiner の設定 (*.json)|*.json|すべてのファイル|*.*", "Karabiner settings (*.json)|*.json|All files|*.*"),
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        _path.Text = dlg.FileName;
        if (_format == ExternalFormat.Karabiner) LoadProfiles();
        Convert();
    }

    private void PickFolder()
    {
        var dlg = new OpenFolderDialog
        {
            Title = Loc.T("DvorakJ のフォルダ(DvorakJ.ahk のあるフォルダ)", "DvorakJ folder (the one with DvorakJ.ahk)"),
            InitialDirectory = DialogDefaults.ImportFolder("dvorakj"),
            ClientGuid = DialogDefaults.DvorakJ,
        };
        if (dlg.ShowDialog(this) != true) return;
        _path.Text = dlg.FolderName;
        Convert();
    }

    /// <summary>選択肢を変えたとき、一度変換していれば、変換し直す。</summary>
    private void ConvertAgain()
    {
        if (_conversion != null && IsLoaded && !_converting) Convert();
    }

    private bool _converting;

    private string? _profilesFor;

    private void LoadProfiles()
    {
        string path = _path.Text.Trim();
        if (path == _profilesFor) return;
        _profilesFor = path;
        _profiles.Items.Clear();
        List<KarabinerProfile> list = new();
        try { if (File.Exists(path)) list = KarabinerImporter.ListProfiles(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (list.Count == 0)
        {
            _profiles.Items.Add(new ProfileItem(null, Loc.T("(プロファイルはありません。ルールファイルとして読みます)", "(No profiles. Read as a rule file.)")));
            _profiles.SelectedIndex = 0;
            _profiles.IsEnabled = false;
            return;
        }
        foreach (var p in list) _profiles.Items.Add(new ProfileItem(p.Name, (p.Selected ? Loc.T("(使用中) ", "(selected) ") : "") + p.Name));
        int sel = list.FindIndex(p => p.Selected);
        _profiles.SelectedIndex = sel >= 0 ? sel : 0;
        _profiles.IsEnabled = true;
    }

    private void Convert()
    {
        _converting = true;
        try { ConvertCore(); }
        finally { _converting = false; }
    }

    private void ConvertCore()
    {
        string path = _path.Text.Trim();
        if (path.Length == 0)
        {
            _summary.Text = _format == ExternalFormat.DvorakJ
                ? Loc.T("フォルダか配列ファイルを選んでください。", "Choose a folder or a layout file.")
                : Loc.T("設定ファイルを選んでください。", "Choose a settings file.");
            return;
        }
        try
        {
            if (_format == ExternalFormat.Kanata)
            {
                _conversion = KanataImporter.ImportFile(path);
            }
            else if (_format == ExternalFormat.QmkJson)
            {
                if (_qmk!.TemplateMissing)
                {
                    _conversion = null;
                    _summary.Text = Loc.T("テンプレートの keymap.json を選んでください(または「このファイルのレイヤー 0」を選びます)。", "Choose the template keymap.json (or pick \"layer 0 of this file\").");
                    _accept.IsEnabled = false;
                    _report.Show(null);
                    return;
                }
                _conversion = QmkImporter.ImportFile(path, _qmk.UseSelf ? null : _qmk.Map);
            }
            else if (_format == ExternalFormat.DvorakJ)
            {
                var options = new DvorakJImportOptions { ImeLink = _dvjImeLink.IsChecked == true, JapaneseLayer = _dvjLayer.SelectedItem is int n ? n : 1 };
                _conversion = Directory.Exists(path)
                    ? DvorakJImporter.ImportFolder(path, options, new DvorakJDiskFiles())
                    : DvorakJImporter.ImportFile(path, options, new DvorakJDiskFiles());
            }
            else
            {
                LoadProfiles();
                _conversion = KarabinerImporter.ImportFile(path, new KarabinerImportOptions
                {
                    ModifierMap = _cmdCtrl.IsChecked == true ? MacModifierMap.CommandToCtrl : MacModifierMap.CommandToWin,
                    Profile = (_profiles.SelectedItem as ProfileItem)?.Name,
                });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _conversion = null;
            _summary.Text = Loc.T($"変換できませんでした: {ex.Message}", $"Could not convert: {ex.Message}");
            _accept.IsEnabled = false;
            _kanaFile = false;
            _accept.Content = AcceptText(false);
            _report.Show(null);
            return;
        }
        SourceLabel = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        var kb = _conversion.File.Keyboards;
        _summary.Text = ConversionReportView.Counts(_conversion) + (kb.Count > 0 ? Loc.T("", " ") + ConversionReportView.Contents(kb[0]) : "");
        _accept.IsEnabled = !_conversion.HasError && kb.Count > 0;
        // DvorakJ の日本語入力用配列のファイル 1 つ（フォルダではない）: かな配列として、そのまま取り込める。
        _kanaFile = _format == ExternalFormat.DvorakJ && !Directory.Exists(path) && kb.Count == 1 && (kb[0].Nicola != null || kb[0].KanaLayout != null);
        _accept.Content = AcceptText(_kanaFile);
        _report.Show(_conversion);
        A11y.Announce(_summary, _summary.Text);
    }

    private void Accept()
    {
        if (_conversion == null) return;
        Result = _conversion.File;
        AsKanaLayout = _kanaFile;
        DialogResult = true;
    }
}
