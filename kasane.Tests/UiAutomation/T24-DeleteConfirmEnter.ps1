# GUI-T24: 削除の確認で Enter を押すと「キャンセル」になる（アクセシビリティ計画 1-4d）。取り返しのつかない操作を、うっかり確定しない。
# キー置換エディタで1件入れ、削除の確認を開いて Enter → 確認が閉じ、中身が残る。もう一度開いて「削除」ボタンを押すと消える。メモリ上だけ。
. "$PSScriptRoot\UiaLib.ps1"
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
$EXE = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\kasane\bin\Debug\net8.0-windows\win-x64\kasane.exe"))
$fail = 0
function Chk([string]$label, [bool]$cond) {
    $v = if ($cond) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "  [$v] $label"
}
function ListItemName($list, [int]$i) {
    $items = $list.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    return $items[$i].Current.Name
}
$proc = $null
try {
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 6000
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 12000
    Set-ForegroundWindowFor $main
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main "BtnKeyOverrides")
    $ko = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 700
    $list = Find-ChildByAutomationId $ko "IdList"
    $items = $list.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    $a = -1
    for ($i = 0; $i -lt $items.Count; $i++) { if ($items[$i].Current.Name -match '未使用|unused') { $a = $i; break } }
    Select-ListItemByIndex $list $a; Start-Sleep -Milliseconds 300
    Set-ElementValue (Find-ChildByAutomationId $ko "ModsBox") "MOD_LSFT"
    Set-ElementValue (Find-ChildByAutomationId $ko "KeyBox") "KC_F1"
    Set-ElementValue (Find-ChildByAutomationId $ko "ReplacementBox") "KC_F2"
    Start-Sleep -Milliseconds 300

    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $ko "DeleteItemButton")
    $confirm = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 500
    Chk "the confirm window opened" ($null -ne $confirm)
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    Start-Sleep -Milliseconds 600
    $still = $false; try { [void](Find-ChildByAutomationId $ko "DeleteItemButton" -timeoutMs 800); $still = $true } catch { }
    $open = (Get-AllTopWindowHandles $proc.Id).Count
    Chk "Enter closed the confirm window" ($open -eq ($before.Count))
    Chk "Enter did not delete (content stays: '$(ListItemName $list $a)')" ((ListItemName $list $a) -match 'KC_F1')

    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $ko "DeleteItemButton")
    $confirm = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 400
    Invoke-Element (Find-ChildByAutomationId $confirm "DeleteButton"); Start-Sleep -Milliseconds 500
    Chk "the Delete button deletes" (-not ((ListItemName $list $a) -match 'KC_F1'))
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally { if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }
"=== FAIL COUNT: $fail ==="
