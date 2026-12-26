using System.IO;
using System.Text.RegularExpressions;
using Kasane.Keycodes;
using Kasane.Layout;

namespace Kasane.Model.Portable;

public sealed class ExportOptions
{
    /// <summary>実測したスキャンコードを含める（同じ機器へのバックアップ用。別のキーボードへ持っていくときは含めない）。</summary>
    public bool IncludeMeasured { get; set; }
    /// <summary>ヘルパー設定（helper.json）を含める。</summary>
    public bool IncludeHelper { get; set; } = true;
    /// <summary>復旧用の設定（全体一括のときだけ使う。<see cref="RecoveryExporter.Collect"/> で集めたもの）。null なら含めない。</summary>
    public PortableRecovery? Recovery { get; set; }
}

/// <summary>キーコード文字列の中の MACRO(n) / TAPDANCE(n) / HLP(n) の番号を調べる・付け替える。</summary>
public static class TokenIds
{
    private static readonly Regex Ref = new(@"\b(MACRO|TAPDANCE|HLP)\(\s*([^)\s]+)\s*\)", RegexOptions.Compiled);

    private static bool TryParseId(string s, out int id)
    {
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(s.AsSpan(2), System.Globalization.NumberStyles.AllowHexSpecifier,
                                System.Globalization.CultureInfo.InvariantCulture, out id);
        return int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id);
    }

    /// <summary>トークンが参照している (種類, 番号) を列挙する。</summary>
    public static IEnumerable<(string Kind, int Id)> References(string token)
    {
        foreach (Match m in Ref.Matches(token))
            if (TryParseId(m.Groups[2].Value, out int id)) yield return (m.Groups[1].Value, id);
    }

    /// <summary>
    /// 番号を付け替える。表に無い番号はそのまま（HLP は10進に直す）。<paramref name="layerOffset"/> が 0 より大きいときは、
    /// レイヤーを指すトークン（MO・TG・DF・OSL・LT・LM・TO・TT）のレイヤー番号も、その分だけずらす
    /// （正規表現ではなく、トークンを解釈して書き直す。ずらした結果が 15 を超えると、トークンとして読めなくなる）。
    /// </summary>
    public static string Rewrite(string token, IReadOnlyDictionary<int, int>? macro, IReadOnlyDictionary<int, int>? tapDance,
                                 IReadOnlyDictionary<int, int>? helper, int layerOffset = 0)
    {
        string rewritten = Ref.Replace(token, m =>
        {
            if (!TryParseId(m.Groups[2].Value, out int id)) return m.Value;
            var map = m.Groups[1].Value switch { "MACRO" => macro, "TAPDANCE" => tapDance, _ => helper };
            if (map != null && map.TryGetValue(id, out int to)) id = to;
            return $"{m.Groups[1].Value}({id})";
        });
        return layerOffset > 0 ? ShiftLayerReference(rewritten, layerOffset) : rewritten;
    }

    /// <summary>レイヤーを指すトークンなら、レイヤー番号を offset だけずらしたトークンを返す。それ以外はそのまま。</summary>
    public static string ShiftLayerReference(string token, int offset)
    {
        if (offset == 0 || !KeycodeTable.TryResolve(token.Trim(), out var a) || !ActionType.ReferencesLayer(a.Type)) return token;
        int layer = a.Param1 + offset;
        // 範囲外（16 以上）は、トークンとして読めない形のまま返す（取り込みで、そのキーが警告つきで読み飛ばされる）。
        if (layer > 255) layer = 255;
        return KeycodeTable.ToToken(a with { Param1 = (byte)layer });
    }
}

public static class PortableExporter
{
    public static string ScName(ushort sc) => $"SC_{sc:X4}";

    public static PortableFile NewFile(PortableScope scope) => new()
    {
        Scope = scope.ToString(),
        Exported = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
        App = "kasane",
    };

