using Kasane.Interop;
using Kasane.Layout;
using Kasane.Model;
using Kasane.Model.Portable;
using Xunit;

namespace Kasane.Tests;

/// <summary>修飾キーを押し直すまでの待ち（RepressDelayMs）の設定。null = 既定（600）、0 = 待たない、1〜2000 = その値。</summary>
public class RepressDelaySettingsTests
{
    private static KeyboardLayout Ten => LayoutFixture.TenKey;

    // ---- ドライバへの要求（SET_CONFIG v3）----

    [Theory]
    [InlineData(null, 0u)]            // 既定 → ドライバへは 0（既定）
    [InlineData(0u, 0xFFFFFFFFu)]     // 待たない → ドライバへは NONE
    [InlineData(600u, 600u)]
    [InlineData(2000u, 2000u)]
    public void SetConfigRequest_MapsTheWaitToTheDriversConvention(uint? ms, uint expected)
    {
        var data = KbdLayerClient.BuildSetConfigRequest(0x55F70000, 200, 50, 200, 0, 0, 0, ms, null);
        Assert.Equal(36, data.Length); // v4: UniqId + 8 項目
        Assert.Equal(0x55F70000u, BitConverter.ToUInt32(data, 0));
        Assert.Equal(expected, BitConverter.ToUInt32(data, 28));
    }

    // ---- 検証 ----

    [Fact]
    public void Compile_PassesTheWaitThrough()
    {
        var p = ProjectService.CreateDefault(1, null, Ten, true);
        Assert.Null(ProjectService.Compile(p, Ten).RepressDelayMs);
        p.RepressDelayMs = 0;
        Assert.Equal(0u, ProjectService.Compile(p, Ten).RepressDelayMs);
        p.RepressDelayMs = 2000;
        Assert.Equal(2000u, ProjectService.Compile(p, Ten).RepressDelayMs);
    }

    [Fact]
    public void Compile_RejectsAWaitOverTheLimit()
    {
        var p = ProjectService.CreateDefault(1, null, Ten, true);
        p.RepressDelayMs = 2001;
        var ex = Assert.Throws<InvalidOperationException>(() => ProjectService.Compile(p, Ten));
        Assert.Contains("2000", ex.Message);
    }

    // ---- インストール時にレジストリへ書く値 ----

    private static DriverSettings Settings(uint? repress) =>
        new(null, 0, 0, 0, 0, 0, 0,
            new Dictionary<int, List<MacroStep>>(),
            new Dictionary<int, ComboEntry?>(),
            new Dictionary<int, TapDanceEntry?>(),
            new Dictionary<int, KeyOverrideEntry?>(),
            null, null, false, new List<string>(), repress);

    [Theory]
    [InlineData(null, 600)]  // 既定は、ドライバが読み込む既定値と同じ 600 を書く
    [InlineData(0u, 0)]      // 待たない
    [InlineData(1500u, 1500)]
    public void PersistedValues_WriteTheEffectiveWait(uint? ms, int expected)
    {
        var v = PersistedSettings.BuildValues(Settings(ms)).ToDictionary(x => x.Name, x => x.Value);
        Assert.Equal(expected, v["RepressDelayMs"]);
    }

    [Fact]
    public void PersistedValues_RejectAWaitOverTheLimit() =>
        Assert.Throws<InvalidOperationException>(() => PersistedSettings.BuildValues(Settings(2001)));

    // ---- 交換ファイル ----

    [Theory]
    [InlineData(null)]
    [InlineData(0u)]
    [InlineData(800u)]
    public void Portable_RoundTripsTheWait(uint? ms)
    {
        var src = ProjectService.CreateDefault(1, null, Ten, true);
        src.RepressDelayMs = ms;
        var kb = PortableExporter.ExportKeyboard(src, Ten, null, new ExportOptions(), new PortableReport());
        Assert.Equal(ms, kb.Timing!.RepressDelayMs);

        var target = ProjectService.CreateDefault(2, null, Ten, true);
        target.RepressDelayMs = 1234; // 読み込みで置き換わる
        PortableImporter.Import(kb, target, Ten, null, null, new ImportOptions(), layerScope: false);
        Assert.Equal(ms, target.RepressDelayMs);
    }

    [Fact]
    public void Portable_IgnoresAWaitOverTheLimit()
    {
        var src = ProjectService.CreateDefault(1, null, Ten, true);
        var kb = PortableExporter.ExportKeyboard(src, Ten, null, new ExportOptions(), new PortableReport());
        kb.Timing!.RepressDelayMs = 99999;

        var target = ProjectService.CreateDefault(2, null, Ten, true);
        target.RepressDelayMs = 700;
        PortableImporter.Import(kb, target, Ten, null, null, new ImportOptions(), layerScope: false);
        Assert.Null(target.RepressDelayMs); // 範囲外は既定に戻す（ドライバの値は変えない）
    }
}
