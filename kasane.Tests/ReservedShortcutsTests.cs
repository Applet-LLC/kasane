using Kasane.Layout;
using Kasane.Model;
using Xunit;

namespace Kasane.Tests;

/// <summary>予約キー操作の判定（2026-12-06、アクセシビリティ計画 5a）。</summary>
public class ReservedShortcutsTests
{
    private static string[] Ids(IEnumerable<ReservedShortcut> list) => list.Select(s => s.Id).ToArray();

    [Theory]
    [InlineData("KC_CAPSLOCK", "KC_LCTRL", "narrator-key")]
    [InlineData("KC_CAPS", "KC_LCTL", "narrator-key")]          // 別名でも同じキー
    [InlineData("KC_INSERT", "KC_NO", "narrator-key")]
    [InlineData("KC_LGUI", "KC_LALT", "win-u")]
    [InlineData("KC_RSHIFT", "KC_A", "filter-keys")]
    [InlineData("KC_LSHIFT", "KC_A", "sticky-keys")]
    [InlineData("KC_LALT", "KC_LCTRL", "high-contrast")]
    [InlineData("KC_PSCREEN", "KC_A", "high-contrast")]
    [InlineData("KC_DELETE", "KC_BSPACE", "sas")]
    public void Remap_OfReservedKey_IsDetected(string printed, string token, string expectedId) =>
        Assert.Contains(expectedId, Ids(ReservedShortcuts.CheckRemap(printed, token)));

    [Fact]
    public void Remap_CriticalComesBeforeWarn()
    {
        var list = ReservedShortcuts.CheckRemap("KC_LGUI", "KC_LALT");
        Assert.Equal(ReservedSeverity.Critical, list[0].Severity);
        Assert.Contains(list, s => s.Severity == ReservedSeverity.Warn); // Win 単体
    }

    [Theory]
    [InlineData("KC_A", "KC_B")]          // 普通の文字キーの入れ替え
    [InlineData("KC_U", "KC_Y")]          // Win+U の U を付け替えても、警告しない（Win 側で見つける）
    [InlineData("KC_SPACE", "KC_ENTER")]
    [InlineData("KC_F1", "KC_F2")]
    [InlineData("KC_CAPSLOCK", "KC_CAPSLOCK")]   // 同じキー
    [InlineData("KC_CAPSLOCK", "KC_TRNS")]       // 透過 = 刻印のまま
    [InlineData("KC_CAPSLOCK", "MT(MOD_LCTL, KC_CAPS)")]  // タップで同じキー
    [InlineData("", "KC_A")]
    public void Remap_OfOrdinaryKey_IsNotDetected(string printed, string token) =>
        Assert.Empty(ReservedShortcuts.CheckRemap(printed, token));

    [Fact]
    public void Remap_ToAReservedKey_IsNotDetected() =>
        Assert.Empty(ReservedShortcuts.CheckRemap("KC_A", "KC_CAPSLOCK")); // 付け替え先が予約キーでも、元のキーは普通

    [Fact]
    public void ForPrintedKey_FindsKeysWithReservations()
    {
        Assert.NotEmpty(ReservedShortcuts.ForPrintedKey("KC_LWIN"));
        Assert.Empty(ReservedShortcuts.ForPrintedKey("KC_Q"));
        Assert.Empty(ReservedShortcuts.ForPrintedKey(null));
    }

    [Theory]
    [InlineData("MOD_LGUI", "KC_U", "win-u")]
    [InlineData("MOD_LGUI|MOD_LCTL", "KC_C", "color-filter")]
    [InlineData("MOD_LGUI|MOD_LCTL", "KC_O", "screen-keyboard")]
    [InlineData("MOD_RGUI", "KC_L", "lock")]
    [InlineData("MOD_LCTL|MOD_LALT", "KC_DELETE", "sas")]
    [InlineData("MOD_LALT", "KC_TAB", "alt-tab")]
    [InlineData("MOD_LCTL", "KC_ESC", "ctrl-esc")]
    [InlineData("", "KC_CAPSLOCK", "narrator-key")]
    public void KeyOverride_ThatTakesAReservedChord_IsDetected(string mods, string key, string expectedId) =>
        Assert.Contains(expectedId, Ids(ReservedShortcuts.CheckKeyOverride(mods, key)));

    [Theory]
    [InlineData("MOD_LSFT", "KC_F1")]   // Shift+キー の置き換えは普通
    [InlineData("MOD_LCTL", "KC_A")]
    [InlineData("MOD_LCTL", "KC_Z")]
    [InlineData("MOD_LGUI", "KC_Q")]    // Win+Q は、この表にない
    [InlineData("", "KC_A")]
    public void KeyOverride_OfOrdinaryChord_IsNotDetected(string mods, string key) =>
        Assert.Empty(ReservedShortcuts.CheckKeyOverride(mods, key));

    [Fact]
    public void ExpandMods_TreatsLeftAndRightTheSame()
    {
        Assert.Equal(new[] { "KC_LGUI", "KC_RGUI", "KC_LCTRL", "KC_RCTRL" }, ReservedShortcuts.ExpandMods("MOD_LGUI|MOD_RCTL").ToArray());
        Assert.Empty(ReservedShortcuts.ExpandMods(""));
    }

    [Fact]
    public void Scan_FindsRemappedCapsAndWinU_ButNotOrdinarySwaps()
    {
        var layout = LayoutFixture.TenKey;
        var project = ProjectService.CreateDefault(1, "HID\\VID_1", layout, true);
        Assert.Empty(ReservedShortcuts.Scan(project, layout));

        // 2つのキーを入れ替える（普通のキー）: 何も出ない。
        int a = layout.Slots.First(s => s.DefaultKeycode != null).Index;
        project.Layers[0][a] = "KC_NO";
        var onlyOrdinary = ReservedShortcuts.Scan(project, layout);
        Assert.DoesNotContain(onlyOrdinary, f => f.Shortcut.Severity == ReservedSeverity.Critical && !f.Where.Contains("KC_NO"));

        project.KeyOverrides.Add(new KeyOverrideDef { Id = 0, Mods = "MOD_LGUI", Key = "KC_U", Replacement = "KC_A" });
        Assert.Contains(ReservedShortcuts.Scan(project, layout), f => f.Shortcut.Id == "win-u");
        project.KeyOverrides[0].Disabled = true;
        Assert.DoesNotContain(ReservedShortcuts.Scan(project, layout), f => f.Shortcut.Id == "win-u");
    }

    [Fact]
    public void Table_HasUniqueIds_AndResolvableKeys()
    {
        Assert.Equal(ReservedShortcuts.All.Count, ReservedShortcuts.All.Select(s => s.Id).Distinct().Count());
        foreach (var s in ReservedShortcuts.All)
            foreach (var k in s.Keys)
                Assert.True(Kasane.Keycodes.KeycodeTable.TryResolveBaseKey(k, out var sc) && sc != 0, $"{s.Id}: {k}");
    }
}
