using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Kasane.Model;

/// <summary>
/// 設定フォルダの構造（<see cref="DataPaths"/>）を整える。何度呼んでも同じ結果になる。
///  1. 無いフォルダを作る。
///  2. 構造の版（<see cref="DataPaths.MarkerFileName"/>）が <see cref="DataPaths.LayoutVersion"/> より小さいときだけ、旧い場所（設定フォルダの直下）にある
///     名前の決まったファイルを、新しい場所へ移す。コピーしてから元を消す。移し先にすでにあれば移し先を優先し、旧いファイルは残す（同じ中身なら消す）。
///     移せなかったもの（使用中など）は残し、次の呼び出しでもう一度試す。1つも失敗しなかったときだけ、版の印を書く。
///  3. README.txt が無い・版が古いときは書く。
/// 設定フォルダの直下にある、利用者が書き出したファイル（*.kbd・*.nodoka・*.kasane.json など）には触らない。
/// 失敗しても例外は出さない（呼び出し側は、起動を続ける。読み書きは <see cref="DataFile.Resolved"/> が旧い場所も見るので、設定は失われない）。
/// </summary>
public static class DataFolderLayout
{
    public sealed record Result(bool Complete, int Moved, int Kept, int Failed, bool Migrated);

    /// <summary>印の版。印が無い・読めないときは 0。</summary>
    public static int ReadVersion(string? baseDirectory = null)
    {
        try
        {
            string path = Path.Combine(DataPaths.Base(baseDirectory), DataPaths.MarkerFileName);
            if (!File.Exists(path)) return 0;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.ValueKind == JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("layout", out var v) && v.TryGetInt32(out int n) ? n : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return 0;
        }
    }

    public static Result Ensure(string? baseDirectory = null, Action<string>? log = null)
    {
        string baseDir = DataPaths.Base(baseDirectory);
        using var guard = TryLock(baseDir);
        try
        {
            Directory.CreateDirectory(baseDir);
            foreach (string dir in DataPaths.AllFolders(baseDirectory)) Directory.CreateDirectory(dir);

            int moved = 0, kept = 0, failed = 0;
            bool migrated = false;
            if (ReadVersion(baseDirectory) < DataPaths.LayoutVersion)
            {
                migrated = true;
                var mlog = new MigrateLog(DataPaths.MigrateLog(baseDirectory), log);
                mlog.Write(Loc.T($"設定フォルダの構造を版 {DataPaths.LayoutVersion} にします: {baseDir}", $"Updating the settings folder layout to version {DataPaths.LayoutVersion}: {baseDir}"));
                foreach (var file in DataPaths.AllManagedFiles)
                    Count(MoveFile(Path.Combine(baseDir, file.FileName), Path.Combine(baseDir, file.Folder, file.FileName), mlog), ref moved, ref kept, ref failed);
                MoveKeyboardFolders(baseDirectory, mlog, ref moved, ref kept, ref failed);
                mlog.Write(Loc.T($"結果: 移した {moved}、旧いまま残した {kept}、移せなかった {failed}", $"Result: moved {moved}, left in place {kept}, failed {failed}"));
                if (failed == 0) WriteMarker(baseDir);
            }
            WriteReadmeIfNeeded(baseDir, log);
            return new Result(failed == 0 && ReadVersion(baseDirectory) >= DataPaths.LayoutVersion, moved, kept, failed, migrated);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            log?.Invoke(Loc.T($"設定フォルダを整えられませんでした: {ex.Message}", $"Could not set up the settings folder: {ex.Message}"));
            return new Result(false, 0, 0, 1, false);
        }
    }

    // ------------------------------------------------------------------
    // 移す
    // ------------------------------------------------------------------

    private enum MoveResult { Moved, Gone, Kept, Failed }

    private static void Count(MoveResult r, ref int moved, ref int kept, ref int failed)
    {
        switch (r)
        {
            case MoveResult.Moved: moved++; break;
            case MoveResult.Kept: kept++; break;
            case MoveResult.Failed: failed++; break;
        }
    }

