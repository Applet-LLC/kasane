# GUI-T21: UIA の監査（アクセシビリティ計画 1-4a）。開いた画面の UIA ツリーを走査し、操作できる要素（フォーカスできるボタン・入力欄・コンボ・チェック）の
# Name が空でないことを確かめる。まず、メイン画面と、キーの割り当て画面。以降のチェックポイントで、対象の画面を足していく。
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

# 操作できる要素で、Name が空のものの一覧（AutomationId と種類）を返す。
function Get-Unnamed($window) {
    $types = @("ControlType.Button", "ControlType.Edit", "ControlType.ComboBox", "ControlType.CheckBox", "ControlType.RadioButton")
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $bad = @()
    foreach ($el in $all) {
        $c = $el.Current
        if (-not $c.IsKeyboardFocusable -or $c.IsOffscreen) { continue }
        if ($types -notcontains $c.ControlType.ProgrammaticName) { continue }
        # ComboBox の中の編集欄は、コンボ自身が名前を持つので除く。
        if ($c.ControlType.ProgrammaticName -eq "ControlType.Edit" -and $c.ClassName -eq "TextBox" -and $c.AutomationId -eq "PART_EditableTextBox") { continue }
        if ([string]::IsNullOrWhiteSpace($c.Name)) { $bad += "$($c.ControlType.ProgrammaticName):$($c.AutomationId)" }
    }
    return $bad
}

$proc = $null
try {
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 1800
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 8000
    Set-ForegroundWindowFor $main

    $bad = @(Get-Unnamed $main)
    "  main window: unnamed = $($bad -join ', ')"
    Chk "main window: every operable element has a name" ($bad.Count -eq 0)

    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main "Key_2")
    $dlg = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 600
    $bad = @(Get-Unnamed $dlg)
    "  key assign dialog: unnamed = $($bad -join ', ')"
    Chk "key assign dialog: every operable element has a name" ($bad.Count -eq 0)
    Invoke-Element (Find-ChildByAutomationId $dlg "BtnCancel")
    Start-Sleep -Milliseconds 500

    # 一覧と詳細を持つエディタ（IdListEditorWindow の Row が、ラベルを結ぶ）。
    foreach ($btn in @("BtnMacros", "BtnCombos", "BtnTapDances", "BtnKeyOverrides", "BtnDebounces")) {
        $before = Get-AllTopWindowHandles $proc.Id
        Invoke-Element (Find-ChildByAutomationId $main $btn)
        $ed = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
        Start-Sleep -Milliseconds 700
        $bad = @(Get-Unnamed $ed)
        "  $btn editor: unnamed = $($bad -join ', ')"
        Chk "$btn editor: every operable element has a name" ($bad.Count -eq 0)
        Invoke-Element (Find-ChildByAutomationId $ed "CancelButton")
        Start-Sleep -Milliseconds 500
    }

    # 設定画面の全タブ（選んでいないタブは UIA のツリーに出ないので、順に選ぶ）。
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main "BtnSettings")
    $set = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 700
    foreach ($tab in @("TabGeneral","TabFeatures","TabTiming","TabImeLayer","TabKanaLayout","TabHelper","TabAppRules","TabTextTyping","TabEmergency","TabPriority","TabScope","TabDataDir","TabI8042","TabDesktop","TabAbout")) {
        Select-TabById $set $tab; Start-Sleep -Milliseconds 500
        $bad = @(Get-Unnamed $set)
        "  settings $tab`: unnamed = $($bad -join ', ')"
        Chk "settings $tab`: every operable element has a name" ($bad.Count -eq 0)
    }
    # 3つの編集画面（ヘルパー動作・アプリ別レイヤー）。ニコラは、NICOLA の設定を持つときだけ開くので、ここでは扱わない。
    foreach ($pair in @(@("TabHelper","AddActionButton"), @("TabAppRules","AddRuleButton"))) {
        Select-TabById $set $pair[0]; Start-Sleep -Milliseconds 400
        $before = Get-AllTopWindowHandles $proc.Id
        Invoke-Element (Find-ChildByAutomationId $set $pair[1])
        $ed = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
        Start-Sleep -Milliseconds 700
        $bad = @(Get-Unnamed $ed)
        "  $($pair[1]) editor: unnamed = $($bad -join ', ')"
        Chk "$($pair[1]) editor: every operable element has a name" ($bad.Count -eq 0)
        Invoke-Element (Find-ChildByAutomationId $ed "CancelButton")
        Start-Sleep -Milliseconds 500
    }
    # かな配列の画面（NICOLA を作ってから開く。設定画面はキャンセルで閉じるので、何も残らない）。
    Select-TabById $set "TabKanaLayout"; Start-Sleep -Milliseconds 400
    Invoke-Element (Find-ChildByAutomationId $set "NicolaStandardButton"); Start-Sleep -Milliseconds 400
    $before = Get-AllTopWindowHandles $proc.Id
    try { Invoke-Element (Find-ChildByAutomationId (Find-NewTopWindow $proc.Id $before -timeoutMs 800) "ChoiceYes"); Start-Sleep -Milliseconds 400 } catch { }   # かな配列があったときの確認
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $set "KanaLayoutButton")
    $kw = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Start-Sleep -Milliseconds 700
    foreach ($tab in @("KanaGeneralTab","KanaListTab","KanaTextTab")) {
        Select-TabById $kw $tab; Start-Sleep -Milliseconds 400
        $bad = @(Get-Unnamed $kw)
        "  kana layout $tab`: unnamed = $($bad -join ', ')"
        Chk "kana layout $tab`: every operable element has a name" ($bad.Count -eq 0)
    }
    Invoke-Element (Find-ChildByAutomationId $kw "CancelButton")
    Start-Sleep -Milliseconds 400
    Invoke-Element (Find-ChildByAutomationId $set "CancelButton")
    Start-Sleep -Milliseconds 400
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally { if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }
"=== FAIL COUNT: $fail ==="
