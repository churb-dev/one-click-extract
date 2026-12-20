# Checks that the password window opens over the right folder window, on its monitor, on top and ready to type in.
# Run in Windows PowerShell with Extract installed. Opens a folder window on each monitor in turn.
. "$PSScriptRoot\ui.ps1"
Add-Type -AssemblyName System.Windows.Forms
Add-Type 'using System;using System.Text;using System.Runtime.InteropServices;public class P{public struct R{public int L,T,Ri,B;}delegate bool E(IntPtr h,IntPtr l);[DllImport("user32.dll")]static extern bool EnumWindows(E e,IntPtr l);[DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder s,int n);[DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);[DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out R r);[DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();[DllImport("user32.dll")]public static extern int GetWindowLong(IntPtr h,int i);[DllImport("user32.dll")]public static extern bool ShowWindow(IntPtr h,int c);
public static string Describe(IntPtr h){uint p;GetWindowThreadProcessId(h,out p);var s=new StringBuilder(200);GetWindowText(h,s,200);string n="?";try{n=System.Diagnostics.Process.GetProcessById((int)p).ProcessName;}catch{}return n+" ["+s+"]";}
public static IntPtr Find(int pid,string t){IntPtr f=IntPtr.Zero;EnumWindows((h,l)=>{uint p;GetWindowThreadProcessId(h,out p);var s=new StringBuilder(200);GetWindowText(h,s,200);if(p==pid&&IsWindowVisible(h)&&s.ToString()==t){f=h;return false;}return true;},IntPtr.Zero);return f;}}'
$root = Split-Path $PSScriptRoot
$app = "$env:LOCALAPPDATA\Programs\OneClickExtract\Extract.exe"
$shots = "$PSScriptRoot\shots"; New-Item -ItemType Directory -Force $shots | Out-Null
$d = Join-Path "$env:LOCALAPPDATA\Temp" "oce-window-$PID" # Not $env:TEMP, which can be a shortened name Explorer doesn't use.
New-Item -ItemType Directory $d | Out-Null
Set-Content "$d\a.txt" hi; & "$root\engine\7z.exe" a "$d\locked.7z" "$d\a.txt" -psecret -mhe=on -bso0 -bsp0
function Wait-Window($id, $title) { for ($i = 0; $i -lt 50; $i++) { $h = [P]::Find($id, $title); if ($h -ne [IntPtr]::Zero) { Start-Sleep -Milliseconds 500; return $h }; Start-Sleep -Milliseconds 200 }; [IntPtr]::Zero }

$shell = New-Object -ComObject Shell.Application
$shell.Open($d); $folder = $null
for ($i = 0; $i -lt 50 -and -not $folder; $i++) { Start-Sleep -Milliseconds 200; $folder = $shell.Windows() | Where-Object { try { $_.Document.Folder.Self.Path -eq $d } catch { $false } } | Select-Object -First 1 }
# Another window holding the focus, as when a browser or chat is in use.
$other = New-Object Windows.Forms.Form -Property @{ Text = 'Something else'; StartPosition = 'Manual'; Location = '60,60'; Size = '300,150' }
if (-not $folder) { throw "The folder window did not open" }
foreach ($screen in [Windows.Forms.Screen]::AllScreens) {
    foreach ($how in 'right-click', 'automatic', 'minimized') {
        $folder.Width = 800; $folder.Height = 600; $folder.Left = $screen.WorkingArea.Left + 100; $folder.Top = $screen.WorkingArea.Top + 150; Start-Sleep -Milliseconds 400
        $other.Show(); $other.Activate(); [Windows.Forms.Application]::DoEvents()
        $arguments = "`"$d\locked.7z`""; if ($how -eq 'automatic') { $arguments = "/auto $arguments" }
        $p = Start-Process $app $arguments -PassThru
        $h = Wait-Window $p.Id 'Password needed'
        if ($how -eq 'minimized') { # A wrong answer while the progress window is minimized must still bring the question back.
            [void][S]::Click($h, 'Extract'); Start-Sleep -Milliseconds 30; $main = [P]::Find($p.Id, 'Extract'); if ($main -ne [IntPtr]::Zero) { [void][P]::ShowWindow($main, 6) }
            Start-Sleep 2; $h = Wait-Window $p.Id 'Password needed'
        }
        $r = New-Object P+R; [void][P]::GetWindowRect($h, [ref]$r); $f = New-Object P+R; [void][P]::GetWindowRect([IntPtr]$folder.HWND, [ref]$f)
        $onScreen = $screen.Bounds.Contains([Drawing.Rectangle]::FromLTRB($r.L, $r.T, $r.Ri, $r.B))
        $centered = [Math]::Abs(($r.L + $r.Ri) - ($f.L + $f.Ri)) -le 4 -and [Math]::Abs(($r.T + $r.B) - ($f.T + $f.B)) -le 4
        "$($screen.DeviceName) ${how}: shown=$($h -ne [IntPtr]::Zero) right monitor=$onScreen over folder=$centered on top=$([bool]([P]::GetWindowLong($h, -20) -band 8)) has focus=$([P]::GetForegroundWindow() -eq $h)$(if ([P]::GetForegroundWindow() -ne $h) { " (focus is in: " + [P]::Describe([P]::GetForegroundWindow()) + ")" })"
        [S]::Shot($h, "$shots\password.png")
        [void][S]::Click($h, 'Cancel'); if (-not $p.WaitForExit(5000)) { 'did not close'; $p | Stop-Process }
    }
}
$other.Close(); $folder.Quit(); Start-Sleep 1
Remove-Item $d -Recurse -Force
'WINDOW CHECK FINISHED'
