// 天狼（sirius）: MIT License, Copyright (C) 2008-2010, MATSUMOTO Reiji
// dllmain.cpp : DLL のエントリポイント。
// kasane: ローダーロックの中では、何もしない（MS の DLL Best Practices）。元は、ここでファイルログ（シェルの呼び出し）・
// msctf.dll の読み込み・TLS の確保をしていて、全プロセスへの注入のたびに払っていた。初期化は、最初のフックの呼び出しまで遅らせる。
#include "stdafx.h"
#include "sirius_hook.h"

HMODULE siriusHookModule = NULL;

BOOL APIENTRY DllMain(HMODULE hModule, DWORD reason, LPVOID /*reserved*/)
{
  if (reason == DLL_PROCESS_ATTACH) {
    siriusHookModule = hModule;
    DisableThreadLibraryCalls(hModule);
  }
  return TRUE;
}
