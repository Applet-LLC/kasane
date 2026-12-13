using System.Text;
using System.Text.RegularExpressions;
using Kasane.Keycodes;
using Kasane.Model;

namespace Kasane.Import.DvorakJ;

/// <summary>置換表1つ（DvorakJ の data/system/pattern_replacement の1ファイル）。</summary>
internal sealed class DvjReplaceTable
{
    public List<(string Pattern, string Replacement)> Items { get; } = new();

    /// <summary>「パターン(タブ)置き換え後」の行を読む（DvorakJ の store_list_of_pattern_replacement と同じ）。</summary>
    public static DvjReplaceTable Parse(string text)
    {
        var t = new DvjReplaceTable();
        foreach (var l in DvorakJText.StripCommentsAndSplit(text, out _))
        {
            string s = DvorakJText.TrimSpaces(l.Text);
            if (s.Length == 0) continue;
            int tab = s.LastIndexOf('\t');
            if (tab <= 0 || tab == s.Length - 1) continue;
            t.Items.Add((DvorakJText.TrimSpaces(s[..tab]), DvorakJText.TrimSpaces(s[(tab + 1)..])));
        }
        return t;
    }
}

/// <summary>出力の変換に使う設定（setting.ini と置換表）。</summary>
internal sealed class DvjOutputContext
{
    /// <summary>英語配列の Windows（setting.ini の is_US_keyboard）。</summary>
    public bool Us { get; init; }
    /// <summary>かな入力（setting.ini の Is_kana_typing_mode）。false はローマ字入力。</summary>
    public bool KanaTyping { get; init; }
    /// <summary>DvorakJ のフォルダから読んだ置換表。無ければ、kasane が持つ表を使う。</summary>
    public DvjReplaceTable? GeneralString { get; init; }
    public DvjReplaceTable? GeneralRegex { get; init; }
    public DvjReplaceTable? RomajiString { get; init; }
    public DvjReplaceTable? RomajiRegex { get; init; }
    public DvjReplaceTable? KanaString { get; init; }
    public DvjReplaceTable? KanaRegex { get; init; }

    public bool HasRomajiTables => RomajiString != null || RomajiRegex != null;
    public bool HasKanaTables => KanaString != null || KanaRegex != null;
}

/// <summary>
/// DvorakJ の出力（格子のマスの文字列）を、kasane のキーの並び（KC_* と LSFT(KC_*) など）に変換する。
/// DvorakJ と同じ順に、出力の置換（-option-output）→ 共通の置換表 → ローマ字（かな入力なら、かな）の置換表 → 英語配列向けの読み替え →
/// 繰り返し（&lt;… n&gt;）の展開をして、最後に AutoHotkey の Send の形（+ ^ ! # と {名前}）として読む。
/// </summary>
internal static class DvorakJOutput
{
    /// <summary>DvorakJ の既定の共通の置換表（data/system/pattern_replacement/general/string_replace.txt の内容）。</summary>
    private static readonly (string, string)[] BuiltinGeneral =
    {
        ("{→", "{Right"), ("{->", "{Right"), ("{右", "{Right"),
        ("{<-", "{Left"), ("{←", "{Left"), ("{左", "{Left"),
        ("{↑", "{Up"), ("{上", "{Up"), ("{↓", "{Down"), ("{下", "{Down"),
        ("{ペースト}", "^v"), ("{貼付}", "^v"), ("{貼り付け}", "^v"),
        ("{カット}", "^x"), ("{切取}", "^x"), ("{切り取り}", "^x"), ("{コピー}", "^c"),
        ("{無変換", "{vk1Dsc07B"), ("{変換", "{vk1Csc079"), ("{ひらがな", "{vkF2sc070"),
        ("{改行", "{ENTER"), ("{後退", "{BS"), ("{取消", "{ESC"), ("{削除", "{DEL"), ("{全角", "{vkF3sc029"),
        ("{タブ", "{TAB"), ("{空白", "{space"), ("{メニュー", "{AppsKey"),
        ("{Caps Lock", "{vkF0sc03A"), ("{Back Space", "{BackSpace"),
    };

