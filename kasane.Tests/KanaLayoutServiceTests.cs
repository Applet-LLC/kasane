using System.Diagnostics;
using Kasane.Interop;
using Kasane.Layout;
using Kasane.Model;
using Xunit;

namespace Kasane.Tests;

/// <summary>
/// かな配列の表の組み立て（KanaLayoutService）と、プロジェクト・トレイでの扱い。KeymapTool.exe がビルド済みなら、
/// 組み立てた表がドライバと同じ検証（KanaCoreValidate）を通ることも確かめる（--dump-kana）。
/// </summary>
public class KanaLayoutServiceTests
{
    private const ushort J = 0x24, K = 0x25, D = 0x20, F = 0x21, Spc = 0x39;

    /// <summary>離鍵式の小さな配列（新下駄・薙刀式の型）。文字キー同士の組、3 キーの組、前置キー、Space の離鍵キー。</summary>
    private static KanaLayoutDef ReleaseLayout() => new()
    {
        Name = "テスト配列",
        Mode = KanaLayoutDef.ModeRelease,
        Layer = 2,
        TermMs = 50,
        RatioPercent = 70,
        Keys =
        {
            new KanaKeyDef { Key = "KC_J" }, new KanaKeyDef { Key = "KC_K" }, new KanaKeyDef { Key = "KC_D" },
            new KanaKeyDef { Key = "KC_F" }, new KanaKeyDef { Key = "KC_SPC", Release = true },
        },
        Entries =
        {
            new KanaEntryDef { Keys = { "KC_J" }, Output = "あ" },
            new KanaEntryDef { Keys = { "KC_K" }, Output = "い" },
            new KanaEntryDef { Keys = { "KC_K", "KC_J" }, Output = "う" },             // 並びは昇順でなくてよい
            new KanaEntryDef { Keys = { "KC_D", "KC_F", "KC_J" }, Output = "え" },
            new KanaEntryDef { Keys = { "KC_F" }, NextState = 1 },                    // 前置キー（出力なし）
            new KanaEntryDef { State = 1, Keys = { "KC_J" }, Output = "か" },
            new KanaEntryDef { Keys = { "KC_SPC", "KC_J" }, Output = "あ" },            // 「あ」と同じ手順を共有する
            new KanaEntryDef { Keys = { "KC_SPC" }, Output = "ー" },
        },
    };

    private static byte[] Build(KanaLayoutDef def, List<string>? warnings = null)
    {
        var errors = new List<string>();
        var blob = KanaLayoutService.BuildBlob(def, warnings ?? new List<string>(), errors);
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        return blob!;
    }

    private static string Out(KanaLayoutBlob.Entry e) =>
        string.Join(" ", e.Steps.Select(s => $"{s.ScanCode:X}{(s.IsBreak ? '^' : 'v')}"));

    [Fact]
    public void ReleaseLayout_Builds_SortedTable()
    {
        var warnings = new List<string>();
        var blob = Build(ReleaseLayout(), warnings);
        Assert.Empty(warnings);
        var info = KanaLayoutService.Parse(blob)!;
        Assert.True(info.Release);
        Assert.Equal(2, info.Layer);
        Assert.Equal((50u, 70u), (info.TermMs, info.RatioPercent));
        Assert.Equal(2, info.StateCount);
        Assert.Equal(new ushort[] { D, F, J, K, Spc }, info.Keys.Select(k => k.ScanCode));
        // 組に含まれる最大のキーの数
        Assert.Equal(new byte[] { 3, 3, 3, 2, 2 }, info.Keys.Select(k => k.MaxChord));
        Assert.Equal(KanaLayoutService.KeyRelease, info.Keys[4].Flags);

        // (状態, キー) の昇順。空きは 0xFF として比べるので、{J, K} は {J} より前（ドライバの並びと同じ）
        var order = info.Entries.Select(e => (e.State, string.Join(",", e.ScanCodes.Select(sc => sc.ToString("X2"))))).ToList();
        Assert.Equal(new[]
        {
            (0, "20,21,24"), (0, "21"), (0, "24,25"), (0, "24,39"), (0, "24"), (0, "25"), (0, "39"), (1, "24"),
        }, order.Select(o => ((int)o.State, o.Item2)));

        var prefix = info.Entries.Single(e => e.State == 0 && e.ScanCodes.SequenceEqual(new[] { F }));
        Assert.Empty(prefix.Steps);
        Assert.Equal(1, prefix.NextState);
        Assert.Equal("1Ev 1E^", Out(info.Entries.Single(e => e.State == 0 && e.ScanCodes.SequenceEqual(new[] { J }))));
        Assert.Equal("25v 25^ 1Ev 1E^", Out(info.Entries.Single(e => e.State == 1)));

        // 同じ手順は 1 つにまとめる（「あ」が 2 回あっても、手順の表には 1 回だけ入る）
        uint stepCount = BitConverter.ToUInt32(blob, 52);
        Assert.Equal(info.Entries.Sum(e => e.Steps.Count) - 2, (int)stepCount);
    }

