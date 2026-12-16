. \\100.64.1.22\kasanevm\out\lib\vmlib.ps1
# 管理者のエディタで、キーボードの一覧（editor-keyboard-list）、Caps Lock と左 Ctrl の入れ替え（editor-swapped）、適用した状態（editor-applied）を撮る。
# 45-clear.ps1 で初期状態にしてから行う。画像には、ボタンの並び（割り当ての一覧…、設定…）と、ろキーの表示（_）、版の表記（1.03）が写る。
Get-Process kasane -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
$p = Start-Process 'C:\Program Files\applet\kasane\keymap-gui\kasane.exe' -PassThru; $kp = $p.Id
$h = Find-WinByTitle (T 'かさね*' 'kasane 1*') 30000; $w = El $h; Start-Sleep 5
"title: $((El $h).Current.Name)"
# レイアウトを、言語に合わせて選ぶ（日本語は JP109、英語は US104）。キーの番号（Key_59 など）は、このレイアウトの並びで決めてある。
# 以前の撮影で保存した設定が残っていると、そのレイアウトで開くため（2026-12-02）。変えると確認が出るので、OK を押す。
$wantLayout = T 'JP109' 'US104'
$lc = Find-ChildByAutomationId $w 'CmbLayout'
$cur = try { $lc.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() | ForEach-Object { $_.Current.Name } } catch { '' }
"layout: [$cur] -> $wantLayout"
if ($cur -ne $wantLayout) {
    # UIA の Select では、選び直しが効かなかった。欄にフォーカスを移し、名前の先頭の文字（J か U）を打って選ぶ（2026-12-02）。
    $before = Get-AllTopWindowHandles $kp
    [void][VmLib.Native]::SetForegroundWindow($h); Start-Sleep -Milliseconds 400
    $lc.SetFocus(); Start-Sleep -Milliseconds 400
    [System.Windows.Forms.SendKeys]::SendWait($wantLayout.Substring(0, 1)); Start-Sleep -Milliseconds 1000
    $cf = Find-NewTopWindow $kp $before -timeoutMs 6000
    # 1.04 から、確認は ChoiceBox（「続ける」「戻る」）になった
    try { Invoke-Element (Find-ChildByAutomationId $cf 'ChoiceYes' 3000); Start-Sleep 2 } catch { 'layout confirm: ChoiceYes not found' }
    $cur = try { $lc.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() | ForEach-Object { $_.Current.Name } } catch { '' }
    "layout now: [$cur]"
}
function Assign($keyId, $catIndex, $btnId) {
    $before = Get-AllTopWindowHandles $kp
    Invoke-Element (Find-ChildByAutomationId $w $keyId)
    $d = Find-NewTopWindow $kp $before -timeoutMs 8000
    Select-ListItemByIndex (Find-ChildByAutomationId $d 'LstCategories') $catIndex; Start-Sleep -Milliseconds 600
    Invoke-Element (Find-ChildByAutomationId $d $btnId); Start-Sleep -Milliseconds 400
    $b2 = Get-AllTopWindowHandles $kp
    Invoke-Element (Find-ChildByAutomationId $d 'BtnOk'); Start-Sleep -Milliseconds 800
    # 1.04 から、Windows が使う組み合わせ（Ctrl+Alt+Del など）に関わるキーには、予約されたキーの警告が出る。「それでも割り当てる」を押す
    try { $warn = Find-NewTopWindow $kp $b2 -timeoutMs 2500; Invoke-Element (Find-ChildByAutomationId $warn 'ChoiceYes' 3000); Start-Sleep -Milliseconds 800; 'reserved-key warning: assigned anyway' } catch { }
}
$combo = Find-ChildByAutomationId $w 'CmbDevice'
$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 800
Snap $h 'editor-keyboard-list'
$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); Start-Sleep -Milliseconds 500
# キーの番号は、レイアウトの並び（JP109 は Caps Lock 59・左 Ctrl 93、US104 は 58・91）
Assign (T 'Key_59' 'Key_58') 5 'KeycodeButton_KC_LCTRL'
Assign (T 'Key_93' 'Key_91') 3 'KeycodeButton_KC_CAPSLOCK'
Start-Sleep 1; Snap $h 'editor-swapped'
$b3 = Get-AllTopWindowHandles $kp
Invoke-Element (Find-ChildByAutomationId $w 'BtnApply'); Start-Sleep 2
# 1.04: 適用でも、予約されたキーの警告が出る（Caps Lock はナレーターのキー）。「それでも適用する」を押す
try { $warn = Find-NewTopWindow $kp $b3 -timeoutMs 4000; Invoke-Element (Find-ChildByAutomationId $warn 'ChoiceYes' 3000); 'apply warning: applied anyway' } catch { }
Start-Sleep 4
"status: $((Find-ChildByAutomationId $w 'TxtStatus').Current.Name)"
Snap $h 'editor-applied'
'done'
