using Kasane.Import;
using Kasane.Import.Kanata;
using Kasane.Model.Portable;

namespace Kasane.Tests;

public class KanataTests
{
    private sealed class MemFiles : IKanataFiles
    {
        private readonly Dictionary<string, string> _files;
        public MemFiles(Dictionary<string, string>? files) => _files = files ?? new();
        public (string Path, string Text)? Open(string name, string includedFrom) =>
            _files.TryGetValue(name, out var t) ? (name, t) : null;
    }

    private static ImportConversion Run(string text, Dictionary<string, string>? files = null) =>
        KanataImporter.ImportText("main.kbd", text, new MemFiles(files));

    private static PortableKeyboard Kb(ImportConversion c) => c.File.Keyboards[0];
    private static Dictionary<string, string> Layer(ImportConversion c, int layer) => Kb(c).Layers![layer].Keys;

    // ---- S式 ----

    [Fact]
    public void Sexpr_ReadsCommentsStringsAndLines()
    {
        var errors = new List<string>();
        var nodes = KanataSexpr.Parse("f", ";; comment\n(a #| block\n comment |# b \"x y\" r#\"q\"z\"#)\n(c)", (_, m) => errors.Add(m));
        Assert.Empty(errors);
        Assert.Equal(2, nodes.Count);
        var first = Assert.IsType<SList>(nodes[0]);
        Assert.Equal(new[] { "a", "b", "\"x y\"", "\"q\"z\"" }, first.Items.Select(i => i.ToString()));
        Assert.Equal(2, first.Src.Line);
        Assert.Equal(4, nodes[1].Src.Line);
    }

    [Fact]
    public void Sexpr_ReportsUnclosedParen()
    {
        var errors = new List<string>();
        KanataSexpr.Parse("f", "(defsrc a", (_, m) => errors.Add(m));
        Assert.Single(errors);
    }

    // ---- 基本 ----

