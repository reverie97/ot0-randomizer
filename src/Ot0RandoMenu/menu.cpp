#include "menu.h"
#include "tool.h"
#include "ui.h"
#include <xinput.h>
#include <atomic>
#include <functional>
#include <random>
#include <thread>

using ui::Object;

namespace menu
{
    enum Key { Up, Down, LeftKey, RightKey, Ok, Back, Keys };

    struct Row
    {
        std::wstring label, value, help;
        std::function<void()> ok;
        std::function<void(int)> change;
        bool dim = false;
        Object* button = nullptr;
    };

    static const ui::Color White{ 1, 1, 1, 1 };
    static const float Step = 46, ListMiddle = 538, BigTop = 112; // same spacing and place as the title menu
    static const int MaxRows = 11;

    static Object *title, *list, *button, *canvas, *helpText;
    static int buttonIndex;
    static std::vector<Row> rows;
    static std::function<void()> page, back;
    static std::wstring pageName;
    static int sel, top;
    static float firstY;
    static bool closing;
    static std::wstring seed;
    static std::string error;
    static std::atomic<int> job; // 0 none, 1 running, 2 worked, 3 failed
    static std::function<void()> after;

    enum { Move = 448, Confirm = 449, Cancel = 450 };

    // not worth losing the menu over
    static void Sound(int id) { try { ui::Sound(id); } catch (const std::exception&) { } }

    static void Open(std::function<void()> p, int row = 0) { page = p; sel = row; top = 0; pageName.clear(); page(); }

    static std::wstring NewSeed()
    {
        static std::mt19937 rng{ std::random_device{}() };
        wchar_t b[16];
        swprintf_s(b, L"%08u", rng() % 100000000);
        return b;
    }

    static std::wstring Capital(const std::string& s)
    {
        auto w = tool::Wide(s);
        if (!w.empty()) w[0] = towupper(w[0]);
        return w;
    }

    // --- drawing ---

    static std::wstring Line(const Row& r)
    {
        if (r.value.empty()) return r.label;
        return r.label + (!r.change ? L"   " : r.label.back() == L'?' ? L"  " : L":  ") + r.value;
    }

    static void Select(int i)
    {
        if (i != sel && sel < (int)rows.size() && rows[sel].button) ui::Play(rows[sel].button, "OutFocus");
        sel = i;
        if (rows.empty()) return;
        if (rows[sel].button) ui::Play(rows[sel].button, "Forcus"); // their spelling
        ui::SetText(helpText, rows[sel].help);
    }

    static void Logo(bool on)
    {
        for (auto part : { "Img_Logo", "Img_Logo_Ring", "Txt_CopyRight", "m_ImgClear1", "m_ImgClear2", "m_ImgClear3" })
            if (auto o = ui::Named(part)) ui::Fade(o, on ? 1.0f : 0.0f);
    }

    // big pages hide the logo to make room, small ones look like the title menu
    static void Draw(const std::wstring& name, bool big, const std::wstring& text = L"")
    {
        int n = (int)rows.size();
        sel = max(0, min(sel, n - 1));
        int from = sel < top ? sel : sel >= top + MaxRows ? sel - MaxRows + 1 : top;
        static std::vector<Object*> shown;
        static std::vector<bool> dims;
        std::vector<bool> dim;
        for (auto& r : rows) dim.push_back(r.dim);

        // only the texts changed, don't restart the animations
        if (canvas && name == pageName && from == top && n == (int)shown.size() && dim == dims)
        {
            for (int i = 0; i < n; i++)
                if ((rows[i].button = shown[i]) != nullptr) ui::Label(shown[i], Line(rows[i]));
            if (n) ui::SetText(helpText, rows[sel].help);
            return;
        }

        if (canvas) ui::Remove(canvas);
        canvas = ui::Canvas(title);
        pageName = name;
        top = from;
        Logo(!big);

        int lines = min(n, MaxRows);
        firstY = big ? BigTop : ListMiddle - (lines - 1) * Step / 2;
        ui::Text(canvas, 860, 680, 390, 30, L"Enter: Select     C: Back", 15, ui::Right, White);
        if (big)
        {
            ui::Show(ui::Box(canvas, -640, -360, 2560, 1440, { 0, 0, 0, 0.72f }), true);
            ui::Text(canvas, 0, 34, 1280, 44, name, 27, ui::Center, White);
        }
        else if (!text.empty())
        {
            ui::Show(ui::Box(canvas, -640, -360, 2560, 1440, { 0, 0, 0, 0.6f }), true);
            ui::Text(canvas, 240, firstY - 92, 800, 60, text, 18, ui::Center, White, true);
        }
        helpText = ui::Text(canvas, 190, 642, 900, 60, L"", 16, ui::Center, White, true);
        ui::Show(helpText, big);

        shown.assign(n, nullptr);
        dims = dim;
        for (int i = top; i < top + lines; i++)
        {
            auto& r = rows[i];
            shown[i] = r.button = ui::Button(canvas, firstY + (i - top) * Step, Line(r));
            ui::Play(r.button, r.dim ? "Disable" : "DefaultAppearance");
        }
        Select(sel);
    }

