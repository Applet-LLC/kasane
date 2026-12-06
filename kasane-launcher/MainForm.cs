using System.Diagnostics;
using System.Globalization;
using System.Windows.Forms.Automation;
#if KASANE_PRO
using System.Text.RegularExpressions;
using Microsoft.Win32;
#endif

namespace KasaneLauncher;

/// <summary>
/// インストーラー起動専用の小さな WinForms ランチャー。
///
/// kbdaddid_subscribe の kbdaddid-license-launcher（Install-kbdaddidLicense.exe）からのフォーク。
/// ライセンスキー入力を持たない点は元と同じ（買い切り版 license-key-launcher と異なる点も踏襲）。
/// ライセンスのアクティベートはインストール後に kasane-license.exe が
/// kasane-license-svc.exe 経由で（Gumroadに対して非同期に）行うため、
/// インストール時点でのキー入力・検証はここでは不要。
///
/// OSの表示言語を自動判定し、対応する言語のMSI（KasaneSetup-en-US.msi /
/// -ja-JP.msi）を同じフォルダから選んで msiexec /i で起動する。
/// </summary>
public sealed class MainForm : Form
{
    // ScheduleReboot（Product.wxs）によりドライバインストール後は再起動が予約されるため、
    // msiexec は成功時でも 0 ではなくこれらのコードを返しうる。
    // 3010 = ERROR_SUCCESS_REBOOT_REQUIRED（再起動が必要だが成功）、
    // 1641 = ERROR_SUCCESS_REBOOT_INITIATED（既に再起動を開始した）。
    private const int ErrorSuccessRebootRequired = 3010;
    private const int ErrorSuccessRebootInitiated = 1641;

    private readonly Label _description;
    private readonly Button _installButton;
    private readonly Button _cancelButton;
    private readonly Label _statusLabel;
    private readonly LinkLabel _languageLink;

    private readonly bool _msiMissing;

#if KASANE_PRO
    // 買い切り版(kasane Pro)。キーは msiexec に LICENSEKEY=... で渡し、確認はインストーラー
    // (kasane-pro-activator.exe)が1回だけ行う。失敗の理由は、kasane-pro-activator.exe が
    // HKLM\SOFTWARE\kasane-pro-setup に書くので、msiexec の終了後に読んで案内する。
    private const string SetupRegistryKeyPath = @"SOFTWARE\kasane-pro-setup";
    private readonly Label _keyLabel;
    private readonly TextBox _keyBox;
#endif

    public MainForm()
    {
        // OSの表示言語（日本語UI/日本語Windowsなら ja）を既定言語として検出する。
        // ユーザーは右上のリンクでいつでも切り替えられる。
        Strings.IsJapanese = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja";

        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        // 固定のフォントではなく、Windows の「文字のサイズ」とシステムのフォントに従う（大きい文字の設定で読めるように）。
        Font = SystemFonts.MessageBoxFont ?? Font;
        Padding = new Padding(16);
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // アイコン抽出に失敗しても致命的ではないため既定アイコンのまま続行する。
        }

        _languageLink = new LinkLabel
        {
            AutoSize = true,
            TextAlign = ContentAlignment.MiddleRight,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 8),
            TabIndex = 0,
        };
        // Click ではなく LinkClicked にする（Enter・Space でも動く。Click だとマウスだけ）。
        _languageLink.LinkClicked += (_, _) =>
        {
            Strings.IsJapanese = !Strings.IsJapanese;
            ApplyLanguage();
        };

        var languageRow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
        };
        languageRow.Controls.Add(_languageLink);

        _description = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            Margin = new Padding(0, 0, 0, 12),
        };

        _statusLabel = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            Margin = new Padding(0, 0, 0, 8),
            ForeColor = SystemColors.ControlText,
            MinimumSize = new Size(420, 32),
        };

        _installButton = new Button
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(100, 30),
            Padding = new Padding(8, 2, 8, 2),
            Margin = new Padding(0, 0, 8, 0),
            TabIndex = 3,
        };
        _installButton.Click += OnInstallClicked;

        _cancelButton = new Button
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(100, 30),
            Padding = new Padding(8, 2, 8, 2),
            // Margin を明示しないと Button の既定値 Padding(3,3,3,3) が付き、
            // 上マージン 0 の _installButton より 3px 下にずれて見えていた。
            Margin = new Padding(0, 0, 0, 0),
            TabIndex = 4,
        };
        _cancelButton.Click += (_, _) => Close();

        var buttonRow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
        };
        // RightToLeft の FlowLayoutPanel は追加順が右→左に並ぶため、Cancel を先に足すと
        // 見た目は [Install][Cancel] の順になる。
        buttonRow.Controls.Add(_cancelButton);
        buttonRow.Controls.Add(_installButton);

        var root = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            WrapContents = false,
        };
        root.Controls.Add(languageRow);
        root.Controls.Add(_description);
