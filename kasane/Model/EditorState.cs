using System.Globalization;
using System.IO;
using System.Text.Json;
using Kasane.Interop;

namespace Kasane.Model;

/// <summary>
/// エディタの状態（設定フォルダの editor-state.json）。最後に選んだキーボードと、保存先ごとのメインのキーボードを覚える（2026-12-02）。
/// 前は、起動するたびにドライバの一覧の先頭（たいてい内蔵キーボード）を開き、管理者として再起動しても選んでいたキーボードに戻らなかった。
/// メインは、共有の設定（すべてのキーボードで共有・同じ型番で共有）を入れるキーボード。ほかのキーボードでは、メインの設定を読み取り専用で出す
/// （キーボードごとの project.json は共有されないので、ほかのキーボードで開くと古い内容が出て、そこで適用すると共有の設定が消えるため）。
/// 読めない・壊れているときは、空として扱う（覚えていないだけで、エディタは動く）。
/// </summary>
public sealed class EditorState
{
    public const string FileName = "editor-state.json";
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>最後に選んだキーボードの UniqId（8 桁の 16 進数）。</summary>
    public string? LastSelected { get; set; }

    /// <summary>保存先（<see cref="SharedStore.KeyFor"/>）→ メインのキーボードの UniqId（8 桁の 16 進数）。</summary>
    public Dictionary<string, string> Mains { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string FilePath(string? baseDirectory = null) =>
        Path.Combine(baseDirectory ?? HelperConfig.BaseDirectory, FileName);

    public static EditorState Load(string? baseDirectory = null)
    {
        try
        {
            string path = FilePath(baseDirectory);
            if (!File.Exists(path)) return new EditorState();
            var state = JsonSerializer.Deserialize<EditorState>(File.ReadAllText(path), JsonOptions) ?? new EditorState();
            state.Mains = new Dictionary<string, string>(state.Mains ?? new(), StringComparer.OrdinalIgnoreCase);
            return state;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new EditorState();
        }
    }

    /// <summary>保存する。書けなくても例外は出さない（覚えられないだけ）。書けたら true。</summary>
    public bool TrySave(string? baseDirectory = null)
    {
        try
        {
            string path = FilePath(baseDirectory);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(tmp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public uint? LastSelectedId => Parse(LastSelected);

    public void SetLastSelected(uint uniqId) => LastSelected = Format(uniqId);

    public uint? MainFor(string? storeKey) =>
        storeKey != null && Mains.TryGetValue(storeKey, out var v) ? Parse(v) : null;

    public void SetMain(string storeKey, uint uniqId) => Mains[storeKey] = Format(uniqId);

    public void ClearMain(string storeKey) => Mains.Remove(storeKey);

    /// <summary><paramref name="uniqId"/> がメインになっている保存先のうち、<paramref name="exceptKey"/> 以外の記録を消す（共有範囲を変えて、前の保存先から抜けたとき）。</summary>
    public void ClearMainsOf(uint uniqId, string? exceptKey)
    {
        foreach (var key in Mains.Where(kv => Parse(kv.Value) == uniqId && !string.Equals(kv.Key, exceptKey, StringComparison.OrdinalIgnoreCase))
                                 .Select(kv => kv.Key).ToList())
            Mains.Remove(key);
    }

    private static string Format(uint uniqId) => uniqId.ToString("X8", CultureInfo.InvariantCulture);

    private static uint? Parse(string? hex) =>
        hex != null && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) && v != 0 ? v : null;
}

/// <summary>
/// ドライバの保存先（kbdlayer の BuildLayerMapsSubKeyPath と同じ規則）。同じ保存先のキーボードは、ドライバに 1 つの設定を共有する。
/// </summary>
public static class SharedStore
{
    public const string GlobalKey = "G_All";

    /// <summary>
    /// 共有範囲から、保存先の名前を返す。共有しない（この 1 台だけ、または型番が取れないキーボード）なら null。
    /// ドライバは、型番（ModelKey）が 0 のキーボードの「同じ型番で共有」を、この 1 台だけの保存先に置き換える。
    /// </summary>
    public static string? KeyFor(DeviceScope scope) => scope.Binding switch
    {
        KbdLayerClient.BindingGlobal => GlobalKey,
        KbdLayerClient.BindingInstance => null,
        _ => scope.ModelKey != 0 ? "M_" + scope.ModelKey.ToString("X8", CultureInfo.InvariantCulture) : null,
    };
}
