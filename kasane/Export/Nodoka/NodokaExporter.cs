using System.Text;
using Kasane.Import;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Export.Nodoka;

/// <summary>
/// kasane の1台分の設定（<see cref="PortableKeyboard"/>）を、のどか（nodoka4）の設定（.nodoka）にする。
/// 取り込み（<see cref="Kasane.Import.Nodoka.NodokaConverter"/>）の逆向きで、考え方は docs/IMPORT-NODOKA.md。
/// 使うキーの def key と def mod を自分で書くので、書き出したファイルだけで読める。
/// レイヤーは、呼び出し方で書き分ける: MO / LT で呼ぶものは M0〜M9、TG で呼ぶものは L0〜LF、OSL で呼ぶものは keymap（&amp;Prefix）、
/// アプリ別レイヤーの規則に使うものは window。書き出せないものは報告し、ファイルにもコメントで残す。
/// </summary>
public static class NodokaExporter
{
    public static ExportConversion Export(PortableKeyboard kb, string? keyboardLabel = null) => new Writer(kb, keyboardLabel).Run();

    private enum Kind { None, Global, M, L, Prefix, Window }

    private sealed record WindowDef(string Name, string? Class, string? Title, bool Or, int Order);

    private sealed class LayerInfo
    {
        public required PortableLayer Layer { get; init; }
        public Kind Kind { get; set; }
        /// <summary>M / L のときの番号。</summary>
        public int Slot { get; set; }
        /// <summary>Prefix のときの keymap の名前。</summary>
        public string Name { get; set; } = "";
        public List<WindowDef> Windows { get; } = new();
        public List<string> Lines { get; } = new();
        /// <summary>この層の割り当てを、Global に書くときの左辺の前置き（M0- / L3- ）。</summary>
        public string Ctx => Kind switch { Kind.M => $"M{Slot}-", Kind.L => $"L{Slot:X}-", _ => "" };
    }

    private sealed class Writer
    {
        private readonly PortableKeyboard _kb;
        private readonly string? _label;
        private readonly ExportConversion _result = new();
        private readonly List<string> _comments = new();
        private readonly SortedSet<ushort> _usedKeys = new(Comparer<ushort>.Create((a, b) => SortKey(a).CompareTo(SortKey(b))));
        private readonly Dictionary<int, LayerInfo> _info = new();
        private readonly HashSet<string> _noted = new();

        private readonly List<string> _subst = new();
        private readonly List<string> _keys = new();
        private readonly List<string> _ctxKeys = new();
        private readonly List<string> _mods = new();
        private readonly List<string> _rules = new();
        private readonly List<string> _overrides = new();
        private readonly List<string> _triggers = new();
        private readonly List<string> _options = new();

        public Writer(PortableKeyboard kb, string? label)
        {
            _kb = kb;
            _label = label;
        }

        private void Say(ConvLevel level, string text) => _result.Lines.Add(new ConvLine(level, null, text));

        private void Skip(string text)
        {
            Say(ConvLevel.Skipped, text);
            _comments.Add(text);
        }

        /// <summary>同じ近似の注意は、報告に1回だけ出す。</summary>
        private void NoteOnce(string text)
        {
            if (_noted.Add(text)) Say(ConvLevel.Approximated, text);
        }

        private static int SortKey(ushort sc) => ((sc & 0xFF) << 8) | (sc >> 8);

        private static string KeyLabel(ushort sc) => $"{PortableExporter.ScName(sc)}({KeycodeTable.KeyToken(sc)})";

        private string KeyName(ushort sc)
        {
            _usedKeys.Add(sc);
            return NodokaKeyNames.NameOf(sc);
        }

        // ------------------------------------------------------------------
        // 全体
        // ------------------------------------------------------------------

        public ExportConversion Run()
        {
            var layers = (_kb.Layers ?? new List<PortableLayer>()).OrderBy(l => l.Index).ToList();
            if (layers.Count == 0)
            {
                Say(ConvLevel.Error, Loc.T("書き出すレイヤーがありません", "There are no layers to export"));
                return _result;
            }
            foreach (var l in layers) _info[l.Index] = new LayerInfo { Layer = l, Kind = l.Index == 0 ? Kind.Global : Kind.None };
            if (!_info.ContainsKey(0))
            {
                Say(ConvLevel.Error, Loc.T("レイヤー0 がありません", "Layer 0 does not exist"));
                return _result;
            }

            ClassifyLayers();

            foreach (var layer in layers) WriteLayer(_info[layer.Index]);
            WriteCombos();
            ReportDisabledTapDances();
            WriteOverrides();
            WriteTriggers();
            WriteTiming();
            ReportUnsupported();

            _result.Text = Compose();
            return _result;
        }

        // ------------------------------------------------------------------
        // レイヤーの種類
        // ------------------------------------------------------------------

        private void ClassifyLayers()
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Global" };

