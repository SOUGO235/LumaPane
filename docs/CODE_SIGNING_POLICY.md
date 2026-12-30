# Code Signing Policy

Official Windows releases of **LumaPane** are **currently unsigned** and
published with SHA-256 checksums built and verified on GitHub Actions.

> **SmartScreen note**: Because releases are not currently Authenticode-signed,
> Windows SmartScreen may show an *Unknown publisher* prompt when launching a
> browser-downloaded ZIP. Verify the SHA-256 checksum first, then choose
> **More info → Run anyway** if you trust the release.
>
> Optional code signing support (via [SignPath.io](https://signpath.io/) and
> [SignPath Foundation](https://signpath.org/)) is kept dormant in CI behind
> `SIGNPATH_ENABLED == 'true'` in case it is enabled in a future release.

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

## GitHub Actions Signing Configuration (Optional)

If code signing is ever enabled in the future,
[`.github/workflows/release.yml`](../.github/workflows/release.yml) reads the
following optional repository settings:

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

If code signing is enabled in a future release, users can verify Authenticode
signatures using:

```powershell
Get-AuthenticodeSignature .\LumaPane.exe
```
