#pragma once
#include "unreal.h"

void Log(const char* fmt, ...);
namespace menu { void Tick(ue::Object* title); void Stop(); }
