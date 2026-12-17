using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Kasane.Export.DvorakJ;
using Kasane.Import;
using Kasane.Import.DvorakJ;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// かな配列（NICOLA を含む）を見て、直す画面。設定の「かな配列」タブの「見る・直す...」から開く。
/// 「全体」のタブで出力の形式・レイヤー・判定の時間などを直し（NICOLA は「NICOLA の表で直す...」で NICOLA の表の画面を開く）、
/// 「一覧」のタブに打鍵の列と出力を並べ、「DvorakJ の書式で直す」のタブで、DvorakJ の日本語入力用配列のテキストを直して変換し直す。
/// NICOLA をテキストで直して、親指シフトの形でなくなったら、かな配列にする（一度止めて報告を見せる）。
/// 編集は作業用コピーに対して行い、OK で ResultNicola か ResultKana の一方に返す。
/// </summary>
public sealed class KanaLayoutWindow : Window
{
    /// <summary>一覧の 1 行（WPF のバインドのため public）。</summary>
    public sealed record Row(string Before, string Chord, string Output);

    private static string[] OutputLabels => new[]
    {
        Loc.T("ローマ字入力の IME", "IME with romaji input"),
        Loc.T("JIS かな入力の IME", "IME with JIS kana input"),
    };

    // 今の配列（どちらか一方）
    private NicolaDef? _nicola;
    private KanaLayoutDef? _kana;

