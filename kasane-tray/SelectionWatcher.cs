using System.Runtime.InteropServices;

namespace Kasane.Tray;

/// <summary>
/// フォーカスのあるところに、選択されたテキストがあるか（QMK 互換の「選択検出レイヤー」、2026-12-21）。
/// 見るのは「あるか・ないか」だけで、選択された文字列は読まない（取りに行かない・記録しない）。
///  1. Edit / RichEdit 系のコントロールは、EM_GETSEL（SendMessageTimeout、30 ms で諦める）。
///  2. それ以外は UI Automation の TextPattern（フォーカスのある要素の選択範囲の先頭 1 文字だけを読み、空かどうかを見る）。
///     呼びは、起こしておく専用のスレッドで行い（呼びごとにスレッドも COM のオブジェクトも作らない）、
///     <see cref="UiaTimeoutMs"/> で諦める。諦めたあとは、<see cref="GiveUpMs"/> のあいだ問い合わせ直さない。
///     前の呼びが戻らないうちは、次の呼びを重ねない。
/// 取れない（対応しないアプリ、管理者のウィンドウなど）ときは「選択なし」を返す。
/// 呼ぶ周期が短くても相手に負担をかけないよう、入力（キー・マウス）が無いあいだは問い合わせ直さない
/// （選択が変わるのは、入力のあとだけ。入力のあと <see cref="SettleMs"/> のあいだは、周期ごとに調べ直す）。
/// 1 つのスレッド（IME 連動のスレッド）から呼ぶこと。
/// </summary>
public sealed class SelectionWatcher : IDisposable
{
    public const int EditTimeoutMs = 30;
    public const int UiaTimeoutMs = 200;
    public const long GiveUpMs = 3000;
    /// <summary>入力のあと、選択の変化が相手に反映されるまで待つ時間。この間は、調べ直し続ける。</summary>
    public const long SettleMs = 400;
    // UI Automation を作れなかった（無効な環境など）とき、作り直しを試すまでの間。
    private const long UnavailableRetryMs = 60_000;
    // UI Automation の呼びがこれだけ戻らないスレッドは、見捨てる。
    private const long StuckMs = 30_000;

    private readonly Func<long> _nowMs;
    private readonly Func<long> _lastInputMs;
    private readonly Func<IntPtr, bool> _editProbe;
    private readonly Func<IntPtr, bool>? _uiaProbeOverride;

    private IntPtr _cachedHwnd;
    private bool _cachedValue;
    private long _queriedAt = long.MinValue;
    private long _queriedInput = long.MinValue;
    private long _giveUpUntil;
    private long _unavailableUntil;
    private long _busySince;

    // UI Automation のスレッド（最初に必要になったときに作る）。
    private UiaWorker? _worker;

    /// <summary>テスト用に、時刻・最後の入力の時刻・Edit の問い合わせ・UI Automation の問い合わせを差し替えられる。</summary>
    public SelectionWatcher(Func<long>? nowMs = null, Func<long>? lastInputMs = null,
        Func<IntPtr, bool>? editProbe = null, Func<IntPtr, bool>? uiaProbe = null)
    {
        _nowMs = nowMs ?? (() => Environment.TickCount64);
        _lastInputMs = lastInputMs ?? LastInputTick;
        _editProbe = editProbe ?? EditHasSelection;
        _uiaProbeOverride = uiaProbe;
    }

    /// <summary>実際に相手へ問い合わせた回数（テストと診断用）。</summary>
    public int QueryCount { get; private set; }

    /// <summary>
    /// <paramref name="focus"/>（キーボードフォーカスのあるウィンドウ）に選択があるか。
    /// <paramref name="force"/> が true のときは、覚えてある結果を使わない。
    /// </summary>
    public bool HasSelection(IntPtr focus, string focusClass, bool force = false)
    {
        if (focus == IntPtr.Zero) return false;
        long now = _nowMs();
        long lastInput = _lastInputMs();

        // 同じウィンドウで、前に調べたあとに入力が無く、その調べが入力から十分あとだったなら、結果は変わらない。
        if (!force && focus == _cachedHwnd && lastInput == _queriedInput && _queriedAt - lastInput >= SettleMs)
            return _cachedValue;

        bool value;
        if (IsEditClass(focusClass)) value = _editProbe(focus);
        else if (now < _giveUpUntil && focus == _cachedHwnd) value = false;
        else value = UiaHasSelection(focus, now);
        QueryCount++;

        _cachedHwnd = focus;
        _cachedValue = value;
        _queriedAt = now;
        _queriedInput = lastInput;
        return value;
    }

