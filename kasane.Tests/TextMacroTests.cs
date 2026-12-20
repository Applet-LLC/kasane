using System.Text.Json;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Layout;
using Kasane.Model;
using Kasane.Model.Portable;
using Xunit;

namespace Kasane.Tests;

/// <summary>テキストマクロ（平文を、出力配列の翻訳表でキーの手順にする）。</summary>
public class TextMacroTests
{
    private static readonly KeyboardLayout Layout = LayoutFixture.TenKey;

    private static List<MacroStep> Steps(string text, string table, out bool ok, out string bad)
    {
        var steps = new List<MacroStep>();
        ok = TextMacro.TryToSteps(text, TextLayoutTable.Builtin(table), steps, out bad);
        return steps;
    }

    private static string Tokens(List<MacroStep> steps) => string.Join(" ", ProjectService.MacroTokensFromSteps(steps));

    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "kasane-textlayout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void At_IsOneKeyOnJis_AndShiftedOnUs()
    {
        var jis = Steps("@", "jis", out bool ok1, out _);
        Assert.True(ok1);
        Assert.Equal(new[] { new MacroStep(0x1A, false), new MacroStep(0x1A, true) }, jis);

        var us = Steps("@", "us", out bool ok2, out _);
        Assert.True(ok2);
        Assert.Equal(new[] { new MacroStep(0x2A, false), new MacroStep(0x03, false), new MacroStep(0x03, true), new MacroStep(0x2A, true) }, us);
    }

    [Fact]
    public void MixedTextAndKeys()
    {
        var steps = Steps("A_b\n{KC_ENTER}{LCTL(KC_V)}", "us", out bool ok, out _);
        Assert.True(ok);
        Assert.Equal("LSFT(KC_A) LSFT(KC_MINUS) KC_B KC_ENTER KC_ENTER LCTL(KC_V)", Tokens(steps));
    }

    [Fact]
    public void LineBreaksAndTab()
    {
        Assert.Equal("KC_ENTER KC_TAB KC_ENTER", Tokens(Steps("\r\n\t\r", "jis", out bool ok, out _)));
        Assert.True(ok);
    }

    [Fact]
    public void KanaCannotBeTyped()
    {
        Steps("a\u3042", "jis", out bool ok, out string bad);
        Assert.False(ok);
        Assert.Equal("\u3042", bad);
    }

    [Fact]
    public void FullWidthAscii_IsTreatedAsHalfWidth()
    {
        Assert.Equal(Steps("@a", "jis", out _, out _), Steps("\uFF20\uFF41", "jis", out bool ok, out _));
        Assert.True(ok);
    }

    [Fact]
    public void TooLong_IsAnError()
    {
        var macro = new MacroDef { Id = 3, Text = new string('a', 33) };
        var errors = new List<string>();
        ProjectService.MacroSteps(macro, TextLayoutTable.Builtin("jis"), errors);
        Assert.Single(errors);
        Assert.Contains("66", errors[0]);
        Assert.Empty(Errors(new MacroDef { Id = 3, Text = new string('a', 32) }));
        // Shift が要る文字は 4 ステップ。
        Assert.Single(Errors(new MacroDef { Id = 3, Text = new string('A', 17) }));
        Assert.Empty(Errors(new MacroDef { Id = 3, Text = new string('A', 16) }));
    }

    private static List<string> Errors(MacroDef m)
    {
        var errors = new List<string>();
        ProjectService.MacroSteps(m, TextLayoutTable.Builtin("us"), errors);
        return errors;
    }

    [Fact]
    public void UntypableCharacter_ReportsLayoutName()
    {
        var errors = new List<string>();
        ProjectService.MacroSteps(new MacroDef { Id = 3, Text = "\u3042" }, TextLayoutTable.Builtin("us"), errors);
        Assert.Contains("\u3042", errors.Single());
        Assert.Contains("us", errors.Single());
    }

    [Fact]
    public void MacroTokensFromSteps_ReturnsShiftedKeys()
    {
        Assert.Equal("LSFT(KC_2)", Tokens(Steps("@", "us", out _, out _)));
    }

    [Fact]
    public void FromTokens_TurnsKeysIntoCharacters()
    {
        var us = TextLayoutTable.Builtin("us");
        Assert.Equal("a@{KC_ENTER}", TextMacro.FromTokens(new[] { "KC_A", "LSFT(KC_2)", "KC_ENTER" }, us));
        Assert.Equal("a@{KC_ENTER}", TextMacro.FromTokens(new[] { "KC_A", "KC_LBRACKET", "KC_ENTER" }, TextLayoutTable.Builtin("jis")));
        Assert.Equal("{LCTL(KC_V)}", TextMacro.FromTokens(new[] { "LCTL(KC_V)" }, us));
    }

