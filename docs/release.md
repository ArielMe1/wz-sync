# Prepare a launcher release

The tag workflow packages the launcher for Windows x64, Linux x64 and macOS (Apple silicon and Intel) and appends each one with its checksum to an existing draft in Flinterino/wz-sync. The owner or authorized release operator stages the approved inputs. Claude reviews the bundle, source and run before release publication is coordinated.

## Stage the approved draft input

1. There is one modpack (owner, 29.11.2026): releases ship the Lite pack only. Use the Lite output of the approved pack builder run with `--manifest`. Keep `manifest-lite.json`, its `.sha256` file, and the flat contents of `sync-assets/<version>/` together in one directory. The validator refuses a `manifest-full.json`. Verify distribution permission for every owned asset before staging. The owned-asset validator accepts managed configs and approved `mods/wz_*.jar` rows. Third-party files served by CurseForge or Modrinth are represented by manifest URLs only.
2. Validate the flat bundle with the pinned .NET 10 SDK. The planned tag must exactly equal the version inside the Lite manifest.

   ```powershell
   dotnet run --project tools/WzSync.Release --configuration Release -- 'PATH_TO_APPROVED_BUNDLE' 'TAG_FROM_MANIFEST'
   ```

3. In the public launcher repository, stage a draft for that exact version with both manifest/checksum pairs and only the validated owned files. Keep any test release as a draft marked pre-release. The tag workflow never publishes drafts.
4. Push a new tag pointing at the reviewed launcher commit. Leave the draft unpublished and its assets untouched until the tag run completes. GitHub's upload endpoint accepts a release ID and has no atomic draft-state condition. The job checks the exact draft immediately before each append. The workflow verifies the source commit, validates the already-staged draft and appends only `WzSync.App.exe` and `WzSync.App.exe.sha256`. If either already matches the build, it is preserved. A conflicting file stops the workflow.
5. Review the two new files and the complete draft asset list against the successful Actions run. Production publication and the first real-profile game check are separate from build verification.

## One command: stage, tag and wait

`tools/release/New-PackRelease.ps1` does steps 2–4 in one run. Point it at the pack builder's `--manifest` output folder, the one that holds the manifests and `sync-assets/<version>/`. It reads the tag from the Lite manifest and leaves any Full manifest behind.

Before it changes anything, it checks three things: the tag and release don't exist yet, the launcher commit is on GitHub, and the files pass the unchanged offline validator in a flat copy of the bundle. It then creates the draft with exactly those files and pushes the tag. Last, it waits for the release workflow and prints the draft's asset list. It never publishes.

```powershell
./tools/release/New-PackRelease.ps1 -BuilderOutput 'PATH_TO_BUILDER_OUTPUT' -DryRun
./tools/release/New-PackRelease.ps1 -BuilderOutput 'PATH_TO_BUILDER_OUTPUT'
```

`-DryRun` validates the bundle and prints the draft, tag and watch commands without running them. `-Commit` picks the launcher commit (default `HEAD`). The run needs `gh` signed in with write access to the repository. Step 5 stays manual: review the draft, run the apply and restore checks, then publish.

## The latest Lite pack in one command

Lite is the only pack. `tools/release/Publish-LitePack.ps1` releases the current `pack.lock.tsv` in one run. You need Python 3.11+, `gh` signed in, and a checkout of the ProjectPrime folder.

```powershell
./tools/release/Publish-LitePack.ps1 -PackRepo 'PATH\ClaudeCode\projectprime' -DryRun
./tools/release/Publish-LitePack.ps1 -PackRepo 'PATH\ClaudeCode\projectprime'            # draft only
./tools/release/Publish-LitePack.ps1 -PackRepo 'PATH\ClaudeCode\projectprime' -Publish   # draft, then latest
```

It runs these steps:

1. Builds the Lite zip from the lock with `tools\wz_zips.ps1`, without uploading it.
2. Looks up every jar on Modrinth by exact SHA-1.
3. Runs `build_pack.py --manifest --single-pack`, so the Lite manifest lists the whole pack and the launcher can install from scratch (the builder's Full manifest is dropped). Mods whose authors block other launchers on CurseForge come from the same file on Modrinth, and only when the hash and size match exactly.
4. **Stops if any file would still be a manual download,** listing each one.
5. Hands the bundle to `New-PackRelease.ps1`. That runs the unchanged validator, creates the draft and pushes the tag, and the release workflow attaches the launcher.

The version defaults to `<date>-lite.<n>`. The launcher commit defaults to the one the current latest release was built from, so a pack release never changes the launcher by accident. It warns when your LITE instance lacks a jar that the lock lists for Lite.

## Build verification

The Windows job runs the tests, publishes twice from separate fresh snapshots of the same commit, and compares executable SHA-256 values and byte lengths. It publishes a single Windows x64 file with the .NET runtime included. The Linux job (Ubuntu) does the same for `WzSync.App-linux-x64`. The macOS job builds `Wars & Zombies Sync.app` twice for each chip, signs it ad hoc with `codesign`, zips it the same way every time and compares the zips. The Mac checksum file has a second line, the SHA-256 of the program inside the app, because a running Mac app can only hash itself. The results establish reproducibility under the pinned SDK and runner environment used for the run.

The read-only build jobs pass the launchers to a separate draft job with scoped repository content access. That job verifies every launcher and its checksum file against the SHA-256 its own build job reported (for a Mac zip, also the program inside), and refuses a missing or extra file. It verifies the tagged source and both pack manifests, and rechecks every referenced owned asset without executing it.

To run the same packaging smoke check locally, use a new output directory. The script builds the checked-out Git commit. Add `-Runtime linux-x64` for the Linux launcher (it builds on Windows too); `-Runtime osx-arm64` or `osx-x64` only build on a Mac. [Microsoft single-file deployment documentation](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/)

```powershell
./tools/release/Build-Launcher.ps1 -OutputDirectory ./scratch/release-smoke
```

Offline tests use synthetic inputs. Keep fixture manifests out of release drafts and the player feed. An approved pack bundle is required for a tagged release test.
