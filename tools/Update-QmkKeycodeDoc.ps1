<#
.SYNOPSIS
  docs/QMK-KEYCODES.md の表（GENERATED の印の間）を、QmkKeycodes.cs の表から生成し直す。
.DESCRIPTION
  環境変数 KASANE_UPDATE_DOCS=1 を付けて、試験 QmkKeycodeDocTests を実行する。試験が、印の間を書き直す。
  人が書いた部分には触れない。そのあと、もう一度（付けずに）実行して、一致を確かめる。
  使い方: pwsh tools/Update-QmkKeycodeDoc.ps1
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'kasane.Tests\kasane.Tests.csproj'

$env:KASANE_UPDATE_DOCS = '1'
try {
    dotnet test $project -nologo --filter 'FullyQualifiedName~QmkKeycodeDocTests' --logger 'console;verbosity=minimal'
    if ($LASTEXITCODE -ne 0) { throw '生成に失敗しました' }
}
finally {
    Remove-Item Env:\KASANE_UPDATE_DOCS -ErrorAction SilentlyContinue
}

dotnet test $project -nologo --no-build --filter 'FullyQualifiedName~QmkKeycodeDocTests' --logger 'console;verbosity=minimal'
if ($LASTEXITCODE -ne 0) { throw '生成したあとも、文書とコードが一致しません' }
'OK: docs/QMK-KEYCODES.md を生成し直しました'
