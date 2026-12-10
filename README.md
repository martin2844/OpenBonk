# OpenBonk

[![Release](https://img.shields.io/github/v/release/martin2844/OpenBonk?include_prereleases&label=release&color=ff9f0a)](https://github.com/martin2844/OpenBonk/releases)
[![Status: beta](https://img.shields.io/badge/status-beta-8b5cf6)](https://github.com/martin2844/OpenBonk/releases)
[![Android 8.0+](https://img.shields.io/badge/Android-8.0%2B-3ddc84?logo=android&logoColor=white)](#start-playing)
[![Content mods: experimental](https://img.shields.io/badge/content%20mods-experimental-8b5cf6)](docs/MODDING.md)
[![Lua mods: experimental](https://img.shields.io/badge/Lua%20mods-experimental-5468ff?logo=lua&logoColor=white)](docs/MODDING.md)
[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-support-ffdd00?logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/martin2844)

**Play Megabonk on Android with a native launcher, controller or touch input, a PC-style 16:9 render mode and a mod catalog with maps, bosses, characters and Lua weapons.**

OpenBonk is an unofficial community project in beta. Bring your own compatible Steam copy of Megabonk: the launcher prepares its data on your Android device.

[Download the beta](https://github.com/martin2844/OpenBonk/releases) · [Installation guides](#installation-guides) · [Install with an AI agent](#install-with-an-ai-agent) · [Mods](#mods) · [Display and performance](#display-and-performance) · [Build from source](docs/BUILD_QUICKSTART.md) · [Report a problem](https://github.com/martin2844/OpenBonk/issues) · [Support](#support-the-project)

## Support the project

If you enjoy OpenBonk and would like to support its development, you can [buy Martin a coffee](https://buymeacoffee.com/martin2844).

## Launcher

![OpenBonk's Game tab showing verified game files, profile import and export, and the installed version](docs/screenshots/launcher.png)

| Controls | Mod catalog |
| --- | --- |
| ![The Controls tab with touch and controller options](docs/screenshots/launcher-controls.png) | ![The paginated mod catalog in the OpenBonk launcher](docs/screenshots/launcher-mods.png) |

![Game resolution, scale and PC-style 16:9 aspect settings](docs/screenshots/launcher-settings.png)

The launcher handles the whole device-side flow: it verifies and migrates the prepared game data, keeps a save profile you can export and restore, applies the display and performance settings before the game starts, and manages mods from a curated catalog.

## What's in the beta

- **Native Android launcher** in English and Spanish, with game-data import and migration, profile export/import, update checks and mod management.
- **Touch or controller**: on-screen sticks and buttons with a layout editor (visibility, opacity, snapping and saved profiles) or a gamepad.
- **Render resolution and PC aspect**: choose a scale or a fixed height, plus a **16:9 (PC)** mode that keeps the desktop framing on tall 20:9 phones.
- **Mod catalog**: installed first, one-tap **Update** when a newer version exists, and content mods are enabled automatically after installing or updating.
- **Content mods (API 4)**: procedural maps with streetscapes, stage environments, custom enemies and bosses, rewards and level-4 attack options such as elemental volleys.
- **Lua mods (API 1–3)**: stat hooks, items, characters and weapons, including the charged Thunderbolt in the Pikachu mod.
- **Built-in QA probes**: intent-gated checks that drive real runs and verify encounters, bosses, rewards, saves, mods and rendering on an emulator.

## Start playing

1. Download `OpenBonk.apk` from the newest [beta release](https://github.com/martin2844/OpenBonk/releases).
2. Create a ZIP containing the `Megabonk_Data` folder from your own compatible Steam installation. The ZIP must be no larger than **1 GiB**; the guide explains how to create a smaller ZIP if necessary.
3. Copy `OpenBonk.apk` and your private game-data ZIP to Android. Install and open the APK, choose **Megabonk game files ZIP**, and wait for **Data ready**.
4. Choose **Touch** or **Controller** in **Controls**, then return to **Game** and press **Play**.

OpenBonk requires **64-bit Android 8 or later**. It has been tested on a Retroid Pocket 5, an iPlay 70 mini Pro and a Xiaomi phone. Device compatibility is still being established. Back up existing progress before replacing or uninstalling an app.

Install newer official APKs over your existing app to keep your profile. The launcher migrates the previous version's game data and clears the Unity metadata cache on the normal **Play** path, so always start the game from the launcher after an update. A ZIP saved with **Export profile** can also be restored with **Import profile ZIP** on a newer release. Keep a pre-update export if you plan to return to an older build.

![OpenBonk gameplay in Forest using touch controls](docs/screenshots/gameplay.png)

## Installation guides

Choose a guide for detailed instructions on Steam data, installation, progress backups and troubleshooting. The guides may link to an older helper ZIP: install the APK from the newest release above. Translations other than English and Spanish are machine-generated from the English guide; please report unclear instructions.

| | | |
| --- | --- | --- |
| [English](docs/install/en.md) | [Español](docs/install/es.md) | [Español (Latinoamérica)](BETA_TESTER_GUIDE.md) |
| [Čeština](docs/install/cs.md) | [Deutsch](docs/install/de.md) | [Français](docs/install/fr.md) |
| [Italiano](docs/install/it.md) | [日本語](docs/install/ja.md) | [한국어](docs/install/ko.md) |
| [Polski](docs/install/pl.md) | [Português](docs/install/pt.md) | [Русский](docs/install/ru.md) |
| [ไทย](docs/install/th.md) | [Türkçe](docs/install/tr.md) | [Українська](docs/install/uk.md) |
| [简体中文](docs/install/zh-Hans.md) | [繁體中文](docs/install/zh-Hant.md) | |

## Install with an AI agent

Have a coding agent on your computer? Connect your Android device by USB and paste the prompt below into your agent. USB debugging is optional: the agent can guide you through enabling it, or help you install using file transfer without it. What it can automate depends on your computer, device and agent permissions.

```text
Help me install and launch OpenBonk on my Android device. Work through the
steps with me and do whatever you can directly on this computer.

Read https://github.com/martin2844/OpenBonk and the installation guide for my
language. Detect my operating system, find my own compatible Megabonk Steam
installation and download the official beta package linked by the project.
Use the guide to create the game-data ZIP, including the size-limited helper
if needed. Keep my game files, ZIPs, profile and account details private;
do not upload or share them.

Check for a connected Android device. If ADB is available and my device has
authorized USB debugging, use it where appropriate to transfer the APK and
ZIP and install or launch the app. If authorization is pending, explain the
on-device prompt. Do not assume debugging is enabled or try to bypass it.

If debugging is off, offer me a choice: guide me through enabling Developer
options and USB debugging on my Android device and authorizing this computer,
or continue without debugging. Explain that the settings can vary by device.
If ADB is missing, help me install Android platform tools if I choose that route.

Without debugging, use USB file transfer (MTP) if accessible and walk me through
unlocking the device, selecting File transfer, copying the files if necessary,
installing the APK and approving Android's prompts. If USB transfer is
unavailable, suggest a local transfer method and guide me.

Help me choose touch or controller, import the Steam ZIP in the launcher, wait
for Data ready and start the game. Ask me to perform any step that requires
interaction on the device. Preserve existing installations and saves: help me
back up progress before any replacement or uninstall, and ask before removing
anything. If a step fails, explain what happened and help me troubleshoot.
```

## Touch controls

For physical inputs, see [controller configuration and mouse controls](docs/CONTROLLER_AND_MOUSE.md). Since 0.1.42-beta, **Launcher → Controls → Controller tap / hold** also supports separate normal/hold actions and configurable turbo timing. Custom rules are off by default.
If Android rejects the APK, see [installation errors / paquete no válido](docs/INSTALL_ERRORS.md).

The beta includes an in-game layout editor with individual visibility and opacity, grid snapping, saved profiles and optional auto-run. Tap **Edit** at the bottom of the game screen to open it, then tap **Done** to return to play. See the [touch controls guide](docs/TOUCH_CONTROLS.md).

Touch controls follow the same actions as a controller, including **Aim**, which the charged weapons use. The overlay hides while menus or reward windows are open.

## Display and performance

Open **Settings → Game resolution** in the launcher:

- **Game** keeps the game's own resolution selection; **Native**, **75%** and **50%** scale the whole screen, and **540p / 720p / 1080p / 1440p** set a fixed height. A custom height from 240 to 2160 is also available.
- **Screen / 16:9 (PC) / 4:3** chooses the render aspect. **16:9 (PC)** renders a 16:9 backbuffer at the selected height (for example 1280×720) and lets the display stretch it to fill a tall phone, so menus, HUD and gameplay keep the desktop framing instead of looking small on a 20:9 panel.

The launcher applies these settings before the first scene. Lower heights help on weaker GPUs; the 16:9 mode trades a little horizontal stretch for the PC layout.

## Mods

Open **Mods** in the launcher and choose **Browse mods** or **Import ZIP**.

- The catalog lists **installed mods first**. An installed mod with a newer catalog version shows **Update**; one tap downloads, verifies the size and SHA-256, replaces it and leaves it **enabled**.
- **Content mods** (maps, enemies, bosses, characters) are enabled automatically when installed or updated. **Lua mods** keep the default declared in their manifest; legacy packages without a version show **✓ Installed** and can be replaced from the mod details dialog.
- **Manage mods** still lets you enable or disable any installed mod and restore the previous version.

Examples in this repository:

- [Map Scanner](mods/map-scanner/) — included, disabled by default, since 0.1.40-beta. Search Forest/Desert starting maps by interactable counts or score from **Pause → Map Scanner**.

- [Distrito Nimbo / Nimbo District](mods/distrito-nimbo/) — a procedurally generated Japanese neighborhood with hillside streets, shops, vending machines, gachapon, lanterns, moai shrines, Mewtwo bald-head statues, ten animated Pokémon species and three huge bosses that throw elemental volleys.
- [Pikachu](mods/pikachu/) — an API 3 character with the charged **Thunderbolt**: five seconds of charge, then press **Aim** to discharge blue lightning around Pikachu.
- [President Peluka](mods/president/) — a suited president with a huge mane and a **Chainsaw** that sweeps everything in front of him, adds Bloodmark and splashes blood. His **No Inflation** passive stops credit cards from raising prices and makes every purchase raise prices 20% less.
- [Retry](mods/retry/), [Lucky Tome](mods/lucky-tome/), [Offer Tools](mods/offer-tools/) and other small stat and item mods.

![Nimbo District's Shrine of Balance using the stone Mewtwo statue](docs/screenshots/nimbo.png)

The Lua interface is under development. It offers specific stat hooks and experimental content callbacks; it does not yet expose every game system or provide automatic compatibility with other recomp projects. Package IDs, supported hooks and limits are documented in the [modding guide](docs/MODDING.md). Install mods from sources you trust: the current sandbox is not a security boundary.

## Source and development

The repository contains reconstructed C# game scripts, the Android launcher and import code, a native Lua bridge, shaders, authoring tools and 250+ intent-gated QA probes. The code is a reconstruction, not a byte-for-byte decompilation.

- [Local build quickstart](docs/BUILD_QUICKSTART.md) — create a private research APK using compatible local game files and the required tools.
- [Build status and limitations](docs/BUILDING.md) — dependencies, verification results and known gaps.
- [Unity source](unity/OpenBonk/Assets/) · [Lua runtime](native/lua/) · [Mod examples](mods/) · [Preparation tools](tools/)

Building Android requires a compatible local Steam installation, Unity 2023.2 with Android support, AssetRipper, the NDK and other dependencies; generated game data, the game OBB and signing keys are not included. A fresh clone has produced a playable Android build, but the exact published APK has not yet been independently rebuilt from scratch. See [Android build instructions](docs/BUILDING.md).

## Privacy and attribution

Keep your Steam game-data ZIP, profile, signing keys and account information private. The launcher requests Internet access to check the OpenBonk update manifest and mod catalog on GitHub, and downloads only what you choose to install. It checks for updates periodically; Android asks for confirmation before installing an APK. Steam game data and profiles are not uploaded. Android system backup may include app data depending on device settings. A Feedback button opens GitHub Issues in your browser; it does not send a report automatically.

OpenBonk is not affiliated with or endorsed by Megabonk or its developer. Game-derived code, shaders, assets and third-party components have differing provenance; distribution rights and a complete license inventory have not yet been established. Pokémon and Pikachu belong to their respective rights holders. See the [Pikachu notes](mods/pikachu/README.md) for model attribution and provenance.
