<#
.SYNOPSIS
  マニュアル(docs/manual)用に、kasane の画面を撮影して docs/manual/img/<lang>/<画面ID>.png に保存する。
.DESCRIPTION
  kasane.exe(Debug|x64)を起動し、UI Automation で画面を開いて、ウィンドウごとに PNG へ保存する。
  手元の設定を汚さないよう、環境変数 KASANE で空の一時フォルダを設定フォルダにして起動する
  (tray.json の表示言語・色のモードも、そのフォルダに書く)。ドライバには触れない。
  キーボードは「ドライバ未接続」の仮想デバイスになるので、個人のデバイス ID・名前は写らない。
  インストーラー、アンインストール、ライセンスのエラー、トレイのバルーンなど、自動化できない画面は
  docs/manual/img/MANUAL-SHOTS.md の手順で手動で撮る。
.PARAMETER Lang   ja | en(表示言語。既定は ja)
.PARAMETER Only   画面IDの前方一致(複数可)。例: -Only settings-,assign-
.PARAMETER Admin  管理者モードの画面だけを撮る(画面IDに -admin を付ける)。昇格した PowerShell で実行する。
                 昇格したウィンドウは、昇格していない UIA からは操作できないため。キーボードへの適用や緊急解除の反映などは行わない。
.PARAMETER Dark   ダークモードで撮る(画面IDに -dark を付けて保存。settings-dark だけ撮りたいときは -Only settings-dark)
.PARAMETER Exe    撮る kasane.exe のパス。既定は、リポジトリの Debug|x64。VM で、インストール済みのものを撮るときに指定する
                 (docs/manual/vm-capture/jobs-1.02/90-capture-manual.ps1)。
.PARAMETER OutDir 画像の保存先。既定は、docs/manual/img/<lang>。VM では、共有の out\img\<lang> を指定する。
前提: kasane を Debug|x64 でビルド済み。昇格していない PowerShell で実行する(閲覧専用の帯が写る)。
      DPI 100% の表示で撮ると、画像の大きさがそろう。
#>
param(
    [ValidateSet('ja', 'en')][string]$Lang = 'ja',
    [string[]]$Only = @(),
    [switch]$Dark,
    [switch]$Admin,
    [string]$Exe = '',
    [string]$OutDir = '',
    [string]$DataDir = 'C:\kasane-data'   # 撮影中だけ使う設定フォルダ。画面に出るので、短く自然なパスにする（撮影後に消す）
)
$Only = @($Only | ForEach-Object { $_ -split ',' } | Where-Object { $_ })   # -File で呼ぶと、a,b は 1 つの文字列になるため、分ける

. "$PSScriptRoot\UiaLib.ps1"
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'

