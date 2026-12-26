using System.IO;
using System.Text.Json;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Layout;

namespace Kasane.Model.Portable;

public enum ImportMode { Replace, Append }

public sealed class ImportOptions
{
    public bool Layers { get; set; } = true;
    public bool Macros { get; set; } = true;
    public bool Combos { get; set; } = true;
    public bool TapDances { get; set; } = true;
    public bool KeyOverrides { get; set; } = true;
    public bool Debounces { get; set; } = true;
    public bool Timing { get; set; } = true;
    public bool Features { get; set; } = true;
    public bool Nicola { get; set; } = true;
    public bool Helper { get; set; } = true;
    /// <summary>実測したスキャンコードも読み込む（同じレイアウトのときだけ）。</summary>
    public bool MeasuredScanCodes { get; set; }
    /// <summary>復旧用の設定（トレイの設定、緊急解除、i8042prt、共有範囲、利用者のレイアウト）も読み込む。全体一括のファイルに入っているときだけ。</summary>
    public bool Recovery { get; set; }

    /// <summary>
    /// 置き換え: 選んだ項目を、ファイルの内容で置き換える。追加: 今の設定を残し、ファイルの内容を足す
    /// （レイヤーは同じ番号に重ねる。マクロなどは番号が重なれば付け直す。タイミング・機能・NICOLA は触らない）。
    /// </summary>
    public ImportMode Mode { get; set; } = ImportMode.Replace;

    /// <summary>レイヤー単位の読み込みの行き先。null = 新しいレイヤーとして末尾に足す。数字 = そのレイヤーを上書きする。</summary>
    public int? TargetLayer { get; set; }

    /// <summary>
    /// 読み込み先の先頭レイヤー N（0〜15。既定 0 = ファイルのレイヤー番号のまま）。キーボード単位のファイルのときだけ使う。
    /// ファイルのレイヤー i は、レイヤー N+i に入る。置き換えは、レイヤー N〜N+k-1 だけを置き換える（それより下・上のレイヤーは残す）。
    /// 取り込む内容の中のレイヤー番号（MO(1) など）・キー置換の効くレイヤー・ヘルパー設定・NICOLA のレイヤーも、N だけずらす。
    /// </summary>
    public int LayerOffset { get; set; }

    /// <summary>
    /// LayerOffset が 0 より大きいとき、ファイルのレイヤー 0 の、素通しのキー（刻印のキーのまま）を、透過にする
    /// （ファイルは、レイヤー 0 の全キーを書くので、そのまま N に置くと、下のレイヤーの割り当てを隠してしまうため）。
    /// </summary>
    public bool BaseLayerPassThroughToTransparent { get; set; } = true;

    /// <summary>
    /// LayerOffset が 0 より大きいとき、効くレイヤーの無いキー置換に、読み込んだレイヤー（N〜N+k-1）の条件を付ける
    /// （読み込んだ設定一式が、そのレイヤー群が有効な間だけ効くようにする）。false なら、全レイヤーで効く。
    /// </summary>
    public bool ScopeKeyOverridesToLayers { get; set; } = true;
}

public sealed class ImportResult
{
    public PortableReport Report { get; } = new();
    /// <summary>書き込むべき、このキーボードの helper.json の新しい内容（変えないなら null）。</summary>
    public HelperConfig? Helper { get; set; }
    public bool ProjectChanged { get; set; }
}

public static class PortableImporter
{
    private static readonly JsonSerializerOptions CompareOptions = new();

