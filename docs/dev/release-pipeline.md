# Release pipeline (C# add-in)

Pipeline version 1.0.0 (`tools/release/next_version.py`, `check_payload.py` carry the same).

A release is cut **only when a pull request is merged** into `dev` or `main`.
Pushes, opening or updating a PR, and closing a PR without merging release
nothing.

| Merge into | Release | Example tag | GitHub marks it |
| --- | --- | --- | --- |
| `dev` | pre-release | `v3.1.0-alpha.3` | Pre-release |
| `main` | stable | `v3.1.0` | Latest |

Every release has two assets:

- `AnonGee-Addin-Setup-<version>.exe`: per-user installer for Revit 2025, 2026 and 2027
- `AnonGee-Addin-Setup-<version>.exe.sha256`

## Files

| File | Role |
| --- | --- |
| `.github/workflows/release.yml` | Trigger (merged PR only) → plan version → build → tag + release |
| `.github/workflows/build-installer.yml` | Reusable: build + test each Revit year, check payload, compile setup.exe, optional signing |
| `.github/workflows/installer-check.yml` | PR dry run when the pipeline itself changes: tests, "would release vX", installer artifact |
| `tools/release/next_version.py` | Version rules (pure Python, tested in `tests/test_release_version.py`) |
| `tools/release/check_payload.py` | Payload gate: manifest valid, no Revit API DLLs, every third-party DLL in the notices |
| `installer/addin/AnonGeeAddin.iss` | Inno Setup script for the add-in |
| `installer/addin/THIRD_PARTY_NOTICES.txt` | Licenses of shipped NuGet assemblies and the font |
| `installer/addin/make_wizard_images.py`, `installer/addin/assets/` | Blockwork Soft wizard images (generated, committed) |
| `tools/release/screenshot_installer.ps1` | PR dry run: screenshots of the wizard pages |

The pyRevit extension installer (`installer/AnonGee.iss`, 2.x line) is separate
and unchanged. The two have different AppIds and install side by side.

## How the version is chosen

1. **Bump level** from the merged PR:
   label `release:major` / `release:minor` / `release:patch`, otherwise the
   title's Conventional Commits prefix (`feat:` → minor, `fix!:` or any `type!:` → major),
   otherwise patch.
