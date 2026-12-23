using Kasane.Export.DvorakJ;
using Kasane.Export.Kanata;
using Kasane.Export.Karabiner;
using Kasane.Export.Nodoka;
using Kasane.Export.Qmk;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Layout;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Tests;

/// <summary>キー置換の「物理キー」での判定（2026-12-23）。</summary>
public class KeyOverridePhysicalTests
{
    private static KeyboardLayout Ten => LayoutFixture.TenKey;
    private static KeySlot Slot(int index) => Ten.Slots.First(s => s.Index == index);

    private static KeymapProject Project() => ProjectService.CreateDefault(0xCDEC0003, "HID\\VID_3", Ten, true);

    private static KeyOverrideDef Def(int id, string key, bool physical = true) => new()
    {
        Id = id, Mods = "MOD_LSFT", Key = key, Physical = physical, Replacement = "LSFT(KC_GRAVE)",
    };

    private static PortableFile FileOf(params KeyOverrideDef[] overrides)
    {
        var p = Project();
        p.KeyOverrides.AddRange(overrides);
        var file = PortableExporter.NewFile(PortableScope.Keyboard);
        file.Keyboards.Add(PortableExporter.ExportKeyboard(p, Ten, null, new ExportOptions(), new PortableReport()));
        return file;
    }

    // ---- ドライバへ送る形・保存 ----

    [Fact]
    public void Physical_SetsTheFlag_AndTheDefaultDoesNot()
    {
        var errors = new List<string>();
        var on = ProjectService.KeyOverrideToEntry(Def(0, "SC_000D"), errors)!;
        var off = ProjectService.KeyOverrideToEntry(Def(0, "SC_000D", physical: false), errors)!;
        Assert.Empty(errors);
        Assert.Equal(KeyOverrideEntry.FlagPhysical, on.Flags);
        Assert.Equal(0, off.Flags);
        Assert.Equal(0x000D, on.TriggerScanCode);
    }

    [Fact]
    public void Physical_CombinesWithRepeatAndLayers_InTheRegistryValue()
    {
        var d = new KeyOverrideDef { Id = 2, Mods = "MOD_LSFT", Key = "KC_A", Physical = true, Replacement = "MACRO(0)", RepeatMacro = true, Layers = new() { 0 } };
        var errors = new List<string>();
        var entry = ProjectService.KeyOverrideToEntry(d, errors)!;
        var blob = PersistedSettings.SerializeKeyOverrides(new Dictionary<int, KeyOverrideEntry?> { [2] = entry });
        Assert.Equal(1536, blob.Length);
        Assert.Equal(0x07, blob[2 * 12 + 4 + 1]); // Used(4) + Mods(1) の次が Flags
    }

    [Fact]
    public void ProjectJson_WritesPhysicalOnlyWhenSet()
    {
        Assert.Contains("\"Physical\":true", System.Text.Json.JsonSerializer.Serialize(Def(0, "KC_A")));
        Assert.DoesNotContain("Physical", System.Text.Json.JsonSerializer.Serialize(Def(0, "KC_A", physical: false)));
    }

    // ---- 交換ファイル ----

    [Fact]
    public void PortableFile_IsVersion2OnlyWithAPhysicalOverride()
    {
        Assert.Contains("\"Version\": 1", PortableIO.ToJson(FileOf(Def(0, "KC_A", physical: false))));
        Assert.Contains("\"Version\": 1", PortableIO.ToJson(FileOf()));

        string json = PortableIO.ToJson(FileOf(Def(0, "KC_A")));
        Assert.Contains("\"Version\": 2", json);
        Assert.True(PortableIO.TryParse(json, out var file, out _));
        Assert.True(file!.Keyboards[0].KeyOverrides!.Single().Physical);
    }

    [Fact]
    public void PortableFile_ADisabledPhysicalOverrideAlsoNeedsVersion2()
    {
        var d = Def(0, "KC_A");
        d.Disabled = true;
        Assert.Contains("\"Version\": 2", PortableIO.ToJson(FileOf(d)));
    }

    [Fact]
    public void PortableFile_NewerThanThisVersion_IsRejected()
    {
        string json = PortableIO.ToJson(FileOf(Def(0, "KC_A"))).Replace("\"Version\": 2", "\"Version\": 3");
        Assert.False(PortableIO.TryParse(json, out _, out string? error));
        Assert.Contains("Version 3", error);
    }

    [Fact]
    public void Append_TreatsPhysicalAndOutputAsDifferentOverrides()
    {
        var target = Project();
        target.KeyOverrides.Add(Def(0, "KC_A", physical: false));
        var src = FileOf(Def(0, "KC_A")).Keyboards[0];
        var options = new ImportOptions { Mode = ImportMode.Append };
        PortableImporter.Import(src, target, Ten, null, null, options, layerScope: false);
        Assert.Equal(new[] { false, true }, target.KeyOverrides.OrderBy(k => k.Id).Select(k => k.Physical));
        PortableImporter.Import(src, target, Ten, null, null, options, layerScope: false); // 同じものは増えない
        Assert.Equal(2, target.KeyOverrides.Count);
    }

