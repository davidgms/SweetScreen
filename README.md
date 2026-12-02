<p align="center">
  <img src="SweetScreen.png" width="112" alt="SweetScreen icon">
</p>

<h1 align="center">SweetScreen</h1>

<p align="center">
  A small Windows tray app that keeps one PC, one monitor and one TV in sync.<br>
  When the TV shows the PC, the TV is your screen. When it does not, the monitor is.
</p>

<p align="center">
  <img src="docs/images/overview-dark.png" width="720" alt="SweetScreen overview page, dark theme">
</p>

---

## The problem

My PC has two screens:

- A gaming **monitor** on DisplayPort (1920x1080, 144 Hz, 100% scale).
- An **LG TV** on HDMI 4 (4K, best at 200% scale).

I want both to stay plugged in. Sometimes I use the PC on the TV, and sometimes I watch Netflix or Prime Video on the TV and use the PC on the monitor.

Windows does not handle this well:

1. **Windows cannot see the TV change input.** When I switch the TV to Netflix, the HDMI cable stays connected and the TV still answers as a display. For Windows, nothing changed.
2. **So the PC keeps using a screen that nobody sees.** The main screen, new windows, the mouse and the taskbar can stay on the TV while the TV shows Netflix.
3. **Sound goes to the wrong place.** The TV's HDMI sound stays the default device, so I hear nothing in my headset.
4. **I had to fix it by hand every time.** I pressed Win+P, changed the main display, and changed the sound device. Then I did it all again when I went back to the PC input.
5. **Each screen needs its own settings.** The TV needs 200% scale to be readable. The monitor needs 100%. Windows sometimes resets them when a screen comes back.

## What SweetScreen does

SweetScreen runs in the tray and talks to the TV over your home network. It knows what the TV shows, and it sets up Windows to match:

| The TV shows | Screens | Main screen | Sound |
|---|---|---|---|
| **The PC input (HDMI 4)** | TV screen on, extended | TV | TV (HDMI audio) |
| **Anything else** (Netflix, Prime Video, home screen, TV off) | TV screen turned off in Windows | Monitor | Your PC device (for example, a headset) |

You do not press anything. Change the input with the TV remote and the PC follows in a few seconds.

## Features

- **Automatic TV switch.** Detects the TV input with the LG webOS network API. It does not need a cable, an adapter or HDMI-CEC.
- **The TV screen really turns off in Windows.** When the TV does not show the PC, Windows uses only the monitor. Windows, the mouse and the taskbar cannot get lost on the TV.
- **Sound follows the main screen.** You pick one sound device for "TV is main" and one for "monitor is main". If you choose a sound device yourself, SweetScreen keeps it until the main screen changes again.
- **Settings for each screen.** Resolution, refresh rate, scale (zoom) and "make main when it connects". SweetScreen applies them at startup and each time that screen comes back.
- **One-click actions.** "Use TV now" tells the TV to change to the PC input and makes the TV main. You can also pause the auto switch.
- **Tray menu.** Shows the main screen, what the TV shows and where the sound goes, with quick actions.
- **Simple UI.** Light, dark or system theme. The window has a fixed size and works on high-DPI screens.
- **Small and local.** One small `.exe` with no installer and no runtime to install. It talks only to your TV.

## Screenshots

| Overview (light) | Screens |
|---|---|
| <img src="docs/images/overview-light.png" alt="Overview page, light theme"> | <img src="docs/images/screens.png" alt="Screens page with resolution, refresh rate and scale"> |

| TV and sound |
|---|
| <img src="docs/images/tv-and-sound.png" alt="TV link and sound settings"> |

On the Overview, orange means "this is the main screen", like the monitor in the icon. Gray or "OFF" means the screen is not in use.

## Requirements

- Windows 10 or 11. .NET Framework 4.8 is already part of Windows.
- For the TV part: an **LG webOS TV** on the same network as the PC.
- Recommended: give the TV a fixed IP in your router, so its address does not change.

The screen settings and the sound switch work without a TV.

## Get started