    /// <summary>
    /// ファイルの1台分を、プロジェクトに取り込む（プロジェクトを直接書き換える。呼び出し側が複製を渡して試せる）。
    /// ヘルパー設定は書き込まず、新しい内容を <see cref="ImportResult.Helper"/> に返す。
    /// </summary>
    /// <param name="layerScope">レイヤー単位のファイル（1枚だけ。<see cref="ImportOptions.TargetLayer"/> が行き先）。</param>
    public static ImportResult Import(PortableKeyboard src, KeymapProject target, KeyboardLayout layout,
                                      HelperConfig? deviceHelper, HelperConfig? globalHelper, ImportOptions o, bool layerScope)
    {
        var result = new ImportResult();
        var r = result.Report;
        var mode = layerScope ? ImportMode.Append : o.Mode;
        // 先頭レイヤー N。レイヤー1枚のファイルでは使わない（そちらは、上書き先・新しいレイヤーの選び方のまま）。
        int offset = layerScope ? 0 : Math.Clamp(o.LayerOffset, 0, KbdLayerClient.MaxLayers - 1);

        ProjectService.NormalizeShape(target, layout);

        // キーボードの名前は、取り込み先に名前がまだ無いときだけ引き継ぐ（利用者がつけた名前を上書きしない）。レイヤー1枚の取り込みでは触らない。
        if (!layerScope && !string.IsNullOrWhiteSpace(src.Name) && string.IsNullOrWhiteSpace(target.KeyboardName))
        {
            target.KeyboardName = src.Name;
            r.Info(Loc.T($"キーボードの名前「{src.Name}」を引き継ぎました", $"Kept the keyboard name “{src.Name}”"));
        }

        if (o.MeasuredScanCodes && src.MeasuredScanCodes is { Count: > 0 } measured)
        {
            if (string.Equals(src.LayoutName, target.LayoutName, StringComparison.OrdinalIgnoreCase)) ApplyMeasured(target, layout, measured, r);
            else r.Warn(Loc.T($"実測値は、同じレイアウトのときだけ読み込みます(ファイル: {src.LayoutName}、今: {target.LayoutName})", $"Measured values are imported only when the layout is the same (file: {src.LayoutName}, current: {target.LayoutName})"));
        }

        // ヘルパー動作を先に決める（キーの HLP(n) の番号を付け替えるため）。
        Dictionary<int, int>? helperMap = null;
        if (o.Helper && src.Helper != null)
        {
            var incomingHelper = src.Helper;
            if (offset > 0)
            {
                incomingHelper = PortableExporter.CloneHelper(src.Helper);
                HelperMerge.ShiftLayers(incomingHelper, offset, r);
            }
            var merged = HelperMerge.Merge(deviceHelper, globalHelper, incomingHelper, mode, out helperMap, r);
            result.Helper = merged;
        }
        else if (!o.Helper && src.Helper != null && src.Helper.Actions.Count > 0)
            r.Info(Loc.T("ヘルパー設定は読み込みません(HLP(n) のキーは、番号のまま取り込みます)", "Helper settings are not imported (HLP(n) keys are imported with their original numbers)"));

        Dictionary<int, int>? macroMap = null, tdMap = null;
        if (o.Macros && src.Macros != null)
        {
            macroMap = ImportMacros(src.Macros, target, mode, r);
            ImportTextLayout(src, target, mode, r);
        }
        if (o.TapDances && src.TapDances != null) tdMap = ImportTapDances(src.TapDances, target, mode, macroMap, helperMap, offset, r);

        string Fix(string token) => TokenIds.Rewrite(token, macroMap, tdMap, helperMap, offset);

        var bySc = ProjectService.SlotsByScanCode(target, layout);

        if (o.Layers && src.Layers is { Count: > 0 })
        {
            if (layerScope) ImportOneLayer(src.Layers[0], target, layout, bySc, o.TargetLayer, Fix, r);
            else if (mode == ImportMode.Replace) ReplaceLayers(src.Layers, target, layout, bySc, Fix, offset, o.BaseLayerPassThroughToTransparent, r);
            else OverlayLayers(src.Layers, target, layout, bySc, Fix, offset, o.BaseLayerPassThroughToTransparent, r);
            result.ProjectChanged = true;
        }

        // 先頭レイヤーを指定したときの、読み込んだレイヤー（N〜N+k-1。ファイルの何枚目まで入ったか）。
        List<int>? importedLayers = null;
        if (offset > 0 && o.Layers && src.Layers is { Count: > 0 })
        {
            importedLayers = src.Layers.Select(l => l.Index + offset)
                .Where(n => n >= offset && n < KbdLayerClient.MaxLayers && n < target.Layers.Count).Distinct().OrderBy(n => n).ToList();
            ReportOffsetNotes(src, o, offset, r);
        }

        Dictionary<int, int>? comboMap = null, keyOverrideMap = null, debounceMap = null;
        if (o.Debounces && src.Debounces != null)
        {
            debounceMap = ImportDebounces(src.Debounces, target, bySc, mode, r);
            target.DebounceNames = MergeNames(src.DebounceNames, target.DebounceNames, mode, KbdLayerClient.MaxDebounceCount, debounceMap, id => target.Debounces.Any(d => d.Id == id));
        }
        if (o.Combos && src.Combos != null) comboMap = ImportCombos(src.Combos, target, bySc, mode, Fix, r);
        if (o.KeyOverrides && src.KeyOverrides != null) keyOverrideMap = ImportKeyOverrides(src.KeyOverrides, target, mode, Fix, offset,
                                                                                    o.ScopeKeyOverridesToLayers ? importedLayers : null, r);

        // 名前の表（中身が空の番号の名前も含む）。レイヤー1枚の取り込みでは、参照するマクロ・タップダンスの名前だけが入っている。
        if (o.Macros && src.Macros != null)
            target.MacroNames = MergeNames(src.MacroNames, target.MacroNames, mode, KbdLayerClient.MaxMacroCount, macroMap, id => target.Macros.Any(m => m.Id == id));
        if (o.TapDances && src.TapDances != null)
            target.TapDanceNames = MergeNames(src.TapDanceNames, target.TapDanceNames, mode, KbdLayerClient.MaxTapDanceCount, tdMap, id => target.TapDances.Any(t => t.Id == id));
        if (o.Combos && src.Combos != null)
            target.ComboNames = MergeNames(src.ComboNames, target.ComboNames, mode, KbdLayerClient.MaxComboCount, comboMap, id => target.Combos.Any(c => c.Id == id));
        if (o.KeyOverrides && src.KeyOverrides != null)
            target.KeyOverrideNames = MergeNames(src.KeyOverrideNames, target.KeyOverrideNames, mode, KbdLayerClient.MaxKeyOverrideCount, keyOverrideMap, id => target.KeyOverrides.Any(k => k.Id == id));

        if (mode == ImportMode.Replace)
        {
            if (o.Timing && src.Timing is { } t)
            {
                target.TapTermMs = t.TapTermMs;
                target.ComboTermMs = t.ComboTermMs;
                target.TapDanceTermMs = t.TapDanceTermMs;
                target.TapHoldMode = t.TapHoldMode;
                target.QuickTapTermMs = t.QuickTapTermMs;
                target.TappingToggle = t.TappingToggle;
                target.RepressDelayMs = t.RepressDelayMs is uint rd && rd <= KbdLayerClient.MaxRepressDelayMs ? rd : null;
                target.MacroIntervalMs = t.MacroIntervalMs is uint mi && mi <= KbdLayerClient.MaxMacroIntervalMs ? mi : null;
                r.Info(Loc.T("タイミングを読み込みました", "Imported timing"));
            }
            if (o.Features && src.EnabledFeatures is uint f)
            {
                target.EnabledFeatures = f & KbdLayerClient.FeatureAll;
                r.Info(Loc.T("機能のON/OFFを読み込みました", "Imported feature ON/OFF"));
            }
            if (o.Nicola && (src.Nicola != null || src.KanaLayout != null)) ImportKana(src, target, offset, r);
        }
        else
        {
            if ((o.Timing && src.Timing != null) || (o.Features && src.EnabledFeatures != null))
                r.Info(Loc.T("タイミングと機能のON/OFFは、「置き換え」のときだけ読み込みます", "Timing and feature ON/OFF are imported only in Replace mode"));
            // NICOLA（と、NICOLA 以外のかな配列）は、今の設定にどちらも無いときだけ追加でも読み込む（ヘルパー設定の IME 連動と同じ。
            // DvorakJ などの変換から戻ったインポートの既定は「追加」なので、親指シフトの配列が落ちないように。2026-12-13 の試験結果から）。
            // キーボードに置けるかな配列は 1 つなので、どちらかがあれば読み込まない。
            if (o.Nicola && (src.Nicola != null || src.KanaLayout != null))
            {
                if (target.Nicola == null && target.KanaLayout == null) ImportKana(src, target, offset, r);
                else if (target.Nicola != null && src.Nicola != null && src.KanaLayout == null)
                    r.Info(Loc.T("NICOLAの設定がすでにあるため、追加では読み込みません。「置き換え」にすると読み込みます", "NICOLA settings already exist, so they are not imported in Append mode. Choose Replace to import them"));
                else
                    r.Info(Loc.T("かな配列(NICOLA を含む)がすでにあるため、追加では読み込みません。「置き換え」にすると読み込みます", "A kana layout (including NICOLA) already exists, so it is not imported in Append mode. Choose Replace to import it"));
            }
        }

        CheckLayerReferences(target, r);
        return result;
    }

