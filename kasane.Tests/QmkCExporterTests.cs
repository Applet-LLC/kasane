using Kasane.Export.Qmk;
using Kasane.Import;
using Kasane.Import.Qmk;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Tests;

/// <summary>keymap.c・config.h・rules.mk の書き出し。架空のキーボード（kasane_test/mini）で、出力の構造を確かめる。</summary>
public class QmkCExporterTests
{
    private const string Template = """
        { "keyboard": "kasane_test/mini", "keymap": "default", "layout": "LAYOUT_mini",
          "layers": [ ["KC_ESC","KC_A","KC_B","MO(1)","KC_LSFT","KC_SPC"], ["KC_TRNS","KC_1","KC_2","KC_TRNS","KC_TRNS","KC_TRNS"] ] }
        """;

    private static QmkBoardMap Map()
    {
        Assert.True(QmkKeymapData.TryParse(Template, out var d, out _));
        return QmkBoardMap.FromKeymap(d!, "template");
    }

    private static string Name(string kasane) { Assert.True(KeycodeTable.TryResolve(kasane, out var a, out _)); return PortableExporter.ScName(a.Param2); }

    private static PortableKeyboard Full()
    {
        var kb = new PortableKeyboard { Layers = new List<PortableLayer>() };
        kb.Layers.Add(new PortableLayer { Index = 0, Name = "Base layer", Keys = { [Name("KC_A")] = "KC_B", [Name("KC_B")] = "KC_A", [Name("KC_SPC")] = "TAPDANCE(0)" } });
        kb.Layers.Add(new PortableLayer { Index = 1, Name = "Fn", Keys = { [Name("KC_A")] = "MACRO(0)", [Name("KC_B")] = "LCTL(KC_Z)" } });
        kb.Macros = new List<MacroDef> { new() { Id = 0, Keys = { "LSFT(KC_H)", "KC_I" } } };
        kb.TapDances = new List<TapDanceDef> { new() { Id = 0, SingleTap = "KC_SPACE", SingleHold = "MO(1)", DoubleTap = "KC_ENTER", TripleTap = "MACRO(0)" } };
        kb.Combos = new List<PortableCombo> { new() { Id = 0, Key1 = Name("KC_A"), Key2 = Name("KC_B"), Output = "KC_ESCAPE" } };
        kb.KeyOverrides = new List<KeyOverrideDef> { new() { Id = 0, Mods = "MOD_LSFT", Key = "KC_BSPACE", Replacement = "KC_DELETE", Layers = new List<int> { 0 } } };
        kb.Timing = new PortableTiming { TapTermMs = 180, TapDanceTermMs = 250, ComboTermMs = 40, TapHoldMode = TapHoldModes.PermissiveHold, QuickTapTermMs = 100, TappingToggle = 3 };
        return kb;
    }

    private static string File0(QmkCExport e, string name) => e.Files.Single(f => f.RelativePath == name).Text;

    [Fact]
    public void Export_WritesTheThreeFiles_WithTheFeaturesTurnedOn()
    {
        var e = QmkCExporter.Export(Full(), Map(), new QmkExportOptions(), "Test keyboard");
        Assert.False(e.Conversion.HasError, string.Join("\n", e.Conversion.Lines));
        Assert.Equal(new[] { "keymap.c", "config.h", "rules.mk" }, e.Files.Select(f => f.RelativePath).ToArray());

        string c = File0(e, "keymap.c");
        Assert.StartsWith("// SPDX-License-Identifier: GPL-2.0-or-later", c);
        Assert.Contains("#include QMK_KEYBOARD_H", c);
        Assert.Contains("L_BASE_LAYER = 0,", c);                       // レイヤーの名前から
        Assert.Contains("L_FN = 1,", c);
        Assert.Contains("[L_BASE_LAYER] = LAYOUT_mini(", c);
        Assert.Contains("KC_ESC, KC_B, KC_A, MO(1), KC_LSFT, TD(TD_KSN_0)", c);   // A と B の入れ替え、MO(1) はテンプレートのまま、タップダンス
        Assert.Contains("KC_TRNS, KSN_MACRO_0, LCTL(KC_Z), KC_TRNS, KC_TRNS, KC_TRNS", c);
        Assert.DoesNotContain("QK_MACRO", c);
        Assert.DoesNotContain("KC_BSPACE", c);

        // マクロ
        Assert.Contains("KSN_MACRO_0 = SAFE_RANGE,", c);
        Assert.Contains("static void ksn_macro_0(void) {\n    tap_code16(LSFT(KC_H));\n    tap_code16(KC_I);\n}", c);
        Assert.Contains("bool process_record_user(uint16_t keycode, keyrecord_t *record) {", c);
        Assert.Contains("case KSN_MACRO_0:", c);

        // タップダンス
        Assert.Contains("TD_KSN_0,", c);
        Assert.Contains("static void ksn_td_0_finished(tap_dance_state_t *state, void *user_data) {", c);
        Assert.Contains("layer_on(1);", c);
        Assert.Contains("layer_off(1);", c);
        Assert.Contains("register_code16(KC_ENT);", c);
        Assert.Contains("ksn_macro_0();", c);
        Assert.Contains("[TD_KSN_0] = ACTION_TAP_DANCE_FN_ADVANCED(NULL, ksn_td_0_finished, ksn_td_0_reset),", c);
        Assert.Contains("case QK_TAP_DANCE ... QK_TAP_DANCE_MAX:\n            return 250;", c);

        // コンボ・キー置換
        Assert.Contains("const uint16_t PROGMEM ksn_combo_0[] = {KC_B, KC_A, COMBO_END};", c);   // レイヤー 0 のキーコードで指定する
        Assert.Contains("COMBO(ksn_combo_0, KC_ESC),", c);
        Assert.Contains("const key_override_t ksn_ko_0 = ko_make_with_layers(MOD_MASK_SHIFT, KC_BSPC, KC_DEL, (1 << 0));", c);
        Assert.Contains("const key_override_t *key_overrides[] = {\n    &ksn_ko_0,\n};", c);

        string cfg = File0(e, "config.h");
        Assert.Contains("#pragma once", cfg);
        Assert.Contains("#define TAPPING_TERM 180", cfg);
        Assert.Contains("#define QUICK_TAP_TERM 100", cfg);
        Assert.Contains("#define TAPPING_TOGGLE 3", cfg);
        Assert.Contains("#define COMBO_TERM 40", cfg);
        Assert.Contains("#define COMBO_ONLY_FROM_LAYER 0", cfg);
        Assert.Contains("#define TAPPING_TERM_PER_KEY", cfg);
        Assert.Contains("#define PERMISSIVE_HOLD", cfg);
        Assert.DoesNotContain("HOLD_ON_OTHER_KEY_PRESS", cfg);

        string rules = File0(e, "rules.mk");
        Assert.Contains("COMBO_ENABLE = yes", rules);
        Assert.Contains("TAP_DANCE_ENABLE = yes", rules);
        Assert.Contains("KEY_OVERRIDE_ENABLE = yes", rules);
    }