    // --- pages ---

    static void Main();
    static void New();
    static void Seeds();
    static void Slots();

    static void Close() { closing = true; }

    static void Message(const std::wstring& text, std::vector<Row> buttons, std::function<void()> onBack)
    {
        rows = std::move(buttons);
        back = onBack;
        page = [=] { Draw(L"message", false, text); };
        sel = top = 0;
        pageName.clear();
        page();
    }

    static void Failed(const std::string& what, std::function<void()> onBack)
    {
        Log("%s", what.c_str());
        Message(tool::Wide(what), { { L"Back", L"", L"", onBack, nullptr } }, onBack);
    }

    static void Restart(const std::wstring& text, const std::wstring& args, std::function<void()> onBack)
    {
        auto yes = [=] {
            if (!tool::RunAfterExit(args)) return Failed("couldn't start ot0-rando.exe", onBack);
            Log("restarting for %s", tool::Narrow(args).c_str());
            PostMessageW(FindWindowW(L"UnrealWindow", nullptr), WM_CLOSE, 0, 0);
        };
        Message(text, { { L"Restart Now", L"", L"", yes, nullptr }, { L"Not Now", L"", L"", onBack, nullptr } }, onBack);
    }

    static void LoadSeed(const std::wstring& s, std::function<void()> onBack)
    {
        Restart(L"Seed " + s + L" is ready. The game has to restart to load it.", L"install --from \"seeds\\" + s + L"\"", onBack);
    }

    static void Generate()
    {
        Message(L"Creating seed " + seed + L"...", {}, nullptr);
        auto s = seed;
        after = [=] { bool ok = job == 2; job = 0; if (ok) LoadSeed(s, [] { Open(Main); }); else Failed(error, [] { Open(New); }); };
        job = 1;
        std::thread([=] { error.clear(); bool ok = tool::Make(s, error); job = ok ? 2 : 3; }).detach();
    }

    static std::string Parent(const std::string& n)
    {
        static const std::pair<const char*, const char*> kids[] = {
            { "chest-", "chests" }, { "shop-", "shops" }, { "weakness-", "weaknesses" }, { "encounter-band", "encounters" }, { "door-", "doors" } };
        for (auto& [k, p] : kids) if (n.rfind(k, 0) == 0) return p;
        return "";
    }

    static const std::string& Value(const std::string& name)
    {
        static const std::string none;
        for (auto& o : tool::options) if (o.name == name) return o.value;
        return none;
    }

    static bool Unused(const Option& o)
    {
        if (o.name == "drop-steal-mix" || o.name == "drop-bosses") return Value("drops") == "off" && Value("steals") == "off";
        auto p = Parent(o.name);
        return !p.empty() && Value(p) == "off";
    }

    static std::wstring Shown(const Option& o)
    {
        if (o.values.find("..") != std::string::npos) return tool::Wide(o.value + (o.help.find("ercent") != std::string::npos ? "%" : ""));
        return Capital(o.value);
    }