    /// <summary>
    /// DvorakJ の日本語入力用配列のファイル 1 つを、今のキーボードに取り込む（インポートの「かな配列として取り込む」。2026-12-16）。
    /// 「置き換え／追加」の規則は使わず、次のものだけを変える。
    ///  - かな配列（NICOLA を含む）: 今の配列を置き換える（キーボードに置けるかな配列は 1 つ）。
    ///  - Shift の面のキー置換と、その置換先のマクロ: 今の設定に足す。修飾キー・キー・効くレイヤーが同じ置換が今あれば、読み込んだ方にする。
    ///    効くレイヤーが今のプロジェクトに無ければ、空のレイヤーを足す（名前はファイルのもの）。
    ///  - ヘルパー設定: IME 連動（<see cref="HelperConfig.NicolaImeLink"/>）の値だけを入れる。ほかの値は今のまま。
    /// レイヤーの割り当て・コンボ・タイミング・機能などには触れない。ヘルパー設定は書き込まず、新しい内容を <see cref="ImportResult.Helper"/> に返す。
    /// </summary>
    public static ImportResult ImportKanaLayout(PortableKeyboard src, KeymapProject target, KeyboardLayout layout, HelperConfig? deviceHelper)
    {
        var result = new ImportResult();
        var r = result.Report;
        if (src.Nicola == null && src.KanaLayout == null)
        {
            r.Error(Loc.T("ファイルに、かな配列がありません", "The file has no kana layout"));
            return result;
        }
        ProjectService.NormalizeShape(target, layout);

        // Shift の面のキー置換（修飾キーが Shift だけのもの）。ショートカットキーなどは、このファイルからは出ないが、念のため Shift だけに絞る。
        var overrides = (src.KeyOverrides ?? new List<KeyOverrideDef>()).Where(k => k.Mods == "MOD_LSFT").ToList();
        if (overrides.Count > 0)
        {
            // 効くレイヤーが今のプロジェクトに無ければ、空のレイヤーを足す。
            int need = overrides.SelectMany(k => k.Layers ?? new List<int>()).Where(n => n is >= 0 and < KbdLayerClient.MaxLayers).DefaultIfEmpty(0).Max();
            while (target.Layers.Count <= need)
            {
                int index = target.Layers.Count;
                target.Layers.Add(ProjectService.DefaultLayer(layout, index));
                string? name = src.Layers?.FirstOrDefault(l => l.Index == index)?.Name;
                if (!string.IsNullOrWhiteSpace(name)) ProjectService.SetLayerName(target, index, name);
                r.Info(Loc.T($"Shift のキー置換が効くレイヤー{index}が無いため、空のレイヤーとして足しました", $"Layer {index}, where the Shift key overrides apply, did not exist, so it was added as an empty layer"));
            }

            // 置換先のマクロ（Shift で 2 文字以上を出すもの）。
            var used = new HashSet<int>();
            foreach (var k in overrides)
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(k.Replacement, @"\bMACRO\(\s*(\d+)\s*\)"))
                    used.Add(int.Parse(m.Groups[1].Value));
            Dictionary<int, int>? macroMap = null;
            var macros = (src.Macros ?? new List<MacroDef>()).Where(m => used.Contains(m.Id)).ToList();
            if (macros.Count > 0)
            {
                macroMap = ImportMacros(macros, target, ImportMode.Append, r);
                var names = src.MacroNames?.Where(kv => used.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                target.MacroNames = MergeNames(names, target.MacroNames, ImportMode.Append, KbdLayerClient.MaxMacroCount, macroMap, id => target.Macros.Any(m => m.Id == id));
            }

            // 同じキーの置換は、読み込んだ方にする（先に今のものを外す）。
            int replaced = target.KeyOverrides.RemoveAll(x => overrides.Any(k => x.Mods == k.Mods && x.Key == k.Key && x.Physical == k.Physical
                && (x.Layers ?? new List<int>()).OrderBy(n => n).SequenceEqual((ProjectService.NormalizeOverrideLayers(k.Layers) ?? new List<int>()).OrderBy(n => n))));
            if (replaced > 0) r.Info(Loc.T($"同じキーの Shift のキー置換{replaced}個を、読み込んだものに替えました", $"Replaced {replaced} Shift key override(s) on the same keys with the imported ones"));
            ImportKeyOverrides(overrides, target, ImportMode.Append, token => TokenIds.Rewrite(token, macroMap, null, null, 0), 0, null, r);
        }

        ImportKana(src, target, 0, r);

        if (src.Helper?.NicolaImeLink is bool link)
        {
            var helper = deviceHelper != null ? PortableExporter.CloneHelper(deviceHelper) : new HelperConfig();
            if (helper.NicolaImeLink != link)
            {
                helper.NicolaImeLink = link;
                result.Helper = helper;
                r.Info(link ? Loc.T("IME 連動を、このキーボードで使うようにしました", "Turned on the IME link for this keyboard")
                            : Loc.T("IME 連動を、このキーボードで使わないようにしました", "Turned off the IME link for this keyboard"));
            }
        }

        result.ProjectChanged = true;
        CheckLayerReferences(target, r);
        return result;
    }

    /// <summary>
    /// かな配列（NICOLA と、NICOLA 以外のかな配列）を読み込む。キーボードに置けるかな配列は 1 つなので、今の設定の
    /// NICOLA とかな配列を、読み込むもので置き換える。
    /// </summary>
    private static void ImportKana(PortableKeyboard src, KeymapProject target, int offset, PortableReport r)
    {
        var nicola = src.Nicola?.Clone();
        var kana = src.KanaLayout?.Clone();
        if (nicola != null) nicola.Layer += offset;
        if (kana != null) kana.Layer += offset;
        if (nicola is { Layer: >= KbdLayerClient.MaxLayers })
        {
            r.Warn(Loc.T($"NICOLAのレイヤーが{nicola.Layer}になり、{KbdLayerClient.MaxLayers - 1}を超えるため、NICOLAの設定は読み込みません", $"The NICOLA layer would become {nicola.Layer}, which is more than {KbdLayerClient.MaxLayers - 1}, so the NICOLA settings are not imported"));
            return;
        }
        if (kana is { Layer: >= KbdLayerClient.MaxLayers })
        {
            r.Warn(Loc.T($"かな配列のレイヤーが{kana.Layer}になり、{KbdLayerClient.MaxLayers - 1}を超えるため、かな配列は読み込みません", $"The kana layout layer would become {kana.Layer}, which is more than {KbdLayerClient.MaxLayers - 1}, so the kana layout is not imported"));
            return;
        }
        target.Nicola = nicola;
        target.KanaLayout = kana;
        target.ClearNicola = false;
        if (nicola != null) r.Info(Loc.T("NICOLAの設定を読み込みました", "Imported NICOLA settings"));
        if (kana != null)
        {
            string name = string.IsNullOrWhiteSpace(kana.Name) ? "" : $"「{kana.Name.Trim()}」";
            string nameEn = string.IsNullOrWhiteSpace(kana.Name) ? "" : $" \"{kana.Name.Trim()}\"";
            r.Info(Loc.T($"かな配列{name}を読み込みました", $"Imported the kana layout{nameEn}"));
        }
    }

    // ------------------------------------------------------------------
    // レイヤー
    // ------------------------------------------------------------------