    // ---- キーボード図の印 ----

    [Fact]
    public void Marks_AreOnThePhysicalKey_NotOnKeysThatSendTheSameKey()
    {
        var p = Project();
        ushort own = ProjectService.EffectiveScanCode(p, Slot(0))!.Value;
        p.Layers[0][0] = "KC_B";
        p.Layers[0][1] = KeycodeTable.KeyToken(own); // 別のキーが、キー 0 の元のキーを出す
        p.KeyOverrides.Add(Def(0, KeycodeTable.KeyToken(own)));

        Assert.Single(KeyMarks.Find(p, 0, Slot(0)).KeyOverrides);
        Assert.Empty(KeyMarks.Find(p, 0, Slot(1)).KeyOverrides);

        p.KeyOverrides[0].Physical = false;
        Assert.Empty(KeyMarks.Find(p, 0, Slot(0)).KeyOverrides);
        Assert.Single(KeyMarks.Find(p, 0, Slot(1)).KeyOverrides);
    }

    [Theory]
    [InlineData("MO(1)")]
    [InlineData("MACRO(0)")]
    [InlineData("KC_NO")]
    public void Marks_AreNotShown_WhereTheDriverDoesNotApplyIt(string token)
    {
        var p = Project();
        p.KeyOverrides.Add(Def(0, KeycodeTable.KeyToken(ProjectService.EffectiveScanCode(p, Slot(0))!.Value)));
        p.Layers[0][0] = token;
        Assert.Empty(KeyMarks.Find(p, 0, Slot(0)).KeyOverrides);
    }

    // ---- 書き出し ----

    private static PortableKeyboard ExportSource() => new()
    {
        Layers = new() { new PortableLayer { Index = 0, Keys = new() { ["SC_001E"] = "KC_B", ["SC_0020"] = "KC_A" } } },
        KeyOverrides = new() { new() { Id = 0, Mods = "MOD_LSFT", Key = "KC_A", Physical = true, Replacement = "KC_DELETE" } },
    };

    [Fact]
    public void Export_ToFormatsThatMatchTheOutputKey_IsSkippedWithAReason()
    {
        var kanata = KanataExporter.Export(ExportSource());
        Assert.DoesNotContain("(lsft a)", kanata.Text);
        Assert.Contains(kanata.Lines, l => l.Level == Kasane.Import.ConvLevel.Skipped && l.Text.Contains("物理キー"));

        var dvorakJ = DvorakJExporter.Export(ExportSource(), new DvorakJExportOptions());
        Assert.Contains(dvorakJ.Conversion.Lines, l => l.Level == Kasane.Import.ConvLevel.Skipped && l.Text.Contains("物理キー"));
    }

    [Fact]
    public void Export_ToFormatsThatMatchThePhysicalKey_UsesThatKey()
    {
        // のどか: KC_A を出すのは D のキー（SC_0020）だが、物理キーの指定なので A のキーに書く。
        var nodoka = NodokaExporter.Export(ExportSource());
        Assert.Matches(@"(?m)^key .*S-\S*\bA = ", nodoka.Text);
        Assert.DoesNotMatch(@"(?m)^key .*S-\S*\bD = ", nodoka.Text);
    }
}

/// <summary>
/// 同梱の設定例 <c>samples/locale/</c>: 物理キーボードの刻印と Windows の入力レイアウトが違うときに、刻印どおりの文字が出るか。
/// ドライバの規則（レイヤーの割り当て → 物理キーのキー置換 → 出力キーのキー置換）をたどり、全部の記号・数字のキーで確かめる。
/// </summary>
public class SampleLocaleTests
{
    // スキャンコード → (そのまま, Shift)。JP109 と US104 で違うところと、数字の段。
    private static readonly Dictionary<ushort, string> Us = new()
    {
        [0x02] = "1!", [0x03] = "2@", [0x04] = "3#", [0x05] = "4$", [0x06] = "5%", [0x07] = "6^", [0x08] = "7&", [0x09] = "8*", [0x0A] = "9(", [0x0B] = "0)",
        [0x0C] = "-_", [0x0D] = "=+", [0x1A] = "[{", [0x1B] = "]}", [0x27] = ";:", [0x28] = "'\"", [0x29] = "`~", [0x2B] = "\\|", [0x33] = ",<", [0x34] = ".>", [0x35] = "/?",
    };
    private static readonly Dictionary<ushort, string> Jp = new()
    {
        [0x02] = "1!", [0x03] = "2\"", [0x04] = "3#", [0x05] = "4$", [0x06] = "5%", [0x07] = "6&", [0x08] = "7'", [0x09] = "8(", [0x0A] = "9)", [0x0B] = "0 ", // Shift+0 には文字が無い
        [0x0C] = "-=", [0x0D] = "^~", [0x1A] = "@`", [0x1B] = "[{", [0x27] = ";+", [0x28] = ":*", [0x2B] = "]}", [0x33] = ",<", [0x34] = ".>", [0x35] = "/?",
        [0x73] = "\\_", [0x7D] = "\\|",
    };

