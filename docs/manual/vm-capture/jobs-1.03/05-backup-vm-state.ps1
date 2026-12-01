. \\100.64.1.22\kasanevm\out\lib\vmlib.ps1
# 【昇格したエージェント（agent2.ps1）で実行する】1.03 の撮影は、1.03 がインストール済みの VM で始める。
# このあとのジョブが、エディタとドライバの設定を初期化し（45）、ライセンスの状態を消す（30、31b、32）ので、
# 先に、今の設定を VM のローカル（C:\kasane-vm-backup\<日時>）へ退避する。戻すのは、撮影のあとに手で行う（README を参照）。
# ライセンスの状態（licensestate.dat）は、撮影用のキーで認証し直すので、退避しない。
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$dst = "C:\kasane-vm-backup\$stamp"
New-Item -ItemType Directory -Force $dst | Out-Null
$dir = Join-Path $env:LOCALAPPDATA 'applet\kasane'
$machine = [Environment]::GetEnvironmentVariable('KASANE', 'Machine')
if ($machine -and [System.IO.Path]::IsPathRooted($machine)) { $dir = $machine }
"settings folder: $dir"
if (Test-Path $dir) { robocopy $dir "$dst\settings" /E /NFL /NDL /NJH /NP | Select-Object -Last 3 } else { '  (none)' }
# ドライバの設定（キーマップ、共有範囲、緊急解除、i8042prt、優先キーボードなど）
reg export 'HKLM\SYSTEM\CurrentControlSet\Services\kbdlayer\Parameters' "$dst\kbdlayer-parameters.reg" /y | Out-Null
"driver parameters exported: $(Test-Path "$dst\kbdlayer-parameters.reg")"
"--- installed version: $((Get-Item 'C:\Program Files\applet\kasane\keymap-gui\kasane.exe' -ErrorAction SilentlyContinue).VersionInfo.FileVersion)"
"--- services"; Get-Service kasaneLicenseSvc,kbdlayer -ErrorAction SilentlyContinue | Select-Object Name,Status | Format-Table -AutoSize | Out-String
"backup: $dst"
'done'
