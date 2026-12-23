using Kasane.Export.Nodoka;
using Kasane.Import;
using Kasane.Import.Nodoka;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Tests;

/// <summary>のどかの設定への書き出し（docs/IMPORT-NODOKA.md）。書き出したものを、取り込みで読み戻して確かめる。</summary>
public class NodokaExportTests
{
    private sealed class NoFiles : INodokaFiles
    {
        public (string Path, string Text)? Open(string name, string? includedFrom) => null;
    }

    private static ImportConversion Read(string text) => NodokaImporter.ImportText("out.nodoka", text, Array.Empty<string>(), new NoFiles());

    private static PortableKeyboard Kb(ImportConversion c) => c.File.Keyboards[0];

    private static Dictionary<string, string> Layer(ImportConversion c, int layer) => Kb(c).Layers![layer].Keys;

    private static int LayerOf(string token, string name, string tail) =>
        int.Parse(token[(name.Length + 1)..^tail.Length]);

    private static PortableKeyboard Sample() => new()
    {
        Name = "test",
        Layers = new()
        {
            new PortableLayer { Index = 0, Keys = new()
            {
                ["SC_001E"] = "KC_A",                       // そのまま（書かない）
                ["SC_003A"] = "KC_LCTRL",                   // CapsLock → 左 Ctrl（def subst）
                ["SC_002D"] = "KC_Y",                       // X → Y
                ["SC_002C"] = "LSFT(KC_8)",                 // Z → Shift+8
                ["SC_002E"] = "KC_NO",                      // C → 何もしない
                ["SC_0039"] = "LT(1,KC_SPACE)",             // Space: タップは Space、押し続けるとレイヤー1
                ["SC_0021"] = "MT(MOD_LSFT,KC_F)",          // F: タップは F、押し続けると Shift
                ["SC_0020"] = "MACRO(0)",                   // D → H, Shift+I
                ["SC_0022"] = "TAPDANCE(0)",                // G → 1回 X、2回 Y
                ["SC_0023"] = "TAPDANCE(1)",                // H → タップ J、ホールド Ctrl
                ["SC_E048"] = "MO(1)",                      // ↑ を押している間、レイヤー1
                ["SC_0010"] = "TG(2)",                      // Q: レイヤー2 の切り替え
                ["SC_0011"] = "OSL(3)",                     // W: 次の1キーだけレイヤー3
                ["SC_0012"] = "OSM(MOD_LCTL)",              // E: 次の1キーに Ctrl
            } },
            new PortableLayer { Index = 1, Name = "nav", Keys = new() { ["SC_001E"] = "KC_LEFT", ["SC_001F"] = "KC_DOWN", ["SC_0020"] = "KC_UP", ["SC_0021"] = "KC_RIGHT" } },
            new PortableLayer { Index = 2, Name = "num", Keys = new() { ["SC_0024"] = "KC_1" } },
            new PortableLayer { Index = 3, Name = "prefix", Keys = new() { ["SC_0025"] = "KC_2" } },
        },
        Macros = new() { new() { Id = 0, Keys = new() { "KC_H", "LSFT(KC_I)" } } },
        TapDances = new()
        {
            new() { Id = 0, SingleTap = "KC_X", DoubleTap = "KC_Y" },
            new() { Id = 1, SingleTap = "KC_J", SingleHold = "KC_LCTRL" },
        },
        Combos = new() { new PortableCombo { Id = 0, Key1 = "SC_0026", Key2 = "SC_0027", Output = "KC_ESCAPE" } },
        KeyOverrides = new() { new() { Id = 0, Mods = "MOD_LSFT", Key = "KC_BSPACE", Replacement = "KC_DELETE" } },
        Timing = new PortableTiming { TapTermMs = 180, ComboTermMs = 40, TapDanceTermMs = 220 },
    };

