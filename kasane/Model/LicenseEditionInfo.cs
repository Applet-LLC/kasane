using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Kasane.Model;

/// <summary>
/// バージョン情報に出す、今のライセンスの版と、License Manager（kasane-license.exe）の起動。
/// 版は、ライセンス管理サービス（kasane-license-svc）のパイプに status を聞いて決める（サービスが覚えている
/// 状態を返すだけで、ライセンスサーバーには問い合わせない）。エディタとトレイで共有する。
/// </summary>
public static class LicenseEditionInfo
{
    private const string PipeName = "kbdlayer-license";
    private const int ConnectTimeoutMs = 2000;

    /// <summary>「ライセンス: …」の1行。サービスに届かなければ、確認できないと返す。UI スレッドで待たないこと。</summary>
    public static Task<string> DescribeAsync() => Task.Run(Describe);

    private static string Describe()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
            pipe.Connect(ConnectTimeoutMs);
            using var writer = new StreamWriter(pipe, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
            writer.WriteLine("{\"action\":\"status\"}");
            string? line = reader.ReadLine();
            if (string.IsNullOrWhiteSpace(line)) return Unknown();

            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            bool active = root.TryGetProperty("active", out var a) && a.ValueKind == JsonValueKind.True;
            if (!active) return Loc.T("ライセンス: 有効なライセンスがありません", "License: no active license");

            string? edition = root.TryGetProperty("edition", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
            int? days = root.TryGetProperty("days_remaining", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetInt32() : null;
            return edition switch
            {
                "free" => Loc.T("ライセンス: フリー版", "License: Free"),
                "trial" => days is int n
                    ? Loc.T($"ライセンス: 評価版(残り {n} 日)", $"License: Trial ({n} day(s) left)")
                    : Loc.T("ライセンス: 評価版", "License: Trial"),
                "pro" => Loc.T("ライセンス: Pro", "License: Pro"),
                _ => Loc.T("ライセンス: サブスク", "License: Subscription"),
            };
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return Unknown();
        }
    }

    private static string Unknown() =>
        Loc.T("ライセンス: 確認できません(ライセンス管理サービスに接続できません)", "License: could not check (cannot connect to the license service)");

    /// <summary>
    /// License Manager の場所。インストール先の並び（…\kasane\&lt;keymap-gui|tray&gt;\ の隣の license-gui\）と、
    /// リポジトリでの開発時の出力先から探す。ライセンス判定のない素のドライバの版（入れていない）では null。
    /// </summary>
    public static string? FindLicenseManager()
    {
        const string exe = "kasane-license.exe";
        string baseDir = AppContext.BaseDirectory;
        string installed = Path.GetFullPath(Path.Combine(baseDir, "..", "license-gui", exe));
        if (File.Exists(installed)) return installed;

        for (var dir = new DirectoryInfo(baseDir); dir != null; dir = dir.Parent)
        {
            if (!File.Exists(Path.Combine(dir.FullName, "kasane.sln"))) continue;
            foreach (var config in new[] { "Release", "Debug" })
            {
                string dev = Path.Combine(dir.FullName, "kasane-license", "bin", config, "net8.0-windows", "win-x64", exe);
                if (File.Exists(dev)) return dev;
            }
            break;
        }
        return null;
    }

    /// <summary>License Manager を起動する。失敗したら理由を返す（成功は null）。</summary>
    public static string? OpenLicenseManager(string exePath)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exePath)! });
            return null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return ex.Message;
        }
    }
}
