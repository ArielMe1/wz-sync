<#
.SYNOPSIS
Stages a pack release in one command: validate the bundle, create the draft, push the tag, wait for the exe.

.DESCRIPTION
Takes the output folder of the pack builder run with --manifest (manifest-lite.json, its .sha256 file and
sync-assets/<version>/; a manifest-full.json there is ignored), and:

  1. reads the release tag from the Lite manifest (one modpack: releases ship Lite only),
  2. checks that the tag and release don't exist yet and that the launcher commit is on GitHub,
  3. copies the bundle into a flat folder and runs the unchanged offline validator (tools/WzSync.Release),
  4. creates a GitHub draft with exactly those files,
  5. pushes the tag, which starts the release workflow that attaches WzSync.App.exe and its checksum,
  6. waits for the workflow and prints the draft's final asset list.

It never publishes. Review the draft, run the apply/restore smoke checks, then publish it on GitHub.
Run it with -DryRun first: that does steps 1-3 and prints the commands it would run.

.EXAMPLE
./tools/release/New-PackRelease.ps1 -BuilderOutput D:\pack\dist -DryRun
./tools/release/New-PackRelease.ps1 -BuilderOutput D:\pack\dist
#>
param(
    [Parameter(Mandatory)] [string] $BuilderOutput,
    [string] $Tag = '',
    [string] $Commit = 'HEAD',
    [string] $Repository = 'Flinterino/wz-sync',
    [string] $Title = '',
    # Release notes for players (Markdown file); a short technical line is used when empty.
    [string] $NotesFile = '',
    [switch] $DryRun
)

$ErrorActionPreference = 'Stop'
# One modpack (owner, 29.11.2026): only the Lite manifest ships; a Full one in the builder output is left behind.
$manifests = 'manifest-lite.json', 'manifest-lite.json.sha256'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path

function Invoke-Native([string] $File, [string[]] $Arguments) {
    $ErrorActionPreference = 'Continue'
    $output = & $File @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "$File $($Arguments[0]) failed (exit $LASTEXITCODE): $($output -join ' ')" }
    $output
}

function Test-GitHub([string] $Endpoint) {
    $ErrorActionPreference = 'Continue'
    & gh api $Endpoint --silent 2>$null
    $LASTEXITCODE -eq 0
}

# 1. Tag from the manifests.
$source = (Resolve-Path -LiteralPath $BuilderOutput).Path
foreach ($name in $manifests) {
    if (-not (Test-Path -LiteralPath (Join-Path $source $name) -PathType Leaf)) { throw "The builder output is missing $name." }
}
$versions = @('lite' | ForEach-Object {
    (Get-Content -LiteralPath (Join-Path $source "manifest-$_.json") -Raw -Encoding UTF8 | ConvertFrom-Json).version
})
if (-not $Tag) { $Tag = $versions[0] }
if ($Tag -cne $versions[0]) { throw "The tag $Tag doesn't match the manifest version $($versions[0])." }
if ($Tag -notmatch '\A[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z' -or $Tag.EndsWith('.')) { throw "Invalid release tag $Tag." }
if (-not $Title) { $Title = "Wars & Zombies Sync - $Tag" }

# 2. Nothing may exist yet, and the launcher commit must already be on GitHub.
$sha = (Invoke-Native git @('-C', $root, 'rev-parse', '--verify', "$Commit^{commit}")).Trim()
$problems = @()
if (Test-GitHub "repos/$Repository/git/ref/tags/$Tag") { $problems += "Tag $Tag already exists in $Repository." }
if (Test-GitHub "repos/$Repository/releases/tags/$Tag") { $problems += "A published release $Tag already exists." }
$drafts = Invoke-Native gh @('api', "repos/$Repository/releases", '--paginate', '--jq', '.[] | select(.draft) | .tag_name')
if (@($drafts) -ccontains $Tag) { $problems += "A draft for $Tag already exists." }
if (-not (Test-GitHub "repos/$Repository/commits/$sha")) { $problems += "Commit $sha is not on GitHub in $Repository. Push it first." }

