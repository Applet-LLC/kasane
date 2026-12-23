using System.Text;
using Kasane.Import;
using Kasane.Import.Kanata;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Export.Kanata;

/// <summary>
/// kasane の1台分の設定（<see cref="PortableKeyboard"/>）を、Kanata の設定（.kbd）にする。考え方は docs/IMPORT-KANATA.md。
/// defsrc には、どこかのレイヤーで割り当てのあるキーだけを並べ、process-unmapped-keys yes を付ける。
/// 複雑な動作は defalias にまとめ、deflayer にはエイリアスの名前を置く（列をそろえて読みやすくするため）。
/// 書き出せないもの（ヘルパー動作・マークなど）は報告し、ファイルにもコメントで残す。
/// </summary>
public static class KanataExporter
{
    public static ExportConversion Export(PortableKeyboard kb, string? keyboardLabel = null) => new Writer(kb, keyboardLabel).Run();

    private sealed class Writer
    {
        private readonly PortableKeyboard _kb;
        private readonly string? _label;
        private readonly ExportConversion _result = new();
        private readonly Dictionary<int, string> _layerNames = new();
        private readonly Dictionary<string, string> _aliasByAction = new(StringComparer.Ordinal);
        private readonly List<(string Name, string Action)> _aliases = new();
        private readonly List<string> _comments = new();
        private readonly uint _tapMs, _tapDanceMs, _comboMs;

        public Writer(PortableKeyboard kb, string? label)
        {
            _kb = kb;
            _label = label;
            _tapMs = kb.Timing?.TapTermMs is > 0 and var t ? t : 200;
            _tapDanceMs = kb.Timing?.TapDanceTermMs is > 0 and var d ? d : 200;
            _comboMs = kb.Timing?.ComboTermMs is > 0 and var c ? c : 50;
        }

        private void Say(ConvLevel level, string text) => _result.Lines.Add(new ConvLine(level, null, text));

        private void Skip(string text)
        {
            Say(ConvLevel.Skipped, text);
            _comments.Add(text);
        }

        public ExportConversion Run()
        {
            var layers = (_kb.Layers ?? new List<PortableLayer>()).OrderBy(l => l.Index).ToList();
            if (layers.Count == 0)
            {
                Say(ConvLevel.Error, Loc.T("書き出すレイヤーがありません", "There are no layers to export"));
                return _result;
            }
            NameLayers(layers);

            // 1. defsrc: どこかのレイヤーで割り当てのあるキー（レイヤー0 では、元のキーと違うもの）と、コンボのキー
            var used = new SortedSet<ushort>(Comparer<ushort>.Create((a, b) => SortKey(a).CompareTo(SortKey(b))));
            foreach (var layer in layers)
                foreach (var (scName, token) in layer.Keys)
                {
                    if (!KeycodeTable.TryParseRawScanCode(scName, out var sc)) continue;
                    if (token == "KC_TRNS") continue;
                    if (layer.Index == 0 && token == KeycodeTable.KeyToken(sc)) continue;
                    used.Add(sc);
                }
            foreach (var c in (_kb.Combos ?? new()).Where(c => !c.Disabled))
                foreach (var k in new[] { c.Key1, c.Key2 })
                    if (KeycodeTable.TryParseRawScanCode(k, out var sc)) used.Add(sc);

            var src = new List<ushort>();
            foreach (var sc in used)
            {
                if (KanataKeys.NameOf(sc) == null) Skip(Loc.T($"{KeyLabel(sc)}: Kanata(Windows)にこのキーの名前がないため、このキーの割り当ては書き出しません", $"{KeyLabel(sc)}: Kanata (Windows) has no name for this key, so its assignments are not exported"));
                else src.Add(sc);
            }

            // 2. レイヤー
            var rows = new List<(string Name, List<string> Items)>();
            foreach (var layer in layers)
            {
                var items = new List<string>();
                foreach (var sc in src)
                {
                    string scName = PortableExporter.ScName(sc);
                    string? token = layer.Keys.TryGetValue(scName, out var t) ? t : null;
                    string fallback = "_";
                    if (token == null || token == "KC_TRNS") { items.Add(fallback); continue; }
                    string where = Loc.T($"レイヤー{layer.Index} {KeyLabel(sc)}", $"Layer {layer.Index} {KeyLabel(sc)}");
                    var notes = new List<string>();
                    string? action = Action(token, notes, out string? reason, 0);
                    if (action == null) { Skip($"{where}: {token} — {reason}"); items.Add(fallback); continue; }
                    if (notes.Count > 0) Say(ConvLevel.Approximated, $"{where}: {token} → {action} — {string.Join(" / ", notes.Distinct())}");
                    else Say(ConvLevel.Converted, $"{where}: {token} → {action}");
                    items.Add(action.Contains('(') ? Alias(action) : action);
                }
                rows.Add((_layerNames[layer.Index], items));
            }

            // 3. コンボ・キー置換
            var chords = Chords();
            var overrides = Overrides();
            ReportUnsupported();

            _result.Text = Compose(src, rows, chords, overrides);
            return _result;
        }

