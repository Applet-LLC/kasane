using System.Text;
using System.Text.RegularExpressions;
using Kasane.Import;
using Kasane.Import.Qmk;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Export.Qmk;

/// <summary>
/// kasane の設定を、<c>keyboards/&lt;キーボード&gt;/keymaps/&lt;名前&gt;/</c> に置く keymap.c・config.h・rules.mk にする。
/// keymap.json では書けないタップダンス・コンボ・キー置換・タイミング・判定方式を書ける（docs/QMK-KEYCODES.md の「5. 機能ごとの対応」）。
/// 使う QMK の仕組みは、docs.qmk.fm（features/combo・tap_dance・key_overrides・tap_hold・custom_quantum_functions）で確かめたものだけ。
/// QMK のコードは含めない（kasane が組み立てた文字列だけ）。
/// </summary>
public static class QmkCExporter
{
    public static QmkCExport Export(PortableKeyboard kb, QmkBoardMap map, QmkExportOptions? options = null, string? keyboardLabel = null)
    {
        options ??= new QmkExportOptions();
        var export = new QmkCExport();
        var result = export.Conversion;
        var skipped = new List<string>();
        void Say(ConvLevel level, string text) { result.Lines.Add(new ConvLine(level, null, text)); if (level == ConvLevel.Skipped) skipped.Add(text); }

        if (string.IsNullOrWhiteSpace(map.Layout) || map.Count == 0)
        {
            Say(ConvLevel.Error, Loc.T("レイアウト名(LAYOUT_xxx)と位置の対応が分かりません。テンプレートの keymap.json か、ブリッジでキーボードを選んでください",
                                       "The layout name (LAYOUT_xxx) and the key positions are unknown. Choose a template keymap.json or pick the keyboard with the bridge"));
            return export;
        }
        var layers = (kb.Layers ?? new List<PortableLayer>()).OrderBy(l => l.Index).ToList();
        if (layers.Count == 0) { Say(ConvLevel.Error, Loc.T("書き出すレイヤーがありません", "There are no layers to export")); return export; }
        int layerCount = Math.Max(layers.Max(l => l.Index) + 1, options.KeepFirmwareKeys ? map.Template.Count : 0);
        if (layerCount > 32) { Say(ConvLevel.Error, Loc.T($"レイヤーが{layerCount}枚になります。QMK は 32 枚までです", $"That would be {layerCount} layers; QMK allows up to 32")); return export; }

        var byIndex = layers.ToDictionary(l => l.Index);
        var rows = QmkJsonExporter.BuildLayerRows(byIndex, map, options, forJson: false, layerCount, Say, out int converted, out var overlap);
        if (overlap.Count > 0)
            Say(ConvLevel.Approximated, Loc.T($"テンプレートの MO(n) が、kasane で使っているレイヤーと重なっています。レイヤーの番号の意味を確かめてください: {string.Join(", ", overlap.Take(8))}", $"MO(n) keys of the template overlap layers used in kasane. Check what the layer numbers mean: {string.Join(", ", overlap.Take(8))}"));

        // マクロ・タップダンスは、keymap.c の中の定義にする（keymap.json の QK_MACRO_n は使わない）。
        var macros = (kb.Macros ?? new List<MacroDef>()).Where(m => !m.Disabled && m.Keys.Count > 0).OrderBy(m => m.Id).ToList();
        var dances = (kb.TapDances ?? new List<TapDanceDef>()).Where(t => !t.Disabled).OrderBy(t => t.Id).ToList();
        var macroIds = macros.Select(m => m.Id).ToHashSet();
        var danceIds = dances.Select(d => d.Id).ToHashSet();
        string ToC(string qmk)
        {
            qmk = Regex.Replace(qmk, @"QK_MACRO_(\d+)", m => macroIds.Contains(int.Parse(m.Groups[1].Value)) ? "KSN_MACRO_" + m.Groups[1].Value : "KC_NO");
            return Regex.Replace(qmk, @"TD\((\d+)\)", m => danceIds.Contains(int.Parse(m.Groups[1].Value)) ? $"TD(TD_KSN_{m.Groups[1].Value})" : "KC_NO");
        }
        // テンプレートに、keymap.json のマクロ（QK_MACRO_n）などが残っていると、keymap.c では定義が無いので使えない。
        for (int l = 0; l < rows.Count; l++)
        {
            var row = (List<string>)rows[l];
            for (int p = 0; p < row.Count; p++)
            {
                string v = row[p];
                string c = ToC(v);
                if (c != v && (v.Contains("QK_MACRO_") || v.Contains("TD(")) && c.Contains("KC_NO") && !v.Contains("KC_NO"))
                    Say(ConvLevel.Skipped, Loc.T($"レイヤー{l} 位置{p}: {v} は、keymap.c に定義が無いため KC_NO にしました", $"Layer {l} position {p}: {v} has no definition in keymap.c, so KC_NO was written"));
                row[p] = c;
            }
        }

        var c0 = new StringBuilder(); // keymap.c
        string layout = map.Layout!;
        string[] layerIds = Enumerable.Range(0, rows.Count).Select(i => LayerIdent(byIndex.GetValueOrDefault(i), i)).ToArray();
        Dedupe(layerIds);

        // ----- 先頭
        if (options.SpdxHeader) c0.Append("// SPDX-License-Identifier: GPL-2.0-or-later\n");
        c0.Append("// ").Append(Loc.T("kasane から書き出した keymap.c", "keymap.c exported from kasane")).Append(" (").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).Append(")\n");
        if (!string.IsNullOrWhiteSpace(keyboardLabel)) c0.Append("// ").Append(Loc.T("キーボード: ", "Keyboard: ")).Append(Comment(keyboardLabel)).Append('\n');
        c0.Append("// ").Append(Loc.T("対象: QMK 0.19 以降(docs.qmk.fm の combo・tap_dance・key_overrides・tap_hold の書き方)。keyboards/", "Target: QMK 0.19 or later (as documented on docs.qmk.fm for combo, tap_dance, key_overrides, tap_hold). Put this folder at keyboards/"))
          .Append(Comment(map.Keyboard ?? "<keyboard>")).Append("/keymaps/").Append(options.KeymapName).Append(Loc.T("/ に置く", "/")).Append('\n');
        c0.Append("#include QMK_KEYBOARD_H\n\n");

