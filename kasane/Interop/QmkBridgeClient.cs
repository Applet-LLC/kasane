using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Kasane.Import.Qmk;
using Kasane.Model;

namespace Kasane.Interop;

/// <summary>プロセスの実行結果。</summary>
public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut, bool Truncated);

/// <summary>プロセスを起動する部分（試験で差し替えられるようにする）。</summary>
public interface IProcessRunner
{
    ProcessResult Run(string exe, IReadOnlyList<string> args, TimeSpan timeout, int maxStdoutBytes);
}

/// <summary>
/// 実際にプロセスを起動する。引数は <see cref="ProcessStartInfo.ArgumentList"/> で渡し、シェル（cmd・bash）を通さない。標準出力は上限まで読み、
/// 超えたら、またはタイムアウトしたら、プロセスの木ごと終わらせる。
/// </summary>
public sealed class SystemProcessRunner : IProcessRunner
{
    public ProcessResult Run(string exe, IReadOnlyList<string> args, TimeSpan timeout, int maxStdoutBytes)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new IOException("could not start");
        p.StandardInput.Close(); // 標準入力は使わない
        bool truncated = false;
        var stdout = new StringBuilder();
        var errTask = Task.Run(() => { try { return ReadLimited(p.StandardError, 64 * 1024, out _); } catch (IOException) { return ""; } });
        var outTask = Task.Run(() =>
        {
            string s = ReadLimited(p.StandardOutput, maxStdoutBytes, out bool t);
            truncated = t;
            if (t) { try { p.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
            return s;
        });
        bool exited = p.WaitForExit(timeout);
        if (!exited) { try { p.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } p.WaitForExit(2000); }
        outTask.Wait(2000); errTask.Wait(2000);
        stdout.Append(outTask.IsCompletedSuccessfully ? outTask.Result : "");
        return new ProcessResult(exited && p.HasExited ? p.ExitCode : -1, stdout.ToString(), errTask.IsCompletedSuccessfully ? errTask.Result : "", !exited, truncated);
    }

    private static string ReadLimited(StreamReader reader, int maxBytes, out bool truncated)
    {
        truncated = false;
        var sb = new StringBuilder();
        var buf = new char[8192];
        long bytes = 0;
        int n;
        while ((n = reader.Read(buf, 0, buf.Length)) > 0)
        {
            bytes += Encoding.UTF8.GetByteCount(buf, 0, n);
            if (bytes > maxBytes) { truncated = true; break; }
            sb.Append(buf, 0, n);
        }
        return sb.ToString();
    }
}

/// <summary>ブリッジの結果（共通の形。docs/QMK-BRIDGE-PROTOCOL.md）。</summary>
public sealed class BridgeResponse
{
    public bool Ok { get; init; }
    public string Command { get; init; } = "";
    public JsonElement Data { get; init; }
    public List<string> Warnings { get; init; } = new();
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public string QmkHome { get; init; } = "";
    public string QmkVersion { get; init; } = "";
    public string QmkCommit { get; init; } = "";
}

public sealed class QmkBridgeException : Exception
{
    public QmkBridgeException(string message) : base(message) { }
}

/// <summary>describe の結果（位置の数・座標・既定のキーマップ）。</summary>
public sealed record BridgeLayoutInfo(string Name, int KeyCount);
public sealed record BridgeDescribe(string Keyboard, string Layout, IReadOnlyList<BridgeLayoutInfo> Layouts, int KeyCount, IReadOnlyList<IReadOnlyList<string>>? DefaultLayers, IReadOnlyList<string> Warnings, string QmkVersion);

/// <summary>
/// QMK のデータを読む別プログラム（kasane-qmk-bridge.exe。GPL の別プロジェクト。docs/QMK-BRIDGE-PROTOCOL.md）を呼ぶ。
/// プロセスを起動して、引数を渡し、標準出力の JSON を受け取るだけ（DLL としては使わない）。出力は信用しないデータとして、形・版・数・長さを確かめてから使う。
/// </summary>
public sealed class QmkBridgeClient
{
    public const int Protocol = 1;
    public const int MaxStdoutBytes = 16 * 1024 * 1024;
    public const int MaxKeys = 512;
    public static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan ValidateTimeout = TimeSpan.FromMinutes(10);

    private static readonly Regex KeyboardName = new(@"^[A-Za-z0-9_/\-]{1,200}$", RegexOptions.Compiled);
    private static readonly Regex LayoutName = new(@"^[A-Za-z0-9_]{1,100}$", RegexOptions.Compiled);

