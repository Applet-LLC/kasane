using System.IO;
using Kasane.Interop;
using Kasane.Keycodes;

namespace Kasane.Model;

/// <summary>
/// かな配列（<see cref="KanaLayoutDef"/>）から、ドライバへ送る表（KBDLAYER_KANA_HEADER、キーの表、項目の表、
/// 出力の手順の表）を組み立てる。検証はドライバの KanaCoreValidate（driver/kbdlayer/KanaCore.c）と同じ規則で行い、
/// ドライバに断られる表を送らない。
/// </summary>
public static class KanaLayoutService
{
    // 表の形式の定数（KanaLayoutBlob と同じ。ここでの名前で使えるように並べる）
    public const int HeaderSize = KanaLayoutBlob.HeaderSize;
    public const int MaxKeys = KanaLayoutBlob.MaxKeys;
    public const int MaxStates = KanaLayoutBlob.MaxStates;
    public const int MaxEntries = KanaLayoutBlob.MaxEntries;
    public const int MaxSteps = KanaLayoutBlob.MaxSteps;
    public const int MaxChord = KanaLayoutBlob.MaxChord;
    public const byte KeyRelease = KanaLayoutBlob.KeyRelease;
    public const byte KeyThumbLeft = KanaLayoutBlob.KeyThumbLeft;
    public const byte KeyThumbRight = KanaLayoutBlob.KeyThumbRight;
    private const uint Version = KanaLayoutBlob.Version;
    private const uint ModePress = KanaLayoutBlob.ModePress;
    private const uint ModeRelease = KanaLayoutBlob.ModeRelease;
    private const uint FlagContinuousShift = KanaLayoutBlob.FlagContinuousShift;
    private const uint FlagAllReleaseKeys = KanaLayoutBlob.FlagAllReleaseKeys;
    private const byte NoKey = KanaLayoutBlob.NoKey;

    // ------------------------------------------------------------------
    // 表の組み立て
    // ------------------------------------------------------------------

    private sealed record ResolvedKey(ushort ScanCode, byte Flags, ushort Tap, string Name);

