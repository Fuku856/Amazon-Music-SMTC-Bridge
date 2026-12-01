# AmazonMusic SMTC Bridge

[English](README.md) | [日本語](README.ja.md)

Amazon Music for Windows only hands part of its metadata to SMTC (System Media Transport
Controls), so SMTC-based scrobblers such as
[Pano Scrobbler](https://github.com/kawaiiDango/pano-scrobbler) cannot work correctly.

This app fixes that by **publishing a separate SMTC session that carries the complete metadata**.

---

## What exactly is broken (measured)

Tested against: Amazon Music 9.5.2.2478 (Microsoft Store version)

What Amazon Music puts on SMTC while playing:

| Field | Amazon Music | This app |
|---|---|---|
| Title | ❌ Empty in practice (filled for a few tracks only) | ✅ |
| Artist | ✅ | ✅ |
| AlbumTitle | ❌ Always empty | ✅ |
| AlbumArtist | ❌ Always empty | ✅ |
| Thumbnail (artwork) | ❌ Always missing | ✅ |
| Timeline (track length) | ❌ Always `00:00:00` | ✅ |

With an empty title a scrobbler cannot identify the track, so nothing gets scrobbled.

> **About Title**: it is empty in practice. A few tracks do come through filled in, but in a
> 3-minute slow-playback test (skipping every 25-30 seconds) it was **never** populated once.
> AlbumTitle / AlbumArtist / artwork / track length were **missing in every sample**.

## How it works

Amazon Music's own session **cannot** be fixed. SMTC metadata belongs to the process that
published it, and `GlobalSystemMediaTransportControlsSessionManager` only offers reading and
playback control. So this app stands up a session of its own.

There are two metadata sources; by default whichever one is usable is picked automatically.

**CDP (default, recommended)** - Amazon Music is built on CEF (Chromium 79), so relaunching it
with `--remote-debugging-port` lets the renderer be read directly. The source is the internal
Vuex store.

```
Amazon Music renderer (CDP)  ──> title / artist / album / artwork / position
                                 / track length (all at millisecond precision)
Amazon Music's SMTC session  ──> play / pause state
                                        │
                                        ▼
                          This app's SMTC session (complete)
                                        │
                          Control buttons are relayed to Amazon Music
```

**Notification (fallback)** - the original approach. It does not require restarting Amazon Music,
but the track will not update while Amazon Music has focus (see below).

```
Amazon Music track-change toast ──> title / artist / album / artwork
Amazon Music's SMTC session     ──> play / pause state
Amazon Music's Local Storage    ──> track length (best effort)
```

> **About the album name**: with CDP the app reads `track.album.name` from the store.
> The second link shown at the bottom of the player is the **playback context (playlist name)**,
> not the album, so it is deliberately not read.

---

## Requirements

- Windows 10 1809 or later / Windows 11
- Amazon Music (either the Microsoft Store version or the exe version)

When the notification fallback is in play (the default `Automatic` and `Notifications only`), you also need:

- **Windows notifications enabled for Amazon Music** (Settings > System > Notifications > Amazon Music)
- The "notification access" permission granted on first launch

Setting the metadata source to `Debug port only` means notifications are never used and the
permission above is never requested.

## Installation

From the Releases page, download **only
`AmazonMusic-SMTC-Bridge_v<version>_install.cmd`** and double-click it. It downloads the package,
registers the certificate as trusted (one administrator prompt appears), installs, and then
launches the app.

If you already downloaded the `.msix`, put it in the same folder and it will be used instead
(the download is skipped). This only applies to a `.msix` of the same version.

The installer shows English by default and switches to Japanese automatically on Japanese Windows.
You can force a language with `install.cmd -Lang en` or `install.cmd -Lang ja`.

### Installing manually

The package is self-signed, so the certificate has to be trusted first. In an **elevated
PowerShell**:

```powershell
Import-Certificate -FilePath .\AmazonMusic-SMTC-Bridge_v1.0.0.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

Then, in a **normal (non-elevated) PowerShell**:

```powershell
Add-AppxPackage .\AmazonMusic-SMTC-Bridge_v1.0.0.msix
```

Avoid double-clicking the `.cer`. The wizard defaults to placing the certificate in the current
user's store, but MSIX signature validation only looks at the local machine store, so the install
fails with `0x800B0109` (the root certificate is not trusted). If you do use the wizard, explicitly
choose "Local Machine" -> "Trusted People".

## Using it alongside other media apps (important)

After installation there are **two** SMTC sessions. Amazon Music's own session stays empty, so in
any tool that reads SMTC you should **disable/block Amazon Music itself and enable this bridge**.

### Pano Scrobbler

Left alone, you get double scrobbles.

1. **Disable Amazon Music** in Pano Scrobbler's app list
2. **Enable AmazonMusic SMTC Bridge**

Pano Scrobbler posts a notification when it detects an unknown app, and you can enable it from
there.

### FluentFlyout

Unless you block Amazon Music itself under "App filtering", its empty session shows up in the
flyout and the taskbar widget. For the blocklist entry, **type `AmazonMobileLLC` by hand** rather
than picking `Amazon Music` from the list - that is the reliable option.

When Amazon Music exits, this bridge's session disappears within about a second (including a
forced kill). The only exception is while it is being swapped for a debug-port instance, where the
display is kept across the restart.

FluentFlyout matches on a **substring** of the app name and the AUMID (`IsSessionAllowed`).
`AmazonMobileLLC` matches only Amazon Music's own AUMID
`AmazonMobileLLC.AmazonMusic_...!AmazonMobileLLC.AmazonMusic`, and does not match this bridge
(`AmazonMusicSmtc_...!App` / display name `AmazonMusic SMTC Bridge`).

> **If you are on v1.1.0 or earlier**
> The old display name was `Amazon Music SMTC Bridge`. FluentFlyout v2.14.0 started resolving
> session names from `shell:AppsFolder` (a side effect of supporting Firefox-based browsers), so
> `Amazon Music` in the blocklist now matches the bridge too and it vanishes from the widget.
> Either update this app to v1.2.0 or later, or rewrite the blocklist entry to `AmazonMobileLLC`
> as above. Note that FluentFlyout caches app names statically, so **FluentFlyout has to be
> restarted** either way.

## Settings

Right-click the tray icon:

- **Show log** - the capture log, for bug reports
- **Metadata source**
  - `Automatic` (default) - CDP when the debug port is usable, notifications otherwise
  - `Debug port only` - CDP only. The notification listener is never used
  - `Notifications only` - the original approach. Amazon Music is not restarted and no debug port
    is opened
- **Restart with debug port** - swap it over manually
- **Always run with debug port** - on by default. When an Amazon Music running without the debug
  port is found, it is relaunched (including when you started it yourself)
- **Session priority** - off by default. Takes the "current session" back from Amazon Music's own
  session (see [About session priority](#about-session-priority))
- **Remove Amazon Music track-change notifications from Notification Center** - off by default.
  Amazon Music's notifications never expire and pile up in Notification Center, so turn this on to
  have them removed after processing. Anything already piled up is cleared at the moment you turn
  it on
- **Also hide track-change banners** - on by default, but it only takes effect together with the
  setting above. It sets `ShowBanner` to off for Amazon Music in Windows' notification settings. You
  can confirm it under Settings > System > Notifications > Amazon Music, and turning the toggle back
  off restores the original value. **Turn it off before uninstalling** - the setting outlives the
  bridge
- **Save artwork for offline use** - off by default. When on, downloaded artwork is stored locally
  so it can be shown offline (up to 100 items)
- **Language** - `English` / `日本語`. Until you pick one, the bridge follows the Windows display
  language. The change takes effect immediately

Launch at startup is enabled by default. It can be toggled from Settings > Apps > Startup.

### About session priority

Windows picks one SMTC session as the "current" one - the session media keys, the Windows media
flyout and many SMTC consumers act on. There is no API to choose it. When **Session priority** is
turned on and Windows hands the current session to Amazon Music's own (empty) session, the bridge
briefly unregisters and re-registers its session so that it becomes the most recent source again.

This is best effort and **off by default**: the media UI may flicker for a moment, and Amazon Music
can take the slot back on a later playback event. Tools that let you pick apps individually, such as
Pano Scrobbler, read every session and do not need it.

### About the debug port (important)

With CDP enabled, Amazon Music runs with `--remote-debugging-port`. In that state **any process on
the same PC can connect to Amazon Music's renderer without authentication and run arbitrary
JavaScript in your signed-in session.**

As a mitigation, instead of the customary 9222 the app picks a random port from the dynamic range
on first run and saves it to `settings.json`. This is a **mitigation, not a fix** - a port scan plus
`/json/version` can still identify it. If that is not acceptable to you, choose `Notifications only`.

---

## Limitations

CDP mode (default):

- **It restarts Amazon Music.** If Amazon Music is running without the debug port it gets swapped
  out, which interrupts playback and returns the position to the start of the track. That includes
  right after you launch it yourself (measured: 13 seconds from detection to a completed
  connection). If that is annoying, turn **Always run with debug port** off
- **The debug port carries a security trade-off** (above)
- **It depends on Amazon Music's internals.** Today it reads the CEF 79 / Vue 2 Vuex store. If an
  app update makes the store unreadable it falls back to reading the DOM, and in that case **the
  album name will be empty** - the DOM only has the playlist name, and an empty value is preferable
  to a wrong one. If that fails too it falls back to the notification mode
- **Track changes are detected with up to a 2-second delay.** Enabling protocol domains on a
  running app or keeping a script resident prevents Amazon Music from starting, so the app sticks
  to read-only polling

Notification mode:

- **It does not work if Amazon Music's notifications are off**
- **The track will not update while the Amazon Music window stays in the foreground.** Amazon Music
  does not **emit** a track-change toast while it has focus - the toast is not merely hidden, it is
  never created. In that state Amazon Music's own SMTC has no title either, so there is nothing to
  read. **This is the reason CDP mode exists**
- **Track length is best effort.** If the track is not in Amazon Music's catalog cache, no length
  is available
- **The playback position is estimated.** It is computed from the time elapsed since the track
  change, so seeking inside Amazon Music makes the position drift until the next track change
- **Removing notifications from the notification center cannot suppress the banner.** By the time
  `NotificationChanged` arrives Windows has already drawn the banner, so only the notification
  center entry can be removed. Stopping the banner itself requires the Windows-side setting
  (**Also hide track-change banners**)
- **Amazon Music's toasts do not identify their publisher.** The toast's AUMID resolves to no app,
  so `AppInfo` throws. Removal is therefore decided by "the publisher cannot be read" and "three
  lines of text with a non-empty title and artist". Another app's notification matching the same
  conditions could still be removed, so every removed notification is recorded in `bridge.log`

Both modes:

- **Nothing is published while Amazon Music is not running.** The app watches the process directly,
  so no session is left behind on either a normal exit or a forced kill. The only exception is
  during the swap to a debug-port instance, where the display is kept until a 30-45 second grace
  period elapses. That grace period only expires on time, so if you quit Amazon Music right after a
  swap, the session disappears when the grace period ends. The same applies when a swap fails
- **Seeking is not accepted.** CDP mode can *show* the playback position accurately, but there is
  no way to relay a seek request from the scrubber to Amazon Music
- Behavior with Focus Assist enabled has not been tested

## Verification status

Confirmed on real hardware (Amazon Music 9.5.2.0 / CEF 79.1.38 / Store version):

- **Track changes are followed even with Amazon Music pinned to the foreground.** Also confirmed
  that the notification artwork file's timestamp never moved during the same period, i.e. no toast
  was emitted
- The album name is the real album, not the playlist name
- Playback position and track length from CDP land on the SMTC timeline
- Artwork is fetched and displayed (from the CDN, no authentication needed)
- **Automatic swap when Amazon Music is started normally** (13 seconds from detection to a
  completed connection)
- An Amazon Music already running on another port is found via `DevToolsActivePort` and reused,
  avoiding an unnecessary restart
- Repeated launch failures give up after 3 attempts and leave a log entry
- Nothing is written to disk while `KeepArtworkCache` is off (the default)
- The bridge does not start on its own while Amazon Music is not running
- Title / artist / album / artwork capture from notifications
- Catch-up at startup: the currently playing track is reflected immediately
- Play / pause state synchronization
- Pause / Play from the bridge's session are relayed to Amazon Music
- Track length capture and its reflection on the SMTC timeline
- Producing a signed `.msix`
- The app stays resident after the log window is closed (both the x and Alt+F4 paths measured)

Not yet confirmed:

- **The bridge's session disappears when Amazon Music exits** (normal exit, forced kill,
  notifications-only mode). Implemented but not verified on hardware
- **The display is kept during the restart caused by a swap.** Implemented but not verified on
  hardware
- **`bridge.log` is written to `LocalState`.** The shipped version wrote to the read-only package
  root, so it was never actually written. Fixed but not verified on hardware
- **Banner suppression (`ShowBanner` = 0) works.** It disables MSIX registry virtualization via
  `windows.registryWriteVirtualization` before writing. Implemented but not verified on hardware
- **Bulk removal of piled-up notifications**, i.e. the cleanup when the setting is turned on later.
  Implemented but not verified on hardware
- **Session priority** (re-registering the session when Amazon Music takes the current slot) and
  its effect on scrobblers. Implemented but not verified on hardware
- Installing the signed `.msix` on a clean environment - the dev machine was verified with a
  registered layout
- Actual scrobbling with Pano Scrobbler
- The non-Store (exe) version of Amazon Music - path resolution is implemented but not verified on
  hardware. Note that the CDP launch path is Store (MSIX) only
- Metadata during podcast / video playback
- Stability over long continuous runs (multiple hours)

---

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

### Releasing (GitHub Actions)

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

#### Prereleases (beta)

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
