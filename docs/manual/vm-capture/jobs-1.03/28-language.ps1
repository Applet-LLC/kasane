. \\100.64.1.22\kasanevm\out\lib\vmlib.ps1
# 英語で撮るときだけ、設定フォルダの tray.json に、表示言語（English）を書く。kasane、トレイ、License Manager が、これに従う。
# 日本語のときは、表示言語を自動認識（Auto）にする（VM の OS が日本語なので、日本語になる）。以前の英語の撮影の設定が残っていると、英語のままになるため（2026-12-02）。
$dir = Join-Path $env:LOCALAPPDATA 'applet\kasane'
$machine = [Environment]::GetEnvironmentVariable('KASANE', 'Machine')
if ($machine -and [System.IO.Path]::IsPathRooted($machine)) { $dir = $machine }
"data dir: $dir  (lang $script:Lang)"
if ($script:Lang -eq 'en') {
    New-Item -ItemType Directory -Force $dir | Out-Null
    $path = Join-Path $dir 'tray.json'
    $cfg = if (Test-Path $path) { Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json } else { [pscustomobject]@{} }
    Add-Member -InputObject $cfg -NotePropertyName UiLanguage -NotePropertyValue 'English' -Force
    [System.IO.File]::WriteAllText($path, ($cfg | ConvertTo-Json -Depth 10), (New-Object System.Text.UTF8Encoding($false)))
    "wrote: $(Get-Content $path -Raw)"
} else {
    $path = Join-Path $dir 'tray.json'
    if (Test-Path $path) {
        $cfg = Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json
        Add-Member -InputObject $cfg -NotePropertyName UiLanguage -NotePropertyValue 'Auto' -Force   # 指定を消すだけだと、日本語にならなかった
        [System.IO.File]::WriteAllText($path, ($cfg | ConvertTo-Json -Depth 10), (New-Object System.Text.UTF8Encoding($false)))
        "wrote: $(Get-Content $path -Raw)"
    }
}
'done'
