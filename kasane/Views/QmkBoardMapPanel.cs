using System.IO;
using System.Windows;
using System.Windows.Controls;
using Kasane.Export.Qmk;
using Kasane.Import.Qmk;
using Kasane.Interop;
using Kasane.Model;
using Microsoft.Win32;

namespace Kasane.Views;

/// <summary>
/// QMK の取り込み・書き出しの画面に入れる、「位置の対応」の選び方（<see cref="QmkBoardMap"/>）。
/// QMK の keymap は「LAYOUT の何番目のキーか」で並ぶので、位置と物理キーの対応が要る。選び方は 3 つ:
///  - このファイル自身のレイヤー 0（取り込みだけ）
///  - テンプレートの keymap.json（そのキーボードの既定のもの。QMK Configurator で落とせる）
///  - ブリッジ（QMK のデータを読む別プログラム kasane-qmk-bridge.exe。キーボード名から、位置と既定のキーマップを引く。docs/QMK-BRIDGE-PROTOCOL.md）
/// 書き出しでは、ファームウェアだけのキー（MO(1)・QK_BOOT など）を残すかも選ぶ（keymap.c では、SPDX の行も）。
/// 選択肢を変えると <see cref="Changed"/> が起きる（呼び出し側が、変換し直す）。
/// </summary>
public sealed class QmkBoardMapPanel : StackPanel
{
    private enum Mode { Self, Template, Bridge }

