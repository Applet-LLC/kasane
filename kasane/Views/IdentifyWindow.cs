using System.Windows;
using System.Windows.Controls;
using Kasane.Interop;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// 「押して特定」: 認識されている全キーボードで同時に CAPTURE_NEXT_KEY を待ち、最初にキーが
/// 押されたキーボードを返す。押したキーはLLフックで捨てる。
/// 同期I/Oのハンドルでは要求が直列化されるため、キーボードごとに別のハンドルを開く。
/// 2026-12-06（アクセシビリティ計画 1-4b）: 開いただけでは計測を始めない。フォーカスのある「開始」ボタンで始める
/// （計測中は、スクリーンリーダーのキーを含め、押したキーが Windows に届かないため）。計測中も、Esc を 1 秒押し続けると中止し、
/// フォーカスが「開始」に戻る（短く押した Esc は、計測のキーとして扱う）。
/// </summary>
public sealed class IdentifyWindow : Window
{
    private const uint TimeoutMs = 8000;

    private readonly List<DeviceInfo> _devices;
    private readonly LowLevelKeyboardHook _hook = new();
    private readonly TextBlock _message;
    private readonly Button _start;
    private readonly EscapeGuard _escGuard;

    public uint? FoundUniqId { get; private set; }

    public IdentifyWindow(List<DeviceInfo> devices)
    {
        _devices = devices;
        Title = Loc.T("キーボードを特定", "Identify Keyboard");
        Width = 460;
        MinWidth = 380;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _message = new TextBlock
        {
            Text = IdleText,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            Margin = new Thickness(16),
        };
        var cancel = new Button { Name = "CancelButton", Content = Loc.T("キャンセル", "Cancel"), IsCancel = true, MinWidth = 90 };
        _start = new Button { Name = "StartButton", Content = Loc.T("計測を開始(_S)", "_Start"), IsDefault = true, MinWidth = 90 };
        _start.Click += async (_, _) => await RunAsync();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 0, 16, 12) };
        buttons.Children.Add(_start);
        buttons.Children.Add(cancel);
        System.Windows.Automation.AutomationProperties.SetAutomationId(_message, "IdentifyMessage");
        A11y.SetLive(_message);
        var panel = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(_message);
        Content = panel;

        _escGuard = new EscapeGuard(this);
        _hook.AbortRequested += () => Dispatcher.BeginInvoke(AbortByUser);
        Loaded += (_, _) => _start.Focus();
        Closed += (_, _) => { CancelAllWithRetries(); _hook.Dispose(); };
    }

    // 結果が出たあと・ウィンドウを閉じたあとに、ほかのキーボードで待っている要求を取り消す（2026-12-03）。
    // 取り消さないと、各キーボードの要求が、最大 8 秒、ドライバに残る。ドライバは、要求が残っているキーボードへの新しい要求を
    // 「ビジー」で断るので、閉じてすぐに開き直すと、そのキーボードが認識できず、押したキーも前回の要求が受け取って捨ててしまう。
    private System.Collections.Concurrent.ConcurrentBag<KbdLayerClient> _clients = new();
    private volatile bool _stopping;
    private volatile bool _running;
    private int _run; // 何回目の計測か（中止した計測の結果を、あとの計測と取り違えない）

    private string IdleText => Loc.T(
        $"「計測を開始」を押すと、キー入力の待ち受けを始めます。設定したいキーボードで、どれかキーを1つ押してください({TimeoutMs / 1000}秒以内)。\n待っている間は、押したキーがWindowsに届きません(スクリーンリーダーのキーも含みます)。Esc を1秒押し続けると中止できます。",
        $"Press Start to begin listening. Then, on the keyboard you want to configure, press any one key (within {TimeoutMs / 1000} seconds).\nWhile listening, the keys you press do not reach Windows (this includes screen reader keys). Hold Esc for 1 second to cancel.");

    // Esc の長押し: 待ち受けをやめ、「開始」へ戻る。
    private void AbortByUser()
    {
        if (!_running) return;
        _escGuard.Arm();
        _run++;
        _hook.Uninstall();
        CancelAllWithRetries();
        _clients = new();
        _stopping = false;
        _running = false;
        _start.IsEnabled = true;
        _start.Focus();
        string text = Loc.T("中止しました。もう一度試すには「計測を開始」を押してください。", "Canceled. Press Start to try again.");
        _message.Text = text;
        A11y.Announce(_message, text, A11yKind.Warn);
    }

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
        if (_running) return;
        _running = true;
        int run = ++_run;
        _stopping = false;
        _start.IsEnabled = false;
        _message.Text = Loc.T($"キー入力を待っています。設定したいキーボードで、どれかキーを1つ押してください({TimeoutMs / 1000}秒以内)。Esc を1秒押し続けると中止できます。", $"Listening. On the keyboard you want to configure, press any one key (within {TimeoutMs / 1000} seconds). Hold Esc for 1 second to cancel.");
        A11y.Announce(_message, Loc.T("計測中は、スクリーンリーダーのキーも含めて、キー入力がかさねに取られます。Esc を1秒押し続けると中止できます", "While listening, key input including screen reader keys is taken by kasane. Hold Esc for 1 second to cancel"), A11yKind.Warn);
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
            if (run != _run) return; // 中止された計測の結果は捨てる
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
        _running = false;
        _start.IsEnabled = true;
        _start.Focus();
        string failed = Loc.T("キー入力を検出できませんでした。ドライバが認識していないキーボードか、ライセンスが有効でない可能性があります。もう一度試すには「計測を開始」を押してください。", "No key press was detected. The driver may not recognize this keyboard, or the license may not be valid. Press Start to try again.");
        _message.Text = failed;
        A11y.Announce(_message, failed, A11yKind.Error);
    }
}
