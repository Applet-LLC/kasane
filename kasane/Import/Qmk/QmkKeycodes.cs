using System.Text;
using Kasane.Keycodes;
using Kasane.Model;

namespace Kasane.Import.Qmk;

/// <summary>QMK のキーコード 1 件の扱い（docs/QMK-KEYCODES.md の「状態」）。</summary>
public enum QmkState
{
    /// <summary>今の QMK の名前で、意味も同じ。書き出しで使う（1 つのキーに 1 つ）。</summary>
    Current,
    /// <summary>今の QMK でも使える別名。取り込みだけ。</summary>
    Alias,
    /// <summary>以前の版（QMK 0.19 の改名より前）の名前。意味は今の名前と同じ。取り込みだけ（古い名前だと報告する）。</summary>
    Legacy,
    /// <summary>QMK では別の意味だが、Windows では kasane の同じ動作になるもの。取り込みだけ（近似と報告する）。</summary>
    Approx,
    /// <summary>QMK にはあるが、kasane に対応する動作が無いもの。</summary>
    Unsupported,
}

/// <summary>
/// 対応表の 1 行。<see cref="Qmk"/> は QMK 側の名前（<c>KC_MS_*</c> のように末尾が * のものは、その名前の系統）。
/// 意味は <see cref="Kasane"/>（kasane のトークン）で持つので、kasane の名前（<c>KC_BSPACE</c> など）は QMK 側に出ない。
/// </summary>
public sealed record QmkRow(string Qmk, QmkState State, string? Now, string? Kasane, string Category, string? Reason, string? Idea, string Verified, string? Since = null, string? Removed = null);

/// <summary>変換の結果。<see cref="Level"/> が <see cref="ConvLevel.Skipped"/> / <see cref="ConvLevel.Error"/> のときは、<see cref="Text"/> が null。</summary>
public sealed record QmkConv(string? Text, ConvLevel Level, string? Message)
{
    public bool Ok => Text != null;
    public static QmkConv Done(string text) => new(text, ConvLevel.Converted, null);
    public static QmkConv Info(string text, string message) => new(text, ConvLevel.Info, message);
    public static QmkConv Approx(string text, string message) => new(text, ConvLevel.Approximated, message);
    public static QmkConv Skip(string message) => new(null, ConvLevel.Skipped, message);
}

/// <summary>
/// QMK のキーコード ↔ kasane のトークンの変換（docs/QMK-KEYCODES.md）。名前の文字列ではなく、意味（<see cref="KeyAction"/>）を経由する。
///  - 書き出し: kasane のトークン → <see cref="KeycodeTable.TryResolve(string, out KeyAction, out string?)"/> → <see cref="ToQmk"/>。
///  - 取り込み: QMK の名前 → <see cref="ToKasane"/> → <see cref="KeycodeTable.ToToken"/> の形のトークン。
/// QMK 側の事実は公開ドキュメント（docs.qmk.fm）だけから確かめ、確かめた場所を <see cref="QmkRow.Verified"/> に書く。QMK のソースは読まない。
/// </summary>
public static class QmkKeycodes
{
    private const string VBasic = "docs.qmk.fm/keycodes_basic (2026-12-17)";
    private const string VKeycodes = "docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17)";
    private const string VShifted = "docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17)";
    private const string VMod = "docs.qmk.fm/mod_tap, /feature_layers, /feature_advanced_keycodes (2026-12-17)";
    private const string VMacro = "docs.qmk.fm/feature_macros (2026-12-17)";
    private const string VNone = "未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる";

    // ------------------------------------------------------------------
    // 表（キーコードの名前）
    // ------------------------------------------------------------------

