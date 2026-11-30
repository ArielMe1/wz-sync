# Builds the launcher twice from a clean copy of HEAD and checks both builds are identical. Works in Windows
# PowerShell 5.1 and PowerShell 7. -Channel test makes a TEST build (WzSync.App-TEST.exe, updates from the fork).
# -SignThumbprint (or the WZ_SIGN_THUMBPRINT variable) signs the exe with that code-signing certificate from the
# current user's certificate store after the builds are compared; the checksum is of the signed file.
param(
    [Parameter(Mandatory)]
    [string] $OutputDirectory,
    [ValidateSet('', 'test')] [string] $Channel = '',
    [string] $SignThumbprint = $env:WZ_SIGN_THUMBPRINT,
    [string] $TimestampServer = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

if ($PSVersionTable.PSEdition -eq 'Core' -and -not $IsWindows) { throw 'The WPF release build requires Windows.' }
$assetName = if ($Channel -eq 'test') { 'WzSync.App-TEST.exe' } else { 'WzSync.App.exe' }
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
                'publish', 'src/WzSync.App/WzSync.App.csproj', '--configuration', 'Release', '--runtime', 'win-x64',
                '--self-contained', 'true', '--output', $output, '-p:PublishSingleFile=true',
                '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:PublishReadyToRun=false',
                '-p:DebugType=None', '-p:DebugSymbols=false', '-p:ContinuousIntegrationBuild=true',
                # No build servers that outlive the build: they would keep files in the work folder locked.
                '-nodeReuse:false', '-p:UseSharedCompilation=false',
                "-p:SourceRevisionId=$launcherId", "-p:PathMap=$source=/_/"
            )
            if ($Channel) { $publishArgs += "-p:WzChannel=$Channel" }
            & dotnet @publishArgs | Out-Host

            $files = @(Get-ChildItem -LiteralPath $output -Force)
            if ($files.Count -ne 1 -or $files[0].PSIsContainer -or $files[0].Name -cne 'WzSync.App.exe' -or
                ($files[0].Attributes -band [IO.FileAttributes]::ReparsePoint) -or $files[0].Length -le 0) {
                throw 'Publish must produce a single WzSync.App.exe.'
            }
            $files[0]
        }
        finally { Pop-Location }
    }

    $first = (Get-FileHash -LiteralPath $published[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $second = (Get-FileHash -LiteralPath $published[1].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($first -cne $second -or $published[0].Length -ne $published[1].Length) {
        throw "The two clean publishes differ: $first vs $second."
    }

    if (Test-Path -LiteralPath $destination) { throw 'The launcher output directory already exists.' }
    [void][IO.Directory]::CreateDirectory($destination)
    $exe = Join-Path $destination $assetName
    [IO.File]::Copy($published[0].FullName, $exe, $false)
    Write-Host "Reproducible Windows x64 launcher at $commit, launcher source $launcherId ($($published[0].Length) bytes): $first"

    $final = $first
    if ($SignThumbprint) {
        $certificate = Get-ChildItem -LiteralPath Cert:\CurrentUser\My -CodeSigningCert |
            Where-Object Thumbprint -eq $SignThumbprint.Replace(' ', '').ToUpperInvariant() | Select-Object -First 1
        if (-not $certificate) { throw "No code-signing certificate $SignThumbprint in Cert:\CurrentUser\My." }
        $signature = Set-AuthenticodeSignature -LiteralPath $exe -Certificate $certificate -HashAlgorithm SHA256 `
            -TimestampServer $TimestampServer -IncludeChain NotRoot
        if ($signature.Status -ne 'Valid') { throw "Signing failed: $($signature.Status) $($signature.StatusMessage)" }
        $final = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
        Write-Host "Signed by $($certificate.Subject); signed file SHA-256: $final"
    } else {
        Write-Host "Not signed: no code-signing certificate configured (WZ_SIGN_THUMBPRINT)."
    }
    $bytes = [Text.Encoding]::ASCII.GetBytes("$final  $assetName" + [char]10)
    $stream = [IO.File]::Open("$exe.sha256", [IO.FileMode]::CreateNew)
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