$EXE = if ($Exe) { $Exe } else { [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\kasane\bin\Debug\net8.0-windows\win-x64\kasane.exe')) }
$OutDir = if ($OutDir) { $OutDir } else { [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\docs\manual\img\$Lang")) }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if (-not ('GuiUia.Shot' -as [type])) {
    Add-Type -Namespace GuiUia -Name Shot -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct RECT { public int Left, Top, Right, Bottom; }
[System.Runtime.InteropServices.DllImport("dwmapi.dll")]
public static extern int DwmGetWindowAttribute(System.IntPtr hwnd, int attr, out RECT rect, int size);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetProcessDPIAware();
'@
    [void][GuiUia.Shot]::SetProcessDPIAware()
}

# 設定フォルダ(KASANE)を空の一時フォルダにして、表示言語と色のモードを書く。
$dataDir = $DataDir
# 注意: 「バージョン情報」(settings-about)は、実行ファイルのパスが写るので、このスクリプトでは撮らない。インストール版で手動で撮る。
if (Test-Path $dataDir) { throw "$dataDir がすでにあります。中身を確かめて、削除してから実行してください。" }
New-Item -ItemType Directory -Path $dataDir | Out-Null
function Write-TrayConfig([string]$colorMode) {
    $ui = if ($Lang -eq 'en') { 'English' } else { 'Japanese' }
    $json = @{ UiLanguage = $ui; ColorMode = $colorMode } | ConvertTo-Json
    [System.IO.File]::WriteAllText((Join-Path $dataDir 'tray.json'), $json, (New-Object System.Text.UTF8Encoding($false)))
}
Write-TrayConfig ($(if ($Dark) { 'Dark' } else { 'Light' }))
$env:KASANE = $dataDir

$script:ok = New-Object System.Collections.Generic.List[string]
$script:failed = New-Object System.Collections.Generic.List[string]

function Want([string]$id) {
    if ($Only.Count -eq 0) { return $true }
    foreach ($p in $Only) { if ($id.StartsWith($p) -or $p.StartsWith($id)) { return $true } }
    return $false
}

# ウィンドウの見える枠(影を除く)を画面から切り出して保存する。
function Save-Shot([System.Windows.Automation.AutomationElement]$window, [string]$id) {
    Set-ForegroundWindowFor $window
    try { $window.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern).Move(20, 20) } catch { }   # 画面の外にはみ出すと、その部分が黒くなる
    Start-Sleep -Milliseconds 400
    $r = New-Object GuiUia.Shot+RECT
    $hwnd = [System.IntPtr]$window.Current.NativeWindowHandle
    [void][GuiUia.Shot]::DwmGetWindowAttribute($hwnd, 9, [ref]$r, [System.Runtime.InteropServices.Marshal]::SizeOf($r))   # DWMWA_EXTENDED_FRAME_BOUNDS
    $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
    if ($w -le 0 -or $h -le 0) { throw "ウィンドウの大きさを取得できません: $id" }
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
    $g.Dispose()
    $bmp.Save((Join-Path $OutDir "$id.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $script:ok.Add($id)
    "  撮影: $id ($w x $h)"
}

# 1 つの画面の撮影を、失敗しても次へ進めるように包む。
function Run-Shot([string]$id, [scriptblock]$body) {
    if (-not (Want $id)) { return }
    try { & $body }
    catch { $script:failed.Add("${id}: $($_.Exception.Message)"); "  失敗: $id - $($_.Exception.Message)" }
}

function Open-Child($main, [string]$buttonId) {
    $before = Get-AllTopWindowHandles $script:proc.Id
    Invoke-Element (Find-ChildByAutomationId $main $buttonId)
    return Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
}

function Close-Top($win) {
    try {
        $h = $win.Current.NativeWindowHandle.ToString()
        $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
        Start-Sleep -Milliseconds 500
    } catch { }
}

# モーダルなダイアログを開くボタンは、非同期で Invoke する(T7 と同じ。Invoke がダイアログを閉じるまで戻らないため)。
function Open-Settings($main) { Open-Child $main 'BtnSettings' }

function Shoot-Tabs($dlg, [hashtable]$map) {
    foreach ($tab in $map.Keys) {
        $id = $map[$tab]
        Run-Shot $id { Select-TabById $dlg $tab; Start-Sleep -Milliseconds 400; Save-Shot $dlg $id }.GetNewClosure()
    }
}

# ---- 管理者モード(-Admin): 昇格した PowerShell で実行する ----
if ($Admin) {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw '-Admin は、管理者として実行した PowerShell で使います。' }
    function Select-Radio($win, [string]$id) {
        $el = Find-ChildByAutomationId $win $id
        $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds 500
    }
    $script:proc = $null
    try {
        $script:proc = Start-Process $EXE -PassThru
        Start-Sleep -Milliseconds 2500
        $main = Find-TopWindowByProcess $script:proc.Id -timeoutMs 10000
        Set-ForegroundWindowFor $main
        "起動(管理者): $($main.Current.Name)"

        Run-Shot 'editor-main-admin' { Save-Shot $main 'editor-main-admin' }

        Run-Shot 'calib-main-admin' {
            $w = Open-Child $main 'BtnCalibrateAll'
            Save-Shot $w 'calib-main-admin'
            Select-Radio $w 'ModeSingleKey'; Save-Shot $w 'calib-single'
            Select-Radio $w 'ModeAllKeys';   Save-Shot $w 'calib-all'
            Close-Top $w
        }

        # 設定ダイアログ。緊急解除のタブは、別のタブに移ると反映されるので、最後に撮って、閉じるだけにする(OK も押さない)。
        Run-Shot 'settings-admin' {
            $d = Open-Settings $main
            # GetNewClosure を使うと、昇格した PowerShell から -Command で呼んだときに UiaLib の関数が見えなくなるので、1 つずつ書く
            Run-Shot 'settings-scope-admin'   { Select-TabById $d 'TabScope';   Start-Sleep -Milliseconds 400; Save-Shot $d 'settings-scope-admin' }
            Run-Shot 'settings-i8042-admin'   { Select-TabById $d 'TabI8042';   Start-Sleep -Milliseconds 400; Save-Shot $d 'settings-i8042-admin' }
            Run-Shot 'settings-datadir-admin' { Select-TabById $d 'TabDataDir'; Start-Sleep -Milliseconds 400; Save-Shot $d 'settings-datadir-admin' }
            # 優先キーボード（1.03）。方式を「優先順位」にして、登録の操作ができる状態を撮る。保存はしない（OK も「保存する」も押さない）。
            Run-Shot 'settings-priority-admin' {
                Select-TabById $d 'TabPriority'; Start-Sleep -Milliseconds 600
                Select-ComboItemByIndex (Find-ChildByAutomationId $d 'PriorityMode') 1; Start-Sleep -Milliseconds 600
                try { (Find-ChildByAutomationId $d 'PriorityMode').GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { }
                Start-Sleep -Milliseconds 400; Save-Shot $d 'settings-priority-admin'
            }
            Run-Shot 'emergency-tab-admin' { Select-TabById $d 'TabEmergency'; Start-Sleep -Milliseconds 400; Save-Shot $d 'emergency-tab-admin' }
            Run-Shot 'emergency-check-admin' {
                $before = Get-AllTopWindowHandles $script:proc.Id
                Invoke-Element (Find-ChildByAutomationId $d 'EmergencyCheckButton')
                $w = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
                Save-Shot $w 'emergency-check-admin'; Close-Top $w
            }
            Close-Top $d
        }
    }
    finally {
        if ($script:proc -and -not $script:proc.HasExited) { $script:proc.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 800; if (-not $script:proc.HasExited) { $script:proc.Kill() } }
    }
    Remove-Item $dataDir -Recurse -Force -ErrorAction SilentlyContinue
    "撮影できた画面: $($script:ok.Count) 枚 -> $OutDir"
    if ($script:failed.Count -gt 0) { $script:failed | ForEach-Object { "  失敗: $_" }; exit 1 }
    exit 0
}

$script:proc = $null
try {
    $script:proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 2500
    $main = Find-TopWindowByProcess $script:proc.Id -timeoutMs 30000   # ビルド直後や VM では、最初の起動に 10 秒以上かかることがある
    Set-ForegroundWindowFor $main
    Start-Sleep -Seconds 2
    "起動: $($main.Current.Name)  (言語=$Lang 保存先=$dataDir)"

    # ---- エディタの基本画面(05) ----
    Run-Shot 'editor-main'     { Save-Shot $main 'editor-main' }
    Run-Shot 'editor-readonly' { Save-Shot $main 'editor-readonly' }   # 昇格していなければ、閲覧専用の帯が写る

    # 凡例のポップアップ（5 章「キーボード図の見方」）。ポップアップを開いたまま、メイン画面ごと撮る。
    Run-Shot 'editor-legend' {
        Invoke-Element (Find-ChildByAutomationId $main 'BtnLegend'); Start-Sleep -Milliseconds 700
        Save-Shot $main 'editor-legend'
        Invoke-Element (Find-ChildByAutomationId $main 'BtnLegend'); Start-Sleep -Milliseconds 400
    }

    Run-Shot 'editor-kle' {
        $w = Open-Child $main 'BtnAddKle'; Save-Shot $w 'editor-kle'; Close-Top $w
    }

    # ---- キーの割り当て(08) ----
    Run-Shot 'assign-main' {
        $w = Open-Child $main 'Key_0'; Save-Shot $w 'assign-main'
        $cats = Find-ChildByAutomationId $w 'LstCategories'
        Select-ListItemByIndex $cats 10; Start-Sleep -Milliseconds 400; Save-Shot $w 'assign-layer'
        Select-ListItemByIndex $cats 11; Start-Sleep -Milliseconds 400; Save-Shot $w 'assign-modtap'
        Close-Top $w
    }

    # ---- 編集画面(09) ----
    Run-Shot 'macro-editor'       { $w = Open-Child $main 'BtnMacros';       Save-Shot $w 'macro-editor';       Close-Top $w }
    Run-Shot 'combo-editor'       { $w = Open-Child $main 'BtnCombos';       Save-Shot $w 'combo-editor';       Close-Top $w }
    Run-Shot 'tapdance-editor'    { $w = Open-Child $main 'BtnTapDances';    Save-Shot $w 'tapdance-editor';    Close-Top $w }
    Run-Shot 'debounce-editor' {
        $w = Open-Child $main 'BtnDebounces'
        Select-ListItemByIndex (Find-ChildByAutomationId $w 'IdList') 0; Start-Sleep -Milliseconds 400
        $c = Find-ChildByAutomationId $w 'DebounceKeyCombo'
        $c.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 300
        $isItem = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
        $c.FindAll([System.Windows.Automation.TreeScope]::Descendants, $isItem)[31].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $c.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); Start-Sleep -Milliseconds 500
        Save-Shot $w 'debounce-editor'
        Invoke-Element (Find-ChildByAutomationId $w 'CancelButton'); Start-Sleep -Milliseconds 500
    }
    # keyoverride-editor は、レイヤーを足すので、最後（エクスポート／インポートの前）に撮る。


    # ---- キー割り当ての補足画面(08)・ヘルパー動作(11)。ドライバに触れない画面だけ ----
    function Find-ByName($win, [string]$name, [int]$index = 0) {
        $cond = New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)),
            (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
        $all = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($all.Count -le $index) { throw "要素が見つかりません: $name [$index]" }
        return $all[$index]
    }
    Run-Shot 'assign-softkeyboard' {
        $w = Open-Child $main 'Key_0'
        Select-ListItemByIndex (Find-ChildByAutomationId $w 'LstCategories') 15; Start-Sleep -Milliseconds 600   # 画面のキーボード
        Save-Shot $w 'assign-softkeyboard'; Close-Top $w
    }
    Run-Shot 'assign-power' {
        $w = Open-Child $main 'Key_0'
        Select-ListItemByIndex (Find-ChildByAutomationId $w 'LstCategories') 9; Start-Sleep -Milliseconds 600
        Invoke-Element (Find-ChildByAutomationId $w 'KeycodeButton_KC_PWR'); Start-Sleep -Milliseconds 400
        $before = Get-AllTopWindowHandles $script:proc.Id
        Invoke-Element (Find-ChildByAutomationId $w 'BtnOk')
        $m = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
        Save-Shot $m 'assign-power'
        # 「いいえ」で閉じる(割り当てない)
        Set-ForegroundWindowFor $m; Start-Sleep -Milliseconds 300
        Add-Type -AssemblyName System.Windows.Forms
        [System.Windows.Forms.SendKeys]::SendWait('n')
        Start-Sleep -Milliseconds 500
        # VM では、キーが届かずに確認の画面が残ることがある。残っていると、後ろの画面がすべて操作できなくなるので、「いいえ」のボタンを押して閉じる（2026-12-02）。
        $mh = $m.Current.NativeWindowHandle.ToString()
        if ((Get-AllTopWindowHandles $script:proc.Id) -contains $mh) {
            $no = $m.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition) |
                Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button -and $_.Current.Name -match '^(いいえ|&?No)' } | Select-Object -First 1
            if ($no) { try { $no.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { } } else { Close-Top $m }
            Start-Sleep -Milliseconds 500
        }
        Close-Top $w
    }
    Run-Shot 'helper-assign' {
        $w = Open-Child $main 'Key_0'
        Select-ListItemByIndex (Find-ChildByAutomationId $w 'LstCategories') 14; Start-Sleep -Milliseconds 600   # ヘルパー動作
        Save-Shot $w 'helper-assign'
        $before = Get-AllTopWindowHandles $script:proc.Id
        Invoke-Element (Find-ChildByAutomationId $w 'NewHelperActionButton')
        $e = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
        $cb = Find-ChildByAutomationId $e 'ActionType'; Select-ComboItemByIndex $cb 2; Start-Sleep -Milliseconds 400   # 操作の手順 (Sequence)
        try { $cb.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { }; Start-Sleep -Milliseconds 400
        Save-Shot $e 'helper-sequence'; Close-Top $e; Start-Sleep -Milliseconds 500; Close-Top $w
    }
    Run-Shot 'helper-trigger' {
        $d = Open-Settings $main; Select-TabById $d 'TabHelper'; Start-Sleep -Milliseconds 500
        $before = Get-AllTopWindowHandles $script:proc.Id
        Invoke-Element (Find-ChildByAutomationId $d 'AddTriggerButton')     # トリガーの「追加...」(英語では Add...。名前ではなく AutomationId で探す)
        $e = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
        $cb = Find-ChildByAutomationId $e 'ActionType'; Select-ComboItemByIndex $cb 2; Start-Sleep -Milliseconds 400
        try { $cb.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { }; Start-Sleep -Milliseconds 400
        Save-Shot $e 'helper-trigger'; Close-Top $e; Start-Sleep -Milliseconds 500; Close-Top $d
    }
    Run-Shot 'apprules-editor' {
        $d = Open-Settings $main; Select-TabById $d 'TabAppRules'; Start-Sleep -Milliseconds 500
        $before = Get-AllTopWindowHandles $script:proc.Id
        Invoke-Element (Find-ChildByAutomationId $d 'AddRuleButton')
        $e = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
        Save-Shot $e 'apprules-editor'; Close-Top $e; Start-Sleep -Milliseconds 500; Close-Top $d
    }
    # 注意: 「実行中のアプリから選ぶ」(apprules-picker)は、実際のウィンドウのタイトルが並ぶので、ここでは撮らない(VM で撮る)。

    # ---- キャリブレーション(06) ----
    Run-Shot 'calib-main' { $w = Open-Child $main 'BtnCalibrateAll'; Save-Shot $w 'calib-main'; Close-Top $w }

    # ---- 設定ダイアログ(07, 10, 11, 12) ----
    $dlg = $null
    if ((Want 'settings-') -or (Want 'emergency-') -or (Want 'ime-') -or (Want 'nicola-') -or (Want 'kana-') -or (Want 'helper-tab') -or (Want 'apprules-tab')) {
        $dlg = Open-Settings $main
        Shoot-Tabs $dlg ([ordered]@{
            TabGeneral   = 'settings-general';  TabFeatures = 'settings-features'; TabTiming  = 'settings-timing'
            TabScope     = 'settings-scope';    TabDataDir  = 'settings-datadir';  TabI8042   = 'settings-i8042'
            TabDesktop   = 'settings-desktop';  TabEmergency = 'emergency-tab'
            TabImeLayer  = 'ime-tab';           TabHelper   = 'helper-tab';        TabAppRules = 'apprules-tab'
            TabTextTyping = 'settings-typing';  TabPriority = 'settings-priority'   # 1.03 で足したタブ（2026-12-02）
        })
        # かな配列タブ（2026-12-16。それまでの IME 連動タブの下の NICOLA の部分 nicola-section の代わり）。
        # 「NICOLA(規格書の配列)にする」で配列を入れてから撮る（設定画面は最後に閉じるだけで、保存しない）。
        $script:kanaReady = $false
        function Use-StandardNicola {
            if ($script:kanaReady) { return }
            Select-TabById $dlg 'TabKanaLayout'
            $before = Get-AllTopWindowHandles $script:proc.Id
            Invoke-Element (Find-ChildByAutomationId $dlg 'NicolaStandardButton'); Start-Sleep -Milliseconds 400
            try { Invoke-Element (Find-ChildByAutomationId (Find-NewTopWindow $script:proc.Id $before -timeoutMs 800) 'ChoiceYes'); Start-Sleep -Milliseconds 400 } catch { }   # かな配列があったときの確認
            $script:kanaReady = $true
        }
        Run-Shot 'kana-tab' {
            Use-StandardNicola
            Select-TabById $dlg 'TabKanaLayout'; Start-Sleep -Milliseconds 400
            Save-Shot $dlg 'kana-tab'
        }
        Run-Shot 'emergency-check' {
            Select-TabById $dlg 'TabEmergency'
            $before = Get-AllTopWindowHandles $script:proc.Id
            Invoke-Element (Find-ChildByAutomationId $dlg 'EmergencyCheckButton')
            $w = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
            Save-Shot $w 'emergency-check'; Close-Top $w
        }
        Run-Shot 'kana-window' {
            Use-StandardNicola
            Select-TabById $dlg 'TabKanaLayout'
            $before = Get-AllTopWindowHandles $script:proc.Id
            Invoke-Element (Find-ChildByAutomationId $dlg 'KanaLayoutButton')
            $w = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
            Select-TabById $w 'KanaListTab'; Start-Sleep -Milliseconds 400
            Save-Shot $w 'kana-window'
            Close-Top $w
        }
        Run-Shot 'nicola-editor' {
            Use-StandardNicola
            Select-TabById $dlg 'TabKanaLayout'
            $before = Get-AllTopWindowHandles $script:proc.Id
            Invoke-Element (Find-ChildByAutomationId $dlg 'KanaLayoutButton')
            $kw = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
            Select-TabById $kw 'KanaGeneralTab'
            $before = Get-AllTopWindowHandles $script:proc.Id
            Invoke-Element (Find-ChildByAutomationId $kw 'KanaNicolaEditButton')
            $w = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
            Save-Shot $w 'nicola-editor'; Close-Top $w
            Close-Top $kw
        }
        Close-Top $dlg
    }

    # ---- 文字列を入力するヘルパー動作(11。1.03 の日付・時刻のボタンと、入力のあとも OFF のままにする) ----
    Run-Shot 'helper-text' {
        $w = Open-Child $main 'Key_0'
        Select-ListItemByIndex (Find-ChildByAutomationId $w 'LstCategories') 14; Start-Sleep -Milliseconds 600   # ヘルパー動作
        $before = Get-AllTopWindowHandles $script:proc.Id
        Invoke-Element (Find-ChildByAutomationId $w 'NewHelperActionButton')
        $e = Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
        $cb = Find-ChildByAutomationId $e 'ActionType'; Select-ComboItemByIndex $cb 5; Start-Sleep -Milliseconds 400   # 文字列を入力する (Text)
        try { $cb.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { }; Start-Sleep -Milliseconds 400
        $sample = if ($Lang -eq 'en') { 'Date: {date}  Time: {time}' } else { '日付: {date}  時刻: {time}' }
        try { Set-ElementValue (Find-ChildByAutomationId $e 'ActionText') $sample } catch { }
        Start-Sleep -Milliseconds 400
        Save-Shot $e 'helper-text'; Close-Top $e; Start-Sleep -Milliseconds 500; Close-Top $w
    }

    # ---- キー置換(09)。レイヤーを 2 枚足して、「効くレイヤー」で 1 枚に限った例を見せる。適用はしない ----
    Run-Shot 'keyoverride-editor' {
        Invoke-Element (Find-ChildByAutomationId $main 'BtnAddLayer'); Start-Sleep -Milliseconds 400
        Invoke-Element (Find-ChildByAutomationId $main 'BtnAddLayer'); Start-Sleep -Milliseconds 400
        $w = Open-Child $main 'BtnKeyOverrides'
        Select-ListItemByIndex (Find-ChildByAutomationId $w 'IdList') 0; Start-Sleep -Milliseconds 400
        Set-ElementValue (Find-ChildByAutomationId $w 'ModsBox') 'MOD_LCTL'
        Set-ElementValue (Find-ChildByAutomationId $w 'KeyBox') 'KC_L'
        Set-ElementValue (Find-ChildByAutomationId $w 'ReplacementBox') 'LCTL(KC_PGUP)'
        Set-ToggleState (Find-ChildByAutomationId $w 'OverrideLayerCheck2') $true
        Start-Sleep -Milliseconds 500
        Save-Shot $w 'keyoverride-editor'
        Invoke-Element (Find-ChildByAutomationId $w 'CancelButton'); Start-Sleep -Milliseconds 500
    }

    # ---- エクスポート／インポート(13) ----
    if (Want 'impexp-') {
        $w = Open-Child $main 'BtnImportExport'
        Shoot-Tabs $w ([ordered]@{ TabExport = 'impexp-export'; TabImport = 'impexp-import'; TabClear = 'impexp-clear' })
        # 読み込み先の先頭レイヤー（1.03）。同梱の Emacs の設定例（キーボード単位のファイル）を読み込んだ状態。読み込みはしない。
        Run-Shot 'impexp-import-offset' {
            Select-TabById $w 'TabImport'; Start-Sleep -Milliseconds 400
            Invoke-ImportSource $w 'ImportSourceEmacs'; Start-Sleep -Milliseconds 1200
            Save-Shot $w 'impexp-import-offset'
        }
        # レイヤー 1 枚のファイルの「行き先」（1.03）。撮影用のファイルを、設定フォルダ（撮影後に消す）に作って、ファイルを選ぶ画面から読み込む。
        Run-Shot 'impexp-import-layer' {
            $layerName = if ($Lang -eq 'en') { 'Symbols' } else { '記号' }
            $file = Join-Path $dataDir 'layer-symbols.kasane.json'
            $json = [ordered]@{ Format = 'kasane-export'; Version = 1; Scope = 'Layer'; Exported = '2026-12-03T10:00:00'; App = 'kasane'
                Keyboards = @([ordered]@{ Name = ''; Layers = @([ordered]@{ Index = 1; Name = $layerName; Keys = [ordered]@{ SC_0010 = 'KC_EXLM'; SC_0011 = 'KC_AT'; SC_0012 = 'KC_HASH'; SC_0013 = 'KC_DLR' } }) }) } | ConvertTo-Json -Depth 8
            [System.IO.File]::WriteAllText($file, $json, (New-Object System.Text.UTF8Encoding($false)))
            Select-TabById $w 'TabImport'; Start-Sleep -Milliseconds 400
            $before = Get-AllTopWindowHandles $script:proc.Id
            Invoke-ImportSource $w 'ImportSourceKasane'
            $fd = Find-NewTopWindow $script:proc.Id $before -timeoutMs 8000
            Set-ForegroundWindowFor $fd; Start-Sleep -Milliseconds 600
            # ファイル名の欄（コントロール ID 1148 の ComboBoxEx32 の中の Edit）に、WM_SETTEXT でパスを書き、WM_COMMAND(IDOK) で「開く」を押す。
            # キーを送る方法も、UI Automation で欄を探す方法も、VM では届かなかった（2026-12-02）。
            if (-not ('GuiUia.FileDlg' -as [type])) {
                Add-Type -Namespace GuiUia -Name FileDlg -MemberDefinition @"
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern System.IntPtr GetDlgItem(System.IntPtr h, int id);
[System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)] public static extern System.IntPtr FindWindowEx(System.IntPtr p, System.IntPtr a, string cls, string name);
[System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)] public static extern System.IntPtr SendMessage(System.IntPtr h, int msg, System.IntPtr w, string l);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern System.IntPtr SendMessage(System.IntPtr h, int msg, System.IntPtr w, System.IntPtr l);
"@
            }
            $dh = [System.IntPtr]$fd.Current.NativeWindowHandle
            $edit = [System.IntPtr]::Zero; $sw = [System.Diagnostics.Stopwatch]::StartNew()
            while ($edit -eq [System.IntPtr]::Zero -and $sw.ElapsedMilliseconds -lt 6000) {
                $cbx = [GuiUia.FileDlg]::GetDlgItem($dh, 1148)
                if ($cbx -ne [System.IntPtr]::Zero) {
                    $cb = [GuiUia.FileDlg]::FindWindowEx($cbx, [System.IntPtr]::Zero, 'ComboBox', $null)
                    $edit = if ($cb -ne [System.IntPtr]::Zero) { [GuiUia.FileDlg]::FindWindowEx($cb, [System.IntPtr]::Zero, 'Edit', $null) } else { [GuiUia.FileDlg]::FindWindowEx($cbx, [System.IntPtr]::Zero, 'Edit', $null) }
                }
                if ($edit -eq [System.IntPtr]::Zero) { Start-Sleep -Milliseconds 300 }
            }
            if ($edit -eq [System.IntPtr]::Zero) { throw "ファイル名の欄が見つかりません（$($fd.Current.Name)）" }
            [void][GuiUia.FileDlg]::SendMessage($edit, 0x000C, [System.IntPtr]::Zero, $file)   # WM_SETTEXT
            Start-Sleep -Milliseconds 400
            [void][GuiUia.FileDlg]::SendMessage($dh, 0x0111, [System.IntPtr]1, [System.IntPtr]::Zero)   # WM_COMMAND, IDOK
            Start-Sleep -Milliseconds 1500
            Save-Shot $w 'impexp-import-layer'
        }
        Close-Top $w
    }
}
finally {
    if ($script:proc -and -not $script:proc.HasExited) { $script:proc.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 800; if (-not $script:proc.HasExited) { $script:proc.Kill() } }
}

# ダークモードの 1 枚(12 章)。別のプロセスで、色のモードだけ変えて撮る。
if (-not $Dark -and (Want 'settings-dark')) {
    Write-TrayConfig 'Dark'
    $script:proc = Start-Process $EXE -PassThru
    try {
        Start-Sleep -Milliseconds 2500
        $main = Find-TopWindowByProcess $script:proc.Id -timeoutMs 10000
        Run-Shot 'settings-dark' {
            $d = Open-Settings $main; Select-TabById $d 'TabGeneral'; Start-Sleep -Milliseconds 400
            Save-Shot $d 'settings-dark'; Close-Top $d
        }
    }
    finally { if (-not $script:proc.HasExited) { $script:proc.Kill() } }
}

''
"撮影できた画面: $($script:ok.Count) 枚 -> $OutDir"
if ($script:failed.Count -gt 0) {
    "撮影できなかった画面: $($script:failed.Count) 枚"
    $script:failed | ForEach-Object { "  $_" }
    Remove-Item $dataDir -Recurse -Force -ErrorAction SilentlyContinue
    exit 1
}

# 撮影用の保存先を片付ける(このスクリプトが作ったフォルダだけ)。
Remove-Item $dataDir -Recurse -Force -ErrorAction SilentlyContinue