    /// <summary>
    /// 置き換え。offset が 0 なら、レイヤー全部をファイルの内容にする（従来どおり）。0 より大きいときは、レイヤー offset〜offset+k-1
    /// だけを置き換え、それより下・上のレイヤーと名前は残す（足りなければ、間のレイヤーを空で足す）。
    /// </summary>
    private static void ReplaceLayers(List<PortableLayer> layers, KeymapProject target, KeyboardLayout layout,
                                      Dictionary<ushort, KeySlot> bySc, Func<string, string> fix, int offset, bool passThrough, PortableReport r)
    {
        int count = layers.Max(l => l.Index) + 1;
        if (layers.Any(l => l.Index + offset >= KbdLayerClient.MaxLayers))
            r.Warn(offset == 0
                ? Loc.T($"レイヤーは{KbdLayerClient.MaxLayers}枚までなので、レイヤー{KbdLayerClient.MaxLayers}以降は読み込みません", $"A maximum of {KbdLayerClient.MaxLayers} layers is allowed, so layer {KbdLayerClient.MaxLayers} and later are not imported")
                : Loc.T($"先頭レイヤーが{offset}なので、ファイルのレイヤー{KbdLayerClient.MaxLayers - offset}以降は、レイヤーが{KbdLayerClient.MaxLayers}枚を超えるため読み込みません", $"The first layer is {offset}, so file layer {KbdLayerClient.MaxLayers - offset} and later are not imported because they would exceed {KbdLayerClient.MaxLayers} layers"));
        count = Math.Max(Math.Min(count, KbdLayerClient.MaxLayers - offset), 1);

        if (offset == 0)
        {
            target.Layers = Enumerable.Range(0, count).Select(i => ProjectService.DefaultLayer(layout, i)).ToList();
            target.LayerNames = null;
        }
        else
        {
            while (target.Layers.Count < offset + count) target.Layers.Add(ProjectService.DefaultLayer(layout, target.Layers.Count));
            for (int i = 0; i < count; i++)
            {
                target.Layers[offset + i] = ProjectService.DefaultLayer(layout, offset + i);
                ProjectService.SetLayerName(target, offset + i, null);
            }
        }
        foreach (var l in layers)
            if (l.Index >= 0 && l.Index < count && !string.IsNullOrWhiteSpace(l.Name)) ProjectService.SetLayerName(target, offset + l.Index, l.Name);
        var missing = new List<string>();
        int placed = 0;
        var baseKeys = offset > 0 && passThrough ? ProjectService.DefaultLayer(layout, 0) : null;
        foreach (var l in layers)
            if (l.Index >= 0 && l.Index < count)
                placed += PlaceKeys(l, target.Layers[offset + l.Index], bySc, fix, missing, r, offset + l.Index, l.Index == 0 ? baseKeys : null);
        r.Info(offset == 0
            ? Loc.T($"レイヤーを{count}枚、キーを{placed}個読み込みました", $"Imported {count} layer(s) and {placed} key(s)")
            : Loc.T($"レイヤー{offset}〜{offset + count - 1}を置き換え、キーを{placed}個読み込みました", $"Replaced layers {offset} to {offset + count - 1} and imported {placed} key(s)"));
        ReportMissing(missing, r);
    }

    private static void OverlayLayers(List<PortableLayer> layers, KeymapProject target, KeyboardLayout layout,
                                      Dictionary<ushort, KeySlot> bySc, Func<string, string> fix, int offset, bool passThrough, PortableReport r)
    {
        var missing = new List<string>();
        int placed = 0;
        var baseKeys = offset > 0 && passThrough ? ProjectService.DefaultLayer(layout, 0) : null;
        foreach (var l in layers.OrderBy(l => l.Index))
        {
            int index = l.Index + offset;
            if (l.Index < 0 || index >= KbdLayerClient.MaxLayers)
            {
                r.Warn(Loc.T($"レイヤー{l.Index}は読み込めません(読み込み先は、0〜{KbdLayerClient.MaxLayers - 1}の範囲)", $"Layer {l.Index} cannot be imported (the destination must be in the range 0 to {KbdLayerClient.MaxLayers - 1})"));
                continue;
            }
            while (target.Layers.Count <= index) target.Layers.Add(ProjectService.DefaultLayer(layout, target.Layers.Count));
            placed += PlaceKeys(l, target.Layers[index], bySc, fix, missing, r, index, l.Index == 0 ? baseKeys : null);
            if (!string.IsNullOrWhiteSpace(l.Name) && ProjectService.LayerName(target, index) == null) ProjectService.SetLayerName(target, index, l.Name);
        }
        r.Info(Loc.T($"キーを{placed}個、今のレイヤーに重ねました", $"Layered {placed} key(s) onto the current layer"));
        ReportMissing(missing, r);
    }

    /// <summary>先頭レイヤーを指定した取り込みで、知っておいてほしいこと。</summary>
    private static void ReportOffsetNotes(PortableKeyboard src, ImportOptions o, int offset, PortableReport r)
    {
        r.Warn(Loc.T($"ファイルのレイヤー0 は、レイヤー{offset} になりました。常に効くのはレイヤー0 だけなので、レイヤー{offset} を有効にする方法（アプリ別レイヤーの規則、TG、IME連動など）が要ります",
                     $"File layer 0 became layer {offset}. Only layer 0 is always on, so you need a way to turn layer {offset} on (a per-app layer rule, TG, IME link, or the like)"));
        if (o.Combos && src.Combos is { Count: > 0 })
            r.Warn(Loc.T("コンボには、レイヤーの条件がありません。読み込んだコンボは、すべてのレイヤーで効きます", "Combos have no layer condition. The imported combos work on all layers"));
    }

    private static void ImportOneLayer(PortableLayer src, KeymapProject target, KeyboardLayout layout,
                                       Dictionary<ushort, KeySlot> bySc, int? targetLayer, Func<string, string> fix, PortableReport r)
    {
        int index;
        if (targetLayer is int t)
        {
            if (t < 0 || t >= target.Layers.Count) { r.Error(Loc.T($"レイヤー{t}はありません", $"Layer {t} does not exist")); return; }
            index = t;
            target.Layers[index] = ProjectService.DefaultLayer(layout, index);
        }
        else
        {
            if (target.Layers.Count >= KbdLayerClient.MaxLayers)
            {
                r.Error(Loc.T($"レイヤーは{KbdLayerClient.MaxLayers}枚までです。上書きするレイヤーを選んでください", $"A maximum of {KbdLayerClient.MaxLayers} layers is allowed. Choose a layer to overwrite"));
                return;
            }
            index = target.Layers.Count;
            target.Layers.Add(ProjectService.DefaultLayer(layout, index));
        }
        if (!string.IsNullOrWhiteSpace(src.Name)) ProjectService.SetLayerName(target, index, src.Name);
        var missing = new List<string>();
        int placed = PlaceKeys(src, target.Layers[index], bySc, fix, missing, r, index);
        r.Info(Loc.T($"レイヤー{index}に、キーを{placed}個読み込みました" + (targetLayer == null ? "(新しいレイヤー)" : "(上書き)"), $"Imported {placed} key(s) into layer {index}" + (targetLayer == null ? " (new layer)" : " (overwritten)")));
        ReportMissing(missing, r);
        if (src.Keys.Values.Any(v => KeycodeTable.TryResolve(v, out var a) && ActionType.ReferencesLayer(a.Type)))
            r.Warn(Loc.T("レイヤーを切り替えるキー(MO(1) など)は、元の番号のまま取り込みました。番号が合っているか確かめてください", "Keys that switch layers (such as MO(1)) were imported with their original numbers. Check that the numbers are correct"));
    }

    /// <param name="skipIfSameAs">null でなければ、スロットごとの「素通し」のトークン。ファイルのキーがこれと同じなら、置かずに透過のままにする。</param>
    private static int PlaceKeys(PortableLayer l, List<string> tokens, Dictionary<ushort, KeySlot> bySc, Func<string, string> fix,
                                 List<string> missing, PortableReport r, int index, List<string>? skipIfSameAs = null)
    {
        int placed = 0;
        foreach (var (name, raw) in l.Keys)
        {
            if (!KeycodeTable.TryParseRawScanCode(name, out ushort sc) && !KeycodeTable.TryResolveBaseKey(name, out sc))
            {
                r.Warn(Loc.T($"レイヤー{index}: キー「{name}」はスキャンコード(SC_XXXX)として読めないため、読み込みません", $"Layer {index}: the key “{name}” cannot be read as a scan code (SC_XXXX), so it is not imported"));
                continue;
            }
            string token = fix(raw.Trim());
            if (!KeycodeTable.TryResolve(token, out _, out string? err))
            {
                r.Warn(Loc.T($"レイヤー{index} {name}: {err}", $"Layer {index} {name}: {err}"));
                continue;
            }
            if (!bySc.TryGetValue(sc, out var slot))
            {
                missing.Add(PortableExporter.ScName(sc));
                continue;
            }
            if (skipIfSameAs != null && slot.Index < skipIfSameAs.Count && string.Equals(skipIfSameAs[slot.Index], token, StringComparison.OrdinalIgnoreCase))
                continue; // 素通しのキーは、下のレイヤーの割り当てを隠さないよう、透過のままにする
            tokens[slot.Index] = token;
            placed++;
        }
        return placed;
    }

