using Kasane.Interop;

namespace Kasane.Keycodes;

/// <summary>
/// テキストマクロ（平文）を、出力配列の翻訳表でキーの手順にする。
/// 書式は <see cref="KanaOutput"/> と同じで、文字に「{KC_ENTER}」「{LCTL(KC_V)}」のようなキーを混ぜられる。
/// </summary>
public static class TextMacro
{
    /// <summary>
    /// テキストを送出の手順にする。打てない文字があれば false と、その文字。
    /// Shift が続く文字でも、Shift はまとめず 1 文字ごとに押して離す（ドライバから読み戻したときに LSFT(KC_x) に戻せる）。
    /// </summary>
    public static bool TryToSteps(string text, TextLayoutTable table, List<MacroStep> steps, out string badChar)
    {
        badChar = "";
        foreach (var piece in KanaOutput.Split(text))
        {
            if (piece.Token != null)
            {
                KeycodeTable.TryResolve(piece.Token, out var key);
                KeycodeTable.AppendKeySteps(key, steps);
                continue;
            }
            string s = piece.Text;
            for (int i = 0; i < s.Length; i++)
            {
                string ch;
                if (s[i] == '\r' || s[i] == '\n')
                {
                    if (s[i] == '\r' && i + 1 < s.Length && s[i + 1] == '\n') i++;
                    ch = "\n";
                }
                else if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length) { ch = s.Substring(i, 2); i++; }
                else ch = s[i].ToString();

                if (!TryChar(ch, table, steps)) { badChar = ch; return false; }
            }
        }
        return true;
    }

    private static bool TryChar(string ch, TextLayoutTable table, List<MacroStep> steps)
    {
        if (ch == "\n") return AppendTokens(new List<string> { "KC_ENTER" }, steps);
        if (ch == "\t") return AppendTokens(new List<string> { "KC_TAB" }, steps);
        if (table.TryGetTokens(ch, out var tokens)) return AppendTokens(tokens, steps);
        // 全角の英数記号は、半角にすれば打てる場合だけ半角として扱う。
        if (ch.Length == 1)
        {
            char ascii = Kasane.Import.DvorakJ.DvorakJOutput.ToAscii(ch[0]);
            if (ascii != ch[0] && table.TryGetTokens(ascii.ToString(), out tokens)) return AppendTokens(tokens, steps);
        }
        return false;
    }

    private static bool AppendTokens(List<string> tokens, List<MacroStep> steps)
    {
        foreach (var token in tokens)
        {
            if (!KeycodeTable.TryResolve(token, out var a) || a.Type is not (ActionType.Key or ActionType.ModdedKey) || a.Param2 == 0) return false;
            KeycodeTable.AppendKeySteps(a, steps);
        }
        return true;
    }

    /// <summary>
    /// キー列をテキストにする（キー列マクロ → テキストマクロへの切り替え用）。
    /// 表で 1 つの文字になるキーは文字に、残りは {KC_…} にする。
    /// </summary>
    public static string FromTokens(IEnumerable<string> tokens, TextLayoutTable table)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var token in tokens)
        {
            if (KeycodeTable.TryResolve(token, out var a))
            {
                bool plain = a.Type == ActionType.Key;
                bool shifted = a.Type == ActionType.ModdedKey && a.Param1 == 0x02;
                if ((plain || shifted) && table.CharOf(a.Param2, shifted) is char c && c != '{' && c != '}')
                {
                    sb.Append(c);
                    continue;
                }
            }
            sb.Append(KanaOutput.Key(token));
        }
        return sb.ToString();
    }
}
