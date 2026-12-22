#pragma once
#include <windows.h>
#include <cstdint>
#include <string>
#include <vector>

// just enough of unreal 5.4 to find objects, read their fields and call their functions
namespace ue
{
    struct Name { uint32_t id, number; };
    struct Object { void** vtable; int flags; int index; struct Struct* cls; Name name; Object* outer; };
    struct Field { void** vtable; Name* cls; void* owner; Field* next; Name name; };
    struct Property : Field { int flags, pad; int dim, size; uint64_t bits; uint16_t rep; uint8_t cond, pad2; int offset; };
    struct Struct : Object
    {
        Object* nextField;           // 28
        void* structBase[2];         // 30
        Struct* super;               // 40
        Object* children;            // 48
        Property* props;             // 50
        int size, align;             // 58
    };

    bool Init();
    std::string Str(Name n);
    int Count();
    Object* At(int i);
    Property* FindProp(Struct* s, const char* name);
    Object* FindFunc(Struct* s, const char* name);
    extern int processEvent;         // vtable slot
}