    private static void ReportMissing(List<string> missing, PortableReport r)
    {
        if (missing.Count == 0) return;
        var distinct = missing.Distinct().ToList();
        string list = string.Join(", ", distinct.Take(12)) + (distinct.Count > 12 ? Loc.T($" ほか{distinct.Count - 12}個", $" and {distinct.Count - 12} more") : "");
        r.Warn(Loc.T($"今のレイアウトに無いキーがありました(読み込んでいません): {list}", $"Some keys are not in the current layout (not imported): {list}"));
    }

    private static void CheckLayerReferences(KeymapProject p, PortableReport r)
    {
        int bad = 0;
        foreach (var layer in p.Layers)
            foreach (var t in layer)
                if (KeycodeTable.TryResolve(t, out var a) && ActionType.ReferencesLayer(a.Type) && a.Param1 >= p.Layers.Count) bad++;
        if (bad > 0) r.Warn(Loc.T($"存在しないレイヤーへ切り替えるキーが{bad}個あります(レイヤーを足すか、キーを直してください)", $"{bad} key(s) switch to a layer that does not exist (add a layer or fix the keys)"));
    }

    private static void ApplyMeasured(KeymapProject target, KeyboardLayout layout, Dictionary<string, string> measured, PortableReport r)
    {
        var map = new Dictionary<int, ushort>();
        foreach (var (slotText, scText) in measured)
        {
            if (int.TryParse(slotText, out int slot) && slot >= 0 && slot < layout.Slots.Count && KeycodeTable.TryParseRawScanCode(scText, out ushort sc))
                map[slot] = sc;
        }
        target.MeasuredScanCodes = map;
        r.Info(Loc.T($"実測したスキャンコードを{map.Count}個読み込みました", $"Imported {map.Count} measured scan code(s)"));
    }

    // ------------------------------------------------------------------
    // マクロ・タップダンス・コンボ・キー置換
    // ------------------------------------------------------------------

    private static int FreeId(IEnumerable<int> used, int max)
    {
        var set = used.ToHashSet();
        for (int i = 0; i < max; i++) if (!set.Contains(i)) return i;
        return -1;
    }