    [Fact]
    public void Export_WritesDefinitionsAndBlocks()
    {
        var e = NodokaExporter.Export(Sample(), "test");
        Assert.DoesNotContain(e.Lines, l => l.Level == ConvLevel.Error);
        Assert.Contains("def key LeftControl LControl LCtrl = 0x1d", e.Text);
        Assert.Contains("def key Up = E0-0x48", e.Text);
        Assert.Contains("def mod shift = LShift RShift", e.Text);
        Assert.Contains("def subst *CapsLock = *LeftControl", e.Text);
        Assert.Contains("key *X = *Y", e.Text);
        Assert.Contains("key *Z = S-_8", e.Text);
        Assert.Contains("key *C = &Ignore", e.Text);
        Assert.Contains("mod M0 = !!Space", e.Text);
        Assert.Contains("mod M0 = !Up", e.Text);
        Assert.Contains("taphold F tap=F hold=LeftShift", e.Text);
        Assert.Contains("key *D = H S-I", e.Text);
        Assert.Contains("tapdance G tap1=X tap2=Y", e.Text);
        Assert.Contains("taphold H tap=J hold=LeftControl", e.Text);
        Assert.Contains("key *Q = &Toggle(Lock0)", e.Text);
        Assert.Contains("key *W = &Prefix(prefix)", e.Text);
        Assert.Contains("key *E = &EditNextModifier(C-)", e.Text);
        Assert.Contains("key M0-*A = *Left", e.Text);
        Assert.Contains("key L0-*J = *_1", e.Text);
        Assert.Contains("keymap prefix", e.Text);
        Assert.Contains("combo L Semicolon = Esc", e.Text);
        Assert.Contains("key S-BackSpace = Delete", e.Text);
        Assert.Contains("def option TapHoldThreshold = 180", e.Text);
        Assert.Contains("def option ComboWindow = 40", e.Text);
        Assert.Contains("def option TapDanceTimeout = 220", e.Text);
        Assert.DoesNotContain("\r", e.Text);
    }

    [Fact]
    public void Export_ThenImport_RoundTrips()
    {
        var original = Sample();
        var e = NodokaExporter.Export(original);
        var c = Read(e.Text);
        Assert.DoesNotContain(c.Lines, l => l.Level is ConvLevel.Error or ConvLevel.Skipped);
        var l0 = Layer(c, 0);
        Assert.Equal("KC_LCTRL", l0["SC_003A"]);
        Assert.Equal("KC_Y", l0["SC_002D"]);
        Assert.Equal("LSFT(KC_8)", l0["SC_002C"]);
        Assert.Equal("KC_NO", l0["SC_002E"]);
        // レイヤーの番号は、取り込みで振り直される。呼び出し先のレイヤーの中身で確かめる。
        int nav = LayerOf(l0["SC_0039"], "LT", ",KC_SPACE)");
        Assert.Equal(nav, LayerOf(l0["SC_E048"], "MO", ")"));
        Assert.Equal("MT(MOD_LSFT,KC_F)", l0["SC_0021"]);
        Assert.False(l0.ContainsKey("SC_001E"));
        var kb = Kb(c);
        Assert.Equal(new[] { "KC_H", "LSFT(KC_I)" }, kb.Macros![0].Keys);
        string tdKey = l0["SC_0022"];
        Assert.StartsWith("TAPDANCE(", tdKey);
        Assert.Contains(kb.TapDances!, t => t.SingleTap == "KC_X" && t.DoubleTap == "KC_Y");
        Assert.Equal("MT(MOD_LCTL,KC_J)", l0["SC_0023"]); // タップ J・ホールドが修飾キーのタップダンスは、MT になる
        // レイヤー: MO(1) の nav、TG の num、OSL の prefix。番号は取り込みで振り直されるので、中身で探す。
        Assert.Equal("KC_LEFT", kb.Layers![nav].Keys["SC_001E"]);
        Assert.Equal("KC_DOWN", kb.Layers[nav].Keys["SC_001F"]);
        Assert.Equal("KC_RIGHT", kb.Layers[nav].Keys["SC_0021"]);
        Assert.Contains(kb.Layers!, l => l.Keys.GetValueOrDefault("SC_0024") == "KC_1");
        Assert.Contains(kb.Layers!, l => l.Keys.GetValueOrDefault("SC_0025") == "KC_2");
        Assert.Matches(@"^TG\(\d+\)$", l0["SC_0010"]);
        Assert.Matches(@"^OSL\(\d+\)$", l0["SC_0011"]);
        Assert.Equal("OSM(MOD_LCTL)", l0["SC_0012"]);
        Assert.Equal("KC_ESCAPE", Assert.Single(kb.Combos!).Output);
        Assert.Equal("KC_DELETE", kb.KeyOverrides![0].Replacement);
        Assert.Equal(180u, kb.Timing!.TapTermMs);
        Assert.Equal(40u, kb.Timing.ComboTermMs);
        Assert.Equal(220u, kb.Timing.TapDanceTermMs);
    }

