using System.Windows;
using System.Windows.Input;
using Kasane.Model;

namespace Kasane.Views;

// メイン画面のキーボードショートカット（2026-12-06、アクセシビリティ計画 1-1b）。マウスを使わなくても、保存・適用・レイヤー切替・領域の移動ができる。
//   Ctrl+S          設定を保存する
//   Ctrl+Enter      キーボードに適用（ON）
//   Ctrl+PgUp/PgDn  前・次のレイヤー
//   F6 / Shift+F6   領域（キーボード・レイアウト／レイヤー／キー図／操作ボタン）を順に巡る
//   F1              ヘルプ
public partial class MainWindow
{
    private void MainWindow_ShortcutKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        if (alt) return;

        if (ctrl && e.Key is Key.OemPlus or Key.Add or Key.OemMinus or Key.Subtract or Key.D0 or Key.NumPad0)
        {
            e.Handled = true;
            UiScale.Adjust(e.Key is Key.OemPlus or Key.Add ? 1 : e.Key is Key.OemMinus or Key.Subtract ? -1 : 0);
        }
        else if (ctrl && !shift && e.Key == Key.S)
        {
            e.Handled = true;
            if (_project == null) return;
            if (SaveProject()) SetStatus(Loc.T("保存しました", "Saved"));
        }
        else if (ctrl && !shift && e.Key is Key.Enter)
        {
            e.Handled = true;
            if (BtnApply.IsEnabled) BtnApply_Click(BtnApply, new RoutedEventArgs());
        }
        else if (ctrl && !shift && e.Key is Key.PageUp or Key.PageDown)
        {
            if (_project == null || LstLayers.Items.Count == 0) return;
            e.Handled = true;
            int next = Math.Clamp(LstLayers.SelectedIndex + (e.Key == Key.PageDown ? 1 : -1), 0, LstLayers.Items.Count - 1);
            if (next != LstLayers.SelectedIndex) LstLayers.SelectedIndex = next;
            A11y.Announce(LstLayers, Loc.T($"レイヤー {next}", $"Layer {next}"));
        }
        else if (e.Key == Key.F6 && !ctrl)
        {
            e.Handled = true;
            CyclePane(shift ? -1 : 1);
        }
    }

    // キー図の拡大率を反映する（Windows の文字サイズ × 利用者の倍率）。Ctrl+マウスホイールでも変えられる。
    private void ApplyZoom(bool announce)
    {
        double z = UiScale.Zoom;
        KbdCanvas.LayoutTransform = Math.Abs(z - 1) < 0.001 ? System.Windows.Media.Transform.Identity : new System.Windows.Media.ScaleTransform(z, z);
        if (announce) A11y.Announce(this, Loc.T($"キーボード図の倍率 {UiScale.Percent}", $"Keyboard view zoom {UiScale.Percent}"));
    }

    private void MainWindow_ZoomWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        e.Handled = true;
        UiScale.Adjust(e.Delta > 0 ? 1 : -1);
    }

    // 領域の巡回。キー図は、直前に選んだキー（なければ最初のキー）へフォーカスする。
    private void CyclePane(int step)
    {
        var panes = new List<Action>
        {
            () => CmbDevice.Focus(),
            () => (LstLayers.SelectedItem is { } item && LstLayers.ItemContainerGenerator.ContainerFromItem(item) is UIElement c ? c : LstLayers).Focus(),
            () => FocusKeyboardCanvas(),
            () => BtnCalibrateAll.Focus(),
        };
        int current = 0;
        var focused = Keyboard.FocusedElement as DependencyObject;
        if (focused != null)
        {
            if (IsInside(focused, KbdCanvas)) current = 2;
            else if (IsInside(focused, LstLayers)) current = 1;
            else if (IsInside(focused, CmbDevice) || IsInside(focused, CmbLayout) || IsInside(focused, BtnRenameKeyboard) || IsInside(focused, BtnIdentify) || IsInside(focused, BtnRefreshDevices) || IsInside(focused, BtnAddKle)) current = 0;
            else current = 3;
        }
        int next = (current + step + panes.Count) % panes.Count;
        panes[next]();
        string name = next switch
        {
            0 => Loc.T("キーボードの選択", "Keyboard selection"),
            1 => Loc.T("レイヤー", "Layers"),
            2 => Loc.T("キーボード図", "Keyboard view"),
            _ => Loc.T("操作ボタン", "Action buttons"),
        };
        A11y.Announce(this, name);
    }

    private void FocusKeyboardCanvas()
    {
        var layout = KbdCanvas.Layout;
        if (layout == null || layout.Slots.Count == 0) return;
        // タブストップのキー（直前に選んだキー）を探して、そこへ。
        foreach (var slot in layout.Slots)
        {
            var face = KbdCanvas.FaceFor(slot);
            if (face != null && KeyboardNavigation.GetIsTabStop(face)) { KbdCanvas.FocusSlot(slot); return; }
        }
        KbdCanvas.FocusSlot(layout.Slots[0]);
    }

    private static bool IsInside(DependencyObject element, DependencyObject container)
    {
        for (DependencyObject? d = element; d != null; d = System.Windows.Media.VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d))
            if (ReferenceEquals(d, container)) return true;
        return false;
    }
}
