# Development

[English](DEVELOPMENT.md) | [日本語](DEVELOPMENT.ja.md)

## Building from source

Requires: .NET 10 SDK, Developer Mode on

```powershell
.\tools\build-dev.ps1
```

It uses `Add-AppxPackage -Register`, which gives a package identity without signing, so no
certificate is needed while iterating. (The `userNotificationListener` capability cannot be
declared without a package identity, so an unpackaged exe will not do.)

A signed package for distribution:

```powershell
.\tools\pack-release.ps1 -Version 1.0.0 -OutputName AmazonMusic-SMTC-Bridge_v1.0.0
```

## Releasing (GitHub Actions)

Run it manually from GitHub's **Actions > Release > Run workflow**. There are two ways to specify
the version:

- **Create a new tag**: pick a branch and enter `v1.0.0` under Version (dropping the `v` and
  entering `1.0.0` is equivalent - the tag is always `v1.0.0`)
- **Use an existing tag**: pick the tag under "Use workflow from" and leave Version empty

It can also be run from the command line - specify the file name, not the workflow name:

```powershell
gh workflow run release.yml -f version=1.0.0
```

The workflow builds, signs, and packages, then attaches
`AmazonMusic-SMTC-Bridge_v1.0.0.msix`, `AmazonMusic-SMTC-Bridge_v1.0.0.cer`, and
`AmazonMusic-SMTC-Bridge_v1.0.0_install.cmd` to the Release.

### Prereleases (beta)

A prerelease identifier such as `v1.2.0-beta1` can be appended. Anything in that form is always
published as a prerelease, regardless of the "Publish as a pre-release" checkbox.

An MSIX `Identity/Version` is **four numeric parts only** and cannot carry a string like `-beta1`.
The identifier is therefore **folded entirely into the single revision number**. The usable
identifiers are limited to **`alpha` / `beta` / `rc` followed by a number from 1 to 9999**. A bare
`-beta` with no number, a separated form like `-rc.1`, or an undefined identifier like `-preview1`
are all errors.

The revision is **a 10000-block assigned per series, plus the number** (`alpha` -> 10000s,
`beta` -> 20000s, `rc` -> 30000s). Using the number alone would give `-alpha1` and `-beta1` the same
package version, and installing one over the other would fail with `0x80073CFB` (a package of the
same version cannot be replaced). That error cannot be recovered from by `install.cmd` either and
requires an uninstall - losing settings and cache - which is why the series is encoded into the
version too.

| Input | Tag / asset name | Package version |
|---|---|---|
| `v1.2.0-alpha1` | `v1.2.0-alpha1` | `1.2.0.10001` |
| `v1.2.0-beta1` | `v1.2.0-beta1` | `1.2.0.20001` |
| `v1.2.0-beta2` | `v1.2.0-beta2` | `1.2.0.20002` |
| `v1.2.0-rc1` | `v1.2.0-rc1` | `1.2.0.30001` |
| `v1.2.0` | `v1.2.0` | `1.2.0.0` |

> **Updating from a beta to the final release**
> The final release's revision is `0`, which is numerically lower than the beta's. `install.cmd`
> retries automatically with `-ForceUpdateFromAnyVersion` so the update just works, but **a manual
> `Add-AppxPackage` needs that switch**.
>
> ```powershell
> Add-AppxPackage .\AmazonMusic-SMTC-Bridge_v1.2.0.msix -ForceUpdateFromAnyVersion
> ```

The installer is `pkg\install.cmd` used as a template, with that release's package download URL,
file name, and signing certificate thumbprint baked in. A `.msix` whose thumbprint does not match
the embedded one aborts the install. Because it is **a file specific to each release**, the version
is part of the file name too - `pack-release.ps1` generates it automatically.

Signing uses a fixed certificate (`CN=AmazonMusicSmtc`, valid until 2036-08-01) stored in these
Secrets:

- `SIGNING_PFX_BASE64` - the `.pfx` in Base64
- `SIGNING_PFX_PASSWORD` - that `.pfx`'s password

If they are unset, a fresh self-signed certificate is created on every run and users have to trust
a different certificate with every update. When replacing the certificate, update both together:

```powershell
$pw  = '<new password>'
$pfx = "$env:TEMP\signing.pfx"
Export-PfxCertificate -Cert Cert:\CurrentUser\My\<thumbprint> -FilePath $pfx `
  -Password (ConvertTo-SecureString $pw -Force -AsPlainText)
gh secret set SIGNING_PFX_BASE64   --body ([Convert]::ToBase64String([IO.File]::ReadAllBytes($pfx)))
gh secret set SIGNING_PFX_PASSWORD --body $pw
Remove-Item $pfx
```

A verification script that dumps what is on SMTC:

```powershell
.\tools\dump-smtc.ps1
```