    // "off|a|b" options explain each value as "a: text. b: text.", only show the one that's picked
    static std::wstring Help(const Option& o)
    {
        size_t from = o.help.find(o.value + ": "), end = o.help.size(), first = end;
        std::string v;
        for (char ch : o.values + "|")
        {
            if (ch != '|') { v += ch; continue; }
            size_t at = o.help.find(v + ": ");
            if (at != std::string::npos) { first = min(first, at); if (from != std::string::npos && at > from) end = min(end, at); }
            v.clear();
        }
        auto res = o.help.substr(0, first);
        if (from != std::string::npos)
        {
            auto t = o.help.substr(from + o.value.size() + 2, end - from - o.value.size() - 2);
            t[0] = (char)toupper(t[0]);
            res += t;
        }
        return tool::Wide(res);
    }

    static void Change(Option& o, int by)
    {
        if (auto dots = o.values.find(".."); dots != std::string::npos)
        {
            int lo = stoi(o.values), hi = stoi(o.values.substr(dots + 2)), v = stoi(o.value), step = hi >= 100 ? (v + min(by, 0) >= 200 ? 50 : 10) : hi == 90 ? 5 : 1;
            o.value = std::to_string(max(lo, min(hi, v + by * step)));
            return;
        }
        std::vector<std::string> all(1);
        for (char ch : o.values) if (ch == '|') all.emplace_back(); else all.back() += ch;
        int n = (int)all.size(), i = 0;
        while (i < n && all[i] != o.value) i++;
        o.value = all[(i + by + n) % n];
    }

    static void Section(const std::string& id, int row)
    {
        rows.clear();
        back = [row] { Open(New, row); };
        for (auto& o : tool::options)
            if (o.section == id)
                rows.push_back({ tool::Wide(o.label), Shown(o), Help(o), nullptr, [&o](int by) { Change(o, by); }, Unused(o) });
        Draw(Capital(id), true);
    }

    static void New()
    {
        static int preset = 0;
        rows.clear();
        back = [] { Open(Main); };
        auto& p = tool::presets[preset];
        rows.push_back({ L"Preset", Capital(p.name), tool::Wide(p.help) + L" Picking a preset resets the other settings.", nullptr, [](int by) {
            int n = (int)tool::presets.size();
            preset = (preset + by + n) % n;
            tool::Use(tool::presets[preset]);
        } });
        rows.push_back({ L"Seed", seed, L"The same seed and settings always give the same result. Type your own number or press left or right for a random one.", nullptr, [](int) { seed = NewSeed(); } });
        std::string last;
        for (auto& o : tool::options)
        {
            if (o.section == last) continue;
            last = o.section;
            int row = (int)rows.size();
            rows.push_back({ Capital(last), L"", L"Settings for " + tool::Wide(last) + L".", [id = last, row] { Open([=] { Section(id, row); }); }, nullptr });
        }
        rows.push_back({ L"Create", L"", L"Makes a seed with these settings.", [] { if (!seed.empty()) Generate(); }, nullptr });
        Draw(L"New Randomizer", true);
    }

    static void Seeds()
    {
        rows.clear();
        back = [] { Open(Main, 1); };
        auto all = tool::Seeds();
        if (all.empty()) return Message(L"There are no seeds yet.", { { L"Back", L"", L"", back, nullptr } }, back);
        for (auto& s : all)
            rows.push_back({ s.name, s.installed ? L"(in use)" : L"", s.installed ? L"This seed is already in the game." : L"Load this seed into the game.",
                [s] { if (!s.installed) LoadSeed(s.name, [] { Open(Seeds); }); }, nullptr });
        Draw(L"Load Randomizer", true);
    }

    static void PickFor(int slot, int row)
    {
        rows.clear();
        back = [row] { Open(Slots, row); };
        for (auto& s : tool::Seeds())
            rows.push_back({ s.name, s.installed ? L"(in use)" : L"", L"Use this seed for save " + std::to_wstring(slot) + L".", [s, slot, row] {
                tool::SetSlotSeed(slot, s.name);
                if (s.installed) Open(Slots, row); else LoadSeed(s.name, [] { Open(Slots); });
            }, nullptr });
        rows.push_back({ L"None", L"", L"Forget the seed for this save.", [slot, row] { tool::SetSlotSeed(slot, L""); Open(Slots, row); }, nullptr });
        Draw(L"Save " + std::to_wstring(slot), true);
    }

