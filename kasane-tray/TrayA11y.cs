using System.Windows.Forms.Automation;

namespace Kasane.Tray;

/// <summary>
/// トレイのアクセシビリティの道具（2026-12-06）。レイヤー切替・一時停止／再開・緊急解除などの状態の変化を、
/// スクリーンリーダーへ UIA の通知として知らせる（トレイアイコンの表示は、画面を見ない人には変化が伝わらないため）。
/// </summary>
internal static class TrayA11y
{
    /// <summary>
    /// 文言を通知する。<paramref name="owner"/> は、作成済みのコントロール（非表示のフォームでもよい）。
    /// <paramref name="important"/>: 緊急解除・一時停止など、必ず読ませるもの。
    /// </summary>
    public static void Announce(Control? owner, string message, bool important = false)
    {
        if (owner == null || owner.IsDisposed || !owner.IsHandleCreated || string.IsNullOrWhiteSpace(message)) return;
        try
        {
            owner.AccessibilityObject.RaiseAutomationNotification(
                AutomationNotificationKind.Other,
                important ? AutomationNotificationProcessing.ImportantAll : AutomationNotificationProcessing.MostRecent,
                message);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            // 通知できないだけ（機能には影響しない）
        }
    }
}
