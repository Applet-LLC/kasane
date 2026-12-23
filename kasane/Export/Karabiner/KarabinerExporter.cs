using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Kasane.Import;
using Kasane.Import.Karabiner;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Export.Karabiner;

/// <summary>
/// kasane の1台分の設定（<see cref="PortableKeyboard"/>）を、Karabiner-Elements の complex_modifications のルールファイルにする。
/// 考え方は docs/IMPORT-KARABINER.md。~/.config/karabiner/assets/complex_modifications/ に置いて、Karabiner の画面から有効にする。
/// レイヤーは変数（kasane_layer_n）で表す。Karabiner は上の manipulator が先に当たるので、同時押し → キー置換 → 上のレイヤー →
/// レイヤー0 の順に並べる。
/// </summary>
public static class KarabinerExporter
{
    public static ExportConversion Export(PortableKeyboard kb, MacModifierMap map, string? keyboardLabel = null) => new Writer(kb, map, keyboardLabel).Run();

    public static string Variable(int layer) => $"kasane_layer_{layer}";

    private sealed class Writer
    {
        private readonly PortableKeyboard _kb;
        private readonly MacModifierMap _map;
        private readonly string? _label;
        private readonly ExportConversion _result = new();
        private readonly HashSet<int> _layers;

        public Writer(PortableKeyboard kb, MacModifierMap map, string? label)
        {
            _kb = kb;
            _map = map;
            _label = label;
            _layers = (kb.Layers ?? new()).Select(l => l.Index).ToHashSet();
        }

        private void Say(ConvLevel level, string text) => _result.Lines.Add(new ConvLine(level, null, text));

        public ExportConversion Run()
        {
            var layers = (_kb.Layers ?? new()).OrderByDescending(l => l.Index).ToList();
            if (layers.Count == 0) { Say(ConvLevel.Error, Loc.T("書き出すレイヤーがありません", "There are no layers to export")); return _result; }

            var rules = new JsonArray();
            AddRule(rules, Loc.T("kasane: 同時押し(コンボ)", "kasane: simultaneous keys (combos)"), Combos());
            AddRule(rules, Loc.T("kasane: キー置換", "kasane: key overrides"), Overrides());
            foreach (var layer in layers)
            {
                string name = string.IsNullOrWhiteSpace(layer.Name) ? "" : $" ({layer.Name})";
                AddRule(rules, Loc.T($"kasane: レイヤー{layer.Index}{name}", $"kasane: layer {layer.Index}{name}"), Layer(layer));
            }
            ReportUnsupported();

            string title = "kasane" + (string.IsNullOrWhiteSpace(_label) ? "" : ": " + _label);
            var root = new JsonObject { ["title"] = title, ["rules"] = rules };
            _result.Text = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";
            return _result;
        }

        private static void AddRule(JsonArray rules, string description, JsonArray manipulators)
        {
            if (manipulators.Count == 0) return;
            rules.Add(new JsonObject { ["description"] = description, ["manipulators"] = manipulators });
        }

        // ------------------------------------------------------------------
        // 部品
        // ------------------------------------------------------------------

        private static string KeyLabel(ushort sc) => $"{PortableExporter.ScName(sc)}({KeycodeTable.KeyToken(sc)})";

        private JsonObject? KeyEvent(ushort sc, byte mods)
        {
            if (KarabinerKeys.NameOf(sc, _map) is not var (name, consumer)) return null;
            var ev = new JsonObject { [consumer ? "consumer_key_code" : "key_code"] = name };
            if (mods != 0) ev["modifiers"] = new JsonArray(KarabinerKeys.ModifierNames(mods, _map).Select(m => (JsonNode)JsonValue.Create(m)!).ToArray());
            return ev;
        }

        private JsonObject? From(ushort sc)
        {
            if (KarabinerKeys.NameOf(sc, _map) is not var (name, consumer)) return null;
            return new JsonObject
            {
                [consumer ? "consumer_key_code" : "key_code"] = name,
                ["modifiers"] = new JsonObject { ["optional"] = new JsonArray("any") },
            };
        }

        private static JsonArray SetVar(int layer, int value) =>
            new(new JsonObject { ["set_variable"] = new JsonObject { ["name"] = Variable(layer), ["value"] = value } });

        private static JsonArray LayerCondition(int layer, string type = "variable_if", int value = 1) =>
            new(new JsonObject { ["type"] = type, ["name"] = Variable(layer), ["value"] = value });

        private JsonObject? Parameters(string name, uint ms) => ms == 0 ? null : new JsonObject { [name] = (int)ms };

