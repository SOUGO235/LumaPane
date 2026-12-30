# Code Signing Policy

Free code signing for official Windows releases of **LumaPane** is planned via
[SignPath.io](https://signpath.io/), using a certificate issued by the
[SignPath Foundation](https://signpath.org/).

> Until the SignPath Foundation application is approved and
> `SIGNPATH_ENABLED` is set to `true` in GitHub Actions repository variables,
> release builds remain unsigned and publish SHA-256 checksums for manual and
> installer verification.
>
> Upon approval, official releases will carry the attribution: *"Free code
> signing provided by [SignPath.io](https://signpath.io/), certificate by
> [SignPath Foundation](https://signpath.org/)."*

## License

LumaPane is open-source software licensed under the [MIT License](../LICENSE).
There are no proprietary components or commercial dual-licensing exceptions.

## Build Provenance

All official release artifacts are built exclusively from this public GitHub
repository (`SOUGO235/LumaPane`) on **GitHub-hosted runners**
(`windows-latest`) via [`.github/workflows/release.yml`](../.github/workflows/release.yml).
Every build runs the offline test suite and release integrity audit
(`tools/Audit-Release.ps1`) before packaging and publishing.

## Signed Artifacts Scope

Only binaries compiled directly from LumaPane's source code by our CI pipeline
are submitted for signing:

- `LumaPane.exe` (Windows x64 desktop companion and plugin transport)

Third-party software (such as Wallpaper Engine, Steam, Codex, Antigravity, or
Claude Desktop) and user-selected wallpapers are never modified, bundled, or
signed.

## Team Roles & Security

- **Authors / Committers**: `SOUGO235` (GitHub repository owner; authorized to
  commit source changes)
- **Reviewers**: `SOUGO235` (reviews all pull requests and release changes)
- **Approvers**: `SOUGO235` (authorized to approve code signing requests in
  SignPath for official releases)
- **Multi-Factor Authentication (MFA)**: Enforced on all GitHub and SignPath
  accounts with commit, review, release, or signing approval permissions.

## GitHub Actions Signing Configuration

When signing is enabled after SignPath Foundation approval,
[`.github/workflows/release.yml`](../.github/workflows/release.yml) reads the
following repository settings:

- **Repository Secret**: `SIGNPATH_API_TOKEN`
- **Repository Variables**: `SIGNPATH_ENABLED`, `SIGNPATH_ORGANIZATION_ID`,
  `SIGNPATH_PROJECT_SLUG`, and `SIGNPATH_SIGNING_POLICY_SLUG`

## Privacy Policy

This program will not transfer any information to other networked systems unless
specifically requested by the user or the person installing or operating it.

LumaPane runs strictly locally and offline, except when the user explicitly
confirms a Web wallpaper or manually follows installer or documentation links.
See [`SECURITY.md`](../SECURITY.md) for privacy details and how to report
security concerns privately.

## Verification

Every GitHub Release includes:

- `LumaPane-<version>-win-x64.zip`
- `LumaPane-<version>-win-x64.zip.sha256`
- Embedded `SHA256SUMS` covering every file in the archive

Once code signing is active, users can verify Authenticode signatures using:

```powershell
Get-AuthenticodeSignature .\LumaPane.exe
```
