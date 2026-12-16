using System.Text;
using Kasane.Export.DvorakJ;
using Kasane.Import;
using Kasane.Keycodes;
using Kasane.Import.DvorakJ;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Tests;

// DvorakJ の同梱ファイルは GPL v2 なので、ここでは使わない。書式を確かめるための小さなファイルを、テストの中で作る。
public class DvorakJTests
{
    private sealed class MemFiles : IDvorakJFiles
    {
        public readonly Dictionary<string, byte[]> Files = new(StringComparer.OrdinalIgnoreCase);
        public MemFiles Add(string path, string text, Encoding? enc = null)
        {
            Files[path] = (enc ?? new UTF8Encoding(false)).GetBytes(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
            return this;
        }
        public byte[]? Read(string path) => Files.TryGetValue(path, out var b) ? b : null;
    }

    private static ImportConversion File1(string text, DvorakJFileKind kind = DvorakJFileKind.Auto, string path = @"C:\x\layout.txt")
    {
        var files = new MemFiles().Add(path, text);
        return DvorakJImporter.ImportFile(path, null, files, kind);
    }

    private static PortableKeyboard Kb(ImportConversion c) => c.File.Keyboards[0];
    private static Dictionary<string, string> Layer(ImportConversion c, int layer) => Kb(c).Layers![layer].Keys;
    private static List<string> Macro(ImportConversion c, string token)
    {
        int id = int.Parse(token["MACRO(".Length..^1]);
        return Kb(c).Macros!.Single(m => m.Id == id).Keys;
    }

    // ---- 読み取り ----

    [Fact]
    public void Comments_AreRemovedAndMultiLineCommentsJoinLines()
    {
        var lines = DvorakJText.StripCommentsAndSplit("a/* x\ny */b\nc /* /* nested */ */d\n", out bool unclosed);
        Assert.False(unclosed);
        Assert.Equal("ab", lines[0].Text);
        Assert.Equal(1, lines[0].Line);
        Assert.Equal("c d", lines[1].Text);
        Assert.Equal(3, lines[1].Line);
    }

    [Fact]
    public void Grid_MapsRowsAndColumnsLikeDvorakJ()
    {
        Assert.Equal((ushort)0x7D, DvorakJKeys.Grid(1, 13, us: false));
        Assert.Equal((ushort)0x2B, DvorakJKeys.Grid(1, 13, us: true));
        Assert.Equal((ushort)0x2B, DvorakJKeys.Grid(3, 12, us: false));
        Assert.Equal((ushort)0x29, DvorakJKeys.Grid(3, 12, us: true));
        Assert.Equal((ushort)0x73, DvorakJKeys.Grid(4, 11, us: false));
        Assert.Equal((ushort)0, DvorakJKeys.Grid(4, 12, us: false));
    }

    // ---- 英字配列 ----

    private const string Colemakish = """
        /* test */
        [
        1|2|3|4|5|6|7|8|9|0|-|^|\|
        q|w|f|p|g|j|l|u|y|;|@|[|
        a|r|s|t|d|h|n|e|i|o|:|]|
        z|x|c|v|b|k|m|,|.|/|\|
        ]
        """;

    [Fact]
    public void English_BasePlaneBecomesLayer0_IdentityKeysAreLeftOut()
    {
        var c = File1(Colemakish, DvorakJFileKind.English);
        Assert.False(c.HasError);
        var l0 = Layer(c, 0);
        Assert.Equal("KC_F", l0["SC_0012"]);   // e の位置 → f
        Assert.Equal("KC_SCOLON", l0["SC_0019"]); // p の位置 → ;
        Assert.Equal("KC_O", l0["SC_0027"]);   // ; の位置 → o
        Assert.False(l0.ContainsKey("SC_0010")); // q はそのまま
    }

    [Fact]
    public void English_ShiftJisFileIsDecoded()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var text = "直接入力用の配列\n" + Colemakish.Replace("/* test */", "/* テスト */");
        var files = new MemFiles().Add(@"C:\x\sjis.txt", text, Encoding.GetEncoding(932));
        var c = DvorakJImporter.ImportFile(@"C:\x\sjis.txt", null, files, DvorakJFileKind.English);
        Assert.Equal("KC_F", Layer(c, 0)["SC_0012"]);
    }

    [Fact]
    public void English_ShiftPlaneThatDiffersBecomesKeyOverride()
    {
        // JIS の Windows で、Shift+2 を @ にする（US 配列の刻印と同じ）。
        var c = File1("""
            [
            1|2|
            ]
            -shift[
            {!}|@|
            ]
            """, DvorakJFileKind.English);
        var o = Assert.Single(Kb(c).KeyOverrides!);
        Assert.Equal("MOD_LSFT", o.Mods);
        Assert.Equal("KC_2", o.Key);
        Assert.Equal("KC_LBRACKET", o.Replacement);
    }

