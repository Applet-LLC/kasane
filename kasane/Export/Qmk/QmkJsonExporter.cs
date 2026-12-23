using Kasane.Import;
using Kasane.Import.Qmk;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Export.Qmk;

public sealed class QmkExportOptions
{
    /// <summary>テンプレートの、ファームウェアだけのキー（MO(1)・QK_BOOT など）を残す。</summary>
    public bool KeepFirmwareKeys { get; set; } = true;
    /// <summary>keymap の名前（keymap.json の keymap。keymaps\&lt;名前&gt; のフォルダ名）。</summary>
    public string KeymapName { get; set; } = "kasane";
    /// <summary>keymap.c などの先頭に、SPDX-License-Identifier: GPL-2.0-or-later を付ける（QMK に入れて GPL のファームウェアとしてビルドされるため。既定はオン）。</summary>
    public bool SpdxHeader { get; set; } = true;
}

/// <summary>keymap.c 一式の書き出しの結果（フォルダに置くファイル）。</summary>
public sealed class QmkCExport
{
    public ExportConversion Conversion { get; init; } = new();
    /// <summary>フォルダの中の相対パス → 中身（UTF-8・LF）。</summary>
    public List<(string RelativePath, string Text)> Files { get; } = new();
}

/// <summary>
/// kasane の設定（<see cref="PortableKeyboard"/>）を、QMK の keymap.json にする。位置 → 物理キーの対応（<see cref="QmkBoardMap"/>）が要る
/// （テンプレートの keymap.json か、ブリッジの結果）。keymap.json に書けないもの（タップダンス・コンボ・キー置換・タイミング・ヘルパー動作など）は、
/// 報告に出す（タップダンス・コンボ・キー置換・タイミングは、keymap.c 一式の書き出しで書ける）。
/// </summary>
public static class QmkJsonExporter
{
    public static ExportConversion Export(PortableKeyboard kb, QmkBoardMap map, QmkExportOptions? options = null, string? keyboardLabel = null)
    {
        options ??= new QmkExportOptions();
        var result = new ExportConversion();
        void Say(ConvLevel level, string text) => result.Lines.Add(new ConvLine(level, null, text));

        if (string.IsNullOrWhiteSpace(map.Keyboard) || string.IsNullOrWhiteSpace(map.Layout))
        {
            Say(ConvLevel.Error, Loc.T("キーボードの名前とレイアウト名が分かりません。テンプレートの keymap.json(keyboard と layout があるもの)か、ブリッジでキーボードを選んでください",
                                       "The keyboard name and layout name are unknown. Choose a template keymap.json (one with keyboard and layout) or pick the keyboard with the bridge"));
            return result;
        }
        if (map.Count == 0) { Say(ConvLevel.Error, Loc.T("位置の対応表が空です", "The position map is empty")); return result; }

        var layers = (kb.Layers ?? new List<PortableLayer>()).OrderBy(l => l.Index).ToList();
        if (layers.Count == 0) { Say(ConvLevel.Error, Loc.T("書き出すレイヤーがありません", "There are no layers to export")); return result; }
        int layerCount = Math.Max(layers.Max(l => l.Index) + 1, options.KeepFirmwareKeys ? map.Template.Count : 0);
        if (layerCount > 32) { Say(ConvLevel.Error, Loc.T($"レイヤーが{layerCount}枚になります。QMK は 32 枚までです", $"That would be {layerCount} layers; QMK allows up to 32")); return result; }

        var byIndex = layers.ToDictionary(l => l.Index);
        var outLayers = BuildLayerRows(byIndex, map, options, forJson: true, layerCount, Say, out int converted, out var firmwareOverlap);
        Say(ConvLevel.Converted, Loc.T($"キーの割り当て {converted} 個を書き出しました(レイヤー{outLayers.Count}枚、位置{map.Count}個)", $"Exported {converted} key assignment(s) ({outLayers.Count} layer(s), {map.Count} positions)"));
        if (firmwareOverlap.Count > 0)
            Say(ConvLevel.Approximated, Loc.T($"テンプレートの MO(n) が、kasane で使っているレイヤーと重なっています。レイヤーの番号の意味を確かめてください: {string.Join(", ", firmwareOverlap.Take(8))}", $"MO(n) keys of the template overlap layers used in kasane. Check what the layer numbers mean: {string.Join(", ", firmwareOverlap.Take(8))}"));
        bool hasBoot = outLayers.Any(r => r.Any(k => k is "QK_BOOT" or "QK_BOOTLOADER"));
        if (options.KeepFirmwareKeys && map.Template.Any(r => r.Any(k => k is "QK_BOOT" or "QK_BOOTLOADER")) && !hasBoot)
            Say(ConvLevel.Approximated, Loc.T("QK_BOOT(書き込みモードに入るキー)が無くなりました。次に書き込むときは、ブートマジックかリセットボタンが要ります", "QK_BOOT (the key that enters flashing mode) is gone. To flash again you will need the boot magic or the reset button"));

        var macros = MacroList(kb, Say);
        ReportUnsupported(kb, Say);

        string notes = Loc.T("kasane から書き出した keymap.json", "keymap.json exported from kasane") + (string.IsNullOrWhiteSpace(keyboardLabel) ? "" : " (" + keyboardLabel + ")");
        result.Text = QmkKeymapData.Write(notes, map.Keyboard!, options.KeymapName, map.Layout!, outLayers, macros);
        return result;
    }

