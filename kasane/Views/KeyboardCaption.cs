using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace Kasane.Views;

/// <summary>
/// キーボードの設定を直す画面のタイトルに、エディタで選んでいるキーボードの名前を付ける（「設定 - 55F70000 ThinkPad 内蔵キーボード」）。
/// エディタが隠れていても、どのキーボードを直しているか分かるようにするため（2026-12-16）。
/// 名前は、メイン画面が自分に <see cref="SetKeyboardName"/> で置き、子の画面は Owner をたどって受け継ぐ。
/// 付ける画面は <see cref="Targets"/> で決める。小さな確認・選択の画面と、キーボードに属さない画面には付けない。
/// </summary>
public static class KeyboardCaption
{
    public const string Separator = " - ";

    public static readonly DependencyProperty KeyboardNameProperty = DependencyProperty.RegisterAttached(
        "KeyboardName", typeof(string), typeof(KeyboardCaption), new PropertyMetadata(null));

    public static void SetKeyboardName(Window window, string? value) => window.SetValue(KeyboardNameProperty, value);
    public static string? GetKeyboardName(Window window) => (string?)window.GetValue(KeyboardNameProperty);

    // 画面ごとに、今タイトルに付けている部分（" - 名前"）。名前が変わったとき、古い部分を外すのに使う。
    private sealed class State { public string Suffix = ""; }
    private static readonly ConditionalWeakTable<Window, State> _states = new();
    private static bool _registered;

    /// <summary>アプリの起動時に 1 回呼ぶ。対象の画面が開いたとき（Loaded）に、名前を付ける。</summary>
    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
        {
            if (s is Window w && ReferenceEquals(e.OriginalSource, w) && Targets(w)) Attach(w);
        }));
    }

    /// <summary>名前を付ける画面: キーボードの設定を直す画面。</summary>
    private static bool Targets(Window w) => w is SettingsDialog or ImportExportWindow or ExternalImportWindow or ExternalExportWindow
        or NodokaImportWindow or KeyAssignDialog or IdListEditorWindow or KanaLayoutWindow or NicolaEditorWindow
        or AppRuleEditorWindow or HelperActionEditorWindow or RemapTextWindow or CalibrationWindow or KleImportWindow;

    /// <summary>Owner をたどって、最初に見つかった名前。</summary>
    private static string? FindName(Window w)
    {
        for (var o = w.Owner; o != null; o = o.Owner)
            if (GetKeyboardName(o) is { Length: > 0 } name) return name;
        return null;
    }

    private static void Attach(Window w)
    {
        if (_states.TryGetValue(w, out _)) { Refresh(w); return; } // Loaded は、2 回以上来ることがある
        var state = new State();
        _states.Add(w, state);
        SetKeyboardName(w, FindName(w));
        // 画面がタイトルを替えたとき（キャリブレーションのモードなど）も、名前を付け直す。
        var dpd = DependencyPropertyDescriptor.FromProperty(Window.TitleProperty, typeof(Window));
        EventHandler changed = (_, _) => Fix(w, state);
        dpd.AddValueChanged(w, changed);
        w.Closed += (_, _) => dpd.RemoveValueChanged(w, changed);
        Fix(w, state);
    }

    /// <summary>
    /// 名前を、Owner から取り直して付け直す。開いたままキーボードを切り替えられる画面（割り当ての一覧）が、内容を作り直したときに呼ぶ。
    /// </summary>
    public static void Refresh(Window w)
    {
        if (!_states.TryGetValue(w, out var state)) return;
        SetKeyboardName(w, FindName(w));
        Fix(w, state);
    }

    private static void Fix(Window w, State state)
    {
        string title = w.Title ?? "";
        if (state.Suffix.Length > 0 && title.EndsWith(state.Suffix, StringComparison.Ordinal))
            title = title[..^state.Suffix.Length];
        string? name = GetKeyboardName(w);
        state.Suffix = string.IsNullOrEmpty(name) ? "" : Separator + name;
        string next = title + state.Suffix;
        if (w.Title != next) w.Title = next; // ここで Title が変わると changed がもう一度来るが、そのときは同じ値になるので止まる
    }
}
