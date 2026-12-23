using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Kasane.Interop;
using Kasane.Layout;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>チャタリング防止（キーごとに、離してから指定の時間内に来た押下をドライバが捨てる）の編集。2026-12-23。</summary>
public sealed class DebounceEditorWindow : IdListEditorWindow
{
    private readonly KeymapProject _project;
    private readonly KeyboardLayout _layout;
    private readonly Func<int, DebounceStatus?>? _readStatus;
    private readonly DebounceDef?[] _defs = new DebounceDef?[KbdLayerClient.MaxDebounceCount];
    // 時間の欄に数字以外が書いてある番号（TimeMs は 0 にして、検証でエラーにする）と、書いた文字。
    private readonly Dictionary<int, string> _timeText = new();

    public List<DebounceDef> Result { get; private set; } = new();

    protected override string HelpTopic => HelpTopics.Debounce;

    /// <param name="readStatus">ドライバから、番号の今の登録と捨てた回数を読む。キーボードがつながっていなければ null。</param>
    public DebounceEditorWindow(KeymapProject project, KeyboardLayout layout, Func<int, DebounceStatus?>? readStatus)
        : base(Loc.T("チャタリング防止", "Debounce"), KbdLayerClient.MaxDebounceCount)
    {
        _project = project;
        _layout = layout;
        _readStatus = readStatus;
        foreach (var d in project.Debounces)
            if (d.Id >= 0 && d.Id < _defs.Length)
            {
                _defs[d.Id] = Copy(d, d.Id);
                LoadDisabled(d.Id, d.Disabled);
            }
        LoadNames(project.DebounceNames);
    }

    private static DebounceDef Copy(DebounceDef d, int id) => new() { Id = id, Slot = d.Slot, TimeMs = d.TimeMs };

    protected override bool CanReorder => true;
    protected override void ClearItem(int id) { _defs[id] = null; _timeText.Remove(id); }
    protected override void CopyItem(int from, int to)
    {
        _defs[to] = _defs[from] is { } d ? Copy(d, to) : null;
        if (_timeText.TryGetValue(from, out var t)) _timeText[to] = t; else _timeText.Remove(to);
    }
    protected override void SwapItems(int a, int b)
    {
        (_defs[a], _defs[b]) = (_defs[b], _defs[a]);
        if (_defs[a] != null) _defs[a]!.Id = a;
        if (_defs[b] != null) _defs[b]!.Id = b;
        bool hasA = _timeText.Remove(a, out var ta), hasB = _timeText.Remove(b, out var tb);
        if (hasA) _timeText[b] = ta!;
        if (hasB) _timeText[a] = tb!;
    }

    // 1つのキーは1件だけなので、複製したものは無効にしておく（コンボと同じ）。
    protected override void OnDuplicated(int id) => SetDisabled(id, true);

    protected override string? DuplicatedNote(int id) =>
        Loc.T($"チャタリング防止{id}に複製しました。同じキーは1件しか使えないので、無効にしてあります。キーを変えてから、「無効にする」を外してください。",
              $"Duplicated to debounce {id}. A key can be used only once, so it is disabled. Change its key, then clear \"Disable\".");

    private string SlotName(int slot) => slot >= 0 && slot < _layout.Slots.Count ? _layout.Slots[slot].PrintedLabel : "?";

    protected override string Summary(int id) => _defs[id] is { } d ? $"{SlotName(d.Slot)} — {TimeText(id)}ms" : "";

    private string TimeText(int id) =>
        _timeText.TryGetValue(id, out var t) ? t : (_defs[id]?.TimeMs ?? KbdLayerClient.DefaultDebounceMs).ToString(CultureInfo.InvariantCulture);