    // 形式: 今の名前 | kasane のトークン | 今も使える別名（,区切り） | 以前の名前（,区切り） | 分類
    private static readonly string[] BaseTable =
    {
        "KC_ENT|KC_ENTER|KC_ENTER|KC_ENTER|基本", "KC_ESC|KC_ESCAPE|KC_ESCAPE|KC_ESCAPE|基本",
        "KC_BSPC|KC_BSPACE|KC_BACKSPACE|KC_BSPACE|基本", "KC_TAB|KC_TAB||KC_TAB|基本", "KC_SPC|KC_SPACE|KC_SPACE|KC_SPACE|基本",
        "KC_MINS|KC_MINUS|KC_MINUS|KC_MINUS|記号", "KC_EQL|KC_EQUAL|KC_EQUAL|KC_EQUAL|記号",
        "KC_LBRC|KC_LBRACKET|KC_LEFT_BRACKET|KC_LBRACKET|記号", "KC_RBRC|KC_RBRACKET|KC_RIGHT_BRACKET|KC_RBRACKET|記号",
        "KC_BSLS|KC_BSLASH|KC_BACKSLASH|KC_BSLASH|記号", "KC_SCLN|KC_SCOLON|KC_SEMICOLON|KC_SCOLON|記号",
        "KC_QUOT|KC_QUOTE|KC_QUOTE|KC_QUOTE|記号", "KC_GRV|KC_GRAVE|KC_GRAVE|KC_GRAVE,KC_ZKHK|記号",
        "KC_COMM|KC_COMMA|KC_COMMA|KC_COMMA|記号", "KC_DOT|KC_DOT||KC_DOT|記号", "KC_SLSH|KC_SLASH|KC_SLASH|KC_SLASH|記号",
        "KC_NUBS|KC_NONUS_BSLASH|KC_NONUS_BACKSLASH|KC_NONUS_BSLASH|記号",
        "KC_CAPS|KC_CAPSLOCK|KC_CAPS_LOCK|KC_CAPSLOCK|基本",
        // JIS（日本語）のキー
        "KC_INT1|KC_RO|KC_INTERNATIONAL_1|KC_RO|JIS", "KC_INT2|KC_KANA|KC_INTERNATIONAL_2|KC_KANA|JIS",
        "KC_INT3|KC_JYEN|KC_INTERNATIONAL_3|KC_JYEN|JIS", "KC_INT4|KC_HENK|KC_INTERNATIONAL_4|KC_HENK|JIS",
        "KC_INT5|KC_MHEN|KC_INTERNATIONAL_5|KC_MHEN|JIS",
        "KC_LNG1|KC_LANG1|KC_LANGUAGE_1|KC_LANG1,KC_HAEN|JIS", "KC_LNG2|KC_LANG2|KC_LANGUAGE_2|KC_LANG2,KC_HANJ|JIS",
        // 修飾キー
        "KC_LCTL|KC_LCTRL|KC_LEFT_CTRL|KC_LCTRL|修飾キー", "KC_LSFT|KC_LSHIFT|KC_LEFT_SHIFT|KC_LSHIFT|修飾キー",
        "KC_LALT|KC_LALT|KC_LEFT_ALT,KC_LOPT|KC_LALT|修飾キー", "KC_LGUI|KC_LGUI|KC_LEFT_GUI,KC_LCMD,KC_LWIN|KC_LGUI|修飾キー",
        "KC_RCTL|KC_RCTRL|KC_RIGHT_CTRL|KC_RCTRL|修飾キー", "KC_RSFT|KC_RSHIFT|KC_RIGHT_SHIFT|KC_RSHIFT|修飾キー",
        "KC_RALT|KC_RALT|KC_RIGHT_ALT,KC_ROPT,KC_ALGR|KC_RALT|修飾キー", "KC_RGUI|KC_RGUI|KC_RIGHT_GUI,KC_RCMD,KC_RWIN|KC_RGUI|修飾キー",
        "KC_APP|KC_APP|KC_APPLICATION|KC_APPLICATION|基本",
        // ナビゲーション
        "KC_PSCR|KC_PSCREEN|KC_PRINT_SCREEN|KC_PSCREEN|ナビゲーション", "KC_SCRL|KC_SCROLLLOCK|KC_SCROLL_LOCK|KC_SCROLLLOCK|ナビゲーション",
        "KC_PAUS|KC_PAUSE|KC_PAUSE,KC_BRK|KC_PAUSE|ナビゲーション", "KC_INS|KC_INSERT|KC_INSERT|KC_INSERT|ナビゲーション",
        "KC_HOME|KC_HOME||KC_HOME|ナビゲーション", "KC_PGUP|KC_PGUP|KC_PAGE_UP|KC_PGUP|ナビゲーション",
        "KC_DEL|KC_DELETE|KC_DELETE|KC_DELETE|ナビゲーション", "KC_END|KC_END||KC_END|ナビゲーション",
        "KC_PGDN|KC_PGDOWN|KC_PAGE_DOWN|KC_PGDOWN|ナビゲーション", "KC_RGHT|KC_RIGHT|KC_RIGHT|KC_RIGHT|ナビゲーション",
        "KC_LEFT|KC_LEFT||KC_LEFT|ナビゲーション", "KC_DOWN|KC_DOWN||KC_DOWN|ナビゲーション", "KC_UP|KC_UP||KC_UP|ナビゲーション",
        "KC_NUM|KC_NUMLOCK|KC_NUM_LOCK|KC_NUMLOCK|テンキー",
        // テンキー
        "KC_PSLS|KC_KP_SLASH|KC_KP_SLASH|KC_KP_SLASH|テンキー", "KC_PAST|KC_KP_ASTERISK|KC_KP_ASTERISK|KC_KP_ASTERISK|テンキー",
        "KC_PMNS|KC_KP_MINUS|KC_KP_MINUS|KC_KP_MINUS|テンキー", "KC_PPLS|KC_KP_PLUS|KC_KP_PLUS|KC_KP_PLUS|テンキー",
        "KC_PENT|KC_KP_ENTER|KC_KP_ENTER|KC_KP_ENTER|テンキー", "KC_PDOT|KC_KP_DOT|KC_KP_DOT|KC_KP_DOT|テンキー",
        // メディア・システム（コンシューマーページ。Windows で効く）
        "KC_MUTE|KC_MUTE|KC_AUDIO_MUTE||メディア", "KC_VOLD|KC_VOLD|KC_AUDIO_VOL_DOWN||メディア", "KC_VOLU|KC_VOLU|KC_AUDIO_VOL_UP||メディア",
        "KC_MPLY|KC_MPLY|KC_MEDIA_PLAY_PAUSE||メディア", "KC_MSTP|KC_MSTP|KC_MEDIA_STOP||メディア",
        "KC_MNXT|KC_MNXT|KC_MEDIA_NEXT_TRACK||メディア", "KC_MPRV|KC_MPRV|KC_MEDIA_PREV_TRACK||メディア",
        "KC_CALC|KC_CALC|KC_CALCULATOR||アプリ", "KC_MAIL|KC_MAIL|||アプリ", "KC_MSEL|KC_MSEL|KC_MEDIA_SELECT||アプリ",
        "KC_MYCM|KC_MYCM|KC_MY_COMPUTER||アプリ",
        "KC_WSCH|KC_WSCH|KC_WWW_SEARCH||ブラウザー", "KC_WHOM|KC_WHOM|KC_WWW_HOME||ブラウザー", "KC_WBAK|KC_WBAK|KC_WWW_BACK||ブラウザー",
        "KC_WFWD|KC_WFWD|KC_WWW_FORWARD||ブラウザー", "KC_WSTP|KC_WSTP|KC_WWW_STOP||ブラウザー", "KC_WREF|KC_WREF|KC_WWW_REFRESH||ブラウザー",
        "KC_WFAV|KC_WFAV|KC_WWW_FAVORITES||ブラウザー",
        "KC_PWR|KC_PWR|KC_SYSTEM_POWER||システム", "KC_SLEP|KC_SLEP|KC_SYSTEM_SLEEP||システム", "KC_WAKE|KC_WAKE|KC_SYSTEM_WAKE||システム",
    };

