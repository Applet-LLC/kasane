# GUI-T28: 予約キーの警告（アクセシビリティ計画 5b）。Caps Lock に LCtrl を割り当てる → 警告（既定は「戻る」）→ Esc で変わらない → 「それでも割り当てる」で変わり、
# キー図に警告が付く。普通のキー（2）への割り当ては、警告なし。空の一時フォルダで動かす。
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
function Open-Assign($main, [string]$keyId) {
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main $keyId)
    $d = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 800
    return $d
}
$dataDir = Join-Path ([System.IO.Path]::GetTempPath()) ("kasane-t28-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $dataDir | Out-Null
[System.IO.File]::WriteAllText((Join-Path $dataDir "tray.json"), '{"UiLanguage":"Japanese"}', (New-Object System.Text.UTF8Encoding($false)))
$oldEnv = $env:KASANE
$proc = $null
try {
    $env:KASANE = $dataDir
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 6000
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 12000
    Set-ForegroundWindowFor $main

    # 普通のキー: 警告なしで閉じる
    $dlg = Open-Assign $main "Key_2"
    Select-ListItemByIndex (Find-ChildByAutomationId $dlg "LstCategories") 1; Start-Sleep -Milliseconds 600
    Invoke-Element (Find-ChildByAutomationId $dlg "KeycodeButton_KC_D"); Start-Sleep -Milliseconds 300
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $dlg "BtnOk"); Start-Sleep -Milliseconds 900
    Chk "an ordinary key closes without a warning" ((Get-AllTopWindowHandles $proc.Id).Count -lt $before.Count)

    # Caps Lock → LCtrl
    $dlg = Open-Assign $main "Key_59"
    Select-ListItemByIndex (Find-ChildByAutomationId $dlg "LstCategories") 5; Start-Sleep -Milliseconds 600
    Invoke-Element (Find-ChildByAutomationId $dlg "KeycodeButton_KC_LCTRL"); Start-Sleep -Milliseconds 300
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $dlg "BtnOk")
    $cb = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 700
    Chk "a warning appears for Caps Lock" ($null -ne $cb)
    $text = ($cb.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }) -join " "
    Chk "it names the Narrator key" ($text -match "ナレーター")
    Chk "focus starts on the safe button ('$(Focused-Id)')" ((Focused-Id) -eq "ChoiceNo")
    $cbHandle = $cb.Current.NativeWindowHandle.ToString()
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep -Milliseconds 700
    Chk "Esc closes the warning" (-not ((Get-AllTopWindowHandles $proc.Id) -contains $cbHandle))
    Chk "the assign dialog is still open (nothing assigned)" ([bool](Find-ChildByAutomationId $dlg "BtnOk" -timeoutMs 1500))
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $dlg "BtnOk")
    $cb = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 500
    Invoke-Element (Find-ChildByAutomationId $cb "ChoiceYes"); Start-Sleep -Milliseconds 900
    $key = Find-ChildByAutomationId $main "Key_59"
    "  Key_59: $($key.Current.Name) / $($key.Current.HelpText)"
    Chk "the key is assigned LCtrl" ($key.Current.Name -match "LCtrl")
    Chk "the key map carries the warning in its help text" ($key.Current.HelpText -match "予約キー")
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally {
    $env:KASANE = $oldEnv
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    Start-Sleep -Milliseconds 300
    Remove-Item -Recurse -Force $dataDir -ErrorAction SilentlyContinue
}
"=== FAIL COUNT: $fail ==="