        // ------------------------------------------------------------------
        // 名前
        // ------------------------------------------------------------------

        private void NameLayers(List<PortableLayer> layers)
        {
            var taken = new HashSet<string>(StringComparer.Ordinal);
            foreach (var l in layers)
            {
                string name = Identifier(l.Name) ?? (l.Index == 0 ? "base" : $"layer{l.Index}");
                if (!taken.Add(name)) { name = $"{name}-{l.Index}"; taken.Add(name); }
                _layerNames[l.Index] = name;
            }
        }

        /// <summary>Kanata の名前に使える形（英数字と - _）にする。使える文字が残らなければ null。</summary>
        private static string? Identifier(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var sb = new StringBuilder();
            foreach (char ch in s.Trim())
                sb.Append(ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_' ? ch : '-');
            string r = sb.ToString().Trim('-');
            return r.Length == 0 ? null : r;
        }

        private static int SortKey(ushort sc) => ((sc & 0xFF) << 8) | (sc >> 8);

        private static string KeyLabel(ushort sc) => $"{PortableExporter.ScName(sc)}({KeycodeTable.KeyToken(sc)})";

        private string Alias(string action)
        {
            if (_aliasByAction.TryGetValue(action, out var existing)) return "@" + existing;
            string kind = action[1..].Split(' ', ')')[0] switch
            {
                "tap-hold" => "th",
                "tap-dance" => "td",
                "macro" => "mc",
                "one-shot" => "os",
                "multi" => "mu",
                "layer-while-held" => "lh",
                "layer-switch" => "ls",
                _ => "a",
            };
            string name = $"{kind}{_aliases.Count(a => a.Name.StartsWith(kind, StringComparison.Ordinal)) + 1}";
            _aliases.Add((name, action));
            _aliasByAction[action] = name;
            return "@" + name;
        }

        // ------------------------------------------------------------------
        // 動作
        // ------------------------------------------------------------------

        private static readonly (byte Mask, string Prefix)[] PrefixOrder =
            { (0x01, "C-"), (0x02, "S-"), (0x04, "A-"), (0x08, "M-"), (0x10, "RC-"), (0x20, "RS-"), (0x40, "RA-"), (0x80, "RM-") };

        private static string ModNames(byte mask) =>
            string.Join(" ", Enumerable.Range(0, 8).Where(b => (mask & (1 << b)) != 0).Select(b => KanataKeys.NameOf(KeycodeTable.ModifierScanCodes[b])));

        /// <summary>キー（修飾キーつきも）を Kanata の書き方にする。名前のないキーなら null。</summary>
        private static string? KeyText(byte mods, ushort sc)
        {
            string? name = KanataKeys.NameOf(sc);
            if (name == null) return null;
            var sb = new StringBuilder();
            foreach (var (mask, prefix) in PrefixOrder) if ((mods & mask) != 0) sb.Append(prefix);
            return sb.Append(name).ToString();
        }

        private string? LayerRef(int layer, out string? reason)
        {
            reason = null;
            if (_layerNames.TryGetValue(layer, out var n)) return n;
            reason = Loc.T($"レイヤー{layer} がありません", $"Layer {layer} does not exist");
            return null;
        }

        /// <summary>kasane のトークンを、Kanata の動作にする。書き出せなければ null と理由。</summary>
        private string? Action(string token, List<string> notes, out string? reason, int depth)
        {
            reason = null;
            if (depth > 4) { reason = Loc.T("参照が深すぎます", "References are nested too deeply"); return null; }
            if (!KeycodeTable.TryResolve(token, out var a, out string? err)) { reason = err; return null; }
            string T() => _tapMs.ToString();
            switch (a.Type)
            {
                case ActionType.Transparent: return "_";
                case ActionType.None: return "XX";
                case ActionType.Key:
                case ActionType.ModdedKey:
                {
                    var text = KeyText(a.Type == ActionType.ModdedKey ? a.Param1 : (byte)0, a.Param2);
                    if (text == null) reason = Loc.T("Kanata(Windows)にこのキーの名前がありません", "Kanata (Windows) has no name for this key");
                    return text;
                }
                case ActionType.Momentary:
                {
                    var l = LayerRef(a.Param1, out reason);
                    return l == null ? null : $"(layer-while-held {l})";
                }
                case ActionType.Toggle:
                {
                    var l = LayerRef(a.Param1, out reason);
                    if (l == null) return null;
                    notes.Add(Loc.T($"Kanata には TG(切り替え)が無いため layer-switch にしました。元に戻すには、レイヤー {l} に (layer-switch {_layerNames[0]}) を置いてください",
                                    $"Kanata has no TG (toggle), so layer-switch was used. To return, put (layer-switch {_layerNames[0]}) on layer {l}"));
                    return $"(layer-switch {l})";
                }
                case ActionType.LayerTapToggle:
                {
                    var l = LayerRef(a.Param1, out reason);
                    if (l == null) return null;
                    notes.Add(Loc.T("TT の、何回かタップすると固定する動きは書き出しません(押している間だけ)", "The lock-after-several-taps behavior of TT is not exported (only while held)"));
                    return $"(layer-while-held {l})";
                }
                case ActionType.Default:
                case ActionType.LayerTo:
                {
                    var l = LayerRef(a.Param1, out reason);
                    if (l == null) return null;
                    if (a.Type == ActionType.LayerTo) notes.Add(Loc.T("TO は layer-switch(基本のレイヤーを変える)にしました", "TO was made into layer-switch (changes the base layer)"));
                    return $"(layer-switch {l})";
                }
                case ActionType.OneShotLayer:
                {
                    var l = LayerRef(a.Param1, out reason);
                    if (l == null) return null;
                    notes.Add(Loc.T("ワンショットの時間は 2000ms にしました", "The one-shot timeout was set to 2000ms"));
                    return $"(one-shot 2000 (layer-while-held {l}))";
                }
                case ActionType.OneShotMod:
                {
                    notes.Add(Loc.T("ワンショットの時間は 2000ms にしました", "The one-shot timeout was set to 2000ms"));
                    var mods = ModNames(a.Param1).Split(' ');
                    return mods.Length == 1 ? $"(one-shot 2000 {mods[0]})" : $"(multi {string.Join(" ", mods.Select(m => $"(one-shot 2000 {m})"))})";
                }
                case ActionType.ModTap:
                {
                    var tap = KeyText(0, a.Param2);
                    if (tap == null) { reason = Loc.T("タップのキーに Kanata(Windows)の名前がありません", "The tap key has no Kanata (Windows) name"); return null; }
                    return $"(tap-hold {T()} {T()} {tap} {KanataKeys.NameOf(KeycodeTable.ModifierScanCodes[a.Param1 & 7])})";
                }
                case ActionType.LayerTap:
                {
                    var tap = KeyText(0, a.Param2);
                    if (tap == null) { reason = Loc.T("タップのキーに Kanata(Windows)の名前がありません", "The tap key has no Kanata (Windows) name"); return null; }
                    var l = LayerRef(a.Param1, out reason);
                    return l == null ? null : $"(tap-hold {T()} {T()} {tap} (layer-while-held {l}))";
                }
                case ActionType.LayerMod:
                {
                    var l = LayerRef(a.Param1, out reason);
                    return l == null ? null : $"(multi {ModNames((byte)(a.Param2 & 0xFF))} (layer-while-held {l}))";
                }
                case ActionType.Macro:
                {
                    var m = _kb.Macros?.FirstOrDefault(x => x.Id == a.Param1 && !x.Disabled);
                    if (m == null || !m.HasContent) { reason = Loc.T($"MACRO({a.Param1}) の中身がありません", $"MACRO({a.Param1}) has no content"); return null; }
                    var parts = new List<string>();
                    foreach (var k in ProjectService.EffectiveMacroTokens(_kb.TextLayout, _kb.LayoutName, m))
                    {
                        var p = Action(k, notes, out reason, depth + 1);
                        if (p == null || p.Contains('(')) { reason ??= Loc.T("マクロの中にキー以外があります", "The macro contains something other than keys"); return null; }
                        parts.Add(p);
                    }
                    return $"(macro {string.Join(" ", parts)})";
                }
                case ActionType.TapDance:
                {
                    var td = _kb.TapDances?.FirstOrDefault(x => x.Id == a.Param1 && !x.Disabled);
                    if (td == null) { reason = Loc.T($"TAPDANCE({a.Param1}) の中身がありません", $"TAPDANCE({a.Param1}) has no content"); return null; }
                    string? subReason = null;
                    string? Sub(string s)
                    {
                        if (string.IsNullOrEmpty(s)) return null;
                        var r = Action(s, notes, out string? why, depth + 1);
                        if (r == null) subReason ??= why;
                        return r;
                    }
                    var tap = Sub(td.SingleTap);
                    var hold = Sub(td.SingleHold);
                    var dbl = Sub(td.DoubleTap);
                    var tpl = Sub(td.TripleTap);
                    if (subReason != null) { reason = subReason; return null; }
                    if (tap == null) { reason = Loc.T("1回タップの動作がありません", "There is no single-tap action"); return null; }
                    if (dbl == null && tpl == null)
                        return hold == null ? tap : $"(tap-hold {T()} {T()} {tap} {hold})";
                    if (hold != null) notes.Add(Loc.T("2回以上のタップがあるため、1回ホールドの動作は書き出しません", "Because there are double/triple taps, the single-hold action is not exported"));
                    var seq = new List<string> { tap, dbl ?? tap };
                    if (tpl != null) seq.Add(tpl);
                    return $"(tap-dance {_tapDanceMs} ({string.Join(" ", seq)}))";
                }
                case ActionType.Custom:
                    reason = Loc.T("ヘルパー動作(HLP)は Kanata に書き出せません", "Helper actions (HLP) cannot be exported to Kanata");
                    return null;
                case ActionType.Mark:
                    reason = Loc.T("マーク(MARK)は Kanata に書き出せません", "Mark (MARK) cannot be exported to Kanata");
                    return null;
                default:
                    reason = Loc.T("書き出せない動作です", "This action cannot be exported");
                    return null;
            }
        }

        // ------------------------------------------------------------------
        // コンボ・キー置換
        // ------------------------------------------------------------------

        private List<string> Chords()
        {
            var lines = new List<string>();
            foreach (var c in _kb.Combos ?? new())
            {
                string label = Loc.T($"コンボ{c.Id}", $"Combo {c.Id}");
                if (c.Disabled) { Say(ConvLevel.Info, Loc.T($"{label}: 無効にしてあるため書き出しません", $"{label}: not exported because it is disabled")); continue; }
                if (!KeycodeTable.TryParseRawScanCode(c.Key1, out var k1) || !KeycodeTable.TryParseRawScanCode(c.Key2, out var k2)
                    || KanataKeys.NameOf(k1) is not string n1 || KanataKeys.NameOf(k2) is not string n2)
                {
                    Skip(Loc.T($"{label}: メンバーのキーに Kanata(Windows)の名前がありません", $"{label}: a member key has no Kanata (Windows) name"));
                    continue;
                }
                var notes = new List<string>();
                var action = Action(c.Output, notes, out string? reason, 0);
                if (action == null) { Skip($"{label}: {c.Output} — {reason}"); continue; }
                lines.Add($"  ({n1} {n2}) {action} {_comboMs} all-released ()");
                Say(notes.Count > 0 ? ConvLevel.Approximated : ConvLevel.Converted, $"{label}: {n1}+{n2} → {action}" + (notes.Count > 0 ? " — " + string.Join(" / ", notes) : ""));
            }
            return lines;
        }

        private List<string> Overrides()
        {
            var lines = new List<string>();
            foreach (var o in _kb.KeyOverrides ?? new())
            {
                string label = Loc.T($"キー置換{o.Id}", $"Key override {o.Id}");
                if (o.Disabled) { Say(ConvLevel.Info, Loc.T($"{label}: 無効にしてあるため書き出しません", $"{label}: not exported because it is disabled")); continue; }
                if (o.Physical) { Skip(Loc.T($"{label}: 物理キーで判定するキー置換は、Kanata に書き出せません", $"{label}: an override matched by the physical key cannot be exported to Kanata")); continue; }
                if (!KeycodeTable.TryParseModMask(o.Mods, out var mods) || !KeycodeTable.TryResolve(o.Key, out var key) || key.Type != ActionType.Key
                    || KanataKeys.NameOf(key.Param2) is not string keyName)
                {
                    Skip(Loc.T($"{label}: 条件({o.Mods} + {o.Key})を Kanata の書き方にできません", $"{label}: the condition ({o.Mods} + {o.Key}) cannot be written for Kanata"));
                    continue;
                }
                if (!KeycodeTable.TryResolve(o.Replacement, out var rep) || rep.Type is not (ActionType.Key or ActionType.ModdedKey) || KanataKeys.NameOf(rep.Param2) is not string repName)
                {
                    Skip(Loc.T($"{label}: 置き換え先 {o.Replacement} は、キー(修飾キーつきも)だけ書き出せます", $"{label}: only a key (optionally with modifiers) can be exported as the replacement {o.Replacement}"));
                    continue;
                }
                string repMods = rep.Type == ActionType.ModdedKey ? ModNames(rep.Param1) : "";
                string output = repMods.Length > 0 ? $"({repMods} {repName})" : $"({repName})";
                lines.Add($"  ({ModNames(mods)} {keyName}) {output}");
                if (o.Layers is { Count: > 0 })
                    Say(ConvLevel.Approximated, Loc.T($"{label}: {o.Mods}+{o.Key} → {o.Replacement} — 効くレイヤーの指定は書き出しません(Kanata ではすべてのレイヤーで効きます)", $"{label}: {o.Mods}+{o.Key} → {o.Replacement} — the layer limit is not exported (it works on all layers in Kanata)"));
                else
                    Say(ConvLevel.Converted, $"{label}: {o.Mods}+{o.Key} → {o.Replacement}");
            }
            return lines;
        }

        private void ReportUnsupported()
        {
            var h = _kb.Helper;
            if (h != null && h.AppLayerRules.Count > 0) Skip(Loc.T($"アプリ別レイヤーの規則({h.AppLayerRules.Count}件)は Kanata に書き出せません", $"Per-app layer rules ({h.AppLayerRules.Count}) cannot be exported to Kanata"));
            if (h != null && h.Triggers.Count > 0) Skip(Loc.T($"ヘルパーのトリガー({h.Triggers.Count}件)は Kanata に書き出せません", $"Helper triggers ({h.Triggers.Count}) cannot be exported to Kanata"));
            if (h?.ImeLayers != null && h.ImeLayers.IsActive) Skip(Loc.T("IME とレイヤーの連動は Kanata に書き出せません", "The IME / layer link cannot be exported to Kanata"));
            if (_kb.Debounces?.Any(d => !d.Disabled) == true) Skip(Loc.T("チャタリング防止は Kanata に書き出せません", "Debounce entries cannot be exported to Kanata"));
            if (_kb.Nicola != null) Skip(Loc.T("NICOLA(親指シフト)の設定は Kanata に書き出せません", "NICOLA (thumb shift) settings cannot be exported to Kanata"));
            if (_kb.KanaLayout != null) Skip(Loc.T("かな配列は Kanata に書き出せません", "Kana layouts cannot be exported to Kanata"));
            if (_kb.Timing is { TapHoldMode: > 0 }) Say(ConvLevel.Approximated, Loc.T("タップとホールドの判定方式は書き出しません(Kanata の tap-hold の既定の判定になります)", "The tap/hold decision method is not exported (Kanata's default tap-hold decision is used)"));
        }

        // ------------------------------------------------------------------
        // 組み立て
        // ------------------------------------------------------------------

        private string Compose(List<ushort> src, List<(string Name, List<string> Items)> rows, List<string> chords, List<string> overrides)
        {
            var sb = new StringBuilder();
            sb.Append(";; ").Append(Loc.T("kasane から書き出した Kanata の設定", "Kanata configuration exported from kasane"))
              .Append(" (").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).Append(")\n");
            if (!string.IsNullOrWhiteSpace(_label)) sb.Append(";; ").Append(Loc.T("キーボード: ", "Keyboard: ")).Append(_label).Append('\n');
            if (_comments.Count > 0)
            {
                sb.Append(";;\n;; ").Append(Loc.T("書き出せなかったもの:", "Not exported:")).Append('\n');
                foreach (var c in _comments) sb.Append(";;   ").Append(c.Replace('\n', ' ')).Append('\n');
            }
            sb.Append('\n');

            sb.Append("(defcfg\n  process-unmapped-keys yes\n");
            if (chords.Count > 0) sb.Append("  concurrent-tap-hold yes\n");
            sb.Append(")\n\n");

            var srcNames = src.Select(sc => KanataKeys.NameOf(sc)!).ToList();
            var widths = new int[srcNames.Count];
            for (int i = 0; i < srcNames.Count; i++)
                widths[i] = Math.Max(srcNames[i].Length, rows.Max(r => r.Items[i].Length));

            void Block(string head, List<string> items)
            {
                sb.Append('(').Append(head).Append('\n');
                const int perLine = 12;
                for (int i = 0; i < items.Count; i += perLine)
                {
                    sb.Append(' ');
                    for (int j = i; j < Math.Min(i + perLine, items.Count); j++) sb.Append(' ').Append(items[j].PadRight(widths[j]));
                    sb.Length = sb.ToString().TrimEnd(' ').Length;
                    sb.Append('\n');
                }
                sb.Append(")\n\n");
            }

            Block("defsrc", srcNames);
            if (_aliases.Count > 0)
            {
                sb.Append("(defalias\n");
                int w = _aliases.Max(a => a.Name.Length);
                foreach (var (name, action) in _aliases) sb.Append("  ").Append(name.PadRight(w)).Append(' ').Append(action).Append('\n');
                sb.Append(")\n\n");
            }
            foreach (var (name, items) in rows) Block("deflayer " + name, items);
            if (chords.Count > 0)
            {
                sb.Append("(defchordsv2\n");
                foreach (var l in chords) sb.Append(l).Append('\n');
                sb.Append(")\n\n");
            }
            if (overrides.Count > 0)
            {
                sb.Append("(defoverrides\n");
                foreach (var l in overrides) sb.Append(l).Append('\n');
                sb.Append(")\n");
            }
            return sb.ToString().TrimEnd('\n') + "\n";
        }
    }
}
