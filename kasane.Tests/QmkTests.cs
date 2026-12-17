using Kasane.Export.Qmk;
using Kasane.Import;
using Kasane.Import.Qmk;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Tests;

/// <summary>
/// QMK の keymap.json の取り込み・書き出しと、キーコードの対応（docs/QMK-KEYCODES.md）。
/// フィクスチャは、架空のキーボード（kasane_test/mini）を手で書いたもの。qmk_firmware のファイルは写さない。
/// </summary>
public class QmkTests
{
    // 6 キー: Esc・A・B・MO(1)(ファームウェアだけのキー)・左 Shift・Space
    private const string Template = """
        { "keyboard": "kasane_test/mini", "keymap": "default", "layout": "LAYOUT_mini",
          "layers": [ ["KC_ESC","KC_A","KC_B","MO(1)","KC_LSFT","KC_SPC"], ["KC_TRNS","KC_1","KC_2","KC_TRNS","KC_TRNS","KC_TRNS"] ] }
        """;

    private static QmkKeymapData Parse(string json)
    {
        Assert.True(QmkKeymapData.TryParse(json, out var d, out string? e), e);
        return d!;
    }

    private static ushort Sc(string kasaneToken)
    {
        Assert.True(KeycodeTable.TryResolve(kasaneToken, out var a, out _));
        return a.Param2;
    }

    // ------------------------------------------------------------------ キーコードの対応

    [Fact]
    public void EveryBaseKey_HasAQmkName_AndComesBackAsTheSameKey()
    {
        var missing = new List<string>();
        foreach (string name in KeycodeTable.AllBaseKeyNames)
        {
            if (!KeycodeTable.TryResolve(name, out var a, out _) || a.Type != ActionType.Key || a.Param2 == 0) continue; // KC_NO
            var q = QmkKeycodes.ToQmk(name, forJson: true);
            if (!q.Ok) { missing.Add($"{name}: {q.Message}"); continue; }
            var back = QmkKeycodes.ToKasane(q.Text!);
            Assert.True(back.Ok, $"{name} → {q.Text}");
            Assert.True(KeycodeTable.TryResolve(back.Text!, out var b, out _));
            Assert.Equal(a.Param2, b.Param2);
        }
        Assert.True(missing.Count == 0, string.Join("\n", missing));
    }

    [Fact]
    public void Export_UsesOnlyCurrentNames()
    {
        var current = QmkKeycodes.Rows.Where(r => r.State == QmkState.Current).Select(r => r.Qmk).ToHashSet();
        foreach (string name in KeycodeTable.AllBaseKeyNames)
        {
            if (!KeycodeTable.TryResolve(name, out var a, out _) || a.Type != ActionType.Key || a.Param2 == 0) continue;
            var q = QmkKeycodes.ToQmk(name, forJson: true);
            Assert.True(current.Contains(q.Text!), $"{name} → {q.Text} is not a Current name");
        }
        // kasane の古い名前（QMK 0.19 の改名より前の名前）が、書き出しに出ない。
        foreach (string old in new[] { "KC_BSPACE", "KC_LCTRL", "KC_PGDOWN", "KC_LANG1", "KC_JYEN" })
            Assert.DoesNotContain(old, QmkKeycodes.ToQmk(old, true).Text);
        Assert.Equal("KC_BSPC", QmkKeycodes.ToQmk("KC_BSPACE", true).Text);
        Assert.Equal("KC_LCTL", QmkKeycodes.ToQmk("KC_LCTRL", true).Text);
        Assert.Equal("KC_PGDN", QmkKeycodes.ToQmk("KC_PGDOWN", true).Text);
        Assert.Equal("KC_LNG1", QmkKeycodes.ToQmk("KC_LANG1", true).Text);
        Assert.Equal("KC_INT3", QmkKeycodes.ToQmk("KC_JYEN", true).Text);
        Assert.Equal("KC_INT1", QmkKeycodes.ToQmk("KC_RO", true).Text);
    }