    private readonly TextBlock _summary = new() { Name = "KanaSummary", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly DataGrid _grid = new()
    {
        Name = "KanaEntryGrid",
        AutoGenerateColumns = false,
        IsReadOnly = true,
        CanUserAddRows = false,
        HeadersVisibility = DataGridHeadersVisibility.Column,
        FontFamily = new FontFamily("Consolas, Meiryo UI"),
    };
    private readonly TextBox _text = new()
    {
        Name = "KanaTextBox",
        AcceptsReturn = true,
        AcceptsTab = true,
        TextWrapping = TextWrapping.NoWrap,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        FontFamily = new FontFamily("Consolas, MS Gothic"),
        MinHeight = 260,
    };
    private readonly CheckBox _us = new() { Name = "KanaUsCheck", Content = Loc.T("英語配列のキーボード(US)", "English (US) keyboard"),
        ToolTip = Loc.T("格子のマスとキーの対応を、英語配列にします(DvorakJ の is_US_keyboard と同じ)", "Maps grid cells to keys as on an English (US) keyboard (the same as DvorakJ's is_US_keyboard)"),
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    private readonly ConversionReportView _report = new("KanaReport");
    private readonly TabControl _tabs = new() { Name = "KanaTabs" };
    private readonly TabItem _generalTab;
    private readonly TabItem _textTab;
    /// <summary>テキストを最後に作った（または変換した）ときの中身。違えば、直したまま変換していない。</summary>
    private string _converted = "";

    // 「全体」のタブ（かな配列のとき）
    private readonly ContentControl _general = new();
    private readonly ComboBox _output = new() { Name = "KanaOutputBox", Width = 220, ItemsSource = OutputLabels };
    private readonly TextBox _layer = Box("KanaLayerBox", 60);
    private readonly CheckBox _enabled = new() { Name = "KanaEnabledCheck", Content = Loc.T("判定する", "Enable detection"),
        ToolTip = Loc.T("OFF にすると、設定はキーボードに残したまま、かな配列を使いません", "When OFF, the settings stay on the keyboard but the kana layout is not used"), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _term = Box("KanaTermBox", 60), _ratio = Box("KanaRatioBox", 60), _repeat = Box("KanaRepeatDelayBox", 60);
    private readonly CheckBox _allRelease = new() { Name = "KanaAllReleaseCheck", Content = Loc.T("すべてのキーを離鍵キーにする", "Make every key a release key"),
        ToolTip = Loc.T("DvorakJ の proportion_mode と同じです。OFF なら、テキストで + を付けたキーだけが離鍵キーです", "The same as DvorakJ's proportion_mode. When OFF, only keys marked with + in the text are release keys"), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _onEnter = Box("KanaOnEnterBox", 110), _onExit = Box("KanaOnExitBox", 110);
    private readonly TextBlock _generalError = new() { Name = "KanaGeneralError", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly UIElement _kanaGeneral;
    private bool _loading;

    public NicolaDef? ResultNicola { get; private set; }
    public KanaLayoutDef? ResultKana { get; private set; }

    /// <summary>NICOLA かかな配列の、どちらか一方を渡す。</summary>
    public KanaLayoutWindow(NicolaDef? nicola, KanaLayoutDef? kana)
    {
        _nicola = nicola?.Clone();
        _kana = nicola == null ? (kana ?? new KanaLayoutDef()).Clone() : null;
        Title = Loc.T("かな配列", "Kana layout");
        Width = 980;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        // 全体
        _kanaGeneral = BuildKanaGeneral();
        _generalTab = new TabItem { Name = "KanaGeneralTab", Header = Loc.T("全体", "General"), Content = new ScrollViewer { Content = _general, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6) } };

        // 一覧
        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("前の打鍵", "Keys before"), Binding = new Binding(nameof(Row.Before)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("同時に打つキー", "Keys pressed together"), Binding = new Binding(nameof(Row.Chord)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("出力", "Output"), Binding = new Binding(nameof(Row.Output)), Width = new DataGridLength(1.5, DataGridLengthUnitType.Star) });
        System.Windows.Automation.AutomationProperties.SetName(_grid, Loc.T("かな配列の項目", "Kana layout entries"));
        var listTab = new TabItem { Name = "KanaListTab", Header = Loc.T("一覧", "List"), Content = _grid };

        // DvorakJ の書式で直す
        var convert = new Button { Name = "KanaConvertButton", Content = Loc.T("変換し直す", "Convert again"), Padding = new Thickness(8, 2, 8, 2) };
        convert.Click += (_, _) => Reconvert(out _);
        var reset = new Button { Name = "KanaResetTextButton", Content = Loc.T("元に戻す", "Revert"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(6, 0, 0, 0),
            ToolTip = Loc.T("テキストを、今のかな配列から作り直します", "Rebuilds the text from the current kana layout") };
        reset.Click += (_, _) => LoadText();
        // Click ではなく Checked・Unchecked で受ける（UI Automation の Toggle でも同じように動くように）。
        RoutedEventHandler usChanged = (_, _) => { if (IsLoaded && _text.Text == _converted) LoadText(); };
        _us.Checked += usChanged;
        _us.Unchecked += usChanged;
        var textButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
        textButtons.Children.Add(convert);
        textButtons.Children.Add(reset);
        textButtons.Children.Add(_us);
        var textHelp = new TextBlock
        {
            Text = Loc.T("DvorakJ の日本語入力用配列の書式です。直してから「変換し直す」を押すと、一覧に反映します。出力の形式・判定の時間などは「全体」のタブの設定のままです。",
                         "This is the format of a DvorakJ Japanese input layout. Edit it and press \"Convert again\" to update the list. The output format, timings and other settings stay as set on the General tab."),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6),
        };
        System.Windows.Automation.AutomationProperties.SetName(_text, Loc.T("DvorakJ の書式のテキスト", "Text in DvorakJ format"));
        var textPanel = new DockPanel();
        DockPanel.SetDock(textHelp, Dock.Top);
        DockPanel.SetDock(textButtons, Dock.Top);
        _report.Height = 170;
        DockPanel.SetDock(_report, Dock.Bottom);
        textPanel.Children.Add(textHelp);
        textPanel.Children.Add(textButtons);
        textPanel.Children.Add(_report);
        textPanel.Children.Add(_text);
        _textTab = new TabItem { Name = "KanaTextTab", Header = Loc.T("DvorakJ の書式で直す", "Edit in DvorakJ format"), Content = textPanel };

        _tabs.Items.Add(_generalTab);
        _tabs.Items.Add(listTab);
        _tabs.Items.Add(_textTab);
        // 「全体」で出力の形式などを変えたあと、テキストを直していなければ、今の設定で作り直す（JIS かな入力では、書けるものが違う）。
        _tabs.SelectionChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.OriginalSource, _tabs) || _tabs.SelectedItem != _textTab) return;
            if (_text.Text == _converted && ApplyGeneral()) LoadText();
        };

        var ok = new Button { Name = "OkButton", Content = "OK", IsDefault = true, MinWidth = 90 };
        ok.Click += (_, _) =>
        {
            if (!ApplyGeneral()) { _tabs.SelectedItem = _generalTab; return; }
            // 直したまま変換していなければ、先に変換する。変換できなければ閉じない。
            // 変換できても、読まなかった行や変換しなかった項目があるか、種類が変わったときは、報告を見せるために一度止める（もう一度 OK で閉じる）。
            if (_text.Text != _converted)
            {
                if (!Reconvert(out bool stop) || stop) { _tabs.SelectedItem = _textTab; return; }
            }
            ResultNicola = _nicola;
            ResultKana = _nicola == null ? _kana : null;
            DialogResult = true;
        };
        var okCancel = new StackPanel { Orientation = Orientation.Horizontal };
        okCancel.Children.Add(ok);
        okCancel.Children.Add(new Button { Name = "CancelButton", Content = Loc.T("キャンセル", "Cancel"), IsCancel = true, MinWidth = 90, Margin = new Thickness(6, 0, 0, 0) });
        var buttons = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false };
        var help = HelpButton.Create(HelpTopics.KanaLayoutWindow);
        DockPanel.SetDock(help, Dock.Left);
        DockPanel.SetDock(okCancel, Dock.Right);
        buttons.Children.Add(help);
        buttons.Children.Add(okCancel);
        HelpButton.AttachF1(this, () => HelpTopics.KanaLayoutWindow);

        var root = new DockPanel { Margin = new Thickness(10) };
        DockPanel.SetDock(_summary, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(_summary);
        root.Children.Add(buttons);
        root.Children.Add(_tabs);
        Content = root;

        ShowGeneral();
        ShowLayout();
        LoadText();
    }

    private static TextBox Box(string name, double width) =>
        new() { Name = name, Width = width, FontFamily = new FontFamily("Consolas, Meiryo UI") };

    private static StackPanel Line(params (string Label, FrameworkElement Input)[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
        foreach (var (label, input) in items)
        {
            if (label.Length > 0)
            {
                var labelBlock = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), MinWidth = 150, ToolTip = input.ToolTip };
                row.Children.Add(labelBlock);
                A11y.BindLabel(labelBlock, input);
            }
            input.Margin = new Thickness(0, 0, 16, 0);
            row.Children.Add(input);
        }
        return row;
    }

