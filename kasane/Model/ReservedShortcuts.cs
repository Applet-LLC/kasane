using System.Text.RegularExpressions;
using Kasane.Keycodes;
using Kasane.Layout;

namespace Kasane.Model;

public enum ReservedSeverity { Warn, Critical }

/// <summary>
/// Windows が、アクセシビリティなどのために予約しているキー操作の1件（2026-12-06、アクセシビリティ計画 5a）。
/// <see cref="Keys"/>: 別のキーに付け替えると、この操作が使えなくなる刻印のキー（「キー自体の再割り当て」の判定に使う）。
/// <see cref="Chord"/>: キー置換・コンボが、この操作と同じ組合せを奪うかの判定に使う。各グループは「どれか1つ」（左右の違い）。null なら、組合せでは調べない。
/// </summary>
public sealed record ReservedShortcut(string Id, string[] Keys, string[][]? Chord, string ComboJa, string ComboEn, string PurposeJa, string PurposeEn, ReservedSeverity Severity)
{
    public string Combo => Loc.T(ComboJa, ComboEn);
    public string Purpose => Loc.T(PurposeJa, PurposeEn);
    /// <summary>「Win+U（アクセシビリティの設定）」の形。</summary>
    public string Description => $"{Combo}({Purpose})";
}

/// <summary>予約キーを探した結果の1件。<paramref name="Where"/> は、どこの割り当てか（「#12 Caps: KC_LCTRL」など）。</summary>
public sealed record ReservedFinding(string Where, ReservedShortcut Shortcut);

/// <summary>
/// 予約されたキー操作の表と、割り当てが、それを使えなくしないかの判定。表はデータで持つ（足すときは <see cref="All"/> に1行）。
/// 普通の文字キーの入れ替えでは、何も見つけない（Win+U などは、Win キー側の付け替えと、Win+U 自体を奪うキー置換・コンボで見つける）。
/// </summary>
public static class ReservedShortcuts
{
    private static readonly string[] Win = { "KC_LGUI", "KC_RGUI" };
    private static readonly string[] Ctrl = { "KC_LCTRL", "KC_RCTRL" };
    private static readonly string[] Alt = { "KC_LALT", "KC_RALT" };

    private static ReservedShortcut C(string id, string[] keys, string[][]? chord, string comboJa, string comboEn, string purposeJa, string purposeEn) =>
        new(id, keys, chord, comboJa, comboEn, purposeJa, purposeEn, ReservedSeverity.Critical);
    private static ReservedShortcut W(string id, string[] keys, string[][]? chord, string comboJa, string comboEn, string purposeJa, string purposeEn) =>
        new(id, keys, chord, comboJa, comboEn, purposeJa, purposeEn, ReservedSeverity.Warn);

