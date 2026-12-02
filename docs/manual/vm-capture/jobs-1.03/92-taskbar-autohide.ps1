# 【昇格していないエージェント（agent.ps1）で実行する】撮影用: タスクバーを自動で隠し、カーソルを画面の右端の中ほどに置く。
# 1920x1080・150% だと、縦に長いウィンドウ（設定のエクスポート／インポートなど）の下が、タスクバーに隠れるため。
# カーソルが画面の下の端にあると、隠したタスクバーが出てくる。終わったら 92b で戻す。
Add-Type -AssemblyName System.Windows.Forms
Add-Type -Namespace T -Name A -MemberDefinition @"
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct APPBARDATA { public int cbSize; public System.IntPtr hWnd; public uint uCallbackMessage; public uint uEdge; public int l, t, r, b; public System.IntPtr lParam; }
[System.Runtime.InteropServices.DllImport("shell32.dll")] public static extern System.UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern System.IntPtr FindWindow(string c, string n);
"@
$d = New-Object T.A+APPBARDATA; $d.cbSize = [System.Runtime.InteropServices.Marshal]::SizeOf($d); $d.hWnd = [T.A]::FindWindow('Shell_TrayWnd', $null)
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
[System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point(($b.Right - 2), [int]($b.Height / 2))
$d.lParam = [System.IntPtr]1   # ABS_AUTOHIDE
[void][T.A]::SHAppBarMessage(10, [ref]$d)   # ABM_SETSTATE
Start-Sleep 2
"taskbar state: $([T.A]::SHAppBarMessage(4, [ref]$d)) (1 = auto-hide)  cursor: $([System.Windows.Forms.Cursor]::Position)"
