using System.Globalization;
using System.IO;

namespace Kasane.Model;

/// <summary>
/// 設定フォルダ（環境変数 KASANE のフォルダ。無ければ %LOCALAPPDATA%\applet\kasane。<see cref="HelperConfig.BaseDirectory"/>）の中の置き場所を、1か所にまとめる。
/// 構造（版 2）は docs/SETTINGS-FILES.md の第 2 節と、フォルダの中の README.txt に書く。
/// <code>
/// _config\      アプリの設定（tray.json）          _keyboards\&lt;UniqId&gt;\  キーボードごとの設定（project.json・helper.json）
/// _state\       アプリが自動で書く状態              _logs\                 ログ
/// backup\      自動のバックアップ                  _recovery\             復旧用ファイル
/// _pending\     インストーラーが置く取り込み待ち    Layouts\              利用者のレイアウト
/// _exports\&lt;形式&gt;\  書き出しの既定の保存先       _imports\&lt;形式&gt;\       取り込むファイルの置き場
/// </code>
/// 版 1（以前の版）では、config・state・logs・recovery・pending の中身と、keyboards の中身が、設定フォルダの直下にあった。
/// 起動時に <see cref="DataFolderLayout.Ensure"/> が新しい場所へ移すが、移せなかったものが残っていても設定を失わないよう、
/// 読み書きには <see cref="DataFile.Resolved"/>（新しい場所にあればそれ、無くて旧い場所にあれば旧い場所）を使う。
/// 1つのファイルが新旧の2か所に分かれないよう、旧い場所にしか無いあいだは、そこで読み書きを続ける。
/// </summary>
public static class DataPaths
{
    /// <summary>フォルダ構造の版。この版より小さいときだけ、<see cref="DataFolderLayout.Ensure"/> が旧い場所から移す。</summary>
    public const int LayoutVersion = 2;

    /// <summary>構造の版の印（設定フォルダの直下。中身は <c>{"layout":2}</c>）。</summary>
    public const string MarkerFileName = ".kasane-layout";

    public const string ReadmeFileName = "README.txt";

    public static string Base(string? baseDirectory = null) => baseDirectory ?? HelperConfig.BaseDirectory;

    // ------------------------------------------------------------------
    // フォルダ
    // ------------------------------------------------------------------

    public const string ConfigFolder = "_config";
    public const string KeyboardsFolder = "_keyboards";
    public const string LayoutsFolder = "Layouts";
    public const string StateFolder = "_state";
    public const string LogsFolder = "_logs";
    public const string BackupFolder = "backup";
    public const string RecoveryFolder = "_recovery";
    public const string PendingFolder = "_pending";
    public const string ExportsFolder = "_exports";
    public const string ImportsFolder = "_imports";

    /// <summary>書き出しの形式（_exports\ の下のフォルダ名）。</summary>
    public static readonly string[] ExportFormats = { "kasane", "keymaptool", "kanata", "karabiner", "nodoka", "dvorakj", "nicola", "qmk" };

    /// <summary>取り込みの形式（_imports\ の下のフォルダ名）。</summary>
    public static readonly string[] ImportFormats = { "kasane", "kanata", "karabiner", "nodoka", "dvorakj", "kle", "nicola", "qmk" };

    /// <summary>_imports\qmk の下の、位置の対応に使うテンプレートの置き場。</summary>
    public const string QmkTemplatesFolder = "templates";

    public static string ConfigDir(string? b = null) => Path.Combine(Base(b), ConfigFolder);
    public static string KeyboardsDir(string? b = null) => Path.Combine(Base(b), KeyboardsFolder);
    public static string LayoutsDir(string? b = null) => Path.Combine(Base(b), LayoutsFolder);
    public static string StateDir(string? b = null) => Path.Combine(Base(b), StateFolder);
    public static string LogsDir(string? b = null) => Path.Combine(Base(b), LogsFolder);
    public static string BackupDir(string? b = null) => Path.Combine(Base(b), BackupFolder);
    public static string RecoveryDir(string? b = null) => Path.Combine(Base(b), RecoveryFolder);
    public static string PendingDir(string? b = null) => Path.Combine(Base(b), PendingFolder);

