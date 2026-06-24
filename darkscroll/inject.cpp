// DarkScroll.exe — watches for PuTTY processes and injects darkscroll.dll into
// each so their scrollbars render in dark mode.
//
// Usage:  DarkScroll.exe [process-name]      (default: putty.exe)
//         DarkScroll.exe --once [name]        inject once, then exit
//
// Injection is the classic VirtualAllocEx + WriteProcessMemory +
// CreateRemoteThread(LoadLibraryW) pattern. The DLL must sit next to this exe.

#include <windows.h>
#include <tlhelp32.h>
#include <string>
#include <set>
#include <vector>
#include <cstdio>

static std::wstring DllPathBesideExe()
{
    wchar_t buf[MAX_PATH];
    GetModuleFileNameW(nullptr, buf, MAX_PATH);
    std::wstring p(buf);
    size_t slash = p.find_last_of(L"\\/");
    return p.substr(0, slash + 1) + L"darkscroll.dll";
}

static bool InjectInto(DWORD pid, const std::wstring& dllPath)
{
    HANDLE hp = OpenProcess(
        PROCESS_CREATE_THREAD | PROCESS_VM_OPERATION | PROCESS_VM_WRITE | PROCESS_QUERY_INFORMATION,
        FALSE, pid);
    if (!hp) return false;

    bool ok = false;
    SIZE_T bytes = (dllPath.size() + 1) * sizeof(wchar_t);
    void* remote = VirtualAllocEx(hp, nullptr, bytes, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (remote)
    {
        if (WriteProcessMemory(hp, remote, dllPath.c_str(), bytes, nullptr))
        {
            // LoadLibraryW lives at the same address in every process (ASLR is
            // per-boot, shared for kernel32), so this address is valid remotely.
            auto loadLib = (LPTHREAD_START_ROUTINE)GetProcAddress(
                GetModuleHandleW(L"kernel32.dll"), "LoadLibraryW");
            HANDLE th = CreateRemoteThread(hp, nullptr, 0, loadLib, remote, 0, nullptr);
            if (th)
            {
                WaitForSingleObject(th, 5000);
                CloseHandle(th);
                ok = true;
            }
        }
        VirtualFreeEx(hp, remote, 0, MEM_RELEASE);
    }
    CloseHandle(hp);
    return ok;
}

static std::vector<DWORD> FindPids(const wchar_t* exeName)
{
    std::vector<DWORD> pids;
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap == INVALID_HANDLE_VALUE) return pids;

    PROCESSENTRY32W pe{};
    pe.dwSize = sizeof(pe);
    if (Process32FirstW(snap, &pe))
    {
        do {
            if (_wcsicmp(pe.szExeFile, exeName) == 0) pids.push_back(pe.th32ProcessID);
        } while (Process32NextW(snap, &pe));
    }
    CloseHandle(snap);
    return pids;
}

static bool IsAllDigits(const wchar_t* s)
{
    if (!*s) return false;
    for (const wchar_t* p = s; *p; ++p) if (*p < L'0' || *p > L'9') return false;
    return true;
}

int wmain(int argc, wchar_t** argv)
{
    bool once = false;
    DWORD singlePid = 0;
    std::wstring target = L"putty.exe";
    for (int i = 1; i < argc; ++i)
    {
        if (_wcsicmp(argv[i], L"--once") == 0) once = true;
        else if (IsAllDigits(argv[i])) singlePid = (DWORD)_wtoi(argv[i]);
        else target = argv[i];
    }

    std::wstring dll = DllPathBesideExe();
    if (GetFileAttributesW(dll.c_str()) == INVALID_FILE_ATTRIBUTES)
    {
        wprintf(L"darkscroll.dll not found next to the exe (%ls)\n", dll.c_str());
        return 1;
    }

    // Single-PID mode: inject just that process once and exit.
    if (singlePid)
    {
        bool ok = InjectInto(singlePid, dll);
        wprintf(L"pid %lu: %ls\n", singlePid, ok ? L"injected" : L"FAILED");
        return ok ? 0 : 1;
    }

    std::set<DWORD> done;
    for (;;)
    {
        for (DWORD pid : FindPids(target.c_str()))
        {
            if (done.count(pid)) continue;
            bool ok = InjectInto(pid, dll);
            wprintf(L"%ls pid %lu: %ls\n", target.c_str(), pid, ok ? L"injected" : L"FAILED");
            if (ok) done.insert(pid);
        }
        if (once) break;
        Sleep(2000);
    }
    return 0;
}
