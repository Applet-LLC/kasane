using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kasane.Interop;
using Kasane.Layout;
using Kasane.Model;

namespace Kasane.Views;

public enum CalibrationMode
{
    /// <summary>キーを押すと、画面のキーの色が変わる。管理者権限は要らない（LL フックだけを使う）。</summary>
    InputCheck,
    /// <summary>画面でキーをクリックして、そのキーだけを実測する。</summary>
    SingleKey,
    /// <summary>黄色のキーを順に押して、全部のキーを実測する。</summary>
    AllKeys,
}

/// <summary>
/// キャリブレーションの画面。モードは3つ（既定は「入力確認」）:
///  - 入力確認: キーを押すと、対応するキーの色が変わり、離すと戻る。一度押したキーには ✓ が付く。ドライバは使わず、LL フックだけ。
///    フックが見るのはレイヤーマップで置き換えた後のキーで、どのキーボードからかは区別できない（<see cref="EmergencyCheckWindow"/> と同じ）。
///  - 個別キー／全体: スキャンコードの記録はドライバの CAPTURE_NEXT_KEY（対象キーボード限定・リマップ前の値。管理者権限が要る）で行い、
///    LL フック（LowLevelKeyboardHook）は押されたキーをWindowsへ渡さずに捨てるためだけに使う。
///
/// - コントロールデバイスのハンドルはメイン画面とは別に開く（同期I/Oのハンドルでは要求が直列化されるため、キャプチャ待機中に
///   メイン画面の操作が止まらないように）。
/// - ウィンドウが非アクティブの間はフックを外し、記録も一時停止する（他のアプリへの入力を誤って記録しないため）。
/// </summary>
public partial class CalibrationWindow : Window
{
    private const uint CaptureTimeoutMs = 500; // 中止・非アクティブ・モード切替への反応を速くするため短めにしてループする

    private readonly KeyboardLayout _layout;
    private readonly KeymapProject _project;
    private readonly uint _uniqId;
    private readonly LowLevelKeyboardHook _hook = new();
    private readonly InputCheckModel _model;
    private KbdLayerClient? _captureClient;
    // 入力確認のキーの読み取り元。管理者でドライバに接続しているときは、ドライバから直接受ける（置き換える前の物理キー。
    // 押下と解放の両方が確実に届く）。そうでない／失敗したときは、LL フック（右 Shift や日本語キーの解放を取りこぼすことがある）。
    // LL フックは、どちらの場合も「キーを Windows に渡さない」ために設置する。
    private KeyStreamSession? _keys;
    private readonly SessionLockWatcher _lockWatcher = new();
    private volatile bool _driverKeys;
    private CancellationTokenSource? _loopCts;
    private CalibrationMode _mode = CalibrationMode.InputCheck;

    private string CurrentHelpTopic() => _mode switch
    {
        CalibrationMode.SingleKey => HelpTopics.CalibrationSingle,
        CalibrationMode.AllKeys => HelpTopics.CalibrationAll,
        _ => HelpTopics.CalibrationCheck,
    };
    private EscapeGuard _escGuard = null!;
    private bool _ready;
    private bool _active;
    private bool _userPaused = true; // 開いた直後と、Esc の長押しで止めたあと。「計測を開始」を押すまで、フックを入れず、キーを奪わない
    private int _position;         // 全体モード: _layout.Slots の位置
    private KeySlot? _selected;    // 個別キーモード: クリックで選んだキー

    /// <summary>スロット番号 → 実測したスキャンコード。</summary>
    public Dictionary<int, ushort> Results { get; } = new();

    private static Brush CurrentBrush => AppTheme.Palette.CalibCurrent;
    private static Brush DoneBrush => AppTheme.Palette.CalibDone;
    private static Brush TargetBrush => AppTheme.Palette.CalibTarget;
    private static Brush DownBrush => AppTheme.Palette.CalibDown;

