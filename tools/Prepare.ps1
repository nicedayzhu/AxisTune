[CmdletBinding()]
param([string]$Archive)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$cache=Join-Path $root '.build'
$vendor=Join-Path $root 'vendor'
New-Item -ItemType Directory -Path $cache,$vendor,"$vendor\Driver\driver" -Force | Out-Null
$url='https://github.com/RawAccelOfficial/rawaccel/releases/download/v1.7.1/RawAccel_v1.7.1.zip'
if(!$Archive) {
    $Archive=Join-Path $cache 'RawAccel_v1.7.1.zip'
    if(!(Test-Path -LiteralPath $Archive -PathType Leaf)) {
        Write-Host 'Fetching Raw Accel v1.7.1 from the official GitHub release'
        Invoke-WebRequest -Uri $url -OutFile $Archive -UseBasicParsing
    }
}
if((Get-FileHash -Algorithm SHA256 -LiteralPath $Archive).Hash -ne '770fe3ae0919ca3c4d412f58c985eb27f5434decad809f7e8206de4e8852eec4') {
    throw 'Unexpected Raw Accel archive digest. Check the GitHub release and supplied file.'
}
# Only copy the API, driver and its original installer pair. Never execute these during a build.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try {
    foreach ($file in @('wrapper.dll','Newtonsoft.Json.dll','installer.exe','uninstaller.exe','driver/rawaccel.sys')) {
        $entry=$zip.Entries | Where-Object { $_.FullName.Replace('\','/') -eq "RawAccel/$file" }
        if(!$entry){throw "Missing $file"}
        $out=if($file.EndsWith('.dll')){Join-Path $vendor $file}else{Join-Path "$vendor\Driver" $file}
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$out,$true)
    }
} finally {$zip.Dispose()}
$drv=Join-Path $vendor 'Driver\driver\rawaccel.sys'
if((Get-FileHash -LiteralPath $drv).Hash -ne '8A62C4DEEF2774B43A7363B352EDA79897533A1080C9C26FFEFF0559E43358D7'){throw 'Driver hash mismatch'}
$signature=Get-AuthenticodeSignature -LiteralPath $drv
if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notlike '*Microsoft Windows Hardware Compatibility Publisher*'){throw "Verify driver trust: $($signature.Status)"}
Write-Host 'Verified official archive and Microsoft-signed kernel driver.'
