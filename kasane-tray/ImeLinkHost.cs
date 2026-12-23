using System.Diagnostics;
using System.Runtime.InteropServices;
using Kasane.Interop;
using Kasane.Model;
using Microsoft.Win32;

namespace Kasane.Tray;

/// <summary>
/// IME連動をトレイに載せる部分（UIスレッド側）。
///  - 前面のウィンドウ・フォーカスが変わったら、すぐにIMEの状態を読み直す（WinEventフック）。
///  - 自分のセッションがアクティブなコンソールのときだけ連動する（ロック・ユーザー切り替え・リモート接続中は、
///    レイヤーを戻す。アプリ管理レイヤーはキーボード単位で、全セッションで共有されるため、ユーザー同士で取り合わない）。
///  - 連動のON/OFFは、エディタの設定画面が書く tray.json（<see cref="TrayConfig"/>）から読む。
///  - 前面のアプリの規則（<see cref="AppRuleController"/>、2026-10-08）も、同じスレッド・同じフック・同じセッションの判定で動かす。
///    IME連動とアプリ管理レイヤーのハンドルを共有するため、両方とも <see cref="AppLayerArbiter"/> を通して立てる。
///    規則は helper.json（キーボードごと）と tray.json の Helper（共通）から読む。タイトルの変化でも決め直す
///    （EVENT_OBJECT_NAMECHANGE。前面のウィンドウのものだけ）。
/// </summary>
public sealed class ImeLinkHost : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_OBJECT_FOCUS = 0x8005;
    private const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
    private const int OBJID_WINDOW = 0;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint DESKTOP_SWITCHDESKTOP = 0x0100;
    private const int ERROR_ACCESS_DENIED = 5;

    private delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint threadId, uint eventTime);

    private readonly ImeLinkService _service;
    private readonly WinEventProc _winEventProc; // GCされないよう保持する
    private readonly WinEventProc _foregroundProc; // 同上（前面のウィンドウの変化用。マークモードの解除も行う）

    // ドライバのマークモードを終わらせる（IOCTL_KBDLAYER_CLEAR_MARK）。フックのスレッド（UI）を止めないよう、別のスレッドで行う。
    // ドライバに接続できない・古くてIOCTLを知らないときは、何もしない（マークを使っていなければ要らない操作なので、記録もしない）。
    private static void ClearMarkInBackground()
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                using var client = KbdLayerClient.TryOpen(out string? error);
                client?.ClearMark();
            }
            catch (KbdLayerException) { }
            catch (InvalidOperationException) { }
        });
    }
    private readonly IntPtr _foregroundHook;
    private readonly IntPtr _focusHook;
    private readonly WinEventProc _nameChangeProc;
    private readonly IntPtr _nameChangeHook;
    private readonly AppLayerArbiter _arbiter;
    private readonly AppRuleTick _ruleTick;
    private readonly ImeModeMemoryTick _memoryTick;
    private readonly ActionLayerController _actions;
    private volatile bool _enabled;     // NICOLAのIME連動、またはレイヤーだけの連動のどちらかが有効（IMEの状態を見る）
    private volatile bool _nicolaLink;  // tray.json の ImeLink（全キーボード共通の、NICOLAの IME 連動。キーボードごとの設定が先）
    private bool _disposed;

    // IME の状態の取得元（IMM32 と、天狼のフック経由の TSF）。フックは、TSF を使う設定のときに入れる（IME 連動とヘルパー動作の IME 操作の両方が使う）。
    private readonly TsfSiriusImeSource _tsfSource;
    private readonly ImeSourceSelector _imeSource;
    // ほかのスレッド（ヘルパー動作）用に作った取得元。設定の取得方法とフックを、ここから同じように入れる。_extraSources を lock して触る。
    private readonly List<(TsfSiriusImeSource Tsf, ImeSourceSelector Selector)> _extraSources = new();
    // ヘルパー動作の IME の切り替え方。下位 4 ビットが ImeSwitch、次の 2 ビットが ImeKeyPath、上位が値の変わった回数
    // （1 つの int にして、読む側で値と回数が食い違わないように）。
    // 書くのは UI スレッドだけ。
    private int _imeSwitchState;
    private SiriusHook? _siriusHook;
    private Kasane.Model.ImeSourceMode _imeSourceMode = Kasane.Model.ImeSourceMode.Imm32;
    private bool _siriusFailed; // 入れられなかった（DLL が無いなど）。設定が変わるまで、数秒ごとに試し直さない

    public ImeLinkHost()
    {
        var config = TrayConfig.Load();
        _nicolaLink = config.ImeLink;

        _arbiter = new AppLayerArbiter(new KbdLayerAppLayerDriver());
        _actions = new ActionLayerController(_arbiter, new KbdLayerDriverAccess());
        _ruleTick = new AppRuleTick(
            new AppRuleController(_arbiter, new KbdLayerDriverAccess(), new JsonMapOffStore()),
            _actions,
            new ForegroundInfo(),
            Store);
        Store.Reload(config);
        _enabled = Store.Current.AnyNicolaLink(_nicolaLink) || Store.Current.HasAnyImeLayerLink;

        var imm = new Win32ImeSource();
        _tsfSource = new TsfSiriusImeSource(imm);
        _imeSource = new ImeSourceSelector(imm, _tsfSource, TrayLog.Write, imm.ForegroundLabel);
        SetImeSwitch(config.ImeSwitchValue, config.ImeKeyPathValue);
        ApplyImeSource(config);

        _service = new ImeLinkService(
            new ImeLinkController(new ImeLayerSource(_arbiter, () => Store.Current, uniqId => Store.Current.NicolaLinkFor(uniqId, _nicolaLink))),
            _imeSource,
            () => _enabled,
            () => SessionActive,
            new CompositeTick(_ruleTick, _memoryTick = new ImeModeMemoryTick()));

        _ruleTick.Wake = _service.Poke;
        _memoryTick.Wake = _service.Poke;
        _memoryTick.Mode = config.ImeMemoryValue;
        _winEventProc = (_, _, _, _, _, _, _) => _service.Poke();
        // 前面のウィンドウが変わったら、Emacs のマークモード（MARK）を終わらせる。フォーカスの変化（同じウィンドウの中）では終わらせない。
        _foregroundProc = (_, _, _, _, _, _, _) => { _service.Poke(); ClearMarkInBackground(); };
        _foregroundHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _foregroundProc, 0, 0, WINEVENT_OUTOFCONTEXT);
        _focusHook = SetWinEventHook(EVENT_OBJECT_FOCUS, EVENT_OBJECT_FOCUS, IntPtr.Zero, _winEventProc, 0, 0, WINEVENT_OUTOFCONTEXT);
        // タイトルの変化（ブラウザのタブの切り替えなど）。前面のウィンドウ自身のものだけで起こす（頻繁に来るので、規則が無ければ見ない）。
        _nameChangeProc = (_, _, hwnd, idObject, _, _, _) =>
        {
            if (idObject == OBJID_WINDOW && _ruleTick.HasRules && hwnd == GetForegroundWindow()) _service.Poke();
        };
        _nameChangeHook = SetWinEventHook(EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, _nameChangeProc, 0, 0, WINEVENT_OUTOFCONTEXT);
        SystemEvents.SessionSwitch += OnSessionSwitch;

        _service.Start();
    }

    public ImeLinkStatus Status => _service.Status;

    /// <summary>読み込んだヘルパー設定（前面のアプリの規則・HLP の動作・キーフックのトリガー）。</summary>
    public HelperConfigStore Store { get; } = new();

    /// <summary>
    /// 自分のセッションがアクティブなコンソールで、ロック画面でもないか。**イベントに頼らず、その場で確かめる**（150ms だけ覚える）。
    /// SessionSwitch の通知は、遅れる・届かない・順序が入れ替わることがあり（P4 の試験で、起動から時間のたったトレイで
    /// ロックが反映されなかった／ロック解除が先に処理されて24分間止まったままだった）、イベントで持った状態は信用できない。
    /// ロックの判断は、(1) セッションの状態（WTSSessionInfoEx の SessionFlags）、(2) 入力デスクトップに触れるか、
    /// (3) 前面が LockApp.exe（ロック画面）か、のどれかが「ロック」なら、ロックとする。
    /// </summary>
    public bool SessionActive => SessionActiveNow();

    private long _activeCheckedAt;
    private volatile bool _activeCache;
    private volatile bool _activeCached;

    private readonly object _activeLock = new();

    private bool SessionActiveNow()
    {
        long now = Environment.TickCount64;
        if (_activeCached && unchecked(now - Volatile.Read(ref _activeCheckedAt)) < 150) return _activeCache;
        lock (_activeLock) return RecheckSessionActive(now);
    }

    private bool RecheckSessionActive(long now)
    {
        // 別のスレッドが先に確かめ終えていたら、それを使う（切り替わりの記録が、二重にならないように）。
        if (_activeCached && unchecked(now - Volatile.Read(ref _activeCheckedAt)) < 150) return _activeCache;
        var state = QueryConnectState();
        bool wts = WtsSessionLocked(), desktop = !InputDesktopAccessible(), lockApp = LockAppInFront();
        bool active = SessionActivity.IsActive(state, wts, desktop, lockApp);
        if (!_activeCached || active != _activeCache)
            TrayLog.Write($"Session: active={active} (connectState={(state?.ToString() ?? "unknown")}, wtsLocked={wts}, desktopDenied={desktop}, lockApp={lockApp})"); // 切り替わりだけ記録する（原因の切り分け用）
        _activeCache = active; // 競合しても、どちらも今の正しい値を入れるだけ
        Volatile.Write(ref _activeCheckedAt, now);
        _activeCached = true;
        return active;
    }

    /// <summary>一時停止中か。</summary>
    public bool IsPaused => _ruleTick.Paused;

    /// <summary>セッションの状態か一時停止の状態が変わった（キーフックを見直すため）。UI スレッドで起こる。</summary>
    public event Action? StateChanged;

    /// <summary>ヘルパー動作（AppLayer）のレイヤー操作を頼む（どのスレッドからでもよい）。反映は IME 連動のスレッド。</summary>
    public void RequestLayer(LayerRequest request)
    {
        _actions.Request(request);
        _service.Poke();
    }

    /// <summary>tray.json と helper.json を読み直す（エディタの設定画面での変更を、数秒で反映するため、トレイのタイマーから呼ぶ）。ヘルパー設定が変わったら true。</summary>
    public bool ReloadConfig()
    {
        var config = TrayConfig.Load();
        _nicolaLink = config.ImeLink;
        bool reloaded = Store.Reload(config);
        _enabled = Store.Current.AnyNicolaLink(_nicolaLink) || Store.Current.HasAnyImeLayerLink;
        SetImeSwitch(config.ImeSwitchValue, config.ImeKeyPathValue);
        ApplyImeSource(config);
        _memoryTick.Mode = config.ImeMemoryValue;
        if (!reloaded) return false;
        _service.Poke();
        return true;
    }

    /// <summary>ヘルパー動作の IME の切り替え方（tray.json の ImeSwitch）と、値が変わった回数。どのスレッドから読んでもよい。</summary>
    public Kasane.Model.ImeSwitchSetting ImeSwitch
    {
        get
        {
            int state = Volatile.Read(ref _imeSwitchState);
            return new((Kasane.Model.ImeSwitch)(state & 0xF), state >> 6, (Kasane.Model.ImeKeyPath)((state >> 4) & 0x3));
        }
    }

    // tray.json を読み直したとき（UI スレッド）。値が前と違えば、変わった回数を 1 つ増やす。
    private void SetImeSwitch(Kasane.Model.ImeSwitch value, Kasane.Model.ImeKeyPath keyPath)
    {
        int state = Volatile.Read(ref _imeSwitchState);
        int packed = ((int)keyPath & 0x3) << 4 | ((int)value & 0xF);
        if ((state & 0x3F) == packed) return;
        Volatile.Write(ref _imeSwitchState, ((state >> 6) + 1) << 6 | packed);
    }

    /// <summary>
    /// ほかのスレッド（ヘルパー動作の実行）で使う、IME の状態の取得元を作る（UI スレッド）。設定の取得方法（IMM32 のみ / IMM32 を先に / TSF を先に）に従い、
    /// 天狼のフックの付け外しも、IME 連動の取得元と一緒に行う。<paramref name="imm"/> は、そのスレッド専用の IMM32 の取得元。
    /// </summary>
    public IImeSource CreateImeSource(Win32ImeSource imm)
    {
        var tsf = new TsfSiriusImeSource(imm);
        var selector = new ImeSourceSelector(imm, tsf) { Mode = _imeSourceMode };
        lock (_extraSources)
        {
            if (_siriusHook != null) tsf.Attach(_siriusHook);
            _extraSources.Add((tsf, selector));
        }
        return selector;
    }

    /// <summary>
    /// 設定の IME の取得方法に合わせて、取得元の順序を切り替え、天狼のフックを入れる／外す（UI スレッド）。
    /// フックは、TSF を使う設定のときに入れる（<c>Imm32</c> を選ぶと、全プロセスへの注入をしない）。2026-11-05 までは、IME 連動が有効なときだけ
    /// 入れていた。ヘルパー動作の IME 操作も、設定の取得方法で状態を読むようにしたので、連動の有無に関わらず入れる。
    /// 入れられなくても（DLL が無い・読めない）、IMM32 だけで動き続ける。
    /// </summary>
    private void ApplyImeSource(TrayConfig config)
    {
        var mode = config.ImeSourceMode;
        if (mode != _imeSourceMode) _siriusFailed = false; // 設定を変えたら、入れ直しを試す
        _imeSourceMode = mode;
        _imeSource.Mode = mode;
        lock (_extraSources)
            foreach (var extra in _extraSources) extra.Selector.Mode = mode;

        bool wantHook = mode.UsesTsf() && !_siriusFailed;
        if (wantHook && _siriusHook == null)
        {
            _siriusHook = SiriusHook.TryInstall(out string error);
            if (_siriusHook != null)
            {
                _tsfSource.Attach(_siriusHook);
                lock (_extraSources)
                    foreach (var extra in _extraSources) extra.Tsf.Attach(_siriusHook);
                TrayLog.Write(Loc.T($"Sirius: フックを入れました({mode})", $"Sirius: hook installed ({mode})"));
            }
            else
            {
                _siriusFailed = true;
                TrayLog.Write(Loc.T("Sirius: TSF は使えません(IMM32 だけで動きます): ", "Sirius: TSF is unavailable (running on IMM32 only): ") + error);
            }
        }
        else if (!mode.UsesTsf() && _siriusHook != null)
        {
            ReleaseSiriusHook();
        }
    }

    // 読むのをやめてから外す（読んでいる最中に共有メモリを外すと、アクセス違反になる）。
    private void ReleaseSiriusHook()
    {
        var hook = _siriusHook;
        if (hook == null) return;
        _siriusHook = null;
        _tsfSource.Detach();
        lock (_extraSources)
            foreach (var extra in _extraSources) extra.Tsf.Detach();
        hook.Dispose();
        TrayLog.Write(Loc.T("Sirius: フックを外しました", "Sirius: hook removed"));
    }

    /// <summary>一時停止中か（トレイのタイマーから伝える）。一時停止中は、前面のアプリの規則を止める。</summary>
    public bool Paused
    {
        set { if (_ruleTick.Paused != value) { _ruleTick.Paused = value; _memoryTick.Paused = value; _service.Poke(); StateChanged?.Invoke(); } }
    }

    // セッションの変化は、状態を持つのではなく、「今すぐ確かめ直す」きっかけにする。
    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        _activeCached = false;
        _service.Poke();
        StateChanged?.Invoke();
    }

    // 入力を受けるデスクトップに触れるか。ロック画面・UAC の画面（Winlogon のデスクトップ）の間は、通常のユーザーには
    // アクセス拒否になる。ほかのエラーは「触れる」とみなす（判定できないときに、動作を止めたままにしないため）。
    private static bool InputDesktopAccessible()
    {
        IntPtr desktop = OpenInputDesktop(0, false, DESKTOP_SWITCHDESKTOP);
        if (desktop != IntPtr.Zero)
        {
            CloseDesktop(desktop);
            return true;
        }
        return Marshal.GetLastWin32Error() != ERROR_ACCESS_DENIED;
    }

    // セッションがロックされているか。Windows 8 以降は SessionFlags が WTS_SESSIONSTATE_LOCK(0) / UNLOCK(1)。
    // 構造体のずれに備えて、SessionId の位置で配置を確かめてから読む。
    private static bool WtsSessionLocked()
    {
        const int WTSSessionInfoEx = 25;
        if (!WTSQuerySessionInformationW(IntPtr.Zero, 0xFFFFFFFF, WTSSessionInfoEx, out IntPtr buffer, out uint bytes) || buffer == IntPtr.Zero)
            return false;
        try
        {
            if (bytes < 24 || Marshal.ReadInt32(buffer, 0) != 1) return false; // Level 1
            if (!ProcessIdToSessionId((uint)Environment.ProcessId, out uint mine)) return false;
            int dataOffset = Marshal.ReadInt32(buffer, 4) == (int)mine ? 4 : Marshal.ReadInt32(buffer, 8) == (int)mine ? 8 : -1;
            if (dataOffset < 0 || bytes < dataOffset + 12) return false;
            return Marshal.ReadInt32(buffer, dataOffset + 8) == 0;
        }
        finally { WTSFreeMemory(buffer); }
    }

    // 前面のウィンドウが、ロック画面（LockApp.exe）か。
    private static bool LockAppInFront()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        IntPtr process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (process == IntPtr.Zero) return false;
        try
        {
            var sb = new System.Text.StringBuilder(512);
            int size = sb.Capacity;
            return QueryFullProcessImageNameW(process, 0, sb, ref size) &&
                   sb.ToString().EndsWith("\\LockApp.exe", StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseHandle(process); }
    }

    // 自分のセッションの接続状態（WTSConnectState）。コンソールでも RDP でも、画面につながっていれば Active。
    // 取得できなければ null（SessionActivity は、操作中とみなす）。
    private static WtsConnectState? QueryConnectState()
    {
        const int WTSConnectState = 8;
        if (!WTSQuerySessionInformationW(IntPtr.Zero, 0xFFFFFFFF, WTSConnectState, out IntPtr buffer, out uint bytes) || buffer == IntPtr.Zero)
            return null;
        try { return bytes >= 4 ? (WtsConnectState)Marshal.ReadInt32(buffer) : null; }
        finally { WTSFreeMemory(buffer); }
    }

    public void Dispose()
    {
        if (_disposed) return; // 終了処理（ExitTray）と、後始末（Dispose）の両方から呼ばれる
        _disposed = true;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        if (_foregroundHook != IntPtr.Zero) UnhookWinEvent(_foregroundHook);
        if (_focusHook != IntPtr.Zero) UnhookWinEvent(_focusHook);
        if (_nameChangeHook != IntPtr.Zero) UnhookWinEvent(_nameChangeHook);
        _service.Dispose();
        ReleaseSiriusHook(); // 読むスレッドを止めてから外す
        _arbiter.Shutdown(); // 念のため（通常は、上で両方の入力源が空になり、ハンドルは閉じている）
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventProc proc,
        uint idProcess, uint idThread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, System.Text.StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQuerySessionInformationW(IntPtr server, uint sessionId, int infoClass, out IntPtr buffer, out uint bytesReturned);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr memory);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint desiredAccess);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);
}

