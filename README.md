<div align="center">

<img src="pkg/Assets/Square150x150Logo.png" width="96" alt="AmazonMusic SMTC Bridge icon">

# AmazonMusic SMTC Bridge

**Get the full song info from Amazon Music into Windows' media controls.**<br>
Song title, album, artwork and a working progress bar for the Windows media flyout, FluentFlyout, Last.fm scrobblers and more.

[![Latest release](https://img.shields.io/github/v/release/Fuku856/Amazon-Music-SMTC-Bridge)](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Fuku856/Amazon-Music-SMTC-Bridge/total)](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/releases)
[![License: MIT](https://img.shields.io/github/license/Fuku856/Amazon-Music-SMTC-Bridge)](LICENSE)
![Windows 10 | 11](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6)

**English** | [日本語](README.ja.md)

[**Download**](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/releases/latest) ·
[Setup](#set-up-your-media-apps) ·
[FAQ](#troubleshooting) ·
[Report a bug](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/issues)

</div>

---

## Why?

Amazon Music for Windows tells Windows almost nothing about what is playing. The media flyout shows
no song title and no artwork, the progress bar is stuck at `0:00`, and scrobblers such as
[Pano Scrobbler](https://github.com/kawaiiDango/pano-scrobbler) have nothing to scrobble.

| | Amazon Music on its own | With this bridge |
|---|:-:|:-:|
| Song title | ❌ (usually empty) | ✅ |
| Artist | ✅ | ✅ |
| Album / album artist | ❌ | ✅ |
| Artwork | ❌ | ✅ |
| Track length and position | ❌ | ✅ |

AmazonMusic SMTC Bridge is a small tray app that runs next to Amazon Music and publishes a second
media session with the complete information. Every app that reads Windows' media controls (SMTC)
can use it.

## Features

- **Complete song info** - title, artist, album, album artist, artwork, track length and playback position
- **Works everywhere SMTC does** - the Windows media flyout, the lock screen, FluentFlyout, Pano Scrobbler and other SMTC tools
- **Play / pause buttons work** - they are passed on to Amazon Music
- **Set and forget** - starts with Windows, stays in the tray, and only shows up while Amazon Music is running
- **Optional notification cleanup** - stops Amazon Music's "now playing" notifications from piling up in Notification Center
- **English and Japanese** - follows your Windows display language
- **Free and open source** - MIT licensed, no account, no telemetry (the only download is album art from Amazon's servers)

## Requirements

- Windows 10 version 1809 or later, or Windows 11
- Amazon Music from the **Microsoft Store** (the standalone `.exe` version has not been tested yet)

## Installation

1. Go to the [**latest release**](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/releases/latest).
2. Download **`AmazonMusic-SMTC-Bridge_v<version>_install.cmd`** (you only need this one file).
3. Double-click it and approve the one administrator prompt.

The installer downloads the app, trusts its certificate, installs it and starts it. A music-note
icon appears in the tray. To update, run the installer of the newer version the same way.

On first start, Windows may ask whether the bridge can access your notifications. Allow it, unless
you plan to use **Debug port only** (see [below](#choosing-how-song-info-is-read)).

> [!NOTE]
> The app is signed with its own (self-signed) certificate rather than a paid one, which is why the
> installer has to trust the certificate first. That is the step that needs administrator rights.

<details>
<summary><b>Manual installation</b></summary>

Download the `.cer` and `.msix` files from the same release. The commands below use v1.3.0; change
the file names to match the version you downloaded.

In **PowerShell as administrator**, trust the certificate:

```powershell
Import-Certificate -FilePath .\AmazonMusic-SMTC-Bridge_v1.3.0.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

Then, in a **normal PowerShell window** (not as administrator), install the app:

```powershell
Add-AppxPackage .\AmazonMusic-SMTC-Bridge_v1.3.0.msix
```

Don't install the certificate by double-clicking the `.cer` file. The wizard puts it in the wrong
place by default and the install then fails with `0x800B0109`. If you do use the wizard, choose
**Local Machine** and then **Trusted People**.

</details>

## Set up your media apps

After installing there are **two** Amazon Music sessions: Amazon Music's own (empty) one and the
bridge's (complete) one. In every app that reads media sessions, **turn Amazon Music off and turn
AmazonMusic SMTC Bridge on**.

**Pano Scrobbler**

1. In the app list, **disable Amazon Music**. Otherwise every song is scrobbled twice.
2. **Enable AmazonMusic SMTC Bridge**. Pano Scrobbler also asks about it in a notification the first time it sees it.

**FluentFlyout**

Open **App filtering** and add `AmazonMobileLLC` to the blocklist. Type it in yourself rather than
picking "Amazon Music" from the list, because that entry would also hide the bridge.

## Usage

Once it is set up there is nothing to do. Open Amazon Music and play something; the bridge picks it
up on its own.

> [!IMPORTANT]
> In the default mode the bridge **restarts Amazon Music once** when you open it, so that it can read
> the song info. Playback starts again from the beginning of the song. If you'd rather avoid this,
> see [Choosing how song info is read](#choosing-how-song-info-is-read).

## Settings

Right-click the tray icon:

| Menu item | Default | What it does |
|---|---|---|
| Show log | | Opens the activity log. Useful for bug reports. |
| Metadata source | Automatic | How the song info is read. See below. |
| Restart with debug port | | Restarts Amazon Music now so the bridge can read it. |
| Always run with debug port | On | Restarts Amazon Music automatically when you open it. |
| Session priority | Off | Tries to stop Windows from picking Amazon Music's empty session for the media keys and flyout. It may flicker briefly. Scrobblers don't need it. |
| Remove Amazon Music track-change notifications from Notification Center | Off | Removes Amazon Music's "now playing" notifications after reading them, including the ones already piled up. |
| Also hide track-change banners | On | Used together with the item above. Turns off Amazon Music's notification banners in Windows' settings. |
| Save artwork for offline use | Off | Keeps up to 100 album covers on disk so they show up offline. |
| Language | Windows language | English or 日本語. |

The bridge starts with Windows. You can turn that off in **Settings > Apps > Startup**.

### Choosing how song info is read

| Metadata source | How it works | Good to know |
|---|---|---|
| **Automatic** (recommended) | Uses the debug port when it can, notifications otherwise | Best of both |
| **Debug port only** | Reads the song info straight from the Amazon Music window | Most accurate. Restarts Amazon Music once. |
| **Notifications only** | Reads Amazon Music's "now playing" notifications | Never restarts Amazon Music, but the song does not update while the Amazon Music window is in front, and Amazon Music's notifications must be turned on |

> [!WARNING]
> **About the debug port.** In the debug-port modes, Amazon Music runs with a developer port open.
> While it is open, any program on your PC could connect to Amazon Music and run code inside it,
> with your account signed in. The bridge uses a random port number to make this harder, but it does
> not rule it out. If that is not
> acceptable to you, choose **Notifications only**.

## Troubleshooting

<details>
<summary><b>Songs are scrobbled twice, or an empty Amazon Music player shows up</b></summary>

Amazon Music's own session is still turned on in that app. See
[Set up your media apps](#set-up-your-media-apps).
</details>

<details>
<summary><b>Amazon Music closes and reopens when I start it</b></summary>

That's expected in the default mode: the bridge restarts it with the debug port. Turn off
**Always run with debug port**, or switch the metadata source to **Notifications only**.
</details>

<details>
<summary><b>The song doesn't change while Amazon Music is in front</b></summary>

You are in notification mode, either by choice or because the debug port could not be used. Amazon
Music doesn't send notifications while its window is in focus. Use **Automatic** or
**Debug port only**, or run **Restart with debug port** from the tray menu.
</details>

<details>
<summary><b>The bridge disappeared from FluentFlyout</b></summary>

You probably have "Amazon Music" in FluentFlyout's blocklist. Replace it with `AmazonMobileLLC` and
restart FluentFlyout. If you are on bridge v1.1.0 or earlier, also update the bridge.
</details>

<details>
<summary><b>Manual install fails with <code>0x800B0109</code></b></summary>

The certificate is in the wrong store. Trust it with the `Import-Certificate` command in
[Manual installation](#installation) instead of double-clicking the `.cer` file.
</details>

<details>
<summary><b>Scrubbing the progress bar does nothing</b></summary>

Seeking isn't supported. The position is shown, but seek requests can't be passed on to Amazon Music.
</details>

Still stuck? [Open an issue](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/issues) and attach
the text from **Show log**.

## Known limitations

- Seeking from the media flyout is not supported.
- Only the Microsoft Store version of Amazon Music has been tested. The debug-port modes need the Store version.
- The bridge reads Amazon Music's internals, so a future Amazon Music update could break it. It falls back to other methods when that happens.
- Song changes can take up to 2 seconds to show up.

The full list, and what has been tested on real hardware, is in
[How it works](docs/TECHNICAL.md).

## Uninstalling

1. If you turned on **Remove Amazon Music track-change notifications from Notification Center**,
   turn off **Also hide track-change banners** first. Otherwise Amazon Music's notification banners
   stay turned off after the bridge is gone.
2. Uninstall **AmazonMusic SMTC Bridge** from **Settings > Apps > Installed apps**.
3. Optional: remove the `AmazonMusicSmtc` certificate from **Local Machine > Trusted People**
   (run `certlm.msc`).

Undo the media app changes from [Set up your media apps](#set-up-your-media-apps) as well.

## Building from source

You need the .NET 10 SDK and Developer Mode turned on.

```powershell
.\tools\build-dev.ps1
```

Packaging, releases and signing are covered in the [developer guide](docs/DEVELOPMENT.md).

## Contributing

Bug reports and pull requests are welcome. For a bug, please include your Windows version, Amazon
Music version, the metadata source you use, and the text from **Show log**.

## License

[MIT](LICENSE)

This project is not affiliated with or endorsed by Amazon. Amazon Music is a trademark of
Amazon.com, Inc. or its affiliates.
