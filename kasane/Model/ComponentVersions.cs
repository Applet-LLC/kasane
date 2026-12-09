using System.Diagnostics;
using System.IO;

namespace Kasane.Model;

/// <summary>バージョン情報に載せる部品。エディタ（kasane.exe）、トレイ（kasane-tray.exe）、ドライバ（kbdlayer.sys）。</summary>
public enum AppComponent { Editor, Tray, Driver }

/// <summary>
/// バージョン情報の 1 行分（2026-12-09）。<see cref="Title"/> は見出し（「かさね エディタ」）、<see cref="Summary"/> は「バージョン 1.04　ビルド日時 …」、
/// <see cref="Path"/> は見つけたファイルの場所（見つからなければ null）。
/// </summary>
public sealed record ComponentInfo(AppComponent Component, string Title, string Summary, string? Path);

/// <summary>
/// エディタ・トレイ・ドライバのバージョンを、まとめて調べる（kasane.exe とトレイで共有する）。自分自身は、埋め込んだビルド日時まで出し、
/// ほかの部品は、ファイルのバージョン情報と更新日時から出す（実行はしない）。
/// </summary>
public static class ComponentVersions
{
    public const string DriverFileName = "kbdlayer.sys";

    /// <summary>3 つの部品の情報。<paramref name="self"/> は、今動いているアプリ（エディタかトレイ）。</summary>
    public static IReadOnlyList<ComponentInfo> All(AppComponent self) => new[]
    {
        Describe(AppComponent.Editor, self),
        Describe(AppComponent.Tray, self),
        Describe(AppComponent.Driver, self),
    };

    public static ComponentInfo Describe(AppComponent component, AppComponent self)
    {
        string title = Title(component);
        if (component == self)
            return new ComponentInfo(component, title, VersionAndTime(AppInfo.VersionText, Loc.T("ビルド日時", "Build time"), AppInfo.BuildTimeText), AppInfo.ExePath);

        string? path = FindFile(component);
        if (path == null)
            return new ComponentInfo(component, title, Loc.T("見つかりません(インストールされていません)", "Not found (not installed)"), null);
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            string version = AppInfo.FormatVersion(new Version(info.FileMajorPart, info.FileMinorPart));
            string time = File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm:ss");
            return new ComponentInfo(component, title, VersionAndTime(version, Loc.T("更新日時", "Modified"), time), path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ComponentInfo(component, title, Loc.T("読み取れません", "Cannot be read"), path);
        }
    }

    /// <summary>部品のバージョン番号だけ（例: 「1.04」）。ファイルが見つからない・読めないときは null。自分自身は、今動いているアプリのバージョン。</summary>
    public static string? VersionNumber(AppComponent component, AppComponent self)
    {
        if (component == self) return AppInfo.VersionText;
        string? path = FindFile(component);
        if (path == null) return null;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return AppInfo.FormatVersion(new Version(info.FileMajorPart, info.FileMinorPart));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string Title(AppComponent component) => component switch
    {
        AppComponent.Editor => Loc.T("かさね エディタ(kasane.exe)", "kasane Editor (kasane.exe)"),
        AppComponent.Tray => Loc.T("かさね トレイ(kasane-tray.exe)", "kasane Tray (kasane-tray.exe)"),
        _ => Loc.T($"ドライバ({DriverFileName})", $"Driver ({DriverFileName})"),
    };

    private static string VersionAndTime(string version, string timeLabel, string time) =>
        Loc.T($"バージョン {version}　{timeLabel} {time}", $"Version {version}  {timeLabel} {time}");

    /// <summary>
    /// 部品のファイルを探す。エディタとトレイは、インストール先（…\kasane\keymap-gui\ と …\kasane\tray\。どちらから見ても、隣のフォルダ）と、
    /// リポジトリでの開発時の出力先から。ドライバは、Windows の drivers フォルダ。
    /// </summary>
    public static string? FindFile(AppComponent component)
    {
        if (component == AppComponent.Driver)
        {
            return FindDriverFile();
        }
        (string folder, string[] exes, string project) = component == AppComponent.Editor
            ? ("keymap-gui", new[] { "kasane.exe" }, "kasane")
            : ("tray", new[] { "kasane-tray.exe", "kasane-tray-nua.exe" }, "kasane-tray"); // 後者は、開発時の（uiAccess の無い）ビルド
        string baseDir = AppContext.BaseDirectory;
        string programFiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "applet", "kasane", folder);
        foreach (string exe in exes)
        {
            string installed = Path.GetFullPath(Path.Combine(baseDir, "..", folder, exe));
            if (File.Exists(installed)) return installed;
            string standard = Path.Combine(programFiles, exe); // 開発時のビルドを動かしているとき、インストール済みのものを見る
            if (File.Exists(standard)) return standard;
        }
        for (var dir = new DirectoryInfo(baseDir); dir != null; dir = dir.Parent)
        {
            if (!File.Exists(Path.Combine(dir.FullName, "kasane.sln"))) continue;
            foreach (var config in new[] { "Release", "Debug" })
            {
                foreach (string exe in exes)
                {
                    string dev = Path.Combine(dir.FullName, project, "bin", config, "net8.0-windows", "win-x64", exe);
                    if (File.Exists(dev)) return dev;
                }
            }
            break;
        }
        return null;
    }

    /// <summary>
    /// 読み込まれているドライバのファイル。サービス kbdlayer の ImagePath（ふつうは、ドライバストアの中。\SystemRoot\… の形）から。
    /// 読めなければ、System32\drivers の中を見る。
    /// </summary>
    private static string? FindDriverFile()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\kbdlayer");
            if (key?.GetValue("ImagePath") is string image && image.Length > 0)
            {
                string path = Environment.ExpandEnvironmentVariables(image);
                if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) path = Path.Combine(windows, path[@"\SystemRoot\".Length..]);
                else if (path.StartsWith(@"\??\", StringComparison.Ordinal)) path = path[4..];
                else if (!Path.IsPathRooted(path)) path = Path.Combine(windows, path);
                if (File.Exists(path)) return path;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { /* 読めなければ、次へ */ }
        string sys = Path.Combine(Environment.SystemDirectory, "drivers", DriverFileName);
        return File.Exists(sys) ? sys : null;
    }

    /// <summary>クリップボードに入れる文章。</summary>
    public static string CopyText(AppComponent self) =>
        string.Join(Environment.NewLine, new[] { AppInfo.DisplayName }.Concat(All(self).SelectMany(c =>
            c.Path == null ? new[] { $"{c.Title}: {c.Summary}" } : new[] { $"{c.Title}: {c.Summary}", "  " + c.Path })));
}
