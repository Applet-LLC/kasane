# GUI-T20b: キー図 → 割り当て → カテゴリ切替 → キーを選ぶ → OK → 保存（Ctrl+S）を、ほぼキーボードだけで行う（アクセシビリティ計画 1-4c）。
# 保存先は、空の一時フォルダ（KASANE）。利用者の設定には触れない。
. "$PSScriptRoot\UiaLib.ps1"
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
$EXE = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\kasane\bin\Debug\net8.0-windows\win-x64\kasane.exe"))
$fail = 0
function Chk([string]$label, [bool]$cond) {
    $v = if ($cond) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "  [$v] $label"
}
function Focused-Id { try { [System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId } catch { "" } }
function Has($w, [string]$id) { try { [void](Find-ChildByAutomationId $w $id -timeoutMs 700); return $true } catch { return $false } }

$dataDir = Join-Path ([System.IO.Path]::GetTempPath()) ("kasane-t20b-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $dataDir | Out-Null
[System.IO.File]::WriteAllText((Join-Path $dataDir "tray.json"), '{"UiLanguage":"Japanese"}', (New-Object System.Text.UTF8Encoding($false)))
$oldEnv = $env:KASANE
$proc = $null
try {
    $env:KASANE = $dataDir
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 2500
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 12000
    Set-ForegroundWindowFor $main

    # 「バージョン情報...」が、ボタンとして Tab で届く
    $about = Find-ChildByAutomationId $main "BtnAbout"
    Chk "main: the About button is keyboard-focusable" ($about.Current.IsKeyboardFocusable)

    # キー図 → Enter → 割り当て画面
    (Find-ChildByAutomationId $main "Key_2").SetFocus()
    Start-Sleep -Milliseconds 300
    $before = Get-AllTopWindowHandles $proc.Id
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    $dlg = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 700
    Chk "Enter on a key opens the assign dialog" ($null -ne $dlg)

    # カテゴリ一覧にフォーカスがあり、矢印キーで切り替わる
    $list = Find-ChildByAutomationId $dlg "LstCategories"
    Chk "the category list is focusable" ($list.Current.IsKeyboardFocusable)
    $list.SetFocus(); Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait("{HOME}{DOWN}")
    Start-Sleep -Milliseconds 700
    Chk "arrow keys switch the category (key buttons appear)" (Has $dlg "KeycodeButton_KC_D")

    # キーのボタンを選ぶ → キーコード欄に入る → OK
    Invoke-Element (Find-ChildByAutomationId $dlg "KeycodeButton_KC_D")
    Start-Sleep -Milliseconds 300
    $tok = Get-ElementValue (Find-ChildByAutomationId $dlg "TxtToken")
    Chk "picking a key fills the key code ('$tok')" ($tok -eq "KC_D")
    Invoke-Element (Find-ChildByAutomationId $dlg "BtnOk")
    Start-Sleep -Milliseconds 700

    # 保存（Ctrl+S）
    (Find-ChildByAutomationId $main "Key_2").SetFocus()
    Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("^s")
    Start-Sleep -Milliseconds 800
    $status = (Find-ChildByAutomationId $main "TxtStatus").Current.Name
    Chk "Ctrl+S saves and reports it ('$status')" ($status -match "保存しました|Saved")
    $files = @(Get-ChildItem -Path $dataDir -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne "tray.json" })
    Chk "a project file was written to the temporary data folder ($($files.Count) files)" ($files.Count -gt 0)
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally {
    $env:KASANE = $oldEnv
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 300
    Remove-Item -Recurse -Force $dataDir -ErrorAction SilentlyContinue
}
"=== FAIL COUNT: $fail ==="