    private readonly string _exe;
    private readonly string? _qmkHome;
    private readonly IProcessRunner _runner;

    public QmkBridgeClient(string exePath, string? qmkHome = null, IProcessRunner? runner = null)
    {
        _exe = exePath;
        _qmkHome = string.IsNullOrWhiteSpace(qmkHome) ? null : qmkHome;
        _runner = runner ?? new SystemProcessRunner();
    }

    /// <summary>ブリッジの実行ファイルとして使えるパスか（フルパスで、.exe で、ある）。</summary>
    public static bool IsUsableExe(string? path, out string? reason)
    {
        reason = null;
        if (string.IsNullOrWhiteSpace(path)) { reason = Loc.T("ブリッジの exe が指定されていません", "The bridge exe is not set"); return false; }
        string p = path.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(p) || p.StartsWith(@"\\") || !p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        { reason = Loc.T("ブリッジは、ドライブ文字から始まるフルパスの .exe で指定してください", "Specify the bridge as a full path to an .exe that starts with a drive letter"); return false; }
        if (!File.Exists(p)) { reason = Loc.T($"ブリッジが見つかりません: {p}", $"The bridge was not found: {p}"); return false; }
        return true;
    }

    // ------------------------------------------------------------------
    // コマンド
    // ------------------------------------------------------------------

    public BridgeResponse Version() => Call("version", Array.Empty<string>(), QueryTimeout, withHome: false);

    public BridgeResponse Env() => Call("env", Array.Empty<string>(), QueryTimeout);

    public IReadOnlyList<string> ListKeyboards(string? contains = null, int limit = 200)
    {
        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(contains)) { Check(KeyboardName, contains!, "contains"); args.AddRange(new[] { "--contains", contains! }); }
        args.AddRange(new[] { "--limit", Math.Clamp(limit, 1, 1000).ToString() });
        var r = Ok(Call("list-keyboards", args, QueryTimeout));
        var list = new List<string>();
        if (r.Data.TryGetProperty("keyboards", out var kbs) && kbs.ValueKind == JsonValueKind.Array)
            foreach (var k in kbs.EnumerateArray().Take(1000))
                if (k.ValueKind == JsonValueKind.String && k.GetString() is { } s && KeyboardName.IsMatch(s)) list.Add(s);
        return list;
    }

    public BridgeDescribe Describe(string keyboard, string? layout = null, string keymap = "default")
    {
        Check(KeyboardName, keyboard, "keyboard");
        var args = new List<string> { "--keyboard", keyboard, "--keymap", keymap, "--normalize" };
        if (!string.IsNullOrEmpty(layout)) { Check(LayoutName, layout!, "layout"); args.AddRange(new[] { "--layout", layout! }); }
        var r = Ok(Call("describe", args, QueryTimeout));
        return ParseDescribe(r);
    }

