#include "ui.h"
#include <map>
#include <stdexcept>

namespace ui
{
    struct Vec { double x, y; };
    struct String { const wchar_t* data; int num, max; };
    struct FText { void* data; uint64_t flags; };

    static Object *kismetText, *gameplay, *canvasClass, *imageClass, *textClass, *buttonClass, *widgets, *tree, *fontFrom, *owner;

    static Object* Find(const char* cls, const char* name)
    {
        for (int i = 0; i < ue::Count(); i++)
        {
            auto o = ue::At(i);
            if (o && o->cls && ue::Str(o->name) == name && ue::Str(o->cls->name) == cls) return o;
        }
        throw std::runtime_error(std::string("couldn't find ") + name);
    }

    void Call(Object* o, const char* fn, void* args)
    {
        if (!o) throw std::runtime_error(std::string("nothing to call ") + fn + " on");
        static std::map<std::pair<void*, std::string>, Object*> known;
        auto& f = known[{ o->cls, fn }];
        if (!f) f = ue::FindFunc(o->cls, fn);
        if (!f) throw std::runtime_error(std::string("no function ") + fn);
        char none[16] = {};
        ((void (*)(Object*, Object*, void*))o->vtable[ue::processEvent])(o, f, args ? args : none);
    }

    int Offset(Object* o, const char* field)
    {
        static std::map<std::pair<void*, std::string>, int> known;
        auto [it, fresh] = known.try_emplace({ o->cls, field }, 0);
        if (fresh)
        {
            auto p = ue::FindProp(o->cls, field);
            if (!p) { known.erase(it); throw std::runtime_error(std::string("no field ") + field); }
            it->second = p->offset;
        }
        return it->second;
    }

    Object* Get(Object* o, const char* field) { return *(Object**)((char*)o + Offset(o, field)); }

    static Object* Spawn(Object* cls)
    {
        struct { Object *cls, *outer, *ret; } a{ cls, tree, nullptr };
        Call(gameplay, "SpawnObject", &a);
        if (!a.ret) throw std::runtime_error("SpawnObject failed");
        return a.ret;
    }

    static void Place(Object* canvas, Object* o, float x, float y, float w, float h)
    {
        struct { Object *content, *slot; } a{ o, nullptr };
        Call(canvas, "AddChildToCanvas", &a);
        Vec anchors[2] = { { 0.5, 0.5 }, { 0.5, 0.5 } }, size{ w, h };
        Call(a.slot, "SetAnchors", anchors);
        Call(a.slot, "SetSize", &size);
        Vec at{ x - 640.0, y - 360.0 };
        Call(a.slot, "SetPosition", &at);
    }

    void Init()
    {
        if (textClass) return;
        kismetText = Find("KismetTextLibrary", "Default__KismetTextLibrary");
        gameplay = Find("GameplayStatics", "Default__GameplayStatics");
        canvasClass = Find("Class", "CanvasPanel");
        imageClass = Find("Class", "Image");
        widgets = Find("WidgetBlueprintLibrary", "Default__WidgetBlueprintLibrary");
        textClass = Find("Class", "KSTextBlock");
    }

    Object* Canvas(Object* title)
    {
        tree = Get(title, "WidgetTree");
        auto list = Get(title, "m_MenuButtonList");
        auto first = **(Object***)((char*)list + Offset(list, "m_ButtonList"));
        buttonClass = first->cls;
        fontFrom = Get(first, "m_ButtonKSText");
        owner = title;

        auto c = Spawn(canvasClass);
        struct { Object *content, *slot; } a{ c, nullptr };
        Call(Get(title, "m_TitleRoot"), "AddChild", &a);
        uint8_t fill = 0;
        Call(a.slot, "SetHorizontalAlignment", &fill);
        Call(a.slot, "SetVerticalAlignment", &fill);
        return c;
    }

    // a real title screen button, centred on y
    Object* Button(Object* canvas, float y, const std::wstring& s)
    {
        struct { Object *player; } p{};
        Call(owner, "GetOwningPlayer", &p);
        struct { Object *world, *cls, *player, *ret; } a{ owner, buttonClass, p.player, nullptr };
        Call(widgets, "Create", &a);
        if (!a.ret) throw std::runtime_error("couldn't make a button");
        struct { Object *content, *slot; } add{ a.ret, nullptr };
        Call(canvas, "AddChildToCanvas", &add);
        Vec anchors[2] = { { 0.5, 0.5 }, { 0.5, 0.5 } }, middle{ 0.5, 0.5 }, at{ 0, y - 360.0 };
        bool fit = true;
        Call(add.slot, "SetAnchors", anchors);
        Call(add.slot, "SetAlignment", &middle);
        Call(add.slot, "SetAutoSize", &fit);
        Call(add.slot, "SetPosition", &at);
        Show(a.ret, true);
        Label(a.ret, s);
        return a.ret;
    }