/// <summary>IME 連動のスレッドで動かすものを、順に呼ぶ。1 つが失敗しても、ほかは動かす。</summary>
internal sealed class CompositeTick : ILinkedTick
{
    private readonly ILinkedTick[] _ticks;

    public CompositeTick(params ILinkedTick[] ticks) => _ticks = ticks;

    public void Tick(bool sessionActive) => ForEach(t => t.Tick(sessionActive));

    public long? DueInMs => _ticks.Select(t => t.DueInMs).Min(); // null は除いて、いちばん早いもの（すべて null なら null）

    public void Shutdown() => ForEach(t => t.Shutdown());

    // 最初の例外は、全部を呼び終えてから投げる（呼び出し側が記録して、少し待つ）。
    private void ForEach(Action<ILinkedTick> action)
    {
        Exception? first = null;
        foreach (var t in _ticks)
        {
            try { action(t); }
            catch (Exception ex) { first ??= ex; }
        }
        if (first != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
    }
}

/// <summary>ウィンドウを切り替えたときの IME の状態（<see cref="ImeModeMemory"/>）を、IME 連動のスレッドで動かす部分。</summary>
internal sealed class ImeModeMemoryTick : ILinkedTick
{
    private readonly ImeModeMemory _memory = new(new Win32ImeSource(), ImeActivity.Shared, () => Environment.TickCount64, SelectionWatcher.LastInputAgeMs, TrayLog.Write);
    private readonly object _timerLock = new();
    private System.Threading.Timer? _inputWatch;
    private long _watchedInput = long.MinValue;
    private volatile Kasane.Model.ImeMemoryMode _mode;
    private volatile bool _paused;

