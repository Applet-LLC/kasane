using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// バージョン情報の中身（2026-12-06、アクセシビリティ計画 1-4g）。設定画面の「バージョン情報」タブと、独立した <see cref="AboutWindow"/> が共有する。
/// 名前・バージョン・ビルド日時は、選んでコピーできる読み取り専用の欄（Tab で届き、フォーカスで枠が出る）。「バージョン情報をコピー」で、まとめてクリップボードへ。
/// </summary>
internal static class AboutPanel
{
    public static UIElement Build(Window owner)
    {
        var panel = new StackPanel { Margin = new Thickness(8, 8, 0, 0) };
        panel.Children.Add(Field("AboutName", Loc.T("名前", "Name"), AppInfo.DisplayName, 26, FontWeights.Bold, new Thickness(0)));
        // エディタ・トレイ・ドライバのバージョン。どちらから開いても、3 つとも出す（自分自身はビルド日時まで、ほかはファイルの更新日時）。
        foreach (var c in ComponentVersions.All(AppComponent.Editor))
        {
            string id = "About" + c.Component;
            var heading = new TextBlock { Text = c.Title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) };
            A11y.SetDecorative(heading); // 次の欄の名前と同じなので、重ねて読ませない
            panel.Children.Add(heading);
            panel.Children.Add(Field(id, c.Title, c.Summary, 13, FontWeights.Normal, new Thickness(0, 2, 0, 0)));
            if (c.Path != null)
            {
                var path = Field(id + "Path", Loc.T($"{c.Title}の場所", $"{c.Title} location"), c.Path, 12, FontWeights.Normal, new Thickness(0, 2, 0, 0));
                path.Foreground = AppTheme.Palette.SubText;
                panel.Children.Add(path);
            }
        }

        var copyStatus = new TextBlock { Name = "AboutCopyStatus", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var copy = new Button
        {
            Name = "AboutCopyButton", Content = AccessKeys.Label(Loc.T("バージョン情報をコピー", "Copy version info"), 'C'),
            Padding = new Thickness(8, 2, 8, 2), ToolTip = Loc.T("エディタ・トレイ・ドライバのバージョンと場所を、クリップボードへ入れます", "Puts the versions and locations of the editor, tray, and driver on the clipboard"),
        };
        copy.Click += (_, _) =>
        {
            string text = ComponentVersions.CopyText(AppComponent.Editor);
            string? error = Kasane.Interop.ClipboardText.Set(text, new System.Windows.Interop.WindowInteropHelper(owner).Handle);
            StatusStyle.ShowMessage(null, copyStatus, error == null ? StatusKind.Ok : StatusKind.Error,
                error == null ? Loc.T("コピーしました。", "Copied.") : Loc.T($"コピーできませんでした: {error}", $"Couldn't copy: {error}"));
        };
        var copyRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        copyRow.Children.Add(copy);
        copyRow.Children.Add(copyStatus);
        panel.Children.Add(copyRow);

        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(AppInfo.Website)) { NavigateUri = new Uri(AppInfo.Website) };
        link.RequestNavigate += (_, e) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { /* ブラウザーを起動できない */ }
            e.Handled = true;
        };
        panel.Children.Add(new TextBlock(link) { Name = "AboutWebsite", Margin = new Thickness(0, 14, 0, 0) });
        panel.Children.Add(new TextBlock { Name = "AboutCopyright", Text = AppInfo.Copyright, Foreground = AppTheme.Palette.SubText, Margin = new Thickness(0, 4, 0, 0) });

        // 使用許諾とサードパーティノーティス（ヘルプの 19・20 章）。
        var docs = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        docs.Children.Add(DocButton("AboutTermsButton", Loc.T("使用許諾(_T)", "_Terms of Use"), HelpTopics.Terms, owner));
        docs.Children.Add(DocButton("AboutThirdPartyButton", Loc.T("サードパーティノーティス(_N)", "Third-party _notices"), HelpTopics.ThirdParty, owner));
        panel.Children.Add(docs);

        // 今のライセンスの版（ライセンス管理サービスに聞く。待つ間は「確認中」）と、License Manager を開くボタン。
        var license = new TextBlock { Name = "AboutLicense", Text = Loc.T("ライセンス: 確認中...", "License: checking..."), Margin = new Thickness(0, 14, 0, 0), TextWrapping = TextWrapping.Wrap };
        A11y.SetLive(license);
        panel.Children.Add(license);
        LicenseEditionInfo.DescribeAsync().ContinueWith(t => { license.Text = t.Result; A11y.Announce(license, t.Result); },
            CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.FromCurrentSynchronizationContext());
        if (LicenseEditionInfo.FindLicenseManager() is { } licenseManager)
        {
            var open = new Button { Name = "AboutOpenLicenseManager", Content = Loc.T("License Manager を開く", "Open License Manager"),
                                    HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(8, 2, 8, 2) };
            open.Click += (_, _) =>
            {
                if (LicenseEditionInfo.OpenLicenseManager(licenseManager) is { } error)
                    MessageBox.Show(owner, error, Loc.T("License Manager を開けません", "Cannot open License Manager"), MessageBoxButton.OK, MessageBoxImage.Warning);
            };
            panel.Children.Add(open);
        }

        var logo = new Image
        {
            Name = "AboutLogo", Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Resources/about.png")),
            Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0),
        };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(logo, System.Windows.Media.BitmapScalingMode.HighQuality);
        A11y.SetDecorative(logo); // 飾りの絵。スクリーンリーダーには読ませない
        var grid = new Grid();
        grid.Children.Add(panel);
        grid.Children.Add(logo);
        return grid;
    }

    private static Button DocButton(string name, string label, string topic, Window owner)
    {
        string plain = label.Replace("_", "");
        var b = new Button { Name = name, Content = label, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 8, 4) };
        System.Windows.Automation.AutomationProperties.SetName(b, plain);
        b.Click += (_, _) => HelpButton.Open(owner, topic);
        return b;
    }

    // 選んでコピーできる読み取り専用の欄。枠は、フォーカスがあるときだけ出す。名前は「項目名」、値は文字そのもの。
    private static TextBox Field(string id, string name, string text, double size, FontWeight weight, Thickness margin)
    {
        var box = new TextBox
        {
            Name = id, Text = text, IsReadOnly = true, FontSize = size, FontWeight = weight, Margin = margin,
            Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Padding = new Thickness(1),
            TextWrapping = TextWrapping.Wrap,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        box.GotKeyboardFocus += (_, _) => box.BorderBrush = AppTheme.Palette.KeySelectedBorder;
        box.LostKeyboardFocus += (_, _) => box.BorderBrush = Brushes.Transparent;
        return box;
    }
}