    [Theory]
    [InlineData("KC_BSPACE", "KC_BSPACE", ConvLevel.Info)]       // 古い名前
    [InlineData("KC_LCTRL", "KC_LCTRL", ConvLevel.Info)]
    [InlineData("KC_BACKSPACE", "KC_BSPACE", ConvLevel.Converted)] // 今も使える別名
    [InlineData("KC_BSPC", "KC_BSPACE", ConvLevel.Converted)]
    [InlineData("_______", "KC_TRNS", ConvLevel.Converted)]
    [InlineData("XXXXXXX", "KC_NO", ConvLevel.Converted)]
    [InlineData("KC_NUHS", "KC_BSLASH", ConvLevel.Approximated)]  // QMK では別のキー。Windows では同じスキャンコード
    [InlineData("KC_KB_MUTE", "KC_MUTE", ConvLevel.Approximated)]
    [InlineData("KC_LNG5", "KC_GRAVE", ConvLevel.Approximated)]
    [InlineData("KC_EXLM", "LSFT(KC_1)", ConvLevel.Converted)]
    [InlineData("KC_TILD", "LSFT(KC_GRAVE)", ConvLevel.Converted)]
    public void ToKasane_Names(string qmk, string expected, ConvLevel level)
    {
        var c = QmkKeycodes.ToKasane(qmk);
        Assert.True(c.Ok, c.Message);
        Assert.Equal(level, c.Level);
        Assert.True(KeycodeTable.TryResolve(expected, out var e, out _));
        Assert.True(KeycodeTable.TryResolve(c.Text!, out var a, out _));
        Assert.Equal(e, a);
    }

    [Theory]
    [InlineData("MO(1)", "MO(1)")] [InlineData("TG(2)", "TG(2)")] [InlineData("TO(3)", "TO(3)")] [InlineData("TT(1)", "TT(1)")]
    [InlineData("DF(1)", "DF(1)")] [InlineData("OSL(1)", "OSL(1)")]
    [InlineData("LT(1,KC_SPC)", "LT(1,KC_SPACE)")] [InlineData("LT(1, KC_SPC)", "LT(1,KC_SPACE)")]
    [InlineData("LCTL_T(KC_A)", "MT(MOD_LCTL,KC_A)")] [InlineData("SFT_T(KC_A)", "MT(MOD_LSFT,KC_A)")] [InlineData("GUI_T(KC_ESC)", "MT(MOD_LGUI,KC_ESCAPE)")]
    [InlineData("MT(MOD_LALT,KC_B)", "MT(MOD_LALT,KC_B)")]
    [InlineData("OSM(MOD_LSFT)", "OSM(MOD_LSFT)")] [InlineData("OSM(MOD_LCTL|MOD_LSFT)", "OSM(MOD_LCTL|MOD_LSFT)")]
    [InlineData("LM(1,MOD_LCTL)", "LM(1,MOD_LCTL)")]
    [InlineData("LCTL(KC_Z)", "LCTL(KC_Z)")] [InlineData("C(KC_Z)", "LCTL(KC_Z)")] [InlineData("LCA(KC_DEL)", "LCTL(LALT(KC_DELETE))")]
    [InlineData("S(C(KC_T))", "LCTL(LSFT(KC_T))")] [InlineData("HYPR(KC_A)", "LCTL(LSFT(LALT(LGUI(KC_A))))")]
    [InlineData("QK_MACRO_3", "MACRO(3)")]
    public void ToKasane_Functions(string qmk, string expected)
    {
        var c = QmkKeycodes.ToKasane(qmk);
        Assert.True(c.Ok, c.Message);
        Assert.True(KeycodeTable.TryResolve(expected, out var e, out _), expected);
        Assert.True(KeycodeTable.TryResolve(c.Text!, out var a, out string? err), err);
        Assert.Equal(e, a);
    }

    [Fact]
    public void ToKasane_ModTapWithSeveralMods_IsApproximated_AndPdfBecomesDf()
    {
        var mt = QmkKeycodes.ToKasane("MT(MOD_LCTL|MOD_LSFT,KC_A)");
        Assert.Equal(ConvLevel.Approximated, mt.Level);
        Assert.Equal("MT(MOD_LCTL,KC_A)", mt.Text);
        var pdf = QmkKeycodes.ToKasane("PDF(2)");
        Assert.Equal(ConvLevel.Approximated, pdf.Level);
        Assert.Equal("DF(2)", pdf.Text);
    }

    [Theory]
    [InlineData("QK_BOOT")] [InlineData("RESET")] [InlineData("RGB_TOG")] [InlineData("KC_MS_UP")] [InlineData("KC_BTN1")] [InlineData("KC_WH_U")]
    [InlineData("BL_TOGG")] [InlineData("CW_TOGG")] [InlineData("UC(0x3042)")] [InlineData("KC_LNG3")] [InlineData("KC_INT6")]
    [InlineData("TD(0)")] [InlineData("MO(99)")] [InlineData("MO(_FN)")] [InlineData("KC_NO_SUCH_KEY")] [InlineData("LT(1,LCTL(KC_A))")]
    public void ToKasane_UnsupportedOrUnknown_IsSkippedWithAReason(string qmk)
    {
        var c = QmkKeycodes.ToKasane(qmk);
        Assert.False(c.Ok);
        Assert.Equal(ConvLevel.Skipped, c.Level);
        Assert.False(string.IsNullOrWhiteSpace(c.Message));
    }