    // 形式: 名前 | kasane のトークン | 分類 | 理由（Approx のとき）
    private static readonly string[] ApproxTable =
    {
        "KC_NUHS|KC_BSLASH|記号|QMK では KC_BSLS（HID 0x31）と別のキー（HID 0x32）だが、Windows ではどちらも同じスキャンコード（0x2B）になる。往復すると KC_BSLS になる",
        "KC_NONUS_HASH|KC_BSLASH|記号|KC_NUHS と同じ",
        "KC_KB_MUTE|KC_MUTE|メディア|QMK ではキーボードページの消音（主に macOS・Linux 用）で、KC_MUTE（コンシューマーページ）と別。Windows で効く KC_MUTE にした",
        "KC_KB_VOLUME_UP|KC_VOLU|メディア|KC_KB_MUTE と同じ（音量を上げる）",
        "KC_KB_VOLUME_DOWN|KC_VOLD|メディア|KC_KB_MUTE と同じ（音量を下げる）",
        "KC_KB_POWER|KC_PWR|システム|QMK ではキーボードページの電源キー（macOS では約 3 秒の長押しが要る）で、KC_PWR（システムの電源）と別。KC_PWR にした",
        "KC_LNG5|KC_ZKHK|JIS|QMK の JIS 全角/半角。kasane では全角/半角のキー（スキャンコード 0x29。JIS 配列で全角/半角になる）にした。HID の Lang5 そのものは出さない",
    };

    // 形式: 名前 | 分類 | 理由 | 将来の対応案
    private static readonly string[] UnsupportedTable =
    {
        "QK_BOOT|ファームウェア|ブートローダーへ入る QMK のファームウェアの機能。kasane（Windows のドライバ）には対応する動作が無い|—",
        "QK_REBOOT|ファームウェア|キーボードの再起動。kasane には対応する動作が無い|—",
        "QK_CLEAR_EEPROM|ファームウェア|キーボードの EEPROM を消す機能。kasane には対応する動作が無い|—",
        "QK_DEBUG_TOGGLE|ファームウェア|キーボードのデバッグ。kasane には対応する動作が無い|—",
        "RESET|ファームウェア|QMK 0.19 で廃止された（QK_BOOT になった）。QK_BOOT も kasane には対応する動作が無い|—",
        "KC_MS_*|マウス|kasane のドライバは、マウスの入力を作らない（キーボードの入力だけ）|ヘルパー動作（SendInput）でマウスを動かす",
        "KC_BTN*|マウス|同上|ヘルパー動作でボタンを押す",
        "KC_WH_*|マウス|同上（ホイール）|ヘルパー動作でホイールを回す",
        "KC_ACL*|マウス|同上（加速）|—",
        "RGB_*|ライト|キーボードの LED の制御。kasane には対応する動作が無い|—",
        "RM_*|ライト|同上（RGB マトリックス）|—",
        "UG_*|ライト|同上（アンダーグロー）|—",
        "BL_*|ライト|バックライトの制御。kasane には対応する動作が無い|—",
        "AU_*|オーディオ|ブザーなどの制御。kasane には対応する動作が無い|—",
        "MU_*|オーディオ|同上（ミュージックモード）|—",
        "KC_LNG3|JIS|JIS のカタカナ。kasane の表に対応するキーが無い|SC_XXXX で出せるか、実機で確かめる",
        "KC_LNG4|JIS|JIS のひらがな。kasane の表に対応するキーが無い|同上",
        "KC_LNG6|JIS|言語 6（意味なし）|—", "KC_LNG7|JIS|言語 7（意味なし）|—", "KC_LNG8|JIS|言語 8（意味なし）|—", "KC_LNG9|JIS|言語 9（意味なし）|—",
        "KC_INT6|JIS|JIS のテンキーの「,」。kasane の表に対応するキーが無い|SC_XXXX で出せるか、実機で確かめる",
        "KC_INT7|JIS|国際 7（意味なし）|—", "KC_INT8|JIS|国際 8（意味なし）|—", "KC_INT9|JIS|国際 9（意味なし）|—",
        "QK_GESC|QMK 独自|Grave Escape（Shift・GUI を押しているときだけ ` にする）。kasane にはキー置換があるが、押している修飾キーで変わる動きを 1 つのキーにまとめる機能は無い|キー置換（Shift+Esc → ~）で近い動きにできる",
        "CW_TOGG|QMK 独自|Caps Word。kasane には対応する動作が無い|ヘルパー動作で作る",
        "QK_REPEAT_KEY|QMK 独自|直前のキーを繰り返す。kasane には対応する動作が無い|—",
        "QK_LEAD|QMK 独自|リーダーキー。kasane には対応する動作が無い|ヘルパー動作で作る",
        "QK_LOCK|QMK 独自|キーのロック。kasane には対応する動作が無い|—",
        "DM_*|QMK 独自|ダイナミックマクロ。kasane には対応する動作が無い|—",
        "UC(*)|QMK 独自|Unicode の入力。kasane には対応する動作が無い|ヘルパー動作（文字入力）で近い動きにできる",
        "TD(*)|QMK 独自|keymap.json にはタップダンスの定義を書けない。kasane の TAPDANCE は、keymap.c 一式の書き出しで TD(n) と定義にする|keymap.c の取り込み（ブリッジの c2json）",
        "QK_COMBO_*|QMK 独自|コンボの ON/OFF。kasane には対応する動作が無い|—",
        "KO_*|QMK 独自|キー置換の ON/OFF。kasane には対応する動作が無い|—",
    };