    /// <summary>kasane の表に無い名前を、QMK の正式名にしてもらう（ブリッジの normalize）。</summary>
    public IReadOnlyDictionary<string, string?> Normalize(IEnumerable<string> keycodes)
    {
        var list = keycodes.Distinct().Take(500).ToList();
        foreach (string k in list) if (k.Length is 0 or > 200 || k.Any(char.IsControl)) throw new QmkBridgeException(Loc.T($"キーコードに使えない文字があります: {k}", $"The keycode has characters that cannot be used: {k}"));
        var args = new List<string> { "--keycodes" };
        args.AddRange(list);
        var r = Ok(Call("normalize", args, QueryTimeout));
        var map = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (r.Data.TryGetProperty("results", out var res) && res.ValueKind == JsonValueKind.Array)
            foreach (var e in res.EnumerateArray().Take(500))
                if (e.TryGetProperty("in", out var i) && i.ValueKind == JsonValueKind.String && i.GetString() is { } key)
                    map[key] = e.TryGetProperty("out", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : null;
        return map;
    }

    /// <summary>その QMK の版で使えるキーコードの名前（別名を含む）。</summary>
    public IReadOnlySet<string> Keycodes()
    {
        var r = Ok(Call("keycodes", Array.Empty<string>(), QueryTimeout));
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (r.Data.TryGetProperty("keycodes", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var e in arr.EnumerateArray().Take(20000))
            {
                if (e.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() is { } s) set.Add(s);
                if (e.TryGetProperty("aliases", out var al) && al.ValueKind == JsonValueKind.Array)
                    foreach (var a in al.EnumerateArray().Take(50)) if (a.ValueKind == JsonValueKind.String && a.GetString() is { } t) set.Add(t);
            }
        return set;
    }

    /// <summary>keymap.json（<paramref name="keymapJsonPath"/>）か、keymap.c 一式のフォルダ（<paramref name="keymapDir"/> と <paramref name="keyboard"/>）を検証する。</summary>
    public BridgeResponse Validate(string? keymapJsonPath, string? keymapDir, string? keyboard, bool compile)
    {
        var args = new List<string>();
        if (keymapJsonPath != null) args.AddRange(new[] { "--keymap-json", keymapJsonPath });
        else if (keymapDir != null && keyboard != null) { Check(KeyboardName, keyboard, "keyboard"); args.AddRange(new[] { "--keymap-dir", keymapDir, "--keyboard", keyboard }); }
        else throw new ArgumentException("keymapJsonPath or keymapDir+keyboard");
        if (compile) args.Add("--compile");
        return Call("validate", args, ValidateTimeout);
    }

    // ------------------------------------------------------------------
    // 呼び出しと検証
    // ------------------------------------------------------------------

    private static void Check(Regex re, string value, string what)
    {
        if (!re.IsMatch(value)) throw new QmkBridgeException(Loc.T($"{what} に使えない文字があります: {value}", $"{what} has characters that cannot be used: {value}"));
    }

    private static BridgeResponse Ok(BridgeResponse r)
    {
        if (!r.Ok) throw new QmkBridgeException(Loc.T($"ブリッジがエラーを返しました({r.ErrorCode}): {r.ErrorMessage}", $"The bridge returned an error ({r.ErrorCode}): {r.ErrorMessage}"));
        if (r.Data.ValueKind != JsonValueKind.Object) throw new QmkBridgeException(Loc.T("ブリッジの結果に data がありません", "The bridge result has no data"));
        return r;
    }

    private BridgeResponse Call(string command, IReadOnlyList<string> args, TimeSpan timeout, bool withHome = true)
    {
        if (!IsUsableExe(_exe, out string? reason)) throw new QmkBridgeException(reason!);
        var all = new List<string> { command };
        all.AddRange(args);
        if (withHome && _qmkHome != null) { all.Add("--qmk-home"); all.Add(_qmkHome); }
        ProcessResult res;
        try { res = _runner.Run(_exe.Trim().Trim('"'), all, timeout, MaxStdoutBytes); }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        { throw new QmkBridgeException(Loc.T($"ブリッジを起動できませんでした: {ex.Message}", $"Could not start the bridge: {ex.Message}")); }

        if (res.TimedOut) throw new QmkBridgeException(Loc.T($"ブリッジが時間内に終わりませんでした({(int)timeout.TotalSeconds}秒)", $"The bridge did not finish in time ({(int)timeout.TotalSeconds} s)"));
        if (res.Truncated) throw new QmkBridgeException(Loc.T("ブリッジの出力が大きすぎます", "The bridge output is too large"));
        return Parse(command, res);
    }

    internal static BridgeResponse Parse(string command, ProcessResult res)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(res.StdOut); }
        catch (JsonException)
        {
            string err = FirstLines(res.StdErr);
            throw new QmkBridgeException(Loc.T($"ブリッジの出力を読めません(終了コード {res.ExitCode}){(err.Length > 0 ? ": " + err : "")}", $"Cannot read the bridge output (exit code {res.ExitCode}){(err.Length > 0 ? ": " + err : "")}"));
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !Str(root, "format").Equals("kasane-qmk-bridge", StringComparison.Ordinal))
                throw new QmkBridgeException(Loc.T("kasane のブリッジの出力ではありません", "This is not the output of the kasane bridge"));
            if (!root.TryGetProperty("protocol", out var pv) || !pv.TryGetInt32(out int proto) || proto != Protocol)
                throw new QmkBridgeException(Loc.T($"ブリッジのプロトコルの版が合いません(この kasane は {Protocol} を使います)", $"The bridge protocol version does not match (this kasane uses {Protocol})"));
            if (!Str(root, "command").Equals(command, StringComparison.Ordinal))
                throw new QmkBridgeException(Loc.T("ブリッジの結果が、呼んだコマンドと違います", "The bridge result is for a different command"));
            bool ok = root.TryGetProperty("ok", out var okv) && okv.ValueKind == JsonValueKind.True;
            var warnings = new List<string>();
            if (root.TryGetProperty("warnings", out var w) && w.ValueKind == JsonValueKind.Array)
                foreach (var e in w.EnumerateArray().Take(200)) if (e.ValueKind == JsonValueKind.String) warnings.Add(Limit(e.GetString() ?? "", 2000));
            string? code = null, msg = null;
            if (root.TryGetProperty("error", out var er) && er.ValueKind == JsonValueKind.Object) { code = Limit(Str(er, "code"), 64); msg = Limit(Str(er, "message"), 4000); }
            string home = "", ver = "", commit = "";
            if (root.TryGetProperty("qmk", out var q) && q.ValueKind == JsonValueKind.Object) { home = Limit(Str(q, "home"), 500); ver = Limit(Str(q, "version"), 64); commit = Limit(Str(q, "commit"), 64); }
            return new BridgeResponse
            {
                Ok = ok, Command = command, Warnings = warnings, ErrorCode = code, ErrorMessage = msg, QmkHome = home, QmkVersion = ver, QmkCommit = commit,
                Data = root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object ? d.Clone() : default,
            };
        }
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static string Limit(string s, int max) => s.Length <= max ? s : s[..max];
    private static string FirstLines(string s) => string.Join(" / ", s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(3));