    [Fact]
    public void UntypeableOutput_IsLeftEmpty_WithAWarning()
    {
        var def = ReleaseLayout();
        def.Entries[1].Output = "゛"; // ローマ字入力では打てない
        var warnings = new List<string>();
        var info = KanaLayoutService.Parse(Build(def, warnings))!;
        Assert.Single(warnings);
        Assert.Contains("テスト配列", warnings[0]);
        Assert.Empty(info.Entries.Single(e => e.ScanCodes.SequenceEqual(new[] { K })).Steps);
    }

    [Fact]
    public void PressLayout_HasThumbKeys_AndThumbLayerEntries()
    {
        var def = new KanaLayoutDef
        {
            Keys = { new KanaKeyDef { Key = "KC_J" }, new KanaKeyDef { Key = "KC_SPC", Thumb = "right", Tap = "KC_SPC" }, new KanaKeyDef { Key = "KC_MHEN", Thumb = "left" } },
            Entries = { new KanaEntryDef { Keys = { "KC_J" }, Output = "と" }, new KanaEntryDef { Keys = { "KC_J", "KC_SPC" }, Output = "お" } },
            ContinuousShift = true,
        };
        var info = KanaLayoutService.Parse(Build(def))!;
        Assert.False(info.Release);
        Assert.True(info.HasThumbs);
        Assert.Equal(1u, info.Flags); // 連続シフト
        Assert.Equal(Spc, info.Keys.Single(k => k.Flags == KanaLayoutService.KeyThumbRight).TapScanCode);
        Assert.Equal(new[] { ((ushort)Spc, "KC_SPC"), ((ushort)0x7B, "KC_MHEN") }, KanaLayoutService.ThumbLayerEntries(def));
        Assert.Contains("親指 KC_MHEN / KC_SPC", KanaLayoutService.DescribeBlob(Build(def)).Replace("KC_SPACE", "KC_SPC"));
    }

