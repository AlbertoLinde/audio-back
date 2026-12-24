$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$userSdk = "$env:LOCALAPPDATA\Microsoft\dotnet"
if (Test-Path "$userSdk\dotnet.exe") {
    $env:DOTNET_ROOT = $userSdk
    $env:PATH = "$userSdk;$env:PATH"
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
Set-Location $root

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed." }
}