    internal static BridgeDescribe ParseDescribe(BridgeResponse r)
    {
        var d = r.Data;
        string keyboard = Str(d, "keyboard"), layout = Str(d, "layout");
        if (!KeyboardName.IsMatch(keyboard)) throw new QmkBridgeException(Loc.T("ブリッジが返したキーボード名が正しくありません", "The keyboard name returned by the bridge is not valid"));
        if (!LayoutName.IsMatch(layout)) throw new QmkBridgeException(Loc.T("ブリッジが返したレイアウト名が正しくありません", "The layout name returned by the bridge is not valid"));
        if (!d.TryGetProperty("keys", out var keys) || keys.ValueKind != JsonValueKind.Array) throw new QmkBridgeException(Loc.T("ブリッジの結果に keys がありません", "The bridge result has no keys"));
        int count = keys.GetArrayLength();
        if (count is < 1 or > MaxKeys) throw new QmkBridgeException(Loc.T($"キーの数({count})が範囲外です(1〜{MaxKeys})", $"The number of keys ({count}) is out of range (1 to {MaxKeys})"));

        var layouts = new List<BridgeLayoutInfo>();
        if (d.TryGetProperty("layouts", out var ls) && ls.ValueKind == JsonValueKind.Array)
            foreach (var l in ls.EnumerateArray().Take(200))
                if (LayoutName.IsMatch(Str(l, "name"))) layouts.Add(new BridgeLayoutInfo(Str(l, "name"), l.TryGetProperty("keyCount", out var kc) && kc.TryGetInt32(out int n) ? n : 0));

        List<IReadOnlyList<string>>? layers = null;
        if (d.TryGetProperty("defaultKeymap", out var dk) && dk.ValueKind == JsonValueKind.Object && dk.TryGetProperty("layers", out var ly) && ly.ValueKind == JsonValueKind.Array)
        {
            layers = new List<IReadOnlyList<string>>();
            foreach (var layer in ly.EnumerateArray().Take(32))
            {
                var row = new List<string>();
                if (layer.ValueKind == JsonValueKind.Array)
                    foreach (var k in layer.EnumerateArray().Take(MaxKeys)) row.Add(k.ValueKind == JsonValueKind.String ? Limit(k.GetString() ?? "", 200) : "KC_NO");
                if (row.Count != count) { layers = null; r.Warnings.Add(Loc.T($"既定のキーマップのキーの数({row.Count})が、位置の数({count})と違うため、使いません", $"The default keymap has {row.Count} keys, not {count} positions, so it is not used")); break; }
                layers.Add(row);
            }
            if (layers is { Count: 0 }) layers = null;
        }
        return new BridgeDescribe(keyboard, layout, layouts, count, layers, r.Warnings, r.QmkVersion);
    }

    /// <summary>describe の結果から、位置の対応表を作る。既定のキーマップが無い（レイアウトが違うなど）ときは null。</summary>
    public static QmkBoardMap? ToBoardMap(BridgeDescribe d) =>
        d.DefaultLayers == null ? null : QmkBoardMap.FromBridge(d.Keyboard, d.Layout, d.DefaultLayers[0], d.DefaultLayers);
}
