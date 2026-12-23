using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Kasane.Tray;

/// <summary>IMEの状態の取得元（テストでは偽物に差し替える）。</summary>
public interface IImeSource
{
    ImeState Read();
}

/// <summary>
/// フォーカス中のウィンドウのIMEの状態を、IMEウィンドウへの問い合わせ（WM_IME_CONTROL）で読む。AutoHotkeyのIME.ahkなど、
/// 実績のある方式。
///  1. GetForegroundWindow → そのスレッドのフォーカスウィンドウ（GetGUIThreadInfo）。
///  2. ImmGetDefaultIMEWnd でIMEウィンドウを取り、IMC_GETOPENSTATUS（ON/OFF）と IMC_GETCONVERSIONMODE（変換モード）を問い合わせる。
/// 取れないときは <see cref="ImeState.Unknown"/>（呼び出し側は直前の状態を保つ）。取れない例: 管理者として動いているウィンドウ
/// （UIPIで、昇格していないトレイからは問い合わせが届かない）、応答しないアプリ、IMEのウィンドウを持たないアプリ。
/// タスクバーやメニューなどのシェルのウィンドウ・トレイ自身は、IMEの状態を見ない（トレイのメニューを開いただけで
/// NICOLAが切れるのを防ぐ）。
/// </summary>
public sealed class Win32ImeSource : IImeSource, IImeModePort
{
    private const uint WM_IME_CONTROL = 0x0283;
    private const int IMC_GETCONVERSIONMODE = 0x0001;
    private const int IMC_SETCONVERSIONMODE = 0x0002;
    private const int IMC_GETOPENSTATUS = 0x0005;
    private const int IMC_SETOPENSTATUS = 0x0006;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private const uint QueryTimeoutMs = 100;

    // 前面にあってもIMEの状態を見ないウィンドウ（シェル・メニュー）。
    private static readonly string[] IgnoredClasses =
    {
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        "#32768", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "ForegroundStaging",
        "MultitaskingViewFrame", "TaskListThumbnailWnd", "SysShadow",
    };

    // クラス名が取れない・見慣れないシェルのウィンドウでも除外できるよう、プロセス名でも除外する
    // （エクスプローラー本体のタスクバー・フライアウト・メニュー、スタートメニュー、検索、ロック画面など）。
    // エクスプローラーのファイル窓（名前の変更・検索ボックスで文字を打つ）は除く。
    private static readonly string[] IgnoredProcesses =
    {
        "StartMenuExperienceHost", "SearchHost", "SearchApp", "ShellExperienceHost", "TextInputHost", "LockApp", "ShellHost",
    };
    private static readonly string[] ExplorerFileWindowClasses = { "CabinetWClass", "ExploreWClass", "#32770" };

    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly Dictionary<uint, string> _processNames = new();
    private long _processNamesClearedAt = Environment.TickCount64;

    /// <summary>毎回呼ぶ経路（100msごと）。診断用の文字列は作らず、プロセス名も、前に調べたものを使う。</summary>
    public ImeState Read() => ReadCore(wantDetail: false, out _);

    /// <summary>診断用（kasane-tray.exe --probe-ime）。どのウィンドウを見て、どう判断したかを返す。</summary>
    public ImeState ReadWithDetail(out string detail) => ReadCore(wantDetail: true, out detail);

    /// <summary>
    /// IMEの状態を見る対象の前面のウィンドウを選ぶ。前面が無い・トレイ自身・シェルのウィンドウなら false（見ない）。
    /// TSF から読む経路（<see cref="TsfSiriusImeSource"/>）も、同じ判断を使う（トレイのメニューを開いただけでNICOLAが切れるのを防ぐ）。
    /// </summary>
    internal bool TryGetTarget(bool wantDetail, out IntPtr foreground, out uint threadId, out string cls, out string process, out string detail)
    {
        detail = "";
        cls = "";
        process = "";
        threadId = 0;
        foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) { if (wantDetail) detail = Kasane.Model.Loc.T("前面のウィンドウがありません", "There is no foreground window"); return false; }

