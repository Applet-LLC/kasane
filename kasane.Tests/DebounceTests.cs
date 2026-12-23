using System.Text.Json;
using Kasane.Interop;
using Kasane.Layout;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Tests;

/// <summary>チャタリング防止（2026-12-23）: 検証・レジストリの形・設定ファイルの往復・初期化・レイアウトの変更。</summary>
public class DebounceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kasane-debounce-" + Guid.NewGuid().ToString("N"));

    public DebounceTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static KeyboardLayout Ten => LayoutFixture.TenKey;

    // テンキーと順番が違い、KC_KP_9・KC_KP_8 と KC_A だけのレイアウト。
    private KeyboardLayout Small()
    {
        string path = Path.Combine(_dir, "kle-small.json");
        File.WriteAllText(path, "[[\"9\\n\\n\\n\\nKC_KP_9\",\"8\\n\\n\\n\\nKC_KP_8\",\"A\\n\\n\\n\\nKC_A\"]]");
        return KeyboardLayout.Load(path);
    }

    private static int SlotOf(KeyboardLayout l, string keycode) => l.Slots.First(s => s.DefaultKeycode == keycode).Index;

    private static KeymapProject Project(params DebounceDef[] defs)
    {
        var p = ProjectService.CreateDefault(0xCDEC0001, "HID\\VID_1", Ten, true);
        p.Debounces.AddRange(defs);
        return p;
    }

    private static DebounceDef Def(int id, string key, int ms = 30, bool disabled = false) =>
        new() { Id = id, Slot = SlotOf(Ten, key), TimeMs = ms, Disabled = disabled };

    [Fact]
    public void Compile_UsesThePhysicalScanCode_AndSkipsDisabled()
    {
        var p = Project(Def(0, "KC_KP_9"), Def(3, "KC_KP_8", 45), Def(5, "KC_KP_7", disabled: true));
        p.Layers[0][SlotOf(Ten, "KC_KP_9")] = "KC_F13"; // 割り当てを変えても、対象は押したキー自身
        p.MeasuredScanCodes[SlotOf(Ten, "KC_KP_8")] = 0xE048; // 実測値があれば、それを使う
        var d = ProjectService.Compile(p, Ten).Debounces!;
        Assert.Equal(new[] { 0, 3 }, d.Keys.OrderBy(k => k));
        Assert.Equal(new DebounceEntry(0x0049, 30), d[0]);
        Assert.Equal(new DebounceEntry(0xE048, 45), d[3]);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(201)]
    [InlineData(0)]
    public void Compile_RejectsTimeOutOfRange(int ms) =>
        Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(Project(Def(0, "KC_KP_9", ms)), Ten));

    [Fact]
    public void Compile_RejectsSameKeyTwice_UnlessOneIsDisabled()
    {
        Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(Project(Def(0, "KC_KP_9"), Def(1, "KC_KP_9", 40)), Ten));
        Assert.Single(ProjectService.Compile(Project(Def(0, "KC_KP_9"), Def(1, "KC_KP_9", 40, disabled: true)), Ten).Debounces!);
    }

    [Fact]
    public void Compile_RejectsUnknownKeyIdAndPause()
    {
        Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(Project(new DebounceDef { Id = 0, Slot = 9999 }), Ten));
        Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(Project(Def(16, "KC_KP_9")), Ten));
        var pause = Project(Def(0, "KC_KP_9"));
        pause.MeasuredScanCodes[SlotOf(Ten, "KC_KP_9")] = 0xE11D;
        Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(pause, Ten));
    }

    [Fact]
    public void Registry_ValueMatchesTheDriver()
    {
        // LayerEngine.c の LoadPersistedDebounceForDevice: 16 × { USHORT ScanCode; USHORT TimeMs; }
        var values = PersistedSettings.BuildValues(ProjectService.Compile(Project(Def(2, "KC_KP_9", 45)), Ten));
        var blob = (byte[])values.Single(v => v.Name == "Debounce").Value;
        Assert.Equal(64, blob.Length);
        Assert.Equal(0x0049, BitConverter.ToUInt16(blob, 8));
        Assert.Equal(45, BitConverter.ToUInt16(blob, 10));
        Assert.All(blob.Where((_, i) => i is < 8 or > 11), b => Assert.Equal(0, b));
        Assert.DoesNotContain(PersistedSettings.BuildValues(ProjectService.Compile(Project(), Ten)), v => v.Name == "Debounce");
    }

    [Fact]
    public void Portable_RoundTrips_ToAnotherLayoutByScanCode()
    {
        var p = Project(Def(0, "KC_KP_9", 45), Def(1, "KC_KP_7", 20, disabled: true));
        p.DebounceNames = new() { [0] = "傷んだ9" };
        var file = PortableExporter.NewFile(PortableScope.Keyboard);
        file.Keyboards.Add(PortableExporter.ExportKeyboard(p, Ten, null, new ExportOptions(), new PortableReport()));
        string json = PortableIO.ToJson(file);
        Assert.Contains("\"SC_0049\"", json);
        Assert.Equal(1, file.RequiredVersion); // 古い版は読み飛ばすだけなので、版は上げない

        Assert.True(PortableIO.TryParse(json, out var read, out string? error), error);
        var small = Small();
        var target = ProjectService.CreateDefault(1, "x", small, true);
        var r = PortableImporter.Import(read!.Keyboards[0], target, small, null, null, new ImportOptions(), false);
        var d = Assert.Single(target.Debounces);
        Assert.Equal((0, SlotOf(small, "KC_KP_9"), 45), (d.Id, d.Slot, d.TimeMs));
        Assert.Equal("傷んだ9", target.DebounceNames![0]);
        Assert.Contains(r.Report.Lines, l => l.Text.Contains("SC_0047")); // 無いキーは知らせる

        var same = Project();
        PortableImporter.Import(read.Keyboards[0], same, Ten, null, null, new ImportOptions(), false);
        Assert.True(same.Debounces.Single(x => x.Id == 1).Disabled);
    }

    [Fact]
    public void Portable_AppendKeepsCurrentSettingOfTheSameKey_AndFindsAFreeId()
    {
        var kb = PortableExporter.ExportKeyboard(Project(Def(0, "KC_KP_9", 45), Def(1, "KC_KP_8", 50)), Ten, null, new ExportOptions(), new PortableReport());
        var target = Project(Def(1, "KC_KP_9", 20));
        PortableImporter.Import(kb, target, Ten, null, null, new ImportOptions { Mode = ImportMode.Append }, false);
        Assert.Equal(20, target.Debounces.Single(d => d.Slot == SlotOf(Ten, "KC_KP_9")).TimeMs);
        Assert.Equal(0, target.Debounces.Single(d => d.Slot == SlotOf(Ten, "KC_KP_8")).Id);
    }

    [Fact]
    public void Portable_FileWithoutDebounce_LeavesCurrentSettings()
    {
        var kb = PortableExporter.ExportKeyboard(Project(), Ten, null, new ExportOptions(), new PortableReport());
        kb.Debounces = null; // 1.03 までのファイル
        var target = Project(Def(0, "KC_KP_9"));
        PortableImporter.Import(kb, target, Ten, null, null, new ImportOptions(), false);
        Assert.Single(target.Debounces);
    }

    [Fact]
    public void Clear_RemovesProjectAndRegistryValue()
    {
        var p = Project(Def(0, "KC_KP_9"));
        p.DebounceNames = new() { [0] = "x" };
        var o = new ClearOptions { Debounces = true };
        ClearService.ResetProject(p, Ten, o);
        Assert.Empty(p.Debounces);
        Assert.Null(p.DebounceNames);
        Assert.Equal(new[] { "Debounce" }, DriverSettingsRegistry.ValueNames(o));
        Assert.True(o.Any);
    }

    [Fact]
    public void ChangingTheLayout_MovesEntriesByScanCode()
    {
        var small = Small();
        var from = Project(Def(0, "KC_KP_8", 45), Def(1, "KC_KP_7"));
        var to = ProjectService.CreateDefault(1, "x", small, true);
        var d = Assert.Single(ProjectService.MoveDebounces(from, Ten, to, small));
        Assert.Equal((0, SlotOf(small, "KC_KP_8"), 45), (d.Id, d.Slot, d.TimeMs));
    }

    [Fact]
    public void ProjectJson_RoundTrips_AndOldFilesLoad()
    {
        var p = JsonSerializer.Deserialize<KeymapProject>(JsonSerializer.Serialize(Project(Def(4, "KC_KP_9", 45))))!;
        Assert.Equal((4, 45), (p.Debounces[0].Id, p.Debounces[0].TimeMs));
        Assert.Empty(JsonSerializer.Deserialize<KeymapProject>("{}")!.Debounces);
    }

    [Fact]
    public void AssignmentList_ShowsEntries()
    {
        string text = RemapTextFormatter.Format(Project(Def(0, "KC_KP_9", 45), Def(1, "KC_KP_8", disabled: true)), Ten, null, null);
        Assert.Contains("debounce 0", text);
        Assert.Contains("45ms", text);
        Assert.Matches("(?m)^# .*debounce 1", text);
    }

    [Fact]
    public void Constants_MatchTheDriverHeader()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "driver", "common", "kbdlayer_ioctl.h"))) dir = dir.Parent;
        string header = File.ReadAllText(Path.Combine(dir!.FullName, "driver", "common", "kbdlayer_ioctl.h"));
        foreach (var (name, value) in new[]
        {
            ("KBDLAYER_MAX_DEBOUNCE_COUNT", KbdLayerClient.MaxDebounceCount), ("KBDLAYER_DEBOUNCE_MIN_MS", KbdLayerClient.MinDebounceMs),
            ("KBDLAYER_DEBOUNCE_MAX_MS", KbdLayerClient.MaxDebounceMs), ("KBDLAYER_DEFAULT_DEBOUNCE_MS", KbdLayerClient.DefaultDebounceMs),
        })
            Assert.Matches($@"#define {name}\s+{value}\b", header);
    }
}
