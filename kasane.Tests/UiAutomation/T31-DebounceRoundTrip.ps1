# GUI-T31: UI Automation round-trip + validation test for the "チャタリング防止" (Debounce) editor (2026-12-23).
# Pick a key and a time -> OK -> reopen -> the same values. A time out of range, text that is not a number,
# and the same key twice show an error and block OK. Nothing is applied to a keyboard.
. "$PSScriptRoot\UiaLib.ps1"
$ErrorActionPreference = "Stop"
$EXE = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\kasane\bin\Debug\net8.0-windows\win-x64\kasane.exe"))
$fail = 0
function Chk([string]$label, [bool]$cond) {
    $v = if ($cond) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "  [$v] $label"
}
function Child($dlg, [string]$id) { Find-ChildByAutomationId $dlg $id }
function Open-Editor {
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Child $main "BtnDebounces")
    $d = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 300
    $d
}
function Select-Item($dlg, [int]$i) { Select-ListItemByIndex (Child $dlg "IdList") $i; Start-Sleep -Milliseconds 300 }
# The key list is a drop-down: open it, select by index, close it.
function Select-Key($dlg, [int]$i) {
    $c = Child $dlg "DebounceKeyCombo"
    $c.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 300
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $item = $c.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)[$i]
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $c.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
    Start-Sleep -Milliseconds 300
}
function Selected-Key($dlg) {
    $s = (Child $dlg "DebounceKeyCombo").GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
    if ($s.Count) { $s[0].Current.Name } else { "" }
}
function Validation($dlg) { (Child $dlg "ValidationText").Current.Name }

$proc = $null
try {
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 1800
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 8000
    Set-ForegroundWindowFor $main

    $dlg = Open-Editor
    Select-Item $dlg 14
    Chk "the default time is 30 ms" ((Get-ElementValue (Child $dlg "DebounceTimeBox")) -eq "30")
    Select-Key $dlg 3
    $picked = Selected-Key $dlg
    Chk "a key with the default time validates OK" ((Validation $dlg) -eq "OK")
    Set-ElementValue (Child $dlg "DebounceTimeBox") "201"
    Start-Sleep -Milliseconds 200
    Chk "201 ms shows an error" (((Validation $dlg) -ne "OK") -and ((Validation $dlg) -match "200"))
    Set-ElementValue (Child $dlg "DebounceTimeBox") "abc"
    Start-Sleep -Milliseconds 200
    Chk "text that is not a number shows an error" ((Validation $dlg) -ne "OK")
    $handle = $dlg.Current.NativeWindowHandle.ToString()
    Invoke-Element (Child $dlg "OkButton")
    Start-Sleep -Milliseconds 400
    Chk "OK is blocked while there is an error" ((Get-AllTopWindowHandles $proc.Id) -contains $handle)
    Set-ElementValue (Child $dlg "DebounceTimeBox") "45"
    Start-Sleep -Milliseconds 200

    # The same key in another number.
    Select-Item $dlg 15
    Select-Key $dlg 3
    Invoke-Element (Child $dlg "OkButton")
    Start-Sleep -Milliseconds 400
    Chk "the same key twice blocks OK" (((Get-AllTopWindowHandles $proc.Id) -contains $handle) -and ((Validation $dlg) -match "14") -and ((Validation $dlg) -match "15"))
    Select-Key $dlg 0
    Invoke-Element (Child $dlg "OkButton")
    Start-Sleep -Milliseconds 600
    Chk "clearing the duplicate lets OK close the editor" ((Get-AllTopWindowHandles $proc.Id) -notcontains $handle)

    $dlg2 = Open-Editor
    Select-Item $dlg2 14
    Chk "the key round-trips ($picked)" (($picked -ne "") -and ((Selected-Key $dlg2) -eq $picked))
    Chk "the time round-trips (45)" ((Get-ElementValue (Child $dlg2 "DebounceTimeBox")) -eq "45")
    $count = (Child $dlg2 "DebounceCountText").Current.Name
    "  dropped count text: $count"
    Chk "the dropped count row says why there is no count yet" ($count.Length -gt 0)
    Select-Item $dlg2 15
    Chk "the cleared number is unused" ((Child $dlg2 "ItemDisabled").Current.IsEnabled -eq $false)

    # Leave the project as it was.
    Select-Item $dlg2 14
    Select-Key $dlg2 0
    Invoke-Element (Child $dlg2 "OkButton")
    Start-Sleep -Milliseconds 500
    "=== FAIL COUNT: $fail ==="
}
catch { "EXCEPTION: $_"; $fail++ }
finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
}