        // ----- レイヤーの名前
        c0.Append("enum layer_names {\n");
        for (int i = 0; i < layerIds.Length; i++) c0.Append("    ").Append(layerIds[i]).Append(" = ").Append(i).Append(",\n");
        c0.Append("};\n\n");

        // ----- 独自のキーコード(マクロ)・タップダンスの番号
        if (macros.Count > 0)
        {
            c0.Append("enum custom_keycodes {\n");
            for (int i = 0; i < macros.Count; i++) c0.Append("    KSN_MACRO_").Append(macros[i].Id).Append(i == 0 ? " = SAFE_RANGE" : "").Append(",\n");
            c0.Append("};\n\n");
        }
        if (dances.Count > 0)
        {
            c0.Append("enum tap_dances {\n");
            foreach (var d in dances) c0.Append("    TD_KSN_").Append(d.Id).Append(",\n");
            c0.Append("};\n\n");
        }

        // ----- キーマップ
        c0.Append("const uint16_t PROGMEM keymaps[][MATRIX_ROWS][MATRIX_COLS] = {\n");
        for (int l = 0; l < rows.Count; l++)
        {
            c0.Append("    [").Append(layerIds[l]).Append("] = ").Append(layout).Append("(\n");
            for (int i = 0; i < rows[l].Count; i += 10)
            {
                c0.Append("        ").Append(string.Join(", ", rows[l].Skip(i).Take(10)));
                c0.Append(i + 10 < rows[l].Count ? ",\n" : "\n");
            }
            c0.Append("    )").Append(l + 1 < rows.Count ? ",\n" : "\n");
        }
        c0.Append("};\n\n");

        // ----- マクロ
        var macroBodies = new Dictionary<int, List<string>>();
        foreach (var m in macros)
        {
            var calls = new List<string>();
            foreach (string key in m.Keys)
            {
                var q = QmkKeycodes.ToQmk(key, forJson: false);
                if (!q.Ok || KeycodeTable.TryResolve(key, out var a, out _) && a.Type is not (ActionType.Key or ActionType.ModdedKey))
                { Say(ConvLevel.Skipped, Loc.T($"MACRO({m.Id}): {key} は、キー以外か、QMK に名前が無いため省きました", $"MACRO({m.Id}): {key} was omitted because it is not a key or QMK has no name for it")); continue; }
                calls.Add($"tap_code16({q.Text});");
            }
            macroBodies[m.Id] = calls;
            Say(ConvLevel.Converted, Loc.T($"マクロ{m.Id}: {calls.Count}手順 → KSN_MACRO_{m.Id}", $"Macro {m.Id}: {calls.Count} step(s) → KSN_MACRO_{m.Id}"));
        }
        foreach (var m in macros)
        {
            c0.Append("static void ksn_macro_").Append(m.Id).Append("(void) {\n");
            foreach (string call in macroBodies[m.Id]) c0.Append("    ").Append(call).Append('\n');
            c0.Append("}\n\n");
        }
        if (macros.Count > 0)
        {
            c0.Append("bool process_record_user(uint16_t keycode, keyrecord_t *record) {\n    switch (keycode) {\n");
            foreach (var m in macros)
                c0.Append("        case KSN_MACRO_").Append(m.Id).Append(":\n            if (record->event.pressed) {\n                ksn_macro_").Append(m.Id).Append("();\n            }\n            return false;\n");
            c0.Append("    }\n    return true;\n}\n\n");
        }

