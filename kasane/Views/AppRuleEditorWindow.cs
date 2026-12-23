using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kasane.Interop;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// 前面のアプリの規則1つの編集（2026-10-08、P4）。照合条件（指定した項目がすべて一致したら一致）と、そのときの動作
/// （有効にするアプリ管理レイヤー、リマップのOFF）を決める。OKで検証が通ったときだけ <see cref="Result"/> に入る。
/// </summary>
public sealed class AppRuleEditorWindow : Window
{
    private readonly TextBox _name = Box("RuleName", 320);
    private readonly CheckBox _enabled = new() { Name = "RuleEnabled", Content = Loc.T("有効", "Enabled"), Margin = new Thickness(0, 3, 0, 3) };
    private readonly CheckBox _default = new() { Name = "RuleDefault", Content = Loc.T("既定の規則", "Default rule"), ToolTip = Loc.T("どの規則にも一致しなかったときに使います", "Used when no other rule matches"), Margin = new Thickness(0, 3, 0, 3) };
    private readonly TextBox _exe = Box("RuleExe", 320);
    private readonly TextBox _pathRegex = Box("RulePathRegex", 320);
    private readonly TextBox _titleRegex = Box("RuleTitleRegex", 320);
    private readonly TextBox _class = Box("RuleClass", 320);
    private readonly TextBox _focusClass = Box("RuleFocusClass", 320);
    private readonly ComboBox _selection = new() { Name = "RuleSelection", Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _inputLocales = Box("RuleInputLocales", 320);
    private readonly List<(uint Hkl, CheckBox Box)> _installedLocales = new();
    private bool _syncingLocales; // 入力欄に合わせてチェックを直している間（チェックの側からは書き戻さない）
    private readonly TextBox _nodokaClass = Box("RuleNodokaClass", 320);
    private readonly TextBox _nodokaTitle = Box("RuleNodokaTitle", 320);
    private readonly CheckBox _nodokaOr = new() { Name = "RuleNodokaOr", Content = Loc.T("のどかの条件は、どちらかが一致すればよい", "Nodoka conditions: either one is enough"), ToolTip = Loc.T("チェックしないと、両方が一致したときだけ一致します", "If unchecked, both must match"), Margin = new Thickness(0, 3, 0, 3) };
    private readonly CheckBox[] _layers = new CheckBox[KbdLayerLayers];
    private readonly CheckBox _mapOff = new() { Name = "RuleMapOff", Content = Loc.T("リマップをOFFにする", "Turn remapping OFF"), ToolTip = Loc.T("このアプリが前面の間、このキーボードのリマップをOFFにします(ゲームなど)", "While this app is in front, remapping is OFF for this keyboard (games, etc.)"), Margin = new Thickness(0, 3, 0, 3) };
    private readonly TextBlock _status = new() { Name = "RuleStatus", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly StackPanel _matchPanel = new();
    private bool _loading = true;

    private const int KbdLayerLayers = 16;

    public AppLayerRule Result { get; private set; } = new();

    public AppRuleEditorWindow(AppLayerRule rule)
    {
        Title = Loc.T("前面のアプリの規則", "Foreground app rule");
        Width = 760;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 800;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var panel = new StackPanel();
        // 画面の説明（規則の見方・一致のしかた）は、マニュアル（11 章「アプリ別レイヤー」）に置く。「?」と F1 で開く（2026-11-08）。
        panel.Children.Add(Row(Loc.T("名前", "Name"), _name));
        panel.Children.Add(_enabled);
        panel.Children.Add(_default);

        _matchPanel.Children.Add(Row("Exe", _exe, Loc.T("例: code.exe", "e.g. code.exe")));
        _matchPanel.Children.Add(Row("PathRegex", _pathRegex, Loc.T("正規表現", "Regular expression")));
        _matchPanel.Children.Add(Row("TitleRegex", _titleRegex, Loc.T("正規表現", "Regular expression")));
        _matchPanel.Children.Add(Row("Class", _class, Loc.T("完全一致", "Exact match")));
        _matchPanel.Children.Add(Row("FocusClass", _focusClass, Loc.T("完全一致(キー入力を受けるウィンドウ)", "Exact match (the window receiving keys)")));
        _selection.Items.Add(Loc.T("指定しない", "Any"));
        _selection.Items.Add(Loc.T("選択している", "Selected"));
        _selection.Items.Add(Loc.T("選択していない", "Not selected"));
        _selection.SelectedIndex = 0;
        _selection.ToolTip = Loc.T("キーを押した次の入力から反映されます。調べられないアプリは「選択していない」として扱います", "Applies from the next key press. Apps that cannot be checked count as \"Not selected\"");
        System.Windows.Automation.AutomationProperties.SetName(_selection, Loc.T("テキストの選択", "Text selection"));
        _matchPanel.Children.Add(Row(Loc.T("テキストの選択", "Text selection"), _selection));
        _matchPanel.Children.Add(Row(Loc.T("入力言語", "Input language"), _inputLocales, Loc.T("4 桁は言語 ID(例: 0411)、8 桁は HKL(例: 04110411)。カンマで区切ると、どれか 1 つに合えば一致します", "4 digits: language ID (e.g. 0411). 8 digits: HKL (e.g. 04110411). Separate with commas; any one is enough")));
        _matchPanel.Children.Add(BuildInstalledLocales());
        _matchPanel.Children.Add(Row("NodokaClass", _nodokaClass, Loc.T("正規表現(のどかの window と同じ文字列)", "Regular expression (same string as Nodoka's window)")));
        _matchPanel.Children.Add(Row("NodokaTitle", _nodokaTitle, Loc.T("正規表現(のどかの window と同じ文字列)", "Regular expression (same string as Nodoka's window)")));
        _matchPanel.Children.Add(_nodokaOr);
        var pick = new Button { Name = "PickWindowButton", Content = Loc.T("実行中のアプリから選ぶ...", "Choose from running apps..."), MinWidth = 190, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        pick.Click += (_, _) => PickWindow();
        _matchPanel.Children.Add(pick);
        panel.Children.Add(new GroupBox { Header = Loc.T("条件", "Conditions"), Content = _matchPanel, Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(8) });

        var actionPanel = new StackPanel();
        actionPanel.Children.Add(new TextBlock { Text = Loc.T("有効にするアプリ管理レイヤー", "App-managed layers to turn on"), Margin = new Thickness(0, 0, 0, 4),
            ToolTip = Loc.T("複数選べます。キーボード側のレイヤーとは OR で重なります", "You can choose several. They combine with the keyboard's own layers by OR") });
        var wrap = new WrapPanel();
        for (int i = 0; i < KbdLayerLayers; i++)
        {
            _layers[i] = new CheckBox { Name = $"RuleLayer{i}", Content = i.ToString(), MinWidth = 54, Margin = new Thickness(0, 2, 0, 2) };
            System.Windows.Automation.AutomationProperties.SetName(_layers[i], Loc.T($"レイヤー {i}", $"Layer {i}"));
            _layers[i].Click += (_, _) => Revalidate();
            wrap.Children.Add(_layers[i]);
        }
        actionPanel.Children.Add(wrap);
        actionPanel.Children.Add(_mapOff);
        panel.Children.Add(new GroupBox { Header = Loc.T("そのときの動作", "Action"), Content = actionPanel, Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(8) });
        panel.Children.Add(_status);

        var ok = new Button { Name = "OkButton", Content = "OK", IsDefault = true, MinWidth = 90 };
        ok.Click += (_, _) => { if (TryBuild(out var built, out var errors)) { Result = built; DialogResult = true; } else Show(errors); };
        var okCancel = new StackPanel { Orientation = Orientation.Horizontal };
        okCancel.Children.Add(ok);
        okCancel.Children.Add(new Button { Name = "CancelButton", Content = Loc.T("キャンセル", "Cancel"), IsCancel = true, MinWidth = 90 });
        var buttons = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false };
        var help = HelpButton.Create(HelpTopics.AppRules);
        DockPanel.SetDock(help, Dock.Left);
        DockPanel.SetDock(okCancel, Dock.Right);
        buttons.Children.Add(help);
        buttons.Children.Add(okCancel);
        HelpButton.AttachF1(this, () => HelpTopics.AppRules);

        var root = new DockPanel { Margin = new Thickness(10) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;

        Load(rule);
        foreach (var t in new[] { _name, _exe, _pathRegex, _titleRegex, _class, _focusClass, _inputLocales, _nodokaClass, _nodokaTitle }) t.TextChanged += (_, _) => Revalidate();
        _inputLocales.TextChanged += (_, _) => SyncInstalledLocales();
        _selection.SelectionChanged += (_, _) => Revalidate();
        _default.Click += (_, _) => { _matchPanel.IsEnabled = _default.IsChecked != true; Revalidate(); };
        _loading = false;
        Revalidate();
    }

    private void Load(AppLayerRule r)
    {
        _name.Text = r.Name ?? "";
        _enabled.IsChecked = r.Enabled;
        _default.IsChecked = r.Default;
        _matchPanel.IsEnabled = !r.Default;
        _exe.Text = r.Match.Exe ?? "";
        _pathRegex.Text = r.Match.PathRegex ?? "";
        _titleRegex.Text = r.Match.TitleRegex ?? "";
        _class.Text = r.Match.Class ?? "";
        _focusClass.Text = r.Match.FocusClass ?? "";
        _selection.SelectedIndex = r.Match.Selection switch { true => 1, false => 2, _ => 0 };
        _inputLocales.Text = string.Join(", ", r.Match.InputLocales ?? new List<string>());
        SyncInstalledLocales();
        _nodokaClass.Text = r.Match.NodokaClass ?? "";
        _nodokaTitle.Text = r.Match.NodokaTitle ?? "";
        _nodokaOr.IsChecked = r.Match.NodokaOr;
        _mapOff.IsChecked = r.MapOff;
        foreach (int l in r.Layers)
            if (l >= 0 && l < KbdLayerLayers) _layers[l].IsChecked = true;
    }

    // この PC に入っている入力言語のチェックの並び。チェックは入力欄の内容を書き換えるだけで、条件の本体は入力欄（入っていない言語も残る）。
    private WrapPanel BuildInstalledLocales()
    {
        var panel = new WrapPanel { Margin = new Thickness(110, 0, 0, 3) };
        foreach (var locale in InputLocaleList.Enumerate())
        {
            var box = new CheckBox
            {
                Name = "RuleInputLocale" + InputLocale.FormatHkl(locale.Hkl),
                Content = new TextBlock { Text = locale.Name }, // 名前の「_」を、アクセスキーにしない
                ToolTip = "HKL " + InputLocale.FormatHkl(locale.Hkl),
                Margin = new Thickness(0, 2, 16, 2),
            };
            System.Windows.Automation.AutomationProperties.SetName(box, Loc.T("入力言語 ", "Input language ") + locale.Name);
            // Click ではなく Checked / Unchecked で受ける（UI Automation で切り替えたとき、Click は起きない）。
            RoutedEventHandler changed = (_, _) =>
            {
                if (_syncingLocales) return;
                _inputLocales.Text = string.Join(", ", InputLocale.Toggle(
                    InputLocale.Split(_inputLocales.Text), _installedLocales.Select(i => i.Hkl).ToList(), locale.Hkl, box.IsChecked == true));
            };
            box.Checked += changed;
            box.Unchecked += changed;
            _installedLocales.Add((locale.Hkl, box));
            panel.Children.Add(box);
        }
        return panel;
    }

    private void SyncInstalledLocales()
    {
        var entries = InputLocale.Split(_inputLocales.Text);
        _syncingLocales = true;
        foreach (var (hkl, box) in _installedLocales) box.IsChecked = entries.Any(e => InputLocale.Matches(e, hkl));
        _syncingLocales = false;
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private bool TryBuild(out AppLayerRule rule, out List<string> errors)
    {
        rule = new AppLayerRule
        {
            Name = NullIfEmpty(_name.Text),
            Enabled = _enabled.IsChecked == true,
            Default = _default.IsChecked == true,
            MapOff = _mapOff.IsChecked == true,
            Layers = Enumerable.Range(0, KbdLayerLayers).Where(i => _layers[i].IsChecked == true).ToList(),
        };
        if (!rule.Default)
        {
            rule.Match = new AppMatch
            {
                Exe = NullIfEmpty(_exe.Text),
                PathRegex = NullIfEmpty(_pathRegex.Text),
                TitleRegex = NullIfEmpty(_titleRegex.Text),
                Class = NullIfEmpty(_class.Text),
                FocusClass = NullIfEmpty(_focusClass.Text),
                Selection = _selection.SelectedIndex switch { 1 => true, 2 => false, _ => null },
                InputLocales = InputLocale.Split(_inputLocales.Text) is { Count: > 0 } locales ? locales : null,
                NodokaClass = NullIfEmpty(_nodokaClass.Text),
                NodokaTitle = NullIfEmpty(_nodokaTitle.Text),
                NodokaOr = _nodokaOr.IsChecked == true,
            };
        }
        errors = HelperSettingsModel.ValidateRule(rule, Loc.T("この規則", "This rule"));
        return errors.Count == 0;
    }

    private void Revalidate()
    {
        if (_loading) return;
        TryBuild(out _, out var errors);
        Show(errors);
    }

    private void Show(List<string> errors)
    {
        StatusStyle.ShowMessage(null, _status, errors.Count == 0 ? StatusKind.Ok : StatusKind.Error, errors.Count == 0 ? "OK" : string.Join("\n", errors));
    }

    private void PickWindow()
    {
        var picker = new WindowPickerWindow { Owner = this };
        if (picker.ShowDialog() != true || picker.Selected is not { } w) return;
        _exe.Text = w.ExeName;
        if (picker.IncludeClass) _class.Text = w.ClassName;
    }

    // ------------------------------------------------------------------

    private static TextBox Box(string name, double width) => new() { Name = name, Width = width, VerticalContentAlignment = VerticalAlignment.Center };

    private static StackPanel Row(string label, UIElement input, string? help = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
        var labelBlock = new TextBlock { Text = label, MinWidth = 110, VerticalAlignment = VerticalAlignment.Center, ToolTip = help };
        row.Children.Add(labelBlock);
        if (help != null && input is FrameworkElement fe) fe.ToolTip ??= help;
        row.Children.Add(input);
        A11y.BindLabel(labelBlock, input);
        return row;
    }
}
