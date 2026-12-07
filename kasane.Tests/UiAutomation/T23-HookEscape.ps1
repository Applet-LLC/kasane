# GUI-T23: 計測画面（特定・キャリブレーション）の、フックの逃げ道（アクセシビリティ計画 1-4b）。
# 開いただけでは計測を始めない／「計測を開始」にフォーカスがある／開始前は Esc で閉じられる／開始すると「開始」が消える。
# 注意: Esc の長押しによる中止そのものは、自動化できない。LL フックは、注入されたキー（SendKeys・SendInput）を通すので、
# 長押しを人工的に作れない。実機で、物理キーの Esc を1秒押し続けて確認する（チェックリスト: 計測中に Esc 長押し → 止まる → フォーカスが「開始」に戻る）。
. "$PSScriptRoot\UiaLib.ps1"
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
$EXE = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\kasane\bin\Debug\net8.0-windows\win-x64\kasane.exe"))
$fail = 0
function Chk([string]$label, [bool]$cond) {
    $v = if ($cond) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "  [$v] $label"
}
function Has($w, [string]$id) { try { [void](Find-ChildByAutomationId $w $id -timeoutMs 700); return $true } catch { return $false } }
function Focused-Id { try { [System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId } catch { "" } }

$proc = $null
try {
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 1800
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 8000
    Set-ForegroundWindowFor $main

    # --- キャリブレーション ---
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main "BtnCalibrateAll")
    $cal = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 700
    $start = Find-ChildByAutomationId $cal "BtnStart"
    Chk "calibration: the Start button exists and is keyboard-focusable" ($start.Current.IsKeyboardFocusable)
    Chk "calibration: the note says measuring has not started" ((Find-ChildByAutomationId $cal "TxtNote").Current.Name -match "始まっていません|not started")
    Chk "calibration: the keyboard focus is on the Start button when it opens (got '$(Focused-Id)')" ((Focused-Id) -eq "BtnStart")
    # 開始前は、Tab が使える（キーを奪っていない）。Esc で閉じられる。
    [System.Windows.Forms.SendKeys]::SendWait("{TAB}")
    Start-Sleep -Milliseconds 300
    Chk "calibration: Tab moves focus while idle (got '$(Focused-Id)')" ((Focused-Id) -ne "")
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}")
    Start-Sleep -Milliseconds 800
    $still = Get-AllTopWindowHandles $proc.Id
    Chk "calibration: Esc closes the window while idle" (@($still | Where-Object { $before -notcontains $_ }).Count -eq 0)

    # 開始 → 「開始」が消える → 閉じる
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main "BtnCalibrateAll")
    $cal = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 700
    Invoke-Element (Find-ChildByAutomationId $cal "BtnStart")
    Start-Sleep -Milliseconds 500
    Chk "calibration: the Start button goes away once measuring" (-not (Has $cal "BtnStart"))
    Invoke-Element (Find-ChildByAutomationId $cal "BtnCancel")
    Start-Sleep -Milliseconds 2000

    # --- 押して特定（読み取り専用・キーボードなしのときは、ボタンが使えない） ---
    $identify = Find-ChildByAutomationId $main "BtnIdentify"
    if ($identify.Current.IsEnabled) {
        $before = Get-AllTopWindowHandles $proc.Id
        Invoke-Element $identify
        # ツールチップ（Popup）を新しいウィンドウと取り違えない。
        $idw = $null
        for ($k = 0; $k -lt 30 -and -not $idw; $k++) {
            Start-Sleep -Milliseconds 300
            foreach ($h in (Get-AllTopWindowHandles $proc.Id)) {
                if ($before -contains $h) { continue }
                $cand = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr][int64]$h)
                if ($cand.Current.ClassName -ne "Popup") { $idw = $cand; break }
            }
        }
        Start-Sleep -Milliseconds 700
        $st = Find-ChildByAutomationId $idw "StartButton"
        Chk "identify: the Start button exists, is enabled, and has focus" ($st.Current.IsEnabled -and (Focused-Id) -eq "StartButton")
        [System.Windows.Forms.SendKeys]::SendWait("{ESC}")
        Start-Sleep -Milliseconds 800
        $still = Get-AllTopWindowHandles $proc.Id
        Chk "identify: Esc closes the window while idle" (@($still | Where-Object { $before -notcontains $_ }).Count -eq 0)
    } else { "  (identify button disabled here; skipped)" }
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally { if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }
"=== FAIL COUNT: $fail ==="
