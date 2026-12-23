using System.IO;
using Kasane.Model;
using Kasane.Model.Portable;
using Kasane.Tray;
using Xunit;

namespace Kasane.Tests;

/// <summary>ウィンドウを切り替えたときの IME の状態（<see cref="ImeModeMemory"/>、2026-12-23）。</summary>
public class ImeModeMemoryTests : IDisposable
{
    private static readonly ImeState Off = new(true, false, 0);
    private static readonly ImeState Hira = new(true, true, 0x19); // かな・全角・ローマ字
    private static readonly ImeState Kata = new(true, true, 0x1B);

    private static readonly ImeMemoryTarget A = new((IntPtr)1, 10), B = new((IntPtr)2, 20);

    private sealed class FakePort : IImeModePort
    {
        public ImeMemoryTarget? Front;
        public readonly Dictionary<ImeMemoryTarget, ImeState> States = new();
        public readonly List<(ImeMemoryTarget Target, ImeState Want)> Writes = new();
        public readonly HashSet<ImeMemoryTarget> Refuse = new(), Dead = new();
        public int Reads;

        public ImeMemoryTarget? Current() => Front;
        public ImeState Read(ImeMemoryTarget t) { Reads++; return Front == t && States.TryGetValue(t, out var s) ? s : ImeState.Unknown; }
        public void Write(ImeMemoryTarget t, ImeState want) { Writes.Add((t, want)); if (!Refuse.Contains(t)) States[t] = want; }
        public bool IsAlive(ImeMemoryTarget t) => !Dead.Contains(t);
    }

    private readonly FakePort _port = new();
    private readonly ImeActivity _activity = new();
    private readonly List<string> _log = new();
    private long _now = 10_000;
    private long _inputAge = long.MaxValue;
    private readonly ImeModeMemory _memory;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kasane-imemem-" + Guid.NewGuid().ToString("N"));

    public ImeModeMemoryTests()
    {
        _memory = new ImeModeMemory(_port, _activity, () => _now, () => _inputAge, _log.Add);
        Directory.CreateDirectory(_dir);
        _port.States[A] = Off;
        _port.States[B] = Off;
    }

    public void Dispose() => Directory.Delete(_dir, true);

    // 10 ms ずつ進めて動かす（実際は、DueInMs と入力で起こされる）。
    private void Run(long ms, ImeMemoryMode mode = ImeMemoryMode.PerWindow, bool active = true)
    {
        for (long end = _now + ms; _now < end; _now += 10) _memory.Tick(mode, active);
    }

    private void Go(ImeMemoryTarget? t, long ms = 1000, ImeMemoryMode mode = ImeMemoryMode.PerWindow) { _port.Front = t; Run(ms, mode); }

    [Fact]
    public void PerWindow_RestoresEachWindowsState()
    {
        Go(A); _port.States[A] = Hira; Run(500);
        Go(B);
        Assert.Empty(_port.Writes); // 初めてのウィンドウは変えない
        _port.States[A] = Off;      // Windows が、離れている間に変えた
        Go(A);
        Assert.Equal((A, Hira), Assert.Single(_port.Writes));
        _port.States[B] = Hira;
        Go(B);
        Assert.Equal(Off, _port.States[B]);
    }

    [Fact]
    public void Carry_UsesTheStateTheUserLastChose()
    {
        const ImeMemoryMode m = ImeMemoryMode.Carry;
        Go(A, mode: m); _port.States[A] = Kata; Run(500, m);
        Go(B, mode: m);
        Assert.Equal(Kata, _port.States[B]);
        _port.States[B] = Off; Run(500, m);
        Go(A, mode: m);
        Assert.Equal(Off, _port.States[A]);
    }

    [Fact]
    public void Restore_WaitsThenRetriesFourTimesAndGivesUp()
    {
        Go(A); _port.States[A] = Hira; Run(500); Go(B);
        _port.States[A] = Off; _port.Refuse.Add(A); _port.Writes.Clear();
        _port.Front = A;
        Run(60); Assert.Empty(_port.Writes);
        Run(10); Assert.Single(_port.Writes);
        Run(120); Assert.Equal(2, _port.Writes.Count);
        Run(250); Assert.Equal(3, _port.Writes.Count);
        Run(500); Assert.Equal(4, _port.Writes.Count);
        Run(3000); Assert.Equal(4, _port.Writes.Count);
        Assert.Single(_log);
        // 受け入れたので、次に戻ったときは書かない。
        Go(B); Go(A);
        Assert.Equal(4, _port.Writes.Count);
    }

