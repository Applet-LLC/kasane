using System.Text.RegularExpressions;
using Kasane.Import.Qmk;

namespace Kasane.Tests;

/// <summary>
/// docs/QMK-KEYCODES.md の表（GENERATED の印の間）が、QmkKeycodes.cs の表から作ったものと一致していること。
/// 直すときは、環境変数 KASANE_UPDATE_DOCS=1 を付けてこの試験を実行する（tools/Update-QmkKeycodeDoc.ps1）。人が書いた部分には触れない。
/// </summary>
public class QmkKeycodeDocTests
{
    private static string DocPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string p = Path.Combine(dir.FullName, "docs", "QMK-KEYCODES.md");
            if (File.Exists(p)) return p;
        }
        throw new FileNotFoundException("docs/QMK-KEYCODES.md");
    }

    private static Regex Block(string name) =>
        new($@"(?<begin><!-- BEGIN GENERATED: {Regex.Escape(name)} -->)\r?\n(?<body>.*?)(?<end><!-- END GENERATED: {Regex.Escape(name)} -->)", RegexOptions.Singleline);

    [Fact]
    public void GeneratedTables_MatchTheCode()
    {
        string path = DocPath();
        string text = File.ReadAllText(path);
        bool update = Environment.GetEnvironmentVariable("KASANE_UPDATE_DOCS") == "1";
        var stale = new List<string>();

        foreach (string section in QmkKeycodeDoc.Sections)
        {
            var re = Block(section);
            var m = re.Match(text);
            Assert.True(m.Success, $"docs/QMK-KEYCODES.md に、GENERATED: {section} の印がありません");
            string expected = QmkKeycodeDoc.Generate(section).Replace("\r\n", "\n");
            string actual = m.Groups["body"].Value.Replace("\r\n", "\n");
            if (actual == expected) continue;
            if (update) text = re.Replace(text, mm => mm.Groups["begin"].Value + "\n" + expected + mm.Groups["end"].Value, 1);
            else stale.Add(section);
        }
        if (update) File.WriteAllText(path, text, new System.Text.UTF8Encoding(false));
        Assert.True(stale.Count == 0,
            $"docs/QMK-KEYCODES.md の表が、QmkKeycodes.cs と違います({string.Join(", ", stale)})。pwsh tools/Update-QmkKeycodeDoc.ps1 で生成し直してください");
    }

    [Fact]
    public void Doc_HasTheHumanSections()
    {
        string text = File.ReadAllText(DocPath());
        foreach (string heading in new[] { "## 1. はじめに", "## 5. 機能ごとの対応", "## 6. 意味がずれるもの", "## 7. 未対応の一覧", "## 9. 変更履歴" })
            Assert.Contains(heading, text);
    }
}
