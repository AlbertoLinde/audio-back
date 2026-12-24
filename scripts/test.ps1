. "$PSScriptRoot\common.ps1"
Invoke-DotNet build AudioBack.slnx -c Release
Invoke-DotNet test --solution AudioBack.slnx -c Release --no-build
