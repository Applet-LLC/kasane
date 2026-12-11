using System.IO;
using System.Text.Json;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Import.Karabiner;

public sealed class KarabinerImportOptions
{
    public MacModifierMap ModifierMap { get; set; } = MacModifierMap.CommandToWin;
    /// <summary>karabiner.json のとき、使うプロファイルの名前。null なら selected のもの（無ければ1つ目）。</summary>
    public string? Profile { get; set; }
}

public sealed record KarabinerProfile(string Name, bool Selected);

public static class KarabinerImporter
{
    private static readonly JsonDocumentOptions DocOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static ImportConversion ImportFile(string path, KarabinerImportOptions options)
    {
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ImportConversion.Failed(Loc.T($"{path} を読めません: {ex.Message}", $"Cannot read {path}: {ex.Message}"));
        }
        return ImportText(path, text, options);
    }

    public static ImportConversion ImportText(string path, string text, KarabinerImportOptions options)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text, DocOptions); }
        catch (JsonException ex)
        {
            return ImportConversion.Failed(Loc.T($"JSON として読めません: {ex.Message}", $"Cannot read as JSON: {ex.Message}"));
        }
        using (doc) return new KarabinerConverter(Path.GetFileName(path), options).Convert(doc.RootElement);
    }

    /// <summary>karabiner.json のプロファイルの一覧（ルールファイルなら空）。</summary>
    public static List<KarabinerProfile> ListProfiles(string text)
    {
        var list = new List<KarabinerProfile>();
        try
        {
            using var doc = JsonDocument.Parse(text, DocOptions);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("profiles", out var profiles) && profiles.ValueKind == JsonValueKind.Array)
                foreach (var p in profiles.EnumerateArray())
                    list.Add(new KarabinerProfile(KarabinerConverter.Str(p, "name") ?? "", p.TryGetProperty("selected", out var s) && s.ValueKind == JsonValueKind.True));
        }
        catch (JsonException) { }
        return list;
    }
}

/// <summary>
/// Karabiner-Elements の設定（karabiner.json か、complex_modifications のルールファイル）を、kasane の交換モデルに変換する。
/// 考え方は docs/IMPORT-KARABINER.md。押している間だけ変数を1にする manipulator（set_variable と to_after_key_up）は MO / LT に、
/// variable_if 条件のついた manipulator は、その変数のレイヤーの割り当てにする（変数ごとに、出てきた順にレイヤー1、2 …）。
/// Karabiner は上の manipulator が先に当たるので、同じレイヤーの同じキーは、先に出てきたものを使う。
/// </summary>
internal sealed class KarabinerConverter
{
    private readonly string _file;
    private readonly KarabinerImportOptions _o;
    private readonly List<ConvLine> _lines = new();
    private readonly PortableBuilder _b = new();
    private readonly Dictionary<string, int> _varLayer = new(StringComparer.Ordinal);
    private readonly HashSet<(int Layer, ushort Sc)> _taken = new();
    private readonly List<int> _aloneTimeouts = new();
    private readonly List<int> _simultaneousTimeouts = new();

    public KarabinerConverter(string file, KarabinerImportOptions options)
    {
        _file = file;
        _o = options;
    }

    private void Say(ConvLevel level, SourceRef? src, string text) => _lines.Add(new ConvLine(level, src, text));
    private SourceRef At(string path) => new(_file, 0, path);

