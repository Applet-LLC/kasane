using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Kasane.Keycodes;
using Kasane.Layout;
using Loc = Kasane.Model.Loc;

namespace Kasane.Views;

/// <summary>
/// 「KLEから追加」。Keyboard Layout Editor の JSON（Raw data / Download JSON）を読み、各キーの既定キーコードを推定して見せる。
/// 推定できなかった・違うキーは、一覧で直せる。名前をつけて、利用者のレイアウトのフォルダ（<see cref="LayoutFolders.UserDirectory"/>）に保存する。
/// 保存したら <see cref="SavedPath"/> に、そのファイルのパスが入る。
/// </summary>
public sealed class KleImportWindow : Window
{
    private const double Scale = 34;

    private sealed class Row : INotifyPropertyChanged
    {
        public int Slot { get; init; }
        public string Number => $"#{Slot + 1}";
        public string Label { get; init; } = "";
        public string Note { get; init; } = "";
        public KleKeyResult Source { get; init; } = null!;

        private string _keycode = "";
        public string Keycode
        {
            get => _keycode;
            set { if (_keycode != value) { _keycode = value; Changed(nameof(Keycode)); Changed(nameof(StatusText)); Changed(nameof(Status)); } }
        }

        // 利用者が直したら「手で指定」。もとの推定と同じなら、もとの状態。
        public KleKeyStatus Status => Keycode.Length == 0 ? KleKeyStatus.Unassigned
            : Keycode == (Source.Keycode ?? "") ? Source.Status : KleKeyStatus.Confirmed;
        public bool EditedByUser => Keycode != (Source.Keycode ?? "");
        public string StatusText => EditedByUser ? (Keycode.Length == 0 ? Loc.T("未割り当て(手で消した)", "Unassigned (cleared by hand)") : Loc.T("手で指定", "Set by hand")) : Status switch
        {
            KleKeyStatus.Confirmed => Loc.T("確定", "Confirmed"),
            KleKeyStatus.Inferred => Loc.T("推定", "Inferred"),
            _ => Loc.T("未割り当て", "Unassigned"),
        };

        public event PropertyChangedEventHandler? PropertyChanged;
        private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private readonly TextBox _file = new() { Name = "KleFileBox", MinWidth = 440 };
    private readonly TextBox _name = new() { Name = "KleNameBox", Width = 200 };
    private readonly Canvas _canvas = new() { Name = "KleCanvas", HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly DataGrid _grid = new() { Name = "KleKeyGrid", AutoGenerateColumns = false, CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column, MinWidth = 330 };
    private readonly TextBlock _summary = new() { Name = "KleSummary", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 2) };
    private readonly TextBlock _warnings = new() { Name = "KleWarnings", TextWrapping = TextWrapping.Wrap, Foreground = AppTheme.Palette.WarnText, Margin = new Thickness(0, 0, 0, 4) };
    private readonly Button _pick = new() { Name = "KlePickKeycodeButton", Content = Loc.T("一覧から選ぶ...", "Choose from list..."), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2, 8, 2) };
    private readonly Button _save = new() { Name = "KleSaveButton", Content = Loc.T("保存して使う", "Save and use"), IsDefault = true, MinWidth = 120, Padding = new Thickness(8, 2, 8, 2), IsEnabled = false };

    private readonly Dictionary<int, Button> _keyBoxes = new();
    private List<Row> _rows = new();
    private KleImportResult? _result;
    private string _json = "";

    /// <summary>保存したレイアウトのファイル（保存しなかったら null）。</summary>
    public string? SavedPath { get; private set; }
    public string? SavedName { get; private set; }

