# 【昇格していないエージェント（agent.ps1）で実行する】撮影用: 92 で自動で隠したタスクバーを、いつも表示に戻す。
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
$d.lParam = [System.IntPtr]0
[void][T.A]::SHAppBarMessage(10, [ref]$d)   # ABM_SETSTATE
Start-Sleep 2
"taskbar state: $([T.A]::SHAppBarMessage(4, [ref]$d)) (0 = always shown)"