    [Fact]
    public void Carry_RefusedStateDoesNotSpread()
    {
        const ImeMemoryMode m = ImeMemoryMode.Carry;
        Go(A, mode: m); _port.States[A] = Hira; Run(500, m);
        _port.Refuse.Add(B);
        Go(B, 3000, m);
        _port.States[A] = Off;
        Go(A, mode: m);
        Assert.Equal(Hira, _port.States[A]);
    }

    [Fact]
    public void ShortFlickerIsNotRemembered()
    {
        Go(A); _port.States[A] = Hira; Run(100); _port.States[A] = Off; Run(500);
        Go(B); Go(A);
        Assert.Empty(_port.Writes);
    }

    [Fact]
    public void EchoRightAfterRestoreIsIgnored()
    {
        Go(A); _port.States[A] = Hira; Run(500); Go(B);
        _port.States[A] = Off;
        Go(A, 80); // 復元した直後
        Assert.Equal(Hira, _port.States[A]);
        _port.States[A] = Off; Run(150); _port.States[A] = Hira; Run(1000); // 250 ms 以内のゆれ
        Go(B); _port.States[A] = Off; Go(A);
        Assert.Equal(Hira, _port.States[A]);
    }

    // 同じプロセスのウィンドウどうし（新しいメモ帳など）では、前面になって約 100 ms 後に、直前のウィンドウの状態が写される。
    [Theory]
    [InlineData(ImeMemoryMode.PerWindow, 100)]
    [InlineData(ImeMemoryMode.Carry, 100)]
    [InlineData(ImeMemoryMode.PerWindow, 300)] // 重くて遅れたとき
    [InlineData(ImeMemoryMode.Carry, 300)]
    public void StateCopiedFromPreviousWindow_IsUndone(ImeMemoryMode mode, int copiedAfterMs)
    {
        Go(A, mode: mode); _port.States[A] = Hira; Run(500, mode);
        Go(B, mode: mode);
        var want = mode == ImeMemoryMode.PerWindow ? Off : Hira;
        for (int i = 0; i < 3; i++)
        {
            foreach (var (t, own) in new[] { (A, Hira), (B, want) })
            {
                Go(t, copiedAfterMs, mode);                     // ここまでの確認では、まだ元の状態
                _port.States[t] = Same(own, Hira) ? Off : Hira; // ここで写される
                Run(1000, mode);
                Assert.Equal(own, _port.States[t]);
            }
        }
        Assert.Empty(_log);

        static bool Same(ImeState a, ImeState b) => ImeModeMemory.Same(a, b);
    }

    // 2 回目の確認のあとは、利用者の切り替えを戻さない。
    [Fact]
    public void UserChangeAfterSecondCheckIsKept()
    {
        Go(A); _port.States[A] = Hira; Run(500); Go(B);
        _port.Writes.Clear();
        Go(A, 250); _port.States[A] = Off; _inputAge = 0; Run(500); _inputAge = long.MaxValue; Run(500);
        Assert.Equal(Off, _port.States[A]);
        Assert.Empty(_port.Writes);
        Go(B); _port.States[A] = Hira; Go(A);
        Assert.Equal(Off, _port.States[A]);
    }

    [Fact]
    public void UnreadableWindowIsNotWritten_UntilItBecomesReadable()
    {
        Go(A); _port.States[A] = Hira; Run(500); Go(B);
        _port.States.Remove(A);
        Go(A, 3000);
        Assert.Empty(_port.Writes);
        _port.States[A] = Off; Run(300);
        Assert.Equal(Hira, _port.States[A]);
    }

    [Fact]
    public void ShellInBetweenKeepsContext_AndChangeMadeThereCounts()
    {
        Go(A); Go(null);
        _port.States[A] = Hira; // タスクバーの IME アイコンで切り替えた
        Go(A);
        Assert.Empty(_port.Writes);
        Go(B); _port.States[A] = Off; Go(A);
        Assert.Equal(Hira, _port.States[A]);
    }

    // 文字列の入力の間だけ IME を OFF にするヘルパー動作（OffRemember / Restore）と干渉しない。
    [Fact]
    public void TemporaryOffByHelperAction_IsNeitherRememberedNorUndone()
    {
        Go(A); _port.States[A] = Hira; Run(500);
        _activity.NoteChange(); _activity.BeginTemporary(A.Hwnd);
        _port.States[A] = Off; Run(2000);
        Assert.Empty(_port.Writes);
        // 入力の途中で別のウィンドウに移った（ヘルパー動作は、元へ戻さない）。戻ってきたら、入力の前の状態に戻る。
        _port.Front = B; Run(500);
        _activity.EndTemporary();
        Go(A);
        Assert.Equal(Hira, _port.States[A]);
    }