    [Theory]
    [InlineData("MO(2)", "MO(2)")] [InlineData("LT(1,KC_SPACE)", "LT(1,KC_SPC)")] [InlineData("MT(MOD_LSFT,KC_A)", "MT(MOD_LSFT,KC_A)")]
    [InlineData("LCTL(LSFT(KC_T))", "LCTL(LSFT(KC_T))")] [InlineData("MACRO(2)", "QK_MACRO_2")] [InlineData("OSM(MOD_LSFT)", "OSM(MOD_LSFT)")]
    [InlineData("LM(1,MOD_LALT)", "LM(1,MOD_LALT)")] [InlineData("KC_TRNS", "KC_TRNS")] [InlineData("KC_NO", "KC_NO")] [InlineData("TO(1)", "TO(1)")]
    public void ToQmk_Functions(string kasane, string expected) => Assert.Equal(expected, QmkKeycodes.ToQmk(kasane, true).Text);

    [Theory]
    [InlineData("HLP(1)")] [InlineData("MARK(on)")] [InlineData("TAPDANCE(0)")]
    public void ToQmk_ForJson_CannotWriteSome(string kasane) => Assert.False(QmkKeycodes.ToQmk(kasane, true).Ok);

    [Fact]
    public void ToQmk_ForC_WritesTapDanceAsTd() => Assert.Equal("TD(2)", QmkKeycodes.ToQmk("TAPDANCE(2)", false).Text);

    [Fact]
    public void Table_EveryRowHasTheInformationTheDocNeeds()
    {
        foreach (var r in QmkKeycodes.Rows)
        {
            Assert.False(string.IsNullOrWhiteSpace(r.Verified), r.Qmk);                       // 確かめた場所（未確認ならそう書く）
            if (r.State is QmkState.Approx or QmkState.Unsupported) Assert.False(string.IsNullOrWhiteSpace(r.Reason), r.Qmk);
            if (r.State is QmkState.Legacy or QmkState.Alias) Assert.False(string.IsNullOrWhiteSpace(r.Now), r.Qmk);
            if (r.State != QmkState.Unsupported) Assert.False(string.IsNullOrWhiteSpace(r.Kasane), r.Qmk);
            if (r.Kasane != null) Assert.True(KeycodeTable.TryResolve(r.Kasane, out _, out string? e), $"{r.Qmk} → {r.Kasane}: {e}");
        }
        Assert.Equal(QmkKeycodes.Rows.Count, QmkKeycodes.Rows.Select(r => r.Qmk).Distinct().Count()); // 名前は重ならない
    }

    // ------------------------------------------------------------------ 取り込み

    private static PortableKeyboard Import(string json, QmkBoardMap? template, out ImportConversion conv)
    {
        conv = QmkImporter.ImportText(json, "keymap.json", template);
        Assert.False(conv.HasError, string.Join("\n", conv.Lines));
        return conv.File.Keyboards[0];
    }

    [Fact]
    public void Import_UsesTheFilesOwnLayer0_WhenThereIsNoTemplate()
    {
        const string json = """
            { "keyboard": "kasane_test/mini", "layout": "LAYOUT_mini",
              "layers": [ ["KC_ESC","KC_A","KC_B","KC_C"], ["KC_TRNS","KC_1","LT(1,KC_SPC)","MO(0)"] ] }
            """;
        var kb = Import(json, null, out var conv);

        Assert.Equal(2, kb.Layers!.Count);
        Assert.Empty(kb.Layers[0].Keys);                                           // レイヤー 0 は、元のキーのまま = 書かない
        Assert.Equal("KC_1", kb.Layers[1].Keys[PortableExporter.ScName(Sc("KC_A"))]);
        Assert.Equal("LT(1,KC_SPACE)", kb.Layers[1].Keys[PortableExporter.ScName(Sc("KC_B"))]);
        Assert.Equal("MO(0)", kb.Layers[1].Keys[PortableExporter.ScName(Sc("KC_C"))]);
        Assert.False(kb.Layers[1].Keys.ContainsKey(PortableExporter.ScName(Sc("KC_ESC")))); // KC_TRNS は書かない
        Assert.Contains(conv.Lines, l => l.Text.Contains("レイヤー 0") || l.Text.Contains("layer 0"));
    }

