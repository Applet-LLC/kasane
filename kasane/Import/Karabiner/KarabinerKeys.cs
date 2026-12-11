using Kasane.Keycodes;

namespace Kasane.Import.Karabiner;

/// <summary>Mac の修飾キー（command / control）を、Windows のどのキーとして扱うか。</summary>
public enum MacModifierMap
{
    /// <summary>command → Win、control → Ctrl（キーの位置と名前のとおり）。</summary>
    CommandToWin,
    /// <summary>command → Ctrl、control → Win（入れ替え。Cmd+C を Ctrl+C として扱う）。</summary>
    CommandToCtrl,
}

/// <summary>
/// Karabiner-Elements の key_code / consumer_key_code ↔ スキャンコード（Enc16）。名前は Karabiner の
/// simple_modifications.json の一覧に合わせる。japanese_eisuu / japanese_kana は Karabiner では lang2 / lang1 の別名なので、
/// Windows でも IME オフ / IME オン（KC_LANG2 / KC_LANG1）にする。各行の先頭の名前を、書き出しに使う。
/// command・control は <see cref="MacModifierMap"/> で読み替える（表には command → Win、control → Ctrl で書く）。
/// </summary>
public static class KarabinerKeys
{
    private static readonly (ushort Sc, string[] Names)[] Table =
    {
        (0x001C, new[] { "return_or_enter" }),
        (0x0001, new[] { "escape" }),
        (0x000E, new[] { "delete_or_backspace" }),
        (0xE053, new[] { "delete_forward" }),
        (0x000F, new[] { "tab" }),
        (0x0039, new[] { "spacebar" }),
        (0x000C, new[] { "hyphen" }),
        (0x000D, new[] { "equal_sign" }),
        (0x001A, new[] { "open_bracket" }),
        (0x001B, new[] { "close_bracket" }),
        (0x002B, new[] { "backslash", "non_us_pound" }),
        (0x0027, new[] { "semicolon" }),
        (0x0028, new[] { "quote" }),
        (0x0029, new[] { "grave_accent_and_tilde" }),
        (0x0033, new[] { "comma" }),
        (0x0034, new[] { "period" }),
        (0x0035, new[] { "slash" }),
        (0x0056, new[] { "non_us_backslash" }),
        (0x003A, new[] { "caps_lock" }),
        (0xE037, new[] { "print_screen" }),
        (0x0046, new[] { "scroll_lock" }),
        (0xE11D, new[] { "pause" }),
        (0xE052, new[] { "insert" }),
        (0xE047, new[] { "home" }),
        (0xE049, new[] { "page_up" }),
        (0xE04F, new[] { "end" }),
        (0xE051, new[] { "page_down" }),
        (0xE04D, new[] { "right_arrow" }),
        (0xE04B, new[] { "left_arrow" }),
        (0xE050, new[] { "down_arrow" }),
        (0xE048, new[] { "up_arrow" }),
        (0xE05D, new[] { "application" }),
        (0xE05E, new[] { "power" }),
        // テンキー
        (0x0045, new[] { "keypad_num_lock" }),
        (0xE035, new[] { "keypad_slash" }),
        (0x0037, new[] { "keypad_asterisk" }),
        (0x004A, new[] { "keypad_hyphen" }),
        (0x004E, new[] { "keypad_plus" }),
        (0xE01C, new[] { "keypad_enter" }),
        (0x004F, new[] { "keypad_1" }), (0x0050, new[] { "keypad_2" }), (0x0051, new[] { "keypad_3" }),
        (0x004B, new[] { "keypad_4" }), (0x004C, new[] { "keypad_5" }), (0x004D, new[] { "keypad_6" }),
        (0x0047, new[] { "keypad_7" }), (0x0048, new[] { "keypad_8" }), (0x0049, new[] { "keypad_9" }),
        (0x0052, new[] { "keypad_0" }),
        (0x0053, new[] { "keypad_period" }),
        // 修飾キー（command → Win、control → Ctrl の場合）
        (0x001D, new[] { "left_control" }),
        (0x002A, new[] { "left_shift" }),
        (0x0038, new[] { "left_option", "left_alt" }),
        (0xE05B, new[] { "left_command", "left_gui" }),
        (0xE01D, new[] { "right_control" }),
        (0x0036, new[] { "right_shift" }),
        (0xE038, new[] { "right_option", "right_alt" }),
        (0xE05C, new[] { "right_command", "right_gui" }),
        // 日本語・各国のキー
        (0x0073, new[] { "international1" }),
        (0x0070, new[] { "international2", "japanese_pc_katakana" }),
        (0x007D, new[] { "international3" }),
        (0x0079, new[] { "international4", "japanese_pc_xfer" }),
        (0x007B, new[] { "international5", "japanese_pc_nfer" }),
        (0xE0F2, new[] { "japanese_kana", "lang1" }),
        (0xE0F1, new[] { "japanese_eisuu", "lang2" }),
        // メディア（consumer_key_code。古い版の key_code の名前も読む）
        (0xE020, new[] { "mute" }),
        (0xE030, new[] { "volume_increment", "volume_up" }),
        (0xE02E, new[] { "volume_decrement", "volume_down" }),
        (0xE022, new[] { "play_or_pause" }),
        (0xE019, new[] { "scan_next_track" }),
        (0xE010, new[] { "scan_previous_track" }),
        (0xE024, new[] { "stop" }),
    };

