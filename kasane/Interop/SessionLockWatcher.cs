using Microsoft.Win32;

namespace Kasane.Interop;

/// <summary>
/// 画面のロック・ユーザーの切り替え・接続の切断を知らせる。ロック中のキー入力（パスワードなど）は、LL フックにも
/// 画面の中の処理にも届かず、押していたキーの解放も見えない。そのため、キーを見張る処理や、ドライバにキーの捕捉を頼んでいる処理は、
/// ロックの時点で止めて、持っている「押している状態」を捨てる。
/// <see cref="Locked"/> は SystemEvents のスレッドから呼ばれる（画面の操作は Dispatcher へ渡すこと）。
/// </summary>
public sealed class SessionLockWatcher : IDisposable
{
    private bool _disposed;

    /// <summary>ロック、または、このセッションが画面から離れた（ユーザーの切り替え・切断）。</summary>
    public event Action? Locked;

    public SessionLockWatcher() => SystemEvents.SessionSwitch += OnSessionSwitch;

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect
            or SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.SessionLogoff)
        {
            try { Locked?.Invoke(); }
            catch (Exception) { /* 受け側の失敗で、通知を止めない */ }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
    }
}
