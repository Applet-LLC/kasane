. \\100.64.1.22\kasanevm\out\lib\vmlib.ps1
# License Manager。フリー版のキーで認証した状態（license-free。1.03）。ユーザー（メールアドレス）と、キー（途中を伏せたもの）は塗りつぶす。
# 共有の out\keys\free.txt に、フリー版のキーを置く。無ければ、このジョブは何もしない。
# 32（サブスク）の前に行う。撮影の残りは、サブスクの状態で撮る（フリー版は、共有範囲が「すべてのキーボードで共有」に固定されるため）。
$keyFile = "$script:ShareOut\keys\free.txt"
if (-not (Test-Path $keyFile)) { 'skipped: keys\free.txt not found'; return }
function Reopen { Get-Process kasane, kasane-license -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
    $null = Start-Process 'C:\Program Files\applet\kasane\license-gui\kasane-license.exe' -PassThru; $h = Find-WinByTitle '*License Manager*' 20000; [void][VmLib.Native]::SetForegroundWindow($h); Start-Sleep 3; $h }
Get-Process kasane-license -ErrorAction SilentlyContinue | Stop-Process -Force
Stop-Service kasaneLicenseSvc -Force
Remove-Item 'C:\ProgramData\kbdlayer-license\license-svc\licensestate.dat' -Force -ErrorAction SilentlyContinue
Start-Service kasaneLicenseSvc; Start-Sleep 3
$h = Reopen; $w = El $h
Set-ElementValue (Find-ChildByAutomationId $w 'TxtLicenseKey') ((Get-Content $keyFile -Raw).Trim())
Invoke-Element (Find-ChildByAutomationId $w 'BtnActivate'); Start-Sleep 12
"status: $((Find-ChildByAutomationId $w 'TxtStatus').Current.Name)"
function TryFind([string]$id) { try { Find-ChildByAutomationId $w $id 1500 } catch { $null } }   # 状態によって隠れている欄は、飛ばす
$masks = @((TryFind 'TxtUser'), (TryFind 'TxtActivatedKey'), (TryFind 'TxtLicenseKey'))   # 入力欄も（失敗したとき用）
SnapMasked $h 'license-free' $masks
Get-Process kasane-license -ErrorAction SilentlyContinue | Stop-Process -Force   # 開いたままだと、あとの撮影（90）に写り込む（2026-12-02）
'done'