    // 形式: 修飾キーつきの記号の別名（US 配列の Shift つき）| kasane のトークン
    private static readonly string[] ShiftedTable =
    {
        "KC_EXLM|LSFT(KC_1)|KC_EXCLAIM", "KC_AT|LSFT(KC_2)|", "KC_HASH|LSFT(KC_3)|", "KC_DLR|LSFT(KC_4)|KC_DOLLAR", "KC_PERC|LSFT(KC_5)|KC_PERCENT",
        "KC_CIRC|LSFT(KC_6)|KC_CIRCUMFLEX", "KC_AMPR|LSFT(KC_7)|KC_AMPERSAND", "KC_ASTR|LSFT(KC_8)|KC_ASTERISK", "KC_LPRN|LSFT(KC_9)|KC_LEFT_PAREN",
        "KC_RPRN|LSFT(KC_0)|KC_RIGHT_PAREN", "KC_UNDS|LSFT(KC_MINUS)|KC_UNDERSCORE", "KC_PLUS|LSFT(KC_EQUAL)|", "KC_LCBR|LSFT(KC_LBRACKET)|KC_LEFT_CURLY_BRACE",
        "KC_RCBR|LSFT(KC_RBRACKET)|KC_RIGHT_CURLY_BRACE", "KC_PIPE|LSFT(KC_BSLASH)|", "KC_COLN|LSFT(KC_SCOLON)|KC_COLON",
        "KC_DQUO|LSFT(KC_QUOTE)|KC_DOUBLE_QUOTE,KC_DQT", "KC_LABK|LSFT(KC_COMMA)|KC_LEFT_ANGLE_BRACKET,KC_LT", "KC_RABK|LSFT(KC_DOT)|KC_RIGHT_ANGLE_BRACKET,KC_GT",
        "KC_QUES|LSFT(KC_SLASH)|KC_QUESTION", "KC_TILD|LSFT(KC_GRAVE)|KC_TILDE",
    };

    // docs.qmk.fm のページ（keycodes、keycodes_basic、ChangeLog/20221126）に、別名として書いてあるのを確かめた名前。これ以外の別名は「未確認」とする。
    private static readonly HashSet<string> ConfirmedAliases = new(StringComparer.Ordinal)
    {
        "KC_BACKSPACE", "KC_LEFT_CTRL", "KC_RIGHT_CTRL", "KC_PAGE_DOWN", "KC_LANGUAGE_1", "KC_LANGUAGE_2", "KC_NUM_LOCK", "KC_SCROLL_LOCK",
        "KC_PRINT_SCREEN", "KC_APPLICATION", "KC_LEFT_GUI", "KC_LCMD", "KC_LWIN", "KC_LEFT_ALT", "KC_LOPT", "KC_GRAVE", "KC_BACKSLASH",
        "KC_INTERNATIONAL_1", "KC_INTERNATIONAL_2", "KC_INTERNATIONAL_3", "KC_INTERNATIONAL_4", "KC_INTERNATIONAL_5",
        "KC_NONUS_BACKSLASH", "KC_AUDIO_MUTE", "KC_AUDIO_VOL_UP", "KC_AUDIO_VOL_DOWN", "KC_SYSTEM_POWER",
    };

    private static readonly List<QmkRow> RowList = BuildRows();
    private static readonly Dictionary<string, QmkRow> ByName = BuildByName();
    private static readonly Dictionary<ushort, string> NameByScan = BuildNameByScan();

    /// <summary>対応表のすべての行（docs/QMK-KEYCODES.md の元）。</summary>
    public static IReadOnlyList<QmkRow> Rows => RowList;

    private static List<QmkRow> BuildRows()
    {
        var rows = new List<QmkRow>();
        void Add(QmkRow r) => rows.Add(r);

        for (char c = 'A'; c <= 'Z'; c++) Add(new QmkRow($"KC_{c}", QmkState.Current, null, $"KC_{c}", "英字", null, null, VBasic));
        for (int d = 1; d <= 10; d++) { string n = (d % 10).ToString(); Add(new QmkRow($"KC_{n}", QmkState.Current, null, $"KC_{n}", "数字", null, null, VBasic)); }
        for (int f = 1; f <= 24; f++) Add(new QmkRow($"KC_F{f}", QmkState.Current, null, $"KC_F{f}", "ファンクション", null, null, VBasic));
        for (int p = 0; p <= 9; p++)
        {
            Add(new QmkRow($"KC_P{p}", QmkState.Current, null, $"KC_KP_{p}", "テンキー", null, null, VBasic));
            Add(new QmkRow($"KC_KP_{p}", QmkState.Alias, $"KC_P{p}", $"KC_KP_{p}", "テンキー", null, null, VBasic));
        }

        foreach (string line in BaseTable)
        {
            var f = line.Split('|');
            string cur = f[0], kasane = f[1], cat = f[4];
            Add(new QmkRow(cur, QmkState.Current, null, kasane, cat, null, null, VBasic));
            foreach (string a in Split(f[2])) if (a != cur) Add(new QmkRow(a, QmkState.Alias, cur, kasane, cat, null, null, ConfirmedAliases.Contains(a) ? VKeycodes : VNone));
            foreach (string l in Split(f[3])) if (l != cur && !Split(f[2]).Contains(l))
                Add(new QmkRow(l, QmkState.Legacy, cur, kasane, cat, "QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ", null, VNone, null, "0.19.0"));
        }
        foreach (string line in ApproxTable)
        {
            var f = line.Split('|');
            Add(new QmkRow(f[0], QmkState.Approx, null, f[1], f[2], f[3], null, f[0] is "KC_LNG5" or "KC_KB_MUTE" or "KC_KB_VOLUME_UP" or "KC_KB_VOLUME_DOWN" or "KC_KB_POWER" ? VBasic : VBasic));
        }
        foreach (string line in ShiftedTable)
        {
            var f = line.Split('|');
            Add(new QmkRow(f[0], QmkState.Alias, f[1], f[1], "Shift つきの記号", "QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「\"」）", null, VShifted));
            foreach (string a in Split(f[2])) Add(new QmkRow(a, QmkState.Alias, f[0], f[1], "Shift つきの記号", null, null, VShifted));
        }
        foreach (string line in UnsupportedTable)
        {
            var f = line.Split('|');
            Add(new QmkRow(f[0], QmkState.Unsupported, null, null, f[1], f[2], f[3] == "—" ? null : f[3], f[0] is "RESET" ? VKeycodes : VNone));
        }
        // 特別な名前
        Add(new QmkRow("KC_TRNS", QmkState.Current, null, "KC_TRNS", "特別", null, null, VBasic));
        Add(new QmkRow("KC_TRANSPARENT", QmkState.Alias, "KC_TRNS", "KC_TRNS", "特別", null, null, VKeycodes));
        Add(new QmkRow("_______", QmkState.Alias, "KC_TRNS", "KC_TRNS", "特別", null, null, VKeycodes));
        Add(new QmkRow("KC_NO", QmkState.Current, null, "KC_NO", "特別", null, null, VBasic));
        Add(new QmkRow("XXXXXXX", QmkState.Alias, "KC_NO", "KC_NO", "特別", null, null, VKeycodes));
        return rows;
    }

