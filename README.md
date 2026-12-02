<p align="center">
  <img src="SweetScreen.png" width="112" alt="SweetScreen icon">
</p>

<h1 align="center">SweetScreen</h1>

<p align="center">
  A small Windows tray app that manages all the screens on your PC: monitors, TVs, projectors, or any device that shows the PC image.<br>
  Each screen keeps its own settings, the right screen becomes the main one, and the sound follows it.
</p>

<p align="center">
  <img src="docs/images/overview-dark.png" width="720" alt="SweetScreen overview page, dark theme">
</p>

<p align="center">
  <a href="LICENSE">MIT License</a> · Windows 10 / 11 · no installer
</p>

---

## The problem

Windows treats all your screens the same, and it forgets what each one needs. With more than one screen you often have to fix things by hand:

1. **Each screen needs its own settings.** A 4K TV needs 200% scale to be readable, and a gaming monitor needs 100% at 144 Hz. When a screen disconnects and comes back, Windows can reset its resolution, refresh rate or scale.
2. **The main screen is often the wrong one.** You plug in a screen and want it to be main, but Windows keeps the old one. The taskbar, new windows and the mouse stay on the screen you do not look at.
3. **Sound does not follow the screen.** When you move to another screen, the sound stays on the old device (for example, the HDMI audio of a TV that you do not use now).
4. **A TV is a special case.** When a TV changes to Netflix or another input, its HDMI cable stays connected. Windows cannot see the change, so it keeps using a screen that nobody sees.

I had all of these problems with one PC, a gaming monitor on DisplayPort and an LG TV on HDMI. Each time I changed screens, I pressed Win+P, changed the main display, changed the scale, and changed the sound device. SweetScreen does all of this for me now.

## What SweetScreen does

SweetScreen runs in the tray and watches your screens:

- **It remembers each screen.** It saves resolution, refresh rate, scale and "make main when it connects" for each screen, and applies them each time that screen comes back.
- **It chooses the main screen.** A screen that you mark as "make main" becomes the main screen when it connects. A linked TV becomes the main screen only while it shows the PC.
- **It moves the sound.** When the main screen changes, the default sound device changes with it.
- **It shows everything in one place.** The Overview shows which screen is main and why, what the TV shows, and where the sound goes, with one button to switch.

## How it works with monitors

This works with any screen that Windows sees: monitors, TVs, projectors, portable screens, capture devices and dummy plugs. You do not need a special cable or brand.

1. Open **Screens** and choose a screen.
2. Set its **resolution**, **refresh rate** and **scale**, or leave them as "Keep".
3. Turn on **Make main when it connects** if this screen should become the main screen when you plug it in or turn it on.
4. Changes save automatically. Click **Apply now** to use them now.

After that:

