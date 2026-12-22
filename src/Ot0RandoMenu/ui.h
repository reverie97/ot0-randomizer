#pragma once
#include "unreal.h"

// draws with the game's own text and image widgets. positions are for a 1280x720 screen, like the game's
namespace ui
{
    using ue::Object;
    struct Color { float r, g, b, a; };
    enum Align : uint8_t { Left, Center, Right };

    void Call(Object* o, const char* fn, void* args = nullptr);
    Object* Get(Object* o, const char* field);
    int Offset(Object* o, const char* field);

    void Init();
    Object* Canvas(Object* title);
    Object* Button(Object* canvas, float y, const std::wstring& s);
    void Label(Object* button, const std::wstring& s);
    void Play(Object* button, const char* anim);
    void Fade(Object* o, float opacity);
    Object* Named(const char* name);
    Object* Box(Object* canvas, float x, float y, float w, float h, Color c);
    Object* Text(Object* canvas, float x, float y, float w, float h, const std::wstring& s, float size, Align a, Color c, bool wrap = false);
    void SetText(Object* text, const std::wstring& s);
    void Show(Object* o, bool on);
    void Remove(Object* o);
    bool FindSounds();
    void Sound(int id); // row of the game's SoundList
}