    private static MoveResult MoveFile(string src, string dst, MigrateLog log)
    {
        try
        {
            if (!File.Exists(src)) return MoveResult.Gone;
            if (File.Exists(dst))
            {
                if (SameContent(src, dst))
                {
                    File.Delete(src);
                    log.Write(Loc.T($"同じ中身のため、旧い方を消しました: {src}", $"Identical content, removed the old copy: {src}"));
                    return MoveResult.Moved;
                }
                log.Write(Loc.T($"新しい場所に同じ名前のファイルがあるため、新しい方を使い、旧い方は残します: {src}", $"A file with the same name already exists at the new location; using the new one and leaving the old one: {src}"));
                return MoveResult.Kept;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(src, dst, overwrite: false);
            File.Delete(src);
            log.Write(Loc.T($"移しました: {src} → {dst}", $"Moved: {src} → {dst}"));
            return MoveResult.Moved;
        }
        catch (FileNotFoundException)
        {
            return MoveResult.Gone; // ほかのプロセスが先に移した
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Write(Loc.T($"移せませんでした(次の起動でもう一度試します): {src} ({ex.Message})", $"Could not move (will retry at the next start): {src} ({ex.Message})"));
            return MoveResult.Failed;
        }
    }

    private static bool SameContent(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (fa.Length != fb.Length || fa.Length > 8 * 1024 * 1024) return false;
            return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>設定フォルダの直下の &lt;8桁の16進数&gt;\（project.json か helper.json のあるもの）の中身を、_keyboards\ の下へ移す。</summary>
    private static void MoveKeyboardFolders(string? baseDirectory, MigrateLog log, ref int moved, ref int kept, ref int failed)
    {
        string baseDir = DataPaths.Base(baseDirectory);
        string[] subs;
        try { subs = Directory.GetDirectories(baseDir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }

        foreach (string sub in subs.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(sub);
            if (!DataPaths.TryParseKeyboardFolder(name, out uint uniq)) continue;
            if (!File.Exists(Path.Combine(sub, DataPaths.ProjectFileName)) && !File.Exists(Path.Combine(sub, HelperConfig.FileName))) continue;

            string target = DataPaths.KeyboardDir(uniq, baseDirectory);
            bool anyLeft = false;
            try
            {
                foreach (string file in Directory.GetFiles(sub))
                {
                    var r = MoveFile(file, Path.Combine(target, Path.GetFileName(file)), log);
                    Count(r, ref moved, ref kept, ref failed);
                    if (r is MoveResult.Kept or MoveResult.Failed) anyLeft = true;
                }
                if (!anyLeft && Directory.GetFileSystemEntries(sub).Length == 0) Directory.Delete(sub);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Write(Loc.T($"{sub}: {ex.Message}", $"{sub}: {ex.Message}"));
                failed++;
            }
        }
    }

    private static void WriteMarker(string baseDir)
    {
        string path = Path.Combine(baseDir, DataPaths.MarkerFileName);
        File.WriteAllText(path, "{\"layout\":" + DataPaths.LayoutVersion + "}\n", new UTF8Encoding(false));
    }

    // ------------------------------------------------------------------
    // README.txt
    // ------------------------------------------------------------------

    private static void WriteReadmeIfNeeded(string baseDir, Action<string>? log)
    {
        string path = Path.Combine(baseDir, DataPaths.ReadmeFileName);
        try
        {
            if (File.Exists(path))
            {
                using var reader = new StreamReader(path, Encoding.UTF8);
                if (reader.ReadLine() == DataFolderReadme.FirstLine) return;
            }
            File.WriteAllText(path, DataFolderReadme.Text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke(Loc.T($"{DataPaths.ReadmeFileName} を書けませんでした: {ex.Message}", $"Could not write {DataPaths.ReadmeFileName}: {ex.Message}"));
        }
    }

    // ------------------------------------------------------------------
    // 排他（エディタとトレイが同時に起動したときの競合を避ける。取れなくても、続ける。移す処理は、途中で競合しても壊れない作り）
    // ------------------------------------------------------------------

    private static IDisposable? TryLock(string baseDir)
    {
        try
        {
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(baseDir).ToLowerInvariant())))[..16];
            var mutex = new Mutex(false, @"Global\kasane-datafolder-" + hash);
            try
            {
                if (!mutex.WaitOne(TimeSpan.FromSeconds(10))) { mutex.Dispose(); return null; }
            }
            catch (AbandonedMutexException) { /* 前の持ち主が終わった。引き継ぐ */ }
            return new MutexLease(mutex);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException or ArgumentException)
        {
            return null;
        }
    }

    private sealed class MutexLease : IDisposable
    {
        private readonly Mutex _mutex;
        public MutexLease(Mutex mutex) { _mutex = mutex; }
        public void Dispose()
        {
            try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
            _mutex.Dispose();
        }
    }

    // ------------------------------------------------------------------
    // 移し替えの記録（_logs\migrate.log。呼び出し側のログにも流す）
    // ------------------------------------------------------------------

    private sealed class MigrateLog
    {
        private readonly string _path;
        private readonly Action<string>? _also;
        public MigrateLog(string path, Action<string>? also) { _path = path; _also = also; }

        public void Write(string line)
        {
            _also?.Invoke(line);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (File.Exists(_path) && new FileInfo(_path).Length > 200_000) File.Delete(_path);
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}", new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

/// <summary>設定フォルダの直下に置く README.txt の文面（日本語と英語。1 行目は版の印で、これが変わると書き直す）。</summary>
public static class DataFolderReadme
{
    public static readonly string FirstLine = $"kasane settings folder layout v{DataPaths.LayoutVersion}";

    public static string Text => FirstLine + @"

このフォルダは kasane の設定の置き場です。kasane が作り、中の構造を整えます。
手で編集してよいのは _config\ の中のファイルです(kasane を終了してから)。

  README.txt        この説明(kasane が書き直すので、編集しても戻ります)
  _config\           アプリの設定(tray.json)。バックアップに要ります
  _keyboards\        キーボードごとの設定。<UniqId>\project.json と helper.json。バックアップに要ります
  Layouts\          「KLEから追加」で保存した、あなたのキーボードレイアウト。バックアップに要ります
  _state\            kasane が自動で書く状態(一時停止したキーボードなど)。消しても設定は失われません
  _logs\             ログ(tray.log、migrate.log など)。消してかまいません
  backup\           インポートやクリアの前に、kasane が自動で作ったバックアップ(*.kasane.json)
  _recovery\         復旧用ファイル(kasane-recovery.kasane.json)。再インストールのとき、インストーラーが見つけて取り込みます
  _pending\          インストーラーが置いた、取り込み待ちのファイル。取り込み後も残ります
  _exports\<形式>\   書き出しの保存先の初期値(kasane・keymaptool・kanata・karabiner・nodoka・dvorakj・nicola・qmk)
  _imports\<形式>\   取り込むファイルを置く場所(任意。kasane・kanata・karabiner・nodoka・dvorakj・kle・nicola・qmk)

以前の版の kasane は、これらのファイルをこのフォルダの直下に置いていました。新しい版は、最初の起動で上の場所へ移します
(移した記録は _logs\migrate.log)。このフォルダの直下にある *.kbd や *.nodoka や *.kasane.json などは、以前の版で書き出したもので、
kasane は動かしません。_exports\ の下へ移してかまいません。

古い版の kasane に戻すときは、新しい版で「エクスポート/インポート」の「全体」を書き出しておき、古い版で読み込んでください
(古い版は、新しい場所のファイルを読めません)。

------------------------------------------------------------------------

This folder holds kasane's settings. kasane creates it and keeps its structure tidy.
The only files meant for hand editing are those in _config\ (quit kasane first).

  README.txt        This note (kasane rewrites it, so edits do not stick)
  _config\           App settings (tray.json). Include in backups
  _keyboards\        Per-keyboard settings: <UniqId>\project.json and helper.json. Include in backups
  Layouts\          Your own keyboard layouts saved with ""Add from KLE"". Include in backups
  _state\            State kasane writes by itself (e.g. paused keyboards). Safe to delete
  _logs\             Logs (tray.log, migrate.log, ...). Safe to delete
  backup\           Backups kasane makes automatically before an import or clear (*.kasane.json)
  _recovery\         Recovery file (kasane-recovery.kasane.json). The installer finds and imports it on reinstall
  _pending\          Files left by the installer for import. They stay after the import
  _exports\<format>\ Default save location for exports (kasane, keymaptool, kanata, karabiner, nodoka, dvorakj, nicola, qmk)
  _imports\<format>\ A place to put files to import (optional: kasane, kanata, karabiner, nodoka, dvorakj, kle, nicola, qmk)

Earlier versions of kasane kept these files directly in this folder. The new version moves them to the places above at
its first start (the record is in _logs\migrate.log). Files you exported yourself, such as *.kbd, *.nodoka and *.kasane.json
directly in this folder, are left alone; feel free to move them under _exports\.

To go back to an older version of kasane, first export ""All"" with Export/Import in the new version, then import it in the
older one (older versions cannot read the files in the new locations).
";
}