| When | SweetScreen |
|---|---|
| SweetScreen starts | Applies the saved resolution, refresh rate and scale to each connected screen. |
| A screen connects or comes back | Applies its settings. If it is marked "make main", makes it the main screen. |
| The main screen changes | Changes the default sound device (see [Sound](#sound)). |

SweetScreen knows each screen by the ID in its EDID (for example `AOC2702` or `GSM8184`). Its settings stay with that screen, even on another port or cable.

## How it works with TVs

A TV needs one more step, because Windows cannot see when the TV changes input. SweetScreen asks the TV itself over your home network.

1. Open **TV and sound**, type the TV's IP address and press Enter.
2. The TV shows a prompt. **Accept it with the TV remote** (you do this only once).
3. Choose the HDMI port that the PC is plugged into.
4. Turn on **Auto switch** on the Overview.

Then:

| The TV shows | TV screen in Windows | Main screen | Sound |
|---|---|---|---|
| **The PC input** (for example, HDMI 4) | On, extended | TV | TV sound device |
| **Anything else** (Netflix, Prime Video, home screen, TV off) | Off | Your other screen | Your other sound device |

You do not press anything. Change the input with the TV remote and the PC follows in a few seconds. **Use TV now** tells the TV to change to the PC input. You can pause the auto switch from the Overview or the tray menu.

The TV link works with **LG webOS** TVs now. A TV of another brand still works as a normal screen (the monitor features above), without the input detection.

## Sound

On **TV and sound**, choose one sound device for "TV is main" and one for "monitor is main". When the main screen changes, SweetScreen sets that device as the Windows default.

If you choose a sound device yourself, SweetScreen keeps it until the main screen changes again. Turn off **Follow the main screen** to stop the sound switch.

## Screenshots

| Overview (light) | Screens |
|---|---|
| <img src="docs/images/overview-light.png" alt="Overview page, light theme"> | <img src="docs/images/screens.png" alt="Screens page with resolution, refresh rate and scale"> |

| TV and sound |
|---|
| <img src="docs/images/tv-and-sound.png" alt="TV link and sound settings"> |

On the Overview, orange means "this is the main screen", like the monitor in the icon. Gray or "OFF" means the screen is not in use.

## More features

- **Tray menu.** Shows the main screen, the TV state and the sound device, with "Use ... now" for each screen and "Pause auto switch".
- **Light, dark or system theme.** The window has a fixed size and works on high-DPI screens.
- **Start with Windows.** Starts hidden in the tray.
- **Small and local.** One small `.exe`, no installer, no runtime to install. It sends nothing to the internet.

## Requirements

- Windows 10 or 11. .NET Framework 4.8 is already part of Windows.
- For the TV link: an LG webOS TV on the same network as the PC. Give the TV a fixed IP in your router, so its address does not change.

## Get started

1. **Build** (no SDK needed, see [Build](#build)) or take `SweetScreen.exe` from a build.
2. **Run** `SweetScreen.exe`. The icon appears in the tray. Click it to open the window.
3. Set up your screens on **Screens**, and your TV and sound on **TV and sound**.
4. Open **Settings** and turn on **Start with Windows**, so it is always running.

## How it works inside

| Part | How |
|---|---|
| Find screens | Windows CCD API (`QueryDisplayConfig`, `DisplayConfigGetDeviceInfo`). The key comes from the EDID in the device path. |
| Notice changes | `SystemEvents.DisplaySettingsChanged`, with a short wait so that Windows can finish the change. |
| Set the main screen | `SetDisplayConfig`, which moves every screen so that the main one is at 0,0. `ChangeDisplaySettingsEx` is the fallback. |
| Resolution and refresh rate | `ChangeDisplaySettingsEx`. |
| Scale (DPI) | `DisplayConfigGetDeviceInfo` / `DisplayConfigSetDeviceInfo` with the DPI types that Windows Settings uses. These are not documented. |
| Turn a screen off and on | `SetDisplayConfig` without that screen's path turns it off. `SDC_TOPOLOGY_EXTEND` turns it back on. |
| Default sound device | Core Audio `IMMDeviceEnumerator` to list devices, `IPolicyConfig` to set the default. This is not documented, and SoundSwitch and NirCmd use it too. |
| Know what the TV shows | LG webOS SSAP over a WebSocket (`wss://<tv-ip>:3001`). SweetScreen subscribes to the foreground app and power state. The PC input is the app `com.webos.app.hdmiN`. |
| Change the TV input | SSAP `ssap://system.launcher/launch` with the HDMI app id. |

There are small safety rules:

- SweetScreen never turns off the last screen.
- It waits a short time for network drops, and for TV menus while the TV changes input.
- It tries the sound switch again for a few seconds, because a TV's sound device appears after its screen turns on.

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
| `MainForm.cs` | The window, the tray menu, and the screen, TV and sound logic |
| `Ui.cs` | Colors, fonts and the painted controls (toggles, segmented buttons, screen tiles) |
| `LgTv.cs` | LG webOS client (pairing, subscriptions, input launch, reconnect) |
| `Audio.cs` | List the sound devices and set the default |

## Limits

- Input detection works only with **LG webOS** TVs. Other TVs work as normal screens.
- The sound switch has two choices: "TV is main" and "monitor is main". It does not have one sound device for each screen yet.
- The Overview shows two screens. All screens appear on the Screens page and in the tray menu.
- You can change a screen's settings only while it is connected and on.
- The scale and default-sound APIs are not documented. A Windows update can change them.

## License

[MIT](LICENSE)
