<#
.SYNOPSIS
Releases the Wars & Zombies Lite pack and the launcher to GitHub in one command.

.DESCRIPTION
Lite is the only pack (owner, 28.11.2026). Two modes:

  -Test     The owner's test channel: one release on the fork ArielMe1/wz-sync with the TEST launcher
            (WzSync.App-TEST.exe) AND the whole pack. TEST launchers read both from the fork, so this tests
            launcher self-update, installing, and pack updates without touching players.
  default   The official release on Flinterino/wz-sync: the release workflow builds and attaches WzSync.App.exe.

Steps:
  1. gets the ProjectPrime pack repo (a cached clone, updated each run) unless -PackRepo is given,
  2. builds the Lite CurseForge zip from pack/pack.lock.tsv with the pack repo's tools/wz_zips.ps1 (not uploaded),
  3. looks every jar up on Modrinth by its exact SHA-1, so mods CurseForge blocks for other launchers come from the
     same file on Modrinth's CDN,
  4. runs tools/build_pack.py --manifest --single-pack: the manifests list the whole pack (managed mods/),
     so the launcher can install from scratch,
  5. own_jars.py: the team's own jars (every jar with no public source) become release assets from the LITE
     instance, approved as exact path + SHA-256 pairs in tools/WzSync.Release/approved-jars.tsv (committed),
  6. stops if any file would still be a manual download,
  7. -Test: builds the TEST launcher twice (identical builds), signs it if a certificate is configured, validates,
     and publishes the release as the fork's latest. Official: validator, draft, tag, workflow, then -Publish.

