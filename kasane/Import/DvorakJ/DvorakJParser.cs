using System.Text.RegularExpressions;
using Kasane.Model;

namespace Kasane.Import.DvorakJ;

/// <summary>格子の1段（ブロックの中の行。空行も段に数える）。</summary>
internal sealed record DvjRow(string Text, int Line);

/// <summary>格子の1マス。<see cref="Row"/> が 5 のものは、前置きのキー自身を単独で押したときの出力。</summary>
internal sealed record DvjCell(int Row, int Col, ushort Sc, string Text, int Line);

/// <summary>前置きのキー1つ。<see cref="Shift"/> は DvorakJ の「+」（押したままにできるシフトキー）。</summary>
internal sealed record DvjKey(ushort Sc, string Name, bool Shift);

internal enum DvjPlaneKind
{
    /// <summary>前置きなし（単独で打つ）。</summary>
    Base,
    /// <summary>キー1つとの同時打鍵（-shift、-muhenkan、({S} など）。</summary>
    Simul1,
    /// <summary>前置キー1つのあとに打つ（順に打鍵する配列の -25、[d],[k]）。</summary>
    Prefix,
    /// <summary>それ以外（2つ以上のキーとの同時打鍵、2段以上の前置キー、同時と順の組み合わせ、「[[」）。かな配列にだけ変換できる。</summary>
    Complex,
    /// <summary>前置きが読めない。</summary>
    Error,
}

/// <summary>
/// 前置きの選択肢1つ（「,」で区切ったもの）を分類したもの。<see cref="Seq"/> は順に打つ前置キー（打つ順）、
/// <see cref="Simul"/> は格子のキーと同時に打つキー。<see cref="FirstMode"/> は「[[」（格子のキーを先に打つ）。
/// </summary>
internal sealed record DvjPlane(DvjPlaneKind Kind, DvjKey? Key, string Text, string? Error = null)
{
    public IReadOnlyList<DvjKey> Seq { get; init; } = Array.Empty<DvjKey>();
    public IReadOnlyList<DvjKey> Simul { get; init; } = Array.Empty<DvjKey>();
    public bool FirstMode { get; init; }
    /// <summary>ファイルに書いてあるとおりの前置き（別名を置き換える前。報告に使う）。</summary>
    public string Source { get; init; } = "";
}

internal sealed class DvjBlock
{
    /// <summary>「[」の前に書いた前置き（そのまま）。</summary>
    public string Option { get; init; } = "";
    /// <summary>「[[」で始まる（格子のキーを先に打つ）。</summary>
    public bool FirstMode { get; init; }
    public int Line { get; init; }
    public List<DvjRow> Rows { get; } = new();
    /// <summary>このブロックより前に定義した別名（-option-input）。</summary>
    public List<(string From, string To)> Aliases { get; init; } = new();
    /// <summary>このブロックより前に定義した出力の置換（-option-output）。</summary>
    public List<(string From, string To)> OutputReplacements { get; init; } = new();
}

/// <summary>配列ファイル1つを読んだもの。</summary>
internal sealed class DvjLayout
{
    public string Path { get; init; } = "";
    public string FirstLine { get; set; } = "";
    /// <summary>1行目に「順」か「逐次」がある（前置きは、順に打つキー）。無ければ同時打鍵。</summary>
    public bool Sequential { get; set; }
    /// <summary>1行目に「そのまま」か「直接」がある（文字をそのまま送る）。</summary>
    public bool Unicode { get; set; }
    public List<DvjBlock> Blocks { get; } = new();
    public List<ConvLine> Diagnostics { get; } = new();

    public string FileName => System.IO.Path.GetFileName(Path);
    public SourceRef At(int line) => new(FileName, line);
}

