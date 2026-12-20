using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kasane.Interop;
using Kasane.Keycodes;
using Kasane.Model;

namespace Kasane.Views;

/// <summary>
/// マクロ（MACRO(n)キーで順にタップするキー列）の編集。キー列のほかに、平文のテキストを書く方式（テキストマクロ）を選べる。
/// テキストは、キーボードの出力配列（JIS / US など）で、適用のときにキーへ翻訳する。
/// </summary>
public sealed class MacroEditorWindow : IdListEditorWindow
{
    private readonly string[] _texts = new string[KbdLayerClient.MaxMacroCount];
    /// <summary>テキストマクロか（<see cref="_texts"/> が平文のテキスト）。false ならキー列。</summary>
    private readonly bool[] _isText = new bool[KbdLayerClient.MaxMacroCount];
    private string? _layoutId;
    private readonly string _layoutName;

    public List<MacroDef> Result { get; private set; } = new();
    /// <summary>出力配列の指定（<see cref="KeymapProject.TextLayout"/>。自動なら null）。</summary>
    public string? ResultTextLayout { get; private set; }

    /// <summary>一覧・選択画面に出す、マクロの中身の短い表記（テキストマクロは原文を引用符つきで、1 行目まで）。</summary>
    public static string Describe(MacroDef m)
    {
        if (m.Text == null) return string.Join(" ", m.Keys);
        if (m.Text.Length == 0) return "";
        return "\"" + Shorten(m.Text) + "\"";
    }

    private static string Shorten(string text)
    {
        string line = text.Replace("\r", "").Replace("\n", "↵");
        return line.Length > 40 ? line[..40] + "…" : line;
    }

    protected override string HelpTopic => HelpTopics.Macro;

    public MacroEditorWindow(IEnumerable<MacroDef> macros, IReadOnlyDictionary<int, string>? names = null,
                             string? textLayout = null, string layoutName = "")
        : base(Loc.T("マクロ", "Macro"), KbdLayerClient.MaxMacroCount)
    {
        _layoutName = layoutName;
        _layoutId = string.IsNullOrWhiteSpace(textLayout) || string.Equals(textLayout, TextLayoutTable.AutoId, StringComparison.OrdinalIgnoreCase) ? null : textLayout;
        ResultTextLayout = _layoutId;
        for (int i = 0; i < _texts.Length; i++) _texts[i] = "";
        foreach (var m in macros)
            if (m.Id >= 0 && m.Id < _texts.Length)
            {
                _isText[m.Id] = m.Text != null;
                _texts[m.Id] = m.Text ?? string.Join(" ", m.Keys);
                LoadDisabled(m.Id, m.Disabled);
            }
        LoadNames(names);
    }

    protected override string Summary(int id) =>
        _isText[id] && _texts[id].Length > 0 ? "\"" + Shorten(_texts[id]) + "\"" : _isText[id] ? "" : _texts[id];

    protected override RefKind? ReferenceKind => RefKind.Macro;
    protected override void ClearItem(int id) { _texts[id] = ""; _isText[id] = false; }
    protected override void CopyItem(int from, int to) { _texts[to] = _texts[from]; _isText[to] = _isText[from]; }
    protected override void SwapItems(int a, int b)
    {
        (_texts[a], _texts[b]) = (_texts[b], _texts[a]);
        (_isText[a], _isText[b]) = (_isText[b], _isText[a]);
    }

    /// <summary>最初の空き番号を選ぶ（中身は利用者が書く）。空き番号が無ければ -1。</summary>
    public int StartNew()
    {
        int id = FreeId();
        if (id >= 0) ShowId(id);
        return id;
    }

    protected override string? InsertKind => "MACRO";

    /// <summary>編集中の内容から、名前か中身があるマクロの一覧を作る（他の画面の「マクロ...」の選択肢になる）。</summary>
    public IReadOnlyList<MacroInfo> Snapshot()
    {
        var list = new List<MacroInfo>();
        for (int i = 0; i < _texts.Length; i++)
            if (_texts[i].Length > 0 || !string.IsNullOrWhiteSpace(Names[i]))
                list.Add(new MacroInfo(i, Names[i], Summary(i), "MACRO", Disabled[i]));
        return list;
    }

    // 一覧の行のダブルクリック: 他の画面（コンボ・タップダンス・キー置換・キーの割り当て）で最後に選んだ入力欄へ MACRO(n) を入れる。
    protected override void OnItemActivated(int id) => InsertIntoOtherWindow(id);

    private void InsertIntoOtherWindow(int id)
    {
        if (Summary(id).Length == 0)
        {
            ShowValidation(Loc.T("中身が空のマクロは入れられません。", "An empty macro cannot be inserted."), isError: true);
            return;
        }
        bool ok = MacroInsert.TryInsert($"MACRO({id})", out var reason);
        UpdateInsertHint();
        ShowValidation(ok ? Loc.T($"MACRO({id}) を入れました。", $"Inserted MACRO({id}).") : reason, isError: !ok);
    }

