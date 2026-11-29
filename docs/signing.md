# Code signing with SignPath Foundation

The official launcher `WzSync.App.exe` can be signed for free by the [SignPath Foundation](https://signpath.org). Everything in this repository is ready. Signing stays **off** until SignPath approves the project and Flint sets the repository variables below. TEST builds (`WzSync.App-TEST.exe`, built locally for the fork) are never signed by SignPath.

## How it works

`.github/workflows/release.yml` runs on every tag push in Flinterino/wz-sync:

1. **build** builds the launcher twice from the tagged source and checks that both unsigned builds are identical, as before. When signing is on, it also uploads the exe alone as the artifact `unsigned-launcher`.
2. **sign** runs only when the repository variable `SIGNPATH_ORGANIZATION_ID` is set.
   - First it looks at the latest published release. If that release's `WzSync.App.exe` is this exact build plus a valid SignPath Foundation signature, it uses that file again. Then there is no signing request and no approval, and the SHA-256 stays the same, so players see no launcher update.
   - Otherwise it sends `unsigned-launcher` to SignPath and waits up to 3 hours for a person to approve the request.
   - Either way it then checks the signed exe with `tools/release/Test-SignedLauncher.ps1`: the signature is `Valid`, the signer is `SignPath Foundation`, and it has a timestamp. It writes `WzSync.App.exe.sha256` for the signed file.
3. **attach-draft** checks that the signed exe is the verified unsigned build plus one Authenticode signature, and nothing else changed. Then it attaches the signed exe and its checksum to the draft.

When signing is off, `sign` is skipped and `attach-draft` attaches the unsigned build exactly as before. When signing is on but the request is rejected, times out or fails a check, `attach-draft` does not run. The draft gets no launcher, `New-PackRelease.ps1` reports the failed run, and nothing unsigned is attached.

`.signpath/artifact-configuration.xml` tells SignPath what to sign: `WzSync.App.exe` inside the artifact zip. SignPath refuses to sign unless the exe has this metadata, which `src/WzSync.App/WzSync.App.csproj` sets:

| Field | Value |
|---|---|
| Product name | `Wars & Zombies Sync` |
| Product version | `1.0.0.0` |
| File version | `1.0.0.0` |

`tools/release/test_signing_config.py` fails if the csproj and the XML disagree. To change the version, change `<Version>` in the csproj, both versions in the XML, and the artifact configuration in SignPath, all at the same time.

## After SignPath approves the project

### The owner (ArielMe1)

1. Turn on multi-factor authentication for your GitHub and SignPath accounts. SignPath Foundation requires it for every team member.
2. Sign in to SignPath and check the project SignPath Foundation set up. Some of this may already be done.
   - The artifact configuration has the same content as `.signpath/artifact-configuration.xml`. Note its slug.
   - The release signing policy has you (ArielMe1) as the only approver, and each request needs one approval. Note its slug.
   - The GitHub.com trusted build system is linked to the project, for the repository `Flinterino/wz-sync`.
3. Create the API token for the workflow: a SignPath CI user that may submit signing requests to that policy. Send the token to Flint privately, once. Never put it in a chat with Claude, on Trello or in the repository, and delete the message after Flint has saved it.
4. Send Flint the four values: the organization ID (a GUID in SignPath's organization settings), the project slug, the signing policy slug and the artifact configuration slug.
5. Merge `ariel/signpath` into the branch you release from (today `ariel/launcher-work`). A tag only signs when its commit contains this workflow. Until then, releases stay unsigned even with the variables set.
6. When a release has a new launcher build, approve its signing request in SignPath. The `sign` job waits up to 3 hours, and its log links to the request. A pack-only release (same launcher commit as the latest release) reuses the signed exe and asks for nothing.

### Flint (Flinterino, admin of Flinterino/wz-sync)

1. Turn on multi-factor authentication for GitHub (and SignPath, if you have an account there).
2. Install SignPath's GitHub App on `Flinterino/wz-sync` only. SignPath uses it to check the workflow's audit log. The link is in [SignPath's GitHub guide](https://docs.signpath.io/trusted-build-systems/github).
3. Add the secret, then the variables, with **`SIGNPATH_ORGANIZATION_ID` last**, because setting it switches signing on. In GitHub: Settings → Secrets and variables → Actions. Or with `gh` (the secret is asked for, so it never lands in your shell history):

   ```powershell
   gh secret set SIGNPATH_API_TOKEN --repo Flinterino/wz-sync
   gh variable set SIGNPATH_PROJECT_SLUG --repo Flinterino/wz-sync --body 'PROJECT_SLUG'
   gh variable set SIGNPATH_SIGNING_POLICY_SLUG --repo Flinterino/wz-sync --body 'POLICY_SLUG'
   gh variable set SIGNPATH_ARTIFACT_CONFIGURATION_SLUG --repo Flinterino/wz-sync --body 'CONFIGURATION_SLUG'
   gh variable set SIGNPATH_ORGANIZATION_ID --repo Flinterino/wz-sync --body 'ORGANIZATION_ID'
   ```

To switch signing off again, delete the variable `SIGNPATH_ORGANIZATION_ID`.

## The first signed release

- `Publish-LitePack.ps1` builds the launcher at the HEAD of your checkout (or `-Commit`). That commit must contain these changes.
- The new metadata changes the exe, so players get one launcher update with that release.
- The run waits at `sign` until the owner approves. If the request times out or is rejected, run the failed jobs again (this sends a new request):

  ```powershell
  gh run rerun RUN_ID --failed --repo Flinterino/wz-sync
  ```

- After it is published, update the README: drop "The executable is unsigned" and "Until then the launcher is unsigned".

## Check a signed release

Download `WzSync.App.exe` and `WzSync.App.exe.sha256` from the release, then in PowerShell:

```powershell
./tools/release/Test-SignedLauncher.ps1 -Path .\WzSync.App.exe
Get-AuthenticodeSignature .\WzSync.App.exe | Format-List Status, SignerCertificate, TimeStamperCertificate
(Get-FileHash .\WzSync.App.exe -Algorithm SHA256).Hash.ToLower()
Get-Content .\WzSync.App.exe.sha256
(Get-Item .\WzSync.App.exe).VersionInfo | Format-List ProductName, ProductVersion, FileVersion
```

Expect `Status: Valid`, a signer subject that starts with `CN=SignPath Foundation`, a timestamp certificate, the same hash as the `.sha256` file, and the metadata in the table above. The `sign` job's log prints the same signer and hash. In Explorer, the file's Properties show a Digital Signatures tab.

SmartScreen can still warn for a while until the certificate earns reputation.

## Good to know

Signing the same build twice gives two different files, because each signature is new. That's why the `sign` job reuses the latest release's signed exe when the build is the same. The `sign` job sends a new request only when:

- the launcher code or its build changed,
- the latest release is unsigned (the first signed release), or
- the latest release's signature no longer checks out.

The reuse check proves that the old file is the new build plus a signature. It runs `tools/release/attach_draft.py --signed-copy`, and `attach-draft` checks the same thing again before it attaches anything.
