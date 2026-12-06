using System.Windows;

namespace KasaneLicense;

public partial class App : System.Windows.Application
{
    private Kasane.Interop.SingleInstance? _singleInstance;

    // Windows のハイコントラストのときは、ライトの固定色（LicenseLight.xaml）をやめて、システムの色に従う。
    // アプリ直下に置いたキーは、あとから足した辞書より優先される。ハイコントラストでなくなったら外して、辞書の色へ戻す。
    private static readonly string[] LicenseKeys =
        { "Theme.LicenseMuted", "Theme.LicenseMuted2", "Theme.LicenseLine", "Theme.LicenseLine2", "Theme.LicenseReadOnly", "Theme.LicenseError" };

    private void ApplyHighContrastColors()
    {
        if (Kasane.Views.AppTheme.IsHighContrast)
        {
            foreach (var key in LicenseKeys)
            {
                bool isLine = key.Contains("Line");
                bool isBackground = key.EndsWith("ReadOnly");
                Resources[key] = isLine ? SystemColors.ControlTextBrush : isBackground ? SystemColors.WindowBrush : SystemColors.WindowTextBrush;
            }
        }
        else
        {
            foreach (var key in LicenseKeys) Resources.Remove(key);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstance = Kasane.Interop.SingleInstance.TryAcquire(@"Local\kasane-license", e.Args);
        if (_singleInstance == null)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            ClientDebugLog.Log($"DispatcherUnhandledException: {args.Exception}");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            ClientDebugLog.Log($"AppDomain UnhandledException: {args.ExceptionObject}");
        };

        // MainWindow（StartupUri）が生成される前に表示言語を確定させる。
        LocalizationHelper.Initialize();
        // 色のモード（tray.json の ColorMode。kasane の設定の「全般」タブで選ぶ）。最初の画面の前に適用する。
        Kasane.Views.AppTheme.Initialize(Kasane.Model.ColorModeStore.Read(), kasaneMetrics: false);
        ApplyHighContrastColors();
        Kasane.Views.AppTheme.Changed += ApplyHighContrastColors;
        base.OnStartup(e);
    }
}