    // ---- ResolveTextLayout ----

    [Theory]
    [InlineData("jp109", null, "jis")]
    [InlineData("Thinkpad_JP", null, "jis")]
    [InlineData("us104", null, "us")]
    [InlineData("us104", "auto", "us")]
    [InlineData("us104", "jis", "jis")]
    [InlineData("jp109", "us", "us")]
    public void ResolveTextLayout_PicksTheTable(string layoutName, string? setting, string expected)
    {
        var p = new KeymapProject { LayoutName = layoutName, TextLayout = setting };
        Assert.Equal(expected, ProjectService.ResolveTextLayout(p, out var error)!.Id);
        Assert.Null(error);
    }

    [Fact]
    public void ResolveTextLayout_UnknownId_IsAnErrorAndNeverFallsBack()
    {
        var p = new KeymapProject { LayoutName = "jp109", TextLayout = "nonexistent-layout" };
        Assert.Null(ProjectService.ResolveTextLayout(p, out var error, TempDir()));
        Assert.Contains("nonexistent-layout", error);
    }

    // ---- TextLayoutTable ----

    [Fact]
    public void UserTable_IsLoadedAndOverridesBuiltin()
    {
        string dir = TempDir();
        string tl = Path.Combine(dir, "text-layouts");
        Directory.CreateDirectory(tl);
        File.WriteAllText(Path.Combine(tl, "de.json"), """
            { "Id": "de", "Name": "Deutsch", "Chars": { "a": "KC_A", "z": "KC_Y", "@": "RALT(KC_Q)", "^": ["KC_GRAVE", "KC_SPACE"] } }
            """);
        File.WriteAllText(Path.Combine(tl, "us.json"), """
            { "Id": "us", "Name": "My US", "Chars": { "a": "KC_B" } }
            """);

        Assert.Contains(TextLayoutTable.ListAvailable(dir), t => t.Id == "de");
        var de = TextLayoutTable.Load("de", dir)!;
        var steps = new List<MacroStep>();
        Assert.True(TextMacro.TryToSteps("z^", de, steps, out _));
        Assert.Equal("KC_Y KC_GRAVE KC_SPACE", Tokens(steps));

        Assert.Equal("My US", TextLayoutTable.Load("us", dir)!.Name);
        Assert.Equal(1, TextLayoutTable.ListAvailable(dir).Count(t => t.Id == "us"));
        Assert.NotEqual("My US", TextLayoutTable.Builtin("us").Name);
    }

    [Fact]
    public void Validate_RejectsBadTokensAndBrokenJson()
    {
        string dir = TempDir();
        string good = Path.Combine(dir, "good.json"), badToken = Path.Combine(dir, "badtoken.json"), broken = Path.Combine(dir, "broken.json"), tooLong = Path.Combine(dir, "long.json");
        File.WriteAllText(good, """{ "Id": "g", "Chars": { "a": "KC_A" } }""");
        File.WriteAllText(badToken, """{ "Id": "b", "Chars": { "a": "KC_NOPE" } }""");
        File.WriteAllText(broken, "{ not json");
        File.WriteAllText(tooLong, "{ \"Id\": \"l\", \"Chars\": { \"a\": [" + string.Join(",", Enumerable.Repeat("\"LSFT(KC_A)\"", 20)) + "] } }");

        var errors = new List<string>();
        Assert.NotNull(TextLayoutTable.ValidateFile(good, errors));
        Assert.Empty(errors);
        TextLayoutTable.ValidateFile(badToken, errors);
        Assert.Single(errors);
        Assert.Null(TextLayoutTable.ValidateFile(broken, errors));
        Assert.Equal(2, errors.Count);
        TextLayoutTable.ValidateFile(tooLong, errors);
        Assert.Equal(3, errors.Count);
    }

    [Fact]
    public void BuiltinTables_AreValid()
    {
        foreach (var id in new[] { "jis", "us" })
        {
            var errors = new List<string>();
            TextLayoutTable.Builtin(id).Validate(errors);
            Assert.Empty(errors);
        }
    }

    // ---- Compile / 保存 / ポータブル ----

    private static KeymapProject Project(string layoutName, string? textLayout = null)
    {
        var p = ProjectService.CreateDefault(0xCDEC0020, "HID\\VID_T", Layout, bundled: true);
        p.LayoutName = layoutName;
        p.TextLayout = textLayout;
        p.Macros.Add(new MacroDef { Id = 1, Text = "a@b.c{KC_ENTER}" });
        return p;
    }