    [Fact]
    public void English_ShiftOnModdedBaseIsReportedNotConverted()
    {
        // = は JIS では Shift+- なので、単独の出力が修飾キーつきになり、Shift の出力を別にできない。
        var c = File1("""
            [
            =|
            ]
            -shift[
            +|
            ]
            """, DvorakJFileKind.English);
        Assert.Equal("LSFT(KC_MINUS)", Layer(c, 0)["SC_0002"]);
        Assert.Empty(Kb(c).KeyOverrides!);
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("Shift"));
    }

    // ---- 日本語入力用配列 ----

    private const string Nicola = """
        同時に打鍵する配列
        [
          |  |  |  |  |  |  |  |  |  |  |  |  |
        。|か|た|こ|さ|ら|ち|く|つ|，|、|  |
        う|し|て|け|せ|は|と|き|い|ん|  |  |
        ．|ひ|す|ふ|へ|め|そ|ね|ほ|・|  |
        ]
        -muhenkan[
          |  |  |  |  |  |  |  |  |  |  |  |  |
        ぁ|え|り|ゃ|れ|ぱ|ぢ|ぐ|づ|ぴ|  |  |
        を|あ|な|ゅ|も|ば|ど|ぎ|ぽ|  |  |  |
        ぅ|ー|ろ|や|ぃ|ぷ|ぞ|ぺ|ぼ|  |  |
        {無変換}|
        ]
        -henkan[
          |  |  |  |  |  |  |  |  |  |  |  |  |
          |が|だ|ご|ざ|よ|に|る|ま|ぇ|  |  |
        ヴ|じ|で|げ|ぜ|み|お|の|ょ|っ|  |  |
          |び|ず|ぶ|べ|ぬ|ゆ|む|わ|ぉ|  |
        {変換}|
        ]
        """;

    [Fact]
    public void Japanese_ThumbShiftLayoutBecomesNicola()
    {
        var c = File1(Nicola, DvorakJFileKind.Japanese);
        Assert.False(c.HasError);
        var n = Kb(c).Nicola;
        Assert.NotNull(n);
        Assert.Equal("KC_MHEN", n!.ThumbLeft);
        Assert.Equal("KC_HENK", n.ThumbRight);
        Assert.Equal(1, n.Layer);
        Assert.Equal("romaji", n.Output);
        var a = n.Keys.Single(k => k.Key == "KC_A");
        Assert.Equal("う", a.Single);
        Assert.Equal("を", a.ThumbLeft);
        Assert.Equal("ヴ", a.ThumbRight);
        Assert.True(Kb(c).Helper!.NicolaImeLink);
    }

    private const string Tsuki = """
        順に打鍵する配列
        -option-input[
            [d] | -20
            [k] | -25
        ]
        [
        １|２|３|４|５|６|７|８|９|０|  |
        そ|こ|し|て|ょ|つ|ん|い|の|り|ち|
        は|か|  |と|た|く|う|  |゛|き|れ|
        す|け|に|な|さ|っ|る|、|。|゜|・|
        ]
        [d],[k][
          |  |  |  |  |  |  |  |  |  |  |
        ぁ|ひ|ほ|ふ|め|ぬ|え|み|や|ぇ|「|
        ぃ|を|ら|あ|よ|ま|お|も|わ|ゆ|」|
        ぅ|へ|せ|ゅ|ゃ|む|ろ|ね|ー|ぉ|  |
        ]
        """;

    private static KanaLayoutDef Kana(ImportConversion c) => Kb(c).KanaLayout ?? throw new Xunit.Sdk.XunitException("KanaLayout がありません: " + string.Join(" / ", c.Lines.Select(l => l.Text)));

    private static KanaEntryDef Entry(KanaLayoutDef d, int state, params string[] keys) =>
        d.Entries.Single(e => e.State == state && e.Keys.OrderBy(k => k).SequenceEqual(keys.OrderBy(k => k)));

    /// <summary>かな配列の打鍵の列 → 出力（状態の番号によらずに比べる）。</summary>
    private static SortedSet<string> Paths(KanaLayoutDef d)
    {
        var by = d.Entries.GroupBy(e => e.State).ToDictionary(g => g.Key, g => g.ToList());
        var r = new SortedSet<string>(StringComparer.Ordinal);
        void Walk(int state, string prefix, int depth)
        {
            if (depth > 8 || !by.TryGetValue(state, out var list)) return;
            foreach (var e in list)
            {
                string p = prefix + "[" + string.Join("+", e.Keys.OrderBy(k => k, StringComparer.Ordinal)) + "]";
                if (e.Output.Length > 0 || e.NextState == 0) r.Add(p + "=" + e.Output);
                if (e.NextState != 0) Walk(e.NextState, p, depth + 1);
            }
        }
        Walk(0, "", 0);
        return r;
    }

    /// <summary>取り込んだかな配列が、ドライバの検証（KeymapTool --dump-kana）を通ること。</summary>
    private static void AssertDriverAccepts(KanaLayoutDef d)
    {
        var blob = KanaLayoutService.BuildBlob(d, new List<string>(), new List<string>());
        Assert.NotNull(blob);
        var exe = KanaLayoutServiceTests.FindKeymapTool();
        if (exe == null || KanaLayoutServiceTests.DumpKana(exe, Array.Empty<byte>()).Output.Contains("Usage", StringComparison.OrdinalIgnoreCase)) return;
        var (code, output) = KanaLayoutServiceTests.DumpKana(exe, blob!);
        Assert.True(code == 0, output);
    }

    [Fact]
    public void Japanese_SequentialLayoutBecomesKanaLayoutWithPrefixStates()
    {
        var c = File1(Tsuki, DvorakJFileKind.Japanese);
        var k = Kana(c);
        Assert.Equal(KanaLayoutDef.ModeRelease, k.Mode);
        Assert.Equal(1, k.Layer);
        Assert.Equal("romaji", k.Output);
        Assert.Equal("そ", Entry(k, 0, "KC_Q").Output);
        Assert.Equal("{KC_1}", Entry(k, 0, "KC_1").Output);          // １ はキーで送る
        var d = Entry(k, 0, "KC_D");
        Assert.Equal("", d.Output);                                    // 前置キー自身は何も出さない
        Assert.NotEqual(0, d.NextState);
        Assert.Equal("ひ", Entry(k, d.NextState, "KC_W").Output);
        Assert.Equal("{KC_RBRACKET}", Entry(k, d.NextState, KeycodeTable.KeyToken(0x1A)).Output);   // 「 → [（JIS の [ は 0x1B のキー）
        var kk = Entry(k, 0, "KC_K");
        Assert.Equal("ひ", Entry(k, kk.NextState, "KC_W").Output);    // [d],[k] は同じ中身
        Assert.Empty(Kb(c).Macros ?? new List<MacroDef>());
        Assert.False(Kb(c).Layers!.Any(l => l.Keys.Values.Any(v => v.StartsWith("OSL("))));
        Assert.True(Kb(c).Helper!.NicolaImeLink);
        Assert.Null(Kb(c).Helper!.ImeLayers);
        // ゛ ゜ はローマ字入力では打てない
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("゛"));
        AssertDriverAccepts(k);
    }

    [Fact]
    public void Japanese_KanaOutputsStayKanaAndOtherKeysGetKeyEntries()
    {
        var c = File1("""
            順に打鍵する配列
            [
            きゃ|っか|ん|{Enter}|
            ]
            """, DvorakJFileKind.Japanese);
        var k = Kana(c);
        Assert.Equal("きゃ", Entry(k, 0, "KC_1").Output);
        Assert.Equal("っか", Entry(k, 0, "KC_2").Output);
        Assert.Equal(KanaOutput.Key(KeycodeTable.KeyToken(0x1C)), Entry(k, 0, "KC_4").Output);
        var steps = new List<(ushort, bool)>();
        Assert.True(KanaOutput.TryToSteps("{LCTL(KC_V)}か", false, steps, out _));
        Assert.Equal(new (ushort, bool)[] { (0x1D, false), (0x2F, false), (0x2F, true), (0x1D, true), (0x25, false), (0x25, true), (0x1E, false), (0x1E, true) }, steps);
        Assert.False(KanaOutput.TryToSteps("{KC_NOPE}", false, new List<(ushort, bool)>(), out string bad));
        Assert.Equal("{", bad);
    }

    // 新下駄型: 文字キーどうしの同時打鍵（同時に打鍵する配列）
    private const string Shingeta = """
        同時に打鍵する配列
        [

          |  |  |  |  |  |  |  |  |  |  |  |
        の|  |か|  |  |  |う|い|  |  |  |  |

        ]
        -25[

          |  |  |  |  |  |  |  |  |  |  |  |
        ほ|  |れ|  |  |  |  |  |  |  |  |  |

        ]
        """;

    [Fact]
    public void Japanese_CharacterChordsBecomeKanaEntries()
    {
        var c = File1(Shingeta, DvorakJFileKind.Japanese);
        var k = Kana(c);
        Assert.Equal("い", Entry(k, 0, "KC_K").Output);
        Assert.Equal("ほ", Entry(k, 0, "KC_A", "KC_K").Output);
        Assert.Equal("れ", Entry(k, 0, "KC_D", "KC_K").Output);
        Assert.Equal(0, Entry(k, 0, "KC_A", "KC_K").NextState);
        Assert.DoesNotContain(k.Keys, x => x.Release);
        Assert.Null(Kb(c).Nicola);
        AssertDriverAccepts(k);
    }

    // 薙刀式型: 離鍵キー（+）、3 キーの同時打鍵、Space との同時打鍵、Shift の面
    private const string NaginataLike = """
        順に打鍵する配列
        -option-input[
        {左濁} | +21
        {右濁} | +24
        {S}    | +shift
        ]
        [

          |  |  |  |  |  |  |  |  |  |  |  |
          |  |  |か|  |く|あ|  |  |  |  |  |

        ]
        ({左濁}[

          |  |  |  |  |  |  |  |  |  |  |  |
          |  |  |  |  |ぐ|が|  |  |  |  |  |

        ]
        ({左濁}{右濁}[

          |  |  |  |  |  |  |  |  |  |  |  |
          |  |  |  |  |  |  |ぎゃ|  |  |  |  |

        ]
        (-space[

          |  |  |  |  |  |  |  |  |  |  |  |
          |  |  |  |  |  |の|  |  |  |  |  |

        ]
        ({S}[

          |  |  |  |  |  |  |  |  |  |  |  |
          |  |  |  |  |  |ア|  |  |  |  |  |

        ]
        ({右濁}, ({S}{左濁}[

          |  |  |  |  |  |  |  |  |  |  |  |
          |  |げ|  |  |  |  |  |  |  |  |  |

        ]
        """;

    [Fact]
    public void Japanese_ReleaseKeysThreeKeyChordsAndCenterShift()
    {
        var files = new MemFiles()
            .Add(@"C:\dvj\user\setting.ini", """
                [FilePath]
                UserJapaneseLayout=.\data\lang\jpn\n.txt
                [general]
                MaximalGT_JPN=60
                [special_setting]
                proportion_of_simultaneous_keydown_events_JPN=50
                proportion_mode_JPN=0
                key_repeat_delay_JPN=800
                """)
            .Add(@"C:\dvj\data\lang\jpn\n.txt", NaginataLike);
        var c = DvorakJImporter.ImportFolder(@"C:\dvj", null, files);
        var k = Kana(c);
        Assert.Equal((60u, 50u, 800u, false), (k.TermMs, k.RatioPercent, k.RepeatDelayMs, k.AllReleaseKeys));
        Assert.True(k.Keys.Single(x => x.Key == "KC_F").Release);
        Assert.True(k.Keys.Single(x => x.Key == "KC_J").Release);
        Assert.False(k.Keys.Single(x => x.Key == "KC_H").Release);
        Assert.Equal("ぐ", Entry(k, 0, "KC_F", "KC_H").Output);
        Assert.Equal("ぎゃ", Entry(k, 0, "KC_F", "KC_J", "KC_K").Output);
        Assert.Equal("の", Entry(k, 0, KeycodeTable.KeyToken(0x39), "KC_J").Output);
        Assert.Equal(KanaOutput.Key(KeycodeTable.KeyToken(0x39)), Entry(k, 0, KeycodeTable.KeyToken(0x39)).Output);   // Space だけなら空白
        Assert.DoesNotContain(k.Keys, x => x.Key == KeycodeTable.KeyToken(0x2A));
        // Shift の面はキー置換、Shift と 2 つ以上のキーは変換しない
        Assert.Contains(Kb(c).KeyOverrides!, o => o.Mods == "MOD_LSFT" && o.Key == "KC_J");
        // 変換しないと報告するのは Shift を含む前置きだけで、同じブロックの Shift を含まない前置きは変換する
        var skipped = Assert.Single(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("-shift"));
        Assert.Contains("「({S}{左濁}」", skipped.Text);
        Assert.Contains("Shift を含まない前置きは変換します", skipped.Text);
        Assert.Equal("げ", Entry(k, 0, "KC_J", "KC_D").Output);
        AssertDriverAccepts(k);
    }

    // AZIK 型: 2 段の前置キー、前置キーの後の 5 段目
    private const string AzikLike = """
        順に打鍵する配列
        [

          |  |  |  |  |  |  |  |  |  |  |  |
        あ|  |  |  |  |  |  |  |  |  |  |  |

        ]
        -25[

          |  |  |  |  |  |  |  |  |  |  |  |
        か|  |  |  |  |  |  |  |  |  |  |  |
        かん|
        ]
        -25-15[

          |  |  |  |  |  |  |  |  |  |  |  |
        きゃ|  |  |  |  |  |  |  |  |  |  |  |

        ]
        """;

    [Fact]
    public void Japanese_MultiStepPrefixesBecomeStates()
    {
        var c = File1(AzikLike, DvorakJFileKind.Japanese);
        var k = Kana(c);
        var kk = Entry(k, 0, "KC_K");
        Assert.NotEqual(0, kk.NextState);
        Assert.Equal("か", Entry(k, kk.NextState, "KC_A").Output);
        Assert.Equal("かん", Entry(k, kk.NextState, "KC_Z").Output);
        var ky = Entry(k, kk.NextState, "KC_Y");
        Assert.NotEqual(0, ky.NextState);
        Assert.Equal("きゃ", Entry(k, ky.NextState, "KC_A").Output);
        Assert.Equal("{KC_Y}", Entry(k, 0, "KC_Y").Output);   // 単独の項目が無いキーは、そのキーの通常の出力
        AssertDriverAccepts(k);
    }

    [Fact]
    public void Japanese_ManyEntriesDoNotHitTheMacroLimit()
    {
        var sb = new StringBuilder("順に打鍵する配列\n");
        string kana = "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをがぎぐげござじずぜぞだぢづでどばびぶべぼぱぴぷぺぽ";
        int n = 0;
        foreach (var prefix in new[] { "-10", "-11", "-12", "-13", "-14", "-15", "-16", "-17", "-18", "-19", "-1A", "-1B" })
        {
            sb.Append(prefix).Append("[\n\n");
            for (int col = 0; col < 12; col++, n++) sb.Append(kana[n % kana.Length]).Append(kana[n / kana.Length]).Append('|');
            sb.Append("\n]\n");
        }
        var c = File1(sb.ToString(), DvorakJFileKind.Japanese);
        var k = Kana(c);
        Assert.Equal(12 * 12 + 12, k.Entries.Count);   // 前置キー 12 個 × 12 マス ＋ 前置キー 12 個
        Assert.DoesNotContain(c.Lines, l => l.Level == ConvLevel.Skipped);
        AssertDriverAccepts(k);
    }

    [Fact]
    public void Japanese_ChordsOfFourOrMoreKeysAreReported()
    {
        var c = File1("""
            同時に打鍵する配列
            [

              |  |  |  |  |  |  |  |  |  |  |  |
            の|  |  |  |  |  |  |  |  |  |  |  |
            ]
            -10-11-12[

              |  |  |  |  |  |  |  |  |  |  |  |
              |ほ|  |  |  |  |  |  |  |  |  |  |
            ]
            """, DvorakJFileKind.Japanese);
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("4つ以上"));
        Assert.Equal("の", Entry(Kana(c), 0, "KC_A").Output);
    }

    [Fact]
    public void Export_KanaLayoutRoundTrips()
    {
        foreach (var (text, simultaneous) in new[] { (Shingeta, true), (NaginataLike, true), (AzikLike, false), (Tsuki, false) })
        {
            var c = File1(text, DvorakJFileKind.Japanese);
            var (e, again) = RoundTrip(c);
            var a = Kana(c);
            var b = Kana(again);
            var pa = Paths(a);
            var pb = Paths(b);
            // 同時に打鍵する配列では、表に無いキーのマスにレイヤーの出力を書く（DvorakJ は空のマスで何も出さないため）。増えるのはそれだけ。
            if (simultaneous) Assert.Subset(pb, pa);
            else Assert.Equal(pa, pb);
            Assert.Equal(a.Keys.Where(k => k.Release).Select(k => k.Key).OrderBy(x => x), b.Keys.Where(k => k.Release).Select(k => k.Key).OrderBy(x => x));
            var jp = e.Files.Single(f => f.RelativePath.StartsWith(DvorakJExporter.JapaneseFolder)).Text;
            Assert.StartsWith(simultaneous ? "同時に打鍵する配列\n" : "順に打鍵する配列\n", jp);
            Assert.True(Kb(again).Helper!.NicolaImeLink);
        }
    }

    [Fact]
    public void Export_KanaLayoutWritesSettingsAndMergesSameBlocks()
    {
        var c = File1(Tsuki, DvorakJFileKind.Japanese);
        var e = DvorakJExporter.Export(Kb(c), new DvorakJExportOptions { Name = "t" });
        var jp = e.Files.Single(f => f.RelativePath.StartsWith(DvorakJExporter.JapaneseFolder)).Text;
        Assert.Contains("\n-20,-25[\n", jp);
        Assert.Contains(e.Ini, v => v.Section == "special_setting" && v.Key == "proportion_of_simultaneous_keydown_events_JPN" && v.Value == "100");
        Assert.Contains(e.Ini, v => v.Key == "MaximalGT_JPN" && v.Value == "40");

        var n = File1(NaginataLike, DvorakJFileKind.Japanese);
        var jn = DvorakJExporter.Export(Kb(n), new DvorakJExportOptions { Name = "n" }).Files.Single(f => f.RelativePath.StartsWith(DvorakJExporter.JapaneseFolder)).Text;
        // 前置キーが無いので「同時に打鍵する配列」。同時に打つキーに「(」は付けない。離鍵キーには + を付ける。
        Assert.StartsWith("同時に打鍵する配列\n", jn);
        Assert.Contains("\n+21[\n", jn);
        Assert.Contains("\n+21+24[\n", jn);
        Assert.Contains("\n-space[\n", jn);
        Assert.Contains("\n-shift[\n", jn);
    }

    [Fact]
    public void KanaText_RoundTripsAndKeepsSettingsAfterEditing()
    {
        var k = Kana(File1(AzikLike, DvorakJFileKind.Japanese));
        k.TermMs = 77;
        k.Name = "AZIK";
        var lines = new List<ConvLine>();
        string text = DvorakJExporter.KanaLayoutText(k, false, lines);
        Assert.StartsWith("順に打鍵する配列\n", text);
        Assert.DoesNotContain("1|2|3", text);   // 表に無いキーのマスは埋めない

        var (same, report) = DvorakJImporter.ImportKanaText(text, k, false);
        Assert.False(report.HasError);
        Assert.DoesNotContain(report.Lines, l => l.Level == ConvLevel.Skipped);   // 書き出したテキストに、ブロックの外の行は無い
        Assert.Equal(Paths(k), Paths(same!));
        Assert.Equal((77u, "AZIK", 1), (same!.TermMs, same.Name, same.Layer));

        var (edited, _) = DvorakJImporter.ImportKanaText(text.Replace("\nか|", "\nこ|"), k, false);
        var kk = Entry(edited!, 0, "KC_K");
        Assert.Equal("こ", Entry(edited!, kk.NextState, "KC_A").Output);

        // 親指シフト型のテキストでも、NICOLA にはせず、かな配列にする
        var (thumb, r2) = DvorakJImporter.ImportKanaText(Nicola, k, false);
        Assert.NotNull(thumb);
        Assert.Null(r2.File.Keyboards[0].Nicola);
        Assert.Equal("を", Entry(thumb!, 0, "KC_A", "KC_MHEN").Output);

        // 画面の一覧: 前置キーの後ろに、その状態の項目が並ぶ
        var rows = KanaLayoutService.ListRows(k);
        int at = rows.FindIndex(r => r.Before == "" && r.Chord == "K");
        Assert.True(at >= 0);
        Assert.Contains(rows.Skip(at + 1), r => r.Before == "K" && r.Chord == "A" && r.Output == "か");
        Assert.Contains(rows, r => r.Before == "K → Y" && r.Chord == "A" && r.Output == "きゃ");

        var (none, r3) = DvorakJImporter.ImportKanaText("順に打鍵する配列\n", k, false);
        Assert.Null(none);
        Assert.True(r3.HasError);

        // 「[」を 1 つ消すと、そのブロックはブロックの外の行になる。黙って消えないよう、行の範囲を報告する
        int open = text.IndexOf("[\n", StringComparison.Ordinal);
        var (lost, r4) = DvorakJImporter.ImportKanaText(text.Remove(open, 1), k, false);
        Assert.NotNull(lost);
        Assert.Contains(r4.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("ブロック(「[」の行から「]」の行まで)の外"));
    }

    [Fact]
    public void LayoutText_NicolaStaysNicolaAndBecomesKanaWhenNotThumbShift()
    {
        var n = NicolaService.CreateStandard();
        n.SimulTermMs = 88;
        n.Layer = 2;
        n.OnEnter = "KC_LANG1";
        var lines = new List<ConvLine>();
        string text = DvorakJExporter.NicolaText(n, false, lines);
        Assert.DoesNotContain(lines, l => l.Level is ConvLevel.Error or ConvLevel.Skipped);   // 有効のときのキーは、読み直すときに写すので知らせない
        Assert.StartsWith("同時に打鍵する配列\n", text);

        // そのまま読み直すと NICOLA のまま。テキストに無い設定は、今の NICOLA から写す
        var same = DvorakJImporter.ImportLayoutText(text, n, null, false);
        Assert.False(same.Report.HasError);
        Assert.DoesNotContain(same.Report.Lines, l => l.Level == ConvLevel.Skipped);
        Assert.False(same.KindChanged);
        Assert.Null(same.Kana);
        Assert.NotNull(same.Nicola);
        Assert.Equal((88u, 2, "KC_LANG1", n.ThumbLeft, n.ThumbRight), (same.Nicola!.SimulTermMs, same.Nicola.Layer, same.Nicola.OnEnter, same.Nicola.ThumbLeft, same.Nicola.ThumbRight));
        foreach (var k in n.Keys)
        {
            static ushort Sc(string key) => KeycodeTable.TryResolveBaseKey(key, out var sc) ? sc : (ushort)0;
            var back = same.Nicola.Keys.Single(b => Sc(b.Key) == Sc(k.Key));   // KC_LBRC と KC_LBRACKET のように、名前は別名になることがある
            Assert.Equal((k.Single, k.ThumbLeft, k.ThumbRight), (back.Single, back.ThumbLeft, back.ThumbRight));
        }
        Assert.Null(same.Report.File.Keyboards[0].Helper?.NicolaImeLink);   // IME 連動には触れない

        // 親指シフトの形でないテキスト: かな配列にして、種類が変わったと知らせる（出力の形式・レイヤーは写す）
        var kana = DvorakJImporter.ImportLayoutText(AzikLike, n, null, false);
        Assert.True(kana.KindChanged);
        Assert.Null(kana.Nicola);
        Assert.NotNull(kana.Kana);
        Assert.Equal((2, "KC_LANG1"), (kana.Kana!.Layer, kana.Kana.OnEnter));
        Assert.Contains(kana.Report.Lines, l => l.Level == ConvLevel.Info && l.Text.Contains("NICOLA(親指シフト)の形ではない"));

        // 同時に打鍵する配列のまま、文字キーとの同時打鍵のブロック（-25[）を足すと、かな配列にする（NICOLA にするとブロックが消えるため）
        var withChar = DvorakJImporter.ImportLayoutText(text.TrimEnd('\n') + "\n-25[\n\nあ\n\n\n]\n", n, null, false);
        Assert.True(withChar.KindChanged);
        Assert.Null(withChar.Nicola);
        Assert.NotNull(withChar.Kana);
        Assert.DoesNotContain(withChar.Report.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("-25"));
        Assert.Contains(withChar.Kana!.Entries, e => e.Output == "あ");

        // 今の配列がかな配列なら、親指シフト型のテキストでもかな配列のまま
        var k2 = DvorakJImporter.ImportLayoutText(Nicola, null, kana.Kana, false);
        Assert.False(k2.KindChanged);
        Assert.Null(k2.Nicola);
        Assert.NotNull(k2.Kana);

        var none = DvorakJImporter.ImportLayoutText("同時打鍵する配列\n", n, null, false);
        Assert.Null(none.Nicola);
        Assert.Null(none.Kana);
        Assert.True(none.Report.HasError);
    }

    [Fact]
    public void KanaQuickImport_ReplacesTheLayoutAddsShiftOverridesAndOnlySetsTheImeLink()
    {
        var c = File1(NaginataLike, DvorakJFileKind.Japanese);
        var ten = LayoutFixture.TenKey;
        var p = ProjectService.CreateDefault(1, null, ten, true);
        p.Nicola = NicolaService.CreateStandard();
        p.Macros.Add(new MacroDef { Id = 0, Keys = { "KC_A" } });
        p.KeyOverrides.Add(new KeyOverrideDef { Id = 0, Mods = "MOD_LCTL", Key = "KC_H", Replacement = "KC_BSPC" });
        p.KeyOverrides.Add(new KeyOverrideDef { Id = 1, Mods = "MOD_LSFT", Key = "KC_J", Replacement = "KC_X", Layers = new List<int> { 1 } });
        var layer0 = p.Layers[0].ToList();
        var helper = new HelperConfig { ImeLayers = new ImeLayerLink { Layers = new List<int> { 2 } } };

        var res = PortableImporter.ImportKanaLayout(Kb(c), p, ten, helper);

        Assert.False(res.Report.HasErrors);
        // かな配列は置き換え（NICOLA は消える）
        Assert.Null(p.Nicola);
        Assert.NotNull(p.KanaLayout);
        // レイヤーの割り当て・今のマクロ・Shift 以外のキー置換は、そのまま
        Assert.Equal(layer0, p.Layers[0]);
        Assert.Contains(p.Macros, m => m.Id == 0 && m.Keys.SequenceEqual(new[] { "KC_A" }));
        Assert.Contains(p.KeyOverrides, o => o.Mods == "MOD_LCTL" && o.Key == "KC_H");
        // 同じキーの Shift のキー置換は、読み込んだ方になる。効くレイヤー 1 が無かったので、空のレイヤーを足す
        var j = Assert.Single(p.KeyOverrides, o => o.Mods == "MOD_LSFT" && o.Key == "KC_J");
        Assert.NotEqual("KC_X", j.Replacement);
        Assert.Equal(new List<int> { 1 }, j.Layers);
        Assert.True(p.Layers.Count >= 2);
        if (j.Replacement.StartsWith("MACRO(")) Assert.Contains(p.Macros, m => $"MACRO({m.Id})" == j.Replacement && m.Id != 0);
        // ヘルパー設定は、IME 連動の値だけ（ほかは今のまま）
        Assert.True(res.Helper!.NicolaImeLink);
        Assert.Equal(new List<int> { 2 }, res.Helper.ImeLayers!.Layers);

        // かな配列の無いファイルは、取り込まない
        var none = PortableImporter.ImportKanaLayout(new PortableKeyboard(), ProjectService.CreateDefault(1, null, ten, true), ten, null);
        Assert.True(none.Report.HasErrors);
    }

    [Theory]
    [InlineData(KanaChoice.Unchanged, true)]
    [InlineData(KanaChoice.Use, true)]
    [InlineData(KanaChoice.Clear, true)]
    [InlineData(KanaChoice.Unchanged, false)]
    [InlineData(KanaChoice.Use, false)]
    [InlineData(KanaChoice.Clear, false)]
    public void SettingsKanaChoice_PutsOnlyOneLayoutIntoTheProject(KanaChoice choice, bool nicola)
    {
        var p = new KeymapProject { Nicola = NicolaService.CreateStandard(), KanaLayout = new KanaLayoutDef(), ClearNicola = true };
        var n = nicola ? NicolaService.CreateStandard() : null;
        var k = nicola ? null : new KanaLayoutDef { Name = "x" };
        KanaLayoutService.ApplyChoice(p, choice, n, k);
        Assert.Equal(choice == KanaChoice.Clear, p.ClearNicola);
        Assert.Same(choice == KanaChoice.Use ? n : null, p.Nicola);
        Assert.Same(choice == KanaChoice.Use ? k : null, p.KanaLayout);
    }

    // ---- 無変換・変換、ショートカットキー ----

    [Fact]
    public void MuhenkanFile_BecomesLayerTapWithHoldLayer()
    {
        var c = File1("""
            -muhenkan[

              |  |  |  |  |  |    |{↑}|    |  |
              |  |  |  |  |  |{←}|{↓}|{→}|  |

            ]
            """, DvorakJFileKind.MuhenkanHenkan);
        var l0 = Layer(c, 0);
        Assert.StartsWith("LT(", l0["SC_007B"]);
        int m = int.Parse(l0["SC_007B"][3..l0["SC_007B"].IndexOf(',')]);
        var lm = Layer(c, m);
        Assert.Equal("KC_UP", lm["SC_0017"]);
        Assert.Equal("KC_LEFT", lm["SC_0024"]);
    }

    [Fact]
    public void Shortcuts_BecomeKeyOverridesAndAppRules()
    {
        var c = File1("""
            [
                {Win}{Alt} d | {Left}
                {Win}{Alt}{Ctrl}{Shift} ; | Test1
                {Win}{Alt}{Ctrl}{Shift} r | {reload}
            ]
            [ MozillaUIWindowClass
                {Win}{Alt} f  o            | FireFox{!}
                {Win}{Alt} s | <ab 2>
            ]
            """, DvorakJFileKind.ShortcutKey);
        var o = Kb(c).KeyOverrides!;
        var left = o.Single(x => x.Key == "KC_D");
        Assert.Equal("MOD_LALT|MOD_LGUI", left.Mods);
        Assert.Equal("KC_LEFT", left.Replacement);
        var test1 = o.Single(x => x.Key == "KC_SCOLON");
        Assert.Equal(new[] { "LSFT(KC_T)", "KC_E", "KC_S", "KC_T", "KC_1" }, Macro(c, test1.Replacement));
        var app = o.Single(x => x.Key == "KC_S");
        Assert.Single(app.Layers!);
        var rule = Assert.Single(Kb(c).Helper!.AppLayerRules);
        Assert.Equal("MozillaUIWindowClass", rule.Match.Class);
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("{reload}"));
        Assert.Contains(c.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("2打"));
    }

    // ---- フォルダ一式 ----

    [Fact]
    public void Folder_ReadsSettingIniAndReferencedFiles()
    {
        var files = new MemFiles()
            .Add(@"C:\dvj\user\setting.ini", """
                [FilePath]
                UserEnglishLayout=.\data\lang\eng\c.txt
                UserJapaneseLayout=.\data\lang\jpn\t.txt
                [key]
                is_SandS=1
                is_US_keyboard=0
                Is_kana_typing_mode=0
                key_4_en_number=23
                key_10_jp_number=5
                [general]
                MaximalGT_JPN=60
                """)
            .Add(@"C:\dvj\data\lang\eng\c.txt", Colemakish)
            .Add(@"C:\dvj\data\lang\jpn\t.txt", Tsuki);
        Assert.Equal(@"C:\dvj", DvorakJImporter.FindRoot(@"C:\dvj\data\lang\jpn\t.txt", files));
        var c = DvorakJImporter.ImportFolder(@"C:\dvj", null, files);
        Assert.False(c.HasError);
        var l0 = Layer(c, 0);
        Assert.Equal("KC_F", l0["SC_0012"]);
        Assert.Equal("MT(MOD_LSFT,KC_SPACE)", l0["SC_0039"]);
        Assert.Equal("KC_BSPACE", l0["SC_003A"]);           // Caps Lock → Back Space
        Assert.StartsWith("HLP(", Layer(c, 1)["SC_007B"]);   // 日本語入力時の無変換 → 直接入力にする
        Assert.NotEqual(0, Entry(Kana(c), 0, "KC_D").NextState);
        Assert.Equal(60u, Kana(c).TermMs);
    }

    // ---- エクスポートと往復 ----

    /// <summary>書き出したファイルと setting.ini を、もう一度フォルダとして取り込む。</summary>
    private static (DvorakJExport Export, ImportConversion Again) RoundTrip(ImportConversion c, bool us = false)
    {
        var e = DvorakJExporter.Export(Kb(c), new DvorakJExportOptions { Us = us, Name = "t" });
        Assert.False(e.Conversion.HasError);
        var files = new MemFiles();
        foreach (var f in e.Files) files.Add(@"C:\rt\" + f.RelativePath, f.Text);
        files.Add(@"C:\rt\user\setting.ini", DvorakJFolder.ApplyIni("", e.Ini));
        var again = DvorakJImporter.ImportFolder(@"C:\rt", null, files);
        Assert.False(again.HasError);
        return (e, again);
    }

    /// <summary>レイヤーの割り当てを、比べられる形にする（マクロは中身、レイヤー番号は伏せる、レイヤー0 の素通しは除く）。</summary>
    private static Dictionary<string, string> View(ImportConversion c, int layer)
    {
        var kb = Kb(c);
        var r = new Dictionary<string, string>();
        var l = kb.Layers!.SingleOrDefault(x => x.Index == layer);
        if (l == null) return r;
        foreach (var (k, v) in l.Keys)
        {
            string t = v;
            if (t.StartsWith("MACRO(")) t = "M[" + string.Join(",", Macro(c, t)) + "]";
            else if (t.StartsWith("OSL(")) t = "OSL";
            else if (t.StartsWith("LT(")) t = "LT" + t[t.IndexOf(',')..];
            else if (KeycodeTable.TryResolve(t, out var a)) t = KeycodeTable.ToToken(a);
            if (layer == 0 && KeycodeTable.TryResolveBaseKey(k, out ushort sc) && t == KeycodeTable.KeyToken(sc)) continue;
            r[k] = t;
        }
        return r;
    }

    private static int LayerOf(string token) => int.Parse(token[(token.IndexOf('(') + 1)..token.IndexOfAny(new[] { ',', ')' })]);

    [Fact]
    public void Export_EnglishWritesFullGridsAndShiftOverrides()
    {
        var c = File1("""
            [
            1|2|
            ]
            -shift[
            {!}|@|
            ]
            """, DvorakJFileKind.English);
        var (e, again) = RoundTrip(c);
        var eng = e.Files.Single(f => f.RelativePath.StartsWith(DvorakJExporter.EnglishFolder)).Text;
        Assert.StartsWith("同時に打鍵する配列\n", eng);
        Assert.Contains("1|2|3|4|5|6|7|8|9|0|-|{^}|\\\n", eng);
        Assert.Contains("{!}|@|{#}|", eng);   // Shift+2 は @（キー置換）。ほかは JIS の刻印のまま
        var o = Assert.Single(Kb(again).KeyOverrides!);
        Assert.Equal(("MOD_LSFT", "KC_2", "KC_LBRACKET"), (o.Mods, o.Key, o.Replacement));
        Assert.Contains(e.Ini, v => v.Key == "UserEnglishLayout" && v.Value == @".\data\lang\eng\kasane\t.txt");
    }

    [Fact]
    public void Export_FolderRoundTripKeepsLayersPrefixesAndSettings()
    {
        var files = new MemFiles()
            .Add(@"C:\dvj\user\setting.ini", """
                [FilePath]
                UserEnglishLayout=.\data\lang\eng\c.txt
                UserJapaneseLayout=.\data\lang\jpn\t.txt
                [key]
                is_SandS=1
                key_4_en_number=23
                key_10_jp_number=5
                """)
            .Add(@"C:\dvj\data\lang\eng\c.txt", Colemakish)
            .Add(@"C:\dvj\data\lang\jpn\t.txt", Tsuki);
        var c = DvorakJImporter.ImportFolder(@"C:\dvj", null, files);
        var (e, again) = RoundTrip(c);

        Assert.Equal(View(c, 0), View(again, 0));
        // 日本語のレイヤーで透過だったキーは、レイヤー0 の出力を書き出すので、元のレイヤー1 にあったキーだけを比べる。
        var v1 = View(c, 1);
        Assert.Equal(v1, View(again, 1).Where(kv => v1.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));
        Assert.Equal(Paths(Kana(c)), Paths(Kana(again)));
        Assert.Contains("\n-20,-25[\n", e.Files.Single(f => f.RelativePath.StartsWith(DvorakJExporter.JapaneseFolder)).Text);
        Assert.Contains(e.Ini, v => v.Key == "is_SandS" && v.Value == "1");
        Assert.Contains(e.Ini, v => v.Key == "key_4_en_number" && v.Value == "23");
        Assert.Contains(e.Ini, v => v.Key == "key_10_jp_number" && v.Value == "5");
        Assert.True(Kb(again).Helper!.NicolaImeLink);
    }

    [Fact]
    public void Export_NicolaRoundTrip()
    {
        var c = File1(Nicola, DvorakJFileKind.Japanese);
        var (e, again) = RoundTrip(c);
        var a = Kb(c).Nicola!;
        var b = Kb(again).Nicola!;
        Assert.Equal((a.ThumbLeft, a.ThumbRight, a.ThumbLeftTap, a.ThumbRightTap), (b.ThumbLeft, b.ThumbRight, b.ThumbLeftTap, b.ThumbRightTap));
        string Keys(Kasane.Model.NicolaDef n) => string.Join(";", n.Keys.OrderBy(k => k.Key).Select(k => $"{k.Key}={k.Single}/{k.ThumbLeft}/{k.ThumbRight}"));
        Assert.Equal(Keys(a), Keys(b));
        Assert.Contains(e.Ini, v => v.Key == "Is_kana_typing_mode" && v.Value == "0");
        var jp = e.Files.Single(f => f.RelativePath.StartsWith(DvorakJExporter.JapaneseFolder)).Text;
        Assert.Contains("\n-muhenkan[\n", jp);
        Assert.Contains("\n{無変換}\n]", jp);
        // NICOLA に無いキー（数字の段など）は、空のマスにしない。DvorakJ は同時に打鍵する配列の空のマスでは何も出さない。
        Assert.Contains("\n[\n1|2|3|4|5|6|7|8|9|0|-|{^}|\\\n。|", jp);
        Assert.Contains("|ん|:|]\n", jp);
    }

    [Fact]
    public void Export_MuhenkanLayerAndShortcutsRoundTrip()
    {
        var m = File1("""
            -muhenkan[

              |  |  |  |  |  |    |{↑}|    |  |
              |  |  |  |  |  |{←}|{↓}|{→}|  |

            ]
            """, DvorakJFileKind.MuhenkanHenkan);
        var (e, again) = RoundTrip(m);
        Assert.Contains(e.Ini, v => v.Key == "is_Muhenkan_Henkan" && v.Value == "1");
        string lt = Layer(again, 0)["SC_007B"];
        Assert.Equal("KC_UP", Layer(again, LayerOf(lt))["SC_0017"]);
        Assert.Equal("KC_LEFT", Layer(again, LayerOf(lt))["SC_0024"]);

        var s = File1("""
            [
                {Win}{Alt} d | {Left}
                {Ctrl} h | {BS}
            ]
            [ MozillaUIWindowClass
                {Win}{Alt} s | ab
            ]
            """, DvorakJFileKind.ShortcutKey);
        var (e2, again2) = RoundTrip(s);
        var text = e2.Files.Single(f => f.RelativePath.StartsWith(DvorakJExporter.ShortcutFolder)).Text;
        Assert.Contains("{Win}{Alt} d | {Left}", text);
        Assert.Contains("{Ctrl} h | {BS}", text);
        Assert.Contains("[ MozillaUIWindowClass\n    {Win}{Alt} s | ab\n]", text);
        string O(ImportConversion x) => string.Join(";", Kb(x).KeyOverrides!.Select(o => $"{o.Mods}+{o.Key}>{(o.Replacement.StartsWith("MACRO(") ? string.Join(",", Macro(x, o.Replacement)) : o.Replacement)}@{o.Layers?.Count ?? 0}").OrderBy(z => z));
        Assert.Equal(O(s), O(again2));
        Assert.Equal("MozillaUIWindowClass", Assert.Single(Kb(again2).Helper!.AppLayerRules).Match.Class);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Export_KeyReplacementIsWrittenForBothInputModes(bool imeLayer)
    {
        // kasane のレイヤー0 の割り当ては、IME の状態によらず効く。日本語入力用のレイヤーが無いときも、そのレイヤーで透過のときも、
        // 日本語入力時の値を直接入力時と同じにする。
        var kb = new PortableKeyboard
        {
            LayoutName = "jp109",
            Layers = new()
            {
                new PortableLayer { Index = 0, Keys = new() { ["SC_003A"] = "KC_BSPACE" } },
                new PortableLayer { Index = 1, Keys = new() { ["SC_0010"] = "KC_A" } },
            },
            Helper = imeLayer ? new Kasane.Model.HelperConfig { ImeLayers = new Kasane.Model.ImeLayerLink { Layers = { 1 } } } : null,
        };
        var e = DvorakJExporter.Export(kb, new DvorakJExportOptions());
        Assert.Contains(e.Ini, v => v.Key == "key_4_en_number" && v.Value == "23");
        Assert.Contains(e.Ini, v => v.Key == "key_4_jp_number" && v.Value == "23");
    }

    [Fact]
    public void Export_ReportsWhatCannotBeWritten()
    {
        var kb = new PortableKeyboard
        {
            Layers = new List<PortableLayer>
            {
                new() { Index = 0, Keys = new() { ["SC_001E"] = "MT(MOD_LCTL,KC_A)", ["SC_003A"] = "KC_LCTRL" } },
                new() { Index = 3, Keys = new() { ["SC_0010"] = "KC_1" } },
            },
            Combos = new List<PortableCombo> { new() { Id = 0, Key1 = "KC_J", Key2 = "KC_K", Output = "KC_ESC" } },
        };
        var e = DvorakJExporter.Export(kb, new DvorakJExportOptions());
        Assert.Contains(e.Conversion.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("MT(MOD_LCTL,KC_A)"));
        Assert.Contains(e.Conversion.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("KC_LCTRL"));
        Assert.Contains(e.Conversion.Lines, l => l.Level == ConvLevel.Skipped && l.Text.Contains("レイヤー3") || l.Text.Contains("Layer 3"));
        Assert.Contains(e.Conversion.Lines, l => l.Level == ConvLevel.Skipped && (l.Text.Contains("コンボ") || l.Text.Contains("Combos")));
        Assert.Contains(e.Ini, v => v.Key == "nJapaneseLayoutMode" && v.Value == "1");
    }

    [Fact]
    public void ApplyIni_ReplacesExistingKeysAndKeepsTheRest()
    {
        string ini = "[FilePath]\r\nUserEnglishLayout=.\\old.txt\r\nhistory=x\r\n\r\n[key]\r\nis_SandS=0\r\nother=1\r\n";
        string r = DvorakJFolder.ApplyIni(ini, new[]
        {
            new DvorakJIniValue("FilePath", "UserEnglishLayout", @".\new.txt"),
            new DvorakJIniValue("FilePath", "UserJapaneseLayout", @".\jp.txt"),
            new DvorakJIniValue("key", "is_SandS", "1"),
            new DvorakJIniValue("general", "MaximalGT_JPN", "60"),
        });
        Assert.Equal("[FilePath]\r\nUserEnglishLayout=.\\new.txt\r\nhistory=x\r\nUserJapaneseLayout=.\\jp.txt\r\n\r\n[key]\r\nis_SandS=1\r\nother=1\r\n[general]\r\nMaximalGT_JPN=60\r\n", r);
    }

    [Fact]
    public void Save_WritesLayoutFilesAsUtf8WithBomAndCrlf()
    {
        string root = Path.Combine(Path.GetTempPath(), "kasane-dvj-" + Guid.NewGuid().ToString("N"));
        try
        {
            var export = new DvorakJExport();
            export.Files.Add(new DvorakJFile(@"data\lang\jpn\kasane\k.txt", "順に打鍵する配列\n[\nka|\n]\n"));
            export.Ini.Add(new DvorakJIniValue("key", "is_SandS", "1"));
            DvorakJFolder.Save(export, root, out var backup);
            Assert.Null(backup);
            byte[] b = File.ReadAllBytes(Path.Combine(root, @"data\lang\jpn\kasane\k.txt"));
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, b[..3]);
            Assert.Equal("順に打鍵する配列\r\n[\r\nka|\r\n]\r\n", new UTF8Encoding(false).GetString(b, 3, b.Length - 3));
            byte[] ini = File.ReadAllBytes(Path.Combine(root, DvorakJFolder.ValuesFileName));
            Assert.Equal(new byte[] { 0xFF, 0xFE }, ini[..2]);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
