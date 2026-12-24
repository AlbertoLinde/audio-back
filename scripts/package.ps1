# Builds the installer, the portable ZIP and their checksums into artifacts\.
. "$PSScriptRoot\common.ps1"

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup[0].Version
$makensis = (Get-Command makensis -ErrorAction SilentlyContinue).Source
if (-not $makensis) { $makensis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe" }
if (-not (Test-Path $makensis)) { throw 'NSIS is required: winget install NSIS.NSIS' }

if (Test-Path artifacts) { Remove-Item artifacts -Recurse -Force }
Invoke-DotNet publish src\AudioBack.App -c Release -o artifacts\app '-p:DebugType=none'
Copy-Item LICENSE, THIRD-PARTY-NOTICES.md artifacts\app

Compress-Archive artifacts\app\* artifacts\AudioBack-Portable-x64.zip
& $makensis /V2 "/DVERSION=$version" "/DSOURCE=$root\artifacts\app" "/DOUTPUT=$root\artifacts\AudioBack-Setup-x64.exe" installer\AudioBack.nsi
if ($LASTEXITCODE -ne 0) { throw 'makensis failed.' }

Get-ChildItem artifacts -File |
    ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)" } |
    Set-Content artifacts\SHA256SUMS.txt