/// <summary>DvorakJ の配列ファイル（data/lang、data/others の格子の形式）を読む。</summary>
internal static class DvorakJParser
{
    private static readonly Regex Header = new(@"^(.*?)(\[+)(\d*)$", RegexOptions.CultureInvariant);
    private static readonly Regex OrgSeparator = new(@"^\|-[\-\+]+?-\|$", RegexOptions.CultureInvariant);
    private static readonly Regex Pair = new(@"^(.+?)\s*\|\s*(.+?)$", RegexOptions.CultureInvariant);

    public static DvjLayout Parse(string path, string text)
    {
        var layout = new DvjLayout { Path = path };
        var lines = DvorakJText.StripCommentsAndSplit(text, out bool unclosed);
        if (unclosed)
            layout.Diagnostics.Add(new ConvLine(ConvLevel.Info, null, Loc.T("閉じていないコメント(/*)があります。ファイルの終わりまでをコメントとして読みます", "There is an unclosed comment (/*). It is read as a comment up to the end of the file")));

        var first = lines.FirstOrDefault(l => l.Text.Trim().Length > 0);
        layout.FirstLine = first?.Text.Trim() ?? "";
        layout.Sequential = Regex.IsMatch(layout.FirstLine, "(逐次|順)");
        layout.Unicode = Regex.IsMatch(layout.FirstLine, "(そのまま|直接)");

        var aliases = new List<(string, string)>();
        var outputs = new List<(string, string)>();
        int i = 0;
        // ブロック（「[」から「]」まで）の外にある行。DvorakJ も読まないが、「[」を消したときなどに
        // ブロックが黙って消えないよう、続いた行ごとに 1 つ報告する（1 行目の配列の種類は除く）。
        int strayFrom = -1, strayTo = -1;
        void FlushStray()
        {
            if (strayFrom < 0) return;
            string where = strayFrom == strayTo ? Loc.T($"{strayFrom} 行目", $"Line {strayFrom}") : Loc.T($"{strayFrom}〜{strayTo} 行目", $"Lines {strayFrom}-{strayTo}");
            layout.Diagnostics.Add(new ConvLine(ConvLevel.Skipped, layout.At(strayFrom),
                Loc.T($"{where}は、ブロック(「[」の行から「]」の行まで)の外にあるため読みません。「[」や「]」が抜けていないか確かめてください",
                      $"{where} {(strayFrom == strayTo ? "is" : "are")} outside a block (from a \"[\" line to a \"]\" line), so not read. Check that no \"[\" or \"]\" is missing")));
            strayFrom = strayTo = -1;
        }
        while (i < lines.Count)
        {
            var m = Header.Match(lines[i].Text.TrimEnd(' ', '\t'));
            if (!m.Success)
            {
                if (lines[i].Text.Trim().Length > 0 && !ReferenceEquals(lines[i], first))
                {
                    if (strayFrom < 0) strayFrom = lines[i].Line;
                    strayTo = lines[i].Line;
                }
                i++;
                continue;
            }
            FlushStray();
            int end = -1;
            for (int j = i + 1; j < lines.Count; j++)
                if (lines[j].Text.Trim() == "]") { end = j; break; }
            if (end < 0)
            {
                layout.Diagnostics.Add(new ConvLine(ConvLevel.Skipped, layout.At(lines[i].Line), Loc.T("「[」に対応する「]」の行がないため、ここから後ろは読みません", "There is no \"]\" line for this \"[\", so the rest of the file is not read")));
                break;
            }
            string option = DvorakJText.TrimSpaces(m.Groups[1].Value);
            var rows = lines.Skip(i + 1).Take(end - i - 1).Select(l => new DvjRow(l.Text, l.Line)).ToList();
            int headerLine = lines[i].Line;
            i = end + 1;

            if (option is "-option" or "-option-input" || option is "-option-output")
            {
                var target = option == "-option-output" ? outputs : aliases;
                foreach (var r in rows)
                {
                    string t = r.Text.Trim();
                    if (t.Length == 0) continue;
                    var p = Pair.Match(t);
                    if (p.Success) target.Add((p.Groups[1].Value.Trim(), p.Groups[2].Value.Trim()));
                    else layout.Diagnostics.Add(new ConvLine(ConvLevel.Skipped, layout.At(r.Line), Loc.T($"{option} の行「{t}」が読めません", $"Cannot read the {option} line \"{t}\"")));
                }
                continue;
            }
            if (option == "-raw")
            {
                layout.Diagnostics.Add(new ConvLine(ConvLevel.Skipped, layout.At(headerLine), Loc.T("-raw のブロック(DvorakJ の内部の形式のまま書いた設定)は変換しません", "-raw blocks (settings written in DvorakJ's internal form) are not converted")));
                continue;
            }
            if (m.Groups[3].Value.Length > 0)
                layout.Diagnostics.Add(new ConvLine(ConvLevel.Info, layout.At(headerLine), Loc.T($"「[」のあとの数字({m.Groups[3].Value})は使いません", $"The number after \"[\" ({m.Groups[3].Value}) is not used")));

            var block = new DvjBlock
            {
                Option = option,
                FirstMode = m.Groups[2].Value.Length >= 2,
                Line = headerLine,
                Aliases = new List<(string, string)>(aliases),
                OutputReplacements = new List<(string, string)>(outputs),
            };
            block.Rows.AddRange(OrgTable(rows));
            layout.Blocks.Add(block);
        }
        FlushStray();
        return layout;
    }

