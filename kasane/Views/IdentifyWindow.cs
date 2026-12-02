using System.Windows;
using System.Windows.Controls;
using Kasane.Interop;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// 「押して特定」: 認識されている全キーボードで同時に CAPTURE_NEXT_KEY を待ち、最初にキーが
/// 押されたキーボードを返す。押したキーはLLフックで捨てる。
/// 同期I/Oのハンドルでは要求が直列化されるため、キーボードごとに別のハンドルを開く。
/// </summary>
public sealed class IdentifyWindow : Window
{
    private const uint TimeoutMs = 8000;

    private readonly List<DeviceInfo> _devices;
    private readonly LowLevelKeyboardHook _hook = new();
    private readonly TextBlock _message;

    public uint? FoundUniqId { get; private set; }

    public IdentifyWindow(List<DeviceInfo> devices)
    {
        _devices = devices;
        Title = Loc.T("キーボードを特定", "Identify Keyboard");
        Width = 460;
        Height = 180;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;

        _message = new TextBlock
        {
            Text = Loc.T($"設定したいキーボードで、どれかキーを1つ押してください({TimeoutMs / 1000}秒以内)。\n押したキーはWindowsには送られません。", $"On the keyboard you want to configure, press any one key (within {TimeoutMs / 1000} seconds).\nThe key you press is not sent to Windows."),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            Margin = new Thickness(16),
        };
        var cancel = new Button { Content = Loc.T("キャンセル", "Cancel"), IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 0, 16, 12) };
        var panel = new DockPanel();
        DockPanel.SetDock(cancel, Dock.Bottom);
        panel.Children.Add(cancel);
        panel.Children.Add(_message);
        Content = panel;

        Loaded += async (_, _) => await RunAsync();
        Closed += (_, _) => { CancelAllWithRetries(); _hook.Dispose(); };
    }

    // 結果が出たあと・ウィンドウを閉じたあとに、ほかのキーボードで待っている要求を取り消す（2026-12-03）。
    // 取り消さないと、各キーボードの要求が、最大 8 秒、ドライバに残る。ドライバは、要求が残っているキーボードへの新しい要求を
    // 「ビジー」で断るので、閉じてすぐに開き直すと、そのキーボードが認識できず、押したキーも前回の要求が受け取って捨ててしまう。
    private readonly System.Collections.Concurrent.ConcurrentBag<KbdLayerClient> _clients = new();
    private volatile bool _stopping;

    private void CancelAll()
    {
        _stopping = true;
        foreach (var c in _clients) c.CancelPendingIo();
    }

    // 取り消しの直前に、要求がまだ出ていないタスクがあると、そのあとで出してしまう。少し間を置いて、取り消しを繰り返す。
    private void CancelAllWithRetries()
    {
        CancelAll();
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 3; i++) { await Task.Delay(150); CancelAll(); }
        });
    }

    private async Task RunAsync()
    {
        try { _hook.Install(); } catch { /* 遮断できなくても特定自体はできる */ }

        var tasks = _devices.Select(d => Task.Run(() =>
        {
            var client = KbdLayerClient.TryOpen(out _);
            if (client == null) return (uint?)null;
            _clients.Add(client);
            try
            {
                if (_stopping) return null;
                return client.CaptureNextKey(d.UniqId, TimeoutMs) != null ? d.UniqId : (uint?)null;
            }
            catch (KbdLayerException) { return null; }
            finally { client.Dispose(); }
        })).ToList();

        while (tasks.Count > 0)
        {
            var done = await Task.WhenAny(tasks);
            tasks.Remove(done);
            if (done.Result is uint id)
            {
                FoundUniqId = id;
                _hook.Uninstall();
                CancelAllWithRetries(); // 残りのキーボードの要求を取り消す
                if (IsVisible) DialogResult = true;
                return;
            }
        }
        _hook.Uninstall();
        _message.Text = Loc.T("キー入力を検出できませんでした。ドライバが認識していないキーボードか、ライセンスが有効でない可能性があります。", "No key press was detected. The driver may not recognize this keyboard, or the license may not be valid.");
    }
}
