. \\100.64.1.22\kasanevm\out\lib\vmlib.ps1
# License Manager。試用のキーを入れた状態（license-trial）。ユーザー（メールアドレス）は塗りつぶす。
function Get-Key([string]$name) { $p = "$script:ShareOut\keys\$name.txt"; if (-not (Test-Path $p)) { throw "key file not found: $p" }; (Get-Content $p -Raw).Trim() }
function Reopen { Get-Process kasane, kasane-license -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
    $null = Start-Process 'C:\Program Files\applet\kasane\license-gui\kasane-license.exe' -PassThru; $h = Find-WinByTitle '*License Manager*' 20000; [void][VmLib.Native]::SetForegroundWindow($h); Start-Sleep 3; $h }
# 認証済みだと、キーの入力欄が出ないので、ライセンスの状態を戻してから行う（32 と同じ。2026-12-02）。
Get-Process kasane-license -ErrorAction SilentlyContinue | Stop-Process -Force
Stop-Service kasaneLicenseSvc -Force
Remove-Item 'C:\ProgramData\kbdlayer-license\license-svc\licensestate.dat' -Force -ErrorAction SilentlyContinue
Start-Service kasaneLicenseSvc; Start-Sleep 3
$h = Reopen; $w = El $h
Set-ElementValue (Find-ChildByAutomationId $w 'TxtLicenseKey') (Get-Key 'trial')
Invoke-Element (Find-ChildByAutomationId $w 'BtnActivate'); Start-Sleep 12
"status: $((Find-ChildByAutomationId $w 'TxtStatus').Current.Name)"
# 入力欄のキーも塗りつぶす（認証に失敗すると、入力欄にキーが残るため。2026-12-02）。
$mask = @($(try { Find-ChildByAutomationId $w 'TxtUser' 1500 } catch { $null }), $(try { Find-ChildByAutomationId $w 'TxtActivatedKey' 1500 } catch { $null }), $(try { Find-ChildByAutomationId $w 'TxtLicenseKey' 1500 } catch { $null }))
SnapMasked $h 'license-trial' $mask
Get-Process kasane-license -ErrorAction SilentlyContinue | Stop-Process -Force   # 開いたままだと、あとの撮影（90）に写り込む（2026-12-02）
'done'
