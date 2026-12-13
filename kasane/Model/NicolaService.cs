using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Kasane.Interop;
using Kasane.Keycodes;

namespace Kasane.Model;

/// <summary>
/// NICOLAの設定の読み書き（nicola.json）と、ドライバへ送る表の組み立て。表は、NICOLA を押下式のかな配列に
/// 変えてから作る（<see cref="ToKanaLayout"/>、<see cref="KanaLayoutService"/>）。検証の内容と表の中身は、
/// CLI の --set-nicola（driver/KeymapTool/NicolaTables.cpp で旧形式を作り、KanaCoreFromNicola で変える）と同じにする。
/// </summary>
public static class NicolaService
{
    /// <summary>NICOLA規格書の配列（samples/nicola.json と同じ）。[単独, 同じ側の親指, 反対側の親指]。</summary>
    private static readonly (string Key, string Single, string Same, string Cross)[] StandardLeft =
    {
        ("KC_Q", "。", "ぁ", ""), ("KC_W", "か", "え", "が"), ("KC_E", "た", "り", "だ"), ("KC_R", "こ", "ゃ", "ご"), ("KC_T", "さ", "れ", "ざ"),
        ("KC_A", "う", "を", "ヴ"), ("KC_S", "し", "あ", "じ"), ("KC_D", "て", "な", "で"), ("KC_F", "け", "ゅ", "げ"), ("KC_G", "せ", "も", "ぜ"),
        ("KC_Z", "．", "ぅ", "゜"), ("KC_X", "ひ", "ー", "び"), ("KC_C", "す", "ろ", "ず"), ("KC_V", "ふ", "や", "ぶ"), ("KC_B", "へ", "ぃ", "べ"),
    };
    private static readonly (string Key, string Single, string Same, string Cross)[] StandardRight =
    {
        ("KC_Y", "ら", "よ", "ぱ"), ("KC_U", "ち", "に", "ぢ"), ("KC_I", "く", "る", "ぐ"), ("KC_O", "つ", "ま", "づ"), ("KC_P", "，", "ぇ", "ぴ"),
        ("KC_LBRC", "、", "", ""), ("KC_RBRC", "゛", "゜", ""),
        ("KC_H", "は", "み", "ば"), ("KC_J", "と", "お", "ど"), ("KC_K", "き", "の", "ぎ"), ("KC_L", "い", "ょ", "ぽ"), ("KC_SCLN", "ん", "っ", ""),
        ("KC_N", "め", "ぬ", "ぷ"), ("KC_M", "そ", "ゆ", "ぞ"), ("KC_COMM", "ね", "む", "ぺ"), ("KC_DOT", "ほ", "わ", "ぼ"), ("KC_SLSH", "・", "ぉ", "゛"),
    };

    /// <summary>規格書どおりの配列（ローマ字出力、レイヤー1、親指キーは無変換・変換）。</summary>
    public static NicolaDef CreateStandard()
    {
        var def = new NicolaDef();
        foreach (var k in StandardLeft)
            def.Keys.Add(new NicolaKeyDef { Key = k.Key, RightHand = false, Single = k.Single, ThumbLeft = k.Same, ThumbRight = k.Cross });
        foreach (var k in StandardRight)
            def.Keys.Add(new NicolaKeyDef { Key = k.Key, RightHand = true, Single = k.Single, ThumbLeft = k.Cross, ThumbRight = k.Same });
        return def;
    }

    // ------------------------------------------------------------------
    // nicola.json の読み書き
    // ------------------------------------------------------------------

    public static NicolaDef Load(string path) => FromJson(File.ReadAllText(path));

    /// <summary>nicola.json の内容を読む。形が違えば InvalidDataException（中身の検証は BuildBlob で行う）。</summary>
    public static NicolaDef FromJson(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException ex) { throw new InvalidDataException(Loc.T($"JSONとして読めません: {ex.Message}", $"Can't read as JSON: {ex.Message}")); }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException(Loc.T("nicola.json の最上位がオブジェクトではありません", "The top level of nicola.json is not an object"));

            string Str(string name, string def) =>
                root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : def;
            double Num(string name, double def) =>
                root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : def;
            bool Bool(string name, bool def) =>
                root.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : def;

            var def = new NicolaDef
            {
                Output = Str("output", "romaji"),
                Enabled = Bool("enabled", true),
                Layer = (int)Num("layer", 0),
                ThumbLeft = Str("thumbLeft", ""),
                ThumbRight = Str("thumbRight", ""),
                ThumbLeftTap = Str("thumbLeftTap", ""),
                ThumbRightTap = Str("thumbRightTap", ""),
                OnEnter = Str("onEnter", ""),
                OnExit = Str("onExit", ""),
                SimulTermMs = (uint)Math.Max(0, Num("simulTermMs", 100)),
                OverlapRatio = Num("overlapRatio", 1.0),
                MinOverlapMs = (uint)Math.Max(0, Num("minOverlapMs", 0)),
                ContinuousShift = Bool("continuousShift", false),
            };

