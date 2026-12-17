using System.IO;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Import.Qmk;

/// <summary>
/// QMK の keymap.json を、kasane の設定（<see cref="PortableFile"/>）に変換する。
/// 位置 → 物理キーの対応は <see cref="QmkBoardMap"/>（テンプレートの keymap.json か、ブリッジの結果。無ければ、取り込むファイル自身のレイヤー 0）。
///  - レイヤー 0: その位置の物理キーそのもの（変えていないキー）は、割り当てなしと同じなので書かない。
///  - レイヤー 1 以降: 透過（KC_TRNS）は書かない。
///  - マクロは QK_MACRO_n の n と MACRO(n) の番号をそろえる。
/// 変換できないもの・近似したものは、すべて報告に出す（docs/QMK-KEYCODES.md に、理由がある）。
/// </summary>
public static class QmkImporter
{
    public static ImportConversion ImportFile(string path, QmkBoardMap? template = null)
    {
        try { return ImportText(File.ReadAllText(path), Path.GetFileName(path), template); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ImportConversion.Failed(Loc.T($"読めませんでした: {ex.Message}", $"Could not read: {ex.Message}"));
        }
    }

    public static ImportConversion ImportText(string json, string fileName, QmkBoardMap? template = null)
    {
        if (!QmkKeymapData.TryParse(json, out var data, out string? error)) return ImportConversion.Failed(error ?? "");
        var file = PortableExporter.NewFile(PortableScope.Keyboard);
        file.App = "qmk import: " + fileName;
        var conv = new ImportConversion { File = file };
        var lines = conv.Lines;
        void Say(ConvLevel level, string text, string? where = null) => lines.Add(new ConvLine(level, where == null ? null : new SourceRef(fileName, 0, where), text));

        // 位置の対応表
        QmkBoardMap map;
        if (template != null)
        {
            map = template;
            int width = data!.Layers.Max(l => l.Count);
            if (map.Count != width)
            {
                Say(ConvLevel.Error, Loc.T($"テンプレートのキーの数({map.Count})が、ファイルの数({width})と違います。同じキーボード・同じレイアウトのテンプレートを選んでください",
                                           $"The template has {map.Count} keys but the file has {width}. Choose a template of the same keyboard and layout"));
                return conv;
            }
            Say(ConvLevel.Info, Loc.T($"位置の対応: テンプレート({map.Source})のレイヤー 0 を使いました", $"Key positions: used layer 0 of the template ({map.Source})"));
        }
        else
        {
            map = QmkBoardMap.FromKeymap(data!, fileName);
            Say(ConvLevel.Info, Loc.T("位置の対応: このファイルのレイヤー 0 の配置を、そのまま物理キーとみなしました(キーボードのテンプレートを選ぶと、より確かです)", "Key positions: layer 0 of this file was taken as the physical keys (choosing the keyboard's template is more reliable)"));
        }
        data ??= new QmkKeymapData();

        if (data.Layers.Count > KbdLayerClient.MaxLayers)
            Say(ConvLevel.Error, Loc.T($"レイヤーが{data.Layers.Count}枚あります。kasane は{KbdLayerClient.MaxLayers}枚までです(超えた分は読み込みません)", $"There are {data.Layers.Count} layers. kasane supports up to {KbdLayerClient.MaxLayers} (the rest are not imported)"));
        if (data.IgnoredKeys.Count > 0)
            Say(ConvLevel.Info, Loc.T($"次の項目は読みません: {string.Join("、", data.IgnoredKeys)}(config などは、docs に形が書かれていないため)", $"These items are not read: {string.Join(", ", data.IgnoredKeys)} (their form is not documented, e.g. config)"));
        if (!string.IsNullOrEmpty(data.HostLanguage))
            Say(ConvLevel.Approximated, Loc.T($"host_language が「{data.HostLanguage}」です。言語別のキーコード(JP_xxx など)は読めません。US 配列の名前(KC_xxx)だけを変換します", $"host_language is \"{data.HostLanguage}\". Language-specific keycodes (such as JP_xxx) are not read; only US names (KC_xxx) are converted"));

        var b = new PortableBuilder();
        var owner = new Dictionary<ushort, int>(); // 物理キー → 最初の位置
        var firmwareKeys = new List<string>();
        int layerCount = Math.Min(data.Layers.Count, KbdLayerClient.MaxLayers);
        for (int l = 0; l < layerCount; l++) b.EnsureLayer(l);

        for (int pos = 0; pos < map.Count; pos++)
        {
            if (map.Identity[pos] is not ushort sc) continue;
            if (owner.TryGetValue(sc, out int first))
                Say(ConvLevel.Info, Loc.T($"位置{pos}は位置{first}と同じキー({KeycodeTable.KeyToken(sc)})のため、読み込みません(kasane では 1 つのキーに 1 つの割り当て)", $"Position {pos} is the same key ({KeycodeTable.KeyToken(sc)}) as position {first}, so it is not imported (kasane has one assignment per key)"));
            else owner[sc] = pos;
        }

        for (int l = 0; l < layerCount; l++)
        {
            var keys = data.Layers[l];
            for (int pos = 0; pos < keys.Count && pos < map.Count; pos++)
            {
                string qmk = keys[pos];
                string where = $"layers[{l}][{pos}]";
                if (map.Identity[pos] is not ushort sc || owner.GetValueOrDefault(sc, -1) != pos)
                {
                    if (map.Identity[pos] == null && !IsTransparent(qmk)) firmwareKeys.Add($"{where}={qmk}");
                    continue;
                }
                var c = QmkKeycodes.ToKasane(qmk);
                if (!c.Ok) { if (!IsTransparent(qmk)) Say(ConvLevel.Skipped, c.Message ?? qmk, where); continue; }
                if (c.Text == "KC_TRNS") continue;
                if (l == 0 && c.Text == KeycodeTable.KeyToken(sc)) continue; // 元のキーのまま
                b.Set(l, sc, c.Text!);
                if (c.Level == ConvLevel.Converted) Say(ConvLevel.Converted, $"{qmk} → {c.Text}", where);
                else Say(c.Level, c.Message ?? $"{qmk} → {c.Text}", where);
            }
            if (keys.Count != map.Count) Say(ConvLevel.Info, Loc.T($"レイヤー{l}のキーの数が{keys.Count}個です(位置は{map.Count}個)", $"Layer {l} has {keys.Count} keys ({map.Count} positions)"), $"layers[{l}]");
        }
        if (firmwareKeys.Count > 0)
            Say(ConvLevel.Skipped, Loc.T($"ファームウェアだけのキー(物理キーに当たらない MO(1)・QK_BOOT など)の割り当て {firmwareKeys.Count} 個は、読み込みません: {string.Join(", ", firmwareKeys.Take(12))}{(firmwareKeys.Count > 12 ? " ..." : "")}",
                                          $"{firmwareKeys.Count} assignment(s) on firmware-only keys (MO(1), QK_BOOT and the like, which are not physical keys) are not imported: {string.Join(", ", firmwareKeys.Take(12))}{(firmwareKeys.Count > 12 ? " ..." : "")}"));

        ImportMacros(data, b, Say);
        file.Keyboards.Add(b.Build());
        return conv;
    }

