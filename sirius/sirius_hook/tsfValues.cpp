// 天狼（sirius）: MIT License, Copyright (C) 2008-2010, MATSUMOTO Reiji
#include "stdafx.h"
#include <new>
#include <msctf.h>
#include <sirius/commonValues.h>
#include <sirius/tsfCompartment.h>
#include <sirius/siriusLogger.h>
#include "tsfValues.h"
#include "sirius_hook.h"
#include "sirius_timing.h"

namespace {

typedef HRESULT (WINAPI *PTF_GETTHREADMGR)(ITfThreadMgr** pptim);

// このスレッドの監視の状態。スレッドの終了では解放しない（スレッドの終了時の通知を受けないため。小さな漏れで、スレッドごとに 1 回きり）。
struct ThreadTsf {
  tsfCompartment* openClose;
  tsfCompartment* conversion;
  tsfCompartment* sentence;
  bool hasThreadMgr; // このスレッドで ThreadMgr が取れた（TSF を使っている）
  int attempts;      // ThreadMgr が取れなかった回数
};

thread_local ThreadTsf* t_tsf = NULL;

const int kMaxAttempts = 8; // TSF を使わないスレッドで、IME のメッセージのたびに探し続けない

// msctf.dll は、すでに読み込まれているプロセスでだけ使う（こちらからは読み込まない）。
PTF_GETTHREADMGR getThreadMgrFn()
{
  static PTF_GETTHREADMGR fn = NULL;
  if (!fn) {
    HMODULE m = GetModuleHandleW(L"msctf.dll");
    if (m) fn = (PTF_GETTHREADMGR)GetProcAddress(m, "TF_GetThreadMgr");
  }
  return fn;
}

// sink を張ったら、DLL をこのプロセスに固定する。フックが外れて DLL がアンロードされると、TSF が持っている sink の
// コードが消えるため。TSF を使うスレッドがあるプロセスだけが、固定される。
void pinModuleOnce()
{
  static bool done = false;
  if (done) return;
  HMODULE self = NULL;
  if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN, (LPCWSTR)&pinModuleOnce, &self))
    done = true;
}

void logCompartment(const char* what, const tsfCompartment* c)
{
  if (!sirius_timing::Enabled()) return;
  char note[100];
  _snprintf_s(note, sizeof(note), _TRUNCATE, "advised=%d hasValue=%d value=0x%X", c->advised() ? 1 : 0, c->hasValue() ? 1 : 0, c->value());
  sirius_timing::Write(what, 0.0, 0, note);
}

// このスレッドがフォーカスのスレッドか（共有メモリがそう言っているか）。
bool isFocusThread(const CcommonValues* pCv)
{
  return pCv->m_processId == GetCurrentProcessId() && pCv->m_threadId == GetCurrentThreadId();
}

void publish(CcommonValues* pCv, const ThreadTsf* t)
{
  pCv->m_supportTsf = t->hasThreadMgr ? TRUE : FALSE;
  // 「値を読めた」ときだけ対応ありにする。空のままのコンパートメントは、IME が出していないのか閉じているのか区別できないので、
  // ホストは IMM32 に任せる。
  pCv->m_supportTsfOpenClose = (t->openClose && t->openClose->hasValue()) ? TRUE : FALSE;
  pCv->m_supportTsfConversion = (t->conversion && t->conversion->hasValue()) ? TRUE : FALSE;
  pCv->m_supportTsfSentence = (t->sentence && t->sentence->hasValue()) ? TRUE : FALSE;
  pCv->m_supportTsfComposition = FALSE;
  pCv->m_Composition = FALSE;
  pCv->m_bEffective = FALSE;
  pCv->m_bImeStatus = t->openClose ? t->openClose->value() : 0;
  pCv->m_conversion = t->conversion ? t->conversion->value() : 0;
  pCv->m_sentence = t->sentence ? t->sentence->value() : 0;
}

void onCompartmentChanged(void* context)
{
  CcommonValues* pCv = siriusValuesIfOpen();
  if (!pCv) return;
  const ThreadTsf* t = (const ThreadTsf*)context;
  if (isFocusThread(pCv)) publish(pCv, t); // フォーカスではないスレッドの変化では、共有メモリを書き換えない
  if (sirius_timing::Enabled()) {
    if (t->openClose) logCompartment("OnChange.openClose", t->openClose);
    if (t->conversion) logCompartment("OnChange.conversion", t->conversion);
  }
}

tsfCompartment* attach(ITfThreadMgr* tm, const GUID& guid, ThreadTsf* t)
{
  tsfCompartment* c = new (std::nothrow) tsfCompartment(guid, onCompartmentChanged, t);
  if (!c) return NULL;
  if (!c->Init(tm)) {
    c->Release();
    return NULL;
  }
  pinModuleOnce();
  return c;
}

// 足りないコンパートメントを作る。
void setup(ThreadTsf* t)
{
  if (t->openClose && t->conversion && t->sentence) return;
  sirius_timing::Scope timing("tsf.setup", 0, 1.0);
  PTF_GETTHREADMGR fn = getThreadMgrFn();
  ITfThreadMgr* tm = NULL;
  if (fn) fn(&tm);
  if (!tm) {
    t->attempts++;
    return;
  }
  t->hasThreadMgr = true;
  if (!t->openClose) t->openClose = attach(tm, GUID_COMPARTMENT_KEYBOARD_OPENCLOSE, t);
  if (!t->conversion) t->conversion = attach(tm, GUID_COMPARTMENT_KEYBOARD_INPUTMODE_CONVERSION, t);
  if (!t->sentence) t->sentence = attach(tm, GUID_COMPARTMENT_KEYBOARD_INPUTMODE_SENTENCE, t);
  tm->Release();
  if (!(t->openClose && t->conversion && t->sentence)) t->attempts++;
  if (sirius_timing::Enabled()) {
    if (t->openClose) logCompartment("tsf.openClose", t->openClose);
    if (t->conversion) logCompartment("tsf.conversion", t->conversion);
    if (t->sentence) logCompartment("tsf.sentence", t->sentence);
  }
}

ThreadTsf* threadState()
{
  if (!t_tsf) t_tsf = (ThreadTsf*)LocalAlloc(LPTR, sizeof(ThreadTsf));
  return t_tsf;
}

} // namespace

void tsfOnFocus(CcommonValues* pCv)
{
  ThreadTsf* t = threadState();
  if (!t) return;
  setup(t);
  publish(pCv, t);
}

void tsfRetryIfIncomplete(CcommonValues* pCv)
{
  ThreadTsf* t = t_tsf;
  if (!t || t->attempts >= kMaxAttempts) return;
  if (t->openClose && t->conversion && t->sentence) return;
  if (!isFocusThread(pCv)) return;
  setup(t);
  publish(pCv, t);
}
