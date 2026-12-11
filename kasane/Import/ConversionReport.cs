using Kasane.Model.Portable;

namespace Kasane.Import;

/// <summary>ほかのソフトの設定との変換で、1件ごとの結果の区分。</summary>
public enum ConvLevel { Converted, Approximated, Skipped, Info, Error }

/// <summary>変換元の場所（ファイル名:行）。JSON などで行が分からないときは、<see cref="Path"/> に場所を書く。</summary>
public sealed record SourceRef(string File, int Line, string? Path = null)
{
    public override string ToString() => Path != null && Line <= 0 ? $"{File}:{Path}" : $"{File}:{Line}";
}

public sealed record ConvLine(ConvLevel Level, SourceRef? Src, string Text)
{
    public override string ToString() => (Src != null ? Src + ": " : "") + Text;
}

/// <summary>変換の報告（共通部分）。</summary>
public abstract class ConversionReport
{
    public List<ConvLine> Lines { get; } = new();
    public int Count(ConvLevel level) => Lines.Count(l => l.Level == level);
    public bool HasError => Lines.Any(l => l.Level == ConvLevel.Error);
}

/// <summary>取り込みの結果: kasane の交換ファイル（<see cref="File"/>）と、変換できたもの・近似・変換できないものの報告。</summary>
public sealed class ImportConversion : ConversionReport
{
    public PortableFile File { get; init; } = new();

    public static ImportConversion Failed(string text)
    {
        var c = new ImportConversion();
        c.Lines.Add(new ConvLine(ConvLevel.Error, null, text));
        return c;
    }
}

/// <summary>書き出しの結果: ほかのソフトの設定ファイルの中身（<see cref="Text"/>）と報告。</summary>
public sealed class ExportConversion : ConversionReport
{
    public string Text { get; set; } = "";
}
