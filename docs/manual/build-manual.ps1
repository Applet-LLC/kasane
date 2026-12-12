<#
.SYNOPSIS
  docs/manual/src/<lang>/*.md から docs/manual/<lang>/*.html を作る。
.DESCRIPTION
  原稿(Markdown)を ConvertFrom-Markdown で HTML にし、共通の目次(左)と前後の章へのリンクを付ける。
  あわせて、内部リンクと画像の存在を確認する(欠けがあれば、一覧を出して終了コード1)。
  英語版(en)は、章ごとに少しずつ訳している。原稿が無い章は、作らない。目次や本文のリンクは、その章の日本語版(../ja/)を指す。
  使い方: pwsh docs/manual/build-manual.ps1 [-Lang ja|en|all]
#>
param([string]$Lang = 'ja')

$ErrorActionPreference = 'Stop'

if ($Lang -eq 'all') {
    $failed = $false
    foreach ($l in 'ja', 'en') {
        & $PSCommandPath -Lang $l
        if ($LASTEXITCODE -ne 0) { $failed = $true }
    }
    exit ($(if ($failed) { 1 } else { 0 }))
}

$root = $PSScriptRoot
$src = Join-Path $root "src/$Lang"
$out = Join-Path $root $Lang
$isEnglish = ($Lang -eq 'en')

# 章の一覧(ファイル名は拡張子なし)。順番がそのまま目次の順になる。Title が日本語、En が英語。
$chapters = @(
    @{ Name = 'index';                Title = 'はじめに';                                   En = 'Introduction' }
    @{ Name = '01-install';           Title = '1. インストール';                            En = '1. Installation' }
    @{ Name = '02-uninstall';         Title = '2. アンインストール';                        En = '2. Uninstallation' }
    @{ Name = '03-license';           Title = '3. ライセンスの認証';                        En = '3. License Activation' }
    @{ Name = '04-tray';              Title = '4. トレイ';                                  En = '4. Tray' }
    @{ Name = '05-editor-basics';     Title = '5. エディタの基本画面';                      En = '5. Editor Basics' }
    @{ Name = '06-calibration';       Title = '6. キャリブレーション';                      En = '6. Calibration' }
    @{ Name = '07-emergency';         Title = '7. 緊急解除';                                En = '7. Emergency Release' }
    @{ Name = '08-key-assign';        Title = '8. キーの割り当て';                          En = '8. Assigning Keys' }
    @{ Name = '09-advanced';          Title = '9. マクロ・コンボ・タップダンス・キー置換';  En = '9. Macros, Combos, Tap Dances and Key Overrides' }
    @{ Name = '10-ime-nicola';        Title = '10. IME連動とNICOLA';                        En = '10. IME Linking and NICOLA' }
    @{ Name = '11-helper-apprules';   Title = '11. ヘルパー動作とアプリ別レイヤー';        En = '11. Helper Actions and Per-App Layers' }
    @{ Name = '12-recipes';           Title = '12. キーリマップ設定の例';                     En = '12. Key Remapping Examples' }
    @{ Name = '13-settings';          Title = '13. 設定ダイアログ';                         En = '13. Settings Dialog' }
    @{ Name = '14-import-export';     Title = '14. エクスポート／インポート';               En = '14. Export and Import' }
    @{ Name = '15-backup-migrate';    Title = '15. バックアップと移行';                     En = '15. Backup and Migration' }
    @{ Name = '16-reference';         Title = '16. トラブル対応、既知の制限など';           En = '16. Troubleshooting and Known Limitations' }
    @{ Name = '17-faq';               Title = '17. よくある質問';                           En = '17. FAQ' }
    @{ Name = '18-keymaptool';        Title = '18. KeymapTool とサンプル';                  En = '18. KeymapTool and Samples' }
    @{ Name = '19-readme';            Title = '19. README、来歴';                           En = '19. README and Background' }
    @{ Name = '20-terms';             Title = '20. 使用許諾';                               En = '20. Terms of Use' }
    @{ Name = '21-third-party';       Title = '21. サードパーティノーティス';              En = '21. Third-Party Notices' }
)
foreach ($c in $chapters) {
    $c.Display = if ($isEnglish) { $c.En } else { $c.Title }
    # 英語版は、原稿のある章だけを作る。日本語版は全章(無ければ、あとで問題として出す)。
    $c.Built = (-not $isEnglish) -or (Test-Path (Join-Path $src "$($c.Name).md"))
}

$htmlLang = $Lang
$productName = if ($isEnglish) { 'kasane Help' } else { 'かさね ヘルプ' }
# 各ページの右上に出す、バージョンと著作権の表示。
$pageHeadBase = if ($isEnglish) {
    'kasane 1.04 2026-12-07&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;Copyright 2026 Applet LLC <a href="https://appletllc.com/">https://appletllc.com/</a> <a href="mailto:appletllc@gmail.com">appletllc@gmail.com</a>'
} else {
    'かさね1.04 2026-12-07&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;Copyright 2026 Applet LLC <a href="https://appletllc.com/">https://appletllc.com/</a> <a href="mailto:appletllc@gmail.com">appletllc@gmail.com</a>'
}

function Escape-Html([string]$s) { [System.Net.WebUtility]::HtmlEncode($s) }

# 章へのリンクの href と表示名。英語版で訳していない章は、日本語版を指し、名前に「(日本語)」を添える。
function Get-ChapterHref($c) { if ($c.Built) { "$($c.Name).html" } else { "../ja/$($c.Name).html" } }
function Get-ChapterLang($c) { if ($c.Built) { '' } else { ' lang="ja" hreflang="ja"' } }
function Get-ChapterLabel($c) { if ($c.Built) { Escape-Html $c.Display } else { (Escape-Html $c.Display) + ' (日本語)' } }

$skipText = if ($isEnglish) { 'Skip to content' } else { '本文へ移動' }
$tocLabel = if ($isEnglish) { 'Chapters' } else { '章の一覧' }
New-Item -ItemType Directory -Force -Path $out | Out-Null
$problems = [System.Collections.Generic.List[string]]::new()
$bodies = @{}
$missingImages = [System.Collections.Generic.List[string]]::new()

# 本文に、アクセシビリティ用の加工を行う（章内の目次・「この章の内容へ」・表のラッパー）。
# 章内の目次: ページの先頭に置く、小見出しへのリンクの一覧。h2 と、その下の h3 を拾う。
# リンク先は、見出しの直前に原稿で書いたアンカー（<a id="..."></a>。アプリの「?」ボタンが使う）があればそれ、
# 無ければ見出しに自動で付く id。見出しが 1 つ以下の章には付けない（2026-12-01）。
# index は、章題がアイコンと横並びの枠（title-row）の中にあるので、枠の後ろに入れる。
function Add-PageAids([string]$body) {
    # 見出しの自動の id と同じ名前の明示アンカー（アプリの「?」が使う）があると、id が重複する（英語版では見出しの語がそのまま id になる）。
    # アンカーを残し、見出しの id のほうを「-section」付きに変える。
    $body = [regex]::Replace($body, '(<p><a id="([^"]+)"></a></p>\s*<h[1-6] id=")\2(")', '$1$2-section$3')
    $headPattern = '(?:<p><a id="(?<anchor>[^"]+)"></a></p>\s*)?<h(?<level>[23]) id="(?<id>[^"]+)">(?<text>.*?)</h\k<level>>'
    $heads = [regex]::Matches($body, $headPattern)
    if ($heads.Count -ge 2) {
        $pt = New-Object System.Text.StringBuilder
        $pageTocTitle = if ($isEnglish) { 'On this page' } else { 'この章の内容' }
        $pageTocLabel = if ($isEnglish) { 'On this page' } else { 'この章の内容' }
        [void]$pt.Append("<nav class=`"pagetoc`" id=`"pagetoc`" aria-label=`"$pageTocLabel`"><p class=`"pagetoc-title`">$pageTocTitle</p>").Append("`n")
        [void]$pt.Append('<ul>')
        $openSub = $false
        $hasItem = $false
        foreach ($h in $heads) {
            $target = if ($h.Groups['anchor'].Success) { $h.Groups['anchor'].Value } else { $h.Groups['id'].Value }
            $text = [regex]::Replace($h.Groups['text'].Value, '</?a\b[^>]*>', '')
            $item = "<li><a href=`"#$target`">$text</a>"
            if ($h.Groups['level'].Value -eq '2') {
                if ($openSub) { [void]$pt.Append('</ul>'); $openSub = $false }
                if ($hasItem) { [void]$pt.Append('</li>') }
                [void]$pt.Append("`n" + $item)
                $hasItem = $true
            } else {
                if (-not $hasItem) { [void]$pt.Append("`n<li class=`"pagetoc-nohead`">"); $hasItem = $true }
                if (-not $openSub) { [void]$pt.Append('<ul>'); $openSub = $true }
                [void]$pt.Append("$item</li>")
            }
        }
        if ($openSub) { [void]$pt.Append('</ul>') }
        if ($hasItem) { [void]$pt.Append('</li>') }
        [void]$pt.Append("`n</ul></nav>").Append("`n")

        # 各節（2 つ目以降の h2 の前と、本文の末尾）に「この章の内容へ」を付ける。
        $backText = if ($isEnglish) { '↑ On this page' } else { '↑ この章の内容へ' }
        $back = "<p class=`"backtotop`"><a href=`"#pagetoc`">$backText</a></p>`n"
        $state = @{ First = $true }
        $body = [regex]::Replace($body, '(?:<p><a id="[^"]+"></a></p>\s*)?<h2 id=', {
            param($m)
            if ($state.First) { $state.First = $false; return $m.Value }
            return $back + $m.Value
        })
        $body = $body + "`n" + $back

        $h1End = $body.IndexOf('</h1>')
        if ($h1End -ge 0) {
            $at = $h1End + 5
            $rowStart = $body.LastIndexOf('<div class="title-row">', $h1End)
            if ($rowStart -ge 0) { $rowEnd = $body.IndexOf('</div>', $h1End); if ($rowEnd -ge 0) { $at = $rowEnd + 6 } }
            $body = $body.Insert($at, "`n" + $pt.ToString())
        }
    }
    # 表は、横にはみ出すときだけスクロールできるラッパーで包む（table 自体を display:block にすると、表としての読み上げが失われる）。
    $tableLabel = if ($isEnglish) { 'Table' } else { '表' }
    $body = $body.Replace('<table>', "<div class=`"table-wrap`" role=`"region`" aria-label=`"$tableLabel`" tabindex=`"0`"><table>").Replace('</table>', '</table></div>')
    return $body
}

for ($i = 0; $i -lt $chapters.Count; $i++) {
    $ch = $chapters[$i]
    $mdPath = Join-Path $src "$($ch.Name).md"
    if (-not $ch.Built) { continue }
    if (-not (Test-Path $mdPath)) { $problems.Add("原稿がありません: $mdPath"); continue }

    $body = (ConvertFrom-Markdown -Path $mdPath).Html

    # 英語版: 画像は、img/en/ に同じ名前のものがあればそれ（英語の画面）、無ければ img/ja/（日本語の画面）を使う。
    if ($isEnglish) {
        $body = [regex]::Replace($body, 'src="\.\./img/ja/([^"]+)"', {
            param($m)
            if (Test-Path (Join-Path $root "img/en/$($m.Groups[1].Value)")) { 'src="../img/en/' + $m.Groups[1].Value + '"' } else { $m.Value }
        })
    }

    # 英語版: 訳していない章へのリンクは、日本語版の章へ付け替える。
    if ($isEnglish) {
        foreach ($c in $chapters) {
            if ($c.Built) { continue }
            $body = $body.Replace("href=`"$($c.Name).html", "href=`"../ja/$($c.Name).html")
        }
    }

    $body = Add-PageAids $body

    # 原稿の検査: 空の alt、見出しの階層の飛び、id の重複。
    foreach ($m in [regex]::Matches($body, '<img\b[^>]*>')) {
        if ($m.Value -notmatch '\balt="([^"]*)"' -or $Matches[1].Trim() -in @('', '画像', 'image', 'Image')) { $problems.Add("$($ch.Name): alt が空か、「画像」だけです: $($m.Value)") }
    }
    $prevLevel = 1
    foreach ($m in [regex]::Matches($body, '<h([1-6])\b')) {
        $lv = [int]$m.Groups[1].Value
        if ($lv -gt $prevLevel + 1) { $problems.Add("$($ch.Name): 見出しのレベルが飛んでいます（h$prevLevel の次が h$lv）") }
        $prevLevel = $lv
    }
    $ids = [regex]::Matches($body, '\bid="([^"]+)"') | ForEach-Object { $_.Groups[1].Value }
    $ids | Group-Object | Where-Object Count -gt 1 | ForEach-Object { $problems.Add("$($ch.Name): id が重複しています: $($_.Name)") }

    # 目次
    $toc = New-Object System.Text.StringBuilder
    [void]$toc.Append('<ol>').Append("`n")
    foreach ($c in $chapters) {
        $cls = if ($c.Name -eq $ch.Name) { ' class="current"' } else { '' }
        $cur = if ($c.Name -eq $ch.Name) { ' aria-current="page"' } else { '' }
        $ja = if (-not $c.Built) { ' lang="ja" hreflang="ja"' } else { '' }
        [void]$toc.Append("<li$cls><a href=`"$(Get-ChapterHref $c)`"$cur$ja>$(Get-ChapterLabel $c)</a></li>").Append("`n")
    }
    [void]$toc.Append('</ol>').Append("`n")

    # 前後の章
    $prev = if ($i -gt 0) { "<a href=`"$(Get-ChapterHref $chapters[$i-1])`"$(Get-ChapterLang $chapters[$i-1])>← $(Get-ChapterLabel $chapters[$i-1])</a>" } else { '<span></span>' }
    $next = if ($i -lt $chapters.Count - 1) { "<a href=`"$(Get-ChapterHref $chapters[$i+1])`"$(Get-ChapterLang $chapters[$i+1])>$(Get-ChapterLabel $chapters[$i+1]) →</a>" } else { '<span></span>' }

    # 言語の切り替え(もう一方の言語に、同じ章があるときだけ)
    $pageHead = $pageHeadBase
    if ($isEnglish) {
        $pageHead += " <a href=`"../ja/$($ch.Name).html`" lang=`"ja`" hreflang=`"ja`">日本語</a>"
    } elseif (Test-Path (Join-Path $root "src/en/$($ch.Name).md")) {
        $pageHead += " <a href=`"../en/$($ch.Name).html`" lang=`"en`" hreflang=`"en`">English</a>"
    }

    $html = @"
<!doctype html>
<html lang="$htmlLang">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>$(Escape-Html $ch.Display) - $productName</title>
<link rel="stylesheet" href="../assets/style.css">
</head>
<body>
<a class="skip" href="#content">$skipText</a>
<div class="layout">
<nav class="toc" aria-label="$tocLabel">
<a class="brand" href="index.html">$productName</a>
$($toc.ToString())
</nav>
<main id="content" tabindex="-1">
<div class="pagehead">$pageHead</div>
$body
<div class="pager">$prev$next</div>
</main>
</div>
</body>
</html>
"@
    Set-Content -Path (Join-Path $out "$($ch.Name).html") -Value ($html + "`n") -NoNewline -Encoding utf8NoBOM

    $bodies[$ch.Name] = $body
}

# リンク先のファイルを探す。マニュアルは <インストール先>\manual\ja\ に入るので、../../ で始まるリンクは
# インストール先の直下を指す。リポジトリでの置き場所は、Prepare-Staging.ps1 がインストール先へ入れる元のファイルと同じ。
$repoRoot = Split-Path (Split-Path $root -Parent) -Parent
function Resolve-LinkTarget([string]$target) {
    if ($target -notmatch '^\.\./\.\./(.+)$') { return (Join-Path $out $target) }
    $rel = $Matches[1]
    if ($rel -match '^(License\..+)$')                       { return (Join-Path $repoRoot "setup/License/$($Matches[1])") }
    if ($rel -match '^(README\..+)$')                        { return (Join-Path $repoRoot "setup/dist-readme/$($Matches[1])") }
    if ($rel -match '^samples/emacs/(.+)$')                   { return (Join-Path $repoRoot "samples/emacs/$($Matches[1])") }
    if ($rel -match '^samples/(.+)$')                         { return (Join-Path $repoRoot "driver/KeymapTool/samples/$($Matches[1])") }
    return (Join-Path $repoRoot $rel)   # THIRD-PARTY-NOTICES.txt、third-party/、docs/
}

# Emacs 風の設定例の説明（samples/emacs/EMACS-KEYBINDINGS.md）の HTML 版を作る。ヘルプの 14 章が、別のウィンドウで開く。
# md を表示できないブラウザーでも読めるように、インストール先の samples\emacs\ に HTML も入れる（setup\Prepare-Staging.ps1）。
# 単独で開けるように、ヘルプの style.css を埋め込む。ja は EMACS-KEYBINDINGS.md/.html、en は EMACS-KEYBINDINGS.en-US.md/.html（2026-11-17）。
if ($Lang -eq 'ja' -or $Lang -eq 'en') {
    $guideSuffix = if ($Lang -eq 'en') { '.en-US' } else { '' }
    $guideMd = Join-Path $repoRoot "samples/emacs/EMACS-KEYBINDINGS$guideSuffix.md"
    $guideHtml = Join-Path $repoRoot "samples/emacs/EMACS-KEYBINDINGS$guideSuffix.html"
    $guideBody = Add-PageAids (ConvertFrom-Markdown -Path $guideMd).Html
    # md の中の、リポジトリ上の相対リンク（docs/manual/src/ja/NN-xxx.md）は、インストール先のヘルプ（manual\ja\NN-xxx.html）へ付け替える。
    $guideBody = [regex]::Replace($guideBody, "href=`"\.\./\.\./docs/manual/src/$Lang/([^`"#]+)\.md((?:#[^`"]*)?)`"", "href=`"../../manual/$Lang/`$1.html`$2`"")
    $guideCss = Get-Content -LiteralPath (Join-Path $root 'assets/style.css') -Raw -Encoding UTF8
    $guideTitle = if ($Lang -eq 'en') { 'Emacs-Style Key Operation Example' } else { 'Emacs 風のキー操作の設定例' }
    $guidePage = @"
<!doctype html>
<html lang="$Lang">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>$guideTitle - $productName</title>
<style>
$guideCss
</style>
</head>
<body>
<a class="skip" href="#content">$skipText</a>
<div class="layout">
<main id="content" tabindex="-1">
$guideBody
</main>
</div>
</body>
</html>
"@
    Set-Content -LiteralPath $guideHtml -Value ($guidePage + "`n") -NoNewline -Encoding utf8NoBOM
    foreach ($m in [regex]::Matches($guideBody, '(?:href|src)="([^"#:]+)(?:#[^"]*)?"')) {
        $target = $m.Groups[1].Value
        # インストール先では ..\..\manual\ja\ がヘルプ。リポジトリでは docs/manual/ja/ にある。
        $checkPath = if ($target -match '^\.\./\.\./manual/(?:ja|en)/(.+)$') { Join-Path $root "$Lang/$($Matches[1])" } else { Resolve-LinkTarget $target }
        if (-not (Test-Path $checkPath)) { $problems.Add("EMACS-KEYBINDINGS: リンク先がありません: $target") }
    }
}

# 内部リンクと画像の確認(全ページを書き出した後に行う)
foreach ($name in $bodies.Keys) {
    foreach ($m in [regex]::Matches($bodies[$name], '(?:href|src)="([^"#:]+)(?:#[^"]*)?"')) {
        $target = $m.Groups[1].Value
        if (-not (Test-Path (Resolve-LinkTarget $target))) {
            if ($target -match '\.(png|jpg|gif)$') { $missingImages.Add("${name}: $target") }
            else { $problems.Add("${name}: リンク先がありません: $target") }
        }
    }
}

# 章の一覧にない HTML(章の番号や名前を変えたときの、古いページ)は消す。インストーラーに古いページが入らないようにする。
$known = $chapters | Where-Object { $_.Built } | ForEach-Object { "$($_.Name).html" }
Get-ChildItem -LiteralPath $out -Filter *.html | Where-Object { $known -notcontains $_.Name } | ForEach-Object {
    Remove-Item -LiteralPath $_.FullName -Force
    Write-Host "古いページを削除: $($_.Name)"
}

if ($problems.Count -gt 0) {
    Write-Host "確認が必要な点が $($problems.Count) 件あります:" -ForegroundColor Yellow
    $problems | ForEach-Object { Write-Host "  $_" }
    exit 1
}
if ($missingImages.Count -gt 0) { Write-Host "未撮影の画像が $($missingImages.Count) 枚あります(警告)。" -ForegroundColor Yellow }
$builtCount = @($chapters | Where-Object { $_.Built }).Count
$untranslated = $chapters.Count - $builtCount
if ($untranslated -gt 0) { Write-Host "未訳の章が $untranslated 章あります(日本語版へのリンクにしました)。" -ForegroundColor Yellow }
Write-Host "OK: $builtCount ページを $out に作りました。"
exit 0
