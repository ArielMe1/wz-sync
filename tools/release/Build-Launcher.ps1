# Builds the launcher twice from a clean copy of HEAD and checks both builds are identical. Works in Windows
# PowerShell 5.1 and PowerShell 7 (Windows, Linux, macOS).
#   -Runtime win-x64 (default)  WzSync.App.exe + its one-line checksum, as always
#   -Runtime linux-x64          WzSync.App-linux-x64 (one executable file) + one-line checksum
#   -Runtime osx-arm64|osx-x64  WzSync.App-macos-<arch>.zip holding "Wars & Zombies Sync.app", ad-hoc signed, + a two-line
#                               checksum (the zip, then the program inside). Needs macOS: codesign only runs there.
# -Channel test makes a TEST build (WzSync.App-TEST..., updates from the fork).
# -SignThumbprint (or the WZ_SIGN_THUMBPRINT variable) signs the Windows exe with that code-signing certificate from the
# current user's certificate store after the builds are compared; the checksum is of the signed file.
param(
    [Parameter(Mandatory)]
    [string] $OutputDirectory,
    [ValidateSet('', 'test')] [string] $Channel = '',
    [ValidateSet('win-x64', 'linux-x64', 'osx-arm64', 'osx-x64')] [string] $Runtime = 'win-x64',
    [string] $SignThumbprint = $env:WZ_SIGN_THUMBPRINT,
    [string] $TimestampServer = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$mac = $Runtime -like 'osx-*'
$onMac = $PSVersionTable.PSEdition -eq 'Core' -and $IsMacOS
if ($mac -and -not $onMac) { throw 'macOS launcher bundles are built on macOS (codesign only runs there).' }
$stem = if ($Channel -eq 'test') { 'WzSync.App-TEST' } else { 'WzSync.App' }
$assetName = switch ($Runtime) {
    'win-x64' { "$stem.exe" }
    'linux-x64' { "$stem-linux-x64" }
    'osx-arm64' { "$stem-macos-arm64.zip" }
    'osx-x64' { "$stem-macos-x64.zip" }
}
$programName = if ($Runtime -eq 'win-x64') { 'WzSync.App.exe' } else { 'WzSync.App' }
$bundleName = 'Wars & Zombies Sync.app'
$destination = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $destination) { throw 'Use a new launcher output directory.' }

$repository = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$commit = (& git -C $repository rev-parse --verify HEAD).Trim()
if ($commit -notmatch '\A[0-9a-f]{40}\z') { throw 'Cannot identify the launcher commit.' }
# The build records its launcher source (src/ and the SDK pin in global.json), not the repo commit: commits that leave the
# launcher alone (release tools, docs, approvals) then produce the very same exe, so players aren't offered a launcher
# "update" that changes nothing.
$srcTree = (& git -C $repository rev-parse "$($commit):src").Trim()
$sdkPin = (& git -C $repository rev-parse "$($commit):global.json").Trim()
if ($srcTree -notmatch '\A[0-9a-f]{40}\z' -or $sdkPin -notmatch '\A[0-9a-f]{40}\z') { throw 'Cannot identify the launcher source.' }
$launcherId = "src.$($srcTree.Substring(0, 12)).sdk.$($sdkPin.Substring(0, 12))"

function Get-Sha256([string] $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }

# Java 21 for NeoForge's installer, packed into the launcher (owner, 03.12.2026: players never install or pick Java). The
# exact Eclipse Temurin archive for this runtime is pinned in the commit's src/WzSync.App/Standalone/java-runtime.tsv; it
# is downloaded once into a cache and must match its size and SHA-256 before it goes in.
$javaPin = @((& git -C $repository show "$($commit):src/WzSync.App/Standalone/java-runtime.tsv") |
    Where-Object { $_ -and -not $_.StartsWith('#') } | ForEach-Object { , ($_.TrimEnd("`r") -split "`t") } | Where-Object { $_[0] -ceq $Runtime })
if ($javaPin.Count -ne 1 -or $javaPin[0].Count -ne 4 -or $javaPin[0][1] -notmatch '\A[0-9a-f]{64}\z' -or
    $javaPin[0][3] -notlike 'https://github.com/adoptium/temurin21-binaries/releases/download/*') { throw "No Java 21 pin for $Runtime." }
