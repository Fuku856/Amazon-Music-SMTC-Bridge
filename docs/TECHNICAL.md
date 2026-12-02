# How it works

[English](TECHNICAL.md) | [日本語](TECHNICAL.ja.md)

Technical background for [AmazonMusic SMTC Bridge](../README.md): what Amazon Music leaves out, how the bridge fills it in, every known limitation, and what has been verified on real hardware.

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

## Metadata sources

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

## About session priority

Windows picks one SMTC session as the "current" one - the session media keys, the Windows media
flyout and many SMTC consumers act on. There is no API to choose it. When **Session priority** is
turned on and Windows hands the current session to Amazon Music's own (empty) session, the bridge
briefly unregisters and re-registers its session so that it becomes the most recent source again.

This is best effort and **off by default**: the media UI may flicker for a moment, and Amazon Music
can take the slot back on a later playback event. Tools that let you pick apps individually, such as
Pano Scrobbler, read every session and do not need it.

## About the debug port (important)

With CDP enabled, Amazon Music runs with `--remote-debugging-port`. In that state **any process on
the same PC can connect to Amazon Music's renderer without authentication and run arbitrary
JavaScript in your signed-in session.**

As a mitigation, instead of the customary 9222 the app picks a random port from the dynamic range
on first run and saves it to `settings.json`. This is a **mitigation, not a fix** - a port scan plus
`/json/version` can still identify it. If that is not acceptable to you, choose `Notifications only`.

## Why `AmazonMobileLLC` in FluentFlyout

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

## Limitations in detail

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