    /// <summary>Edit と RichEdit 系のクラスか（EM_GETSEL が使える）。</summary>
    public static bool IsEditClass(string className) =>
        className.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
        className.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        _worker?.Dispose();
        _worker = null;
    }

    private static bool EditHasSelection(IntPtr hwnd)
    {
        int start = 0, end = 0;
        IntPtr ok = SendMessageTimeout(hwnd, EM_GETSEL, ref start, ref end, SMTO_ABORTIFHUNG | SMTO_BLOCK, EditTimeoutMs, out _);
        return ok != IntPtr.Zero && start != end;
    }

    /// <summary>最後の入力（キー・マウス）から何 ms たったか（取れなければ long.MaxValue）。呼びは軽い（GetLastInputInfo だけ）。</summary>
    public static long LastInputAgeMs()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return long.MaxValue;
        return unchecked((uint)Environment.TickCount - info.dwTime);
    }

    /// <summary>最後の入力の時刻（<see cref="Environment.TickCount64"/> と同じ時間軸）。入力が変わったかを比べるのに使う。</summary>
    public static long LastInputTick()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return long.MinValue;
        uint idleMs = unchecked((uint)Environment.TickCount - info.dwTime);
        return Environment.TickCount64 - idleMs;
    }

    private bool UiaHasSelection(IntPtr hwnd, long now)
    {
        if (_uiaProbeOverride != null) return _uiaProbeOverride(hwnd);
        if (now < _unavailableUntil) return false;

        _worker ??= new UiaWorker();
        switch (_worker.Query(UiaTimeoutMs, out bool result))
        {
            case UiaWorker.Outcome.Done:
                _busySince = 0;
                return result;
            case UiaWorker.Outcome.TimedOut:
                _giveUpUntil = now + GiveUpMs;
                return false;
            case UiaWorker.Outcome.Busy:
                // 前の呼びがまだ戻っていない。重ねない（前の結果を使う）。
                // 長く戻らないスレッドは、見捨てて作り直す（古いスレッドは背景なので、終了を止めない）。
                if (_busySince == 0) _busySince = now;
                if (now - _busySince > StuckMs)
                {
                    _worker.Dispose();
                    _worker = null;
                    _busySince = 0;
                    _unavailableUntil = now + UnavailableRetryMs;
                    return false;
                }
                return hwnd == _cachedHwnd && _cachedValue;
            default:
                // UI Automation を作れなかった。しばらく試さない。
                _unavailableUntil = now + UnavailableRetryMs;
                _worker.Dispose();
                _worker = null;
                return false;
        }
    }

    /// <summary>UI Automation の呼びを、1 本のスレッドでまとめて行う（COM のオブジェクトは、そのスレッドで 1 つだけ作って使い回す）。</summary>
    private sealed class UiaWorker : IDisposable
    {
        public enum Outcome { Done, TimedOut, Busy, Unavailable }

        private readonly AutoResetEvent _request = new(false);
        private readonly AutoResetEvent _done = new(false);
        private readonly Thread _thread;
        private volatile bool _stop;
        private volatile bool _busy;
        private volatile bool _failed;
        private volatile bool _result;

        public UiaWorker()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "kasane-selection-uia" };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        public Outcome Query(int timeoutMs, out bool result)
        {
            result = false;
            if (_failed) return Outcome.Unavailable;
            if (_busy) return Outcome.Busy;
            _busy = true;
            _done.Reset();
            _request.Set();
            if (!_done.WaitOne(timeoutMs)) return Outcome.TimedOut; // _busy は、スレッドが戻ったときに下ろす
            if (_failed) return Outcome.Unavailable;
            result = _result;
            return Outcome.Done;
        }

        private void Run()
        {
            object? automationObj = null;
            try
            {
                var type = Type.GetTypeFromCLSID(CLSID_CUIAutomation);
                automationObj = type == null ? null : Activator.CreateInstance(type);
            }
            catch (Exception) { automationObj = null; }
            if (automationObj is not IUIAutomation automation)
            {
                _failed = true;
                _done.Set();
                return;
            }

            try
            {
                while (!_stop)
                {
                    _request.WaitOne();
                    if (_stop) break;
                    bool value = false;
                    try { value = FocusedHasSelection(automation); }
                    catch (Exception) { value = false; } // COM の例外・不正なキャスト。相手の状態によるので、選択なしにする
                    _result = value;
                    _busy = false;
                    _done.Set();
                }
            }
            finally
            {
                if (Marshal.IsComObject(automationObj)) Marshal.FinalReleaseComObject(automationObj);
            }
        }

        private static bool FocusedHasSelection(IUIAutomation automation)
        {
            var element = automation.GetFocusedElement();
            if (element == null) return false;
            object? patternObj = element.GetCurrentPattern(UIA_TextPatternId);
            if (patternObj is not IUIAutomationTextPattern pattern) return false;
            var ranges = pattern.GetSelection();
            if (ranges == null) return false;
            int count = ranges.Length;
            for (int i = 0; i < count; i++)
            {
                // 1 文字だけ読んで、空かどうかだけを見る（選択された文字列は使わない。全選択でも、文字列を丸ごと確保しない）。
                string text = ranges.GetElement(i).GetText(1);
                if (!string.IsNullOrEmpty(text)) return true;
            }
            return false;
        }

        public void Dispose()
        {
            _stop = true;
            _request.Set(); // 待っているスレッドを起こして終わらせる（呼びの途中で戻らないスレッドは、背景スレッドなのでプロセスの終了を止めない）
        }
    }

    private const int UIA_TextPatternId = 10014;
    private static readonly Guid CLSID_CUIAutomation = new("ff48dba4-60ef-4201-aa87-54103eef594e");

    // 呼び出し順（vtable の位置）が大事。使わない位置は、名前だけの入れ物で埋める（UIAutomationClient.h の順）。
    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        void CompareElements();
        void CompareRuntimeIds();
        void GetRootElement();
        void ElementFromHandle();
        void ElementFromPoint();
        [return: MarshalAs(UnmanagedType.Interface)] IUIAutomationElement GetFocusedElement();
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElement
    {
        void SetFocus();
        void GetRuntimeId();
        void FindFirst();
        void FindAll();
        void FindFirstBuildCache();
        void FindAllBuildCache();
        void BuildUpdatedCache();
        void GetCurrentPropertyValue();
        void GetCurrentPropertyValueEx();
        void GetCachedPropertyValue();
        void GetCachedPropertyValueEx();
        void GetCurrentPatternAs();
        void GetCachedPatternAs();
        [return: MarshalAs(UnmanagedType.IUnknown)] object GetCurrentPattern(int patternId);
    }

    [ComImport, Guid("32eba289-3583-42c9-9c59-3b6d9a1e9b6a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationTextPattern
    {
        void RangeFromPoint();
        void RangeFromChild();
        [return: MarshalAs(UnmanagedType.Interface)] IUIAutomationTextRangeArray GetSelection();
    }

    [ComImport, Guid("ce4ae76a-e717-4c98-81ea-47371d028eb6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationTextRangeArray
    {
        int Length { get; }
        [return: MarshalAs(UnmanagedType.Interface)] IUIAutomationTextRange GetElement(int index);
    }

    [ComImport, Guid("a543cc6a-f4ae-494b-8239-c814481187a8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationTextRange
    {
        void Clone();
        void Compare();
        void CompareEndpoints();
        void ExpandToEnclosingUnit();
        void FindAttribute();
        void FindText();
        void GetAttributeValue();
        void GetBoundingRectangles();
        void GetEnclosingElement();
        [return: MarshalAs(UnmanagedType.BStr)] string GetText(int maxLength);
    }

    private const uint EM_GETSEL = 0x00B0;
    private const uint SMTO_BLOCK = 0x0001;
    private const uint SMTO_ABORTIFHUNG = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, ref int wParam, ref int lParam, uint flags, uint timeout, out IntPtr result);
}
