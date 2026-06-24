// darkscroll.dll — injected into a target process (PuTTY) to make it render its
// scrollbars (and other themed controls) in dark mode.
//
// Scrollbars are drawn by the owning process's theme engine, so the only way to
// darken them is to enable dark mode *inside* that process. This DLL does that
// from a worker thread (never from DllMain, to avoid loader-lock deadlocks):
//   1. SetPreferredAppMode(ForceDark)  — opt the process into dark mode
//   2. for each of this process's windows: AllowDarkModeForWindow +
//      SetWindowTheme("DarkMode_Explorer") + WM_THEMECHANGED + repaint
// It then repeats on a timer so new windows/sessions in the process stay dark.
//
// The dark-mode entry points are undocumented uxtheme exports addressed by
// ordinal (stable on recent Windows 10/11 builds).

#include <windows.h>
#include <uxtheme.h>

// PreferredAppMode values for SetPreferredAppMode (uxtheme ordinal 135).
enum PreferredAppMode { Default = 0, AllowDark = 1, ForceDark = 2, ForceLight = 3 };

typedef PreferredAppMode(WINAPI* fnSetPreferredAppMode)(PreferredAppMode);
typedef void (WINAPI* fnFlushMenuThemes)();
typedef bool (WINAPI* fnAllowDarkModeForWindow)(HWND, bool);
typedef void (WINAPI* fnRefreshImmersiveColorPolicyState)();

static fnSetPreferredAppMode            pSetPreferredAppMode = nullptr;
static fnFlushMenuThemes                pFlushMenuThemes = nullptr;
static fnAllowDarkModeForWindow         pAllowDarkModeForWindow = nullptr;
static fnRefreshImmersiveColorPolicyState pRefresh = nullptr;
static DWORD g_pid = 0;

static BOOL CALLBACK ChildProc(HWND hwnd, LPARAM)
{
    if (pAllowDarkModeForWindow) pAllowDarkModeForWindow(hwnd, true);
    SetWindowTheme(hwnd, L"DarkMode_Explorer", nullptr);
    return TRUE;
}

static BOOL CALLBACK TopProc(HWND hwnd, LPARAM)
{
    DWORD pid = 0;
    GetWindowThreadProcessId(hwnd, &pid);
    if (pid != g_pid) return TRUE; // only our own process's windows

    if (pAllowDarkModeForWindow) pAllowDarkModeForWindow(hwnd, true);
    SetWindowTheme(hwnd, L"DarkMode_Explorer", nullptr);
    EnumChildWindows(hwnd, ChildProc, 0);
    SendMessageW(hwnd, WM_THEMECHANGED, 0, 0);
    // RDW_FRAME forces the non-client scrollbar/border to repaint.
    RedrawWindow(hwnd, nullptr, nullptr,
                 RDW_FRAME | RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_UPDATENOW);
    return TRUE;
}

static DWORD WINAPI Worker(LPVOID)
{
    g_pid = GetCurrentProcessId();

    HMODULE ux = LoadLibraryW(L"uxtheme.dll");
    if (ux)
    {
        pSetPreferredAppMode    = (fnSetPreferredAppMode)GetProcAddress(ux, MAKEINTRESOURCEA(135));
        pFlushMenuThemes        = (fnFlushMenuThemes)GetProcAddress(ux, MAKEINTRESOURCEA(136));
        pAllowDarkModeForWindow = (fnAllowDarkModeForWindow)GetProcAddress(ux, MAKEINTRESOURCEA(133));
        pRefresh                = (fnRefreshImmersiveColorPolicyState)GetProcAddress(ux, MAKEINTRESOURCEA(104));
    }

    if (pSetPreferredAppMode) pSetPreferredAppMode(ForceDark);
    if (pRefresh)             pRefresh();
    if (pFlushMenuThemes)     pFlushMenuThemes();

    // Re-theme on a timer so newly created windows in this process stay dark.
    for (;;)
    {
        EnumWindows(TopProc, 0);
        Sleep(1500);
    }
}

BOOL APIENTRY DllMain(HMODULE hModule, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        DisableThreadLibraryCalls(hModule);
        CreateThread(nullptr, 0, Worker, nullptr, 0, nullptr);
    }
    return TRUE;
}
