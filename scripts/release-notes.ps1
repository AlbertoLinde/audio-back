# Writes the release description: docs/release-notes.md plus the downloads and their SHA-256.
param(
    [Parameter(Mandatory)][string]$Tag,
    [Parameter(Mandatory)][string]$Checksums,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
$about = @{
    'AudioBack-Setup-x64.exe'    = 'Installer for your user, no administrator rights'
    'AudioBack-Portable-x64.zip' = 'Run without installing'
}
$base = "https://github.com/AlbertoLinde/audio-back/releases/download/$Tag"

$rows = foreach ($line in Get-Content $Checksums) {
    $hash, $file = $line.Trim() -split '\s+\*?', 2
    if ($file) { "| [$file]($base/$file) | $($about[$file]) | ``$($hash.ToLowerInvariant())`` |" }
}
if (-not $rows) { throw "No checksums in $Checksums" }

$notes = Get-Content (Join-Path $PSScriptRoot '..\docs\release-notes.md') -Raw
@(
    "## [⬇ Download the installer (.exe)]($base/AudioBack-Setup-x64.exe)"
    ''
    $notes.TrimEnd()
    ''
    '## Downloads'
    ''
    '| File | What it is | SHA-256 |'
    '| --- | --- | --- |'
    $rows
    ''
    'To check a download, run `Get-FileHash <file>` in PowerShell and compare the result.'
) | Set-Content $Output