    private static bool IsTransparent(string qmk) => qmk is "KC_TRNS" or "_______" or "KC_TRANSPARENT";

    // ------------------------------------------------------------------
    // マクロ
    // ------------------------------------------------------------------

    private static void ImportMacros(QmkKeymapData data, PortableBuilder b, Action<ConvLevel, string, string?> say)
    {
        if (data.Macros.Count > QmkKeymapData.MaxMacros)
            say(ConvLevel.Skipped, Loc.T($"マクロが{data.Macros.Count}個あります。QMK の keymap.json は{QmkKeymapData.MaxMacros}個までです", $"There are {data.Macros.Count} macros; QMK's keymap.json allows {QmkKeymapData.MaxMacros}"), "macros");
        for (int n = 0; n < data.Macros.Count && n < QmkKeymapData.MaxMacros; n++)
        {
            string where = $"macros[{n}]";
            var keys = new List<string>();
            var notes = new List<string>();
            foreach (var item in data.Macros[n])
            {
                if (item.Text != null)
                {
                    foreach (char ch in item.Text)
                    {
                        string? t = AsciiToToken(ch);
                        if (t == null) notes.Add(Loc.T($"「{ch}」は US 配列のキーに無いため省きました", $"'{ch}' is not on a US keyboard, so it was omitted"));
                        else keys.Add(t);
                    }
                    continue;
                }
                switch (item.Action)
                {
                    case "tap": TapItem(item, keys, notes); break;
                    case "delay": notes.Add(Loc.T($"delay({item.Duration}ms)は kasane のマクロにありません", $"delay ({item.Duration} ms) is not available in kasane macros")); break;
                    case "down": case "up": notes.Add(Loc.T($"{item.Action}(キーを押したまま・離す)は kasane のマクロにありません(キーを順にタップするだけです)", $"{item.Action} (hold or release a key) is not available in kasane macros (keys are only tapped in order)")); break;
                    case "beep": notes.Add(Loc.T("beep は kasane のマクロにありません", "beep is not available in kasane macros")); break;
                    default: notes.Add(Loc.T($"action「{item.Action}」を読めません", $"cannot read the action \"{item.Action}\"")); break;
                }
            }
            if (data.Macros[n].Count == 0) continue;
            if (keys.Count == 0)
            {
                say(ConvLevel.Skipped, Loc.T($"マクロ{n}: 変換できる手順がありません({string.Join("、", notes.Distinct())})", $"Macro {n}: no step could be converted ({string.Join(", ", notes.Distinct())})"), where);
                continue;
            }
            if (!b.AddMacroAt(n, keys))
            {
                say(ConvLevel.Skipped, Loc.T($"マクロ{n}: 手順が多すぎます(kasane は{KbdLayerClient.MaxMacroSteps}手順まで)", $"Macro {n}: too many steps (kasane allows {KbdLayerClient.MaxMacroSteps})"), where);
                continue;
            }
            if (notes.Count > 0) say(ConvLevel.Approximated, Loc.T($"マクロ{n}: 一部を省いて取り込みました: {string.Join("、", notes.Distinct())}", $"Macro {n}: imported with parts omitted: {string.Join(", ", notes.Distinct())}"), where);
            else say(ConvLevel.Converted, Loc.T($"マクロ{n}: {keys.Count}手順", $"Macro {n}: {keys.Count} step(s)"), where);
        }
    }

