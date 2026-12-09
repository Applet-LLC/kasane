# GUI-T27: バージョン情報（アクセシビリティ計画 1-4g）。メイン画面の「バージョン情報…」→ 独立した画面。何も保存しない。
#  - 名前・バージョン・ビルド日時が、選べる欄（Edit）で、名前（項目名）と値を持つ。操作できる要素に Name がある。
#  - 「バージョン情報をコピー」でクリップボードに入る。Esc で閉じる（設定画面の OK は動かない）。
. "$PSScriptRoot\UiaLib.ps1"
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
$EXE = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\kasane\bin\Debug\net8.0-windows\win-x64\kasane.exe"))
$fail = 0
function Chk([string]$label, [bool]$cond) {
    $v = if ($cond) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "  [$v] $label"
}
$proc = $null
try {
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 6000
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 12000
    Set-ForegroundWindowFor $main
    # 「バージョン情報...」は、画面の何もないところのメニュー（Shift+F10 / メニューキー）にある。ボタンは無い。
    (Find-ChildByAutomationId $main "BtnHelp").SetFocus(); Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("+{F10}"); Start-Sleep -Milliseconds 800
    $menuItem = $null
    foreach ($h in (Get-AllTopWindowHandles $proc.Id)) {
        $el = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr][int64]$h)
        $m = $el.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, "MenuAbout")))
        if ($m) { $menuItem = $m; break }
    }
    Chk "the About item is in the context menu (Shift+F10)" ($null -ne $menuItem)
    $aboutBtn = $null
    try { $aboutBtn = Find-ChildByAutomationId $main "BtnAbout" -timeoutMs 500 } catch { $aboutBtn = $null }
    Chk "there is no About button on the top bar" ($null -eq $aboutBtn)
    $before = Get-AllTopWindowHandles $proc.Id
    $menuItem.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $w = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 900
    $wHandle = $w.Current.NativeWindowHandle.ToString()
    foreach ($id in "AboutEditor", "AboutTray", "AboutDriver") {
        $f = Find-ChildByAutomationId $w $id
        Chk "$id is a selectable field with a name ('$($f.Current.Name)') and a value ('$(Get-ElementValue $f)')" ($f.Current.IsKeyboardFocusable -and $f.Current.Name -ne "" -and (Get-ElementValue $f) -match "バージョン|見つかりません")
    }
    Chk "the editor line has this build's version" ((Get-ElementValue (Find-ChildByAutomationId $w "AboutEditor")) -match "1\.\d\d")
    $types = @("ControlType.Button", "ControlType.Edit")
    $bad = @()
    foreach ($el in $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
        $c = $el.Current
        if ($c.IsKeyboardFocusable -and -not $c.IsOffscreen -and $types -contains $c.ControlType.ProgrammaticName -and [string]::IsNullOrWhiteSpace($c.Name)) { $bad += $c.AutomationId }
    }
    Chk "every operable element has a name ($($bad -join ','))" ($bad.Count -eq 0)
    Chk "terms and third-party buttons exist" ((Find-ChildByAutomationId $w "AboutTermsButton") -and (Find-ChildByAutomationId $w "AboutThirdPartyButton"))
    Set-Clipboard -Value "before"
    Invoke-Element (Find-ChildByAutomationId $w "AboutCopyButton"); Start-Sleep -Milliseconds 600
    $clip = Get-Clipboard -Raw
    Chk "the copy button puts the version info on the clipboard" ($clip -match "kasane.exe" -and $clip -match "kasane-tray.exe" -and $clip -match "kbdlayer.sys")
    Chk "a status says it was copied" ((Find-ChildByAutomationId $w "AboutCopyStatus").Current.Name -match "コピーしました")
    $w.SetFocus(); Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep -Milliseconds 700
    Chk "Esc closes it" (-not ((Get-AllTopWindowHandles $proc.Id) -contains $wHandle))
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally { if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }
"=== FAIL COUNT: $fail ==="
