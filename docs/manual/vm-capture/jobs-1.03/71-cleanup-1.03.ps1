. \\100.64.1.22\kasanevm\out\lib\vmlib.ps1
# 【昇格したエージェント（agent2.ps1）で実行する】1.03 の撮影の後片付け。
# 1.03 は、インストール済みの VM で撮ったので、kasane は消さない。05 で退避した設定に戻し、作業用のフォルダを消して、再起動する。
# 1.02 の 70-cleanup は、撮影中に作った設定フォルダを消すが、1.03 では、撮影の前から設定フォルダがあったので、使わない。
# 共有の資格情報（cmdkey）も消す。消したあとも、今つながっている共有は、再起動まで使える。
$backup = Get-ChildItem 'C:\kasane-vm-backup' -Directory -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
if (-not $backup) { throw 'backup not found under C:\kasane-vm-backup (run 05 before capturing)' }
"backup: $($backup.FullName)"
Get-Process kasane,kasane-license,kasane-tray,SystemSettings -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 2
foreach ($d in 'C:\kasane-dist', 'C:\kasane-fail', 'C:\kasane-sample', 'C:\kasane-capture', 'C:\kasane-data') { if (Test-Path $d) { Remove-Item $d -Recurse -Force; "removed $d" } }
# 設定フォルダ: 退避したときの中身に戻す（撮影中に増えたファイルは消える）
$dir = Join-Path $env:LOCALAPPDATA 'applet\kasane'
if (Test-Path "$($backup.FullName)\settings") { robocopy "$($backup.FullName)\settings" $dir /MIR /NFL /NDL /NJH /NP | Select-Object -Last 3; "settings restored: $dir" }
else { if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }; "no settings in backup; removed $dir" }
# ドライバの設定: 撮影中に足した値を残さないよう、キーを消してから読み込む。再起動のあとに効く。
$reg = "$($backup.FullName)\kbdlayer-parameters.reg"
if (Test-Path $reg) {
    reg delete 'HKLM\SYSTEM\CurrentControlSet\Services\kbdlayer\Parameters' /f | Out-Null
    reg import $reg 2>&1 | Out-String
    "driver parameters restored: $LASTEXITCODE"
}
# 撮影中に足した、エージェントの起動用のショートカットなどは無い。共有の資格情報を消す。
$targets = @(cmdkey /list | ForEach-Object { if ($_ -match '(100\.64\.\d+\.\d+)') { $Matches[1] } } | Sort-Object -Unique)
foreach ($t in $targets) { cmdkey /delete:$t 2>&1 | Out-String }
"credentials removed: $($targets -join ', ')"
"left: $($backup.FullName) (delete it by hand when no longer needed)"
New-Item -ItemType File "$script:ShareOut\results\rebooting-final.txt" -Force | Out-Null
shutdown /r /t 15 /c 'kasane manual capture: cleanup'
'rebooting in 15 s'