    // tap: 修飾キー… + キー なら、修飾キーつきの 1 つのキー。それ以外は、順に 1 つずつタップする。
    private static void TapItem(QmkMacroItem item, List<string> keys, List<string> notes)
    {
        var tokens = new List<(string Token, KeyAction Action)>();
        foreach (string name in item.Keycodes)
        {
            var c = QmkKeycodes.MacroKeyToKasane(name);
            if (!c.Ok || !KeycodeTable.TryResolve(c.Text!, out var a, out _) || a.Type is not (ActionType.Key or ActionType.ModdedKey))
            { notes.Add(Loc.T($"{name} はマクロで使えません", $"{name} cannot be used in a macro")); continue; }
            tokens.Add((c.Text!, a));
        }
        if (tokens.Count == 0) return;
        bool chord = tokens.Count > 1 && tokens.Take(tokens.Count - 1).All(t => t.Action.Type == ActionType.Key && PortableBuilder.ModifierBit(t.Action.Param2) >= 0)
                     && tokens[^1].Action.Type == ActionType.Key && PortableBuilder.ModifierBit(tokens[^1].Action.Param2) < 0;
        if (chord)
        {
            byte mask = 0;
            foreach (var t in tokens.Take(tokens.Count - 1)) mask |= (byte)(1 << PortableBuilder.ModifierBit(t.Action.Param2));
            keys.Add(KeycodeTable.WrapWithMods(mask, KeycodeTable.KeyToken(tokens[^1].Action.Param2)));
            return;
        }
        if (tokens.Count > 1) notes.Add(Loc.T("同時に押す指定を、順にタップする動きにしました", "keys pressed together were changed to be tapped in order"));
        foreach (var t in tokens) keys.Add(t.Token);
    }

    private const string Unshifted = "abcdefghijklmnopqrstuvwxyz1234567890 -=[]\\;',./`";
    private const string ShiftedFrom = "!@#$%^&*()_+{}|:\"<>?~";
    private const string ShiftedTo = "1234567890-=[]\\;',./`";

    /// <summary>文字 → US 配列でそれを打つキー（修飾キーつきを含む）。打てなければ null。</summary>
    public static string? AsciiToToken(char ch)
    {
        if (ch is >= 'A' and <= 'Z') return $"LSFT(KC_{ch})";
        if (ch == '\n') return "KC_ENTER";
        if (ch == '\t') return "KC_TAB";
        int i = Unshifted.IndexOf(ch);
        if (i >= 0) return TokenOfPlainChar(ch);
        int j = ShiftedFrom.IndexOf(ch);
        if (j >= 0)
        {
            string? plain = TokenOfPlainChar(ShiftedTo[j]);
            return plain == null ? null : $"LSFT({plain})";
        }
        return null;
    }

    private static string? TokenOfPlainChar(char ch) => ch switch
    {
        >= 'a' and <= 'z' => $"KC_{char.ToUpperInvariant(ch)}",
        >= '0' and <= '9' => $"KC_{ch}",
        ' ' => "KC_SPACE", '-' => "KC_MINUS", '=' => "KC_EQUAL", '[' => "KC_LBRACKET", ']' => "KC_RBRACKET", '\\' => "KC_BSLASH",
        ';' => "KC_SCOLON", '\'' => "KC_QUOTE", ',' => "KC_COMMA", '.' => "KC_DOT", '/' => "KC_SLASH", '`' => "KC_GRAVE",
        _ => null,
    };
}
