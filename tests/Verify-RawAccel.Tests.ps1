#Requires -Version 7.0
# Run against a finished portable ZIP (1.0.4+). Only temporary copies are changed.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Package, [string]$Archive)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$verify = Join-Path $root 'tools/Verify-RawAccel.ps1'
$packagePath = (Resolve-Path -LiteralPath $Package).Path

function Assert-AuditFailure([string]$App, [string]$Reference, [string]$Reason) {
    try {
        & $verify -AxisTune $App -Archive $Reference 6>$null
    } catch {
        if (!$_.Exception.Message.Contains($Reason)) { throw }
        Write-Host "PASS  Rejected: $Reason"
        return
    }
    throw "Verification should have failed: $Reason"
}

& $verify -AxisTune $packagePath -Archive $Archive
Assert-AuditFailure $packagePath $packagePath 'Raw Accel archive SHA-256 mismatch'

foreach ($notice in 'licenses/RawAccel.txt','licenses/Newtonsoft.Json.txt','LICENSE') {
    $text = [IO.File]::ReadAllText((Join-Path $root $notice))
    $name = if ($notice -ceq 'LICENSE') { 'AxisTune.txt' } else { [IO.Path]::GetFileName($notice) }
    $copy = Join-Path ([IO.Path]::GetTempPath()) ("AxisTune-test-" + [Guid]::NewGuid().ToString('N') + '.zip')
    [IO.File]::Copy($packagePath, $copy, $false)
    try {
        $zip = [IO.Compression.ZipFile]::Open($copy, [IO.Compression.ZipArchiveMode]::Update)
        try {
            $stream = $zip.GetEntry('README.txt').Open()
            try {
                $reader = [IO.StreamReader]::new($stream, [Text.Encoding]::UTF8, $true, 1024, $true)
                try { $guide = $reader.ReadToEnd() } finally { $reader.Dispose() }
                if (!$guide.Contains($text)) { throw "Expected original text for $name" }
                $bytes = [Text.Encoding]::UTF8.GetBytes($guide.Replace($text, ''))
                $stream.SetLength(0)
                $stream.Position = 0
                $stream.Write($bytes, 0, $bytes.Length)
            } finally { $stream.Dispose() }
        } finally { $zip.Dispose() }
        Assert-AuditFailure $copy $Archive "Missing or changed license in README.txt: $name"
    } finally { Remove-Item -LiteralPath $copy }
}
