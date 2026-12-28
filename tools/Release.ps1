#Requires -Version 7.0
[CmdletBinding()]
param([string]$Archive)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+(-[a-z0-9.]+)?$') { throw 'Invalid release version' }
$tag = "AxisTune-v$version"
$release = Join-Path (Join-Path $root 'dist') $tag
$bin = Join-Path $root 'src\AxisTune\bin\Release\net48'
$test = Join-Path $root 'tests\AxisTune.Tests\bin\Release\net48\AxisTune.Tests.exe'
$stage = Join-Path $root ('.build\pkg-' + [IO.Path]::GetRandomFileName())
$qa = Join-Path $stage 'qa'
$package = Join-Path $stage 'portable'
$source = Join-Path $stage 'source'
New-Item -ItemType Directory -Path $stage,$source,$package,$qa -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Copy-ReleaseEntry([string]$from, [string]$to, [string]$relative) {
    $file = Join-Path $from $relative
    $dest = Join-Path $to $relative
    $info = Get-Item -LiteralPath $file -Force
    if ($info.PSIsContainer -or ($info.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected regular file at $file"
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) | Out-Null
    Copy-Item -LiteralPath $file -Destination $dest -Force
}

function Get-RelativePackageFiles([string]$folder) {
    $files = [string[]]@(Get-ChildItem -LiteralPath $folder -Recurse -Force -File |
        ForEach-Object { $_.FullName.Substring($folder.Length + 1).Replace('\','/') })
    [Array]::Sort($files, [StringComparer]::Ordinal)
    return $files
}

function Write-ChecksumFile([string]$folder, [string[]]$paths) {
    $lines = foreach ($path in $paths) {
        $digest = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $folder $path)).Hash.ToLowerInvariant()
        "$digest  $path"
    }
    [IO.File]::WriteAllText((Join-Path $folder 'SHA256SUMS.txt'), (($lines -join [char]10) + [char]10), [Text.Encoding]::ASCII)
}

function Write-ReleaseArchive([string]$dir, [string]$name, [string]$prefix) {
    $path = Join-Path $stage $name
    $prefix = if ($prefix) { "$prefix/" } else { '' }
    $zip = [IO.Compression.ZipFile]::Open($path, [IO.Compression.ZipArchiveMode]::Create)
    $files = @(Get-RelativePackageFiles $dir)
    try {
        foreach ($file in $files) {
            $entry = $zip.CreateEntry("$prefix$file", [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(2026,1,1,0,0,0,[TimeSpan]::Zero)
            $entry.ExternalAttributes = 0
            $read = [IO.File]::OpenRead((Join-Path $dir $file))
            try {
                $write = $entry.Open()
                try { $read.CopyTo($write) } finally { $write.Dispose() }
            } finally { $read.Dispose() }
        }
    } finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        if ($zip.Entries.Count -ne $files.Count) { throw "Incomplete archive $name" }
        foreach ($file in $files) {
            $entry = $zip.GetEntry("$prefix$file")
            if ($null -eq $entry) { throw "Missing $file" }
            $stream = $entry.Open()
            try { $fromZip = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($fromZip -ne (Get-FileHash -LiteralPath (Join-Path $dir $file)).Hash) {
                throw "Archive mismatch at $file"
            }
        }
    } finally { $zip.Dispose() }
    Write-Host "Verified $name ($($files.Count) files)"
}

# Only upstream files in the pinned official archive are taken into the release.
& (Join-Path $PSScriptRoot 'Prepare.ps1') -Archive $Archive
dotnet build (Join-Path $root 'AxisTune.sln') -c Release -warnaserror --no-incremental --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
$log = Join-Path $qa 'tests.log'
# Run in a fresh directory with no external configuration, DLLs or setup files.
# Never allow a development build's adjacent files to satisfy portable bindings.
$isolated = Join-Path $stage 'isolated'
Copy-ReleaseEntry $bin $isolated 'AxisTune.exe'
Copy-ReleaseEntry (Split-Path -Parent $test) $isolated 'AxisTune.Tests.exe'
Push-Location -LiteralPath $isolated
try {
    & (Join-Path $isolated 'AxisTune.Tests.exe') $qa | Tee-Object -FilePath $log
    $result = $LASTEXITCODE
} finally { Pop-Location }
if (@(Get-ChildItem -LiteralPath $isolated -Force).Count -ne 2) {
    throw 'Unexpected files beside the portable executable.'
}
if ($result -ne 0 -or !(Select-String -LiteralPath $log -Pattern '^PASSED \d+ checks\.' -Quiet)) {
    throw 'The test suite failed. No release has been published.'
}
foreach ($image in @('01-start','06-dark-compare','10-compact','11-compare','12-prompt','13-applied','14-live','16-natural','17-split','19-ratios','21-device','22-confirm','23-compact','24-offline','25-preview',
    '26-reason','27-style','28-decay','29-ratio','30-snap-dark','31-interval','32-compact-table','33-compact-cap','34-select-first',
    'tune-offline','tune-natural','tune-ratios','tune-direction','tune-device',
    '35-removing','36-update','37-update-dark','38-update-settings','39-developer','40-developer-dark','41-developer-compact',
    '42-settings-current','43-preview-settings','44-licenses','45-licenses-dark')) {
    if (!(Test-Path -LiteralPath (Join-Path $qa "$image.png") -PathType Leaf)) { throw "Missing UI render: $image" }
}
$notices = [ordered]@{
    'Raw Accel' = 'licenses/RawAccel.txt'
    'Newtonsoft.Json' = 'licenses/Newtonsoft.Json.txt'
    'AxisTune' = 'LICENSE'
}
Copy-ReleaseEntry $isolated $package 'AxisTune.exe'
$guide = "AxisTune $version" + [char]10 + [IO.File]::ReadAllText((Join-Path $root 'docs\PORTABLE.txt')).Replace([string][char]13,'')
$guide = $guide.Replace([string][char]10,[Environment]::NewLine)
# Append the exact UTF-8 license text, including each upstream file's own line endings.
$nl = [Environment]::NewLine
$guide += "${nl}核验官方组件  https://github.com/nicedayzhu/AxisTune/tree/v$version/vendor$nl"
$guide += "${nl}版权声明与许可原文$nl"
foreach ($component in $notices.Keys) {
    $guide += "${nl}--- $component ---$nl$nl"
    $guide += [IO.File]::ReadAllText((Join-Path $root $notices[$component]))
}
[IO.File]::WriteAllText((Join-Path $package 'README.txt'),$guide,[Text.UTF8Encoding]::new($true))
if (@(Get-ChildItem -LiteralPath $package -Force).Count -ne 2 -or
    (@(Get-RelativePackageFiles $package) -join '|') -cne 'AxisTune.exe|README.txt') {
    throw 'The Windows archive must contain exactly AxisTune.exe and README.txt.'
}

# Intentionally list each source entry. Never copy arbitrary files from a developer's working tree.
$sourceFiles = @($notices.Values) + @(
    '.editorconfig','.gitattributes','.gitignore','AxisTune.sln','Directory.Build.props','README.md','PLAYER-GUIDE.txt',
    'docs/ARCHITECTURE.md','docs/VALIDATION.md','docs/RELEASE.md','docs/TUNING.md',
    'docs/INSTALLATION.md','docs/DEVELOPMENT.md','docs/PORTABLE.txt','docs/images/axistune.png',
    'docs/images/start.png','docs/images/light.png','docs/images/dark.png',
    'docs/images/live.png','docs/images/response.png','docs/images/tuning.png',
    'docs/images/tune-offline.png','docs/images/tune-natural.png','docs/images/tune-ratios.png',
    'docs/images/tune-direction.png','docs/images/tune-device.png',
    'docs/images/help-ratio.png','docs/images/help-snap-dark.png','docs/images/help-offline.png',
    'docs/images/support-afdian.png','docs/images/support-kofi.png',
    'vendor/README.md','vendor/rawaccel.lock.json',
    'tools/Prepare.ps1','tools/RawAccel.ps1','tools/Verify-RawAccel.ps1','tools/Icon.ps1','tools/Release.ps1',
    'src/AxisTune/AxisTune.csproj','src/AxisTune/app.manifest','src/AxisTune/App.config',
    'src/AxisTune/Resources/AxisTune.ico','src/AxisTune/Controls.xaml','src/AxisTune/MainWindow.xaml',
    'src/AxisTune/Resources/Author.jpg','src/AxisTune/Resources/Afdian.png','src/AxisTune/Resources/KoFi.png','src/AxisTune/About.cs',
    'src/AxisTune/Program.cs','src/AxisTune/MainWindow.xaml.cs','src/AxisTune/Panels.cs','src/AxisTune/Plot.cs','src/AxisTune/Theme.cs',
    'src/AxisTune/Core/Assets.cs','src/AxisTune/Core/Calibration.cs','src/AxisTune/Core/Driver.cs',
    'src/AxisTune/Core/DriverInstallation.cs','src/AxisTune/Core/UpdateChecker.cs','src/AxisTune/Updates.cs',
    'src/AxisTune/Core/Components.cs',
    'src/AxisTune/Core/Models.cs','src/AxisTune/Core/MouseInput.cs',
    'src/AxisTune/Core/MotionTrail.cs','src/AxisTune/Core/NativeTune.cs','src/AxisTune/Core/Tuning.cs',
    'src/AxisTune/CaptureSession.cs','src/AxisTune/CurvePlot.cs','src/AxisTune/TuningPage.cs',
    'src/AxisTune/TuneGuide.cs','src/AxisTune/TuningHints.cs',
    'tests/Verify-RawAccel.Tests.ps1','tests/AxisTune.Tests/AxisTune.Tests.csproj','tests/AxisTune.Tests/Program.cs',
    'tests/AxisTune.Tests/InstallationAndUpdates.cs',
    'tests/AxisTune.Tests/ComponentTests.cs',
    'tests/AxisTune.Tests/Logic.cs','tests/AxisTune.Tests/Advanced.cs',
    'tests/AxisTune.Tests/TuningTests.cs','tests/AxisTune.Tests/TuningUi.cs','tests/AxisTune.Tests/GuideTests.cs'
)
foreach ($file in $sourceFiles) { Copy-ReleaseEntry $root $source $file }
$winZip = "$tag-win-x64.zip"
$sourceZip = "$tag-source.zip"
Write-ReleaseArchive $package $winZip ''
& (Join-Path $root 'tests/Verify-RawAccel.Tests.ps1') -Package (Join-Path $stage $winZip) -Archive $Archive
Write-ReleaseArchive $source $sourceZip 'AxisTune-source'
Write-ChecksumFile $stage @($winZip,$sourceZip)
$portable = Join-Path $release 'AxisTune'
$manifest = @(Get-RelativePackageFiles $package)
if (Test-Path -LiteralPath $portable) {
    $extra = @(Get-ChildItem -LiteralPath $portable -Force | Where-Object { $_.PSIsContainer -or $_.Name -cnotin $manifest -or ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($extra.Count -gt 0) { throw 'The portable output contains extra files. Use a clean version-specific portable folder.' }
}
New-Item -ItemType Directory -Path $portable -Force | Out-Null
foreach ($file in $manifest) { Copy-ReleaseEntry $package $portable $file }
foreach ($file in @($winZip,$sourceZip,'SHA256SUMS.txt')) { Copy-ReleaseEntry $stage $release $file }
Get-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt')
Write-Host "Release ready in $release"
Write-Host "Local QA results in $qa"