    private static IEnumerable<string> Split(string s) => s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static Dictionary<string, QmkRow> BuildByName()
    {
        var d = new Dictionary<string, QmkRow>(StringComparer.Ordinal);
        foreach (var r in RowList) if (!r.Qmk.Contains('*') && !r.Qmk.Contains('(')) d.TryAdd(r.Qmk, r);
        return d;
    }

    private static Dictionary<ushort, string> BuildNameByScan()
    {
        var d = new Dictionary<ushort, string>();
        foreach (var r in RowList)
        {
            if (r.State != QmkState.Current || r.Kasane == null) continue;
            if (KeycodeTable.TryResolve(r.Kasane, out var a, out _) && a.Type == ActionType.Key) d.TryAdd(a.Param2, r.Qmk);
        }
        return d;
    }

    /// <summary>スキャンコード → QMK の今の名前（無ければ null）。</summary>
    public static string? NameForScanCode(ushort sc) => NameByScan.TryGetValue(sc, out var n) ? n : null;

    // ------------------------------------------------------------------
    // 修飾キー
    // ------------------------------------------------------------------

    // 修飾子マスク（KBDLAYER_MOD_*。0 = LCTL … 7 = RGUI）→ QMK の関数名
    private static readonly string[] ModFunc = { "LCTL", "LSFT", "LALT", "LGUI", "RCTL", "RSFT", "RALT", "RGUI" };
    private static readonly string[] ModName = { "MOD_LCTL", "MOD_LSFT", "MOD_LALT", "MOD_LGUI", "MOD_RCTL", "MOD_RSFT", "MOD_RALT", "MOD_RGUI" };

    /// <summary>QMK の修飾キーの関数名（LCTL・C・LCA・MEH・HYPR など）→ 修飾子マスク。</summary>
    public static bool TryModFunction(string name, out byte mask)
    {
        mask = 0;
        switch (name)
        {
            case "C": mask = 0x01; return true;
            case "S": mask = 0x02; return true;
            case "A": case "LOPT": mask = 0x04; return true;
            case "G": case "LCMD": case "LWIN": mask = 0x08; return true;
            case "ROPT": case "ALGR": mask = 0x40; return true;
            case "RCMD": case "RWIN": mask = 0x80; return true;
            case "MEH": mask = 0x07; return true;
            case "HYPR": mask = 0x0F; return true;
        }
        int i = Array.IndexOf(ModFunc, name);
        if (i >= 0) { mask = (byte)(1 << i); return true; }
        // LCS・LCA・RSAG など: 左右の印（L か R）に、C・S・A・G が 1〜4 個続く形
        if (name.Length is >= 3 and <= 5 && name[0] is 'L' or 'R')
        {
            int shift = name[0] == 'R' ? 4 : 0;
            byte m = 0;
            foreach (char ch in name.AsSpan(1))
            {
                int bit = ch switch { 'C' => 0, 'S' => 1, 'A' => 2, 'G' => 3, _ => -1 };
                if (bit < 0) return false;
                m |= (byte)(1 << (bit + shift));
            }
            mask = m;
            return m != 0;
        }
        return false;
    }

    /// <summary>MOD_LCTL|MOD_LSFT・MOD_HYPR・MOD_MEH → 修飾子マスク。</summary>
    public static bool TryModMask(string text, out byte mask)
    {
        mask = 0;
        foreach (string part in text.Split('|', StringSplitOptions.TrimEntries))
        {
            int i = Array.IndexOf(ModName, part);
            if (i >= 0) { mask |= (byte)(1 << i); continue; }
            if (part == "MOD_HYPR") { mask |= 0x0F; continue; }
            if (part == "MOD_MEH") { mask |= 0x07; continue; }
            return false;
        }
        return mask != 0;
    }

    private static string ModNames(byte mask) =>
        string.Join("|", Enumerable.Range(0, 8).Where(b => (mask & (1 << b)) != 0).Select(b => ModName[b]));

