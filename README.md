# DarkFrame

A tiny Windows 11 system-tray tool that forces every standard window's **title
bar and border into dark mode** — including apps that ignore the system dark
theme, like **PuTTY**.

![tray tool](https://img.shields.io/badge/Windows-11-blue) no installer · no .NET SDK · ~9 KB exe

## Why

On Windows 11 the Desktop Window Manager (DWM), not the app, draws a standard
window's title bar and border. Some apps (PuTTY, older Win32 apps) never opt
into dark mode, so their frame stays bright white even when Windows is set to a
dark theme. DarkFrame asks DWM to draw those frames dark instead.

## What it does

- Runs in the system tray.
- Every ~1.5 s it scans visible top-level windows and applies the native
  immersive dark-mode flag (dark title bar) to any new one.
- Also darkens the thin outer window border (the active window's accent edge)
  via `DWMWA_BORDER_COLOR`.
- Re-applies automatically when an app starts or reconnects (e.g. a new PuTTY
  session), because the flag is not persistent across window recreation.

Apps that draw their own frame (Chrome, VS Code, other Electron apps) or already
render dark are unaffected — so "all windows" is safe.

## Build

**Zero installs** (uses the C# compiler that ships with Windows):

```cmd
build.cmd
```

This produces `DarkFrame.exe` in the repo root.

**Or in Visual Studio 2022 / VS Code** (uses the .NET SDK): open the folder and
build `DarkFrame.csproj`, or run `dotnet build -c Release`. Same result.

## Run

Double-click `DarkFrame.exe`. A dark square icon appears in the tray. Right-click
it for:

| Menu item            | Effect                                                        |
|----------------------|--------------------------------------------------------------|
| **Enabled**          | Toggle the watcher on/off.                                    |
| **Re-apply now**     | Force a re-apply to every window immediately.                |
| **Start with Windows** | Add/remove an `HKCU\...\Run` entry so it launches at logon. |
| **Exit**             | Quit and remove the tray icon.                               |

## Dark scrollbars (PuTTY)

DarkFrame only does the title bar. Scrollbars are drawn by each app's own
process, so they can't be recolored from outside the same way. The companion
tool **[DarkScroll](darkscroll/README.md)** handles PuTTY's bright scrollbar by
injecting a small dark-mode DLL into the PuTTY process. It's opt-in and more
invasive (antivirus may flag the injector) — see its README for the trade-offs.

## Notes & limitations

- **Admin-elevated windows stay bright.** Windows blocks a normal-privilege
  process from changing windows owned by elevated processes. To cover those, run
  `DarkFrame.exe` elevated (Run as administrator). A built-in elevated-autostart
  option can be added if you need it.
- **Title bar only.** DarkFrame sets the native dark frame; it does not recolor
  an app's *client* area (that's drawn by the app itself).
- **Windows 11 required.** The dark-frame DWM attribute is a Windows 11 feature.
- The dark flag is not persistent — that's expected; the tray watcher is what
  keeps it applied.

## Files

| File              | Purpose                                              |
|-------------------|------------------------------------------------------|
| `DarkFrame.cs`    | Single-file source.                                  |
| `build.cmd`       | One-line `csc.exe` build (no SDK).                   |
| `DarkFrame.csproj`| Optional VS2022 / VS Code build of the same exe.     |
| `docs/`           | Design spec.                                         |
