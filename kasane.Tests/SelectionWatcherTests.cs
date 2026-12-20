using Kasane.Tray;
using Xunit;

namespace Kasane.Tests;

/// <summary>SelectionWatcher の、問い合わせを減らす仕組み（入力が無いあいだは調べ直さない）。実際の EM_GETSEL・UI Automation は、実機で確かめる。</summary>
public class SelectionWatcherTests
{
    private long _now = 100_000;
    private long _lastInput = 90_000;
    private bool _editResult;
    private bool _uiaResult;
    private int _editCalls, _uiaCalls;

    private SelectionWatcher Make() => new(
        () => _now,
        () => _lastInput,
        _ => { _editCalls++; return _editResult; },
        _ => { _uiaCalls++; return _uiaResult; });

    private static readonly IntPtr H1 = new(0x1001);
    private static readonly IntPtr H2 = new(0x1002);

    [Fact]
    public void NoInputSinceTheLastQuery_DoesNotAskAgain()
    {
        var w = Make();
        _uiaResult = true;
        Assert.True(w.HasSelection(H1, "Chrome_RenderWidgetHostHWND"));
        Assert.Equal(1, _uiaCalls);

        // 入力が無いまま（最後の入力は 10 秒前）、何度呼んでも、相手に聞かない。
        for (int i = 0; i < 10; i++)
        {
            _now += 100;
            Assert.True(w.HasSelection(H1, "Chrome_RenderWidgetHostHWND"));
        }
        Assert.Equal(1, _uiaCalls);
    }

    [Fact]
    public void AfterInput_KeepsAskingUntilSettled_ThenStops()
    {
        var w = Make();
        w.HasSelection(H1, "Edit");
        _editCalls = 0;

        _lastInput = _now + 50; // 入力があった
        _now += 100;
        _editResult = true;
        Assert.True(w.HasSelection(H1, "Edit"));
        Assert.Equal(1, _editCalls);

        // 入力のあと SettleMs のあいだは、周期ごとに聞く。
        int calls = _editCalls;
        _now += 100;
        w.HasSelection(H1, "Edit");
        Assert.True(_editCalls > calls);

        // 入力から SettleMs 以上たったあとの 1 回で、聞き終える。以後は聞かない。
        _now = _lastInput + SelectionWatcher.SettleMs + 10;
        w.HasSelection(H1, "Edit");
        calls = _editCalls;
        for (int i = 0; i < 5; i++) { _now += 100; w.HasSelection(H1, "Edit"); }
        Assert.Equal(calls, _editCalls);
    }

    [Fact]
    public void NewInput_AsksAgain_AndPicksUpTheChange()
    {
        var w = Make();
        _editResult = false;
        w.HasSelection(H1, "Edit");
        _now += 1000;
        w.HasSelection(H1, "Edit"); // 落ち着いた状態にする

        int calls = _editCalls;
        _editResult = true;
        _lastInput = _now; // Shift+矢印で選択した
        _now += 100;
        Assert.True(w.HasSelection(H1, "Edit"));
        Assert.True(_editCalls > calls);
    }

    [Fact]
    public void FocusChange_AlwaysAsks()
    {
        var w = Make();
        w.HasSelection(H1, "Edit");
        _now += 1000;
        w.HasSelection(H1, "Edit");
        int calls = _editCalls;
        w.HasSelection(H2, "Edit");
        Assert.True(_editCalls > calls);
    }

    [Fact]
    public void EditClassesUseEditProbe_OthersUseUia()
    {
        var w = Make();
        foreach (var cls in new[] { "Edit", "RichEdit20W", "RICHEDIT50W", "RichEditD2DPT" })
            Assert.True(SelectionWatcher.IsEditClass(cls), cls);
        Assert.False(SelectionWatcher.IsEditClass("WindowsForms10.EDIT.app.0.1"));
        Assert.False(SelectionWatcher.IsEditClass("Chrome_RenderWidgetHostHWND"));

        w.HasSelection(H1, "Edit");
        Assert.Equal(1, _editCalls);
        Assert.Equal(0, _uiaCalls);
        w.HasSelection(H2, "Chrome_RenderWidgetHostHWND");
        Assert.Equal(1, _uiaCalls);
    }

    [Fact]
    public void Force_IgnoresTheMemory()
    {
        var w = Make();
        w.HasSelection(H1, "Edit");
        _now += 1000;
        w.HasSelection(H1, "Edit");
        int calls = _editCalls;
        w.HasSelection(H1, "Edit", force: true);
        Assert.Equal(calls + 1, _editCalls);
    }

    [Fact]
    public void NoFocusWindow_IsNoSelection()
    {
        Assert.False(Make().HasSelection(IntPtr.Zero, "Edit"));
    }
}