    /// <summary>
    /// テキストマクロの出力配列。ファイルにあった利用者の翻訳表は、同じ Id が手元に無ければ text-layouts に保存する
    /// （あって中身が違うときは上書きせず警告）。置き換えのときは出力配列の指定も読み込み、追加のときは違っていれば警告する。
    /// </summary>
    private static void ImportTextLayout(PortableKeyboard src, KeymapProject target, ImportMode mode, PortableReport r)
    {
        if (src.Macros == null || !src.Macros.Any(m => m.Text != null)) return;
        foreach (var (id, json) in src.TextLayoutFiles ?? new Dictionary<string, string>())
        {
            var parsed = TextLayoutTable.Parse(json, null, out string error);
            if (parsed == null) { r.Warn(Loc.T($"テキストマクロの出力配列「{id}」が読めないため、保存しませんでした({error})", $"The text macro layout '{id}' was not saved because it could not be read ({error})")); continue; }
            var existing = TextLayoutTable.Load(parsed.Id);
            if (existing?.FilePath != null)
            {
                string? current = null;
                try { current = File.ReadAllText(existing.FilePath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                if (current != json) r.Warn(Loc.T($"出力配列「{parsed.Id}」は手元にあり、中身が違うため、上書きしませんでした", $"The layout '{parsed.Id}' already exists with different content, so it was not overwritten"));
                continue;
            }
            if (existing != null) { r.Warn(Loc.T($"出力配列「{parsed.Id}」は組み込みと同じ Id のため、保存しませんでした", $"The layout '{parsed.Id}' has the same Id as a built-in one, so it was not saved")); continue; }
            try
            {
                string dir = TextLayoutTable.UserDirectory();
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, SafeFileName(parsed.Id) + ".json"), json);
                r.Info(Loc.T($"テキストマクロの出力配列「{parsed.Id}」を text-layouts に保存しました", $"Saved the text macro layout '{parsed.Id}' to text-layouts"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                r.Warn(Loc.T($"出力配列「{parsed.Id}」を保存できませんでした: {ex.Message}", $"Could not save the layout '{parsed.Id}': {ex.Message}"));
            }
        }
        if (mode == ImportMode.Replace) target.TextLayout = src.TextLayout;
        else if (!string.Equals(src.TextLayout ?? "auto", target.TextLayout ?? "auto", StringComparison.OrdinalIgnoreCase))
            r.Warn(Loc.T($"テキストマクロの出力配列が違います(ファイル: {src.TextLayout ?? "自動"}、今: {target.TextLayout ?? "自動"})。今の出力配列で翻訳します",
                         $"The text macro layout differs (file: {src.TextLayout ?? "auto"}, current: {target.TextLayout ?? "auto"}). It is translated with the current layout"));
    }

    private static string SafeFileName(string id) => string.Concat(id.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    private static Dictionary<int, int> ImportMacros(List<MacroDef> src, KeymapProject target, ImportMode mode, PortableReport r)
    {
        var map = new Dictionary<int, int>();
        if (mode == ImportMode.Replace)
        {
            target.Macros = new List<MacroDef>();
            foreach (var m in src)
            {
                if (m.Id < 0 || m.Id >= KbdLayerClient.MaxMacroCount) { r.Warn(Loc.T($"マクロ{m.Id}は読み込めません(0〜{KbdLayerClient.MaxMacroCount - 1})", $"Macro {m.Id} cannot be imported (0 to {KbdLayerClient.MaxMacroCount - 1})")); continue; }
                target.Macros.Add(new MacroDef { Id = m.Id, Keys = new List<string>(m.Keys), Text = m.Text, Disabled = m.Disabled });
                map[m.Id] = m.Id;
            }
            r.Info(Loc.T($"マクロを{target.Macros.Count}個読み込みました(置き換え)", $"Imported {target.Macros.Count} macro(s) (replaced)"));
            return map;
        }
        int added = 0, reused = 0;
        foreach (var m in src)
        {
            var same = target.Macros.FirstOrDefault(x => x.Keys.SequenceEqual(m.Keys) && x.Text == m.Text && x.Disabled == m.Disabled);
            if (same != null) { map[m.Id] = same.Id; reused++; continue; }
            int id = target.Macros.All(x => x.Id != m.Id) && m.Id >= 0 && m.Id < KbdLayerClient.MaxMacroCount
                ? m.Id : FreeId(target.Macros.Select(x => x.Id), KbdLayerClient.MaxMacroCount);
            if (id < 0) { r.Warn(Loc.T($"マクロの空きが無いため、マクロ{m.Id}は読み込めませんでした(上限{KbdLayerClient.MaxMacroCount})", $"No free macro slot, so macro {m.Id} could not be imported (limit {KbdLayerClient.MaxMacroCount})")); continue; }
            target.Macros.Add(new MacroDef { Id = id, Keys = new List<string>(m.Keys), Text = m.Text, Disabled = m.Disabled });
            map[m.Id] = id;
            added++;
            if (id != m.Id) r.Info(Loc.T($"マクロ{m.Id} → マクロ{id}(番号を付け直しました)", $"Macro {m.Id} -> macro {id} (renumbered)"));
        }
        r.Info(Loc.T($"マクロを{added}個足しました" + (reused > 0 ? $"(同じ内容の{reused}個は今のものを使います)" : ""), $"Added {added} macro(s)" + (reused > 0 ? $" ({reused} with identical content use the current one)" : "")));
        return map;
    }

    private static Dictionary<int, int> ImportTapDances(List<TapDanceDef> src, KeymapProject target, ImportMode mode,
                                                         Dictionary<int, int>? macroMap, Dictionary<int, int>? helperMap, int layerOffset, PortableReport r)
    {
        var map = new Dictionary<int, int>();
        string Fix(string t) => TokenIds.Rewrite(t, macroMap, null, helperMap, layerOffset);
        TapDanceDef Copy(TapDanceDef t, int id) => new()
        {
            Id = id, SingleTap = Fix(t.SingleTap), SingleHold = Fix(t.SingleHold), DoubleTap = Fix(t.DoubleTap), TripleTap = Fix(t.TripleTap), Disabled = t.Disabled,
        };
        bool Same(TapDanceDef a, TapDanceDef b) => a.SingleTap == b.SingleTap && a.SingleHold == b.SingleHold && a.DoubleTap == b.DoubleTap && a.TripleTap == b.TripleTap && a.Disabled == b.Disabled;

        if (mode == ImportMode.Replace)
        {
            target.TapDances = new List<TapDanceDef>();
            foreach (var t in src)
            {
                if (t.Id < 0 || t.Id >= KbdLayerClient.MaxTapDanceCount) { r.Warn(Loc.T($"タップダンス{t.Id}は読み込めません(0〜{KbdLayerClient.MaxTapDanceCount - 1})", $"Tap dance {t.Id} cannot be imported (0 to {KbdLayerClient.MaxTapDanceCount - 1})")); continue; }
                target.TapDances.Add(Copy(t, t.Id));
                map[t.Id] = t.Id;
            }
            r.Info(Loc.T($"タップダンスを{target.TapDances.Count}個読み込みました(置き換え)", $"Imported {target.TapDances.Count} tap dance(s) (replaced)"));
            return map;
        }
        int added = 0, reused = 0;
        foreach (var t in src)
        {
            var copy = Copy(t, t.Id);
            var same = target.TapDances.FirstOrDefault(x => Same(x, copy));
            if (same != null) { map[t.Id] = same.Id; reused++; continue; }
            int id = target.TapDances.All(x => x.Id != t.Id) && t.Id >= 0 && t.Id < KbdLayerClient.MaxTapDanceCount
                ? t.Id : FreeId(target.TapDances.Select(x => x.Id), KbdLayerClient.MaxTapDanceCount);
            if (id < 0) { r.Warn(Loc.T($"タップダンスの空きが無いため、タップダンス{t.Id}は読み込めませんでした(上限{KbdLayerClient.MaxTapDanceCount})", $"No free tap dance slot, so tap dance {t.Id} could not be imported (limit {KbdLayerClient.MaxTapDanceCount})")); continue; }
            copy.Id = id;
            target.TapDances.Add(copy);
            map[t.Id] = id;
            added++;
            if (id != t.Id) r.Info(Loc.T($"タップダンス{t.Id} → タップダンス{id}(番号を付け直しました)", $"Tap dance {t.Id} -> tap dance {id} (renumbered)"));
        }
        r.Info(Loc.T($"タップダンスを{added}個足しました" + (reused > 0 ? $"(同じ内容の{reused}個は今のものを使います)" : ""), $"Added {added} tap dance(s)" + (reused > 0 ? $" ({reused} with identical content use the current one)" : "")));
        return map;
    }

    private static Dictionary<int, int> ImportDebounces(List<PortableDebounce> src, KeymapProject target, Dictionary<ushort, KeySlot> bySc,
                                                        ImportMode mode, PortableReport r)
    {
        var map = new Dictionary<int, int>();
        if (mode == ImportMode.Replace) target.Debounces = new List<DebounceDef>();
        int added = 0;
        foreach (var d in src)
        {
            if (!KeycodeTable.TryParseRawScanCode(d.Key, out ushort sc) || !bySc.TryGetValue(sc, out var slot))
            {
                r.Warn(Loc.T($"チャタリング防止{d.Id}: キー({d.Key})が今のレイアウトに無いため、読み込みません", $"Debounce {d.Id}: the key ({d.Key}) is not in the current layout, so it is not imported"));
                continue;
            }
            if (d.TimeMs < KbdLayerClient.MinDebounceMs || d.TimeMs > KbdLayerClient.MaxDebounceMs)
            {
                r.Warn(Loc.T($"チャタリング防止{d.Id}: 時間({d.TimeMs}ms)が範囲外のため、読み込みません", $"Debounce {d.Id}: the time ({d.TimeMs} ms) is out of range, so it is not imported"));
                continue;
            }
            // 追加では、今の設定を残す（1つのキーに1件だけ）。
            if (mode == ImportMode.Append && target.Debounces.Any(x => x.Slot == slot.Index)) continue;
            int id = d.Id;
            if (id < 0 || id >= KbdLayerClient.MaxDebounceCount || target.Debounces.Any(x => x.Id == id))
                id = FreeId(target.Debounces.Select(x => x.Id), KbdLayerClient.MaxDebounceCount);
            if (id < 0) { r.Warn(Loc.T($"チャタリング防止の空きが無いため、チャタリング防止{d.Id}は読み込めませんでした(上限{KbdLayerClient.MaxDebounceCount})", $"No free debounce slot, so debounce {d.Id} could not be imported (limit {KbdLayerClient.MaxDebounceCount})")); continue; }
            target.Debounces.Add(new DebounceDef { Id = id, Slot = slot.Index, TimeMs = d.TimeMs, Disabled = d.Disabled });
            map[d.Id] = id;
            added++;
        }
        if (src.Count > 0 || mode == ImportMode.Replace)
            r.Info(Loc.T($"チャタリング防止を{added}個読み込みました" + (mode == ImportMode.Replace ? "(置き換え)" : ""), $"Imported {added} debounce entry(ies)" + (mode == ImportMode.Replace ? " (replaced)" : "")));
        return map;
    }

    private static Dictionary<int, int> ImportCombos(List<PortableCombo> src, KeymapProject target, Dictionary<ushort, KeySlot> bySc, ImportMode mode,
                                     Func<string, string> fix, PortableReport r)
    {
        var map = new Dictionary<int, int>();
        if (mode == ImportMode.Replace) target.Combos = new List<ComboDef>();
        int added = 0;
        foreach (var c in src)
        {
            if (!KeycodeTable.TryParseRawScanCode(c.Key1, out ushort a) || !KeycodeTable.TryParseRawScanCode(c.Key2, out ushort b)
                || !bySc.TryGetValue(a, out var s1) || !bySc.TryGetValue(b, out var s2))
            {
                r.Warn(Loc.T($"コンボ{c.Id}: メンバーのキー({c.Key1}, {c.Key2})が今のレイアウトに無いため、読み込みません", $"Combo {c.Id}: the member keys ({c.Key1}, {c.Key2}) are not in the current layout, so it is not imported"));
                continue;
            }
            if (mode == ImportMode.Append)
            {
                if (target.Combos.Any(x => (x.Slot1 == s1.Index && x.Slot2 == s2.Index) || (x.Slot1 == s2.Index && x.Slot2 == s1.Index)))
                    continue; // 同じ組み合わせは、すでにある
                if (target.Combos.Any(x => x.Slot1 == s1.Index || x.Slot2 == s1.Index || x.Slot1 == s2.Index || x.Slot2 == s2.Index))
                {
                    r.Warn(Loc.T($"コンボ{c.Id}: メンバーのキーが、今のコンボですでに使われているため読み込みません(1つのキーは1つのコンボにだけ入れられます)", $"Combo {c.Id}: a member key is already used by a current combo, so it is not imported (a key can belong to only one combo)"));
                    continue;
                }
            }
            int id = c.Id;
            if (id < 0 || id >= KbdLayerClient.MaxComboCount || target.Combos.Any(x => x.Id == id))
                id = FreeId(target.Combos.Select(x => x.Id), KbdLayerClient.MaxComboCount);
            if (id < 0) { r.Warn(Loc.T($"コンボの空きが無いため、コンボ{c.Id}は読み込めませんでした(上限{KbdLayerClient.MaxComboCount})", $"No free combo slot, so combo {c.Id} could not be imported (limit {KbdLayerClient.MaxComboCount})")); continue; }
            target.Combos.Add(new ComboDef { Id = id, Slot1 = s1.Index, Slot2 = s2.Index, Output = fix(c.Output), Disabled = c.Disabled });
            map[c.Id] = id;
            added++;
        }
        r.Info(Loc.T($"コンボを{added}個読み込みました" + (mode == ImportMode.Replace ? "(置き換え)" : ""), $"Imported {added} combo(s)" + (mode == ImportMode.Replace ? " (replaced)" : "")));
        return map;
    }

    /// <param name="offset">先頭レイヤー。効くレイヤーを、この分だけずらす。</param>
    /// <param name="scopeLayers">null でなければ、効くレイヤーの無いキー置換に付ける条件（読み込んだレイヤー）。</param>
    private static Dictionary<int, int> ImportKeyOverrides(List<KeyOverrideDef> src, KeymapProject target, ImportMode mode,
                                                           Func<string, string> fix, int offset, List<int>? scopeLayers, PortableReport r)
    {
        var map = new Dictionary<int, int>();
        if (mode == ImportMode.Replace) target.KeyOverrides = new List<KeyOverrideDef>();
        int added = 0;
        foreach (var k in src)
        {
            // 置き換え先の MACRO(n)・HLP(n) の番号は、取り込んだマクロ・ヘルパー動作の付け直しに合わせる（コンボと同じ）。
            string replacement = fix(k.Replacement);
            // 効くレイヤーは、番号を付け替えない（レイヤーは、置き換えでも追加でも、ファイルの番号のまま入るため）。
            // 今のプロジェクトに無いレイヤーは外す。全部外れたら、条件なし（全レイヤー）になってしまうので、読み込まない。
            var layers = ProjectService.NormalizeOverrideLayers(k.Layers);
            if (layers != null && offset > 0) layers = layers.Select(n => n + offset).ToList();
            else if (layers == null && scopeLayers is { Count: > 0 }) layers = new List<int>(scopeLayers);
            if (layers != null)
            {
                var missing = layers.Where(n => n < 0 || n >= target.Layers.Count).ToList();
                if (missing.Count == layers.Count)
                {
                    r.Warn(Loc.T($"キー置換{k.Id}: 効くレイヤー({string.Join("・", missing)})が今のプロジェクトに無いため、読み込みません(レイヤーを足してから、もう一度読み込んでください)",
                                 $"Key override {k.Id}: the layers it is limited to ({string.Join(", ", missing)}) do not exist in the current project, so it is not imported (add the layers and import again)"));
                    continue;
                }
                if (missing.Count > 0)
                {
                    r.Warn(Loc.T($"キー置換{k.Id}: 効くレイヤーのうち、今のプロジェクトに無いレイヤー({string.Join("・", missing)})は外しました", $"Key override {k.Id}: removed the layers that do not exist in the current project ({string.Join(", ", missing)}) from the layers it is limited to"));
                    layers = layers.Except(missing).ToList();
                }
            }
            if (mode == ImportMode.Append &&
                target.KeyOverrides.Any(x => x.Mods == k.Mods && x.Key == k.Key && x.Physical == k.Physical && x.Replacement == replacement && x.RepeatMacro == k.RepeatMacro && x.Disabled == k.Disabled
                                             && (x.Layers ?? new List<int>()).SequenceEqual(layers ?? new List<int>()))) continue;
            int id = k.Id;
            if (id < 0 || id >= KbdLayerClient.MaxKeyOverrideCount || target.KeyOverrides.Any(x => x.Id == id))
                id = FreeId(target.KeyOverrides.Select(x => x.Id), KbdLayerClient.MaxKeyOverrideCount);
            if (id < 0) { r.Warn(Loc.T($"キー置換の空きが無いため、キー置換{k.Id}は読み込めませんでした(上限{KbdLayerClient.MaxKeyOverrideCount})", $"No free key override slot, so key override {k.Id} could not be imported (limit {KbdLayerClient.MaxKeyOverrideCount})")); continue; }
            target.KeyOverrides.Add(new KeyOverrideDef { Id = id, Mods = k.Mods, Key = k.Key, Physical = k.Physical, Replacement = replacement, RepeatMacro = k.RepeatMacro, Layers = layers, Disabled = k.Disabled });
            map[k.Id] = id;
            added++;
        }
        r.Info(Loc.T($"キー置換を{added}個読み込みました" + (mode == ImportMode.Replace ? "(置き換え)" : ""), $"Imported {added} key override(s)" + (mode == ImportMode.Replace ? " (replaced)" : "")));
        return map;
    }

    /// <summary>
    /// 名前の表を取り込む。置き換え: ファイルの表そのもの。追加: 今の名前を残し、<b>今の名前が無い番号にだけ</b>足す。
    /// 中身を取り込んだ番号は、付け直し後の番号（<paramref name="idMap"/>）に付く。中身が空の番号の名前は、同じ番号が今の設定で
    /// 空き（中身も名前も無い）のときだけ、同じ番号に付く。
    /// </summary>
    private static Dictionary<int, string>? MergeNames(Dictionary<int, string>? src, Dictionary<int, string>? current, ImportMode mode,
                                                       int max, Dictionary<int, int>? idMap, Func<int, bool> inUse)
    {
        if (src == null) return current;
        if (mode == ImportMode.Replace) return ProjectService.CleanNames(src, max);
        var result = current != null ? new Dictionary<int, string>(current) : new Dictionary<int, string>();
        foreach (var (srcId, name) in src)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            int id;
            if (idMap != null && idMap.TryGetValue(srcId, out int mapped)) id = mapped;
            else if (!inUse(srcId)) id = srcId;
            else continue;
            if (id < 0 || id >= max || result.ContainsKey(id)) continue;
            result[id] = name.Trim();
        }
        return result.Count > 0 ? result : null;
    }

    internal static string Json(object o) => JsonSerializer.Serialize(o, CompareOptions);
}

/// <summary>ヘルパー設定（helper.json）の取り込み。</summary>
public static class HelperMerge
{
    /// <summary>
    /// 取り込む設定（複製）の、レイヤー番号を offset だけずらす: アプリ別レイヤーの規則、AppLayer 動作、IME 連動のレイヤー、
    /// 文字入力の速さのレイヤー別の上書き。ずらした結果が 15 を超えるものは外し、警告する。
    /// </summary>
    public static void ShiftLayers(HelperConfig h, int offset, PortableReport r)
    {
        int dropped = 0;
        List<int> Shift(List<int> layers)
        {
            var result = new List<int>();
            foreach (var n in layers)
            {
                if (n + offset >= KbdLayerClient.MaxLayers) { dropped++; continue; }
                result.Add(n + offset);
            }
            return result;
        }
        foreach (var rule in h.AppLayerRules) rule.Layers = Shift(rule.Layers);
        foreach (var a in h.Actions)
            if (a.Action.Layers != null) a.Action.Layers = Shift(a.Action.Layers);
        if (h.ImeLayers != null) h.ImeLayers.Layers = Shift(h.ImeLayers.Layers);
        if (h.TextTyping?.Layers != null)
        {
            foreach (var t in h.TextTyping.Layers.ToList())
            {
                if (t.Layer + offset >= KbdLayerClient.MaxLayers) { dropped++; h.TextTyping.Layers.Remove(t); }
                else t.Layer += offset;
            }
        }
        if (dropped > 0)
            r.Warn(Loc.T($"ヘルパー設定のレイヤー番号のうち、{offset}だけずらすと{KbdLayerClient.MaxLayers - 1}を超えるもの({dropped}個)は、外しました", $"Removed {dropped} layer number(s) in the helper settings that would exceed {KbdLayerClient.MaxLayers - 1} after shifting by {offset}"));
    }

    /// <summary>
    /// 置き換え: 取り込む設定そのものにする。追加: 今の設定に足す。動作（Actions）は、同じ内容のものがあればそれを使い、
    /// 番号が重なれば空き番号に付け直す（キーボードごとの設定と共通の設定の、両方の番号を避ける）。
    /// トリガーと規則は、同じものがなければ足す。<paramref name="idMap"/> は、取り込む側の番号 → 結果の番号。
    /// </summary>
    public static HelperConfig Merge(HelperConfig? existing, HelperConfig? other, HelperConfig incoming, ImportMode mode,
                                     out Dictionary<int, int> idMap, PortableReport r)
    {
        idMap = new Dictionary<int, int>();
        if (mode == ImportMode.Replace)
        {
            var copy = PortableExporter.CloneHelper(incoming);
            foreach (var a in copy.Actions) idMap[a.Id] = a.Id;
            r.Info(Loc.T($"ヘルパー設定を読み込みました(動作{copy.Actions.Count}、トリガー{copy.Triggers.Count}、アプリ別レイヤーの規則{copy.AppLayerRules.Count}。置き換え)", $"Imported helper settings ({copy.Actions.Count} action(s), {copy.Triggers.Count} trigger(s), {copy.AppLayerRules.Count} per-app layer rule(s); replaced)"));
            return copy;
        }

        var result = PortableExporter.CloneHelper(existing ?? new HelperConfig());
        var used = new HashSet<int>(result.Actions.Select(a => a.Id));
        if (other != null) foreach (var a in other.Actions) used.Add(a.Id);
        var allExisting = result.Actions.Concat(other?.Actions ?? new()).ToList();

        int addedActions = 0;
        foreach (var a in incoming.Actions)
        {
            string body = PortableImporter.Json(a.Action);
            var same = allExisting.FirstOrDefault(x => PortableImporter.Json(x.Action) == body);
            if (same != null) { idMap[a.Id] = same.Id; continue; }
            int id = a.Id;
            if (id < 1 || id > HelperSettingsModel.MaxActionId || used.Contains(id))
            {
                id = 1;
                while (id <= HelperSettingsModel.MaxActionId && used.Contains(id)) id++;
                if (id > HelperSettingsModel.MaxActionId) { r.Warn(Loc.T($"ヘルパー動作の空き番号が無いため、動作{a.Id}は読み込めませんでした", $"No free helper action number, so action {a.Id} could not be imported")); continue; }
                r.Info(Loc.T($"ヘルパー動作{a.Id} → 動作{id}(番号を付け直しました)", $"Helper action {a.Id} -> action {id} (renumbered)"));
            }
            used.Add(id);
            var copy = PortableExporter.CloneHelper(new HelperConfig { Actions = { a } }).Actions[0];
            copy.Id = id;
            result.Actions.Add(copy);
            allExisting.Add(copy);
            idMap[a.Id] = id;
            addedActions++;
        }

        int addedTriggers = 0, addedRules = 0;
        foreach (var t in incoming.Triggers)
        {
            string j = PortableImporter.Json(t);
            if (result.Triggers.Any(x => PortableImporter.Json(x) == j)) continue;
            result.Triggers.Add(PortableExporter.CloneHelper(new HelperConfig { Triggers = { t } }).Triggers[0]);
            addedTriggers++;
        }
        foreach (var rule in incoming.AppLayerRules)
        {
            string j = PortableImporter.Json(rule);
            if (result.AppLayerRules.Any(x => PortableImporter.Json(x) == j)) continue;
            result.AppLayerRules.Add(PortableExporter.CloneHelper(new HelperConfig { AppLayerRules = { rule } }).AppLayerRules[0]);
            addedRules++;
        }
        // IME 連動は1つしか持てないので、今の設定に無いときだけ取り込む（あれば今の設定を残す）。
        if (incoming.ImeLayers != null && result.ImeLayers == null)
        {
            result.ImeLayers = PortableExporter.CloneHelper(new HelperConfig { ImeLayers = incoming.ImeLayers }).ImeLayers;
            r.Info(Loc.T("IME 連動の設定を読み込みました", "Imported the IME link settings"));
        }
        if (incoming.NicolaImeLink != null && result.NicolaImeLink == null)
        {
            result.NicolaImeLink = incoming.NicolaImeLink;
            r.Info(Loc.T("NICOLA の IME 連動の設定を読み込みました", "Imported the NICOLA IME link setting"));
        }
        if (incoming.TextTyping is { IsEmpty: false } && (result.TextTyping?.IsEmpty ?? true))
        {
            result.TextTyping = PortableExporter.CloneHelper(new HelperConfig { TextTyping = incoming.TextTyping }).TextTyping;
            r.Info(Loc.T("文字入力の速さの設定を読み込みました", "Imported the typing speed settings"));
        }
        r.Info(Loc.T($"ヘルパー設定を足しました(動作{addedActions}、トリガー{addedTriggers}、アプリ別レイヤーの規則{addedRules})", $"Added helper settings ({addedActions} action(s), {addedTriggers} trigger(s), {addedRules} per-app layer rule(s))"));
        return result;
    }
}