            // アプリ別レイヤーの規則 → window
            var rules = _kb.Helper?.AppLayerRules ?? new List<AppLayerRule>();
            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                string label = Loc.T($"アプリ別レイヤーの規則「{rule.Name ?? (i + 1).ToString()}」", $"Per-app layer rule \"{rule.Name ?? (i + 1).ToString()}\"");
                if (!rule.Enabled) { Say(ConvLevel.Info, Loc.T($"{label}: 無効にしてあるため書き出しません", $"{label}: not exported because it is disabled")); continue; }
                if (rule.Default || rule.MapOff) { Skip(Loc.T($"{label}: 「どれにも一致しないとき」「リマップをOFF」の指定は、のどかに書き出せません", $"{label}: \"when nothing else matches\" and \"turn the remap OFF\" cannot be exported to Nodoka")); continue; }
                if (rule.Layers.Count != 1 || rule.Layers[0] <= 0 || !_info.TryGetValue(rule.Layers[0], out var target))
                {
                    Skip(Loc.T($"{label}: 立てるレイヤーが1つのレイヤー1以降でないため、書き出しません", $"{label}: not exported because it does not set exactly one layer numbered 1 or later"));
                    continue;
                }
                var m = rule.Match;
                if (!string.IsNullOrEmpty(m.Exe) || !string.IsNullOrEmpty(m.PathRegex))
                {
                    Skip(Loc.T($"{label}: プログラム名・パスでの照合は、のどかの window に書けません(クラス名とタイトルだけです)", $"{label}: matching by program name or path cannot be written as a Nodoka window (only class name and title)"));
                    continue;
                }
                // 条件を落として書き出すと、元より広く効く規則になるので、書けない条件があれば規則ごと飛ばす。
                if (m.HasInputLocales || m.Selection != null || !string.IsNullOrEmpty(m.FocusClass))
                {
                    Skip(Loc.T($"{label}: 入力言語・テキストの選択・FocusClass での照合は、のどかの window に書けません", $"{label}: matching by input language, text selection or FocusClass cannot be written as a Nodoka window"));
                    continue;
                }
                string? cls = !string.IsNullOrEmpty(m.NodokaClass) ? m.NodokaClass : !string.IsNullOrEmpty(m.Class) ? "^" + System.Text.RegularExpressions.Regex.Escape(m.Class) + "$" : null;
                string? title = !string.IsNullOrEmpty(m.NodokaTitle) ? m.NodokaTitle : !string.IsNullOrEmpty(m.TitleRegex) ? m.TitleRegex : null;
                if (cls == null && title == null) { Skip(Loc.T($"{label}: 照合の条件が空のため、書き出しません", $"{label}: not exported because the match condition is empty")); continue; }
                bool or = m.NodokaOr && cls != null && title != null;
                string name = Unique(taken, Identifier(rule.Name) ?? Identifier(target.Layer.Name) ?? $"Window{target.Layer.Index}");
                target.Kind = Kind.Window;
                target.Windows.Add(new WindowDef(name, cls, title, or, i));
                Say(ConvLevel.Converted, Loc.T($"{label} → window {name}(レイヤー{target.Layer.Index})", $"{label} → window {name} (layer {target.Layer.Index})"));
            }

            // 呼び方（MO / LT は、レイヤー0 のキーだけ書き出せる）
            var mRefs = new HashSet<int>();
            var tRefs = new HashSet<int>();
            var pRefs = new HashSet<int>();
            foreach (var info in _info.Values)
                foreach (var (_, token) in info.Layer.Keys)
                {
                    if (!KeycodeTable.TryResolve(token, out var a)) continue;
                    switch (a.Type)
                    {
                        case ActionType.Momentary or ActionType.LayerTap or ActionType.LayerTapToggle when info.Layer.Index == 0: mRefs.Add(a.Param1); break;
                        case ActionType.Toggle: tRefs.Add(a.Param1); break;
                        case ActionType.OneShotLayer: pRefs.Add(a.Param1); break;
                    }
                }

