#pragma once
#include <string>
#include <vector>

struct Option { std::string section, name, label, def, values, help, value; };
struct Preset { std::string name, help, sets; };
struct Seed { std::wstring name; bool installed; };

// everything about seeds is done by ot0-rando.exe, this only runs it
namespace tool
{
    extern std::wstring folder;
    extern std::vector<Option> options;
    extern std::vector<Preset> presets;

    std::wstring Wide(const std::string& s);
    std::string Narrow(const std::wstring& s);
    bool Load(std::string& error);
    void Use(const Preset& p);
    std::vector<Seed> Seeds();
    bool Make(const std::wstring& seed, std::string& error);
    bool Loaded(); // any seed in the game
    bool RunAfterExit(const std::wstring& args);
    std::wstring SlotSeed(int slot);
    void SetSlotSeed(int slot, const std::wstring& seed);
    std::wstring SlotTime(int slot);
}
