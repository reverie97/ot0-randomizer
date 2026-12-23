#include "tool.h"
#include <windows.h>
#include <shlobj.h>
#include <algorithm>
#include <filesystem>
#include <fstream>
#include <sstream>

namespace fs = std::filesystem;

namespace tool
{
    std::wstring folder;
    std::vector<Option> options;
    std::vector<Preset> presets;

    std::wstring Wide(const std::string& s)
    {
        std::wstring w(MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0), 0);
        MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), w.data(), (int)w.size());
        return w;
    }

    std::string Narrow(const std::wstring& w)
    {
        std::string s(WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), nullptr, 0, nullptr, nullptr), 0);
        WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), s.data(), (int)s.size(), nullptr, nullptr);
        return s;
    }

    static bool Start(const std::wstring& args, HANDLE out, PROCESS_INFORMATION& p)
    {
        std::wstring cmd = L"\"" + folder + L"\\ot0-rando.exe\" " + args;
        STARTUPINFOW s{ sizeof s };
        if (out) s.dwFlags = STARTF_USESTDHANDLES, s.hStdOutput = s.hStdError = out;
        return CreateProcessW(nullptr, cmd.data(), nullptr, nullptr, out != nullptr, CREATE_NO_WINDOW, nullptr, folder.c_str(), &s, &p);
    }

    static int Run(const std::wstring& args, std::string& out)
    {
        SECURITY_ATTRIBUTES sa{ sizeof sa, nullptr, TRUE };
        HANDLE r, w;
        if (!CreatePipe(&r, &w, &sa, 0)) return -1;
        SetHandleInformation(r, HANDLE_FLAG_INHERIT, 0);
        PROCESS_INFORMATION p{};
        bool ok = Start(args, w, p);
        CloseHandle(w);
        if (!ok) { CloseHandle(r); out = "couldn't start ot0-rando.exe"; return -1; }
        char buf[4096];
        DWORD n, code = 1;
        while (ReadFile(r, buf, sizeof buf, &n, nullptr) && n) out.append(buf, n);
        WaitForSingleObject(p.hProcess, INFINITE);
        GetExitCodeProcess(p.hProcess, &code);
        CloseHandle(r); CloseHandle(p.hProcess); CloseHandle(p.hThread);
        while (!out.empty() && (out.back() == '\n' || out.back() == '\r')) out.pop_back();
        return (int)code;
    }

    bool Load(std::string& error)
    {
        std::string out, line;
        if (Run(L"list", out)) { error = out; return false; }
        std::istringstream in(out);
        while (std::getline(in, line))
        {
            if (!line.empty() && line.back() == '\r') line.pop_back();
            std::vector<std::string> c(1);
            for (char ch : line)
                if (ch == '\t') c.emplace_back(); else c.back() += ch;
            if (c[0] == "option" && c.size() == 7) options.push_back({ c[1], c[2], c[3], c[4], c[5], c[6], c[4] });
            if (c[0] == "preset" && c.size() == 4) presets.push_back({ c[1], c[2], c[3] });
        }
        if (options.empty() || presets.empty()) { error = "no settings from ot0-rando.exe"; return false; }
        return true;
    }

    void Use(const Preset& p)
    {
        for (auto& o : options) o.value = o.def;
        std::istringstream in(p.sets);
        std::string s;
        while (std::getline(in, s, ','))
            for (auto& o : options)
                if (s.compare(0, o.name.size() + 1, o.name + "=") == 0) o.value = s.substr(o.name.size() + 1);
    }

    static std::string ReadLine(const fs::path& p)
    {
        std::ifstream f(p);
        std::string s;
        std::getline(f, s);
        return s;
    }

    std::vector<Seed> Seeds()
    {
        std::vector<std::pair<fs::file_time_type, Seed>> found;
        std::error_code e;
        auto dir = fs::path(folder) / "seeds";
        auto now = Wide(ReadLine(dir / "installed.txt"));
        for (auto& d : fs::directory_iterator(dir, e))
            if (auto pak = d.path() / "Ot0Rando_P.pak"; fs::exists(pak, e))
                found.push_back({ fs::last_write_time(pak, e), { d.path().filename().wstring(), _wcsicmp(d.path().filename().c_str(), now.c_str()) == 0 } });
        std::sort(found.begin(), found.end(), [](auto& a, auto& b) { return a.first > b.first; });
        std::vector<Seed> res;
        for (auto& f : found) res.push_back(f.second);
        return res;
    }

    bool Make(const std::wstring& seed, std::string& error)
    {
        auto ini = fs::path(folder) / "menu.ini";
        std::ofstream f(ini);
        for (auto& o : options) f << o.name << " = " << o.value << "\n";
        f.close();
        return Run(L"make --seed " + seed + L" --settings menu.ini", error) == 0;
    }

    bool Loaded()
    {
        std::error_code e;
        return fs::exists(fs::path(folder) / "../../../Content/Paks/Ot0Rando_P.pak", e);
    }

    bool RunAfterExit(const std::wstring& args)
    {
        PROCESS_INFORMATION p{};
        if (!Start(args + L" --launch --wait " + std::to_wstring(GetCurrentProcessId()), nullptr, p)) return false;
        CloseHandle(p.hProcess); CloseHandle(p.hThread);
        return true;
    }

    std::wstring SlotSeed(int slot)
    {
        wchar_t b[128];
        GetPrivateProfileStringW(L"slots", std::to_wstring(slot).c_str(), L"", b, 128, (folder + L"\\slots.ini").c_str());
        return b;
    }

    // windows saves other alphabets as ?? unless the file already starts out as utf-16
    static void MakeUnicode(const fs::path& file)
    {
        std::ifstream in(file, std::ios::binary);
        std::string s((std::istreambuf_iterator<char>(in)), {});
        in.close();
        if (s.rfind("\xFF\xFE", 0) == 0) return;
        std::wstring w(1 + MultiByteToWideChar(CP_ACP, 0, s.data(), (int)s.size(), nullptr, 0), 0xFEFF);
        MultiByteToWideChar(CP_ACP, 0, s.data(), (int)s.size(), w.data() + 1, (int)w.size() - 1);
        auto tmp = file;
        tmp += ".tmp";
        std::ofstream out(tmp, std::ios::binary);
        out.write((char*)w.data(), w.size() * 2);
        out.close();
        std::error_code e;
        if (out) fs::rename(tmp, file, e);
    }

    void SetSlotSeed(int slot, const std::wstring& seed)
    {
        MakeUnicode(folder + L"\\slots.ini");
        WritePrivateProfileStringW(L"slots", std::to_wstring(slot).c_str(), seed.c_str(), (folder + L"\\slots.ini").c_str());
    }

    // newest account folder that has this slot
    std::wstring SlotTime(int slot)
    {
        PWSTR docs;
        if (FAILED(SHGetKnownFolderPath(FOLDERID_Documents, 0, nullptr, &docs))) return L"";
        auto dir = fs::path(docs) / "My Games" / "Octopath_Traveler0" / "Steam";
        CoTaskMemFree(docs);
        std::error_code e;
        FILETIME best{};
        for (auto& d : fs::directory_iterator(dir, e))
        {
            WIN32_FILE_ATTRIBUTE_DATA a;
            auto file = d.path() / "SaveGames" / ("SaveData" + std::to_string(slot) + ".sav");
            if (GetFileAttributesExW(file.c_str(), GetFileExInfoStandard, &a) && CompareFileTime(&a.ftLastWriteTime, &best) > 0) best = a.ftLastWriteTime;
        }
        if (!best.dwHighDateTime) return L"";
        SYSTEMTIME u, t;
        FileTimeToSystemTime(&best, &u);
        SystemTimeToTzSpecificLocalTime(nullptr, &u, &t);
        wchar_t b[64];
        swprintf_s(b, L"%02d/%02d/%04d  %02d:%02d", t.wMonth, t.wDay, t.wYear, t.wHour, t.wMinute);
        return b;
    }
}
