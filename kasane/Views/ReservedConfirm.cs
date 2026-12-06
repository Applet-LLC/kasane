using System.Windows;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>予約キーの警告ダイアログ（2026-12-06、アクセシビリティ計画 5b）。既定のボタンは「戻る」。</summary>
internal static class ReservedConfirm
{
    /// <summary>Critical の予約があれば、使えなくなる操作を並べて確かめる。続けてよければ true（予約が無い・Warn だけのときも true）。</summary>
    public static bool Ask(Window? owner, IEnumerable<ReservedShortcut> shortcuts, string what, string goLabel)
    {
        var critical = shortcuts.Where(s => s.Severity == ReservedSeverity.Critical).DistinctBy(s => s.Id).ToList();
        if (critical.Count == 0) return true;
        string list = ReservedShortcuts.Describe(critical);
        string message = Loc.T(
            $"{what}\n次の操作が、使えなくなります。\n{list}\n\n続けますか？",
            $"{what}\nThese operations will stop working:\n{list}\n\nContinue?");
        return ChoiceBox.Show(owner, message, Loc.T("予約されたキーの警告", "Reserved Key Warning"), StatusKind.Warn,
            goLabel, Loc.T("戻る", "Go back"), null, MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}
