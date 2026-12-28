# MWatch

**The Windows companion of [Maple Watch](https://github.com/or1n/or1ns-web-msclassic-maple-watch): it draws your alerts and panel over MapleStory and plays the sounds**

Maple Watch is a web page, and a web page cannot draw over a Windows program. MWatch is what puts the live overlay on the game itself.

![.NET 10](https://img.shields.io/badge/.NET_10-512BD4?style=flat-square&logo=dotnet&logoColor=white) ![C#](https://img.shields.io/badge/C%23-512BD4?style=flat-square) ![WinUI 3](https://img.shields.io/badge/WinUI_3-0078D4?style=flat-square&logo=windows&logoColor=white) [![Apache 2.0](https://img.shields.io/badge/licence-Apache_2.0-blue?style=flat-square)](LICENSE)

[What it does](#what-it-does) · [Features](#features) · [How it is built](#how-it-is-built) · [Install](#install) · [Security](#security) · [Credits](#credits-and-licence)

<img src="docs/screenshots/mwatch-overlay-ingame.png" width="900" alt="MWatch overlay over the game">

## What it does

MWatch draws what the Maple Watch page reads over the game window, so alerts are seen and heard while you play.

## Features

| Feature | What you get |
| --- | --- |
| **Overlay** | The alerts and the Vitals panel you design on the Maple Watch page, in the same backgrounds, bar styles, spacing and buff row. Changes show at once. |
| **Sounds** | Buff tones, spoken lines and HP, MP and EXP chimes, while MWatch is running. |
| **Status and buffs** | Hub, page and game window, the tracked buffs and their countdowns. |
| **Hotkeys and tray** | Reset or pause the session, close to tray, start with Windows. |
| **Window** | Settings, app size and light or dark in the bottom row, the version on the right. |

The design is saved on the Maple Watch hub, not inside MWatch, so the hub has to be running.

| Over the game | Set up in | Drawn by |
| --- | --- | --- |
| HP and MP alerts, buff alerts | Maple Watch, Alerts tab | MWatch |
| Vitals panel and the EXP cover | Maple Watch, UI tab | MWatch |

<img src="docs/screenshots/alert-hp.png" width="328" alt="HP alert over the game"> <img src="docs/screenshots/alert-mp.png" width="328" alt="MP alert over the game">

### The window

| Buffs | Vitals |
| --- | --- |
| <img src="docs/screenshots/mwatch-01.png" width="387" alt="MWatch, Buffs tab"> | <img src="docs/screenshots/mwatch-02.png" width="387" alt="MWatch, Vitals tab"> |

### Sessions

<img src="docs/screenshots/mwatch-03.png" width="387" alt="MWatch, Sessions tab">

### Tray menu

<img src="docs/screenshots/mwatch-tray-menu.png" width="160" alt="MWatch tray menu">

### The panel and what is read

<img src="docs/panel.png" width="900" alt="The vitals panel">

<img src="docs/screenshots/mwatch-watched-strip.png" width="264" alt="The status bar that is read">

## How it is built

<img src="docs/diagrams/how-it-works.svg" width="900" alt="How MWatch works">

| Layer | How |
| --- | --- |
| **App** | C# on .NET 10 with WinUI 3, unpackaged and self-contained |
| **Logic** | Pure overlay rules in `MWatch/Services/Aura/Core`, ported from the web app |
| **Data** | The design is saved on the Maple Watch hub, not in MWatch, so the hub has to be running |
| **Network** | Talks only to the hub on localhost |
| **Quality** | `dotnet run --project MWatch.Tests`, checked against the web app's vectors, from a checkout of the [suite](https://github.com/or1n/or1ns-web-apps) |

## Install

Needs Windows 10 (2004 or newer) or 11. It installs to `%LOCALAPPDATA%\Programs\MWatch` with a Start menu shortcut. Building from source needs the .NET 10 SDK:

```powershell
.\MWatch\publish.ps1
```

Every version is a GitHub release with the app as a zip. On launch the installed copy checks for a newer release and updates itself in its own window; the download is used only when its SHA-256 matches the one GitHub lists.

## Security

- The screen is captured by the web page from the window you choose to share (Windows screen capture, with your consent).
- MWatch never opens, reads or writes the game process, never hooks it and never sends clicks. The only input it can send is the opt-in key sender below.
- The game window is picked by its program, `MapleStory.exe` in the `maplestorycw` folder, plus the title text in the settings; a title alone never counts. Another program can be named in the settings, and the window picked is shown there. Windows is asked for the program's path; the game is not opened.
- The overlays sit directly above the game window: whatever covers the game covers them too. MWatch only restacks its own windows and listens to Windows events out of context. Exclusive fullscreen hides any overlay window; use windowed or borderless.
- Alerts are drawn in MWatch's own see-through, click-through window that never takes focus.
- It talks only to the hub on localhost.

### Key sender (off by default)

A Maple Watch rule can ask for a key press (for example a potion at low HP). MWatch sends it with Win32 `SendInput` using scan codes (`KEYEVENTF_SCANCODE`), and only when all of this holds:

- the **Key sender** switch in the settings (gear icon, bottom left) is on (it is off at start and after the panic key),
- the rule's id is on the **allowed rule ids** list you typed in MWatch (the log shows the id of a refused rule so you can copy it),
- the MapleStory window is the window in front,
- the limits allow it: 1 s per rule and 20 presses a minute (the hub applies the same limits before it forwards a request),
- the key is a plain game key (letters, digits, F1-F12, Ctrl, Shift, Alt, Space, arrows, Ins/Del/Home/End/PgUp/PgDn).

Every request, sent or refused, is written to the visible log in the settings (gear icon, bottom left; the main window keeps the tabs Buffs, Vitals and Sessions). **Ctrl+Shift+Pause** switches the sender off at once.

Be honest about what this is: software-injected input is visible to the game (Windows marks it as injected) and may be filtered or treated as a rule violation. Hardware-level simulation (a USB HID device) is out of scope. Use it only where the game's rules allow it, at your own risk.

Report a problem through this repository's Issues page, without screen pictures that show your character or chat.

## Related

**MSClassic suite:** [Hub](https://github.com/or1n/or1ns-web-msclassic-hub) · [Sin Builder](https://github.com/or1n/or1ns-web-msclassic-sin-builder) · [Scroll Lab](https://github.com/or1n/or1ns-web-msclassic-scroll-lab) · [Market](https://github.com/or1n/or1ns-web-msclassic-market) · [NX Portfolio](https://github.com/or1n/or1ns-web-msclassic-nx-portfolio) · [Maple Watch](https://github.com/or1n/or1ns-web-msclassic-maple-watch) · [Chrome extension](https://github.com/or1n/or1ns-web-msclassic-market-chromium-extension) · [Tray](https://github.com/or1n/or1ns-web-msclassic-tray)

[All repositories](https://github.com/or1n/or1ns-web-apps) · [Shared UI library](https://github.com/or1n/or1ns-web-shared)

## Credits and licence

Game pictures and names belong to **Nexon**. This is a fan project, not affiliated with or endorsed by Nexon.

Libraries: Windows App SDK (Microsoft), CommunityToolkit.Mvvm and H.NotifyIcon (MIT).

Code and design by or1n, under the [Apache License 2.0](LICENSE) ([NOTICE](NOTICE)). Third-party material is listed in [CREDITS.md](CREDITS.md) and keeps its own terms.

<!-- shared:begin -->
> [!NOTE]
> **How this is made.** I'm a software developer (or1n). I build and learn in the open and use AI coding assistants, mainly Claude (Anthropic), to draft, review and explain code. I design, test and decide every change myself.
<!-- shared:end -->
