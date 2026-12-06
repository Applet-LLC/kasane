using System.Windows;
using System.Windows.Controls;

namespace Kasane.Views;

/// <summary>
/// 独立したバージョン情報（2026-12-06、アクセシビリティ計画 1-4g）。メイン画面の「バージョン情報…」から開く。
/// 設定画面の中のタブだと、Enter（OK）で全タブの検証が走るので、閉じるだけのボタンを持つ別の画面にした。Enter も Esc も閉じる。
/// </summary>
public sealed class AboutWindow : Window
{
    public AboutWindow()
    {
        Title = Model.Loc.T($"{Model.AppInfo.DisplayName} のバージョン情報", $"About {Model.AppInfo.DisplayName}");
        MinWidth = 520;
        SizeToContent = SizeToContent.WidthAndHeight;
        MaxWidth = 760;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var close = new Button { Name = "AboutCloseButton", Content = Model.Loc.T("閉じる", "Close"), MinWidth = 90, IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        close.Click += (_, _) => Close();
        var root = new StackPanel { Margin = new Thickness(14) };
        root.Children.Add(AboutPanel.Build(this));
        root.Children.Add(close);
        Content = root;
        HelpButton.AttachF1(this, Model.HelpTopics.SettingsAbout);
        Loaded += (_, _) => close.Focus(); // 最初に、名前の欄を選択状態にしない
    }
}
