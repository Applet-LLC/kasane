namespace Kasane.Import.Kanata;

/// <summary>
/// Kanata のキー名 ↔ スキャンコード（Enc16）。名前は Kanata の parser/src/keys/mod.rs（str_to_oscode）の Windows での意味に合わせる
/// （kana は カタカナひらがな のキー、yen は \ のキー、¥ が JIS の ￥ のキー）。大文字・小文字は区別する（Kanata と同じ）。
/// 各行の先頭の名前を、書き出しに使う正式な名前にする。
/// </summary>
public static class KanataKeys
{
    private static readonly (ushort Sc, string[] Names)[] Table =
    {
        (0x0029, new[] { "grv", "grave", "`", "Backquote" }),
        (0x000C, new[] { "min", "minus", "-", "Minus" }),
        (0x000D, new[] { "eql", "=", "Equal" }),
        (0x001A, new[] { "lbrc", "[", "{", "BracketLeft" }),
        (0x001B, new[] { "rbrc", "]", "}", "BracketRight" }),
        (0x002B, new[] { "bksl", "\\", "yen", "Backslash" }),
        (0x0027, new[] { "scln", ";", "Semicolon" }),
        (0x0028, new[] { "apo", "apos", "'", "Quote" }),
        (0x0033, new[] { "comm", ",", "Comma" }),
        (0x0034, new[] { ".", "Period" }),
        (0x0035, new[] { "/", "Slash" }),
        (0x000E, new[] { "bspc", "bks", "Backspace" }),
        (0x000F, new[] { "tab", "Tab" }),
        (0x003A, new[] { "caps", "CapsLock" }),
        (0x001C, new[] { "ret", "return", "ent", "enter", "Enter" }),
        (0x0001, new[] { "esc", "Escape" }),
        (0x0039, new[] { "spc", "Space" }),
        (0xE053, new[] { "del", "Delete" }),
        (0xE052, new[] { "ins", "Insert" }),
        (0xE11D, new[] { "pause", "break", "brk", "Pause" }),
        (0x0046, new[] { "slck", "scrlck", "ScrollLock" }),
        (0x0045, new[] { "nlck", "nlk", "NumLock" }),
        (0xE05D, new[] { "comp", "menu", "apps", "cmp", "cmps", "ContextMenu" }),
        (0xE037, new[] { "prtsc", "prnt", "PrintScreen" }),
        // 修飾キー
        (0x002A, new[] { "lsft", "lshift", "lshft", "sft", "shft", "ShiftLeft" }),
        (0x0036, new[] { "rsft", "rshift", "rshft", "ShiftRight", "RightShift" }),
        (0x001D, new[] { "lctl", "lctrl", "ctl", "ControlLeft" }),
        (0xE01D, new[] { "rctl", "rctrl", "ControlRight" }),
        (0x0038, new[] { "lalt", "alt", "AltLeft" }),
        (0xE038, new[] { "ralt", "altgr", "AltRight" }),
        (0xE05B, new[] { "lmet", "lmeta", "met", "MetaLeft" }),
        (0xE05C, new[] { "rmet", "rmeta", "MetaRight" }),
        // 移動
        (0xE048, new[] { "up", "ArrowUp" }),
        (0xE050, new[] { "down", "ArrowDown" }),
        (0xE04B, new[] { "left", "lft", "ArrowLeft" }),
        (0xE04D, new[] { "rght", "right", "ArrowRight" }),
        (0xE047, new[] { "home", "Home" }),
        (0xE04F, new[] { "end", "End" }),
        (0xE049, new[] { "pgup", "PageUp" }),
        (0xE051, new[] { "pgdn", "PageDown" }),
        // テンキー
        (0x0052, new[] { "kp0", "Numpad0" }), (0x004F, new[] { "kp1", "Numpad1" }), (0x0050, new[] { "kp2", "Numpad2" }),
        (0x0051, new[] { "kp3", "Numpad3" }), (0x004B, new[] { "kp4", "Numpad4" }), (0x004C, new[] { "kp5", "Numpad5" }),
        (0x004D, new[] { "kp6", "Numpad6" }), (0x0047, new[] { "kp7", "Numpad7" }), (0x0048, new[] { "kp8", "Numpad8" }),
        (0x0049, new[] { "kp9", "Numpad9" }),
        (0xE01C, new[] { "kprt", "NumpadEnter" }),
        (0xE035, new[] { "kp/", "NumpadDivide" }),
        (0x004E, new[] { "kp+", "+", "NumpadAdd" }),
        (0x0037, new[] { "kp*", "NumpadMultiply" }),
        (0x004A, new[] { "kp-", "NumpadSubtract" }),
        (0x0053, new[] { "kp.", "NumpadDecimal" }),
        // メディア・ブラウザー
        (0xE020, new[] { "mute", "VolumeMute" }),
        (0xE030, new[] { "volu", "VolumeUp" }),
        (0xE02E, new[] { "vold", "voldwn", "VolumeDown" }),
        (0xE019, new[] { "next", "MediaTrackNext" }),
        (0xE022, new[] { "pp", "MediaPlayPause" }),
        (0xE010, new[] { "prev", "MediaTrackPrevious" }),
        (0xE021, new[] { "calc" }),
        (0xE06C, new[] { "mail", "LaunchMail" }),
        (0xE06A, new[] { "bck", "BrowserBack" }),
        (0xE069, new[] { "fwd", "BrowserForward" }),
        (0xE032, new[] { "hmpg", "homepage" }),
        // 日本語・各国のキー
        (0x0056, new[] { "102d", "lsgt", "nubs", "nonusbslash", "IntlBackslash" }),
        (0x0073, new[] { "ro", "IntlRo" }),
        (0x0079, new[] { "henk", "henkan", "hnk", "cnv", "conv" }),
        (0x007B, new[] { "mhnk", "muhenkan", "ncnv" }),
        (0x0070, new[] { "kana", "katakanahiragana", "katakana" }),
        (0x007D, new[] { "¥" }),
        // IME オン / オフ（macOS の Lang1 / Lang2。Windows の Kanata には名前が無いので、取り込みだけに使う）
        (0xE0F2, new[] { "Lang1" }),
        (0xE0F1, new[] { "Lang2", "eisu" }),
    };