    /// <summary>「全体」のタブの、かな配列の欄。</summary>
    private UIElement BuildKanaGeneral()
    {
        _term.ToolTip = Loc.T("同時に打ったとみなす時間です。0 なら既定値(離鍵式 40ms、押下式 100ms)。DvorakJ の MaximalGT_JPN", "How close in time keys count as pressed together. 0 means the default (40 ms in release mode, 100 ms in press mode). DvorakJ's MaximalGT_JPN");
        _ratio.ToolTip = Loc.T("同時打鍵とみなす重なりの割合です。0 なら既定値(100)。DvorakJ の proportion_*", "How much the presses must overlap to count as together. 0 means the default (100). DvorakJ's proportion_*");
        _repeat.ToolTip = Loc.T("押したままのキーを、キーリピートにするまでの時間です。0 なら既定値(1000ms)。DvorakJ の key_repeat_delay_JPN", "How long a held key waits before it repeats. 0 means the default (1000 ms). DvorakJ's key_repeat_delay_JPN");
        _layer.ToolTip = Loc.T("このレイヤーがアクティブな間だけ、かな配列を使います", "The kana layout is used only while this layer is active");
        _onEnter.ToolTip = Loc.T("判定が有効になったときに 1 回押すキー(IME のオンなど)。空なら押しません", "Pressed once when detection becomes enabled (for example IME on). Empty means none");
        _onExit.ToolTip = Loc.T("判定が無効になったときに 1 回押すキー(IME のオフなど)。空なら押しません", "Pressed once when detection becomes disabled (for example IME off). Empty means none");
        _output.ToolTip = Loc.T("IME の入力方式(ローマ字入力・かな入力)に合わせます。かさねは IME の入力方式を見分けないので、IME の設定を変えたときは、ここも変えてください", "Match the IME's input method (romaji or kana input). kasane does not detect the IME's input method, so change this too when you change the IME setting");
        var panel = new StackPanel();
        panel.Children.Add(Line((Loc.T("出力の形式", "Output format"), _output), ("", _enabled)));
        panel.Children.Add(Line((Loc.T("レイヤー", "Layer"), _layer)));
        panel.Children.Add(Line((Loc.T("判定時間(ms)", "Detection time (ms)"), _term)));
        panel.Children.Add(Line((Loc.T("重なりの割合(%)", "Overlap ratio (%)"), _ratio)));
        panel.Children.Add(Line((Loc.T("キーリピートまで(ms)", "Until key repeat (ms)"), _repeat)));
        panel.Children.Add(Line(("", _allRelease)));
        panel.Children.Add(Line((Loc.T("有効のときに押すキー", "Key when enabled"), _onEnter)));
        panel.Children.Add(Line((Loc.T("無効のときに押すキー", "Key when disabled"), _onExit)));
        panel.Children.Add(_generalError);

        foreach (var b in new[] { _layer, _term, _ratio, _repeat, _onEnter, _onExit })
            b.TextChanged += (_, _) => { if (!_loading) ApplyGeneral(); };
        _output.SelectionChanged += (_, _) => { if (!_loading) ApplyGeneral(); };
        RoutedEventHandler checkChanged = (_, _) => { if (!_loading) ApplyGeneral(); };
        _enabled.Checked += checkChanged;
        _enabled.Unchecked += checkChanged;
        _allRelease.Checked += checkChanged;
        _allRelease.Unchecked += checkChanged;
        return panel;
    }