            foreach (var (region, right) in new[] { ("left", false), ("right", true) })
            {
                if (!root.TryGetProperty(region, out var keys)) continue;
                if (keys.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException(Loc.T($"\"{region}\" は \"KC_x\": [単独, 同じ側の親指, 反対側の親指] のオブジェクトにしてください",
                        $"\"{region}\" must be an object of \"KC_x\": [alone, same-side thumb, opposite-side thumb]"));
                foreach (var kv in keys.EnumerateObject())
                {
                    if (kv.Value.ValueKind != JsonValueKind.Array || kv.Value.GetArrayLength() is 0 or > 3)
                        throw new InvalidDataException(Loc.T($"\"{kv.Name}\": 1〜3個の文字列の配列 [単独, 同じ側の親指, 反対側の親指] にしてください",
                            $"\"{kv.Name}\": must be an array of 1 to 3 strings [alone, same-side thumb, opposite-side thumb]"));
                    var planes = new string[3] { "", "", "" };
                    int i = 0;
                    foreach (var p in kv.Value.EnumerateArray())
                    {
                        if (p.ValueKind != JsonValueKind.String) throw new InvalidDataException(Loc.T($"\"{kv.Name}\": 配列の中身は文字列にしてください", $"\"{kv.Name}\": array elements must be strings"));
                        planes[i++] = p.GetString()!;
                    }
                    def.Keys.Add(new NicolaKeyDef
                    {
                        Key = kv.Name,
                        RightHand = right,
                        Single = planes[0],
                        ThumbLeft = right ? planes[2] : planes[1],
                        ThumbRight = right ? planes[1] : planes[2],
                    });
                }
            }
            return def;
        }
    }

    public static void Save(NicolaDef def, string path) =>
        File.WriteAllText(path, ToJson(def), new UTF8Encoding(false));

    /// <summary>samples/nicola.json と同じ形（文字キーは1行に1つ）で書く。</summary>
    public static string ToJson(NicolaDef def)
    {
        var opt = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        string S(string s) => JsonSerializer.Serialize(s, opt);
        string N(double d) => d.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);

        var sb = new StringBuilder("{\n");
        sb.Append($"  \"output\": {S(def.Output)},\n");
        if (!def.Enabled) sb.Append("  \"enabled\": false,\n");
        sb.Append($"  \"layer\": {def.Layer},\n");
        sb.Append($"  \"thumbLeft\": {S(def.ThumbLeft)},\n");
        sb.Append($"  \"thumbRight\": {S(def.ThumbRight)},\n");
        sb.Append($"  \"thumbLeftTap\": {S(def.ThumbLeftTap)},\n");
        sb.Append($"  \"thumbRightTap\": {S(def.ThumbRightTap)},\n");
        sb.Append($"  \"onEnter\": {S(def.OnEnter)},\n");
        sb.Append($"  \"onExit\": {S(def.OnExit)},\n");
        sb.Append($"  \"simulTermMs\": {def.SimulTermMs},\n");
        sb.Append($"  \"overlapRatio\": {N(def.OverlapRatio)},\n");
        sb.Append($"  \"minOverlapMs\": {def.MinOverlapMs},\n");
        sb.Append($"  \"continuousShift\": {(def.ContinuousShift ? "true" : "false")},\n");
        foreach (var (region, right) in new[] { ("left", false), ("right", true) })
        {
            var keys = def.Keys.Where(k => k.RightHand == right).ToList();
            sb.Append($"  {S(region)}: {{\n");
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                string same = right ? k.ThumbRight : k.ThumbLeft;
                string cross = right ? k.ThumbLeft : k.ThumbRight;
                sb.Append($"    {S(k.Key)}: [{S(k.Single)}, {S(same)}, {S(cross)}]{(i + 1 < keys.Count ? "," : "")}\n");
            }
            sb.Append(right ? "  }\n" : "  },\n");
        }
        sb.Append("}\n");
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // 親指キーのレイヤーマップ上の割り当て
    // ------------------------------------------------------------------

    /// <summary>
    /// NICOLAのレイヤーのレイヤーマップに入れる、親指キーの割り当て（スキャンコード、割り当てるキーコード）。
    /// ドライバは、NICOLAが判定するキー（親指・文字キー）を、レイヤーマップより先に取る。そのため、この割り当てが
    /// 使われるのは、NICOLAが判定しないとき（Ctrl・Shift・Alt・Winを押している間）だけで、次の2つに効く。
    ///  - Ctrl+無変換、Shift+変換などが、無変換・変換のままではなく、単独打鍵のキー（Enter・Space等）になる。
    ///  - NICOLAはレイヤーマップがONのときだけ動くので、キー割り当てが1つも無い人でも、マップが空にならない。
    /// 割り当てるのは、親指キーの単独打鍵のキー（nicola.jsonの thumbLeftTap / thumbRightTap）。空なら親指キー自身
    /// （＝そのまま通す）。
    /// </summary>
    public static List<(ushort ScanCode, string Token)> ThumbLayerEntries(NicolaDef def)
    {
        var entries = new List<(ushort, string)>();
        foreach (var (key, tap) in new[] { (def.ThumbLeft, def.ThumbLeftTap), (def.ThumbRight, def.ThumbRightTap) })
        {
            string k = key.Trim(), t = tap.Trim();
            if (!KeycodeTable.TryResolve(k, out var thumb) || thumb.Type != ActionType.Key || thumb.Param2 == 0) continue;
            string token = t.Length > 0 && t != "KC_NO" && KeycodeTable.TryResolve(t, out var a) && a.Type == ActionType.Key ? t : k;
            if (entries.All(e => e.Item1 != thumb.Param2)) entries.Add((thumb.Param2, token));
        }
        return entries;
    }

    // ------------------------------------------------------------------
    // ドライバへ送る表の組み立て
    // ------------------------------------------------------------------

    /// <summary>
    /// ドライバへ送る表（かな配列の形式）を組み立てる。エラーがあれば errors に足して null を返す。
    /// 変換できない「かな」はその欄を空にして warnings に足す（CLIと同じ）。
    /// NICOLA の設定は、押下式のかな配列に変えてから表にする（<see cref="ToKanaLayout"/>）。
    /// </summary>
    public static byte[]? BuildBlob(NicolaDef def, List<string> warnings, List<string> errors)
    {
        int before = errors.Count;
        if (def.Output != "romaji" && def.Output != "jis-kana")
        {
            errors.Add(Loc.T($"NICOLA: 出力の形式は romaji か jis-kana にしてください({def.Output})", $"NICOLA: the output format must be romaji or jis-kana ({def.Output})"));
            return null;
        }

        uint overlapPct = OverlapPercent(def);
        if (def.Layer < 0 || def.Layer >= KbdLayerClient.MaxLayers)
            errors.Add(Loc.T($"NICOLA: レイヤーは0〜{KbdLayerClient.MaxLayers - 1}にしてください", $"NICOLA: the layer must be 0 to {KbdLayerClient.MaxLayers - 1}"));
        if (def.SimulTermMs == 0 || def.SimulTermMs > 1000 || overlapPct == 0 || overlapPct > 1000 || def.MinOverlapMs > 1000)
            errors.Add(Loc.T("NICOLA: 同時打鍵の判定時間は1〜1000ms、重なりの比率は0.01〜10、最小の重なりは0〜1000msにしてください",
                "NICOLA: the simultaneous-press window must be 1 to 1000 ms, the overlap ratio 0.01 to 10, and the minimum overlap 0 to 1000 ms"));

        ushort Key(string label, string token, bool allowEmpty)
        {
            token = token.Trim();
            if (token.Length == 0 || token == "KC_NO")
            {
                if (!allowEmpty) errors.Add(Loc.T($"NICOLA: {label}のキーを指定してください", $"NICOLA: specify a key for {label}"));
                return 0;
            }
            if (!KeycodeTable.TryResolve(token, out var a) || a.Type != ActionType.Key)
            {
                errors.Add(Loc.T($"NICOLA: {label}「{token}」は単純なキー(KC_*)にしてください", $"NICOLA: {label} \"{token}\" must be a simple key (KC_*)"));
                return 0;
            }
            return a.Param2;
        }
        ushort thumbL = Key(Loc.T("親指左", "left thumb"), def.ThumbLeft, false);
        ushort thumbR = Key(Loc.T("親指右", "right thumb"), def.ThumbRight, false);
        Key(Loc.T("親指左の単独打鍵", "left thumb tap"), def.ThumbLeftTap, true);
        Key(Loc.T("親指右の単独打鍵", "right thumb tap"), def.ThumbRightTap, true);
        Key(Loc.T("有効になったときのキー", "key on enable"), def.OnEnter, true);
        Key(Loc.T("無効になったときのキー", "key on disable"), def.OnExit, true);
        if (thumbL != 0 && thumbL == thumbR) errors.Add(Loc.T("NICOLA: 親指左と親指右は別のキーにしてください", "NICOLA: the left thumb and right thumb must be different keys"));

        var sources = new List<ushort>();
        foreach (var k in def.Keys)
        {
            ushort source = Key(Loc.T("文字キー", "character key"), k.Key, false);
            if (source == 0) continue;
            if (source == thumbL || source == thumbR) { errors.Add(Loc.T($"NICOLA: 「{k.Key}」は親指キーにも使われています", $"NICOLA: \"{k.Key}\" is also used as a thumb key")); continue; }
            if (sources.Contains(source)) { errors.Add(Loc.T($"NICOLA: 「{k.Key}」が2回以上定義されています", $"NICOLA: \"{k.Key}\" is defined more than once")); continue; }
            sources.Add(source);
        }
        if (sources.Count == 0 && errors.Count == before) errors.Add(Loc.T("NICOLA: 文字キーがありません", "NICOLA: there are no character keys"));
        if (errors.Count > before) return null;

        return KanaLayoutService.BuildBlob(ToKanaLayout(def, warnings), warnings, errors, "NICOLA");
    }

    private static uint OverlapPercent(NicolaDef def) =>
        (uint)Math.Max(0, Math.Round(def.OverlapRatio * 100.0, MidpointRounding.AwayFromZero));

    /// <summary>
    /// NICOLA の設定を、押下式のかな配列に変える。ドライバが古いレジストリ値を移すとき（KanaCoreFromNicola）と同じ表になる。
    ///  - キーは、文字キーと親指キー 2 つ。親指キーには単独打鍵のキーを持たせる。
    ///  - 文字キーごとに、単独（文字キー 1 つの組）、親指左・親指右（文字キーと親指キーの組）の項目を作る。
    ///  - 出力の無い面は項目を作らない。ただし、親指の面が空で単独の面に出力があるキーには、何も出さない項目を作る
    ///    （作らないと、親指キーと同時に打ったときに単独の面の出力が出てしまう。NICOLA では何も出さなかった）。
    /// 打てない「かな」の面は空にして warnings に足す。
    /// </summary>
    public static KanaLayoutDef ToKanaLayout(NicolaDef def, List<string> warnings)
    {
        bool jisKana = def.Output == "jis-kana";
        var kana = new KanaLayoutDef
        {
            Name = "NICOLA",
            Output = def.Output,
            Enabled = def.Enabled,
            Layer = def.Layer,
            Mode = KanaLayoutDef.ModePress,
            OnEnter = def.OnEnter.Trim() == "KC_NO" ? "" : def.OnEnter,
            OnExit = def.OnExit.Trim() == "KC_NO" ? "" : def.OnExit,
            TermMs = def.SimulTermMs,
            RatioPercent = OverlapPercent(def),
            MinOverlapMs = def.MinOverlapMs,
            ContinuousShift = def.ContinuousShift,
        };
        foreach (var k in def.Keys) kana.Keys.Add(new KanaKeyDef { Key = k.Key });
        kana.Keys.Add(new KanaKeyDef { Key = def.ThumbLeft, Thumb = "left", Tap = def.ThumbLeftTap.Trim() == "KC_NO" ? "" : def.ThumbLeftTap });
        kana.Keys.Add(new KanaKeyDef { Key = def.ThumbRight, Thumb = "right", Tap = def.ThumbRightTap.Trim() == "KC_NO" ? "" : def.ThumbRightTap });

        foreach (var k in def.Keys)
        {
            string Typeable(string text, string name)
            {
                if (string.IsNullOrEmpty(text)) return "";
                var steps = new List<(ushort, bool)>();
                if (NicolaKana.TextToSteps(text, jisKana, steps, out var bad) && steps.Count > 0) return text;
                if (bad.Length > 0)
                    warnings.Add(Loc.T($"NICOLA: {k.Key}の{name}「{bad}」は{(jisKana ? "JISかな" : "ローマ字")}入力では打てないため、空にしました",
                        $"NICOLA: {k.Key} ({name}) \"{bad}\" can't be typed with {(jisKana ? "JIS kana" : "romaji")} input, so it was left empty"));
                return "";
            }
            string single = Typeable(k.Single, Loc.T("単独", "alone"));
            string left = Typeable(k.ThumbLeft, Loc.T("親指左", "left thumb"));
            string right = Typeable(k.ThumbRight, Loc.T("親指右", "right thumb"));
            if (single.Length > 0) kana.Entries.Add(new KanaEntryDef { Keys = { k.Key }, Output = single });
            if (left.Length > 0 || single.Length > 0) kana.Entries.Add(new KanaEntryDef { Keys = { k.Key, def.ThumbLeft }, Output = left });
            if (right.Length > 0 || single.Length > 0) kana.Entries.Add(new KanaEntryDef { Keys = { k.Key, def.ThumbRight }, Output = right });
        }
        return kana;
    }

    /// <summary>ドライバに入っている表の要約（設定の画面の表示用）。</summary>
    public static string DescribeBlob(byte[] blob) => KanaLayoutService.DescribeBlob(blob);
}
