using System.IO;
using System.Windows;
using Kasane.Interop;
using Kasane.Layout;
using Kasane.Model;

namespace Kasane.Views;

// 共有の設定とメインのキーボード（2026-12-02。調査は .plans/sharing-scope-behavior.md）。
//  - 共有の設定（すべてのキーボードで共有・同じ型番で共有）は、ドライバに保存先が 1 つだけある。キーボードごとの project.json は共有されない。
//  - メイン: 保存先ごとに 1 台。共有の設定は、メインで入れる。ほかのキーボードを選ぶと、メインの設定を読み取り専用で出す
//    （前は、そのキーボードの古い project.json が出て、そこで適用すると、共有の設定がその内容で置き換わった）。
//  - 適用は、同じ保存先の接続中のキーボード全部に送る（ドライバは、保存先を接続したときにしか読まないので、送らないと、
//    接続し直すまで古い設定のまま動く。前はフリー版のときだけ送っていた）。OFF も同じ。
//  - フリー版では、共有範囲の記録（DeviceBinding）も書く（ドライバはメモリの上だけ共有にするので、有料版に移って接続し直すと、
//    「同じ型番で共有」になって設定が効かなくなるため）。
public partial class MainWindow
{
    private EditorState _state = new();

    /// <summary>メイン以外のキーボードで、共有の設定（メインの設定）を読み取り専用で表示している。null なら、ふつうの表示。</summary>
    private SharedView? _sharedView;

    private sealed record SharedView(string StoreKey, uint MainId, string MainName);

    private bool ViewingShared => _sharedView != null;

    /// <summary>キーボードの保存先（共有しないなら null）。ドライバに聞けないときも null。</summary>
    private string? StoreKeyFor(uint uniqId)
    {
        if (_client == null || uniqId == 0) return null;
        try { return SharedStore.KeyFor(_client.GetDeviceScope(uniqId)); }
        catch (KbdLayerException) { return null; }
    }

    private string DeviceName(uint uniqId)
    {
        var d = CmbDevice.Items.OfType<DeviceInfo>().FirstOrDefault(x => x.UniqId == uniqId);
        if (d != null && d.UniqId != 0) return d.DisplayName;
        return KeyboardNameRules.DisplayName(uniqId, UserNameFor(uniqId), null, null);
    }

    private void SaveState() => _state.TrySave();

    /// <summary>メインの設定を読み取り専用で出しているとき、変えようとした操作を止めて、理由をステータス欄に出す。止めたら true。</summary>
    private bool BlockedBySharedView()
    {
        if (_sharedView is not { } v) return false;
        SetStatus(Loc.T($"この設定は「{v.MainName}」と共有しています。変えるときは、「{v.MainName}」を選ぶか、「このキーボードをメインにする」を押してください。",
                        $"These settings are shared with \"{v.MainName}\". To change them, select \"{v.MainName}\" or click \"Make this the main keyboard\"."),
                  StatusKind.Warn);
        return true;
    }

