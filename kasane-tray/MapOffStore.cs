using System.Text.Json;

namespace Kasane.Tray;

/// <summary>
/// 前面のアプリの規則でリマップを OFF にしたキーボードの ID を、設定フォルダの _state\tray-mapoff.json に残す
/// （<see cref="JsonPauseStateStore"/> と同じ形）。壊れていたら「記録なし」として扱う。
/// </summary>
public sealed class JsonMapOffStore : IMapOffStore
{
    private sealed class State { public List<uint> MapOffDevices { get; set; } = new(); }

    private readonly Kasane.Model.DataFile? _file;
    private readonly string? _explicitPath;
    private string _path => _file?.Resolved ?? _explicitPath!;

    public JsonMapOffStore(string? path = null)
    {
        _explicitPath = path;
        if (path == null) _file = Kasane.Model.DataPaths.TrayMapOff();
    }

    public IReadOnlyList<uint> Load()
    {
        try
        {
            if (!File.Exists(_path)) return Array.Empty<uint>();
            var state = JsonSerializer.Deserialize<State>(File.ReadAllText(_path));
            return state?.MapOffDevices ?? new List<uint>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Array.Empty<uint>();
        }
    }

    public void Save(IReadOnlyList<uint> uniqIds)
    {
        if (uniqIds.Count == 0)
        {
            try { if (_file is { } f) f.DeleteAll(); else File.Delete(_path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // 一時ファイルに書いてから置き換える（書きかけのファイルを、読む側や落ちた後の起動が見ないように）。
        var tmp = _path + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(new State { MapOffDevices = uniqIds.Distinct().ToList() }));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(tmp); } catch (Exception) { /* 片付けられなくても、元の失敗を返す */ }
            throw;
        }
    }
}
