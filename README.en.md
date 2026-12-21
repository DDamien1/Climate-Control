# Climate Control · Neon Arcade

[Français](README.md)

An independent Sensibo desktop controller for Windows, macOS and Stream Deck.
Not affiliated with Sensibo, Apple or Elgato. Bring your own Sensibo API key.

| Platform | Stable baseline |
| --- | --- |
| Windows | 2.4 — native WinForms dashboard and desktop widget |
| macOS | 1.2.2 — SwiftUI app, menu bar controls, native WidgetKit widget |
| Stream Deck (Windows) | 1.1 — 18 local actions |

These versions were confirmed working by the maintainer on their own devices. This repository contains source code and local build scripts, not prebuilt or notarized downloads.

## Features
Power, setpoint, supported operating modes and fan speeds, temperature and humidity, named profiles, local shutdown timer, local history and demo mode.

## Quick start

**Windows:** .NET Framework 4.8 and Windows 10/11. Run `Windows/Installer_neuf.cmd` for a fresh installation or `Windows/Installer.cmd` to upgrade an existing installation. `Windows/Construire.cmd` builds locally without installing. The new clean-install/build-only scripts have been statically checked but are not yet tested on a fresh Windows machine.

**macOS:** macOS 14+ and full Xcode 15+ compatible with your Mac. Run `bash macOS/Construire.command`, mount the resulting DMG and drag the app into Applications. Eject the disk image. Launch the app, connect Sensibo and add **Climate Control · Local** to the desktop; click **Activer / associer** in the app. Follow the [macOS guide](macOS/Lisez-moi.txt) if pairing or registration requires troubleshooting. Add the installed app under System Settings → General → Login Items & Extensions for automatic startup. Keep the menu bar process running; closing the window is fine.

**Stream Deck (Windows):** install Climate Control 2.4 first and close Stream Deck completely. Run `StreamDeck/Installer.cmd`, reopen Stream Deck and drag the desired actions onto your keys. The plugin is intended for Stream Deck 7.1+ (Node.js 24). No profiles are overwritten. macOS Stream Deck support has not been validated.

## Security
Keys are supplied at runtime and protected by Windows DPAPI or macOS Keychain. The Mac widget communicates with a loopback-only authenticated service and receives no Sensibo credential. Never publish your own credential, configuration, local history or pairing code. See [SECURITY.md](SECURITY.md).

No public reuse license has been selected yet. See the [changelog](CHANGELOG.md).
