// 天狼（sirius）: MIT License, Copyright (C) 2008-2010, MATSUMOTO Reiji
#pragma once
#include <windows.h>
#include <oleauto.h>
#include <msctf.h>

// TSF のコンパートメント 1 つの値を読み、変更を受け取る（ITfCompartmentEventSink）。
// kasane で書き直した。MS の Windows-classic-samples（SampleIME の CCompartment）と同じ作法:
//  - 値が VT_EMPTY でも、先に AdviseSink する（IME が OFF の間は空のことがあり、あとで値が入ったときに受け取るため）。
//  - 参照カウントは標準どおり。解放の前に、持ち主が Detach() で Unadvise する。
//  - 値を読めたかは hasValue()（空のあいだは false）。
class tsfCompartment : public ITfCompartmentEventSink {
public:
  typedef void (*ChangedFn)(void* context);

  tsfCompartment(const GUID& guid, ChangedFn onChanged, void* context)
    : m_ref(1), m_guid(guid), m_comp(NULL), m_cookie(TF_INVALID_COOKIE), m_hasValue(false), m_value(0),
      m_onChanged(onChanged), m_context(context) {}

  // 持ち主が、スレッドの TSF を使い終えたときに呼ぶ。そのあと Release() する。
  void Detach() {
    m_onChanged = NULL;
    if (m_comp) {
      if (m_cookie != TF_INVALID_COOKIE) {
        ITfSource* src = NULL;
        if (SUCCEEDED(m_comp->QueryInterface(IID_ITfSource, (void**)&src))) {
          src->UnadviseSink(m_cookie);
          src->Release();
        }
        m_cookie = TF_INVALID_COOKIE;
      }
      m_comp->Release();
      m_comp = NULL;
    }
  }

  // スレッドの ThreadMgr からコンパートメントを得て、いまの値を読み、sink を張る。
  bool Init(ITfThreadMgr* tm) {
    ITfCompartmentMgr* mgr = NULL;
    bool ok = false;
    if (SUCCEEDED(tm->QueryInterface(IID_ITfCompartmentMgr, (void**)&mgr))) {
      if (SUCCEEDED(mgr->GetCompartment(m_guid, &m_comp))) {
        readValue();
        ITfSource* src = NULL;
        if (SUCCEEDED(m_comp->QueryInterface(IID_ITfSource, (void**)&src))) {
          ok = SUCCEEDED(src->AdviseSink(IID_ITfCompartmentEventSink, this, &m_cookie));
          src->Release();
        }
      }
      mgr->Release();
    }
    if (!ok) Detach();
    return ok;
  }

  bool advised() const { return m_cookie != TF_INVALID_COOKIE; }
  bool hasValue() const { return m_hasValue; }
  DWORD value() const { return m_value; }

  // IUnknown
  STDMETHODIMP QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_INVALIDARG;
    if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_ITfCompartmentEventSink)) {
      *ppv = static_cast<ITfCompartmentEventSink*>(this);
      AddRef();
      return S_OK;
    }
    *ppv = NULL;
    return E_NOINTERFACE;
  }
  STDMETHODIMP_(ULONG) AddRef() { return ++m_ref; }
  STDMETHODIMP_(ULONG) Release() {
    ULONG r = --m_ref;
    if (r == 0) delete this;
    return r;
  }

  // ITfCompartmentEventSink
  STDMETHODIMP OnChange(REFGUID rguid) {
    if (IsEqualGUID(rguid, m_guid) && m_comp && readValue() && m_onChanged) m_onChanged(m_context);
    return S_OK;
  }

private:
  ~tsfCompartment() {}

  // 整数の値が入っていれば取り込む（空・整数以外は、前の値のまま）。
  bool readValue() {
    VARIANT v;
    VariantInit(&v);
    bool got = false;
    if (m_comp && SUCCEEDED(m_comp->GetValue(&v)) && (v.vt == VT_I4 || v.vt == VT_UI4)) {
      m_value = v.ulVal;
      m_hasValue = true;
      got = true;
    }
    VariantClear(&v);
    return got;
  }

  ULONG m_ref;
  GUID m_guid;
  ITfCompartment* m_comp;
  DWORD m_cookie;
  bool m_hasValue;
  DWORD m_value;
  ChangedFn m_onChanged;
  void* m_context;
};