    public static IReadOnlyList<ReservedShortcut> All { get; } = new[]
    {
        // ---- Critical: 使えなくなると、支援機能を呼び出せなくなるもの ----
        C("narrator-key", new[] { "KC_CAPSLOCK", "KC_INSERT" }, new[] { new[] { "KC_CAPSLOCK", "KC_INSERT" } },
          "CapsLock / Insert", "CapsLock / Insert", "ナレーターのキー", "the Narrator key"),
        C("narrator-launch", new[] { "KC_LGUI", "KC_RGUI", "KC_ENTER" }, new[] { Win, Ctrl, new[] { "KC_ENTER" } },
          "Win+Ctrl+Enter", "Win+Ctrl+Enter", "ナレーターの起動と終了", "start or stop Narrator"),
        C("win-u", Win, new[] { Win, new[] { "KC_U" } }, "Win+U", "Win+U", "アクセシビリティの設定", "Accessibility settings"),
        C("magnifier", Win, new[] { Win, new[] { "KC_EQUAL", "KC_MINUS", "KC_ESC", "KC_PPLS", "KC_PMNS" } },
          "Win++ / Win+- / Win+Esc", "Win++ / Win+- / Win+Esc", "拡大鏡", "Magnifier"),
        C("color-filter", Win, new[] { Win, Ctrl, new[] { "KC_C" } }, "Win+Ctrl+C", "Win+Ctrl+C", "カラーフィルター", "color filters"),
        C("screen-keyboard", Win, new[] { Win, Ctrl, new[] { "KC_O" } }, "Win+Ctrl+O", "Win+Ctrl+O", "スクリーンキーボード", "on-screen keyboard"),
        C("lock", Win, new[] { Win, new[] { "KC_L" } }, "Win+L", "Win+L", "画面のロック", "lock the PC"),
        C("voice", Win, new[] { Win, new[] { "KC_H" } }, "Win+H", "Win+H", "音声入力", "voice typing"),
        C("sas", new[] { "KC_DELETE" }, new[] { Ctrl, Alt, new[] { "KC_DELETE" } }, "Ctrl+Alt+Del", "Ctrl+Alt+Del", "セキュリティ画面", "the security screen"),
        C("sticky-keys", new[] { "KC_LSHIFT", "KC_RSHIFT" }, null, "Shift を5回押す", "Press Shift five times", "固定キー機能の確認", "the Sticky Keys prompt"),
        C("filter-keys", new[] { "KC_RSHIFT" }, null, "右 Shift を8秒押し続ける", "Hold the right Shift key for 8 seconds", "フィルターキー機能の確認", "the Filter Keys prompt"),
        C("high-contrast", new[] { "KC_LALT", "KC_LSHIFT", "KC_PSCREEN" }, new[] { new[] { "KC_LALT" }, new[] { "KC_LSHIFT" }, new[] { "KC_PSCREEN" } },
          "左Alt+左Shift+PrintScreen", "Left Alt+Left Shift+PrintScreen", "ハイコントラストの切り替え", "toggle high contrast"),
        // ---- Warn: 使えなくなると不便なもの ----
        W("alt-tab", new[] { "KC_LALT", "KC_TAB" }, new[] { Alt, new[] { "KC_TAB" } }, "Alt+Tab", "Alt+Tab", "アプリの切り替え", "switch apps"),
        W("win-tab", new[] { "KC_LGUI", "KC_RGUI", "KC_TAB" }, new[] { Win, new[] { "KC_TAB" } }, "Win+Tab", "Win+Tab", "タスクビュー", "Task View"),
        W("win-d", Win, new[] { Win, new[] { "KC_D" } }, "Win+D", "Win+D", "デスクトップの表示", "show the desktop"),
        W("win-b", Win, new[] { Win, new[] { "KC_B" } }, "Win+B", "Win+B", "通知領域へ移る", "move to the notification area"),
        W("ctrl-esc", new[] { "KC_ESC" }, new[] { Ctrl, new[] { "KC_ESC" } }, "Ctrl+Esc", "Ctrl+Esc", "スタートメニュー", "the Start menu"),
        W("win-key", Win, null, "Win キー", "Windows key", "スタートメニュー", "the Start menu"),
    };

    private static ushort Sc(string token) => KeycodeTable.TryResolveBaseKey(token, out var sc) ? sc : (ushort)0;

    private static IEnumerable<ReservedShortcut> Ordered(IEnumerable<ReservedShortcut> list) =>
        list.OrderByDescending(s => s.Severity).ThenBy(s => Array.IndexOf(All.ToArray(), s));

    /// <summary>刻印のキーが予約の対象か（キー図に ⚠ を出す判定）。付け替えたかは見ない。</summary>
    public static IReadOnlyList<ReservedShortcut> ForPrintedKey(string? printedKey)
    {
        if (string.IsNullOrEmpty(printedKey) || Sc(printedKey) == 0) return Array.Empty<ReservedShortcut>();
        ushort sc = Sc(printedKey);
        return Ordered(All.Where(s => s.Keys.Any(k => Sc(k) == sc))).ToList();
    }

    /// <summary>
    /// レイヤー0で、刻印のキー <paramref name="printedKey"/> に <paramref name="token"/> を割り当てたとき、使えなくなる予約の操作。
    /// 透過・同じキー・「タップが同じキー」の長押し付きキー（MT(MOD_LCTL, KC_CAPS) など）は、付け替えとは見ない。
    /// </summary>
    public static IReadOnlyList<ReservedShortcut> CheckRemap(string? printedKey, string token)
    {
        var affected = ForPrintedKey(printedKey);
        if (affected.Count == 0) return affected;
        token = token.Trim();
        if (token.Length == 0 || token == "KC_TRNS") return Array.Empty<ReservedShortcut>();
        ushort sc = Sc(printedKey!);
        if (Sc(token) == sc) return Array.Empty<ReservedShortcut>();
        // MT(..., KC_CAPS) / LT(1, KC_CAPS) のように、タップで同じキーが出るものは、そのキーとしても働く。
        var m = Regex.Match(token, @"^(?:MT|LT|LM|MO_TAP)\s*\(.*,\s*(KC_\w+)\s*\)$");
        if (m.Success && Sc(m.Groups[1].Value) == sc) return Array.Empty<ReservedShortcut>();
        return affected;
    }

