#include "unreal.h"

namespace ue
{
    struct ObjectArray { uint8_t** chunks; void* prealloc; int max, num, maxChunks, numChunks; };
    struct NamePool { void* lock; uint32_t block, cursor; uint8_t* blocks[8192]; };

    static ObjectArray* objects;
    static NamePool* names;
    int processEvent = -1;

    static bool Readable(const void* p, size_t n)
    {
        MEMORY_BASIC_INFORMATION m;
        if ((uintptr_t)p < 0x10000 || !VirtualQuery(p, &m, sizeof m) || m.State != MEM_COMMIT) return false;
        if (m.Protect & (PAGE_NOACCESS | PAGE_GUARD)) return false;
        return (uint8_t*)p + n <= (uint8_t*)m.BaseAddress + m.RegionSize;
    }

    static IMAGE_SECTION_HEADER* Section(const char* name)
    {
        auto base = (uint8_t*)GetModuleHandleW(nullptr);
        auto nt = (IMAGE_NT_HEADERS*)(base + ((IMAGE_DOS_HEADER*)base)->e_lfanew);
        auto s = IMAGE_FIRST_SECTION(nt);
        for (int i = 0; i < nt->FileHeader.NumberOfSections; i++, s++)
            if (strncmp((char*)s->Name, name, 8) == 0) return s;
        return nullptr;
    }

    std::string Str(Name n)
    {
        uint32_t b = n.id >> 16, o = (n.id & 0xFFFF) * 2;
        if (!names || b > names->block || !names->blocks[b]) return "?";
        uint8_t* e = names->blocks[b] + o;
        uint16_t h = *(uint16_t*)e;
        int len = h >> 6;
        std::string s;
        if (h & 1) for (int i = 0; i < len; i++) s += (char)((wchar_t*)(e + 2))[i];
        else s.assign((char*)e + 2, len);
        if (n.number) s += "_" + std::to_string(n.number - 1);
        return s;
    }

    int Count() { return objects ? objects->num : 0; }
    Object* At(int i)
    {
        uint8_t* c = objects->chunks[i >> 16];
        return c ? *(Object**)(c + (i & 0xFFFF) * 24) : nullptr;
    }

    Property* FindProp(Struct* s, const char* name)
    {
        for (; s; s = s->super)
            for (auto p = s->props; p; p = (Property*)p->next) if (Str(p->name) == name) return p;
        return nullptr;
    }

    Object* FindFunc(Struct* s, const char* name)
    {
        for (; s; s = s->super)
            for (auto f = s->children; f; f = ((Struct*)f)->nextField) if (Str(f->name) == name) return f;
        return nullptr;
    }

    // UObject::ProcessEvent tests FunctionFlags for FUNC_Native near the top and FUNC_HasOutParms further down
    static int FindProcessEvent(void** vt)
    {
        auto has = [](uint8_t* f, int range, uint32_t mask)
        {
            for (int i = 0; i < range; i++)
                if (f[i] == 0xF7 && *(uint32_t*)(f + i + 2) == 0xB0 && *(uint32_t*)(f + i + 6) == mask) return true;
            return false;
        };
        for (int i = 40; i < 110; i++)
        {
            auto f = (uint8_t*)vt[i];
            if (!Readable(f, 0xF10)) continue;
            if (has(f, 0x400, 0x400) && has(f, 0xF00, 0x400000)) return i;
        }
        return -1;
    }

    bool Init()
    {
        auto base = (uint8_t*)GetModuleHandleW(nullptr);
        auto s = Section(".data");
        if (!s) return false;
        uint8_t *p = base + s->VirtualAddress, *end = p + s->Misc.VirtualSize - sizeof(ObjectArray);
        for (; p < end; p += 8)
        {
            if (!names)
            {
                auto n = (NamePool*)p;
                if (n->block < 8192 && n->cursor && n->cursor <= 0x20000 && Readable(n->blocks[0], 64) && memcmp(n->blocks[0] + 2, "None", 4) == 0
                    && memcmp(n->blocks[0] + 8, "ByteProperty", 12) == 0) names = n;
            }
            if (!objects)
            {
                auto a = (ObjectArray*)p;
                if (a->num > 10000 && a->num <= a->max && a->max <= 0x1000000 && a->maxChunks == (a->max + 0xFFFF) / 0x10000
                    && a->numChunks == (a->num + 0xFFFF) / 0x10000 && Readable(a->chunks, 8) && Readable(a->chunks[0], 48))
                {
                    auto o = *(Object**)a->chunks[0];
                    if (Readable(o, 0x30) && o->index == 0 && Readable(o->vtable, 0x300)) objects = a;
                }
            }
            if (names && objects) break;
        }
        if (!names || !objects) return false;
        processEvent = FindProcessEvent(At(0)->vtable);
        return processEvent > 0;
    }
}