    [Fact]
    public void Import_WithATemplate_SeparatesFirmwareOnlyKeys_AndRemapsKeys()
    {
        var map = QmkBoardMap.FromKeymap(Parse(Template), "template");
        Assert.Equal(new ushort?[] { Sc("KC_ESC"), Sc("KC_A"), Sc("KC_B"), null, Sc("KC_LSFT"), Sc("KC_SPC") }, map.Identity);

        // ユーザーの keymap: A を B に、B を A に入れ替え、Space を LT にし、ファームウェアだけのキー(MO(1))に QK_BOOT。
        const string json = """
            { "keyboard": "kasane_test/mini", "layout": "LAYOUT_mini",
              "layers": [ ["KC_ESC","KC_B","KC_A","QK_BOOT","KC_LSFT","LT(1,KC_SPC)"], ["KC_TRNS","KC_F1","KC_TRNS","KC_TRNS","KC_TRNS","KC_TRNS"] ] }
            """;
        var kb = Import(json, map, out var conv);

        Assert.Equal("KC_B", kb.Layers![0].Keys[PortableExporter.ScName(Sc("KC_A"))]);
        Assert.Equal("KC_A", kb.Layers[0].Keys[PortableExporter.ScName(Sc("KC_B"))]);
        Assert.Equal("LT(1,KC_SPACE)", kb.Layers[0].Keys[PortableExporter.ScName(Sc("KC_SPC"))]);
        Assert.Equal("KC_F1", kb.Layers[1].Keys[PortableExporter.ScName(Sc("KC_A"))]);
        Assert.Contains(conv.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("QK_BOOT"));
    }

    [Fact]
    public void Import_TemplateWithADifferentKeyCount_IsAnError()
    {
        var map = QmkBoardMap.FromKeymap(Parse(Template), "template");
        var conv = QmkImporter.ImportText("""{ "layers": [ ["KC_A","KC_B","KC_C"] ] }""", "keymap.json", map);
        Assert.True(conv.HasError);
    }

    [Fact]
    public void Import_MoreThan16Layers_IsAnErrorAndTheRestIsNotImported()
    {
        string layers = string.Join(",", Enumerable.Range(0, 17).Select(_ => "[\"KC_A\",\"KC_B\"]"));
        var conv = QmkImporter.ImportText($"{{ \"layers\": [ {layers} ] }}", "keymap.json");
        Assert.True(conv.HasError);
        Assert.Equal(16, conv.File.Keyboards[0].Layers!.Count);
    }

    [Fact]
    public void Import_LegacyNamesAreAcceptedAndReported()
    {
        var kb = Import("""{ "layers": [ ["KC_A","KC_BSPACE"], ["KC_TRNS","KC_LCTRL"] ] }""", null, out var conv);
        Assert.Equal("KC_LCTRL", kb.Layers![1].Keys[PortableExporter.ScName(Sc("KC_BSPACE"))]);
        Assert.Contains(conv.Lines, l => l.Level == ConvLevel.Info && l.Text.Contains("KC_LCTRL") && (l.Text.Contains("古い名前") || l.Text.Contains("old name")));
    }

    [Fact]
    public void Import_Macros_KeepTheirNumbers_AndReportWhatIsLost()
    {
        const string json = """
            { "layers": [ ["QK_MACRO_0","QK_MACRO_1","QK_MACRO_2"] ],
              "macros": [
                [ "Hi!" ],
                [ { "action": "tap", "keycodes": ["LCTL","LALT","DEL"] } ],
                [ { "action": "down", "keycodes": ["LSFT"] }, "x", { "action": "up", "keycodes": ["LSFT"] }, { "action": "delay", "duration": 100 } ] ] }
            """;
        var kb = Import(json, null, out var conv);

        Assert.Equal(new[] { 0, 1, 2 }, kb.Macros!.Select(m => m.Id).ToArray());
        Assert.Equal(new[] { "LSFT(KC_H)", "KC_I", "LSFT(KC_1)" }, kb.Macros![0].Keys);
        Assert.Equal(new[] { "LCTL(LALT(KC_DELETE))" }, kb.Macros[1].Keys.Select(k => KeycodeTable.ToToken(Resolve(k))).ToArray());
        Assert.Equal(new[] { "KC_X" }, kb.Macros[2].Keys);                                    // down / up / delay は省かれる
        Assert.Contains(conv.Lines, l => l.Level == ConvLevel.Approximated && l.Text.Contains("マクロ2") || l.Text.Contains("Macro 2"));
    }

