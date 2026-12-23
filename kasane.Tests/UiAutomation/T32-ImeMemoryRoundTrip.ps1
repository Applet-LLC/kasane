# GUI-T32: 設定ダイアログの「IME 連動」タブの「ウィンドウを切り替えたとき」（tray.json の ImeMemory、2026-12-23）の往復。
# 保存先は、空の一時フォルダ（環境変数 KASANE）。利用者の設定とドライバには触れない。
. "$PSScriptRoot\UiaLib.ps1"
$ErrorActionPreference = "Stop"
$EXE = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\kasane\bin\Debug\net8.0-windows\win-x64\kasane.exe"))
$fail = 0
function Chk([string]$label, [bool]$cond) {
    $v = if ($cond) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "  [$v] $label"
}
$dataDir = Join-Path ([System.IO.Path]::GetTempPath()) ("kasane-t32-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path (Join-Path $dataDir "_config") -Force | Out-Null
$trayJson = Join-Path $dataDir "_config\tray.json"
'{ "UiLanguage": "Japanese" }' | Set-Content -LiteralPath $trayJson -Encoding UTF8
$oldEnv = $env:KASANE
$proc = $null
function Open-ImeTab {
    $before = Get-AllTopWindowHandles $proc.Id
    Invoke-Element (Find-ChildByAutomationId $main "BtnSettings")
    $d = Find-NewTopWindow $proc.Id $before -timeoutMs 6000
    Select-TabById $d "TabImeLayer"
    Start-Sleep -Milliseconds 300
    return $d
}
function Save-Choice([int]$index) {
    $d = Open-ImeTab
    Select-ComboItemByIndex (Find-ChildByAutomationId $d "ImeMemoryBox") $index
    Start-Sleep -Milliseconds 200
    Invoke-Element (Find-ChildByAutomationId $d "OkButton")
    Start-Sleep -Milliseconds 700
    return (Get-Content -LiteralPath $trayJson -Raw | ConvertFrom-Json)
}
try {
    $env:KASANE = $dataDir
    $proc = Start-Process $EXE -PassThru
    Start-Sleep -Milliseconds 1500
    $main = Find-TopWindowByProcess $proc.Id -timeoutMs 8000
    Set-ForegroundWindowFor $main

    $dlg = Open-ImeTab
    Chk "the default is 'leave as is'" ((Get-ComboSelectedName (Find-ChildByAutomationId $dlg "ImeMemoryBox")) -match "変えない")
    Invoke-Element (Find-ChildByAutomationId $dlg "CancelButton")
    Start-Sleep -Milliseconds 400

    Chk "'per window' is saved" ((Save-Choice 1).ImeMemory -eq "PerWindow")
    $dlg = Open-ImeTab
    Chk "'per window' is shown again" ((Get-ComboSelectedName (Find-ChildByAutomationId $dlg "ImeMemoryBox")) -match "ウィンドウごとに覚える")
    Invoke-Element (Find-ChildByAutomationId $dlg "CancelButton")
    Start-Sleep -Milliseconds 400
    Chk "'carry over' is saved" ((Save-Choice 2).ImeMemory -eq "Carry")
    Chk "going back to the default clears the value" (-not (Save-Choice 0).ImeMemory)
    "=== FAIL COUNT: $fail ==="
}
catch { "EXCEPTION: $_"; $fail++ }
finally {
    $env:KASANE = $oldEnv
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue; $proc.WaitForExit(3000) | Out-Null }
    Remove-Item -LiteralPath $dataDir -Recurse -Force -ErrorAction SilentlyContinue
}
