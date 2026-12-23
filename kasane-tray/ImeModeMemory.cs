using Kasane.Model;

namespace Kasane.Tray;

/// <summary>IME の状態を覚える単位（トップレベルのウィンドウ）。ウィンドウの番号は使い回されるので、プロセスも合わせて見る。</summary>
public readonly record struct ImeMemoryTarget(IntPtr Hwnd, uint Pid);

/// <summary><see cref="ImeModeMemory"/> が使う、前面のウィンドウと IME の操作（テストでは偽物に差し替える）。</summary>
public interface IImeModePort
{
    /// <summary>前面のウィンドウ。対象にしないとき（無い、トレイ自身、シェル、表示されていないウィンドウ）は null。</summary>
    ImeMemoryTarget? Current();
    /// <summary>そのウィンドウの IME の状態。前面でなくなった・読めないときは <see cref="ImeState.Unknown"/>。</summary>
    ImeState Read(ImeMemoryTarget target);
    /// <summary>そのウィンドウの IME の状態を書く。反映されたかは、読み直して確かめる。</summary>
    void Write(ImeMemoryTarget target, ImeState want);
    /// <summary>そのウィンドウが、まだあるか。</summary>
    bool IsAlive(ImeMemoryTarget target);
}

/// <summary>
/// ヘルパー動作が IME を変えたことを、IME の記憶に伝える（ヘルパー動作のスレッドが書き、IME 連動のスレッドが読む）。
///  - 文字列を入力する間だけ OFF にしている（あとで戻す）間は、そのウィンドウの状態を覚えず、復元もしない。
///  - それ以外の切り替えは利用者の操作として扱い、進行中の復元をやめる。
/// </summary>
public sealed class ImeActivity
{
    public static ImeActivity Shared { get; } = new();

    private long _temporaryWindow;
    private long _changes;

    public IntPtr TemporaryWindow => (IntPtr)Volatile.Read(ref _temporaryWindow);
    /// <summary>切り替えの回数（変わったかどうかだけを見る）。</summary>
    public long Changes => Volatile.Read(ref _changes);

    public void NoteChange() => Interlocked.Increment(ref _changes);
    public void BeginTemporary(IntPtr window) => Volatile.Write(ref _temporaryWindow, (long)window);
    public void EndTemporary() => Volatile.Write(ref _temporaryWindow, 0);
}

/// <summary>
/// ウィンドウを切り替えたときの IME の状態（ON/OFF と入力モード）を、覚えて戻す（2026-12-23。tray.json の ImeMemory）。
///  - <see cref="ImeMemoryMode.PerWindow"/>: トップレベルのウィンドウごとに覚え、前面に戻ったら、そのウィンドウの状態に戻す。
///  - <see cref="ImeMemoryMode.Carry"/>: 利用者が最後に選んだ状態を、次に前面になったウィンドウにも使う。
/// 復元と観測の手順・時間は、ImeModePersistence（MIT ライセンス）の設計書を参考にした（コードは使っていない）。
///  - 前面になってから 60 ms 待って書き、読み直して確かめる。違えば 120・250・500 ms あけて、合わせて 4 回まで試す。
///    それでも変わらなければ、そのウィンドウの状態を受け入れる（アプリと取り合わない）。
///  - 合っていても、3 回目（前面になって 430 ms 後）まで確かめてから終える。同じプロセスのウィンドウどうし（新しいメモ帳など）
///    では、前面になって 90〜170 ms 後に、直前のウィンドウの状態が写される。それより前に読むと、まだ元の状態なので、
///    そこで終えると、写された状態を利用者の操作として覚えてしまう（2026-12-24 に実機で確認）。
///    2 回目で合ったあとに、入力があって状態が変わっていれば、利用者の操作とみなして戻さない。
///  - 戻したあと 250 ms は観測しない（自分の書き込みを、利用者の操作と取り違えないため）。
///  - 同じ状態が 150 ms 続いたら、利用者が選んだものとして覚える。
///  - 読めないウィンドウには書かない。あとで読めるようになったら、そこから復元を始める。
/// 読み取りは相手のアプリへのメッセージなので、入力（キー・マウス）のあとと、決めかけのあいだだけ行う。
/// 再起動をまたいでは覚えない。1 つのスレッド（IME 連動のスレッド）から呼ぶこと。
/// </summary>
public sealed class ImeModeMemory
{
    public static readonly IReadOnlyList<long> RestoreDelaysMs = new long[] { 60, 120, 250, 500 };
    /// <summary>何回目の確認で合えば、復元を終えるか（0 から数える。前面になって 430 ms 後）。</summary>
    public const int ConfirmAttempt = 2;
    public const long SuppressMs = 250;
    public const long StableMs = 150;
    public const long ObserveIntervalMs = 100;
    /// <summary>最後の入力から、この時間のあいだは観測を続ける。</summary>
    public const long RecentInputMs = 600;
    public const int MaxEntries = 256;