    /// <summary>
    /// 1台分の全部。レイヤー0は全キーを書く（透過も含めて、元のとおりに戻せるように）。それ以外のレイヤーは透過を省く。
    /// </summary>
    public static PortableKeyboard ExportKeyboard(KeymapProject p, KeyboardLayout layout, HelperConfig? helper,
                                                  ExportOptions options, PortableReport report)
    {
        var kb = Header(p);
        kb.Layers = new List<PortableLayer>();
        for (int L = 0; L < p.Layers.Count; L++) kb.Layers.Add(LayerToPortable(p, layout, L, includeTransparent: L == 0, report));

        kb.Macros = p.Macros.Select(CloneMacro).ToList();
        AddTextLayout(p, kb);
        kb.TapDances = p.TapDances.Select(CloneTapDance).ToList();
        kb.KeyOverrides = p.KeyOverrides.Select(k => new KeyOverrideDef { Id = k.Id, Mods = k.Mods, Key = k.Key, Physical = k.Physical, Replacement = k.Replacement, RepeatMacro = k.RepeatMacro, Layers = k.Layers == null ? null : new List<int>(k.Layers), Disabled = k.Disabled }).ToList();
        // 効くレイヤーを決めたキー置換は、「効くレイヤー」に対応していない古い版では、その欄を読み飛ばして、全レイヤーで効くものとして
        // 読み込まれる。ファイルの Version は変えないので、書き出すときに知らせる。
        if (p.KeyOverrides.Any(k => k.Layers is { Count: > 0 }))
            report.Warn(Loc.T("効くレイヤーを決めたキー置換が入っています。「効くレイヤー」に対応していない古い版の kasane で読み込むと、その条件が無視されて、すべてのレイヤー・アプリで効きます",
                              "This file has key overrides limited to layers. An older kasane that does not support \"layers\" ignores the condition, so they would work on all layers and apps"));
        // 物理キーで比べるキー置換を、対応していない版が出力キーの指定として読まないように、ファイルの版を 2 にする（PortableIO.ToJson）。
        if (p.KeyOverrides.Any(k => k.Physical))
            report.Info(Loc.T("物理キーで判定するキー置換が入っているため、対応していない古い版の kasane では、このファイルを読み込めません",
                              "This file has key overrides matched by the physical key, so an older kasane that does not support them cannot import it"));
        kb.Combos = new List<PortableCombo>();
        foreach (var c in p.Combos)
        {
            if (!TryComboKeys(p, layout, c, out var k1, out var k2))
            {
                report.Warn(Loc.T($"コンボ{c.Id}: メンバーのスキャンコードが分からないため書き出せませんでした", $"Combo {c.Id}: could not export because a member's scan code is unknown"));
                continue;
            }
            kb.Combos.Add(new PortableCombo { Id = c.Id, Key1 = ScName(k1), Key2 = ScName(k2), Output = c.Output, Disabled = c.Disabled });
        }
        kb.Debounces = new List<PortableDebounce>();
        foreach (var d in p.Debounces)
        {
            if (d.Slot < 0 || d.Slot >= layout.Slots.Count || ProjectService.EffectiveScanCode(p, layout.Slots[d.Slot]) is not ushort sc)
            {
                report.Warn(Loc.T($"チャタリング防止{d.Id}: キーのスキャンコードが分からないため書き出せませんでした", $"Debounce {d.Id}: could not export because the key's scan code is unknown"));
                continue;
            }
            kb.Debounces.Add(new PortableDebounce { Id = d.Id, Key = ScName(sc), TimeMs = d.TimeMs, Disabled = d.Disabled });
        }
        kb.Timing = new PortableTiming
        {
            TapTermMs = p.TapTermMs, ComboTermMs = p.ComboTermMs, TapDanceTermMs = p.TapDanceTermMs,
            TapHoldMode = p.TapHoldMode, QuickTapTermMs = p.QuickTapTermMs, TappingToggle = p.TappingToggle,
            RepressDelayMs = p.RepressDelayMs, MacroIntervalMs = p.MacroIntervalMs,
        };
        kb.EnabledFeatures = p.EnabledFeatures;
        kb.MacroNames = CopyNames(p.MacroNames);
        kb.ComboNames = CopyNames(p.ComboNames);
        kb.TapDanceNames = CopyNames(p.TapDanceNames);
        kb.KeyOverrideNames = CopyNames(p.KeyOverrideNames);
        kb.DebounceNames = CopyNames(p.DebounceNames);
        kb.Nicola = p.Nicola?.Clone();
        kb.KanaLayout = p.KanaLayout?.Clone();
        if (options.IncludeMeasured && p.MeasuredScanCodes.Count > 0)
            kb.MeasuredScanCodes = p.MeasuredScanCodes.ToDictionary(kv => kv.Key.ToString(), kv => ScName(kv.Value));
        if (options.IncludeHelper && helper != null && HasContent(helper)) kb.Helper = CloneHelper(helper);
        return kb;
    }