    [Fact]
    public void Export_HelperActions_AndTriggers_RoundTrip()
    {
        var kb = new PortableKeyboard
        {
            Layers = new() { new PortableLayer { Index = 0, Keys = new() { ["SC_0031"] = "HLP(1)", ["SC_0032"] = "HLP(2)" } } },
            Helper = new HelperConfig
            {
                Actions =
                {
                    new HelperAction { Id = 1, Name = "メモ帳", Action = new HelperActionBody { Type = HelperActionBody.Launch, Path = @"C:\Windows\notepad.exe", Args = "a b" } },
                    new HelperAction { Id = 2, Name = "文字", Action = new HelperActionBody { Type = HelperActionBody.Sequence, Steps = new() { new HelperStep { Text = "こんにちは\"x\"" }, new HelperStep { DelayMs = 50 }, new HelperStep { Key = "KC_ENTER" } } } },
                },
                Triggers = { new HelperTrigger { Key = "KC_P", Mods = "MOD_LGUI", Action = new HelperActionBody { Type = HelperActionBody.Launch, Path = "calc.exe" } } },
            },
        };
        var e = NodokaExporter.Export(kb);
        Assert.Contains(@"&ShellExecute(""open"", ""C:\\Windows\\notepad.exe"", ""a b"", """")", e.Text);
        Assert.Contains("key W-P = &ShellExecute(\"open\", \"calc.exe\", \"\", \"\")", e.Text);
        var c = Read(e.Text);
        var back = Kb(c);
        Assert.DoesNotContain(c.Lines, l => l.Level is ConvLevel.Error or ConvLevel.Skipped);
        var actions = back.Helper!.Actions;
        Assert.Contains(actions, a => a.Action.Type == HelperActionBody.Launch && a.Action.Path == @"C:\Windows\notepad.exe" && a.Action.Args == "a b");
        var seq = actions.Single(a => a.Action.Type == HelperActionBody.Sequence).Action.Steps!;
        Assert.Equal("こんにちは\"x\"", seq[0].Text);
        Assert.Equal(50, seq[1].DelayMs);
        Assert.Equal("KC_ENTER", seq[2].Key);
        var trigger = Assert.Single(back.Helper.Triggers);
        Assert.Equal("KC_P", trigger.Key);
        Assert.Equal("MOD_LGUI", trigger.Mods);
    }

    [Fact]
    public void Export_AppLayerRule_BecomesWindow_AndRoundTrips()
    {
        var kb = new PortableKeyboard
        {
            Layers = new()
            {
                new PortableLayer { Index = 0, Keys = new() },
                new PortableLayer { Index = 1, Name = "editor", Keys = new() { ["SC_001E"] = "KC_B", ["SC_001F"] = "KC_C" } },
                new PortableLayer { Index = 2, Name = "browser", Keys = new() { ["SC_001E"] = "KC_D" } },
            },
            Helper = new HelperConfig
            {
                AppLayerRules =
                {
                    new AppLayerRule { Name = "Editor", Layers = new() { 1 }, Match = new AppMatch { NodokaClass = "^Notepad$" } },
                    new AppLayerRule { Name = "Browser", Layers = new() { 2 }, Match = new AppMatch { NodokaClass = "Chrome_.*", NodokaTitle = "a/b" } },
                    new AppLayerRule { Name = "Locale", Layers = new() { 1 }, Match = new AppMatch { NodokaClass = "x", InputLocales = new() { "0409" } } },
                    new AppLayerRule { Name = "Exe", Layers = new() { 1 }, Match = new AppMatch { Exe = "foo.exe" } },
                },
            },
        };
        var e = NodokaExporter.Export(kb);
        Assert.Contains("window Editor /^Notepad$/", e.Text);
        Assert.Contains(@"window Browser (/Chrome_.*/ && /a\/b/)", e.Text);
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("Exe"));
        // 書けない条件（入力言語など）を落とすと、元より広く効く規則になるので、規則ごと飛ばす。
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("Locale"));
        var c = Read(e.Text);
        Assert.DoesNotContain(c.Lines, l => l.Level is ConvLevel.Error);
        var rules = Kb(c).Helper!.AppLayerRules;
        Assert.Equal(2, rules.Count);
        // kasane は上の規則が先。元の順（Editor、Browser）に戻る。
        Assert.Equal("Editor", rules[0].Name);
        Assert.Equal("^Notepad$", rules[0].Match.NodokaClass);
        Assert.Equal("Browser", rules[1].Name);
        Assert.Equal("a/b", rules[1].Match.NodokaTitle);
        int editor = rules[0].Layers.Single();
        Assert.Equal("KC_B", Kb(c).Layers![editor].Keys["SC_001E"]);
    }

    [Fact]
    public void Export_ReportsWhatCannotBeExported()
    {
        var kb = new PortableKeyboard
        {
            Layers = new()
            {
                new PortableLayer { Index = 0, Keys = new() { ["SC_001E"] = "TO(1)", ["SC_001F"] = "MARK(on)", ["SC_0020"] = "HLP(1)" } },
                new PortableLayer { Index = 1, Keys = new() { ["SC_001E"] = "KC_B" } },
                new PortableLayer { Index = 5, Keys = new() { ["SC_001E"] = "KC_C" } },
            },
            Helper = new HelperConfig { Actions = { new HelperAction { Id = 1, Action = new HelperActionBody { Type = HelperActionBody.PauseToggle } } } },
            Nicola = new NicolaDef(),
        };
        var e = NodokaExporter.Export(kb);
        Assert.DoesNotContain(e.Lines, l => l.Level == ConvLevel.Error);
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("TO(1)"));
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("MARK"));
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("HLP(1)"));
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("NICOLA"));
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("OSL") && l.Text.Contains("5"));
        // 書き出せなかったものは、ファイルの先頭にコメントで残る
        Assert.StartsWith("# ", e.Text);
        Assert.Contains("MARK", e.Text[..e.Text.IndexOf("def key", StringComparison.Ordinal)]);
    }

    [Fact]
    public void Export_NoLayers_IsError() =>
        Assert.True(NodokaExporter.Export(new PortableKeyboard { Layers = new() }).HasError);

    [Fact]
    public void Export_KeyOverrideOnLayer_GoesIntoThatLayer()
    {
        var kb = new PortableKeyboard
        {
            Layers = new()
            {
                new PortableLayer { Index = 0, Keys = new() { ["SC_E048"] = "MO(1)" } },
                new PortableLayer { Index = 1, Keys = new() { ["SC_001E"] = "KC_B" } },
            },
            KeyOverrides = new() { new() { Id = 0, Mods = "MOD_LCTL", Key = "KC_H", Replacement = "KC_BSPACE", Layers = new() { 1 } } },
        };
        var e = NodokaExporter.Export(kb);
        Assert.Contains("key M0-C-H = BackSpace", e.Text);
        var c = Read(e.Text);
        var o = Assert.Single(Kb(c).KeyOverrides!);
        Assert.Equal("KC_H", o.Key);
        Assert.Equal("KC_BSPACE", o.Replacement);
        Assert.NotNull(o.Layers);
    }
}
