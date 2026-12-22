# MWatch

The Windows companion of **Maple Watch** (the web app that merged Maple Watch and Vitals) (`hub/web/maple-watch.html`). The web app does the watching: it reads the MapleStory window you share, recognises buff icons and learns their countdown. MWatch adds what a browser cannot do:

<img src="../../../../docs/screenshots/mwatch-01.png" alt="MWatch window" width="520">

## Features

### Live status and buffs
Hub, Maple Watch page, game window and start key, updated instantly, with the page's buff list, live status and recorded length.

<img src="../../../../docs/screenshots/mwatch-01.png" alt="MWatch status and buffs" width="520">

### Recording and start key
Record the selected buff, stop or cancel, and open the recordings folder. A start key begins a recording when you press it in the game.

### Alerts over the game
Draws the recast, HP and MP alerts over the game in the one alert design saved on the Maple Watch page (`design` in `/api/overlay`; buff, HP and MP alerts share it). Which parts are on, and the parse rate of the readers, are set in the page's Vitals tab and read there; MWatch only draws.

<img src="../../../../docs/screenshots/mwatch-overlay-ingame.png" alt="Alert drawn over the game" width="520">

### The watched strip
The buffs MWatch is watching, as one strip.

<img src="../../../../docs/screenshots/mwatch-watched-strip.png" alt="Watched strip" width="520">

### Tray
Close to tray, start with Windows, one instance.

Every overlay (alert, HP / MP / EXP) draws its pictures through `Services/SharpScale.cs`: whole-number factors use nearest-neighbour, any other factor (133 %, 351 %) is enlarged to the next whole step first and then brought to the exact size, so every game pixel stays a clean block.


## The overlay (overlay document v4: alerts and panels)

The Maple Watch page designs ONE overlay made of **elements** of two kinds: **alerts** (a trigger shows them: buff, HP, MP, EXP) and **panels** (always on while switched on: EXP bar, HP and MP bars, info rows, buffs row). MWatch loads it from `GET /api/overlay` (v4). A hub that only serves v3 is read through `?v=3` and migrated here (`Core/ElementMigrate.cs`); a v2-only hub keeps the old alert and vitals windows. The overlay is reloaded when `rev` changes (the `overlayconfig` event, checked again every 20 s).

- **One window.** `Services/Aura/ElementOverlay.cs` is one see-through, click-through window over the game; every element is a layer in it. A 50 ms timer evaluates the triggers; a frame is drawn only when the active set, a reading or an animation changed.
- **Layout.** `Core/ElementLayout.cs` ports `formulas/overlay-layout.mjs`: 3x3 anchor plus dx/dy, parts at one of 9 points on the icon plus ox/oy, one size per part, merged groups (row, column, grid) or individual elements. Animation: `Core/ElementAnim.cs` (start, main, finish; `formulas/overlay-anim.mjs`).
- **Triggers.** `Core/Triggers.cs` plus `Core/ElementEngine.cs`: alert sources buff, hp, mp, exp (whens include `ttl-below`, `left-below`), up to two `only` rows (exp rows may name a field), hold, hysteresis; a panel is active whenever it is on. A leaving element stays until its finish animation is done.
- **Readings.** The vitals push carries `map` ({name}) and `session` ({state, elapsedMs}); they feed the map and session rows and `only` rows.
- **Drawing.** `ElementRender.cs` places the parts; the game-look gauges, info panel, buffs row and font come from `AuraRender.cs`, `AuraInfo.cs`, `AuraBuffsRow.cs`, `GameFont.cs`.
- **Tabs.** Buffs and Vitals list the elements of that kind (read-only) with the watch area they read ("Buff watch area", "Vitals watch area", "Map watch area": `Core/WatchAreaNames.cs`, same list as `formulas/watch-area-names.json`), an On switch (a local override in `settings.json`) and Test.
- **Tests.** `MWatch.Tests` runs every frozen vector of `msclassic/apps/hub/formulas` (layout v3 and v4, anim, migration, triggers v3 and v4): `dotnet run --project MWatch.Tests -c Release`.

## How it stays safe

