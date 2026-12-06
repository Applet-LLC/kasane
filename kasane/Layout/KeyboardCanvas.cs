using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kasane.Layout;

/// <summary>1キー分の見た目。</summary>
public sealed record KeyVisual(
    string MainText,
    Brush Background,
    Brush BorderBrush,
    double BorderThickness = 1,
    string? ToolTip = null,
    Brush? MainForeground = null,
    string? Marks = null, // 右下の印（M マクロ・D タップダンス・C コンボ・R キー置換。KeyMarks）
    string? SpokenName = null, // スクリーンリーダーが読むキーの名前（現在の割り当てを含む）。null なら Description だけ
    string? HelpText = null,   // マーク・無効・透過などの説明（UIA の HelpText）
    string? ItemStatus = null); // 「未適用」など（UIA の ItemStatus）

/// <summary>
/// キー面の矩形（主矩形）。BorderはUI Automationの要素として公開されないので、Invoke（クリックと同じ）
/// できるボタンとして公開するAutomationPeerを持たせる（UI Automationの試験でキーの割り当てを操作するため）。
/// </summary>
public sealed class KeyFace : Border
{
    private readonly Action _invoke;

    public KeyFace(Action invoke)
    {
        _invoke = invoke;
        Focusable = true;            // キーボードで選べる（矢印で移動。タブストップは、キー図の中で 1 つだけ）
        KeyboardNavigation.SetIsTabStop(this, false);
        FocusVisualStyle = MakeFocusStyle();
    }

    /// <summary>このキーの、スロット番号（キー図の矢印移動で使う）。</summary>
    public int SlotIndex { get; init; }

    // フォーカス枠: 外側が文字色、内側が反対色の二重線にして、キーの色や、ライト・ダークのどちらでも 3:1 以上で見えるようにする。
    private static Style MakeFocusStyle()
    {
        var outer = new FrameworkElementFactory(typeof(System.Windows.Shapes.Rectangle));
        outer.SetValue(System.Windows.Shapes.Shape.StrokeProperty, Kasane.Views.AppTheme.Palette.StrongText);
        outer.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 3.0);
        outer.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
        outer.SetValue(System.Windows.Shapes.Rectangle.RadiusXProperty, 5.0);
        outer.SetValue(System.Windows.Shapes.Rectangle.RadiusYProperty, 5.0);
        outer.SetValue(UIElement.IsHitTestVisibleProperty, false);
        var style = new Style();
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate { VisualTree = outer }));
        return style;
    }

    internal void Invoke() => _invoke();

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
        new KeyFaceAutomationPeer(this);
}

internal sealed class KeyFaceAutomationPeer :
    System.Windows.Automation.Peers.FrameworkElementAutomationPeer,
    System.Windows.Automation.Provider.IInvokeProvider
{
    public KeyFaceAutomationPeer(KeyFace owner) : base(owner) { }

    protected override string GetClassNameCore() => nameof(KeyFace);

    protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() =>
        System.Windows.Automation.Peers.AutomationControlType.Button;

    public override object? GetPattern(System.Windows.Automation.Peers.PatternInterface patternInterface) =>
        patternInterface == System.Windows.Automation.Peers.PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

    // クリックと同じ処理（キーの割り当てダイアログをShowDialogで開く）を同期で呼ぶと、ダイアログを閉じるまで
    // UI Automation側のInvokeが戻らない。WPFのButtonと同じく、Dispatcher経由で後から実行してすぐ戻る。
    public void Invoke() => Owner.Dispatcher.BeginInvoke(new Action(((KeyFace)Owner).Invoke));
}

/// <summary>
/// KeyboardLayoutをCanvas上にキーの矩形として描く。nodoka-gui（MainWindow.RenderKeyboard）と同じく
/// 1キー=固定ピクセル幅の格子に配置し、ISO Enterのような2矩形キーは2つ目の矩形も同じキーとして描く。
/// </summary>
public sealed class KeyboardCanvas : Canvas
{
    public const double Unit = 50;
    private const double Gap = 3;

