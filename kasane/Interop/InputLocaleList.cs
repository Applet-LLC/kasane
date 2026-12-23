using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Kasane.Model;
using Microsoft.Win32;

namespace Kasane.Interop;

/// <summary>この PC に入っている入力言語 1 つ分。</summary>
public sealed record InstalledInputLocale(uint Hkl, string Name);

/// <summary>この PC に入っている入力言語の一覧（アプリ別レイヤーの条件「入力言語」で選ぶため。2026-12-23）。</summary>
public static class InputLocaleList
{
    private const string LayoutsKey = @"SYSTEM\CurrentControlSet\Control\Keyboard Layouts";

    /// <summary>入っている順に返す。取れなければ空。</summary>
    public static List<InstalledInputLocale> Enumerate()
    {
        int count = GetKeyboardLayoutList(0, null);
        if (count <= 0) return new List<InstalledInputLocale>();
        var list = new IntPtr[count];
        count = GetKeyboardLayoutList(count, list);
        return list.Take(count).Select(h => unchecked((uint)h.ToInt64())).Where(h => h != 0).Distinct()
                   .Select(h => new InstalledInputLocale(h, NameOf(h))).ToList();
    }

    /// <summary>言語の名前。言語の標準と違うレイアウトのときは、レイアウトの名前も添える。</summary>
    public static string NameOf(uint hkl)
    {
        string language = LanguageName(InputLocale.LanguageOf(hkl));
        uint high = hkl >> 16;
        if (high == InputLocale.LanguageOf(hkl)) return language;
        string? layout = LayoutName(hkl);
        return string.IsNullOrEmpty(layout) ? language : $"{language} - {layout}";
    }

    private static string LanguageName(ushort langId)
    {
        try
        {
            var culture = CultureInfo.GetCultureInfo(langId);
            return Loc.T(culture.DisplayName, culture.EnglishName);
        }
        catch (CultureNotFoundException) { return langId.ToString("X4", CultureInfo.InvariantCulture); }
    }

    // 上位 16 ビット: 0xE… は IME（HKL がそのままキー名）、0xF… は Layout Id で引く、それ以外は、その値の言語の標準のレイアウト。
    private static string? LayoutName(uint hkl)
    {
        try
        {
            using var layouts = Registry.LocalMachine.OpenSubKey(LayoutsKey);
            if (layouts == null) return null;
            uint high = hkl >> 16;
            string? klid = (high & 0xF000) switch
            {
                0xE000 => InputLocale.FormatHkl(hkl),
                0xF000 => layouts.GetSubKeyNames().FirstOrDefault(name => HasLayoutId(layouts, name, high & 0x0FFF)),
                _ => high.ToString("X8", CultureInfo.InvariantCulture),
            };
            if (klid == null) return null;
            using var key = layouts.OpenSubKey(klid);
            if (key == null) return null;
            if (key.GetValue("Layout Display Name", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string indirect)
            {
                var sb = new StringBuilder(260);
                if (SHLoadIndirectString(indirect, sb, (uint)sb.Capacity, IntPtr.Zero) == 0 && sb.Length > 0) return sb.ToString();
            }
            return key.GetValue("Layout Text") as string;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or System.IO.IOException) { return null; }
    }

    private static bool HasLayoutId(RegistryKey layouts, string name, uint id)
    {
        using var key = layouts.OpenSubKey(name);
        return key?.GetValue("Layout Id") is string s &&
               uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value) && value == id;
    }

    [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int count, IntPtr[]? list);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string source, StringBuilder output, uint outputLength, IntPtr reserved);
}