    /// <summary>修飾キーの印（MOD_LCTL|MOD_LSFT）を、左右どちらもの KC_* に直す。読めない語は捨てる。</summary>
    public static IEnumerable<string> ExpandMods(string? mods)
    {
        foreach (var part in (mods ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string p = part.StartsWith("MOD_", StringComparison.OrdinalIgnoreCase) ? part[4..] : part;
            p = p.ToUpperInvariant();
            if (p.Length > 0 && (p[0] == 'L' || p[0] == 'R')) p = p[1..];
            switch (p)
            {
                case "CTL" or "CTRL": yield return "KC_LCTRL"; yield return "KC_RCTRL"; break;
                case "SFT" or "SHIFT": yield return "KC_LSHIFT"; yield return "KC_RSHIFT"; break;
                case "ALT": yield return "KC_LALT"; yield return "KC_RALT"; break;
                case "GUI" or "WIN": yield return "KC_LGUI"; yield return "KC_RGUI"; break;
            }
        }
    }

    /// <summary>
    /// 同時に押されるキーの組合せ（キー置換の条件、コンボのメンバーなど）が、予約の操作を含むか。
    /// 組合せを持たない予約（Shift×5、フィルターキー、Win 単体）は調べない。
    /// </summary>
    public static IReadOnlyList<ReservedShortcut> CheckChord(IEnumerable<string> keys)
    {
        var pressed = new HashSet<ushort>(keys.Select(Sc).Where(sc => sc != 0));
        if (pressed.Count == 0) return Array.Empty<ReservedShortcut>();
        return Ordered(All.Where(s => s.Chord != null && s.Chord.All(group => group.Any(k => pressed.Contains(Sc(k)))))).ToList();
    }

    /// <summary>キー置換の条件（修飾キー + キー）が、予約の操作を奪うか。</summary>
    public static IReadOnlyList<ReservedShortcut> CheckKeyOverride(string? mods, string? key) =>
        CheckChord(ExpandMods(mods).Concat(new[] { key ?? "" }));

    /// <summary>
    /// プロジェクト全体で、予約の操作を使えなくするものを探す（適用の前の確認、キー図の ⚠ に使う）。
    /// 対象: レイヤー0のキーの付け替え、無効でないキー置換、無効でないコンボ（メンバーのキーを含む）。
    /// </summary>
    public static List<ReservedFinding> Scan(KeymapProject project, KeyboardLayout layout)
    {
        var findings = new List<ReservedFinding>();
        if (project.Layers.Count > 0)
        {
            foreach (var slot in layout.Slots)
            {
                if (slot.Index >= project.Layers[0].Count) continue;
                string token = project.Layers[0][slot.Index];
                foreach (var s in CheckRemap(slot.DefaultKeycode, token))
                    findings.Add(new ReservedFinding($"#{slot.Index + 1} {slot.PrintedLabel}: {token}", s));
            }
        }
        foreach (var o in project.KeyOverrides.Where(o => !o.Disabled))
            foreach (var s in CheckKeyOverride(o.Mods, o.Key))
                findings.Add(new ReservedFinding(Loc.T($"キー置換 {o.Id}: {o.Mods} + {o.Key}", $"Key override {o.Id}: {o.Mods} + {o.Key}"), s));
        foreach (var c in project.Combos.Where(c => !c.Disabled))
        {
            var keys = new[] { layout.Slots.ElementAtOrDefault(c.Slot1)?.DefaultKeycode ?? "", layout.Slots.ElementAtOrDefault(c.Slot2)?.DefaultKeycode ?? "" };
            foreach (var s in CheckChord(keys))
                findings.Add(new ReservedFinding(Loc.T($"コンボ {c.Id}", $"Combo {c.Id}"), s));
        }
        return findings;
    }

    /// <summary>警告の本文用: 「・Win+U(アクセシビリティの設定)」の行を並べる。</summary>
    public static string Describe(IEnumerable<ReservedShortcut> shortcuts) =>
        string.Join("\n", shortcuts.Select(s => "・" + s.Description));
}
