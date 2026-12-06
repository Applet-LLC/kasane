using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// 色のモード（ライト／ダーク。<see cref="ColorMode"/>。設定の「全般」タブ。tray.json の ColorMode。既定はライト。2026-10-21）。
/// ライトは、以前の見た目のまま（何も足さない）。ダークは、<c>Themes/Dark.xaml</c>（コントロールの見た目と色）を
/// <see cref="Application.Resources"/> に足し、ウィンドウの背景・文字色とタイトルバー（Windows の機能）を暗くする。
/// コードで直接決めている色（キーの色など）は、<see cref="Palette"/> からモードに合わせて取る。
/// モードを変えたら <see cref="Changed"/> が起こる（キー図など、描き直しが要る画面が購読する）。
/// 開いている画面は、リソースを参照している部分（コントロールの色）がすぐ変わる。コードで色を決めた部分は、描き直したときに変わる。
/// </summary>
public static class AppTheme
{
    /// <summary>モードごとの、コードで決める色。ライトは、これまで直接書いていた値と同じ。</summary>
    public sealed class PaletteSet
    {
        public required Brush KeyDefault { get; init; }
        public required Brush KeyBorder { get; init; }
        public required Brush KeyText { get; init; }
        public required Brush KeyChanged { get; init; }
        public required Brush KeyAction { get; init; }
        public required Brush KeyTransparent { get; init; }
        public required Brush KeyTransparentText { get; init; }
        public required Brush KeyMeasuredBorder { get; init; }
        public required Brush KeyUnknownBorder { get; init; }
        public required Brush KeySelected { get; init; }
        public required Brush KeySelectedBorder { get; init; }
        public required Brush KeyDisabledText { get; init; }
        /// <summary>キーの面に印字する刻印の文字（どのキーの背景色の上でも 4.5:1 以上）。</summary>
        public required Brush KeyLabelText { get; init; }
        public required Brush ReportBackground { get; init; }
        public required Brush StrongText { get; init; }
        public required Brush SubText { get; init; }
        public required Brush OkText { get; init; }
        // 状態の色（2026-11-08、UI の見直し）。検証・ステータス・状態の印で、情報・注意・エラーを見分ける。ダークでも読めるよう、モードごとに決める。
        public required Brush InfoText { get; init; }
        public required Brush WarnText { get; init; }
        public required Brush ErrorText { get; init; }
        public required Brush CheckFaceOff { get; init; }
        public required Brush CheckFaceOn { get; init; }
        public required Brush CalibCurrent { get; init; }
        public required Brush CalibDone { get; init; }
        public required Brush CalibTarget { get; init; }
        public required Brush CalibDown { get; init; }
        public required Brush KleConfirmed { get; init; }
        public required Brush KleInferred { get; init; }
        public required Brush KleUnknown { get; init; }
    }

    private static SolidColorBrush Rgb(int rgb)
    {
        var b = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        b.Freeze();
        return b;
    }

    private static readonly PaletteSet LightPalette = new()
    {
        KeyDefault = Rgb(0xF4F4F4), KeyBorder = Rgb(0x767676), KeyText = Brushes.Black,
        KeyChanged = Rgb(0xCFE8FF), KeyAction = Rgb(0xD6F5D6), KeyTransparent = Rgb(0xFBFBFB), KeyTransparentText = Rgb(0x6B6B6B),
        KeyMeasuredBorder = Rgb(0xA85A00), KeyUnknownBorder = Rgb(0xC01818), KeySelected = Rgb(0xBFDBFF), KeySelectedBorder = Rgb(0x2B5F8F),
        KeyLabelText = Rgb(0x595959), KeyDisabledText = Rgb(0x626262), // 無効・透過のキーの文字も、4.5:1 以上（薄くするのは、色でなく、枠の破線と「無効」「透過」の語で示す）
        ReportBackground = Rgb(0xF7F7F7), StrongText = Brushes.Black, SubText = Rgb(0x595959), OkText = Brushes.DarkGreen,
        InfoText = Rgb(0x2F6FB3), WarnText = Rgb(0xA65400), ErrorText = Rgb(0xB22222), // ErrorText はこれまでの Firebrick と同じ
        CheckFaceOff = Brushes.WhiteSmoke, CheckFaceOn = Brushes.LightGreen,
        CalibCurrent = Rgb(0xFFE066), CalibDone = Rgb(0xC8EEC8), CalibTarget = Rgb(0xFFFFFF), CalibDown = Rgb(0xFF9F43),
        KleConfirmed = Rgb(0xD5EED5), KleInferred = Rgb(0xFFF1B8), KleUnknown = Rgb(0xF6C9C9),
    };

