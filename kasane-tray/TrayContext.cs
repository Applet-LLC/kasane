using Kasane.Interop;
using Kasane.Model;

namespace Kasane.Tray;

/// <summary>
/// トレイアイコンとメニュー。
///  - 左クリック: エディタ（kasane.exe）を開く（起動済みなら前面へ）。
///  - 右クリックのメニュー（上から）: 設定（＝エディタを開く）／一時停止（チェック付き。全キーボードをOFFにし、再開で戻す）／
///    レイヤー（サブメニュー。手でレイヤー 1〜15 を入れ切りする。チェックは今有効なレイヤー）／ライセンス（ライセンス管理を開く）／終了（トレイを終える。一時停止中でも、停止のまま終了する）。
///  - ツールチップに、動作中・一時停止中・ドライバに接続できない、を出す。状態はタイマーで読み直す。
///  - IME連動（<see cref="ImeLinkHost"/>）: IMEが日本語入力モードのときだけNICOLAのレイヤーを自動で立てる。メニューは変えず、
///    ON/OFFはエディタの設定（NICOLAのタブ）で選ぶ。ツールチップにNICOLAの状態を足す。
///  - 前面のアプリの規則（アプリ別レイヤー・リマップOFF）も <see cref="ImeLinkHost"/> の中で動かす（helper.json）。
/// UI Automation（kasane.Tests/UiAutomation/T10-TrayMenu.ps1）では、メニュー項目は表示名（設定・一時停止・ライセンス・終了）で探す
/// （ToolStripの項目のNameは、UIAのAutomationIdにはならない）。
/// </summary>
public sealed class TrayContext : ApplicationContext
{
    private const int PollIntervalMs = 3000;