    protected override void ShowDetail(int id)
    {
        var items = new List<string> { Loc.T("(未使用)", "(unused)") };
        items.AddRange(_layout.Slots.Select(s => s.Description));
        var key = new ComboBox { Name = "DebounceKeyCombo", Width = 300, ItemsSource = items, IsEditable = false, SelectedIndex = (_defs[id]?.Slot ?? -1) + 1 };
        var time = new TextBox { Name = "DebounceTimeBox", Text = TimeText(id), Width = 60 };
        var timeRow = new StackPanel { Orientation = Orientation.Horizontal };
        timeRow.Children.Add(time);
        timeRow.Children.Add(new TextBlock
        {
            Text = Loc.T($"ミリ秒({KbdLayerClient.MinDebounceMs}〜{KbdLayerClient.MaxDebounceMs})", $"ms ({KbdLayerClient.MinDebounceMs}-{KbdLayerClient.MaxDebounceMs})"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
        });
        var count = new TextBlock { Name = "DebounceCountText", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
        var refresh = new Button { Name = "DebounceRefreshButton", Content = Loc.T("更新", "Refresh"), MinWidth = 56, Margin = new Thickness(0, 0, 10, 0), IsEnabled = _readStatus != null };
        var countRow = new StackPanel { Orientation = Orientation.Horizontal };
        countRow.Children.Add(refresh);
        countRow.Children.Add(count);

        void Changed()
        {
            if (key.SelectedIndex <= 0) { _defs[id] = null; _timeText.Remove(id); }
            else
            {
                bool number = int.TryParse(time.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int ms);
                if (number) _timeText.Remove(id); else _timeText[id] = time.Text.Trim();
                _defs[id] = new DebounceDef { Id = id, Slot = key.SelectedIndex - 1, TimeMs = number ? ms : 0 };
            }
            RefreshItem(id);
            var errors = new List<string>();
            Check(id, errors);
            ShowValidation(errors.Count == 0 ? "OK" : string.Join("\n", errors), errors.Count > 0);
            count.Text = StatusText(id);
        }
        key.SelectionChanged += (_, _) => Changed();
        time.TextChanged += (_, _) => Changed();
        refresh.Click += (_, _) => count.Text = StatusText(id);

        Detail.Children.Add(Row(Loc.T("キー", "Key"), key));
        Detail.Children.Add(Row(Loc.T("時間", "Time"), timeRow));
        Detail.Children.Add(Row(Loc.T("捨てた回数", "Dropped"), countRow));
        count.Text = StatusText(id);
    }

    // 捨てた回数の表示。ドライバに登録されている内容が、画面の内容と同じときだけ数を出す（違うキーの数に見えないように）。
    private string StatusText(int id)
    {
        if (_defs[id] is not { } d) return "";
        if (_readStatus == null) return Loc.T("キーボードを接続すると表示します", "Shown when the keyboard is connected");
        DebounceStatus? s;
        try { s = _readStatus(id); }
        catch (KbdLayerException) { return Loc.T("読み取れません(1.04 以降のドライバが必要です)", "Not available (needs driver version 1.04 or later)"); }
        var entry = ProjectService.DebounceToEntry(_project, _layout, d, new List<string>());
        if (s == null || entry == null || s.Entry != entry)
            return Loc.T("「キーボードに適用」すると数え始めます", "Counting starts after you apply to the keyboard");
        if (s.DropCount == 0) return Loc.T("0 回", "0 times");
        string shortest = (s.ShortestIntervalUs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);
        return Loc.T($"{s.DropCount} 回(最短の間隔 {shortest}ms)", $"{s.DropCount} times (shortest interval {shortest} ms)");
    }

    private void Check(int id, List<string> errors)
    {
        if (_defs[id] is { } d) ProjectService.DebounceToEntry(_project, _layout, d, errors);
    }

    // 有効な件どうしで、同じキーが重なっていれば、その組を返す。
    private IEnumerable<string> Duplicates() =>
        _defs.Where(d => d != null && !Disabled[d.Id]).GroupBy(d => d!.Slot).Where(g => g.Count() > 1)
             .Select(g => Loc.T($"「{SlotName(g.Key)}」がチャタリング防止{string.Join("と", g.Select(d => d!.Id))}に使われています(1つのキーは1件だけです)",
                                $"\"{SlotName(g.Key)}\" is used in debounce {string.Join(" and ", g.Select(d => d!.Id))} (a key can be used only once)"));

    protected override void OnItemEnabled(int id)
    {
        var errors = new List<string>();
        Check(id, errors);
        errors.AddRange(Duplicates());
        ShowValidation(errors.Count == 0 ? "OK" : string.Join("\n", errors), errors.Count > 0);
    }

    protected override bool ValidateAll(out string error)
    {
        var errors = new List<string>();
        foreach (var d in _defs.Where(d => d != null && !Disabled[d.Id])) Check(d!.Id, errors);
        errors.AddRange(Duplicates());
        error = string.Join("\n", errors);
        if (errors.Count > 0) return false;
        Result = _defs.Where(d => d != null).Select(d => { d!.Disabled = Disabled[d.Id]; return d; }).ToList();
        return true;
    }
}
