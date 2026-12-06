using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// アクセスキー（Alt+文字）の印（_）を、ボタンなどの文字列に付ける（2026-12-06、アクセシビリティ計画 1-1b）。
/// 日本語は、Windows の慣習どおり「ヘルプ(_H)」の形で、末尾の「...」の前に付ける。英語は、文字列の中の同じ文字の前に _ を付ける（無ければ末尾に「(_H)」）。
/// 利用者が付けた名前やキーコードなど、_ を含みうる文字列には使わない（NoAccessKey で _ を重ねる）。
/// </summary>
public static class AccessKeys
{
    public static string Label(string text, char key)
    {
        if (!Loc.IsJapanese)
        {
            int i = text.IndexOf(key.ToString(), StringComparison.OrdinalIgnoreCase);
            if (i >= 0) return text.Insert(i, "_");
        }
        const string dots = "...";
        return text.EndsWith(dots, StringComparison.Ordinal)
            ? text[..^dots.Length] + $"(_{char.ToUpperInvariant(key)})" + dots
            : text + $"(_{char.ToUpperInvariant(key)})";
    }
}
