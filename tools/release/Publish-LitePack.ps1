<#
.SYNOPSIS
Releases the latest Wars & Zombies Lite pack to the launcher in one command.

.DESCRIPTION
Lite is the only pack (owner, 28.11.2026). This chains the steps a release needs:

  1. builds the Lite CurseForge zip from pack/pack.lock.tsv with the ProjectPrime repo's tools/wz_zips.ps1 (not uploaded),
  2. looks every jar up on Modrinth by its exact SHA-1, so mods that CurseForge blocks for other launchers
     come from the same file on Modrinth's CDN,
  3. runs tools/build_pack.py --manifest --single-pack: both manifests list the whole pack (managed mods/),
     so the launcher can install from scratch,
  4. stops if any file would still be a manual download (players couldn't install it),
  5. hands the bundle to New-PackRelease.ps1: unchanged validator, draft, tag, release workflow attaches the launcher,
  6. with -Publish, publishes the draft as the latest release.

The launcher commit defaults to the one the current latest release was built from, so a pack release never
changes the launcher by accident. Run with -DryRun first.

.EXAMPLE
./tools/release/Publish-LitePack.ps1 -PackRepo D:\ClaudeCode\projectprime -DryRun
./tools/release/Publish-LitePack.ps1 -PackRepo D:\ClaudeCode\projectprime -Publish
#>
param(
    [Parameter(Mandatory)] [string] $PackRepo,
    [string] $Instance = (Join-Path $env:USERPROFILE 'curseforge\minecraft\Instances\Wars & Zombies ULTIMATE (FPS)'),
    # Extra CurseForge instances whose data and jars may be read when LITE lags pack.lock (read-only).
    [string[]] $AlsoInstance = @((Join-Path $env:USERPROFILE 'curseforge\minecraft\Instances\Template Server')),
    [string] $Version = '',
    [string] $Commit = '',
    [string] $Repository = 'Flinterino/wz-sync',
    [string] $Python = '',
    [switch] $DryRun,
    [switch] $Publish
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$PackRepo = (Resolve-Path -LiteralPath $PackRepo).Path
$Instance = (Resolve-Path -LiteralPath $Instance).Path
foreach ($need in 'tools\wz_zips.ps1', 'tools\build_pack.py', 'pack\pack.lock.tsv') {
    if (-not (Test-Path -LiteralPath (Join-Path $PackRepo $need))) { throw "$PackRepo is not the ProjectPrime folder (missing $need)." }
}
if (-not (Test-Path -LiteralPath (Join-Path $Instance 'minecraftinstance.json'))) { throw "$Instance is not a CurseForge instance." }
if (-not $Python) {
    $Python = @((Join-Path $env:LOCALAPPDATA 'Programs\Python\Python312\python.exe'), (Get-Command python -ErrorAction SilentlyContinue).Source) |
        Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if (-not $Python) { throw 'Python 3.11+ is needed for the pack builder. Install it, or pass -Python.' }
}
function Step([string] $text) { Write-Host ""; Write-Host "== $text" -ForegroundColor Cyan }
function Invoke-Checked([string] $File, [string[]] $Arguments) {
    $ErrorActionPreference = 'Continue'
    & $File @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$([IO.Path]::GetFileName($File)) failed (exit $LASTEXITCODE)." }
}

# Launcher commit: the one the latest published release was built from, unless given.
if (-not $Commit) {
    $latest = (& gh api "repos/$Repository/releases/latest" --jq .tag_name).Trim()
    $Commit = (& gh api "repos/$Repository/commits/$latest" --jq .sha).Trim()
    Write-Host "Launcher: commit $Commit from the latest release $latest"
}
# Version: <date>-lite.<n>, the next free number today (drafts included).
if (-not $Version) {
    $prefix = (Get-Date -Format 'yyyy.MM.dd') + '-lite.'
    $taken = @(& gh api "repos/$Repository/releases" --paginate --jq '.[].tag_name') + @(& git -C $root ls-remote --tags "https://github.com/$Repository.git" | ForEach-Object { ($_ -split 'refs/tags/')[1] })
    $n = 1; while ($taken -contains "$prefix$n") { $n++ }
    $Version = "$prefix$n"
}
Write-Host "Release: $Version"

$work = Join-Path ([IO.Path]::GetTempPath()) ("wz-lite-release-" + $Version)
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
New-Item -ItemType Directory $work | Out-Null

Step 'Building the Lite zip from pack.lock (not uploaded)'
Invoke-Checked 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PackRepo 'tools\wz_zips.ps1'), '-Repo', $PackRepo)
$zip = Join-Path $env:TEMP 'wz_zips\WZ_Ultimate_FPS.zip'
if (-not (Test-Path -LiteralPath $zip)) { throw "wz_zips.ps1 did not produce $zip." }