    /// <summary>Emacs の orgtbl-mode の表（|---+---| の区切り線と、行の先頭の |）を、DvorakJ の形にする（DvorakJ と同じ）。</summary>
    private static IEnumerable<DvjRow> OrgTable(List<DvjRow> rows)
    {
        if (!rows.Any(r => OrgSeparator.IsMatch(r.Text.Trim()))) return rows;
        return rows.Where(r => !OrgSeparator.IsMatch(r.Text.Trim()))
                   .Select(r =>
                   {
                       string t = r.Text.TrimStart(' ', '\t');
                       return new DvjRow(t.StartsWith('|') ? t[1..] : t, r.Line);
                   });
    }

    /// <summary>ブロックのマス（空のマスは除く）。6段目より下は読まない（DvorakJ でも意味を持たない）。</summary>
    public static IEnumerable<DvjCell> Cells(DvjBlock block, bool us)
    {
        for (int r = 0; r < block.Rows.Count && r < 5; r++)
        {
            int row = r + 1;
            var pieces = block.Rows[r].Text.Split('|');
            for (int c = 0; c < pieces.Length; c++)
            {
                string item = DvorakJText.TrimSpaces(pieces[c].Replace("@@@", "|"));
                if (item.Length == 0) continue;
                if (row == 5)
                {
                    yield return new DvjCell(5, c + 1, 0, item, block.Rows[r].Line);
                    continue;
                }
                ushort sc = DvorakJKeys.Grid(row, c + 1, us);
                if (sc == 0) break;
                yield return new DvjCell(row, c + 1, sc, item, block.Rows[r].Line);
            }
        }
    }