    /// <summary>書き出しの既定の保存先 _exports\&lt;形式&gt;。形式が <see cref="ExportFormats"/> に無いときは exports 自体。</summary>
    public static string ExportsDir(string? format = null, string? b = null) =>
        format == null ? Path.Combine(Base(b), ExportsFolder) : Path.Combine(Base(b), ExportsFolder, Checked(format, ExportFormats));

    /// <summary>取り込むファイルの置き場 _imports\&lt;形式&gt;。</summary>
    public static string ImportsDir(string? format = null, string? b = null) =>
        format == null ? Path.Combine(Base(b), ImportsFolder) : Path.Combine(Base(b), ImportsFolder, Checked(format, ImportFormats));

    private static string Checked(string format, string[] known)
    {
        if (Array.IndexOf(known, format) < 0) throw new ArgumentException($"unknown format: {format}", nameof(format));
        return format;
    }

    /// <summary>設定フォルダの中に、無ければ作るフォルダ（<see cref="DataFolderLayout.Ensure"/> が使う）。</summary>
    public static IEnumerable<string> AllFolders(string? b = null)
    {
        yield return ConfigDir(b);
        yield return KeyboardsDir(b);
        yield return LayoutsDir(b);
        yield return StateDir(b);
        yield return LogsDir(b);
        yield return BackupDir(b);
        yield return RecoveryDir(b);
        yield return PendingDir(b);
        foreach (var f in ExportFormats) yield return ExportsDir(f, b);
        foreach (var f in ImportFormats) yield return ImportsDir(f, b);
        yield return Path.Combine(ImportsDir("qmk", b), QmkTemplatesFolder);
    }

    // ------------------------------------------------------------------
    // アプリが管理するファイル
    // ------------------------------------------------------------------

    /// <summary>版 1 では設定フォルダの直下にあり、版 2 で <see cref="Folder"/> に移ったファイル。</summary>
    public sealed record ManagedFile(string FileName, string Folder);

    public static readonly ManagedFile TrayConfigFile = new("tray.json", ConfigFolder);
    public static readonly ManagedFile TrayStateFile = new("tray-state.json", StateFolder);
    public static readonly ManagedFile TrayMapOffFile = new("tray-mapoff.json", StateFolder);
    public static readonly ManagedFile TrayAutoOffFile = new("tray-autooff.json", StateFolder);
    public static readonly ManagedFile EditorStateFile = new("editor-state.json", StateFolder);
    public static readonly ManagedFile TrayLogFile = new("tray.log", LogsFolder);
    public static readonly ManagedFile ImportLogFile = new("import.log", LogsFolder);
    public static readonly ManagedFile RecoveryFile = new("kasane-recovery.kasane.json", RecoveryFolder);
    public static readonly ManagedFile PendingImportFile = new("kasane-import.json", PendingFolder);

    /// <summary>移す対象のすべて（<see cref="DataFolderLayout"/> が使う）。</summary>
    public static readonly ManagedFile[] AllManagedFiles =
    {
        TrayConfigFile, TrayStateFile, TrayMapOffFile, TrayAutoOffFile, EditorStateFile,
        TrayLogFile, ImportLogFile, RecoveryFile, PendingImportFile,
    };

    public static DataFile Of(ManagedFile file, string? b = null) =>
        new(Path.Combine(Base(b), file.Folder, file.FileName), Path.Combine(Base(b), file.FileName));

    public static DataFile TrayConfig(string? b = null) => Of(TrayConfigFile, b);
    public static DataFile TrayState(string? b = null) => Of(TrayStateFile, b);
    public static DataFile TrayMapOff(string? b = null) => Of(TrayMapOffFile, b);
    public static DataFile TrayAutoOff(string? b = null) => Of(TrayAutoOffFile, b);
    public static DataFile EditorState(string? b = null) => Of(EditorStateFile, b);
    public static DataFile Recovery(string? b = null) => Of(RecoveryFile, b);
    public static DataFile PendingImport(string? b = null) => Of(PendingImportFile, b);