        // ----- タップダンス
        bool anyDance = false;
        foreach (var d in dances)
        {
            var slots = new (string Name, string Token)[] { ("tap1", d.SingleTap), ("hold1", d.SingleHold), ("tap2", d.DoubleTap), ("tap3", d.TripleTap) };
            var reg = new string?[4]; var unreg = new string?[4];
            for (int i = 0; i < 4; i++)
            {
                if (string.IsNullOrEmpty(slots[i].Token)) continue;
                if (!TdAction(slots[i].Token, macroIds, out reg[i], out unreg[i], out string? why))
                    Say(ConvLevel.Skipped, Loc.T($"TAPDANCE({d.Id}) の{SlotName(i)}: {slots[i].Token} — {why}", $"TAPDANCE({d.Id}) {SlotName(i)}: {slots[i].Token} — {why}"));
            }
            anyDance = true;
            c0.Append("static uint8_t ksn_td_").Append(d.Id).Append("_branch = 0;\n");
            c0.Append("static void ksn_td_").Append(d.Id).Append("_finished(tap_dance_state_t *state, void *user_data) {\n");
            c0.Append("    if (state->count == 1) {\n        if (state->interrupted || !state->pressed) {\n").Append(Branch(d.Id, 1, reg[0])).Append("        } else {\n").Append(Branch(d.Id, 2, reg[1])).Append("        }\n");
            c0.Append("    } else if (state->count == 2) {\n").Append(Branch(d.Id, 3, reg[2])).Append("    } else if (state->count >= 3) {\n").Append(Branch(d.Id, 4, reg[3])).Append("    }\n}\n");
            c0.Append("static void ksn_td_").Append(d.Id).Append("_reset(tap_dance_state_t *state, void *user_data) {\n    switch (ksn_td_").Append(d.Id).Append("_branch) {\n");
            for (int i = 0; i < 4; i++)
                if (!string.IsNullOrEmpty(unreg[i])) c0.Append("        case ").Append(i + 1).Append(":\n            ").Append(unreg[i]).Append("\n            break;\n");
            c0.Append("    }\n    ksn_td_").Append(d.Id).Append("_branch = 0;\n}\n\n");
            Say(ConvLevel.Approximated, Loc.T($"タップダンス{d.Id}: QMK の tap_dance_state_t（count・pressed・interrupted）で、kasane の「タップ・ホールド・2 回・3 回」に近い判定にしました", $"Tap dance {d.Id}: approximated kasane's tap / hold / double / triple with QMK's tap_dance_state_t (count, pressed, interrupted)"));
        }
        if (anyDance)
        {
            c0.Append("tap_dance_action_t tap_dance_actions[] = {\n");
            foreach (var d in dances)
                c0.Append("    [TD_KSN_").Append(d.Id).Append("] = ACTION_TAP_DANCE_FN_ADVANCED(NULL, ksn_td_").Append(d.Id).Append("_finished, ksn_td_").Append(d.Id).Append("_reset),\n");
            c0.Append("};\n\n");
        }

