using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kasane.Import;
using Kasane.Import.Nodoka;
using Kasane.Model;
using Kasane.Model.Portable;
using Microsoft.Win32;

namespace Kasane.Views;

/// <summary>
/// のどか（nodoka4）の設定ファイルを読み込んで、kasane の設定に変換する（2026-10-09、P6）。ここでは変換して結果を見せるだけで、
/// 何も書き換えない。「この内容で取り込む」を押すと、変換結果を交換ファイルの形（<see cref="Result"/>）で返し、
/// インポートの画面が、項目や行き先を選んで取り込む（ほかのインポートと同じ経路）。
/// 変換できたもの・近似したもの・変換できないものは、ファイル名:行 つきで一覧に出す。
/// </summary>
public sealed class NodokaImportWindow : Window
{
    private readonly ComboBox _profiles = new() { Name = "NodokaProfileCombo", MinWidth = 460 };
    private readonly TextBox _path = new() { Name = "NodokaPath", MinWidth = 460, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBox _symbols = new() { Name = "NodokaSymbols", MinWidth = 460, Margin = new Thickness(0, 4, 0, 0) };
    private readonly Button _convert = new() { Name = "NodokaConvertButton", Content = Loc.T("変換する", "Convert"), MinWidth = 100, Padding = new Thickness(8, 2, 8, 2), IsDefault = true, Margin = new Thickness(0, 8, 8, 0) };
    private readonly Button _accept = new() { Name = "NodokaAcceptButton", Content = Loc.T("この内容で取り込む", "Import this"), MinWidth = 150, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 8, 8, 0), IsEnabled = false };
    private readonly TextBlock _summary = new() { Name = "NodokaSummary", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
    private readonly ConversionReportView _report = new("Nodoka");
    private ImportConversion? _conversion;

    /// <summary>変換結果（「この内容で取り込む」を押したときだけ）。</summary>
    public PortableFile? Result { get; private set; }

    /// <summary>何の設定を変換したか（インポート画面に出す名前）。</summary>
    public string SourceLabel { get; private set; } = "";

    private sealed record Profile(NodokaProfile? Value, string Text)
    {
        public override string ToString() => Text;
    }

    public NodokaImportWindow()
    {
        Title = Loc.T("のどかの設定を取り込む", "Import Nodoka settings");
        Width = 760;
        Height = 700;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var root = new DockPanel { Margin = new Thickness(10) };

        var top = new StackPanel();
        // 画面の説明は、マニュアル（14 章「のどかの設定を取り込む」）に置く。「?」と F1 で開く（2026-11-08）。
        var profilesLabel = new TextBlock { Text = Loc.T("のどかの設定一覧", "Nodoka settings list") };
        A11y.BindLabel(profilesLabel, _profiles);
        top.Children.Add(profilesLabel);
        top.Children.Add(_profiles);

        var pathRow = new WrapPanel();
        pathRow.Children.Add(_path);
        var pick = new Button { Name = "NodokaPickButton", Content = Loc.T("ファイルを選ぶ...", "Browse..."), MinWidth = 120, Margin = new Thickness(8, 4, 0, 0) };
        pick.Click += (_, _) => PickFile();
        pathRow.Children.Add(pick);
        var pathLabel = new TextBlock { Text = Loc.T("設定ファイル", "Settings file"), Margin = new Thickness(0, 8, 0, 0) };
        A11y.BindLabel(pathLabel, _path);
        top.Children.Add(pathLabel);
        top.Children.Add(pathRow);

        string symbolsTip = Loc.T("空白かカンマで区切ります。例: USE109 EMACS", "Separate with spaces or commas, e.g. USE109 EMACS");
        var symbolsLabel = new TextBlock { Text = Loc.T("シンボル(-D)", "Symbols (-D)"), Margin = new Thickness(0, 8, 0, 0), ToolTip = symbolsTip };
        A11y.BindLabel(symbolsLabel, _symbols);
        top.Children.Add(symbolsLabel);
        _symbols.ToolTip = symbolsTip;
        top.Children.Add(_symbols);

        var buttons = new WrapPanel();
        _convert.Click += (_, _) => Convert();
        _accept.Click += (_, _) => Accept();
        buttons.Children.Add(_convert);
        buttons.Children.Add(_accept);
        var cancel = new Button { Name = "NodokaCancelButton", Content = Loc.T("キャンセル", "Cancel"), IsCancel = true, MinWidth = 90, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(cancel);
        var help = HelpButton.Create(HelpTopics.NodokaImport);
        help.Margin = new Thickness(12, 8, 0, 0);
        buttons.Children.Add(help);
        HelpButton.AttachF1(this, () => HelpTopics.NodokaImport);
        top.Children.Add(buttons);
        top.Children.Add(_summary);
        A11y.SetLive(_summary);

        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(_report);
        Content = root;

        _profiles.SelectionChanged += (_, _) =>
        {
            if (_profiles.SelectedItem is Profile { Value: { } p })
            {
                _path.Text = ResolveProfilePath(p);
                _symbols.Text = string.Join(" ", p.Symbols);
            }
        };
        Loaded += (_, _) => LoadProfiles();
    }

    private static string ResolveProfilePath(NodokaProfile p)
    {
        if (!string.IsNullOrWhiteSpace(p.Path) && Path.IsPathRooted(p.Path)) return p.Path;
        // パスが空・相対のときは、のどかと同じように、ホームフォルダなどから探す（見つからなければ、名前のまま見せる）。
        string name = string.IsNullOrWhiteSpace(p.Path) ? "dot.nodoka" : p.Path;
        foreach (var dir in new[] { Environment.GetEnvironmentVariable("NODOKA"), Environment.GetEnvironmentVariable("HOME"), Environment.GetEnvironmentVariable("USERPROFILE") })
        {
            if (string.IsNullOrEmpty(dir)) continue;
            string candidate = Path.Combine(dir, name);
            if (File.Exists(candidate)) return candidate;
        }
        return name;
    }

    private void LoadProfiles()
    {
        _profiles.Items.Clear();
        var list = NodokaRegistry.ListProfiles();
        _profiles.Items.Add(new Profile(null, list.Count == 0 ? Loc.T("(のどかの設定が見つかりません。ファイルを選んでください)", "(No Nodoka settings found. Choose a file.)") : Loc.T("(選んでください)", "(Choose one)")));
        foreach (var p in list) _profiles.Items.Add(new Profile(p, (p.IsActive ? Loc.T("(使用中) ", "(in use) ") : "") + $"{p.Name}  {p.Path}"));
        int active = list.FindIndex(p => p.IsActive);
        _profiles.SelectedIndex = active >= 0 ? active + 1 : 0;
    }

    private void PickFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc.T("のどかの設定ファイル", "Nodoka settings file"),
            InitialDirectory = DialogDefaults.ImportFolder("nodoka"),
            ClientGuid = DialogDefaults.Nodoka,
            Filter = Loc.T("のどかの設定 (*.nodoka)|*.nodoka|すべてのファイル|*.*", "Nodoka settings (*.nodoka)|*.nodoka|All files|*.*"),
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) == true) _path.Text = dlg.FileName;
    }

    private void Convert()
    {
        string path = _path.Text.Trim();
        if (path.Length == 0) { _summary.Text = Loc.T("設定ファイルを選んでください。", "Choose a settings file."); return; }
        var symbols = _symbols.Text.Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.StartsWith("-D", StringComparison.Ordinal) ? s[2..] : s).ToList();
        try
        {
            _conversion = NodokaImporter.ImportFile(path, symbols);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _conversion = null;
            _summary.Text = Loc.T($"変換できませんでした: {ex.Message}", $"Could not convert: {ex.Message}");
            _accept.IsEnabled = false;
            _report.Show(null);
            return;
        }
        SourceLabel = Path.GetFileName(path);
        var kb = _conversion.File.Keyboards;
        _summary.Text = ConversionReportView.Counts(_conversion) +
                        (kb.Count > 0 ? Loc.T("", " ") + ConversionReportView.Contents(kb[0]) : "") +
                        (kb.Count > 1 ? Loc.T($" キーボードごとの設定が {kb.Count - 1} 台分あります。", $" There are per-keyboard settings for {kb.Count - 1} keyboard(s).") : "");
        _accept.IsEnabled = !_conversion.HasError && kb.Count > 0;
        _report.Show(_conversion);
        A11y.Announce(_summary, _summary.Text);
    }

    private void Accept()
    {
        if (_conversion == null) return;
        Result = _conversion.File;
        DialogResult = true;
    }
}
