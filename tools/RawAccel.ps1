# Shared by the build and the standalone audit. No upstream code is loaded.
function Read-RawAccelRelease([string]$Archive) {
    $root = Split-Path -Parent $PSScriptRoot
    $lock = Get-Content -LiteralPath (Join-Path $root 'vendor/rawaccel.lock.json') -Raw | ConvertFrom-Json -AsHashtable
    $version = $lock.version
    $name = "RawAccel_v$version.zip"
    $files = 'wrapper.dll','Newtonsoft.Json.dll','installer.exe','uninstaller.exe','driver/rawaccel.sys'
    if ($version -cnotmatch '^\d+\.\d+\.\d+$' -or
        $lock.archive -cne "https://github.com/RawAccelOfficial/rawaccel/releases/download/v$version/$name" -or
        $lock.components.Count -ne $files.Count -or (Compare-Object $files @($lock.components.Keys) -CaseSensitive)) {
        throw 'Unexpected Raw Accel release URL or component list.'
    }

    if (!$Archive) {
        $cache = Join-Path $root '.build'
        $Archive = Join-Path $cache $name
        if (!(Test-Path -LiteralPath $Archive -PathType Leaf)) {
            New-Item -ItemType Directory -Path $cache -Force | Out-Null
            Write-Host "Downloading $($lock.archive)"
            $temp = Join-Path $cache ([IO.Path]::GetRandomFileName())
            try {
                Invoke-WebRequest -Uri $lock.archive -OutFile $temp -UseBasicParsing -TimeoutSec 90
                if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $lock.sha256) {
                    throw "Downloaded $name does not match the pinned SHA-256."
                }
                [IO.File]::Move($temp, $Archive)
            } finally {
                if (Test-Path -LiteralPath $temp -PathType Leaf) { Remove-Item -LiteralPath $temp }
            }
        }
    }

    # Keep the same file handle from hashing through extraction.
    $stream = [IO.File]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
    $parts = [ordered]@{}
    try {
        $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
        if ($hash -ne $lock.sha256) { throw "Raw Accel archive SHA-256 mismatch: $hash. Check $Archive." }
        Write-Host "Verified $name  SHA-256 $hash"
        $stream.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
        try {
            foreach ($file in ($files + 'LICENSE')) {
                $entry = $zip.GetEntry("RawAccel/$file")
                if (!$entry) { throw "Official archive missing RawAccel/$file" }
                $inputStream = $entry.Open()
                $memory = [IO.MemoryStream]::new()
                try {
                    $inputStream.CopyTo($memory)
                    $memory.Position = 0
                    $digest = (Get-FileHash -InputStream $memory -Algorithm SHA256).Hash
                    if ($file -ceq 'LICENSE') {
                        $notice = $memory.ToArray()
                    } else {
                        if ($digest -ne $lock.components[$file]) { throw "Raw Accel component SHA-256 mismatch: $file" }
                        $parts[$file] = $memory.ToArray()
                    }
                } finally {
                    $memory.Dispose()
                    $inputStream.Dispose()
                }
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
    return [pscustomobject]@{ Components = $parts; License = $notice }
}

function Assert-RawAccelDriverSignature([string]$Path) {
    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    if ($signature.Status -ne 'Valid' -or
        $signature.SignerCertificate.Subject -notlike '*Microsoft Windows Hardware Compatibility Publisher*') {
        throw "Raw Accel driver signature verification failed: $($signature.Status)"
    }
    Write-Host 'Verified rawaccel.sys signature: Microsoft Windows Hardware Compatibility Publisher'
}