        // ----- コンボ
        var combos = (kb.Combos ?? new List<PortableCombo>()).Where(c => !c.Disabled).OrderBy(c => c.Id).ToList();
        var comboLines = new List<string>(); var comboDefs = new List<string>();
        var usedMembers = new HashSet<string>();
        foreach (var c in combos)
        {
            string label = Loc.T($"コンボ{c.Id}", $"Combo {c.Id}");
            if (!KeycodeTable.TryParseRawScanCode(c.Key1, out var s1) || !KeycodeTable.TryParseRawScanCode(c.Key2, out var s2)) { Say(ConvLevel.Skipped, $"{label}: {Loc.T("メンバーのキーを読めません", "cannot read a member key")}"); continue; }
            int p1 = map.PositionOf(s1), p2 = map.PositionOf(s2);
            if (p1 < 0 || p2 < 0) { Say(ConvLevel.Skipped, Loc.T($"{label}: メンバーのキー({KeycodeTable.KeyToken(p1 < 0 ? s1 : s2)})が、このキーボードの位置にありません", $"{label}: member key ({KeycodeTable.KeyToken(p1 < 0 ? s1 : s2)}) is not on this keyboard")); continue; }
            string m1 = rows[0][p1], m2 = rows[0][p2];
            if (m1 is "KC_NO" or "KC_TRNS" || m2 is "KC_NO" or "KC_TRNS") { Say(ConvLevel.Skipped, Loc.T($"{label}: メンバーのキーが、レイヤー 0 で割り当てられていません", $"{label}: a member key has no assignment on layer 0")); continue; }
            var q = QmkKeycodes.ToQmk(c.Output, forJson: false);
            if (!q.Ok) { Say(ConvLevel.Skipped, $"{label}: {q.Message}"); continue; }
            if (!usedMembers.Add(m1 + "+" + m2)) { Say(ConvLevel.Skipped, Loc.T($"{label}: 同じキーコードの組({m1} {m2})が、ほかのコンボにあるため省きました", $"{label}: the pair {m1} {m2} is already used by another combo")); continue; }
            comboDefs.Add($"const uint16_t PROGMEM ksn_combo_{c.Id}[] = {{{m1}, {m2}, COMBO_END}};\n");
            comboLines.Add($"    COMBO(ksn_combo_{c.Id}, {ToC(q.Text!)}),\n");
            Say(ConvLevel.Converted, $"{label}: {m1} + {m2} → {ToC(q.Text!)}");
        }
        if (comboLines.Count > 0)
        {
            foreach (string def in comboDefs) c0.Append(def);
            c0.Append("combo_t key_combos[] = {\n");
            foreach (string l in comboLines) c0.Append(l);
            c0.Append("};\n\n");
            Say(ConvLevel.Approximated, Loc.T("コンボのメンバーは、レイヤー 0 のキーコードで指定し、COMBO_ONLY_FROM_LAYER 0 にしました(どのレイヤーでも、レイヤー 0 のキーで判定します)", "Combo members are given by their layer 0 keycodes with COMBO_ONLY_FROM_LAYER 0 (they are detected from layer 0 on every layer)"));
        }

        // ----- キー置換
        var overrides = (kb.KeyOverrides ?? new List<KeyOverrideDef>()).Where(o => !o.Disabled).OrderBy(o => o.Id).ToList();
        var koDefs = new List<string>(); var koNames = new List<string>();
        foreach (var o in overrides)
        {
            string label = Loc.T($"キー置換{o.Id}", $"Key override {o.Id}");
            if (o.Physical) { Say(ConvLevel.Skipped, Loc.T($"{label}: 物理キーで判定するキー置換は、QMK に書き出せません", $"{label}: an override matched by the physical key cannot be exported to QMK")); continue; }
            if (o.RepeatMacro) { Say(ConvLevel.Skipped, Loc.T($"{label}: マクロのオートリピートは書き出せません", $"{label}: macro auto-repeat cannot be exported")); continue; }
            if (!KeycodeTable.TryParseModMask(o.Mods, out byte mods) || !KeycodeTable.TryResolve(o.Key, out var key) || key.Type != ActionType.Key
                || QmkKeycodes.NameForScanCode(key.Param2) is not string keyName) { Say(ConvLevel.Skipped, Loc.T($"{label}: 条件({o.Mods} + {o.Key})を QMK の書き方にできません", $"{label}: the condition ({o.Mods} + {o.Key}) cannot be written for QMK")); continue; }
            if (!KeycodeTable.TryResolve(o.Replacement, out var rep) || rep.Type is not (ActionType.Key or ActionType.ModdedKey)) { Say(ConvLevel.Skipped, Loc.T($"{label}: 置き換え先 {o.Replacement} は、キー(修飾キーつきも)だけ書き出せます", $"{label}: only a key (optionally with modifiers) can be exported as the replacement {o.Replacement}")); continue; }
            var rq = QmkKeycodes.ToQmk(o.Replacement, forJson: false);
            if (!rq.Ok) { Say(ConvLevel.Skipped, $"{label}: {rq.Message}"); continue; }
            string layerMask = o.Layers is { Count: > 0 } ? string.Join(" | ", o.Layers.Where(x => x is >= 0 and < 32).Distinct().OrderBy(x => x).Select(x => $"(1 << {x})")) : "~0";
            koDefs.Add($"const key_override_t ksn_ko_{o.Id} = ko_make_with_layers({ModMasks(mods)}, {keyName}, {rq.Text}, {layerMask});\n");
            koNames.Add($"    &ksn_ko_{o.Id},\n");
            Say(ConvLevel.Converted, $"{label}: {o.Mods}+{o.Key} → {o.Replacement}");
        }
        if (koNames.Count > 0)
        {
            foreach (string def in koDefs) c0.Append(def);
            c0.Append("const key_override_t *key_overrides[] = {\n");
            foreach (string n in koNames) c0.Append(n);
            c0.Append("};\n\n");
        }