    static void Slots()
    {
        rows.clear();
        back = [] { Open(Main, 2); };
        for (int i = 1; i <= 99; i++) // 0 is the autosave
        {
            auto time = tool::SlotTime(i), s = tool::SlotSeed(i);
            if (time.empty()) continue;
            int row = (int)rows.size();
            rows.push_back({ L"Save " + std::to_wstring(i), s.empty() ? L"(no seed)" : s,
                L"Saved " + time + L". Pick which seed it is played with, the save itself is not changed.",
                [i, row] { Open([i, row] { PickFor(i, row); }); }, nullptr });
        }
        if (rows.empty()) return Message(L"There are no saves yet.", { { L"Back", L"", L"", back, nullptr } }, back);
        Draw(L"Apply Randomizer to Save", true);
    }

    static void Main()
    {
        rows.clear();
        back = Close;
        rows.push_back({ L"New Randomizer", L"", L"", [] { if (seed.empty()) seed = NewSeed(); Open(New); }, nullptr });
        rows.push_back({ L"Load Randomizer", L"", L"", [] { Open(Seeds); }, nullptr });
        rows.push_back({ L"Apply Randomizer to Save", L"", L"", [] { Open(Slots); }, nullptr });
        rows.push_back({ L"Unload Seed", L"", L"", [] { Restart(L"The game has to restart to unload the seed. It stays in the list, so you can load it again.", L"remove", [] { Open(Main, 3); }); }, nullptr, !tool::Loaded() });
        rows.push_back({ L"Back", L"", L"", Close, nullptr });
        Draw(L"Randomizer", false);
    }

    // --- input ---

    static bool Pad(XINPUT_STATE& s)
    {
        static auto get = (DWORD(WINAPI*)(DWORD, XINPUT_STATE*))GetProcAddress(LoadLibraryW(L"xinput1_4.dll"), "XInputGetState");
        return get && get(0, &s) == ERROR_SUCCESS;
    }

    static bool Held(int k, bool pad, const XINPUT_GAMEPAD& g)
    {
        static const int vk[Keys][2] = { { 'W', VK_UP }, { 'S', VK_DOWN }, { 'A', VK_LEFT }, { 'D', VK_RIGHT }, { VK_RETURN, VK_SPACE }, { VK_ESCAPE, 'C' } };
        static const WORD pads[Keys] = { XINPUT_GAMEPAD_DPAD_UP, XINPUT_GAMEPAD_DPAD_DOWN, XINPUT_GAMEPAD_DPAD_LEFT, XINPUT_GAMEPAD_DPAD_RIGHT, XINPUT_GAMEPAD_A, XINPUT_GAMEPAD_B };
        if ((GetAsyncKeyState(vk[k][0]) | GetAsyncKeyState(vk[k][1])) & 0x8000) return true;
        if (!pad) return false;
        const int dead = 16000;
        return (g.wButtons & pads[k]) || (k == Up && g.sThumbLY > dead) || (k == Down && g.sThumbLY < -dead) || (k == LeftKey && g.sThumbLX < -dead) || (k == RightKey && g.sThumbLX > dead);
    }

    static void Turn(int by)
    {
        auto was = rows[sel].value;
        rows[sel].change(by);
        page();
        if (rows[sel].value != was) Sound(Move);
    }

    static void Press(int k)
    {
        int n = (int)rows.size();
        if ((k == Up || k == Down) && n)
        {
            int to = sel;
            do to = (to + (k == Up ? n - 1 : 1)) % n; while (rows[to].dim && to != sel); // greyed out rows can't be picked
            if (to != sel) Sound(Move);
            if (to < top || to >= top + MaxRows) { sel = to; page(); }
            else Select(to);
        }
        else if ((k == LeftKey || k == RightKey) && n && rows[sel].change) Turn(k == LeftKey ? -1 : 1);
        else if (k == Ok && n)
        {
            if (auto f = rows[sel].ok) { Sound(Confirm); f(); }
            else if (rows[sel].change) Turn(1);
        }
        else if (k == Back && back) { Sound(Cancel); auto f = back; f(); }
    }