- The screen is captured by the web page from the window you choose to share (Windows screen capture, with your consent).
- MWatch never opens, reads or writes the game process, never hooks it and never sends clicks. The only input it can send is the opt-in key sender below.
- The start key comes from **Raw Input**: Windows gives MWatch a copy of your own key presses. The game receives them unchanged.
- Alerts are drawn in MWatch's own see-through, click-through window that never takes focus.
- It talks only to the local hub on 127.0.0.1:8770.

## Key sender (off by default)

A Maple Watch rule can ask for a key press (for example a potion at low HP). MWatch sends it with Win32 `SendInput` using scan codes (`KEYEVENTF_SCANCODE`), and only when all of this holds:

- the **Key sender** switch in the settings (gear icon, top right) is on (it is off at start and after the panic key),
- the rule's id is on the **allowed rule ids** list you typed in MWatch (the log shows the id of a refused rule so you can copy it),
- the MapleStory window is the window in front,
- the limits allow it: 1 s per rule and 20 presses a minute (the hub applies the same limits before it forwards a request),
- the key is a plain game key (letters, digits, F1-F12, Ctrl, Shift, Alt, Space, arrows, Ins/Del/Home/End/PgUp/PgDn).

Every request, sent or refused, is written to the visible log in the settings (gear icon, top right; the main window keeps the tabs Buffs, Vitals and Sessions). **Ctrl+Shift+Pause** switches the sender off at once.

Be honest about what this is: software-injected input is visible to the game (Windows marks it as injected) and may be filtered or treated as a rule violation. Hardware-level simulation (a USB HID device) is out of scope. Use it only where the game's rules allow it, at your own risk.

## How it is built

- C# on .NET 10, WinUI 3 (Windows App SDK 1.8) with Mica, unpackaged and self-contained.
- MVVM with CommunityToolkit.Mvvm (partial properties, relay commands), System.Text.Json source generation, `LibraryImport` for Windows calls.
- Live link: one Server-Sent Events stream from the hub (`/api/mwatch/events`) for page state, start-key arming and alerts. The page receives commands and key presses over the same kind of stream.
- Tray icon from H.NotifyIcon, with a native menu at the pointer.

| File | What |
|---|---|
| `App.xaml.cs` | Start-up, single instance, `--tray` start |
| `MainWindow.xaml` | The window |
| `ViewModels/MainViewModel.cs` | What the window shows, commands back to the page |
| `Services/HubClient.cs` | Event stream and POSTs to the hub |
| `Services/KeyWatcher.cs` | Raw Input start key |
| `Services/KeySender.cs` | The opt-in key sender: decision rules, scan codes, SendInput |
| `Services/AlertOverlay.cs` | The click-through alert window (v2 fallback) |
| `Services/Aura/Core/*.cs` | Pure code: v4 document, migration, triggers, layout, animation, anchor maths (tested with shared vectors) |
| `Services/Aura/ElementOverlay.cs`, `ElementRender.cs`, `ElementFeed.cs`, `ElementHost.cs` | The one overlay window, its drawing, the readings feed, the hub link |
| `Services/AppSettings.cs` | Settings in `%APPDATA%\MWatch\settings.json`, start with Windows |

## Build and install

```powershell
.\publish.ps1
```

Installs to `%LOCALAPPDATA%\Programs\MWatch` with a Start menu shortcut, and starts it. Needs the .NET 10 SDK to build.

## Tray menu

Right-click the tray icon. The menu opens at the pointer and has five entries: show the window, open the Maple Watch page in the browser, send a test alert, open the recordings folder and report a bug. Exit closes the program.

**Stack.** Front end: WinUI 3 with H.NotifyIcon for the tray. Back end: the local hub on port 8770, which serves the Maple Watch page.

<img src="../../../../docs/screenshots/mwatch-tray-menu.png" width="327" alt="MWatch tray menu with Show MWatch, Open Maple Watch page, Test alert, Open recordings, Report bug and Exit">

## Rules for changes
See `../AGENTS.md` and [`shared/UI-RULES.md`](../../../../shared/UI-RULES.md): the hub is the only data source, readings are pushed, whole-number pixel scale.