    private readonly RadioButton _self = new() { Name = "QmkMapSelf", GroupName = "QmkMap", Margin = new Thickness(0, 2, 0, 2),
        Content = Loc.T("このファイルのレイヤー 0 の配置を、そのまま物理キーとみなす", "Take the layer 0 layout of this file as the physical keys") };
    private readonly RadioButton _template = new() { Name = "QmkMapTemplate", GroupName = "QmkMap", Margin = new Thickness(0, 2, 0, 2),
        Content = Loc.T("テンプレートの keymap.json を使う(そのキーボードの既定のもの)", "Use a template keymap.json (the keyboard's default one)") };
    private readonly RadioButton _bridge = new() { Name = "QmkMapBridge", GroupName = "QmkMap", Margin = new Thickness(0, 2, 0, 2),
        Content = Loc.T("ブリッジで、キーボード名から引く(kasane-qmk-bridge.exe。別に入手します)", "Look it up by keyboard name with the bridge (kasane-qmk-bridge.exe, obtained separately)") };
    private readonly TextBox _path = new() { Name = "QmkTemplatePath", MinWidth = 420, Margin = new Thickness(18, 2, 0, 2) };
    private readonly Button _browse = new() { Name = "QmkTemplateBrowse", Content = Loc.T("選ぶ...", "Browse..."), MinWidth = 90, Margin = new Thickness(8, 2, 0, 2) };
    private readonly TextBox _bridgePath = new() { Name = "QmkBridgePath", MinWidth = 420, Margin = new Thickness(18, 2, 0, 2) };
    private readonly Button _bridgeBrowse = new() { Name = "QmkBridgeBrowse", Content = Loc.T("exe を選ぶ...", "Choose exe..."), MinWidth = 90, Margin = new Thickness(8, 2, 0, 2) };
    private readonly TextBox _qmkHome = new() { Name = "QmkHomePath", MinWidth = 420, Margin = new Thickness(18, 2, 0, 2) };
    private readonly TextBox _keyboard = new() { Name = "QmkKeyboardName", MinWidth = 260, Margin = new Thickness(18, 2, 0, 2) };
    private readonly ComboBox _layout = new() { Name = "QmkLayoutCombo", MinWidth = 220, Margin = new Thickness(8, 2, 0, 2), IsEnabled = false };
    private readonly Button _load = new() { Name = "QmkBridgeLoad", Content = Loc.T("読み込む", "Load"), MinWidth = 90, Margin = new Thickness(8, 2, 0, 2) };
    private readonly CheckBox _keep = new() { Name = "QmkKeepFirmwareKeys", IsChecked = true, Margin = new Thickness(0, 6, 0, 2),
        Content = Loc.T("テンプレートの、ファームウェアだけのキー(MO(1)・QK_BOOT など)を残す", "Keep the template's firmware-only keys (MO(1), QK_BOOT, ...)") };
    private readonly CheckBox _spdx = new() { Name = "QmkSpdxHeader", IsChecked = true, Margin = new Thickness(0, 2, 0, 2),
        Content = Loc.T("ファイルの先頭に SPDX-License-Identifier: GPL-2.0-or-later を付ける(QMK に入れると GPL のファームウェアになるため)", "Add SPDX-License-Identifier: GPL-2.0-or-later at the top (the firmware built with QMK is GPL)") };
    private readonly TextBlock _status = new() { Name = "QmkMapStatus", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 2, 0, 4) };
    private readonly StackPanel _templateRows = new();
    private readonly StackPanel _bridgeRows = new();
    private readonly bool _allowSelf;
    private bool _suppress;
    private string _loadedPath = "";
    private QmkBoardMap? _bridgeMap;
    private bool _loading;

    public QmkBoardMapPanel(bool allowSelf, bool showExportOptions, bool showSpdx)
    {
        _allowSelf = allowSelf;
        Margin = new Thickness(0, 8, 0, 0);
        Children.Add(new TextBlock { Text = Loc.T("位置の対応(QMK の keymap は、LAYOUT の何番目のキーかで並びます)", "Key positions (a QMK keymap lists keys by their position in LAYOUT)"), FontWeight = FontWeights.SemiBold });
        if (allowSelf) Children.Add(_self);
        Children.Add(_template);

        System.Windows.Automation.AutomationProperties.SetName(_path, Loc.T("テンプレートの keymap.json", "Template keymap.json"));
        var tRow = new WrapPanel();
        tRow.Children.Add(_path);
        tRow.Children.Add(_browse);
        _templateRows.Children.Add(tRow);
        Children.Add(_templateRows);

        Children.Add(_bridge);
        System.Windows.Automation.AutomationProperties.SetName(_bridgePath, Loc.T("ブリッジの exe", "Bridge exe"));
        System.Windows.Automation.AutomationProperties.SetName(_qmkHome, Loc.T("QMK_HOME(省略可)", "QMK_HOME (optional)"));
        System.Windows.Automation.AutomationProperties.SetName(_keyboard, Loc.T("キーボード名(例: crkbd/rev1)", "Keyboard name (e.g. crkbd/rev1)"));
        System.Windows.Automation.AutomationProperties.SetName(_layout, Loc.T("レイアウト", "Layout"));
        var bRow1 = new WrapPanel(); bRow1.Children.Add(_bridgePath); bRow1.Children.Add(_bridgeBrowse);
        var bRow2 = new WrapPanel(); bRow2.Children.Add(new TextBlock { Text = "QMK_HOME", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) }); bRow2.Children.Add(_qmkHome);
        var bRow3 = new WrapPanel();
        bRow3.Children.Add(new TextBlock { Text = Loc.T("キーボード", "Keyboard"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) });
        bRow3.Children.Add(_keyboard); bRow3.Children.Add(_layout); bRow3.Children.Add(_load);
        _bridgeRows.Children.Add(bRow1); _bridgeRows.Children.Add(bRow2); _bridgeRows.Children.Add(bRow3);
        Children.Add(_bridgeRows);

        Children.Add(_status);
        if (showExportOptions) Children.Add(_keep);
        if (showSpdx) Children.Add(_spdx);

        var tray = TrayConfig.Load();
        _bridgePath.Text = tray.QmkBridgePath ?? "";
        _qmkHome.Text = tray.QmkHome ?? "";
        (allowSelf ? _self : _template).IsChecked = true;

        _browse.Click += (_, _) => Browse();
        _bridgeBrowse.Click += (_, _) => BrowseBridge();
        _load.Click += async (_, _) => await LoadFromBridgeAsync(null);
        _layout.SelectionChanged += async (_, _) => { if (!_suppress && _layout.SelectedItem is string l) await LoadFromBridgeAsync(l); };
        _path.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Reload(); } };
        _path.LostFocus += (_, _) => { if (_path.Text.Trim() != _loadedPath) Reload(); };
        _keyboard.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; await LoadFromBridgeAsync(null); } };
        foreach (var r in new[] { _self, _template, _bridge }) r.Checked += (_, _) => Reload();
        _keep.Checked += (_, _) => Changed?.Invoke();
        _keep.Unchecked += (_, _) => Changed?.Invoke();
        _spdx.Checked += (_, _) => Changed?.Invoke();
        _spdx.Unchecked += (_, _) => Changed?.Invoke();
        A11y.SetLive(_status);
        UpdateEnabled();
    }

    private Mode Current => _bridge.IsChecked == true ? Mode.Bridge : _template.IsChecked == true ? Mode.Template : Mode.Self;

    /// <summary>選んだ位置の対応。取り込みで「このファイル自身」を選んだとき、または、まだ読めていないときは null。</summary>
    public QmkBoardMap? Map { get; private set; }

    /// <summary>「このファイル自身」を選んでいる（取り込みだけ）。</summary>
    public bool UseSelf => Current == Mode.Self;

    /// <summary>テンプレートかブリッジを選んでいるのに、位置の対応が読めていない。</summary>
    public bool TemplateMissing => !UseSelf && Map == null;

    public QmkExportOptions Options => new() { KeepFirmwareKeys = _keep.IsChecked == true, SpdxHeader = _spdx.IsChecked == true };

    public event Action? Changed;

    /// <summary>前回使ったテンプレートを、はじめから入れる（読めれば、読む）。</summary>
    public void SetTemplatePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        _template.IsChecked = true;
        _path.Text = path;
        Reload();
    }

    private void UpdateEnabled()
    {
        _templateRows.IsEnabled = Current == Mode.Template;
        _bridgeRows.IsEnabled = Current == Mode.Bridge;
    }

    private void Browse()
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc.T("テンプレートの keymap.json", "Template keymap.json"),
            InitialDirectory = DialogDefaults.TemplateFolder,
            ClientGuid = DialogDefaults.QmkTemplate,
            Filter = Loc.T("keymap.json (*.json)|*.json|すべてのファイル|*.*", "keymap.json (*.json)|*.json|All files|*.*"),
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        _path.Text = dlg.FileName;
        Reload();
    }

    private void BrowseBridge()
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc.T("kasane-qmk-bridge.exe", "kasane-qmk-bridge.exe"),
            Filter = Loc.T("ブリッジ (*.exe)|*.exe|すべてのファイル|*.*", "Bridge (*.exe)|*.exe|All files|*.*"),
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        _bridgePath.Text = dlg.FileName;
    }

    private void Reload()
    {
        UpdateEnabled();
        Map = null;
        switch (Current)
        {
            case Mode.Self:
                _status.Text = Loc.T("このファイルのレイヤー 0 を使います。キーボードのテンプレートを選ぶと、より確かです。", "Layer 0 of this file is used. Choosing the keyboard's template is more reliable.");
                break;
            case Mode.Template:
                LoadTemplate();
                break;
            case Mode.Bridge:
                Map = _bridgeMap;
                if (Map == null) _status.Text = Loc.T("ブリッジの exe とキーボード名(例: crkbd/rev1)を入れて、「読み込む」を押してください。", "Enter the bridge exe and the keyboard name (e.g. crkbd/rev1), then press Load.");
                break;
        }
        A11y.Announce(_status, _status.Text);
        Changed?.Invoke();
    }

    private void LoadTemplate()
    {
        string path = _path.Text.Trim().Trim('"');
        _loadedPath = _path.Text.Trim();
        if (path.Length == 0)
        {
            _status.Text = Loc.T("テンプレートの keymap.json を選んでください(QMK Configurator で、そのキーボードの既定のキーマップを書き出したもの)。", "Choose the template keymap.json (the keyboard's default keymap exported from QMK Configurator).");
            return;
        }
        try
        {
            if (!QmkKeymapData.TryParse(File.ReadAllText(path), out var data, out string? error)) { _status.Text = Loc.T($"テンプレートを読めません: {error}", $"Cannot read the template: {error}"); return; }
            Map = QmkBoardMap.FromKeymap(data!, Path.GetFileName(path));
            _status.Text = string.IsNullOrWhiteSpace(data!.Keyboard) || string.IsNullOrWhiteSpace(data.Layout)
                ? Loc.T($"位置は{Map.Count}個です。keyboard と layout が入っていないため、書き出しには使えません(取り込みには使えます)。", $"{Map.Count} positions. It has no keyboard / layout, so it cannot be used for export (it can for import).")
                : Loc.T($"{data.Keyboard} / {data.Layout}: 位置{Map.Count}個、レイヤー{data.Layers.Count}枚", $"{data.Keyboard} / {data.Layout}: {Map.Count} positions, {data.Layers.Count} layer(s)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _status.Text = Loc.T($"テンプレートを読めません: {ex.Message}", $"Cannot read the template: {ex.Message}");
        }
    }

    // ブリッジで、キーボード名から位置と既定のキーマップを引く。ブリッジは別プロセスなので、画面を止めないよう、別のスレッドで待つ。
    private async Task LoadFromBridgeAsync(string? layout)
    {
        if (_loading) return;
        string exe = _bridgePath.Text.Trim().Trim('"');
        string home = _qmkHome.Text.Trim().Trim('"');
        string keyboard = _keyboard.Text.Trim();
        if (!QmkBridgeClient.IsUsableExe(exe, out string? why)) { _status.Text = why!; A11y.Announce(_status, _status.Text); return; }
        if (keyboard.Length == 0) { _status.Text = Loc.T("キーボード名(例: crkbd/rev1)を入れてください。", "Enter the keyboard name (e.g. crkbd/rev1)."); A11y.Announce(_status, _status.Text); return; }

        _loading = true;
        _load.IsEnabled = false;
        _status.Text = Loc.T("ブリッジで調べています...", "Asking the bridge...");
        try
        {
            var client = new QmkBridgeClient(exe, home.Length == 0 ? null : home);
            var d = await Task.Run(() => client.Describe(keyboard, layout));
            var map = QmkBridgeClient.ToBoardMap(d);
            _suppress = true;
            _layout.ItemsSource = d.Layouts.Select(l => l.Name).ToList();
            _layout.SelectedItem = d.Layout;
            _layout.IsEnabled = d.Layouts.Count > 1;
            _suppress = false;
            _bridgeMap = map;
            Map = Current == Mode.Bridge ? map : Map;
            _status.Text = map == null
                ? Loc.T($"{d.Keyboard} / {d.Layout}: 位置{d.KeyCount}個。このレイアウトに合う既定のキーマップが無いため、位置と物理キーの対応を決められません。テンプレートの keymap.json を使ってください。", $"{d.Keyboard} / {d.Layout}: {d.KeyCount} positions. There is no default keymap for this layout, so positions cannot be mapped to physical keys. Use a template keymap.json.")
                : Loc.T($"{d.Keyboard} / {d.Layout}: 位置{d.KeyCount}個、既定のキーマップ{d.DefaultLayers!.Count}枚(QMK {d.QmkVersion})", $"{d.Keyboard} / {d.Layout}: {d.KeyCount} positions, default keymap of {d.DefaultLayers!.Count} layer(s) (QMK {d.QmkVersion})");
            if (d.Warnings.Count > 0) _status.Text += "\n" + string.Join("\n", d.Warnings.Take(3));
            SaveBridgeSettings(exe, home);
        }
        catch (QmkBridgeException ex)
        {
            _bridgeMap = null; Map = null;
            _status.Text = ex.Message;
        }
        finally
        {
            _suppress = false;
            _loading = false;
            _load.IsEnabled = true;
        }
        A11y.Announce(_status, _status.Text);
        Changed?.Invoke();
    }

    private static void SaveBridgeSettings(string exe, string home)
    {
        try
        {
            var tray = TrayConfig.Load();
            if (tray.QmkBridgePath == exe && tray.QmkHome == (home.Length == 0 ? null : home)) return;
            tray.QmkBridgePath = exe;
            tray.QmkHome = home.Length == 0 ? null : home;
            tray.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* 覚えられないだけ */ }
    }
}
