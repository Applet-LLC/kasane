using Kasane.Import;
using Kasane.Import.Karabiner;
using Kasane.Model.Portable;

namespace Kasane.Tests;

public class KarabinerTests
{
    private static ImportConversion Run(string json, MacModifierMap map = MacModifierMap.CommandToWin, string? profile = null) =>
        KarabinerImporter.ImportText("karabiner.json", json, new KarabinerImportOptions { ModifierMap = map, Profile = profile });

    private static PortableKeyboard Kb(ImportConversion c) => c.File.Keyboards[0];
    private static Dictionary<string, string> Layer(ImportConversion c, int layer) => Kb(c).Layers![layer].Keys;

    private const string CapsRule = @"{
  ""title"": ""CapsLock to Ctrl (Hold) / Esc (Tap)"",
  ""rules"": [
    {
      ""description"": ""CapsLock単押しでEsc、長押しでLeft Control"",
      ""manipulators"": [
        {
          ""type"": ""basic"",
          ""from"": { ""key_code"": ""caps_lock"", ""modifiers"": { ""optional"": [""any""] } },
          ""to"": [ { ""key_code"": ""left_control"" } ],
          ""to_if_alone"": [ { ""key_code"": ""escape"" } ]
        }
      ]
    }
  ]
}";

    [Fact]
    public void RuleFile_CapsToCtrlEsc_BecomesModTap()
    {
        var c = Run(CapsRule);
        Assert.DoesNotContain(c.Lines, l => l.Level == ConvLevel.Error);
        Assert.Equal("MT(MOD_LCTL,KC_ESCAPE)", Layer(c, 0)["SC_003A"]);
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Converted && l.Src!.ToString().Contains("rules[0].manipulators[0]"));
    }

    [Fact]
    public void CommandMapping_FollowsOption()
    {
        const string json = @"{ ""rules"": [ { ""manipulators"": [
          { ""type"": ""basic"", ""from"": { ""key_code"": ""left_command"" }, ""to"": [ { ""key_code"": ""c"", ""modifiers"": [""command""] } ] }
        ] } ] }";
        var win = Run(json);
        Assert.Equal("LGUI(KC_C)", Layer(win, 0)["SC_E05B"]);
        var ctrl = Run(json, MacModifierMap.CommandToCtrl);
        Assert.Equal("LCTL(KC_C)", Layer(ctrl, 0)["SC_001D"]);
    }

    [Fact]
    public void VariableLayers_BecomeMO_LT_AndLayerKeys()
    {
        const string json = @"{ ""rules"": [ { ""description"": ""nav"", ""manipulators"": [
          { ""type"": ""basic"", ""from"": { ""key_code"": ""spacebar"" },
            ""to"": [ { ""set_variable"": { ""name"": ""nav_mode"", ""value"": 1 } } ],
            ""to_after_key_up"": [ { ""set_variable"": { ""name"": ""nav_mode"", ""value"": 0 } } ],
            ""to_if_alone"": [ { ""key_code"": ""spacebar"" } ] },
          { ""type"": ""basic"", ""from"": { ""key_code"": ""right_option"" },
            ""to"": [ { ""set_variable"": { ""name"": ""sym"", ""value"": 1 } } ],
            ""to_after_key_up"": [ { ""set_variable"": { ""name"": ""sym"", ""value"": 0 } } ] },
          { ""type"": ""basic"", ""from"": { ""key_code"": ""h"" }, ""to"": [ { ""key_code"": ""left_arrow"" } ],
            ""conditions"": [ { ""type"": ""variable_if"", ""name"": ""nav_mode"", ""value"": 1 } ] },
          { ""type"": ""basic"", ""from"": { ""key_code"": ""h"" }, ""to"": [ { ""key_code"": ""1"", ""modifiers"": [""shift""] } ],
            ""conditions"": [ { ""type"": ""variable_if"", ""name"": ""sym"", ""value"": 1 } ] }
        ] } ] }";
        var c = Run(json);
        Assert.Equal("LT(1,KC_SPACE)", Layer(c, 0)["SC_0039"]);
        Assert.Equal("MO(2)", Layer(c, 0)["SC_E038"]);
        Assert.Equal("KC_LEFT", Layer(c, 1)["SC_0023"]);
        Assert.Equal("LSFT(KC_1)", Layer(c, 2)["SC_0023"]);
        Assert.Equal("nav_mode", Kb(c).Layers![1].Name);
    }

    [Fact]
    public void Mandatory_BecomesKeyOverride_SimultaneousBecomesCombo_MultipleKeysMacro()
    {
        const string json = @"{ ""rules"": [ { ""manipulators"": [
          { ""type"": ""basic"", ""from"": { ""key_code"": ""h"", ""modifiers"": { ""mandatory"": [""control""] } }, ""to"": [ { ""key_code"": ""delete_or_backspace"" } ] },
          { ""type"": ""basic"", ""from"": { ""simultaneous"": [ { ""key_code"": ""j"" }, { ""key_code"": ""k"" } ] }, ""to"": [ { ""key_code"": ""escape"" } ] },
          { ""type"": ""basic"", ""from"": { ""key_code"": ""f13"" }, ""to"": [ { ""key_code"": ""a"" }, { ""key_code"": ""b"" } ] }
        ] } ] }";
        var c = Run(json);
        var kb = Kb(c);
        var ko = Assert.Single(kb.KeyOverrides!);
        Assert.Equal("MOD_LCTL", ko.Mods);
        Assert.Equal("KC_H", ko.Key);
        Assert.Equal("KC_BSPACE", ko.Replacement);
        var combo = Assert.Single(kb.Combos!);
        Assert.Equal("SC_0024", combo.Key1);
        Assert.Equal("KC_ESCAPE", combo.Output);
        Assert.Equal("MACRO(0)", Layer(c, 0)["SC_0064"]);
        Assert.Equal(new[] { "KC_A", "KC_B" }, kb.Macros![0].Keys);
    }

    [Fact]
    public void FullConfig_SelectedProfile_SimpleModsAndUnsupported()
    {
        const string json = @"{
  ""global"": { ""show_in_menu_bar"": true },
  ""profiles"": [
    { ""name"": ""Other"", ""simple_modifications"": [ { ""from"": { ""key_code"": ""a"" }, ""to"": [ { ""key_code"": ""b"" } ] } ] },
    { ""name"": ""Default"", ""selected"": true,
      ""simple_modifications"": [
        { ""from"": { ""key_code"": ""japanese_eisuu"" }, ""to"": [ { ""key_code"": ""left_command"" } ] },
        { ""from"": { ""key_code"": ""caps_lock"" }, ""to"": [ { ""key_code"": ""left_control"" } ] }
      ],
      ""complex_modifications"": {
        ""parameters"": { ""basic.to_if_alone_timeout_milliseconds"": 300, ""basic.simultaneous_threshold_milliseconds"": 60 },
        ""rules"": [
          { ""description"": ""caps"", ""manipulators"": [
            { ""type"": ""basic"", ""from"": { ""key_code"": ""caps_lock"" }, ""to"": [ { ""key_code"": ""escape"" } ] },
            { ""type"": ""basic"", ""from"": { ""key_code"": ""q"" }, ""to"": [ { ""key_code"": ""w"" } ],
              ""conditions"": [ { ""type"": ""frontmost_application_if"", ""bundle_identifiers"": [""^com\\.apple\\.Terminal$""] } ] },
            { ""type"": ""basic"", ""from"": { ""key_code"": ""f1"" }, ""to"": [ { ""shell_command"": ""open -a Safari"" } ] },
            { ""type"": ""basic"", ""from"": { ""pointing_button"": ""button1"" }, ""to"": [ { ""key_code"": ""a"" } ] }
          ] },
          { ""description"": ""off"", ""enabled"": false, ""manipulators"": [
            { ""type"": ""basic"", ""from"": { ""key_code"": ""z"" }, ""to"": [ { ""key_code"": ""x"" } ] } ] }
        ]
      }
    }
  ]
}";
        var profiles = KarabinerImporter.ListProfiles(json);
        Assert.Equal(new[] { "Other", "Default" }, profiles.Select(p => p.Name));
        Assert.True(profiles[1].Selected);

        var c = Run(json);
        var l0 = Layer(c, 0);
        Assert.Equal("KC_ESCAPE", l0["SC_003A"]);       // complex が simple より優先
        Assert.Equal("KC_LGUI", l0["SC_E0F1"]);         // 英数 → command(Win)
        Assert.False(l0.ContainsKey("SC_0010"));       // アプリの条件つきは変換しない
        Assert.False(l0.ContainsKey("SC_002C"));       // 無効のルール
        Assert.Equal("HLP(1)", l0["SC_003B"]);
        Assert.Equal("cmd.exe", Kb(c).Helper!.Actions[0].Action.Path);
        Assert.Equal(300u, Kb(c).Timing!.TapTermMs);
        Assert.Equal(60u, Kb(c).Timing!.ComboTermMs);
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("com\\.apple\\.Terminal"));
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("pointing_button"));
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Approximated && l.Text.Contains("shell_command"));

        var other = Run(json, profile: "Other");
        Assert.Equal("KC_B", Layer(other, 0)["SC_001E"]);
    }

    [Fact]
    public void HeldDown_AndToggleVariable()
    {
        const string json = @"{ ""rules"": [ { ""manipulators"": [
          { ""type"": ""basic"", ""from"": { ""key_code"": ""a"" },
            ""to_if_alone"": [ { ""key_code"": ""a"" } ], ""to_if_held_down"": [ { ""key_code"": ""left_shift"" } ] },
          { ""type"": ""basic"", ""from"": { ""key_code"": ""f12"" },
            ""to"": [ { ""set_variable"": { ""name"": ""game"", ""value"": 1 } } ],
            ""conditions"": [ { ""type"": ""variable_if"", ""name"": ""game"", ""value"": 0 } ] },
          { ""type"": ""basic"", ""from"": { ""key_code"": ""f12"" },
            ""to"": [ { ""set_variable"": { ""name"": ""game"", ""value"": 0 } } ],
            ""conditions"": [ { ""type"": ""variable_if"", ""name"": ""game"", ""value"": 1 } ] }
        ] } ] }";
        var c = Run(json);
        Assert.Equal("MT(MOD_LSFT,KC_A)", Layer(c, 0)["SC_001E"]);
        Assert.Equal("TG(1)", Layer(c, 0)["SC_0058"]);
        Assert.False(Layer(c, 1).ContainsKey("SC_0058")); // 戻す側は読み飛ばす（TG がもう一度押すと戻す）
    }

    // ---- 書き出し ----

    private static PortableKeyboard Sample() => new()
    {
        Name = "test",
        Layers = new()
        {
            new PortableLayer { Index = 0, Keys = new()
            {
                ["SC_001E"] = "KC_A",
                ["SC_003A"] = "MT(MOD_LCTL,KC_ESCAPE)",
                ["SC_0039"] = "LT(1,KC_SPACE)",
                ["SC_001F"] = "LCTL(KC_Z)",
                ["SC_0020"] = "MACRO(0)",
                ["SC_0058"] = "TG(2)",
                ["SC_0022"] = "HLP(1)",
                ["SC_E0F1"] = "KC_LGUI",
            } },
            new PortableLayer { Index = 1, Name = "nav", Keys = new() { ["SC_0023"] = "KC_LEFT" } },
            new PortableLayer { Index = 2, Keys = new() { ["SC_0010"] = "KC_1" } },
        },
        Macros = new() { new() { Id = 0, Keys = new() { "KC_H", "LSFT(KC_I)" } } },
        Combos = new() { new PortableCombo { Id = 0, Key1 = "SC_0024", Key2 = "SC_0025", Output = "KC_ESCAPE" } },
        KeyOverrides = new() { new() { Id = 0, Mods = "MOD_LCTL", Key = "KC_H", Replacement = "KC_BSPACE" } },
        Timing = new PortableTiming { TapTermMs = 180, ComboTermMs = 40 },
    };

    [Fact]
    public void Export_WritesRuleFile_InPriorityOrder()
    {
        var e = Kasane.Export.Karabiner.KarabinerExporter.Export(Sample(), MacModifierMap.CommandToWin, "test");
        Assert.DoesNotContain(e.Lines, l => l.Level == ConvLevel.Error);
        using var doc = System.Text.Json.JsonDocument.Parse(e.Text);
        Assert.Equal("kasane: test", doc.RootElement.GetProperty("title").GetString());
        var descriptions = doc.RootElement.GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("description").GetString()!).ToList();
        Assert.Equal(5, descriptions.Count);
        Assert.Contains("2", descriptions[2]); // 上のレイヤーが先
        Assert.Contains("0", descriptions[4]); // レイヤー0 が最後
        Assert.Contains("\"kasane_layer_1\"", e.Text);
        Assert.Contains("\"japanese_eisuu\"", e.Text);
        Assert.Contains("\"left_command\"", e.Text);
        Assert.Contains(e.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("HLP"));
        Assert.DoesNotContain("\\u", e.Text); // 日本語をエスケープしない
    }

    [Theory]
    [InlineData(MacModifierMap.CommandToWin)]
    [InlineData(MacModifierMap.CommandToCtrl)]
    public void Export_ThenImport_RoundTrips(MacModifierMap map)
    {
        var e = Kasane.Export.Karabiner.KarabinerExporter.Export(Sample(), map);
        var c = Run(e.Text, map);
        Assert.DoesNotContain(c.Lines, l => l.Level == ConvLevel.Error);
        var l0 = Layer(c, 0);
        Assert.Equal("MT(MOD_LCTL,KC_ESCAPE)", l0["SC_003A"]);
        Assert.Equal("LCTL(KC_Z)", l0["SC_001F"]);
        Assert.Equal("KC_LGUI", l0["SC_E0F1"]);
        Assert.False(l0.ContainsKey("SC_001E"));
        Assert.False(l0.ContainsKey("SC_0022"));
        var kb = Kb(c);
        Assert.Equal(new[] { "KC_H", "LSFT(KC_I)" }, kb.Macros![0].Keys);
        Assert.Equal("KC_ESCAPE", Assert.Single(kb.Combos!).Output);
        var ko = Assert.Single(kb.KeyOverrides!);
        Assert.Equal("MOD_LCTL", ko.Mods);
        Assert.Equal("KC_BSPACE", ko.Replacement);
        Assert.Equal(180u, kb.Timing!.TapTermMs);
        Assert.Equal(40u, kb.Timing.ComboTermMs);
        // kasane_layer_N は、もとの番号のレイヤーに戻る
        Assert.Equal("LT(1,KC_SPACE)", l0["SC_0039"]);
        Assert.Equal("TG(2)", l0["SC_0058"]);
        Assert.Equal("KC_LEFT", Layer(c, 1)["SC_0023"]);
        Assert.Equal("KC_1", Layer(c, 2)["SC_0010"]);
    }

    [Fact]
    public void BrokenJson_IsError()
    {
        Assert.Contains(Run("{ not json").Lines, l => l.Level == ConvLevel.Error);
        Assert.Contains(Run("{ \"foo\": 1 }").Lines, l => l.Level == ConvLevel.Error);
    }
}