    static void Digits()
    {
        static bool was[11];
        for (int i = 0; i <= 10; i++)
        {
            bool now = (i == 10 ? GetAsyncKeyState(VK_BACK) : GetAsyncKeyState('0' + i) | GetAsyncKeyState(VK_NUMPAD0 + i)) & 0x8000;
            bool hit = now && !was[i];
            was[i] = now;
            if (!hit || rows.size() < 2 || rows[1].label != L"Seed" || sel != 1) continue;
            if (i == 10) { if (!seed.empty()) seed.pop_back(); }
            else if (seed.size() < 12) seed += (wchar_t)(L'0' + i);
            page();
        }
    }

    static void Mouse(HWND w)
    {
        static POINT last;
        static bool was;
        POINT p;
        RECT r;
        GetCursorPos(&p);
        ScreenToClient(w, &p);
        GetClientRect(w, &r);
        bool now = GetAsyncKeyState(VK_LBUTTON) & 0x8000, hit = now && !was, moved = p.x != last.x || p.y != last.y;
        was = now;
        last = p;
        if ((!moved && !hit) || r.bottom <= 0) return;
        float s = 720.0f / r.bottom, x = (p.x - r.right / 2.0f) * s + 640, y = p.y * s;
        int i = top + (int)floorf((y - firstY) / Step + 0.5f);
        if (x < 400 || x > 880 || i < top || i >= (int)rows.size() || i >= top + MaxRows || rows[i].dim) return;
        if (i != sel) { Sound(Move); Select(i); }
        if (!hit) return;
        Press(rows[i].change && x < 640 ? LeftKey : Ok);
    }

    static void Input()
    {
        static ULONGLONG since[Keys], next[Keys];
        auto w = GetForegroundWindow();
        DWORD pid = 0;
        GetWindowThreadProcessId(w, &pid);
        bool front = pid == GetCurrentProcessId();
        XINPUT_STATE s{};
        bool pad = front && Pad(s);
        auto now = GetTickCount64();
        for (int k = 0; k < Keys; k++)
        {
            bool held = front && Held(k, pad, s.Gamepad);
            if (!held) { since[k] = 0; continue; }
            bool fresh = !since[k];
            if (fresh) since[k] = now, next[k] = now + 400;
            else if (k > RightKey || now < next[k]) continue;
            else next[k] = now + 70;
            if (canvas && job == 0) return Press(k);
        }
        if (front && canvas && job == 0) { Digits(); if (canvas) Mouse(w); }
    }

    // --- title screen ---

    typedef void (*Clicked)(void*, int, void*, void*);
    static const int ClickSlot = 12; // Execute in the list's click delegate
    static const int ListIndex = 0x378, ListClick = 0x3a0, ButtonFlags = 0x3e8; // native members, no field to look these up by
    static void* clickTable[24];
    static Clicked realClick;
    static void* label;
    static bool wantOpen, ownSound;
    static ULONGLONG closedAt, hiddenAt;

    static void OnClick(void* self, int index, void* a, void* b)
    {
        if (canvas || GetTickCount64() - closedAt < 400) return; // the key that closed the menu
        if (index == buttonIndex && button) { wantOpen = ownSound = true; return; }
        realClick(self, index, a, b);
    }

    struct Array { Object** data; int num, max; };
    static Array& Buttons() { return *(Array*)((char*)list + ui::Offset(list, "m_ButtonList")); }

    static bool Visible(Object* o)
    {
        uint8_t v = 0;
        ui::Call(o, "GetVisibility", &v);
        return v != 1 && v != 2;
    }

    static bool InList()
    {
        auto& all = Buttons();
        return buttonIndex < all.num && all.data[buttonIndex] == button;
    }

    // the game writes the old playstation label back whenever it refreshes its texts
    static void KeepLabel()
    {
        auto text = ui::Get(button, "m_ButtonKSText");
        auto& now = *(void**)((char*)text + ui::Offset(text, "Text"));
        if (label && now == label) return;
        ui::SetText(text, L"Randomizer");
        label = now;
    }