    void Label(Object* button, const std::wstring& s) { SetText(Get(button, "Txt_MenuText"), s); }

    void Play(Object* button, const char* anim)
    {
        struct { Object* anim; float start; int loops; uint8_t mode; float speed; bool restore; Object* ret; } a{ Get(button, anim), 0, 1, 0, 1, false, nullptr };
        Call(button, "StopAllAnimations");
        Call(button, "PlayAnimation", &a);
    }

    void Fade(Object* o, float opacity) { Call(o, "SetRenderOpacity", &opacity); }

    // title screen parts that aren't fields of the class
    Object* Named(const char* name)
    {
        for (int i = 0; i < ue::Count(); i++)
        {
            auto o = ue::At(i);
            if (o && o->outer == tree && ue::Str(o->name) == name) return o;
        }
        return nullptr;
    }

    Object* Box(Object* canvas, float x, float y, float w, float h, Color c)
    {
        auto o = Spawn(imageClass);
        Place(canvas, o, x, y, w, h);
        Call(o, "SetColorAndOpacity", &c);
        return o;
    }

    static void SetSize(Object* text, float size)
    {
        static int at = -1;
        auto p = ue::FindProp(text->cls, "Font");
        if (at < 0)
        {
            auto s = ue::FindProp(*(ue::Struct**)((char*)p + 0x70), "Size");
            if (!s) throw std::runtime_error("no font size");
            at = s->offset;
        }
        alignas(16) char font[256];
        memcpy(font, (char*)fontFrom + Offset(fontFrom, "Font"), p->size);
        *(float*)(font + at) = size;
        Call(text, "SetFont", font);
    }

    static void SetColor(Object* o, Color c)
    {
        struct { Color c; uint8_t rule; } slate{ c, 0 };
        Call(o, "SetColorAndOpacity", &slate);
    }

    Object* Text(Object* canvas, float x, float y, float w, float h, const std::wstring& s, float size, Align a, Color c, bool wrap)
    {
        auto o = Spawn(textClass);
        *((uint8_t*)o + Offset(o, "Justification")) = a;
        if (wrap) *(float*)((char*)o + Offset(o, "WrapTextAt")) = w;
        SetSize(o, size);
        Place(canvas, o, x, y, w, h);
        SetColor(o, c);
        SetText(o, s);
        return o;
    }

    void SetText(Object* text, const std::wstring& s)
    {
        struct { String s; FText ret; } conv{ { s.c_str(), (int)s.size() + 1, (int)s.size() + 1 }, {} };
        Call(kismetText, "Conv_StringToText", &conv);
        struct { FText text; float width; bool only; } a{ conv.ret, 0, false };
        Call(text, "SetText", &a);
    }

    void Show(Object* o, bool on)
    {
        uint8_t v = on ? 3 : 1; // HitTestInvisible, so the mouse is handled here and not by the game
        Call(o, "SetVisibility", &v);
    }

    void Remove(Object* o) { Call(o, "RemoveFromParent"); }

    // the sound functions sit on objects the game makes itself, so look for the living one
    static Object* Living(const char* fn)
    {
        Object* cls = nullptr;
        for (int i = 0; i < ue::Count() && !cls; i++)
        {
            auto o = ue::At(i);
            if (o && o->cls && ue::Str(o->name) == fn && ue::Str(o->cls->name) == "Function") cls = o->outer;
        }
        if (!cls) return nullptr;
        for (int i = 0; i < ue::Count(); i++)
        {
            auto o = ue::At(i);
            if (!o || (o->flags & 0x30)) continue; // class defaults and archetypes
            for (auto c = o->cls; c; c = c->super) if (c == cls) return o;
        }
        return nullptr;
    }

    static Object* sounds;

    bool FindSounds() { return (sounds = Living("ExecRequestPlaySeById")) != nullptr; }

    void Sound(int id)
    {
        if (!sounds) return;
        struct { int id, volume; bool ret; } a{ id, 100, false };
        Call(sounds, "ExecRequestPlaySeById", &a);
    }
}