    /// <summary>
    /// 選んだキーボードが、メイン以外の共有のキーボードなら、メインの設定を読み取り専用で開いて true。
    /// メインの記録が古い（メインの project.json が無い・読めない）ときは、記録を消して false（ふつうに開く）。
    /// </summary>
    private bool TryOpenSharedView(DeviceInfo device)
    {
        string? key = StoreKeyFor(device.UniqId);
        if (key == null || _state.MainFor(key) is not uint main || main == device.UniqId) return false;

        KeymapProject? project = null;
        KeyboardLayout? layout = null;
        try
        {
            project = ProjectService.TryLoad(main);
            if (project != null && ProjectService.FindLayoutFile(project) is { } file) layout = KeyboardLayout.Load(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) { project = null; }
        if (project == null || layout == null)
        {
            _state.ClearMain(key);
            SaveState();
            return false;
        }

        ProjectService.NormalizeShape(project, layout);
        _sharedView = new SharedView(key, main, DeviceName(main));
        SetProject(project, layout, dirty: false);
        _autoSaveBlocked = false;
        UpdateSharedBanner();
        SetStatus(Loc.T($"{device.DisplayName}: 「{_sharedView.MainName}」と共有している設定を表示しています(このキーボードでは変えられません)。",
                        $"{device.DisplayName}: Showing the settings shared with \"{_sharedView.MainName}\" (they can't be changed on this keyboard)."));
        return true;
    }

    private void UpdateSharedBanner()
    {
        if (_sharedView is not { } v)
        {
            SharedMainBanner.Visibility = Visibility.Collapsed;
            return;
        }
        SharedMainBanner.Visibility = Visibility.Visible;
        TxtSharedMainMessage.Text = Loc.T($"この設定は「{v.MainName}」と共有しています。", $"These settings are shared with \"{v.MainName}\".");
        bool mainConnected = CmbDevice.Items.OfType<DeviceInfo>().Any(d => d.UniqId == v.MainId);
        BtnOpenMain.Content = Loc.T($"「{v.MainName}」を開く", $"Open \"{v.MainName}\"");
        BtnOpenMain.IsEnabled = mainConnected && CmbDevice.IsEnabled;
        BtnOpenMain.ToolTip = mainConnected ? null : Loc.T("このキーボードは接続されていません", "This keyboard is not connected");
        System.Windows.Controls.ToolTipService.SetShowOnDisabled(BtnOpenMain, true);
        BtnMakeMain.IsEnabled = CmbDevice.IsEnabled;
    }

    private void BtnOpenMain_Click(object sender, RoutedEventArgs e)
    {
        if (_sharedView is not { } v) return;
        var main = CmbDevice.Items.OfType<DeviceInfo>().FirstOrDefault(d => d.UniqId == v.MainId);
        if (main != null) CmbDevice.SelectedItem = main; // SelectionChanged で読み込む
    }

    /// <summary>メインの設定を、選んでいるキーボードの project.json に写し、このキーボードをメインにする。ドライバには書かない（中身は同じ）。</summary>
    private void BtnMakeMain_Click(object sender, RoutedEventArgs e)
    {
        if (_sharedView is not { } v || _project == null || SelectedDevice is not { UniqId: not 0 } device) return;
        try
        {
            string? ownName = null;
            try { ownName = ProjectService.TryLoad(device.UniqId)?.KeyboardName; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
            var copy = ProjectService.Clone(_project);
            copy.UniqId = device.UniqId;
            copy.HardwareId = device.HardwareId;
            copy.KeyboardName = ownName; // 名前は、このキーボードに付けたもの
            ProjectService.Save(copy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(Loc.T($"保存できませんでした: {ex.Message}", $"Could not save: {ex.Message}"), StatusKind.Error);
            return;
        }
        _state.SetMain(v.StoreKey, device.UniqId);
        SaveState();
        LoadProjectForSelectedDevice();
        SetStatus(Loc.T($"このキーボードをメインにしました。「{v.MainName}」の設定を写したので、ここで変えられます。",
                        $"This keyboard is now the main one. The settings of \"{v.MainName}\" were copied, so you can change them here."));
    }

    /// <summary>
    /// 適用して、同じ保存先の接続中のキーボードにも同じ設定を送る。保存先があれば、このキーボードをメインにする。
    /// フリー版では、共有範囲を共有に切り替え、記録も書く（<see cref="RecordGlobalBindingsForFreeEdition"/>）。
    /// 戻りは警告。<paramref name="shared"/> は送った台数、<paramref name="failed"/> は送れなかった台数。
    /// </summary>
    private List<string> ApplyAndShare(KeymapProject project, KeyboardLayout layout, out int shared, out int failed)
    {
        shared = 0;
        failed = 0;
        bool free = _client!.IsGlobalOnlyLicense();
        // フリー版では、共有のキーボードだけ機能が効く（ドライバが制限する）。共有の設定がまだ無ければ、今の設定がそこへ写る。
        if (free && _client.GetDeviceScope(project.UniqId).Binding != KbdLayerClient.BindingGlobal)
            _client.SetDeviceScope(project.UniqId, KbdLayerClient.BindingGlobal);

        var warnings = ProjectService.Apply(_client, project, layout);

        string? key = StoreKeyFor(project.UniqId);
        if (key != null)
        {
            foreach (var d in _client.ListDevices())
            {
                if (d.UniqId == project.UniqId) continue;
                try
                {
                    var scope = _client.GetDeviceScope(d.UniqId);
                    if (free && scope.Binding != KbdLayerClient.BindingGlobal)
                        scope = _client.SetDeviceScope(d.UniqId, KbdLayerClient.BindingGlobal);
                    if (SharedStore.KeyFor(scope) != key) continue;
                    var copy = ProjectService.Clone(project);
                    copy.UniqId = d.UniqId;
                    ProjectService.Apply(_client, copy, layout); // 相手の project.json は書かない（表示はメインから読む）
                    shared++;
                }
                catch (Exception ex) when (ex is KbdLayerException or InvalidOperationException)
                {
                    failed++;
                }
            }
            _state.SetMain(key, project.UniqId);
            SaveState();
        }
        if (free) RecordGlobalBindingsForFreeEdition();
        return warnings;
    }

    /// <summary>同じ保存先の、接続中のほかのキーボード（選んでいるキーボードは含まない）。</summary>
    private List<uint> OtherKeyboardsSharing(uint uniqId, string key)
    {
        var list = new List<uint>();
        if (_client == null) return list;
        try
        {
            foreach (var d in _client.ListDevices())
                if (d.UniqId != uniqId && StoreKeyFor(d.UniqId) == key) list.Add(d.UniqId);
        }
        catch (KbdLayerException) { }
        return list;
    }

    /// <summary>
    /// 適用の前の確認。メインがまだ無い、または別のキーボードがメインのとき、同じ保存先のほかのキーボードの設定を置き換えることを確かめる。
    /// 続けてよければ true。
    /// </summary>
    private bool ConfirmReplaceShared(uint uniqId)
    {
        string? key = StoreKeyFor(uniqId);
        if (key == null || _state.MainFor(key) == uniqId) return true;
        int others = OtherKeyboardsSharing(uniqId, key).Count;
        if (others == 0) return true;
        return MessageBox.Show(this,
            Loc.T($"このキーボードの設定で、共有している {others} 台のキーボードの設定を置き換えます。\n" +
                  "このキーボードが、共有の設定を入れるキーボード(メイン)になります。続けますか？",
                  $"The settings of {others} keyboard(s) sharing these settings will be replaced with this keyboard's settings.\n" +
                  "This keyboard becomes the one where the shared settings are made (the main keyboard). Continue?"),
            DialogCaption, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
    }

    /// <summary>OFF を、同じ保存先の接続中のキーボード全部にかける（ドライバは ON/OFF も保存先に 1 つしか持たない）。戻りは OFF にした台数。</summary>
    private int TurnOffSharing(uint uniqId)
    {
        _client!.SetEnabled(uniqId, false);
        int count = 1;
        string? key = StoreKeyFor(uniqId);
        if (key == null) return count;
        foreach (uint other in OtherKeyboardsSharing(uniqId, key))
        {
            try { _client.SetEnabled(other, false); count++; }
            catch (KbdLayerException) { }
        }
        return count;
    }

    /// <summary>
    /// フリー版: 共有範囲の記録が無い、接続中のキーボードを、「すべてのキーボードで共有」として記録する（管理者のときだけ）。
    /// ドライバはフリー版のとき、接続したキーボードをメモリの上だけ共有にし、記録（DeviceBinding）を書かない。記録が無いと、
    /// 有料版に移って接続し直したとき「同じ型番で共有」になり、その保存先が空なら設定が効かなくなる。
    /// </summary>
    private void RecordGlobalBindingsForFreeEdition()
    {
        if (_client == null || IsReadOnly) return;
        try
        {
            var store = PersistedSettings.OpenLocalMachine();
            foreach (var d in _client.ListDevices())
            {
                // 記録の無いキーボードだけ書く。有料版のときに選んだ範囲（同じ型番で共有・この 1 台だけ）の記録は残す
                // （フリー版の間はドライバが共有として扱い、有料版に戻ったときに、その範囲に戻る）。
                uint instanceKey = _client.GetDeviceScope(d.UniqId).InstanceKey;
                if (instanceKey == 0 || store.ReadDeviceBinding(instanceKey) != null) continue;
                store.WriteDeviceBinding(instanceKey, KbdLayerClient.BindingGlobal);
            }
        }
        catch (Exception ex) when (ex is KbdLayerException or IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
        {
            // 記録できなくても、今は動く（次に適用したとき、もう一度書く）。
        }
    }

    /// <summary>
    /// 共有範囲を変えたあと（設定ダイアログ）。ドライバは切り替えでメモリを読み直さないので、変更先にメインがいれば、その設定をこのキーボードに入れる。
    /// メインがいなければ、このキーボードをメインにして、同じ保存先のほかのキーボードにも入れるかを確かめる。
    /// </summary>
    private void AfterScopeChanged(uint uniqId)
    {
        string? key = StoreKeyFor(uniqId);
        _state.ClearMainsOf(uniqId, key); // 前の保存先のメインだったら、その記録を消す
        SaveState();
        if (key == null || !CanWrite) { LoadProjectForSelectedDevice(); return; }

        if (_state.MainFor(key) is uint main && main != uniqId && ApplySavedProjectTo(main, uniqId) is null)
        {
            LoadProjectForSelectedDevice(); // メインの設定を、読み取り専用で出す
            RefreshDeviceStatusOnly();
            SetStatus(Loc.T($"共有範囲を変えました。「{DeviceName(main)}」と共有している設定を、このキーボードにも入れました。",
                            $"Changed the sharing scope. The settings shared with \"{DeviceName(main)}\" were also applied to this keyboard."));
            return;
        }

        // メインがいない（または、メインの設定を入れられなかった）: このキーボードの設定で、共有の設定をそろえる。
        if (_project == null || _layout == null || ViewingShared) { LoadProjectForSelectedDevice(); return; }
        int others = OtherKeyboardsSharing(uniqId, key).Count;
        var r = MessageBox.Show(this,
            Loc.T("共有範囲を変えました。このキーボードの設定を、共有の設定にしますか？\n" +
                  (others > 0 ? $"共有している {others} 台のキーボードにも、同じ設定を入れます。\n" : "") +
                  "\nはい: このキーボードの設定にする(このキーボードがメインになります)　／　いいえ: 今は変えない",
                  "Changed the sharing scope. Use this keyboard's settings as the shared settings?\n" +
                  (others > 0 ? $"The same settings will also be applied to {others} keyboard(s) sharing them.\n" : "") +
                  "\nYes: use this keyboard's settings (this keyboard becomes the main one) / No: don't change them now"),
            DialogCaption, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes) ApplyCurrent(confirm: false);
        else RefreshDeviceStatusOnly();
    }

    /// <summary>保存済みの設定（<paramref name="sourceId"/> の project.json）を、<paramref name="targetId"/> のキーボードへ入れる。失敗の理由を返す（成功は null）。</summary>
    private string? ApplySavedProjectTo(uint sourceId, uint targetId)
    {
        try
        {
            var project = ProjectService.TryLoad(sourceId);
            if (project == null) return Loc.T("保存済みの設定が見つかりません", "The saved settings were not found");
            var file = ProjectService.FindLayoutFile(project);
            var layout = file != null ? KeyboardLayout.Load(file) : null;
            if (layout == null) return Loc.T($"レイアウト「{project.LayoutName}」が見つかりません", $"Layout \"{project.LayoutName}\" was not found");
            ProjectService.NormalizeShape(project, layout);
            project.UniqId = targetId;
            ProjectService.Apply(_client!, project, layout);
            return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or KbdLayerException or IOException or System.Text.Json.JsonException)
        {
            return ex.Message;
        }
    }
}
