#Requires -Version 7.0
[CmdletBinding()]
param([string]$Archive)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'RawAccel.ps1')

$vendor = Join-Path (Split-Path -Parent $PSScriptRoot) 'vendor'
$release = Read-RawAccelRelease $Archive
$license = Join-Path (Split-Path -Parent $PSScriptRoot) 'licenses/RawAccel.txt'
if (![Linq.Enumerable]::SequenceEqual([IO.File]::ReadAllBytes($license), $release.License)) {
    throw 'licenses/RawAccel.txt differs from RawAccel/LICENSE in the official ZIP.'
}
$files = $release.Components
New-Item -ItemType Directory -Force -Path (Join-Path $vendor 'Driver/driver') | Out-Null
foreach ($file in $files.Keys) {
    $target = if ($file.EndsWith('.dll')) { Join-Path $vendor $file } else { Join-Path $vendor "Driver/$file" }
    [IO.File]::WriteAllBytes($target, $files[$file])
    if (![Linq.Enumerable]::SequenceEqual([IO.File]::ReadAllBytes($target), $files[$file])) {
        throw "Raw Accel file changed during extraction: $file"
    }
}
Assert-RawAccelDriverSignature (Join-Path $vendor 'Driver/driver/rawaccel.sys')
Write-Host 'Prepared five official Raw Accel components.'
