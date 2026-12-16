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
/// NICOLA 以外のかな配列（DvorakJ から取り込んだ配列など）を見て、直す画面。
/// 「一覧」のタブに打鍵の列と出力を並べ、「DvorakJ の書式で直す」のタブで、DvorakJ の日本語入力用配列のテキストを直して変換し直す。
/// 表そのものを 1 項目ずつ編集する画面は、まだ無い（計画の第 2 段階では、テキストで直す）。
/// 編集は作業用コピーに対して行い、OK で Result に返す。
/// </summary>
public sealed class KanaLayoutWindow : Window
{
    /// <summary>一覧の 1 行（WPF のバインドのため public）。</summary>
    public sealed record Row(string Before, string Chord, string Output);

    private KanaLayoutDef _def;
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
    private readonly TabItem _textTab;
    /// <summary>テキストを最後に作った（または変換した）ときの中身。違えば、直したまま変換していない。</summary>
    private string _converted = "";

    public KanaLayoutDef? Result { get; private set; }

    public KanaLayoutWindow(KanaLayoutDef def)
    {
        _def = def.Clone();
        Title = Loc.T("かな配列", "Kana layout");
        Width = 980;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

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
        _us.Click += (_, _) => { if (_text.Text == _converted) LoadText(); };
        var textButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
        textButtons.Children.Add(convert);
        textButtons.Children.Add(reset);
        textButtons.Children.Add(_us);
        var textHelp = new TextBlock
        {
            Text = Loc.T("DvorakJ の日本語入力用配列の書式です。直してから「変換し直す」を押すと、一覧に反映します。出力の形式・判定の時間などは、今の設定のままです。",
                         "This is the format of a DvorakJ Japanese input layout. Edit it and press \"Convert again\" to update the list. The output format, timings and other settings stay as they are."),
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

        _tabs.Items.Add(listTab);
        _tabs.Items.Add(_textTab);

        var ok = new Button { Name = "OkButton", Content = "OK", IsDefault = true, MinWidth = 90 };
        ok.Click += (_, _) =>
        {
            // 直したまま変換していなければ、先に変換する。変換できなければ閉じない。
            // 変換できても、読まなかった行や変換しなかった項目があれば、報告を見せるために一度止める（もう一度 OK で閉じる）。
            if (_text.Text != _converted)
            {
                if (!Reconvert(out bool skipped) || skipped) { _tabs.SelectedItem = _textTab; return; }
            }
            Result = _def;
            DialogResult = true;
        };
        var okCancel = new StackPanel { Orientation = Orientation.Horizontal };
        okCancel.Children.Add(ok);
        okCancel.Children.Add(new Button { Name = "CancelButton", Content = Loc.T("キャンセル", "Cancel"), IsCancel = true, MinWidth = 90, Margin = new Thickness(6, 0, 0, 0) });
        var buttons = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false };
        var help = HelpButton.Create(HelpTopics.KanaLayout);
        DockPanel.SetDock(help, Dock.Left);
        DockPanel.SetDock(okCancel, Dock.Right);
        buttons.Children.Add(help);
        buttons.Children.Add(okCancel);
        HelpButton.AttachF1(this, () => HelpTopics.KanaLayout);

        var root = new DockPanel { Margin = new Thickness(10) };
        DockPanel.SetDock(_summary, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(_summary);
        root.Children.Add(buttons);
        root.Children.Add(_tabs);
        Content = root;

        ShowLayout();
        LoadText();
    }

    /// <summary>今のかな配列から、DvorakJ の書式のテキストを作り直す。</summary>
    private void LoadText()
    {
        var lines = new List<ConvLine>();
        _text.Text = DvorakJExporter.KanaLayoutText(_def, _us.IsChecked == true, lines);
        _converted = _text.Text;
        var report = new ExportConversion();
        report.Lines.AddRange(lines.Where(l => l.Level is ConvLevel.Skipped or ConvLevel.Error or ConvLevel.Approximated));
        _report.Show(report);
    }

    /// <summary>テキストを変換し直す。できれば一覧を更新して true。<paramref name="skipped"/> は、読まなかった行や変換しなかった項目があったか。</summary>
    private bool Reconvert(out bool skipped)
    {
        var (layout, report) = DvorakJImporter.ImportKanaText(_text.Text, _def, _us.IsChecked == true);
        _report.Show(report);
        skipped = report.Lines.Any(l => l.Level == ConvLevel.Skipped);
        if (layout == null) return false;
        _def = layout;
        _converted = _text.Text;
        ShowLayout();
        return true;
    }

    private void ShowLayout()
    {
        string name = string.IsNullOrWhiteSpace(_def.Name) ? "" : _def.Name.Trim() + "  ";
        int states = _def.Entries.Select(e => e.NextState).Where(s => s != 0).Distinct().Count();
        _summary.Text = Loc.T(
            $"{name}{(_def.IsRelease ? "離鍵式" : "押下式")}、{(_def.Output == "jis-kana" ? "JISかな入力" : "ローマ字入力")}、レイヤー{_def.Layer}、キー{_def.Keys.Count}個、項目{_def.Entries.Count}個、前置キーの状態{states}個{(_def.Enabled ? "" : "(判定しない設定)")}",
            $"{name}{(_def.IsRelease ? "release mode" : "press mode")}, {(_def.Output == "jis-kana" ? "JIS kana input" : "romaji input")}, layer {_def.Layer}, {_def.Keys.Count} keys, {_def.Entries.Count} entries, {states} prefix states{(_def.Enabled ? "" : " (detection off)")}");
        _grid.ItemsSource = KanaLayoutService.ListRows(_def).Select(r => new Row(r.Before, r.Chord, r.Output)).ToList();
    }
}
