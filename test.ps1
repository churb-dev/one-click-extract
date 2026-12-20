# Compiles and runs the extraction tests. Needs WinRAR's Rar.exe to make the sample .rar files.
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$work = Join-Path ([IO.Path]::GetTempPath()) "oce-tests-$PID"
New-Item -ItemType Directory $work | Out-Null
try {
    & $csc /nologo /codepage:65001 /out:"$work\Tests.exe" "$PSScriptRoot\src\ArchiveJob.cs" "$PSScriptRoot\src\DownloadWatcher.cs" "$PSScriptRoot\src\AssemblyInfo.cs" "$PSScriptRoot\tests\Tests.cs"
    if ($LASTEXITCODE) { throw 'Compile failed' }
    New-Item -ItemType Directory "$work\files" | Out-Null
    & "$work\Tests.exe" "$PSScriptRoot\engine\7z.exe" "$env:ProgramFiles\WinRAR\Rar.exe" "$work\files"
    $code = $LASTEXITCODE
} finally { Remove-Item -LiteralPath "\\?\$work" -Recurse -Force -ErrorAction Continue }
exit $code