    /// <summary>書き出しに使わない（Windows の Kanata では読めない）名前のスキャンコード。</summary>
    private static readonly HashSet<ushort> ImportOnly = new() { 0xE0F2, 0xE0F1 };

    private static readonly Dictionary<string, ushort> ByName = BuildByName();
    private static readonly Dictionary<ushort, string> ByScan = BuildByScan();

    private static Dictionary<string, ushort> BuildByName()
    {
        var d = new Dictionary<string, ushort>(StringComparer.Ordinal);
        foreach (var (sc, names) in Table) foreach (var n in names) d[n] = sc;
        // 英字・数字・ファンクションキーは KeycodeTable から作る
        for (char ch = 'a'; ch <= 'z'; ch++)
        {
            Keycodes.KeycodeTable.TryResolveBaseKey("KC_" + char.ToUpperInvariant(ch), out var sc);
            d[ch.ToString()] = sc;
            d["Key" + char.ToUpperInvariant(ch)] = sc;
        }
        for (char ch = '0'; ch <= '9'; ch++)
        {
            Keycodes.KeycodeTable.TryResolveBaseKey("KC_" + ch, out var sc);
            d[ch.ToString()] = sc;
            d["Digit" + ch] = sc;
        }
        for (int f = 1; f <= 24; f++)
        {
            Keycodes.KeycodeTable.TryResolveBaseKey("KC_F" + f, out var sc);
            d["f" + f] = sc;
            d["F" + f] = sc;
        }
        return d;
    }

    private static Dictionary<ushort, string> BuildByScan()
    {
        var d = new Dictionary<ushort, string>();
        for (char ch = 'a'; ch <= 'z'; ch++) d[ByName[ch.ToString()]] = ch.ToString();
        for (char ch = '0'; ch <= '9'; ch++) d[ByName[ch.ToString()]] = ch.ToString();
        for (int f = 1; f <= 24; f++) d[ByName["f" + f]] = "f" + f;
        foreach (var (sc, names) in Table)
            if (!ImportOnly.Contains(sc)) d.TryAdd(sc, names[0]);
        return d;
    }

    /// <summary>キー名 → スキャンコード。知らない名前なら null。</summary>
    public static ushort? Find(string name) => ByName.TryGetValue(name, out var sc) ? sc : null;

    /// <summary>スキャンコード → 書き出しに使う名前。Kanata（Windows）に名前が無ければ null。</summary>
    public static string? NameOf(ushort sc) => ByScan.TryGetValue(sc, out var n) ? n : null;

    /// <summary>
    /// 出力の修飾キーの前置き（C- など）と、その修飾子マスク（KeycodeTable.ModFunctions のビット）。長いものから調べる。
    /// </summary>
    public static readonly (string Prefix, byte Mask)[] Prefixes =
    {
        ("RC-", 0x10), ("RS-", 0x20), ("RA-", 0x40), ("AG-", 0x40), ("RM-", 0x80),
        ("C-", 0x01), ("S-", 0x02), ("A-", 0x04), ("M-", 0x08),
    };
}
