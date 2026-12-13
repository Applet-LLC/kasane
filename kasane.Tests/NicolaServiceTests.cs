using System.Diagnostics;
using System.Text;
using Kasane.Interop;
using Kasane.Model;

namespace Kasane.Tests;

/// <summary>
/// NicolaService のテスト。NICOLA は押下式のかな配列に変えてから表にする。CLI（KeymapTool.exe --dump-nicola）が
/// ビルド済みなら、同じ nicola.json から作った表の中身が、CLI（ドライバの KanaCoreFromNicola）の変換と一致することも確かめる。
/// </summary>
public class NicolaServiceTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "driver", "KeymapTool", "samples", "nicola.json")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    private static string SamplePath => Path.Combine(RepoRoot(), "driver", "KeymapTool", "samples", "nicola.json");

    private static byte[] Build(NicolaDef def, List<string>? warnings = null)
    {
        var errors = new List<string>();
        var blob = NicolaService.BuildBlob(def, warnings ?? new List<string>(), errors);
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        return blob!;
    }

    private const ushort ThumbL = 0x7B, ThumbR = 0x79; // KC_MHEN, KC_HENK

    private static KanaLayoutBlob.Info Parse(byte[] blob) =>
        KanaLayoutService.Parse(blob) ?? throw new InvalidOperationException("blob is not a kana layout");

    /// <summary>文字キー（と親指キー）の組の出力を "25v 25^" の形で返す。項目が無ければ null。</summary>
    private static string? Steps(byte[] blob, ushort charKey, ushort thumb = 0)
    {
        var chord = thumb == 0 ? new[] { charKey } : new[] { charKey, thumb }.OrderBy(x => x).ToArray();
        var e = Parse(blob).Entries.FirstOrDefault(x => x.State == 0 && x.ScanCodes.SequenceEqual(chord));
        return e == null ? null : string.Join(" ", e.Steps.Select(st => $"{st.ScanCode:X}{(st.IsBreak ? '^' : 'v')}"));
    }

    [Fact]
    public void Standard_Matches_Sample_Json()
    {
        var fromSample = NicolaService.FromJson(File.ReadAllText(SamplePath));
        Assert.Equal(Build(NicolaService.CreateStandard()), Build(fromSample));
    }

    [Fact]
    public void Standard_Romaji_Header_And_Steps()
    {
        var warnings = new List<string>();
        var blob = Build(NicolaService.CreateStandard(), warnings);
        var info = Parse(blob);
        Assert.Equal(1u, BitConverter.ToUInt32(blob, 0)); // Version
        Assert.True(info.Enabled);
        Assert.Equal(1, info.Layer);
        Assert.False(info.Release);                       // 押下式
        Assert.Equal(100u, info.TermMs);
        Assert.Equal(100u, info.RatioPercent);
        Assert.Equal(1, info.StateCount);
        Assert.Equal(34, info.Keys.Count);                // 文字キー 32 + 親指キー 2
        var left = info.Keys.Single(k => (k.Flags & KanaLayoutService.KeyThumbLeft) != 0);
        var right = info.Keys.Single(k => (k.Flags & KanaLayoutService.KeyThumbRight) != 0);
        Assert.Equal((ThumbL, ThumbL), (left.ScanCode, left.TapScanCode));
        Assert.Equal((ThumbR, ThumbR), (right.ScanCode, right.TapScanCode));
        Assert.Equal(info.Keys.Select(k => k.ScanCode).OrderBy(x => x), info.Keys.Select(k => k.ScanCode)); // スキャンコードの昇順

        // KC_W: 単独「か」= ka、親指左（同じ側）「え」= e、親指右（反対側）「が」= ga
        Assert.Equal("25v 25^ 1Ev 1E^", Steps(blob, 0x11));
        Assert.Equal("12v 12^", Steps(blob, 0x11, ThumbL));
        Assert.Equal("22v 22^ 1Ev 1E^", Steps(blob, 0x11, ThumbR));
        // KC_Y: 親指右（同じ側）「よ」= yo、親指左（反対側）「ぱ」= pa
        Assert.Equal("15v 15^ 18v 18^", Steps(blob, 0x15, ThumbR));
        Assert.Equal("19v 19^ 1Ev 1E^", Steps(blob, 0x15, ThumbL));

        // ローマ字入力では単独の ゛ ゜ は打てない（CLIと同じく、空にして警告する）
        Assert.Equal(4, warnings.Count);
        Assert.Null(Steps(blob, 0x1B)); // KC_RBRC 単独「゛」
        // KC_Q の親指右は空。単独の面に出力があるので、親指キーと同時に打っても何も出さない項目がある（旧形式と同じ動き）。
        Assert.Equal("", Steps(blob, 0x10, ThumbR));
    }

    [Fact]
    public void JisKana_Dakuten_And_Shifted_Kana()
    {
        var def = NicolaService.CreateStandard();
        def.Output = "jis-kana";
        var warnings = new List<string>();
        var blob = Build(def, warnings);
        Assert.Empty(warnings); // JISかな入力では ゛ ゜ も打てる
        // KC_W: 親指右「が」= か(0x14) + ゛(0x1A)
        Assert.Equal("14v 14^ 1Av 1A^", Steps(blob, 0x11, ThumbR));
        // KC_Q: 親指左「ぁ」= Shift + 0x04
        Assert.Equal("2Av 4v 4^ 2A^", Steps(blob, 0x10, ThumbL));
        // KC_A: 親指右「ヴ」= う(0x05) + ゛
        Assert.Equal("5v 5^ 1Av 1A^", Steps(blob, 0x1E, ThumbR));
    }

    [Fact]
    public void Json_RoundTrip_Keeps_Everything()
    {
        var def = NicolaService.CreateStandard();
        def.Output = "jis-kana";
        def.Enabled = false;
        def.Layer = 2;
        def.ThumbLeft = "KC_SPC";
        def.ThumbLeftTap = "KC_SPC";
        def.OnEnter = "KC_ESC";
        def.SimulTermMs = 80;
        def.OverlapRatio = 0.75;
        def.MinOverlapMs = 20;
        def.ContinuousShift = true;
        def.Keys[3].ThumbRight = "";

        var back = NicolaService.FromJson(NicolaService.ToJson(def));
        Assert.Equal(Build(def), Build(back));
        Assert.Equal(def.Keys.Select(k => (k.Key, k.RightHand, k.Single, k.ThumbLeft, k.ThumbRight)),
                     back.Keys.Select(k => (k.Key, k.RightHand, k.Single, k.ThumbLeft, k.ThumbRight)));
        Assert.False(back.Enabled);
        Assert.True(back.ContinuousShift);
        Assert.Equal(0.75, back.OverlapRatio);
    }

    [Theory]
    [InlineData("thumb-same")]
    [InlineData("char-is-thumb")]
    [InlineData("duplicate")]
    [InlineData("layer")]
    [InlineData("simul")]
    [InlineData("output")]
    [InlineData("bad-key")]
    [InlineData("too-many-steps")]
    public void Invalid_Definitions_Are_Rejected(string which)
    {
        var def = NicolaService.CreateStandard();
        switch (which)
        {
            case "thumb-same": def.ThumbRight = def.ThumbLeft; break;
            case "char-is-thumb": def.Keys[0].Key = "KC_MHEN"; break;
            case "duplicate": def.Keys[1].Key = def.Keys[0].Key; break;
            case "layer": def.Layer = KbdLayerClient.MaxLayers; break;
            case "simul": def.SimulTermMs = 0; break;
            case "output": def.Output = "kana"; break;
            case "bad-key": def.ThumbLeft = "MO(1)"; break;
            case "too-many-steps": def.Keys[0].Single = new string('っ', 11); break; // xtu ×11 = 66ステップ（最大64）
        }
        var errors = new List<string>();
        Assert.Null(NicolaService.BuildBlob(def, new List<string>(), errors));
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void FromJson_Rejects_Malformed()
    {
        Assert.Throws<InvalidDataException>(() => NicolaService.FromJson("[1]"));
        Assert.Throws<InvalidDataException>(() => NicolaService.FromJson("{\"left\": {\"KC_Q\": []}}"));
        Assert.Throws<InvalidDataException>(() => NicolaService.FromJson("{\"left\": {\"KC_Q\": [1]}}"));
        Assert.Throws<InvalidDataException>(() => NicolaService.FromJson("{ not json"));
    }

    // ------------------------------------------------------------------
    // CLI との照合（KeymapTool.exe --dump-nicola）
    // ------------------------------------------------------------------

    private static string? FindKeymapTool()
    {
        foreach (var config in new[] { "Release", "Debug" })
        {
            var p = Path.Combine(RepoRoot(), "driver", "KeymapTool", "x64", config, "KeymapTool.exe");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>NicolaTables::PrintKanaBlob と同じ形式で、キーと項目の行を作る（出力の手順の位置は比べない）。</summary>
    private static List<string> DumpKanaLines(byte[] blob)
    {
        var info = Parse(blob);
        var lines = new List<string>();
        for (int i = 0; i < info.Keys.Count; i++)
        {
            var k = info.Keys[i];
            var sb = new StringBuilder($"    key[{i,3}] 0x{k.ScanCode:X4} maxChord={k.MaxChord}");
            if ((k.Flags & KanaLayoutService.KeyRelease) != 0) sb.Append(" release");
            if ((k.Flags & KanaLayoutService.KeyThumbLeft) != 0) sb.Append(" thumbLeft");
            if ((k.Flags & KanaLayoutService.KeyThumbRight) != 0) sb.Append(" thumbRight");
            if (k.TapScanCode != 0) sb.Append($" tap=0x{k.TapScanCode:X4}");
            lines.Add(sb.ToString());
        }
        for (int i = 0; i < info.Entries.Count; i++)
        {
            var e = info.Entries[i];
            var sb = new StringBuilder($"    entry[{i,4}] state {e.State} {{{string.Join(" ", e.ScanCodes.Select(sc => sc.ToString("X4")))}}} ->");
            if (e.Steps.Count == 0) sb.Append(" -");
            foreach (var st in e.Steps) sb.Append($" {st.ScanCode:X}{(st.IsBreak ? '^' : 'v')}");
            if (e.NextState != 0) sb.Append($"  next state {e.NextState}");
            lines.Add(sb.ToString());
        }
        return lines;
    }

    [Theory]
    [InlineData("romaji")]
    [InlineData("jis-kana")]
    public void Matches_KeymapTool_DumpNicola(string output)
    {
        var exe = FindKeymapTool();
        if (exe == null) return; // CLIが未ビルドなら照合しない（tools/Check-NicolaTables.ps1 の表の照合は別にある）

        var def = NicolaService.FromJson(File.ReadAllText(SamplePath));
        def.Output = output;
        var json = Path.Combine(Path.GetTempPath(), $"nicola-check-{output}-{Environment.ProcessId}.json");
        NicolaService.Save(def, json);
        try
        {
            var psi = new ProcessStartInfo(exe, $"--dump-nicola \"{json}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var proc = Process.Start(psi)!;
            string stdout = proc.StandardOutput.ReadToEnd();
            proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            Assert.Equal(0, proc.ExitCode);

            var cliLines = stdout.Replace("\r", "").Split('\n').Where(l => l.StartsWith("    key[") || l.StartsWith("    entry[")).ToList();
            Assert.NotEmpty(cliLines);
            Assert.Equal(cliLines, DumpKanaLines(Build(def)));
        }
        finally { File.Delete(json); }
    }
}