Step 'Looking up every jar on Modrinth by exact SHA-1'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$sha1 = [Security.Cryptography.SHA1]::Create()
$hashes = New-Object System.Collections.Generic.HashSet[string]
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($entry in $archive.Entries | Where-Object { $_.FullName -like 'overrides/mods/*.jar' }) {
        $stream = $entry.Open(); try { [void]$hashes.Add(([BitConverter]::ToString($sha1.ComputeHash($stream)) -replace '-').ToLower()) } finally { $stream.Dispose() }
    }
} finally { $archive.Dispose() }
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Instance 'mods') -Filter *.jar) {
    [void]$hashes.Add((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA1).Hash.ToLower())
}
$body = @{ hashes = @($hashes); algorithm = 'sha1' } | ConvertTo-Json -Compress
$found = Invoke-RestMethod -Method Post -Uri 'https://api.modrinth.com/v2/version_files' -Body $body -ContentType 'application/json' `
    -Headers @{ 'User-Agent' = 'wz-sync-release/1.0' }
$versions = @($found.PSObject.Properties | ForEach-Object { $_.Value })
$modrinth = Join-Path $work 'modrinth.json'
[IO.File]::WriteAllText($modrinth, (ConvertTo-Json -InputObject $versions -Depth 10), (New-Object Text.UTF8Encoding($false)))
Write-Host "$($versions.Count) of $($hashes.Count) jars are on Modrinth (used only where CurseForge can't serve them)."

Step 'Building the release bundle (single pack: Lite)'
# The lock is the truth; say so when the LITE instance doesn't have a Lite mod yet (the builder then reads it
# from another instance's verified CurseForge data).
$installed = @(Get-ChildItem -LiteralPath (Join-Path $Instance 'mods') -Filter *.jar | ForEach-Object Name)
$missing = @(Import-Csv (Join-Path $PackRepo 'pack\pack.lock.tsv') -Delimiter "`t" |
    Where-Object { $_.lite -eq 'yes' -and $_.file -and $installed -notcontains $_.file -and $_.modId -notmatch '^(distanthorizons|scalablelux|livinghorizon|alexscaves)$' } |
    ForEach-Object file)
if ($missing) { Write-Warning "Your LITE instance is missing $($missing.Count) Lite jar(s) from pack.lock: $($missing -join ', '). Run tools\sync_mods.ps1 on it before testing." }
$dist = Join-Path $work 'dist'
$builder = @('-I', 'tools\build_pack.py', $zip, '--version', $Version, '--manifest', '--single-pack',
    '--metadata', (Join-Path $Instance 'minecraftinstance.json'), '--modrinth-metadata', $modrinth,
    '--artifact-dir', (Join-Path $PackRepo 'mods-src'), '--artifact-dir', (Join-Path $Instance 'mods'), '--output', $dist)
foreach ($extra in $AlsoInstance) {
    if (Test-Path -LiteralPath (Join-Path $extra 'minecraftinstance.json')) {
        $builder += @('--metadata', (Join-Path $extra 'minecraftinstance.json'), '--artifact-dir', (Join-Path $extra 'mods'))
    }
}
Push-Location $PackRepo
try {
    Invoke-Checked $Python $builder | Out-File -LiteralPath (Join-Path $work 'build-report.json') -Encoding utf8
} catch {
    Get-Content -LiteralPath (Join-Path $work 'build-report.json') -TotalCount 3 | Write-Host -ForegroundColor Yellow
    throw
} finally { Pop-Location }

$lite = Get-Content -LiteralPath (Join-Path $dist 'manifest-lite.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$bySource = $lite.files | Group-Object source | ForEach-Object { "$($_.Name) $($_.Count)" }
Write-Host "manifest-lite.json: $($lite.files.Count) files ($($bySource -join ', ')), whole pack: $($lite.managed -contains 'mods/')"
$manual = @($lite.files | Where-Object availability -eq 'manual')
if ($manual) {
    Write-Host ""
    Write-Host "Stopped: $($manual.Count) file(s) have no permitted download source, so players couldn't install the pack:" -ForegroundColor Yellow
    $manual | ForEach-Object { Write-Host ("  {0}  ({1})" -f $_.path, $_.reason) }
    Write-Host "Give each one an official source (CurseForge with downloads allowed, Modrinth, or an approved own jar), or remove it from the pack, then run again."
    Write-Host "Bundle kept for inspection: $dist"
    exit 1
}

Step 'Validating and staging the release'
$stage = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'New-PackRelease.ps1'),
    '-BuilderOutput', $dist, '-Tag', $Version, '-Commit', $Commit, '-Repository', $Repository)
if ($DryRun) { $stage += '-DryRun' }
Invoke-Checked 'powershell' $stage
if ($DryRun) { Write-Host ""; Write-Host "Dry run finished. Nothing was uploaded." -ForegroundColor Green; exit 0 }

if ($Publish) {
    Step 'Publishing'
    Invoke-Checked 'gh' @('release', 'edit', $Version, '--repo', $Repository, '--draft=false', '--latest')
    Write-Host "Published $Version. Launchers pick it up the next time they open. To pull it back: gh release edit $Version --repo $Repository --draft=true" -ForegroundColor Green
} else {
    Write-Host "Draft $Version is ready. Publish it with: gh release edit $Version --repo $Repository --draft=false --latest" -ForegroundColor Green
}