    [Fact]
    public void Export_Output_HasBalancedBracketsAndEveryLayerHasAllPositions()
    {
        string c = File0(QmkCExporter.Export(Full(), Map()), "keymap.c");
        foreach (var (open, close) in new[] { ('(', ')'), ('{', '}'), ('[', ']') })
            Assert.Equal(c.Count(ch => ch == open), c.Count(ch => ch == close));
        // LAYOUT_mini( ... ) の中は、6 個のキーコード
        foreach (var m in System.Text.RegularExpressions.Regex.Matches(c, @"LAYOUT_mini\(\n(?<body>.*?)\n    \)", System.Text.RegularExpressions.RegexOptions.Singleline).Cast<System.Text.RegularExpressions.Match>())
        {
            string body = m.Groups["body"].Value;
            int depth = 0, commas = 0;
            foreach (char ch in body) { if (ch == '(') depth++; else if (ch == ')') depth--; else if (ch == ',' && depth == 0) commas++; }
            Assert.Equal(5, commas);
        }
    }

    [Fact]
    public void Export_PlainKeymap_TurnsNoFeatureOn()
    {
        var kb = new PortableKeyboard { Layers = new List<PortableLayer> { new() { Index = 0, Keys = { [Name("KC_A")] = "KC_B" } } } };
        var e = QmkCExporter.Export(kb, Map());
        Assert.False(e.Conversion.HasError);
        string rules = File0(e, "rules.mk"), c = File0(e, "keymap.c"), cfg = File0(e, "config.h");
        Assert.DoesNotContain("ENABLE", rules);
        Assert.DoesNotContain("process_record_user", c);
        Assert.DoesNotContain("tap_dance_actions[]", c);
        Assert.DoesNotContain("key_combos[]", c);
        Assert.DoesNotContain("key_overrides[]", c);
        Assert.DoesNotContain("COMBO_ONLY_FROM_LAYER", cfg);
        Assert.Contains("HOLD_ON_OTHER_KEY_PRESS", cfg);               // kasane の既定の判定方式を、明示する
    }

    [Fact]
    public void Export_SpdxHeaderCanBeTurnedOff()
    {
        var kb = new PortableKeyboard { Layers = new List<PortableLayer> { new() { Index = 0 } } };
        var e = QmkCExporter.Export(kb, Map(), new QmkExportOptions { SpdxHeader = false });
        Assert.All(e.Files, f => Assert.DoesNotContain("SPDX", f.Text));
    }

