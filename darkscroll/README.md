# DarkScroll — dark scrollbars for PuTTY (and other Win32 apps)

A companion to [DarkFrame](../README.md). Where DarkFrame darkens the **title
bar** of any window from the outside, DarkScroll darkens the **scrollbar** —
which requires a fundamentally different approach.

## Why this needs injection

A window's title bar is drawn by the system (DWM), so an external tool can
recolor it. A **scrollbar is drawn by the app's own process** through the Win32
theme engine, and it only renders dark if *that process* has dark mode enabled.
There is no external API to flip another process's dark mode.

So DarkScroll injects a tiny DLL (`darkscroll.dll`) into the target process. The
DLL, now running *inside* PuTTY, enables dark mode for the process and re-themes
its windows:

```
SetPreferredAppMode(ForceDark)            // opt the process into dark mode
AllowDarkModeForWindow(hwnd, true)        // per window
SetWindowTheme(hwnd, "DarkMode_Explorer") // + children
WM_THEMECHANGED + RedrawWindow(...RDW_FRAME)
```

It repeats on a timer so new windows/sessions in that process stay dark.

`DarkScroll.exe` is the launcher: it watches for `putty.exe` processes and
injects the DLL into each as it appears.

## Verified

Tested on a live PuTTY terminal: the scrollbar changed from a bright white track
to a dark one immediately after injection, with no crash.

| Before | After |
|--------|-------|
| Bright white scrollbar | Dark scrollbar |

## Build

Needs the **VS2022 C++ toolchain** (`cl.exe`). Both pieces build 64-bit (PuTTY
is 64-bit; the injector and DLL must match):

```cmd
build.cmd
```

Produces `darkscroll.dll` and `DarkScroll.exe`. (If your VS is not in the default
`Community` path, edit `VSDEV` at the top of `build.cmd`.)

## Run

```cmd
DarkScroll.exe                 :: watch + inject all putty.exe as they appear
DarkScroll.exe --once          :: inject current putty.exe processes, then exit
DarkScroll.exe 12345           :: inject one specific PID, then exit
DarkScroll.exe pageant.exe     :: target a different process name
```

`darkscroll.dll` must sit next to `DarkScroll.exe`. Leave `DarkScroll.exe`
running (or add it to startup) to keep new PuTTY windows covered. Pair it with
DarkFrame for dark title bars *and* scrollbars.

## Auto-start at logon

`DarkScroll.exe` is a console app, so to run it silently at logon use the
included `start-darkscroll-hidden.vbs` wrapper (launches it with no console
window) and point an `HKCU\...\Run` entry at it:

```
Run value "DarkScroll" = wscript.exe "<path>\darkscroll\start-darkscroll-hidden.vbs"
```

DarkFrame registers itself via its tray "Start with Windows" toggle. With both
Run entries in place, dark title bars and dark PuTTY scrollbars come up
automatically after every reboot.

## Honest caveats

- **Antivirus may flag the injector.** It uses the standard
  `VirtualAllocEx` + `WriteProcessMemory` + `CreateRemoteThread(LoadLibraryW)`
  pattern — legitimate, but the same pattern malware uses. If your AV quarantines
  it, you'll need to allow-list it. This is the unavoidable cost of darkening
  another app's scrollbar.
- **Architecture must match.** 64-bit injector → 64-bit target. A 32-bit PuTTY
  would need a 32-bit build.
- **Elevated PuTTY** needs DarkScroll run elevated too (injection across
  integrity levels is blocked).
- **Uses undocumented uxtheme exports** (addressed by ordinal). These are stable
  across current Windows 10/11 builds but are not officially contracted by
  Microsoft, so a future Windows update could change them.
- Crash risk is low (the DLL only calls theme APIs and loops), but injection is
  inherently more invasive than DarkFrame. If you want zero injection, run
  DarkFrame alone and accept the bright scrollbar.