    private static string PathOf(string file) =>
        SampleLocator.Find(AppContext.BaseDirectory, "locale", file) ?? throw new FileNotFoundException(file);

    public static IEnumerable<object[]> Samples() => new[]
    {
        new object[] { "jp109-on-us-layout.kasane.json", "kle-jp109.json", true },
        new object[] { "us104-on-jp-layout.kasane.json", "kle-us104.json", false },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void EveryKeyTypesWhatIsPrintedOnIt(string file, string layoutFile, bool jpKeyboard)
    {
        Assert.True(PortableIO.TryRead(PathOf(file), out var f, out string? error), error);
        var layout = KeyboardLayout.Load(Path.Combine(AppContext.BaseDirectory, "Layouts", layoutFile));
        var p = ProjectService.CreateDefault(0xCDEC0004, null, layout, true);
        var result = PortableImporter.Import(f!.Keyboards[0], p, layout, null, null, new ImportOptions(), layerScope: false);
        Assert.False(result.Report.HasErrors);
        Assert.DoesNotContain(result.Report.Lines, l => l.Level == ReportLevel.Warning);
        var settings = ProjectService.Compile(p, layout);

        var printed = jpKeyboard ? Jp : Us;
        var os = jpKeyboard ? Us : Jp;
        var wrong = new List<string>();
        foreach (var (sc, legend) in printed)
        {
            var slot = layout.Slots.First(s => ProjectService.EffectiveScanCode(p, s) == sc);
            Assert.True(KeycodeTable.TryResolve(KeyMarks.EffectiveToken(p, 1, slot), out var action));
            for (int shift = 0; shift < 2; shift++)
            {
                if (legend[shift] == ' ') continue;
                var final = action;
                if (shift == 1)
                {
                    var hit = settings.KeyOverrides.Where(kv => kv.Value != null).OrderBy(kv => kv.Key).Select(kv => kv.Value!)
                        .Where(o => o.TriggerScanCode == ((o.Flags & KeyOverrideEntry.FlagPhysical) != 0 ? sc : action.Param2))
                        .OrderByDescending(o => (o.Flags & KeyOverrideEntry.FlagPhysical) != 0).FirstOrDefault();
                    // 当たれば、条件の Shift は離して置き換え先を押す。当たらなければ、押している Shift が掛かる。
                    final = hit?.Replacement ?? new KeyAction(ActionType.ModdedKey, 0x02, action.Param2);
                }
                bool shifted = final.Type == ActionType.ModdedKey && (final.Param1 & 0x22) != 0;
                string got = os.TryGetValue(final.Param2, out var chars) ? chars[shifted ? 1 : 0].ToString() : $"(SC_{final.Param2:X4})";
                if (got != legend[shift].ToString()) wrong.Add($"SC_{sc:X4}{(shift == 1 ? "+Shift" : "")}: {legend[shift]} のはずが {got}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join(" / ", wrong));
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Samples_AreMarkedAsVersion2(string file, string layoutFile, bool jpKeyboard)
    {
        _ = (layoutFile, jpKeyboard);
        Assert.True(PortableIO.TryRead(PathOf(file), out var f, out _));
        Assert.Equal(f!.RequiredVersion, f.Version);
        Assert.Equal(2, f.Version);
    }

    // 割り当てとキー置換はレイヤー 1 だけにあり、OS の入力言語の規則でレイヤー 1 が有効になる。レイヤー 0 は変えない。
    [Theory]
    [InlineData("jp109-on-us-layout.kasane.json", 0x04090409u, 0x04110411u)]
    [InlineData("us104-on-jp-layout.kasane.json", 0x04110411u, 0x04090409u)]
    public void Samples_TurnOnLayer1ByInputLanguage(string file, uint on, uint off)
    {
        Assert.True(PortableIO.TryRead(PathOf(file), out var f, out _));
        var kb = f!.Keyboards[0];
        Assert.Equal(1, Assert.Single(kb.Layers!).Index);
        Assert.All(kb.KeyOverrides!, o => Assert.Equal(new[] { 1 }, o.Layers!));
        var rule = Assert.Single(kb.Helper!.AppLayerRules);
        Assert.Empty(HelperSettingsModel.ValidateRule(rule, "x"));
        Assert.Equal(new[] { 1 }, rule.Layers);
        var w = new ForegroundWindowInfo(@"C:\x\a.exe", "Win", "", "", "");
        Assert.True(rule.Match.IsMatch(w with { Hkl = on }));
        Assert.False(rule.Match.IsMatch(w with { Hkl = off }));
    }
}