    /// <summary>consumer_key_code として書くスキャンコード。</summary>
    private static readonly HashSet<ushort> Consumer = new() { 0xE020, 0xE030, 0xE02E, 0xE022, 0xE019, 0xE010, 0xE024 };

    private static readonly Dictionary<string, ushort> ByName = BuildByName();
    private static readonly Dictionary<ushort, string> ByScan = BuildByScan();

    private static Dictionary<string, ushort> BuildByName()
    {
        var d = new Dictionary<string, ushort>(StringComparer.Ordinal);
        foreach (var (sc, names) in Table) foreach (var n in names) d[n] = sc;
        for (char ch = 'a'; ch <= 'z'; ch++)
        {
            KeycodeTable.TryResolveBaseKey("KC_" + char.ToUpperInvariant(ch), out var sc);
            d[ch.ToString()] = sc;
        }
        for (char ch = '0'; ch <= '9'; ch++)
        {
            KeycodeTable.TryResolveBaseKey("KC_" + ch, out var sc);
            d[ch.ToString()] = sc;
        }
        for (int f = 1; f <= 24; f++)
        {
            KeycodeTable.TryResolveBaseKey("KC_F" + f, out var sc);
            d["f" + f] = sc;
        }
        return d;
    }

    private static Dictionary<ushort, string> BuildByScan()
    {
        var d = new Dictionary<ushort, string>();
        foreach (var (name, sc) in ByName.Where(kv => kv.Key.Length <= 3)) d.TryAdd(sc, name); // a〜z、0〜9、f1〜f24
        foreach (var (sc, names) in Table) d.TryAdd(sc, names[0]);
        return d;
    }

    // command ↔ control の入れ替え（CommandToCtrl のとき）
    private static readonly Dictionary<ushort, ushort> Swap = new()
    {
        [0x001D] = 0xE05B, [0xE05B] = 0x001D, [0xE01D] = 0xE05C, [0xE05C] = 0xE01D,
    };

    private static ushort Apply(ushort sc, MacModifierMap map) =>
        map == MacModifierMap.CommandToCtrl && Swap.TryGetValue(sc, out var s) ? s : sc;

    /// <summary>キー名 → スキャンコード（修飾キーは読み替える）。知らない名前なら null。</summary>
    public static ushort? Find(string name, MacModifierMap map) => ByName.TryGetValue(name, out var sc) ? Apply(sc, map) : null;

    /// <summary>スキャンコード → Karabiner の名前と、consumer_key_code か。名前が無ければ null。</summary>
    public static (string Name, bool Consumer)? NameOf(ushort sc, MacModifierMap map)
    {
        sc = Apply(sc, map);
        return ByScan.TryGetValue(sc, out var n) ? (n, Consumer.Contains(sc)) : null;
    }

    /// <summary>from.modifiers / to.modifiers の名前 → 修飾子マスク（KeycodeTable.ModFunctions のビット）。知らない名前は null。</summary>
    public static byte? ModifierMask(string name, MacModifierMap map)
    {
        byte mask = name switch
        {
            "control" or "left_control" => 0x01,
            "right_control" => 0x10,
            "shift" or "left_shift" => 0x02,
            "right_shift" => 0x20,
            "option" or "left_option" or "left_alt" => 0x04,
            "right_option" or "right_alt" => 0x40,
            "command" or "left_command" or "left_gui" => 0x08,
            "right_command" or "right_gui" => 0x80,
            _ => 0,
        };
        if (mask == 0) return null;
        return map == MacModifierMap.CommandToCtrl ? SwapMask(mask) : mask;
    }

    /// <summary>修飾子マスクの Ctrl と Win を入れ替える（左右とも）。</summary>
    public static byte SwapMask(byte mask)
    {
        byte r = (byte)(mask & ~(0x01 | 0x08 | 0x10 | 0x80));
        if ((mask & 0x01) != 0) r |= 0x08;
        if ((mask & 0x08) != 0) r |= 0x01;
        if ((mask & 0x10) != 0) r |= 0x80;
        if ((mask & 0x80) != 0) r |= 0x10;
        return r;
    }

    /// <summary>修飾子マスク → to.modifiers の名前の並び（書き出し用）。</summary>
    public static List<string> ModifierNames(byte mask, MacModifierMap map)
    {
        if (map == MacModifierMap.CommandToCtrl) mask = SwapMask(mask);
        var names = new List<string>();
        string[] n = { "left_control", "left_shift", "left_option", "left_command", "right_control", "right_shift", "right_option", "right_command" };
        for (int b = 0; b < 8; b++) if ((mask & (1 << b)) != 0) names.Add(n[b]);
        return names;
    }
}
