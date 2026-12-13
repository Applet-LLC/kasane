using System.Text;

namespace Kasane.Import.DvorakJ;

/// <summary>コメントを除いたあとの1行と、元のファイルでの行番号（報告に使う）。</summary>
public sealed record DvjLine(string Text, int Line);

/// <summary>
/// DvorakJ の設定ファイルの文字コードと、コメントの扱い。
/// 文字コードは、同梱の配列ファイルに UTF-8 と Shift-JIS（CP932）が混ざっているので、のどかと同じ順（BOM → UTF-8 → CP932）で判定する。
/// コメントは <c>/* … */</c>（入れ子あり。DvorakJ の remove_comment_out と同じ）。DvorakJ はコメントを改行ごと取り除くので、
/// 複数行のコメントは、前後の行を1行につなぐ。格子の段は、ブロックの中の行の順で決まるため、この扱いを合わせる。
/// </summary>
public static class DvorakJText
{
    public static string Decode(byte[] bytes) => Nodoka.NodokaText.Decode(bytes);

    /// <summary>コメントを取り除いて行に分ける。閉じていないコメントは、ファイルの終わりまでをコメントとみなす。</summary>
    public static List<DvjLine> StripCommentsAndSplit(string text, out bool unclosedComment)
    {
        var lines = new List<DvjLine>();
        var sb = new StringBuilder();
        int line = 1, startLine = 1, depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            char next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (c == '/' && next == '*') { depth++; i++; continue; }
            if (depth > 0 && c == '*' && next == '/') { depth--; i++; continue; }
            bool newline = c == '\n' || c == '\r';
            if (newline)
            {
                if (c == '\r' && next == '\n') i++;
                line++;
                if (depth > 0) continue; // コメントの中の改行は、コメントと一緒に消える
                lines.Add(new DvjLine(sb.ToString(), startLine));
                sb.Clear();
                startLine = line;
                continue;
            }
            if (depth > 0) continue;
            sb.Append(c);
        }
        if (sb.Length > 0 || startLine <= line) lines.Add(new DvjLine(sb.ToString(), startLine));
        unclosedComment = depth > 0;
        return lines;
    }

    /// <summary>AutoHotkey の Trim と同じく、空白とタブだけを取り除く（改行は残す）。</summary>
    public static string TrimSpaces(string s) => s.Trim(' ', '\t');

    /// <summary><c>&lt;あいう 3&gt;</c>（前半の文字列を後半の回数だけ繰り返す。DvorakJ の iterate_str）を展開する。</summary>
    public static string Iterate(string s)
    {
        var rx = new System.Text.RegularExpressions.Regex(@"<(.+?)\s+(\d+)>");
        for (int guard = 0; guard < 100; guard++)
        {
            var m = rx.Match(s);
            if (!m.Success) break;
            int n = int.TryParse(m.Groups[2].Value, out var v) ? Math.Min(v, 100) : 0;
            s = s[..m.Index] + string.Concat(Enumerable.Repeat(m.Groups[1].Value, n)) + s[(m.Index + m.Length)..];
        }
        return s;
    }

    /// <summary>大文字・小文字を区別せずに、すべて置き換える（AutoHotkey の StringReplace の既定と同じ）。</summary>
    public static string ReplaceAll(string s, string from, string to) =>
        from.Length == 0 ? s : s.Replace(from, to, StringComparison.OrdinalIgnoreCase);
}
