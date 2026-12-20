using System.Runtime.InteropServices;

namespace Kasane.Tray;

/// <summary>
/// フォーカスのあるところに、選択されたテキストがあるか（QMK 互換の「選択検出レイヤー」、2026-12-21）。
/// 見るのは「あるか・ないか」だけで、選択された文字列は読まない（取りに行かない・記録しない）。
///  1. Edit / RichEdit 系のコントロールは、EM_GETSEL（SendMessageTimeout、30 ms で諦める）。
///  2. それ以外は UI Automation の TextPattern（フォーカスのある要素の選択範囲に、文字があるか）。
///     相手が応答しないときに止まらないよう、専用のスレッドで呼び、<see cref="UiaTimeoutMs"/> で諦める。
///     諦めたウィンドウは、しばらく「選択なし」と見て、問い合わせ直さない。
/// 取れない（対応しないアプリ、管理者のウィンドウなど）ときは「選択なし」を返す。
/// 結果はウィンドウごとに短い時間だけ覚える（周期的に呼ばれても、相手に負担をかけない）。
/// 1 つのスレッド（IME 連動のスレッド）から呼ぶこと。
/// </summary>
public sealed class SelectionWatcher
{
    public const int EditTimeoutMs = 30;
    public const int UiaTimeoutMs = 200;
    private const long CacheMs = 100;
    private const long GiveUpMs = 3000;

    private readonly Func<long> _nowMs;
    private IntPtr _cachedHwnd;
    private bool _cachedValue;
    private long _cachedAt = long.MinValue;
    private long _giveUpUntil;

    // UI Automation を呼んでいる最中か（呼びが戻らないときに、次の呼びを重ねない）。
    private int _uiaBusy;

    public SelectionWatcher(Func<long>? nowMs = null) => _nowMs = nowMs ?? (() => Environment.TickCount64);

    /// <summary>
    /// <paramref name="focus"/>（キーボードフォーカスのあるウィンドウ）に選択があるか。
    /// <paramref name="force"/> が true のときは、覚えてある結果を使わない。
    /// </summary>
    public bool HasSelection(IntPtr focus, string focusClass, bool force = false)
    {
        if (focus == IntPtr.Zero) return false;
        long now = _nowMs();
        if (!force && focus == _cachedHwnd && now - _cachedAt < CacheMs) return _cachedValue;

        bool value;
        if (IsEditClass(focusClass)) value = EditHasSelection(focus);
        else if (now < _giveUpUntil && focus == _cachedHwnd) value = false;
        else value = UiaHasSelection(focus, now);

        _cachedHwnd = focus;
        _cachedValue = value;
        _cachedAt = now;
        return value;
    }

    /// <summary>Edit と RichEdit 系のクラスか（EM_GETSEL が使える）。</summary>
    public static bool IsEditClass(string className) =>
        className.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
        className.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase);

    private static bool EditHasSelection(IntPtr hwnd)
    {
        int start = 0, end = 0;
        IntPtr ok = SendMessageTimeout(hwnd, EM_GETSEL, ref start, ref end, SMTO_ABORTIFHUNG | SMTO_BLOCK, EditTimeoutMs, out _);
        return ok != IntPtr.Zero && start != end;
    }

    private bool UiaHasSelection(IntPtr hwnd, long now)
    {
        // 前の呼びがまだ戻っていなければ、重ねない（前の結果を使う）。
        if (Interlocked.CompareExchange(ref _uiaBusy, 1, 0) != 0)
            return hwnd == _cachedHwnd && _cachedValue;

        bool result = false;
        var done = new ManualResetEventSlim(false);
        var worker = new Thread(() =>
        {
            try { result = UiaFocusedHasSelection(); }
            catch { result = false; }
            finally
            {
                Volatile.Write(ref _uiaBusy, 0);
                try { done.Set(); } catch (ObjectDisposedException) { }
            }
        })
        { IsBackground = true, Name = "kasane-selection-uia" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();

        if (!done.Wait(UiaTimeoutMs))
        {
            _giveUpUntil = now + GiveUpMs;
            return false; // done は、worker が閉じるときに使うので、ここでは破棄しない
        }
        done.Dispose();
        return result;
    }

    private static bool UiaFocusedHasSelection()
    {
        object? automationObj = null;
        try
        {
            var type = Type.GetTypeFromCLSID(CLSID_CUIAutomation);
            if (type == null) return false;
            automationObj = Activator.CreateInstance(type);
            if (automationObj is not IUIAutomation automation) return false;

            var element = automation.GetFocusedElement();
            if (element == null) return false;
            object? patternObj = element.GetCurrentPattern(UIA_TextPatternId);
            if (patternObj is not IUIAutomationTextPattern pattern) return false;

            var ranges = pattern.GetSelection();
            if (ranges == null) return false;
            int count = ranges.Length;
            for (int i = 0; i < count; i++)
            {
                var range = ranges.GetElement(i);
                // 1 文字だけ読んで、空かどうかだけを見る（選択された文字列は使わない）。
                string text = range.GetText(1);
                if (!string.IsNullOrEmpty(text)) return true;
            }
            return false;
        }
        catch (COMException) { return false; }
        finally
        {
            if (automationObj != null && Marshal.IsComObject(automationObj)) Marshal.FinalReleaseComObject(automationObj);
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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, ref int wParam, ref int lParam, uint flags, uint timeout, out IntPtr result);
}