    internal static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool TryObj(JsonElement e, string name, out JsonElement v)
    {
        v = default;
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out v) && v.ValueKind == JsonValueKind.Object;
    }

    private static IEnumerable<JsonElement> Arr(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : v.ValueKind == JsonValueKind.Object ? new[] { v } : Enumerable.Empty<JsonElement>()
            : Enumerable.Empty<JsonElement>();

    private static int? Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;

    public ImportConversion Convert(JsonElement root)
    {
        var file = PortableExporter.NewFile(PortableScope.Keyboard);
        file.App = "karabiner import: " + _file;
        var conversion = new ImportConversion { File = file };

        var rules = new List<(JsonElement Rule, string Path)>();
        if (root.ValueKind != JsonValueKind.Object)
        {
            Say(ConvLevel.Error, null, Loc.T("Karabiner の設定ではありません(JSON のいちばん外側がオブジェクトではありません)", "This is not a Karabiner configuration (the outermost JSON value is not an object)"));
        }
        else if (root.TryGetProperty("profiles", out var profiles) && profiles.ValueKind == JsonValueKind.Array)
        {
            ReadProfile(profiles, rules);
        }
        else if (root.TryGetProperty("rules", out _))
        {
            if (Str(root, "title") is { } title) Say(ConvLevel.Info, null, Loc.T($"ルールファイル「{title}」を読みます", $"Reading the rule file \"{title}\""));
            int i = 0;
            foreach (var r in Arr(root, "rules")) rules.Add((r, $"rules[{i++}]"));
        }
        else if (root.TryGetProperty("manipulators", out _))
        {
            rules.Add((root, "rule"));
        }
        else
        {
            Say(ConvLevel.Error, null, Loc.T("Karabiner の設定ではありません(profiles も rules もありません)", "This is not a Karabiner configuration (there are neither profiles nor rules)"));
        }

        // 1. レイヤーにする変数を集める（条件と、押している間だけ立てる set_variable）
        var vars = new List<(string Name, SourceRef Src)>();
        foreach (var (rule, path) in rules)
        {
            int j = 0;
            foreach (var m in Arr(rule, "manipulators"))
            {
                foreach (var c in Arr(m, "conditions"))
                    if (Str(c, "type") == "variable_if" && Str(c, "name") is { } n && IsOn(c)) vars.Add((n, At($"{path}.manipulators[{j}]")));
                foreach (var ev in Arr(m, "to"))
                    if (TryObj(ev, "set_variable", out var sv) && Str(sv, "name") is { } n && IsOn(sv)) vars.Add((n, At($"{path}.manipulators[{j}]")));
                j++;
            }
        }
        // kasane が書き出した変数（kasane_layer_N）は、もとの番号のレイヤーに戻す。ほかの変数は、出てきた順に空いている番号へ。
        foreach (var (name, _) in vars)
        {
            var match = System.Text.RegularExpressions.Regex.Match(name, @"^kasane_layer_(\d+)$");
            if (match.Success && int.TryParse(match.Groups[1].Value, out int n) && n is > 0 and < KbdLayerClient.MaxLayers
                && !_varLayer.ContainsKey(name) && !_varLayer.ContainsValue(n))
            {
                _varLayer[name] = n;
                _b.SetLayerName(n, name);
            }
        }
        foreach (var (name, src) in vars) AllocLayer(name, src);

        // 2. manipulator
        foreach (var (rule, path) in rules)
        {
            string desc = Str(rule, "description") ?? path;
            if (rule.TryGetProperty("enabled", out var en) && en.ValueKind == JsonValueKind.False)
            {
                Say(ConvLevel.Info, At(path), Loc.T($"「{desc}」は無効にしてあるため変換しません", $"\"{desc}\" is not converted because it is disabled"));
                continue;
            }
            int j = 0;
            foreach (var m in Arr(rule, "manipulators"))
            {
                ConvertManipulator(m, At($"{path}.manipulators[{j}]"), desc);
                j++;
            }
        }

        ConvertSimple();
        ApplyTiming();
        file.Keyboards.Add(_b.Build());
        conversion.Lines.AddRange(_lines.Distinct());
        return conversion;
    }

    private void ReadProfile(JsonElement profiles, List<(JsonElement Rule, string Path)> rules)
    {
        var list = profiles.EnumerateArray().Select((p, i) => (P: p, I: i)).ToList();
        if (list.Count == 0) { Say(ConvLevel.Error, null, Loc.T("プロファイルがありません", "There are no profiles")); return; }
        var chosen = _o.Profile != null
            ? list.FirstOrDefault(x => Str(x.P, "name") == _o.Profile)
            : list.FirstOrDefault(x => x.P.TryGetProperty("selected", out var s) && s.ValueKind == JsonValueKind.True);
        if (chosen.P.ValueKind == JsonValueKind.Undefined)
        {
            if (_o.Profile != null) Say(ConvLevel.Info, null, Loc.T($"プロファイル「{_o.Profile}」が無いため、1つ目を使います", $"Profile \"{_o.Profile}\" does not exist, so the first one is used"));
            chosen = list[0];
        }
        var p = chosen.P;
        string ppath = $"profiles[{chosen.I}]";
        Say(ConvLevel.Info, null, Loc.T($"プロファイル「{Str(p, "name")}」を読みます", $"Reading the profile \"{Str(p, "name")}\""));

        if (TryObj(p, "complex_modifications", out var cm))
        {
            if (TryObj(cm, "parameters", out var prm)) ReadParameters(prm);
            int i = 0;
            foreach (var r in Arr(cm, "rules")) rules.Add((r, $"{ppath}.complex_modifications.rules[{i++}]"));
        }

        // simple_modifications は、complex_modifications より後に効く（Karabiner と同じ）ので、ルールのあとでレイヤー0 の空いているキーに置く。
        int k = 0;
        foreach (var sm in Arr(p, "simple_modifications"))
        {
            _pendingSimple.Add((sm, At($"{ppath}.simple_modifications[{k++}]")));
        }
        if (Arr(p, "fn_function_keys").Any())
            Say(ConvLevel.Info, At($"{ppath}.fn_function_keys"), Loc.T("fn_function_keys(ファンクションキーの割り当て)は変換しません", "fn_function_keys (function key assignments) are not converted"));
        int d = 0;
        foreach (var dev in Arr(p, "devices"))
        {
            if (Arr(dev, "simple_modifications").Any() || Arr(dev, "fn_function_keys").Any())
                Say(ConvLevel.Skipped, At($"{ppath}.devices[{d}]"), Loc.T("デバイスごとの simple_modifications は変換しません", "Per-device simple_modifications are not converted"));
            d++;
        }
    }

    private readonly List<(JsonElement Item, SourceRef Src)> _pendingSimple = new();

    private void ReadParameters(JsonElement prm)
    {
        if (Int(prm, "basic.to_if_alone_timeout_milliseconds") is int alone) _aloneTimeouts.Add(alone);
        if (Int(prm, "basic.simultaneous_threshold_milliseconds") is int sim) _simultaneousTimeouts.Add(sim);
    }

    private static bool IsOn(JsonElement e)
    {
        if (!e.TryGetProperty("value", out var v)) return false;
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.TryGetInt64(out long n) && n != 0,
            JsonValueKind.True => true,
            JsonValueKind.String => !string.IsNullOrEmpty(v.GetString()) && v.GetString() != "0",
            _ => false,
        };
    }

    private int? AllocLayer(string variable, SourceRef src)
    {
        if (_varLayer.TryGetValue(variable, out int existing)) return existing;
        int layer = Enumerable.Range(1, KbdLayerClient.MaxLayers - 1).FirstOrDefault(n => !_varLayer.ContainsValue(n));
        if (layer == 0)
        {
            Say(ConvLevel.Skipped, src, Loc.T($"レイヤーが{KbdLayerClient.MaxLayers}枚を超えるため、変数 {variable} はレイヤーにしません", $"Variable {variable} is not made into a layer because there would be more than {KbdLayerClient.MaxLayers} layers"));
            return null;
        }
        _varLayer[variable] = layer;
        _b.SetLayerName(layer, variable);
        return layer;
    }

    // ------------------------------------------------------------------
    // to のイベント
    // ------------------------------------------------------------------

    private enum PlanKind { Keys, LayerHold, LayerToggleOn, LayerOff, Helper, Sticky, Empty, Unsupported }

    private sealed class Plan
    {
        public PlanKind Kind { get; init; }
        public List<string> Keys { get; init; } = new();
        public List<(ushort Sc, byte Mods)> RawKeys { get; init; } = new();
        public int Layer { get; init; }
        public HelperActionBody? Body { get; init; }
        public byte Mods { get; init; }
        public string Reason { get; init; } = "";
        public List<string> Notes { get; } = new();

        public bool IsSingleKey => Kind == PlanKind.Keys && RawKeys.Count == 1;
        public bool IsPlainModifier => IsSingleKey && RawKeys[0].Mods == 0 && PortableBuilder.ModifierBit(RawKeys[0].Sc) >= 0;
        public bool IsPlainKey => IsSingleKey && RawKeys[0].Mods == 0;

        public static Plan Unsupported(string reason) => new() { Kind = PlanKind.Unsupported, Reason = reason };
    }

    private byte Mods(JsonElement ev, out string? unknown)
    {
        unknown = null;
        byte mask = 0;
        foreach (var m in Arr(ev, "modifiers"))
        {
            if (m.ValueKind != JsonValueKind.String) continue;
            string name = m.GetString()!;
            if (KarabinerKeys.ModifierMask(name, _o.ModifierMap) is byte b) mask |= b;
            else unknown ??= name;
        }
        return mask;
    }

    private Plan Events(IEnumerable<JsonElement> events, JsonElement manipulator, bool allowAfterKeyUp = true)
    {
        var list = events.ToList();
        if (list.Count == 0) return new Plan { Kind = PlanKind.Empty };
        var keys = new List<(ushort, byte)>();
        var notes = new List<string>();
        Plan? special = null;
        foreach (var ev in list)
        {
            string? keyName = Str(ev, "key_code") ?? Str(ev, "consumer_key_code");
            if (keyName != null)
            {
                if (KarabinerKeys.Find(keyName, _o.ModifierMap) is not ushort sc) return Plan.Unsupported(Loc.T($"キー「{keyName}」は kasane のキーに対応付けられません", $"The key \"{keyName}\" cannot be mapped to a kasane key"));
                byte mods = Mods(ev, out string? unknown);
                if (unknown != null) return Plan.Unsupported(Loc.T($"修飾キー「{unknown}」は対応しません", $"The modifier \"{unknown}\" is not supported"));
                keys.Add((sc, mods));
                if (ev.TryGetProperty("lazy", out _) || ev.TryGetProperty("repeat", out _) || ev.TryGetProperty("halt", out _) || ev.TryGetProperty("hold_down_milliseconds", out _))
                    notes.Add(Loc.T("lazy・repeat・halt・hold_down_milliseconds の指定は使いません", "lazy / repeat / halt / hold_down_milliseconds are not used"));
                continue;
            }
            if (TryObj(ev, "set_variable", out var sv) && Str(sv, "name") is { } varName)
            {
                if (list.Count != 1) return Plan.Unsupported(Loc.T("set_variable を、ほかのイベントと並べたものは対応しません", "set_variable together with other events is not supported"));
                bool on = IsOn(sv);
                int? layer = _varLayer.TryGetValue(varName, out int l) ? l : null;
                if (on && layer == null) return Plan.Unsupported(Loc.T($"変数 {varName} はレイヤーにできませんでした", $"The variable {varName} could not be made into a layer"));
                bool releasesOnKeyUp = Arr(manipulator, "to_after_key_up").Any(a => TryObj(a, "set_variable", out var s2) && Str(s2, "name") == varName && !IsOn(s2));
                if (!on) special = new Plan { Kind = PlanKind.LayerOff, Layer = layer ?? 0 };
                else special = new Plan { Kind = releasesOnKeyUp ? PlanKind.LayerHold : PlanKind.LayerToggleOn, Layer = layer!.Value };
                continue;
            }
            if (Str(ev, "shell_command") is { } cmd)
            {
                if (list.Count != 1) return Plan.Unsupported(Loc.T("shell_command を、ほかのイベントと並べたものは対応しません", "shell_command together with other events is not supported"));
                var p = new Plan { Kind = PlanKind.Helper, Body = new HelperActionBody { Type = HelperActionBody.Launch, Path = "cmd.exe", Args = "/c " + cmd } };
                p.Notes.Add(Loc.T("shell_command は macOS のコマンドなので、そのままでは動きません。ヘルパー動作の設定で直してください", "shell_command is a macOS command, so it will not work as is. Fix it in the helper action settings"));
                return p;
            }
            if (TryObj(ev, "sticky_modifier", out var sticky))
            {
                if (list.Count != 1) return Plan.Unsupported(Loc.T("sticky_modifier を、ほかのイベントと並べたものは対応しません", "sticky_modifier together with other events is not supported"));
                byte mask = 0;
                foreach (var prop in sticky.EnumerateObject())
                    if (KarabinerKeys.ModifierMask(prop.Name, _o.ModifierMap) is byte b) mask |= b;
                if (mask == 0) return Plan.Unsupported(Loc.T("sticky_modifier の修飾キーが読めません", "Cannot read the modifier of sticky_modifier"));
                var p = new Plan { Kind = PlanKind.Sticky, Mods = mask };
                p.Notes.Add(Loc.T("sticky_modifier は、ワンショットの修飾キー(OSM)にしました(on / off / toggle の区別はしません)", "sticky_modifier was made into a one-shot modifier (OSM) (on / off / toggle are not distinguished)"));
                return p;
            }
            string what = ev.ValueKind == JsonValueKind.Object ? string.Join(", ", ev.EnumerateObject().Select(x => x.Name)) : ev.ToString();
            return Plan.Unsupported(Loc.T($"イベント({what})は対応しません", $"The event ({what}) is not supported"));
        }
        if (special != null)
        {
            if (keys.Count > 0) return Plan.Unsupported(Loc.T("set_variable を、キーと並べたものは対応しません", "set_variable together with keys is not supported"));
            special.Notes.AddRange(notes);
            return special;
        }
        var plan = new Plan
        {
            Kind = PlanKind.Keys,
            RawKeys = keys,
            Keys = keys.Select(k => k.Item2 == 0 ? KeycodeTable.KeyToken(k.Item1) : KeycodeTable.WrapWithMods(k.Item2, KeycodeTable.KeyToken(k.Item1))).ToList(),
        };
        plan.Notes.AddRange(notes);
        return plan;
    }

    /// <summary>Plan を1つのトークンにする（キーの列はマクロ、ヘルパーは登録）。置けなければ null と理由。</summary>
    private string? TokenOf(Plan p, string label, out string? reason)
    {
        reason = null;
        switch (p.Kind)
        {
            case PlanKind.Keys:
                if (p.Keys.Count == 1) return p.Keys[0];
                var t = _b.Macro(p.Keys);
                if (t == null) reason = Loc.T($"マクロにできません(マクロが{KbdLayerClient.MaxMacroCount}個を超えるか、手順が{KbdLayerClient.MaxMacroSteps}を超えます)", $"Cannot be made into a macro (more than {KbdLayerClient.MaxMacroCount} macros, or more than {KbdLayerClient.MaxMacroSteps} steps)");
                else p.Notes.Add(Loc.T("複数のキーは、押したときに順に打つマクロにしました", "Multiple keys were made into a macro typed in order when pressed"));
                return t;
            case PlanKind.LayerHold: return $"MO({p.Layer})";
            case PlanKind.LayerToggleOn:
                p.Notes.Add(Loc.T("押すと変数を1にするだけの manipulator は、TG(切り替え)にしました", "A manipulator that only sets a variable to 1 was made into TG (toggle)"));
                return $"TG({p.Layer})";
            case PlanKind.Helper: return _b.Helper(p.Body!, label);
            case PlanKind.Sticky: return $"OSM({KeycodeTable.ModMaskToNames(p.Mods)})";
            case PlanKind.Empty: return "KC_NO";
            case PlanKind.LayerOff:
                reason = Loc.T("変数を0にするだけの manipulator は対応しません", "A manipulator that only sets a variable to 0 is not supported");
                return null;
            default:
                reason = p.Reason;
                return null;
        }
    }

    // ------------------------------------------------------------------
    // manipulator
    // ------------------------------------------------------------------

    private void ConvertManipulator(JsonElement m, SourceRef src, string desc)
    {
        string label = desc;
        if (Str(m, "type") is { } type && type != "basic")
        {
            Say(ConvLevel.Skipped, src, Loc.T($"{label}: type \"{type}\" は対応しません", $"{label}: type \"{type}\" is not supported"));
            return;
        }
        if (TryObj(m, "parameters", out var prm)) ReadParameters(prm);

        // 条件
        int layer = 0;
        var notes = new List<string>();
        foreach (var c in Arr(m, "conditions"))
        {
            string? ctype = Str(c, "type");
            if (ctype == "variable_if" && Str(c, "name") is { } n)
            {
                if (!IsOn(c)) { notes.Add(Loc.T($"条件 {n} = 0 は使いません", $"The condition {n} = 0 is not used")); continue; }
                if (!_varLayer.TryGetValue(n, out int l)) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: 変数 {n} のレイヤーがありません", $"{label}: there is no layer for the variable {n}")); return; }
                if (layer != 0 && layer != l) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: 2つの変数を組み合わせた条件は対応しません", $"{label}: conditions combining two variables are not supported")); return; }
                layer = l;
            }
            else if (ctype == "variable_unless")
            {
                notes.Add(Loc.T("variable_unless の条件は使いません", "The variable_unless condition is not used"));
            }
            else if (ctype is "frontmost_application_if" or "frontmost_application_unless")
            {
                var ids = Arr(c, "bundle_identifiers").Concat(Arr(c, "file_paths")).Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString());
                Say(ConvLevel.Skipped, src, Loc.T($"{label}: アプリの条件({ctype}: {string.Join(", ", ids)})は Windows のアプリに読み替えられないため変換しません。アプリ別レイヤーで作り直してください",
                                                  $"{label}: the app condition ({ctype}: {string.Join(", ", ids)}) cannot be mapped to Windows apps, so it is not converted. Recreate it with a per-app layer"));
                return;
            }
            else
            {
                Say(ConvLevel.Skipped, src, Loc.T($"{label}: 条件 {ctype} は対応しません", $"{label}: the condition {ctype} is not supported"));
                return;
            }
        }

        if (!TryObj(m, "from", out var from)) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: from がありません", $"{label}: there is no from")); return; }

        // 同時押し
        if (from.TryGetProperty("simultaneous", out var sim))
        {
            ConvertSimultaneous(m, from, sim, src, label, layer, notes);
            return;
        }

        string? keyName = Str(from, "key_code") ?? Str(from, "consumer_key_code");
        if (keyName == null)
        {
            string what = string.Join(", ", from.EnumerateObject().Select(p => p.Name));
            Say(ConvLevel.Skipped, src, Loc.T($"{label}: from({what})は対応しません(キーだけに対応します)", $"{label}: from ({what}) is not supported (only keys are supported)"));
            return;
        }
        if (KarabinerKeys.Find(keyName, _o.ModifierMap) is not ushort sc)
        {
            Say(ConvLevel.Skipped, src, Loc.T($"{label}: キー「{keyName}」は kasane のキーに対応付けられません", $"{label}: the key \"{keyName}\" cannot be mapped to a kasane key"));
            return;
        }
        byte mandatory = 0;
        if (TryObj(from, "modifiers", out var fm))
        {
            foreach (var x in Arr(fm, "mandatory"))
            {
                string name = x.GetString() ?? "";
                if (KarabinerKeys.ModifierMask(name, _o.ModifierMap) is byte b) mandatory |= b;
                else { Say(ConvLevel.Skipped, src, Loc.T($"{label}: 条件の修飾キー「{name}」は対応しません", $"{label}: the modifier \"{name}\" in the condition is not supported")); return; }
            }
        }
        label = $"{label} ({keyName})";

        foreach (var ignored in new[] { "to_delayed_action", "to_if_canceled", "to_if_invoked" })
            if (m.TryGetProperty(ignored, out _)) notes.Add(Loc.T($"{ignored} は使いません", $"{ignored} is not used"));

        var to = Events(Arr(m, "to"), m);
        var alone = Events(Arr(m, "to_if_alone"), m);
        var held = Events(Arr(m, "to_if_held_down"), m);
        if (Arr(m, "to_after_key_up").Any(a => !TryObj(a, "set_variable", out _)))
            notes.Add(Loc.T("to_after_key_up のキーは使いません", "Keys in to_after_key_up are not used"));

        string? token = Combine(to, alone, held, label, notes, out string? reason);
        if (token == null) { Say(ConvLevel.Skipped, src, $"{label}: {reason}"); return; }

        if (mandatory != 0)
        {
            AddOverride(sc, mandatory, token, layer, src, label, notes);
            return;
        }
        if (to.Kind == PlanKind.LayerOff && alone.Kind == PlanKind.Empty)
        {
            Say(ConvLevel.Info, src, Loc.T($"{label}: 変数を0に戻す manipulator は、TG がもう一度押すと戻すので読み飛ばしました", $"{label}: a manipulator that resets a variable to 0 was skipped because TG returns when pressed again"));
            return;
        }
        if (!_taken.Add((layer, sc)))
        {
            Say(ConvLevel.Skipped, src, Loc.T($"{label}: レイヤー{layer} のこのキーには、先の manipulator の割り当てがあります(Karabiner でも先のものが優先されます)", $"{label}: this key on layer {layer} already has an assignment from an earlier manipulator (Karabiner also gives priority to the earlier one)"));
            return;
        }
        _b.Set(layer, sc, token);
        Report(src, notes, Loc.T($"{label} → レイヤー{layer} {PortableExporter.ScName(sc)} = {token}", $"{label} → layer {layer} {PortableExporter.ScName(sc)} = {token}"));
    }

    private void Report(SourceRef src, List<string> notes, string text)
    {
        if (notes.Count == 0) Say(ConvLevel.Converted, src, text);
        else Say(ConvLevel.Approximated, src, text + " — " + string.Join(" / ", notes.Distinct()));
    }

    /// <summary>to・to_if_alone・to_if_held_down の組み合わせを、1つのトークンにする。</summary>
    private string? Combine(Plan to, Plan alone, Plan held, string label, List<string> notes, out string? reason)
    {
        string? token = CombineCore(to, alone, held, label, notes, out reason);
        // TokenOf がマクロなどの注記を足すので、組み合わせを決めたあとに集める（重複は報告のときに除く）。
        foreach (var p in new[] { to, alone, held }) notes.AddRange(p.Notes);
        return token;
    }

    private string? CombineCore(Plan to, Plan alone, Plan held, string label, List<string> notes, out string? reason)
    {
        reason = null;
        foreach (var p in new[] { to, alone, held })
            if (p.Kind == PlanKind.Unsupported) { reason = p.Reason; return null; }

        bool hasAlone = alone.Kind != PlanKind.Empty;
        bool hasHeld = held.Kind != PlanKind.Empty;
        string Mt(Plan hold, Plan tap) => $"MT({KeycodeTable.ModifierNames[PortableBuilder.ModifierBit(hold.RawKeys[0].Sc)]},{KeycodeTable.KeyToken(tap.RawKeys[0].Sc)})";

        if (!hasAlone && !hasHeld) return TokenOf(to, label, out reason);
        if (hasAlone && !hasHeld)
        {
            if (to.IsPlainModifier && alone.IsPlainKey) return Mt(to, alone);
            if (to.Kind == PlanKind.LayerHold && alone.IsPlainKey) return $"LT({to.Layer},{KeycodeTable.KeyToken(alone.RawKeys[0].Sc)})";
            if (to.Kind == PlanKind.Empty)
            {
                notes.Add(Loc.T("to が無く to_if_alone だけのものは、ふつうのキーにしました", "A manipulator with only to_if_alone (no to) was made into an ordinary key"));
                return TokenOf(alone, label, out reason);
            }
            return TapDance(alone, to, label, notes, out reason);
        }
        // to_if_held_down がある
        if (to.Kind != PlanKind.Empty) notes.Add(Loc.T("to_if_held_down と to を両方使うものは、to を使いません", "When both to_if_held_down and to are used, to is not used"));
        if (!hasAlone)
        {
            notes.Add(Loc.T("to_if_held_down だけのものは、ふつうのキーにしました(長押ししたときだけ出す動きは再現しません)", "A manipulator with only to_if_held_down was made into an ordinary key (output only on long press is not reproduced)"));
            return TokenOf(held, label, out reason);
        }
        notes.Add(Loc.T("to_if_held_down の長押しの判定は、kasane のタップとホールドの判定になります", "The long-press decision of to_if_held_down becomes kasane's tap/hold decision"));
        if (held.IsPlainModifier && alone.IsPlainKey) return Mt(held, alone);
        if (held.Kind == PlanKind.LayerHold && alone.IsPlainKey) return $"LT({held.Layer},{KeycodeTable.KeyToken(alone.RawKeys[0].Sc)})";
        return TapDance(alone, held, label, notes, out reason);
    }

    private string? TapDance(Plan tap, Plan hold, string label, List<string> notes, out string? reason)
    {
        var t = TokenOf(tap, label, out reason);
        if (t == null) return null;
        var h = TokenOf(hold, label, out reason);
        if (h == null) return null;
        var td = _b.TapDance(t, h);
        if (td == null) { reason = Loc.T($"タップダンスが{KbdLayerClient.MaxTapDanceCount}個を超えるため変換しません", $"Not converted because there would be more than {KbdLayerClient.MaxTapDanceCount} tap dances"); return null; }
        notes.Add(Loc.T("MT / LT にできない組み合わせのため、タップダンス(1回タップ・1回ホールド)にしました", "Made into a tap dance (single tap / single hold) because the combination cannot be MT / LT"));
        return td;
    }

    private void AddOverride(ushort sc, byte mandatory, string token, int layer, SourceRef src, string label, List<string> notes)
    {
        if (!KeycodeTable.TryResolve(token, out var a) || a.Type is not (ActionType.Key or ActionType.ModdedKey or ActionType.Macro))
        {
            Say(ConvLevel.Skipped, src, Loc.T($"{label}: 修飾キーつきの割り当ては、キー・修飾キーつきのキー・マクロだけをキー置換にできます({token})", $"{label}: an assignment with modifiers can be made into a key override only for a key, a key with modifiers or a macro ({token})"));
            return;
        }
        if ((mandatory & 0xF0) != 0) notes.Add(Loc.T("条件の修飾キーの左右は区別しません", "Left and right modifier keys are not distinguished in the condition"));
        if (_b.TryGet(0, sc, out var base0) && base0 != KeycodeTable.KeyToken(sc))
            notes.Add(Loc.T($"kasane のキー置換の条件は、レイヤーで置き換えたあとのキーです(このキーはレイヤー0 で {base0} になっています)", $"In kasane, a key override's condition is the key after layer remapping (this key is {base0} on layer 0)"));
        string mods = PortableBuilder.OverrideMods(mandatory);
        if (!_b.AddOverride(mods, KeycodeTable.KeyToken(sc), token, layer == 0 ? null : new List<int> { layer }))
        {
            Say(ConvLevel.Skipped, src, Loc.T($"{label}: キー置換が{KbdLayerClient.MaxKeyOverrideCount}個を超えるため変換しません", $"{label}: not converted because there would be more than {KbdLayerClient.MaxKeyOverrideCount} key overrides"));
            return;
        }
        Report(src, notes, Loc.T($"{label} + {mods} → キー置換 {token}", $"{label} + {mods} → key override {token}"));
    }

    private void ConvertSimultaneous(JsonElement m, JsonElement from, JsonElement sim, SourceRef src, string label, int layer, List<string> notes)
    {
        var keys = sim.ValueKind == JsonValueKind.Array ? sim.EnumerateArray().Select(k => Str(k, "key_code")).ToList() : new List<string?>();
        label = $"{label} (simultaneous {string.Join("+", keys)})";
        if (keys.Count != 2) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: {keys.Count}キーの同時押しは対応しません(2キーのみ)", $"{label}: pressing {keys.Count} keys at once is not supported (2 keys only)")); return; }
        var scs = keys.Select(k => k == null ? null : KarabinerKeys.Find(k, _o.ModifierMap)).ToList();
        if (scs.Any(s => s == null)) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: キーを kasane のキーに対応付けられません", $"{label}: the keys cannot be mapped to kasane keys")); return; }
        if (TryObj(from, "modifiers", out var fm) && Arr(fm, "mandatory").Any()) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: 修飾キーつきの同時押しは対応しません", $"{label}: simultaneous keys with modifiers are not supported")); return; }
        var to = Events(Arr(m, "to"), m);
        notes.AddRange(to.Notes);
        if (to.Kind != PlanKind.Keys) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: 出力は、キーかキーの列(マクロ)だけに対応します", $"{label}: only a key or a sequence of keys (macro) is supported as output")); return; }
        if (m.TryGetProperty("to_if_alone", out _) || m.TryGetProperty("to_if_held_down", out _)) notes.Add(Loc.T("同時押しの to_if_alone / to_if_held_down は使いません", "to_if_alone / to_if_held_down of simultaneous keys are not used"));
        if (TryObj(from, "simultaneous_options", out _)) notes.Add(Loc.T("simultaneous_options は使いません", "simultaneous_options are not used"));
        if (layer != 0) notes.Add(Loc.T("kasane のコンボはすべてのレイヤーで効きます(変数の条件は使いません)", "kasane combos work on all layers (the variable condition is not used)"));
        string? output = TokenOf(to, label, out string? reason);
        if (output == null) { Say(ConvLevel.Skipped, src, $"{label}: {reason}"); return; }
        if (!_b.AddCombo(scs[0]!.Value, scs[1]!.Value, output, out string? err)) { Say(ConvLevel.Skipped, src, $"{label}: {err}"); return; }
        Report(src, notes, Loc.T($"{label} → コンボ {output}", $"{label} → combo {output}"));
    }

    // ------------------------------------------------------------------
    // simple_modifications・タイミング
    // ------------------------------------------------------------------

    private void ConvertSimple()
    {
        foreach (var (item, src) in _pendingSimple)
        {
            string? fromName = TryObj(item, "from", out var f) ? Str(f, "key_code") ?? Str(f, "consumer_key_code") : null;
            string label = $"simple_modifications ({fromName})";
            if (fromName == null || KarabinerKeys.Find(fromName, _o.ModifierMap) is not ushort sc) { Say(ConvLevel.Skipped, src, Loc.T($"{label}: 元のキーが読めません", $"{label}: cannot read the source key")); continue; }
            var to = Events(Arr(item, "to"), item);
            var notes = new List<string>(to.Notes);
            string? token = TokenOf(to, label, out string? reason);
            if (token == null) { Say(ConvLevel.Skipped, src, $"{label}: {reason}"); continue; }
            if (!_taken.Add((0, sc)))
            {
                Say(ConvLevel.Info, src, Loc.T($"{label}: complex_modifications の割り当てが優先されるため使いません", $"{label}: not used because the complex_modifications assignment takes priority"));
                continue;
            }
            _b.Set(0, sc, token);
            Report(src, notes, Loc.T($"{label} → レイヤー0 {PortableExporter.ScName(sc)} = {token}", $"{label} → layer 0 {PortableExporter.ScName(sc)} = {token}"));
        }
    }

    private void ApplyTiming()
    {
        uint Pick(List<int> values) => values.Count == 0 ? 0 : (uint)Math.Clamp(values.GroupBy(v => v).OrderByDescending(g => g.Count()).First().Key, 1, 5000);
        var timing = new PortableTiming { TapTermMs = Pick(_aloneTimeouts), ComboTermMs = Pick(_simultaneousTimeouts) };
        if (timing.TapTermMs + timing.ComboTermMs > 0)
        {
            _b.Timing = timing;
            Say(ConvLevel.Approximated, null, Loc.T("to_if_alone_timeout_milliseconds をタップの時間に、simultaneous_threshold_milliseconds をコンボの時間にしました",
                                                    "to_if_alone_timeout_milliseconds was used as the tap time, and simultaneous_threshold_milliseconds as the combo time"));
        }
    }
}