    /// <summary>今の出力配列の翻訳表（見つからなければ null）。</summary>
    private TextLayoutTable? CurrentTable(out string? error) => ProjectService.ResolveTextLayout(_layoutId, _layoutName, out error);

    private void Revalidate(int id, TextBlock preview)
    {
        var errors = new List<string>();
        var table = CurrentTable(out string? tableError);
        if (_isText[id] && tableError != null) errors.Add(tableError);
        var steps = ProjectService.MacroSteps(ToDef(id), table, errors);
        ShowValidation(errors.Count == 0 ? "OK" : string.Join("\n", errors), errors.Count > 0);
        if (_isText[id] && _texts[id].Length > 0)
        {
            string keys = string.Join(" ", ProjectService.MacroTokensFromSteps(steps));
            preview.Text = Loc.T($"キー: {keys}\n{steps.Count}/{KbdLayerClient.MaxMacroSteps} ステップ", $"Keys: {keys}\n{steps.Count}/{KbdLayerClient.MaxMacroSteps} steps");
        }
        else preview.Text = _texts[id].Length > 0 ? $"{steps.Count}/{KbdLayerClient.MaxMacroSteps} " + Loc.T("ステップ", "steps") : "";
    }

    private UIElement LayoutRow(Action onChanged)
    {
        var combo = new ComboBox { Name = "TextLayoutBox", Width = 220 };
        var tables = TextLayoutTable.ListAvailable();
        var autoTable = ProjectService.ResolveTextLayout(null, _layoutName, out _);
        combo.Items.Add(Loc.T($"自動({autoTable?.Name ?? "?"})", $"Auto ({autoTable?.Name ?? "?"})"));
        foreach (var t in tables) combo.Items.Add(t.Name + (t.FilePath != null ? " *" : ""));
        int selected = _layoutId == null ? 0 : tables.ToList().FindIndex(t => string.Equals(t.Id, _layoutId, StringComparison.OrdinalIgnoreCase)) + 1;
        if (selected == 0 && _layoutId != null)
        {
            combo.Items.Add(Loc.T($"{_layoutId}(見つかりません)", $"{_layoutId} (not found)"));
            selected = combo.Items.Count - 1;
        }
        combo.SelectedIndex = selected;
        combo.SelectionChanged += (_, _) =>
        {
            int i = combo.SelectedIndex;
            _layoutId = i <= 0 ? null : i - 1 < tables.Count ? tables[i - 1].Id : _layoutId;
            ResultTextLayout = _layoutId;
            onChanged();
        };
        combo.ToolTip = Loc.T("テキストマクロの文字を、どの配列のキーに翻訳するかを決めます。キーボード全体の設定です。* は、自分で足した配列です",
                              "The layout used to translate the characters of text macros into keys. This applies to the whole keyboard. * marks a layout you added");

        var folder = new Button
        {
            Name = "TextLayoutFolderButton",
            Content = Loc.T("フォルダを開く", "Open folder"),
            Margin = new Thickness(6, 0, 0, 0),
            Padding = new Thickness(8, 1, 8, 1),
            ToolTip = Loc.T("自分で足す配列(JSON)を置くフォルダ(text-layouts)を開きます", "Opens the folder (text-layouts) for layouts (JSON) you add"),
        };
        folder.Click += (_, _) =>
        {
            try
            {
                string dir = TextLayoutTable.UserDirectory();
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                ShowValidation(ex.Message, isError: true);
            }
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(combo);
        panel.Children.Add(folder);
        return Row(Loc.T("出力配列", "Text layout"), panel);
    }

    protected override void ShowDetail(int id)
    {
        var preview = new TextBlock { Margin = new Thickness(110, 4, 0, 0), FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap, MaxWidth = 520 };

        // 方式: キー列 / テキスト。切り替えるときは、中身を変換する。
        var mode = new ComboBox { Name = "MacroModeBox", Width = 140 };
        mode.Items.Add(Loc.T("キー列", "Keys"));
        mode.Items.Add(Loc.T("テキスト", "Text"));
        mode.SelectedIndex = _isText[id] ? 1 : 0;
        mode.ToolTip = Loc.T("キー列: 押すキーを並べます。テキスト: 打ちたい文字をそのまま書きます(配列に合わせてキーに翻訳します)",
                             "Keys: list the keys to press. Text: write the characters as they are (translated into keys for the layout)");
        Detail.Children.Add(Row(Loc.T("方式", "Mode"), mode));
        bool switching = false;
        mode.SelectionChanged += (_, _) =>
        {
            if (switching) return;
            bool toText = mode.SelectedIndex == 1;
            if (toText == _isText[id]) return;
            if (!SwitchMode(id, toText)) { switching = true; mode.SelectedIndex = _isText[id] ? 1 : 0; switching = false; return; }
            ShowId(id);
        };

        var box = KeycodeBox(_texts[id], "MacroBox");
        box.Width = 380;
        box.TextChanged += (_, _) =>
        {
            _texts[id] = _isText[id] ? box.Text : box.Text.Trim();
            RefreshItem(id);
            NoteEdited(id);
            Revalidate(id, preview);
        };
        if (_isText[id])
        {
            box.FontFamily = new FontFamily(); // 文字を書くので、等幅にしない
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.MinHeight = 60;
            box.MaxHeight = 140;
            box.ToolTip = Loc.T("打ちたい文字を書きます。キーは {KC_ENTER}・{LCTL(KC_V)} のように {} で囲みます。改行は Enter、Tab の文字は Tab キーになります",
                                "Write the characters to type. Write keys in {} like {KC_ENTER} or {LCTL(KC_V)}. A line break becomes Enter, and a tab character becomes the Tab key");
            Detail.Children.Add(Row(Loc.T($"マクロ {id}", $"Macro {id}"), KeycodeField.Wrap(box, append: true, putOverride: token =>
            {
                string piece = KanaOutput.Key(token);
                int at = Math.Min(box.CaretIndex, box.Text.Length);
                box.Text = box.Text.Insert(at, piece);
                box.CaretIndex = at + piece.Length;
            })));
            Detail.Children.Add(LayoutRow(() => Revalidate(id, preview)));
        }
        else
        {
            Detail.Children.Add(Row(Loc.T($"マクロ {id}", $"Macro {id}"), KeycodeField.Wrap(box, append: true)));
        }
        Detail.Children.Add(preview);
        Revalidate(id, preview);
        if (_texts[id].Length == 0) ShowValidation("", false);

        var insert = new System.Windows.Controls.Button
        {
            Name = "InsertMacroButton",
            Content = Loc.T($"他の画面の入力欄に MACRO({id}) を入れる", $"Insert MACRO({id}) into the field in the other window"),
            Margin = new System.Windows.Thickness(110, 8, 0, 0),
            Padding = new System.Windows.Thickness(10, 3, 10, 3),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            ToolTip = Loc.T("ほかの画面で最後に選んだ入力欄へ入れます", "Inserts it into the field you last selected in another window"),
        };
        insert.Click += (_, _) => InsertIntoOtherWindow(id);
        Detail.Children.Add(insert);
        InsertButton = insert;
        UpdateInsertHint();
    }

    /// <summary>方式を切り替えて、中身を変換する。変換できなければ、理由を出して false（切り替えない）。</summary>
    private bool SwitchMode(int id, bool toText)
    {
        if (toText)
        {
            var tokens = _texts[id].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var table = CurrentTable(out _);
            _texts[id] = table != null ? TextMacro.FromTokens(tokens, table) : string.Concat(tokens.Select(KanaOutput.Key));
            _isText[id] = true;
        }
        else
        {
            var def = ToDef(id);
            var errors = new List<string>();
            var table = CurrentTable(out string? tableError);
            if (tableError != null) errors.Add(tableError);
            ProjectService.MacroSteps(def, table, errors);
            if (errors.Count > 0)
            {
                ShowValidation(Loc.T("キー列にできません。\n", "Cannot convert to keys.\n") + string.Join("\n", errors), isError: true);
                return false;
            }
            _texts[id] = string.Join(" ", ProjectService.EffectiveMacroTokens(_layoutId, _layoutName, def));
            _isText[id] = false;
        }
        RefreshItem(id);
        return true;
    }

    private MacroDef ToDef(int id) => _isText[id]
        ? new MacroDef { Id = id, Text = _texts[id], Disabled = Disabled[id] }
        : new MacroDef
        {
            Id = id,
            Keys = _texts[id].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList(),
            Disabled = Disabled[id],
        };

    protected override void OnItemEnabled(int id)
    {
        var errors = new List<string>();
        var table = CurrentTable(out string? tableError);
        if (_isText[id] && tableError != null) errors.Add(tableError);
        ProjectService.MacroSteps(ToDef(id), table, errors);
        ShowValidation(errors.Count == 0 ? "OK" : string.Join("\n", errors), errors.Count > 0);
    }

    protected override bool ValidateAll(out string error)
    {
        var errors = new List<string>();
        var result = new List<MacroDef>();
        var table = CurrentTable(out string? tableError);
        bool tableErrorAdded = false;
        for (int i = 0; i < _texts.Length; i++)
        {
            if (_texts[i].Length == 0) continue;
            var def = ToDef(i);
            if (!def.Disabled)
            {
                if (def.Text != null && tableError != null && !tableErrorAdded) { errors.Add(tableError); tableErrorAdded = true; }
                ProjectService.MacroSteps(def, table, errors); // 無効のものは、検証しない
            }
            result.Add(def);
        }
        error = string.Join("\n", errors);
        if (errors.Count > 0) return false;
        Result = result;
        ResultTextLayout = _layoutId;
        return true;
    }
}