    public Action? Wake { get; set; }
    public bool Paused { set => _paused = value; }

    /// <summary>設定（tray.json の ImeMemory）。使うときだけ、入力の見張り（10 回/秒、GetLastInputInfo だけ）を動かす。</summary>
    public Kasane.Model.ImeMemoryMode Mode
    {
        set
        {
            if (value == _mode) return;
            _mode = value;
            lock (_timerLock)
            {
                _inputWatch?.Dispose();
                _inputWatch = value == Kasane.Model.ImeMemoryMode.Off ? null
                    : new System.Threading.Timer(_ => WatchInput(), null, ImeModeMemory.ObserveIntervalMs, ImeModeMemory.ObserveIntervalMs);
            }
            TrayLog.Write($"ImeMemory: {value}");
            Wake?.Invoke();
        }
    }

    // 入力があったときだけ起こす（利用者が IME を切り替えるのは、キーかマウスの入力のとき）。
    private void WatchInput()
    {
        long input = SelectionWatcher.LastInputTick();
        if (input == _watchedInput) return;
        _watchedInput = input;
        Wake?.Invoke();
    }

    public void Tick(bool sessionActive) => _memory.Tick(_mode, sessionActive && !_paused);

    public long? DueInMs => _memory.DueInMs;

    public void Shutdown()
    {
        lock (_timerLock) { _inputWatch?.Dispose(); _inputWatch = null; }
    }
}

/// <summary>
/// 前面のアプリの規則とヘルパー動作のレイヤー操作（AppLayer）を、IME連動のスレッドで動かす部分。前面のウィンドウを読み、設定
/// （<see cref="HelperConfigStore"/>。UI スレッドが読み直して差し替える）と一時停止の状態を添えて <see cref="AppRuleController"/> に渡す。
/// </summary>
internal sealed class AppRuleTick : ILinkedTick
{
    private readonly AppRuleController _controller;
    private readonly ActionLayerController _actions;
    private readonly ForegroundInfo _foreground;
    private readonly HelperConfigStore _store;
    private volatile bool _paused;