    /// <param name="canCalibrate">個別・全体のキャリブレーションを使えるか（ドライバに接続していて、管理者権限がある）。</param>
    public CalibrationWindow(KeyboardLayout layout, KeymapProject project, uint uniqId, bool canCalibrate)
    {
        InitializeComponent();
        // 「?」（左下）と F1: 今のモードの節（6 章）を開く。
        var help = HelpButton.Create(CurrentHelpTopic);
        DockPanel.SetDock(help, Dock.Left);
        BottomBar.Children.Insert(0, help);
        HelpButton.AttachF1(this, CurrentHelpTopic);
        _layout = layout;
        _project = project;
        _uniqId = uniqId;
        _model = new InputCheckModel(BuildMap());

        _hook.KeySwallowed += (sc, isDown) => Dispatcher.BeginInvoke(() => OnHookKey(sc, isDown));
        _escGuard = new EscapeGuard(this);
        _hook.AbortRequested += () => Dispatcher.BeginInvoke(AbortByUser);
        UiScale.Initialize();
        UiScale.Attach(KbdCanvas);
        KbdCanvas.KeyClicked += OnKeyClicked;

        if (canCalibrate)
        {
            _captureClient = KbdLayerClient.TryOpen(out var error);
            if (_captureClient == null) TxtLast.Text = Loc.T($"ドライバに接続できないため、キャリブレーションは使えません({error})。", $"Can't connect to the driver, so calibration is unavailable ({error}).");
        }
        if (_captureClient != null)
        {
            _driverKeys = true;
            _keys = new KeyStreamSession(
                e => Dispatcher.BeginInvoke(() => OnDriverKey(e)),
                (state, message) => Dispatcher.BeginInvoke(() => OnKeyStreamFailed(message)));
            _keys.Start();
        }
        ModeSingleKey.IsEnabled = ModeAllKeys.IsEnabled = _captureClient != null;
        if (_captureClient == null)
        {
            string why = canCalibrate
                ? Loc.T("ドライバに接続できません", "Can't connect to the driver")
                : Loc.T("管理者として再起動し、ドライバが認識しているキーボードを選ぶと使えます", "Restart as administrator and choose a keyboard the driver recognizes");
            ModeSingleKey.ToolTip = ModeAllKeys.ToolTip = why;
        }

        _lockWatcher.Locked += () => Dispatcher.BeginInvoke(OnSessionLocked);
        _ready = true;
        SetMode(CalibrationMode.InputCheck);
        // 開いたときのフォーカスは「計測を開始」に置く（計測の前に、ほかの操作へ行かせない。2026-12-07 の試験 A1）。
        Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(() => { if (_userPaused) BtnStart.Focus(); }), System.Windows.Threading.DispatcherPriority.Input);
    }

    // ------------------------------------------------------------------
    // モード
    // ------------------------------------------------------------------

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        SetMode(ReferenceEquals(sender, ModeSingleKey) ? CalibrationMode.SingleKey
              : ReferenceEquals(sender, ModeAllKeys) ? CalibrationMode.AllKeys
              : CalibrationMode.InputCheck);
    }

    private void SetMode(CalibrationMode mode)
    {
        StopLoop();
        _mode = mode;
        _selected = null;
        _model.ReleaseAll();
        TxtLast.Text = "";
        if (mode == CalibrationMode.AllKeys)
        {
            _position = _layout.Slots.ToList().FindIndex(s => !Results.ContainsKey(s.Index));
            if (_position < 0) _position = _layout.Slots.Count;
        }
        KbdCanvas.Render(_layout, VisualFor);
        UpdateInstruction();
        // 計測を始める前（一時停止中）と、窓が背面の間は、ドライバにキーの捕捉を頼まない（頼むと、そのキーボードのキーが飲まれる）。
        if (mode != CalibrationMode.InputCheck && _captureClient != null && !_userPaused && IsActive) StartLoop();
    }

    private KeySlot? Current => _mode == CalibrationMode.AllKeys && _position < _layout.Slots.Count ? _layout.Slots[_position] : null;

    /// <summary>キャリブレーションで記録しているキー（全体: 黄色の現在キー、個別: 選んだキー）。</summary>
    private KeySlot? Target => _mode == CalibrationMode.AllKeys ? Current : _mode == CalibrationMode.SingleKey ? _selected : null;

    // ------------------------------------------------------------------
    // 表示
    // ------------------------------------------------------------------

    private KeyVisual VisualFor(KeySlot slot)
    {
        switch (_mode)
        {
            case CalibrationMode.InputCheck:
            {
                bool down = _model.IsDown(slot.Index), done = _model.IsChecked(slot.Index);
                Brush bg = down ? DownBrush : done ? DoneBrush : TargetBrush;
                return new KeyVisual(done ? "✓" : "", bg, KeyboardCanvas.DefaultBorderBrush, down ? 3 : 1, slot.Description);
            }
            default:
            {
                bool isTarget = ReferenceEquals(slot, Target);
                Brush bg = isTarget ? CurrentBrush : Results.ContainsKey(slot.Index) ? DoneBrush : TargetBrush;
                string text = Results.TryGetValue(slot.Index, out var sc) ? $"0x{sc:X4}" : "";
                return new KeyVisual(text, bg, KeyboardCanvas.DefaultBorderBrush, isTarget ? 3 : 1, slot.Description);
            }
        }
    }

    private void RefreshKey(KeySlot? slot)
    {
        if (slot != null) KbdCanvas.Update(slot, VisualFor(slot));
    }

    private void UpdateInstruction()
    {
        bool all = _mode == CalibrationMode.AllKeys, single = _mode == CalibrationMode.SingleKey, check = _mode == CalibrationMode.InputCheck;
        BtnResetChecks.Visibility = check ? Visibility.Visible : Visibility.Collapsed;
        BtnBack.Visibility = BtnSkip.Visibility = all ? Visibility.Visible : Visibility.Collapsed;
        BtnFinish.IsEnabled = Results.Count > 0;

        switch (_mode)
        {
            case CalibrationMode.InputCheck:
                TxtInstruction.Text = Loc.T($"キーを押してみてください(確認済み {_model.CheckedCount} / {_layout.Slots.Count})", $"Try pressing keys ({_model.CheckedCount} / {_layout.Slots.Count} checked)");
                TxtNote.Foreground = AppTheme.Palette.SubText;
                // 長い説明（色の意味・キーの受け取り方）は、マニュアル（6 章）へ移した（2026-11-08）。
                TxtNote.Text = _driverKeys
                    ? Loc.T("この画面が前面の間、キーは Windows に届きません。Esc を1秒押し続けると止められます", "While this window is in front, keys do not reach Windows. Hold Esc for 1 second to stop")
                    : Loc.T("この画面が前面の間、キーは Windows に届きません。正確に確かめるには、管理者として再起動してください",
                            "While this window is in front, keys do not reach Windows. For an accurate check, restart as administrator.");
                break;
            case CalibrationMode.SingleKey:
                TxtInstruction.Text = _selected == null
                    ? Loc.T("実測したいキーを、画面でクリックしてください", "Click the key you want to measure on the screen")
                    : Loc.T($"黄色のキー「{_selected.PrintedLabel}」に対応するキーを、キーボードで押してください", $"Press the keyboard key that corresponds to the yellow key \"{_selected.PrintedLabel}\"");
                break;
            default:
                var current = Current;
                TxtInstruction.Text = current == null
                    ? Loc.T("すべて記録しました", "All keys recorded")
                    : Loc.T($"黄色のキー「{current.PrintedLabel}」を押してください({_position + 1} / {_layout.Slots.Count})", $"Press the yellow key \"{current.PrintedLabel}\" ({_position + 1} / {_layout.Slots.Count})");
                BtnBack.IsEnabled = _position > 0;
                BtnSkip.IsEnabled = current != null;
                break;
        }
        if (!check && _active)
        {
            TxtNote.Foreground = AppTheme.Palette.SubText;
            TxtNote.Text = Loc.T("この画面が前面の間、キーは Windows に届きません。Esc を1秒押し続けると止められます", "While this window is in front, keys do not reach Windows. Hold Esc for 1 second to stop");
        }
        if (_userPaused) ShowIdleNote();
        Title = _mode switch
        {
            CalibrationMode.InputCheck => Loc.T("キャリブレーション：入力確認", "Calibration: Input Check"),
            CalibrationMode.SingleKey => Loc.T("キャリブレーション：個別キー", "Calibration: Single Key"),
            _ => Loc.T($"キャリブレーション：全体({_layout.Slots.Count}キー)", $"Calibration: All Keys ({_layout.Slots.Count} keys)"),
        };
    }

    // ------------------------------------------------------------------
    // 入力確認（LL フック）
    // ------------------------------------------------------------------

    // スキャンコード → キー。実測値（この画面で記録したもの → 保存済みのもの → レイアウトの既定）の順。
    private Dictionary<ushort, int> BuildMap()
    {
        var map = new Dictionary<ushort, int>();
        foreach (var slot in _layout.Slots)
        {
            ushort? sc = Results.TryGetValue(slot.Index, out var measured) ? measured : ProjectService.EffectiveScanCode(_project, slot);
            if (sc is ushort v) map.TryAdd(v, slot.Index);
        }
        return map;
    }

    // ドライバから直接受けたキー（管理者のとき）。選んでいるキーボードの入力だけを見る。
    private void OnDriverKey(KeyEvent e)
    {
        if (!_driverKeys || !_active || e.UniqId != _uniqId) return;
        ApplyInputKey(e.ScanCode, !e.IsBreak);
    }

    // ドライバから受けられなくなった（権限・古いドライバ・上限・失敗）。LL フックでの確認に切り替える。
    private void OnKeyStreamFailed(string message)
    {
        _driverKeys = false;
        TxtLast.Text = Loc.T($"ドライバからキーを受け取れないため、Windows のキー入力(LL フック)で確認します: {message}", $"Can't receive keys from the driver, so checking with Windows key input (LL hook): {message}");
        UpdateInstruction();
    }

    private void OnHookKey(ushort scan, bool isDown)
    {
        if (_driverKeys) return; // ドライバから受けているときは、フックは「渡さない」ためだけ
        ApplyInputKey(scan, isDown);
    }

    private void ApplyInputKey(ushort scan, bool isDown)
    {
        if (_mode != CalibrationMode.InputCheck) return;
        var r = _model.OnKey(scan, isDown);
        if (r.Slot is int index)
        {
            var slot = _layout.Slots[index];
            RefreshKey(slot);
            if (r.Changed && isDown)
            {
                TxtLast.Text = Loc.T($"押したキー: {slot.Description}(0x{scan:X4})", $"Key pressed: {slot.Description} (0x{scan:X4})");
                UpdateInstruction();
            }
        }
        else if (isDown)
        {
            TxtLast.Text = Loc.T($"0x{scan:X4} は、この配列のどのキーにも対応しません。配列にないキーか、キャリブレーションでの実測が必要なキーです。",
                                 $"0x{scan:X4} doesn't match any key in this layout. It's either a key that isn't in the layout, or one that needs to be measured by calibration.");
        }
    }

    private void BtnResetChecks_Click(object sender, RoutedEventArgs e)
    {
        foreach (int i in _model.ResetChecked()) RefreshKey(_layout.Slots[i]);
        TxtLast.Text = "";
        UpdateInstruction();
    }

    // ------------------------------------------------------------------
    // キャリブレーション（個別・全体）
    // ------------------------------------------------------------------

    private void OnKeyClicked(KeySlot slot)
    {
        if (_mode != CalibrationMode.SingleKey) return;
        var old = _selected;
        _selected = slot;
        RefreshKey(old);
        RefreshKey(slot);
        TxtLast.Text = "";
        UpdateInstruction();
    }

    private void StartLoop()
    {
        StopLoop();
        _loopCts = new CancellationTokenSource();
        _ = CaptureLoopAsync(_loopCts.Token);
    }

    private void StopLoop()
    {
        _loopCts?.Cancel();
        _loopCts = null;
    }

    private async Task CaptureLoopAsync(CancellationToken ct)
    {
        var client = _captureClient!;
        while (!ct.IsCancellationRequested)
        {
            ushort? sc;
            try
            {
                // 右ShiftをE0 36で出すキーボードを実測できるよう、Shiftのスロットを記録中だけ疑似Shiftも捕捉する。
                // 待機は500msで戻って張り直すので、記録対象が変わっても、すぐ追従する。
                bool fakeShift = CaptureFlags.WantsFakeShift(Target?.DefaultScanCode);
                sc = await Task.Run(() => client.CaptureNextKey(_uniqId, CaptureTimeoutMs, fakeShift), ct);
            }
            catch (OperationCanceledException) { return; }
            catch (KbdLayerException ex)
            {
                TxtLast.Text = ex.Message;
                await Task.Delay(1000, ct).ContinueWith(_ => { });
                continue;
            }
            // モードを切り替えたあとに、前のモードの待機が返ってきた分は捨てる。
            if (sc is ushort value && _active && !ct.IsCancellationRequested) OnCaptured(value);
        }
    }

    private void OnCaptured(ushort sc)
    {
        var target = Target;
        if (target == null)
        {
            if (_mode == CalibrationMode.SingleKey) TxtLast.Text = Loc.T("先に、実測するキーをクリックしてください", "First, click the key to measure");
            return;
        }

        int? duplicate = Results.Where(r => r.Value == sc && r.Key != target.Index).Select(r => (int?)r.Key).FirstOrDefault();
        if (duplicate is int dupSlot)
        {
            TxtLast.Text = Loc.T($"0x{sc:X4} は既に {_layout.Slots[dupSlot].Description} として記録済みです。" +
                                 "押し間違えた場合は、もう一度正しいキーを押してください(違うキーなら「1つ戻る」で前のキーをやり直せます)。",
                                 $"0x{sc:X4} is already recorded as {_layout.Slots[dupSlot].Description}. " +
                                 "If you pressed the wrong key, press the correct key again (if it's a different key, use \"Go back one\" to redo the previous key).");
            return;
        }

        Results[target.Index] = sc;
        _model.SetMap(BuildMap());
        string note = target.DefaultScanCode is ushort def && def != sc ? Loc.T($"(既定値 0x{def:X4} と異なります)", $" (differs from the default 0x{def:X4})") : "";
        TxtLast.Text = Loc.T($"{target.Description}: 0x{sc:X4} を記録しました{note}", $"{target.Description}: recorded 0x{sc:X4}{note}");
        if (_mode == CalibrationMode.AllKeys) _position++;
        else _selected = null; // 個別: 続けて別のキーを選べる
        RefreshKey(target);
        RefreshKey(Current);
        UpdateInstruction();
    }

    private void BtnBack_Click(object sender, RoutedEventArgs e)
    {
        if (_mode != CalibrationMode.AllKeys || _position == 0) return;
        var old = Current;
        _position--;
        Results.Remove(_layout.Slots[_position].Index);
        _model.SetMap(BuildMap());
        RefreshKey(old);
        RefreshKey(Current);
        UpdateInstruction();
        TxtLast.Text = "";
    }

    private void BtnSkip_Click(object sender, RoutedEventArgs e)
    {
        var old = Current;
        if (old == null) return;
        _position++;
        RefreshKey(old);
        RefreshKey(Current);
        UpdateInstruction();
        TxtLast.Text = Loc.T($"{old.Description} を飛ばしました(既定のスキャンコードのままになります)", $"Skipped {old.Description} (it keeps the default scan code)");
    }

    private void BtnFinish_Click(object sender, RoutedEventArgs e) => Finish();

    private void Finish()
    {
        StopCapture();
        DialogResult = true;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        Results.Clear();
        StopCapture();
        DialogResult = false;
    }

    // ------------------------------------------------------------------
    // ウィンドウの状態
    // ------------------------------------------------------------------

    private void Window_Activated(object? sender, EventArgs e)
    {
        if (!_ready) return;
        if (_userPaused) { ShowIdleNote(); return; }
        try
        {
            _hook.Install();
            _active = true;
            ResumeCaptureLoop();
            UpdateInstruction();
        }
        catch (Exception ex)
        {
            TxtNote.Text = Loc.T($"キー入力の取得を開始できませんでした({ex.Message})。押したキーはWindowsにも届きます。", $"Couldn't start capturing key input ({ex.Message}). Keys you press will also reach Windows.");
            _active = true;
            ResumeCaptureLoop();
        }
    }

    // 個別・全体の計測では、前面にあって計測中の間だけ、ドライバにキーの捕捉を頼む。
    private void ResumeCaptureLoop()
    {
        if (_mode != CalibrationMode.InputCheck && _captureClient != null && _loopCts == null) StartLoop();
    }

    // ロック・ユーザーの切り替え・切断。ロック中のキー（パスワードなど）と解放は、この画面には届かない。
    // 捕捉と見張りを止め、押している状態と、入力確認で付けた印を捨てる（解除後に、どのキーを押したかが残らないように）。
    // 解除後は、窓が前面に戻った時点（Window_Activated）で、計測中だったなら再開する。
    private void OnSessionLocked()
    {
        if (!_ready) return;
        Window_Deactivated(this, EventArgs.Empty);
        foreach (int i in _model.ResetChecked()) RefreshKey(_layout.Slots[i]);
        TxtLast.Text = "";
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        _active = false;
        _hook.Uninstall();
        StopLoop(); // ドライバへの捕捉の依頼を取り下げる（背面・ロック中にキーを飲まない）
        // 非アクティブの間は解放が見えないので、押している状態を解く。
        foreach (int i in _model.ReleaseAll()) RefreshKey(_layout.Slots[i]);
        if (_userPaused) { ShowIdleNote(); return; }
        TxtNote.Foreground = AppTheme.Palette.ErrorText;
        // 色だけで示さず、⚠ と文言で示す。
        TxtNote.Text = Loc.T("⚠ 一時停止中: この画面をクリックすると再開します", "⚠ Paused: click this window to resume");
    }

    // 「計測を開始」を押すまで（または Esc の長押しで止めたあと）の案内。
    private void ShowIdleNote()
    {
        BtnStart.Visibility = Visibility.Visible;
        TxtNote.Foreground = AppTheme.Palette.SubText;
        TxtNote.Text = Loc.T("計測は始まっていません。「計測を開始」を押すと、この画面が前面の間、キーが Windows に届かなくなります(スクリーンリーダーのキーも含みます)。計測中は、Esc を1秒押し続けると止められます。",
                             "Measuring has not started. When you press Start, keys do not reach Windows while this window is in front (including screen reader keys). While measuring, hold Esc for 1 second to stop.");
    }

    private void BtnStart_Click(object sender, RoutedEventArgs e)
    {
        _userPaused = false;
        BtnStart.Visibility = Visibility.Collapsed;
        string text = Loc.T("計測中は、スクリーンリーダーのキーも含めて、キー入力がかさねに取られます。Esc を1秒押し続けると中止できます", "While measuring, key input including screen reader keys is taken by kasane. Hold Esc for 1 second to stop");
        Window_Activated(this, EventArgs.Empty);
        A11y.Announce(TxtNote, text, A11yKind.Warn);
        TxtLast.Focus();
        BtnCancel.Focus();
    }

    // Esc の長押し: 計測を止め（フックを外し）、「計測を開始」へ戻る。
    private void AbortByUser()
    {
        if (_userPaused) return;
        _escGuard.Arm();
        _userPaused = true;
        _active = false;
        _hook.Uninstall();
        StopLoop();
        foreach (int i in _model.ReleaseAll()) RefreshKey(_layout.Slots[i]);
        ShowIdleNote();
        BtnStart.Focus();
        A11y.Announce(TxtNote, Loc.T("計測を止めました。もう一度始めるには「計測を開始」を押してください", "Measuring stopped. Press Start to begin again"), A11yKind.Warn);
    }

    private void StopCapture()
    {
        _active = false;
        _hook.Uninstall();
        StopLoop();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _lockWatcher.Dispose();
        _keys?.Dispose();
        StopCapture();
        _hook.Dispose();
        // 実行中のCaptureNextKeyは最大CaptureTimeoutMsで戻る。SafeHandleは使用中の呼び出しが
        // 終わるまで実際のクローズを遅らせるので、ここで破棄してよい。
        _captureClient?.Dispose();
    }
}
