# Treats the installer as a fresh download: checks install, menu, icons and full undo, then installs
# through the setup window (without refreshing the desktop). Changes the current user's real settings.
$dl = Join-Path $env:TEMP "oce downloads $PID"; New-Item -ItemType Directory $dl | Out-Null
$setup = "$dl\Zipwell Setup (1).exe"; Copy-Item (Join-Path (Split-Path $PSScriptRoot) 'ZipwellSetup.exe') $setup
Set-Content $setup -Stream Zone.Identifier -Value "[ZoneTransfer]`r`nZoneId=3"
# Started directly, so Windows' own "unknown publisher" prompt doesn't block the check.
function Start-Setup($a) { $i = New-Object Diagnostics.ProcessStartInfo $setup, $a; $i.UseShellExecute = $false; [Diagnostics.Process]::Start($i) }
$app = "$env:LOCALAPPDATA\Programs\OneClickExtract"
$shots = Join-Path $PSScriptRoot 'shots'; New-Item -ItemType Directory -Force $shots | Out-Null
$types = '.zip','.rar','.7z','.tar','.gz','.tgz','.bz2','.tbz','.tbz2','.xz','.txz'
function Snapshot {
    foreach ($t in $types) { "$t=" + [Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\Software\Classes\$t", '', $null) }
    'classic=' + (Test-Path 'HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}')
    foreach ($k in 'Classes\OneClickExtract.Archive', 'OneClickExtract', 'Classes\SystemFileAssociations\.rar\shell\OneClickExtract') { "$k=" + (Test-Path "HKCU:\Software\$k") }
    foreach ($t in $types) { "icon $t=" + (Test-Path "HKCU:\Software\Classes\$t\DefaultIcon") }
    foreach ($k in 'CompressedFolder', 'ArchiveFolder', 'WinRAR', 'WinRAR.ZIP') { "icon $k=" + (Test-Path "HKCU:\Software\Classes\$k") }
    'blocked=' + ((Get-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked' -ErrorAction Ignore).Property -join ',')
    'shortcut=' + (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Zipwell.lnk")
    'starts with Windows=' + (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').OneClickExtract
    'running=' + [bool](Get-Process Zipwell -ErrorAction Ignore)
    'app=' + (Test-Path $app)
}
$d = Join-Path $env:TEMP "oce-menu-$PID"; New-Item -ItemType Directory $d | Out-Null
Set-Content "$d\a.txt" hello; & (Join-Path (Split-Path $PSScriptRoot) "engine\7z.exe") a "$d\a.zip" "$d\a.txt" -bso0 -bsp0
Set-Content "$d\menu.ps1" 'param($f) $i = (New-Object -ComObject Shell.Application).Namespace((Split-Path $f)).ParseName((Split-Path $f -Leaf)); ($i.Verbs() | ForEach-Object { $_.Name } | Where-Object { $_ }) -join " | "'
function Menu($when) { "MENU ${when}: " + (powershell -NoProfile -ExecutionPolicy Bypass -File "$d\menu.ps1" "$d\a.zip") }
function Remove-App { if (!(Test-Path "$app\Zipwell.exe")) { return }; Start-Process "$app\Zipwell.exe" '/uninstall', '/quiet' -Wait; Start-Sleep 6 }

Add-Type -ReferencedAssemblies System.Drawing 'using System;using System.Drawing;using System.Runtime.InteropServices;public class I{[StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct F{public IntPtr h;public int i;public uint a;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string n;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string t;}[DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SHGetFileInfo(string p,uint a,ref F f,int c,uint g);public static string Hash(string p){var f=new F();SHGetFileInfo(p,0,ref f,Marshal.SizeOf(f),0x100);using(var b=Icon.FromHandle(f.h).ToBitmap()){long x=17;for(int i=0;i<b.Width;i++)for(int j=0;j<b.Height;j++)x=x*31+b.GetPixel(i,j).ToArgb();return b.Width+":"+x;}}}'
# A pretend 7-Zip, to check that tools found on the PC are hidden and come back.
$fake = '{23170F69-40C1-278A-1000-000100020000}'; $fakeKey = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Software\Classes\*\shellex\ContextMenuHandlers\7-Zip'); $fakeKey.SetValue('', $fake); $fakeKey.Close()
Remove-App; $before = Snapshot; $before | Select-Object -Last 5
Menu 'without Zipwell'
(Start-Setup '/install /quiet').WaitForExit()
'installed app carries the download tag: ' + [bool](Get-Item "$app\Zipwell.exe" -Stream Zone.Identifier -ErrorAction Ignore)
$want = [I]::Hash("$app\Zipwell.exe")
foreach ($t in $types.TrimStart('.')) { Set-Content "$d\new.$t" x; "icon on .${t} matches: " + ([I]::Hash("$d\new.$t") -eq $want) }
Menu 'with Zipwell'
"pretend 7-Zip hidden: $((Get-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked').Property -contains $fake)"
Remove-App
$diff = Compare-Object $before (Snapshot)
if ($diff) { 'UNDO LEFT DIFFERENCES'; $diff | Out-String } else { 'Undo put everything back: OK' }

. "$PSScriptRoot\ui.ps1"
$p = Start-Setup ''; Start-Sleep 2; $w = [S]::Find($p.Id, 'Zipwell Setup')
[S]::Shot($w, "$shots\1.png"); [S]::Click($w, 'Install'); Start-Sleep 3
[S]::Shot($w, "$shots\2.png"); [S]::Click($w, 'Refresh the desktop'); [S]::Click($w, 'Delete '); Start-Sleep 1; # Leaves real old installers alone.
 [S]::Click($w, 'Finish')
'setup closed: ' + $p.WaitForExit(5000)
Snapshot | Select-Object -Last 13
Menu 'after setup window'
Remove-Item $d, $dl -Recurse -Force
[Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree('Software\Classes\*\shellex\ContextMenuHandlers\7-Zip', $false)
'CHECK FINISHED'