    /// <summary>
    /// 出力を変換する。<paramref name="tokens"/> は、順にタップするキー（1つならそのキー、2つ以上ならマクロにする）。
    /// 変換できないときは false と理由。
    /// </summary>
    public static bool TryConvert(string cell, IReadOnlyList<(string From, string To)> outputReplacements, bool unicode,
                                  DvjOutputContext ctx, out List<string> tokens, out string error, ushort prefer = 0)
    {
        tokens = new List<string>();
        error = "";
        string s = cell;
        for (int i = outputReplacements.Count - 1; i >= 0; i--) s = DvorakJText.ReplaceAll(s, outputReplacements[i].From, outputReplacements[i].To);

        if (s.Contains("{直接入力へ}") || s.Contains("{日本語入力へ}"))
        {
            error = Loc.T("IME の切り替え({直接入力へ}・{日本語入力へ})は、キーの出力としては変換しません", "Switching the IME ({直接入力へ}, {日本語入力へ}) is not converted as a key output");
            return false;
        }
        if (Regex.IsMatch(s, @"\{(A_|w_tickcount|ComSpec|ProgramFiles)", RegexOptions.IgnoreCase))
        {
            error = Loc.T("日時などの変数({A_…})は変換しません", "Variables such as the date and time ({A_…}) are not converted");
            return false;
        }

        if (ctx.GeneralString != null)
        {
            foreach (var (p, r) in ctx.GeneralString.Items) s = DvorakJText.ReplaceAll(s, p, r);
            // DvorakJ は、共通の「正規表現」の表も、文字列としてそのまま置き換えている。
            if (ctx.GeneralRegex != null) foreach (var (p, r) in ctx.GeneralRegex.Items) s = DvorakJText.ReplaceAll(s, p, r);
        }
        else
        {
            foreach (var (p, r) in BuiltinGeneral) s = DvorakJText.ReplaceAll(s, p, r);
        }

        if (unicode)
        {
            if (s.Any(ch => ch > 0x7E))
            {
                error = Loc.T("文字をそのまま送る配列(1行目に「そのまま」「直接」)の、キーで打てない文字は、ドライバからは送れません", "Characters that cannot be typed with keys, in a layout that sends characters as they are (\"そのまま\" or \"直接\" on the first line), cannot be sent from the driver");
                return false;
            }
        }
        else if (ctx.KanaTyping)
        {
            if (ctx.HasKanaTables) s = ApplyTables(s, ctx.KanaString, ctx.KanaRegex);
            s = BuiltinKana(s);
        }
        else
        {
            if (ctx.HasRomajiTables) s = ApplyTables(s, ctx.RomajiString, ctx.RomajiRegex);
            s = BuiltinRomaji(s);
        }

        if (ctx.Us && !unicode) s = UsRemap(s);
        s = DvorakJText.Iterate(s);
        return TryParseSend(s, ctx.Us, tokens, out error, prefer);
    }

    private static string ApplyTables(string s, DvjReplaceTable? str, DvjReplaceTable? rx)
    {
        if (str != null) foreach (var (p, r) in str.Items) s = DvorakJText.ReplaceAll(s, p, r);
        if (rx != null)
        {
            foreach (var (p, r) in rx.Items)
            {
                try { s = Regex.Replace(s, p, r); }
                catch (ArgumentException) { /* .NET で読めない式は飛ばす */ }
            }
        }
        return s;
    }

    // DvorakJ の conv_str_for_sending の、英語配列（is_US_keyboard）向けの読み替え。日本語配列のキーで書いた記号を、英語配列のキーにする。
    private static readonly (string, string)[] UsRemaps =
    {
        ("+{vkBAsc028}", "+{sc009}"), ("+{vk38sc009}", "+{sc00A}"), ("+{vk39sc00A}", "+{sc00B}"),
        ("+{vkBDsc00C}", "{sc00D}"), ("+{vk32sc003}", "+{sc028}"), ("+{vk36sc007}", "+{sc008}"),
        ("+{vk37sc008}", "{sc028}"), ("+{vkE2sc073}", "+{sc00C}"), ("+{vkBBsc027}", "+{sc00D}"),
        ("+{vkC0sc01A}", "{sc029}"), ("+{vkDEsc00D}", "+{sc029}"),
        ("{vkC0sc01A}", "+{sc003}"), ("{vkDEsc00D}", "+{sc007}"), ("{vkBAsc028}", "+{sc027}"), ("{vkBBsc027}", "{sc027}"),
    };

    private static string UsRemap(string s)
    {
        foreach (var (p, r) in UsRemaps) s = DvorakJText.ReplaceAll(s, p, r);
        return s;
    }

    // ---- kasane が持つ表（DvorakJ のフォルダが無いとき、表に無い文字が残ったとき）----

    private static readonly Dictionary<string, string> Romaji = BuildRomaji();