        // ----- タイミングを tap dance 用に分けるとき
        var t = kb.Timing;
        uint tapTerm = t?.TapTermMs is > 0 and var tt ? tt : 0;
        uint tdTerm = t?.TapDanceTermMs is > 0 and var td ? td : 0;
        bool perKey = anyDance && tdTerm > 0 && tdTerm != (tapTerm > 0 ? tapTerm : 200);
        if (perKey)
        {
            c0.Append("uint16_t get_tapping_term(uint16_t keycode, keyrecord_t *record) {\n    switch (keycode) {\n        case QK_TAP_DANCE ... QK_TAP_DANCE_MAX:\n            return ").Append(tdTerm).Append(";\n        default:\n            return TAPPING_TERM;\n    }\n}\n");
        }

        // ----- config.h
        var cfg = new StringBuilder();
        if (options.SpdxHeader) cfg.Append("// SPDX-License-Identifier: GPL-2.0-or-later\n");
        cfg.Append("// ").Append(Loc.T("kasane から書き出した config.h", "config.h exported from kasane")).Append("\n#pragma once\n\n");
        if (tapTerm > 0) cfg.Append("#define TAPPING_TERM ").Append(tapTerm).Append('\n');
        if (t is { QuickTapTermMs: > 0 and not KbdLayerClient.QuickTapTermDisabled }) cfg.Append("#define QUICK_TAP_TERM ").Append(t.QuickTapTermMs).Append('\n');
        else if (t is { QuickTapTermMs: KbdLayerClient.QuickTapTermDisabled }) cfg.Append("// ").Append(Loc.T("kasane では Quick Tap を使わない設定でした(QMK の既定は TAPPING_TERM と同じ。書き出していません)", "Quick Tap was turned off in kasane (QMK's default equals TAPPING_TERM; not written)")).Append('\n');
        if (t is { TappingToggle: > 0 }) cfg.Append("#define TAPPING_TOGGLE ").Append(t.TappingToggle).Append('\n');
        if (comboLines.Count > 0)
        {
            if (t is { ComboTermMs: > 0 }) cfg.Append("#define COMBO_TERM ").Append(t.ComboTermMs).Append('\n');
            cfg.Append("#define COMBO_ONLY_FROM_LAYER 0\n");
        }
        if (perKey) cfg.Append("#define TAPPING_TERM_PER_KEY\n");
        switch (t?.TapHoldMode ?? 0)
        {
            case TapHoldModes.HoldOnOtherKey: cfg.Append("#define HOLD_ON_OTHER_KEY_PRESS\n"); Say(ConvLevel.Info, Loc.T("判定方式: 「別のキーを押したらすぐホールド」(kasane の既定)を HOLD_ON_OTHER_KEY_PRESS にしました", "Decision mode: kasane's default \"hold as soon as another key is pressed\" is written as HOLD_ON_OTHER_KEY_PRESS")); break;
            case TapHoldModes.PermissiveHold: cfg.Append("#define PERMISSIVE_HOLD\n"); Say(ConvLevel.Converted, Loc.T("判定方式: PERMISSIVE_HOLD", "Decision mode: PERMISSIVE_HOLD")); break;
            default: cfg.Append("// ").Append(Loc.T("判定方式: 「時間内に離せばタップ」は QMK の既定(何も書きません)", "Decision mode: \"tap if released in time\" is QMK's default (nothing written)")).Append('\n'); break;
        }
        export.Files.Add(("config.h", cfg.ToString()));