2. **dev**: `<core>-<channel>.<n>`. The core is the latest stable tag bumped by
   that level, but never below a core dev has already pre-released (so a patch
   PR after a minor PR stays on the minor's core). `n` counts up per core and
   channel.
3. **main**: if dev has pre-releases above the latest stable version, main
   promotes that core (`3.1.0-alpha.4` → `3.1.0`). Otherwise (a hotfix PR
   straight into main) it bumps the latest stable version.
4. With no stable tag yet, the first core is **3.0.0** (also a floor, so 2.x
   tags from the pyRevit line never pull the add-in below 3.0.0).
5. The new version must be greater than every existing tag, or the run fails.

MinVer still gives local builds their version from the nearest tag; CI passes
the planned version with `-p:MinVerVersionOverride`, so every DLL and the
installer carry exactly the released version.

## Controls

| Control | Where | Effect |
| --- | --- | --- |
| `release:major`, `release:minor`, `release:patch` | PR label | Bump level |
| `skip-release` | PR label | Merge without releasing (docs-only PRs, for example) |
| `PRERELEASE_CHANNEL` = `alpha` (default), `beta`, `rc` | Repository variable (Settings → Secrets and variables → Actions → Variables) | Pre-release identifier for dev. Move it forward only; moving back (beta → alpha) fails the run on purpose. The porting plan in `csharp-addin.md` switches to `beta` once every tool is ported. |

Create the four labels once in the repository (Issues → Labels).

## The installer

Inno Setup, per user, no administrator rights. For each selected Revit year it
writes `%APPDATA%\Autodesk\Revit\Addins\<year>\AnonGee.addin` and the
`AnonGee\` folder beside it. Per user is required, not just convenient:
Revit 2027 no longer loads add-ins from machine-wide `ProgramData`.

- Lists Revit 2025/2026/2027, marks which are installed, and preselects only those (an upgrade keeps the earlier choice).
- Waits for Revit to close (Revit locks the DLLs). Silent installs fail instead of waiting.
- Deletes the previous `AnonGee\` folder first, so DLLs removed from a newer build never linger; deselecting a year on upgrade removes it.
- Refuses to downgrade unless the user confirms (silent: `/ALLOWDOWNGRADE`).
- Uninstall removes the add-in from every year and keeps settings and logs in `%LOCALAPPDATA%\AnonGee`.
- Silent: `AnonGee-Addin-Setup-<v>.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART [/COMPONENTS="r2025,r2027"] [/LOG="setup.log"]`.

**Look.** The wizard uses the Blockwork Soft design system as far as Inno Setup
allows: the canvas colours (generated into `installer/addin/theme.iss`, checked by `tests/test_installer_theme.py`), Segoe UI 10 pt body text and Space Grotesk headings like the add-in (Space Grotesk loaded privately, never installed into
Windows), wizard images drawn from the theme tokens by
`installer/addin/make_wizard_images.py` (slate title block, numbered step blocks
with the offset shadow), a styled title bar and border (`includetitlebar`, no white Windows frame), and it follows the Windows light/dark setting. Buttons,
check boxes and edit fields are drawn by Inno's built-in `windows11` style; the
red primary button and 1.5 px graphite borders would need a custom VCL style file
(`WizardStyleFile`, made with Embarcadero's Bitmap Style Designer) or a WPF
installer front end. The PR dry run saves screenshots of the pages as the
`installer-screenshots` artifact.

A Debug build also copies into these folders (`DeployToRevit` in
`AnonGee.App.csproj`); installing a release replaces that developer copy.

Build it locally (Windows, Inno Setup 6.3+):

```powershell
foreach ($y in 2025, 2026, 2027) {
  dotnet build AnonGee.sln -c Release -p:RevitVersion=$y -p:MinVerVersionOverride=3.0.0-local.1
  Copy-Item -Recurse (Resolve-Path "bin/AnonGee.App/R$y/Release/*/deploy") "installer/addin/payload/R$y"
}
python tools/release/check_payload.py installer/addin/payload --years 2025 2026 2027 --notices installer/addin/THIRD_PARTY_NOTICES.txt
iscc /DAppVersion=3.0.0-local.1 /DFileVersion=3.0.0.0 installer/addin/AnonGeeAddin.iss
```

### Why Inno Setup

| | Inno Setup (chosen) | WiX v5/v6 (MSI) | MSIX / Velopack |
| --- | --- | --- | --- |
| Output | single `setup.exe` | `.msi` (an `.exe` needs a Burn bundle on top) | package / self-updating exe |
| Per-user to `%APPDATA%` | native (`PrivilegesRequired=lowest`) | possible but awkward (per-user MSI rules, ICE validation) | MSIX cannot write to `%APPDATA%\Autodesk\...` outside its container |
| Custom logic (Revit detection, "close Revit", downgrade guard) | Pascal script in the same file | custom actions in C#, more moving parts | limited |
| Already used in this repo | yes (`installer/AnonGee.iss`) | no | no |
| Enterprise deployment (Intune/GPO) | silent switches work; Intune wraps exe as Win32 app | best: native MSI | good |

Inno Setup fits a per-user Revit add-in with a little install logic best. If
company-wide deployment through Intune or Group Policy becomes the main channel,
add a WiX MSI as a second asset then; the payload layout stays the same.

## Code signing (optional)

Unsigned, it works, but Windows SmartScreen warns on `setup.exe` and Revit asks
"load this unsigned add-in?" on first start. Since 2023 code-signing keys must
live on hardware (HSM), so a `.pfx` in a GitHub secret is no longer an option for
new certificates. The pipeline is wired for **Azure Artifact Signing**
(formerly Trusted Signing), which signs from CI without a key file:

1. Create an Artifact Signing account and certificate profile in Azure (identity validation is required).
2. Create an Entra app registration with a federated credential for this repository (GitHub OIDC), and give it the *Artifact Signing Certificate Profile Signer* role.
3. Repository **secrets**: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`.
4. Repository **variables**: `ARTIFACT_SIGNING_ENDPOINT` (e.g. `https://eus.codesigning.azure.net/`), `ARTIFACT_SIGNING_ACCOUNT`, `ARTIFACT_SIGNING_PROFILE`.

Once `ARTIFACT_SIGNING_ACCOUNT` is set, releases sign the AnonGee DLLs (not the
third-party ones) before packaging, and `setup.exe` after. PR dry runs never sign.
The uninstaller embedded in `setup.exe` stays unsigned; that only matters if
SmartScreen policy inspects uninstallers. The signing steps have not run yet
because no signing account exists.

## Behaviour worth knowing

- **Order and queueing.** Releases run one at a time per branch. GitHub keeps
  only the newest *waiting* run in a concurrency group, so if three PRs merge
  into dev while a release builds, the middle one is skipped; the next release
  contains its changes anyway. Stable releases on main are unaffected by dev.
- **No tag without a release.** The tag is created on the merge commit only in the
  last step, after all three Revit builds and their tests pass. A failed run
  leaves nothing to clean up; fix forward and merge again, or re-run the failed
  workflow.
- **Fork PRs** get a read-only token and cannot publish. The repository is private, so this does not come up.
- **Branch protection:** if tags `v*` are protected by a ruleset, allow GitHub Actions to create them.
- **First run.** Merging the PR that adds this pipeline into dev is itself the first release: `v3.0.0-alpha.1`
  (there are no `v*` tags yet). To continue an earlier numbering instead,
  create that tag by hand on the right commit before merging.
