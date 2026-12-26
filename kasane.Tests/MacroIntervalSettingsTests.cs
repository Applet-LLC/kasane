using Kasane.Interop;
using Kasane.Layout;
using Kasane.Model;
using Kasane.Model.Portable;
using Xunit;

namespace Kasane.Tests;

/// <summary>マクロの間隔（MacroIntervalMs）の設定。null = 既定（15）、0 = 空けない、1〜50 = その値。</summary>
public class MacroIntervalSettingsTests
{
    private static KeyboardLayout Ten => LayoutFixture.TenKey;

    // ---- ドライバへの要求（SET_CONFIG v4）----

    [Theory]
    [InlineData(null, 0u)]            // 既定 → ドライバへは 0（既定）
    [InlineData(0u, 0xFFFFFFFFu)]     // 空けない → ドライバへは NONE
    [InlineData(15u, 15u)]
    [InlineData(50u, 50u)]
    public void SetConfigRequest_MapsTheIntervalToTheDriversConvention(uint? ms, uint expected)
    {
        var data = KbdLayerClient.BuildSetConfigRequest(0x55F70000, 200, 50, 200, 0, 0, 0, 1200, ms);
        Assert.Equal(36, data.Length); // v4: UniqId + 8 項目
        Assert.Equal(0x55F70000u, BitConverter.ToUInt32(data, 0));
        Assert.Equal(expected, BitConverter.ToUInt32(data, 32));
    }

    // ---- 検証 ----

    [Fact]
    public void Compile_PassesTheIntervalThrough()
    {
        var p = ProjectService.CreateDefault(1, null, Ten, true);
        Assert.Null(ProjectService.Compile(p, Ten).MacroIntervalMs);
        p.MacroIntervalMs = 0;
        Assert.Equal(0u, ProjectService.Compile(p, Ten).MacroIntervalMs);
        p.MacroIntervalMs = 50;
        Assert.Equal(50u, ProjectService.Compile(p, Ten).MacroIntervalMs);
    }

    [Fact]
    public void Compile_RejectsAnIntervalOverTheLimit()
    {
        var p = ProjectService.CreateDefault(1, null, Ten, true);
        p.MacroIntervalMs = 51;
        var ex = Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(p, Ten));
        Assert.Contains("50", ex.Message);
    }

    // ---- インストール時にレジストリへ書く値 ----

    private static DriverSettings Settings(uint? interval) =>
        new(null, 0, 0, 0, 0, 0, 0,
            new Dictionary<int, List<MacroStep>>(),
            new Dictionary<int, ComboEntry?>(),
            new Dictionary<int, TapDanceEntry?>(),
            new Dictionary<int, KeyOverrideEntry?>(),
            null, null, false, new List<string>(), MacroIntervalMs: interval);

    [Theory]
    [InlineData(null, 15)]   // 既定は、ドライバが読み込む既定値と同じ 15 を書く
    [InlineData(0u, 0)]      // 空けない
    [InlineData(25u, 25)]
    public void PersistedValues_WriteTheEffectiveInterval(uint? ms, int expected)
    {
        var v = PersistedSettings.BuildValues(Settings(ms)).ToDictionary(x => x.Name, x => x.Value);
        Assert.Equal(expected, v["MacroIntervalMs"]);
    }

    [Fact]
    public void PersistedValues_RejectAnIntervalOverTheLimit() =>
        Assert.Throws<InvalidOperationException>(() => PersistedSettings.BuildValues(Settings(51)));

    // ---- 交換ファイル ----

    [Theory]
    [InlineData(null)]
    [InlineData(0u)]
    [InlineData(30u)]
    public void Portable_RoundTripsTheInterval(uint? ms)
    {
        var src = ProjectService.CreateDefault(1, null, Ten, true);
        src.MacroIntervalMs = ms;
        var kb = PortableExporter.ExportKeyboard(src, Ten, null, new ExportOptions(), new PortableReport());
        Assert.Equal(ms, kb.Timing!.MacroIntervalMs);

        var target = ProjectService.CreateDefault(2, null, Ten, true);
        target.MacroIntervalMs = 44; // 読み込みで置き換わる
        PortableImporter.Import(kb, target, Ten, null, null, new ImportOptions(), layerScope: false);
        Assert.Equal(ms, target.MacroIntervalMs);
    }

    [Fact]
    public void Portable_IgnoresAnIntervalOverTheLimit()
    {
        var src = ProjectService.CreateDefault(1, null, Ten, true);
        var kb = PortableExporter.ExportKeyboard(src, Ten, null, new ExportOptions(), new PortableReport());
        kb.Timing!.MacroIntervalMs = 99999;

        var target = ProjectService.CreateDefault(2, null, Ten, true);
        target.MacroIntervalMs = 40;
        PortableImporter.Import(kb, target, Ten, null, null, new ImportOptions(), layerScope: false);
        Assert.Null(target.MacroIntervalMs); // 範囲外は既定に戻す（ドライバの値は変えない）
    }
}