    /// <summary>
    /// レイヤーごとの、位置順のキーコードにする（keymap.json と keymap.c で共通）。
    ///  - 位置の物理キーに kasane の割り当てがあれば、それを QMK の名前にする。
    ///  - 割り当てが無ければ、テンプレートの値（レイヤー 0 で、テンプレートも無ければ、そのキー自身。レイヤー 1 以降は KC_TRNS）。
    ///  - ファームウェアだけのキーは、テンプレートの値を残す（<see cref="QmkExportOptions.KeepFirmwareKeys"/>）。
    /// </summary>
    internal static List<IReadOnlyList<string>> BuildLayerRows(Dictionary<int, PortableLayer> byIndex, QmkBoardMap map, QmkExportOptions options, bool forJson, int layerCount,
                                                               Action<ConvLevel, string> say, out int converted, out List<string> firmwareOverlap)
    {
        var outLayers = new List<IReadOnlyList<string>>();
        firmwareOverlap = new List<string>();
        var unconverted = new HashSet<string>(StringComparer.Ordinal);
        converted = 0;
        for (int l = 0; l < layerCount; l++)
        {
            byIndex.TryGetValue(l, out var layer);
            var row = new List<string>(map.Count);
            for (int pos = 0; pos < map.Count; pos++)
            {
                string? tmpl = options.KeepFirmwareKeys && l < map.Template.Count && pos < map.Template[l].Count ? map.Template[l][pos] : null;
                string fallback = tmpl ?? (l == 0 ? "KC_NO" : "KC_TRNS");
                if (map.Identity[pos] is not ushort sc)
                {
                    // ファームウェアだけのキー: テンプレートの値を残す。kasane 側でレイヤーが使われていれば、番号の重なりを報告する。
                    row.Add(fallback);
                    if (tmpl != null && l > 0 && byIndex.ContainsKey(l) && QmkKeycodes.ToKasane(tmpl).Text is { } kt && kt.StartsWith("MO(", StringComparison.Ordinal))
                        firmwareOverlap.Add($"layers[{l}][{pos}]={tmpl}");
                    continue;
                }
                string? token = null;
                if (layer != null && layer.Keys.TryGetValue(PortableExporter.ScName(sc), out var t)) token = t;
                if (token == null || token == "KC_TRNS")
                {
                    row.Add(l == 0 && tmpl == null ? QmkKeycodes.NameForScanCode(sc) ?? "KC_NO" : fallback);
                    continue;
                }
                if (l == 0 && token == KeycodeTable.KeyToken(sc) && tmpl != null) { row.Add(tmpl); continue; } // 変えていないキーは、テンプレートのまま(LT などを壊さない)
                var q = QmkKeycodes.ToQmk(token, forJson);
                if (!q.Ok)
                {
                    if (unconverted.Add($"{l}:{token}")) say(ConvLevel.Skipped, $"{Loc.T($"レイヤー{l} {KeycodeTable.KeyToken(sc)}", $"Layer {l} {KeycodeTable.KeyToken(sc)}")}: {q.Message}");
                    row.Add(fallback);
                    continue;
                }
                row.Add(q.Text!);
                converted++;
            }
            outLayers.Add(row);
        }
        return outLayers;
    }

