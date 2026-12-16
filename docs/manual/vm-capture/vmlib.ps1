# VM 内で使う共通部品。ジョブの先頭で . \\100.64.1.22\kasanevm\out\lib\vmlib.ps1 として読み込む。
$script:ShareOut = '\\100.64.1.22\kasanevm\out'
# 撮影する言語（ja または en）。共有の out\lang.txt に書く（無ければ ja）。画像は out\img\<言語>\ に保存する。
$script:Lang = if (Test-Path "$script:ShareOut\lang.txt") { ((Get-Content "$script:ShareOut\lang.txt" -Raw).Trim()) } else { 'ja' }
if ($script:Lang -notin 'ja', 'en') { throw "lang.txt は ja か en: $script:Lang" }
$script:ImgDir = "$script:ShareOut\img\$script:Lang"
New-Item -ItemType Directory -Force $script:ImgDir | Out-Null
# 言語ごとの文言を選ぶ。T '日本語' 'English'
function T([string]$ja, [string]$en) { if ($script:Lang -eq 'en') { $en } else { $ja } }
. "$script:ShareOut\lib\UiaLib.ps1"
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
if (-not ('VmLib.Native' -as [type])) {
    Add-Type -Namespace VmLib -Name Native -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct RECT { public int Left, Top, Right, Bottom; }
[System.Runtime.InteropServices.DllImport("dwmapi.dll")]
public static extern int DwmGetWindowAttribute(System.IntPtr hwnd, int attr, out RECT rect, int size);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetForegroundWindow(System.IntPtr h);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr h, int cmd);
[System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)] public static extern int GetWindowText(System.IntPtr h, System.Text.StringBuilder s, int n);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern int GetWindowTextLength(System.IntPtr h);
'@
    [void][VmLib.Native]::SetProcessDPIAware()
}
# マウスのカーソルを、画面の右下の隅（タスクバーの端）へよける。カーソルの下のボタンのツールチップが、画像に写り込まないようにする（2026-12-02）。
# kasane のウィンドウの上に置くと、ツールチップ（kasane のトップレベルウィンドウ）が出て、Find-NewTopWindow がダイアログと取り違えるので、kasane の外に置く。
function Move-CursorAway {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    [void][VmLib.Mouse]::SetCursorPos([int]($b.Right - 1), [int]($b.Bottom - 1)); Start-Sleep -Milliseconds 700
}
# 指定したウィンドウ(AutomationElement または HWND)を、PNG で保存する。
# -NoCursorMove: カーソルをよけずに、すぐ撮る（一瞬しか出ない表示用。tray-starting）。
function Snap($win, [string]$id, [switch]$NoCursorMove) {
    if (-not $NoCursorMove) { Move-CursorAway }
    $hwnd = if ($win -is [System.IntPtr]) { $win } else { [System.IntPtr]$win.Current.NativeWindowHandle }
    # 画面の外にはみ出した部分は写らないので、左上へ動かす（VM の画面が狭いとき。Capture-Manual.ps1 の Save-Shot と同じ）。
    if (-not $NoCursorMove) { try { (El $hwnd).GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern).Move(10, 10) } catch { } }
    [void][VmLib.Native]::ShowWindow($hwnd, 9); [void][VmLib.Native]::SetForegroundWindow($hwnd); Start-Sleep -Milliseconds 500
    $r = New-Object VmLib.Native+RECT
    [void][VmLib.Native]::DwmGetWindowAttribute($hwnd, 9, [ref]$r, [System.Runtime.InteropServices.Marshal]::SizeOf($r))
    $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
    if ($w -le 0 -or $h -le 0) { throw "ウィンドウの大きさを取得できません: $id" }
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h))); $g.Dispose()
    $bmp.Save("$script:ImgDir\$id.png", [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    "snap: $id ($w x $h)"
}
# タイトルが一致するトップレベルウィンドウの HWND を返す(Win32 の EnumWindows。UIA の FindAll は当てにならないため)。
function Find-WinByTitle([string]$like, [int]$timeoutMs = 15000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        $script:foundHwnd = $null
        $cb = [GuiUia.Enum+EnumWindowsProc] { param($h, $l)
            if ([GuiUia.Enum]::IsWindowVisible($h)) {
                $n = [VmLib.Native]::GetWindowTextLength($h)
                if ($n -gt 0) { $sb = New-Object System.Text.StringBuilder ($n + 1); [void][VmLib.Native]::GetWindowText($h, $sb, $sb.Capacity); if ($sb.ToString() -like $like) { $script:foundHwnd = $h } }
            }
            return $true }
        [void][GuiUia.Enum]::EnumWindows($cb, [System.IntPtr]::Zero)
        if ($script:foundHwnd) { return $script:foundHwnd }
        Start-Sleep -Milliseconds 300
    }
    return $null
}
function El([System.IntPtr]$hwnd) { [System.Windows.Automation.AutomationElement]::FromHandle($hwnd) }
# UiaLib.ps1 の Find-NewTopWindow を置き換える。ツールチップや、名前の無いポップアップ（WPF の Popup）は、新しいウィンドウとして扱わない。
# カーソルの下にツールチップが出ていると、それをダイアログと取り違えて、あとの操作が止まるため（2026-12-02）。
function Find-NewTopWindow([int]$processId, [string[]]$excludeHandles, [int]$timeoutMs = 6000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        foreach ($h in (Get-AllTopWindowHandles $processId)) {
            if ($excludeHandles -contains $h) { continue }
            # 一瞬で消えるウィンドウは、読み取るとエラーになるので、飛ばす。
            try { $el = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr][long]$h); $cls = $el.Current.ClassName; $nm = $el.Current.Name } catch { continue }
            if (-not $nm -or $cls -match 'ToolTip|Popup') { continue }
            return $el
        }
        Start-Sleep -Milliseconds 150
    }
    throw "no new top-level window appeared for process $processId within ${timeoutMs}ms"
}
# 1.04 から、ボタンの名前にアクセスキーが付く（「インストール(I)」「&Install」）。名前は、それを除いて比べる。
function Normalize-AccessKey([string]$s) { if (-not $s) { return '' }; ($s -replace '\(&?[A-Za-z0-9]\)$', '' -replace '&', '').Trim() }
function Find-ByNameLoose($win, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $el = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($el) { return $el }
    $want = Normalize-AccessKey $name
    foreach ($e in $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
        if ((Normalize-AccessKey $e.Current.Name) -eq $want) { return $e }
    }
    return $null
}
function Click-ByName($win, [string]$name, [int]$timeoutMs = 8000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        $el = Find-ByNameLoose $win $name
        if ($el) { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); return }
        Start-Sleep -Milliseconds 200
    }
    throw "ボタンが見つかりません: $name"
}

