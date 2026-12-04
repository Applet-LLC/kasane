using Kasane.Interop;
using Kasane.Model;

namespace Kasane.Tests;

/// <summary>設定ダイアログの共有範囲タブの、接続中のキーボードの一覧（グループの分け方、メインと選択の印、並び）。</summary>
public class SharingOverviewTests
{
    private const uint Glob = KbdLayerClient.BindingGlobal;
    private const uint Model = KbdLayerClient.BindingModel;
    private const uint Inst = KbdLayerClient.BindingInstance;

    private static DeviceInfo Dev(uint id, bool hasMap = true, bool enabled = true, string hw = "HID\\X") => new(id, hasMap, enabled, 0, hw);

    private static List<SharingGroup> Build(IReadOnlyList<DeviceInfo> devices, Dictionary<uint, DeviceScope?> scopes,
                                            EditorState? state = null, uint selected = 0) =>
        SharingOverview.Build(devices, id => scopes.GetValueOrDefault(id), id => $"{id:X8} name", state ?? new EditorState(), selected);

    private static DeviceScope Scope(uint id, uint model, uint binding) => new(id, model, binding);

    [Fact]
    public void AllGlobal_IsOneGroupWithEveryKeyboard_OrderedByUniqId()
    {
        var devices = new[] { Dev(0xCCF10000), Dev(0x55F70000), Dev(0x6EE20000) };
        var scopes = devices.ToDictionary(d => d.UniqId, d => (DeviceScope?)Scope(d.UniqId, 0x1111, Glob));

        var groups = Build(devices, scopes);

        var g = Assert.Single(groups);
        Assert.Equal(SharingGroupKind.Global, g.Kind);
        Assert.Equal(new[] { 0x55F70000u, 0x6EE20000u, 0xCCF10000u }, g.Rows.Select(r => r.UniqId));
        Assert.Equal(3, SharingOverview.Count(groups));
    }

    [Fact]
    public void MixedScopes_AreSeparatedInTheDocumentedOrder()
    {
        var devices = new[] { Dev(1), Dev(2), Dev(3), Dev(4), Dev(5), Dev(6) };
        var scopes = new Dictionary<uint, DeviceScope?>
        {
            [1] = Scope(1, 0xAAAA, Inst),   // この1台だけ
            [2] = Scope(2, 0x2222, Model),  // 同じ型番（型番 2222）
            [3] = Scope(3, 0x1111, Model),  // 同じ型番（型番 1111）
            [4] = Scope(4, 0x1111, Model),  // 同じ型番（型番 1111）
            [5] = Scope(5, 0, Model),       // 型番を取れない
            [6] = Scope(6, 0x9999, Glob),   // すべてのキーボードで共有
        };

        var groups = Build(devices, scopes);

        Assert.Equal(new[] { SharingGroupKind.Global, SharingGroupKind.Model, SharingGroupKind.Model, SharingGroupKind.ModelUnknown, SharingGroupKind.Instance },
                     groups.Select(g => g.Kind));
        Assert.Equal(new uint[] { 6 }, groups[0].Rows.Select(r => r.UniqId));
        Assert.Equal(new uint[] { 3, 4 }, groups[1].Rows.Select(r => r.UniqId));   // 型番の順（1111 が先）、同じ型番は 1 グループ
        Assert.Equal(new uint[] { 2 }, groups[2].Rows.Select(r => r.UniqId));
        Assert.Equal(new uint[] { 5 }, groups[3].Rows.Select(r => r.UniqId));
        Assert.Equal(new uint[] { 1 }, groups[4].Rows.Select(r => r.UniqId));
        Assert.Contains("1111", groups[1].Title);
        Assert.Equal(6, SharingOverview.Count(groups));
    }

    [Fact]
    public void ModelScopeWithoutModelKey_IsNotGroupedWithOtherModels()
    {
        // 型番が 0 のキーボードは、ドライバが、この 1 台だけの保存先にする。同じ型番のグループには入れない。
        var devices = new[] { Dev(1), Dev(2) };
        var scopes = new Dictionary<uint, DeviceScope?> { [1] = Scope(1, 0, Model), [2] = Scope(2, 0, Model) };

        var groups = Build(devices, scopes);

        var g = Assert.Single(groups);
        Assert.Equal(SharingGroupKind.ModelUnknown, g.Kind);
        Assert.Equal(2, g.Rows.Count);
    }

