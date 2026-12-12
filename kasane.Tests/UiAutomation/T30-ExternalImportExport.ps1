# GUI-T30: UI Automation test for the Kanata / Karabiner-Elements import and export (2026-12-11).
# Opens the import/export window. On the import tab, opens "Kanata の設定を取り込む..." and "Karabiner-Elements の設定を取り込む...",
# converts a small file written to a temp folder, and checks the summary and buttons. On the export tab, chooses
# "このキーボード" and each external format, and checks that the export window converts at once. Nothing is imported or saved.
. "$PSScriptRoot\UiaLib.ps1"
$ErrorActionPreference = "Stop"
$EXE = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\kasane\bin\Debug\net8.0-windows\win-x64\kasane.exe"))
$fail = 0
function Chk([string]$label, [bool]$cond) {
    $v = if ($cond) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "  [$v] $label"
}
function Select-Radio([System.Windows.Automation.AutomationElement]$el) {
    $p = $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    $p.Select()
}
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("kasane-t30-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmp | Out-Null
$kbd = Join-Path $tmp "t30.kbd"
@"
(defsrc caps a)
(deflayer base (tap-hold 200 200 esc lctl) (fork a b ()))
"@ | Set-Content -Path $kbd -Encoding UTF8
$json = Join-Path $tmp "karabiner.json"
@"
{ "profiles": [ { "name": "Default", "selected": true,
  "complex_modifications": { "rules": [ { "description": "caps", "manipulators": [
    { "type": "basic", "from": { "key_code": "caps_lock" }, "to": [ { "key_code": "left_control" } ], "to_if_alone": [ { "key_code": "escape" } ] },
    { "type": "basic", "from": { "pointing_button": "button1" }, "to": [ { "key_code": "a" } ] } ] } ] } } ] }
"@ | Set-Content -Path $json -Encoding UTF8

$proc = $null
try {
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 1500
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 8000
    Set-ForegroundWindowFor $main

    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main "BtnImportExport")
    $dlg = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Select-TabById $dlg "TabImport"
    Start-Sleep -Milliseconds 300

    # ---- Kanata の取り込み ----
    $b = Get-AllTopWindowHandles $proc.Id
    Invoke-ImportSource $dlg "ImportSourceKanata"
    $w = Find-NewTopWindow $proc.Id $b -timeoutMs 6000
    Start-Sleep -Milliseconds 400
    Chk "kanata: import is disabled before converting" (-not (Find-ChildByAutomationId $w "ExternalAcceptButton").Current.IsEnabled)
    $noOptions = $true
    try { Find-ChildByAutomationId $w "KarabinerCommandToWin" -timeoutMs 500 | Out-Null; $noOptions = $false } catch { }
    Chk "kanata: no Karabiner options" $noOptions
    Set-ElementValue (Find-ChildByAutomationId $w "ExternalPath") $kbd
    Invoke-Element (Find-ChildByAutomationId $w "ExternalConvertButton")
    Start-Sleep -Milliseconds 600
    $summary = (Find-ChildByAutomationId $w "ExternalSummary").Current.Name
    Chk "kanata: the summary counts the unsupported fork ($summary)" ($summary -match "変換できない 1 件")
    Chk "kanata: import is enabled after converting" ((Find-ChildByAutomationId $w "ExternalAcceptButton").Current.IsEnabled)
    Invoke-Element (Find-ChildByAutomationId $w "ExternalAcceptButton")
    Start-Sleep -Milliseconds 600
    $path = (Find-ChildByAutomationId $dlg "ImportPath").Current.Name
    Chk "kanata: the import tab shows the converted file ($path)" ($path -match "\(Kanata\)t30\.kbd")
    Chk "kanata: the import button is enabled" ((Find-ChildByAutomationId $dlg "ImportDoButton").Current.IsEnabled)
    Chk "kanata: Add is selected by default" ((Find-ChildByAutomationId $dlg "ImportModeAppend").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected)

    # ---- Karabiner の取り込み ----
    $b = Get-AllTopWindowHandles $proc.Id
    Invoke-ImportSource $dlg "ImportSourceKarabiner"
    $w = Find-NewTopWindow $proc.Id $b -timeoutMs 6000
    Start-Sleep -Milliseconds 400
    Chk "karabiner: has the modifier options" ((Find-ChildByAutomationId $w "KarabinerCommandToWin") -and (Find-ChildByAutomationId $w "KarabinerCommandToCtrl"))
    Set-ElementValue (Find-ChildByAutomationId $w "ExternalPath") $json
    Invoke-Element (Find-ChildByAutomationId $w "ExternalConvertButton")
    Start-Sleep -Milliseconds 600
    $summary = (Find-ChildByAutomationId $w "ExternalSummary").Current.Name
    Chk "karabiner: the summary counts the unsupported pointing_button ($summary)" ($summary -match "変換できない 1 件")
    $combo = Find-ChildByAutomationId $w "KarabinerProfileCombo"
    Chk "karabiner: the profile list is filled" ($combo.Current.IsEnabled -and ((Get-ComboSelectedName $combo) -match "Default"))
    Invoke-Element (Find-ChildByAutomationId $w "ExternalCancelButton")
    Start-Sleep -Milliseconds 400

    # ---- 書き出し ----
    Select-TabById $dlg "TabExport"
    Start-Sleep -Milliseconds 300
    Select-Radio (Find-ChildByAutomationId $dlg "ExportScopeKeyboard")
    foreach ($fmt in @(@{ Id = "ExportFormatKanata"; Expect = "defsrc|deflayer|書き出す|\(defcfg" }, @{ Id = "ExportFormatKarabiner"; Expect = "title" }, @{ Id = "ExportFormatNodoka"; Expect = "def key" })) {
        $radio = Find-ChildByAutomationId $dlg $fmt.Id
        Chk "export: $($fmt.Id) is enabled for this keyboard" $radio.Current.IsEnabled
        Select-Radio $radio
        $b = Get-AllTopWindowHandles $proc.Id
        Invoke-Element (Find-ChildByAutomationId $dlg "ExportDoButton")
        $w = Find-NewTopWindow $proc.Id $b -timeoutMs 6000
        Start-Sleep -Milliseconds 600
        $summary = (Find-ChildByAutomationId $w "ExternalExportSummary").Current.Name
        Chk "export $($fmt.Id): converted at once ($summary)" ($summary -match "変換できた")
        Chk "export $($fmt.Id): save is enabled" ((Find-ChildByAutomationId $w "ExternalExportSaveButton").Current.IsEnabled)
        Invoke-Element (Find-ChildByAutomationId $w "ExternalExportCloseButton")
        Start-Sleep -Milliseconds 400
    }
    Select-Radio (Find-ChildByAutomationId $dlg "ExportScopeAll")
    Start-Sleep -Milliseconds 200
    Chk "export: the external formats are disabled for Everything" (-not (Find-ChildByAutomationId $dlg "ExportFormatKanata").Current.IsEnabled)
    Chk "export: the Nodoka format is disabled for Everything" (-not (Find-ChildByAutomationId $dlg "ExportFormatNodoka").Current.IsEnabled)

    Invoke-Element (Find-ChildByAutomationId $dlg "CloseButton")
    "=== FAIL COUNT: $fail ==="
}
catch { "EXCEPTION: $_"; $fail++ }
finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
exit $fail
