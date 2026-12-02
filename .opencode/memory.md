# Project memory: SweetScreen (was display-profiles)

## Scope
Windows tray app (C# 5, .NET Framework 4.8 WinForms, built with built-in csc.exe via build.cmd).
Per-monitor profiles: resolution/refresh, DPI scale, make-main-on-connect. Light/dark UI.
Location: D:\projects\SweetScreen (WSL: /mnt/d/projects/SweetScreen). GitHub: davidgms/SweetScreen (private). Kept on D: so the exe runs without WSL.

## Agent Learnings
- 2026-11-29 | setup | User PC: AOC 27G2G4 (AOC2702) on DisplayPort, LG TV SSCR2 (GSM8184) 4096x2160 on HDMI. TV scale 200% (registry DpiValue -3 relative to recommended 300%). | Scale must be read via DisplayConfigGetDeviceInfo type -3, not Screen.Bounds (DPI-virtualized). | Use the API.
- 2026-11-29 | DPI math | rel = index(desired) + min; current = ScaleValues[-min + cur]. | Selftest covers it. | Run --selftest after edits.

- 2026-11-29 | research | Windows cannot see a TV input switch (HPD stays up). Only LG SSAP (wss://tv:3001, getForegroundAppInfo appId com.webos.app.hdmiN) can tell. | v0.4 is built on it. | See docs/research.md section 2.
- 2026-11-29 | runtime | .NET 8/9 out of support since 2026-11-10. Stay on .NET Fx 4.8. | No stack switch. | Roslyn csc NuGet if newer C# is wanted.
- 2026-11-29 | TV | Pairing with signed manifest worked on this TV. Foreground app seen: io.bettertv. HDMI 4 switch confirmed working by the user 2026-12-02 (appId com.webos.app.hdmi4). | EvaluateTv compares to it. | TV page shows what the TV shows.

## Recent Changes
- 2026-12-02: GitHub README rewritten (problem, solution table, features, setup, how it works, privacy, limits) with screenshots in docs/images. Fix: Overview buttons were hidden after a tray start (Control.Visible reads false while the form is hidden; use local flags).
- 2026-11-29: v0.4.2 UI redesign from the design canvas (claude.ai artifact, sources in temp/design). MainForm moved to MainForm.cs, painted controls in Ui.cs. New settings AudioFollow, TvName. LgTv.Launch(appId) for "Use TV now". --page=N flag for screenshots (temp/shots.sh builds and shoots every page).
- 2026-11-29: renamed to SweetScreen (exe, namespace, AppData folder with one-time settings copy from DisplayProfiles, mutex, repo). Icon SweetScreen.ico built from user image by temp/make-icon.ps1 (DIB entries <256, PNG 256), embedded via /win32icon and /resource.
- 2026-11-29: v0.4 LG TV control (LgTv.cs, SSAP wss 3001, paired, key in settings.xml) turns TV screen off/on (SetDisplayConfig without path / SDC_TOPOLOGY_EXTEND). v0.4.1 sound switch (Audio.cs, IPolicyConfig).
- 2026-11-29: v0.2 fixes from API review (SetDisplayConfig primary, QDC retry on 122, re-apply scale after mode change, clamp, skip interlaced). Research + roadmap in docs/.
- 2026-11-29: v0.1 created (UI, profiles, tray, startup, theme, --selftest, --dump).

- 2026-11-29 | UI | WinForms flat ComboBox draws a white border and arrow box. Combo.WndProc paints over them after WM_PAINT. A Painted child that covers a Card edge erases the card border: keep children inset 1-2 px. | Ui.cs | Check screenshots of every page after UI edits.
- 2026-11-29 | shell | `sleep` is blocked in this harness and `cmd.exe /c start` hangs. Launch with powershell Start-Process + Start-Sleep. | temp/shots.sh | Use it.

## Outdated Knowledge
