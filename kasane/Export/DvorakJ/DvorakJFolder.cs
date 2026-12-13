using System.IO;
using System.Text;

namespace Kasane.Export.DvorakJ;

/// <summary>
/// 書き出した配列ファイル一式を、フォルダに保存する。
/// DvorakJ のフォルダ（DvorakJ.ahk か DvorakJ.exe と、user\setting.ini がある）なら、配列ファイルを data の下に置き、
/// setting.ini は書き出しに関わるキーだけを書き換える（書き換える前に、日時つきの控えを作る）。
/// DvorakJ のフォルダでなければ、同じ形のフォルダ構成で配列ファイルを置き、setting.ini に書く値は別のファイル（<see cref="ValuesFileName"/>）にする。
/// 配列ファイルは UTF-8（BOM なし）、改行は CRLF（DvorakJ は CRLF でないと読めない）。
/// </summary>
public static class DvorakJFolder
{
    public const string ValuesFileName = "kasane-setting.ini";

    public static string IniPath(string root) => Path.Combine(root, "user", "setting.ini");

    public static bool IsDvorakJFolder(string root) =>
        File.Exists(IniPath(root)) && (File.Exists(Path.Combine(root, "DvorakJ.ahk")) || File.Exists(Path.Combine(root, "DvorakJ.exe")));

    /// <summary>保存する。書いたファイルのパスを返す。<paramref name="backup"/> は setting.ini の控え（作らなければ null）。</summary>
    public static List<string> Save(DvorakJExport export, string root, out string? backup)
    {
        backup = null;
        var written = new List<string>();
        bool dvorakj = IsDvorakJFolder(root);
        string fullRoot = Path.GetFullPath(root);
        foreach (var f in export.Files)
        {
            string path = Path.GetFullPath(Path.Combine(fullRoot, f.RelativePath));
            if (!path.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("bad path: " + f.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // BOM を付ける。DvorakJ (AutoHotkey v1) は FileRead に文字コードを指定しないので、BOM が無いと Windows の既定の文字コード（日本語版なら CP932）として読む。
            // そうなると 1 行目の「順に打鍵する配列」が化けて、同時に打鍵する配列として読まれる（実物の DvorakJ で確かめた。2026-12-13）。
            File.WriteAllText(path, ToCrlf(f.Text), new UTF8Encoding(true));
            written.Add(path);
        }
        if (dvorakj)
        {
            string ini = IniPath(root);
            byte[] bytes = File.ReadAllBytes(ini);
            backup = ini + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".bak";
            File.Copy(ini, backup, overwrite: false);
            var enc = DetectEncoding(bytes);
            string text = Kasane.Import.DvorakJ.DvorakJText.Decode(bytes);
            File.WriteAllText(ini, ApplyIni(text, export.Ini), enc);
            written.Add(ini);
        }
        else
        {
            string path = Path.Combine(fullRoot, ValuesFileName);
            File.WriteAllText(path, ApplyIni("", export.Ini), new UnicodeEncoding(false, true));
            written.Add(path);
        }
        return written;
    }

    private static string ToCrlf(string s) => s.Replace("\r\n", "\n").Replace("\n", "\r\n");

    /// <summary>元のファイルと同じ文字コード（BOM の有無も同じ）。BOM が無ければ UTF-8。</summary>
    private static Encoding DetectEncoding(byte[] b)
    {
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return new UnicodeEncoding(false, true);
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return new UnicodeEncoding(true, true);
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return new UTF8Encoding(true);
        return new UTF8Encoding(false);
    }

    /// <summary>
    /// INI の文字列に値を書く。あるキーは値だけを置き換え、無いキーはその節の最後に足す（節が無ければ節ごと足す）。
    /// ほかの行は、そのまま残す。改行は CRLF にする。
    /// </summary>
    public static string ApplyIni(string text, IEnumerable<DvorakJIniValue> values)
    {
        var lines = Kasane.Import.Nodoka.NodokaText.SplitLines(text);
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        foreach (var v in values)
        {
            int section = -1, end = lines.Count, found = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith('[') && t.EndsWith(']'))
                {
                    if (section >= 0) { end = i; break; }
                    if (t[1..^1].Trim().Equals(v.Section, StringComparison.OrdinalIgnoreCase)) section = i;
                    continue;
                }
                if (section < 0) continue;
                int eq = t.IndexOf('=');
                if (eq > 0 && t[..eq].Trim().Equals(v.Key, StringComparison.OrdinalIgnoreCase)) found = i;
            }
            string line = v.Key + "=" + v.Value;
            if (found >= 0) lines[found] = line;
            else if (section >= 0)
            {
                // 節の最後の空でない行のあとに足す。
                int at = end;
                while (at - 1 > section && lines[at - 1].Trim().Length == 0) at--;
                lines.Insert(at, line);
            }
            else
            {
                lines.Add("[" + v.Section + "]");
                lines.Add(line);
            }
        }
        return string.Join("\r\n", lines) + "\r\n";
    }
}
