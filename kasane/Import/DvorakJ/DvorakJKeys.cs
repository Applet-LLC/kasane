using System.Globalization;

namespace Kasane.Import.DvorakJ;

/// <summary>
/// DvorakJ のキーの表し方と、kasane のスキャンコード（Enc16。拡張キーは 0xE0xx）の対応。
/// 格子の位置は DvorakJ の Get_scancode_from_table_main と同じ（日本語配列と英語配列で、1段目と3段目の右端が違う）。
/// </summary>
public static class DvorakJKeys
{
    /// <summary>格子の各段の列の数（1段目〜4段目）。</summary>
    public static readonly int[] RowLengths = { 13, 12, 12, 11 };

    private static readonly ushort[][] GridJis =
    {
        new ushort[] { 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x7D },
        new ushort[] { 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B },
        new ushort[] { 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2B },
        new ushort[] { 0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x73 },
    };

    /// <summary>格子の位置（段・列は1から）→ スキャンコード。範囲外は 0。</summary>
    public static ushort Grid(int row, int col, bool us)
    {
        if (row < 1 || row > 4 || col < 1 || col > RowLengths[row - 1]) return 0;
        if (us && row == 1 && col == 13) return 0x2B;
        if (us && row == 3 && col == 12) return 0x29;
        return GridJis[row - 1][col - 1];
    }

    /// <summary>スキャンコード → 格子の位置（無ければ null）。</summary>
    public static (int Row, int Col)? GridPosition(ushort sc, bool us)
    {
        for (int r = 1; r <= 4; r++)
            for (int c = 1; c <= RowLengths[r - 1]; c++)
                if (Grid(r, c, us) == sc) return (r, c);
        return null;
    }

    /// <summary>格子にある（文字を打つ）キーか。</summary>
    public static bool IsGridKey(ushort sc, bool us) => GridPosition(sc, us) != null;

