// stands in for dsound.dll. adds a Randomizer button to the title screen
#include "menu.h"
#include "tool.h"
#include <cstdarg>
#include <cstdio>
#include <eh.h>
#include <stdexcept>

// everything else goes to the real dsound
#pragma comment(linker, "/export:DirectSoundCreate=C:\\Windows\\System32\\dsound.DirectSoundCreate,@1")
#pragma comment(linker, "/export:DirectSoundEnumerateA=C:\\Windows\\System32\\dsound.DirectSoundEnumerateA,@2")
#pragma comment(linker, "/export:DirectSoundEnumerateW=C:\\Windows\\System32\\dsound.DirectSoundEnumerateW,@3")
#pragma comment(linker, "/export:DllCanUnloadNow=C:\\Windows\\System32\\dsound.DllCanUnloadNow,@4")
#pragma comment(linker, "/export:DllGetClassObject=C:\\Windows\\System32\\dsound.DllGetClassObject,@5")
#pragma comment(linker, "/export:DirectSoundCaptureCreate=C:\\Windows\\System32\\dsound.DirectSoundCaptureCreate,@6")
#pragma comment(linker, "/export:DirectSoundCaptureEnumerateA=C:\\Windows\\System32\\dsound.DirectSoundCaptureEnumerateA,@7")
#pragma comment(linker, "/export:DirectSoundCaptureEnumerateW=C:\\Windows\\System32\\dsound.DirectSoundCaptureEnumerateW,@8")
#pragma comment(linker, "/export:GetDeviceID=C:\\Windows\\System32\\dsound.GetDeviceID,@9")
#pragma comment(linker, "/export:DirectSoundFullDuplexCreate=C:\\Windows\\System32\\dsound.DirectSoundFullDuplexCreate,@10")
#pragma comment(linker, "/export:DirectSoundCreate8=C:\\Windows\\System32\\dsound.DirectSoundCreate8,@11")
#pragma comment(linker, "/export:DirectSoundCaptureCreate8=C:\\Windows\\System32\\dsound.DirectSoundCaptureCreate8,@12")

static wchar_t here[MAX_PATH];

void Log(const char* fmt, ...)
{
    static bool fresh = true;
    FILE* f = nullptr;
    _wfopen_s(&f, (std::wstring(here) + L"OT0Randomizer.log").c_str(), fresh ? L"w" : L"a");
    fresh = false;
    if (!f) return;
    SYSTEMTIME t;
    GetLocalTime(&t);
    fprintf(f, "%02d:%02d:%02d ", t.wHour, t.wMinute, t.wSecond);
    va_list a;
    va_start(a, fmt);
    vfprintf(f, fmt, a);
    va_end(a);
    fputc('\n', f);
    fclose(f);
}

typedef void (*ProcessEvent)(ue::Object*, ue::Object*, void*);
static ProcessEvent original;

// says where it went wrong, relative to this dll or the game
static void Crash(unsigned code, EXCEPTION_POINTERS* e)
{
    HMODULE m = nullptr;
    auto at = (char*)e->ExceptionRecord->ExceptionAddress;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)at, &m);
    char s[96];
    sprintf_s(s, "crash %08x at %s+%llx", code, m == GetModuleHandleW(nullptr) ? "exe" : "dll", (unsigned long long)(at - (char*)m));
    throw std::runtime_error(s);
}

static void Hook(ue::Object* o, ue::Object* fn, void* args)
{
    static bool off;
    original(o, fn, args);
    if (off || ue::Str(fn->name) != "Tick") return;
    auto before = _set_se_translator(Crash);
    try { menu::Tick(o); }
    catch (const std::exception& e) { off = true; menu::Stop(); Log("%s, menu turned off", e.what()); }
    catch (...) { off = true; menu::Stop(); Log("crashed, menu turned off"); }
    _set_se_translator(before);
}

static DWORD WINAPI Worker(void*)
{
    bool ok = false;
    for (int i = 0; i < 240 && !ok; i++)
    {
        Sleep(500);
        try { ok = ue::Init(); } catch (...) { }
    }
    if (!ok) { Log("couldn't read the engine, wrong game version?"); return 0; }
    for (;;)
    {
        Sleep(300);
        try
        {
            for (int i = 0; i < ue::Count(); i++)
            {
                auto o = ue::At(i);
                if (!o || !o->cls || ue::Str(o->cls->name) != "TitleUIWidget_C" || ue::Str(o->name).rfind("Default__", 0) == 0) continue;
                auto slot = &o->vtable[ue::processEvent];
                original = (ProcessEvent)*slot;
                DWORD old;
                VirtualProtect(slot, 8, PAGE_READWRITE, &old);
                *slot = (void*)Hook;
                VirtualProtect(slot, 8, old, &old);
                return 0;
            }
        }
        catch (...) { } // objects come and go while loading
    }
}

BOOL WINAPI DllMain(HMODULE self, DWORD reason, LPVOID)
{
    if (reason != DLL_PROCESS_ATTACH) return TRUE;
    DisableThreadLibraryCalls(self);
    wchar_t exe[MAX_PATH];
    GetModuleFileNameW(nullptr, exe, MAX_PATH);
    if (!wcsstr(exe, L"Octopath_Traveler0-Win64-Shipping.exe")) return TRUE;
    GetModuleFileNameW(self, here, MAX_PATH);
    *(wcsrchr(here, L'\\') + 1) = 0;
    tool::folder = std::wstring(here) + L"OT0Randomizer";
    CloseHandle(CreateThread(nullptr, 0, Worker, nullptr, 0, nullptr));
    return TRUE;
}
