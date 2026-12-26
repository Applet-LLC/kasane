<#
.SYNOPSIS
  マニュアル用に、共有範囲・メインのキーボードの画面と、名前付きのボタンの確認画面を撮る（Capture-Manual.ps1 の続き）。
.DESCRIPTION
  撮る画面ID: editor-shared-banner, settings-features-shared, settings-scope-list, scope-change-confirm,
              apply-replace-shared-confirm, editor-close-confirm-admin
  - キーボードが 3 台以上つながり、すべて「すべてのキーボードで共有」になっている PC で実行する。
  - サブスクか Pro のライセンスが必要（フリー版では、共有範囲を変えられない）。
  - 昇格した PowerShell で実行する。
  - settings-scope-list と scope-change-confirm では、キーボードの共有範囲を一時的に変え、終わったら元に戻す。
    ドライバの LayerMaps に、変えた先の保存先（M_… / I_…）が残る。実行の前に
    HKLM\SYSTEM\CurrentControlSet\Services\kbdlayer\Parameters を reg export で控え、あとで消すこと。
  - キーボードへの適用はしない（確認の画面を撮ったら「戻る」で閉じる）。
  - 設定フォルダは C:\kasane-data の一時フォルダ（終わると消す）。表示倍率は 150% でそろえる。
#>
param(
    [ValidateSet('ja', 'en')][string]$Lang = 'ja',
    [string]$InstallDir = 'C:\Program Files\applet\kasane',
    [string]$OutDir = '',
    [string]$DataDir = 'C:\kasane-data'
)
. "$PSScriptRoot\UiaLib.ps1"
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$exe = Join-Path $InstallDir 'keymap-gui\kasane.exe'
$tool = Join-Path $InstallDir 'KeymapTool.exe'
if (-not $OutDir) { $OutDir = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\docs\manual\img\$Lang")) }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
if (Test-Path $DataDir) { throw "$DataDir がすでにあります。中身を確かめて、削除してから実行してください。" }

if (-not ('GuiUia.Shot2' -as [type])) {
    Add-Type -Namespace GuiUia -Name Shot2 -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct RECT { public int Left, Top, Right, Bottom; }
[System.Runtime.InteropServices.DllImport("dwmapi.dll")]
public static extern int DwmGetWindowAttribute(System.IntPtr hwnd, int attr, out RECT rect, int size);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetProcessDPIAware();
'@
}
[void][GuiUia.Shot2]::SetProcessDPIAware()

# ---- 接続中のキーボード（内蔵を先頭にする） ----
$found = @(); $cur = $null
foreach ($line in (& $tool --list)) {
    if ($line -match 'UniqId=([0-9A-F]{8}).*HardwareId=(\S+)') { $cur = [pscustomobject]@{ Id = $Matches[1]; Hw = $Matches[2]; Model = ''; Binding = '' }; $found += $cur }
    elseif ($cur -and $line -match 'ModelKey=([0-9A-F]{8}) Binding=(\w+)') { $cur.Model = $Matches[1]; $cur.Binding = $Matches[2] }
}
$kb = @($found | Sort-Object { $_.Hw -notlike 'ACPI*' }, Id)
if ($kb.Count -lt 3) { throw "キーボードが 3 台必要です（$($kb.Count) 台）。" }
if ($kb | Where-Object Binding -ne 'global') { throw '共有範囲が global でないキーボードがあります。設定を変えないため、中止します。' }
$names = if ($Lang -eq 'en') { 'ThinkPad built-in keyboard', 'USB keyboard', 'Wireless keyboard' } else { 'ThinkPad 内蔵キーボード', 'USB キーボード', 'ワイヤレスキーボード' }

function Set-Scope([string]$id, [string]$scope) {
    & $tool --set-scope $id $scope | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "共有範囲を変えられません: $id $scope（サブスクか Pro のライセンスが必要です）" }
}

# 設定フォルダを作り直す。$mains は、保存先 → メインの UniqId。
function New-Data([hashtable]$mains) {
    if (Test-Path $DataDir) { Remove-Item $DataDir -Recurse -Force }
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    New-Item -ItemType Directory -Force "$DataDir\_state", "$DataDir\_config" | Out-Null
    $ui = if ($Lang -eq 'en') { 'English' } else { 'Japanese' }
    $tray = @{ UiLanguage = $ui; ColorMode = 'Light' } | ConvertTo-Json
    [IO.File]::WriteAllText("$DataDir\_config\tray.json", $tray, $utf8)
    [IO.File]::WriteAllText("$DataDir\tray.json", $tray, $utf8)
    [IO.File]::WriteAllText("$DataDir\_state\editor-state.json", (@{ Version = 1; LastSelected = $kb[0].Id; Mains = $mains } | ConvertTo-Json), $utf8)
    for ($i = 0; $i -lt 3; $i++) {
        $dir = "$DataDir\_keyboards\$($kb[$i].Id)"; New-Item -ItemType Directory -Force $dir | Out-Null
        $p = [ordered]@{ Version = 1; UniqId = [Convert]::ToUInt32($kb[$i].Id, 16); HardwareId = $kb[$i].Hw; KeyboardName = $names[$i]; LayoutName = 'JP109'; Layers = @() }
        [IO.File]::WriteAllText("$dir\project.json", ($p | ConvertTo-Json), $utf8)
    }
}

