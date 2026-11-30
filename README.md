<img src="SweetScreen.png" width="96" alt="SweetScreen icon">

# SweetScreen

Small Windows tray app. It saves display settings per monitor and applies them when that monitor connects.

- Overview page: which screen is main, why, what the TV shows, where the sound goes. One button to switch.
- Screens page, per monitor: resolution, refresh rate, scale (zoom), "make main when it connects". Saves by itself.
- Applies saved resolution and scale at startup and when a monitor connects.
- Tray menu: status, "Use TV now", "Pause auto switch". Left-click the tray icon to open the window.
- LG webOS TV: the TV screen is on (and main) only while the TV shows the PC input. Otherwise the TV screen is turned off and the monitor is main.
- Sound follows the main display: TV sound when the TV is main, your chosen device otherwise.
- Settings page: light, dark or system theme. Optional "Start with Windows" (starts hidden in the tray).

Code: `SweetScreen.cs` (settings, display APIs, entry point), `MainForm.cs` (window and logic), `Ui.cs` (palette and painted controls), `LgTv.cs`, `Audio.cs`. The UI follows the design canvas (charcoal + the icon orange).

Settings file: `%APPDATA%\SweetScreen\settings.xml`.

## Build

No SDK needed. It uses the C# compiler that ships with Windows (.NET Framework 4.8).

```
build.cmd
```

From WSL: `cmd.exe /c build.cmd` inside this folder.

## Checks

```
SweetScreen.exe --selftest          # exit code 0 = pass
SweetScreen.exe --dump out.txt      # writes detected monitors to out.txt
SweetScreen.exe --page=2            # opens on a page (0-3), for screenshots
```

## How the TV part works

Windows cannot see a TV input switch (the HDMI link stays up). SweetScreen asks the TV over the network instead (LG webOS SSAP, `wss://<tv-ip>:3001`). The TV asks once to allow the connection. See `docs/research.md` and `docs/roadmap.md`.
