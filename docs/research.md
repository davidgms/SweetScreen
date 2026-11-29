# Research (2026-11-29)

Three research passes: display config APIs, TV detection, language/stack cost. Machine: Windows 11 build 26300 (Insider, past 25H2), AOC 27G2G4 on DisplayPort, LG TV SSCR2 (EDID `GSM8184`, 4096x2160, 200% scale, recommended 300%) on HDMI.

Evidence labels: **doc** = Microsoft docs or SDK header, **src** = working open-source code, **forum** = anecdote, **est** = estimate with no source.

## 1. How to perform each config

| config | API | documented? | risk | notes | source |
|---|---|---|---|---|---|
| resolution / refresh | `ChangeDisplaySettingsEx` + `DM_PELS*` / `DM_DISPLAYFREQUENCY`, `CDS_UPDATEREGISTRY` | yes | low | Physical pixels. Hz is an integer, so 59 and 60 both map to 59.94 by design. | https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw , https://support.microsoft.com/kb/2006076 |
| resolution (exact Hz) | `SetDisplayConfig` with target `vSyncFreq` rational | yes | medium | Only needed for exact 59.94 vs 60. | https://github.com/MartinGC94/DisplayConfig |
| DPI scale (zoom) | `DisplayConfigGetDeviceInfo` type -3 / `DisplayConfigSetDeviceInfo` type -4, **source** id | no | medium | Same calls the Settings app makes. Still used by maintained projects in Oct 2026. No public API exists. | https://github.com/lihas/windows-DPI-scaling-sample |
| main display | `SetDisplayConfig`, shift every source mode so the target is at (0,0), flags `SDC_APPLY \| SDC_USE_SUPPLIED_DISPLAY_CONFIG \| SDC_SAVE_TO_DATABASE` | yes ("source at 0,0 is the primary") | low | One atomic call. **Used by the app since v0.2.** | https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_source_mode |
| main display (old) | `ChangeDisplaySettingsEx` + `CDS_SET_PRIMARY` + `DM_POSITION` | yes | medium-high | 24H2 report: cannot set display 2 as primary. Kept only as fallback. | https://learn.microsoft.com/en-my/answers/questions/2197292/windows-11-enterprise-24h2-using-winapi-set-primar |
| HDR on/off (24H2+) | `GET_ADVANCED_COLOR_INFO_2` (15) + `SET_HDR_STATE` (16), **target** id | in SDK header, docs pages 404 | low-medium | Fallback on older builds: `SET_ADVANCED_COLOR_STATE` (10). | https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ne-wingdi-displayconfig_device_info_type |

### Gotchas