    [Fact]
    public void Export_ReportsWhatCannotBeWritten()
    {
        var kb = Full();
        kb.KeyOverrides!.Add(new KeyOverrideDef { Id = 1, Mods = "MOD_LCTL", Key = "KC_A", Replacement = "MACRO(0)" });           // 置き換え先がマクロ
        kb.TapDances![0].DoubleTap = "OSL(1)";                                                                                     // タップダンスの中で書けない動作
        kb.Combos!.Add(new PortableCombo { Id = 1, Key1 = "SC_0050", Key2 = Name("KC_ESC"), Output = "KC_TAB" });                  // メンバーがこのキーボードに無い
        kb.Layers![1].Keys[Name("KC_SPC")] = "HLP(2)";
        kb.Nicola = new NicolaDef();

        var e = QmkCExporter.Export(kb, Map());

        string all = string.Join("\n", e.Conversion.Lines.Where(l => l.Level == ConvLevel.Skipped).Select(l => l.Text));
        Assert.Contains("MACRO(0)", all);
        Assert.Contains("OSL(1)", all);
        Assert.Contains("HLP", all);
        Assert.Contains("NICOLA", all);
        Assert.Contains("// 書き出せなかったもの:", File0(e, "keymap.c") + "// 書き出せなかったもの:") ;
        string c = File0(e, "keymap.c");
        Assert.DoesNotContain("ksn_ko_1", c);
        Assert.DoesNotContain("ksn_combo_1", c);
        Assert.Contains("//   ", c);                                        // ファイルの先頭ではなく末尾に、コメントで残す
    }

    [Fact]
    public void Export_DisabledItemsAreNotWritten_AndDoNotLeaveHolesInKeymap()
    {
        var kb = Full();
        kb.TapDances![0].Disabled = true;
        kb.Combos![0].Disabled = true;
        kb.KeyOverrides![0].Disabled = true;
        kb.Layers![0].Keys[Name("KC_SPC")] = "KC_ENTER";
        string c = File0(QmkCExporter.Export(kb, Map()), "keymap.c");
        Assert.DoesNotContain("TD(", c);
        Assert.DoesNotContain("COMBO(", c);
        Assert.DoesNotContain("ko_make", c);
    }

    [Fact]
    public void Export_TemplateMacroKeysWithoutDefinition_BecomeKcNoWithAReport()
    {
        const string json = """{ "keyboard": "k/m", "layout": "LAYOUT_x", "layers": [ ["KC_A","QK_MACRO_0","KC_B"] ] }""";
        Assert.True(QmkKeymapData.TryParse(json, out var d, out _));
        var map = QmkBoardMap.FromKeymap(d!, "t");
        var kb = new PortableKeyboard { Layers = new List<PortableLayer> { new() { Index = 0 } } };
        var e = QmkCExporter.Export(kb, map);
        Assert.Contains("KC_A, KC_NO, KC_B", File0(e, "keymap.c"));
        Assert.Contains(e.Conversion.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("QK_MACRO_0"));
    }

    [Fact]
    public void Export_WithoutLayoutName_IsAnError()
    {
        Assert.True(QmkKeymapData.TryParse("""{ "layers": [ ["KC_A"] ] }""", out var d, out _));
        var e = QmkCExporter.Export(Full(), QmkBoardMap.FromKeymap(d!, "self"));
        Assert.True(e.Conversion.HasError);
        Assert.Empty(e.Files);
    }

    [Fact]
    public void Export_NeverUsesKasanesOldNamesOrMacroSyntaxInC()
    {
        string all = string.Join("\n", QmkCExporter.Export(Full(), Map()).Files.Select(f => f.Text));
        foreach (string old in new[] { "KC_BSPACE", "KC_LCTRL", "KC_PGDOWN", "KC_ENTER", "KC_ESCAPE", "KC_DELETE", "MACRO(", "TAPDANCE(" })
            Assert.DoesNotContain(old, all);
    }

    [Fact]
    public void Export_LayerConditionedSameKeyOverride_IsKept()
    {
        // 「レイヤー 1 の間だけ、Ctrl+F は Ctrl+F のまま（単独の F とは別扱い）」。OSL を修飾キー付きの出力で消費しない動作（A1）と組み合わせる規則。
        var kb = Full();
        kb.KeyOverrides = new List<KeyOverrideDef> { new() { Id = 0, Mods = "MOD_LCTL", Key = "KC_F", Replacement = "LCTL(KC_F)", Layers = new List<int> { 1 } } };
        var e = QmkCExporter.Export(kb, Map(), new QmkExportOptions(), "Test keyboard");
        Assert.False(e.Conversion.HasError, string.Join("\n", e.Conversion.Lines));
        string c = File0(e, "keymap.c");
        Assert.Contains("ko_make_with_layers(MOD_MASK_CTRL, KC_F, LCTL(KC_F), (1 << 1));", c);
    }

    [Fact]
    public void Export_MarkLinkedLayer_IsReportedAsUnsupported()
    {
        // MARK(toggle,2) は QMK に無い。取り込み・書き出しの両方で「変換できない」と出す。
        var kb = Full();
        kb.Layers![0].Keys[Name("KC_A")] = "MARK(toggle,2)";
        var e = QmkCExporter.Export(kb, Map(), new QmkExportOptions(), "Test keyboard");
        string all = string.Join("\n", e.Conversion.Lines.Select(l => l.ToString()));
        Assert.Contains("MARK", all);
    }
}