    private static Dictionary<string, string> BuildRomaji()
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        void Row(string kana, string cons, string[]? vowels = null)
        {
            vowels ??= new[] { "a", "i", "u", "e", "o" };
            for (int i = 0; i < kana.Length; i++) if (kana[i] != '・') d[kana[i].ToString()] = cons + vowels[i];
        }
        Row("あいうえお", "");
        Row("かきくけこ", "k"); Row("がぎぐげご", "g");
        Row("さしすせそ", "s"); Row("ざじずぜぞ", "z");
        Row("たちつてと", "t"); Row("だぢづでど", "d");
        Row("なにぬねの", "n");
        Row("はひふへほ", "h"); Row("ばびぶべぼ", "b"); Row("ぱぴぷぺぽ", "p");
        Row("まみむめも", "m");
        Row("や・ゆ・よ", "y");
        Row("らりるれろ", "r");
        d["わ"] = "wa"; d["を"] = "wo"; d["ん"] = "nn"; d["ゐ"] = "wyi"; d["ゑ"] = "wye";
        Row("ぁぃぅぇぉ", "x"); d["ゃ"] = "xya"; d["ゅ"] = "xyu"; d["ょ"] = "xyo"; d["っ"] = "xtu"; d["ゎ"] = "xwa";
        d["ヴ"] = "vu"; d["ゔ"] = "vu";
        foreach (var (k, c) in new[] { ("き", "ky"), ("ぎ", "gy"), ("し", "sy"), ("じ", "zy"), ("ち", "ty"), ("ぢ", "dy"), ("に", "ny"),
                                        ("ひ", "hy"), ("び", "by"), ("ぴ", "py"), ("み", "my"), ("り", "ry") })
        {
            d[k + "ゃ"] = c + "a"; d[k + "ゅ"] = c + "u"; d[k + "ょ"] = c + "o";
        }
        foreach (var (k, r) in new[] { ("ふぁ", "fa"), ("ふぃ", "fi"), ("ふぇ", "fe"), ("ふぉ", "fo"), ("てぃ", "thi"), ("でぃ", "dhi"),
                                        ("てゅ", "thu"), ("でゅ", "dhu"), ("うぃ", "wi"), ("うぇ", "we"), ("しぇ", "sye"), ("じぇ", "zye"),
                                        ("ちぇ", "tye"), ("ヴぁ", "va"), ("ヴぃ", "vi"), ("ヴぇ", "ve"), ("ヴぉ", "vo"), ("いぇ", "ye") })
            d[k] = r;
        // 記号は、IME が全角にする半角の文字にする。
        foreach (var (k, r) in new[] { ("ー", "-"), ("、", ","), ("。", "."), ("・", "/"), ("「", "["), ("」", "]"), ("～", "~"), ("￥", "\\"), ("　", " ") })
            d[k] = r;
        return d;
    }

    private static char ToHiragana(char c) => c is >= 'ァ' and <= 'ヶ' && c != 'ヴ' ? (char)(c - 0x60) : c;

    private static char ToAscii(char c) => c switch
    {
        >= '！' and <= '～' => (char)(c - 0xFEE0),
        '￥' => '\\',
        '’' => '\'',
        '”' => '"',
        _ => c,
    };

    /// <summary>残った「かな」・全角の記号を、ローマ字（IME に打つ半角の文字）にする。</summary>
    private static string BuiltinRomaji(string s)
    {
        var sb = new StringBuilder();
        int i = 0;
        while (i < s.Length)
        {
            if (s[i] == '{')
            {
                int close = FindClose(s, i);
                if (close > i) { sb.Append(s, i, close - i + 1); i = close + 1; continue; }
            }
            char c = ToHiragana(s[i]);
            if (c == 'っ' && i + 1 < s.Length)
            {
                string? nextRomaji = Lookup(s, i + 1, out _);
                if (nextRomaji != null && nextRomaji.Length > 0 && "aiueon".IndexOf(nextRomaji[0]) < 0 && nextRomaji[0] != 'x')
                {
                    sb.Append(nextRomaji[0]);
                    i++;
                    continue;
                }
            }
            string? r = Lookup(s, i, out int len);
            if (r != null) { sb.Append(r); i += len; continue; }
            sb.Append(ToAscii(s[i]));
            i++;
        }
        return sb.ToString();
    }

    private static string? Lookup(string s, int i, out int len)
    {
        len = 0;
        if (i + 1 < s.Length && Romaji.TryGetValue($"{ToHiragana(s[i])}{ToHiragana(s[i + 1])}", out var two)) { len = 2; return two; }
        if (Romaji.TryGetValue(ToHiragana(s[i]).ToString(), out var one)) { len = 1; return one; }
        return null;
    }

    /// <summary>残った「かな」を、JIS かな入力のキー（{scXXX}）にする。</summary>
    private static string BuiltinKana(string s)
    {
        var sb = new StringBuilder();
        var steps = new List<(ushort, bool)>();
        int i = 0;
        while (i < s.Length)
        {
            if (s[i] == '{')
            {
                int close = FindClose(s, i);
                if (close > i) { sb.Append(s, i, close - i + 1); i = close + 1; continue; }
            }
            char c = ToHiragana(s[i]);
            steps.Clear();
            if (c > 0x7F && NicolaKana.TextToSteps(c.ToString(), true, steps, out _))
            {
                bool shift = false;
                foreach (var (sc, isBreak) in steps)
                {
                    if (sc == NicolaKana.LeftShift) { shift = !isBreak; continue; }
                    if (!isBreak) sb.Append(shift ? "+" : "").Append("{sc").Append(DvorakJKeys.AhkScanCodeText(sc)).Append('}');
                }
            }
            else sb.Append(ToAscii(s[i]));
            i++;
        }
        return sb.ToString();
    }

    // ---- AutoHotkey の Send の形を読む ----

    /// <summary>s[i] の「{」に対応する「}」の位置（「{}}」も読めるよう、i+2 から探す）。無ければ -1。</summary>
    private static int FindClose(string s, int i) => i + 2 <= s.Length ? s.IndexOf('}', i + 2) : -1;

    private static bool TryParseSend(string s, bool us, List<string> tokens, out string error, ushort prefer)
    {
        error = "";
        byte mods = 0;
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (i + 1 < s.Length && c is '+' or '^' or '!' or '#')
            {
                mods |= c switch { '^' => (byte)0x01, '+' => (byte)0x02, '!' => (byte)0x04, _ => (byte)0x08 };
                i++;
                continue;
            }
            ushort sc;
            bool shift = false;
            int repeat = 1;
            if (c == '{')
            {
                int close = FindClose(s, i);
                if (close < 0) { error = Loc.T($"「{{」に対応する「}}」がありません: {s}", $"No \"}}\" for \"{{\": {s}"); return false; }
                string inner = s[(i + 1)..close];
                i = close + 1;
                string name = inner;
                int sp = inner.LastIndexOf(' ');
                if (sp > 0 && inner.Length > 1)
                {
                    string arg = inner[(sp + 1)..];
                    if (int.TryParse(arg, out int n) && n is >= 0 and <= 32) { repeat = n; name = inner[..sp].Trim(); }
                    else if (arg.Equals("down", StringComparison.OrdinalIgnoreCase) || arg.Equals("up", StringComparison.OrdinalIgnoreCase))
                    { error = Loc.T($"キーを押したまま・離すだけの出力({{{inner}}})は変換しません", $"Outputs that only press or release a key ({{{inner}}}) are not converted"); return false; }
                }
                if (name.Length == 1)
                {
                    if (!TryChar(name[0], us, out sc, out shift, out error, prefer)) return false;
                }
                else if (!DvorakJKeys.TrySendKey(name, out sc))
                {
                    error = Loc.T($"キーの名前 {{{name}}} が分かりません", $"Unknown key name {{{name}}}");
                    return false;
                }
            }
            else
            {
                i++;
                if (c == '\n') sc = 0x1C;
                else if (c == '\t') sc = 0x0F;
                else if (!TryChar(c, us, out sc, out shift, out error, prefer)) return false;
            }
            byte m = (byte)(mods | (shift ? 0x02 : 0));
            string token = KeycodeTable.KeyToken(sc);
            if (m != 0) token = KeycodeTable.WrapWithMods(m, token);
            for (int r = 0; r < repeat; r++) tokens.Add(token);
            mods = 0;
        }
        if (tokens.Count == 0) { error = Loc.T("出力が空です", "The output is empty"); return false; }
        return true;
    }

    private static bool TryChar(char c, bool us, out ushort sc, out bool shift, out string error, ushort prefer)
    {
        error = "";
        c = ToAscii(c);
        if (DvorakJKeys.TryCharStroke(c, us, out sc, out shift, prefer)) return true;
        error = Loc.T($"「{c}」はキーで打てないため、変換しません", $"\"{c}\" cannot be typed with a key, so it is not converted");
        return false;
    }
}
