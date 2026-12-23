// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  kbdlayer/DebounceCore.h

  チャタリング防止（2026-12-23）の判定。ロック・デバイス拡張に依らない純粋な関数だけを置く。
  LayerEngine.c の DebounceFilterInput が使い、同じヘッダーを driver/DebounceCoreTest（ユーザーモードの
  テストEXE）でも試す。規則は common/kbdlayer_ioctl.h の「チャタリング防止」を参照。

  状態（登録したキーごと）と動作。T = TimeMs:
    Up         + make  (離してから T 未満)   → 捨てる → Suppressed
    Up         + make  (それ以外)            → 通す   → Down
    Up         + break                       → 通す（対の無い break。触らない）
    Down       + make  (オートリピート)      → 通す
    Down       + break                       → 通す、離した時刻を記録 → Up
    Suppressed + make  (離してから T 未満)   → 捨てる
    Suppressed + make  (T 以上)              → 通す → Down（押し続けているキーのオートリピート。押し始めのチャタで
                                               捨てた押下を、ここで取り戻す）
    Suppressed + break                       → 捨てる（対の make を捨てた）、離した時刻を記録 → Up
  捨てた make に対の break は必ず捨てるので、下流に対の無い break は増えない。
*/

#ifndef _KBDLAYER_DEBOUNCE_CORE_H_
#define _KBDLAYER_DEBOUNCE_CORE_H_

#include "..\\common\\kbdlayer_ioctl.h"

// KEYBOARD_INPUT_DATA.Flags のビット（ntddkbd.h の KEY_BREAK / KEY_E0 / KEY_E1 と同じ値）。
#define DEBOUNCE_KEY_BREAK 0x0001
#define DEBOUNCE_KEY_E0    0x0002
#define DEBOUNCE_KEY_E1    0x0004

#define DEBOUNCE_STATE_UP         0
#define DEBOUNCE_STATE_DOWN       1
#define DEBOUNCE_STATE_SUPPRESSED 2

// 登録1件分の設定と状態。ScanCode == 0 は未登録。
typedef struct _DEBOUNCE_SLOT {
    USHORT ScanCode;            // Enc16（0x00xx か 0xE0xx）
    USHORT TimeMs;
    UCHAR State;                // DEBOUNCE_STATE_*
    BOOLEAN HasLastBreak;       // LastBreak が有効か（状態を戻した直後の最初の押下を捨てないため）
    ULONGLONG LastBreak;        // 最後の break の時刻（100ns 単位）
    ULONG DropCount;            // 捨てた押下の回数（押しっぱなしのリピートは数えない）
    ULONG ShortestIntervalUs;   // 捨てた押下のうち、離してから押すまでの最短の間隔（マイクロ秒）。DropCount > 0 のとき有効
} DEBOUNCE_SLOT, *PDEBOUNCE_SLOT;

// 登録できる値か（ScanCode と TimeMs）。
static __inline BOOLEAN
DebounceIsValidEntry(
    _In_ USHORT ScanCode,
    _In_ USHORT TimeMs
    )
{
    USHORT prefix = (USHORT)(ScanCode & 0xFF00);
    if ((ScanCode & 0x00FF) == 0 || (prefix != 0x0000 && prefix != 0xE000)) {
        return FALSE; // Pause（0xE11D）は、2つのイベントに分かれて届き、離したことも分からないので対象外
    }
    return (TimeMs >= KBDLAYER_DEBOUNCE_MIN_MS && TimeMs <= KBDLAYER_DEBOUNCE_MAX_MS) ? TRUE : FALSE;
}

// 押下の状態だけを戻す（回数は残す）。
static __inline VOID
DebounceResetState(
    _Inout_ PDEBOUNCE_SLOT Slot
    )
{
    Slot->State = DEBOUNCE_STATE_UP;
    Slot->HasLastBreak = FALSE;
    Slot->LastBreak = 0;
}

// 登録したキーのイベント1件。戻り値 TRUE = 捨てる。Now は 100ns 単位。
static __inline BOOLEAN
DebounceStep(
    _Inout_ PDEBOUNCE_SLOT Slot,
    _In_ BOOLEAN IsBreak,
    _In_ ULONGLONG Now
    )
{
    ULONGLONG elapsed;
    BOOLEAN tooSoon;

    if (IsBreak) {
        BOOLEAN drop = (Slot->State == DEBOUNCE_STATE_SUPPRESSED) ? TRUE : FALSE;
        if (Slot->State != DEBOUNCE_STATE_UP) {
            Slot->LastBreak = Now;
            Slot->HasLastBreak = TRUE;
            Slot->State = DEBOUNCE_STATE_UP;
        }
        return drop;
    }

    if (Slot->State == DEBOUNCE_STATE_DOWN) {
        return FALSE;
    }

    elapsed = (Now > Slot->LastBreak) ? (Now - Slot->LastBreak) : 0;
    tooSoon = (Slot->HasLastBreak && elapsed < (ULONGLONG)Slot->TimeMs * 10000ULL) ? TRUE : FALSE;
    if (!tooSoon) {
        Slot->State = DEBOUNCE_STATE_DOWN;
        return FALSE;
    }
    if (Slot->State == DEBOUNCE_STATE_UP) {
        ULONG intervalUs = (ULONG)(elapsed / 10ULL); // T は最大 200ms なので収まる
        if (Slot->DropCount == 0 || intervalUs < Slot->ShortestIntervalUs) {
            Slot->ShortestIntervalUs = intervalUs;
        }
        if (Slot->DropCount != 0xFFFFFFFFUL) {
            Slot->DropCount++;
        }
        Slot->State = DEBOUNCE_STATE_SUPPRESSED;
    }
    return TRUE;
}

// 入力イベント1件（登録していないキーも渡す）。戻り値 TRUE = 捨てる。
// SkipAfterE1: E1 付きのイベント（Pause の {E1 1D}）の次の {45} を素通しするための印。{45} には E1 が付かず、
// NumLock と同じに見える。バッチをまたいで届くこともあるので、呼び出し側がデバイスごとに持つ。
static __inline BOOLEAN
DebounceFilterEvent(
    _Inout_updates_(SlotCount) PDEBOUNCE_SLOT Slots,
    _In_ ULONG SlotCount,
    _Inout_ PBOOLEAN SkipAfterE1,
    _In_ USHORT MakeCode,
    _In_ USHORT Flags,
    _In_ ULONGLONG Now
    )
{
    USHORT scanCode;

    if (Flags & DEBOUNCE_KEY_E1) {
        *SkipAfterE1 = TRUE;
        return FALSE;
    }
    if (*SkipAfterE1) {
        *SkipAfterE1 = FALSE;
        if ((Flags & DEBOUNCE_KEY_E0) == 0 && (MakeCode & 0x00FF) == 0x45) {
            return FALSE;
        }
    }

    scanCode = (USHORT)(MakeCode & 0x00FF);
    if (scanCode == 0) {
        return FALSE;
    }
    if (Flags & DEBOUNCE_KEY_E0) {
        scanCode |= 0xE000;
    }
    for (ULONG i = 0; i < SlotCount; i++) {
        if (Slots[i].ScanCode == scanCode) { // 同じキーが2件あれば、番号の小さいもの
            return DebounceStep(&Slots[i], (Flags & DEBOUNCE_KEY_BREAK) ? TRUE : FALSE, Now);
        }
    }
    return FALSE;
}

#endif // _KBDLAYER_DEBOUNCE_CORE_H_
