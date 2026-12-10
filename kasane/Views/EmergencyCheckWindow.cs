using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// 緊急解除の組み合わせを実際に押して、全部のキーを同時に検出できるかを確かめる
/// （N-キーロールオーバーに対応していないキーボードでは、組み合わせの一部が同時に上がってこないことがある）。
/// ドライバは変えず、LLフックで押下を見る。押したキーはWindowsへ渡さない（Ctrl+Shift等のショートカットが
/// 働かないように）。フックが見るのはレイヤーマップで置き換えた後のキーなので、組み合わせのキーの割り当てを
/// 変えている場合は、レイヤーマップをOFFにしてから試す必要がある。
/// </summary>
public sealed class EmergencyCheckWindow : Window
{
    private readonly LowLevelKeyboardHook _hook = new();
    // 管理者でドライバに接続しているときは、ドライバから直接キーを受ける（置き換える前の物理キー。押下と解放が確実に届く）。
    // LL フックは、どちらの場合も「キーを Windows に渡さない」ために設置する。
    private readonly uint _driverUniqId;
    private KeyStreamSession? _stream;
    private volatile bool _driverKeys;
    private readonly List<ushort> _keys;
    private readonly HashSet<ushort> _down = new();
    private readonly Border[] _faces;
    private readonly TextBlock _result;
    private int _maxTogether;
    private bool _succeeded;
    private bool _measuring;
    private readonly Button _start;
    private readonly EscapeGuard _escGuard;
    private readonly SessionLockWatcher _lockWatcher = new();

    public bool Succeeded => _succeeded;

    /// <param name="driverUniqId">0 以外なら、そのキーボードの入力を、ドライバから直接受ける（管理者のとき）。0 なら LL フック。</param>
    public EmergencyCheckWindow(IReadOnlyList<ushort> keys, uint driverUniqId = 0)
    {
        _driverUniqId = driverUniqId;
        _keys = keys.ToList();
        Title = Loc.T("緊急解除の組み合わせを試す", "Test the emergency release combination");
        Width = 620;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;

        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock
        {
            Text = Loc.T(
                   ("組み合わせのキーを全部同時に押してください。押しているキーが緑になります。全部が緑になれば、" +
                   "このキーボードはこの組み合わせを同時に検出できます。\n" +
                   $"注意: {KbdLayerClient.EmergencyHoldMs / 1000}秒以上押し続けると、緊急解除が実際に働き、接続中の全キーボードの" +
                   "レイヤーマップがOFFになります。全部が緑になったら、すぐに離してください。\n" +
                   "この画面を開いている間、押したキーはほかのアプリに届きません。" +
                   (driverUniqId != 0
                       ? "キーはドライバから直接受け取ります(レイヤーマップで置き換える前の物理キー。選んでいるキーボードの入力だけ)。"
                       : "\n正確に確かめるには、管理者として再起動してください。")),
                   ("Press all the keys of the combination at the same time. The keys you are holding turn green. If all of them turn green, " +
                   "this keyboard can detect this combination at once.\n" +
                   $"Note: if you keep holding for {KbdLayerClient.EmergencyHoldMs / 1000} seconds or more, the emergency release actually takes effect and turns the layer map OFF on all connected keyboards. " +
                   "Release the keys as soon as all of them are green.\n" +
                   "While this window is open, the keys you press do not reach other apps. " +
                   (driverUniqId != 0
                       ? "Keys are received directly from the driver (the physical keys, before the layer map replaces them; only input from the selected keyboard)."
                       : "\nFor an accurate check, restart as administrator."))),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });

        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        _faces = new Border[_keys.Count];
        for (int i = 0; i < _keys.Count; i++)
        {
            _faces[i] = new Border
            {
                Name = $"CheckKey{i + 1}",
                BorderBrush = AppTheme.Palette.KeyBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Background = AppTheme.Palette.CheckFaceOff,
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Child = new TextBlock { Text = KeycodeTable.NameForScanCode(_keys[i]) ?? $"0x{_keys[i]:X4}", FontFamily = new FontFamily("Consolas") },
            };
            row.Children.Add(_faces[i]);
        }
        panel.Children.Add(row);

