# Rehearses updates against a stand-in for GitHub on this PC, then puts the real build back.
. "$PSScriptRoot\ui.ps1"
$root = Split-Path $PSScriptRoot
$app = "$env:LOCALAPPDATA\Programs\OneClickExtract\Extract.exe"
$shots = "$PSScriptRoot\shots"; New-Item -ItemType Directory -Force $shots | Out-Null
$d = Join-Path $env:TEMP "oce-update-$PID"; New-Item -ItemType Directory "$d\www" | Out-Null
$opt = 'HKCU:\Software\OneClickExtract\Options'; $set = 'HKCU:\Software\OneClickExtract'
function Build($version, $out) {
    $s = "$d\src-$version"; Copy-Item "$root\src" $s -Recurse
    (Get-Content "$s\AssemblyInfo.cs") -replace 'AssemblyVersion\("[^"]+"\)', "AssemblyVersion(`"$version.0.0`")" | Set-Content "$s\AssemblyInfo.cs"
    & "$root\build.ps1" -Out $out -Define TEST -Source $s
}
function Installed { (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\OneClickExtract').DisplayVersion }
function Release($tag, $sha) {
    @{ tag_name = $tag; html_url = 'http://localhost:8765/page'; assets = @(@{ name = 'ExtractSetup.exe'; digest = "sha256:$sha"; browser_download_url = 'http://localhost:8765/ExtractSetup.exe' }) } |
        ConvertTo-Json -Depth 5 | Set-Content "$d\www\latest" -Encoding ASCII
}
function Extract-One { # Extracts something, which is what triggers the daily check.
    Set-ItemProperty $set NextUpdateCheck '0'; Remove-Item "$d\a" -Recurse -ErrorAction Ignore
    (Start-Process $app "`"$d\a.zip`"" -PassThru).WaitForExit(); Start-Sleep 4
}
function Window($title) { Get-Process | Where-Object { $_.MainWindowTitle -eq $title -and $_.ProcessName -match '^Extract' } | Select-Object -First 1 }

Build '9.8' "$d\old.exe"; Build '9.9' "$d\www\ExtractSetup.exe"
$sha = (Get-FileHash "$d\www\ExtractSetup.exe").Hash.ToLower()
Start-Process "$d\old.exe" '/install', '/quiet' -Wait
Set-ItemProperty $opt ArchiveIcons '0'
Set-Content "$d\a.txt" hi; & "$root\engine\7z.exe" a "$d\a.zip" "$d\a.txt" -bso0 -bsp0
$env:OCE_TEST_FEED = 'http://localhost:8765/latest'
# A pretend Downloads folder, holding an old installer and another program with a similar name.
$env:OCE_TEST_DOWNLOADS = "$d\dl"; New-Item -ItemType Directory "$d\dl" | Out-Null
Copy-Item "$d\old.exe" "$d\dl\ExtractSetup.exe"; Copy-Item "$root\engine\7z.exe" "$d\dl\ExtractOther.exe"
Remove-ItemProperty $opt AutoExtract -ErrorAction Ignore # As if updating from 1.4, which didn't have it.

Extract-One; 'offline: stays quiet: ' + ((-not (Window 'Extract update')) -and (Test-Path "$d\a\a.txt"))

$server = Start-Job { param($www)
    $l = New-Object Net.HttpListener; $l.Prefixes.Add('http://localhost:8765/'); $l.Start()
    while ($true) { $c = $l.GetContext(); if ($c.Request.Url.AbsolutePath -eq '/quit') { $c.Response.Close(); $l.Stop(); return }; $f = Join-Path $www ($c.Request.Url.AbsolutePath.Trim('/'))
        if (Test-Path $f) { $b = [IO.File]::ReadAllBytes($f); $c.Response.OutputStream.Write($b, 0, $b.Length) } else { $c.Response.StatusCode = 404 }
        $c.Response.Close() } } -ArgumentList "$d\www"
Start-Sleep 2

Release 'v9.8' $sha; Extract-One; 'up to date: stays quiet: ' + (-not (Window 'Extract update'))
Release 'v9.9' ('0' * 64); Extract-One
$w = Window 'Extract update'; [void][S]::Click($w.MainWindowHandle, 'Update'); Start-Sleep 3
"tampered download refused: still $(Installed)"; $w.Refresh(); [S]::Shot($w.MainWindowHandle, "$shots\tampered.png"); $w | Stop-Process
Release 'v9.9' $sha; Extract-One
$w = Window 'Extract update'; [S]::Shot($w.MainWindowHandle, "$shots\update.png"); [void][S]::Click($w.MainWindowHandle, 'Update'); Start-Sleep 8
"after update: $(Installed), app file $((Get-Item $app).VersionInfo.FileVersion)"
$w = Window 'Extract'; "finished message shown: $([bool]$w) ($($w.ProcessName))"; [S]::Shot($w.MainWindowHandle, "$shots\updated.png")
"nothing automatic before a yes: $((Get-ItemProperty $opt).AutoExtract -eq '0')"
[void][S]::Click($w.MainWindowHandle, 'Done'); Start-Sleep 3
"old installer deleted: $(-not (Test-Path "$d\dl\ExtractSetup.exe")), other program kept: $(Test-Path "$d\dl\ExtractOther.exe")"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
"starts with Windows: $((Get-ItemProperty $run).OneClickExtract)"
Copy-Item "$d\a.zip" "$d\dl\web.zip.crdownload"; Set-Content "$d\dl\web.zip.crdownload" -Stream Zone.Identifier -Value "[ZoneTransfer]`r`nZoneId=3"
Rename-Item "$d\dl\web.zip.crdownload" web.zip; Start-Sleep 10
"download extracted by itself: $(Test-Path "$d\dl\web\a.txt")"
"setup choice kept (icons off): $((Get-ItemProperty $opt).ArchiveIcons -eq '0')"
Set-ItemProperty $set NextUpdateCheck ([DateTime]::UtcNow.AddHours(5).Ticks.ToString()); Release 'v10.0' $sha
Remove-Item "$d\a" -Recurse; (Start-Process $app "`"$d\a.zip`"" -PassThru).WaitForExit(); Start-Sleep 3; 'only once a day: ' + (-not (Window 'Extract update'))

try { Invoke-WebRequest http://localhost:8765/quit -UseBasicParsing | Out-Null } catch {}; $server | Wait-Job -Timeout 5 | Out-Null; $server | Remove-Job -Force
Set-ItemProperty $opt ArchiveIcons '1'; Set-ItemProperty $opt AutoExtract '0'; Set-ItemProperty $set NextUpdateCheck '0'
Start-Process "$root\ExtractSetup.exe" '/install', '/quiet' -Wait
"real build back: $(Installed), background part stopped: $(-not (Get-Process Extract -ErrorAction Ignore)), no longer starts with Windows: $($null -eq (Get-ItemProperty $run).OneClickExtract)"
Start-Sleep 1; Remove-Item $d, "$env:TEMP\OneClickExtractUpdate" -Recurse -Force -ErrorAction Ignore
'UPDATE CHECK FINISHED'