# 3. Flat bundle + offline validator.
$assets = Join-Path $source "sync-assets/$Tag"
if (-not (Test-Path -LiteralPath $assets -PathType Container)) { throw "The builder output has no sync-assets/$Tag folder." }
$stage = Join-Path ([IO.Path]::GetTempPath()) ("wz-pack-release-" + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
try {
    foreach ($name in $manifests) { Copy-Item -LiteralPath (Join-Path $source $name) -Destination $stage }
    foreach ($item in Get-ChildItem -LiteralPath $assets -Force) {
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "sync-assets/$Tag must hold only regular files ($($item.Name))."
        }
        Copy-Item -LiteralPath $item.FullName -Destination $stage
    }
    $validator = Invoke-Native dotnet @('run', '--project', (Join-Path $root 'tools/WzSync.Release'), '--configuration', 'Release', '--', $stage, $Tag)
    Write-Host ($validator | Select-Object -Last 1)
    $files = @(Get-ChildItem -LiteralPath $stage | Sort-Object Name)

    $tagArgs = @('-C', $root, 'push', "https://github.com/$Repository.git", "$($sha):refs/tags/$Tag")
    Write-Host ""
    Write-Host "Release $Tag in $Repository from launcher commit $sha ($($files.Count) files):"
    $files | ForEach-Object { Write-Host ("  {0}  {1:N0} bytes" -f $_.Name, $_.Length) }

    if ($DryRun) {
        foreach ($problem in $problems) { Write-Warning $problem }
        Write-Host ""
        Write-Host "Dry run. A real run would:"
        Write-Host "  gh release create $Tag --repo $Repository --draft --target $sha --title `"$Title`" <the files above>"
        Write-Host "  git $($tagArgs -join ' ')"
        Write-Host "  gh run watch <the release.yml run for $Tag>"
        return
    }
    if ($problems) { throw ($problems -join ' ') }

    # 4. Draft with exactly the validated files.
    $notes = "Pack release $Tag. Launcher commit $sha. Draft staged by tools/release/New-PackRelease.ps1."
    # Start the draft with the manifests and upload the rest in batches: a whole pack is hundreds of files and Windows
    # command lines are limited. The draft stays unpublished until every file is there.
    $manifestFiles = @($files | Where-Object { $_.Name -like 'manifest-*' })
    $otherFiles = @($files | Where-Object { $_.Name -notlike 'manifest-*' })
    $notesArgs = if ($NotesFile) { @('--notes-file', (Resolve-Path -LiteralPath $NotesFile).Path) } else { @('--notes', $notes) }
    Invoke-Native gh (@('release', 'create', $Tag, '--repo', $Repository, '--draft', '--target', $sha,
        '--title', $Title) + $notesArgs + @($manifestFiles | ForEach-Object FullName)) | Out-Null
    for ($i = 0; $i -lt $otherFiles.Count; $i += 50) {
        Invoke-Native gh (@('release', 'upload', $Tag, '--repo', $Repository) +
            @($otherFiles[$i..([Math]::Min($i + 49, $otherFiles.Count - 1))] | ForEach-Object FullName)) | Out-Null
    }
    Write-Host "Draft $Tag created with $($files.Count) files."
}
finally {
    if ($stage.StartsWith([IO.Path]::GetTempPath()) -and (Split-Path -Leaf $stage).StartsWith('wz-pack-release-')) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}

# 5. Tag push starts the release workflow.
Invoke-Native git $tagArgs | Out-Null
Write-Host "Pushed tag $Tag -> $sha. Waiting for the release workflow..."

# 6. Wait for the workflow, then show the draft.
$run = $null
for ($i = 0; $i -lt 24 -and -not $run; $i++) {
    Start-Sleep -Seconds 5
    $run = (Invoke-Native gh @('run', 'list', '--repo', $Repository, '--workflow', 'release.yml', '--branch', $Tag,
        '--limit', '1', '--json', 'databaseId', '--jq', '.[0].databaseId')) | Select-Object -First 1
}
if (-not $run) { throw "No release workflow run appeared for $Tag. Check Actions in $Repository." }
& gh run watch $run --repo $Repository --exit-status
# What counts is the attach-draft job: the macOS job may not get a GitHub Mac runner, and the release goes out without it.
$jobs = ((Invoke-Native gh @('run', 'view', $run, '--repo', $Repository, '--json', 'jobs')) -join "`n" | ConvertFrom-Json).jobs
$ok = @($jobs | Where-Object { $_.name -eq 'attach-draft' -and $_.conclusion -eq 'success' }).Count -eq 1
if ($ok -and @($jobs | Where-Object { $_.name -eq 'build-macos' -and $_.conclusion -eq 'success' }).Count -ne 1) {
    Write-Warning "No Mac launcher in ${Tag}: the macOS build didn't run or failed (GitHub's Mac runners may all have been busy). Windows and Linux are attached; Mac players keep their launcher until the next release."
}
Write-Host ""
Write-Host "Draft assets now:"
# Format here, not in --jq: Windows PowerShell 5.1 splits arguments that hold double quotes.
$draft = (Invoke-Native gh @('release', 'view', $Tag, '--repo', $Repository, '--json', 'assets')) -join "`n" | ConvertFrom-Json
$draft.assets | ForEach-Object { Write-Host ("  {0}  {1:N0} bytes" -f $_.name, $_.size) }
if (-not $ok) { throw "The release workflow failed. The draft stays unpublished. See: gh run view $run --repo $Repository" }
Write-Host ""
Write-Host "Done. The draft is NOT published. Run the apply/restore smoke checks, then publish $Tag on GitHub." -ForegroundColor Green