        _result = new TextBlock { Name = "CheckResult", TextWrapping = TextWrapping.Wrap, Text = Loc.T("「計測を開始」を押すと、キー入力の待ち受けを始めます。待っている間は、スクリーンリーダーのキーも含めて、押したキーがWindowsに届きません。Esc を1秒押し続けると中止できます。", "Press Start to begin. While listening, keys you press do not reach Windows (including screen reader keys). Hold Esc for 1 second to cancel.") };
        A11y.SetLive(_result);
        panel.Children.Add(_result);

        // 開いただけでは計測を始めない。フォーカスのある「開始」ボタンで始める（計測中は、スクリーンリーダーのキーを含め、押したキーが
        // Windows に届かないため）。計測中も、Esc を 1 秒押し続けると中止して、「開始」へ戻る（2026-12-06、アクセシビリティ計画 1-4b）。
        _start = new Button { Name = "StartButton", Content = Loc.T("計測を開始(_S)", "_Start"), IsDefault = true, MinWidth = 90 };
        _start.Click += (_, _) => StartMeasuring();
        var close = new Button { Name = "CloseButton", Content = Loc.T("閉じる", "Close"), IsCancel = true, MinWidth = 90 };
        close.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(_start);
        buttons.Children.Add(close);
        panel.Children.Add(buttons);
        Content = panel;

