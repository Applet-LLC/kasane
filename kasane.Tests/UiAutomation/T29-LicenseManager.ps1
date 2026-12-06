# GUI-T29: ライセンスマネージャー（アクセシビリティ計画 フェーズ2）。何も保存しない（ライセンスサービスに、不正なキーで問い合わせるだけ）。
#  - ライセンスキーの欄が、名前（ラベル）付きで、最初のフォーカスを受ける。
#  - 状態の文は、記号と語つきの名前を持つ。不正なキーで認証すると、メッセージが「エラー:」つきの名前で出る。
#  - 画面は、大きさを変えられる。
. "$PSScriptRoot\UiaLib.ps1"
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
$EXE = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\kasane-license\bin\Debug\net8.0-windows\win-x64\kasane-license.exe"))
$fail = 0
function Chk([string]$label, [bool]$cond) {
    $v = if ($cond) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "  [$v] $label"
}
function Focused-Id { try { [System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId } catch { "" } }
$dataDir = Join-Path ([System.IO.Path]::GetTempPath()) ("kasane-t29-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $dataDir | Out-Null
[System.IO.File]::WriteAllText((Join-Path $dataDir "tray.json"), '{"UiLanguage":"Japanese"}', (New-Object System.Text.UTF8Encoding($false)))
$oldEnv = $env:KASANE
$proc = $null
try {
    $env:KASANE = $dataDir
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 5000
    $w = Find-TopWindowByProcess $proc.Id -timeoutMs 12000
    Set-ForegroundWindowFor $w
    Start-Sleep -Milliseconds 1500
    # このPCに有効なライセンスがあると、入力欄は隠れて、登録済みのキー（読み取り専用）が出る。どちらでも名前を確かめる。
    $inputVisible = $true
    try { $key = Find-ChildByAutomationId $w "TxtLicenseKey" -timeoutMs 1500 } catch { $inputVisible = $false }
    if (-not $inputVisible) {
        $reg = Find-ChildByAutomationId $w "TxtActivatedKey"
        Chk "the registered key box is named ('$($reg.Current.Name)')" (-not [string]::IsNullOrWhiteSpace($reg.Current.Name))
        Invoke-Element (Find-ChildByAutomationId $w "BtnChangeKey"); Start-Sleep -Milliseconds 600
        $key = Find-ChildByAutomationId $w "TxtLicenseKey"
    }
    Chk "the license key box is named ('$($key.Current.Name)')" (-not [string]::IsNullOrWhiteSpace($key.Current.Name))
    Chk "the language box is named" (-not [string]::IsNullOrWhiteSpace((Find-ChildByAutomationId $w "CmbLanguage").Current.Name))
    if ($inputVisible) { Chk "focus starts on the key box ('$(Focused-Id)')" ((Focused-Id) -eq "TxtLicenseKey") }
    $st = (Find-ChildByAutomationId $w "TxtStatus").Current.Name
    Chk "the status has a name ('$st')" (-not [string]::IsNullOrWhiteSpace($st))
    $r = $w.Current.BoundingRectangle
    Chk "the window can be resized" ($w.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern).Current.CanResize)

    $key.SetFocus()
    Set-ElementValue $key "INVALID-KEY-FOR-TEST-0000"
    Invoke-Element (Find-ChildByAutomationId $w "BtnActivate")
    Start-Sleep -Milliseconds 6000
    $msg = Find-ChildByAutomationId $w "TxtMessage"
    "  message: $($msg.Current.Name)"
    Chk "the message is shown with an error word" ($msg.Current.Name -match "^エラー")
}
catch { "EXCEPTION: $($_ | Out-String)"; $fail++ }
finally {
    $env:KASANE = $oldEnv
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    Start-Sleep -Milliseconds 300
    Remove-Item -Recurse -Force $dataDir -ErrorAction SilentlyContinue
}
"=== FAIL COUNT: $fail ==="
