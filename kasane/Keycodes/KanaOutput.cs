namespace Kasane.Keycodes;

/// <summary>
/// かな配列の項目の出力（<see cref="Kasane.Model.KanaEntryDef.Output"/>）の書き方。
/// かな・句読点などの文字は <see cref="NicolaKana"/> で IME に打つキーにする。キーそのものを送るときは
/// 「{KC_ENTER}」「{LCTL(KC_V)}」のように、キーコード（キー 1 つ。修飾付きでもよい）を {} で囲む。
/// </summary>
public static class KanaOutput
{
    /// <summary>出力の 1 区切り。<see cref="Token"/> が null なら文字列（<see cref="Text"/>）、そうでなければキー。</summary>
    public readonly record struct Piece(string Text, string? Token);

    /// <summary>キーを出力に書く形（{KC_ENTER}）。</summary>
    public static string Key(string token) => "{" + token + "}";

    /// <summary>「{」から「}」までがキーコードとして読めれば、そのキーの動作を返す。</summary>
    private static bool TryKeyAt(string text, int i, out int end, out string token, out KeyAction action)
    {
        end = -1;
        token = "";
        action = default;
        if (text[i] != '{') return false;
        int close = text.IndexOf('}', i + 1);
        if (close < 0) return false;
        token = text[(i + 1)..close].Trim();
        if (token.Length == 0 || !KeycodeTable.TryResolve(token, out action)) return false;
        if (action.Type is not (ActionType.Key or ActionType.ModdedKey) || action.Param2 == 0) return false;
        end = close;
        return true;
    }

    /// <summary>出力を、文字列とキーの区切りに分ける（キーとして読めない「{」は文字のまま）。</summary>
    public static List<Piece> Split(string text)
    {
        var pieces = new List<Piece>();
        var sb = new System.Text.StringBuilder();
        int i = 0;
        while (i < text.Length)
        {
            if (TryKeyAt(text, i, out int end, out string token, out _))
            {
                if (sb.Length > 0) { pieces.Add(new Piece(sb.ToString(), null)); sb.Clear(); }
                pieces.Add(new Piece(text[i..(end + 1)], token));
                i = end + 1;
                continue;
            }
            sb.Append(text[i]);
            i++;
        }
        if (sb.Length > 0) pieces.Add(new Piece(sb.ToString(), null));
        return pieces;
    }

    /// <summary>
    /// 出力を送出の手順（スキャンコード, 解放か）にする。打てない文字があれば false と、その文字。
    /// キーは「修飾キーを押す → キーを押して離す → 修飾キーを逆順に離す」にする（マクロと同じ）。
    /// </summary>
    public static bool TryToSteps(string text, bool jisKana, List<(ushort ScanCode, bool IsBreak)> steps, out string badChar)
    {
        foreach (var p in Split(text))
        {
            if (p.Token == null)
            {
                if (!NicolaKana.TextToSteps(p.Text, jisKana, steps, out badChar)) return false;
                continue;
            }
            KeycodeTable.TryResolve(p.Token, out var a);
            byte mods = a.Type == ActionType.ModdedKey ? a.Param1 : (byte)0;
            for (int bit = 0; bit < 8; bit++)
                if ((mods & (1 << bit)) != 0) steps.Add((KeycodeTable.ModifierScanCodes[bit], false));
            steps.Add((a.Param2, false));
            steps.Add((a.Param2, true));
            for (int bit = 7; bit >= 0; bit--)
                if ((mods & (1 << bit)) != 0) steps.Add((KeycodeTable.ModifierScanCodes[bit], true));
        }
        badChar = "";
        return true;
    }
}
