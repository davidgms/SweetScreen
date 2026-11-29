# Display Profiles

Small Windows tray app. It saves display settings per monitor and applies them when that monitor connects.

- Shows which display is the main display.
- Per monitor profile: resolution + refresh rate, scale (zoom), "make main display when it connects".
- Applies saved resolution and scale at startup and when a monitor connects.
- "Make main now" button and tray menu to switch the main display in one click.
- Light, dark or system theme. Optional "Start with Windows" (starts hidden in the tray).

Settings file: `%APPDATA%\DisplayProfiles\settings.xml`.

## Build

No SDK needed. It uses the C# compiler that ships with Windows (.NET Framework 4.8).

```
build.cmd
```

From WSL: `cmd.exe /c build.cmd` inside this folder.

## Checks

```
DisplayProfiles.exe --selftest          # exit code 0 = pass
DisplayProfiles.exe --dump out.txt      # writes detected monitors to out.txt
```

## Known limit

Most TVs stay "connected" when you switch them to another input or app. Windows then sends no event, so the app cannot know. See `docs/research.md` and `docs/roadmap.md`.