    /// <summary>
    /// レイヤー1枚。そのレイヤーが参照するマクロ・タップダンス（とそこから参照するマクロ）・ヘルパー動作も一緒に書く
    /// （別のキーボードに持っていっても、番号の参照が切れないように）。ヘルパー動作は、キーボードごとの設定、
    /// 無ければ共通の設定から探す。
    /// </summary>
    public static PortableKeyboard ExportLayer(KeymapProject p, KeyboardLayout layout, int layer, HelperConfig? deviceHelper,
                                               HelperConfig? globalHelper, PortableReport report)
    {
        var kb = Header(p);
        var pl = LayerToPortable(p, layout, layer, includeTransparent: false, report);
        kb.Layers = new List<PortableLayer> { pl };

        var tokens = pl.Keys.Values.ToList();
        var tdIds = new SortedSet<int>();
        var macroIds = new SortedSet<int>();
        var helperIds = new SortedSet<int>();
        void Collect(string token)
        {
            foreach (var (kind, id) in TokenIds.References(token))
            {
                if (kind == "MACRO") macroIds.Add(id);
                else if (kind == "TAPDANCE") tdIds.Add(id);
                else helperIds.Add(id);
            }
        }
        tokens.ForEach(Collect);
        kb.TapDances = p.TapDances.Where(t => tdIds.Contains(t.Id)).Select(CloneTapDance).ToList();
        foreach (var td in kb.TapDances) foreach (var t in new[] { td.SingleTap, td.SingleHold, td.DoubleTap, td.TripleTap }) Collect(t);
        kb.Macros = p.Macros.Where(m => macroIds.Contains(m.Id)).Select(CloneMacro).ToList();
        AddTextLayout(p, kb);

        kb.MacroNames = CopyNames(p.MacroNames, kb.Macros.Select(m => m.Id));
        kb.TapDanceNames = CopyNames(p.TapDanceNames, kb.TapDances.Select(t => t.Id));

        foreach (int id in tdIds.Where(i => kb.TapDances.All(t => t.Id != i)))
            report.Warn(Loc.T($"TAPDANCE({id}) の中身が未設定のため、書き出していません", $"TAPDANCE({id}) is not exported because it has no content"));
        foreach (int id in macroIds.Where(i => kb.Macros.All(m => m.Id != i)))
            report.Warn(Loc.T($"MACRO({id}) の中身が未設定のため、書き出していません", $"MACRO({id}) is not exported because it has no content"));

        if (helperIds.Count > 0)
        {
            var h = new HelperConfig();
            foreach (int id in helperIds)
            {
                var a = deviceHelper?.Actions.FirstOrDefault(x => x.Id == id) ?? globalHelper?.Actions.FirstOrDefault(x => x.Id == id);
                if (a == null) { report.Warn(Loc.T($"HLP({id}) のヘルパー動作が見つからないため、書き出していません", $"HLP({id}) is not exported because its helper action was not found")); continue; }
                h.Actions.Add(CloneHelper(new HelperConfig { Actions = { a } }).Actions[0]);
            }
            if (h.Actions.Count > 0) kb.Helper = h;
        }
        return kb;
    }