    private readonly IImeModePort _port;
    private readonly ImeActivity _activity;
    private readonly Func<long> _nowMs;
    private readonly Func<long> _inputAgeMs;
    private readonly Action<string> _log;

    private readonly Dictionary<ImeMemoryTarget, (ImeState State, long SeenMs)> _entries = new();
    private ImeState? _carry;

    private ImeMemoryMode _mode = ImeMemoryMode.Off;
    private ImeMemoryTarget? _context;      // 今の前面のウィンドウ
    private long _changesAtEnter;           // そのウィンドウになったときの ImeActivity.Changes
    private bool _away;                     // シェルなどに移っていた（同じウィンドウに戻ったら、安定を数え直す）
    private ImeState? _want;                // 復元する状態（復元中、または読めるようになるのを待っている）
    private bool _restoring;
    private int _attempt;
    private long? _matchedAt;               // 復元中に、2 回目以降の確認で合った時刻
    private long _dueAt;
    private long _suppressUntil;
    private ImeState? _settled;             // このウィンドウで落ち着いた状態（これと違えば、利用者が変えたとみなす）
    private ImeState? _candidate;
    private long _candidateSince;
    private long _lastReadAt = long.MinValue / 2;

    public ImeModeMemory(IImeModePort port, ImeActivity activity, Func<long> nowMs, Func<long> inputAgeMs, Action<string>? log = null)
    {
        _port = port;
        _activity = activity;
        _nowMs = nowMs;
        _inputAgeMs = inputAgeMs;
        _log = log ?? (_ => { });
    }

    /// <summary>覚えているウィンドウの数（テストと診断用）。</summary>
    public int Count => _entries.Count;

    /// <summary>次に呼んでほしいまでの時間（ms）。急がなければ null。</summary>
    public long? DueInMs
    {
        get
        {
            if (_mode == ImeMemoryMode.Off || _context == null || _away) return null;
            if (_restoring) return Math.Max(0, _dueAt - _nowMs());
            // 決めかけ（まだ 150 ms 続いていない）か、入力のあとの短い間だけ、続けて見る。
            bool undecided = _candidate is { } c && !(_settled is { } s && Same(c, s));
            return undecided || _inputAgeMs() < RecentInputMs ? ObserveIntervalMs : null;
        }
    }

    /// <param name="active">セッションがアクティブで、一時停止中でない。</param>
    public void Tick(ImeMemoryMode mode, bool active)
    {
        if (mode != _mode)
        {
            _mode = mode;
            _entries.Clear();
            _carry = null;
            LeaveContext();
        }
        if (mode == ImeMemoryMode.Off) return;
        if (!active) { LeaveContext(); return; }

        // シェル（タスクバー・スタートメニューなど）が前面のあいだは、直前のウィンドウのまま待つ。
        if (_port.Current() is not { } target) { _away = true; return; }

        long now = _nowMs();
        if (_context != target) Enter(target, now);
        else if (_away) _candidate = null;
        _away = false;

        if (_activity.TemporaryWindow == target.Hwnd)
        {
            // 文字列の入力の間だけ OFF にしている。戻す役はヘルパー動作なので、覚えず、書かない。
            _restoring = false;
            _want = null;
            _candidate = null;
            return;
        }
        if (_want != null && _activity.Changes != _changesAtEnter)
        {
            // ヘルパー動作で切り替えた。そちらを優先する。
            _restoring = false;
            _want = null;
        }

        if (_restoring) { if (now >= _dueAt) Restore(target, now); }
        else if (now >= _suppressUntil && now - _lastReadAt >= ObserveIntervalMs) Observe(target, now);
    }

    private void LeaveContext()
    {
        _context = null;
        _away = false;
        _restoring = false;
        _want = null;
        _candidate = null;
        _settled = null;
    }

