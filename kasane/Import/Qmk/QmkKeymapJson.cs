using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Kasane.Model;

namespace Kasane.Import.Qmk;

/// <summary>keymap.json のマクロの 1 項目（文字列、または action つきのオブジェクト）。</summary>
public sealed record QmkMacroItem(string? Text, string? Action, List<string> Keycodes, int? Duration);

/// <summary>
/// QMK の keymap.json（QMK Configurator が書き出すもの）。docs.qmk.fm の feature_macros・configurator_architecture で確かめた形だけを読む:
/// keyboard・keymap・layout・layers（文字列の配列の配列）・macros（最大 32 個。文字列か、action が tap / down / up / delay / beep のオブジェクト）・host_language。
/// config は、docs に書かれていないので読まない（あれば報告する）。
/// </summary>
public sealed class QmkKeymapData
{
    public string? Keyboard { get; set; }
    public string? Keymap { get; set; }
    public string? Layout { get; set; }
    public string? HostLanguage { get; set; }
    public List<List<string>> Layers { get; set; } = new();
    public List<List<QmkMacroItem>> Macros { get; set; } = new();
    /// <summary>読まなかったトップレベルの項目（config など）。</summary>
    public List<string> IgnoredKeys { get; set; } = new();

    public const int MaxMacros = 32;

    public static bool TryParse(string json, out QmkKeymapData? data, out string? error)
    {
        data = null;
        error = null;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { error = Loc.T("keymap.json の形ではありません(最上位がオブジェクトではありません)", "This is not a keymap.json (the top level is not an object)"); return false; }

            var d = new QmkKeymapData();
            foreach (var p in root.EnumerateObject())
            {
                switch (p.Name)
                {
                    case "keyboard": d.Keyboard = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null; break;
                    case "keymap": d.Keymap = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null; break;
                    case "layout":
                        if (p.Value.ValueKind == JsonValueKind.Array)
                        {
                            error = Loc.T("これは KeymapTool 用の keymap.json(layout がレイヤーの配列)です。QMK の keymap.json ではありません。「KeymapTool 用 JSON」の取り込みは、エクスポート／インポートの画面ではなく、コマンド版の --apply-simple を使ってください",
                                          "This is the keymap.json for KeymapTool (layout is an array of layers), not a QMK keymap.json. Use the command-line --apply-simple for it");
                            return false;
                        }
                        d.Layout = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null;
                        break;
                    case "host_language": d.HostLanguage = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null; break;
                    case "layers":
                        if (p.Value.ValueKind != JsonValueKind.Array) { error = Loc.T("layers が配列ではありません", "layers is not an array"); return false; }
                        foreach (var layer in p.Value.EnumerateArray())
                        {
                            if (layer.ValueKind != JsonValueKind.Array) { error = Loc.T("layers の中に、配列でないものがあります", "layers contains something that is not an array"); return false; }
                            var keys = new List<string>();
                            foreach (var k in layer.EnumerateArray())
                                keys.Add(k.ValueKind == JsonValueKind.String ? k.GetString() ?? "" : k.ToString());
                            d.Layers.Add(keys);
                        }
                        break;
                    case "macros":
                        if (p.Value.ValueKind != JsonValueKind.Array) { error = Loc.T("macros が配列ではありません", "macros is not an array"); return false; }
                        foreach (var m in p.Value.EnumerateArray()) d.Macros.Add(ParseMacro(m));
                        break;
                    case "version": case "notes": case "documentation": case "author": case "keymap_name": break;
                    default: d.IgnoredKeys.Add(p.Name); break;
                }
            }
            if (d.Layers.Count == 0) { error = Loc.T("layers がありません。QMK の keymap.json ではないようです", "There is no layers. This does not look like a QMK keymap.json"); return false; }
            data = d;
            return true;
        }
        catch (JsonException ex)
        {
            error = ex.LineNumber is long line
                ? Loc.T($"JSON として読めません({line + 1}行目付近)", $"Cannot read this as JSON (near line {line + 1})")
                : Loc.T("JSON として読めません", "Cannot read this as JSON");
            return false;
        }
    }

    private static List<QmkMacroItem> ParseMacro(JsonElement m)
    {
        var items = new List<QmkMacroItem>();
        if (m.ValueKind != JsonValueKind.Array) return items;
        foreach (var it in m.EnumerateArray())
        {
            if (it.ValueKind == JsonValueKind.String) { items.Add(new QmkMacroItem(it.GetString(), null, new List<string>(), null)); continue; }
            if (it.ValueKind != JsonValueKind.Object) continue;
            string? action = it.TryGetProperty("action", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
            var codes = new List<string>();
            if (it.TryGetProperty("keycodes", out var kc) && kc.ValueKind == JsonValueKind.Array)
                foreach (var k in kc.EnumerateArray()) if (k.ValueKind == JsonValueKind.String) codes.Add(k.GetString() ?? "");
            int? dur = it.TryGetProperty("duration", out var du) && du.TryGetInt32(out int n) ? n : null;
            items.Add(new QmkMacroItem(null, action ?? "", codes, dur));
        }
        return items;
    }

    // ------------------------------------------------------------------
    // 書き出し
    // ------------------------------------------------------------------

    private static string Q(string s) => JsonSerializer.Serialize(s, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    /// <summary>keymap.json の文字列にする（UTF-8・LF）。layers は 1 行に 10 個ずつ並べて読みやすくする。</summary>
    public static string Write(string notes, string keyboard, string keymap, string layout, IReadOnlyList<IReadOnlyList<string>> layers, IReadOnlyList<IReadOnlyList<QmkMacroItem>>? macros)
    {
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append("  \"version\": 1,\n");
        sb.Append("  \"notes\": ").Append(Q(notes)).Append(",\n");
        sb.Append("  \"keyboard\": ").Append(Q(keyboard)).Append(",\n");
        sb.Append("  \"keymap\": ").Append(Q(keymap)).Append(",\n");
        sb.Append("  \"layout\": ").Append(Q(layout)).Append(",\n");
        sb.Append("  \"layers\": [\n");
        for (int l = 0; l < layers.Count; l++)
        {
            sb.Append("    [\n");
            var keys = layers[l];
            for (int i = 0; i < keys.Count; i += 10)
            {
                sb.Append("      ");
                sb.Append(string.Join(", ", keys.Skip(i).Take(10).Select(Q)));
                sb.Append(i + 10 < keys.Count ? ",\n" : "\n");
            }
            sb.Append("    ]").Append(l + 1 < layers.Count ? ",\n" : "\n");
        }
        sb.Append("  ]");
        if (macros is { Count: > 0 })
        {
            sb.Append(",\n  \"macros\": [\n");
            for (int m = 0; m < macros.Count; m++)
            {
                sb.Append("    [");
                sb.Append(string.Join(", ", macros[m].Select(MacroItemJson)));
                sb.Append(']').Append(m + 1 < macros.Count ? ",\n" : "\n");
            }
            sb.Append("  ]");
        }
        sb.Append("\n}\n");
        return sb.ToString();
    }

    private static string MacroItemJson(QmkMacroItem it)
    {
        if (it.Text != null) return Q(it.Text);
        var sb = new StringBuilder("{ \"action\": ").Append(Q(it.Action ?? ""));
        if (it.Keycodes.Count > 0) sb.Append(", \"keycodes\": [").Append(string.Join(", ", it.Keycodes.Select(Q))).Append(']');
        if (it.Duration is int d) sb.Append(", \"duration\": ").Append(d);
        return sb.Append(" }").ToString();
    }
}