        /// <summary>キーの列（キーかマクロ）を to のイベントにする。書けなければ null と理由。</summary>
        private JsonArray? KeyEvents(string token, out string? reason, int depth = 0)
        {
            reason = null;
            if (!KeycodeTable.TryResolve(token, out var a, out string? err)) { reason = err; return null; }
            switch (a.Type)
            {
                case ActionType.None:
                    return new JsonArray(new JsonObject { ["key_code"] = "vk_none" });
                case ActionType.Key:
                case ActionType.ModdedKey:
                {
                    var ev = KeyEvent(a.Param2, a.Type == ActionType.ModdedKey ? a.Param1 : (byte)0);
                    if (ev == null) { reason = Loc.T("Karabiner にこのキーの名前がありません", "Karabiner has no name for this key"); return null; }
                    return new JsonArray(ev);
                }
                case ActionType.Macro when depth == 0:
                {
                    var m = _kb.Macros?.FirstOrDefault(x => x.Id == a.Param1 && !x.Disabled);
                    if (m == null || !m.HasContent) { reason = Loc.T($"MACRO({a.Param1}) の中身がありません", $"MACRO({a.Param1}) has no content"); return null; }
                    var arr = new JsonArray();
                    foreach (var k in ProjectService.EffectiveMacroTokens(_kb.TextLayout, _kb.LayoutName, m))
                    {
                        var sub = KeyEvents(k, out reason, depth + 1);
                        if (sub == null) return null;
                        foreach (var e in sub.ToList()) { sub.Remove(e); arr.Add(e); }
                    }
                    return arr;
                }
                default:
                    reason = Loc.T("キーかマクロではありません", "This is not a key or a macro");
                    return null;
            }
        }

        private bool LayerExists(int layer, out string? reason)
        {
            reason = _layers.Contains(layer) ? null : Loc.T($"レイヤー{layer} がありません", $"Layer {layer} does not exist");
            return reason == null;
        }

