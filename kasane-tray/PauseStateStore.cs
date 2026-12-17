using System.Text.Json;

namespace Kasane.Tray;

/// <summary>止めたキーボードのIDを、設定フォルダの _state\tray-state.json に残す。壊れていたら「記録なし」として扱う。</summary>
public sealed class JsonPauseStateStore : IPauseStateStore
{
    private sealed class State { public List<uint> PausedDevices { get; set; } = new(); }

    private readonly Kasane.Model.DataFile? _file;
    private string _path => _file?.Resolved ?? _explicitPath!;
    private readonly string? _explicitPath;

    public JsonPauseStateStore(string? path = null)
    {
        _explicitPath = path;
        if (path == null) _file = Kasane.Model.DataPaths.TrayState();
    }

    public IReadOnlyList<uint> Load()
    {
        try
        {
            if (!File.Exists(_path)) return Array.Empty<uint>();
            var state = JsonSerializer.Deserialize<State>(File.ReadAllText(_path));
            return state?.PausedDevices ?? new List<uint>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Array.Empty<uint>();
        }
    }

    public void Save(IReadOnlyList<uint> uniqIds)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(new State { PausedDevices = uniqIds.Distinct().ToList() }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 保存先に書けなくても（管理者保護で別ユーザーとして動いたときなど）、一時停止の操作は続ける。記録できないと、次の起動で戻せないだけ。
        }
    }

    public void Clear()
    {
        try { if (_file is { } f) f.DeleteAll(); else File.Delete(_path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
