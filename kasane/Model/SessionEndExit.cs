using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Kasane.Model;

/// <summary>
/// Windows の終了（ログオフ・再起動・インストーラーからの終了要求）の途中でエラーになったときの、画面を出さない終わり方（2026-12-23）。
/// 起動したままインストールすると実行ファイルが差し替わり、まだ読んでいない部品（単一ファイルの中の DLL）を読めなくなる。
/// 終了の処理がそれで失敗したとき、エラーの画面を出すと、「OK」を待つ間 Windows の再起動が止まる。
/// </summary>
public static class SessionEndExit
{
    /// <summary>エラーを <c>_logs\editor.log</c> に書く。書けなくても例外を出さない。</summary>
    public static bool TryLog(string message, string? baseDir = null)
    {
        try
        {
            string path = DataPaths.EditorLog(baseDir);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}", new UTF8Encoding(false));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// 未保存の変更を保存し、記録して、すぐに終わる。通常の終了の処理は同じ部品を読もうとしてまた失敗しうるので、使わない。
    /// </summary>
    public static void SaveLogAndTerminate(Exception error, Action save)
    {
        try { save(); }
        catch (Exception ex) { TryLog("SessionEnd: 保存できませんでした: " + ex); }
        TryLog("SessionEnd: Windows の終了中のエラー（画面は出さずに終了）: " + error);
        TerminateProcess(GetCurrentProcess(), 1);
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(IntPtr process, uint exitCode);
}
