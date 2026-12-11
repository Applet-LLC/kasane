using System.Text;

namespace Kasane.Import.Kanata;

/// <summary>Kanata の設定の要素（文字列か、括弧でくくった並び）。どの要素も、ファイル名と行を持つ。</summary>
public abstract class SNode
{
    public SourceRef Src { get; init; } = new("", 0);
}

public sealed class SAtom : SNode
{
    public string Text { get; init; } = "";
    /// <summary>"…" や r#"…"# で書いた文字列か。</summary>
    public bool Quoted { get; init; }
    public override string ToString() => Quoted ? $"\"{Text}\"" : Text;
}

public sealed class SList : SNode
{
    public List<SNode> Items { get; } = new();

    /// <summary>先頭の要素が文字列なら、その文字列（defsrc、tap-hold など）。</summary>
    public string? Head => Items.Count > 0 && Items[0] is SAtom { Quoted: false } a ? a.Text : null;

    public override string ToString()
    {
        var sb = new StringBuilder("(");
        for (int i = 0; i < Items.Count; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(Items[i]);
        }
        return sb.Append(')').ToString();
    }
}

/// <summary>
/// Kanata の設定（S式）を読む。行コメント（;;）、ブロックコメント（#| … |#）、文字列（"…"、r#"…"#）、括弧に対応する。
/// 括弧の数が合わないなどの誤りは、<paramref name="onError"/> に知らせて、読めたところまでを返す。
/// </summary>
public static class KanataSexpr
{
    public static List<SNode> Parse(string file, string text, Action<SourceRef, string> onError)
    {
        var root = new List<SNode>();
        var stack = new Stack<SList>();
        int line = 1;
        int i = 0;

        void Add(SNode n)
        {
            if (stack.Count > 0) stack.Peek().Items.Add(n);
            else root.Add(n);
        }

        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\n') { line++; i++; continue; }
            if (char.IsWhiteSpace(c)) { i++; continue; }

            // 行コメント
            if (c == ';' && i + 1 < text.Length && text[i + 1] == ';')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            // ブロックコメント
            if (c == '#' && i + 1 < text.Length && text[i + 1] == '|')
            {
                int startLine = line;
                int end = text.IndexOf("|#", i + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    onError(new SourceRef(file, startLine), Model.Loc.T("ブロックコメント(#| … |#)が閉じていません", "A block comment (#| … |#) is not closed"));
                    break;
                }
                line += CountLines(text, i, end + 2);
                i = end + 2;
                continue;
            }
            if (c == '(')
            {
                var list = new SList { Src = new SourceRef(file, line) };
                Add(list);
                stack.Push(list);
                i++;
                continue;
            }
            if (c == ')')
            {
                if (stack.Count == 0) onError(new SourceRef(file, line), Model.Loc.T("閉じ括弧が多すぎます", "Too many closing parentheses"));
                else stack.Pop();
                i++;
                continue;
            }
            // 生文字列 r#"…"#
            if (c == 'r' && i + 2 < text.Length && text[i + 1] == '#' && text[i + 2] == '"')
            {
                int startLine = line;
                int end = text.IndexOf("\"#", i + 3, StringComparison.Ordinal);
                if (end < 0)
                {
                    onError(new SourceRef(file, startLine), Model.Loc.T("文字列(r#\"…\"#)が閉じていません", "A string (r#\"…\"#) is not closed"));
                    break;
                }
                Add(new SAtom { Text = text[(i + 3)..end], Quoted = true, Src = new SourceRef(file, startLine) });
                line += CountLines(text, i, end + 2);
                i = end + 2;
                continue;
            }
            // 文字列 "…"（エスケープは無い。Kanata と同じ）
            if (c == '"')
            {
                int startLine = line;
                int end = text.IndexOf('"', i + 1);
                if (end < 0)
                {
                    onError(new SourceRef(file, startLine), Model.Loc.T("文字列(\"…\")が閉じていません", "A string (\"…\") is not closed"));
                    break;
                }
                Add(new SAtom { Text = text[(i + 1)..end], Quoted = true, Src = new SourceRef(file, startLine) });
                line += CountLines(text, i, end + 1);
                i = end + 1;
                continue;
            }
            // ふつうの文字列（空白・括弧まで）
            int start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '(' && text[i] != ')') i++;
            Add(new SAtom { Text = text[start..i], Src = new SourceRef(file, line) });
        }
        if (stack.Count > 0)
            onError(stack.Peek().Src, Model.Loc.T("括弧が閉じていません", "A parenthesis is not closed"));
        return root;
    }

    private static int CountLines(string text, int from, int to)
    {
        int n = 0;
        for (int k = from; k < to && k < text.Length; k++) if (text[k] == '\n') n++;
        return n;
    }
}