    // ------------------------------------------------------------------
    // 取り込み: QMK → kasane
    // ------------------------------------------------------------------

    /// <summary>QMK のキーコード 1 件を、kasane のトークンにする。変換できなければ <see cref="QmkConv.Text"/> が null（理由つき）。</summary>
    public static QmkConv ToKasane(string qmk)
    {
        string s = qmk.Trim();
        if (s.Length == 0) return QmkConv.Skip(Loc.T("キーコードが空です", "The keycode is empty"));

        if (ByName.TryGetValue(s, out var row)) return FromRow(row);
        if (TryUnsupportedFamily(s, out var fam)) return QmkConv.Skip(Loc.T($"{s}: {fam.Reason}", $"{s}: {fam.Reason}"));

        int open = s.IndexOf('(');
        if (open > 0 && s.EndsWith(')'))
        {
            string name = s[..open];
            var args = SplitArgs(s[(open + 1)..^1]);
            if (args != null) return FromFunction(s, name, args);
        }
        if (TryMacro(s, out int macroId)) return QmkConv.Done($"MACRO({macroId})");
        return QmkConv.Skip(Loc.T($"{s}: 認識できないキーコードです", $"{s}: not a recognized keycode"));
    }

    private static QmkConv FromRow(QmkRow row)
    {
        switch (row.State)
        {
            case QmkState.Unsupported:
                return QmkConv.Skip(Loc.T($"{row.Qmk}: {row.Reason}", $"{row.Qmk}: {row.Reason}"));
            case QmkState.Approx:
                return QmkConv.Approx(Canonical(row.Kasane!), Loc.T($"{row.Qmk} → {Canonical(row.Kasane!)}: {row.Reason}", $"{row.Qmk} → {Canonical(row.Kasane!)}: {row.Reason}"));
            case QmkState.Legacy:
                return QmkConv.Info(Canonical(row.Kasane!), Loc.T($"{row.Qmk} は古い名前です(今は {row.Now})", $"{row.Qmk} is an old name (now {row.Now})"));
            default:
                return QmkConv.Done(Canonical(row.Kasane!));
        }
    }

    // kasane のトークンを、表にある名前から正式な書き方にする（KC_BSPACE → KC_BSPACE など）。
    private static string Canonical(string kasaneToken) =>
        KeycodeTable.TryResolve(kasaneToken, out var a, out _) ? KeycodeTable.ToToken(a) : kasaneToken;

    private static bool TryUnsupportedFamily(string s, out QmkRow family)
    {
        foreach (var r in RowList)
        {
            if (r.State != QmkState.Unsupported || r.Qmk.Contains('(')) continue;
            if (r.Qmk.EndsWith('*') && s.StartsWith(r.Qmk[..^1], StringComparison.Ordinal)) { family = r; return true; }
        }
        foreach (var r in RowList)
        {
            if (r.State != QmkState.Unsupported || !r.Qmk.EndsWith("(*)")) continue;
            if (s.StartsWith(r.Qmk[..^2], StringComparison.Ordinal)) { family = r; return true; }
        }
        family = null!;
        return false;
    }