#if KASANE_PRO
        // ラベルは入力欄の直前（TabIndex が1つ前）に置き、アクセスキー（&K）でキー欄へ移れるようにする。
        _keyLabel = new Label { AutoSize = true, Margin = new Padding(0, 0, 0, 4), UseMnemonic = true, TabIndex = 1 };
        _keyBox = new TextBox { Width = 420, Margin = new Padding(0, 0, 0, 12), MaxLength = 128, TabIndex = 2 };
        root.Controls.Add(_keyLabel);
        root.Controls.Add(_keyBox);
#endif
        root.Controls.Add(_statusLabel);
        root.Controls.Add(buttonRow);

        Controls.Add(root);
        AcceptButton = _installButton;
        CancelButton = _cancelButton;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        _msiMissing = !File.Exists(GetMsiPath());
        ApplyLanguage();
    }

    /// <summary>Strings.IsJapanese の現在値に合わせて全コントロールの文言を再適用する（言語切替リンク用）。</summary>
    private void ApplyLanguage()
    {
        Text = Strings.WindowTitle;
        _languageLink.Text = Strings.LanguageSwitchLabel;
        _languageLink.AccessibleName = Strings.LanguageSwitchAccessibleName;
        ApplyHighContrastColors();
        _description.Text = Strings.Description;
#if KASANE_PRO
        _keyLabel.Text = Strings.KeyLabel;
        _keyBox.AccessibleName = Strings.KeyLabel.Replace("&", "").TrimEnd(':', '：');
#endif
        _installButton.Text = Strings.InstallButton;
        _cancelButton.Text = Strings.CancelButton;
        ApplySharedButtonSize();

        if (_msiMissing)
        {
            _statusLabel.ForeColor = ErrorColor;
            SetStatusText(Strings.MsiNotFoundStatus(MsiFileName), important: true);
            _installButton.Enabled = false;
        }
        else
        {
            _statusLabel.Text = string.Empty;
        }
    }

    /// <summary>エラーの文字色。高コントラストではシステムの文字色（独自の色は見えなくなるため）、通常は白地で 4.5:1 以上の暗い赤。</summary>
    private static Color ErrorColor => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(0xA8, 0x1B, 0x1B);

    private void ApplyHighContrastColors()
    {
        _languageLink.LinkColor = SystemInformation.HighContrast ? SystemColors.HotTrack : Color.FromArgb(0x00, 0x4F, 0xA8);
        _languageLink.ActiveLinkColor = _languageLink.LinkColor;
    }

    /// <summary>状態の文言を変え、スクリーンリーダーへも知らせる（ラベルの文字が変わっただけでは、読み上げられない）。</summary>
    private void SetStatusText(string text, bool important)
    {
        _statusLabel.Text = text;
        if (string.IsNullOrEmpty(text) || !_statusLabel.IsHandleCreated) return;
        try
        {
            _statusLabel.AccessibilityObject.RaiseAutomationNotification(
                AutomationNotificationKind.Other,
                important ? AutomationNotificationProcessing.ImportantAll : AutomationNotificationProcessing.MostRecent,
                text);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException) { /* 通知できないだけ */ }
    }

    /// <summary>
    /// 両ボタンのテキスト（言語切替で変わる）に合わせて PreferredSize を測り直し、
    /// 大きい方に揃えた共通サイズを両ボタンへ適用する。AutoSize のままだとボタンごとに
    /// テキスト幅に応じた微妙に異なるサイズが計算され、縦の高さや位置がずれて見えるため、
    /// 一旦 AutoSize で測ってから固定サイズとして適用する。
    /// </summary>
    private void ApplySharedButtonSize()
    {
        foreach (Button b in new[] { _installButton, _cancelButton })
        {
            b.AutoSize = true;
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        Size sharedButtonSize = new(
            Math.Max(_installButton.PreferredSize.Width, _cancelButton.PreferredSize.Width),
            Math.Max(_installButton.PreferredSize.Height, _cancelButton.PreferredSize.Height));

        foreach (Button b in new[] { _installButton, _cancelButton })
        {
            b.AutoSize = false;
            b.Size = sharedButtonSize;
        }
    }

    /// <summary>選択中の言語に対応するMSIファイル名（このランチャーと同じフォルダに置かれる想定）。</summary>
#if KASANE_PRO
    private static string MsiFileName => Strings.IsJapanese
        ? "KasaneProSetup-ja-JP.msi"
        : "KasaneProSetup-en-US.msi";
#else
    private static string MsiFileName => Strings.IsJapanese
        ? "KasaneSetup-ja-JP.msi"
        : "KasaneSetup-en-US.msi";
#endif

    private static string GetMsiPath() => Path.Combine(AppContext.BaseDirectory, MsiFileName);

    private async void OnInstallClicked(object? sender, EventArgs e)
    {
        string msiPath = GetMsiPath();
        if (!File.Exists(msiPath))
        {
            MessageBox.Show(this, Strings.MsiNotFoundStatus(MsiFileName), Strings.ErrorTitle,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

#if KASANE_PRO
        // ライセンスキーを確かめてから渡す。msiexec のコマンドラインに入るので、英数字とハイフン以外は断る
        // (引用符などでコマンドラインを壊されないように)。
        string licenseKey = _keyBox.Text.Trim();
        if (licenseKey.Length == 0)
        {
            MessageBox.Show(this, Strings.KeyEmptyMessage, Strings.VerifyFailedTitle,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            _keyBox.Focus();
            return;
        }
        if (!Regex.IsMatch(licenseKey, @"^[A-Za-z0-9\-]{8,128}$"))
        {
            MessageBox.Show(this, Strings.KeyInvalidFormatMessage, Strings.VerifyFailedTitle,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _keyBox.Focus();
            return;
        }
        ClearSetupRegistry();
#endif

        SetBusy(true, Strings.InstallingStatus);

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "msiexec.exe",
#if KASANE_PRO
                Arguments = $"/i \"{msiPath}\" LICENSEKEY=\"{licenseKey}\"",
#else
                Arguments = $"/i \"{msiPath}\"",
#endif
                UseShellExecute = true,
            };

            using var process = Process.Start(psi);
            if (process is null)
            {
                throw new InvalidOperationException(Strings.MsiexecStartFailed);
            }

            await process.WaitForExitAsync();

            if (process.ExitCode == 0
                || process.ExitCode == ErrorSuccessRebootRequired
                || process.ExitCode == ErrorSuccessRebootInitiated)
            {
#if KASANE_PRO
                ClearSetupRegistry();
#endif
                Close();
                return;
            }

#if KASANE_PRO
            // ライセンスキーの確認で失敗したときは、理由に合わせた案内を出す。
            (string? outcome, string? detail) = ReadVerifyOutcome();
            ClearSetupRegistry();
            if (outcome is not null)
            {
                string text = outcome switch
                {
                    "REJECTED" => Strings.VerifyRejectedMessage(detail),
                    "NETWORK" => Strings.VerifyNetworkMessage,
                    "MISSING_KEY" => Strings.VerifyMissingKeyMessage,
                    _ => Strings.VerifyConfigErrorMessage,
                };
                MessageBox.Show(this, text, Strings.VerifyFailedTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
#endif

            MessageBox.Show(this, Strings.InstallFailedMessage, Strings.InstallFailedTitle,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Strings.LauncherErrorMessage(ex.Message),
                Strings.ErrorTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

#if KASANE_PRO
    /// <summary>kasane-pro-activator.exe が書いた検証結果を読む(無ければ null)。</summary>
    private static (string? Outcome, string? Detail) ReadVerifyOutcome()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(SetupRegistryKeyPath);
            return (key?.GetValue("LastVerifyOutcome") as string, key?.GetValue("LastVerifyMessage") as string);
        }
        catch
        {
            return (null, null);
        }
    }

    /// <summary>キーや検証結果を、レジストリに残さない(インストールの前後で消す)。</summary>
    private static void ClearSetupRegistry()
    {
        try
        {
            Registry.LocalMachine.DeleteSubKeyTree(SetupRegistryKeyPath, throwOnMissingSubKey: false);
        }
        catch
        {
            // 消せなくても、インストールの結果には影響しない。
        }
    }
#endif

    private void SetBusy(bool busy, string statusText)
    {
#if KASANE_PRO
        _keyBox.Enabled = !busy;
#endif
        _installButton.Enabled = !busy && !_msiMissing;
        _cancelButton.Enabled = !busy;
        _statusLabel.ForeColor = SystemColors.ControlText;
        SetStatusText(statusText, important: false);
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
    }
}