    // the console save import buttons are always in the list but hidden on pc, so one of those becomes ours
    static bool AddButton()
    {
        list = ui::Get(title, "m_MenuButtonList");
        if (!list) return false;
        auto& all = Buttons();
        if (!all.data || all.num < 8) return false;
        for (int i = 0; i < all.num; i++) if (!all.data[i] || !ui::Get(all.data[i], "m_ButtonKSText")) return false;
        auto click = *(void***)((char*)list + ListClick);
        if (!click) return false; // not hooked up yet
        if (!Visible(all.data[0])) return false;
        ui::Init();
        for (int i = 3; i < all.num - 1; i++)
        {
            if (Visible(all.data[i])) continue;
            button = all.data[i];
            buttonIndex = i;
            uint8_t show = 0;
            bool on = true;
            label = nullptr;
            KeepLabel();
            ui::Call(button, "SetVisibility", &show);
            ui::Call(button, "SetIsEnabled", &on);
            memcpy((char*)button + ButtonFlags, (char*)all.data[2] + ButtonFlags, 8); // enabled, same as Options
            struct { Object* anim; uint8_t type; } a{ ui::Get(button, "m_AnimDefault"), 0 };
            ui::Call(button, "RequestPlayAnim", &a);

            auto table = *(void***)click;
            if (table != clickTable)
            {
                memcpy(clickTable, table, sizeof clickTable);
                realClick = (Clicked)table[ClickSlot];
                clickTable[ClickSlot] = (void*)OnClick;
                *(void***)click = clickTable;
            }
            Log("button added");
            return true;
        }
        Log("no free button on the title screen");
        return true;
    }

    // the game rebuilds its buttons after "press any key"
    static bool StillThere() { return InList() && Visible(button); }

    // --- keeping input away from the game while the menu is open ---

    static WNDPROC gameProc;
    static bool eaten[256];
    typedef DWORD(WINAPI* GetPad)(DWORD, XINPUT_STATE*);
    static GetPad realPad;

    // the title screen and its buttons are gone during play, don't touch them then
    static ULONGLONG ticked;
    static bool OnTitle() { return GetTickCount64() - ticked < 500; }

    static bool Blocking() { return OnTitle() && (canvas || wantOpen || GetTickCount64() - closedAt < 300); }

    // confirming a button locks the list until the screen it opens is done, so ours is caught before that
    static bool OnButton()
    {
        if (!OnTitle() || !button || !list || Blocking() || *(int*)((char*)list + ListIndex) != buttonIndex) return false;
        if (GetTickCount64() - hiddenAt < 300) return false; // the key was for "press any key"
        auto bonus = ui::Get(title, "m_SaveDataLinkUI");
        bool open = false;
        if (bonus) ui::Call(bonus, "IsVisible", &open);
        return !open;
    }

    static bool Over(LPARAM at, HWND w)
    {
        RECT r;
        GetClientRect(w, &r);
        float s = 720.0f / max(1L, r.bottom), x = ((short)LOWORD(at) - r.right / 2.0f) * s, y = (short)HIWORD(at) * s;
        return fabsf(x) < 140 && y > 560 && y < 608; // fourth of the five buttons
    }

    static LRESULT CALLBACK WindowProc(HWND w, UINT m, WPARAM wp, LPARAM lp)
    {
        try
        {
            if (m == WM_KEYDOWN || m == WM_SYSKEYDOWN)
            {
                bool alt = m == WM_SYSKEYDOWN; // alt+f4 and alt+enter still work
                if (!alt && (wp == VK_RETURN || wp == VK_SPACE) && !(lp & (1 << 30)) && OnButton()) wantOpen = true;
                if (!alt && (Blocking() || (eaten[wp & 255] && (lp & (1 << 30))))) { eaten[wp & 255] = true; return 0; }
            }
            else if (m == WM_KEYUP) eaten[wp & 255] = false;
            else if (m == WM_CHAR && Blocking()) return 0;
            else if (m == WM_LBUTTONDOWN || m == WM_LBUTTONDBLCLK)
            {
                if (Over(lp, w) && OnButton()) wantOpen = true;
                if (Blocking()) return 0;
            }
            else if ((m == WM_RBUTTONDOWN || m == WM_MBUTTONDOWN || m == WM_MOUSEWHEEL || m == WM_MOUSEMOVE) && Blocking()) return 0;
        }
        catch (...) { Log("input check failed"); }
        return CallWindowProcW(gameProc, w, m, wp, lp);
    }

