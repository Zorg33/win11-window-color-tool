# DarkFrame — design

**Date:** 2026-06-24
**Status:** Approved

## Problem

On Windows 11, some apps (notably PuTTY) render a bright/white title bar and
window border even when the system is set to dark theme, because those apps
never opt into immersive dark mode. The bright frame is visually jarring against
dark application content.

## Goal

A small background tool that forces every standard window's title bar into
Windows dark mode, automatically, and keeps doing so as windows open or restart.

## Key technical fact

On Windows 11 the Desktop Window Manager (DWM), not the app, draws a standard
window's non-client frame (title bar + border). An external process can ask DWM
to draw a given window's frame dark via:

```c
DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE /*20*/, &TRUE, sizeof(int));
```

This works on PuTTY precisely because PuTTY hasn't claimed its own frame. Apps
that draw their own frame (Chrome, VS Code/Electron) or already render dark are
unaffected — so applying to "all windows" is safe.

Constraint: this attribute is **not persistent**. It resets when an app restarts
or recreates its window. The tool therefore must re-apply continuously, not once.

## Decisions (from brainstorming)

| Question      | Choice                                                |
|---------------|-------------------------------------------------------|
| Scope         | All top-level windows, automatically                  |
| Persistence   | Background watcher (tray app), re-applies over time   |
| Appearance    | Native Windows dark title bar (the immersive flag)    |
| Form          | Compiled C# `.exe` with a system-tray icon            |

## Build approach

- **Primary:** single source file `DarkFrame.cs` compiled by the built-in
  `csc.exe` (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) via
  `build.cmd`. Zero installs, no .NET SDK, no NuGet. This is the source of truth.
- **Convenience:** a `DarkFrame.csproj` targeting the same .NET Framework 4.x so
  the project can be opened/built/debugged in VS2022 or VS Code. Produces the
  identical exe.
- No .NET Framework update required; 4.x (already installed) is sufficient.

## Architecture

Four small, independently-understandable units in one file:

1. **Native** — P/Invoke declarations: `DwmSetWindowAttribute`, `EnumWindows`,
   `IsWindowVisible`, `GetWindowLong` (WS_CAPTION check), `DwmGetWindowAttribute`
   (DWMWA_CLOAKED check to skip hidden UWP ghost windows).
2. **WindowScanner** — enumerates top-level windows and yields only those that
   are *visible, not cloaked, and have a real caption (title bar)*. Job: "give me
   the windows a user actually sees a frame on."
3. **DarkApplier** — applies the immersive-dark flag to an HWND. Holds a
   `HashSet<IntPtr>` of already-darkened windows so DWM is only called once per
   new window (cheap, no flicker). Per-window failures are swallowed. Job: "make
   this window dark, once."
4. **TrayApp** — WinForms host. A `NotifyIcon` with a context menu:
   **Enabled** (toggle on/off), **Re-apply now**, **Start with Windows**
   (toggles a `HKCU\...\Run` registry value pointing at the exe), **Exit**.
   A `System.Windows.Forms.Timer` fires every ~1.5s and runs Scanner → Applier.

## Data flow

```
Timer tick (≈1.5s)
  → WindowScanner.GetWindows()        // visible, captioned, non-cloaked HWNDs
  → for each hwnd not seen before:
        DarkApplier.Apply(hwnd)        // DwmSetWindowAttribute(..., 20, TRUE)
```

A new PuTTY session is darkened within one tick (≤1.5s). A reconnect produces a
fresh HWND, caught by the same loop.

## Why polling, not SetWinEventHook

A global `SetWinEventHook` is more instantaneous but injects a callback path into
every process and adds failure surface. A 1.5s poll is imperceptible, far
simpler, and robust. It sits behind WindowScanner, so swapping to event hooks
later is a localized change if "instant" is ever wanted.

## Error handling

- DWM calls against a dead or protected window return a non-zero HRESULT; these
  are ignored per-window so one bad window never aborts the scan.
- **Elevation:** a non-elevated DarkFrame cannot modify windows owned by
  admin-elevated processes (Windows blocks cross-elevation window changes). Those
  stay bright. Documented in the README; an elevated-autostart option can be
  added later if needed.

## Out of scope (YAGNI)

- Custom frame colors (only the native dark flag is used).
- Per-app include/exclude list.

Both are easy to add later behind the existing WindowScanner/DarkApplier
boundaries.

## Deliverables

- `DarkFrame.cs` — source.
- `build.cmd` — one-line `csc.exe` build producing `DarkFrame.exe`.
- `DarkFrame.csproj` — optional VS2022/VS Code build of the same exe.
- `README.md` — what it does, how to build/run, autostart, elevation caveat.
