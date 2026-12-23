using System.Windows;

namespace Kasane;

public partial class App : System.Windows.Application
{
    private Kasane.Interop.SingleInstance? _singleInstance;

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    // Windows が終了を求めてきた（WPF は、このあとアプリを終わらせる）。
    private bool _sessionEnding;

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _sessionEnding = true;
        base.OnSessionEnding(e);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // 画面を出さないコマンド（インストーラーの取り込み・復元）。単一起動の確認より前に実行して、終わったら終了する。
        if (Kasane.Cli.HeadlessCommands.TryRun(e.Args, out int headlessExitCode))
        {
            Shutdown(headlessExitCode);
            return;
        }

        // 設定フォルダの構造を整える（無いフォルダを作り、以前の版で直下に置いたファイルを新しい場所へ移す）。
        // 画面を出さないコマンドのあとに行う（SYSTEM で動くインストーラーのコマンドが、SYSTEM の %LOCALAPPDATA% にフォルダを作らないように）。
        // 失敗しても続ける（読み書きは、旧い場所も見るので、設定は失われない）。
        Kasane.Model.DataFolderLayout.Ensure();

        // 設定画面は1つだけ。2つ目は先のウィンドウを前面に出して終わる（保存の取り合いを防ぐ）。
        _singleInstance = Kasane.Interop.SingleInstance.TryAcquire(@"Local\kasane-editor", e.Args);
        if (_singleInstance == null)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            // Windows の終了中は、エラーの画面を出さない（「OK」を待つ間、再起動が止まるため）。
            if (_sessionEnding)
            {
                args.Handled = true;
                Kasane.Model.SessionEndExit.SaveLogAndTerminate(args.Exception, () => (MainWindow as Kasane.Views.MainWindow)?.SaveForForcedExit());
                return;
            }
            MessageBox.Show(args.Exception.ToString(), Kasane.Model.Loc.T($"{Kasane.Model.AppInfo.DisplayName} - エラー", $"{Kasane.Model.AppInfo.DisplayName} - Error"),
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        // 表示言語（日本語／英語）。最初の画面を作る前に決める。
        Kasane.Model.Loc.Initialize();
        // 色のモード（ライト／ダーク）。最初の画面を作る前に適用する。
        Kasane.Views.AppTheme.Initialize(Kasane.Model.ColorModeStore.Read());
        // キーボードの設定を直す画面のタイトルに、選んでいるキーボードの名前を付ける。
        Kasane.Views.KeyboardCaption.Register();
        base.OnStartup(e);
    }
}