    static DWORD WINAPI PadHook(DWORD i, XINPUT_STATE* s)
    {
        static bool wait;
        auto res = realPad(i, s);
        if (res != ERROR_SUCCESS || i != 0) return res;
        try { if ((s->Gamepad.wButtons & XINPUT_GAMEPAD_A) && !wait && OnButton()) wantOpen = true; } catch (...) { }
        if (Blocking()) wait = true;
        else if (!s->Gamepad.wButtons) wait = false;
        if (wait) s->Gamepad = {};
        return res;
    }

    static void HookInput()
    {
        static bool done;
        if (done) return;
        HWND w = nullptr;
        DWORD pid = 0;
        while ((w = FindWindowExW(nullptr, w, L"UnrealWindow", nullptr)) != nullptr)
            if (GetWindowThreadProcessId(w, &pid) && pid == GetCurrentProcessId()) break;
        if (!w) return;
        done = true;
        gameProc = (WNDPROC)SetWindowLongPtrW(w, GWLP_WNDPROC, (LONG_PTR)WindowProc);

        auto x = LoadLibraryW(L"xinput1_4.dll");
        realPad = x ? (GetPad)GetProcAddress(x, "XInputGetState") : nullptr;
        if (!realPad) return;
        auto base = (char*)GetModuleHandleW(nullptr);
        auto nt = (IMAGE_NT_HEADERS*)(base + ((IMAGE_DOS_HEADER*)base)->e_lfanew);
        auto& dir = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_DELAY_IMPORT]; // xinput is delay loaded
        bool hooked = false;
        for (auto d = (IMAGE_DELAYLOAD_DESCRIPTOR*)(base + dir.VirtualAddress); dir.VirtualAddress && d->DllNameRVA; d++)
        {
            if (_stricmp(base + d->DllNameRVA, "XINPUT1_4.dll")) continue;
            auto name = (IMAGE_THUNK_DATA*)(base + d->ImportNameTableRVA);
            auto slot = (void**)(base + d->ImportAddressTableRVA);
            for (; name->u1.AddressOfData; name++, slot++)
            {
                bool get = IMAGE_SNAP_BY_ORDINAL(name->u1.Ordinal) ? IMAGE_ORDINAL(name->u1.Ordinal) == 2
                    : !strcmp(((IMAGE_IMPORT_BY_NAME*)(base + name->u1.AddressOfData))->Name, "XInputGetState");
                if (!get) continue;
                DWORD old;
                VirtualProtect(slot, 8, PAGE_READWRITE, &old);
                *slot = (void*)PadHook;
                VirtualProtect(slot, 8, old, &old);
                hooked = true;
            }
        }
        if (!hooked) Log("couldn't hook the controller");
    }

    void Stop() { canvas = nullptr; wantOpen = false; closedAt = 0; button = nullptr; }

    // only made see-through, a hidden list loses the keyboard
    static void ShowTitle(bool on)
    {
        ui::Fade(list, on ? 1.0f : 0.0f);
        ui::Fade(ui::Get(title, "m_MenuGuideItem"), on ? 1.0f : 0.0f);
        if (on) Logo(true);
    }

    void Tick(Object* t)
    {
        static bool done;
        static int wait;
        ticked = GetTickCount64();
        if (t != title) { title = t; canvas = button = nullptr; done = false; wait = 30; }
        if (!done) { if (--wait <= 0) done = AddButton(); return; }
        if (!Visible(list)) hiddenAt = GetTickCount64();
        if (button && !canvas)
        {
            if (--wait <= 0)
            {
                wait = 15;
                if (!StillThere()) { button = nullptr; done = false; return; }
            }
            if (InList()) KeepLabel();
        }
        if (job > 1 && after) { auto f = after; after = nullptr; f(); }
        if (wantOpen)
        {
            wantOpen = false;
            if (!ui::FindSounds()) Log("no sound object");
            if (!ownSound) Sound(Confirm);
            ownSound = false;
            if (tool::options.empty() && !tool::Load(error)) Log("%s", error.c_str());
            ShowTitle(false);
            if (tool::options.empty()) Failed(error, Close); else Open(Main);
        }
        HookInput();
        Input();
        if (closing)
        {
            closing = false;
            if (canvas) ui::Remove(canvas);
            canvas = nullptr;
            closedAt = GetTickCount64();
            ShowTitle(true);
        }
    }
}