    public AppRuleTick(AppRuleController controller, ActionLayerController actions, ForegroundInfo foreground, HelperConfigStore store)
    {
        _controller = controller;
        _actions = actions;
        _foreground = foreground;
        _store = store;
        StartInputWatch();
    }

    public bool Paused { get => _paused; set => _paused = value; }

    public bool HasRules => _store.Current.HasAnyRules;

    /// <summary>選択の規則があるときに、入力のあとで選択を調べ直す間隔（ms）。</summary>
    public const long SelectionPollMs = 100;

    // 入力の見張り（40 回/秒、GetLastInputInfo だけ）。選択の規則があるあいだ、入力が変わったときだけ IME 連動のスレッドを起こす。
    // 100 ms ごとにスレッドを起こし続けると、入力が無いあいだも CPU を使う（実測で、トレイが +1.7 ポイント。2026-12-23）。
    private const int InputWatchMs = 25;
    private System.Threading.Timer? _inputWatch;
    private long _watchedInput = long.MinValue;

    // 入力言語の見張り（10 回/秒、入力言語の規則があるあいだだけ）。言語の切り替えは、前面のウィンドウの変化としては届かないので、
    // HKL が変わったときだけ IME 連動のスレッドを起こす。変わらないあいだは、規則の照合もしない。
    private const int LocaleWatchTicks = 4; // InputWatchMs の 4 回に 1 回 = 100 ms
    private int _localeWatchCount;
    private uint _watchedHkl;

