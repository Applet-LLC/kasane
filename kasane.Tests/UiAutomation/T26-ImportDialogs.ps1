# GUI-T26: エクスポート／インポート・KLE・のどか・ウィンドウ選択の監査と、キー操作（アクセシビリティ計画 1-4f）。何も保存しない。
#  - 各画面で、操作できる要素の Name が空でない。
#  - KLE のキー図は、Tab 停止が1つで、矢印キーで動き、Tab で表へ行ける。
#  - 独自の確認ダイアログ（ChoiceBox）: Esc は「戻る」と同じ。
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
function Get-Unnamed($window) {
    $types = @("ControlType.Button", "ControlType.Edit", "ControlType.ComboBox", "ControlType.CheckBox", "ControlType.RadioButton", "ControlType.List", "ControlType.DataGrid")
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $bad = @()
    foreach ($el in $all) {
        $c = $el.Current
        if (-not $c.IsKeyboardFocusable -or $c.IsOffscreen) { continue }
        if ($types -notcontains $c.ControlType.ProgrammaticName) { continue }
        if ($c.ControlType.ProgrammaticName -eq "ControlType.Edit" -and $c.AutomationId -eq "PART_EditableTextBox") { continue }
        if ([string]::IsNullOrWhiteSpace($c.Name)) { $bad += "$($c.ControlType.ProgrammaticName):$($c.AutomationId)" }
    }
    return $bad
}
function Open-Win($main, [string]$id) {
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main $id)
    $w = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 800
    return $w
}
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("kasane-t26-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmp | Out-Null
$kle = Join-Path $tmp "t26.json"
'[["Esc",{"x":1},"F1","Q"],["A","S","D"]]' | Set-Content -Path $kle -Encoding UTF8
$dataDir = Join-Path $tmp "data"
New-Item -ItemType Directory -Path $dataDir | Out-Null
[System.IO.File]::WriteAllText((Join-Path $dataDir "tray.json"), '{"UiLanguage":"Japanese"}', (New-Object System.Text.UTF8Encoding($false)))
$oldEnv = $env:KASANE
$proc = $null
try {
    $env:KASANE = $dataDir
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 6000
    # 名前の無い窓（ツールチップなど）を取らないよう、タイトルで探す
    $main = Find-TopWindowByProcess $proc.Id "かさね" -timeoutMs 12000
    Set-ForegroundWindowFor $main

    # ---- エクスポート／インポート ----
    $ie = Open-Win $main "BtnImportExport"
    foreach ($tab in @("TabExport", "TabImport", "TabClear")) {
        Select-TabById $ie $tab; Start-Sleep -Milliseconds 500
        $bad = @(Get-Unnamed $ie)
        "  import/export $tab`: unnamed = $($bad -join ', ')"
        Chk "import/export $tab`: every operable element has a name" ($bad.Count -eq 0)
    }
    # のどか
    Select-TabById $ie "TabImport"; Start-Sleep -Milliseconds 400
    (Find-ChildByAutomationId $ie "ImportSourceNodoka").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); $nd = Open-Win $ie "ImportOpenButton"
    $bad = @(Get-Unnamed $nd)
    "  nodoka: unnamed = $($bad -join ', ')"
    Chk "nodoka: every operable element has a name" ($bad.Count -eq 0)
    Invoke-Element (Find-ChildByAutomationId $nd "NodokaCancelButton"); Start-Sleep -Milliseconds 500
    Invoke-Element (Find-ChildByAutomationId $ie "CloseButton"); Start-Sleep -Milliseconds 500

    # ---- KLE ----
    $w = Open-Win $main "BtnAddKle"
    Set-ElementValue (Find-ChildByAutomationId $w "KleFileBox") $kle
    Invoke-Element (Find-ChildByAutomationId $w "KleLoadButton"); Start-Sleep -Milliseconds 900
    $bad = @(Get-Unnamed $w)
    "  kle: unnamed = $($bad -join ', ')"
    Chk "kle: every operable element has a name" ($bad.Count -eq 0)
    $k1 = Find-ChildByAutomationId $w "KleKey1"
    Chk "a key's name has its state and keycode ('$($k1.Current.Name)')" ($k1.Current.Name -match "KC_|キーコードなし")
    $k1.SetFocus(); Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{RIGHT}"); Start-Sleep -Milliseconds 300
    Chk "Right arrow moves to the next key ('$(Focused-Id)')" ((Focused-Id) -match "^KleKey" -and (Focused-Id) -ne "KleKey1")
    [System.Windows.Forms.SendKeys]::SendWait("{TAB}"); Start-Sleep -Milliseconds 300
    Chk "Tab leaves the key map and reaches the key list, not the pick button ('$(Focused-Id)')" (-not ((Focused-Id) -match "^KleKey") -and (Focused-Id) -ne "KlePickKeycodeButton")
    Invoke-Element (Find-ChildByAutomationId $w "KleCancelButton"); Start-Sleep -Milliseconds 500

    # ---- ウィンドウ選択 ----
    Invoke-Element (Find-ChildByAutomationId $main "BtnSettings"); Start-Sleep -Milliseconds 1500
    $set = Find-TopWindowByProcess $proc.Id "設定" -timeoutMs 8000
    Select-TabById $set "TabAppRules"; Start-Sleep -Milliseconds 400
    $rule = Open-Win $set "AddRuleButton"
    $wp = Open-Win $rule "PickWindowButton"
    $bad = @(Get-Unnamed $wp)
    "  window picker: unnamed = $($bad -join ', ')"
    Chk "window picker: every operable element has a name" ($bad.Count -eq 0)
    Invoke-Element (Find-ChildByAutomationId $wp "CancelButton"); Start-Sleep -Milliseconds 400
    Invoke-Element (Find-ChildByAutomationId $rule "CancelButton"); Start-Sleep -Milliseconds 400
    Invoke-Element (Find-ChildByAutomationId $set "CancelButton"); Start-Sleep -Milliseconds 500

    # ---- ChoiceBox: 未保存の変更があるまま「全体一括の書き出し」→ 確認 ----
    $before = Get-AllTopWindowHandles $proc.Id
    (Find-ChildByAutomationId $main "Key_2").SetFocus(); Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    $dlg = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 700
    Select-ListItemByIndex (Find-ChildByAutomationId $dlg "LstCategories") 1; Start-Sleep -Milliseconds 600
    Invoke-Element (Find-ChildByAutomationId $dlg "KeycodeButton_KC_D"); Start-Sleep -Milliseconds 300
    Invoke-Element (Find-ChildByAutomationId $dlg "BtnOk"); Start-Sleep -Milliseconds 800
    $ie = Open-Win $main "BtnImportExport"
    Select-TabById $ie "TabExport"; Start-Sleep -Milliseconds 400
    (Find-ChildByAutomationId $ie "ExportScopeAll").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $ie "ExportDoButton")
    $cb = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 600
    Chk "the choice box has three named buttons" ((Find-ChildByAutomationId $cb "ChoiceYes").Current.Name -match "保存して続ける" -and (Find-ChildByAutomationId $cb "ChoiceNo").Current.Name -match "保存せずに続ける" -and (Find-ChildByAutomationId $cb "ChoiceCancel").Current.Name -match "戻る")
    Chk "focus starts on the default button ('$(Focused-Id)')" ((Focused-Id) -eq "ChoiceYes")
    $cbHandle = $cb.Current.NativeWindowHandle.ToString()
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep -Milliseconds 700
    Chk "Esc closes it as 'Go back'" (-not ((Get-AllTopWindowHandles $proc.Id) -contains $cbHandle))
    Chk "the import/export window is still open and no file dialog appeared" ((Get-AllTopWindowHandles $proc.Id).Count -eq ($before.Count))
    Invoke-Element (Find-ChildByAutomationId $ie "CloseButton"); Start-Sleep -Milliseconds 500
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally {
    $env:KASANE = $oldEnv
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
"=== FAIL COUNT: $fail ==="