    private static PortableKeyboard Header(KeymapProject p) => new()
    {
        UniqId = PortableKeyboard.FormatUniqId(p.UniqId),
        HardwareId = p.HardwareId,
        Name = string.IsNullOrWhiteSpace(p.KeyboardName) ? null : p.KeyboardName,
        LayoutName = p.LayoutName,
    };

    private static PortableLayer LayerToPortable(KeymapProject p, KeyboardLayout layout, int layer, bool includeTransparent, PortableReport report)
    {
        var pl = new PortableLayer { Index = layer, Name = ProjectService.LayerName(p, layer) };
        var seen = new HashSet<ushort>();
        foreach (var slot in layout.Slots)
        {
            string token = p.Layers[layer][slot.Index];
            bool transparent = token == "KC_TRNS";
            if (transparent && !includeTransparent) continue;
            var sc = ProjectService.EffectiveScanCode(p, slot);
            if (sc is not ushort v)
            {
                if (!transparent) report.Warn(Loc.T($"レイヤー{layer} {slot.Description}: スキャンコードが分からないため書き出せませんでした", $"Layer {layer} {slot.Description}: could not export because the scan code is unknown"));
                continue;
            }
            if (!seen.Add(v))
            {
                report.Warn(Loc.T($"レイヤー{layer} {slot.Description}: 同じスキャンコード {ScName(v)} のキーが他にあるため、書き出しません", $"Layer {layer} {slot.Description}: not exported because another key has the same scan code {ScName(v)}"));
                continue;
            }
            pl.Keys[ScName(v)] = token;
        }
        return pl;
    }

    private static bool TryComboKeys(KeymapProject p, KeyboardLayout layout, ComboDef c, out ushort k1, out ushort k2)
    {
        k1 = k2 = 0;
        if (c.Slot1 < 0 || c.Slot1 >= layout.Slots.Count || c.Slot2 < 0 || c.Slot2 >= layout.Slots.Count) return false;
        var a = ProjectService.EffectiveScanCode(p, layout.Slots[c.Slot1]);
        var b = ProjectService.EffectiveScanCode(p, layout.Slots[c.Slot2]);
        if (a == null || b == null) return false;
        k1 = a.Value;
        k2 = b.Value;
        return true;
    }

    private static Dictionary<int, string>? CopyNames(Dictionary<int, string>? names, IEnumerable<int>? onlyIds = null)
    {
        if (names == null || names.Count == 0) return null;
        var keep = onlyIds?.ToHashSet();
        var copy = names.Where(kv => keep == null || keep.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        return copy.Count > 0 ? copy : null;
    }

    private static MacroDef CloneMacro(MacroDef m) => new() { Id = m.Id, Keys = new List<string>(m.Keys), Text = m.Text, Disabled = m.Disabled };

    /// <summary>テキストマクロがあるとき、出力配列の Id と、利用者が足した表のファイルを書き出し先に入れる。</summary>
    private static void AddTextLayout(KeymapProject p, PortableKeyboard kb)
    {
        if (kb.Macros == null || !kb.Macros.Any(m => m.Text != null)) return;
        kb.TextLayout = p.TextLayout;
        var table = ProjectService.ResolveTextLayout(p, out _);
        if (table?.FilePath == null) return;
        try { kb.TextLayoutFiles = new Dictionary<string, string> { [table.Id] = File.ReadAllText(table.FilePath) }; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static TapDanceDef CloneTapDance(TapDanceDef t) => new()
    {
        Id = t.Id, SingleTap = t.SingleTap, SingleHold = t.SingleHold, DoubleTap = t.DoubleTap, TripleTap = t.TripleTap, Disabled = t.Disabled,
    };

    public static bool HasContent(HelperConfig h) => h.Actions.Count + h.Triggers.Count + h.AppLayerRules.Count > 0 || !(h.TextTyping?.IsEmpty ?? true)
        || h.ImeLayers != null || h.NicolaImeLink != null;

    public static HelperConfig CloneHelper(HelperConfig h) => HelperConfig.FromJson(h.ToJson()) ?? new HelperConfig();
}