    /// <summary>ログは、いつも新しい場所に書く（旧い場所に残っていても、続きを書かない）。</summary>
    public static string TrayLog(string? b = null) => Path.Combine(LogsDir(b), TrayLogFile.FileName);
    public static string EditorLog(string? b = null) => Path.Combine(LogsDir(b), "editor.log");
    public static string ImportLog(string? b = null) => Path.Combine(LogsDir(b), ImportLogFile.FileName);
    public static string MigrateLog(string? b = null) => Path.Combine(LogsDir(b), "migrate.log");

    // ------------------------------------------------------------------
    // キーボードごとのファイル
    // ------------------------------------------------------------------

    public const string ProjectFileName = "project.json";

    /// <summary>キーボードのフォルダ名（UniqId を 8 桁の 16 進数にしたもの）。</summary>
    public static string KeyboardFolderName(uint uniqId) => uniqId.ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>キーボード 1 台のフォルダ（_keyboards\&lt;UniqId&gt;）。</summary>
    public static string KeyboardDir(uint uniqId, string? b = null) => Path.Combine(KeyboardsDir(b), KeyboardFolderName(uniqId));

    /// <summary>版 1 でのキーボード 1 台のフォルダ（設定フォルダの直下の &lt;UniqId&gt;）。</summary>
    public static string LegacyKeyboardDir(uint uniqId, string? b = null) => Path.Combine(Base(b), KeyboardFolderName(uniqId));

    public static DataFile KeyboardFile(uint uniqId, string fileName, string? b = null) =>
        new(Path.Combine(KeyboardDir(uniqId, b), fileName), Path.Combine(LegacyKeyboardDir(uniqId, b), fileName));

    public static DataFile Project(uint uniqId, string? b = null) => KeyboardFile(uniqId, ProjectFileName, b);
    public static DataFile Helper(uint uniqId, string? b = null) => KeyboardFile(uniqId, HelperConfig.FileName, b);

    /// <summary>フォルダ名が、キーボードのフォルダ（8 桁の 16 進数）なら、その UniqId。</summary>
    public static bool TryParseKeyboardFolder(string name, out uint uniqId)
    {
        uniqId = 0;
        return name.Length == 8 && uint.TryParse(name, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uniqId);
    }

    /// <summary>
    /// 設定のあるキーボードの UniqId を、新しい場所（_keyboards\）と、旧い場所（設定フォルダの直下）の両方から集める（重複なし・昇順）。
    /// 8 桁の 16 進数の名前のフォルダだけを数える。
    /// </summary>
    public static List<uint> KeyboardIds(string? b = null)
    {
        var ids = new SortedSet<uint>();
        foreach (string dir in new[] { KeyboardsDir(b), Base(b) })
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string sub in Directory.EnumerateDirectories(dir))
                    if (TryParseKeyboardFolder(Path.GetFileName(sub), out uint id)) ids.Add(id);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return ids.ToList();
    }
}

/// <summary>
/// 新しい場所（<see cref="New"/>）と、版 1 での場所（<see cref="Legacy"/>）の組。
/// 読み書きは <see cref="Resolved"/>、消すときは <see cref="DeleteAll"/>。
/// </summary>
public readonly record struct DataFile(string New, string Legacy)
{
    /// <summary>新しい場所にあればそれ。無くて旧い場所にあれば旧い場所。どちらにも無ければ新しい場所（これから作る場所）。</summary>
    public string Resolved => !File.Exists(New) && File.Exists(Legacy) ? Legacy : New;

    public bool Exists => File.Exists(New) || File.Exists(Legacy);

    /// <summary>新旧どちらの場所のファイルも消す（旧い場所に残ったものが、新しい方を消したあとに「復活」しないように）。</summary>
    public void DeleteAll()
    {
        // File.Delete は、ファイルが無いのはよいが、フォルダが無いと例外になる（旧い場所のフォルダは、たいてい無い）。
        if (File.Exists(New)) File.Delete(New);
        if (File.Exists(Legacy)) File.Delete(Legacy);
    }
}
