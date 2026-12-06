# GUI-T20: キー図を、キーボードだけで操作できる（アクセシビリティ計画 1-1a）。前半: キー図にフォーカス → 矢印で移動 → Enter で割り当てダイアログ → Esc で戻る。
# 何も保存・適用しない。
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

$proc = $null
try {
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 1500
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 8000
    Set-ForegroundWindowFor $main

    $k2 = Find-ChildByAutomationId $main "Key_2"
    Chk "Key_2 is keyboard-focusable" ($k2.Current.IsKeyboardFocusable)
    Chk "Key_2 name includes the current assignment ('$($k2.Current.Name)')" ($k2.Current.Name -match ':')

    $k2.SetFocus()
    Start-Sleep -Milliseconds 300
    Chk "focus is on Key_2 (got '$(Focused-Id)')" ((Focused-Id) -eq "Key_2")

    [System.Windows.Forms.SendKeys]::SendWait("{RIGHT}")
    Start-Sleep -Milliseconds 300
    $after = Focused-Id
    Chk "Right arrow moves to another key (got '$after')" ($after -like "Key_*" -and $after -ne "Key_2")

    [System.Windows.Forms.SendKeys]::SendWait("{LEFT}")
    Start-Sleep -Milliseconds 300
    Chk "Left arrow comes back to Key_2 (got '$(Focused-Id)')" ((Focused-Id) -eq "Key_2")

    [System.Windows.Forms.SendKeys]::SendWait("{HOME}")
    Start-Sleep -Milliseconds 300
    $rowStart = Focused-Id
    Chk "Home moves to the start of the row (got '$rowStart')" ($rowStart -like "Key_*" -and $rowStart -ne "Key_2")

    # Enter -> key assign dialog -> Esc -> back
    $before = Get-AllTopWindowHandles $proc.Id
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    $dlg = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Chk "Enter opens the key assign dialog" ($null -ne $dlg)
    if ($dlg) {
        Start-Sleep -Milliseconds 400
        Invoke-Element (Find-ChildByAutomationId $dlg "BtnCancel")
        Start-Sleep -Milliseconds 500
    }
    "  focus after closing: '$(Focused-Id)'"

    # --- 1-1b: Tab 順への復帰・アクセスキー・ショートカット ---
    $k2 = Find-ChildByAutomationId $main "Key_2"
    $k2.SetFocus(); Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{F6}")
    Start-Sleep -Milliseconds 300
    $afterF6 = Focused-Id
    Chk "F6 leaves the keyboard view (got '$afterF6')" ($afterF6 -notlike "Key_*")
    [System.Windows.Forms.SendKeys]::SendWait("+{F6}")
    Start-Sleep -Milliseconds 300
    Chk "Shift+F6 returns to a key (got '$(Focused-Id)')" ((Focused-Id) -like "Key_*")

    $settings = Find-ChildByAutomationId $main "BtnSettings"
    Chk "settings button name has no access-key underscore ('$($settings.Current.Name)')" ($settings.Current.Name -notmatch "_")
    Chk "settings button exposes an access key ('$($settings.Current.AccessKey)')" ($settings.Current.AccessKey -match "S")

    # --- 1-3b: Ctrl+＋ / Ctrl+－ / Ctrl+0 でキー図が拡大・縮小する ---
    $k2.SetFocus(); Start-Sleep -Milliseconds 200
    $w0 = (Find-ChildByAutomationId $main "Key_2").Current.BoundingRectangle.Width
    [System.Windows.Forms.SendKeys]::SendWait("^{ADD}^{ADD}")
    Start-Sleep -Milliseconds 400
    $w1 = (Find-ChildByAutomationId $main "Key_2").Current.BoundingRectangle.Width
    Chk "Ctrl+Plus enlarges the keyboard view ($w0 -> $w1)" ($w1 -gt $w0 * 1.1)
    [System.Windows.Forms.SendKeys]::SendWait("^0")
    Start-Sleep -Milliseconds 400
    $w2 = (Find-ChildByAutomationId $main "Key_2").Current.BoundingRectangle.Width
    Chk "Ctrl+0 resets the zoom ($w2)" ([math]::Abs($w2 - $w0) -lt 1)

    $before = Get-AllTopWindowHandles $proc.Id
    $k2.SetFocus(); [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    $dlg = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 400
    $cap = Find-ChildByAutomationId $dlg "BtnCapture"
    Chk "capture button is keyboard-focusable" ($cap.Current.IsKeyboardFocusable)
    $help = Find-ChildByAutomationId $dlg "HelpButton"
    Chk "help button is keyboard-focusable and named ('$($help.Current.Name)')" ($help.Current.IsKeyboardFocusable -and $help.Current.Name -match "ヘルプ|Help")
    Invoke-Element (Find-ChildByAutomationId $dlg "BtnCancel")
    Start-Sleep -Milliseconds 400
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally { if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }
"=== FAIL COUNT: $fail ==="
