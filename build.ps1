# Builds "ZipwellSetup.exe": the installer, which is also the app it installs.
# The parameters are only for tests/update-check.ps1.
param([string]$Out = "$PSScriptRoot\ZipwellSetup.exe", [string]$Define = 'RELEASE', [string]$Source = "$PSScriptRoot\src")
$ErrorActionPreference = 'Stop'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize /codepage:65001 `
    /win32icon:"$PSScriptRoot\src\app.ico" /win32manifest:"$PSScriptRoot\src\app.manifest" `
    /resource:"$PSScriptRoot\src\app.ico,app.ico" /resource:"$PSScriptRoot\engine\7z.exe,7z.exe" /resource:"$PSScriptRoot\engine\7z.dll,7z.dll" "/resource:$PSScriptRoot\engine\License.txt,7-Zip License.txt" `
    /reference:Microsoft.CSharp.dll /reference:Microsoft.VisualBasic.dll /reference:System.Web.Extensions.dll /define:$Define /out:"$Out" (Get-ChildItem "$Source\*.cs").FullName
if ($LASTEXITCODE) { throw 'Build failed' }