        /// <summary>
        /// トークンを manipulator にする（from と conditions 以外を埋める）。TG は2つの manipulator になるので、リストで返す。
        /// 書けなければ null と理由。
        /// </summary>
        private List<JsonObject>? Manipulators(string token, List<string> notes, out string? reason)
        {
            reason = null;
            if (!KeycodeTable.TryResolve(token, out var a, out string? err)) { reason = err; return null; }
            var m = new JsonObject { ["type"] = "basic" };
            switch (a.Type)
            {
                case ActionType.None:
                case ActionType.Key:
                case ActionType.ModdedKey:
                case ActionType.Macro:
                {
                    var to = KeyEvents(token, out reason);
                    if (to == null) return null;
                    m["to"] = to;
                    return new() { m };
                }
                case ActionType.Momentary:
                case ActionType.LayerTapToggle:
                case ActionType.OneShotLayer:
                    if (!LayerExists(a.Param1, out reason)) return null;
                    if (a.Type == ActionType.LayerTapToggle) notes.Add(Loc.T("TT の、何回かタップすると固定する動きは書き出しません(押している間だけ)", "The lock-after-several-taps behavior of TT is not exported (only while held)"));
                    if (a.Type == ActionType.OneShotLayer) notes.Add(Loc.T("Karabiner にはワンショットのレイヤーが無いため、押している間だけのレイヤーにしました", "Karabiner has no one-shot layer, so it was made into a layer active only while held"));
                    m["to"] = SetVar(a.Param1, 1);
                    m["to_after_key_up"] = SetVar(a.Param1, 0);
                    return new() { m };
                case ActionType.Toggle:
                {
                    if (!LayerExists(a.Param1, out reason)) return null;
                    var off = new JsonObject { ["type"] = "basic", ["to"] = SetVar(a.Param1, 0), ["conditions"] = LayerCondition(a.Param1) };
                    m["to"] = SetVar(a.Param1, 1);
                    m["conditions"] = LayerCondition(a.Param1, "variable_unless");
                    return new() { off, m };
                }
                case ActionType.Default:
                case ActionType.LayerTo:
                    if (!LayerExists(a.Param1, out reason)) return null;
                    notes.Add(Loc.T($"{(a.Type == ActionType.Default ? "DF" : "TO")} は、変数を1にするだけにしました(ほかのレイヤーは下ろしません)", $"{(a.Type == ActionType.Default ? "DF" : "TO")} was made into just setting the variable to 1 (other layers are not turned off)"));
                    m["to"] = SetVar(a.Param1, 1);
                    return new() { m };
                case ActionType.OneShotMod:
                {
                    var arr = new JsonArray();
                    foreach (var name in KarabinerKeys.ModifierNames(a.Param1, _map))
                        arr.Add(new JsonObject { ["sticky_modifier"] = new JsonObject { [name] = "toggle" } });
                    notes.Add(Loc.T("OSM は sticky_modifier(toggle)にしました", "OSM was made into sticky_modifier (toggle)"));
                    m["to"] = arr;
                    return new() { m };
                }
                case ActionType.ModTap:
                {
                    var hold = KeyEvent(KeycodeTable.ModifierScanCodes[a.Param1 & 7], 0);
                    var tap = KeyEvent(a.Param2, 0);
                    if (hold == null || tap == null) { reason = Loc.T("Karabiner にこのキーの名前がありません", "Karabiner has no name for this key"); return null; }
                    m["to"] = new JsonArray(hold);
                    m["to_if_alone"] = new JsonArray(tap);
                    if (Parameters("basic.to_if_alone_timeout_milliseconds", _kb.Timing?.TapTermMs ?? 0) is { } p) m["parameters"] = p;
                    return new() { m };
                }
                case ActionType.LayerTap:
                {
                    if (!LayerExists(a.Param1, out reason)) return null;
                    var tap = KeyEvent(a.Param2, 0);
                    if (tap == null) { reason = Loc.T("Karabiner にこのキーの名前がありません", "Karabiner has no name for this key"); return null; }
                    m["to"] = SetVar(a.Param1, 1);
                    m["to_after_key_up"] = SetVar(a.Param1, 0);
                    m["to_if_alone"] = new JsonArray(tap);
                    if (Parameters("basic.to_if_alone_timeout_milliseconds", _kb.Timing?.TapTermMs ?? 0) is { } p) m["parameters"] = p;
                    return new() { m };
                }
                case ActionType.TapDance:
                {
                    var td = _kb.TapDances?.FirstOrDefault(x => x.Id == a.Param1 && !x.Disabled);
                    if (td == null || string.IsNullOrEmpty(td.SingleTap)) { reason = Loc.T($"TAPDANCE({a.Param1}) の中身がありません", $"TAPDANCE({a.Param1}) has no content"); return null; }
                    var tap = KeyEvents(td.SingleTap, out reason);
                    if (tap == null) return null;
                    if (!string.IsNullOrEmpty(td.DoubleTap) || !string.IsNullOrEmpty(td.TripleTap))
                        notes.Add(Loc.T("2回・3回のタップは書き出しません(Karabiner に同じ機能がありません)", "Double and triple taps are not exported (Karabiner has no equivalent)"));
                    if (string.IsNullOrEmpty(td.SingleHold)) { m["to"] = tap; return new() { m }; }
                    m["to_if_alone"] = tap;
                    if (KeycodeTable.TryResolve(td.SingleHold, out var h) && h.Type == ActionType.Momentary && _layers.Contains(h.Param1))
                    {
                        m["to"] = SetVar(h.Param1, 1);
                        m["to_after_key_up"] = SetVar(h.Param1, 0);
                    }
                    else
                    {
                        var hold = KeyEvents(td.SingleHold, out reason);
                        if (hold == null) return null;
                        m["to_if_held_down"] = hold;
                        if (Parameters("basic.to_if_held_down_threshold_milliseconds", _kb.Timing?.TapDanceTermMs ?? 0) is { } p) m["parameters"] = p;
                    }
                    return new() { m };
                }
                case ActionType.LayerMod:
                    reason = Loc.T("LM(レイヤーと修飾キーを同時に)は Karabiner に書き出せません", "LM (layer and modifiers at once) cannot be exported to Karabiner");
                    return null;
                case ActionType.Custom:
                    reason = Loc.T("ヘルパー動作(HLP)は Karabiner に書き出せません", "Helper actions (HLP) cannot be exported to Karabiner");
                    return null;
                case ActionType.Mark:
                    reason = Loc.T("マーク(MARK)は Karabiner に書き出せません", "Mark (MARK) cannot be exported to Karabiner");
                    return null;
                default:
                    reason = Loc.T("書き出せない動作です", "This action cannot be exported");
                    return null;
            }
        }

        // ------------------------------------------------------------------
        // レイヤー・コンボ・キー置換
        // ------------------------------------------------------------------

