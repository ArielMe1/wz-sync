# Wars & Zombies Sync

Wars & Zombies Sync installs and updates the Wars & Zombies pack on Windows, macOS and Linux. It is standalone: the pack lives in its own folder and you play it through the official Minecraft Launcher, which keeps your Microsoft sign-in. CurseForge is not needed. The app uses the guided-steps design in the Steel theme that the owner approved in review round 3.

The app walks through five steps: **Install**, **Check**, **Review**, **Update** and **Play**.

- **Install** asks for a folder (default `%LOCALAPPDATA%\WarsAndZombies` on Windows, `~/Library/Application Support/WarsAndZombies` on macOS, `~/.local/share/WarsAndZombies` on Linux). It installs NeoForge 21.1.265 with its official installer, in the background (no installer window), using the Java 21 packed inside the app: an exact Eclipse Temurin build pinned in `src/WzSync.App/Standalone/java-runtime.tsv`, unpacked once into the app's own folder. Play does the same if NeoForge is ever missing. It then lists every file in the latest release for you to review. An earlier "Standalone Lite" install is adopted instead of installing again. Install needs a full-pack release, one whose manifest manages all of `mods/`. A narrower update release can update an install but cannot create one.
- **Check** runs every time the app opens. It checks both the launcher and the pack, and the status strip under the steps shows the result for each. **Check now** checks again at any time. While the app stays open it re-checks on its own every 30 minutes.
- **Review** lists every file that would change, with its size and source. Open **Show SHA-256 details** to see both hashes. Nothing changes until you choose **Approve & update**. Required manual files block the update.
- **Update** downloads and checks every file, backs up the old ones, then applies the change.
- **Play** checks the files once more, writes the "Wars & Zombies (WzSync)" profile to the Minecraft Launcher and opens it. Press Play there.

**Memory for Minecraft** is a slider on the Install and Play steps. It runs from 4 GB to your computer's RAM minus 8 GB, which stays free for the system. The recommended amount is marked on it: two thirds of your RAM, at most 10 GB.

**Optional mods** sits on the Play step. After installing, you can turn extras off: Distant Horizons, Create: Sky's 3D clouds and Rustling Leaves.
- A turned-off mod's jar moves to `mods_disabled\`, and updates leave it out, so they don't add it back.
- A config entry such as the Create: Sky clouds only changes one setting. The mod stays installed.
- The list is data in `src/WzSync.App/Standalone/optional-mods.json`. Each entry has an id, a label, a kind (`remove-jar` or `config`), the jar name prefix, a one-line note for players, and for `config` entries the file, section, key and on/off values.

**Restore backup** shows every change the restore would make and asks you to approve it. Check for updates again after a restore. **Pack settings** offers the bundled mod configs plus first-run options and keybind presets. Existing personal options are kept. **Logs** shows the latest update log and opens its folder.