    [Fact]
    public void CapsTapHold_BecomesModTap_AndLayerToggle_BecomesMO()
    {
        var c = Run(@"
(defcfg process-unmapped-keys yes)
(defsrc caps a s d f)
(defalias
  cap (tap-hold 200 200 esc lctl)
  nav (layer-toggle navigation))
(deflayer base @cap a s d @nav)
(deflayer navigation _ left down up rght)
");
        Assert.DoesNotContain(c.Lines, l => l.Level == ConvLevel.Error);
        var base0 = Layer(c, 0);
        Assert.Equal("MT(MOD_LCTL,KC_ESCAPE)", base0["SC_003A"]);
        Assert.Equal("MO(1)", base0["SC_0021"]);
        Assert.False(base0.ContainsKey("SC_001E")); // a → a は書かない
        var nav = Layer(c, 1);
        Assert.Equal("KC_LEFT", nav["SC_001E"]);
        Assert.Equal("KC_RIGHT", nav["SC_0021"]);
        Assert.False(nav.ContainsKey("SC_003A")); // 透過
        Assert.Equal("navigation", Kb(c).Layers![1].Name);
        Assert.Equal(200u, Kb(c).Timing!.TapTermMs);
    }

    [Fact]
    public void HomeRowMods_AndLayerTap()
    {
        var c = Run(@"
(defvar tt 180)
(defsrc a s spc)
(deflayer base
  (tap-hold-release $tt $tt a lmet)
  (tap-hold 200 200 s (layer-while-held sym))
  (tap-hold 200 200 spc C-a))
(deflayer sym 1 2 3)
");
        var l0 = Layer(c, 0);
        Assert.Equal("MT(MOD_LGUI,KC_A)", l0["SC_001E"]);
        Assert.Equal("LT(1,KC_S)", l0["SC_001F"]);
        Assert.Equal("TAPDANCE(0)", l0["SC_0039"]);
        var td = Kb(c).TapDances![0];
        Assert.Equal("KC_SPACE", td.SingleTap);
        Assert.Equal("LCTL(KC_A)", td.SingleHold);
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Approximated && l.Text.Contains("tap-hold-release"));
        // 時間がまちまち(180, 200, 200)なので、多い方を使って報告する
        Assert.Equal(200u, Kb(c).Timing!.TapTermMs);
    }

    [Fact]
    public void PrefixesMultiOneShotSwitch()
    {
        var c = Run(@"
(defsrc a b c d e f)
(deflayer base C-S-z (multi lctl lalt del) (one-shot 500 lsft) (layer-switch other) XX (multi lctl (layer-while-held other)))
(deflayer other _ _ _ _ _ _)
");
        var l0 = Layer(c, 0);
        Assert.Equal("LCTL(LSFT(KC_Z))", l0["SC_001E"]);
        Assert.Equal("LCTL(LALT(KC_DELETE))", l0["SC_0030"]);
        Assert.Equal("OSM(MOD_LSFT)", l0["SC_002E"]);
        Assert.Equal("DF(1)", l0["SC_0020"]);
        Assert.Equal("KC_NO", l0["SC_0012"]);
        Assert.Equal("LM(1,MOD_LCTL)", l0["SC_0021"]);
    }

    [Fact]
    public void MacroTapDanceCmdUnicode()
    {
        var c = Run(@"
(defsrc a b c d)
(deflayer base (macro h 10 i) (tap-dance 250 (a b c d)) (cmd notepad.exe C:\x.txt) (unicode ★))
");
        var kb = Kb(c);
        var l0 = Layer(c, 0);
        Assert.Equal("MACRO(0)", l0["SC_001E"]);
        Assert.Equal(new[] { "KC_H", "KC_I" }, kb.Macros![0].Keys);
        Assert.Equal("TAPDANCE(0)", l0["SC_0030"]);
        Assert.Equal("KC_C", kb.TapDances![0].TripleTap);
        Assert.Equal(250u, kb.Timing!.TapDanceTermMs);
        Assert.Equal("HLP(1)", l0["SC_002E"]);
        Assert.Equal("notepad.exe", kb.Helper!.Actions[0].Action.Path);
        Assert.Equal("HLP(2)", l0["SC_0020"]);
        Assert.Equal("★", kb.Helper.Actions[1].Action.Text);
    }

    [Fact]
    public void ChordsAndOverrides()
    {
        var c = Run(@"
(defsrc j k l)
(deflayer base j k l)
(defchordsv2
  (j k) esc 50 all-released ()
  (j k l) tab 50 all-released ())
(defoverrides
  (lsft 1) (lsft 2)
  (lctl h) (bspc))
");
        var kb = Kb(c);
        var combo = Assert.Single(kb.Combos!);
        Assert.Equal("SC_0024", combo.Key1);
        Assert.Equal("SC_0025", combo.Key2);
        Assert.Equal("KC_ESCAPE", combo.Output);
        Assert.Equal(50u, kb.Timing!.ComboTermMs);
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("2"));
        Assert.Equal(2, kb.KeyOverrides!.Count);
        Assert.Equal("MOD_LSFT", kb.KeyOverrides[0].Mods);
        Assert.Equal("KC_1", kb.KeyOverrides[0].Key);
        Assert.Equal("LSFT(KC_2)", kb.KeyOverrides[0].Replacement);
        Assert.Equal("KC_BSPACE", kb.KeyOverrides[1].Replacement);
    }

    [Fact]
    public void DefLayerMap_AndJisKeys()
    {
        var c = Run(@"
(defsrc mhnk henk)
(deflayer base kana ¥)
(deflayermap (extra) caps esc ___ XX)
");
        Assert.Equal("KC_KANA", Layer(c, 0)["SC_007B"]);
        Assert.Equal("KC_JYEN", Layer(c, 0)["SC_0079"]);
        Assert.Equal("KC_ESCAPE", Layer(c, 1)["SC_003A"]);
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("___"));
    }

    [Fact]
    public void Include_Platform_AndUnsupported()
    {
        var c = Run(@"
(include aliases.kbd)
(defsrc a b c)
(platform (macos) (defalias x b))
(platform (win) (defalias y d))
(deflayer base @inc (fork a b ()) @y)
(defseq foo (a b))
", new() { ["aliases.kbd"] = "(defalias inc (tap-hold 200 200 a lsft))" });
        var l0 = Layer(c, 0);
        Assert.Equal("MT(MOD_LSFT,KC_A)", l0["SC_001E"]);
        Assert.Equal("KC_D", l0["SC_002E"]);
        Assert.False(l0.ContainsKey("SC_0030"));
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("fork"));
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("defseq"));
        Assert.Contains(c.Lines, l => l.Src?.Line == 6 && l.Text.Contains("fork"));
    }

    // ---- 書き出し ----

    private static PortableKeyboard Sample() => new()
    {
        Name = "test",
        Layers = new()
        {
            new PortableLayer { Index = 0, Keys = new()
            {
                ["SC_001E"] = "KC_A",                       // そのまま（defsrc に入れない）
                ["SC_003A"] = "MT(MOD_LCTL,KC_ESCAPE)",
                ["SC_0039"] = "LT(1,KC_SPACE)",
                ["SC_001F"] = "LCTL(LSFT(KC_Z))",
                ["SC_0020"] = "MACRO(0)",
                ["SC_0021"] = "TAPDANCE(0)",
                ["SC_0022"] = "HLP(1)",
                ["SC_007B"] = "KC_KANA",
                ["SC_E0F2"] = "KC_A",                        // Kanata(Windows)に名前のないキー
            } },
            new PortableLayer { Index = 1, Name = "nav layer", Keys = new() { ["SC_0023"] = "KC_LEFT", ["SC_0024"] = "OSM(MOD_LSFT)" } },
        },
        Macros = new() { new() { Id = 0, Keys = new() { "KC_H", "LSFT(KC_I)" } } },
        TapDances = new() { new() { Id = 0, SingleTap = "KC_X", DoubleTap = "KC_Y" } },
        Combos = new() { new PortableCombo { Id = 0, Key1 = "SC_0024", Key2 = "SC_0025", Output = "KC_ESCAPE" } },
        KeyOverrides = new() { new() { Id = 0, Mods = "MOD_LSFT", Key = "KC_BSPACE", Replacement = "KC_DELETE" } },
        Timing = new PortableTiming { TapTermMs = 180, ComboTermMs = 40, TapDanceTermMs = 220 },
    };

    [Fact]
    public void Export_WritesBlocks_AndReportsUnsupported()
    {
        var e = Kasane.Export.Kanata.KanataExporter.Export(Sample(), "test");
        Assert.DoesNotContain(e.Lines, l => l.Level == ConvLevel.Error);
        Assert.Contains("process-unmapped-keys yes", e.Text);
        Assert.Contains("(deflayer base", e.Text);
        Assert.Contains("(deflayer nav-layer", e.Text);
        Assert.Contains("(tap-hold 180 180 esc lctl)", e.Text);
        Assert.Contains("(tap-hold 180 180 spc (layer-while-held nav-layer))", e.Text);
        Assert.Contains("C-S-z", e.Text);
        Assert.Contains("(macro h S-i)", e.Text);
        Assert.Contains("(tap-dance 220 (x y))", e.Text);
        Assert.Contains("(j k) esc 40 all-released ()", e.Text);
        Assert.Contains("(lsft bspc) (del)", e.Text);
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("HLP"));
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("SC_E0F2"));
        // defsrc に、そのままのキー(a)は入らない
        var defsrc = e.Text[e.Text.IndexOf("(defsrc", StringComparison.Ordinal)..];
        defsrc = defsrc[..defsrc.IndexOf(')')];
        Assert.DoesNotContain(" a ", defsrc + " ");
    }

