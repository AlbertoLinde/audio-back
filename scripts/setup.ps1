# Installs the .NET 10 SDK for the current user (no administrator rights).
$ErrorActionPreference = 'Stop'
$script = Join-Path ([IO.Path]::GetTempPath()) "dotnet-install-$([guid]::NewGuid()).ps1"
Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile $script
$signature = Get-AuthenticodeSignature $script
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') {
    throw 'The installer script is not signed by Microsoft.'
}
& $script -Channel 10.0 -InstallDir "$env:LOCALAPPDATA\Microsoft\dotnet"
Remove-Item $script