        private JsonArray Layer(PortableLayer layer)
        {
            var list = new JsonArray();
            foreach (var (scName, token) in layer.Keys.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (token == "KC_TRNS" || !KeycodeTable.TryParseRawScanCode(scName, out var sc)) continue;
                if (layer.Index == 0 && token == KeycodeTable.KeyToken(sc)) continue;
                string where = Loc.T($"レイヤー{layer.Index} {KeyLabel(sc)}", $"Layer {layer.Index} {KeyLabel(sc)}");
                if (From(sc) == null) { Say(ConvLevel.Skipped, Loc.T($"{where}: Karabiner にこのキーの名前がないため書き出しません", $"{where}: not exported because Karabiner has no name for this key")); continue; }
                var notes = new List<string>();
                var ms = Manipulators(token, notes, out string? reason);
                if (ms == null) { Say(ConvLevel.Skipped, $"{where}: {token} — {reason}"); continue; }
                foreach (var m in ms)
                {
                    m["from"] = From(sc);
                    if (layer.Index > 0)
                    {
                        // TG の条件（その変数自身）があるときは、レイヤーの条件を前に足す
                        var conds = LayerCondition(layer.Index);
                        if (m["conditions"] is JsonArray own) foreach (var c in own.ToList()) { own.Remove(c); conds.Add(c); }
                        m["conditions"] = conds;
                    }
                    list.Add(Order(m));
                }
                Say(notes.Count > 0 ? ConvLevel.Approximated : ConvLevel.Converted, $"{where}: {token}" + (notes.Count > 0 ? " — " + string.Join(" / ", notes.Distinct()) : ""));
            }
            return list;
        }

        /// <summary>読みやすいように、type・from・to … の順に並べ直す。</summary>
        private static JsonObject Order(JsonObject m)
        {
            string[] order = { "type", "from", "to", "to_if_alone", "to_if_held_down", "to_after_key_up", "conditions", "parameters" };
            var o = new JsonObject();
            foreach (var key in order.Where(k => m.ContainsKey(k)))
            {
                var v = m[key];
                m.Remove(key);
                o[key] = v;
            }
            return o;
        }

        private JsonArray Combos()
        {
            var list = new JsonArray();
            foreach (var c in _kb.Combos ?? new())
            {
                string label = Loc.T($"コンボ{c.Id}", $"Combo {c.Id}");
                if (c.Disabled) { Say(ConvLevel.Info, Loc.T($"{label}: 無効にしてあるため書き出しません", $"{label}: not exported because it is disabled")); continue; }
                if (!KeycodeTable.TryParseRawScanCode(c.Key1, out var k1) || !KeycodeTable.TryParseRawScanCode(c.Key2, out var k2)
                    || KarabinerKeys.NameOf(k1, _map) is not var (n1, _) || KarabinerKeys.NameOf(k2, _map) is not var (n2, _))
                {
                    Say(ConvLevel.Skipped, Loc.T($"{label}: メンバーのキーに Karabiner の名前がありません", $"{label}: a member key has no Karabiner name"));
                    continue;
                }
                var to = KeyEvents(c.Output, out string? reason);
                if (to == null) { Say(ConvLevel.Skipped, $"{label}: {c.Output} — {reason}"); continue; }
                var m = new JsonObject
                {
                    ["type"] = "basic",
                    ["from"] = new JsonObject
                    {
                        ["simultaneous"] = new JsonArray(new JsonObject { ["key_code"] = n1 }, new JsonObject { ["key_code"] = n2 }),
                        ["modifiers"] = new JsonObject { ["optional"] = new JsonArray("any") },
                    },
                    ["to"] = to,
                };
                if (Parameters("basic.simultaneous_threshold_milliseconds", _kb.Timing?.ComboTermMs ?? 0) is { } p) m["parameters"] = p;
                list.Add(m);
                Say(ConvLevel.Converted, $"{label}: {n1}+{n2} → {c.Output}");
            }
            return list;
        }