    public KleImportWindow()
    {
        Title = Loc.T("KLE の配列を取り込む", "Import a KLE layout");
        Width = 1120;
        Height = 680;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var choose = new Button { Name = "KleChooseFileButton", Content = Loc.T("ファイルを選ぶ...", "Choose file..."), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(6, 0, 0, 0) };
        choose.Click += (_, _) => ChooseFile();
        var load = new Button { Name = "KleLoadButton", Content = Loc.T("読み込む", "Load"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(6, 0, 0, 0) };
        load.Click += (_, _) => LoadFromBox();
        _file.KeyDown += (_, e) => { if (e.Key == Key.Enter) LoadFromBox(); };
        var fileRow = new WrapPanel();
        var fileLabel = new TextBlock { Text = Loc.T("ファイル", "File"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        A11y.BindLabel(fileLabel, _file);
        fileRow.Children.Add(fileLabel);
        fileRow.Children.Add(_file);
        fileRow.Children.Add(choose);
        fileRow.Children.Add(load);

        _name.TextChanged += (_, _) => UpdateSave();
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        string nameTip = Loc.T("英数字とハイフン。レイアウトの一覧にこの名前で出ます", "Letters, digits, and hyphens. It appears under this name in the layout list");
        var nameLabel = new TextBlock { Text = Loc.T("名前", "Name"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), ToolTip = nameTip };
        A11y.BindLabel(nameLabel, _name);
        nameRow.Children.Add(nameLabel);
        _name.ToolTip = nameTip;
        nameRow.Children.Add(_name);

        // 画面の説明（推定の色の意味など）は、マニュアル（5 章「KLE から配列を追加する」）に置く。「?」と F1 で開く（2026-11-08）。

        var top = new StackPanel();
        top.Children.Add(fileRow);
        top.Children.Add(nameRow);
        top.Children.Add(_summary);
        top.Children.Add(_warnings);

        _grid.Columns.Add(new DataGridTextColumn { Header = "#", Binding = new System.Windows.Data.Binding(nameof(Row.Number)), IsReadOnly = true, Width = 44 });
        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("ラベル", "Label"), Binding = new System.Windows.Data.Binding(nameof(Row.Label)), IsReadOnly = true, Width = 110 });
        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("キーコード", "Keycode"), Binding = new System.Windows.Data.Binding(nameof(Row.Keycode)) { Mode = System.Windows.Data.BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.LostFocus }, Width = 130 });
        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("状態", "Status"), Binding = new System.Windows.Data.Binding(nameof(Row.StatusText)), IsReadOnly = true, Width = 90 });
        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("メモ", "Note"), Binding = new System.Windows.Data.Binding(nameof(Row.Note)), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _grid.LoadingRow += (_, e) => ColorRow(e.Row);
        _grid.CellEditEnding += Grid_CellEditEnding;
        _grid.SelectionChanged += (_, _) => HighlightSelected();
        _pick.Click += (_, _) => PickKeycode();
        KeyboardNavigation.SetTabIndex(_grid, 0); // キー図から Tab 一回で、一覧（表）へ。「一覧から選ぶ」はその次
        KeyboardNavigation.SetTabIndex(_pick, 1);
        System.Windows.Automation.AutomationProperties.SetName(_grid, Loc.T("キーの一覧", "Key list"));
        // キー図は、約100個のボタンを1つの Tab 停止にして、矢印キーで動く（メイン画面のキー図と同じ）。Tab で、すぐ右の一覧へ行ける。
        System.Windows.Automation.AutomationProperties.SetName(_canvas, Loc.T("キー図(矢印キーで移動、Enter で一覧の行を選ぶ)", "Key map (arrow keys to move, Enter to select the row)"));
        _canvas.PreviewKeyDown += Canvas_PreviewKeyDown;

        var right = new DockPanel { Margin = new Thickness(10, 0, 0, 0) };
        DockPanel.SetDock(_pick, Dock.Bottom);
        right.Children.Add(_pick);
        right.Children.Add(_grid);

        var left = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _canvas };

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 380 });
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 1);
        body.Children.Add(left);
        body.Children.Add(right);

        _save.Click += (_, _) => Save();
        var saveCancel = new StackPanel { Orientation = Orientation.Horizontal };
        saveCancel.Children.Add(_save);
        saveCancel.Children.Add(new Button { Name = "KleCancelButton", Content = Loc.T("キャンセル", "Cancel"), IsCancel = true, MinWidth = 90, Margin = new Thickness(6, 0, 0, 0) });
        var buttons = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false };
        var help = HelpButton.Create(Kasane.Model.HelpTopics.KleImport);
        DockPanel.SetDock(help, Dock.Left);
        DockPanel.SetDock(saveCancel, Dock.Right);
        buttons.Children.Add(help);
        buttons.Children.Add(saveCancel);
        HelpButton.AttachF1(this, () => Kasane.Model.HelpTopics.KleImport);

        var root = new DockPanel { Margin = new Thickness(10) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(buttons);
        root.Children.Add(body);
        Content = root;
    }

    /// <summary>ファイルを指定して開く（UIA の試験や、ドラッグ＆ドロップの入り口用）。読めなければ、理由を出して false。</summary>
    public bool LoadFile(string path)
    {
        string json;
        KleImportResult result;
        try
        {
            json = File.ReadAllText(path);
            result = KleImporter.Analyze(json);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, Loc.T($"読み込めませんでした: {ex.Message}", $"Could not load: {ex.Message}"), Title);
            return false;
        }
        _json = json;
        _result = result;
        _file.Text = path;
        if (!KleImporter.IsValidName(_name.Text)) _name.Text = SuggestName(path);

        _rows = result.Keys.Select(k => new Row { Slot = k.Slot, Label = k.Label, Note = k.Note, Source = k, Keycode = k.Keycode ?? "" }).ToList();
        foreach (var r in _rows) r.PropertyChanged += (_, _) => { RefreshKeyBox(r); UpdateSummary(); };
        _grid.ItemsSource = _rows;
        DrawKeyboard();
        UpdateSummary();
        _warnings.Text = string.Join("\n", result.Warnings);
        UpdateSave();
        return true;
    }

    private static string SuggestName(string path)
    {
        string n = Path.GetFileNameWithoutExtension(path);
        if (n.StartsWith("kle-", StringComparison.OrdinalIgnoreCase)) n = n[4..];
        var chars = n.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray();
        string s = new string(chars).Trim('-');
        if (s.Length > 32) s = s[..32];
        return KleImporter.IsValidName(s) ? s : "my-layout";
    }

    private void LoadFromBox()
    {
        string path = _file.Text.Trim().Trim('"');
        if (path.Length == 0) { MessageBox.Show(this, Loc.T("ファイルを選ぶか、パスを書いてください。", "Choose a file or enter a path."), Title); return; }
        LoadFile(path);
    }

    private void ChooseFile()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "KLE JSON (*.json)|*.json", Title = Loc.T("KLE の配列(JSON)を開く", "Open a KLE layout (JSON)"), InitialDirectory = DialogDefaults.ImportFolder("kle"), ClientGuid = DialogDefaults.Kle };
        if (dlg.ShowDialog(this) == true) LoadFile(dlg.FileName);
    }

    // ---- 図と一覧 ----

    private static Brush StatusBrush(KleKeyStatus s) => s switch
    {
        KleKeyStatus.Confirmed => AppTheme.Palette.KleConfirmed,
        KleKeyStatus.Inferred => AppTheme.Palette.KleInferred,
        _ => AppTheme.Palette.KleUnknown,
    };

    private void ColorRow(DataGridRow row)
    {
        if (row.Item is Row r) row.Background = StatusBrush(r.Status);
    }

    private void DrawKeyboard()
    {
        _canvas.Children.Clear();
        _keyBoxes.Clear();
        if (_result == null) return;
        double maxX = 0, maxY = 0;
        // 回転して座標が負になるキーがあるときは、全体を原点へずらす（KeyboardLayout.Load と同じ）。
        var allBounds = _rows.Select(r => KeyGeometry.Bounds(r.Source.X, r.Source.Y, r.Source.W, r.Source.H, r.Source.Angle, r.Source.OriginX, r.Source.OriginY)).ToList();
        double dx = allBounds.Count > 0 && allBounds.Min(b => b.MinX) < 0 ? -allBounds.Min(b => b.MinX) : 0;
        double dy = allBounds.Count > 0 && allBounds.Min(b => b.MinY) < 0 ? -allBounds.Min(b => b.MinY) : 0;
        foreach (var r in _rows)
        {
            var k = r.Source;
            var box = new Button
            {
                Name = $"KleKey{k.Slot + 1}",
                Width = Math.Max(8, k.W * Scale - 3),
                Height = Math.Max(8, k.H * Scale - 3),
                Padding = new Thickness(0),
                BorderBrush = AppTheme.Palette.KeyBorder,
                BorderThickness = new Thickness(1),
                Background = StatusBrush(r.Status),
                ToolTip = $"#{k.Slot + 1} {k.Label}",
                Content = new TextBlock { Text = ShortText(r), FontSize = 10, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2), VerticalAlignment = VerticalAlignment.Center },
            };
            System.Windows.Automation.AutomationProperties.SetAutomationId(box, $"KleKey{k.Slot + 1}");
            Canvas.SetLeft(box, (k.X + dx) * Scale + 4);
            Canvas.SetTop(box, (k.Y + dy) * Scale + 4);
            if (k.Angle != 0)
                box.RenderTransform = new RotateTransform(k.Angle, (k.OriginX - k.X) * Scale, (k.OriginY - k.Y) * Scale);
            int slot = k.Slot;
            box.Click += (_, _) => SelectRow(slot);
            box.GotKeyboardFocus += (_, _) => { _activeSlot = slot; SetTabStops(); };
            System.Windows.Automation.AutomationProperties.SetName(box, SpokenName(r));
            _canvas.Children.Add(box);
            _keyBoxes[k.Slot] = box;
            var bb = KeyGeometry.Bounds(k.X, k.Y, k.W, k.H, k.Angle, k.OriginX, k.OriginY);
            maxX = Math.Max(maxX, (bb.MaxX + dx) * Scale);
            maxY = Math.Max(maxY, (bb.MaxY + dy) * Scale);
        }
        _canvas.Width = maxX + 12;
        _canvas.Height = maxY + 12;
        _activeSlot = _rows.Count > 0 ? _rows[0].Slot : -1;
        SetTabStops();
    }

    private int _activeSlot = -1;

    // 先頭（または最後に居たキー）だけを Tab 停止にする。
    private void SetTabStops()
    {
        foreach (var (slot, box) in _keyBoxes) KeyboardNavigation.SetIsTabStop(box, slot == _activeSlot);
    }

    // 色だけでなく、読み上げの名前にも状態とキーコードを入れる。
    private static string SpokenName(Row r) =>
        $"#{r.Slot + 1} {r.Label}、{r.StatusText}、{(r.Keycode.Length > 0 ? r.Keycode : Loc.T("キーコードなし", "no keycode"))}";

    private void Canvas_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is not Button current || !_keyBoxes.ContainsValue(current)) return;
        (double dx, double dy) = e.Key switch
        {
            Key.Left => (-1.0, 0.0), Key.Right => (1.0, 0.0), Key.Up => (0.0, -1.0), Key.Down => (0.0, 1.0), _ => (0.0, 0.0),
        };
        if (dx == 0 && dy == 0) return;
        e.Handled = true;
        (double cx, double cy) = Center(current);
        Button? best = null;
        double bestScore = double.MaxValue;
        foreach (var box in _keyBoxes.Values)
        {
            if (box == current) continue;
            (double x, double y) = Center(box);
            double along = (x - cx) * dx + (y - cy) * dy;
            if (along <= 1) continue;
            double across = Math.Abs((x - cx) * dy) + Math.Abs((y - cy) * dx);
            double score = along + across * 2;
            if (score < bestScore) { bestScore = score; best = box; }
        }
        best?.Focus();
    }

    private static (double X, double Y) Center(Button b) =>
        (Canvas.GetLeft(b) + b.Width / 2, Canvas.GetTop(b) + b.Height / 2);

    private static string ShortText(Row r)
    {
        string kc = r.Keycode.StartsWith("KC_", StringComparison.Ordinal) ? r.Keycode[3..] : r.Keycode;
        // 色だけで区別しない: 確定は ✓、推定は ?、不明は ! を頭に付ける。
        string mark = r.Status switch { KleKeyStatus.Confirmed => "✓", KleKeyStatus.Inferred => "?", _ => "!" };
        return r.Label.Length > 0 ? $"{mark} {(r.Label.Length > 8 ? r.Label[..8] : r.Label)}\n{kc}" : $"{mark} {kc}";
    }

    private void RefreshKeyBox(Row r)
    {
        if (_keyBoxes.TryGetValue(r.Slot, out var box))
        {
            box.Background = StatusBrush(r.Status);
            if (box.Content is TextBlock t) t.Text = ShortText(r);
            System.Windows.Automation.AutomationProperties.SetName(box, SpokenName(r));
        }
        if (_grid.ItemContainerGenerator.ContainerFromItem(r) is DataGridRow row) ColorRow(row);
    }

    private void SelectRow(int slot)
    {
        var row = _rows.FirstOrDefault(r => r.Slot == slot);
        if (row == null) return;
        _grid.SelectedItem = row;
        _grid.ScrollIntoView(row);
    }

    private void HighlightSelected()
    {
        foreach (var (slot, box) in _keyBoxes)
        {
            bool selected = _grid.SelectedItem is Row r && r.Slot == slot;
            box.BorderBrush = selected ? AppTheme.Palette.KeySelectedBorder : AppTheme.Palette.KeyBorder;
            box.BorderThickness = new Thickness(selected ? 3 : 1);
        }
    }

    private void UpdateSummary()
    {
        int total = _rows.Count;
        int confirmed = _rows.Count(r => r.Status == KleKeyStatus.Confirmed);
        int inferred = _rows.Count(r => r.Status == KleKeyStatus.Inferred);
        int unassigned = _rows.Count(r => r.Status == KleKeyStatus.Unassigned);
        _summary.Text = total == 0 ? "" : Loc.T($"{total} キー: 確定 {confirmed}、推定 {inferred}、未割り当て {unassigned}", $"{total} keys: {confirmed} confirmed, {inferred} inferred, {unassigned} unassigned")
            + (_result is { IsJis: true } ? Loc.T("(日本語配列として読みました)", " (read as a Japanese layout)") : "");
    }

    // ---- キーコードの編集 ----

    private void Grid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit || e.Row.Item is not Row row || e.EditingElement is not TextBox tb) return;
        string text = tb.Text.Trim();
        if (text.Length > 0 && !KeycodeTable.TryResolveBaseKey(text, out _))
        {
            MessageBox.Show(this, Loc.T($"「{text}」はキーコードではありません。KC_A、KC_F1、KC_LSHIFT、SC_E06A のような、1 つのキーの名前を書いてください。", $"\"{text}\" is not a keycode. Enter the name of a single key, such as KC_A, KC_F1, KC_LSHIFT, or SC_E06A."), Title);
            tb.Text = row.Keycode; // 元に戻す
            return;
        }
        tb.Text = text;
        Dispatcher.BeginInvoke(new Action(UpdateSave));
    }

    private void PickKeycode()
    {
        if (_grid.SelectedItem is not Row row) { MessageBox.Show(this, Loc.T("一覧のキーを選んでから押してください。", "Select a key in the list first."), Title); return; }
        var slot = new KeySlot { Index = row.Slot, RawLabel = row.Label, X = row.Source.X, Y = row.Source.Y, W = row.Source.W, H = row.Source.H, Angle = row.Source.Angle, OriginX = row.Source.OriginX, OriginY = row.Source.OriginY };
        var dlg = new KeyAssignDialog(slot, 0, row.Keycode.Length > 0 ? row.Keycode : "KC_NO", 1) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        if (!KeycodeTable.TryResolveBaseKey(dlg.ResultToken, out _))
        {
            MessageBox.Show(this, Loc.T($"「{dlg.ResultToken}」は、1 つのキーの名前ではありません。レイアウトの既定には、キーの名前(KC_A など)を選んでください。", $"\"{dlg.ResultToken}\" is not the name of a single key. Choose a key name (such as KC_A) for the layout default."), Title);
            return;
        }
        row.Keycode = dlg.ResultToken;
        UpdateSave();
    }

    // ---- 保存 ----

    private void UpdateSave() =>
        _save.IsEnabled = _result is { CanSave: true } && KleImporter.IsValidName(_name.Text.Trim());

    private void Save()
    {
        string name = _name.Text.Trim();
        if (_result is not { CanSave: true }) return;
        if (!KleImporter.IsValidName(name)) { MessageBox.Show(this, Loc.T("名前は、英数字とハイフンで、32 文字までにしてください。", "The name must be letters, digits, and hyphens, up to 32 characters."), Title); return; }
        if (LayoutFolders.IsBundledName(name))
        {
            MessageBox.Show(this, Loc.T($"「{name}」は、同梱のレイアウトの名前です。別の名前にしてください。", $"\"{name}\" is the name of a bundled layout. Use a different name."), Title);
            return;
        }
        string path = LayoutFolders.UserFilePath(name);
        if (File.Exists(path) &&
            ChoiceBox.Show(this, Loc.T($"「{name}」は、すでにあります。上書きしますか。", $"\"{name}\" already exists. Overwrite it?"), Title, StatusKind.Warn, Loc.T("上書きする", "Overwrite"), Loc.T("戻る", "Go back"), null, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        try
        {
            var map = _rows.Where(r => r.Keycode.Length > 0).ToDictionary(r => r.Slot, r => r.Keycode);
            string text = KleImporter.Apply(_json, map);
            Directory.CreateDirectory(LayoutFolders.UserDirectory);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            try { KeyboardLayout.Load(tmp); }              // 保存する前に、レイアウトとして読めることを確かめる
            catch { File.Delete(tmp); throw; }
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            MessageBox.Show(this, Loc.T($"保存できませんでした: {ex.Message}", $"Could not save: {ex.Message}"), Title);
            return;
        }
        SavedPath = path;
        SavedName = KeyboardLayout.NameFromPath(path);
        DialogResult = true;
    }
}
