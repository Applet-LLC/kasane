using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kasane.Interop;
using Kasane.Model;

namespace Kasane.Keycodes;

/// <summary>
/// テキストマクロの「文字 → キー」の翻訳表。1 つの配列（JIS・US・ドイツ語など）に 1 つ。
/// 組み込みの jis / us は実行ファイルに埋め込み、利用者は <see cref="UserDirectory"/> に JSON を置いて増やす（同じ Id なら利用者のものが優先）。
/// 値は KC トークン（LSFT(KC_2) のような修飾付きも可）で、配列で書くとキーの並び（デッドキー + Space など）になる。
/// </summary>
public sealed class TextLayoutTable
{
    public const string AutoId = "auto";
    public const string JisId = "jis";
    public const string UsId = "us";

    public string Id { get; }
    public string Name { get; }
    /// <summary>ユーザー定義のファイルから読んだもの（組み込みなら null）。</summary>
    public string? FilePath { get; }

    private readonly Dictionary<string, List<string>> _chars;
    private readonly Dictionary<string, List<List<string>>> _alts;
    private Dictionary<(ushort Sc, bool Shift), char>? _reverse;

    private TextLayoutTable(string id, string name, string? path, Dictionary<string, List<string>> chars, Dictionary<string, List<List<string>>> alts)
    {
        Id = id;
        Name = name;
        FilePath = path;
        _chars = chars;
        _alts = alts;
    }

    public IEnumerable<string> Characters => _chars.Keys;

    // ---- 読み込み ----

