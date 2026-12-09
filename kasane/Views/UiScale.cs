using System.IO;
using System.Windows;
using Kasane.Model;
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
        _userZoom = ClampPercent(TrayConfig.Load().KeyboardScalePercent) / 100.0; // 前回の倍率を引き継ぐ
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
        Persist();
        Changed?.Invoke();
    }

    /// <summary>設定画面から倍率（%）を決める。保存は設定画面が行う。</summary>
    public static void SetUserPercent(int percent)
    {
        double next = ClampPercent(percent) / 100.0;
        if (Math.Abs(next - _userZoom) < 0.0001) return;
        _userZoom = next;
        Changed?.Invoke();
    }

    /// <summary>保存されていた値が 10 刻みでない・範囲外のときは、最も近い 10 刻みの値にし、50〜300 に収める。</summary>
    public static int ClampPercent(int percent) =>
        Math.Clamp((int)Math.Round(percent / 10.0, MidpointRounding.AwayFromZero) * 10, (int)Math.Round(MinUserZoom * 100), (int)Math.Round(MaxUserZoom * 100));

    // 変えた倍率を tray.json に残す（読めない・書けないときは、今回だけの倍率にする）。
    private static void Persist()
    {
        try
        {
            var config = TrayConfig.Load();
            config.KeyboardScalePercent = (int)Math.Round(_userZoom * 100);
            config.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>キーボード図に、倍率を掛ける。倍率が変わったら追従する（要素が外れたら追従をやめる）。</summary>
    public static void Attach(FrameworkElement canvas)
    {
        void Apply() => canvas.LayoutTransform = Math.Abs(Zoom - 1) < 0.001 ? System.Windows.Media.Transform.Identity : new System.Windows.Media.ScaleTransform(Zoom, Zoom);
        Apply();
        canvas.Loaded += (_, _) => { Apply(); Changed += Apply; };
        canvas.Unloaded += (_, _) => Changed -= Apply;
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