    private static readonly PaletteSet DarkPalette = new()
    {
        KeyDefault = Rgb(0x3A3D41), KeyBorder = Rgb(0x9A9DA4), KeyText = Rgb(0xEAEAEA),
        KeyChanged = Rgb(0x1F4E79), KeyAction = Rgb(0x2A5A33), KeyTransparent = Rgb(0x2B2D30), KeyTransparentText = Rgb(0xB0B4BB),
        KeyMeasuredBorder = Rgb(0xF08C00), KeyUnknownBorder = Rgb(0xFF7070), KeySelected = Rgb(0x2D5F9A), KeySelectedBorder = Rgb(0xBBD6F7),
        KeyLabelText = Rgb(0xE0E3E8), KeyDisabledText = Rgb(0xD0D3D8),
        ReportBackground = Rgb(0x26282B), StrongText = Rgb(0xF0F0F0), SubText = Rgb(0xA3A7AE), OkText = Rgb(0x7FD38A),
        InfoText = Rgb(0x79B8FF), WarnText = Rgb(0xF0B050), ErrorText = Rgb(0xFF7B72),
        CheckFaceOff = Rgb(0x3A3D41), CheckFaceOn = Rgb(0x2F6B3A),
        CalibCurrent = Rgb(0x7A5F00), CalibDone = Rgb(0x2F5B35), CalibTarget = Rgb(0x2B2D30), CalibDown = Rgb(0x9A4A0A),
        KleConfirmed = Rgb(0x2F5B35), KleInferred = Rgb(0x6B5A12), KleUnknown = Rgb(0x6B2B2B),
    };

    // 高コントラスト（Windows の「コントラストテーマ」）のとき。色は、システムの色（SystemColors）だけを使う（2026-12-06）。
    private static PaletteSet BuildHighContrastPalette()
    {
        Brush text = SystemColors.WindowTextBrush, back = SystemColors.WindowBrush;
        return new PaletteSet
        {
            KeyDefault = back, KeyBorder = text, KeyText = text,
            KeyChanged = back, KeyAction = back, KeyTransparent = back, KeyTransparentText = SystemColors.GrayTextBrush,
            KeyMeasuredBorder = SystemColors.HotTrackBrush, KeyUnknownBorder = text, KeySelected = SystemColors.HighlightBrush, KeySelectedBorder = SystemColors.HighlightTextBrush,
            KeyDisabledText = SystemColors.GrayTextBrush, KeyLabelText = text,
            ReportBackground = back, StrongText = text, SubText = text, OkText = text,
            InfoText = text, WarnText = text, ErrorText = text,
            CheckFaceOff = back, CheckFaceOn = SystemColors.HighlightBrush,
            CalibCurrent = SystemColors.HighlightBrush, CalibDone = back, CalibTarget = back, CalibDown = SystemColors.HotTrackBrush,
            KleConfirmed = back, KleInferred = back, KleUnknown = back,
        };
    }

    private static PaletteSet? _highContrastPalette;
    private static ResourceDictionary? _darkDictionary;
    private static bool _initialized;

    /// <summary>今のモード（設定で選んだもの）。</summary>
    public static ColorMode Mode { get; private set; } = ColorMode.Light;

    /// <summary>Windows の高コントラストがオンか。オンの間は、ライト・ダークの設定にかかわらず、システムの色を使う。</summary>
    public static bool IsHighContrast => SystemParameters.HighContrast;

