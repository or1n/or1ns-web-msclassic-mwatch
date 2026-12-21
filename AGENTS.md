# Agent rules: MWatch (native overlay, C#/.NET)

Read first: `../../../shared/UI-RULES.md` and `../../AGENTS.md`. Build with `MWatch/publish.ps1 -BuildOnly`, install with `publish.ps1`; commit only the source.
- MWatch reads nothing from the game: HP, MP, EXP and buffs come from the hub (readings pushed over `/api/mwatch/events`, polling only as a fallback).
- The overlay design (positions, sizes, buffs row) is the one saved on the Maple Watch page; MWatch and the web overlay must agree (`vitals-layout.mjs` and `VitalsOverlay.cs` use the same arithmetic).
- Draw with whole-number pixel scale and the game's own sprites and fonts; click-through, no focus, never block the window thread with network calls.
- No secrets in the app; the hub write token is read from the user data folder only.

## Progress reporting
Follow the progress rhythm and format in the root `AGENTS.md` (../../../AGENTS.md): status at the start, every 60 s and every 10 %, with done / partly done / not done, % per task and subtask, now, next and blockers.