    /// <summary>IME 連動のスレッドを起こす（ImeLinkHost が、サービスを作ったあとで入れる）。</summary>
    public Action? Wake { get; set; }

    private void StartInputWatch()
    {
        _inputWatch ??= new System.Threading.Timer(_ =>
        {
            var wake = Wake;
            if (wake == null) return;
            var config = _store.Current;
            if (config.HasAnyInputLocaleRules && ++_localeWatchCount >= LocaleWatchTicks)
            {
                _localeWatchCount = 0;
                uint hkl = ForegroundInfo.CurrentInputLocale();
                if (hkl != 0 && hkl != _watchedHkl)
                {
                    _watchedHkl = hkl;
                    wake();
                }
            }
            if (!config.HasAnySelectionRules) return;
            long input = SelectionWatcher.LastInputTick();
            if (input == _watchedInput) return;
            _watchedInput = input;
            wake();
        }, null, InputWatchMs, InputWatchMs);
    }

    public void Tick(bool sessionActive)
    {
        var config = _store.Current;
        // 規則が無ければ、前面のウィンドウも読まない（何も決めていなければ、何もしない）。
        // 選択の規則（AppMatch.Selection）があるときだけ、テキストの選択も調べる。
        var foreground = config.HasAnyRules ? _foreground.Read(detectSelection: config.HasAnySelectionRules) : null;
        _controller.Tick(foreground, config, sessionActive, _paused);
        _actions.Tick(sessionActive && !_paused);
    }

    public long? DueInMs
    {
        get
        {
            long? rule = _controller.PendingDueInMs, action = _actions.DueInMs;
            // 選択の規則があるときは、入力のあとの短い間だけ、選択の変化（マウスのドラッグ・Shift+矢印）を見るため周期で呼ばれるようにする。
            // 入力が無いあいだは起こさない（入力の見張りが、入力があったときに起こす）。
            if (_store.Current.HasAnySelectionRules && SelectionWatcher.LastInputAgeMs() < SelectionWatcher.SettleMs + 2 * SelectionPollMs)
                rule = rule == null ? SelectionPollMs : Math.Min(rule.Value, SelectionPollMs);
            if (rule == null) return action;
            return action == null ? rule : Math.Min(rule.Value, action.Value);
        }
    }

    public void Shutdown()
    {
        _inputWatch?.Dispose();
        _inputWatch = null;
        _controller.Shutdown();
        _actions.Shutdown();
    }
}