    // マクロ n は macros[n]。使っていない番号は空にする。
    private static List<IReadOnlyList<QmkMacroItem>>? MacroList(PortableKeyboard kb, Action<ConvLevel, string> say)
    {
        var defs = (kb.Macros ?? new List<MacroDef>()).Where(m => !m.Disabled && m.Keys.Count > 0).OrderBy(m => m.Id).ToList();
        if (defs.Count == 0) return null;
        var list = new List<IReadOnlyList<QmkMacroItem>>();
        foreach (var m in defs)
        {
            if (m.Id >= QmkKeymapData.MaxMacros) { say(ConvLevel.Skipped, Loc.T($"MACRO({m.Id}): QMK の keymap.json は{QmkKeymapData.MaxMacros}個(0〜{QmkKeymapData.MaxMacros - 1})までです", $"MACRO({m.Id}): QMK's keymap.json allows {QmkKeymapData.MaxMacros} (0 to {QmkKeymapData.MaxMacros - 1})")); continue; }
            while (list.Count < m.Id) list.Add(new List<QmkMacroItem>());
            var items = new List<QmkMacroItem>();
            foreach (string key in m.Keys)
            {
                if (!KeycodeTable.TryResolve(key, out var a, out _) || a.Type is not (ActionType.Key or ActionType.ModdedKey))
                { say(ConvLevel.Skipped, Loc.T($"MACRO({m.Id}): {key} は、キー以外のため省きました", $"MACRO({m.Id}): {key} was omitted because it is not a key")); continue; }
                string? name = QmkKeycodes.NameForScanCode(a.Param2);
                if (name == null) { say(ConvLevel.Skipped, Loc.T($"MACRO({m.Id}): {key} は、QMK に名前が無いため省きました", $"MACRO({m.Id}): {key} was omitted because QMK has no name for it")); continue; }
                var codes = new List<string>();
                if (a.Type == ActionType.ModdedKey)
                    for (int bit = 0; bit < 8; bit++) if ((a.Param1 & (1 << bit)) != 0) codes.Add(QmkKeycodes.ModMacroName(bit));
                codes.Add(QmkKeycodes.StripKc(name));
                items.Add(new QmkMacroItem(null, "tap", codes, null));
            }
            if (list.Count == m.Id) list.Add(items); else list[m.Id] = items;
        }
        say(ConvLevel.Converted, Loc.T($"マクロ {defs.Count} 個を書き出しました(QK_MACRO_n)", $"Exported {defs.Count} macro(s) (QK_MACRO_n)"));
        return list;
    }

    internal static void ReportUnsupported(PortableKeyboard kb, Action<ConvLevel, string> say, bool forC = false)
    {
        string hint = Loc.T("(keymap.c 一式の書き出しなら書けます)", "(keymap.c files can express it)");
        if (forC) goto helper; // keymap.c 一式は、タップダンス・コンボ・キー置換・タイミングを書ける
        int td = kb.TapDances?.Count(t => !t.Disabled) ?? 0, co = kb.Combos?.Count(c => !c.Disabled) ?? 0, ko = kb.KeyOverrides?.Count(o => !o.Disabled) ?? 0;
        if (td > 0) say(ConvLevel.Skipped, Loc.T($"タップダンス {td} 件は keymap.json に書けません{hint}", $"{td} tap dance(s) cannot be written in keymap.json {hint}"));
        if (co > 0) say(ConvLevel.Skipped, Loc.T($"コンボ {co} 件は keymap.json に書けません{hint}", $"{co} combo(s) cannot be written in keymap.json {hint}"));
        if (ko > 0) say(ConvLevel.Skipped, Loc.T($"キー置換 {ko} 件は keymap.json に書けません{hint}", $"{ko} key override(s) cannot be written in keymap.json {hint}"));
        if (kb.Timing is { } t && (t.TapTermMs > 0 || t.ComboTermMs > 0 || t.TapDanceTermMs > 0 || t.TapHoldMode > 0 || t.QuickTapTermMs > 0 || t.TappingToggle > 0))
            say(ConvLevel.Skipped, Loc.T($"タイミング(タップホールドの時間・判定方式など)は keymap.json に書けません{hint}", $"Timing (tap-hold time, decision mode and so on) cannot be written in keymap.json {hint}"));
    helper:
        var h = kb.Helper;
        if (h != null && h.Actions.Count > 0) say(ConvLevel.Skipped, Loc.T($"ヘルパー動作({h.Actions.Count}件)は QMK に書き出せません", $"Helper actions ({h.Actions.Count}) cannot be exported to QMK"));
        if (h != null && h.AppLayerRules.Count > 0) say(ConvLevel.Skipped, Loc.T($"アプリ別レイヤーの規則({h.AppLayerRules.Count}件)は QMK に書き出せません", $"Per-app layer rules ({h.AppLayerRules.Count}) cannot be exported to QMK"));
        if (h != null && h.Triggers.Count > 0) say(ConvLevel.Skipped, Loc.T($"ヘルパーのトリガー({h.Triggers.Count}件)は QMK に書き出せません", $"Helper triggers ({h.Triggers.Count}) cannot be exported to QMK"));
        if (h?.ImeLayers != null && h.ImeLayers.IsActive) say(ConvLevel.Skipped, Loc.T("IME とレイヤーの連動は QMK に書き出せません", "The IME / layer link cannot be exported to QMK"));
        if (kb.Debounces?.Any(d => !d.Disabled) == true) say(ConvLevel.Skipped, Loc.T("チャタリング防止は QMK に書き出せません(ファームウェアのデバウンスの設定を使ってください)", "Debounce entries cannot be exported to QMK (use the firmware's debounce setting)"));
        if (kb.Nicola != null) say(ConvLevel.Skipped, Loc.T("NICOLA(親指シフト)の設定は QMK に書き出せません", "NICOLA (thumb shift) settings cannot be exported to QMK"));
        if (kb.KanaLayout != null) say(ConvLevel.Skipped, Loc.T("かな配列は QMK に書き出せません", "Kana layouts cannot be exported to QMK"));
    }
}
