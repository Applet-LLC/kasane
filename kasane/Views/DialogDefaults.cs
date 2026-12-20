using System.IO;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// ファイル・フォルダを選ぶ画面の、開き始めのフォルダの既定。
/// 初めて開くときは、設定フォルダの中の目的別のフォルダを開く（書き出しは _exports\&lt;形式&gt;、取り込みは _imports\&lt;形式&gt;、復旧用は recovery）。
/// 設定フォルダは、環境変数 KASANE のフォルダ。未設定なら %LOCALAPPDATA%\applet\kasane（<see cref="HelperConfig.BaseDirectory"/>）。構造は <see cref="DataPaths"/>。
/// （何も指定しないと、プログラムの作業フォルダ、つまり exe やソースのあるフォルダが開き、書き出したファイルがそこに溜まってしまう。）
/// 目的ごとに <c>ClientGuid</c> を決めておくと、Windows が、その目的で最後に使ったフォルダを覚えて、次回はそこから開く。
/// 覚えているフォルダは <c>InitialDirectory</c> より優先されるので、以前の版（設定フォルダの直下を開いていた）で覚えたフォルダが残らないよう、
/// 構造を整えた版（フォルダ構造 2）で、識別子をすべて新しい値にした。
/// </summary>
internal static class DialogDefaults
{
    /// <summary>設定フォルダ。無ければ作る（作れなければ、利用者の「ドキュメント」フォルダ）。</summary>
    public static string DataFolder => Ensure(HelperConfig.BaseDirectory, null);

    /// <summary>書き出しの既定の保存先 _exports\&lt;形式&gt;。無ければ作る（作れなければ <see cref="DataFolder"/>）。</summary>
    public static string ExportFolder(string format) => Ensure(DataPaths.ExportsDir(format), DataFolder);

    /// <summary>取り込むファイルの置き場 _imports\&lt;形式&gt;。無ければ作る（作れなければ <see cref="DataFolder"/>）。</summary>
    public static string ImportFolder(string format) => Ensure(DataPaths.ImportsDir(format), DataFolder);

    /// <summary>復旧用ファイルの置き場 recovery。</summary>
    public static string RecoveryFolder => Ensure(DataPaths.RecoveryDir(), DataFolder);

    /// <summary>QMK の、位置の対応に使うテンプレート（keymap.json）の置き場 imports\qmk\templates。</summary>
    public static string TemplateFolder => Ensure(Path.Combine(DataPaths.ImportsDir("qmk"), DataPaths.QmkTemplatesFolder), DataFolder);

    /// <summary>書き出し先の親（exports）。「フォルダを開く」の既定。</summary>
    public static string ExportsRoot => Ensure(DataPaths.ExportsDir(), DataFolder);

    private static string Ensure(string dir, string? fallback)
    {
        try
        {
            Directory.CreateDirectory(dir);
            return dir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return fallback ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }
    }

    // 目的ごとの識別子（変えると、覚えているフォルダが別になる）。フォルダ構造 2 で、すべて新しい値にした。
    public static readonly Guid SettingsExport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b01");
    public static readonly Guid SettingsImport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b02");
    public static readonly Guid KeymapToolExport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b03");
    public static readonly Guid Nicola = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b04");
    public static readonly Guid Kle = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b05");
    public static readonly Guid Nodoka = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b06");
    public static readonly Guid Kanata = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b07");
    public static readonly Guid Karabiner = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b08");
    public static readonly Guid ExternalExport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b09");
    public static readonly Guid NodokaExport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b0a");
    public static readonly Guid DvorakJ = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b0b");
    public static readonly Guid DvorakJExport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b0c");
    /// <summary>復旧用ファイルの書き出し（_recovery\ を開く）。</summary>
    public static readonly Guid RecoveryExport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b0d");
    public static readonly Guid QmkImport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b0e");
    public static readonly Guid QmkTemplate = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b0f");
    public static readonly Guid QmkExport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b10");
    public static readonly Guid QmkCExport = new("0b3f6a1e-5a3c-4d36-9a52-6f6c1d0b7b11");
}