    [Fact]
    public void HelperActionCancelsRestoreInProgress()
    {
        Go(A); _port.States[A] = Hira; Run(500); Go(B);
        _port.States[A] = Off;
        _port.Front = A; Run(30);
        _activity.NoteChange(); // ヘルパー動作が OFF を選んだ
        Run(1000);
        Assert.Empty(_port.Writes);
        Assert.Equal(Off, _port.States[A]);
    }

    [Fact]
    public void OffOrInactive_DoesNothing()
    {
        Go(A, mode: ImeMemoryMode.Off);
        Assert.Equal(0, _port.Reads);
        Assert.Null(_memory.DueInMs);
        Run(500, active: false);
        Assert.Equal(0, _port.Reads);
        // 設定を切ると、覚えたものを捨てる。
        Go(A); Assert.Equal(1, _memory.Count);
        Run(10, ImeMemoryMode.Off); Assert.Equal(0, _memory.Count);
    }

    [Fact]
    public void Idle_DoesNotAskToBeCalled_AndReadsAtMostTenTimesASecond()
    {
        Go(A);
        Assert.Null(_memory.DueInMs);
        _inputAge = 0;
        Assert.Equal(ImeModeMemory.ObserveIntervalMs, _memory.DueInMs);
        _port.Reads = 0; Run(1000);
        Assert.InRange(_port.Reads, 1, 10);
    }

    [Fact]
    public void Entries_AreCapped_DeadOnesFirst_AndPidGuardsReuse()
    {
        for (int i = 0; i < ImeModeMemory.MaxEntries; i++)
        {
            var t = new ImeMemoryTarget((IntPtr)(1000 + i), 1);
            _port.States[t] = Off;
            if (i == 200) _port.Dead.Add(t);
            Go(t, 300);
        }
        Assert.Equal(ImeModeMemory.MaxEntries, _memory.Count);
        Go(A, 300);
        Assert.Equal(ImeModeMemory.MaxEntries, _memory.Count);
        // いちばん古いものは残っている（閉じたウィンドウを先に除いた）。
        var first = new ImeMemoryTarget((IntPtr)1000, 1);
        _port.States[first] = Hira; Go(first);
        Assert.Equal(Off, _port.States[first]);
        // 同じ番号でも、別のプロセスのウィンドウには使わない。
        var reused = new ImeMemoryTarget((IntPtr)1001, 2);
        _port.States[reused] = Hira; Go(reused);
        Assert.Equal(Hira, _port.States[reused]);
    }

    [Fact]
    public void Same_IgnoresRomanBitAndModeWhileOff()
    {
        Assert.True(ImeModeMemory.Same(new(true, true, 0x19), new(true, true, 0x09)));
        Assert.True(ImeModeMemory.Same(new(true, false, 0x19), new(true, false, 0)));
        Assert.False(ImeModeMemory.Same(Hira, Kata));
        Assert.False(ImeModeMemory.Same(Hira, Off));
    }

    [Fact]
    public void Settings_DefaultNotWritten_RoundTrip_AndRecovery()
    {
        Assert.Equal(new[] { "Off", "PerWindow", "Carry" }, Enum.GetNames<ImeMemoryMode>());
        Assert.Equal(ImeMemoryMode.Off, ImeMemoryModes.Parse("nope"));
        Assert.Equal(ImeMemoryMode.Carry, ImeMemoryModes.Parse(" carry "));

        string path = Path.Combine(_dir, "tray.json");
        new TrayConfig().Save(path);
        Assert.DoesNotContain("ImeMemory", File.ReadAllText(path));
        Assert.Equal(ImeMemoryMode.Off, TrayConfig.Load(path).ImeMemoryValue);
        new TrayConfig { ImeMemoryName = "PerWindow" }.Save(path);
        Assert.Equal(ImeMemoryMode.PerWindow, TrayConfig.Load(path).ImeMemoryValue);

        Assert.Equal("PerWindow", RecoveryExporter.Collect(null, Array.Empty<uint>(), _dir, new PortableReport()).TraySettings!.ImeMemory);
        void Apply(string? v) => RecoveryImporter.ApplyFiles(new PortableRecovery { TraySettings = new PortableTraySettings { ImeMemory = v } }, _dir, new PortableReport());
        Apply(null); Apply("NoSuch");
        Assert.Equal(ImeMemoryMode.PerWindow, TrayConfig.Load(path).ImeMemoryValue);
        Apply("Off");
        Assert.Null(TrayConfig.Load(path).ImeMemoryName);
    }
}