1. **Build** (no SDK needed, see below) or take `SweetScreen.exe` from a build.
2. **Run** `SweetScreen.exe`. The icon appears in the tray. Click it to open the window.
3. Open **TV and sound**:
   - Type the TV's IP address and press Enter.
   - The TV shows a prompt. **Accept it with the TV remote** (you do this only once).
   - Choose the HDMI port that the PC is plugged into.
   - Choose the sound device for "TV is main" and for "monitor is main".
4. Open **Screens** to set the scale and resolution of each screen, for example 200% for the TV. Changes save automatically.
5. Open **Settings** and turn on **Start with Windows**, so it is always running.

Now switch the TV input with the remote and watch the PC follow.

## How it works

| Part | How |
|---|---|
| Know what the TV shows | LG webOS SSAP over a WebSocket (`wss://<tv-ip>:3001`). SweetScreen subscribes to the foreground app and power state. The PC input is the app `com.webos.app.hdmiN`. |
| Change the TV input | SSAP `ssap://system.launcher/launch` with the HDMI app id. |
| Turn the TV screen off and on | Windows CCD API: `SetDisplayConfig` without the TV path turns it off. `SDC_TOPOLOGY_EXTEND` turns it back on. |
| Set the main screen | `SetDisplayConfig`, which moves every screen so that the main one is at 0,0. `ChangeDisplaySettingsEx` is the fallback. |
| Resolution and refresh rate | `ChangeDisplaySettingsEx`. |
| Scale (DPI) | `DisplayConfigGetDeviceInfo` / `DisplayConfigSetDeviceInfo` with the DPI types that Windows Settings uses. These are not documented. |
| Default sound device | Core Audio `IMMDeviceEnumerator` to list devices, `IPolicyConfig` to set the default. This is not documented, and SoundSwitch and NirCmd use it too. |
| Find screens again | Each screen has a key from its EDID (for example `GSM8184`), so settings stay with the same screen on any port. |

There are small safety rules:

- SweetScreen never turns off the last screen.
- It waits a short time for network drops, and for TV menus while the TV changes input.
- It tries the sound switch again for a few seconds, because the TV's sound device appears after its screen turns on.

More detail, with the options and the reasons: [`docs/research.md`](docs/research.md). Plan and status: [`docs/roadmap.md`](docs/roadmap.md).

## Privacy and security

- SweetScreen connects only to the TV IP that you type. It sends nothing to the internet.
- The TV uses a self-signed certificate. SweetScreen accepts it only for that TV IP.
- The pairing key from the TV and all settings are in `%APPDATA%\SweetScreen\settings.xml` on your PC.

## Build

No SDK is needed. The build uses the C# compiler that is part of Windows (.NET Framework 4.8):

```
build.cmd
```

From WSL: `cmd.exe /c build.cmd` in the project folder.

### Command line

```
SweetScreen.exe                 open the window
SweetScreen.exe --tray          start hidden in the tray (used by "Start with Windows")
SweetScreen.exe --page=2        open on a page (0 Overview, 1 Screens, 2 TV and sound, 3 Settings)
SweetScreen.exe --selftest      check struct sizes and scale math, exit code 0 = pass
SweetScreen.exe --dump out.txt  write the screens and sound devices it finds to out.txt
```

### Code

| File | What it has |
|---|---|
| `SweetScreen.cs` | Settings, Windows display APIs, entry point |
| `MainForm.cs` | The window, the tray menu, and the TV, screen and sound logic |
| `Ui.cs` | Colors, fonts and the painted controls (toggles, segmented buttons, screen tiles) |
| `LgTv.cs` | LG webOS client (pairing, subscriptions, input launch, reconnect) |
| `Audio.cs` | List the sound devices and set the default |

## Limits

- The TV link works only with **LG webOS** TVs. Other TV brands need their own network API.
- The scale and default-sound APIs are not documented. A Windows update can change them.
- The Overview shows two screens (the TV and one monitor). A third screen appears on the Screens page and in the tray menu.
- You can change the TV's settings only while its screen is on.
