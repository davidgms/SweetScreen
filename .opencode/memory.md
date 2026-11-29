# Project memory: display-profiles

## Scope
Windows tray app (C# 5, .NET Framework 4.8 WinForms, built with built-in csc.exe via build.cmd).
Per-monitor profiles: resolution/refresh, DPI scale, make-main-on-connect. Light/dark UI.
Location: D:\projects\display-profiles (WSL: /mnt/d/projects/display-profiles). Kept on D: so the exe runs without WSL.

## Agent Learnings
- 2026-11-29 | setup | User PC: AOC 27G2G4 (AOC2702) on DisplayPort, LG TV SSCR2 (GSM8184) 4096x2160 on HDMI. TV scale 200% (registry DpiValue -3 relative to recommended 300%). | Scale must be read via DisplayConfigGetDeviceInfo type -3, not Screen.Bounds (DPI-virtualized). | Use the API.
- 2026-11-29 | DPI math | rel = index(desired) + min; current = ScaleValues[-min + cur]. | Selftest covers it. | Run --selftest after edits.

## Recent Changes
- 2026-11-29: v0.1 created (UI, profiles, tray, startup, theme, --selftest, --dump).

## Outdated Knowledge
