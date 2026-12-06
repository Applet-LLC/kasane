# GUI-T25: 設定画面のキーボード操作（アクセシビリティ計画 1-4e）。メモリ上だけ（設定の OK は押さない）。
#  1. アプリ別レイヤーの一覧で Enter → 編集画面が開く（設定画面の OK にはならない）。
#  2. 不正な値（TapTerm = abc）で OK → タイミングのタブに移り、その欄にフォーカスが行く。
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
    Start-Sleep -Milliseconds 6000
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 12000
    Set-ForegroundWindowFor $main
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main "BtnSettings")
    $set = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 700
    $setHandle = $set.Current.NativeWindowHandle.ToString()

    # 1. 規則を1件作る（共通の範囲）→ 一覧で Enter
    Select-TabById $set "TabAppRules"; Start-Sleep -Milliseconds 400
    $r = (Find-ChildByAutomationId $set "RulesScopeGlobal").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern); $r.Select()
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $set "AddRuleButton")
    $ed = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 400
    Set-ElementValue (Find-ChildByAutomationId $ed "RuleExe") "t25test.exe"
    Start-Sleep -Milliseconds 300
    Invoke-Element (Find-ChildByAutomationId $ed "OkButton")
    Start-Sleep -Milliseconds 600
    $list = Find-ChildByAutomationId $set "RulesList"
    Chk "the rules list has a name" (-not [string]::IsNullOrWhiteSpace($list.Current.Name))
    $items = $list.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    Select-ListItemByIndex $list ($items.Count - 1); Start-Sleep -Milliseconds 300
    $list.SetFocus(); Start-Sleep -Milliseconds 200
    $before = Get-AllTopWindowHandles $proc.Id
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    $ed2 = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 400
    Chk "Enter on the list opens the editor" ($null -ne $ed2)
    Chk "the settings window is still open" ((Get-AllTopWindowHandles $proc.Id) -contains $setHandle)
    Invoke-Element (Find-ChildByAutomationId $ed2 "CancelButton")
    Start-Sleep -Milliseconds 500

    # 2. 不正な値で OK → 該当の欄へ
    Select-TabById $set "TabTiming"; Start-Sleep -Milliseconds 400
    Set-ElementValue (Find-ChildByAutomationId $set "TapTermBox") "abc"
    Select-TabById $set "TabGeneral"; Start-Sleep -Milliseconds 300
    Invoke-Element (Find-ChildByAutomationId $set "OkButton")
    Start-Sleep -Milliseconds 800
    $sel = (Find-ChildByAutomationId $set "TabTiming").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
    Chk "OK with a bad value moves to the Timing tab" $sel
    Chk "focus is on the bad field ('$(Focused-Id)')" ((Focused-Id) -eq "TapTermBox")
    Chk "the error is shown" ((Find-ChildByAutomationId $set "SettingsError").Current.Name -match "エラー|Error")
    Invoke-Element (Find-ChildByAutomationId $set "CancelButton")
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally { if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }
"=== FAIL COUNT: $fail ==="
