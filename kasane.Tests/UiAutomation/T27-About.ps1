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
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main "BtnAbout")
    $w = Find-NewTopWindow $proc.Id $before -timeoutMs 8000
    Start-Sleep -Milliseconds 900
    $wHandle = $w.Current.NativeWindowHandle.ToString()
    $ver = Find-ChildByAutomationId $w "AboutVersion"
    Chk "the version is a selectable field with a name ('$($ver.Current.Name)') and a value ('$(Get-ElementValue $ver)')" ($ver.Current.IsKeyboardFocusable -and $ver.Current.Name -match "バージョン" -and (Get-ElementValue $ver) -match "\d")
    Chk "name and build time are fields too" ((Find-ChildByAutomationId $w "AboutName").Current.IsKeyboardFocusable -and (Find-ChildByAutomationId $w "AboutBuildTime").Current.IsKeyboardFocusable)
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
    Chk "the copy button puts the version info on the clipboard" ($clip -match "バージョン" -and $clip -match "kasane.exe|かさね")
    Chk "a status says it was copied" ((Find-ChildByAutomationId $w "AboutCopyStatus").Current.Name -match "コピーしました")
    $w.SetFocus(); Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep -Milliseconds 700
    Chk "Esc closes it" (-not ((Get-AllTopWindowHandles $proc.Id) -contains $wHandle))
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally { if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }
"=== FAIL COUNT: $fail ==="
