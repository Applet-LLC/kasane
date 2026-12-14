// 天狼（sirius）: MIT License, Copyright (C) 2008-2010, MATSUMOTO Reiji
// sirius_hook.cpp: グローバルフックと共有メモリ。
// kasane: 元の実装から、kasane が使わない機能（制御メッセージのコマンド・nature buffer・composition の取得・
// WH_GETMESSAGE と WH_CALLWNDPROC のフック・DLL の自己固定）を削った。フックは WH_CALLWNDPROCRET の 1 本で、
// 見るメッセージは WM_SETFOCUS と IME の 2 つだけ。ほかは、すぐ次へ渡す。
#include "stdafx.h"
#include <stddef.h>
#include <sddl.h>
#include <sirius/commonValues.h>
#include <sirius/siriusLogger.h>
#include "sirius_hook.h"
#include "tsfValues.h"
#include "sirius_timing.h"

#pragma data_seg( ".HookData" )
HHOOK hSendMessageHook = NULL;
bool m_isHooked = false;
#pragma data_seg()

static HANDLE hMapping = NULL;
static CcommonValues* pCv = NULL;
static bool g_openFailed = false; // このプロセスでは開けなかった（以後は試さない。AppContainer・低い整合性レベルなど）

static const wchar_t kMappingName[] = L"KASANE_SIRIUS_VALUES1";

// ホスト（SiriusSetupHook）: 共有メモリを作る。全アプリ（AppContainer・低い整合性レベル）から開けるように、
// ALL APPLICATION PACKAGES に読み書きを許し、整合性レベルを低にする。SDDL が使えなければ、元と同じ NULL DACL。
static HANDLE createMapping()
{
  SECURITY_ATTRIBUTES sa = { sizeof(sa), NULL, FALSE };
  PSECURITY_DESCRIPTOR psd = NULL;
  if (ConvertStringSecurityDescriptorToSecurityDescriptorW(
        L"D:(A;;GA;;;WD)(A;;GA;;;AC)S:(ML;;NW;;;LW)", SDDL_REVISION_1, &psd, NULL))
    sa.lpSecurityDescriptor = psd;

  SECURITY_DESCRIPTOR sd;
  if (!sa.lpSecurityDescriptor && InitializeSecurityDescriptor(&sd, SECURITY_DESCRIPTOR_REVISION) &&
      SetSecurityDescriptorDacl(&sd, TRUE, NULL, FALSE))
    sa.lpSecurityDescriptor = &sd;

  HANDLE h = CreateFileMappingW(INVALID_HANDLE_VALUE, &sa, PAGE_READWRITE, 0, sizeof(CcommonValues), kMappingName);
  if (!h && psd) {
    // 上の ACL で作れなかったとき（すでに別の ACL で同名のものがある場合など）は、元と同じ NULL DACL で試す。
    SECURITY_DESCRIPTOR open;
    if (InitializeSecurityDescriptor(&open, SECURITY_DESCRIPTOR_REVISION) && SetSecurityDescriptorDacl(&open, TRUE, NULL, FALSE)) {
      sa.lpSecurityDescriptor = &open;
      h = CreateFileMappingW(INVALID_HANDLE_VALUE, &sa, PAGE_READWRITE, 0, sizeof(CcommonValues), kMappingName);
    }
  }
  if (!h) LOG("CreateFileMapping() failed. Error=%d", GetLastError());
  if (psd) LocalFree(psd);
  return h;
}

static bool mapView()
{
  pCv = (CcommonValues*)MapViewOfFile(hMapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(CcommonValues));
  if (!pCv) {
    LOG("MapViewOfFile() failed. Error=%d", GetLastError());
    CloseHandle(hMapping);
    hMapping = NULL;
    return false;
  }
  return true;
}

// フックの中: 既にあるものを開く。失敗は、プロセスごとに 1 回だけ試す。
static bool openCommonValue()
{
  if (pCv) return true;
  if (g_openFailed) return false;
  sirius_timing::Scope timing("openCommonValue", 0, 0.0);
  hMapping = OpenFileMappingW(FILE_MAP_ALL_ACCESS, FALSE, kMappingName);
  if (!hMapping || !mapView()) {
    g_openFailed = true;
    return false;
  }
  return true;
}

CcommonValues* siriusValuesIfOpen()
{
  return pCv;
}