    private void Enter(ImeMemoryTarget target, long now)
    {
        LeaveContext();
        _context = target;
        _changesAtEnter = _activity.Changes;
        _suppressUntil = 0;
        _lastReadAt = now - ObserveIntervalMs;
        _want = _mode == ImeMemoryMode.Carry ? _carry : _entries.TryGetValue(target, out var e) ? e.State : null;
        if (_want != null) StartRestore(now + RestoreDelaysMs[0]);
    }

    private void StartRestore(long dueAt)
    {
        _restoring = true;
        _attempt = 0;
        _matchedAt = null;
        _dueAt = dueAt;
    }

    private void Restore(ImeMemoryTarget target, long now)
    {
        var want = _want!.Value;
        var state = _port.Read(target);
        if (state.Known && !Same(state, want))
        {
            if (_matchedAt is { } matched && _inputAgeMs() <= now - matched)
            {
                // 一度合ったあとの入力で変わった。すぐに観測を始めて、利用者が選んだものとして覚える。
                Settle(target, want, now);
                _suppressUntil = 0;
                return;
            }
            _port.Write(target, want);
            state = _port.Read(target);
        }
        if (state.Known && Same(state, want))
        {
            // 直前のウィンドウの状態が、これから写されることがあるので、合っていてもすぐには終えない。
            if (_attempt >= ConfirmAttempt) { Settle(target, state, now); return; }
            if (_attempt > 0) _matchedAt ??= now;
        }

        if (++_attempt < RestoreDelaysMs.Count) { _dueAt = now + RestoreDelaysMs[_attempt]; return; }

        _restoring = false;
        if (!state.Known) return; // 読めないウィンドウ。_want は残し、読めるようになったら始め直す
        _log(Loc.T("ImeMemory: 前面のアプリの IME を元の状態に戻せなかったため、今の状態のままにします",
                   "ImeMemory: could not restore the IME of the foreground app, so its current state is kept"));
        Settle(target, state, now);
    }

    // 復元の終わり。落ち着いた状態を基準にする。「引き継ぐ」では、戻せなかった状態を次のウィンドウへ広げない。
    private void Settle(ImeMemoryTarget target, ImeState state, long now)
    {
        _restoring = false;
        _want = null;
        _settled = state;
        _candidate = null;
        _suppressUntil = now + SuppressMs;
        if (_mode == ImeMemoryMode.PerWindow) Remember(target, state, now);
    }

    private void Observe(ImeMemoryTarget target, long now)
    {
        _lastReadAt = now;
        var state = _port.Read(target);
        if (!state.Known) { _candidate = null; return; }

        if (_want != null)
        {
            // 復元を諦めたあとで、読めるようになった。
            StartRestore(now);
            Restore(target, now);
            return;
        }
        if (_candidate is not { } candidate || !Same(candidate, state))
        {
            _candidate = state;
            _candidateSince = now;
            return;
        }
        if (now - _candidateSince < StableMs) return;
        if (_settled is { } settled && Same(settled, state)) return;

        bool changedByUser = _settled != null;
        _settled = state;
        if (_mode == ImeMemoryMode.PerWindow) Remember(target, state, now);
        else if (changedByUser || _carry == null) _carry = state;
    }

    private void Remember(ImeMemoryTarget target, ImeState state, long now)
    {
        _entries[target] = (state, now);
        if (_entries.Count <= MaxEntries) return;
        foreach (var dead in _entries.Keys.Where(k => k != target && !_port.IsAlive(k)).ToList()) _entries.Remove(dead);
        // 閉じたウィンドウを除いても多ければ、古いものから除く。
        foreach (var old in _entries.OrderBy(e => e.Value.SeenMs).Select(e => e.Key).Where(k => k != target).Take(_entries.Count - MaxEntries).ToList())
            _entries.Remove(old);
    }

    /// <summary>
    /// 入力モードとして同じか。OFF どうしは同じ。ON どうしは、かな・カタカナ・全角のビットだけを比べる
    /// （ローマ字入力・かな入力などの、利用者の設定のビットは見ない・書かない）。
    /// </summary>
    public static bool Same(ImeState a, ImeState b) =>
        a.Open == b.Open && (!a.Open || (a.ConversionMode & ImeConversion.ModeMask) == (b.ConversionMode & ImeConversion.ModeMask));
}