- DPI is relative to the "recommended" scale, and recommended depends on the current resolution. Set resolution first, then re-query and set scale. (src: lihas `DpiHelper.h`)
- DPI uses the **source** id. HDR and the monitor unique name (-7) use the **target** id. (src: lihas README, MartinGC94 `ColorInfo.cs`)
- Windows stores scale in `HKCU\Control Panel\Desktop\PerMonitorSettings\<MonitorID>\DpiValue` (signed, relative). MonitorID includes the EDID serial, so two identical monitors get different IDs. The app key (`GSM8184`) does not. (forum: https://gist.github.com/itsho/cc4f0c66d3283a6b54582fde31b70a26)
- Mode and main display persist in the CCD database, keyed by the set of connected monitors. Windows restores them on replug, but 24H2 reports show resets after reboot (NVIDIA, Fast Startup). Re-applying at startup and on connect covers this. (forum: https://mspoweruser.com/windows-11-24h2-users-complain-of-a-lot-of-display-issues-how-so)
- **24H2 200% cold-boot glitch:** after a full shutdown the screen looks too big while Settings says 200%. Toggling scale fixes it until the next shutdown. Your TV is at 200%, so this can hit you. (forum: https://techcommunity.microsoft.com/discussions/windows11/200-scaling-issue-on-24h2/4280151)
- `QueryDisplayConfig` can return 122 (buffer too small) during a topology change. Retry. **Fixed in v0.2.**
- Scale and HDR are not part of a CCD config. Apply them after topology and mode. (src: https://github.com/MartinGC94/DisplayConfig/issues/31)

### Existing tools

| tool | what it does | license | reuse |
|---|---|---|---|
| MartinGC94/DisplayConfig | PowerShell module (C#): mode, primary, DPI, HDR | MIT | Best reference for structs and logic. https://github.com/MartinGC94/DisplayConfig |
| lihas/windows-DPI-scaling-sample | DPI get/set in C++ | Unlicense | The app already mirrors it. |
| zac15987/DisplayProfileManager | WPF profile app | MIT | Apply order reference. https://github.com/zac15987/DisplayProfileManager |
| NirSoft MultiMonitorTool | CLI `/SetPrimary`, `/SetScale`, `/SetMonitors`, `/SaveConfig` | freeware, no redistribution in products | Manual fallback. https://www.nirsoft.net/utils/multi_monitor_tool.html |
| DisplayFusion | Commercial profiles, HDR toggle | paid | Not reusable. |
| DisplayMagician, GeekyEggo/windows-display-settings | Profile switchers | GPL-3.0 | Read only. GPL would apply to this code. |

## 2. Detecting "TV is on the PC input"

**Core finding:** Windows cannot see a TV input switch. The TV keeps the HDMI link (HPD) up and its EDID readable on inactive inputs. Every Windows signal (DisplaySettingsChanged, WM_DEVICECHANGE, WMI, `targetAvailable`) only fires on a real disconnect: cable pull, TV fully off with Quick Start+ OFF, or an EDID change (Deep Colour toggle, PC input icon). Only the TV knows its input.

| # | method | needs TV help? | latency | needs | fails when | evidence |
|---|---|---|---|---|---|---|
| 1 | **LG webOS SSAP** websocket, subscribe `ssap://com.webos.applicationManager/getForegroundAppInfo` (`appId = com.webos.app.hdmiN` means HDMI N) + `ssap://com.webos.service.tvpower/power/getPowerState` | yes (one pairing prompt on the TV) | push, likely under 1 s (untested) | LAN, fixed TV IP | TV deep sleep (socket closes), firmware changes | src: https://github.com/home-assistant-libs/aiowebostv , https://github.com/chros73/bscpylgtv , https://github.com/JPersson77/LGTVCompanion |
| 2 | SSAP polling every 1-2 s | yes | poll interval | LAN | same | same |
| 3 | CEC with Pulse-Eight USB-CEC adapter + libCEC | partly (SIMPLINK on) | 0.1-1 s | about USD 48 hardware | **caps link at 4K60 4:2:0 8-bit** (no HDR, no 120 Hz), TV apps may send no CEC | forum/vendor: https://www.pulse-eight.com/p/104/usb-hdmi-cec-adapter |
| 4 | GPU CEC (NVIDIA/AMD/Intel) | - | - | - | not exposed on Windows | forum: https://forums.developer.nvidia.com/t/hdmi-cec-support/31445 |
| 5 | QDC `targetAvailable`, WM_DEVICECHANGE, WMI, power GUIDs, DDC/CI | no | - | - | blind to input switch | doc + inference |

**Verdict:** SSAP subscription is the only practical way. Keep the current Windows event handler for the "TV fully off / unplugged" case. If the socket is down for more than ~5 s, treat the monitor as main.

### SSAP message shapes

- Connect `wss://<tv-ip>:3001/` (port 3000 `ws://` is removed on newer firmware). Self-signed cert: accept only for the TV IP, pin the thumbprint after first connect. Enable TLS 1.2. Read until `EndOfMessage`, buffer 64 KB.
- Register: copy `REGISTRATION_MESSAGE` from https://raw.githubusercontent.com/home-assistant-libs/aiowebostv/main/aiowebostv/handshake.py . If the TV replies `type:"error"`, retry without `signed` and `signatures` (newer firmware). Store `client-key` from the `registered` reply.
- Subscribe: `{"id":"fg_1","type":"subscribe","uri":"ssap://com.webos.applicationManager/getForegroundAppInfo"}` and read `payload.appId`.
- Power: `{"id":"pw_1","type":"subscribe","uri":"ssap://com.webos.service.tvpower/power/getPowerState"}`. `payload.state` `Active` = on. `Screen Off`, `Active Standby`, `Suspend`, `Power Off` = off.
- Inputs: `{"id":"in_1","type":"request","uri":"ssap://tv/getExternalInputList"}` to map the PC port to `HDMI_N`.

### Experiments to run on this PC

1. Log DisplaySettingsChanged, WM_DEVICECHANGE and QDC every 250 ms while switching TV input, opening Prime Video, and turning the TV off with Quick Start+ ON and OFF. Expect events only for power-off with Quick Start+ OFF.
2. Probe SSAP before writing C#: `pip install bscpylgtv`, then `bscpylgtvcommand <tv-ip> get_current_app`, `get_power_state`, `get_inputs`, `get_software_info`. Accept the prompt on the TV.
3. Measure subscribe latency and the `appId` shown on the home screen, input picker and screensaver.
4. Check signed vs unsigned register, and whether the key survives a TV reboot.

## 3. Language and stack

**.NET 8 and .NET 9 went out of support on 2026-11-10.** The installed 6/8 runtimes are unsupported. A switch would mean .NET 10. .NET Framework 4.8 is supported as long as Windows is.

| stack | idle RAM | start | size | deps | builds from WSL | verdict |
|---|---|---|---|---|---|---|
| **C# .NET Fx 4.8 WinForms (current)** | ~6-15 MB (est) | ~0.3 s (est) | 31 KB | none | yes (built-in csc) | **keep** |
| .NET 10 WinForms | ~10-20 MB (est) | ~0.4 s (est) | ~0.2 MB | Desktop Runtime 10 | yes (Linux SDK + `EnableWindowsTargeting`) | only if built-in dark mode (`Application.SetColorMode`) matters |
| .NET 10 NativeAOT WinForms | - | - | - | - | no | unsupported (no COM) |
| WPF / WinUI 3 | 25-80 MB (est) | 0.5-1 s | MBs | runtime | partly / no | too heavy |
| C++ Win32 / Rust windows-rs | 1-4 MB (est) | < 50 ms | 0.05-2 MB | none | yes (mingw-w64) | lightest, but a full rewrite |
| Rust + egui | 30-100 MB (src: https://dev.to/trystan_sarrade/how-i-took-my-rust-gui-from-135-mb-to-30-mb-by-ditching-the-gpu-2i7d) | ~0.2 s | MBs | GPU | yes | too heavy |
| AutoHotkey v2 | 2-5 MB (est) | fast | ~1 MB | AHK | yes | struct FFI error-prone |
| Python + PyInstaller | 15-40 MB (est) | 1-3 s | 8-20 MB | none | no | no |
| PowerShell + WinForms | 60-100 MB (src: https://helgeklein.com/blog/performance-footprint-of-powershell-logon-scripts/) | 1-2 s | KB | none | n/a | worst |

**Cheapest upgrade:** Roslyn `csc.exe` from the `Microsoft.Net.Compilers.Toolset` NuGet (`tasks/net472/csc.exe`) with `/langversion:latest`. Modern C# syntax, same 4.8 runtime, no install. Officially "unsupported" above C# 7.3 on .NET Framework; syntax-only features work. https://www.nuget.org/packages/Microsoft.Net.Compilers.Toolset

### Best savings for an always-on tray app

- React to events, never poll. Add `WM_DEVICECHANGE` (`RegisterDeviceNotification` + `GUID_DEVINTERFACE_MONITOR`) next to `WM_DISPLAYCHANGE`, debounced with a one-shot timer. https://learn.microsoft.com/en-us/windows/win32/devio/registering-for-device-notification
- One-shot timers only (the app already does this).
- Create the window only when opened, dispose it on close. Keep only the tray icon alive.
- `<gcConcurrent enabled="false"/>` in `app.config`: no background GC thread. https://learn.microsoft.com/en-us/dotnet/framework/configure-apps/file-schema/runtime/gcconcurrent-element
- `SetProcessWorkingSetSize(h, -1, -1)` once after startup and after the window closes. Cosmetic in Task Manager; never in a loop. https://weblog.west-wind.com/posts/2004/Jan/27/Reducing-WinForm-Memory-Footprint-with-SetWorkingSet
- EcoQoS (`SetProcessInformation` `ProcessPowerThrottling`) while idle. https://devblogs.microsoft.com/performance-diagnostics/introducing-ecoqos/
