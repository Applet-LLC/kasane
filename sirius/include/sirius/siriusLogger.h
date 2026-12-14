// 天狼（sirius）: MIT License, Copyright (C) 2008-2010, MATSUMOTO Reiji
#pragma once

// kasane: 元のファイルログ（SimpleLogger。DllMain でシェルを呼んでいた）は廃止した。
// デバッグビルドだけ OutputDebugString に出す。リリースでは何もしない。
#ifdef _DEBUG
#include <stdio.h>
#include <windows.h>
inline void SiriusDebugLog(const char* fmt, ...)
{
  char buf[512];
  va_list args;
  va_start(args, fmt);
  _vsnprintf_s(buf, sizeof(buf), _TRUNCATE, fmt, args);
  va_end(args);
  OutputDebugStringA(buf);
  OutputDebugStringA("\n");
}
#define LOG(...) SiriusDebugLog(__VA_ARGS__)
#else
#define LOG(...) ((void)0)
#endif