    private static bool TryMacro(string s, out int id)
    {
        id = -1;
        const string prefix = "QK_MACRO_";
        if (!s.StartsWith(prefix, StringComparison.Ordinal)) return false;
        return int.TryParse(s.AsSpan(prefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id)
               && id < Interop.KbdLayerClient.MaxMacroCount;
    }

    /// <summary>括弧の中を、いちばん外側のカンマで分ける（入れ子の括弧の中は分けない）。括弧が合わなければ null。</summary>
    private static List<string>? SplitArgs(string text)
    {
        var list = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')') { if (--depth < 0) return null; }
            else if (text[i] == ',' && depth == 0) { list.Add(text[start..i].Trim()); start = i + 1; }
        }
        if (depth != 0) return null;
        list.Add(text[start..].Trim());
        return list;
    }

    private static bool TryLayer(string s, out int layer) =>
        int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out layer) && layer < Interop.KbdLayerClient.MaxLayers;

    private static QmkConv FromFunction(string whole, string name, List<string> args)
    {
        // 修飾キーつきのキー: LCTL(kc)・C(kc)・LCA(kc)・MEH(kc)
        if (args.Count == 1 && TryModFunction(name, out byte wrapMask))
        {
            var inner = ToKasane(args[0]);
            if (!inner.Ok) return inner;
            if (!KeycodeTable.TryResolve(inner.Text!, out var ia, out _)) return QmkConv.Skip(Loc.T($"{whole}: 中のキーを読めません", $"{whole}: cannot read the inner key"));
            byte mask = wrapMask;
            ushort sc;
            if (ia.Type == ActionType.Key) sc = ia.Param2;
            else if (ia.Type == ActionType.ModdedKey) { mask |= ia.Param1; sc = ia.Param2; }
            else return QmkConv.Skip(Loc.T($"{whole}: 修飾キーを付けられるのは、キーだけです", $"{whole}: modifiers can only be applied to a key"));
            string token = KeycodeTable.WrapWithMods(mask, KeycodeTable.KeyToken(sc));
            return Merge(inner, token);
        }

        // Mod-Tap: LCTL_T(kc)・MEH_T(kc) と MT(mod, kc)
        if (name.EndsWith("_T", StringComparison.Ordinal) && args.Count == 1 && TryModTapName(name[..^2], out byte tapMask))
            return ModTap(whole, tapMask, args[0]);
        if (name == "MT" && args.Count == 2)
        {
            if (!TryModMask(args[0], out byte m)) return QmkConv.Skip(Loc.T($"{whole}: 修飾キー「{args[0]}」を読めません", $"{whole}: cannot read the modifier \"{args[0]}\""));
            return ModTap(whole, m, args[1]);
        }

        switch (name)
        {
            case "MO" or "TG" or "TO" or "TT" or "DF" or "OSL" or "PDF" when args.Count == 1:
            {
                if (!TryLayer(args[0], out int layer))
                    return QmkConv.Skip(Loc.T($"{whole}: レイヤーは 0〜{Interop.KbdLayerClient.MaxLayers - 1} の数字で指定してください", $"{whole}: the layer must be a number 0 to {Interop.KbdLayerClient.MaxLayers - 1}"));
                if (name == "PDF") return QmkConv.Approx($"DF({layer})", Loc.T($"{whole} → DF({layer}): 電源を切っても残す指定(EEPROM に保存)は、kasane にはありません", $"{whole} → DF({layer}): saving to EEPROM is not available in kasane"));
                return QmkConv.Done($"{name}({layer})");
            }
            case "LT" when args.Count == 2:
            {
                if (!TryLayer(args[0], out int layer)) return QmkConv.Skip(Loc.T($"{whole}: レイヤーを読めません", $"{whole}: cannot read the layer"));
                var tap = BaseKey(args[1]);
                if (!tap.Ok) return QmkConv.Skip(Loc.T($"{whole}: タップのキー「{args[1]}」は、基本のキーだけ使えます", $"{whole}: the tap key \"{args[1]}\" must be a basic key"));
                return Merge(tap, $"LT({layer},{tap.Text})");
            }
            case "LM" when args.Count == 2:
            {
                if (!TryLayer(args[0], out int layer) || !TryModMask(args[1], out byte m)) return QmkConv.Skip(Loc.T($"{whole}: 読めません", $"{whole}: cannot read it"));
                return QmkConv.Done($"LM({layer},{ModNames(m)})");
            }
            case "OSM" when args.Count == 1:
            {
                if (!TryModMask(args[0], out byte m)) return QmkConv.Skip(Loc.T($"{whole}: 修飾キーを読めません", $"{whole}: cannot read the modifier"));
                return QmkConv.Done($"OSM({ModNames(m)})");
            }
            case "TD" when args.Count == 1:
                return QmkConv.Skip(Loc.T($"{whole}: タップダンスの定義は keymap.json に書けないため、取り込めません(keymap.c の取り込みは未対応です)", $"{whole}: tap dance definitions cannot be in keymap.json, so it is not imported (importing keymap.c is not supported)"));
        }
        return QmkConv.Skip(Loc.T($"{whole}: 認識できないキーコードです", $"{whole}: not a recognized keycode"));
    }

    private static QmkConv Merge(QmkConv inner, string token) =>
        inner.Level is ConvLevel.Approximated or ConvLevel.Info ? new QmkConv(token, inner.Level, inner.Message) : QmkConv.Done(token);

    private static QmkConv BaseKey(string qmk)
    {
        var c = ToKasane(qmk);
        return c.Ok && KeycodeTable.TryResolve(c.Text!, out var a, out _) && a.Type == ActionType.Key ? c : QmkConv.Skip("");
    }

    // LCTL_T の「LCTL」・CTL_T の「CTL」・MEH_T の「MEH」など
    private static bool TryModTapName(string name, out byte mask)
    {
        mask = 0;
        string f = name switch { "CTL" => "LCTL", "SFT" => "LSFT", "ALT" => "LALT", "GUI" or "CMD" or "WIN" => "LGUI", "OPT" => "LOPT", _ => name };
        return TryModFunction(f, out mask);
    }

    private static QmkConv ModTap(string whole, byte mask, string tapKey)
    {
        var tap = BaseKey(tapKey);
        if (!tap.Ok) return QmkConv.Skip(Loc.T($"{whole}: タップのキー「{tapKey}」は、基本のキーだけ使えます", $"{whole}: the tap key \"{tapKey}\" must be a basic key"));
        int bit = System.Numerics.BitOperations.TrailingZeroCount(mask);
        string token = $"MT({KeycodeTable.ModifierNames[bit]},{tap.Text})";
        if (System.Numerics.BitOperations.PopCount(mask) > 1)
            return QmkConv.Approx(token, Loc.T($"{whole} → {token}: kasane の MT は修飾キー 1 つだけのため、最初の 1 つ({KeycodeTable.ModifierNames[bit]})にしました", $"{whole} → {token}: kasane's MT takes one modifier, so only the first ({KeycodeTable.ModifierNames[bit]}) is used"));
        return Merge(tap, token);
    }

    // ------------------------------------------------------------------
    // 書き出し: kasane → QMK
    // ------------------------------------------------------------------

    /// <summary>
    /// kasane のトークンを、QMK のキーコードにする。<paramref name="forJson"/> が true のときは、keymap.json に書けないもの
    /// （TAPDANCE）を「変換できない」にする（keymap.c 一式では TD(n) にする）。
    /// </summary>
    public static QmkConv ToQmk(string kasaneToken, bool forJson)
    {
        if (!KeycodeTable.TryResolve(kasaneToken, out var a, out string? err))
            return QmkConv.Skip(err ?? Loc.T("読めないキーコードです", "Cannot read the keycode"));
        switch (a.Type)
        {
            case ActionType.Transparent: return QmkConv.Done("KC_TRNS");
            case ActionType.None: return QmkConv.Done("KC_NO");
            case ActionType.Key:
            {
                string? n = NameForScanCode(a.Param2);
                return n != null ? QmkConv.Done(n)
                    : QmkConv.Skip(Loc.T($"{kasaneToken}: QMK に、このキー({KeycodeTable.KeyToken(a.Param2)})の名前がありません", $"{kasaneToken}: QMK has no name for this key ({KeycodeTable.KeyToken(a.Param2)})"));
            }
            case ActionType.ModdedKey:
            {
                string? n = NameForScanCode(a.Param2);
                if (n == null) return QmkConv.Skip(Loc.T($"{kasaneToken}: QMK に、このキーの名前がありません", $"{kasaneToken}: QMK has no name for this key"));
                string s = n;
                for (int bit = 7; bit >= 0; bit--) if ((a.Param1 & (1 << bit)) != 0) s = $"{ModFunc[bit]}({s})";
                return QmkConv.Done(s);
            }
            case ActionType.Momentary: return QmkConv.Done($"MO({a.Param1})");
            case ActionType.Toggle: return QmkConv.Done($"TG({a.Param1})");
            case ActionType.Default: return QmkConv.Done($"DF({a.Param1})");
            case ActionType.OneShotLayer: return QmkConv.Done($"OSL({a.Param1})");
            case ActionType.LayerTo: return QmkConv.Done($"TO({a.Param1})");
            case ActionType.LayerTapToggle: return QmkConv.Done($"TT({a.Param1})");
            case ActionType.OneShotMod: return QmkConv.Done($"OSM({ModNames(a.Param1)})");
            case ActionType.LayerMod: return QmkConv.Done($"LM({a.Param1},{ModNames((byte)(a.Param2 & 0xFF))})");
            case ActionType.ModTap:
            case ActionType.LayerTap:
            {
                string? tap = NameForScanCode(a.Param2);
                if (tap == null) return QmkConv.Skip(Loc.T($"{kasaneToken}: タップのキーに、QMK の名前がありません", $"{kasaneToken}: the tap key has no QMK name"));
                return QmkConv.Done(a.Type == ActionType.ModTap ? $"MT({ModName[a.Param1 & 7]},{tap})" : $"LT({a.Param1},{tap})");
            }
            case ActionType.Macro: return QmkConv.Done($"QK_MACRO_{a.Param1}");
            case ActionType.TapDance:
                return forJson
                    ? QmkConv.Skip(Loc.T($"{kasaneToken}: タップダンスは keymap.json に書けません(keymap.c 一式で書き出してください)", $"{kasaneToken}: tap dance cannot be written in keymap.json (export keymap.c files instead)"))
                    : QmkConv.Done($"TD({a.Param1})");
            case ActionType.Custom:
                return QmkConv.Skip(Loc.T($"{kasaneToken}: ヘルパー動作(HLP)は QMK に書き出せません", $"{kasaneToken}: helper actions (HLP) cannot be exported to QMK"));
            case ActionType.Mark:
                return QmkConv.Skip(Loc.T($"{kasaneToken}: マーク(MARK)は QMK に書き出せません", $"{kasaneToken}: mark (MARK) cannot be exported to QMK"));
            default:
                return QmkConv.Skip(Loc.T($"{kasaneToken}: 書き出せない動作です", $"{kasaneToken}: this action cannot be exported"));
        }
    }

    // ------------------------------------------------------------------
    // keymap.json のマクロの、キーコード（KC_ なし。例: LCTL・DEL・F1）
    // ------------------------------------------------------------------

    /// <summary>マクロの tap などに書く名前（KC_ を除いたもの）→ kasane のトークン。</summary>
    public static QmkConv MacroKeyToKasane(string name)
    {
        string n = name.Trim();
        return ToKasane(n.StartsWith("KC_", StringComparison.Ordinal) ? n : "KC_" + n);
    }

    /// <summary>QMK の名前から KC_ を除く（マクロの keycodes 用）。</summary>
    public static string StripKc(string qmk) => qmk.StartsWith("KC_", StringComparison.Ordinal) ? qmk[3..] : qmk;

    /// <summary>修飾子のビット番号（0 = LCTL … 7 = RGUI）→ マクロの keycodes に書く名前（LCTL など）。</summary>
    public static string ModMacroName(int bit) => ModFunc[bit];

    /// <summary>docs/QMK-KEYCODES.md の「関数の形」の表（人が読むためのもの）。</summary>
    public static readonly IReadOnlyList<(string Qmk, string Kasane, string Note, string Verified)> Functions = new (string, string, string, string)[]
    {
        ("MO(n) / TG(n) / TO(n) / TT(n) / DF(n) / OSL(n)", "同じ形", "レイヤーは 0〜15 の数字。名前（_FN など）は keymap.json には書けないので、数字だけ読む", VMod),
        ("PDF(n)", "DF(n)", "近似。電源を切っても残す指定（EEPROM）は kasane に無い", VMod),
        ("LT(n, kc)", "LT(n,kc)", "kc は基本のキーだけ（QMK も同じ制限）", VMod),
        ("MT(mod, kc) / LCTL_T(kc) など", "MT(MOD_xxx,kc)", "kasane の MT は修飾キー 1 つだけ。複数あれば最初の 1 つにして近似と報告する", VMod),
        ("LM(n, mod)", "LM(n,MOD_xxx)", "同じ形", VMod),
        ("OSM(mod)", "OSM(MOD_xxx)", "同じ形", VMod),
        ("LCTL(kc) / C(kc) / LCA(kc) / MEH(kc) / HYPR(kc) など", "LCTL(LALT(kc)) の入れ子", "キーに修飾キーを付ける", VMod),
        ("QK_MACRO_n", "MACRO(n)", "keymap.json の macros[n]（最大 32 個）。書き出しは MACRO(n) → QK_MACRO_n", VMacro),
        ("TD(n)", "TAPDANCE(n)", "定義は keymap.c に書く。keymap.json には書けないので、keymap.c 一式の書き出しだけで TD(n) にする", "docs.qmk.fm/features/tap_dance (2026-12-17)"),
    };
}