function Save-Shot($window, [string]$id) {
    Set-ForegroundWindowFor $window
    try { $window.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern).Move(20, 20) } catch { }
    Start-Sleep -Milliseconds 700
    $r = New-Object GuiUia.Shot2+RECT
    [void][GuiUia.Shot2]::DwmGetWindowAttribute([IntPtr]$window.Current.NativeWindowHandle, 9, [ref]$r, [Runtime.InteropServices.Marshal]::SizeOf($r))
    $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
    $bmp = New-Object System.Drawing.Bitmap($w, $h); $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h))); $g.Dispose()
    $bmp.Save((Join-Path $OutDir "$id.png"), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    "  撮影: $id ($w x $h)"
}
function Start-Editor {
    $script:proc = Start-Process $exe -PassThru
    Start-Sleep -Milliseconds 2500
    $m = Find-TopWindowByProcess $script:proc.Id -timeoutMs 30000
    Set-ForegroundWindowFor $m; Start-Sleep -Milliseconds 1200
    return $m
}
function Stop-Editor { if ($script:proc -and -not $script:proc.HasExited) { $script:proc.Kill(); $script:proc.WaitForExit(5000) | Out-Null } }   # 閉じるときの確認を出さない
function Open-By([scriptblock]$action) {
    $before = Get-AllTopWindowHandles $script:proc.Id
    & $action
    return Find-NewTopWindow $script:proc.Id $before -timeoutMs 6000
}
function Press($win, [string]$id) { Invoke-Element (Find-ChildByAutomationId $win $id); Start-Sleep -Milliseconds 500 }

$env:KASANE = $DataDir
$script:proc = $null
try {
    # 1. メイン以外のキーボードを選んだ画面
    New-Data @{ G_All = $kb[1].Id }
    $m = Start-Editor
    Save-Shot $m 'editor-shared-banner'
    $d = Open-By { Invoke-Element (Find-ChildByAutomationId $m 'BtnSettings') }
    Select-TabById $d 'TabFeatures'; Start-Sleep -Milliseconds 400
    Save-Shot $d 'settings-features-shared'
    Stop-Editor

    # 2. 適用するときの確認、閉じるときの確認（メインが決まっていない状態。どちらも「戻る」で閉じる）
    New-Data @{}
    $m = Start-Editor
    $c = Open-By { Invoke-Element (Find-ChildByAutomationId $m 'BtnApply') }
    Save-Shot $c 'apply-replace-shared-confirm'
    Press $c 'ChoiceNo'
    $k = Open-By { Invoke-Element (Find-ChildByAutomationId $m 'Key_1') }
    Set-ElementValue (Find-ChildByAutomationId $k 'TxtToken') 'KC_F2'
    Press $k 'BtnOk'
    $c = Open-By { $m.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() }
    Save-Shot $c 'editor-close-confirm-admin'
    Press $c 'ChoiceCancel'
    Stop-Editor

    # 3. 接続中のキーボードの一覧（3 台を、別々の共有範囲にする）
    Set-Scope $kb[1].Id 'model'; Set-Scope $kb[2].Id 'instance'
    New-Data @{ G_All = $kb[0].Id; "M_$($kb[1].Model)" = $kb[1].Id }
    $m = Start-Editor
    $d = Open-By { Invoke-Element (Find-ChildByAutomationId $m 'BtnSettings') }
    Select-TabById $d 'TabScope'; Start-Sleep -Milliseconds 600
    Save-Shot $d 'settings-scope-list'
    Stop-Editor
    Set-Scope $kb[1].Id 'global'; Set-Scope $kb[2].Id 'global'

    # 4. 共有範囲を変えたときの確認（内蔵を「この1台だけ」にしておき、画面から「すべてのキーボードで共有」に戻す）
    Set-Scope $kb[0].Id 'instance'
    New-Data @{}
    $m = Start-Editor
    $d = Open-By { Invoke-Element (Find-ChildByAutomationId $m 'BtnSettings') }
    Select-TabById $d 'TabScope'; Start-Sleep -Milliseconds 400
    (Find-ChildByAutomationId $d 'ScopeGlobal').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $c = Open-By { Invoke-Element (Find-ChildByAutomationId $d 'ScopeApplyButton') }   # 型番の違うキーボードがあるときの確認
    Press $c 'ChoiceYes'
    $c = Open-By { $d.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() }
    Save-Shot $c 'scope-change-confirm'
    Press $c 'ChoiceNo'   # 今は変えない
}
finally {
    Stop-Editor
    foreach ($k in $kb) { & $tool --set-scope $k.Id global | Out-Null }
    if (Test-Path $DataDir) { Remove-Item $DataDir -Recurse -Force -ErrorAction SilentlyContinue }
    & $tool --list | Select-String 'UniqId|Binding'
}
