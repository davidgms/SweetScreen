# Roadmap

Order follows the research in `docs/research.md`. TV detection is the critical path: without it the app cannot know when the TV is on the PC input.

## v0.1 (done, 2026-11-29)

- Tray app, monitor list, main display label.
- Per-monitor profile: resolution + refresh, scale, "make main when it connects".
- Apply at startup and on connect. "Make main now" button and tray menu.
- Light / dark / system theme. "Start with Windows".
- `--selftest`, `--dump`.

## v0.2 (done, 2026-11-29): fixes from the API review

- Main display now uses one `SetDisplayConfig` call. Old `CDS_SET_PRIMARY` path is the fallback.
- `QueryDisplayConfig` retries on error 122. A failed read no longer counts as "all monitors new".
- Scale is always re-applied after a resolution change.
- Scale value clamped to the allowed range. Interlaced modes hidden.
- Main display read from the CCD source position.

## v0.3: test on this PC (no code)

1. Use "Make main now" for the TV and for the monitor. Confirm it works on build 26300.
2. Run the experiments in `docs/research.md` section 2: confirm that a TV input switch fires no Windows event.
3. Probe the TV with `bscpylgtvcommand <tv-ip> get_current_app` and `get_power_state`. Note which `appId` shows on the PC input (expected `com.webos.app.hdmiN`).
4. Give the TV a fixed IP in the router.

Done when: we know the PC input appId and that SSAP answers.

## v0.4: LG TV detection (main goal) - built 2026-11-29, HDMI 4 switch still to confirm on the TV

- Settings: TV IP, PC input (from `getExternalInputList`), "Pair" button. Store `client-key` and pinned cert thumbprint.
- `ClientWebSocket` to `wss://<ip>:3001/`, register (signed, then unsigned retry), subscribe to foreground app + power state.
- Rule: TV power `Active` and `appId == com.webos.app.hdmiN` means TV is main. Anything else, or socket down for more than 5 s, means monitor is main. Debounce 1 s.
- Reconnect with backoff (1, 2, 5, 10, 30 s). Connect only while the TV is in the monitor list.
- Status line in the window: "TV: connected / on PC input / on Prime Video / off".

Done when: switching the TV to Prime Video makes the monitor main, and switching back makes the TV main, within 2 s.

## v0.4.1: sound follows the main display (done, 2026-11-29)

- TV main: default sound device = TV HDMI audio. Otherwise: the chosen device (H848 headset).
- Uses the undocumented IPolicyConfig (same as SoundSwitch / NirCmd). Retries ~15 s because the TV audio device appears after its screen turns on.
- Only switches when the main display changes, so a manual sound pick stays.

## v0.4.2: new UI from the design canvas (done, 2026-11-29)

- Left menu: Overview, Screens, TV and sound, Settings. TV link status card at the bottom.
- Overview answers "which screen is main and why" at a glance. Orange = main, like the icon. One orange action button.
- Screens: settings save on change (no "Save profile" button). Scale is a row of buttons.
- "Use TV now" asks the TV to switch to the PC input (SSAP `system.launcher/launch`), then the auto switch does the rest.
- Sound: "Follow the main screen" on/off.
- Owner-painted controls in `Ui.cs`. Headings use Bahnschrift (built into Windows).

## v0.5: savings and polish

- Add `WM_DEVICECHANGE` + `GUID_DEVINTERFACE_MONITOR` next to `DisplaySettingsChanged`.
- Create the window only when opened, dispose on close. `gcConcurrent=false`. Trim working set once. EcoQoS while idle.
- Per-monitor DPI-aware UI (manifest PerMonitorV2) so the window is sharp on the 200% TV.
- Optional key upgrade: use the Windows monitor unique name (type -7) so two identical monitors get separate profiles.
- Optional: Roslyn csc from `Microsoft.Net.Compilers.Toolset` for modern C# syntax.

## Later (only if needed)

- HDR on/off per profile (types 15/16, fallback 10).
- Workaround for the 24H2 200% cold-boot glitch: toggle scale once at startup if the bug shows.
- Stack change: only to .NET 10 WinForms, and only for built-in dark mode. Not planned.
- CEC adapter: only if SSAP is not usable. It limits the TV to 4K60 4:2:0.