    private KeyboardLayout? _layout;
    private readonly Dictionary<int, List<Border>> _keyBorders = new();

    public event Action<KeySlot>? KeyClicked;
    public event Action<KeySlot>? KeyRightClicked;

    /// <summary>直前の KeyRightClicked が、キーボード（Shift+F10・アプリケーションキー）で起きたか。メニューをキーの位置に開くために使う。</summary>
    public bool RightClickFromKeyboard { get; private set; }

    /// <summary>そのキーの面（キーボードで選ぶ要素）。</summary>
    public KeyFace? FaceFor(KeySlot slot) => _faces.TryGetValue(slot.Index, out var f) ? f : null;

    private readonly Dictionary<int, KeyFace> _faces = new();
    private int _tabStopSlot = -1; // キー図の中で、Tab で入るキー（直前に選んだキー。なければ最初のキー）

    public KeyboardCanvas()
    {
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.None); // 矢印は、下の PreviewKeyDown で空間上の最寄りへ
        Focusable = false;
        AddHandler(GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, e) =>
        {
            if (e.NewFocus is KeyFace f) SetTabStop(f.SlotIndex);
        }));
        AddHandler(KeyDownEvent, new KeyEventHandler(OnKeyDownInCanvas));
    }

    private void SetTabStop(int slotIndex)
    {
        _tabStopSlot = slotIndex;
        foreach (var (i, f) in _faces) KeyboardNavigation.SetIsTabStop(f, i == slotIndex);
    }

    public KeyboardLayout? Layout => _layout;

    // 色のモード（ライト／ダーク）で変わる（AppTheme.Palette）。
    public static Brush DefaultKeyBrush => Kasane.Views.AppTheme.Palette.KeyDefault;
    public static Brush DefaultBorderBrush => Kasane.Views.AppTheme.Palette.KeyBorder;

    /// <summary>レイアウトを差し替え、visualFor で各キーの見た目を決めて描き直す。</summary>
    public void Render(KeyboardLayout? layout, Func<KeySlot, KeyVisual> visualFor)
    {
        _layout = layout;
        Children.Clear();
        _keyBorders.Clear();
        _faces.Clear();
        if (layout == null) { Width = 0; Height = 0; return; }

        Width = layout.Width * Unit + Gap;
        Height = layout.Height * Unit + Gap;

        foreach (var slot in layout.Slots)
        {
            var visual = visualFor(slot);
            var borders = new List<Border>();

            if (slot.W2 != null)
            {
                // 2つ目の矩形（テキスト無し）を先に描き、主矩形を上に重ねる。
                var second = MakeRect(slot, slot.X + slot.X2!.Value, slot.Y + slot.Y2!.Value, slot.W2.Value, slot.H2!.Value, visual, isMain: false);
                borders.Add(second);
            }
            var main = MakeRect(slot, slot.X, slot.Y, slot.W, slot.H, visual, isMain: true);
            main.Child = MakeContent(slot, visual);
            borders.Add(main);

            _keyBorders[slot.Index] = borders;
        }
        if (_faces.Count > 0) SetTabStop(_faces.ContainsKey(_tabStopSlot) ? _tabStopSlot : _faces.Keys.Min());
    }

    /// <summary>1キーだけ見た目を更新する（全体を描き直さない）。</summary>
    public void Update(KeySlot slot, KeyVisual visual)
    {
        if (!_keyBorders.TryGetValue(slot.Index, out var borders)) return;
        foreach (var b in borders)
        {
            b.Background = visual.Background;
            b.BorderBrush = visual.BorderBrush;
            b.BorderThickness = new Thickness(visual.BorderThickness);
            b.ToolTip = visual.ToolTip;
        }
        borders[^1].Child = MakeContent(slot, visual);
        if (_faces.TryGetValue(slot.Index, out var face)) ApplyAutomation(face, slot, visual);
    }

    // スクリーンリーダー用の名前・説明・状態。名前には現在の割り当てを含める。更新したら、変更を UIA へ知らせる。
    private static void ApplyAutomation(KeyFace face, KeySlot slot, KeyVisual visual)
    {
        string name = visual.SpokenName ?? slot.Description;
        System.Windows.Automation.AutomationProperties.SetName(face, name);
        System.Windows.Automation.AutomationProperties.SetHelpText(face, visual.HelpText ?? "");
        System.Windows.Automation.AutomationProperties.SetItemStatus(face, visual.ItemStatus ?? "");
        if (System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(face) is { } peer && System.Windows.Automation.Provider.AutomationInteropProvider.ClientsAreListening)
            peer.RaisePropertyChangedEvent(System.Windows.Automation.AutomationElement.NameProperty, "", name);
    }

    // ---- キーボード操作（矢印・Home/End・Enter・Space・Shift+F10・アプリケーションキー） ----

    private void OnKeyDownInCanvas(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is not KeyFace face || _layout == null) return;
        var slot = _layout.Slots.FirstOrDefault(x => x.Index == face.SlotIndex);
        if (slot == null) return;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)
        {
            case Key.Enter or Key.Space when !shift && !ctrl:
                KeyClicked?.Invoke(slot);
                break;
            case Key.Apps:
            case Key.F10 when shift:
                RightClickFromKeyboard = true;
                try { KeyRightClicked?.Invoke(slot); } finally { RightClickFromKeyboard = false; }
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when !shift && !ctrl:
                FocusNearest(slot, key);
                break;
            case Key.Home or Key.End:
                FocusRowEnd(slot, key == Key.End, ctrl);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void FocusNearest(KeySlot from, Key dir)
    {
        var c0 = Center(GetKeyBounds(from));
        KeySlot? best = null;
        double bestScore = double.MaxValue;
        foreach (var s in _layout!.Slots)
        {
            if (s.Index == from.Index || !_faces.ContainsKey(s.Index)) continue;
            var c = Center(GetKeyBounds(s));
            double dx = c.X - c0.X, dy = c.Y - c0.Y;
            double along = dir switch { Key.Right => dx, Key.Left => -dx, Key.Down => dy, _ => -dy };
            double across = dir is Key.Left or Key.Right ? Math.Abs(dy) : Math.Abs(dx);
            if (along <= Unit * 0.15) continue;          // 進行方向にあるキーだけ
            if (across > along * 2 + Unit) continue;     // 横にずれすぎたキーは、その方向のキーとしない
            double score = along + across * 2;           // 近く、まっすぐ先のキーを優先
            if (score < bestScore) { bestScore = score; best = s; }
        }
        if (best != null) FocusSlot(best);
    }

    private void FocusRowEnd(KeySlot from, bool end, bool wholeBoard)
    {
        var b0 = GetKeyBounds(from);
        double cy0 = b0.Top + b0.Height / 2;
        KeySlot? best = null;
        double bestX = end ? double.MinValue : double.MaxValue;
        foreach (var s in _layout!.Slots)
        {
            if (!_faces.ContainsKey(s.Index)) continue;
            var b = GetKeyBounds(s);
            if (!wholeBoard && Math.Abs(b.Top + b.Height / 2 - cy0) > b0.Height / 2) continue; // 同じ行
            double x = b.Left + b.Width / 2;
            double y = b.Top + b.Height / 2;
            // Ctrl+Home / Ctrl+End は、キー図の最初・最後（上の行から、左から右）。
            double key = wholeBoard ? y * 10000 + x : x;
            if (end ? key > bestX : key < bestX) { bestX = key; best = s; }
        }
        if (best != null) FocusSlot(best);
    }

    private static Point Center(Rect r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);

    /// <summary>そのキーへフォーカスを移す（キー図がスクロール領域の中なら、見える位置までスクロールする）。</summary>
    public void FocusSlot(KeySlot slot)
    {
        if (!_faces.TryGetValue(slot.Index, out var f)) return;
        f.Focus();
        f.BringIntoView();
    }

    /// <summary>キー（回転していれば回転後）を囲む、軸に平行な矩形（キャンバス座標）。</summary>
    public Rect GetKeyBounds(KeySlot slot)
    {
        var b = slot.Bounds;
        return new(b.MinX * Unit + Gap, b.MinY * Unit + Gap, (b.MaxX - b.MinX) * Unit - Gap, (b.MaxY - b.MinY) * Unit - Gap);
    }

    private Border MakeRect(KeySlot slot, double x, double y, double w, double h, KeyVisual visual, bool isMain)
    {
        // 主矩形はUI Automationから操作できるようにする（AutomationId "Key_<スロット番号>"、Invokeでクリックと同じ）。
        // 2つ目の矩形（ISO Enter等）は見た目だけなので、普通のBorderのまま。
        Border b = isMain ? new KeyFace(() => KeyClicked?.Invoke(slot)) { SlotIndex = slot.Index } : new Border();
        if (b is KeyFace kf)
        {
            System.Windows.Automation.AutomationProperties.SetAutomationId(b, $"Key_{slot.Index}");
            ApplyAutomation(kf, slot, visual);
            _faces[slot.Index] = kf;
            // クリックでもフォーカスを移す（次に矢印を押すと、そのキーから動く）
            kf.MouseLeftButtonDown += (_, _) => kf.Focus();
        }
        b.Width = Math.Max(10, w * Unit - Gap);
        b.Height = Math.Max(10, h * Unit - Gap);
        b.Background = visual.Background;
        b.BorderBrush = visual.BorderBrush;
        b.BorderThickness = new Thickness(visual.BorderThickness);
        b.CornerRadius = new CornerRadius(4);
        b.ToolTip = visual.ToolTip;
        b.Cursor = Cursors.Hand;
        SetLeft(b, x * Unit + Gap);
        SetTop(b, y * Unit + Gap);
        // 回転は、回転の中心（レイアウト座標）をこの矩形の座標に直して掛ける。ヒットテストも回転に従う。
        if (slot.Angle != 0)
            b.RenderTransform = new RotateTransform(slot.Angle, (slot.OriginX - x) * Unit, (slot.OriginY - y) * Unit);
        b.MouseLeftButtonUp += (_, e) => { KeyClicked?.Invoke(slot); e.Handled = true; };
        b.MouseRightButtonUp += (_, e) => { KeyRightClicked?.Invoke(slot); e.Handled = true; };
        Children.Add(b);
        return b;
    }

    // 日本語フォントだけだと「\」が「¥」の字形で描かれ、KC_BSLASHとKC_JYENが見分けられなくなるため、
    // 英数字はSegoe UIで描き、日本語だけYu Gothic UIへフォールバックさせる。
    private static readonly FontFamily KeyFont = new("Segoe UI, Yu Gothic UI");

    private static UIElement MakeContent(KeySlot slot, KeyVisual visual)
    {
        var grid = new Grid();
        grid.Children.Add(new TextBlock
        {
            Text = slot.PrintedLabel,
            FontFamily = KeyFont,
            FontSize = 10,
            Foreground = Kasane.Views.AppTheme.Palette.KeyLabelText,
            Margin = new Thickness(3, 1, 3, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        grid.Children.Add(new TextBlock
        {
            Text = visual.MainText,
            FontFamily = KeyFont,
            FontSize = visual.MainText.Length > 6 ? 10 : 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = visual.MainForeground ?? Kasane.Views.AppTheme.Palette.KeyText,
            Margin = new Thickness(2, 10, 2, 2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
        });
        if (!string.IsNullOrEmpty(visual.Marks))
        {
            grid.Children.Add(new Border
            {
                Background = MarkBrush,
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(2, 0, 2, 0),
                Margin = new Thickness(0, 0, 2, 2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false, // クリック・ツールチップは、キーの面が受ける
                Child = new TextBlock
                {
                    Text = visual.Marks,
                    FontFamily = KeyFont,
                    FontSize = 9,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                },
            });
        }
        return grid;
    }

    internal static readonly Brush MarkBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0x45, 0x00));
}