The app reads the manifest and its checksum from the same tagged GitHub release. The manifest version must match the release tag. [GitHub release asset links](https://docs.github.com/en/repositories/releasing-projects-on-github/linking-to-releases)

## Download and verify

Download the launcher for your system once from the latest official release, with its `.sha256` file. It keeps itself up to date after that. [Wars & Zombies Sync releases](https://github.com/Flinterino/wz-sync/releases)

| System | Download | First start |
| --- | --- | --- |
| Windows 10/11 (x64) | `WzSync.App.exe` | Open it. SmartScreen may ask: **More info**, then **Run anyway**. |
| macOS 11 or later, Apple silicon (M1 and later) | `WzSync.App-macos-arm64.zip` | Unzip, move **Wars & Zombies Sync** to Applications, then right-click it and choose **Open** (see below). |
| macOS 11 or later, Intel | `WzSync.App-macos-x64.zip` | The same. |
| Linux (x64) | `WzSync.App-linux-x64` | `chmod +x WzSync.App-linux-x64`, then run it. |

The official Minecraft Launcher must be installed on the same computer, and opened once: the app adds its profile there. Java isn't needed: the app carries its own Java 21. On Linux the app finds the launcher's `~/.minecraft` folder or the Flatpak's (`com.mojang.Minecraft`).

Before opening the Windows executable, open PowerShell in the download folder and compare the checksum. Both lines should show the same 64 hexadecimal characters. If they differ, discard the download.

```powershell
(Get-FileHash -LiteralPath ./WzSync.App.exe -Algorithm SHA256).Hash.ToLowerInvariant()
(Get-Content -LiteralPath ./WzSync.App.exe.sha256 -Raw).Trim().Split(' ')[0]
```

On macOS or Linux, compare in a terminal: `shasum -a 256 <file>` (macOS) or `sha256sum <file>` (Linux) must print the first value in the `.sha256` file.

**macOS: why right-click, then Open.** The Mac app is signed ad hoc, not with an Apple Developer ID, and isn't notarized by Apple (that needs a paid Apple Developer account). macOS then refuses a plain double-click the first time ("Apple cannot check it"). Right-click (or Control-click) the app, choose **Open**, and confirm **Open** once; after that it opens normally. On macOS 15 and later, if there's no Open button, go to **System Settings > Privacy & Security** and choose **Open Anyway** for Wars & Zombies Sync.

The Windows executable is unsigned. Windows SmartScreen may warn that it does not recognize the app. A matching SHA-256 confirms the bytes against the checksum from the release. It does not prove the publisher’s identity. Use the official release as your source and leave Windows security protections enabled. [Microsoft SmartScreen guidance](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)

The app includes its .NET runtime in the executable. On startup .NET may extract bundled native runtime files under `%TEMP%\.net` (`$TMPDIR/.net` on macOS and Linux), or under a location configured through `DOTNET_BUNDLE_EXTRACT_BASE_DIR`. Sync data, backups and logs stay in the selected CurseForge profile. [How .NET single-file extraction works](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/#native-libraries)

The app needs no admin rights or installer. It runs no downloaded mods or other payloads and makes no registry or startup changes. It installs no services and has no telemetry.

## Launcher updates

On startup, every 30 minutes and on **Check now**, the app reads its own checksum file (`WzSync.App.exe.sha256`, `WzSync.App-linux-x64.sha256` or `WzSync.App-macos-<chip>.zip.sha256`) from the latest release, through the same pinned release route as the manifests. If that checksum differs from the running executable, the Check step offers **Update launcher**. Nothing is downloaded until you select it and confirm.

**Test channel.** A build published with `-p:WzChannel=test` is named `WzSync.App-TEST.exe` (`WzSync.App-TEST-linux-x64` on Linux, `WzSync.App-TEST-macos-<chip>.zip` on macOS). It reads both its own updates and the pack only from the latest release of the owner's fork, `ArielMe1/wz-sync`, and own files only from that fork's release. Official builds only ever use `Flinterino/wz-sync`. Both channels are fixed in code. Fork test releases must be published as normal "latest" releases, not pre-releases, because GitHub's latest link skips pre-releases. `tools/release/Publish-LitePack.ps1 -Test` publishes one: the Windows and Linux TEST launchers plus the whole pack. It has no Mac TEST launcher, because the Mac app is built on a Mac.

**Releasing.** `tools/release/Publish-LitePack.ps1 -Test -Notes "…"` releases to the fork for testing; `-Notes "…" -Publish` releases officially. There is one modpack: the release's mods are exactly the jars in the owner's instance, each from CurseForge or Modrinth by its exact bytes where possible. It hosts the team's own jars on the release (approved as exact path + SHA-256 pairs in `tools/WzSync.Release/approved-jars.tsv`), builds the launcher, validates and publishes. An official `-Publish` run then uploads the same pack as the /client_pack zips (`wz_zips.ps1 -Upload`) and logs the release in ProjectPrime `docs/LOG.md`. The release page tells players still on the old CurseForge-profile launcher to download `WzSync.App.exe` once. The owner just says `RELEASE <notes>` or `RELEASE TEST <notes>` to Claude (the `wz-release` skill). Set `WZ_SIGN_THUMBPRINT` to sign TEST builds with a code-signing certificate.

The update downloads `WzSync.App.exe` from that exact release tag next to the running file as `WzSync.App.exe.new`, and checks its SHA-256 against the release checksum. The running file is renamed to `WzSync.App.exe.old`, the new file takes its name, and the app restarts. The next start removes `.old`. If any step fails, the current launcher stays in place. Profile files are not touched. Put the launcher in a folder your Windows user can write to, such as Downloads or Desktop.

On Linux the same steps run on `WzSync.App-linux-x64` (the new file keeps the executable bit). On macOS the release has a zip of the whole app, and its checksum file has a second line with the SHA-256 of the program inside. The app checks the zip, unpacks it next to itself, checks that program, swaps the whole `.app` folder (the old one is kept until the next start) and reopens. Keep the app somewhere you can write to, such as Applications or your home folder.

The same limit applies as for manifests: the checksum verifies integrity against the release, not the publisher's identity. Only development builds run through `dotnet run` skip the check.

## Build and test

Install the .NET 10 SDK specified in `global.json`. On Windows, macOS or Linux, run the app or the full Release test suite.

```sh
dotnet run --project src/WzSync.App
dotnet test --configuration Release
```

GitHub Actions runs all tests on Windows, Linux and macOS, and builds each system's launcher twice to check the builds match. The window tests draw it in memory (Avalonia headless), so nothing opens on screen. The tests use temporary profiles and simulated release responses. Each run keeps its launchers as a download for testers for a week.

The release workflow builds the self-contained launchers (Windows x64, Linux x64, macOS Apple silicon and Intel) and verifies, for each, that two fresh builds of the tagged commit match. [Release operator guide](docs/release.md)

See the [Core caller contract](docs/core-api.md) for planning, explicit approval, restore and recovery. Verification evidence and platform limits are in the [L2 review report](docs/reviews/2026-11-18-core.md).

## File and network policy

The client contains a fixed policy that matches the owner's CurseForge export (owner, 29.11.2026). A downloaded manifest can only narrow it.
- **Owned folders:** `mods/`, `config/` and `kubejs/` can be managed whole. An update replaces their files and removes ones the pack no longer has.
- **Your config changes stay yours:** the launcher records each `config/` file as it installed it (`.wzsync/installed-configs.json`). A config file you (or your game) changed since then is kept through every update, as is one the pack never shipped; config files you never changed still get the pack's updates. A config change the team ships therefore doesn't reach a player who changed that same file. Installs from before the record existed use the last update's journal instead.
- **Listed files only:** `resourcepacks/`, `shaderpacks/`, `datapacks/`, `.analoglib/` and `vista_ffmpeg_bin/` take exact files only, so a player's own packs and shaders are never touched. The same goes for the single files `vista_ffmpeg_sources.json` and `diorama/config.json`.
- **Your settings are yours:** releases never ship `options.txt`, and the launcher never replaces or removes yours, so keybinds and video settings stay. New players get the owner's options and keybinds from `config/defaultoptions/`, which the DefaultOptions mod turns into `options.txt` on the first start, when there is none. Those default files update like any other config.
- **Never shipped or touched:** backups (`.bak`, `.old`, `.orig`), the runtime caches `config/livinghorizon/` and `config/QuantifiedAPI/cache/`, private files such as `servers.dat` and `usercache.json`, worlds, screenshots and logs.
- **Programs:** these ship only as files pinned in the launcher by exact path and SHA-256 (`src/WzSync.Core/pinned-files.tsv`): Vista's and AnalogLib's ffmpeg, ffprobe and yt-dlp. The launcher also creates the empty `vista_web_content_cache` folder. The caller chooses the profile and explicitly approves a complete plan before applying it. Internal staging, journals, backups and local logs live in the selected profile's `.wzsync` directory.

Paths are revalidated case-insensitively. Traversal, absolute paths, ambiguous Windows filenames, symlinks and junctions are refused, including in internal state paths. Run with the game closed. Do not change the profile while an operation is in progress. Path revalidation is defense against unsafe filesystem entries; it is not an operating-system sandbox against a hostile process racing filesystem changes under the same account.

Downloads use HTTPS and each redirect hop must stay on an approved host for the declared provider. Only GitHub release assets, the approved CurseForge CDNs and Modrinth's CDN are allowed. Every file must match both its manifest byte size and SHA256. All new payloads are staged and verified before managed files change. Missing manual-download files block the entire apply; a mod-page link is not a download permission bypass.

**A `.sha256` sidecar verifies integrity, not publisher identity.** A checksum fetched with an untrusted manifest does not authenticate that manifest or its publisher. This Core stage does not establish a signed release-trust policy. Do not treat arbitrary manifests as owner-approved simply because their hashes match.

The app requires standard user access. CurseForge handles game launch. The only network requests made by the application are for release metadata files and approved payload downloads. Opening an official mod page is a separate browser action.

## Backup and restore

An approved sync keeps old replaced/removed bytes in a local backup and records a recovery journal. Restore requires review of the inverse file plan and verifies both backup bytes and current profile state. Modified current files must be reviewed instead of silently overwritten. Restoring an old version is not evidence that the profile matches the current server pack.

Keep `.wzsync` intact while an operation or recovery is pending. Backups are local, not a replacement for a separate copy of valuable data. No automatic backup deletion is included.

## Verification scope

App tests cover the setup, change review, cancel, apply, and restore paths with a temporary profile. Release packaging, signing, and a game join with a real profile require separate verification, and so does each system: CI builds and tests the macOS and Linux launchers, but opening the Minecraft Launcher and the game there needs a player on that system.

## Code signing policy

The project has applied to the SignPath Foundation's free code signing program for open source. Once it's approved, Windows releases carry: Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org). Until then the launcher is unsigned; check its SHA-256 as described above.

- Only `WzSync.App.exe` from the release workflow of `Flinterino/wz-sync` is signed (the Mac app is signed ad hoc only, and Linux programs aren't signed). The workflow builds it twice from the tagged source and the two builds must be identical.
- Committers and reviewers: [ArielMe1](https://github.com/ArielMe1) (project owner) and [Flinterino](https://github.com/Flinterino) (repository owner). Changes from anyone else are reviewed by one of them.
- Approvers: [ArielMe1](https://github.com/ArielMe1). Every signing request is approved by hand.
- Team members use multi-factor authentication for GitHub and SignPath.

## Privacy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. It only downloads: the release files from GitHub when it checks for updates, the pack files the user approves (from GitHub, CurseForge's CDN or Modrinth's CDN), and NeoForge's official installer. It sends no telemetry and has no accounts. Playing goes through the official Minecraft Launcher, which keeps the Microsoft sign-in.

MIT licensed.
