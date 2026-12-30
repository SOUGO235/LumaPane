# Code Signing Policy

Free code signing for official Windows releases of **LumaPane** is planned via
[SignPath.io](https://signpath.io/), using a certificate issued by the
[SignPath Foundation](https://signpath.org/).

> Until the SignPath Foundation application is approved and
> `SIGNPATH_ENABLED` is set to `true` in GitHub Actions repository variables,
> release builds remain unsigned and publish SHA-256 checksums for manual and
> installer verification.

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

- **Committers & Reviewers**: `SOUGO235` (GitHub repository owner)
- **Signing Approvers**: `SOUGO235`
- **Multi-Factor Authentication (MFA)**: Enforced on all GitHub and SignPath
  accounts with write, release, or approval permissions.

## Verification

Every GitHub Release includes:

- `LumaPane-<version>-win-x64.zip`
- `LumaPane-<version>-win-x64.zip.sha256`
- Embedded `SHA256SUMS` covering every file in the archive

Once code signing is active, users can verify Authenticode signatures using:

```powershell
Get-AuthenticodeSignature .\LumaPane.exe
```

## Privacy & Vulnerability Reporting

See [`SECURITY.md`](../SECURITY.md) for privacy details and how to report
security concerns privately.
