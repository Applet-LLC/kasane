using System.Windows;
using System.Windows.Input;

namespace Kasane.Views;

/// <summary>
/// Esc の長押しで計測を中止した直後の、Esc を無視する（2026-12-06、アクセシビリティ計画 1-4b）。
/// 中止のあとも、利用者は Esc を押し続けている。フックを外した途端に、リピートの Esc が画面に届いて「キャンセル」（IsCancel）が働き、
/// 画面ごと閉じてしまう。<see cref="Arm"/> したあと、Esc を離すまでは、画面への Esc を捨てる。
/// </summary>
public sealed class EscapeGuard
{
    private bool _armed;

    public EscapeGuard(Window window)
    {
        window.PreviewKeyDown += (_, e) => { if (_armed && e.Key == Key.Escape) e.Handled = true; };
        window.PreviewKeyUp += (_, e) => { if (e.Key == Key.Escape) _armed = false; };
    }

    public void Arm() => _armed = true;
}
