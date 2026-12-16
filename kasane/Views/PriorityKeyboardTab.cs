using System.IO;
using System.Windows;
using System.Windows.Controls;
using Kasane.Interop;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// 設定画面の「優先キーボード」タブ（2026-11-29）。ドライバ全体で1つの設定（<see cref="PriorityPolicy"/>）を、タブの中の「保存する」で
/// すぐに反映する。設定画面の OK でも、変えたところがあれば保存する（緊急解除のタブと同じ。キャンセルは、保存していない変更を捨てる）。保存は管理者のみ。
/// 接続中のキーボードは、同じ機器の口（ContainerId が同じデバイス）を1行にまとめて出す（ドライバも同じ単位で判定する）。
/// </summary>
internal sealed class PriorityKeyboardTab
{
    private readonly KbdLayerClient? _client;
    private readonly Window _owner;
    private readonly bool _canWrite;
    private readonly StackPanel _stack = new();

    private readonly CheckBox _enabled = new() { Name = "PriorityEnabled", Content = Loc.T("有効にする", "Turn on"), Margin = new Thickness(0, 0, 0, 6) };
    private readonly ComboBox _mode = new() { Name = "PriorityMode", Width = 320 };
    private readonly CheckBox _allowInternal = new() { Name = "PriorityAllowInternal", Content = Loc.T("内蔵キーボードはいつも許可する", "Always allow the built-in keyboard"), Margin = new Thickness(0, 4, 0, 0) };
    private readonly ListBox _entryList = new() { Name = "PriorityEntryList", Height = 110, Margin = new Thickness(0, 0, 0, 4) };
    private readonly ListBox _keyboardList = new() { Name = "PriorityKeyboardList", Height = 130, Margin = new Thickness(0, 0, 0, 4) };
    private readonly Button _up = Btn("PriorityEntryUp", Loc.T("上へ", "Up"));
    private readonly Button _down = Btn("PriorityEntryDown", Loc.T("下へ", "Down"));
    private readonly Button _remove = Btn("PriorityEntryRemove", Loc.T("削除", "Remove"));
    private readonly Button _addInstance = Btn("PriorityAddInstance", Loc.T("この1台を登録", "Register this keyboard"));
    private readonly Button _addModel = Btn("PriorityAddModel", Loc.T("同じ型番を登録", "Register this model"));
    private readonly Button _refresh = Btn("PriorityRefresh", Loc.T("一覧を更新", "Refresh list"));
    private readonly Button _save = Btn("PrioritySave", Loc.T("保存する", "Save"));
    private readonly TextBlock _status = new() { Name = "PriorityStatus", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    private readonly List<PriorityEntry> _entries = new();
    private List<PriorityKeyboard> _keyboards = new();
    private readonly Dictionary<uint, string> _names = new();
    private bool _loading;
    private PriorityPolicy? _saved; // ドライバにある設定（読み込み・保存の時点。画面の内容と比べて、OK で保存するか決める）

    // 方式の選択肢（PriorityMode の順）。
    private static List<ComboBoxItem> ModeItems() => new()
    {
        new() { Content = Loc.T("使わない", "Don't use") },
        new() { Content = Loc.T("優先順位", "Priority order"), ToolTip = Loc.T("登録したキーボードを使っている間は、上にある1台だけが入力できます。どれも使っていなければ、全部が入力できます", "While a registered keyboard is in use, only the highest one can type. If none is in use, every keyboard can type") },
        new() { Content = Loc.T("許可リスト", "Allowlist"), ToolTip = Loc.T("登録したキーボードだけが、いつも入力できます。登録していないキーボードを挿しても、入力できません", "Only registered keyboards can type, always. A keyboard that is not registered can't type even when plugged in") },
        new() { Content = Loc.T("外付けを使う間は内蔵を止める", "Stop the built-in keyboard while an external one is in use"), ToolTip = Loc.T("登録は要りません", "No registration needed") },
    };

    public PriorityKeyboardTab(KbdLayerClient? client, Window owner)
    {
        _client = client;
        _owner = owner;
        _canWrite = client is { IsReadOnly: false };

        _mode.ItemsSource = ModeItems();
        _mode.SelectedIndex = 0;
        _stack.Children.Add(_enabled);
        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
        var modeLabel = new TextBlock { Text = Loc.T("方式", "Method"), MinWidth = 80, VerticalAlignment = VerticalAlignment.Center };
        modeRow.Children.Add(modeLabel);
        modeRow.Children.Add(_mode);
        A11y.BindLabel(modeLabel, _mode); // スクリーンリーダーが、コンボボックスを「方式」と読む
        _stack.Children.Add(modeRow);
        _stack.Children.Add(_allowInternal);

        _stack.Children.Add(Heading(Loc.T("登録したキーボード(上ほど優先)", "Registered keyboards (higher comes first)")));
        _stack.Children.Add(_entryList);
        _stack.Children.Add(ButtonRow(_up, _down, _remove));

        _stack.Children.Add(Heading(Loc.T("接続中のキーボード", "Connected keyboards")));
        _keyboardList.ToolTip = Loc.T("1台のキーボードが複数のデバイスに見えるときは、1行にまとめています。どれかのデバイスでキーを押すと「使用中」になります",
                                      "A keyboard that appears as several devices is shown on one row. Pressing a key on any of them makes it \"in use\"");
        _stack.Children.Add(_keyboardList);
        _stack.Children.Add(ButtonRow(_addInstance, _addModel, _refresh));

        _save.ToolTip = Loc.T("すぐに保存して、反映します", "Saves and takes effect immediately");
        _stack.Children.Add(ButtonRow(_save));
        _stack.Children.Add(_status);

        _mode.SelectionChanged += (_, _) => { if (!_loading) SyncControls(); };
        _entryList.SelectionChanged += (_, _) => SyncControls();
        _keyboardList.SelectionChanged += (_, _) => SyncControls();
        _up.Click += (_, _) => Move(-1);
        _down.Click += (_, _) => Move(+1);
        _remove.Click += (_, _) =>
        {
            int i = _entryList.SelectedIndex;
            if (i < 0) return;
            _entries.RemoveAt(i);
            ShowEntries(Math.Min(i, _entries.Count - 1));
        };
        _addInstance.Click += (_, _) => Add(PriorityMatch.Instance);
        _addModel.Click += (_, _) => Add(PriorityMatch.Model);
        _refresh.Click += (_, _) => LoadState();
        _save.Click += (_, _) => Save();

        Load();
    }

    public UIElement Root => _stack;

    private PriorityMode SelectedMode => (PriorityMode)Math.Max(0, _mode.SelectedIndex);

    private void Load()
    {
        if (_client == null)
        {
            ShowStatus(Loc.T("ドライバに接続していないため、表示・変更できません。", "Not connected to the driver, so it can't be shown or changed."), true);
            SyncControls();
            return;
        }
        try
        {
            var policy = _client.GetPriorityPolicy();
            _loading = true;
            _enabled.IsChecked = policy.Enabled;
            _mode.SelectedIndex = (int)policy.Mode;
            _allowInternal.IsChecked = policy.AllowInternal;
            _entries.Clear();
            _entries.AddRange(policy.Entries);
            _saved = CurrentPolicy();
            _loading = false;
        }
        catch (KbdLayerException ex)
        {
            _loading = false;
            ShowStatus(ex.Win32Error == KbdLayerClient.ErrorInvalidFunction
                ? Loc.T("このドライバは、優先キーボードに対応していません。kasane を更新してください。", "This driver does not support the priority keyboard. Update kasane.")
                : ex.Message, true);
            _save.IsEnabled = false;
            SyncControls(disableAll: true);
            return;
        }
        LoadState();
        if (!_canWrite)
            ShowStatus(Loc.T("閲覧専用モードのため、変更できません。管理者として起動すると変更できます。", "Read-only mode, so changes aren't possible. Start as administrator to change them."), false);
    }

    /// <summary>接続中のキーボードの状態を取り直す（保存の後と「一覧を更新」）。</summary>
    private void LoadState()
    {
        if (_client == null) return;
        try
        {
            var state = _client.GetPriorityState();
            _keyboards = PriorityKeyboards.Group(state.Devices);
            ResolveNames(state.Devices);
        }
        catch (KbdLayerException ex)
        {
            _keyboards = new();
            ShowStatus(ex.Message, true);
        }
        ShowKeyboards();
        ShowEntries(_entryList.SelectedIndex);
    }

    private void ResolveNames(IReadOnlyList<PriorityDeviceState> devices)
    {
        _names.Clear();
        var infos = devices.Where(d => d.UniqId != 0).Select(d => new DeviceInfo(d.UniqId, false, false, 0, d.HardwareId)).ToList();
        Dictionary<uint, KeyboardNameInfo> windows;
        try { windows = KeyboardNameResolver.Resolve(infos); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { windows = new(); }
        foreach (var d in infos)
        {
            string? user = null;
            try { user = ProjectService.TryLoad(d.UniqId)?.KeyboardName; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
            _names[d.UniqId] = KeyboardNameRules.DisplayName(d.UniqId, user, windows.TryGetValue(d.UniqId, out var n) ? n : null, d.HardwareId);
        }
    }

    private string NameOf(PriorityKeyboard k)
    {
        var rep = k.Representative;
        string name = _names.TryGetValue(rep.UniqId, out var s) ? s : $"{rep.UniqId:X8}  {rep.HardwareId}";
        if (k.Ports.Count > 1)
            name += Loc.T($"(ほか{k.Ports.Count - 1}個のデバイス)", $" (and {k.Ports.Count - 1} more device(s))");
        return name;
    }

    private void ShowKeyboards()
    {
        int keep = _keyboardList.SelectedIndex;
        _keyboardList.Items.Clear();
        foreach (var k in _keyboards)
        {
            var marks = new List<string> { k.IsSuppressed ? Loc.T("止めている", "stopped") : Loc.T("入力できる", "can type") };
            if (k.IsInternal) marks.Add(Loc.T("内蔵", "built-in"));
            if (k.IsVirtual) marks.Add(Loc.T("仮想(止めない)", "virtual (never stopped)"));
            if (k.HasInput) marks.Add(Loc.T("使用中", "in use"));
            if (k.EntryIndex is int i) marks.Add(Loc.T($"登録 {i + 1} 番", $"registered #{i + 1}"));
            _keyboardList.Items.Add(new ListBoxItem
            {
                Content = $"{NameOf(k)}  [{string.Join(Loc.T("・", ", "), marks)}]",
                ToolTip = string.Join("\n", k.Ports.Select(p => $"{p.UniqId:X8}  {p.InstanceId}")),
            });
        }
        if (keep >= 0 && keep < _keyboardList.Items.Count) _keyboardList.SelectedIndex = keep;
        SyncControls();
    }

    private void ShowEntries(int select)
    {
        _entryList.Items.Clear();
        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var hits = PriorityKeyboards.MatchingKeyboards(e, _keyboards);
            string what = e.Match == PriorityMatch.Model ? Loc.T("同じ型番", "same model") : Loc.T("この1台", "this keyboard");
            string name = hits.Count > 0 ? NameOf(hits[0]) : e.Id;
            string connected = hits.Count == 0 ? Loc.T("・未接続", ", not connected")
                             : hits.Count > 1 ? Loc.T($"・接続中 {hits.Count} 台", $", {hits.Count} connected") : "";
            _entryList.Items.Add(new ListBoxItem { Content = $"{i + 1}. {name}  ({what}{connected})", ToolTip = e.Id });
        }
        if (select >= 0 && select < _entryList.Items.Count) _entryList.SelectedIndex = select;
        SyncControls();
    }

    private void Move(int delta)
    {
        int i = _entryList.SelectedIndex;
        int j = i + delta;
        if (i < 0 || j < 0 || j >= _entries.Count) return;
        (_entries[i], _entries[j]) = (_entries[j], _entries[i]);
        ShowEntries(j);
    }

    private void Add(PriorityMatch match)
    {
        int i = _keyboardList.SelectedIndex;
        if (i < 0 || i >= _keyboards.Count) return;
        var keyboard = _keyboards[i];
        if (PriorityKeyboards.MakeEntry(keyboard, match) is not { } entry)
        {
            ShowStatus(Loc.T("このキーボードの ID を取得できないため、登録できません。", "This keyboard's ID could not be obtained, so it can't be registered."), true);
            return;
        }
        int existing = _entries.FindIndex(e => e.Match == entry.Match && string.Equals(e.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            ShowEntries(existing);
            ShowStatus(Loc.T("このキーボードは、もう登録してあります。", "This keyboard is already registered."), false);
            return;
        }
        if (_entries.Count >= KbdLayerClient.PriorityMaxEntries)
        {
            ShowStatus(Loc.T($"登録できるキーボードは{KbdLayerClient.PriorityMaxEntries}台までです。", $"Up to {KbdLayerClient.PriorityMaxEntries} keyboards can be registered."), true);
            return;
        }
        _entries.Add(entry);
        ShowEntries(_entries.Count - 1);
        ShowStatus(Loc.T("登録しました。「保存する」で反映します。", "Registered. Click Save to apply."), false);
    }

    private void SyncControls(bool disableAll = false)
    {
        bool edit = _canWrite && _client != null && !disableAll;
        var mode = SelectedMode;
        bool usesEntries = mode is PriorityMode.Priority or PriorityMode.Allowlist;
        _enabled.IsEnabled = edit && mode != PriorityMode.None;
        _mode.IsEnabled = edit;
        _allowInternal.IsEnabled = edit && mode == PriorityMode.Allowlist;
        _entryList.IsEnabled = _keyboardList.IsEnabled = _client != null && !disableAll;
        int sel = _entryList.SelectedIndex;
        _up.IsEnabled = edit && usesEntries && sel > 0;
        _down.IsEnabled = edit && usesEntries && sel >= 0 && sel < _entries.Count - 1;
        _remove.IsEnabled = edit && sel >= 0;
        bool kbSelected = _keyboardList.SelectedIndex >= 0 && _keyboardList.SelectedIndex < _keyboards.Count;
        _addInstance.IsEnabled = _addModel.IsEnabled = edit && usesEntries && kbSelected;
        _refresh.IsEnabled = _client != null && !disableAll;
        _save.IsEnabled = edit;
    }

    /// <summary>画面の内容から作るポリシー。「使わない」は、登録したキーボードを残したまま無効にする（あとで方式を選び直せる）。</summary>
    private PriorityPolicy CurrentPolicy()
    {
        var mode = SelectedMode;
        return new PriorityPolicy(mode != PriorityMode.None && _enabled.IsChecked == true, mode,
            mode == PriorityMode.Allowlist && _allowInternal.IsChecked == true, _entries.ToList());
    }

    private static bool SamePolicy(PriorityPolicy a, PriorityPolicy b) =>
        a.Enabled == b.Enabled && a.Mode == b.Mode && a.AllowInternal == b.AllowInternal
        && a.Entries.Count == b.Entries.Count
        && a.Entries.Zip(b.Entries).All(p => p.First.Match == p.Second.Match && string.Equals(p.First.Id, p.Second.Id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 設定画面の OK から呼ぶ。読み込んだ後に画面で変えたところがあれば保存する（「保存する」を押し忘れても失わない）。
    /// 保存しなかったときは、OK で閉じないための文面を返す（変更が無い・変更できないときは null）。
    /// </summary>
    public string? CommitIfChanged()
    {
        if (_client == null || !_canWrite || !_save.IsEnabled || _saved == null) return null;
        if (SamePolicy(CurrentPolicy(), _saved)) return null;
        return TrySave() ? null : (_status.Text.Length > 0 ? _status.Text : Loc.T("優先キーボードの設定を保存しませんでした。", "The priority keyboard settings were not saved."));
    }

    private void Save() => TrySave();

    private bool TrySave()
    {
        if (_client == null) return false;
        var policy = CurrentPolicy();
        if (PriorityKeyboards.Validate(policy) is { } error)
        {
            ShowStatus(error, true);
            return false;
        }
        if (policy.Enabled && policy.Mode == PriorityMode.Allowlist && !ConfirmAllowlist())
        {
            ShowStatus(Loc.T("保存を取りやめました。", "Not saved."), true);
            return false;
        }
        try
        {
            _client.SetPriorityPolicy(policy);
            _saved = policy;
            ShowStatus(policy.Enabled ? Loc.T("保存しました。", "Saved.") : Loc.T("保存しました(無効のため、どのキーボードも止めません)。", "Saved (turned off, so no keyboard is stopped)."), false);
        }
        catch (Exception ex) when (ex is KbdLayerException or ArgumentException)
        {
            ShowStatus(ex.Message, true);
            return false;
        }
        LoadState();
        return true;
    }

    private bool ConfirmAllowlist()
    {
        return ChoiceBox.Confirm(_owner,
            Loc.T(("許可リストを有効にすると、登録していないキーボードは、挿しても入力できなくなります。\n\n" +
                   "・許可したキーボードを外すと、入力できるキーボードが無くなることがあります。そのときは、画面上のキーボードか、許可したキーボードで緊急解除の組み合わせを押してください。\n" +
                   "・VID/PID などの ID は、悪意のあるデバイスでも似せられます。完全な対策ではありません。\n\n" +
                   "有効にしてよいですか。"),
                  ("When the allowlist is on, keyboards that are not registered can't type even when plugged in.\n\n" +
                   "- If you unplug the allowed keyboards, no keyboard may be able to type. In that case, use the on-screen keyboard, or press the emergency release combination on an allowed keyboard.\n" +
                   "- IDs such as VID/PID can be imitated by a malicious device. This is not a complete protection.\n\n" +
                   "Turn it on?")),
            _owner.Title, StatusKind.Warn, Loc.T("有効にする", "Turn on"));
    }

    private void ShowStatus(string text, bool isError)
    {
        StatusStyle.ShowMessage(null, _status, isError ? StatusKind.Error : StatusKind.Ok, text);
    }

    private static Button Btn(string name, string text) =>
        new() { Name = name, Content = text, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(8, 2, 8, 2) };

    private static TextBlock Heading(string text) =>
        new() { Text = text, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 4) };

    private static StackPanel ButtonRow(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        foreach (var b in buttons) row.Children.Add(b);
        return row;
    }
}
