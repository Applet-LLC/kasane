using System.Globalization;

namespace Kasane.Model;

/// <summary>
/// 入力ロケール識別子（HKL）と言語 ID の、書き方と比べ方（アプリ別レイヤーの条件「入力言語」、2026-12-23）。
///  - 8 桁の 16 進（例 04110411）= HKL。レイアウトまで同じときに一致する。
///  - 4 桁の 16 進（例 0411）= 言語 ID（HKL の下位 16 ビット）。その言語のすべてのレイアウトに一致する。
/// HKL は 64 ビットのプロセスでは符号拡張されるので、下位 32 ビットだけを使う。
/// レジストリのキー名の KLID（00000411 など）は別のもの。
/// </summary>
public static class InputLocale
{
    /// <summary>設定に書かれた 1 件を読む。前後の空白と先頭の 0x は許す。</summary>
    public static bool TryParse(string? text, out uint value, out bool languageOnly)
    {
        value = 0;
        languageOnly = false;
        string s = (text ?? "").Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        if (s.Length is not (4 or 8)) return false;
        if (!uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value) || value == 0) return false;
        languageOnly = s.Length == 4;
        return true;
    }

    public static ushort LanguageOf(uint hkl) => (ushort)(hkl & 0xFFFF);

    public static string FormatHkl(uint hkl) => hkl.ToString("X8", CultureInfo.InvariantCulture);

    public static string FormatLanguage(uint hkl) => LanguageOf(hkl).ToString("X4", CultureInfo.InvariantCulture);

    /// <summary>1 件が、その HKL に一致するか。HKL が取れていない（0）ときと、書き方が正しくない件は、一致しない。</summary>
    public static bool Matches(string? entry, uint hkl) =>
        hkl != 0 && TryParse(entry, out uint value, out bool languageOnly) &&
        (languageOnly ? value == LanguageOf(hkl) : value == hkl);

    /// <summary>入力欄の文字列（カンマ・空白・読点で区切る）を、1 件ずつに分ける。正しい件は書き方をそろえ、正しくない件はそのまま残す。</summary>
    public static List<string> Split(string? text) =>
        (text ?? "").Split(new[] { ',', ' ', '\t', '、', '　', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static string Normalize(string s) =>
        TryParse(s, out uint v, out bool languageOnly) ? (languageOnly ? FormatLanguage(v) : FormatHkl(v)) : s;

    /// <summary>
    /// 一覧のチェックを付け外ししたあとの、条件の並び。付けるときは、その言語のレイアウトが 1 つだけなら言語 ID、
    /// 2 つ以上あれば HKL を足す。外すときに、同じ言語のほかのレイアウトにも一致していた言語 ID は、残りのレイアウトの HKL に置き換える。
    /// </summary>
    public static List<string> Toggle(IReadOnlyList<string> entries, IReadOnlyList<uint> installed, uint hkl, bool on)
    {
        var result = entries.ToList();
        if (on)
        {
            if (result.Any(e => Matches(e, hkl))) return result;
            bool single = installed.Count(i => LanguageOf(i) == LanguageOf(hkl)) <= 1;
            result.Add(single ? FormatLanguage(hkl) : FormatHkl(hkl));
            return result;
        }
        var others = installed.Where(i => i != hkl && entries.Any(e => Matches(e, i))).ToList();
        result.RemoveAll(e => Matches(e, hkl));
        foreach (uint other in others)
            if (!result.Any(e => Matches(e, other))) result.Add(FormatHkl(other));
        return result;
    }
}