    /// <summary>ダークの見た目を実際に使うか（ダークの設定で、高コントラストがオフ）。</summary>
    public static bool IsDarkApplied => Mode == ColorMode.Dark && !IsHighContrast;

    /// <summary>コードで決める色（今の見た目のもの）。高コントラストのときは、システムの色。</summary>
    public static PaletteSet Palette => IsHighContrast ? (_highContrastPalette ??= BuildHighContrastPalette()) : Mode == ColorMode.Dark ? DarkPalette : LightPalette;

    /// <summary>モードが変わった（<see cref="Apply"/>）。</summary>
    public static event Action? Changed;

    private static ResourceDictionary? _implicitDictionary;
    private static bool _kasaneMetrics = true;

    /// <summary>
    /// 起動時に1回（最初の画面を作る前に）。モード（<see cref="ColorModeStore.Read"/>）を適用し、これから開く画面にも反映するよう登録する。
    /// kasane・ライセンス管理が共有する。<paramref name="kasaneMetrics"/>: kasane のボタン・コンボボックスの余白・高さ（App の Base.xaml と同じ）を、
    /// ダークでも保つ（ライセンス管理は、寸法を変えない）。
    /// </summary>
    public static void Initialize(ColorMode mode, bool kasaneMetrics = true)
    {
        if (_initialized) return;
        _initialized = true;
        _kasaneMetrics = kasaneMetrics;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => { StyleWindow((Window)s); A11yDefaults((Window)s); }));
        Apply(mode);
        // 高コントラストのオン・オフ、コントラストテーマの切り替えで、見た目を作り直す。
        SystemParameters.StaticPropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SystemParameters.HighContrast) or null or "")
                Application.Current?.Dispatcher.BeginInvoke(new Action(() => { _highContrastPalette = null; Apply(Mode, force: true); }));
        };
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is Microsoft.Win32.UserPreferenceCategory.Color or Microsoft.Win32.UserPreferenceCategory.Accessibility)
                Application.Current?.Dispatcher.BeginInvoke(new Action(() => { _highContrastPalette = null; Apply(Mode, force: true); }));
        };
    }

    // ダークのボタン・コンボボックスの暗黙のスタイル（Dark.xaml のキー付きスタイルに、寸法を足したもの）。
    private static ResourceDictionary BuildImplicitStyles()
    {
        var button = new Style(typeof(Button), (Style)_darkDictionary!["Theme.Button"]);
        var combo = new Style(typeof(ComboBox), (Style)_darkDictionary["Theme.ComboBox"]);
        if (_kasaneMetrics)
        {
            button.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 3, 10, 3)));
            button.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(2)));
            button.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 26.0));
            button.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            button.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            combo.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(2)));
            combo.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 26.0));
            combo.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            combo.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        }
        var d = new ResourceDictionary();
        d[typeof(Button)] = button;
        d[typeof(ComboBox)] = combo;
        return d;
    }

    /// <summary>モードを切り替える。同じモードなら何もしない。</summary>
    public static void Apply(ColorMode mode) => Apply(mode, force: false);

    private static bool _lastDarkApplied;

    private static void Apply(ColorMode mode, bool force)
    {
        var app = Application.Current;
        if (app == null) { Mode = mode; return; }
        Mode = mode;
        bool dark = IsDarkApplied;
        bool changed = force || dark != _lastDarkApplied || (dark && _darkDictionary == null);
        _lastDarkApplied = dark;

        var merged = app.Resources.MergedDictionaries;
        if (dark)
        {
            _darkDictionary ??= new ResourceDictionary { Source = new Uri("pack://application:,,,/Themes/Dark.xaml", UriKind.Absolute) };
            _implicitDictionary ??= BuildImplicitStyles();
            if (!merged.Contains(_darkDictionary)) merged.Add(_darkDictionary);
            if (!merged.Contains(_implicitDictionary)) merged.Add(_implicitDictionary); // 暗黙のスタイルは、キー付きのあとに
        }
        else if (_darkDictionary != null)
        {
            if (_implicitDictionary != null) merged.Remove(_implicitDictionary);
            merged.Remove(_darkDictionary);
        }

        foreach (Window w in app.Windows) StyleWindow(w);
        if (changed) Changed?.Invoke();
    }

    // 画面を開いたときの、アクセシビリティの既定の処理（2026-12-06、アクセシビリティ計画 1-4a）。
    //  - 初期フォーカス: 画面の側で何もフォーカスしていなければ、最初の入力欄（Tab 順の先頭）へ置く。画面の側の指定があれば、それを優先する。
    //  - デバッグビルドだけ: Esc で閉じられない画面（IsCancel のボタンがない）と、名前のない入力欄を、Debug 出力に警告する。
    private static void A11yDefaults(Window w)
    {
        w.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!w.IsLoaded) return;
            var focused = FocusManager.GetFocusedElement(w);
            if ((focused == null || ReferenceEquals(focused, w)) && !w.IsKeyboardFocusWithin)
                w.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