    [Fact]
    public void MainAndSelectedMarks_AreAddedToTheRightRows()
    {
        var devices = new[] { Dev(0x55F70000), Dev(0xCCF10000, enabled: false), Dev(0xCFE60000, hasMap: false) };
        var scopes = new Dictionary<uint, DeviceScope?>
        {
            [0x55F70000] = Scope(0x55F70000, 0x1, Glob),
            [0xCCF10000] = Scope(0xCCF10000, 0x2, Glob),
            [0xCFE60000] = Scope(0xCFE60000, 0x3, Inst),
        };
        var state = new EditorState();
        state.SetMain(SharedStore.GlobalKey, 0x55F70000);

        var groups = Build(devices, scopes, state, selected: 0xCCF10000);

        var global = groups.Single(g => g.Kind == SharingGroupKind.Global).Rows;
        var first = global.Single(r => r.UniqId == 0x55F70000);
        var second = global.Single(r => r.UniqId == 0xCCF10000);
        Assert.Contains("メイン", first.Marks);
        Assert.Contains("ON", first.Marks);
        Assert.DoesNotContain("いま選んでいる", first.Marks);
        Assert.DoesNotContain("メイン", second.Marks);
        Assert.Contains("OFF", second.Marks);
        Assert.Contains("いま選んでいる", second.Marks);
        // この 1 台だけには、メインの考え方が無い。設定の無いキーボードは「設定なし」。
        var instance = groups.Single(g => g.Kind == SharingGroupKind.Instance).Rows.Single();
        Assert.DoesNotContain("メイン", instance.Marks);
        Assert.Contains("設定なし", instance.Marks);
    }

    [Fact]
    public void ModelGroup_MarksTheMainOfThatModelOnly()
    {
        var devices = new[] { Dev(1), Dev(2), Dev(3) };
        var scopes = new Dictionary<uint, DeviceScope?>
        {
            [1] = Scope(1, 0x1111, Model), [2] = Scope(2, 0x1111, Model), [3] = Scope(3, 0x2222, Model),
        };
        var state = new EditorState();
        state.SetMain("M_00001111", 2);
        state.SetMain("M_00002222", 3);

        var groups = Build(devices, scopes, state);

        var g1 = groups.First(g => g.Title.Contains("00001111")).Rows;
        Assert.DoesNotContain("メイン", g1.Single(r => r.UniqId == 1).Marks);
        Assert.Contains("メイン", g1.Single(r => r.UniqId == 2).Marks);
        Assert.Contains("メイン", groups.First(g => g.Title.Contains("00002222")).Rows.Single().Marks);
    }

    [Fact]
    public void KeyboardWithoutScope_AndUniqIdZero_AreLeftOut()
    {
        var devices = new[] { Dev(0), Dev(1), Dev(2) };
        var scopes = new Dictionary<uint, DeviceScope?> { [1] = Scope(1, 0x1, Glob), [2] = null };

        var groups = Build(devices, scopes);

        Assert.Equal(1, SharingOverview.Count(groups));
        Assert.Equal(1u, groups.Single().Rows.Single().UniqId);
    }

    [Fact]
    public void NoKeyboards_GivesNoGroups()
    {
        Assert.Empty(Build(Array.Empty<DeviceInfo>(), new Dictionary<uint, DeviceScope?>()));
    }

    [Fact]
    public void ToolTip_ShowsHardwareIdOrNoteWhenMissing()
    {
        var devices = new[] { Dev(1, hw: "HID\\VID_04F2&PID_0400"), Dev(2, hw: "") };
        var scopes = new Dictionary<uint, DeviceScope?> { [1] = Scope(1, 0xABCD, Glob), [2] = Scope(2, 0, Glob) };

        var rows = Build(devices, scopes).Single().Rows;

        Assert.Contains("HID\\VID_04F2&PID_0400", rows.Single(r => r.UniqId == 1).ToolTip);
        Assert.Contains("ModelKey 0000ABCD", rows.Single(r => r.UniqId == 1).ToolTip);
        Assert.Contains("ハードウェア ID なし", rows.Single(r => r.UniqId == 2).ToolTip);
    }
}
