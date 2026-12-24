# Self-contained builds of the desktop app and the console tool.
. "$PSScriptRoot\common.ps1"
Invoke-DotNet publish src\AudioBack.App -c Release -o artifacts\app
Invoke-DotNet publish src\AudioBack.Cli -c Release -r win-x64 --self-contained '-p:PublishSingleFile=true' -o artifacts\cli
