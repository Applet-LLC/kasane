using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;

namespace Kasane.Views;

/// <summary>通知の種類。読み上げの優先度が変わる（エラー・注意は、いま読んでいる内容を遮らずに必ず読む。情報は、最新のものだけ読む）。</summary>
public enum A11yKind { Info, Warn, Error }

/// <summary>
/// アクセシビリティの共通の道具（2026-12-06）。kasane・ライセンス管理が共有する（ライセンス管理へは、AppTheme.cs と同じくリンク）。
/// 状態の変化（ステータス・検証エラー・計測の結果）を、スクリーンリーダーへ知らせる。コントラスト比の計算も持つ（Palette のテストが使う）。
/// </summary>
public static class A11y
{
    /// <summary>
    /// 文言を、スクリーンリーダーへ通知する（UIA の Notification イベント）。画面には何も出さない。
    /// <paramref name="element"/> は、画面に表示中の要素（ウィンドウでもよい）。Peer がまだ無ければ作る。
    /// </summary>
    public static void Announce(UIElement? element, string message, A11yKind kind = A11yKind.Info)
    {
        if (element == null || string.IsNullOrWhiteSpace(message)) return;
        // Peer を作るのは、スクリーンリーダーなどの UIA クライアントが動いているときだけでよい（無駄を避ける）。
        if (!AutomationInteropProvider.ClientsAreListening) return;
        var peer = UIElementAutomationPeer.FromElement(element) ?? UIElementAutomationPeer.CreatePeerForElement(element);
        if (peer == null) return;
        var processing = kind == A11yKind.Info ? AutomationNotificationProcessing.MostRecent : AutomationNotificationProcessing.ImportantAll;
        var type = kind == A11yKind.Info ? AutomationNotificationKind.ActionCompleted : AutomationNotificationKind.Other;
        peer.RaiseNotificationEvent(type, processing, message, "kasane.announce");
    }

    /// <summary>
    /// 文字欄を、表示が変わると読み上げられる領域（LiveRegion）にする。<paramref name="assertive"/>: 検証エラーなど、すぐ読むもの。
    /// 文字が変わったとき、LiveRegionChanged を起こすのは <see cref="NotifyChanged"/>。
    /// </summary>
    public static void SetLive(TextBlock text, bool assertive = false)
    {
        AutomationProperties.SetLiveSetting(text, assertive ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
    }

    /// <summary>LiveRegion の中身を変えたあとに呼ぶ（文字を入れ替えたことを、UIA クライアントへ知らせる）。</summary>
    public static void NotifyChanged(UIElement element)
    {
        if (!AutomationInteropProvider.ClientsAreListening) return;
        UIElementAutomationPeer.FromElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>装飾の記号（⚠✖✓ℹ やロゴ）を、スクリーンリーダーの読み上げ対象から外す（IsOffscreen 扱い）。意味は、隣の本文の名前に含める。</summary>
    public static void SetDecorative(UIElement element)
    {
        AutomationProperties.SetIsOffscreenBehavior(element, IsOffscreenBehavior.Offscreen);
    }

    /// <summary>
    /// 入力欄に、ラベルの文字を名前として結ぶ（2026-12-06、アクセシビリティ計画 1-4a）。<c>Name=</c> は AutomationId にしかならず、
    /// スクリーンリーダーには「名前のない編集」と読まれるので、ラベルを <c>LabeledBy</c> で結ぶ。
    /// <paramref name="input"/> が入れ物（ボタンを並べた行など）のときは、中の入力欄（TextBox・ComboBox・CheckBox・ListBox）に結び、
    /// 「×」など、名前が決まっていて用途が欄ごとに変わるボタン（<see cref="FieldActionType"/> の印つき）には、「ラベル: 名前」にする。
    /// </summary>
    /// <summary>欄の横の操作ボタン（「×」）に付ける印。<see cref="BindLabel"/> が、欄のラベルを名前に足す。</summary>
    public const string FieldActionType = "field-action";

    public static void BindLabel(TextBlock label, DependencyObject input)
    {
        string text = label.Text.Trim().TrimEnd(':', '：');
        void One(DependencyObject d)
        {
            switch (d)
            {
                case Button b:
                    // 「×」のように、文字だけでは用途の分からないボタン（FieldActionType の印があるもの）に、どの欄のものかを足す。
                    // 中身が後で変わるボタン（「押して入力」）は、中身から名前が決まるので、ここでは触らない。
                    if (AutomationProperties.GetItemType(b) == FieldActionType && text.Length > 0)
                    {
                        AutomationProperties.SetName(b, $"{text}: {AutomationProperties.GetName(b)}");
                        AutomationProperties.SetItemType(b, "");
                    }
                    break;
                case TextBox or ComboBox or CheckBox or RadioButton or ListBox or ListView or DataGrid or PasswordBox:
                    if (AutomationProperties.GetLabeledBy(d) == null) AutomationProperties.SetLabeledBy(d, label);
                    break;
                default:
                    foreach (var child in LogicalTreeHelper.GetChildren(d))
                        if (child is DependencyObject cd) One(cd);
                    break;
            }
        }
        One(input);
    }

    // ---- コントラスト比（WCAG 2.x の相対輝度） ----

    /// <summary>色の相対輝度（0〜1）。</summary>
    public static double RelativeLuminance(Color c)
    {
        static double Lin(byte v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    /// <summary>2色のコントラスト比（1〜21）。本文は 4.5 以上、境界・アイコンは 3 以上が目安（WCAG 2.2 AA）。</summary>
    public static double ContrastRatio(Color a, Color b)
    {
        double la = RelativeLuminance(a), lb = RelativeLuminance(b);
        double hi = Math.Max(la, lb), lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }
}
