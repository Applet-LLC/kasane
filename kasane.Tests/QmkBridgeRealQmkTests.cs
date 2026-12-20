using Kasane.Import.Qmk;
using Kasane.Interop;

namespace Kasane.Tests;

/// <summary>
/// 実物の QMK（QMK MSYS で入れた qmk_firmware）に対して、ブリッジの exe を kasane の QmkBridgeClient から使う。
/// 環境変数 KASANE_QMK_REAL_EXE（kasane-qmk-bridge.exe のパス）を設定したときだけ動く。QMK の場所は、ブリッジが探す（QMK_HOME など）。
/// 試験の対象は planck/rev6（QMK の標準のキーボード）。QMK のファイルは、kasane のフォルダにはコピーしない。
/// </summary>
public class QmkBridgeRealQmkTests
{
    private static string? Exe => Environment.GetEnvironmentVariable("KASANE_QMK_REAL_EXE");

    [Fact]
    public void RealQmk_Describe_GivesTheBoardMapOfThePlanck_AndTheDefaultKeymapIsUsed()
    {
        if (string.IsNullOrEmpty(Exe)) return;
        var client = new QmkBridgeClient(Exe);
        Assert.True(client.Version().Ok);
        Assert.Contains("planck/rev6", client.ListKeyboards("planck", 50));

        var d = client.Describe("planck/rev6");
        Assert.Equal("LAYOUT_ortho_4x12", d.Layout);
        Assert.Equal(48, d.KeyCount);
        Assert.NotNull(d.DefaultLayers);             // 既定のキーマップが別名のレイアウトを使っていても、使える
        var map = QmkBridgeClient.ToBoardMap(d)!;
        Assert.Equal(48, map.Count);
        Assert.True(map.Identity.Count(i => i != null) >= 40);
    }

    [Fact]
    public void RealQmk_Normalize_And_Keycodes()
    {
        if (string.IsNullOrEmpty(Exe)) return;
        var client = new QmkBridgeClient(Exe);
        var n = client.Normalize(new[] { "JP_YEN", "KC_A", "NOT_A_KEYCODE" });
        Assert.Equal("KC_INT3", n["JP_YEN"]);
        Assert.Equal("KC_A", n["KC_A"]);
        Assert.Null(n["NOT_A_KEYCODE"]);
        var names = client.Keycodes();
        Assert.Contains("KC_A", names);
        Assert.Contains("KC_LNG1", names);
    }
}