$javaSha = $javaPin[0][1]; $javaSize = [long]$javaPin[0][2]; $javaUrl = $javaPin[0][3]
$javaCache = [IO.Directory]::CreateDirectory((Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'WzSync/build-cache/java')).FullName
$javaArchive = Join-Path $javaCache ($javaSha + $(if ($javaUrl.EndsWith('.zip')) { '.zip' } else { '.tar.gz' }))
if (-not (Test-Path -LiteralPath $javaArchive) -or (Get-Item -LiteralPath $javaArchive).Length -ne $javaSize -or (Get-Sha256 $javaArchive) -cne $javaSha) {
    if ($PSVersionTable.PSEdition -ne 'Core') { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 }
    $partial = "$javaArchive.download"
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -Uri $javaUrl -OutFile $partial -UseBasicParsing
    if ((Get-Item -LiteralPath $partial).Length -ne $javaSize -or (Get-Sha256 $partial) -cne $javaSha) {
        Remove-Item -LiteralPath $partial
        throw "The Java 21 download for $Runtime doesn't match its pin."
    }
    Move-Item -LiteralPath $partial -Destination $javaArchive -Force
}
Write-Host "Packing Java 21 for ${Runtime}: $javaUrl ($javaSha)"

# A macOS .app around the published program: Info.plist, the program, then an ad-hoc signature (an unsigned arm64 program
# doesn't run). Zipped deterministically (sorted entries, fixed dates, fixed modes), so the same source gives the same zip.
function New-MacBundle([string] $program, [string] $folder, [string] $zip, [string] $icon) {
    $bundle = Join-Path $folder $bundleName
    $macos = Join-Path $bundle 'Contents/MacOS'
    [void][IO.Directory]::CreateDirectory($macos)
    Copy-Item -LiteralPath $program -Destination (Join-Path $macos 'WzSync.App')
    & chmod 755 (Join-Path $macos 'WzSync.App')
    $resources = [IO.Directory]::CreateDirectory((Join-Path $bundle 'Contents/Resources')).FullName
    Copy-Item -LiteralPath $icon -Destination (Join-Path $resources 'AppIcon.icns')
    $plist = @'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleExecutable</key><string>WzSync.App</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundleIdentifier</key><string>com.warsandzombies.sync</string>
  <key>CFBundleName</key><string>Wars &amp; Zombies Sync</string>
  <key>CFBundleDisplayName</key><string>Wars &amp; Zombies Sync</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>LSMinimumSystemVersion</key><string>11.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
'@
    [IO.File]::WriteAllText((Join-Path $bundle 'Contents/Info.plist'), $plist.Replace("`r`n", "`n"), (New-Object Text.UTF8Encoding($false)))
    & codesign --force --deep --sign - $bundle
    if ($LASTEXITCODE -ne 0) { throw "codesign failed for $bundle" }

    Add-Type -AssemblyName System.IO.Compression
    $items = @(Get-ChildItem -LiteralPath $bundle -Recurse -Force)
    $names = @($items | ForEach-Object { "$bundleName/" + $_.FullName.Substring($bundle.Length + 1).Replace('\', '/') + $(if ($_.PSIsContainer) { '/' } else { '' }) })
    $byName = @{}; for ($i = 0; $i -lt $items.Count; $i++) { $byName[$names[$i]] = $items[$i] }
    $sorted = [string[]]($names + "$bundleName/"); [Array]::Sort($sorted, [StringComparer]::Ordinal)
    $stream = [IO.File]::Open($zip, [IO.FileMode]::CreateNew)
    $archive = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $sorted) {
            $entry = $archive.CreateEntry($name, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            if ($name.EndsWith('/')) { $entry.ExternalAttributes = (0x41ED -shl 16); continue }       # drwxr-xr-x
            $executable = $name -like '*/Contents/MacOS/*'
            $entry.ExternalAttributes = ($(if ($executable) { 0x81ED } else { 0x81A4 }) -shl 16)     # -rwxr-xr-x / -rw-r--r--
            $out = $entry.Open()
            try { $bytes = [IO.File]::ReadAllBytes($byName[$name].FullName); $out.Write($bytes, 0, $bytes.Length) } finally { $out.Dispose() }
        }
    } finally { $archive.Dispose(); $stream.Dispose() }
    return (Join-Path $macos 'WzSync.App')
}

$work = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('wz-sync-build-' + [guid]::NewGuid().ToString('N'))))
try {
    $archive = Join-Path $work.FullName 'source.zip'
    & git -C $repository archive --format=zip "--output=$archive" $commit

    $published = foreach ($build in 'first', 'second') {
        $source = Join-Path $work.FullName "$build-source"
        $output = Join-Path $work.FullName "$build-output"
        Expand-Archive -LiteralPath $archive -DestinationPath $source
        Push-Location -LiteralPath $source
        try {
            $publishArgs = @(
                'publish', 'src/WzSync.App/WzSync.App.csproj', '--configuration', 'Release', '--runtime', $Runtime,
                '--self-contained', 'true', '--output', $output, '-p:PublishSingleFile=true',
                '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:PublishReadyToRun=false',
                '-p:DebugType=None', '-p:DebugSymbols=false', '-p:ContinuousIntegrationBuild=true',
                # No build servers that outlive the build: they would keep files in the work folder locked.
                '-nodeReuse:false', '-p:UseSharedCompilation=false',
                "-p:SourceRevisionId=$launcherId", "-p:PathMap=$source=/_/", "-p:WzJavaArchive=$javaArchive"
            )
            if ($Channel) { $publishArgs += "-p:WzChannel=$Channel" }
            & dotnet @publishArgs | Out-Host

            $files = @(Get-ChildItem -LiteralPath $output -Force)
            if ($files.Count -ne 1 -or $files[0].PSIsContainer -or $files[0].Name -cne $programName -or
                ($files[0].Attributes -band [IO.FileAttributes]::ReparsePoint) -or $files[0].Length -le 0) {
                throw "Publish must produce a single $programName (got: $(($files | ForEach-Object Name) -join ', '))."
            }
            if ($mac) {
                $zip = Join-Path $work.FullName "$build.zip"
                $program = New-MacBundle $files[0].FullName (Join-Path $work.FullName "$build-bundle") $zip (Join-Path $source 'src/WzSync.App/Assets/AppIcon.icns')
                [pscustomobject]@{ Asset = $zip; Program = $program }
            } else {
                [pscustomobject]@{ Asset = $files[0].FullName; Program = $files[0].FullName }
            }
        }
        finally { Pop-Location }
    }

    $first = Get-Sha256 $published[0].Asset
    $second = Get-Sha256 $published[1].Asset
    if ($first -cne $second) { throw "The two clean builds differ: $first vs $second." }

    if (Test-Path -LiteralPath $destination) { throw 'The launcher output directory already exists.' }
    [void][IO.Directory]::CreateDirectory($destination)
    $asset = Join-Path $destination $assetName
    [IO.File]::Copy($published[0].Asset, $asset, $false)
    if ($Runtime -eq 'linux-x64' -and $PSVersionTable.PSEdition -eq 'Core' -and -not $IsWindows) { & chmod 755 $asset }
    Write-Host "Reproducible $Runtime launcher at $commit, launcher source $launcherId ($((Get-Item -LiteralPath $asset).Length) bytes): $first"

    $final = $first
    if ($SignThumbprint -and $Runtime -eq 'win-x64') {
        $certificate = Get-ChildItem -LiteralPath Cert:\CurrentUser\My -CodeSigningCert |
            Where-Object Thumbprint -eq $SignThumbprint.Replace(' ', '').ToUpperInvariant() | Select-Object -First 1
        if (-not $certificate) { throw "No code-signing certificate $SignThumbprint in Cert:\CurrentUser\My." }
        $signature = Set-AuthenticodeSignature -LiteralPath $asset -Certificate $certificate -HashAlgorithm SHA256 `
            -TimestampServer $TimestampServer -IncludeChain NotRoot
        if ($signature.Status -ne 'Valid') { throw "Signing failed: $($signature.Status) $($signature.StatusMessage)" }
        $final = Get-Sha256 $asset
        Write-Host "Signed by $($certificate.Subject); signed file SHA-256: $final"
    } elseif ($Runtime -eq 'win-x64') {
        Write-Host "Not signed: no code-signing certificate configured (WZ_SIGN_THUMBPRINT)."
    }
    $lines = "$final  $assetName" + [char]10
    # A running macOS bundle can only hash its own program, so the checksum names that too.
    if ($mac) { $lines += "$(Get-Sha256 $published[0].Program)  WzSync.App" + [char]10 }
    $bytes = [Text.Encoding]::ASCII.GetBytes($lines)
    $stream = [IO.File]::Open("$asset.sha256", [IO.FileMode]::CreateNew)
    try { $stream.Write($bytes, 0, $bytes.Length) }
    finally { $stream.Dispose() }
    if ($env:GITHUB_OUTPUT) {
        [IO.File]::AppendAllText($env:GITHUB_OUTPUT, "sha256=$final" + [char]10)
    }
}
finally {
    $resolved = (Resolve-Path -LiteralPath $work.FullName).Path
    if ($resolved -ceq $work.FullName -and (Split-Path -Parent $resolved) -ceq $work.Parent.FullName -and
        (Split-Path -Leaf $resolved).StartsWith('wz-sync-build-', [StringComparison]::Ordinal)) {
        try { Remove-Item -LiteralPath $resolved -Recurse -Force }
        catch { Write-Warning "Could not remove the temporary build folder $resolved ($($_.Exception.Message)); the launcher is built." }
    }
}