#if DEBUG
            WarnMissingNames(w);
#endif
        }), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

#if DEBUG
    private static void WarnMissingNames(Window w)
    {
        if (w is not { } || w.GetType().Name == "MainWindow") return;
        if (w.Owner != null && !HasCancel(w)) System.Diagnostics.Debug.WriteLine($"[a11y] {w.GetType().Name}: IsCancel のボタンがありません（Esc で閉じられない）");
        void Walk(DependencyObject d)
        {
            if (d is TextBox or ComboBox or CheckBox or ListBox && d is FrameworkElement fe && fe.IsVisible &&
                string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(d)) &&
                System.Windows.Automation.AutomationProperties.GetLabeledBy(d) == null &&
                !(d is CheckBox cb && cb.Content != null) && !(d is ComboBox && IsInside<TextBox>(d)) && !IsPartOfTemplate(d))
                System.Diagnostics.Debug.WriteLine($"[a11y] {w.GetType().Name}: 名前のない入力欄 {d.GetType().Name} '{(d as FrameworkElement)?.Name}'");
            foreach (var child in LogicalTreeHelper.GetChildren(d)) if (child is DependencyObject cd) Walk(cd);
        }
        Walk(w);
    }

    private static bool HasCancel(DependencyObject d)
    {
        if (d is Button { IsCancel: true }) return true;
        foreach (var child in LogicalTreeHelper.GetChildren(d)) if (child is DependencyObject cd && HasCancel(cd)) return true;
        return false;
    }

    private static bool IsInside<T>(DependencyObject d) where T : DependencyObject
    {
        for (DependencyObject? p = LogicalTreeHelper.GetParent(d); p != null; p = LogicalTreeHelper.GetParent(p)) if (p is T) return true;
        return false;
    }

    private static bool IsPartOfTemplate(DependencyObject d) => d is FrameworkElement { TemplatedParent: not null };
#endif

    // ウィンドウの背景・文字色（明示していないもの）と、タイトルバー。ダークのときだけ変える。ライトは、元の既定に戻す。
    private static void StyleWindow(Window w)
    {
        // 画面（作業領域）より大きい窓は、収まる大きさにする（小さい画面・大きい倍率で、ボタンが画面の外に出ないように）。
        var work = SystemParameters.WorkArea;
        if (!double.IsNaN(w.Width) && w.Width > work.Width) w.Width = work.Width;
        if (!double.IsNaN(w.Height) && w.Height > work.Height) w.Height = work.Height;

        if (IsDarkApplied)
        {
            w.SetResourceReference(Control.BackgroundProperty, "Theme.WindowBackground");
            w.SetResourceReference(Control.ForegroundProperty, "Theme.Text");
        }
        else
        {
            w.ClearValue(Control.BackgroundProperty);
            w.ClearValue(Control.ForegroundProperty);
        }
        SetDarkTitleBar(w, IsDarkApplied);
    }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    // タイトルバーを暗く（Windows 10 20H1 以降・11。対応していなければ何も起きない）。
    private static void SetDarkTitleBar(Window w, bool dark)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(w).EnsureHandle();
            int value = dark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref value, sizeof(int));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            // タイトルバーが暗くならないだけ
        }
    }
}