        // ----- rules.mk
        var rules = new StringBuilder();
        if (options.SpdxHeader) rules.Append("# SPDX-License-Identifier: GPL-2.0-or-later\n");
        rules.Append("# ").Append(Loc.T("kasane から書き出した rules.mk", "rules.mk exported from kasane")).Append('\n');
        if (comboLines.Count > 0) rules.Append("COMBO_ENABLE = yes\n");
        if (anyDance) rules.Append("TAP_DANCE_ENABLE = yes\n");
        if (koNames.Count > 0) rules.Append("KEY_OVERRIDE_ENABLE = yes\n");
        export.Files.Add(("rules.mk", rules.ToString()));

        // ----- 書き出せなかったもの
        QmkJsonExporter.ReportUnsupported(kb, Say, forC: true);
        if (skipped.Count > 0)
        {
            c0.Append("// ").Append(Loc.T("書き出せなかったもの:", "Not exported:")).Append('\n');
            foreach (string s in skipped) c0.Append("//   ").Append(Comment(s)).Append('\n');
        }
        Say(ConvLevel.Converted, Loc.T($"キーの割り当て {converted} 個を書き出しました(レイヤー{rows.Count}枚、位置{map.Count}個)", $"Exported {converted} key assignment(s) ({rows.Count} layer(s), {map.Count} positions)"));
        export.Files.Insert(0, ("keymap.c", c0.ToString()));
        result.Text = c0.ToString();
        return export;
    }

    private static string SlotName(int i) => i switch { 0 => Loc.T("1回タップ", "single tap"), 1 => Loc.T("1回ホールド", "single hold"), 2 => Loc.T("2回タップ", "double tap"), _ => Loc.T("3回タップ", "triple tap") };

    private static string Branch(int danceId, int branch, string? reg) =>
        reg == null ? "" : $"            ksn_td_{danceId}_branch = {branch};\n            {reg}\n";

    // タップダンスの中で使える動作: キー(修飾キーつき)・マクロ・MO・TG・TO。それ以外は、タップダンスの中では書き出さない。
    private static bool TdAction(string token, HashSet<int> macroIds, out string? reg, out string? unreg, out string? why)
    {
        reg = unreg = why = null;
        if (!KeycodeTable.TryResolve(token, out var a, out string? err)) { why = err; return false; }
        switch (a.Type)
        {
            case ActionType.Key or ActionType.ModdedKey:
            {
                var q = QmkKeycodes.ToQmk(token, forJson: false);
                if (!q.Ok) { why = q.Message; return false; }
                reg = $"register_code16({q.Text});"; unreg = $"unregister_code16({q.Text});";
                return true;
            }
            case ActionType.Macro:
                if (!macroIds.Contains(a.Param1)) { why = Loc.T("マクロの中身がありません", "the macro has no content"); return false; }
                reg = $"ksn_macro_{a.Param1}();"; unreg = null;
                return true;
            case ActionType.Momentary: reg = $"layer_on({a.Param1});"; unreg = $"layer_off({a.Param1});"; return true;
            case ActionType.Toggle: reg = $"layer_invert({a.Param1});"; unreg = null; return true;
            case ActionType.LayerTo: reg = $"layer_move({a.Param1});"; unreg = null; return true;
        }
        why = Loc.T("タップダンスの中では、キー・マクロ・MO・TG・TO だけ書き出せます", "inside a tap dance only keys, macros, MO, TG and TO can be exported");
        return false;
    }

    private static string ModMasks(byte mods)
    {
        var parts = new List<string>();
        if ((mods & 0x11) != 0) parts.Add("MOD_MASK_CTRL");
        if ((mods & 0x22) != 0) parts.Add("MOD_MASK_SHIFT");
        if ((mods & 0x44) != 0) parts.Add("MOD_MASK_ALT");
        if ((mods & 0x88) != 0) parts.Add("MOD_MASK_GUI");
        return string.Join(" | ", parts);
    }

    private static string Comment(string s) => s.Replace("*/", "* /").Replace('\n', ' ').Replace('\r', ' ');

    private static string LayerIdent(PortableLayer? layer, int index)
    {
        var sb = new StringBuilder("L_");
        foreach (char ch in layer?.Name ?? "")
            if (ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9')) sb.Append(char.ToUpperInvariant(ch));
            else if (sb.Length > 2 && sb[^1] != '_') sb.Append('_');
        string s = sb.ToString().TrimEnd('_');
        return s.Length > 2 ? s : index == 0 ? "L_BASE" : $"L_{index}";
    }

    private static void Dedupe(string[] ids)
    {
        var seen = new HashSet<string>();
        for (int i = 0; i < ids.Length; i++) if (!seen.Add(ids[i])) { ids[i] = $"{ids[i]}_{i}"; seen.Add(ids[i]); }
    }
}