    /// <summary>前置きを、選択肢（「,」で区切ったもの）ごとに分類する。前置きが空なら、Base が1つ。</summary>
    public static List<DvjPlane> Planes(DvjBlock block, bool sequentialFile)
    {
        var result = new List<DvjPlane>();
        string s = DvorakJText.Iterate(block.Option);
        if (s.Length == 0)
        {
            result.Add(new DvjPlane(DvjPlaneKind.Base, null, ""));
            return result;
        }
        // 別名は、後に定義したものから順に置き換え、最後に DvorakJ の組み込みの置き換えをする（DvorakJ と同じ順）。
        for (int i = block.Aliases.Count - 1; i >= 0; i--) s = DvorakJText.ReplaceAll(s, block.Aliases[i].From, block.Aliases[i].To);
        foreach (var (from, to) in new[] { ("）", ")"), ("（", "("), ("-", "_"), ("29", "zenkaku"), ("apps", "appskey") })
            s = DvorakJText.ReplaceAll(s, from, to);

        // 報告には、別名を置き換える前の書き方を出す（別名に「,」があって数が合わなければ、置き換えた後のもの）。
        var parts = s.Split(',');
        var written = DvorakJText.Iterate(block.Option).Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string alt = parts[i].Trim();
            string source = written.Length == parts.Length ? written[i].Trim() : alt;
            if (alt.Length == 0) { result.Add(new DvjPlane(DvjPlaneKind.Base, null, "") { Source = source }); continue; }
            result.Add(Classify(alt, sequentialFile, block.FirstMode) with { Source = source });
        }
        return result;
    }

    private static DvjPlane Classify(string alt, bool sequentialFile, bool firstMode)
    {
        if (alt.Any(ch => ch > 0xFF))
            return new DvjPlane(DvjPlaneKind.Error, null, alt, Loc.T($"前置き「{alt}」に、別名(-option-input)で置き換わらなかった文字があります", $"The prefix \"{alt}\" has characters not replaced by an alias (-option-input)"));
        var seq = new List<DvjKey>();
        var simul = new List<DvjKey>();
        bool paren = !sequentialFile;
        int i = 0;
        while (i < alt.Length)
        {
            char c = alt[i];
            if (c == '(') { paren = true; i++; continue; }
            if (c == ')') { i++; continue; }
            if (c == '_' || c == ' ' || c == '\t') { i++; continue; }
            bool shift = false;
            if (c == '+') { shift = true; i++; }
            int start = i;
            while (i < alt.Length && alt[i] is not ('_' or '(' or ')' or '+' or ' ' or '\t')) i++;
            string name = alt[start..i];
            if (name.StartsWith("TRUE", StringComparison.OrdinalIgnoreCase)) { shift = true; name = name[4..]; }
            if (name.Length == 0) continue;
            if (!DvorakJKeys.TryOptionKey(name, out ushort sc))
                return new DvjPlane(DvjPlaneKind.Error, null, alt, Loc.T($"前置きのキー「{name}」が分かりません", $"Unknown prefix key \"{name}\""));
            (paren ? simul : seq).Add(new DvjKey(sc, name, shift));
        }
        if (seq.Count == 0 && simul.Count == 0) return new DvjPlane(DvjPlaneKind.Base, null, alt);
        var kind = firstMode ? DvjPlaneKind.Complex
                 : seq.Count == 0 && simul.Count == 1 ? DvjPlaneKind.Simul1
                 : seq.Count == 1 && simul.Count == 0 ? DvjPlaneKind.Prefix
                 : DvjPlaneKind.Complex;
        DvjKey? key = kind == DvjPlaneKind.Simul1 ? simul[0] : kind == DvjPlaneKind.Prefix ? seq[0] : null;
        return new DvjPlane(kind, key, alt) { Seq = seq, Simul = simul, FirstMode = firstMode };
    }
}

/// <summary>DvorakJ の user/setting.ini から、変換に使う値。</summary>
internal sealed class DvjSettings
{
    public Dictionary<string, Dictionary<string, string>> Sections { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Get(string section, string key) =>
        Sections.TryGetValue(section, out var s) && s.TryGetValue(key, out var v) ? v : null;

    public bool Flag(string section, string key) => Get(section, key)?.Trim() == "1";

    public int Int(string section, string key, int fallback) =>
        int.TryParse(Get(section, key)?.Trim(), out int v) ? v : fallback;

    public static DvjSettings Parse(string text)
    {
        var s = new DvjSettings();
        Dictionary<string, string>? cur = null;
        foreach (var raw in Nodoka.NodokaText.SplitLines(text))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                string name = line[1..^1].Trim();
                if (!s.Sections.TryGetValue(name, out cur)) s.Sections[name] = cur = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                continue;
            }
            int eq = line.IndexOf('=');
            if (cur == null || eq <= 0) continue;
            cur[line[..eq].Trim()] = line[(eq + 1)..];
        }
        return s;
    }
}