    [Fact]
    public void Export_ThenImport_RoundTrips()
    {
        var original = Sample();
        var e = Kasane.Export.Kanata.KanataExporter.Export(original);
        var c = Run(e.Text);
        Assert.DoesNotContain(c.Lines, l => l.Level is ConvLevel.Error);
        var l0 = Layer(c, 0);
        Assert.Equal("MT(MOD_LCTL,KC_ESCAPE)", l0["SC_003A"]);
        Assert.Equal("LT(1,KC_SPACE)", l0["SC_0039"]);
        Assert.Equal("LCTL(LSFT(KC_Z))", l0["SC_001F"]);
        Assert.Equal("KC_KANA", l0["SC_007B"]);
        Assert.False(l0.ContainsKey("SC_0022")); // HLP は書き出さない（そのまま通す）
        var kb = Kb(c);
        Assert.Equal(new[] { "KC_H", "LSFT(KC_I)" }, kb.Macros![0].Keys);
        Assert.Equal("KC_Y", kb.TapDances![0].DoubleTap);
        Assert.Equal("KC_LEFT", Layer(c, 1)["SC_0023"]);
        Assert.Equal("OSM(MOD_LSFT)", Layer(c, 1)["SC_0024"]);
        Assert.Equal("KC_ESCAPE", Assert.Single(kb.Combos!).Output);
        Assert.Equal("KC_DELETE", kb.KeyOverrides![0].Replacement);
        Assert.Equal(180u, kb.Timing!.TapTermMs);
        Assert.Equal(40u, kb.Timing.ComboTermMs);
        Assert.Equal(220u, kb.Timing.TapDanceTermMs);
    }

    [Fact]
    public void MissingDefsrc_IsError_AndCountMismatchReported()
    {
        Assert.Contains(Run("(deflayer base a)").Lines, l => l.Level == ConvLevel.Error);
        var c = Run("(defsrc a b)\n(deflayer base x)");
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("defsrc"));
        Assert.Equal("KC_X", Layer(c, 0)["SC_001E"]);
    }
}