    /// <summary>ファイルの形（JSON）。値は文字列か、文字列の配列。</summary>
    private sealed class FileForm
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public Dictionary<string, JsonElement>? Chars { get; set; }
        [JsonPropertyName("Alts")]
        public Dictionary<string, JsonElement>? Alts { get; set; }
    }

    /// <summary>利用者の表を置くフォルダ（データフォルダの text-layouts）。</summary>
    public static string UserDirectory(string? baseDirectory = null) =>
        Path.Combine(baseDirectory ?? HelperConfig.BaseDirectory, "text-layouts");

    private static readonly JsonSerializerOptions JsonOptions = new() { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private static bool TryValues(JsonElement e, out List<string> values)
    {
        values = new List<string>();
        if (e.ValueKind == JsonValueKind.String) { values.Add(e.GetString()!); return true; }
        if (e.ValueKind != JsonValueKind.Array) return false;
        foreach (var item in e.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) return false;
            values.Add(item.GetString()!);
        }
        return values.Count > 0;
    }

    /// <summary>JSON の文字列から表を作る。壊れていれば null と、その理由。トークンは検証しない（<see cref="Validate"/> で調べる）。</summary>
    public static TextLayoutTable? Parse(string json, string? path, out string error)
    {
        error = "";
        FileForm? form;
        try { form = JsonSerializer.Deserialize<FileForm>(json, JsonOptions); }
        catch (JsonException ex) { error = Loc.T($"JSON として読めません: {ex.Message}", $"Not valid JSON: {ex.Message}"); return null; }
        if (form == null || string.IsNullOrWhiteSpace(form.Id))
        {
            error = Loc.T("Id がありません", "\"Id\" is missing");
            return null;
        }
        var chars = new Dictionary<string, List<string>>();
        foreach (var (k, v) in form.Chars ?? new())
        {
            if (k.Length == 0 || !TryValues(v, out var values))
            {
                error = Loc.T($"Chars の「{k}」の値は、キーを表す文字列か、その配列にしてください", $"The value of \"{k}\" in Chars must be a string or an array of strings for keys");
                return null;
            }
            chars[k] = values;
        }
        var alts = new Dictionary<string, List<List<string>>>();
        foreach (var (k, v) in form.Alts ?? new())
        {
            if (v.ValueKind != JsonValueKind.Array) { error = Loc.T($"Alts の「{k}」は配列にしてください", $"\"{k}\" in Alts must be an array"); return null; }
            var list = new List<List<string>>();
            foreach (var item in v.EnumerateArray())
            {
                if (!TryValues(item, out var values)) { error = Loc.T($"Alts の「{k}」の値が読めません", $"Cannot read the value of \"{k}\" in Alts"); return null; }
                list.Add(values);
            }
            alts[k] = list;
        }
        return new TextLayoutTable(form.Id.Trim(), string.IsNullOrWhiteSpace(form.Name) ? form.Id.Trim() : form.Name.Trim(), path, chars, alts);
    }

    private static readonly Lazy<Dictionary<string, TextLayoutTable>> Builtins = new(() =>
    {
        var d = new Dictionary<string, TextLayoutTable>(StringComparer.OrdinalIgnoreCase);
        var asm = typeof(TextLayoutTable).Assembly;
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.Contains(".TextLayouts.") && n.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
        {
            using var s = asm.GetManifestResourceStream(name)!;
            using var r = new StreamReader(s);
            var t = Parse(r.ReadToEnd(), null, out _);
            if (t != null) d[t.Id] = t;
        }
        return d;
    });

    /// <summary>組み込みの表（jis / us）。</summary>
    public static TextLayoutTable Builtin(string id) => Builtins.Value[id];

    /// <summary>利用者の表。読めないファイルは飛ばす（理由は <see cref="ValidateFile"/> で調べる）。</summary>
    private static IEnumerable<TextLayoutTable> UserTables(string? baseDirectory)
    {
        string dir = UserDirectory(baseDirectory);
        if (!Directory.Exists(dir)) yield break;
        foreach (var file in Directory.EnumerateFiles(dir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            TextLayoutTable? t = null;
            try { t = Parse(File.ReadAllText(file), file, out _); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (t != null) yield return t;
        }
    }

    /// <summary>Id の表を返す。利用者の表が組み込みより優先。無ければ null。</summary>
    public static TextLayoutTable? Load(string id, string? baseDirectory = null)
    {
        foreach (var t in UserTables(baseDirectory))
            if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t;
        return Builtins.Value.TryGetValue(id, out var b) ? b : null;
    }

    /// <summary>使える表の一覧（組み込み → 利用者の追加分。同じ Id は利用者のものに置き換わる）。</summary>
    public static IReadOnlyList<TextLayoutTable> ListAvailable(string? baseDirectory = null)
    {
        var list = new List<TextLayoutTable>();
        foreach (var id in new[] { JisId, UsId }) list.Add(Builtins.Value[id]);
        foreach (var t in UserTables(baseDirectory))
        {
            int i = list.FindIndex(x => string.Equals(x.Id, t.Id, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) list[i] = t; else list.Add(t);
        }
        return list;
    }

    // ---- 検証 ----

    /// <summary>表の中身を調べる（JSON として読めること、トークンが解決できること、各値が 64 ステップに収まること）。</summary>
    public void Validate(List<string> errors, string? label = null)
    {
        string head = label == null ? "" : label + ": ";
        foreach (var (ch, tokens) in _chars) CheckValue(ch, tokens, errors, head);
        foreach (var (ch, list) in _alts) foreach (var tokens in list) CheckValue(ch, tokens, errors, head);
    }

    private static void CheckValue(string ch, List<string> tokens, List<string> errors, string head)
    {
        var steps = new List<MacroStep>();
        foreach (var token in tokens)
        {
            if (!KeycodeTable.TryResolve(token, out var a) || a.Type is not (ActionType.Key or ActionType.ModdedKey) || a.Param2 == 0)
            {
                errors.Add(Loc.T($"{head}「{ch}」の「{token}」はキー(KC_*)または修飾付きキー(LSFT(KC_A)等)ではありません",
                    $"{head}\"{token}\" for \"{ch}\" is not a key (KC_*) or a key with modifiers (such as LSFT(KC_A))"));
                return;
            }
            KeycodeTable.AppendKeySteps(a, steps);
        }
        if (steps.Count > KbdLayerClient.MaxMacroSteps)
            errors.Add(Loc.T($"{head}「{ch}」は{steps.Count}ステップで、上限の{KbdLayerClient.MaxMacroSteps}を超えます", $"{head}\"{ch}\" takes {steps.Count} steps, over the limit of {KbdLayerClient.MaxMacroSteps}"));
    }

    /// <summary>ファイルを調べる。読めなければ理由を errors に入れる。</summary>
    public static TextLayoutTable? ValidateFile(string path, List<string> errors)
    {
        string name = Path.GetFileName(path);
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add($"{name}: {ex.Message}"); return null; }
        var t = Parse(text, path, out var error);
        if (t == null) { errors.Add($"{name}: {error}"); return null; }
        t.Validate(errors, name);
        return t;
    }

    // ---- 引く ----

    /// <summary>文字を打つキーのトークン列。表に無ければ false。</summary>
    public bool TryGetTokens(string ch, out List<string> tokens) => _chars.TryGetValue(ch, out tokens!);

    /// <summary>
    /// 文字を、キー 1 つ（Shift の有無つき）で打てるときの打ち方。<paramref name="prefer"/> のキーで打てるなら、そのキーを選ぶ
    /// （JIS の「\」は ¥ キーとろキーの両方で打てる）。キー 1 つで打てない文字は false。
    /// </summary>
    public bool TryGetStroke(char ch, out ushort sc, out bool shift, ushort prefer = 0)
    {
        sc = 0;
        shift = false;
        string key = ch.ToString();
        if (!_chars.TryGetValue(key, out var first)) return false;
        bool found = false;
        var candidates = new List<List<string>> { first };
        if (_alts.TryGetValue(key, out var alts)) candidates.AddRange(alts);
        foreach (var tokens in candidates)
        {
            if (!TrySingleStroke(tokens, out ushort s, out bool sh)) continue;
            if (!found || s == prefer) { sc = s; shift = sh; found = true; }
        }
        return found;
    }

    private static bool TrySingleStroke(List<string> tokens, out ushort sc, out bool shift)
    {
        sc = 0;
        shift = false;
        if (tokens.Count != 1 || !KeycodeTable.TryResolve(tokens[0], out var a)) return false;
        if (a.Type == ActionType.Key) { sc = a.Param2; return true; }
        if (a.Type == ActionType.ModdedKey && (a.Param1 == 0x02)) { sc = a.Param2; shift = true; return true; }
        return false;
    }

    /// <summary>キー 1 つ（Shift の有無で）を打ったときに出る文字。表に無ければ null。</summary>
    public char? CharOf(ushort sc, bool shift)
    {
        if (sc == 0x39 && _chars.ContainsKey(" ")) return ' '; // Space は Shift を押していても空白
        if (_reverse == null)
        {
            var d = new Dictionary<(ushort, bool), char>();
            foreach (var (ch, tokens) in _chars)
                if (ch.Length == 1 && TrySingleStroke(tokens, out ushort s, out bool sh)) d.TryAdd((s, sh), ch[0]);
            foreach (var (ch, list) in _alts)
                foreach (var tokens in list)
                    if (ch.Length == 1 && TrySingleStroke(tokens, out ushort s, out bool sh)) d.TryAdd((s, sh), ch[0]);
            _reverse = d;
        }
        return _reverse.TryGetValue((sc, shift), out char c) ? c : null;
    }
}
