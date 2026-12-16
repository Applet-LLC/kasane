. \\100.64.1.22\kasanevm\out\lib\vmlib.ps1
# トレイ: メニュー（tray-menu）、レイヤーのサブメニュー（tray-layers）、一時停止中のメニュー（tray-menu-paused）、
# アイコンの帯（tray-strip-*。tray-icons は、annotate-images.ps1 が、これを並べて作る）。
# 1.02 から、メニューの先頭が「設定/エディタ」（Settings/Editor）になっている。
$root = [System.Windows.Automation.AutomationElement]::RootElement
function Menus { $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Menu))) }
# 1.04 から、項目の名前にアクセスキーが付く（「レイヤー(L)」）ので、前方一致で探す
function MenuItemByName([string]$n) {
    foreach ($m in (Menus)) {
        foreach ($i in $m.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
            if ($i.Current.Name -and $i.Current.Name.StartsWith($n)) { return $i }
        }
    }
}
function Strip($id) { $t = Find-TrayButton; $r = $t.Current.BoundingRectangle; "tooltip: $($t.Current.Name)"; SnapRegion ([int]($r.X - 120)) ([int]$r.Y) 330 ([int]$r.Height) $id }
function SnapMenus($id) {
    $rs = @(Menus | ForEach-Object { $_.Current.BoundingRectangle }); if (-not $rs.Count) { 'no menu'; return }
    $x1 = ($rs | ForEach-Object { $_.X } | Measure-Object -Minimum).Minimum; $y1 = ($rs | ForEach-Object { $_.Y } | Measure-Object -Minimum).Minimum
    $x2 = ($rs | ForEach-Object { $_.X + $_.Width } | Measure-Object -Maximum).Maximum; $y2 = ($rs | ForEach-Object { $_.Y + $_.Height } | Measure-Object -Maximum).Maximum
    SnapRegion ([int]($x1 - 8)) ([int]($y1 - 8)) ([int]($x2 - $x1 + 16)) ([int]($y2 - $y1 + 16)) $id
}
function OpenMenu { Right-Click (Find-TrayButton); Start-Sleep -Seconds 2 }
$layersName = T 'レイヤー' 'Layers'
$pauseName = T '一時停止' 'Pause'
Strip 'tray-strip-active'
OpenMenu
'items: ' + ((Menus | ForEach-Object { $_.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition) } | Where-Object { $_.Current.Name } | ForEach-Object { "$($_.Current.Name)=$($_.Current.IsEnabled)" }) -join ', ')
SnapMenus 'tray-menu'
$layer = MenuItemByName $layersName
if ($layer -and $layer.Current.IsEnabled) {
    try { $layer.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() } catch { Click-Center $layer }
    Start-Sleep -Seconds 2
    SnapMenus 'tray-layers'
} else { 'layer item missing or disabled' }
[System.Windows.Forms.SendKeys]::SendWait('{ESC}{ESC}'); Start-Sleep 1
# 一時停止
OpenMenu; $p = MenuItemByName $pauseName
if ($p) { try { $p.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { Click-Center $p } }
Start-Sleep -Seconds 6
Strip 'tray-strip-paused'
OpenMenu; SnapMenus 'tray-menu-paused'
$p = MenuItemByName $pauseName
if ($p) { try { $p.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { Click-Center $p } }
Start-Sleep -Seconds 6
Strip 'tray-strip-resumed'
'done'
