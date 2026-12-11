using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kasane.Import;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Views;

/// <summary>
/// ほかのソフトの設定との変換の報告（変換・近似・未対応・情報）を、絞り込みつきの一覧で見せる部品（のどか・Kanata・Karabiner の取り込みと書き出しで共通）。
/// 上に「表示:」の絞り込み、その下に一覧。名前（UI 自動テスト用）は、<c>{prefix}Filter</c> と <c>{prefix}Lines</c>。
/// </summary>
public sealed class ConversionReportView : DockPanel
{
    private readonly ComboBox _filter;
    private readonly ListBox _list;
    private ConversionReport? _report;

    public ConversionReportView(string namePrefix)
    {
        _filter = new ComboBox { Name = namePrefix + "Filter", MinWidth = 160 };
        _list = new ListBox { Name = namePrefix + "Lines", FontFamily = new FontFamily("Consolas"), MinHeight = 200 };

        var filterRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        var filterLabel = new TextBlock { Text = Loc.T("表示:", "Show:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        A11y.BindLabel(filterLabel, _filter);
        filterRow.Children.Add(filterLabel);
        foreach (var item in new[] { Loc.T("すべて", "All"), Loc.T("変換できないもの", "Not converted"), Loc.T("近似したもの", "Approximated"), Loc.T("変換できたもの", "Converted"), Loc.T("情報", "Info") }) _filter.Items.Add(item);
        _filter.SelectedIndex = 1;
        _filter.SelectionChanged += (_, _) => Refresh();
        filterRow.Children.Add(_filter);
        System.Windows.Automation.AutomationProperties.SetName(_list, Loc.T("変換の結果", "Conversion results"));

        SetDock(filterRow, Dock.Top);
        Children.Add(filterRow);
        Children.Add(_list);
    }

    /// <summary>報告を見せる。変換できないものがあればそれを、無ければすべてを表示する。</summary>
    public void Show(ConversionReport? report)
    {
        _report = report;
        int skipped = report == null ? 0 : report.Count(ConvLevel.Skipped) + report.Count(ConvLevel.Error);
        int old = _filter.SelectedIndex;
        _filter.SelectedIndex = skipped > 0 ? 1 : 0;
        if (old == _filter.SelectedIndex) Refresh();
    }

    private void Refresh()
    {
        _list.Items.Clear();
        if (_report == null) return;
        foreach (var l in _report.Lines)
        {
            bool show = _filter.SelectedIndex switch
            {
                1 => l.Level is ConvLevel.Skipped or ConvLevel.Error,
                2 => l.Level == ConvLevel.Approximated,
                3 => l.Level == ConvLevel.Converted,
                4 => l.Level == ConvLevel.Info,
                _ => true,
            };
            if (show) _list.Items.Add(Format(l));
        }
        if (_list.Items.Count == 0) _list.Items.Add(Loc.T("(該当する項目はありません)", "(No matching items)"));
    }

    /// <summary>1行の表示。絶対パスで始まると理由が右へ隠れるので、ファイル名だけを見せる。</summary>
    public static string Format(ConvLine l)
    {
        string mark = l.Level switch
        {
            ConvLevel.Converted => Loc.T("[変換]", "[Converted]"),
            ConvLevel.Approximated => Loc.T("[近似]", "[Approx]"),
            ConvLevel.Skipped => Loc.T("[未対応]", "[Unsupported]"),
            ConvLevel.Error => Loc.T("[エラー]", "[Error]"),
            _ => Loc.T("[情報]", "[Info]"),
        };
        string where = "";
        if (l.Src != null)
            where = l.Src.Line > 0 || l.Src.Path == null
                ? $"{Path.GetFileName(l.Src.File)}:{l.Src.Line}: "
                : $"{Path.GetFileName(l.Src.File)}:{l.Src.Path}: ";
        return $"{mark} {where}{l.Text}";
    }

    /// <summary>件数の要約（「変換できた n 件、近似 n 件、変換できない n 件。」）。</summary>
    public static string Counts(ConversionReport r)
    {
        int ok = r.Count(ConvLevel.Converted), approx = r.Count(ConvLevel.Approximated);
        int skipped = r.Count(ConvLevel.Skipped) + r.Count(ConvLevel.Error);
        return Loc.T($"変換できた {ok} 件、近似 {approx} 件、変換できない {skipped} 件。", $"{ok} converted, {approx} approximated, {skipped} not converted.");
    }

    /// <summary>取り込んだキーボードの中身の要約（「(レイヤー n 枚、マクロ n …)」）。</summary>
    public static string Contents(PortableKeyboard kb) => Loc.T(
        $"(レイヤー{kb.Layers?.Count ?? 0}枚、マクロ{kb.Macros?.Count ?? 0}、コンボ{kb.Combos?.Count ?? 0}、" +
        $"タップダンス{kb.TapDances?.Count ?? 0}、キー置換{kb.KeyOverrides?.Count ?? 0}、ヘルパー動作{kb.Helper?.Actions.Count ?? 0})",
        $"({kb.Layers?.Count ?? 0} layers, {kb.Macros?.Count ?? 0} macros, {kb.Combos?.Count ?? 0} combos, " +
        $"{kb.TapDances?.Count ?? 0} tap dances, {kb.KeyOverrides?.Count ?? 0} key overrides, {kb.Helper?.Actions.Count ?? 0} helper actions)");
}