    /// <summary>
    /// ドライバへ送る表を組み立てる。エラーがあれば errors に足して null を返す。打てない文字を含む出力は、
    /// その項目の出力を空にして warnings に足す（NICOLA と同じ）。label はメッセージの先頭に付ける名前。
    /// </summary>
    public static byte[]? BuildBlob(KanaLayoutDef def, List<string> warnings, List<string> errors, string? label = null)
    {
        label ??= string.IsNullOrWhiteSpace(def.Name) ? Loc.T("かな配列", "Kana layout") : def.Name.Trim();
        int before = errors.Count;
        void Error(string ja, string en) => errors.Add($"{label}: {Loc.T(ja, en)}");

        bool jisKana;
        if (def.Output == "romaji") jisKana = false;
        else if (def.Output == "jis-kana") jisKana = true;
        else { Error($"出力の形式は romaji か jis-kana にしてください({def.Output})", $"the output format must be romaji or jis-kana ({def.Output})"); return null; }

        bool release;
        if (def.Mode == KanaLayoutDef.ModePress) release = false;
        else if (def.Mode == KanaLayoutDef.ModeRelease) release = true;
        else { Error($"判定の方式は press か release にしてください({def.Mode})", $"the judgment mode must be press or release ({def.Mode})"); return null; }

        if (def.Layer < 0 || def.Layer >= KbdLayerClient.MaxLayers)
            Error($"レイヤーは0〜{KbdLayerClient.MaxLayers - 1}にしてください", $"the layer must be 0 to {KbdLayerClient.MaxLayers - 1}");
        if (def.TermMs > 1000 || def.MinOverlapMs > 1000 || def.RepeatDelayMs > 10000 || def.RatioPercent > (release ? 100u : 1000u))
            Error(release ? "時間の窓は0〜1000ms、割合は0〜100%、キーリピートまでの時間は0〜10000msにしてください"
                          : "同時打鍵の判定時間は0〜1000ms、重なりの比率は0〜1000%、最小の重なりは0〜1000msにしてください",
                  release ? "the window must be 0 to 1000 ms, the proportion 0 to 100%, and the repeat delay 0 to 10000 ms"
                          : "the simultaneous-press window must be 0 to 1000 ms, the overlap ratio 0 to 1000%, and the minimum overlap 0 to 1000 ms");
        if (release && def.ContinuousShift)
            Error("連続シフトの指定は押下式だけで使えます(離鍵式は、キーごとの離鍵キーで指定します)", "continuous shift is for the press mode only (in the release mode, mark keys as release keys)");
        if (!release && def.AllReleaseKeys)
            Error("すべてのキーを離鍵キーにする指定は、離鍵式だけで使えます", "making all keys release keys is for the release mode only");

        ushort Key(string what, string token, bool allowEmpty)
        {
            token = token.Trim();
            if (token.Length == 0 || token == "KC_NO")
            {
                if (!allowEmpty) Error($"{what}のキーを指定してください", $"specify a key for {what}");
                return 0;
            }
            if (!KeycodeTable.TryResolve(token, out var a) || a.Type != ActionType.Key || a.Param2 == 0)
            {
                Error($"{what}「{token}」は単純なキー(KC_*)にしてください", $"{what} \"{token}\" must be a simple key (KC_*)");
                return 0;
            }
            return a.Param2;
        }
        ushort onEnter = Key(Loc.T("有効になったときのキー", "key on enable"), def.OnEnter, true);
        ushort onExit = Key(Loc.T("無効になったときのキー", "key on disable"), def.OnExit, true);

        // キーの表
        var keys = new List<ResolvedKey>();
        foreach (var k in def.Keys)
        {
            ushort sc = Key(Loc.T("配列のキー", "layout key"), k.Key, false);
            if (sc == 0) continue;
            if (keys.Any(x => x.ScanCode == sc)) { Error($"「{k.Key}」が2回以上定義されています", $"\"{k.Key}\" is defined more than once"); continue; }
            byte flags = 0;
            string thumb = k.Thumb.Trim();
            if (thumb == "left") flags |= KeyThumbLeft;
            else if (thumb == "right") flags |= KeyThumbRight;
            else if (thumb.Length > 0) { Error($"「{k.Key}」の親指キーの指定は left か right にしてください({thumb})", $"the thumb of \"{k.Key}\" must be left or right ({thumb})"); continue; }
            if (flags != 0 && release) { Error($"「{k.Key}」: 親指キーは押下式だけで使えます", $"\"{k.Key}\": thumb keys are for the press mode only"); continue; }
            if (k.Release)
            {
                if (!release) { Error($"「{k.Key}」: 離鍵キーは離鍵式だけで使えます", $"\"{k.Key}\": release keys are for the release mode only"); continue; }
                flags |= KeyRelease;
            }
            ushort tap = Key(Loc.T($"「{k.Key}」の単独打鍵", $"tap of \"{k.Key}\""), k.Tap, true);
            if (tap != 0 && (flags & (KeyThumbLeft | KeyThumbRight)) == 0)
            {
                Error($"「{k.Key}」: 単独打鍵のキーは、親指キーだけに指定できます", $"\"{k.Key}\": a tap key can be set on thumb keys only");
                continue;
            }
            keys.Add(new ResolvedKey(sc, flags, tap, k.Key.Trim()));
        }
        if (keys.Count(k => (k.Flags & KeyThumbLeft) != 0) > 1 || keys.Count(k => (k.Flags & KeyThumbRight) != 0) > 1)
            Error("親指キーは、左右それぞれ1つまでにしてください", "use at most one left and one right thumb key");
        if (keys.Count == 0 && errors.Count == before) Error("キーがありません", "there are no keys");
        if (keys.Count > MaxKeys) Error($"キーが多すぎます({keys.Count}個。最大{MaxKeys})", $"too many keys ({keys.Count}; maximum {MaxKeys})");
        if (errors.Count > before) return null;

        keys.Sort((a, b) => a.ScanCode.CompareTo(b.ScanCode));
        var indexOf = new Dictionary<ushort, int>();
        for (int i = 0; i < keys.Count; i++) indexOf[keys[i].ScanCode] = i;
        var maxChord = Enumerable.Repeat(1, keys.Count).ToArray();

        // 項目
        var entries = new List<(byte State, byte NextState, byte[] Keys, List<(ushort, bool)> Steps, string Text)>();
        var seen = new HashSet<(int, int, int, int)>();
        int stateCount = 1;
        foreach (var e in def.Entries)
        {
            string chordName = string.Join("+", e.Keys.Select(k => k.Trim()));
            if (e.State < 0 || e.State >= MaxStates || e.NextState < 0 || e.NextState >= MaxStates)
            {
                Error($"{chordName}: 状態は0〜{MaxStates - 1}にしてください", $"{chordName}: states must be 0 to {MaxStates - 1}");
                continue;
            }
            if (e.Keys.Count is 0 or > MaxChord)
            {
                Error($"{chordName}: 組のキーは1〜{MaxChord}個にしてください", $"{chordName}: a chord must have 1 to {MaxChord} keys");
                continue;
            }
            var idx = new List<int>();
            bool bad = false;
            foreach (var token in e.Keys)
            {
                ushort sc = KeycodeTable.TryResolve(token.Trim(), out var a) && a.Type == ActionType.Key ? a.Param2 : (ushort)0;
                if (sc == 0 || !indexOf.TryGetValue(sc, out int i))
                {
                    Error($"{chordName}: 「{token}」が配列のキーにありません", $"{chordName}: \"{token}\" is not a key of the layout");
                    bad = true;
                    break;
                }
                if (idx.Contains(i)) { Error($"{chordName}: 同じキーが2回あります", $"{chordName}: the same key appears twice"); bad = true; break; }
                idx.Add(i);
            }
            if (bad) continue;
            idx.Sort();
            int thumbs = idx.Count(i => (keys[i].Flags & (KeyThumbLeft | KeyThumbRight)) != 0);
            if (!release && !((idx.Count == 1 && thumbs == 0) || (idx.Count == 2 && thumbs == 1)))
            {
                Error($"{chordName}: 押下式の組は、文字キー1つか、文字キーと親指キーの2つにしてください",
                      $"{chordName}: in the press mode, a chord is one character key, or one character key and one thumb key");
                continue;
            }
            var key4 = (e.State, idx[0], idx.Count > 1 ? idx[1] : NoKey, idx.Count > 2 ? idx[2] : NoKey);
            if (!seen.Add(key4))
            {
                Error($"{chordName}: 状態{e.State}で2回以上定義されています", $"{chordName}: defined more than once in state {e.State}");
                continue;
            }

            var steps = new List<(ushort, bool)>();
            if (e.Output.Length > 0 && !KanaOutput.TryToSteps(e.Output, jisKana, steps, out var badChar))
            {
                warnings.Add($"{label}: " + Loc.T($"{chordName}の「{badChar}」は{(jisKana ? "JISかな" : "ローマ字")}入力では打てないため、空にしました",
                    $"{chordName} \"{badChar}\" can't be typed with {(jisKana ? "JIS kana" : "romaji")} input, so it was left empty"));
                steps.Clear();
            }
            if (steps.Count > KbdLayerClient.MaxMacroSteps)
            {
                Error($"{chordName}の「{e.Output}」は送出に{steps.Count}ステップ必要です(最大{KbdLayerClient.MaxMacroSteps})",
                      $"{chordName} \"{e.Output}\" needs {steps.Count} steps to send (maximum {KbdLayerClient.MaxMacroSteps})");
                continue;
            }
            foreach (int i in idx) maxChord[i] = Math.Max(maxChord[i], idx.Count);
            stateCount = Math.Max(stateCount, Math.Max(e.State, e.NextState) + 1);
            var k3 = new byte[MaxChord] { NoKey, NoKey, NoKey };
            for (int i = 0; i < idx.Count; i++) k3[i] = (byte)idx[i];
            entries.Add(((byte)e.State, (byte)e.NextState, k3, steps, e.Output));
        }
        if (entries.Count > MaxEntries) Error($"項目が多すぎます({entries.Count}個。最大{MaxEntries})", $"too many entries ({entries.Count}; maximum {MaxEntries})");
        if (errors.Count > before) return null;

        entries.Sort((a, b) =>
        {
            int c = a.State.CompareTo(b.State);
            for (int i = 0; c == 0 && i < MaxChord; i++) c = a.Keys[i].CompareTo(b.Keys[i]);
            return c;
        });

        // 出力の手順の表。同じ手順は 1 つにまとめて共有する。
        var allSteps = new List<(ushort, bool)>();
        var shared = new Dictionary<string, int>();
        var stepIndex = new int[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            var s = entries[i].Steps;
            if (s.Count == 0) continue;
            string sig = string.Join(",", s.Select(x => $"{x.Item1:X}{(x.Item2 ? '^' : 'v')}"));
            if (!shared.TryGetValue(sig, out int at))
            {
                at = allSteps.Count;
                allSteps.AddRange(s);
                shared[sig] = at;
            }
            stepIndex[i] = at;
        }
        if (allSteps.Count > MaxSteps)
        {
            Error($"出力の手順が多すぎます({allSteps.Count}個。最大{MaxSteps})", $"too many output steps ({allSteps.Count}; maximum {MaxSteps})");
            return null;
        }

        uint headerFlags = (!release && def.ContinuousShift ? FlagContinuousShift : 0) | (release && def.AllReleaseKeys ? FlagAllReleaseKeys : 0);
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms))
        {
            w.Write(Version);
            w.Write(def.Enabled ? 1u : 0u);
            w.Write((uint)def.Layer);
            w.Write(release ? ModeRelease : ModePress);
            w.Write(headerFlags);
            w.Write(onEnter);
            w.Write(onExit);
            w.Write(def.TermMs);
            w.Write(def.RatioPercent);
            w.Write(release ? 0u : def.MinOverlapMs);
            w.Write(release ? def.RepeatDelayMs : 0u);
            w.Write((uint)keys.Count);
            w.Write((uint)stateCount);
            w.Write((uint)entries.Count);
            w.Write((uint)allSteps.Count);
            for (int i = 0; i < keys.Count; i++)
            {
                w.Write(keys[i].ScanCode);
                w.Write(keys[i].Flags);
                w.Write((byte)maxChord[i]);
                w.Write(keys[i].Tap);
                w.Write((ushort)0);
            }
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                w.Write(e.State);
                w.Write(e.NextState);
                w.Write(e.Keys);
                w.Write((byte)0);
                w.Write((ushort)stepIndex[i]);
                w.Write((ushort)e.Steps.Count);
            }
            foreach (var (sc, isBreak) in allSteps)
            {
                w.Write(sc);
                w.Write((byte)(isBreak ? 1 : 0));
                w.Write((byte)0);
            }
        }
        return ms.ToArray();
    }

    /// <summary>
    /// 押下式の親指キーについて、かな配列のレイヤーのレイヤーマップに入れる割り当て（<see cref="NicolaService.ThumbLayerEntries"/> と同じ理由）。
    /// 単独打鍵のキーが空なら親指キー自身（＝そのまま通す）。
    /// </summary>
    public static List<(ushort ScanCode, string Token)> ThumbLayerEntries(KanaLayoutDef def)
    {
        var entries = new List<(ushort, string)>();
        if (def.IsRelease) return entries;
        foreach (var k in def.Keys.Where(k => k.Thumb is "left" or "right"))
        {
            string key = k.Key.Trim(), tap = k.Tap.Trim();
            if (!KeycodeTable.TryResolve(key, out var thumb) || thumb.Type != ActionType.Key || thumb.Param2 == 0) continue;
            string token = tap.Length > 0 && tap != "KC_NO" && KeycodeTable.TryResolve(tap, out var a) && a.Type == ActionType.Key ? tap : key;
            if (entries.All(e => e.Item1 != thumb.Param2)) entries.Add((thumb.Param2, token));
        }
        return entries;
    }

    /// <summary>
    /// かな配列の画面の一覧の行。打鍵の列をたどり、前置キーの項目のすぐ後ろに、その状態の項目を並べる。
    /// Before は前に打つキー（「K → Y」）、Chord は同時に打つキー（「F + J」）、Output は出力か、前置キーなどの説明。
    /// </summary>
    public static List<(string Before, string Chord, string Output)> ListRows(KanaLayoutDef def)
    {
        static string KeyName(string token) => token.StartsWith("KC_", StringComparison.Ordinal) ? token[3..] : token;
        var byState = def.Entries.GroupBy(e => e.State).ToDictionary(g => g.Key, g => g.ToList());
        var rows = new List<(string, string, string)>();
        void Walk(int state, string before, HashSet<int> seen)
        {
            if (!byState.TryGetValue(state, out var list)) return;
            foreach (var e in list)
            {
                string chord = string.Join(" + ", e.Keys.Select(KeyName));
                string output = e.Output.Length > 0 ? e.Output
                              : e.NextState != 0 ? Loc.T("(前置キー)", "(prefix key)")
                              : Loc.T("(何も出さない)", "(outputs nothing)");
                if (e.Output.Length > 0 && e.NextState != 0) output += Loc.T("  (続けて打てる)", "  (can be followed)");
                rows.Add((before, chord, output));
                if (e.NextState != 0 && seen.Add(e.NextState))
                {
                    Walk(e.NextState, before.Length == 0 ? chord : before + " → " + chord, seen);
                    seen.Remove(e.NextState);
                }
            }
        }
        Walk(0, "", new HashSet<int> { 0 });
        return rows;
    }

    /// <summary>表を読む（<see cref="KanaLayoutBlob.Parse"/>）。形が合わなければ null。</summary>
    public static KanaLayoutBlob.Info? Parse(byte[] blob) => KanaLayoutBlob.Parse(blob);

    /// <summary>
    /// ドライバに入っている表の要約（設定の画面の表示用）。親指キーのある押下式（NICOLA）は、文字キーの数と親指キーを、
    /// それ以外のかな配列は、キーの数と項目の数を出す。
    /// </summary>
    /// <summary>
    /// 設定の「かな配列」タブの選択を、プロジェクトに入れる。キーボードに置けるかな配列は 1 つなので、Nicola と KanaLayout の一方だけを入れる。
    /// 変更しない: 両方 null（適用でキーボードの設定に触れない）。使う: 持っている方（NICOLA が先）。使わない: 両方 null で ClearNicola。
    /// </summary>
    public static void ApplyChoice(KeymapProject project, KanaChoice choice, NicolaDef? nicola, KanaLayoutDef? kana)
    {
        bool use = choice == KanaChoice.Use;
        project.Nicola = use ? nicola : null;
        project.KanaLayout = use && nicola == null ? kana : null;
        project.ClearNicola = choice == KanaChoice.Clear;
    }

    /// <summary>配列の種類の名前（設定の「かな配列」タブと、かな配列の画面の要約）。</summary>
    public static string KindName(NicolaDef? nicola) => nicola != null
        ? Loc.T("親指シフト(NICOLA)", "Thumb shift (NICOLA)")
        : Loc.T("DvorakJ 形式(同時打鍵・順打ち)", "DvorakJ style (chords and sequences)");

    /// <summary>
    /// 配列の要約（種類・名前・出力の形式・レイヤー・数）。NICOLA かかな配列のどちらか一方を渡す。両方 null なら「配列がありません」。
    /// 言葉は <see cref="DescribeBlob"/> とそろえる。
    /// </summary>
    public static string Describe(NicolaDef? nicola, KanaLayoutDef? kana)
    {
        if (nicola != null)
        {
            string outJa = nicola.Output == "jis-kana" ? "JISかな入力" : "ローマ字入力", outEn = nicola.Output == "jis-kana" ? "JIS kana input" : "romaji input";
            return Loc.T($"{KindName(nicola)}、{outJa}、レイヤー{nicola.Layer}、文字キー{nicola.Keys.Count}個、親指 {nicola.ThumbLeft} / {nicola.ThumbRight}{(nicola.Enabled ? "" : "(判定しない設定)")}",
                         $"{KindName(nicola)}, {outEn}, layer {nicola.Layer}, {nicola.Keys.Count} character keys, thumbs {nicola.ThumbLeft} / {nicola.ThumbRight}{(nicola.Enabled ? "" : " (detection off)")}");
        }
        if (kana != null)
        {
            string name = string.IsNullOrWhiteSpace(kana.Name) ? "" : $"「{kana.Name.Trim()}」";
            string nameEn = string.IsNullOrWhiteSpace(kana.Name) ? "" : $" \"{kana.Name.Trim()}\"";
            string outJa = kana.Output == "jis-kana" ? "JISかな入力" : "ローマ字入力", outEn = kana.Output == "jis-kana" ? "JIS kana input" : "romaji input";
            return Loc.T($"{KindName(null)}{name}、{outJa}、レイヤー{kana.Layer}、キー{kana.Keys.Count}個、項目{kana.Entries.Count}個{(kana.Enabled ? "" : "(判定しない設定)")}",
                         $"{KindName(null)}{nameEn}, {outEn}, layer {kana.Layer}, {kana.Keys.Count} keys, {kana.Entries.Count} entries{(kana.Enabled ? "" : " (detection off)")}");
        }
        return Loc.T("配列がありません", "No layout");
    }

    public static string DescribeBlob(byte[] blob)
    {
        if (blob.Length == 0) return Loc.T("未設定", "Not set");
        var info = Parse(blob);
        if (info == null) return Loc.T($"設定あり(形式が読めません。{blob.Length}バイト)", $"Configured (unreadable format, {blob.Length} bytes)");
        string Name(ushort sc) => KeycodeTable.NameForScanCode(sc) ?? $"0x{sc:X4}";
        string onJa = info.Enabled ? "有効" : "無効", onEn = info.Enabled ? "enabled" : "disabled";
        var left = info.Keys.FirstOrDefault(k => (k.Flags & KeyThumbLeft) != 0);
        var right = info.Keys.FirstOrDefault(k => (k.Flags & KeyThumbRight) != 0);
        if (!info.Release && left != null && right != null)
        {
            uint term = info.TermMs != 0 ? info.TermMs : 100u;
            int chars = info.Keys.Count - 2;
            return Loc.T($"設定あり({onJa}、レイヤー{info.Layer}、文字キー{chars}個、親指 {Name(left.ScanCode)} / {Name(right.ScanCode)}、判定時間 {term}ms)",
                         $"Configured ({onEn}, layer {info.Layer}, {chars} character keys, thumbs {Name(left.ScanCode)} / {Name(right.ScanCode)}, window {term} ms)");
        }
        return Loc.T($"設定あり(NICOLA 以外のかな配列、{onJa}、レイヤー{info.Layer}、キー{info.Keys.Count}個、項目{info.Entries.Count}個)",
                     $"Configured (a kana layout other than NICOLA, {onEn}, layer {info.Layer}, {info.Keys.Count} keys, {info.Entries.Count} entries)");
    }
}

/// <summary>設定の「かな配列」タブの、このキーボードのかな配列をどうするか（コンボボックスの順）。</summary>
public enum KanaChoice { Unchanged = 0, Use = 1, Clear = 2 }