        private JsonArray Overrides()
        {
            var list = new JsonArray();
            var layer0 = _kb.Layers?.FirstOrDefault(l => l.Index == 0);
            foreach (var o in _kb.KeyOverrides ?? new())
            {
                string label = Loc.T($"キー置換{o.Id}", $"Key override {o.Id}");
                if (o.Disabled) { Say(ConvLevel.Info, Loc.T($"{label}: 無効にしてあるため書き出しません", $"{label}: not exported because it is disabled")); continue; }
                if (!KeycodeTable.TryParseModMask(o.Mods, out var mods) || !KeycodeTable.TryResolve(o.Key, out var key) || key.Type != ActionType.Key
                    || KarabinerKeys.NameOf(key.Param2, _map) is not var (keyName, consumer))
                {
                    Say(ConvLevel.Skipped, Loc.T($"{label}: 条件({o.Mods} + {o.Key})を Karabiner の書き方にできません", $"{label}: the condition ({o.Mods} + {o.Key}) cannot be written for Karabiner"));
                    continue;
                }
                var to = KeyEvents(o.Replacement, out string? reason);
                if (to == null) { Say(ConvLevel.Skipped, $"{label}: {o.Replacement} — {reason}"); continue; }
                var notes = new List<string>();
                // kasane のキー置換の条件は、レイヤーで置き換えたあとのキー。Karabiner の from は物理キーなので、置き換えてあるキーなら知らせる
                // （物理キーで比べるキー置換は、そのまま当てはまる）。
                if (!o.Physical && layer0 != null && layer0.Keys.Any(kv => kv.Value == o.Key && kv.Key != PortableExporter.ScName(key.Param2)))
                    notes.Add(Loc.T("kasane では、レイヤーで置き換えたあとのキーが条件です。Karabiner では物理キーが条件になります", "In kasane, the condition is the key after layer remapping. In Karabiner, the condition is the physical key"));
                var m = new JsonObject
                {
                    ["type"] = "basic",
                    ["from"] = new JsonObject
                    {
                        [consumer ? "consumer_key_code" : "key_code"] = keyName,
                        ["modifiers"] = new JsonObject { ["mandatory"] = new JsonArray(MandatoryNames(mods).Select(n => (JsonNode)JsonValue.Create(n)!).ToArray()) },
                    },
                    ["to"] = to,
                };
                if (o.Layers is { Count: > 0 })
                {
                    var valid = o.Layers.Where(_layers.Contains).ToList();
                    if (valid.Count > 1) notes.Add(Loc.T("効くレイヤーが2つ以上あるため、最初のレイヤーだけを条件にしました", "Because it works on two or more layers, only the first layer was used as the condition"));
                    if (valid.Count > 0) m["conditions"] = LayerCondition(valid[0]);
                }
                list.Add(m);
                Say(notes.Count > 0 ? ConvLevel.Approximated : ConvLevel.Converted, $"{label}: {o.Mods}+{o.Key} → {o.Replacement}" + (notes.Count > 0 ? " — " + string.Join(" / ", notes) : ""));
            }
            return list;
        }

        /// <summary>キー置換の条件の修飾キー（左右は区別しない）→ Karabiner の名前（command / control / option / shift）。</summary>
        private List<string> MandatoryNames(byte mask)
        {
            if (_map == MacModifierMap.CommandToCtrl) mask = KarabinerKeys.SwapMask(mask);
            var names = new List<string>();
            if ((mask & 0x11) != 0) names.Add("control");
            if ((mask & 0x22) != 0) names.Add("shift");
            if ((mask & 0x44) != 0) names.Add("option");
            if ((mask & 0x88) != 0) names.Add("command");
            return names;
        }

        private void ReportUnsupported()
        {
            var h = _kb.Helper;
            if (h != null && h.AppLayerRules.Count > 0) Say(ConvLevel.Skipped, Loc.T($"アプリ別レイヤーの規則({h.AppLayerRules.Count}件)は Karabiner に書き出せません(Windows のアプリを Mac のアプリに読み替えられません)", $"Per-app layer rules ({h.AppLayerRules.Count}) cannot be exported to Karabiner (Windows apps cannot be mapped to Mac apps)"));
            if (h != null && h.Triggers.Count > 0) Say(ConvLevel.Skipped, Loc.T($"ヘルパーのトリガー({h.Triggers.Count}件)は Karabiner に書き出せません", $"Helper triggers ({h.Triggers.Count}) cannot be exported to Karabiner"));
            if (h?.ImeLayers != null && h.ImeLayers.IsActive) Say(ConvLevel.Skipped, Loc.T("IME とレイヤーの連動は Karabiner に書き出せません", "The IME / layer link cannot be exported to Karabiner"));
            if (_kb.Debounces?.Any(d => !d.Disabled) == true) Say(ConvLevel.Skipped, Loc.T("チャタリング防止は Karabiner に書き出せません", "Debounce entries cannot be exported to Karabiner"));
            if (_kb.Nicola != null) Say(ConvLevel.Skipped, Loc.T("NICOLA(親指シフト)の設定は Karabiner に書き出せません", "NICOLA (thumb shift) settings cannot be exported to Karabiner"));
            if (_kb.KanaLayout != null) Say(ConvLevel.Skipped, Loc.T("かな配列は Karabiner に書き出せません", "Kana layouts cannot be exported to Karabiner"));
        }
    }
}