    // DvorakJ の前置き（-shift、-muhenkan など）に書くキーの名前。AutoHotkey のキー名に合わせる。
    private static readonly Dictionary<string, ushort> OptionNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["shift"] = 0x2A, ["lshift"] = 0x2A, ["rshift"] = 0x36,
        ["ctrl"] = 0x1D, ["control"] = 0x1D, ["lctrl"] = 0x1D, ["rctrl"] = 0xE01D,
        ["alt"] = 0x38, ["lalt"] = 0x38, ["ralt"] = 0xE038,
        ["lwin"] = 0xE05B, ["rwin"] = 0xE05C,
        ["space"] = 0x39, ["muhenkan"] = 0x7B, ["henkan"] = 0x79, ["kana"] = 0x70, ["hiragana"] = 0x70,
        ["zenkaku"] = 0x29, ["appskey"] = 0xE05D, ["enter"] = 0x1C, ["tab"] = 0x0F, ["esc"] = 0x01,
        ["bs"] = 0x0E, ["backspace"] = 0x0E, ["capslock"] = 0x3A,
    };

    /// <summary>前置きのキーの名前（muhenkan、2桁・3桁の16進のスキャンコード）→ スキャンコード。</summary>
    public static bool TryOptionKey(string name, out ushort sc)
    {
        sc = 0;
        if (OptionNames.TryGetValue(name, out sc)) return true;
        if ((name.Length == 2 || name.Length == 3)
            && ushort.TryParse(name, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var v))
        {
            sc = AhkScanCode(v);
            return sc != 0;
        }
        return false;
    }

    /// <summary>AutoHotkey の scXXX（拡張キーは 0x1XX）→ Enc16。</summary>
    public static ushort AhkScanCode(int v) => v switch
    {
        >= 0x100 and < 0x200 => (ushort)(0xE000 | (v & 0xFF)),
        > 0 and < 0x100 => (ushort)v,
        _ => 0,
    };

    /// <summary>Enc16 → AutoHotkey の scXXX の数字部分（3桁）。</summary>
    public static string AhkScanCodeText(ushort sc) =>
        ((sc & 0xFF00) == 0xE000 ? 0x100 | (sc & 0xFF) : sc & 0xFF).ToString("X3", CultureInfo.InvariantCulture);

    /// <summary>前置き・出力に書くキーの名前（エクスポートで使う）。</summary>
    public static string OptionName(ushort sc) => sc switch
    {
        0x2A => "shift",
        0x7B => "muhenkan",
        0x79 => "henkan",
        0x39 => "space",
        _ => AhkScanCodeText(sc).TrimStart('0').PadLeft(2, '0'),
    };

    // ---- 送る文字 → キー ----

    /// <summary>日本語配列（JIS）の Windows での、文字 → (スキャンコード, Shift)。同じ文字を出すキーが2つあるものは、両方を持つ。</summary>
    private static readonly (char Ch, ushort Sc, bool Shift)[] JisChars =
    {
        ('1', 0x02, false), ('2', 0x03, false), ('3', 0x04, false), ('4', 0x05, false), ('5', 0x06, false),
        ('6', 0x07, false), ('7', 0x08, false), ('8', 0x09, false), ('9', 0x0A, false), ('0', 0x0B, false),
        ('-', 0x0C, false), ('^', 0x0D, false), ('\\', 0x7D, false), ('@', 0x1A, false), ('[', 0x1B, false),
        (';', 0x27, false), (':', 0x28, false), (']', 0x2B, false), (',', 0x33, false), ('.', 0x34, false),
        ('/', 0x35, false), ('\\', 0x73, false),
        ('!', 0x02, true), ('"', 0x03, true), ('#', 0x04, true), ('$', 0x05, true), ('%', 0x06, true),
        ('&', 0x07, true), ('\'', 0x08, true), ('(', 0x09, true), (')', 0x0A, true), ('=', 0x0C, true),
        ('~', 0x0D, true), ('|', 0x7D, true), ('`', 0x1A, true), ('{', 0x1B, true), ('+', 0x27, true),
        ('*', 0x28, true), ('}', 0x2B, true), ('<', 0x33, true), ('>', 0x34, true), ('?', 0x35, true),
        ('_', 0x73, true),
    };

    /// <summary>英語配列（US）の Windows での、文字 → (スキャンコード, Shift)。</summary>
    private static readonly (char Ch, ushort Sc, bool Shift)[] UsChars =
    {
        ('1', 0x02, false), ('2', 0x03, false), ('3', 0x04, false), ('4', 0x05, false), ('5', 0x06, false),
        ('6', 0x07, false), ('7', 0x08, false), ('8', 0x09, false), ('9', 0x0A, false), ('0', 0x0B, false),
        ('-', 0x0C, false), ('=', 0x0D, false), ('[', 0x1A, false), (']', 0x1B, false), ('\\', 0x2B, false),
        (';', 0x27, false), ('\'', 0x28, false), ('`', 0x29, false), (',', 0x33, false), ('.', 0x34, false),
        ('/', 0x35, false),
        ('!', 0x02, true), ('@', 0x03, true), ('#', 0x04, true), ('$', 0x05, true), ('%', 0x06, true),
        ('^', 0x07, true), ('&', 0x08, true), ('*', 0x09, true), ('(', 0x0A, true), (')', 0x0B, true),
        ('_', 0x0C, true), ('+', 0x0D, true), ('{', 0x1A, true), ('}', 0x1B, true), ('|', 0x2B, true),
        (':', 0x27, true), ('"', 0x28, true), ('~', 0x29, true), ('<', 0x33, true), ('>', 0x34, true),
        ('?', 0x35, true),
    };

    private const string Letters = "qwertyuiopasdfghjklzxcvbnm";
    private static readonly ushort[] LetterCodes =
    {
        0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19,
        0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26,
        0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32,
    };

    /// <summary>
    /// 文字を打つキー。<paramref name="prefer"/> のキーで打てるなら、そのキーを選ぶ（JIS の「\」は ¥ キーとろキーの両方で打てる）。
    /// </summary>
    public static bool TryCharStroke(char ch, bool us, out ushort sc, out bool shift, ushort prefer = 0)
    {
        sc = 0;
        shift = false;
        if (ch == ' ') { sc = 0x39; return true; }
        int li = Letters.IndexOf(char.ToLowerInvariant(ch));
        if (li >= 0 && ch < 0x80)
        {
            sc = LetterCodes[li];
            shift = char.IsUpper(ch);
            return true;
        }
        var table = us ? UsChars : JisChars;
        bool found = false;
        foreach (var (c, s, sh) in table)
        {
            if (c != ch) continue;
            if (!found || s == prefer) { sc = s; shift = sh; found = true; }
        }
        return found;
    }

    /// <summary>キーを押したときに出る文字（Shift の有無で）。表に無ければ null。</summary>
    public static char? CharOf(ushort sc, bool shift, bool us)
    {
        int li = Array.IndexOf(LetterCodes, sc);
        if (li >= 0) return shift ? char.ToUpperInvariant(Letters[li]) : Letters[li];
        if (sc == 0x39) return ' ';
        foreach (var (c, s, sh) in us ? UsChars : JisChars)
            if (s == sc && sh == shift) return c;
        return null;
    }

    // ---- 出力の {名前} ----

    private static readonly Dictionary<string, ushort> SendNames = BuildSendNames();

    private static Dictionary<string, ushort> BuildSendNames()
    {
        var d = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["Left"] = 0xE04B, ["Right"] = 0xE04D, ["Up"] = 0xE048, ["Down"] = 0xE050,
            ["Home"] = 0xE047, ["End"] = 0xE04F, ["PgUp"] = 0xE049, ["PgDn"] = 0xE051,
            ["Insert"] = 0xE052, ["Ins"] = 0xE052, ["Delete"] = 0xE053, ["Del"] = 0xE053,
            ["BS"] = 0x0E, ["BackSpace"] = 0x0E, ["Enter"] = 0x1C, ["Return"] = 0x1C, ["Tab"] = 0x0F,
            ["Esc"] = 0x01, ["Escape"] = 0x01, ["Space"] = 0x39, ["AppsKey"] = 0xE05D, ["CapsLock"] = 0x3A,
            ["PrintScreen"] = 0xE037, ["ScrollLock"] = 0x46, ["Pause"] = 0xE11D, ["NumLock"] = 0x45,
            ["LWin"] = 0xE05B, ["RWin"] = 0xE05C, ["Ctrl"] = 0x1D, ["LCtrl"] = 0x1D, ["RCtrl"] = 0xE01D,
            ["Control"] = 0x1D, ["Shift"] = 0x2A, ["LShift"] = 0x2A, ["RShift"] = 0x36,
            ["Alt"] = 0x38, ["LAlt"] = 0x38, ["RAlt"] = 0xE038,
            ["Numpad0"] = 0x52, ["Numpad1"] = 0x4F, ["Numpad2"] = 0x50, ["Numpad3"] = 0x51, ["Numpad4"] = 0x4B,
            ["Numpad5"] = 0x4C, ["Numpad6"] = 0x4D, ["Numpad7"] = 0x47, ["Numpad8"] = 0x48, ["Numpad9"] = 0x49,
            ["NumpadDot"] = 0x53, ["NumpadDiv"] = 0xE035, ["NumpadMult"] = 0x37, ["NumpadSub"] = 0x4A,
            ["NumpadAdd"] = 0x4E, ["NumpadEnter"] = 0xE01C,
        };
        for (int i = 1; i <= 10; i++) d["F" + i] = (ushort)(0x3A + i);
        d["F11"] = 0x57;
        d["F12"] = 0x58;
        for (int i = 13; i <= 23; i++) d["F" + i] = (ushort)(0x64 + (i - 13)); // F13 = 0x64 … F23 = 0x6E（kasane の KC_F13〜KC_F23 と同じ）
        d["F24"] = 0x76;
        return d;
    }

    // 仮想キーコードだけで書いたもの（{vk1D} など）→ スキャンコード（JIS の Windows で、DvorakJ の表に出てくるもの）。
    private static readonly Dictionary<int, ushort> VkOnly = new()
    {
        [0x1D] = 0x7B, [0x1C] = 0x79, [0xF2] = 0x70, [0xF3] = 0x29, [0xF4] = 0x29, [0xF0] = 0x3A, [0x5D] = 0xE05D,
    };

    /// <summary>出力の <c>{名前}</c> の名前（Left、vk1Dsc07B、sc029 など）→ スキャンコード。</summary>
    public static bool TrySendKey(string name, out ushort sc)
    {
        sc = 0;
        if (SendNames.TryGetValue(name, out sc)) return true;
        var m = System.Text.RegularExpressions.Regex.Match(name, @"^(?:vk([0-9A-Fa-f]{1,2}))?(?:sc([0-9A-Fa-f]{1,3}))?$");
        if (!m.Success || name.Length == 0) return false;
        if (m.Groups[2].Success)
        {
            sc = AhkScanCode(int.Parse(m.Groups[2].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
            return sc != 0;
        }
        if (m.Groups[1].Success)
        {
            int vk = int.Parse(m.Groups[1].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            if (VkOnly.TryGetValue(vk, out sc)) return true;
            if (vk is >= 0x30 and <= 0x39) { sc = vk == 0x30 ? (ushort)0x0B : (ushort)(0x02 + vk - 0x31); return true; }
            if (vk is >= 0x41 and <= 0x5A) return TryCharStroke((char)(vk + 0x20), false, out sc, out _);
        }
        return false;
    }

    /// <summary>エクスポートで、スキャンコード → 出力の <c>{名前}</c>（名前の無いものは {scXXX}）。</summary>
    public static string SendName(ushort sc)
    {
        foreach (var name in PreferredSendNames)
            if (SendNames.TryGetValue(name, out var code) && code == sc) return "{" + name + "}";
        if (sc is >= 0x3B and <= 0x44) return "{F" + (sc - 0x3A) + "}";
        if (sc == 0x57) return "{F11}";
        if (sc == 0x58) return "{F12}";
        if (sc is >= 0x64 and <= 0x6E) return "{F" + (sc - 0x64 + 13) + "}";
        if (sc == 0x76) return "{F24}";
        return sc switch
        {
            0x7B => "{無変換}",
            0x79 => "{変換}",
            0x70 => "{ひらがな}",
            0x29 => "{全角}",
            _ => "{sc" + AhkScanCodeText(sc) + "}",
        };
    }

    private static readonly string[] PreferredSendNames =
    {
        "Left", "Right", "Up", "Down", "Home", "End", "PgUp", "PgDn", "Insert", "Delete", "BS", "Enter", "Tab", "Esc", "Space",
        "AppsKey", "CapsLock", "PrintScreen", "ScrollLock", "Pause", "NumLock", "LWin", "RWin", "LCtrl", "RCtrl", "LShift", "RShift",
        "LAlt", "RAlt", "Numpad0", "Numpad1", "Numpad2", "Numpad3", "Numpad4", "Numpad5", "Numpad6", "Numpad7", "Numpad8", "Numpad9",
        "NumpadDot", "NumpadDiv", "NumpadMult", "NumpadSub", "NumpadAdd", "NumpadEnter",
    };
}