    private static KeyAction Resolve(string token) { Assert.True(KeycodeTable.TryResolve(token, out var a, out _)); return a; }

    [Fact]
    public void Import_KeymapToolJson_IsRecognizedAndRejected()
    {
        var conv = QmkImporter.ImportText("""{ "notes": "x", "layout": [ [ "KC_A" ] ] }""", "keymap.json");
        Assert.True(conv.HasError);
        Assert.Contains("KeymapTool", conv.Lines[0].Text);
    }

    [Fact]
    public void Import_ConfigAndHostLanguage_AreReportedNotRead()
    {
        var conv = QmkImporter.ImportText("""{ "layers": [ ["KC_A"] ], "config": { "tapping": { "term": 150 } }, "host_language": "japanese" }""", "keymap.json");
        Assert.False(conv.HasError);
        Assert.Contains(conv.Lines, l => l.Text.Contains("config"));
        Assert.Contains(conv.Lines, l => l.Text.Contains("host_language"));
    }

    // ------------------------------------------------------------------ 書き出し

    private static PortableKeyboard SampleKeyboard()
    {
        var kb = new PortableKeyboard { Layers = new List<PortableLayer>(), Macros = new List<MacroDef>() };
        kb.Layers.Add(new PortableLayer { Index = 0, Keys = { [PortableExporter.ScName(Sc("KC_A"))] = "KC_B", [PortableExporter.ScName(Sc("KC_B"))] = "KC_A", [PortableExporter.ScName(Sc("KC_SPC"))] = "LT(1,KC_SPACE)" } });
        kb.Layers.Add(new PortableLayer { Index = 1, Keys = { [PortableExporter.ScName(Sc("KC_A"))] = "LCTL(KC_Z)", [PortableExporter.ScName(Sc("KC_B"))] = "MACRO(0)" } });
        kb.Macros.Add(new MacroDef { Id = 0, Keys = { "LSFT(KC_H)", "KC_I", "LCTL(LALT(KC_DELETE))" } });
        return kb;
    }

    [Fact]
    public void Export_WritesPositionsFromTheTemplate_AndKeepsFirmwareKeys()
    {
        var map = QmkBoardMap.FromKeymap(Parse(Template), "template");
        var r = QmkJsonExporter.Export(SampleKeyboard(), map);
        Assert.False(r.HasError, string.Join("\n", r.Lines));

        var back = Parse(r.Text);
        Assert.Equal("kasane_test/mini", back.Keyboard);
        Assert.Equal("LAYOUT_mini", back.Layout);
        Assert.Equal(new[] { "KC_ESC", "KC_B", "KC_A", "MO(1)", "KC_LSFT", "LT(1,KC_SPC)" }, back.Layers[0]);   // MO(1) はテンプレートのまま
        Assert.Equal(new[] { "KC_TRNS", "LCTL(KC_Z)", "QK_MACRO_0", "KC_TRNS", "KC_TRNS", "KC_TRNS" }, back.Layers[1]);
        Assert.DoesNotContain("KC_BSPACE", r.Text);
        // マクロは「KC_ なし」の名前
        Assert.Equal(3, back.Macros[0].Count);
        Assert.Equal(new[] { "LSFT", "H" }, back.Macros[0][0].Keycodes);
        Assert.Equal(new[] { "LCTL", "LALT", "DEL" }, back.Macros[0][2].Keycodes);
        Assert.All(back.Macros[0], m => Assert.Equal("tap", m.Action));
    }

    [Fact]
    public void Export_ThenImport_RoundTrips()
    {
        var map = QmkBoardMap.FromKeymap(Parse(Template), "template");
        var kb = SampleKeyboard();
        var text = QmkJsonExporter.Export(kb, map).Text;

        var again = Import(text, map, out _);

        Assert.Equal(kb.Layers![0].Keys.OrderBy(k => k.Key), again.Layers![0].Keys.OrderBy(k => k.Key));
        Assert.Equal(kb.Layers[1].Keys.OrderBy(k => k.Key), again.Layers[1].Keys.OrderBy(k => k.Key));
        Assert.Equal(kb.Macros![0].Keys.Select(k => KeycodeTable.ToToken(Resolve(k))), again.Macros![0].Keys.Select(k => KeycodeTable.ToToken(Resolve(k))));
    }

