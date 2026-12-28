#Requires -Version 7.0
<#
.SYNOPSIS
Compare the resources in a trusted AxisTune EXE or portable ZIP to the Raw Accel release.
.EXAMPLE
.\tools\Verify-RawAccel.ps1 -AxisTune .\AxisTune.exe -Archive .\RawAccel_v1.7.1.zip
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position=0)][string]$AxisTune,
    [string]$Archive
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'RawAccel.ps1')

function Read-PortableEntry([IO.Compression.ZipArchive]$Zip, [string]$Name, [int]$Limit) {
    $entry = $Zip.GetEntry($Name)
    if (!$entry -or $entry.Length -le 0 -or $entry.Length -gt $Limit) { throw "Missing or invalid $Name" }
    $reader = [IO.BinaryReader]::new($entry.Open())
    try {
        $data = $reader.ReadBytes([int]$entry.Length + 1)
        if ($data.Length -ne $entry.Length) { throw "Unexpected length for $Name" }
        return ,$data
    } finally { $reader.Dispose() }
}

# Inspect metadata and embedded bytes only. Never use Assembly.Load or run the EXE.
function Test-AxisTuneResources([IO.Stream]$Stream, $Expected) {
    $pe = [System.Reflection.PortableExecutable.PEReader]::new($Stream)
    try {
        $meta = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        $app = $meta.GetAssemblyDefinition()
        if ($meta.GetString($app.Name) -cne 'AxisTune') { throw 'Expected an AxisTune assembly.' }
        $table = $pe.PEHeaders.CorHeader.ResourcesDirectory
        $section = $pe.GetSectionData($table.RelativeVirtualAddress)
        $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        $prefix = 'AxisTune.Bundle.'
        foreach ($handle in $meta.ManifestResources) {
            $item = $meta.GetManifestResource($handle)
            $id = $meta.GetString($item.Name)
            if (!$id.StartsWith($prefix, [StringComparison]::Ordinal)) { continue }
            $name = $id.Substring($prefix.Length)
            if (!$seen.Add($name) -or !$item.Implementation.IsNil -or $name -cnotin $Expected.Keys) {
                throw "Duplicate, external or unexpected resource: $id"
            }
            $reference = $Expected[$name]
            $offset = [int]$item.Offset
            if ($offset -lt 0 -or $offset -gt $table.Size - 4 - $reference.Length) {
                throw "Invalid resource range: $id"
            }
            $reader = $section.GetReader($offset, 4 + $reference.Length)
            if ($reader.ReadInt32() -ne $reference.Length -or
                ![Linq.Enumerable]::SequenceEqual($reader.ReadBytes($reference.Length), $reference)) {
                throw "Embedded content differs: $name"
            }
            Write-Host "  MATCH  $name ($($reference.Length) bytes)"
        }
        foreach ($key in $Expected.Keys) {
            if (!$seen.Contains($key)) { throw "Missing embedded resource: $key" }
        }
        return $app.Version
    } finally { $pe.Dispose() }
}

$path = (Resolve-Path -LiteralPath $AxisTune).Path
$root = Split-Path -Parent $PSScriptRoot
$release = Read-RawAccelRelease $Archive
$notices = [ordered]@{
    'RawAccel.txt' = $release.License
    'Newtonsoft.Json.txt' = [IO.File]::ReadAllBytes((Join-Path $root 'licenses/Newtonsoft.Json.txt'))
    'AxisTune.txt' = [IO.File]::ReadAllBytes((Join-Path $root 'LICENSE'))
}
$expected = [ordered]@{}
foreach ($file in $release.Components.Keys) {
    $expected[[IO.Path]::GetFileName($file)] = $release.Components[$file]
}
foreach ($name in $notices.Keys) { $expected[$name] = $notices[$name] }

$guide = $null
if ([IO.Path]::GetExtension($path) -ieq '.zip') {
    $zip = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        if ($zip.Entries.Count -ne 2) { throw 'Expected only AxisTune.exe and README.txt in the portable ZIP.' }
        $data = Read-PortableEntry $zip 'AxisTune.exe' 16MB
        $guide = [Text.Encoding]::UTF8.GetString((Read-PortableEntry $zip 'README.txt' 1MB))
        $stream = [IO.MemoryStream]::new($data, $false)
    } finally { $zip.Dispose() }
} else {
    $stream = [IO.File]::OpenRead($path)
}
try { $version = Test-AxisTuneResources $stream $expected }
finally { $stream.Dispose() }

if ($null -ne $guide -and $version -ge [version]'1.0.4') {
    foreach ($name in $notices.Keys) {
        if (!$guide.Contains([Text.Encoding]::UTF8.GetString($notices[$name]))) {
            throw "Missing or changed license in README.txt: $name"
        }
    }
    Write-Host 'Verified all three full notices in README.txt.'
}

# Windows checks PE signatures from a file. Write only the verified official SYS,
# never the application or its installers, and remove it after the signature check.
$temp = Join-Path ([IO.Path]::GetTempPath()) ("AxisTune-" + [Guid]::NewGuid().ToString('N') + '.sys')
$driver = $release.Components['driver/rawaccel.sys']
$output = [IO.File]::Open($temp, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try {
    try { $output.Write($driver, 0, $driver.Length) } finally { $output.Dispose() }
    Assert-RawAccelDriverSignature $temp
} finally { Remove-Item -LiteralPath $temp }
Write-Host "AxisTune $($version.ToString(3)): 5/5 official components match byte for byte. No programs were launched."