Add-Type -Namespace VmLib -Name Mouse -MemberDefinition '[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y); [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern void mouse_event(uint f,int dx,int dy,uint d,System.UIntPtr e);' -ErrorAction SilentlyContinue
# 要素の中央をマウスでクリックする(Invoke に対応していない部品用)
function Click-Center($el) {
    $r = $el.Current.BoundingRectangle
    [void][VmLib.Mouse]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); Start-Sleep -Milliseconds 300
    [VmLib.Mouse]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [VmLib.Mouse]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
    Start-Sleep -Milliseconds 200; Move-CursorAway   # 押したあとのカーソルの下に、ツールチップが出ないように
}
function Find-ByName($win, [string]$name, [int]$timeoutMs = 8000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) { $el = Find-ByNameLoose $win $name; if ($el) { return $el }; Start-Sleep -Milliseconds 200 }
    return $null
}
# 指定した要素(AutomationElement の配列)を黒く塗りつぶして、ウィンドウを保存する。個人情報やキーを写さないため。
function SnapMasked($win, [string]$id, $maskElements) {
    Move-CursorAway
    $hwnd = if ($win -is [System.IntPtr]) { $win } else { [System.IntPtr]$win.Current.NativeWindowHandle }
    [void][VmLib.Native]::ShowWindow($hwnd, 9); [void][VmLib.Native]::SetForegroundWindow($hwnd); Start-Sleep -Milliseconds 500
    $r = New-Object VmLib.Native+RECT
    [void][VmLib.Native]::DwmGetWindowAttribute($hwnd, 9, [ref]$r, [System.Runtime.InteropServices.Marshal]::SizeOf($r))
    $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
    foreach ($m in $maskElements) {
        if (-not $m) { continue }
        $b = $m.Current.BoundingRectangle
        $g.FillRectangle([System.Drawing.Brushes]::Black, [int]($b.X - $r.Left - 3), [int]($b.Y - $r.Top - 2), [int]($b.Width + 6), [int]($b.Height + 4))
    }
    $g.Dispose(); $bmp.Save("$script:ImgDir\$id.png", [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    "snap(masked): $id"
}
# 画面の領域を指定して保存する(トレイのアイコンやメニュー用)。
function SnapRegion([int]$x, [int]$y, [int]$w, [int]$h, [string]$id) {
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size($w, $h))); $g.Dispose()
    $bmp.Save("$script:ImgDir\$id.png", [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    "snap(region): $id ($w x $h)"
}
function Right-Click($el) {
    $r = $el.Current.BoundingRectangle
    [void][VmLib.Mouse]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); Start-Sleep -Milliseconds 400
    [VmLib.Mouse]::mouse_event(8,0,0,0,[UIntPtr]::Zero); [VmLib.Mouse]::mouse_event(16,0,0,0,[UIntPtr]::Zero)
}
function Find-TrayButton {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'SystemTray.NormalButton')
    $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond) | Where-Object { $_.Current.Name -match 'かさね|kasane' } | Select-Object -First 1
}

# インストーラーの起動画面を探す。起動画面は OS の表示言語で開く(日本語の OS なら、英語の撮影でも最初は日本語のタイトル)ので、どちらのタイトルも探す。
function Find-LauncherWin([int]$timeoutMs = 20000) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        foreach ($p in '*セットアップ*', '*Setup*') { $h = Find-WinByTitle $p 1500; if ($h) { return $h } }
    }
}

# 起動画面の右上のリンク(English)を、マウスで押して英語にする。リンクは LinkLabel で、InvokePattern を持たないため、Click-ByName は使えない。
function Switch-LauncherToEnglish($hwnd) {
    [void][VmLib.Native]::SetForegroundWindow($hwnd); Start-Sleep -Milliseconds 500
    $el = Find-ByName (El $hwnd) 'English' 3000
    if ($el) { Click-Center $el; Start-Sleep 2; 'launcher: switched to English' } else { 'launcher: English link not found (already English?)' }
}
