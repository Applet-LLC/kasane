using Kasane.Interop;
using Kasane.Model;
using Microsoft.Win32;

namespace Kasane.Tests;

/// <summary>エディタの状態（最後に選んだキーボード・メインのキーボード）と、保存先の求め方（2026-12-02）。</summary>
public class EditorStateTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kasane-editorstate-" + Guid.NewGuid().ToString("N"));

    public EditorStateTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void Load_NoFile_IsEmpty()
    {
        var s = EditorState.Load(_dir);
        Assert.Null(s.LastSelectedId);
        Assert.Empty(s.Mains);
    }

    [Fact]
    public void SaveAndLoad_RoundTrips()
    {
        var s = new EditorState();
        s.SetLastSelected(0xCFE60000);
        s.SetMain("G_All", 0x55F70000);
        s.SetMain("M_6C1A0000", 0xCFE60000);
        Assert.True(s.TrySave(_dir));

        var loaded = EditorState.Load(_dir);
        Assert.Equal(0xCFE60000u, loaded.LastSelectedId);
        Assert.Equal(0x55F70000u, loaded.MainFor("G_All"));
        Assert.Equal(0xCFE60000u, loaded.MainFor("m_6c1a0000")); // 大文字と小文字は区別しない
        Assert.Null(loaded.MainFor("M_0B450000"));
        Assert.Null(loaded.MainFor(null));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("{\"LastSelected\":\"zzzz\",\"Mains\":{\"G_All\":\"00000000\"}}")]
    public void Load_BrokenOrInvalid_IsEmptyOrIgnored(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(EditorState.FilePath(_dir))!); // state\
        File.WriteAllText(EditorState.FilePath(_dir), json);
        var s = EditorState.Load(_dir);
        Assert.Null(s.LastSelectedId);
        Assert.Null(s.MainFor("G_All"));
    }

    [Fact]
    public void ClearMainsOf_RemovesOnlyOtherStores()
    {
        var s = new EditorState();
        s.SetMain("G_All", 0x11110000);
        s.SetMain("M_6C1A0000", 0x11110000);
        s.SetMain("M_0B450000", 0x22220000);

        s.ClearMainsOf(0x11110000, exceptKey: "M_6C1A0000");

        Assert.Null(s.MainFor("G_All"));
        Assert.Equal(0x11110000u, s.MainFor("M_6C1A0000"));
        Assert.Equal(0x22220000u, s.MainFor("M_0B450000"));
    }

    // ドライバの BuildLayerMapsSubKeyPath と同じ規則。
    [Theory]
    [InlineData(KbdLayerClient.BindingGlobal, 0x6C1A0000u, "G_All")]
    [InlineData(KbdLayerClient.BindingGlobal, 0u, "G_All")]
    [InlineData(KbdLayerClient.BindingModel, 0x6C1A0000u, "M_6C1A0000")]
    [InlineData(KbdLayerClient.BindingModel, 0u, null)]         // 型番が取れない（Bluetooth など）: この 1 台だけの保存先
    [InlineData(KbdLayerClient.BindingInstance, 0x6C1A0000u, null)]
    [InlineData(7u, 0x6C1A0000u, "M_6C1A0000")]                  // 知らない値は、ドライバと同じく Model
    public void SharedStoreKey_FollowsDriverRules(uint binding, uint modelKey, string? expected) =>
        Assert.Equal(expected, SharedStore.KeyFor(new DeviceScope(0xCFE60000, modelKey, binding)));
}

/// <summary>共有範囲の記録（Parameters\DeviceBinding）の読み書き。HKCU の作業用キーで試す。</summary>
public class DeviceBindingRecordTests : IDisposable
{
    private const string TestRoot = @"Software\kasane-tests\DeviceBinding";
    private const string LayerMaps = TestRoot + @"\LayerMaps";

    public DeviceBindingRecordTests() => Registry.CurrentUser.DeleteSubKeyTree(TestRoot, throwOnMissingSubKey: false);

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(TestRoot, throwOnMissingSubKey: false);

    [Fact]
    public void ReadDeviceBinding_NoRecord_IsNull()
    {
        var store = new PersistedSettings(Registry.CurrentUser, LayerMaps);
        Assert.Null(store.ReadDeviceBinding(0xCCF10000));
        Assert.Null(store.ReadDeviceBinding(0));
    }

    [Fact]
    public void WriteThenRead_ReturnsBinding()
    {
        var store = new PersistedSettings(Registry.CurrentUser, LayerMaps);
        store.WriteDeviceBinding(0xCCF10000, KbdLayerClient.BindingGlobal);
        Assert.Equal(KbdLayerClient.BindingGlobal, store.ReadDeviceBinding(0xCCF10000));
        Assert.Null(store.ReadDeviceBinding(0x55F70000));
    }
}
