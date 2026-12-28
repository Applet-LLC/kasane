. \\100.64.1.22\kasanevm\out\lib\vmlib.ps1
# 英語で撮るときだけ、設定フォルダの _config\tray.json に、表示言語（English）を書く。kasane、トレイ、License Manager が、これに従う。
# 日本語のときも、Japanese と書く。自動認識（Auto）だと、VM のユーザーの表示言語によっては英語になるため（2026-12-28）。
$dir = Join-Path $env:LOCALAPPDATA 'applet\kasane'
$machine = [Environment]::GetEnvironmentVariable('KASANE', 'Machine')
if ($machine -and [System.IO.Path]::IsPathRooted($machine)) { $dir = $machine }
"data dir: $dir  (lang $script:Lang)"
# 1.04 から、tray.json は _config の中にある（直下に書いても、_config に既にあれば読まれない）。
$dir = Join-Path $dir '_config'
New-Item -ItemType Directory -Force $dir | Out-Null
$path = Join-Path $dir 'tray.json'
$cfg = if (Test-Path $path) { Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json } else { [pscustomobject]@{} }
Add-Member -InputObject $cfg -NotePropertyName UiLanguage -NotePropertyValue (T 'Japanese' 'English') -Force
[System.IO.File]::WriteAllText($path, ($cfg | ConvertTo-Json -Depth 10), (New-Object System.Text.UTF8Encoding($false)))
"wrote: $(Get-Content $path -Raw)"
'done'
