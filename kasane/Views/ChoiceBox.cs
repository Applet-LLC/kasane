using Kasane.Model;
using System.Windows;
using System.Windows.Controls;

namespace Kasane.Views;

/// <summary>
/// 選ぶ内容がボタンの名前で分かる確認ダイアログ（2026-12-06、アクセシビリティ計画 1-4f）。標準の MessageBox の「はい／いいえ／キャンセル」は、
/// 何をするボタンかを本文で長く説明しないと分からない。ここでは「保存して閉じる」「保存せずに閉じる」「戻る」のように、ボタンに内容を書く。
/// 戻り値は MessageBox と同じ（Yes / No / Cancel）なので、呼び出し側の分岐はそのまま使える。
/// Esc は、キャンセルのボタンがあればキャンセル、無ければ「いいえ」側のボタン。
/// </summary>
public sealed class ChoiceBox : Window
{
    private MessageBoxResult _result = MessageBoxResult.Cancel;

    /// <param name="yes">「はい」に当たるボタンの文字（必須）。</param>
    /// <param name="no">「いいえ」に当たるボタンの文字（無ければ出さない）。</param>
    /// <param name="cancel">キャンセルに当たるボタンの文字（無ければ出さない）。</param>
    /// <param name="defaultResult">Enter で押されるボタン（取り返しのつかない操作では、安全な方を選ぶ）。</param>
    public static MessageBoxResult Show(Window? owner, string message, string title, StatusKind kind, string yes, string? no, string? cancel,
                                        MessageBoxResult defaultResult = MessageBoxResult.Yes)
    {
        var box = new ChoiceBox(message, title, kind, yes, no, cancel, defaultResult);
        if (owner is { IsLoaded: true }) box.Owner = owner;
        else box.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        box.ShowDialog();
        return box._result;
    }

    /// <summary>取り返しのつかない操作の確認。「続ける」側の文字を渡す。Enter と Esc は「戻る」（続けるには、ボタンを選んで押す）。続けるなら true。</summary>
    public static bool Confirm(Window? owner, string message, string title, StatusKind kind, string goLabel) =>
        Show(owner, message, title, kind, goLabel, Loc.T("戻る", "Go back"), null, MessageBoxResult.No) == MessageBoxResult.Yes;

    private ChoiceBox(string message, string title, StatusKind kind, string yes, string? no, string? cancel, MessageBoxResult defaultResult)
    {
        Title = title;
        MinWidth = 380;
        MaxWidth = 640;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var icon = new TextBlock { Text = kind == StatusKind.Error ? "✖" : kind == StatusKind.Warn ? "⚠" : "?", FontSize = 24, Foreground = StatusStyle.Brush(kind), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        A11y.SetDecorative(icon);
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 520, VerticalAlignment = VerticalAlignment.Center };
        var body = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(icon, Dock.Left);
        body.Children.Add(icon);
        body.Children.Add(text);

        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        Button? defaultButton = null;
        void Add(string name, string label, MessageBoxResult result, bool isCancel)
        {
            var b = new Button { Name = name, Content = label, MinWidth = 90, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0), IsCancel = isCancel };
            b.Click += (_, _) => { _result = result; Close(); };
            if (result == defaultResult || defaultButton == null && result == MessageBoxResult.Yes) { defaultButton = b; }
            buttons.Children.Add(b);
        }
        Add("ChoiceYes", yes, MessageBoxResult.Yes, false);
        if (no != null) Add("ChoiceNo", no, MessageBoxResult.No, cancel == null);
        if (cancel != null) Add("ChoiceCancel", cancel, MessageBoxResult.Cancel, true);
        if (defaultButton != null) defaultButton.IsDefault = true;

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(body);
        root.Children.Add(buttons);
        Content = root;
        Loaded += (_, _) =>
        {
            defaultButton?.Focus();
            A11y.Announce(this, message);
        };
    }
}
