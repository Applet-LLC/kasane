using System.Text.Json;
using System.Text.RegularExpressions;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Tests;

/// <summary>
/// 設定ファイルのリファレンス（docs/CONFIG-REFERENCE.md）が、コードとずれていないか（2026-12-11）。
/// キー名の表（KeycodeTable）に名前を足したのに資料を直し忘れると、ここで落ちる。
/// </summary>
public class ConfigReferenceTests
{
    private static string Doc()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "docs", "CONFIG-REFERENCE.md");
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new FileNotFoundException("docs/CONFIG-REFERENCE.md が見つかりません");
    }

    /// <summary>資料で「`KC_A` 〜 `KC_Z`」のように範囲で書いているもの（範囲の書き方が資料にあることも確かめる）。</summary>
    private static readonly (string Range, Regex Names)[] Ranges =
    {
        ("`KC_A` 〜 `KC_Z`", new Regex(@"^KC_[A-Z]$")),
        ("`KC_1` 〜 `KC_9`、`KC_0`", new Regex(@"^KC_[0-9]$")),
        ("`KC_F1` 〜 `KC_F24`", new Regex(@"^KC_F([1-9]|1[0-9]|2[0-4])$")),
        ("`KC_KP_1`〜`KC_KP_9`、`KC_KP_0`", new Regex(@"^KC_KP_[0-9]$")),
        ("`KC_P1`〜`KC_P9`、`KC_P0`", new Regex(@"^KC_P[0-9]$")),
    };

    [Fact]
    public void EveryKeyName_IsListed()
    {
        string doc = Doc();
        foreach (var (range, _) in Ranges) Assert.Contains(range, doc);
        var missing = KeycodeTable.AllBaseKeyNames
            .Where(n => !doc.Contains($"`{n}`") && !Ranges.Any(r => r.Names.IsMatch(n)))
            .ToList();
        Assert.True(missing.Count == 0, "docs/CONFIG-REFERENCE.md の 2.3 に無いキー名: " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryKeyNameInDoc_Exists()
    {
        var known = KeycodeTable.AllBaseKeyNames.ToHashSet();
        known.UnionWith(new[] { "KC_TRNS", "KC_TRANSPARENT" });
        var unknown = Regex.Matches(Doc(), @"`(KC_[A-Z0-9_]+)`").Select(m => m.Groups[1].Value)
            .Where(n => !known.Contains(n)).Distinct().ToList();
        Assert.True(unknown.Count == 0, "docs/CONFIG-REFERENCE.md に、表に無いキー名がある: " + string.Join(", ", unknown));
    }

    private static List<string> JsonExamples() =>
        Regex.Matches(Doc(), "```json\\r?\\n(.*?)```", RegexOptions.Singleline).Select(m => m.Groups[1].Value).ToList();

    [Fact]
    public void ProjectExample_Deserializes()
    {
        string json = JsonExamples().Single(j => j.Contains("\"LayoutName\"") && !j.Contains("kasane-export"));
        var p = JsonSerializer.Deserialize<KeymapProject>(json)!;
        Assert.Equal(0xCDEC0000u, p.UniqId);
        Assert.Equal(2, p.Layers.Count);
        Assert.Equal("LSFT(KC_B)", p.Macros[0].Keys[1]);
        Assert.Equal(new List<int> { 1 }, p.KeyOverrides[0].Layers);
        foreach (var token in p.Macros[0].Keys.Concat(new[] { p.Combos[0].Output, p.TapDances[0].SingleTap, p.TapDances[0].SingleHold, p.KeyOverrides[0].Replacement }))
            Assert.True(KeycodeTable.TryResolve(token, out _), token);
    }

    [Fact]
    public void PortableExample_Parses()
    {
        string json = JsonExamples().Single(j => j.Contains("kasane-export"));
        Assert.True(PortableIO.TryParse(json, out var file, out string? error), error);
        var kb = file!.Keyboards[0];
        Assert.Equal(0xCDEC0000u, kb.UniqIdValue);
        Assert.Equal("MT(MOD_LCTL,KC_ESC)", kb.Layers![0].Keys["SC_003A"]);
        foreach (var token in kb.Layers.SelectMany(l => l.Keys.Values))
            Assert.True(KeycodeTable.TryResolve(token, out _), token);
    }
}
