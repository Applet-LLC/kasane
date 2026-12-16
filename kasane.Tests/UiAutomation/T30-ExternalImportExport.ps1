# GUI-T30: UI Automation test for the Kanata / Karabiner-Elements / DvorakJ import and export (2026-12-11, DvorakJ 2026-12-13).
# Opens the import/export window. On the import tab, opens "Kanata の設定を取り込む...", "Karabiner-Elements の設定を取り込む..."
# and "DvorakJ の設定...", converts small files written to a temp folder, and checks the summary and buttons. On the export tab, chooses
# "このキーボード" and each external format, and checks that the export window converts at once. Nothing is saved.
# DvorakJ: a single Japanese layout file is converted as soon as it is chosen, and "かな配列として取り込む" imports it into the
# working copy without the item choices (IME link off, so helper.json is not written; 2026-12-16).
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
# DvorakJ のフォルダ一式。setting.ini は本物と同じく UTF-16 LE (BOM 付き)、配列ファイルは UTF-8 (BOM なし)・CRLF。
$dvj = Join-Path $tmp "dvj"
New-Item -ItemType Directory -Path (Join-Path $dvj "user"), (Join-Path $dvj "data\lang\jpn") | Out-Null
[System.IO.File]::WriteAllText((Join-Path $dvj "DvorakJ.ahk"), "; dummy`r`n")
$ini = "[FilePath]`r`nUserJapaneseLayout=.\data\lang\jpn\t30.txt`r`n[key]`r`nis_SandS=1`r`nis_US_keyboard=0`r`nIs_kana_typing_mode=0`r`n"
[System.IO.File]::WriteAllText((Join-Path $dvj "user\setting.ini"), $ini, [System.Text.Encoding]::Unicode)
$tsuki = @"
順に打鍵する配列
-option-input[
    [d] | -20
]
[
１|２|３|４|５|６|７|８|９|０|  |
そ|こ|し|て|ょ|つ|ん|い|の|り|ち|
は|か|  |と|た|く|う|  |゛|き|れ|
す|け|に|な|さ|っ|る|、|。|゜|・|
]
[d][
  |  |  |  |  |  |  |  |  |  |  |
ぁ|ひ|ほ|ふ|め|ぬ|え|み|や|ぇ|  |
ぃ|を|ら|あ|よ|ま|お|も|わ|ゆ|  |
ぅ|へ|せ|ゅ|ゃ|む|ろ|ね|ー|ぉ|  |
]
"@ -replace "`r?`n", "`r`n"
[System.IO.File]::WriteAllText((Join-Path $dvj "data\lang\jpn\t30.txt"), $tsuki, (New-Object System.Text.UTF8Encoding($false)))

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

    # ---- DvorakJ の取り込み ----
    $b = Get-AllTopWindowHandles $proc.Id
    Invoke-ImportSource $dlg "ImportSourceDvorakJ"
    $w = Find-NewTopWindow $proc.Id $b -timeoutMs 6000
    Start-Sleep -Milliseconds 400
    Chk "dvorakj: has the folder button" ([bool](Find-ChildByAutomationId $w "DvorakJPickFolderButton"))
    $ime = Find-ChildByAutomationId $w "DvorakJImeLinkCheck"
    Chk "dvorakj: IME link is on by default" ($ime.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On)
    Chk "dvorakj: the layer is 1 by default" ((Get-ComboSelectedName (Find-ChildByAutomationId $w "DvorakJLayerCombo")) -eq "1")
    Set-ElementValue (Find-ChildByAutomationId $w "ExternalPath") $dvj
    Invoke-Element (Find-ChildByAutomationId $w "ExternalConvertButton")
    Start-Sleep -Milliseconds 600
    $summary = (Find-ChildByAutomationId $w "ExternalSummary").Current.Name
    Chk "dvorakj: the summary counts the dakuten that romaji cannot type ($summary)" ($summary -match "変換できない [1-9]\d* 件")
    Chk "dvorakj: import is enabled after converting" ((Find-ChildByAutomationId $w "ExternalAcceptButton").Current.IsEnabled)
    Invoke-Element (Find-ChildByAutomationId $w "ExternalAcceptButton")
    Start-Sleep -Milliseconds 600
    $path = (Find-ChildByAutomationId $dlg "ImportPath").Current.Name
    Chk "dvorakj: the import tab shows the folder ($path)" ($path -match "\(DvorakJ\)dvj$")
    $sum = (Find-ChildByAutomationId $dlg "ImportSummary").Current.Name
    # 日本語入力用配列は、M4（2026-12-14）からマクロではなくかな配列になる
    Chk "dvorakj: the import summary has layers and the kana layout ($($sum -replace "`n", " / "))" ($sum -match "レイヤー" -and $sum -match "かな配列")

    # ---- DvorakJ の日本語入力用配列のファイル 1 つ: かな配列として取り込む ----
    $b = Get-AllTopWindowHandles $proc.Id
    Invoke-ImportSource $dlg "ImportSourceDvorakJ"
    $w = Find-NewTopWindow $proc.Id $b -timeoutMs 6000
    Start-Sleep -Milliseconds 400
    Set-ToggleState (Find-ChildByAutomationId $w "DvorakJImeLinkCheck") $false   # helper.json に書かない
    Set-ElementValue (Find-ChildByAutomationId $w "ExternalPath") (Join-Path $dvj "data\lang\jpn\t30.txt")
    Invoke-Element (Find-ChildByAutomationId $w "ExternalConvertButton")
    Start-Sleep -Milliseconds 600
    $accept = Find-ChildByAutomationId $w "ExternalAcceptButton"
    Chk "dvorakj file: the accept button imports as a kana layout ($($accept.Current.Name))" ($accept.Current.Name -eq "かな配列として取り込む")
    $b = Get-AllTopWindowHandles $proc.Id
    Invoke-Element $accept
    Start-Sleep -Milliseconds 800
    # 今のキーボードにかな配列があれば、置き換えの確認が出る（Enter と Esc は「戻る」）。ここでは「替える」を押す（保存はしない）。
    $confirm = $null
    try { $confirm = Find-NewTopWindow $proc.Id $b -timeoutMs 800 } catch { }
    if ($confirm -and $confirm.Current.NativeWindowHandle -ne $w.Current.NativeWindowHandle) {
        try { Invoke-Element (Find-ChildByAutomationId $confirm "ChoiceYes" -timeoutMs 1000); Start-Sleep -Milliseconds 600 } catch { }
    }
    $sum = (Find-ChildByAutomationId $dlg "ImportSummary").Current.Name
    Chk "dvorakj file: the import tab says the kana layout was imported ($sum)" ($sum -match "かな配列「t30」を読み込みました")
    Chk "dvorakj file: the item choices are not used (import button disabled)" (-not (Find-ChildByAutomationId $dlg "ImportDoButton").Current.IsEnabled)

    # ---- 書き出し ----
    Select-TabById $dlg "TabExport"
    Start-Sleep -Milliseconds 300
    Select-Radio (Find-ChildByAutomationId $dlg "ExportScopeKeyboard")
    foreach ($fmt in @(@{ Id = "ExportFormatKanata"; Expect = "defsrc|deflayer|書き出す|\(defcfg" }, @{ Id = "ExportFormatKarabiner"; Expect = "title" }, @{ Id = "ExportFormatNodoka"; Expect = "def key" }, @{ Id = "ExportFormatDvorakJ"; Expect = "同時に打鍵する配列" })) {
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
        Select-TabById $w "ExternalExportContentTab"
        Chk "export $($fmt.Id): the text has '$($fmt.Expect)'" ((Get-ElementValue (Find-ChildByAutomationId $w "ExternalExportText")) -match $fmt.Expect)
        if ($fmt.Id -eq "ExportFormatDvorakJ") {
            Chk "export dvorakj: has the US keyboard option" ([bool](Find-ChildByAutomationId $w "DvorakJExportUsCheck"))
            Chk "export dvorakj: the save button saves to a folder" ((Find-ChildByAutomationId $w "ExternalExportSaveButton").Current.Name -match "フォルダに保存")
        }
        Invoke-Element (Find-ChildByAutomationId $w "ExternalExportCloseButton")
        Start-Sleep -Milliseconds 400
    }
    Select-Radio (Find-ChildByAutomationId $dlg "ExportScopeAll")
    Start-Sleep -Milliseconds 200
    Chk "export: the external formats are disabled for Everything" (-not (Find-ChildByAutomationId $dlg "ExportFormatKanata").Current.IsEnabled)
    Chk "export: the Nodoka format is disabled for Everything" (-not (Find-ChildByAutomationId $dlg "ExportFormatNodoka").Current.IsEnabled)
    Chk "export: the DvorakJ format is disabled for Everything" (-not (Find-ChildByAutomationId $dlg "ExportFormatDvorakJ").Current.IsEnabled)

    Invoke-Element (Find-ChildByAutomationId $dlg "CloseButton")
    "=== FAIL COUNT: $fail ==="
}
catch { "EXCEPTION: $_"; $fail++ }
finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
exit $fail