        threadId = GetWindowThreadProcessId(foreground, out uint pid);
        cls = ClassOf(foreground);
        if (pid == _ownPid) { if (wantDetail) detail = Kasane.Model.Loc.T($"前面はトレイ自身({cls})なので見ません", $"The foreground is the tray itself ({cls}), so it is not checked"); return false; }
        process = ProcessNameCached(pid);
        if (IsShellWindow(cls, process))
        {
            if (wantDetail) detail = Kasane.Model.Loc.T($"前面はシェルのウィンドウ({cls}、{process})なので見ません", $"The foreground is a shell window ({cls}, {process}), so it is not checked");
            return false;
        }
        return true;
    }

    /// <summary>ウィンドウを持つプロセスの名前（ログ用。IME 連動のスレッドから呼ぶ）。ウィンドウが無ければ「なし」。</summary>
    internal string ProcessLabelOfWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || GetWindowThreadProcessId(hwnd, out uint pid) == 0) return Kasane.Model.Loc.T("なし", "none");
        return ProcessNameCached(pid);
    }

    /// <summary>前面のウィンドウ（IME を書き換えたあと、元へ戻す前に、前面が変わっていないかの確認用）。</summary>
    internal IntPtr ForegroundWindow() => GetForegroundWindow();

    /// <summary>前面のアプリのプロセス名（ログ用。IME 連動のスレッドから呼ぶ。プロセス名は前に調べたものを使う）。</summary>
    internal string ForegroundLabel()
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) return "";
        GetWindowThreadProcessId(foreground, out uint pid);
        return ProcessNameCached(pid);
    }

    private ImeState ReadCore(bool wantDetail, out string detail)
    {
        if (!TryGetTarget(wantDetail, out IntPtr foreground, out uint threadId, out string cls, out string process, out detail))
            return ImeState.Unknown;

        IntPtr target = foreground;
        var info = new GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<GUITHREADINFO>() };
        if (GetGUIThreadInfo(threadId, ref info) && info.hwndFocus != IntPtr.Zero) target = info.hwndFocus;

        IntPtr imeWindow = ImmGetDefaultIMEWnd(target);
        if (imeWindow == IntPtr.Zero) { if (wantDetail) detail = Kasane.Model.Loc.T($"{process}({cls}): IMEのウィンドウがありません", $"{process} ({cls}): no IME window"); return ImeState.Unknown; }

        if (!Query(imeWindow, IMC_GETOPENSTATUS, out long open))
        {
            if (wantDetail) detail = Kasane.Model.Loc.T($"{process}({cls}): IMEのON/OFFを問い合わせられません(管理者として動いている・応答しない等)", $"{process} ({cls}): can't query IME ON/OFF (running as administrator, not responding, etc.)");
            return ImeState.Unknown;
        }
        if (open == 0)
        {
            // IMEがOFFなら、変換モードは関係しない（かな入力にならない）ので聞かない。相手のアプリへのメッセージを半分にする。
            if (wantDetail) detail = $"{process}({cls}): IME OFF";
            return new ImeState(true, false, 0);
        }
        if (!Query(imeWindow, IMC_GETCONVERSIONMODE, out long mode))
        {
            if (wantDetail) detail = Kasane.Model.Loc.T($"{process}({cls}): IMEの変換モードを問い合わせられません", $"{process} ({cls}): can't query the IME conversion mode");
            return ImeState.Unknown;
        }

        var state = new ImeState(true, open != 0, (uint)mode);
        if (wantDetail)
            detail = Kasane.Model.Loc.T($"{process}({cls}): IME {(state.Open ? "ON" : "OFF")}、変換モード 0x{state.ConversionMode:X}、日本語入力モード {(state.IsKanaInput ? "はい" : "いいえ")}", $"{process} ({cls}): IME {(state.Open ? "ON" : "OFF")}, conversion mode 0x{state.ConversionMode:X}, Japanese input mode {(state.IsKanaInput ? "yes" : "no")}");
        return state;
    }

    /// <summary>
    /// 前面のアプリの IME ウィンドウを取る（IME の ON/OFF を書く側が使う。<see cref="ReadCore"/> と同じ手順）。
    /// 取れないときは false で、理由を <paramref name="reason"/> に入れる（トレイ自身・シェルのウィンドウ・IME のウィンドウが無いアプリなど）。
    /// </summary>
    internal bool TryGetImeWindow(out IntPtr imeWindow, out string reason)
    {
        imeWindow = IntPtr.Zero;
        if (!TryGetTarget(wantDetail: true, out IntPtr foreground, out uint threadId, out string cls, out string process, out reason))
            return false;

        IntPtr target = foreground;
        var info = new GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<GUITHREADINFO>() };
        if (GetGUIThreadInfo(threadId, ref info) && info.hwndFocus != IntPtr.Zero) target = info.hwndFocus;

        imeWindow = ImmGetDefaultIMEWnd(target);
        if (imeWindow == IntPtr.Zero)
        {
            reason = Kasane.Model.Loc.T($"{process}({cls}): IMEのウィンドウがありません", $"{process} ({cls}): no IME window");
            return false;
        }
        reason = "";
        return true;
    }

    /// <summary>IME ウィンドウに、ON/OFF を設定させる（IMC_SETOPENSTATUS）。メッセージが届いたら true（反映されたかは、読み直して確かめる）。</summary>
    internal static bool SetOpenStatus(IntPtr imeWindow, bool open)
    {
        IntPtr result = SendMessageTimeout(imeWindow, WM_IME_CONTROL, (IntPtr)IMC_SETOPENSTATUS, (IntPtr)(open ? 1 : 0),
            SMTO_ABORTIFHUNG, QueryTimeoutMs, out _);
        return result != IntPtr.Zero;
    }

    // ---- IME の記憶（ImeModeMemory）が使う操作 ----

    ImeMemoryTarget? IImeModePort.Current()
    {
        if (!TryGetTarget(wantDetail: false, out IntPtr foreground, out _, out _, out _, out _)) return null;
        // 閉じたあとも前面として残る、表示されていないウィンドウ（検索・スタートメニューなど）は、切り替え先と数えない。
        if (DwmGetWindowAttribute(foreground, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return null;
        if (!IsWindowVisible(foreground)) return null;
        GetWindowThreadProcessId(foreground, out uint pid);
        return pid == 0 ? null : new ImeMemoryTarget(foreground, pid);
    }

    ImeState IImeModePort.Read(ImeMemoryTarget target)
    {
        if (GetForegroundWindow() != target.Hwnd) return ImeState.Unknown;
        var state = Read();
        return GetForegroundWindow() == target.Hwnd ? state : ImeState.Unknown; // 読んでいる間に切り替わった
    }

    void IImeModePort.Write(ImeMemoryTarget target, ImeState want)
    {
        if (!TryGetImeWindow(out IntPtr imeWindow, out _) || GetForegroundWindow() != target.Hwnd) return;
        if (!SetOpenStatus(imeWindow, want.Open) || !want.Open) return;
        // 入力モードのビットだけを入れ替え、ローマ字入力・かな入力などの設定は、相手のアプリのものを残す。
        if (!Query(imeWindow, IMC_GETCONVERSIONMODE, out long current)) return;
        uint mode = ((uint)current & ~ImeConversion.ModeMask) | (want.ConversionMode & ImeConversion.ModeMask);
        if (mode == (uint)current) return;
        SendMessageTimeout(imeWindow, WM_IME_CONTROL, (IntPtr)IMC_SETCONVERSIONMODE, (IntPtr)mode, SMTO_ABORTIFHUNG, QueryTimeoutMs, out _);
    }

    bool IImeModePort.IsAlive(ImeMemoryTarget target) =>
        IsWindow(target.Hwnd) && GetWindowThreadProcessId(target.Hwnd, out uint pid) != 0 && pid == target.Pid;

    /// <summary>前面でもIMEの状態を見ないウィンドウか（クラス名、またはプロセス名で判断する）。</summary>
    internal static bool IsShellWindow(string windowClass, string processName)
    {
        if (IgnoredClasses.Contains(windowClass)) return true;
        if (IgnoredProcesses.Contains(processName, StringComparer.OrdinalIgnoreCase)) return true;
        return string.Equals(processName, "explorer", StringComparison.OrdinalIgnoreCase)
               && !ExplorerFileWindowClasses.Contains(windowClass);
    }

    /// <summary>プロセス名は、同じPIDなら前の結果を使う（Process.GetProcessByIdは重いので、100msごとには呼ばない）。30秒ごとに作り直す。</summary>
    private string ProcessNameCached(uint pid)
    {
        long now = Environment.TickCount64;
        if (now - _processNamesClearedAt > 30_000 || _processNames.Count > 64)
        {
            _processNames.Clear();
            _processNamesClearedAt = now;
        }
        if (!_processNames.TryGetValue(pid, out var name))
        {
            name = ProcessName(pid);
            _processNames[pid] = name;
        }
        return name;
    }

    private static bool Query(IntPtr imeWindow, int command, out long value)
    {
        IntPtr result = SendMessageTimeout(imeWindow, WM_IME_CONTROL, (IntPtr)command, IntPtr.Zero,
            SMTO_ABORTIFHUNG, QueryTimeoutMs, out IntPtr response);
        value = response.ToInt64();
        return result != IntPtr.Zero;
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    private static string ProcessName(uint pid)
    {
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return $"pid {pid}"; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public uint cbSize;
        public uint flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder text, int maxCount);
    private const int DWMWA_CLOAKED = 14;
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("imm32.dll")] private static extern IntPtr ImmGetDefaultIMEWnd(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
}