static void publishFocus(HWND hWnd)
{
  static wchar_t moduleName[MAX_PATH] = L"";
  if (!moduleName[0]) {
    if (!GetModuleFileNameW(NULL, moduleName, MAX_PATH - 1)) wcscpy_s(moduleName, MAX_PATH, L"[ERROR]");
  }
  wcscpy_s(pCv->m_moduleName, MAX_PATH, moduleName);
#ifdef _WIN64
  pCv->m_x64 = 1;
#else
  pCv->m_x64 = 0;
#endif
  pCv->m_hWndFocus = hWnd;
  pCv->m_processId = GetCurrentProcessId();
  pCv->m_threadId = GetCurrentThreadId();
  tsfOnFocus(pCv);
}

static LRESULT CALLBACK CallWndRetProc(int nCode, WPARAM wParam, LPARAM lParam)
{
  if (nCode == HC_ACTION && m_isHooked) {
    const CWPRETSTRUCT* m = (const CWPRETSTRUCT*)lParam;
    switch (m->message) {
    case WM_SETFOCUS: {
      // 前面のウィンドウ（かその子）が受けたフォーカスだけを追う。
      HWND fg = GetForegroundWindow();
      if (fg && (fg == m->hwnd || IsChild(fg, m->hwnd)) && openCommonValue()) {
        sirius_timing::Scope timing("WM_SETFOCUS", 0, 1.0);
        publishFocus(m->hwnd);
      }
      break;
    }
    case WM_IME_SETCONTEXT:
    case WM_IME_NOTIFY:
      // 監視がまだ整っていないスレッドだけ、もう一度試す（元の 1 秒タイマーの代わり）。
      if (pCv) tsfRetryIfIncomplete(pCv);
      break;
    }
  }
  return CallNextHookEx(NULL, nCode, wParam, lParam);
}

void SiriusReleaseHook()
{
  if (!pCv) return;
  m_isHooked = false; // フックが外れる前にフックルーチンに飛び込む可能性があるので、このフラグを先に落とす。
  pCv->m_isHooked = m_isHooked;

  if (hSendMessageHook) {
    UnhookWindowsHookEx(hSendMessageHook);
    hSendMessageHook = NULL;
  }

  UnmapViewOfFile(pCv);
  pCv = NULL;
  CloseHandle(hMapping);
  hMapping = NULL;
  // 各プロセスに DLL を外させるきっかけ（メッセージを 1 通送る）。待たない。
  PostMessageW(HWND_BROADCAST, WM_NULL, 0, 0);
}

CcommonValues* SiriusSetupHook(DWORD dwMessageId)
{
  if (!pCv) {
    hMapping = createMapping();
    if (!hMapping || !mapView()) return NULL;
    g_openFailed = false;
  }
  if (hSendMessageHook) return pCv; // 入れ済み

  if (dwMessageId) {
    ::memset(pCv, 0, sizeof(CcommonValues));
    pCv->m_wm_sirius_controll = dwMessageId;
  }
  hSendMessageHook = SetWindowsHookExW(WH_CALLWNDPROCRET, (HOOKPROC)CallWndRetProc, siriusHookModule, 0);
  if (!hSendMessageHook) {
    LOG("SetWindowsHookEx() failed. Error=%d", GetLastError());
    SiriusReleaseHook();
    return NULL;
  }

  m_isHooked = true; // hook中であることを示す。
  pCv->m_isHooked = m_isHooked;
  return pCv;
}

CcommonValues* SiriusCommonValue()
{
  openCommonValue();
  return pCv;
}

// kasane: ホスト側が構造体のフィールドの位置を DLL から得る（C# 側で構造体を再定義しない）。
// 値は DLL 自身の offsetof なので、構造体を変えても、ホストは再ビルドなしで合う。
void SiriusGetLayout(SiriusLayout* out)
{
  if (!out) return;
  out->cbSize = sizeof(CcommonValues);
  out->version = SIRIUS_LAYOUT_VERSION;
  out->hWndFocus = (DWORD)offsetof(CcommonValues, m_hWndFocus);
  out->hWndFront = (DWORD)offsetof(CcommonValues, m_hWndFront);
  out->conversion = (DWORD)offsetof(CcommonValues, m_conversion);
  out->imeStatus = (DWORD)offsetof(CcommonValues, m_bImeStatus);
  out->supportTsf = (DWORD)offsetof(CcommonValues, m_supportTsf);
  out->supportTsfOpenClose = (DWORD)offsetof(CcommonValues, m_supportTsfOpenClose);
  out->supportTsfConversion = (DWORD)offsetof(CcommonValues, m_supportTsfConversion);
  out->processId = (DWORD)offsetof(CcommonValues, m_processId);
  out->isHooked = (DWORD)offsetof(CcommonValues, m_isHooked);
}