        _hook.KeySwallowed += (sc, isDown) => Dispatcher.BeginInvoke(() =>
        {
            if (!_driverKeys) OnKey(sc, isDown); // ドライバから受けているときは、フックは「渡さない」ためだけ
        });
        _escGuard = new EscapeGuard(this);
        _lockWatcher.Locked += () => Dispatcher.BeginInvoke(OnSessionLocked);
        _hook.AbortRequested += () => Dispatcher.BeginInvoke(AbortByUser);
        Loaded += (_, _) => _start.Focus();
    }

    // 「計測を開始」: キーの監視（フック）と、ドライバからのキーの受け取りを始める。
    private void StartMeasuring()
    {
        if (_measuring) return;
        _measuring = true;
        _start.IsEnabled = false;
        _down.Clear();
        _maxTogether = 0;
        _succeeded = false;
        _result.Text = Loc.T("キー入力を待っています。組み合わせのキーを全部同時に押してください。Esc を1秒押し続けると中止できます。", "Listening. Press all the keys of the combination at once. Hold Esc for 1 second to cancel.");
        A11y.Announce(_result, Loc.T("計測中は、スクリーンリーダーのキーも含めて、キー入力がかさねに取られます。Esc を1秒押し続けると中止できます", "While listening, key input including screen reader keys is taken by kasane. Hold Esc for 1 second to cancel"), A11yKind.Warn);
        {
            try { _hook.Install(); }
            catch (Exception ex) { _result.Text = Loc.T($"キーの監視を始められませんでした: {ex.Message}", $"Could not start monitoring keys: {ex.Message}"); }
            if (_driverUniqId != 0)
            {
                _driverKeys = true;
                _stream = new KeyStreamSession(
                    e => Dispatcher.BeginInvoke(() =>
                    {
                        if (_driverKeys && e.UniqId == _driverUniqId) OnKey(e.ScanCode, !e.IsBreak);
                    }),
                    (state, message) => Dispatcher.BeginInvoke(() =>
                    {
                        _driverKeys = false;
                        _result.Text = Loc.T($"ドライバからキーを受け取れないため、Windows のキー入力(LL フック)で確認します: {message}", $"Cannot receive keys from the driver, so checking with Windows key input (LL hook): {message}");
                    }));
                _stream.Start();
            }
        }
    }

    // Esc の長押し: 計測をやめて（フックを外し、ドライバからの受け取りも止める）、「開始」へ戻る。
    // ロックされた。ロック中のキーは届かないので、計測を止めて、押している状態を捨てる（解放が見えないまま残さない）。
    private void OnSessionLocked()
    {
        if (!_measuring) return;
        string text = Loc.T("画面がロックされたので、計測を止めました。もう一度試すには「計測を開始」を押してください。", "Measuring stopped because the screen was locked. Press Start to try again.");
        AbortByUser();
        _result.Text = text;
    }

    private void AbortByUser()
    {
        if (!_measuring) return;
        _escGuard.Arm();
        _measuring = false;
        _hook.Uninstall();
        _stream?.Dispose();
        _stream = null;
        _driverKeys = false;
        _down.Clear();
        OnKeyDisplayOnly();
        _start.IsEnabled = true;
        _start.Focus();
        string text = Loc.T("中止しました。もう一度試すには「計測を開始」を押してください。", "Canceled. Press Start to try again.");
        _result.Foreground = AppTheme.Palette.StrongText;
        _result.Text = text;
        A11y.Announce(_result, text, A11yKind.Warn);
    }

    // 押されているキーの表示だけを、すべて「離した」状態に戻す（結果の文は変えない）。
    private void OnKeyDisplayOnly()
    {
        for (int i = 0; i < _keys.Count; i++)
        {
            _faces[i].Background = AppTheme.Palette.CheckFaceOff;
            _faces[i].BorderThickness = new Thickness(1);
            if (_faces[i].Child is TextBlock face)
            {
                string keyName = KeycodeTable.NameForScanCode(_keys[i]) ?? $"0x{_keys[i]:X4}";
                face.Text = keyName;
                System.Windows.Automation.AutomationProperties.SetName(_faces[i], keyName);
            }
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _lockWatcher.Dispose();
        _stream?.Dispose();
        _hook.Dispose();
        base.OnClosed(e);
    }

    private void OnKey(ushort scanCode, bool isDown)
    {
        if (isDown) _down.Add(scanCode);
        else _down.Remove(scanCode);

        int together = 0;
        for (int i = 0; i < _keys.Count; i++)
        {
            bool on = _down.Contains(_keys[i]);
            if (on) together++;
            _faces[i].Background = on ? AppTheme.Palette.CheckFaceOn : AppTheme.Palette.CheckFaceOff;
            // 色だけで区別しない: 押されているキーは、✓ と太い枠でも示し、スクリーンリーダーには「押されている」と読ませる。
            _faces[i].BorderThickness = new Thickness(on ? 3 : 1);
            if (_faces[i].Child is TextBlock face)
            {
                string keyName = KeycodeTable.NameForScanCode(_keys[i]) ?? $"0x{_keys[i]:X4}";
                face.Text = on ? "✓ " + keyName : keyName;
                System.Windows.Automation.AutomationProperties.SetName(_faces[i], on ? Loc.T($"{keyName}（押されている）", $"{keyName} (pressed)") : keyName);
            }
        }
        _maxTogether = Math.Max(_maxTogether, together);
        bool wasSucceeded = _succeeded;
        if (together == _keys.Count) _succeeded = true;
        if (_succeeded && !wasSucceeded) A11y.Announce(_result, Loc.T("成功: 全部のキーを同時に検出できました。キーを離してください", "Success: all keys were detected at the same time. Release the keys"), A11yKind.Error);

        _result.Foreground = _succeeded ? AppTheme.Palette.OkText : AppTheme.Palette.StrongText;
        _result.Text = _succeeded
            ? Loc.T("OK: 全部のキーを同時に検出できました。キーを離してください。", "OK: All keys were detected at the same time. Release the keys.")
            : Loc.T(
                ($"同時に検出できたキー: 最大 {_maxTogether} / {_keys.Count}。" +
                  (_maxTogether > 0 && together == 0
                      ? " 全部を押しても緑にならないキーがある場合、このキーボードはその組み合わせを同時に検出できません。別の組み合わせを選んでください。"
                      : "")),
                ($"Keys detected at once: up to {_maxTogether} / {_keys.Count}." +
                  (_maxTogether > 0 && together == 0
                      ? " If some keys do not turn green even when you press them all, this keyboard cannot detect that combination at once. Choose a different combination."
                      : "")));
    }
}
