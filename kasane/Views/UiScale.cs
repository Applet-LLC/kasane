using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Kasane.Views;

/// <summary>
/// キー図の拡大率（2026-12-06、アクセシビリティ計画 1-3b）。Windows の「テキストを大きくする」（設定 → アクセシビリティ → 文字のサイズ。100〜225%）と、
/// 利用者が Ctrl+マウスホイール／Ctrl+＋／Ctrl+－／Ctrl+0 で変える倍率を掛け合わせる。WPF の文字は、Windows の文字サイズ設定には追従しないので、キー図に自前で掛ける。
/// </summary>
public static class UiScale
{
    public const double MinUserZoom = 0.5;
    public const double MaxUserZoom = 3.0;
    private const double Step = 0.1;

    private static double _userZoom = 1.0;
    private static double _systemTextScale = ReadSystemTextScale();
    private static bool _hooked;

    /// <summary>倍率が変わった（利用者の操作、または Windows の文字サイズの変更）。</summary>
    public static event Action? Changed;

    /// <summary>Windows の「テキストを大きくする」の倍率（1.0〜2.25）。</summary>
    public static double SystemTextScale => _systemTextScale;

    public static double UserZoom => _userZoom;

    /// <summary>キー図に掛ける倍率。</summary>
    public static double Zoom => _systemTextScale * _userZoom;

    public static void Initialize()
    {
        if (_hooked) return;
        _hooked = true;
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category != UserPreferenceCategory.Accessibility && e.Category != UserPreferenceCategory.Window) return;
            double now = ReadSystemTextScale();
            if (Math.Abs(now - _systemTextScale) < 0.001) return;
            _systemTextScale = now;
            Application.Current?.Dispatcher.BeginInvoke(new Action(() => Changed?.Invoke()));
        };
    }

    /// <summary>利用者の倍率を、段階（10%）で変える。<paramref name="steps"/> が 0 なら 100% に戻す。</summary>
    public static void Adjust(int steps)
    {
        double next = steps == 0 ? 1.0 : Math.Round(_userZoom + steps * Step, 1);
        next = Math.Clamp(next, MinUserZoom, MaxUserZoom);
        if (Math.Abs(next - _userZoom) < 0.0001) return;
        _userZoom = next;
        Changed?.Invoke();
    }

    /// <summary>画面に出す倍率の文字（例: 「125%」）。</summary>
    public static string Percent => $"{Math.Round(Zoom * 100)}%";

    // HKCU\Software\Microsoft\Accessibility\TextScaleFactor（DWORD、100〜225）。無ければ 100%。
    private static double ReadSystemTextScale()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility");
            if (key?.GetValue("TextScaleFactor") is int v) return Math.Clamp(v, 100, 225) / 100.0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // 取れなければ 100%
        }
        return 1.0;
    }
}
