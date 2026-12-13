using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kasane.Export.DvorakJ;
using Kasane.Export.Kanata;
using Kasane.Export.Karabiner;
using Kasane.Export.Nodoka;
using Kasane.Import;
using Kasane.Import.Karabiner;
using Kasane.Model;
using Kasane.Model.Portable;
using Microsoft.Win32;

namespace Kasane.Views;

/// <summary>
/// このキーボードの設定を、Kanata（.kbd）・Karabiner-Elements（complex_modifications のルールファイル）・のどか（.nodoka）・DvorakJ（配列ファイル一式）に書き出す。
/// 開くとすぐに変換して、書き出せないもの・近似したものの報告と、書き出す内容を見せる。「保存...」で、ファイルに書く。
/// </summary>
public sealed class ExternalExportWindow : Window
{
    private readonly ExternalFormat _format;
    private readonly PortableKeyboard _kb;
    private readonly string? _label;
    private readonly string _defaultFileName;
    private readonly RadioButton _cmdWin = new() { Name = "KarabinerExportCommandToWin", GroupName = "MacModsEx", IsChecked = true, Margin = new Thickness(0, 2, 0, 2),
        Content = Loc.T("Win → command、Ctrl → control(キーの名前のとおり)", "Win → command, Ctrl → control (as the keys are named)") };
    private readonly RadioButton _cmdCtrl = new() { Name = "KarabinerExportCommandToCtrl", GroupName = "MacModsEx", Margin = new Thickness(0, 2, 0, 2),
        Content = Loc.T("Ctrl → command、Win → control(入れ替え。Ctrl+C を Cmd+C にする)", "Ctrl → command, Win → control (swapped; Ctrl+C becomes Cmd+C)") };
    private readonly TextBlock _summary = new() { Name = "ExternalExportSummary", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
    private readonly ConversionReportView _report = new("ExternalExport");
    private readonly TextBox _text = new()
    {
        Name = "ExternalExportText", IsReadOnly = true, FontFamily = new FontFamily("Consolas"), AcceptsReturn = true,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };
    private readonly Button _save = new() { Name = "ExternalExportSaveButton", Content = Loc.T("保存...", "Save..."), MinWidth = 110, Padding = new Thickness(8, 2, 8, 2), IsDefault = true, Margin = new Thickness(0, 8, 8, 0) };
    private readonly CheckBox _dvjUs = new() { Name = "DvorakJExportUsCheck", Margin = new Thickness(0, 8, 0, 0),
        Content = Loc.T("英語配列(US)のキーボードとして書く", "Write for a US (English) keyboard") };
    private ExportConversion? _conversion;
    private DvorakJExport? _dvorakj;

    /// <summary>保存したファイル（保存しなかったら null）。</summary>
    public string? SavedPath { get; private set; }

    /// <summary>最後に変換した結果（保存したときの報告に使う）。</summary>
    public ExportConversion? Conversion => _conversion;

    public ExternalExportWindow(ExternalFormat format, PortableKeyboard kb, string? keyboardLabel, string defaultFileName)
    {
        _format = format;
        _kb = kb;
        _label = keyboardLabel;
        _defaultFileName = defaultFileName;
        string name = ExternalImportWindow.FormatName(format);
        Title = Loc.T($"{name} の形式で書き出す", $"Export in {name} format");
        Width = 760;
        Height = 700;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var root = new DockPanel { Margin = new Thickness(10) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = format == ExternalFormat.Kanata
                ? Loc.T("Kanata の設定ファイル(.kbd)を作ります。どこかのレイヤーで割り当てのあるキーだけを defsrc に並べます。",
                        "Creates a Kanata settings file (.kbd). Only keys assigned on some layer are listed in defsrc.")
                : format == ExternalFormat.DvorakJ
                ? Loc.T("DvorakJ の配列ファイル一式を作ります。保存先に DvorakJ のフォルダを選ぶと、配列ファイルを data の下に置き、user\\setting.ini のうち関係する値だけを書き換えます(書き換える前に控えを作ります)。ほかのフォルダを選ぶと、配列ファイルと、setting.ini に書く値の一覧(kasane-setting.ini)を置きます。",
                        "Creates a set of DvorakJ layout files. If you save to the DvorakJ folder, the layout files go under data and only the related values in user\\setting.ini are changed (a backup is made first). If you choose another folder, the layout files and a list of values for setting.ini (kasane-setting.ini) are saved there.")
                : format == ExternalFormat.Nodoka
                ? Loc.T("のどか(nodoka4)の設定ファイル(.nodoka)を作ります。使うキーの定義も一緒に書くので、このファイルだけで読めます。レイヤーは、呼び方に合わせて M0〜M9・L0〜LF・keymap・window に書き分けます。",
                        "Creates a Nodoka (nodoka4) settings file (.nodoka). The definitions of the keys it uses are included, so the file can be read on its own. Layers are written as M0 to M9, L0 to LF, keymap or window, depending on how they are called.")
                : Loc.T("Karabiner-Elements の complex_modifications のルールファイルを作ります。Mac の ~/.config/karabiner/assets/complex_modifications/ に置き、Karabiner-Elements の「Complex Modifications」→「Add predefined rule」から有効にしてください。",
                        "Creates a Karabiner-Elements complex_modifications rule file. Put it in ~/.config/karabiner/assets/complex_modifications/ on the Mac, and enable it from \"Complex Modifications\" → \"Add predefined rule\" in Karabiner-Elements."),
        });
        if (format == ExternalFormat.Karabiner)
        {
            top.Children.Add(new TextBlock { Text = Loc.T("修飾キーの読み替え", "How to map the modifier keys"), Margin = new Thickness(0, 8, 0, 0) });
            top.Children.Add(_cmdWin);
            top.Children.Add(_cmdCtrl);
            _cmdWin.Checked += (_, _) => Run();
            _cmdCtrl.Checked += (_, _) => Run();
        }

        if (format == ExternalFormat.DvorakJ)
        {
            _dvjUs.IsChecked = kb.LayoutName?.StartsWith("us", StringComparison.OrdinalIgnoreCase) == true;
            _dvjUs.Checked += (_, _) => Run();
            _dvjUs.Unchecked += (_, _) => Run();
            top.Children.Add(_dvjUs);
            _save.Content = Loc.T("フォルダに保存...", "Save to folder...");
        }

        var buttons = new WrapPanel();
        _save.Click += (_, _) => Save();
        buttons.Children.Add(_save);
        var close = new Button { Name = "ExternalExportCloseButton", Content = Loc.T("閉じる", "Close"), IsCancel = true, MinWidth = 90, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(close);
        var help = HelpButton.Create(HelpTopics.Export);
        help.Margin = new Thickness(12, 8, 0, 0);
        buttons.Children.Add(help);
        HelpButton.AttachF1(this, () => HelpTopics.Export);
        top.Children.Add(buttons);
        top.Children.Add(_summary);
        A11y.SetLive(_summary);

        var tabs = new TabControl { Name = "ExternalExportTabs" };
        tabs.Items.Add(new TabItem { Name = "ExternalExportReportTab", Header = Loc.T("報告", "Report"), Content = _report });
        tabs.Items.Add(new TabItem { Name = "ExternalExportContentTab", Header = Loc.T("書き出す内容", "Content"), Content = _text });
        System.Windows.Automation.AutomationProperties.SetName(_text, Loc.T("書き出す内容", "Content"));

        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(tabs);
        Content = root;
        Loaded += (_, _) => Run();
    }

    private MacModifierMap Map => _cmdCtrl.IsChecked == true ? MacModifierMap.CommandToCtrl : MacModifierMap.CommandToWin;

    private void Run()
    {
        if (_format == ExternalFormat.DvorakJ)
        {
            _dvorakj = DvorakJExporter.Export(_kb, new DvorakJExportOptions { Us = _dvjUs.IsChecked == true, Name = DvorakJExporter.SafeName(_label) });
            _conversion = _dvorakj.Conversion;
        }
        else _conversion = _format switch
        {
            ExternalFormat.Kanata => KanataExporter.Export(_kb, _label),
            ExternalFormat.Nodoka => NodokaExporter.Export(_kb, _label),
            _ => KarabinerExporter.Export(_kb, Map, _label),
        };
        _text.Text = _conversion.Text.Replace("\n", "\r\n");
        _summary.Text = ConversionReportView.Counts(_conversion);
        _save.IsEnabled = !_conversion.HasError && _conversion.Text.Length > 0;
        _report.Show(_conversion);
        A11y.Announce(_summary, _summary.Text);
    }

    private void Save()
    {
        if (_conversion == null) return;
        if (_format == ExternalFormat.DvorakJ) { SaveDvorakJ(); return; }
        var dlg = new SaveFileDialog
        {
            Title = Loc.T("書き出し先", "Export To"),
            InitialDirectory = DialogDefaults.DataFolder,
            ClientGuid = _format == ExternalFormat.Nodoka ? DialogDefaults.NodokaExport : DialogDefaults.ExternalExport,
            Filter = _format switch
            {
                ExternalFormat.Kanata => Loc.T("Kanata の設定 (*.kbd)|*.kbd|すべてのファイル|*.*", "Kanata settings (*.kbd)|*.kbd|All files|*.*"),
                ExternalFormat.Nodoka => Loc.T("のどかの設定 (*.nodoka)|*.nodoka|すべてのファイル|*.*", "Nodoka settings (*.nodoka)|*.nodoka|All files|*.*"),
                _ => Loc.T("Karabiner のルール (*.json)|*.json|すべてのファイル|*.*", "Karabiner rules (*.json)|*.json|All files|*.*"),
            },
            FileName = _defaultFileName,
            OverwritePrompt = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            // Kanata・Karabiner-Elements は UTF-8 で読む。BOM は付けず、改行は LF にする（どちらのソフトの設定例もこの形）。
            // のどかは、BOM つき UTF-8 で書くと文字コードを間違えない。改行は、Windows のソフトなので CRLF にする。
            if (_format == ExternalFormat.Nodoka)
                File.WriteAllText(dlg.FileName, _conversion.Text.Replace("\n", "\r\n"), new UTF8Encoding(true));
            else
                File.WriteAllText(dlg.FileName, _conversion.Text, new UTF8Encoding(false));
            SavedPath = dlg.FileName;
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _summary.Text = Loc.T($"保存できませんでした: {ex.Message}", $"Could not save: {ex.Message}");
            A11y.Announce(_summary, _summary.Text);
        }
    }

    private void SaveDvorakJ()
    {
        if (_dvorakj == null) return;
        var dlg = new OpenFolderDialog
        {
            Title = Loc.T("保存先のフォルダ(DvorakJ のフォルダか、ほかのフォルダ)", "Folder to save to (the DvorakJ folder or another folder)"),
            InitialDirectory = DialogDefaults.DataFolder,
            ClientGuid = DialogDefaults.DvorakJExport,
        };
        if (dlg.ShowDialog(this) != true) return;
        string root = dlg.FolderName;
        bool dvorakj = DvorakJFolder.IsDvorakJFolder(root);
        var files = _dvorakj.Files.Select(f => "  " + f.RelativePath).ToList();
        string message = dvorakj
            ? Loc.T($"DvorakJ のフォルダに保存します。DvorakJ を終了してから続けてください(動いていると、終わるときに setting.ini を書き戻します)。\n\n置くファイル:\n{string.Join("\n", files)}\n\nuser\\setting.ini の {_dvorakj.Ini.Count} 個の値を書き換えます(先に控えを作ります):\n{IniList()}",
                    $"Saving to the DvorakJ folder. Quit DvorakJ before continuing (if it is running, it writes setting.ini back when it exits).\n\nFiles:\n{string.Join("\n", files)}\n\n{_dvorakj.Ini.Count} values in user\\setting.ini will be changed (a backup is made first):\n{IniList()}")
            : Loc.T($"DvorakJ のフォルダではないため、ファイルを置くだけにします。setting.ini に書く値は {DvorakJFolder.ValuesFileName} に書きます。\n\n置くファイル:\n{string.Join("\n", files)}",
                    $"This is not a DvorakJ folder, so the files are only saved. The values for setting.ini go to {DvorakJFolder.ValuesFileName}.\n\nFiles:\n{string.Join("\n", files)}");
        // Enter と Esc は「戻る」（setting.ini を書き換えるので、Enter だけで保存しない。2026-12-13 の試験結果から）。
        if (!ChoiceBox.Confirm(this, message, Title, dvorakj ? StatusKind.Warn : StatusKind.Info, Loc.T("保存する", "Save"))) return;
        try
        {
            DvorakJFolder.Save(_dvorakj, root, out string? backup);
            if (backup != null) _conversion?.Lines.Add(new ConvLine(ConvLevel.Info, null, Loc.T($"setting.ini の控え: {backup}", $"Backup of setting.ini: {backup}")));
            SavedPath = root;
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _summary.Text = Loc.T($"保存できませんでした: {ex.Message}", $"Could not save: {ex.Message}");
            A11y.Announce(_summary, _summary.Text);
        }
    }

    // 書き換える値の一覧（キーの置き換えは数が多いので、そのまま（1）でないものだけを出す）。
    private string IniList()
    {
        var shown = _dvorakj!.Ini.Where(v => !(v.Key.StartsWith("key_", StringComparison.Ordinal) && v.Value == "1")).Select(v => $"  [{v.Section}] {v.Key}={v.Value}").ToList();
        int hidden = _dvorakj.Ini.Count - shown.Count;
        if (hidden > 0) shown.Add(Loc.T($"  ほかに、キーの置き換え {hidden} 個を「そのまま」にします", $"  Also sets {hidden} key replacements to \"as is\""));
        return string.Join("\n", shown);
    }
}