            int mCount = 0, lCount = 0;
            foreach (var info in _info.Values.Where(i => i.Layer.Index > 0).OrderBy(i => i.Layer.Index))
            {
                int n = info.Layer.Index;
                if (info.Kind == Kind.Window) continue;
                if (mRefs.Contains(n))
                {
                    if (mCount >= 10) { Skip(Loc.T($"レイヤー{n}: M0〜M9 が足りないため書き出しません(のどかの修飾キーは10個まで)", $"Layer {n}: not exported because M0 to M9 ran out (Nodoka has 10 such modifiers)")); continue; }
                    info.Kind = Kind.M; info.Slot = mCount++;
                }
                else if (tRefs.Contains(n))
                {
                    if (lCount >= 16) { Skip(Loc.T($"レイヤー{n}: L0〜LF が足りないため書き出しません", $"Layer {n}: not exported because L0 to LF ran out")); continue; }
                    info.Kind = Kind.L; info.Slot = lCount++;
                }
                else if (pRefs.Contains(n))
                {
                    info.Kind = Kind.Prefix;
                    info.Name = Unique(taken, Identifier(info.Layer.Name) ?? $"Layer{n}");
                }
            }
        }

        private static string Unique(HashSet<string> taken, string name)
        {
            string r = name;
            for (int i = 2; !taken.Add(r); i++) r = $"{name}{i}";
            return r;
        }

        /// <summary>のどかの名前に使える形（英数字と _）にする。使える文字が残らなければ null。先頭は英字にする。</summary>
        private static string? Identifier(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var sb = new StringBuilder();
            foreach (char ch in s.Trim())
                sb.Append(ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' ? ch : '_');
            string r = sb.ToString().Trim('_');
            if (r.Length == 0) return null;
            return char.IsLetter(r[0]) ? r : "L" + r;
        }

        // ------------------------------------------------------------------
        // 文字・名前の書き方
        // ------------------------------------------------------------------

        private static string Str(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.Append('"').ToString();
        }

        private static string Rx(string s)
        {
            var sb = new StringBuilder("/");
            foreach (char c in s)
            {
                if (c == '\\') sb.Append("\\\\");
                else if (c == '/') sb.Append("\\/");
                else sb.Append(c);
            }
            return sb.Append('/').ToString();
        }

        /// <summary>修飾子のマスク（C S A 右の同じ組を1つにまとめる）→ "C-S-"。</summary>
        private string Prefixes(byte mask)
        {
            var sb = new StringBuilder();
            string[] names = { "C-", "S-", "A-", "W-" };
            for (int i = 0; i < 4; i++)
                if ((mask & (0x01 << i)) != 0 || (mask & (0x10 << i)) != 0) sb.Append(names[i]);
            if ((mask & 0xF0) != 0) NoteOnce(Loc.T("右側の修飾キー(RCTL・RSFT・RALT・RGUI)は、のどかでは左右の区別をしない書き方(C- S- A- W-)にしました", "The right-hand modifiers (RCTL, RSFT, RALT, RGUI) were written in Nodoka's form that does not tell left from right (C- S- A- W-)"));
            return sb.ToString();
        }

        /// <summary>キー（修飾キーつきも）をのどかの書き方にする。キーでなければ null。</summary>
        private string? KeyItem(string token)
        {
            if (!KeycodeTable.TryResolve(token, out var a)) return null;
            if (a.Type == ActionType.Key) return KeyName(a.Param2);
            if (a.Type == ActionType.ModdedKey) return Prefixes(a.Param1) + KeyName(a.Param2);
            return null;
        }

        private static bool IsModifierKey(ushort sc) => Array.IndexOf(KeycodeTable.ModifierScanCodes, sc) >= 0;

        // ------------------------------------------------------------------
        // 右辺
        // ------------------------------------------------------------------

        private LayerInfo? Target(int layer, out string? reason)
        {
            reason = null;
            if (_info.TryGetValue(layer, out var t)) return t;
            reason = Loc.T($"レイヤー{layer} がありません", $"Layer {layer} does not exist");
            return null;
        }

        /// <summary>kasane のトークンを、のどかの右辺（キーシーケンス）にする。書き出せなければ null と理由。</summary>
        private string? Rhs(string token, List<string> notes, out string? reason)
        {
            reason = null;
            if (!KeycodeTable.TryResolve(token, out var a, out string? err)) { reason = err; return null; }
            switch (a.Type)
            {
                case ActionType.None: return "&Ignore";
                case ActionType.Key: return "*" + KeyName(a.Param2);
                case ActionType.ModdedKey: return Prefixes(a.Param1) + KeyName(a.Param2);
                case ActionType.Macro:
                {
                    var m = _kb.Macros?.FirstOrDefault(x => x.Id == a.Param1 && !x.Disabled);
                    if (m == null || !m.HasContent) { reason = Loc.T($"MACRO({a.Param1}) の中身がありません", $"MACRO({a.Param1}) has no content"); return null; }
                    var parts = new List<string>();
                    foreach (var k in ProjectService.EffectiveMacroTokens(_kb.TextLayout, _kb.LayoutName, m))
                    {
                        var p = KeyItem(k);
                        if (p == null) { reason = Loc.T("マクロの中にキー以外があります", "The macro contains something other than keys"); return null; }
                        parts.Add(p);
                    }
                    notes.Add(Loc.T("マクロの待ち時間は書き出しません", "Waits inside macros are not exported"));
                    return string.Join(" ", parts);
                }
                case ActionType.Custom:
                {
                    var h = _kb.Helper?.Actions.FirstOrDefault(x => x.Id == a.Param2);
                    if (h == null) { reason = Loc.T($"HLP({a.Param2}) の中身がありません", $"HLP({a.Param2}) has no content"); return null; }
                    return HelperRhs(h.Action, notes, out reason);
                }
                case ActionType.Toggle:
                {
                    var t = Target(a.Param1, out reason);
                    if (t == null) return null;
                    if (t.Kind != Kind.L) { reason = Loc.T($"レイヤー{a.Param1} は、TG 以外の呼び方をするレイヤーとして書き出したため、TG で切り替えられません", $"Layer {a.Param1} was exported as a layer called in another way than TG, so TG cannot switch it"); return null; }
                    return $"&Toggle(Lock{t.Slot:X})";
                }
                case ActionType.OneShotLayer:
                {
                    var t = Target(a.Param1, out reason);
                    if (t == null) return null;
                    if (t.Kind != Kind.Prefix) { reason = Loc.T($"レイヤー{a.Param1} は、OSL 以外の呼び方をするレイヤーとして書き出したため、OSL で呼べません", $"Layer {a.Param1} was exported as a layer called in another way than OSL, so OSL cannot call it"); return null; }
                    notes.Add(Loc.T("OSL は、&Prefix(次の1キーだけ別のキーマップで解釈)にしました", "OSL was made into &Prefix (interprets only the next key in another keymap)"));
                    return $"&Prefix({t.Name})";
                }
                case ActionType.OneShotMod:
                    notes.Add(Loc.T("OSM は、&EditNextModifier(次のキーに修飾キーを付ける)にしました", "OSM was made into &EditNextModifier (adds a modifier to the next key)"));
                    return $"&EditNextModifier({Prefixes(a.Param1)})";
                case ActionType.Momentary or ActionType.LayerTap or ActionType.LayerTapToggle or ActionType.ModTap or ActionType.TapDance:
                    reason = Loc.T("レイヤー0 のキーだけに書き出せます(のどかでは、修飾キーの割り当て・taphold・tapdance をレイヤーごとに変えられません)", "Can be exported only on layer 0 keys (in Nodoka, modifier assignments, taphold and tapdance cannot vary by layer)");
                    return null;
                case ActionType.Mark:
                    reason = Loc.T("マーク(MARK)はのどかに書き出せません", "Mark (MARK) cannot be exported to Nodoka");
                    return null;
                case ActionType.LayerTo or ActionType.Default or ActionType.LayerMod:
                    reason = Loc.T("のどかに同じ動作がないため、書き出せません", "Nodoka has no equivalent action, so it cannot be exported");
                    return null;
                default:
                    reason = Loc.T("書き出せない動作です", "This action cannot be exported");
                    return null;
            }
        }

        private static readonly Dictionary<string, string> MouseNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Left"] = "LBUTTON", ["Right"] = "RBUTTON", ["Middle"] = "MBUTTON", ["X1"] = "XBUTTON1", ["X2"] = "XBUTTON2",
        };

        /// <summary>ヘルパー動作を、のどかの関数（&amp;ShellExecute・&amp;SendText など）にする。</summary>
        private string? HelperRhs(HelperActionBody body, List<string> notes, out string? reason)
        {
            reason = null;
            switch (body.Type)
            {
                case HelperActionBody.Launch or HelperActionBody.Open:
                    if (string.IsNullOrEmpty(body.Path)) { reason = Loc.T("起動するものが空です", "Nothing to launch is specified"); return null; }
                    notes.Add(Loc.T("起動は &ShellExecute にしました(昇格・待ちの指定は書き出しません)", "Launching was made into &ShellExecute (elevation and waiting settings are not exported)"));
                    return $"&ShellExecute(\"open\", {Str(body.Path)}, {Str(body.Args ?? "")}, {Str(body.WorkDir ?? "")})";
                case HelperActionBody.TextInput:
                    if (string.IsNullOrEmpty(body.Text)) { reason = Loc.T("入力する文字が空です", "The text to type is empty"); return null; }
                    return $"&SendText({Str(body.Text)})";
                case HelperActionBody.Sequence:
                {
                    var items = new List<string>();
                    foreach (var s in body.Steps ?? new List<HelperStep>())
                    {
                        string? item = Step(s, out reason);
                        if (item == null) return null;
                        items.Add(item);
                    }
                    if (items.Count == 0) { reason = Loc.T("手順が空です", "The sequence is empty"); return null; }
                    if (body.ReleaseSteps is { Count: > 0 }) notes.Add(Loc.T("キーを離したときの手順は書き出しません", "The steps for when the key is released are not exported"));
                    return string.Join(" ", items);
                }
                default:
                    reason = Loc.T($"ヘルパー動作の種類 {body.Type} は、のどかに書き出せません", $"The helper action type {body.Type} cannot be exported to Nodoka");
                    return null;
            }
        }

        private string? Step(HelperStep s, out string? reason)
        {
            reason = null;
            if (s.Key != null)
            {
                var k = KeyItem(s.Key);
                if (k == null) reason = Loc.T($"手順のキー {s.Key} を書き出せません", $"Cannot export the step key {s.Key}");
                return k;
            }
            if (s.Text != null) return $"&SendText({Str(s.Text)})";
            if (s.DelayMs is int ms) return $"&Wait({Math.Clamp(ms, 0, 10000)})";
            if (s.Mouse != null && MouseNames.TryGetValue(s.Mouse, out string? button))
            {
                string pre = string.Equals(s.MouseAction, "Down", StringComparison.OrdinalIgnoreCase) ? "D-" : string.Equals(s.MouseAction, "Up", StringComparison.OrdinalIgnoreCase) ? "U-" : "";
                return $"&VK({pre}{button})";
            }
            if ((s.MoveX != null || s.MoveY != null) && !s.Absolute) return $"&MouseMove({s.MoveX ?? 0}, {s.MoveY ?? 0})";
            if (s.Wheel is int w) return $"&MouseWheel({w})";
            reason = Loc.T("手順に、のどかに書き出せない動作(キーの押し下げ・離し、IME、絶対位置のマウスなど)があります", "The sequence has a step that cannot be exported to Nodoka (key down/up, IME, absolute mouse position, etc.)");
            return null;
        }

        // ------------------------------------------------------------------
        // レイヤーのキー
        // ------------------------------------------------------------------

        private void WriteLayer(LayerInfo li)
        {
            int idx = li.Layer.Index;
            var entries = new List<(ushort Sc, string Token)>();
            foreach (var (scName, token) in li.Layer.Keys)
            {
                if (!KeycodeTable.TryParseRawScanCode(scName, out var sc)) continue;
                if (token == "KC_TRNS") continue;
                if (idx == 0 && token == KeycodeTable.KeyToken(sc)) continue;
                entries.Add((sc, token));
            }
            entries.Sort((x, y) => SortKey(x.Sc).CompareTo(SortKey(y.Sc)));

            if (li.Kind == Kind.None && entries.Count > 0)
            {
                Skip(Loc.T($"レイヤー{idx}: MO・LT・TG・OSL・アプリ別レイヤーのどれからも呼ばれていないため、書き出しません({entries.Count}件の割り当て)", $"Layer {idx}: not exported because no MO, LT, TG, OSL or per-app layer rule calls it ({entries.Count} assignments)"));
                return;
            }

            foreach (var (sc, token) in entries)
            {
                string where = Loc.T($"レイヤー{idx} {KeyLabel(sc)}", $"Layer {idx} {KeyLabel(sc)}");
                if (idx == 0 && WriteLayer0Special(sc, token, where)) continue;

                var notes = new List<string>();
                string? rhs = Rhs(token, notes, out string? reason);
                if (rhs == null) { Skip($"{where}: {token} — {reason}"); continue; }
                string name = KeyName(sc);
                string line;
                if (idx == 0)
                {
                    // 出力が修飾キーのときは、のどかの def subst（最初に置き換える）にする。修飾キーの状態が、のどかの中でも変わる。
                    if (KeycodeTable.TryResolve(token, out var a) && a.Type == ActionType.Key && IsModifierKey(a.Param2))
                    {
                        _subst.Add($"def subst *{name} = *{KeyName(a.Param2)}");
                        Say(ConvLevel.Converted, $"{where}: {token} → def subst {name}");
                        continue;
                    }
                    line = $"key *{name} = {rhs}";
                    _keys.Add(line);
                }
                else if (li.Kind is Kind.M or Kind.L)
                {
                    line = $"key {li.Ctx}*{name} = {rhs}";
                    _ctxKeys.Add(line);
                }
                else
                {
                    line = $"key *{name} = {rhs}";
                    li.Lines.Add(line);
                }
                Say(notes.Count > 0 ? ConvLevel.Approximated : ConvLevel.Converted, $"{where}: {token} → {rhs}" + (notes.Count > 0 ? " — " + string.Join(" / ", notes.Distinct()) : ""));
            }

            if (li.Kind == Kind.M)
                Say(ConvLevel.Info, Loc.T($"レイヤー{idx} → M{li.Slot}-", $"Layer {idx} → M{li.Slot}-"));
            else if (li.Kind == Kind.L)
                Say(ConvLevel.Info, Loc.T($"レイヤー{idx} → L{li.Slot:X}-", $"Layer {idx} → L{li.Slot:X}-"));
            else if (li.Kind == Kind.Prefix)
                Say(ConvLevel.Info, Loc.T($"レイヤー{idx} → keymap {li.Name}", $"Layer {idx} → keymap {li.Name}"));
        }

        /// <summary>レイヤー0 の、のどかでは別の書き方になるもの（MO・LT・MT・タップダンス）。書いたら true。</summary>
        private bool WriteLayer0Special(ushort sc, string token, string where)
        {
            if (!KeycodeTable.TryResolve(token, out var a, out string? err)) { Skip($"{where}: {token} — {err}"); return true; }
            string name = KeyName(sc);
            switch (a.Type)
            {
                case ActionType.Momentary or ActionType.LayerTapToggle:
                {
                    var t = Target(a.Param1, out string? reason);
                    if (t == null) { Skip($"{where}: {token} — {reason}"); return true; }
                    if (t.Kind != Kind.M) { Skip($"{where}: {token} — " + Loc.T($"レイヤー{a.Param1} は MO・LT 以外の呼び方をするレイヤーとして書き出したため、書き出せません", $"not exported because layer {a.Param1} was exported as a layer called in another way than MO / LT")); return true; }
                    _mods.Add($"mod M{t.Slot} = !{name}");
                    if (a.Type == ActionType.LayerTapToggle)
                        Say(ConvLevel.Approximated, $"{where}: {token} → mod M{t.Slot} — " + Loc.T("TT の、何回かタップすると固定する動きは書き出しません(押している間だけ)", "The lock-after-several-taps behavior of TT is not exported (only while held)"));
                    else
                        Say(ConvLevel.Converted, $"{where}: {token} → mod M{t.Slot} = !{name}");
                    return true;
                }
                case ActionType.LayerTap:
                {
                    var t = Target(a.Param1, out string? reason);
                    if (t == null) { Skip($"{where}: {token} — {reason}"); return true; }
                    if (t.Kind != Kind.M) { Skip($"{where}: {token} — " + Loc.T($"レイヤー{a.Param1} は MO・LT 以外の呼び方をするレイヤーとして書き出したため、書き出せません", $"not exported because layer {a.Param1} was exported as a layer called in another way than MO / LT")); return true; }
                    if (a.Param2 != sc) _keys.Add($"key *{name} = *{KeyName(a.Param2)}");
                    _mods.Add($"mod M{t.Slot} = !!{name}");
                    Say(ConvLevel.Converted, $"{where}: {token} → mod M{t.Slot} = !!{name}");
                    return true;
                }
                case ActionType.ModTap:
                {
                    ushort hold = KeycodeTable.ModifierScanCodes[a.Param1 & 7];
                    _rules.Add($"taphold {name} tap={KeyName(a.Param2)} hold={KeyName(hold)}");
                    Say(ConvLevel.Converted, $"{where}: {token} → taphold {name}");
                    return true;
                }
                case ActionType.TapDance:
                    WriteTapDance(sc, name, a.Param1, token, where);
                    return true;
            }
            return false;
        }

        private void WriteTapDance(ushort sc, string name, int id, string token, string where)
        {
            var td = _kb.TapDances?.FirstOrDefault(x => x.Id == id && !x.Disabled);
            if (td == null) { Skip($"{where}: {token} — " + Loc.T($"TAPDANCE({id}) の中身がありません", $"TAPDANCE({id}) has no content")); return; }
            string? Sub(string s, out bool bad)
            {
                bad = false;
                if (string.IsNullOrEmpty(s)) return null;
                var k = KeyItem(s);
                if (k == null) bad = true;
                return k;
            }
            var tap = Sub(td.SingleTap, out bool b1);
            var hold = Sub(td.SingleHold, out bool b2);
            var dbl = Sub(td.DoubleTap, out bool b3);
            var tpl = Sub(td.TripleTap, out bool b4);
            if (b1 || b2 || b3 || b4) { Skip($"{where}: {token} — " + Loc.T("タップダンスの中に、キー以外の動作があります", "The tap dance contains an action other than keys")); return; }
            if (tap == null) { Skip($"{where}: {token} — " + Loc.T("1回タップの動作がありません", "There is no single-tap action")); return; }
            if (dbl == null && tpl == null)
            {
                if (hold == null) { _keys.Add($"key *{name} = {tap}"); Say(ConvLevel.Converted, $"{where}: {token} → key {name}"); return; }
                _rules.Add($"taphold {name} tap={tap} hold={hold}");
                Say(ConvLevel.Converted, $"{where}: {token} → taphold {name}");
                return;
            }
            var sb = new StringBuilder($"tapdance {name} tap1={tap} tap2={dbl ?? tap}");
            if (tpl != null) sb.Append($" tap3={tpl}");
            _rules.Add(sb.ToString());
            if (hold != null)
                Say(ConvLevel.Approximated, $"{where}: {token} → tapdance {name} — " + Loc.T("2回以上のタップがあるため、1回ホールドの動作は書き出しません", "Because there are double/triple taps, the single-hold action is not exported"));
            else
                Say(ConvLevel.Converted, $"{where}: {token} → tapdance {name}");
        }

        // タップダンスは、キーに置いたときに書き出す。無効にしてあるものだけ、ここで報告する。
        private void ReportDisabledTapDances()
        {
            foreach (var td in _kb.TapDances ?? new())
            {
                if (td.Disabled) Say(ConvLevel.Info, Loc.T($"タップダンス{td.Id}: 無効にしてあるため書き出しません", $"Tap dance {td.Id}: not exported because it is disabled"));
            }
        }

        // ------------------------------------------------------------------
        // コンボ・キー置換・トリガー
        // ------------------------------------------------------------------

        private void WriteCombos()
        {
            foreach (var c in _kb.Combos ?? new())
            {
                string label = Loc.T($"コンボ{c.Id}", $"Combo {c.Id}");
                if (c.Disabled) { Say(ConvLevel.Info, Loc.T($"{label}: 無効にしてあるため書き出しません", $"{label}: not exported because it is disabled")); continue; }
                if (!KeycodeTable.TryParseRawScanCode(c.Key1, out var k1) || !KeycodeTable.TryParseRawScanCode(c.Key2, out var k2))
                {
                    Skip(Loc.T($"{label}: メンバーのキーを読めません", $"{label}: cannot read a member key"));
                    continue;
                }
                var notes = new List<string>();
                if (!KeycodeTable.TryResolve(c.Output, out var o) || o.Type is not (ActionType.Key or ActionType.ModdedKey or ActionType.Macro))
                {
                    Skip(Loc.T($"{label}: 出力 {c.Output} は、キーかキーの列だけ書き出せます", $"{label}: only a key or a sequence of keys can be exported as the output {c.Output}"));
                    continue;
                }
                string? rhs = Rhs(c.Output, notes, out string? reason);
                if (rhs == null) { Skip($"{label}: {c.Output} — {reason}"); continue; }
                if (o.Type == ActionType.Key) rhs = rhs.TrimStart('*');
                string n1 = KeyName(k1), n2 = KeyName(k2);
                _rules.Add($"combo {n1} {n2} = {rhs}");
                Say(notes.Count > 0 ? ConvLevel.Approximated : ConvLevel.Converted, $"{label}: {n1}+{n2} → {rhs}" + (notes.Count > 0 ? " — " + string.Join(" / ", notes.Distinct()) : ""));
            }
        }

        private void WriteOverrides()
        {
            var layer0 = _info[0].Layer.Keys;
            foreach (var o in _kb.KeyOverrides ?? new())
            {
                string label = Loc.T($"キー置換{o.Id}", $"Key override {o.Id}");
                if (o.Disabled) { Say(ConvLevel.Info, Loc.T($"{label}: 無効にしてあるため書き出しません", $"{label}: not exported because it is disabled")); continue; }
                if (!KeycodeTable.TryParseModMask(o.Mods, out var mods) || !KeycodeTable.TryResolve(o.Key, out var key) || key.Type != ActionType.Key)
                {
                    Skip(Loc.T($"{label}: 条件({o.Mods} + {o.Key})を、のどかの書き方にできません", $"{label}: the condition ({o.Mods} + {o.Key}) cannot be written for Nodoka"));
                    continue;
                }
                string? rep = KeyItem(o.Replacement);
                if (rep == null || !KeycodeTable.TryResolve(o.Replacement, out var ra) || ra.Type is not (ActionType.Key or ActionType.ModdedKey))
                {
                    Skip(Loc.T($"{label}: 置き換え先 {o.Replacement} は、キー(修飾キーつきも)だけ書き出せます", $"{label}: only a key (optionally with modifiers) can be exported as the replacement {o.Replacement}"));
                    continue;
                }
                // 置き換えるのは、レイヤー0 の出力。その出力になる物理のキーを探す（物理キーで比べるキー置換は、そのキー自身）。
                var physical = new List<ushort>();
                if (o.Physical || !layer0.ContainsKey(PortableExporter.ScName(key.Param2))) physical.Add(key.Param2);
                foreach (var (scName, token) in layer0)
                    if (!o.Physical && token == o.Key && KeycodeTable.TryParseRawScanCode(scName, out var psc)) physical.Add(psc);
                if (physical.Count == 0) { Skip(Loc.T($"{label}: {o.Key} を出すキーがレイヤー0 にありません", $"{label}: no key on layer 0 produces {o.Key}")); continue; }
                ushort from = physical[0];
                string left = Prefixes(mods) + KeyName(from);
                var targets = o.Layers is { Count: > 0 } ? o.Layers : new List<int> { 0 };
                var notes = new List<string>();
                if (physical.Count > 1) notes.Add(Loc.T("同じ出力になるキーが複数あるため、先頭のキーだけにしました", "Several keys produce the same output, so only the first one was used"));
                if (o.RepeatMacro) notes.Add(Loc.T("マクロのリピートの指定は書き出しません", "The macro repeat setting is not exported"));
                bool any = false;
                foreach (int layerNo in targets)
                {
                    if (!_info.TryGetValue(layerNo, out var li)) { Skip(Loc.T($"{label}: レイヤー{layerNo} がありません", $"{label}: layer {layerNo} does not exist")); continue; }
                    string line = $"key {li.Ctx}{left} = {rep}";
                    if (li.Kind == Kind.Global) _overrides.Add(line);
                    else if (li.Kind is Kind.M or Kind.L) _overrides.Add(line);
                    else if (li.Kind is Kind.Prefix or Kind.Window) li.Lines.Add($"key {left} = {rep}");
                    else { Skip(Loc.T($"{label}: レイヤー{layerNo} は書き出さないレイヤーのため、置き換えも書き出しません", $"{label}: layer {layerNo} is not exported, so neither is this override")); continue; }
                    any = true;
                }
                if (any) Say(notes.Count > 0 ? ConvLevel.Approximated : ConvLevel.Converted, $"{label}: {o.Mods}+{o.Key} → {o.Replacement}" + (notes.Count > 0 ? " — " + string.Join(" / ", notes) : ""));
            }
        }

        private void WriteTriggers()
        {
            foreach (var t in _kb.Helper?.Triggers ?? new())
            {
                string label = Loc.T($"ヘルパーのトリガー {t.Mods}+{t.Key}", $"Helper trigger {t.Mods}+{t.Key}");
                if (!KeycodeTable.TryResolve(t.Key, out var key) || key.Type != ActionType.Key) { Skip($"{label}: " + Loc.T("キーを読めません", "cannot read the key")); continue; }
                if (string.IsNullOrEmpty(t.Mods) || !KeycodeTable.TryParseModMask(t.Mods, out var mods))
                {
                    Skip($"{label}: " + Loc.T("修飾キーのないトリガーは、のどかに書き出せません(キーの割り当てと区別できないため)", "a trigger without modifiers cannot be exported to Nodoka (it cannot be told from a key assignment)"));
                    continue;
                }
                var notes = new List<string>();
                string? rhs = HelperRhs(t.Action, notes, out string? reason);
                if (rhs == null) { Skip($"{label}: {reason}"); continue; }
                _triggers.Add($"key {Prefixes(mods)}{KeyName(key.Param2)} = {rhs}");
                Say(notes.Count > 0 ? ConvLevel.Approximated : ConvLevel.Converted, $"{label} → {rhs}" + (notes.Count > 0 ? " — " + string.Join(" / ", notes.Distinct()) : ""));
            }
        }

        private void WriteTiming()
        {
            var t = _kb.Timing;
            if (t == null) return;
            if (t.TapTermMs > 0) _options.Add($"def option TapHoldThreshold = {t.TapTermMs}");
            if (t.ComboTermMs > 0) _options.Add($"def option ComboWindow = {t.ComboTermMs}");
            if (t.TapDanceTermMs > 0) _options.Add($"def option TapDanceTimeout = {t.TapDanceTermMs}");
            if (t.QuickTapTermMs > 0 && t.QuickTapTermMs != KbdQuickTapDisabled) _options.Add($"def option TapHoldQuickTapTerm = {t.QuickTapTermMs}");
            if (t.TapHoldMode == Kasane.Interop.TapHoldModes.PermissiveHold) _options.Add("def option TapHoldPermissiveHold = on");
            else if (t.TapHoldMode == Kasane.Interop.TapHoldModes.TapPreferred) _options.Add("def option TapHoldInterrupt = tap");
            if (_options.Count > 0)
                Say(ConvLevel.Approximated, Loc.T("タイミング(TapHoldThreshold・ComboWindow・TapDanceTimeout など)は、キーボード全体の設定として書きました", "Timing (TapHoldThreshold, ComboWindow, TapDanceTimeout, etc.) was written as settings for the whole keyboard"));
        }

        private const uint KbdQuickTapDisabled = 0xFFFFFFFF;

        private void ReportUnsupported()
        {
            var h = _kb.Helper;
            if (h?.ImeLayers != null && h.ImeLayers.IsActive) Skip(Loc.T("IME とレイヤーの連動は、のどかに書き出せません", "The IME / layer link cannot be exported to Nodoka"));
            if (_kb.Debounces?.Any(d => !d.Disabled) == true) Skip(Loc.T("チャタリング防止は、のどかに書き出せません", "Debounce entries cannot be exported to Nodoka"));
            if (_kb.Nicola != null) Skip(Loc.T("NICOLA(親指シフト)の設定は、のどかに書き出せません", "NICOLA (thumb shift) settings cannot be exported to Nodoka"));
            if (_kb.KanaLayout != null) Skip(Loc.T("かな配列は、のどかに書き出せません", "Kana layouts cannot be exported to Nodoka"));
            if (!string.IsNullOrEmpty(_kb.UniqId))
                Say(ConvLevel.Info, Loc.T("このキーボードだけに効く条件(K1- と def option UnitID)は付けません。のどかでは、すべてのキーボードに効く設定になります", "No condition for this keyboard only (K1- and def option UnitID) is added. In Nodoka, the settings apply to all keyboards"));
        }

        // ------------------------------------------------------------------
        // 組み立て
        // ------------------------------------------------------------------

        private string Compose()
        {
            var sb = new StringBuilder();
            sb.Append("# ").Append(Loc.T("kasane から書き出したのどか(nodoka4)の設定", "Nodoka (nodoka4) settings exported from kasane"))
              .Append(" (").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).Append(")\n");
            if (!string.IsNullOrWhiteSpace(_label)) sb.Append("# ").Append(Loc.T("キーボード: ", "Keyboard: ")).Append(_label!.Replace('\n', ' ')).Append('\n');
            if (_comments.Count > 0)
            {
                sb.Append("#\n# ").Append(Loc.T("書き出せなかったもの:", "Not exported:")).Append('\n');
                foreach (var c in _comments) sb.Append("#   ").Append(c.Replace('\n', ' ')).Append('\n');
            }
            sb.Append('\n');

            foreach (var o in _options) sb.Append(o).Append('\n');
            if (_options.Count > 0) sb.Append('\n');

            // 修飾キーに使うキーが書かれていなくても、C- S- A- W- が効くように、修飾キーは必ず定義する。
            foreach (var m in KeycodeTable.ModifierScanCodes) _usedKeys.Add(m);
            foreach (var sc in _usedKeys)
            {
                string flags = (sc >> 8) switch { 0xE0 => "E0-", 0xE1 => "E1-", _ => "" };
                sb.Append("def key ").Append(string.Join(" ", NodokaKeyNames.NamesOf(sc))).Append(" = ").Append(flags).Append("0x").Append((sc & 0xFF).ToString("x2")).Append('\n');
            }
            sb.Append('\n');
            sb.Append("def mod shift = LShift RShift\n");
            sb.Append("def mod control = LControl RControl\n");
            sb.Append("def mod alt = LAlt RAlt\n");
            sb.Append("def mod windows = LWin RWin\n\n");

            // Prefix の keymap と window は、Global より前に置く（&Prefix が呼ぶ名前を、先に定義しておく）。
            foreach (var li in _info.Values.Where(i => i.Kind == Kind.Prefix).OrderBy(i => i.Layer.Index))
            {
                sb.Append("keymap ").Append(li.Name).Append('\n');
                foreach (var l in li.Lines) sb.Append(l).Append('\n');
                sb.Append('\n');
            }
            // のどかは、後に定義した window を先に調べる。kasane は上の規則が先なので、逆の順に並べる。
            var windows = _info.Values.SelectMany(i => i.Windows.Select(w => (Info: i, Def: w))).ToList();
            windows = windows.OrderByDescending(w => w.Def.Order).ToList();
            foreach (var (info, def) in windows)
            {
                sb.Append("window ").Append(def.Name).Append(' ');
                if (def.Class != null && def.Title != null) sb.Append('(').Append(Rx(def.Class)).Append(def.Or ? " || " : " && ").Append(Rx(def.Title)).Append(')');
                else if (def.Class != null) sb.Append(Rx(def.Class));
                else sb.Append("(").Append(Rx("")).Append(" && ").Append(Rx(def.Title!)).Append(')');
                sb.Append('\n');
                foreach (var l in info.Lines) sb.Append(l).Append('\n');
                sb.Append('\n');
            }

            sb.Append("keymap Global\n");
            foreach (var group in new[] { _subst, _keys, _ctxKeys, _overrides, _triggers, _mods, _rules })
            {
                foreach (var l in group) sb.Append(l).Append('\n');
            }
            return sb.ToString().TrimEnd('\n') + "\n";
        }
    }
}