    [Theory]
    [InlineData("thumb-in-release")]
    [InlineData("release-key-in-press")]
    [InlineData("two-chars-in-press")]
    [InlineData("unknown-key")]
    [InlineData("duplicate-chord")]
    [InlineData("state")]
    [InlineData("four-keys")]
    [InlineData("ratio")]
    [InlineData("too-many-steps")]
    [InlineData("tap-on-char")]
    [InlineData("mode")]
    public void Invalid_Layouts_Are_Rejected(string which)
    {
        var def = ReleaseLayout();
        switch (which)
        {
            case "thumb-in-release": def.Keys[0].Thumb = "left"; break;
            case "release-key-in-press": def.Mode = KanaLayoutDef.ModePress; def.Entries.Clear(); break;
            case "two-chars-in-press":
                def.Mode = KanaLayoutDef.ModePress;
                def.Keys[4].Release = false;
                def.Entries.RemoveAll(e => e.Keys.Count == 3);
                break;
            case "unknown-key": def.Entries[0].Keys[0] = "KC_Q"; break;
            case "duplicate-chord": def.Entries.Add(new KanaEntryDef { Keys = { "KC_J", "KC_K" }, Output = "お" }); break;
            case "state": def.Entries[0].NextState = 255; break;
            case "four-keys": def.Entries.Add(new KanaEntryDef { Keys = { "KC_D", "KC_F", "KC_J", "KC_K" } }); break;
            case "ratio": def.RatioPercent = 101; break; // 離鍵式の割合は 100 まで
            case "too-many-steps": def.Entries[0].Output = new string('っ', 11); break; // xtu ×11 = 66ステップ（最大64）
            case "tap-on-char": def.Keys[0].Tap = "KC_A"; break;
            case "mode": def.Mode = "both"; break;
        }
        var errors = new List<string>();
        Assert.Null(KanaLayoutService.BuildBlob(def, new List<string>(), errors));
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Parse_Rejects_Junk()
    {
        Assert.Null(KanaLayoutService.Parse(Array.Empty<byte>()));
        Assert.Null(KanaLayoutService.Parse(new byte[KanaLayoutService.HeaderSize]));
        var blob = Build(ReleaseLayout());
        Assert.Null(KanaLayoutService.Parse(blob[..^1]));
    }

    // ------------------------------------------------------------------
    // ドライバの検証との照合（KeymapTool.exe --dump-kana）
    // ------------------------------------------------------------------

    internal static string? FindKeymapTool()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "driver", "KeymapTool"))) dir = dir.Parent;
        if (dir == null) return null;
        foreach (var config in new[] { "Release", "Debug" })
        {
            var p = Path.Combine(dir.FullName, "driver", "KeymapTool", "x64", config, "KeymapTool.exe");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    internal static (int ExitCode, string Output) DumpKana(string exe, byte[] blob)
    {
        var path = Path.Combine(Path.GetTempPath(), $"kana-check-{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, blob);
        try
        {
            var psi = new ProcessStartInfo(exe, $"--dump-kana \"{path}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            using var proc = Process.Start(psi)!;
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            return (proc.ExitCode, stdout + stderr);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Driver_Accepts_The_Built_Tables()
    {
        var exe = FindKeymapTool();
        if (exe == null) return; // CLI が未ビルドなら照合しない
        // --dump-kana が無い古い KeymapTool なら照合しない
        if (DumpKana(exe, Array.Empty<byte>()).Output.Contains("Usage", StringComparison.OrdinalIgnoreCase)) return;

        var press = NicolaService.BuildBlob(NicolaService.CreateStandard(), new List<string>(), new List<string>())!;
        foreach (var blob in new[] { Build(ReleaseLayout()), press })
        {
            var (code, output) = DumpKana(exe, blob);
            Assert.True(code == 0, output);
            Assert.Contains($"BlobLength={blob.Length} ", output);
        }

        // 壊した表は断られる（照合そのものが働いていることの確認）
        var broken = Build(ReleaseLayout());
        broken[44] = 0; // StateCount = 0
        Assert.NotEqual(0, DumpKana(exe, broken).ExitCode);
    }

    // ------------------------------------------------------------------
    // プロジェクト
    // ------------------------------------------------------------------

    private static readonly KeyboardLayout Layout = LayoutFixture.TenKey;

    private static KeymapProject NewProject() => ProjectService.CreateDefault(0xCDEC0020, "HID\\VID_K", Layout, bundled: true);

    [Fact]
    public void Compile_Sends_The_KanaLayout()
    {
        var p = NewProject();
        p.KanaLayout = ReleaseLayout();
        var settings = ProjectService.Compile(p, Layout);
        Assert.NotNull(settings.KanaLayout);
        Assert.Equal(Build(ReleaseLayout()), settings.KanaLayout);
    }

    [Fact]
    public void Compile_Rejects_Nicola_And_KanaLayout_Together()
    {
        var p = NewProject();
        p.Nicola = NicolaService.CreateStandard();
        p.KanaLayout = ReleaseLayout();
        var ex = Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(p, Layout));
        Assert.Contains("NICOLA", ex.Message);
    }

    [Fact]
    public void KanaLayout_Survives_The_ProjectFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"kana-project-{Guid.NewGuid():N}");
        try
        {
            var p = NewProject();
            p.KanaLayout = ReleaseLayout();
            ProjectService.Save(p, dir);
            var back = ProjectService.TryLoad(p.UniqId, dir)!;
            Assert.Equal(Build(p.KanaLayout), Build(back.KanaLayout!));
            Assert.Equal("テスト配列", back.KanaLayout!.Name);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void ProjectFile_Without_KanaLayout_Does_Not_Write_It()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(NewProject());
        Assert.DoesNotContain("KanaLayout", json);
    }

    [Fact]
    public void PersistedSettings_Writes_KanaLayout_Not_Nicola()
    {
        var p = NewProject();
        p.Nicola = NicolaService.CreateStandard();
        var values = PersistedSettings.BuildValues(ProjectService.Compile(p, Layout));
        var kana = values.Single(v => v.Name == "KanaLayout");
        Assert.Equal(Microsoft.Win32.RegistryValueKind.Binary, kana.Kind);
        Assert.NotNull(KanaLayoutService.Parse((byte[])kana.Value));
        Assert.DoesNotContain(values, v => v.Name == "Nicola");
    }
}
