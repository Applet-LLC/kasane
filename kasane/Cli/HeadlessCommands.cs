using System.IO;
using System.Text;
using Kasane.Model;
using Kasane.Model.Portable;

namespace Kasane.Cli;

/// <summary>
/// 画面を出さずに実行するコマンド（kasane.exe の引数）。インストーラー（MSI のカスタムアクション。SYSTEM で動く）や、復元の操作から呼ぶ。
///   --install-import &lt;ファイル&gt;                 設定ファイルの内容を、ドライバのレジストリへ書く（前の設定は .bak に1世代退避）。
///   --restore-import-backup [&lt;保存先名&gt;|--all]    退避（.bak）と今の設定を入れ替える（もう一度で元に戻る）。
///   --prepare-data-dir &lt;フォルダ&gt;|--user [&lt;取り込むファイル&gt;]   保存先のフォルダを（無ければ）作り、Users に変更権限を付け、フォルダの構造（_config\ など）を作って旧い置き場から移す。取り込むファイルがあれば、_pending\kasane-import.json として置く（インストーラーが使う）。--user は、いま動いているユーザー自身の保存先の構造だけを整える。
///   --ensure-data-acl [&lt;フォルダ&gt;]               保存先（省略時は環境変数 KASANE のフォルダ）に、いま動いているユーザー自身の変更権限を付ける。管理者保護で、トレイが昇格していない ADMIN_ユーザー名 として動くとき（Administrators が deny-only で、フォルダへ書けない）に、昇格して1回実行する。
///   --setup-autostart &lt;トレイのexe&gt;               ログオン時の自動起動を、管理者保護の有無に合わせて整える（有効ならユーザーごとのタスクを作って Run キーを無効にし、無効ならタスクを消す。インストーラーが使う）。
///   --remove-autostart                         自動起動のタスクと、Run キーの無効の記録を消す（アンインストール）。
///   --import-pending                           保存先（環境変数 KASANE のフォルダ）の kasane-import.json を、設定が無いものだけ取り込む（通常権限。トレイが起動時に呼ぶ）。
/// 結果は、ログ（%ProgramData%\applet\kasane\import.log）に追記する。終了コード: 0 = 成功、1 = 引数・ファイルの問題、2 = 一部または全部が失敗。
/// </summary>
public static class HeadlessCommands
{
    public const string InstallImport = "--install-import";
    public const string RestoreBackup = "--restore-import-backup";
    public const string ImportPending = "--import-pending";
    public const string PrepareDataDir = "--prepare-data-dir";
    public const string EnsureDataAcl = "--ensure-data-acl";
    /// <summary><c>--prepare-data-dir --user</c>: いま動いているユーザー自身の設定フォルダの構造だけを整える。</summary>
    public const string UserFlag = "--user";
    public const string SetupAutostart = "--setup-autostart";
    public const string RemoveAutostart = "--remove-autostart";
    public const string DumpText = "--dump-text";

    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "applet", "kasane", "import.log");

    /// <summary>引数がこのコマンドなら実行して true（終了コードを <paramref name="exitCode"/> に）。そうでなければ false。</summary>
    public static bool TryRun(string[] args, out int exitCode)
    {
        exitCode = 0;
        if (args.Length == 0) return false;

        if (args[0].Equals(InstallImport, StringComparison.OrdinalIgnoreCase))
        {
            exitCode = RunInstallImport(args.Length > 1 ? args[1] : null, PersistedSettings.OpenLocalMachine(), new FileLog(LogPath));
            return true;
        }
        if (args[0].Equals(RestoreBackup, StringComparison.OrdinalIgnoreCase))
        {
            string? target = args.Length > 1 ? args[1] : null;
            exitCode = RunRestore(target, PersistedSettings.OpenLocalMachine(), new FileLog(LogPath));
            return true;
        }
        if (args[0].Equals(PrepareDataDir, StringComparison.OrdinalIgnoreCase))
        {
            exitCode = RunPrepareDataDir(args.Length > 1 ? args[1] : null, args.Length > 2 ? args[2] : null, new FileLog(LogPath));
            return true;
        }
        if (args[0].Equals(EnsureDataAcl, StringComparison.OrdinalIgnoreCase))
        {
            exitCode = RunEnsureDataAcl(args.Length > 1 ? args[1] : null, new FileLog(LogPath));
            return true;
        }
        if (args[0].Equals(SetupAutostart, StringComparison.OrdinalIgnoreCase))
        {
            exitCode = RunSetupAutostart(args.Length > 1 ? args[1] : null, new FileLog(LogPath));
            return true;
        }
        if (args[0].Equals(RemoveAutostart, StringComparison.OrdinalIgnoreCase))
        {
            exitCode = RunRemoveAutostart(new FileLog(LogPath));
            return true;
        }
        if (args[0].Equals(ImportPending, StringComparison.OrdinalIgnoreCase))
        {
            DataFolderLayout.Ensure(); // トレイが先に整えているが、単独で呼ばれても読み書きの場所をそろえる
            exitCode = RunImportPending(new FileLog(DataPaths.ImportLog()));
            return true;
        }
        if (args[0].Equals(DumpText, StringComparison.OrdinalIgnoreCase))
        {
            Loc.Initialize(); // 一覧の文字は、表示言語の設定に従う
            // kasane.exe は画面のアプリでコンソールを持たないので、Console.OutputEncoding は設定できない（「ハンドルが無効です」で落ちた）。
            // 標準出力・標準エラーのストリームに、UTF-8 で直接書く（> や | で受けたときに届く）。
            using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            using var stderr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
            exitCode = RunDumpText(args.Length > 1 ? args[1] : null, args.Length > 2 ? args[2] : null, stdout, stderr);
            return true;
        }
        return false;
    }

    /// <summary>
    /// 割り当ての一覧（<see cref="RemapTextFormatter"/>）を書き出す（2026-11-08、GUI 計画 2-2）。<c>kasane.exe --dump-text &lt;UniqId&gt; [&lt;出力先&gt;]</c>。
    /// 保存済みの設定（project.json と helper.json）から作る（エディタで保存していない変更は入らない）。出力先を省くと標準出力へ書く
    /// （kasane.exe は画面のアプリなので、コマンドプロンプトでは <c>&gt; 出力先</c> か <c>| more</c> のように受ける）。
    /// 終了コード: 0 = 成功、1 = 引数の誤り・設定が無い、2 = 読み書きの失敗。
    /// </summary>
    /// <param name="baseDirectory">設定フォルダの代わり（単体テスト用。指定したときは、ヘルパー設定を読まない）。</param>
    public static int RunDumpText(string? uniqIdText, string? outPath, TextWriter output, TextWriter error, string? baseDirectory = null)
    {
        string t = (uniqIdText ?? "").Trim();
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t[2..];
        if (!uint.TryParse(t, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out uint uniqId) || uniqId == 0)
        {
            error.WriteLine(Loc.T($"使い方: kasane.exe {DumpText} <キーボードの UniqId(16進8桁。例: 55F70000)> [<出力先のファイル>]",
                                  $"Usage: kasane.exe {DumpText} <keyboard UniqId (8 hex digits, e.g. 55F70000)> [<output file>]"));
            return 1;
        }
        try
        {
            var project = ProjectService.TryLoad(uniqId, baseDirectory);
            if (project == null)
            {
                error.WriteLine(Loc.T($"エラー: キーボード {uniqId:X8} の設定がありません", $"Error: there are no settings for keyboard {uniqId:X8}"));
                return 1;
            }
            var file = ProjectService.FindLayoutFile(project);
            if (file == null)
            {
                error.WriteLine(Loc.T($"エラー: レイアウト「{project.LayoutName}」が見つかりません", $"Error: layout \"{project.LayoutName}\" was not found"));
                return 1;
            }
            var layout = Kasane.Layout.KeyboardLayout.Load(file);
            HelperConfig? device = null, global = null;
            if (baseDirectory == null)
            {
                var helper = new HelperSettingsModel(uniqId, TrayConfig.Load());
                if (helper.DeviceLoadError == null) device = helper.Device;
                global = helper.Global;
            }
            string text = RemapTextFormatter.Format(project, layout, device, global, RemapTextFormatter.KeyboardLabel(project), DateTime.Now, RemapTextFormatter.VersionLine());
            if (string.IsNullOrWhiteSpace(outPath)) output.Write(text);
            else File.WriteAllText(outPath.Trim().Trim('"'), text, new UTF8Encoding(true));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException)
        {
            error.WriteLine(Loc.T($"エラー: {ex.Message}", $"Error: {ex.Message}"));
            return 2;
        }
    }

    /// <summary>
    /// 保存先のフォルダを用意する。無ければ作り、Users に変更権限（サブフォルダ・ファイルへ継承）を付ける
    /// （標準ユーザーのトレイ・設定画面が、設定を保存できるように。すでにあるフォルダの権限は触らない）。
    /// 続けて、フォルダの構造（_config\・_keyboards\・_state\ など。<see cref="DataPaths"/>）を作り、以前の版で直下に置いたファイルを新しい場所へ移す
    /// （<see cref="DataFolderLayout.Ensure"/>）。取り込むファイルが指定されていれば、_pending\kasane-import.json として置く。
    /// フォルダの代わりに「--user」を渡すと、いま動いているユーザー自身の設定フォルダ（環境変数 KASANE、無ければ %LOCALAPPDATA%\applet\kasane）の構造だけを整える
    /// （権限は触らない。保存先を指定しないインストールで、インストールしたユーザーの分を先に作るため）。
    /// 引数のフォルダは、末尾が「\」でも渡せるように、「&lt;フォルダ&gt;\.」の形でも受ける（コマンドラインの「\"」の解釈を避けるため）。
    /// </summary>
    public static int RunPrepareDataDir(string? dir, string? importFile, ILog log)
    {
        log.Write($"{PrepareDataDir} {dir} {importFile}");
        bool userMode = string.Equals(dir?.Trim(), UserFlag, StringComparison.OrdinalIgnoreCase);
        if (!userMode && (string.IsNullOrWhiteSpace(dir) || !Path.IsPathFullyQualified(dir) || dir.StartsWith(@"\\")))
        {
            log.Write(Loc.T("エラー: ドライブ文字から始まるフルパスを指定してください", "Error: specify a full path that starts with a drive letter"));
            return 1;
        }

        try
        {
            string full = userMode ? Path.GetFullPath(HelperConfig.BaseDirectory) : Path.GetFullPath(dir!.Trim().Trim('"'));
            if (!Directory.Exists(full))
            {
                Directory.CreateDirectory(full);
                if (!userMode)
                {
                    GrantUsersModify(full);
                    log.Write(Loc.T($"フォルダを作り、Users に変更権限を付けました: {full}", $"Created the folder and granted Users modify permission: {full}"));
                }
            }
            // 取り込むファイルは、構造を整える（旧い場所のファイルを移す）より先に置く。復旧用のファイルが旧い場所（直下）にあるとき、
            // 先に移してしまうと、インストーラーが渡した元のパスが無くなるため。
            if (!string.IsNullOrWhiteSpace(importFile))
            {
                string src = importFile.Trim().Trim('"');
                if (File.Exists(src))
                {
                    string target = Path.Combine(DataPaths.PendingDir(full), PendingImport.FileName);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(src, target, overwrite: true);
                    log.Write(Loc.T($"取り込みファイルを置きました: {target}", $"Placed the import file: {target}"));
                }
                else log.Write(Loc.T($"エラー: 取り込みファイルがありません: {src}", $"Error: import file not found: {src}"));
            }
            DataFolderLayout.Ensure(full, log.Write);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            log.Write(Loc.T($"エラー: {ex.Message}", $"Error: {ex.Message}"));
            return 2;
        }
    }

    /// <summary>自動起動を、管理者保護の有無に合わせて整える（<see cref="Autostart.Apply"/>）。引数はトレイの exe のフルパス。</summary>
    public static int RunSetupAutostart(string? trayExe, ILog log)
    {
        log.Write($"{SetupAutostart} {trayExe}");
        if (string.IsNullOrWhiteSpace(trayExe) || !Path.IsPathFullyQualified(trayExe.Trim().Trim('"')))
        {
            log.Write(Loc.T("エラー: トレイの exe のフルパスを指定してください", "Error: specify the full path of the tray exe"));
            return 1;
        }
        try
        {
            return Autostart.Apply(Path.GetFullPath(trayExe.Trim().Trim('"')), AdminProtection.IsEnabled(), AdminProtection.GetInteractiveUsers(), log.Write);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            log.Write(Loc.T($"エラー: {ex.Message}", $"Error: {ex.Message}"));
            return 2;
        }
    }

    public static int RunRemoveAutostart(ILog log)
    {
        log.Write(RemoveAutostart);
        Autostart.Remove(log.Write);
        return 0;
    }

    private static void GrantUsersModify(string folder) =>
        GrantModify(folder, new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null));

    private static void GrantModify(string folder, System.Security.Principal.SecurityIdentifier sid)
    {
        var info = new DirectoryInfo(folder);
        var acl = info.GetAccessControl();
        acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
            sid,
            System.Security.AccessControl.FileSystemRights.Modify,
            System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
            System.Security.AccessControl.PropagationFlags.None,
            System.Security.AccessControl.AccessControlType.Allow));
        info.SetAccessControl(acl);
    }

    /// <summary>フォルダの ACL に、そのアカウント自身への許可（変更権限以上）がすでにあるか。グループ経由の権限は数えない。</summary>
    private static bool HasModifyFor(string folder, System.Security.Principal.SecurityIdentifier sid)
    {
        var acl = new DirectoryInfo(folder).GetAccessControl();
        foreach (System.Security.AccessControl.FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)))
        {
            if (rule.AccessControlType == System.Security.AccessControl.AccessControlType.Allow
                && rule.IdentityReference.Equals(sid)
                && (rule.FileSystemRights & System.Security.AccessControl.FileSystemRights.Modify) == System.Security.AccessControl.FileSystemRights.Modify)
                return true;
        }
        return false;
    }

    /// <summary>
    /// 保存先のフォルダに、いま動いているユーザー自身（昇格したプロセスのトークンのユーザー）への変更権限を付ける。
    /// 管理者保護では、トレイ（uiAccess）は昇格しない ADMIN_ユーザー名 として動き、Administrators が deny-only になる。フォルダの権限が
    /// Administrators と元のユーザーにしか無いと、トレイは書けない。昇格したプロセスは Administrators が有効なので ACL を直せる。
    /// 昇格しても同じアカウント（SMAA）なので、このユーザー自身を足せば、トレイと設定画面の両方が書ける。他のユーザーには広げない。
    /// すでに付いていれば何もしない（従来の UAC では元のユーザー自身の権限が付いているので、何もしない）。
    /// </summary>
    public static int RunEnsureDataAcl(string? dir, ILog log)
    {
        log.Write($"{EnsureDataAcl} {dir}");
        try
        {
            string full = Path.GetFullPath(string.IsNullOrWhiteSpace(dir) ? HelperConfig.BaseDirectory : dir.Trim().Trim('"'));
            var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            if (sid == null)
            {
                log.Write(Loc.T("エラー: 実行ユーザーを取得できません", "Error: could not get the current user"));
                return 2;
            }
            Directory.CreateDirectory(full);
            if (HasModifyFor(full, sid))
            {
                log.Write(Loc.T($"すでに権限があります: {full} ({sid.Value})", $"Access is already granted: {full} ({sid.Value})"));
                return 0;
            }
            GrantModify(full, sid);
            log.Write(Loc.T($"変更権限を付けました: {full} ({sid.Value})", $"Granted modify permission: {full} ({sid.Value})"));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            log.Write(Loc.T($"エラー: {ex.Message}", $"Error: {ex.Message}"));
            return 2;
        }
    }

    public static int RunImportPending(ILog log)
    {
        try
        {
            var report = new PortableReport();
            var result = PendingImport.RunWithDriver(null, report);
            if (!result.FileFound) return 0;
            foreach (var l in report.Lines)
                log.Write((l.Level switch { ReportLevel.Error => Loc.T("エラー: ", "Error: "), ReportLevel.Warning => Loc.T("注意: ", "Note: "), _ => "" }) + l.Text);
            return report.HasErrors ? 2 : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Write(Loc.T($"エラー: {ex.Message}", $"Error: {ex.Message}"));
            return 2;
        }
    }

    public static int RunInstallImport(string? path, PersistedSettings store, ILog log)
    {
        log.Write($"{InstallImport} {path}");
        if (string.IsNullOrWhiteSpace(path)) { log.Write(Loc.T("エラー: 設定ファイルが指定されていません", "Error: no settings file was specified")); return 1; }
        if (!File.Exists(path)) { log.Write(Loc.T($"エラー: ファイルがありません: {path}", $"Error: file not found: {path}")); return 1; }
        if (!PortableIO.TryRead(path, out var file, out string? error))
        {
            log.Write(Loc.T($"エラー: {error}", $"Error: {error}"));
            return 1;
        }

        var report = new PortableReport();
        var result = DriverImport.Apply(file!, store, report);
        foreach (var l in report.Lines)
            log.Write((l.Level switch { ReportLevel.Error => Loc.T("エラー: ", "Error: "), ReportLevel.Warning => Loc.T("注意: ", "Note: "), _ => "" }) + l.Text);
        log.Write(Loc.T($"結果: 書き込み {result.Written}(退避 {result.BackedUp})、飛ばした {result.Skipped}", $"Result: written {result.Written} (backed up {result.BackedUp}), skipped {result.Skipped}"));
        return result.Skipped > 0 || report.HasErrors ? 2 : 0;
    }

    public static int RunRestore(string? target, PersistedSettings store, ILog log)
    {
        log.Write($"{RestoreBackup} {target}");
        var names = string.IsNullOrEmpty(target) || target.Equals("--all", StringComparison.OrdinalIgnoreCase)
            ? store.ListBackups()
            : new List<string> { target };
        if (names.Count == 0) { log.Write(Loc.T("復元できる退避がありません", "There are no backups to restore")); return 1; }

        int failed = 0;
        foreach (var n in names)
        {
            try
            {
                if (store.Restore(n)) log.Write(Loc.T($"{n}: 退避と入れ替えました(キーボードの接続し直しか再起動で反映されます)", $"{n}: swapped with the backup (takes effect after reconnecting the keyboard or restarting)"));
                else { log.Write(Loc.T($"エラー: {n}: 退避がありません", $"Error: {n}: no backup")); failed++; }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                log.Write(Loc.T($"エラー: {n}: {ex.Message}", $"Error: {n}: {ex.Message}"));
                failed++;
            }
        }
        return failed > 0 ? 2 : 0;
    }

    public interface ILog
    {
        void Write(string line);
    }

    /// <summary>ファイルへ追記するログ（書けなくても処理は続ける）。</summary>
    public sealed class FileLog : ILog
    {
        private readonly string _path;
        public FileLog(string path) { _path = path; }

        public void Write(string line)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (File.Exists(_path) && new FileInfo(_path).Length > 200_000) File.Delete(_path);
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}", new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* 記録できなくても続ける */ }
        }
    }
}