    /// <summary>「全体」のタブの中身を、今の種類に合わせる。</summary>
    private void ShowGeneral()
    {
        if (_nicola != null)
        {
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock
            {
                Text = Loc.T("NICOLA(親指シフト)の配列です。出力の形式・レイヤー・親指キー・判定の時間と、各キーのかなは、NICOLA の表の画面で直します。",
                             "This is a NICOLA (thumb shift) layout. Change the output format, layer, thumb keys, timings and the kana on each key in the NICOLA table window."),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
            });
            var edit = new Button { Name = "KanaNicolaEditButton", Content = Loc.T("NICOLA の表で直す...", "Edit in the NICOLA table..."), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2, 8, 2) };
            edit.Click += (_, _) =>
            {
                var dlg = new NicolaEditorWindow(_nicola!) { Owner = this };
                if (dlg.ShowDialog() != true || dlg.Result == null) return;
                _nicola = dlg.Result;
                ShowLayout();
                LoadText(); // 表で直した内容を、テキストにも映す
            };
            panel.Children.Add(edit);
            _general.Content = panel;
            return;
        }
        _general.Content = _kanaGeneral;
        LoadGeneral();
    }

    /// <summary>かな配列の値を、「全体」の欄に入れる。</summary>
    private void LoadGeneral()
    {
        if (_kana == null) return;
        _loading = true;
        _output.SelectedIndex = _kana.Output == "jis-kana" ? 1 : 0;
        _layer.Text = _kana.Layer.ToString();
        _enabled.IsChecked = _kana.Enabled;
        _term.Text = _kana.TermMs.ToString();
        _ratio.Text = _kana.RatioPercent.ToString();
        _repeat.Text = _kana.RepeatDelayMs.ToString();
        _allRelease.IsChecked = _kana.AllReleaseKeys;
        _allRelease.IsEnabled = _kana.IsRelease;
        _repeat.IsEnabled = _kana.IsRelease;
        _onEnter.Text = _kana.OnEnter;
        _onExit.Text = _kana.OnExit;
        _loading = false;
        ApplyGeneral();
    }

    /// <summary>「全体」の欄の値を、かな配列に入れる。値が正しくなければ false（理由は欄の下に出す）。NICOLA のときは何もしない。</summary>
    private bool ApplyGeneral()
    {
        if (_nicola != null || _kana == null) return true;
        var errors = new List<string>();
        var def = _kana.Clone();
        def.Output = _output.SelectedIndex == 1 ? "jis-kana" : "romaji";
        def.Enabled = _enabled.IsChecked == true;
        def.AllReleaseKeys = _allRelease.IsChecked == true;
        if (int.TryParse(_layer.Text.Trim(), out int layer)) def.Layer = layer;
        else errors.Add(Loc.T("レイヤーは整数で入力してください", "Enter the layer as an integer"));
        uint Num(TextBox box, string what, string whatEn)
        {
            if (uint.TryParse(box.Text.Trim(), out uint v)) return v;
            errors.Add(Loc.T($"{what}は 0 以上の整数で入力してください", $"Enter {whatEn} as an integer of 0 or more"));
            return 0;
        }
        def.TermMs = Num(_term, "判定時間", "the detection time");
        def.RatioPercent = Num(_ratio, "重なりの割合", "the overlap ratio");
        def.RepeatDelayMs = Num(_repeat, "キーリピートまでの時間", "the time until key repeat");
        def.OnEnter = _onEnter.Text.Trim();
        def.OnExit = _onExit.Text.Trim();
        var warnings = new List<string>();
        if (errors.Count == 0) KanaLayoutService.BuildBlob(def, warnings, errors);
        if (errors.Count > 0)
        {
            _generalError.Foreground = AppTheme.Palette.ErrorText;
            _generalError.Text = string.Join("\n", errors);
            return false;
        }
        _generalError.Foreground = AppTheme.Palette.SubText;
        _generalError.Text = warnings.Count > 0 ? Loc.T("注意: ", "Note: ") + string.Join("\n", warnings) : "";
        _kana = def;
        ShowSummary();
        return true;
    }

    /// <summary>今の配列から、DvorakJ の書式のテキストを作り直す。</summary>
    private void LoadText()
    {
        var lines = new List<ConvLine>();
        bool us = _us.IsChecked == true;
        _text.Text = _nicola != null ? DvorakJExporter.NicolaText(_nicola, us, lines) : DvorakJExporter.KanaLayoutText(_kana!, us, lines);
        _converted = _text.Text;
        var report = new ExportConversion();
        report.Lines.AddRange(lines.Where(l => l.Level is ConvLevel.Skipped or ConvLevel.Error or ConvLevel.Approximated));
        _report.Show(report);
    }

    /// <summary>
    /// テキストを変換し直す。できれば一覧を更新して true。<paramref name="stop"/> は、読まなかった行や変換しなかった項目があったか、
    /// 配列の種類が変わったか（OK で閉じる前に、報告を見せる）。
    /// </summary>
    private bool Reconvert(out bool stop)
    {
        stop = false;
        if (!ApplyGeneral()) { _tabs.SelectedItem = _generalTab; return false; }
        var r = DvorakJImporter.ImportLayoutText(_text.Text, _nicola, _kana, _us.IsChecked == true);
        _report.Show(r.Report);
        if (r.Nicola == null && r.Kana == null) return false;
        stop = r.KindChanged || r.Report.Lines.Any(l => l.Level == ConvLevel.Skipped);
        _nicola = r.Nicola;
        _kana = r.Kana;
        _converted = _text.Text;
        if (r.KindChanged) ShowGeneral();
        else if (_kana != null) LoadGeneral();
        ShowLayout();
        return true;
    }

    private void ShowSummary() => _summary.Text = KanaLayoutService.Describe(_nicola, _kana);

    private void ShowLayout()
    {
        ShowSummary();
        var def = _nicola != null ? NicolaService.ToKanaLayout(_nicola, new List<string>()) : _kana!;
        _grid.ItemsSource = KanaLayoutService.ListRows(def).Select(r => new Row(r.Before, r.Chord, r.Output)).ToList();
    }
}