    private readonly PauseController _pause;
    private readonly AutoOffController _autoOff;
    private volatile bool _autoOffMode = true; // TrayConfig.RemapOnlyWhileTrayRuns の最新の値（ログオフの通知は別スレッドで来るため）
    private bool _autoOffShutdownDone;
    private readonly NotifyIcon _notifyIcon;
    private readonly TrayIconPromoter? _promoter; // タスクバーの設定で、アイコンを初回だけ「表に表示」にする
    private DesktopViewApplier? _desktopView; // デスクトップのアイコンの表示方法を合わせている最中のもの（設定が無ければ null）
    private int? _desktopViewApplied;        // 最後に反映を始めた DesktopViewMode（設定が変わったかを見るため）
    private readonly ContextMenuStrip _menu = new();
    private static readonly string PauseText = Loc.T("一時停止(&P)", "&Pause");
    private static readonly string LayersText = Loc.T("レイヤー(&L)", "&Layers");
    private readonly ToolStripMenuItem _settingsItem = new(Loc.T("設定/エディタ(&S)", "&Settings/Editor")) { Name = "TraySettings" };
    private readonly ToolStripMenuItem _pauseItem = new(PauseText) { Name = "TrayPause" };
    private readonly ToolStripMenuItem _layerItem = new(LayersText) { Name = "TrayLayers" };
    private readonly ToolStripMenuItem _licenseItem = new(Loc.T("ライセンス(&I)", "L&icense")) { Name = "TrayLicense" };
    // 保存先に書けないときだけ出す（管理者保護で、トレイが昇格していない ADMIN_ユーザー名 として動くとき。kasane.exe --ensure-data-acl を昇格して実行する）。
    private readonly ToolStripMenuItem _fixAccessItem = new(Loc.T("保存先の権限を直す(&F)…", "&Fix data folder access…")) { Name = "TrayFixDataAccess", Visible = false };
    private readonly ToolStripMenuItem _helpItem = new(Loc.T("ヘルプ(&H)", "&Help")) { Name = "TrayHelp" };
    private readonly ToolStripMenuItem _aboutItem = new(Loc.T("バージョン情報(&A)", "&About")) { Name = "TrayAbout" };
    private readonly ToolStripMenuItem _exitItem = new(Loc.T("終了(&X)", "E&xit")) { Name = "TrayExit" };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = PollIntervalMs };

    private readonly Icon _normalIcon;
    private readonly Icon _pausedIcon;
    private readonly Icon _unavailableIcon;
    private readonly ImeLinkHost _imeLink;
    private readonly HelperHost _helper;
    private readonly Control _ui = new(); // 動作の実行スレッドから、UI スレッドへ処理を渡すため
    private readonly LayerWatchService _layerWatch;
    private readonly Dictionary<char, Icon> _badgeIcons = new(); // レイヤー番号つきのアイコン（最大16個。GDIハンドルを増やさないよう使い回す）
    private readonly HashSet<(uint UniqId, int Layer)> _menuHeld = new(); // 「レイヤー」メニューで立てたもの（他の入力源が立てたものと見分けるため）
    private volatile bool _showLayer = true;
    private volatile bool _notifyBalloon;       // 状態の変化をバルーンでも知らせる（tray.json の NotifyStateByBalloon）
    private TrayStatus? _announcedStatus;        // 最後に知らせた状態（変わったときだけ知らせるため）
    private int _announcedActive = -1;
    private LayerBadge? _layerBadge;
    private TraySnapshot _snapshot = new(TrayStatus.DriverUnavailable, 0, 0);

    public TrayContext()
    {
        _pause = new PauseController(new KbdLayerDriverAccess(), new JsonPauseStateStore());
        _autoOff = new AutoOffController(new KbdLayerDriverAccess(), new JsonAutoOffStore());
        _autoOffMode = TrayConfig.Load().RemapOnlyWhileTrayRuns;
        Microsoft.Win32.SystemEvents.SessionEnded += OnSessionEnded; // ログオフ・シャットダウン
        _imeLink = new ImeLinkHost();
        _ = _ui.Handle; // このスレッド（UI スレッド）にハンドルを作っておく
        _imeLink.StateChanged += RefreshStateSoon;
        _helper = new HelperHost(_imeLink, () =>
        {
            try { _ui.BeginInvoke(new Action(TogglePause)); }
            catch (InvalidOperationException) { /* 終了中 */ }
        });
        _helper.Notify = (text, warning) =>
        {
            try { _ui.BeginInvoke(new Action(() => ShowBalloon(3000, text, warning ? ToolTipIcon.Warning : ToolTipIcon.Info))); }
            catch (InvalidOperationException) { /* 終了中 */ }
        };

        _layerWatch = new LayerWatchService(new KbdLayerWatchSource(), () => _showLayer && _imeLink.SessionActive, OnLayersChanged, TrayLog.Write);

        _normalIcon = TrayIcons.Load();
        _pausedIcon = TrayIcons.Gray(_normalIcon, pauseMarks: true);
        _unavailableIcon = TrayIcons.Gray(_normalIcon, pauseMarks: false);

        // 「設定」は左クリックと同じ動作なので、既定の項目として太字にする（Windowsの慣習）。
        _settingsItem.Font = new Font(_settingsItem.Font, FontStyle.Bold);
        _settingsItem.Click += (_, _) => OpenEditor();
        _pauseItem.Click += (_, _) => TogglePause();
        _licenseItem.Click += (_, _) => Notify(AppLauncher.OpenOrActivate(AppLauncher.FindLicense(), Loc.T("ライセンス管理", "License manager")));
        _fixAccessItem.Click += (_, _) => FixDataFolderAccess();
        _helpItem.Click += (_, _) => Notify(ManualLocator.Open(AppContext.BaseDirectory)); // 英語の表示でも、同じマニュアルを開く
        _aboutItem.Click += (_, _) => AboutForm.ShowSingle();
        _exitItem.Click += (_, _) => ExitTray();
        _menu.Items.AddRange(new ToolStripItem[] { _settingsItem, _pauseItem, _layerItem, _licenseItem, _fixAccessItem, _helpItem, _aboutItem, new ToolStripSeparator(), _exitItem });
        _menu.Opening += (_, _) => { RefreshState(); RebuildLayerMenu(); UpdateLicenseItem(); TrayTheme.Apply(_menu); }; // 開く直前に、最新の状態にする（色のモードも）

        _notifyIcon = new NotifyIcon
        {
            Icon = _unavailableIcon,
            Text = AppInfo.NameWithVersion,
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenEditor();
        };

        if (Environment.ProcessPath is { } exePath)
        {
            _promoter = new TrayIconPromoter(exePath);
            _promoter.Start();
        }

        SyncDesktopView();

        _timer.Tick += (_, _) => { RefreshState(); SyncDesktopView(); };
        _timer.Start();
        StartPendingImport();
        CheckDataFolderAccess();
        RefreshState();
    }

    // 保存先（環境変数 KASANE のフォルダ）に取り込みファイルがあれば、設定の無いものだけ取り込む（kasane.exe --import-pending。画面は出ない）。
    // 接続中のキーボードに対応づけるので、あとから接続したキーボード分は、設定画面を開いたときにも調べる。
    private static void StartPendingImport()
    {
        try
        {
            string file = Path.Combine(Kasane.Model.HelperConfig.BaseDirectory, "kasane-import.json");
            if (!File.Exists(file)) return;
            string? exe = AppLauncher.FindEditor();
            if (exe == null) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "--import-pending")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            })?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            TrayLog.Write("import-pending: " + ex.Message);
        }
    }

    // メニューを開くときに、ドライバから直接読む（監視サービスは、アイコンの表示をオフにすると止まるため、頼らない。読み取り側のIOCTLで、すぐ返る）。
    private static IReadOnlyDictionary<uint, LayerState> ReadLayerStates()
    {
        var states = new Dictionary<uint, LayerState>();
        try
        {
            using var client = KbdLayerClient.TryOpen(out _);
            if (client == null) return states;
            foreach (var d in client.ListDevices().Where(d => d.UniqId != 0 && d.HasLayerMap))
                states[d.UniqId] = client.GetLayerState(d.UniqId);
        }
        catch (Exception ex) when (ex is KbdLayerException or InvalidOperationException or IOException) { /* 読めなければ、項目は出さない */ }
        return states;
    }

    // 「レイヤー」サブメニュー（B-5a）。開くたびに、ドライバから読んで作り直す。選ぶと、"action" の入力源でレイヤーを反転する（IME連動・規則と OR で合わさる）。
    private void RebuildLayerMenu()
    {
        _layerItem.DropDownItems.Clear();
        var states = ReadLayerStates();
        var keyboards = LayerMenuModel.Build(states, _menuHeld);
        _layerItem.Enabled = _snapshot.Status == TrayStatus.Running && keyboards.Count > 0;
        _layerItem.Text = LayersText + (_layerItem.Enabled ? "" : _snapshot.Status switch
        {
            TrayStatus.Paused => Loc.T("（一時停止中のため使えません）", " (unavailable while paused)"),
            TrayStatus.DriverUnavailable => Loc.T("（ドライバに接続できないため使えません）", " (unavailable: cannot connect to the driver)"),
            _ => Loc.T("（レイヤーを使うキーボードがないため使えません）", " (unavailable: no keyboard uses layers)"),
        });
        if (!_layerItem.Enabled || !_imeLink.SessionActive)
        {
            _menuHeld.Clear(); // 一時停止・ロックでは、メニューが立てたレイヤーは下ろされる（ActionLayerController）
            if (!_layerItem.Enabled) return;
        }
        // 実際に立っていないものは忘れる（取り消された・キーボードが外れた）。
        _menuHeld.RemoveWhere(h => !states.TryGetValue(h.UniqId, out var s) || (s.AppLayerMask >> h.Layer & 1) == 0);

        foreach (var kb in keyboards)
        {
            var target = keyboards.Count == 1 ? _layerItem : new ToolStripMenuItem(kb.Label) { Name = "TrayLayers_" + kb.UniqId.ToString("X8") };
            foreach (var item in kb.Items)
            {
                var entry = new ToolStripMenuItem(Loc.T($"レイヤー {item.Layer}", $"Layer {item.Layer}") + (item.Enabled ? "" : Loc.T("（ほかの設定で有効のため、ここからは切り替えできません）", " (on by another setting; cannot be changed here)"))) { Name = $"TrayLayer_{kb.UniqId:X8}_{item.Layer}", Checked = item.Checked, CheckOnClick = false, Enabled = item.Enabled };
                if (!item.Enabled) entry.AccessibleDescription = entry.ToolTipText = Loc.T("キーボードのレイヤー切り替え、IME 連動、アプリ別レイヤーのどれかで有効になっているので、ここからは無効にできません", "This layer is active through a keyboard layer switch, IME link, or a per-app layer, so it cannot be turned off here.");
                uint uniq = kb.UniqId;
                int layer = item.Layer;
                entry.Click += (_, _) =>
                {
                    if (!_menuHeld.Remove((uniq, layer))) _menuHeld.Add((uniq, layer));
                    _imeLink.RequestLayer(new LayerRequest(uniq, 0, new[] { layer }, LayerOp.Toggle));
                };
                target.DropDownItems.Add(entry);
            }
            if (target != _layerItem) _layerItem.DropDownItems.Add(target);
        }
    }

    // ライセンス管理（kasane-license.exe）が見つからないときは、「ライセンス」を出さない。メニューを開くたびに調べる。
    // 配布するインストーラーは、どの版のキーでも License Manager を入れるので、ふつうは常に出る。出ないのは、
    // ライセンス判定のない素のドライバの版（setup-pro。kasane-license.exe を入れない）だけ。
    private void UpdateLicenseItem()
    {
        _licenseItem.Visible = AppLauncher.FindLicense() != null;
        _fixAccessItem.Visible = !AdminProtection.CanWrite(HelperConfig.BaseDirectory);
    }

    // 起動時に保存先へ書けないと分かったら、バルーンで知らせる（メニューの「保存先の権限を直す」で直せる）。
    private void CheckDataFolderAccess()
    {
        if (AdminProtection.CanWrite(HelperConfig.BaseDirectory)) return;
        ShowBalloon(8000,
            Loc.T("設定の保存先に書き込めません。トレイのメニューの「保存先の権限を直す」で直せます。",
                  "Cannot write to the data folder. Use \"Fix data folder access\" in the tray menu."), ToolTipIcon.Warning);
        _notifyIcon.BalloonTipClicked += (_, _) => FixDataFolderAccess();
    }

    // 昇格して kasane.exe --ensure-data-acl を1回実行する（管理者保護では、認証の確認が1回出る）。終わったら、書けるようになったかを知らせる。
    private void FixDataFolderAccess()
    {
        string? exe = AppLauncher.FindEditor();
        if (exe == null)
        {
            Notify(Loc.T("エディタ（kasane.exe）が見つかりません", "Could not find the editor (kasane.exe)"));
            return;
        }
        try
        {
            var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "--ensure-data-acl")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
            });
            if (process == null) return;
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                process.Dispose();
                try { _ui.BeginInvoke(new Action(ReportDataFolderAccess)); }
                catch (InvalidOperationException) { /* 終了中 */ }
            };
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // 確認のダイアログで取り消された。何もしない。
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            TrayLog.Write("ensure-data-acl: " + ex.Message);
            Notify(Loc.T("保存先の権限を直せませんでした", "Could not fix access to the data folder"));
        }
    }

    private void ReportDataFolderAccess()
    {
        bool ok = AdminProtection.CanWrite(HelperConfig.BaseDirectory);
        TrayLog.Write("ensure-data-acl: " + AdminProtection.Describe(HelperConfig.BaseDirectory));
        if (ok) ShowBalloon(5000, Loc.T("保存先に書き込めるようになりました", "The data folder is now writable"), ToolTipIcon.Info);
        else Notify(Loc.T("保存先の権限を直せませんでした", "Could not fix access to the data folder"));
    }

    private void OpenEditor()
    {
        // 起動中（ウィンドウが出るまで）に押し直されても、2つ目を起動しない。
        if (StartingNotice.IsShowing) return;
        Notify(AppLauncher.OpenOrActivate(AppLauncher.FindEditor(), AppInfo.DisplayName,
            started => StartingNotice.ShowFor(started, Loc.T($"{AppInfo.DisplayName} のエディタを準備しています…", $"Starting {AppInfo.DisplayName} editor…"))));
    }

    /// <summary>失敗の理由があれば、バルーンで知らせる（スクリーンリーダーにも伝える）。</summary>
    private void Notify(string? error)
    {
        if (error != null) ShowBalloon(5000, error, ToolTipIcon.Warning);
    }

    /// <summary>
    /// 設定に関係なく出すバルーン（失敗・警告・操作の結果）。ナレーターはバルーンの内容を読み上げないので、
    /// 同じ文言を、スクリーンリーダーへも通知する（警告は、必ず読ませる）。
    /// </summary>
    private void ShowBalloon(int timeoutMs, string text, ToolTipIcon icon)
    {
        _notifyIcon?.ShowBalloonTip(timeoutMs, AppInfo.DisplayName, text, icon);
        TrayA11y.Announce(_ui, text, important: icon == ToolTipIcon.Warning);
    }

    private void TogglePause()
    {
        try
        {
            ApplySnapshot(_snapshot.Status == TrayStatus.Paused ? _pause.Resume() : _pause.Pause());
        }
        catch (Exception ex)
        {
            TrayLog.Write("TogglePause: " + ex);
            Notify(Loc.T($"一時停止・再開に失敗しました: {ex.Message}", $"Could not pause or resume: {ex.Message}"));
        }
    }

    // tray.json の DesktopViewMode が、最後に反映したものと変わっていたら、反映し直す（起動時の1回目も同じ経路）。
    // null（変えない）に戻したときは何もしない（デスクトップは今の表示のまま）。
    private void SyncDesktopView()
    {
        int? mode = TrayConfig.Load().DesktopViewMode;
        if (mode == _desktopViewApplied) return;
        _desktopViewApplied = mode;
        _desktopView?.Dispose();
        _desktopView = DesktopViewApplier.StartIfConfigured(mode);
    }

    private void RefreshState()
    {
        try
        {
            if (_imeLink.ReloadConfig()) _helper.OnConfigChanged();
            var config = TrayConfig.Load();
            // 表示言語が変わっていたら、新しい言語で起動し直す。
            if (config.UiLanguageValue != Kasane.Model.Loc.Setting && RestartForLanguage()) return;
            _showLayer = config.ShowLayerOnIcon;
            _notifyBalloon = config.NotifyStateByBalloon;
            _autoOffMode = config.RemapOnlyWhileTrayRuns;
            // 動いている間だけ有効にするモード: セッションが非アクティブなら OFF、アクティブなら（起動直後も）記録した分を ON に戻す。
            // 一時停止の判定より前に行う（起動直後に、戻す前の「リマップ中のキーボードなし」を見せないため）。
            if (!_autoOffShutdownDone) _autoOff.Tick(_autoOffMode, _imeLink.SessionActive, _pause.IsPaused); // 終了処理の後は、戻さない
            var snapshot = _pause.Refresh();
            _layerWatch.Sync(); // キーボードの増減・設定・セッションの変化に追従する
            ApplySnapshot(snapshot);
        }
        catch (Exception ex) { TrayLog.Write("Refresh: " + ex); } // 常駐中に落ちないよう、読み直しの失敗は記録だけにする
    }

    // 待機スレッドから呼ばれる。UI スレッドで表示を更新する。
    private void OnLayersChanged(IReadOnlyDictionary<uint, LayerState> states)
    {
        var badge = LayerDisplay.Compute(states, _imeLink.Status.KanaName);
        try
        {
            _ui.BeginInvoke(new Action(() =>
            {
                if (Equals(badge, _layerBadge)) return;
                _layerBadge = badge;
                ApplySnapshot(_snapshot);
                if (_snapshot.Status == TrayStatus.Running)
                    AnnounceState(badge == null ? Loc.T("基底のレイヤーに戻りました", "Back to the base layer") : Loc.T($"{badge.Text}に切り替わりました", $"Switched to {badge.Text}"), important: false);
            }));
        }
        catch (InvalidOperationException) { /* 終了中 */ }
    }

    /// <summary>状態の変化を、スクリーンリーダーへ知らせる。設定でオンなら、バルーンでも知らせる。</summary>
    private void AnnounceState(string text, bool important)
    {
        TrayA11y.Announce(_ui, text, important);
        if (_notifyBalloon) _notifyIcon?.ShowBalloonTip(3000, AppInfo.DisplayName, text, important ? ToolTipIcon.Warning : ToolTipIcon.Info);
    }

    // 一時停止・再開・ドライバの接続・リマップの停止（緊急解除を含む）が変わったときに知らせる。起動後の最初の状態は知らせない。
    private void AnnounceStateChange(TraySnapshot snapshot)
    {
        var previous = _announcedStatus;
        int previousActive = _announcedActive;
        _announcedStatus = snapshot.Status;
        _announcedActive = snapshot.ActiveCount;
        if (previous == null || _notifyIcon == null) return;
        if (previous != snapshot.Status)
        {
            switch (snapshot.Status)
            {
                case TrayStatus.Paused: AnnounceState(Loc.T("一時停止しました。キーボードは素通しです", "Paused. Keyboards pass keys through unchanged"), true); break;
                case TrayStatus.Running when previous == TrayStatus.Paused: AnnounceState(Loc.T("リマップを再開しました", "Remapping resumed"), false); break;
                case TrayStatus.DriverUnavailable: AnnounceState(Loc.T("ドライバに接続できません", "Cannot connect to the driver"), true); break;
                case TrayStatus.Running: AnnounceState(Loc.T("ドライバに接続しました", "Connected to the driver"), false); break;
            }
        }
        else if (snapshot.Status == TrayStatus.Running && previousActive > 0 && snapshot.ActiveCount == 0)
            AnnounceState(Loc.T("リマップ中のキーボードがなくなりました（緊急解除などでリマップが止まりました）", "No keyboards are being remapped now (remapping stopped, for example by an emergency release)"), true);
    }

    private Icon BadgeIcon(LayerBadge badge)
    {
        if (!_badgeIcons.TryGetValue(badge.Badge, out var icon))
            _badgeIcons[badge.Badge] = icon = TrayIcons.WithBadge(_normalIcon, badge.Badge);
        return icon;
    }

    private void ApplySnapshot(TraySnapshot snapshot)
    {
        _snapshot = snapshot;
        _imeLink.Paused = snapshot.Status == TrayStatus.Paused; // 一時停止中は、前面のアプリの規則を止める
        _pauseItem.Checked = snapshot.Status == TrayStatus.Paused;
        _pauseItem.Enabled = snapshot.CanTogglePause;
        _pauseItem.Text = PauseText + (snapshot.CanTogglePause ? "" : snapshot.Status == TrayStatus.DriverUnavailable
            ? Loc.T("（ドライバに接続できないため使えません）", " (unavailable: cannot connect to the driver)")
            : Loc.T("（リマップ中のキーボードがないため使えません）", " (unavailable: no keyboards are being remapped)"));
        AnnounceStateChange(snapshot);

        (Icon icon, string text) = snapshot.Status switch
        {
            TrayStatus.Paused => (_pausedIcon, Loc.T($"{AppInfo.NameWithVersion} - 一時停止中", $"{AppInfo.NameWithVersion} - Paused")),
            TrayStatus.DriverUnavailable => (_unavailableIcon, Loc.T($"{AppInfo.NameWithVersion} - ドライバに接続できません", $"{AppInfo.NameWithVersion} - Cannot connect to the driver")),
            _ when snapshot.ActiveCount == 0 => (_normalIcon, Loc.T($"{AppInfo.NameWithVersion} - リマップ中のキーボードはありません", $"{AppInfo.NameWithVersion} - No keyboards are being remapped")),
            _ => (_normalIcon, Loc.T($"{AppInfo.NameWithVersion} - 動作中({snapshot.ActiveCount}台)", $"{AppInfo.NameWithVersion} - Running ({snapshot.ActiveCount})")),
        };
        var ime = _imeLink.Status;
        if (snapshot.Status == TrayStatus.Running && ime.HasNicola)
            text += ime.NicolaOn ? Loc.T($"・{ime.KanaName} 入力中", $" / {ime.KanaName} on") : Loc.T($"・{ime.KanaName} 待機(IME 連動)", $" / {ime.KanaName} standby (IME link)");
        if (snapshot.Status == TrayStatus.Running && snapshot.ActiveCount > 0 && _showLayer && _layerBadge != null)
        {
            icon = BadgeIcon(_layerBadge);
            text = LayerDisplay.AppendToTooltip(text, _layerBadge);
        }
        if (!ReferenceEquals(_notifyIcon.Icon, icon)) _notifyIcon.Icon = icon;
        _notifyIcon.Text = text; // 127文字まで
    }

    // セッションの状態か一時停止が変わった（どのスレッドからでも来る）。3秒の周期を待たずに、UI スレッドで OFF / ON を合わせる。
    private void RefreshStateSoon()
    {
        try { _ui.BeginInvoke(new Action(RefreshState)); }
        catch (InvalidOperationException) { /* 終了中 */ }
    }

    // ログオフ・シャットダウン（SystemEvents のスレッド）。トレイのプロセスが終わる前に、リマップをOFFにする。
    private void OnSessionEnded(object? sender, Microsoft.Win32.SessionEndedEventArgs e) => ShutdownAutoOff();

    private void ShutdownAutoOff()
    {
        lock (_autoOff)
        {
            if (_autoOffShutdownDone) return;
            _autoOffShutdownDone = true;
        }
        try { _autoOff.Shutdown(_autoOffMode); }
        catch (Exception ex) { TrayLog.Write("AutoOff.Shutdown: " + ex); }
    }

    private bool RestartForLanguage()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = Environment.ProcessPath!,
                Arguments = $"--wait-pid {Environment.ProcessId}",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            TrayLog.Write("RestartForLanguage: " + ex);
            return false;
        }
        ExitTray();
        return true;
    }

    private void ExitTray()
    {
        Microsoft.Win32.SystemEvents.SessionEnded -= OnSessionEnded;
        ShutdownAutoOff(); // 「終了」メニュー。モードがONなら、リマップをOFFにしてから終わる。
        _timer.Stop();
        _layerWatch.Dispose();
        _helper.Dispose();  // キーフックと動作の実行を止める
        _imeLink.Dispose(); // 立てていたレイヤーを戻す
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _promoter?.Dispose();
            _desktopView?.Dispose();
            _layerWatch.Dispose();
            _helper.Dispose();
            _imeLink.Dispose();
            _ui.Dispose();
            _notifyIcon.Dispose();
            _menu.Dispose();
            _normalIcon.Dispose();
            _pausedIcon.Dispose();
            _unavailableIcon.Dispose();
            foreach (var icon in _badgeIcons.Values) icon.Dispose();
        }
        base.Dispose(disposing);
    }
}