.EXAMPLE
./tools/release/Publish-LitePack.ps1 -Test -Notes "New OPaC build" -DryRun
./tools/release/Publish-LitePack.ps1 -Test -Notes "New OPaC build"
./tools/release/Publish-LitePack.ps1 -Notes "Weekly pack update" -Publish
#>
param(
    [string] $PackRepo = '',
    [string] $Instance = (Join-Path $env:USERPROFILE 'curseforge\minecraft\Instances\Wars & Zombies ULTIMATE (FPS)'),
    # Extra CurseForge instances whose data and jars may be read when LITE lags pack.lock (read-only).
    # Lite is the only pack, so by default nothing is read from the Full (Template Server) instance.
    [string[]] $AlsoInstance = @(),
    [string] $Version = '',
    [string] $Notes = '',
    [string] $Commit = '',
    [string] $Python = '',
    [string] $SignThumbprint = $env:WZ_SIGN_THUMBPRINT,
    [switch] $Test,
    [switch] $DryRun,
    [switch] $Publish
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$Repository = if ($Test) { 'ArielMe1/wz-sync' } else { 'Flinterino/wz-sync' }
$remoteName = if ($Test) { 'origin' } else { 'upstream' }
function Step([string] $text) { Write-Host ""; Write-Host "== $text" -ForegroundColor Cyan }
function Invoke-Checked([string] $File, [string[]] $Arguments) {
    $ErrorActionPreference = 'Continue'
    & $File @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$([IO.Path]::GetFileName($File)) failed (exit $LASTEXITCODE)." }
}
# The .NET 10 SDK the launcher needs may be a per-user install.
$userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet10'
if (Test-Path -LiteralPath (Join-Path $userDotnet 'dotnet.exe')) { $env:DOTNET_ROOT = $userDotnet; $env:PATH = "$userDotnet;$env:PATH" }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

if (-not $PackRepo) {
    $cache = Join-Path $env:LOCALAPPDATA 'WzSync\release-cache\ClaudeCode'
    if (Test-Path -LiteralPath (Join-Path $cache '.git')) {
        Invoke-Checked 'git' @('-C', $cache, 'pull', '-q', '--ff-only', 'origin', 'projectprime')
    } else {
        Invoke-Checked 'git' @('clone', '-q', '--depth', '5', '--single-branch', '-b', 'projectprime', 'https://github.com/Flinterino/ClaudeCode.git', $cache)
    }
    $PackRepo = Join-Path $cache 'projectprime'
}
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
Write-Host "Pack repo: $PackRepo at $((& git -C $PackRepo rev-parse --short HEAD).Trim())"
Write-Host "Release repository: $Repository$(if ($Test) { ' (TEST channel)' })"

# Version: <date>-lite.<n> (official) or <date>-test.<n> (fork), the next free number today (drafts included).
if (-not $Version) {
    $prefix = (Get-Date -Format 'yyyy.MM.dd') + $(if ($Test) { '-test.' } else { '-lite.' })
    $taken = @(& gh api "repos/$Repository/releases" --paginate --jq '.[].tag_name') + @(& git -C $root ls-remote --tags "https://github.com/$Repository.git" | ForEach-Object { ($_ -split 'refs/tags/')[1] })
    $n = 1; while ($taken -contains "$prefix$n") { $n++ }
    $Version = "$prefix$n"
}
Write-Host "Release: $Version"

# An official release must match what the live server runs, or players who update can't join. Read-only checks:
# the pack pipeline's plan (any "Server" row = the server still has other jars) and the instance join check.
if (-not $Test) {
    Step 'Checking that the live server and the Lite instance match the pack'
    $problems = @()
    $ErrorActionPreference = 'Continue'
    $planOut = @(& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PackRepo 'tools\wz_pack.ps1') -Repo $PackRepo *>&1 | ForEach-Object { "$_" })
    $planExit = $LASTEXITCODE
    $check = Join-Path $env:USERPROFILE 'check_wz_instance.ps1'
    $checkOut = if (Test-Path -LiteralPath $check) { @(& powershell -NoProfile -ExecutionPolicy Bypass -File $check $Instance *>&1 | ForEach-Object { "$_" }) } else { @() }
    $checkExit = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($planExit -ne 0) { $problems += "wz_pack.ps1 (plan) failed: $(($planOut | Select-Object -Last 3) -join ' ')" }
    $problems += @($planOut | Where-Object { $_ -match '^Server\s+\S' } | ForEach-Object { "server differs: $($_.Trim())" })
    $problems += @($planOut | Where-Object { $_ -cmatch 'DUPLICATE in' } | ForEach-Object { $_.Trim() })
    if (-not (Test-Path -LiteralPath $check)) { $problems += "$check is missing, so the instance can't be checked against the server." }
    # -cmatch: the all-clear line "OK: no mismatched or duplicate jars." must not count as a problem (29.11 false stop)
    elseif ($checkExit -ne 0 -or ($checkOut -cmatch 'MISMATCH|DUPLICATE')) {
        $problems += @($checkOut | Where-Object { $_ -cmatch 'MISMATCH|DUPLICATE' } | ForEach-Object { "instance: $($_.Trim())" })
        if (-not ($checkOut -cmatch 'MISMATCH|DUPLICATE')) { $problems += "check_wz_instance.ps1 failed: $(($checkOut | Select-Object -Last 2) -join ' ')" }
    }
    if ($problems) {
        Write-Host "The server or the Lite instance doesn't match the pack yet:" -ForegroundColor Yellow
        $problems | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
        Write-Host "Sync first: in D:\Github PR\ClaudeCode\projectprime run tools\wz_pack.ps1 -Apply -Log ""...""; the server then needs a restart"
        Write-Host "(only with the owner's OK and no players online). Then RELEASE again."
        if (-not $DryRun) { exit 1 }
        Write-Warning 'Dry run: continuing so you can see the release, but a real RELEASE stops here.'
    } else { Write-Host 'Server, Lite instance and pack match.' -ForegroundColor Green }
}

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
# Resource packs, shaderpacks and datapacks ship too; Modrinth may have them.
foreach ($folder in 'resourcepacks', 'shaderpacks', 'datapacks') {
    $path = Join-Path $Instance $folder
    if (Test-Path -LiteralPath $path) {
        foreach ($file in Get-ChildItem -LiteralPath $path -Recurse -File) { [void]$hashes.Add((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA1).Hash.ToLower()) }
    }
}
$body = @{ hashes = @($hashes); algorithm = 'sha1' } | ConvertTo-Json -Compress
$found = Invoke-RestMethod -Method Post -Uri 'https://api.modrinth.com/v2/version_files' -Body $body -ContentType 'application/json' `
    -Headers @{ 'User-Agent' = 'wz-sync-release/1.0' }
$versions = @($found.PSObject.Properties | ForEach-Object { $_.Value })
$modrinth = Join-Path $work 'modrinth.json'
[IO.File]::WriteAllText($modrinth, (ConvertTo-Json -InputObject $versions -Depth 10), (New-Object Text.UTF8Encoding($false)))
Write-Host "$($versions.Count) of $($hashes.Count) jars are on Modrinth (used only where CurseForge can't serve them)."

Step 'Building the release bundle: one modpack, every jar in the instance'
# Owner, 29.11.2026: one modpack, and everything in the instance ships, whatever pack.lock's columns say.
$packZip = Join-Path $work 'instance-pack.zip'
Invoke-Checked $Python @('-I', (Join-Path $PSScriptRoot 'instance_zip.py'), $zip, '--mods', (Join-Path $Instance 'mods'), '--output', $packZip)
$dist = Join-Path $work 'dist'
$builder = @('-I', 'tools\build_pack.py', $packZip, '--version', $Version, '--manifest', '--single-pack',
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
# One modpack (owner, 29.11.2026: "we are only using the lite modpack"): the builder still writes a Full manifest; it never ships.
foreach ($name in 'manifest-full.json', 'manifest-full.json.sha256') {
    $path = Join-Path $dist $name
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
}

Step 'Hosting the team''s own jars on the release'
$approvedList = Join-Path $root 'tools\WzSync.Release\approved-jars.tsv'
$ownArgs = @('-I', (Join-Path $PSScriptRoot 'own_jars.py'), $dist, '--version', $Version, '--repository', $Repository,
    '--mods', (Join-Path $Instance 'mods'), '--approved', $approvedList, '--approve', '--modrinth-metadata', $modrinth,
    '--metadata', (Join-Path $Instance 'minecraftinstance.json'))
# A dry run approves new own jars only for its own validation and puts the list back exactly as it was afterwards.
$approvedBefore = [IO.File]::ReadAllBytes($approvedList)
function Undo-DryRunApprovals { if ($DryRun) { [IO.File]::WriteAllBytes($approvedList, $approvedBefore) } }
$ownReport = & $Python @ownArgs
if ($LASTEXITCODE -ne 0) { Undo-DryRunApprovals; throw "own_jars.py failed: $ownReport" }
$own = $ownReport | Select-Object -Last 1 | ConvertFrom-Json
Write-Host "$($own.own_jars) own jar(s) hosted on the release."
if ($own.from_curseforge) { Write-Host "From CurseForge by exact bytes (renamed on disk): $($own.from_curseforge -join ', ')" }
if ($own.from_modrinth) { Write-Host "From Modrinth by exact bytes: $($own.from_modrinth -join ', ')" }
if ($own.newly_approved) {
    Write-Host "Approved as your own jars (exact path + SHA-256): $($own.newly_approved -join ', ')" -ForegroundColor Yellow
    if (-not $DryRun) {
        Invoke-Checked 'git' @('-C', $root, 'add', '--', $approvedList)
        Invoke-Checked 'git' @('-C', $root, 'commit', '-q', '-m', "Approve own jars for $Version", '--', $approvedList)
    }
}

Step 'Shipping every file of the CurseForge export (owner: "I want these releases to match!")'
# Same file set as the player zips (wz_zips.ps1): config, kubejs, datapacks, resourcepacks, shaderpacks and the runtime
# programs, minus backups and two runtime caches. Never options.txt: players keep their own settings, and new players get
# the owner's from config/defaultoptions/ (the DefaultOptions mod).
$filesArgs = @('-I', (Join-Path $PSScriptRoot 'pack_files.py'), $dist, '--version', $Version, '--repository', $Repository,
    '--instance', $Instance, '--repo-overrides', (Join-Path $PackRepo 'pack-overrides'),
    '--pinned', (Join-Path $root 'src\WzSync.Core\pinned-files.tsv'), '--approved', $approvedList, '--approve',
    '--metadata', (Join-Path $Instance 'minecraftinstance.json'), '--modrinth-metadata', $modrinth)
$filesReport = & $Python @filesArgs
if ($LASTEXITCODE -ne 0) { Undo-DryRunApprovals; throw "pack_files.py failed: $filesReport" }
$packFiles = $filesReport | Select-Object -Last 1 | ConvertFrom-Json
Write-Host "$($packFiles.files) pack files ($(($packFiles.per_folder.PSObject.Properties | ForEach-Object { "$($_.Name) $($_.Value)" }) -join ', ')); $($packFiles.hosted_assets) hosted on the release."
if ($packFiles.newly_approved) {
    Write-Host "Approved as your own packs (exact path + SHA-256): $($packFiles.newly_approved -join ', ')" -ForegroundColor Yellow
    if (-not $DryRun) {
        Invoke-Checked 'git' @('-C', $root, 'add', '--', $approvedList)
        Invoke-Checked 'git' @('-C', $root, 'commit', '-q', '-m', "Approve own packs for $Version", '--', $approvedList)
    }
}
if ($packFiles.refused_by_launcher_policy) {
    Write-Warning "In the player zip but refused by the launcher (private files or unpinned programs): $($packFiles.refused_by_launcher_policy -join ', ')"
}

$lite = Get-Content -LiteralPath (Join-Path $dist 'manifest-lite.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$bySource = $lite.files | Group-Object source | ForEach-Object { "$($_.Name) $($_.Count)" }
Write-Host "manifest-lite.json: $($lite.files.Count) files ($($bySource -join ', ')), whole pack: $($lite.managed -contains 'mods/')"
$manual = @($lite.files | Where-Object availability -eq 'manual')
if ($manual) {
    Undo-DryRunApprovals
    Write-Host ""
    Write-Host "Stopped: $($manual.Count) file(s) have no permitted download source, so players couldn't install the pack:" -ForegroundColor Yellow
    $manual | ForEach-Object { Write-Host ("  {0}  ({1})" -f $_.path, $_.reason) }
    Write-Host "These are third-party mods CurseForge blocks for other launchers and Modrinth doesn't have. Install them through"
    Write-Host "the CurseForge app, swap them for a Modrinth build, or remove them from the pack, then run again."
    Write-Host "Bundle kept for inspection: $dist"
    exit 1
}

# The launcher in the release is the one at HEAD of this repo: what was tested is what ships.
if (-not $Commit) { $Commit = (& git -C $root rev-parse HEAD).Trim() }
$dirty = & git -C $root status --porcelain -- src tools
if ($dirty) { Write-Warning "Uncommitted launcher changes are NOT in this release (it builds commit $Commit)." }

if ($Test) {
    Step 'Building the TEST launcher (two identical builds)'
    $launcher = Join-Path $work 'launcher'
    $build = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'Build-Launcher.ps1'),
        '-OutputDirectory', $launcher, '-Channel', 'test')
    if ($SignThumbprint) { $build += @('-SignThumbprint', $SignThumbprint) }
    if ((& git -C $root rev-parse HEAD).Trim() -ne $Commit) { throw 'Build-Launcher builds HEAD; check out the commit you want first.' }
    Invoke-Checked 'powershell' $build
    # The Linux TEST launcher too (cross-built here). A macOS bundle needs a Mac to build (codesign), so TEST releases
    # have no Mac launcher; official releases get theirs from the release workflow.
    $linuxLauncher = Join-Path $work 'launcher-linux'
    Invoke-Checked 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'Build-Launcher.ps1'),
        '-OutputDirectory', $linuxLauncher, '-Channel', 'test', '-Runtime', 'linux-x64')

    Step 'Validating the release'
    $stage = Join-Path $work 'stage'
    New-Item -ItemType Directory $stage | Out-Null
    Copy-Item -LiteralPath (Join-Path $dist 'manifest-lite.json'), (Join-Path $dist 'manifest-lite.json.sha256') -Destination $stage
    Get-ChildItem -LiteralPath (Join-Path $dist "sync-assets\$Version") -File | Copy-Item -Destination $stage
    Invoke-Checked 'dotnet' @('run', '--project', (Join-Path $root 'tools\WzSync.Release'), '--configuration', 'Release', '--',
        $stage, $Version, '--repository', $Repository)
    $files = @(Get-ChildItem -LiteralPath $stage -File) + @(Get-ChildItem -LiteralPath $launcher, $linuxLauncher -File)
    $size = ($files | Measure-Object Length -Sum).Sum
    Write-Host ("{0} files, {1:N0} MB to upload" -f $files.Count, ($size / 1MB))
    if ($DryRun) { Undo-DryRunApprovals; Write-Host ""; Write-Host "Dry run finished. Nothing was uploaded." -ForegroundColor Green; exit 0 }

    Step "Publishing $Version on $Repository"
    Invoke-Checked 'git' @('-C', $root, 'push', '-q', $remoteName, "$($Commit):refs/heads/$((& git -C $root rev-parse --abbrev-ref HEAD).Trim())")
    if (-not $Notes) { $Notes = "TEST release $Version." }
    $notesText = "$Notes`n`nTEST channel: WzSync.App-TEST.exe (Windows), WzSync.App-TEST-linux-x64 (Linux) and the whole Lite pack. Launcher commit $Commit. Built by tools/release/Publish-LitePack.ps1 -Test."
    # Hundreds of files: start a draft with the manifests, upload the rest in batches (Windows command lines are limited),
    # then publish, so no launcher ever sees a half-uploaded release.
    $manifestFiles = @($files | Where-Object { $_.Name -like 'manifest-*' })
    $otherFiles = @($files | Where-Object { $_.Name -notlike 'manifest-*' })
    Invoke-Checked 'gh' (@('release', 'create', $Version, '--repo', $Repository, '--target', $Commit, '--title', "TEST $Version",
        '--notes', $notesText, '--draft') + @($manifestFiles | ForEach-Object FullName))
    for ($i = 0; $i -lt $otherFiles.Count; $i += 50) {
        Invoke-Checked 'gh' (@('release', 'upload', $Version, '--repo', $Repository) + @($otherFiles[$i..([Math]::Min($i + 49, $otherFiles.Count - 1))] | ForEach-Object FullName))
        Write-Host ("  uploaded {0} of {1}" -f ([Math]::Min($i + 50, $otherFiles.Count)), $otherFiles.Count)
    }
    Invoke-Checked 'gh' @('release', 'edit', $Version, '--repo', $Repository, '--draft=false', '--latest')

    Step 'Checking the latest links'
    foreach ($asset in 'manifest-lite.json', 'WzSync.App-TEST.exe.sha256', 'WzSync.App-TEST-linux-x64.sha256') {
        $request = [Net.HttpWebRequest]::Create("https://github.com/$Repository/releases/latest/download/$asset")
        $request.AllowAutoRedirect = $false; $request.Method = 'HEAD'
        $response = $request.GetResponse(); $location = $response.Headers['Location']; $response.Close()
        if ($location -notlike "*/releases/download/$Version/$asset") { throw "latest/$asset points to $location, not $Version." }
        Write-Host "  latest/$asset -> $Version"
    }
    Write-Host ""
    Write-Host "Published TEST $Version. TEST launchers offer the launcher update and the pack update the next time they check." -ForegroundColor Green
    exit 0
}

Step 'Validating and staging the release'
if (-not $DryRun) { Invoke-Checked 'git' @('-C', $root, 'push', '-q', $remoteName, "$($Commit):refs/heads/ariel/launcher-work") }
# What players read on the release page: the owner's notes, how to get the update, and the one-time switch for players
# still on the old CurseForge-profile launcher (it can't read a whole-pack release).
$notesFile = Join-Path $work 'release-notes.md'
$releaseNotes = @"
$(if ($Notes) { $Notes } else { "Pack update $Version." })

**Already using Wars & Zombies Sync?** Open it. It finds this update by itself (or press **Check now**), then press **Review changes** and **Approve & update**.

**Still on the old launcher?** That's the window that says "Get your pack ready" and lists CurseForge profiles. It can't install this release. Download **WzSync.App.exe** below once, put it in a folder you can write to (Downloads or Desktop) and open it. It installs the whole pack in its own folder and keeps itself and the pack up to date from now on. Prefer CurseForge? The /client_pack zip has the same files.

**On a Mac or Linux?** Download **WzSync.App-macos-arm64.zip** (Apple silicon Macs), **WzSync.App-macos-x64.zip** (Intel Macs) or **WzSync.App-linux-x64** below, once. Mac: unzip, move the app to Applications, then right-click it and choose **Open** the first time. Linux: ``chmod +x WzSync.App-linux-x64`` and run it. The official Minecraft Launcher must be installed. [Details](https://github.com/Flinterino/wz-sync#download-and-verify)

Pack release ${Version}: $($lite.files.Count) files, the same as the CurseForge pack. Launcher commit $Commit.
"@
[IO.File]::WriteAllText($notesFile, $releaseNotes, (New-Object Text.UTF8Encoding($false)))
$stage = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'New-PackRelease.ps1'),
    '-BuilderOutput', $dist, '-Tag', $Version, '-Commit', $Commit, '-Repository', $Repository, '-NotesFile', $notesFile)
if ($Notes) { $stage += @('-Title', "Wars & Zombies - $Version - $Notes") }
if ($DryRun) { $stage += '-DryRun' }
try { Invoke-Checked 'powershell' $stage } finally { Undo-DryRunApprovals }
if ($DryRun) {
    Write-Host ""; Write-Host "Release notes players would read:" -ForegroundColor Cyan; Write-Host $releaseNotes
    Write-Host "A real run with -Publish also uploads the /client_pack zips (wz_zips.ps1 -Upload) and logs it in ProjectPrime docs/LOG.md."
    Write-Host "Dry run finished. Nothing was uploaded." -ForegroundColor Green; exit 0
}

if ($Publish) {
    Step 'Publishing'
    Invoke-Checked 'gh' @('release', 'edit', $Version, '--repo', $Repository, '--draft=false', '--latest')
    foreach ($asset in 'manifest-lite.json', 'WzSync.App.exe.sha256') {
        $request = [Net.HttpWebRequest]::Create("https://github.com/$Repository/releases/latest/download/$asset")
        $request.AllowAutoRedirect = $false; $request.Method = 'HEAD'
        $response = $request.GetResponse(); $location = $response.Headers['Location']; $response.Close()
        if ($location -notlike "*/releases/download/$Version/$asset") { throw "latest/$asset points to $location, not $Version." }
        Write-Host "  latest/$asset -> $Version"
    }
    Write-Host "Published $Version. Launchers pick it up the next time they check. To pull it back: gh release edit $Version --repo $Repository --draft=true" -ForegroundColor Green

    Step 'Uploading the same pack as /client_pack zips (wz_zips.ps1 -Upload; old zips move to /mods_old_<date>/)'
    # The release is already public here, so it gets logged whatever happens to the zips.
    $zipError = $null
    try { Invoke-Checked 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PackRepo 'tools\wz_zips.ps1'), '-Repo', $PackRepo, '-Upload') }
    catch { $zipError = $_.Exception.Message; Write-Host "Zip upload FAILED: $zipError. /client_pack keeps the previous zips; logging the release anyway." -ForegroundColor Red }
    $zipsDone = if ($zipError) { "/client_pack zips NOT updated (upload failed: $zipError); they still hold the previous pack" } else { '/client_pack zips updated with the same files' }
    $zipsResult = if ($zipError) { 'ZIP UPLOAD FAILED, rerun tools\wz_zips.ps1 -Upload' } else { 'zips uploaded and SHA1-checked' }

    Step 'Logging it in ProjectPrime docs/LOG.md'
    $clone = (& git -C $PackRepo rev-parse --show-toplevel).Trim()
    Invoke-Checked 'git' @('-C', $clone, 'pull', '-q', '--ff-only', 'origin', 'projectprime')
    $line = "- {0} - ArielMe_: pack release {1} published (owner said RELEASE: {2}). Launcher WzSync.App.exe + the whole pack ({3} files, same as the CurseForge pack): https://github.com/{4}/releases/tag/{1} . {5}. | Latest links resolve to {1}; {6}." -f `
        (Get-Date -Format 'dd.MM.yyyy'), $Version, $(if ($Notes) { $Notes } else { '-' }), $lite.files.Count, $Repository, $zipsDone, $zipsResult
    [IO.File]::AppendAllText((Join-Path $PackRepo 'docs\LOG.md'), $line + "`n", (New-Object Text.UTF8Encoding($false)))
    Invoke-Checked 'git' @('-C', $clone, 'add', '--', 'projectprime/docs/LOG.md')
    Invoke-Checked 'git' @('-C', $clone, '-c', 'user.name=ArielMe1', 'commit', '-q', '-m', "LOG: pack release $Version (ArielMe_)", '--', 'projectprime/docs/LOG.md')
    Invoke-Checked 'git' @('-C', $clone, 'push', '-q', 'origin', 'HEAD:projectprime')
    $logged = (& git -C $clone rev-parse --short HEAD).Trim()
    Write-Host "Logged: https://github.com/Flinterino/ClaudeCode/commit/$logged" -ForegroundColor Green
    if ($zipError) { throw "Published $Version and logged it, but the /client_pack zip upload failed: $zipError. Rerun tools\wz_zips.ps1 -Upload." }
} else {
    Write-Host "Draft $Version is ready. Publish it with: gh release edit $Version --repo $Repository --draft=false --latest" -ForegroundColor Green
}