    [Fact]
    public void Compile_TranslatesForTheKeyboardLayout()
    {
        var jis = ProjectService.Compile(Project("jp109"), Layout).Macros[1];
        Assert.Equal("KC_A KC_LBRACKET KC_B KC_DOT KC_C KC_ENTER", Tokens(jis.ToList()));

        var us = ProjectService.Compile(Project("jp109", "us"), Layout).Macros[1];
        Assert.Equal("KC_A LSFT(KC_2) KC_B KC_DOT KC_C KC_ENTER", Tokens(us.ToList()));
    }

    [Fact]
    public void Compile_UnknownTextLayout_Fails()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(Project("jp109", "nonexistent-layout"), Layout));
        Assert.Contains("nonexistent-layout", ex.Message);
    }

    [Fact]
    public void Compile_NoTextMacro_DoesNotNeedTheTable()
    {
        var p = ProjectService.CreateDefault(0xCDEC0021, "HID\\VID_T", Layout, bundled: true);
        p.TextLayout = "nonexistent-layout";
        p.Macros.Add(new MacroDef { Id = 1, Keys = new List<string> { "KC_A" } });
        Assert.Equal(2, ProjectService.Compile(p, Layout).Macros[1].Count);
    }

    [Fact]
    public void Compile_UntypableCharacter_Fails()
    {
        var p = Project("us104");
        p.Macros[0].Text = "\u3042";
        Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(p, Layout));
    }

    [Fact]
    public void HasContent_FollowsTheKind()
    {
        Assert.False(new MacroDef().HasContent);
        Assert.True(new MacroDef { Keys = { "KC_A" } }.HasContent);
        Assert.False(new MacroDef { Text = "" }.HasContent);
        Assert.True(new MacroDef { Text = "x" }.HasContent);
    }

    [Fact]
    public void ProjectJson_RoundTripsTextAndLayout_AndReadsOldFiles()
    {
        string dir = TempDir();
        var p = Project("jp109", "us");
        ProjectService.Save(p, dir);
        var back = ProjectService.TryLoad(p.UniqId, dir)!;
        Assert.Equal("a@b.c{KC_ENTER}", back.Macros[0].Text);
        Assert.Equal("us", back.TextLayout);

        // 古いファイル（Text も TextLayout も無い）。
        var old = JsonSerializer.Deserialize<KeymapProject>("""{ "LayoutName": "x", "Macros": [ { "Id": 2, "Keys": ["KC_A"] } ] }""")!;
        Assert.Null(old.TextLayout);
        Assert.Null(old.Macros[0].Text);
        Assert.True(old.Macros[0].HasContent);
        // キー列マクロは、Text を書かない。
        Assert.DoesNotContain("\"Text\"", JsonSerializer.Serialize(old.Macros[0]));
    }

    [Fact]
    public void Portable_RoundTripsTextMacros_AndMatchesDuplicates()
    {
        var src = Project("jp109", "us");
        var kb = PortableExporter.ExportKeyboard(src, Layout, null, new ExportOptions(), new PortableReport());
        Assert.Equal("us", kb.TextLayout);

        var target = ProjectService.CreateDefault(0xCDEC0022, "HID\\VID_T", Layout, true);
        var res = PortableImporter.Import(kb, target, Layout, null, null, new ImportOptions(), layerScope: false);
        Assert.False(res.Report.HasErrors);
        Assert.Equal("a@b.c{KC_ENTER}", target.Macros.Single().Text);
        Assert.Empty(target.Macros.Single().Keys);
        Assert.Equal("us", target.TextLayout);

        // 追加で同じものを読むと、同じ内容として扱う。キー列マクロとは別のものとして足す。
        var again = new ImportOptions { Mode = ImportMode.Append };
        var res2 = PortableImporter.Import(kb, target, Layout, null, null, again, layerScope: false);
        Assert.Single(target.Macros);
        Assert.False(res2.Report.HasErrors);
    }

    [Fact]
    public void EffectiveMacroTokens_TranslatesTextMacros()
    {
        var p = Project("jp109");
        Assert.Equal(new[] { "KC_A", "KC_LBRACKET", "KC_B", "KC_DOT", "KC_C", "KC_ENTER" }, ProjectService.EffectiveMacroTokens(p, p.Macros[0]));
        var keys = new MacroDef { Id = 2, Keys = { "KC_X" } };
        Assert.Equal(new[] { "KC_X" }, ProjectService.EffectiveMacroTokens(p, keys));
    }
}