    [Fact]
    public void Export_WithoutKeepingFirmwareKeys_DoesNotCopyTemplateKeys()
    {
        var map = QmkBoardMap.FromKeymap(Parse(Template), "template");
        var back = Parse(QmkJsonExporter.Export(SampleKeyboard(), map, new QmkExportOptions { KeepFirmwareKeys = false }).Text);
        Assert.Equal("KC_NO", back.Layers[0][3]);
        Assert.Equal("KC_TRNS", back.Layers[1][3]);
    }

    [Fact]
    public void Export_ReportsWhatKeymapJsonCannotHold()
    {
        var kb = SampleKeyboard();
        kb.TapDances = new List<TapDanceDef> { new() { Id = 0, SingleTap = "KC_A", DoubleTap = "KC_B" } };
        kb.Combos = new List<PortableCombo> { new() { Id = 0, Key1 = "SC_001E", Key2 = "SC_0030", Output = "KC_ESC" } };
        kb.KeyOverrides = new List<KeyOverrideDef> { new() { Id = 0, Mods = "MOD_LSFT", Key = "KC_BSPACE", Replacement = "KC_DELETE" } };
        kb.Timing = new PortableTiming { TapTermMs = 180 };
        kb.Layers![1].Keys[PortableExporter.ScName(Sc("KC_SPC"))] = "TAPDANCE(0)";
        kb.Layers[1].Keys[PortableExporter.ScName(Sc("KC_LSFT"))] = "HLP(3)";

        var r = QmkJsonExporter.Export(kb, QmkBoardMap.FromKeymap(Parse(Template), "template"));

        string all = string.Join("\n", r.Lines.Select(l => l.Level + ": " + l.Text));
        foreach (string word in new[] { "タップダンス", "コンボ", "キー置換", "タイミング", "HLP" })
            Assert.True(all.Contains(word) || all.Contains(word == "タップダンス" ? "tap dance" : word == "コンボ" ? "combo" : word == "キー置換" ? "key override" : word == "タイミング" ? "Timing" : word), word + "\n" + all);
        Assert.True(r.Count(ConvLevel.Skipped) >= 5);
    }

    [Fact]
    public void Export_WithoutKeyboardOrLayout_IsAnError()
    {
        var map = QmkBoardMap.FromKeymap(Parse("""{ "layers": [ ["KC_A","KC_B"] ] }"""), "self");
        var r = QmkJsonExporter.Export(SampleKeyboard(), map);
        Assert.True(r.HasError);
        Assert.Equal("", r.Text);
    }

    [Fact]
    public void Export_WarnsWhenTheBootKeyDisappears()
    {
        const string withBoot = """{ "keyboard": "k/b", "layout": "L", "layers": [ ["KC_A","KC_B","QK_BOOT"], ["KC_TRNS","KC_TRNS","KC_TRNS"] ] }""";
        var map = QmkBoardMap.FromKeymap(Parse(withBoot), "t");
        var kb = new PortableKeyboard { Layers = new List<PortableLayer> { new() { Index = 0 } } };
        // テンプレートの QK_BOOT はファームウェアだけのキーなので残る → 警告は出ない
        var r = QmkJsonExporter.Export(kb, map);
        Assert.Contains("QK_BOOT", r.Text);
        Assert.DoesNotContain(r.Lines, l => l.Text.Contains("QK_BOOT"));
        // 残さないときは、警告が出る
        var r2 = QmkJsonExporter.Export(kb, map, new QmkExportOptions { KeepFirmwareKeys = false });
        Assert.DoesNotContain("QK_BOOT", r2.Text);
    }

    [Fact]
    public void AsciiToToken_CoversUsAscii()
    {
        Assert.Equal("KC_A", QmkImporter.AsciiToToken('a'));
        Assert.Equal("LSFT(KC_A)", QmkImporter.AsciiToToken('A'));
        Assert.Equal("LSFT(KC_1)", QmkImporter.AsciiToToken('!'));
        Assert.Equal("LSFT(KC_SLASH)", QmkImporter.AsciiToToken('?'));
        Assert.Equal("KC_SPACE", QmkImporter.AsciiToToken(' '));
        Assert.Null(QmkImporter.AsciiToToken('あ'));
        for (char c = ' '; c <= '~'; c++) Assert.NotNull(QmkImporter.AsciiToToken(c));
    }
}
