// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  kbdlayer/PriorityCore.h

  優先キーボード（2026-11-29）の判定。ロック・デバイス拡張に依らない純粋な関数だけを置く。
  Priority.c が使い、同じヘッダーを driver/PriorityCoreTest（ユーザーモードのテストEXE）でも試す。
  規則は common/kbdlayer_ioctl.h の「優先キーボード」を参照。

  判定は3段階:
    1. 全台について PriorityRankOf で、その口自身の順位を出す。
    2. 同じ機器（ContainerId が同じ）の口どうしを PriorityMergeGroup でまとめる。1つのキーボードが
       複数のデバイス（MI_00 と MI_01&Col03 など）に見えても、順位と「使用中」を共有する。
       まとめた順位・使用中で PrioritySummaryAdd を集計する（使用中のうち最上位の順位・使用中の外付けがあるか）。
    3. 全台について PriorityShouldSuppress で、捨てるかどうかを決める。
  入力イベントの扱い（押下を捨てたキーは解放も捨てる）は PriorityFilterEvent。
*/

#ifndef _KBDLAYER_PRIORITY_CORE_H_
#define _KBDLAYER_PRIORITY_CORE_H_

#include "..\\common\\kbdlayer_ioctl.h"

// 判定に使う1台分の情報。文字列はNUL終端（空でもよい）。
typedef struct _PRIORITY_DEVICE_DESC {
    const WCHAR* InstanceId; // デバイスインスタンスID
    const WCHAR* HardwareId; // HardwareId の先頭の文字列
    BOOLEAN IsInternal;
    BOOLEAN IsVirtual;
    BOOLEAN HasInput;        // 使用中（接続してから1回でもキーを押した）
    const GUID* ContainerId; // 機器のコンテナID。取得できなければ NULL（ほかの口とまとめない）
} PRIORITY_DEVICE_DESC;

// PrioritySummaryAdd の集計。PrioritySummaryInit で初期化する。
typedef struct _PRIORITY_SUMMARY {
    ULONG BestPresentRank;    // 使用中のキーボードが一致した最上位の順位。無ければ KBDLAYER_PRIORITY_RANK_NONE
    BOOLEAN ExternalPresent;  // 使用中の外付け（内蔵でも仮想でもない）キーボードがある
} PRIORITY_SUMMARY;

// PriorityFilterEvent のビットマップの大きさ（インデックス = MakeCode下位8bit + E0:0x100 / E1:0x200）。
#define PRIORITY_KEY_SLOTS       0x300
#define PRIORITY_KEY_BITMAP_SIZE (PRIORITY_KEY_SLOTS / 8)

// KEYBOARD_INPUT_DATA.Flags のビット（ntddkbd.h の KEY_BREAK / KEY_E0 / KEY_E1 と同じ値）。
#define PRIORITY_KEY_BREAK 0x0001
#define PRIORITY_KEY_E0    0x0002
#define PRIORITY_KEY_E1    0x0004

static __inline WCHAR
PriorityUpcaseAscii(
    _In_ WCHAR Ch
    )
{
    return (Ch >= L'a' && Ch <= L'z') ? (WCHAR)(Ch - (L'a' - L'A')) : Ch;
}

// 大文字・小文字を区別せずに比べる（ASCIIの範囲だけ。デバイスIDはASCII）。
// Entry は KBDLAYER_PRIORITY_ID_CHARS 以内でNUL終端していること（検証済み）。Device はNUL終端。
// 比較は Entry の終端までで止まるので、Device が長くても読み過ぎない。
static __inline BOOLEAN
PriorityIdEquals(
    _In_reads_(KBDLAYER_PRIORITY_ID_CHARS) const WCHAR* Entry,
    _In_z_ const WCHAR* Device
    )
{
    ULONG i;

    if (Entry[0] == L'\0' || Device[0] == L'\0') {
        return FALSE;
    }
    for (i = 0; i < KBDLAYER_PRIORITY_ID_CHARS; i++) {
        if (PriorityUpcaseAscii(Entry[i]) != PriorityUpcaseAscii(Device[i])) {
            return FALSE;
        }
        if (Entry[i] == L'\0') {
            return TRUE;
        }
    }
    return FALSE;
}

// 先頭が Prefix（大文字で書く）かどうか。大文字・小文字は区別しない。
static __inline BOOLEAN
PriorityStartsWith(
    _In_z_ const WCHAR* Str,
    _In_z_ const WCHAR* Prefix
    )
{
    ULONG i;

    for (i = 0; Prefix[i] != L'\0'; i++) {
        if (PriorityUpcaseAscii(Str[i]) != Prefix[i]) {
            return FALSE; // Str の終端（L'\0'）もここで不一致になる
        }
    }
    return TRUE;
}

// 仮想のキーボード（リモートデスクトップ等、ルート列挙のデバイス）。どのモードでも捨てない。
static __inline BOOLEAN
PriorityIsVirtualInstanceId(
    _In_z_ const WCHAR* InstanceId
    )
{
    return PriorityStartsWith(InstanceId, L"ROOT\\");
}

// PS/2（ACPI列挙）のキーボード。内蔵として扱う。
static __inline BOOLEAN
PriorityIsAcpiHardwareId(
    _In_z_ const WCHAR* HardwareId
    )
{
    return PriorityStartsWith(HardwareId, L"ACPI\\");
}

// ポリシーの形の検証（接続中のキーボードに依らない部分）。SET と、レジストリから読んだ値に使う。
static __inline BOOLEAN
PriorityValidatePolicy(
    _In_ const KBDLAYER_PRIORITY_POLICY* Policy
    )
{
    ULONG i;
    ULONG j;

    if (Policy->Version != KBDLAYER_PRIORITY_POLICY_VERSION) {
        return FALSE;
    }
    if (Policy->Enabled > 1) {
        return FALSE;
    }
    if (Policy->Mode > KBDLAYER_PRIORITY_MODE_INTERNAL) {
        return FALSE;
    }
    if (Policy->Flags & ~KBDLAYER_PRIORITY_FLAG_ALL) {
        return FALSE;
    }
    if (Policy->EntryCount > KBDLAYER_PRIORITY_MAX_ENTRIES) {
        return FALSE;
    }
    for (i = 0; i < Policy->EntryCount; i++) {
        const KBDLAYER_PRIORITY_ENTRY* e = &Policy->Entries[i];
        BOOLEAN terminated = FALSE;

        if (e->Match != KBDLAYER_PRIORITY_MATCH_INSTANCE && e->Match != KBDLAYER_PRIORITY_MATCH_MODEL) {
            return FALSE;
        }
        if (e->Id[0] == L'\0') {
            return FALSE;
        }
        for (j = 0; j < KBDLAYER_PRIORITY_ID_CHARS; j++) {
            if (e->Id[j] == L'\0') {
                terminated = TRUE;
                break;
            }
        }
        if (!terminated) {
            return FALSE;
        }
    }
    if (Policy->Enabled) {
        if (Policy->Mode == KBDLAYER_PRIORITY_MODE_NONE) {
            return FALSE;
        }
        if (Policy->Mode == KBDLAYER_PRIORITY_MODE_PRIORITY && Policy->EntryCount == 0) {
            return FALSE;
        }
        if (Policy->Mode == KBDLAYER_PRIORITY_MODE_ALLOWLIST && Policy->EntryCount == 0 &&
            !(Policy->Flags & KBDLAYER_PRIORITY_FLAG_ALLOW_INTERNAL)) {
            return FALSE;
        }
    }
    return TRUE;
}

static __inline BOOLEAN
PriorityGuidEquals(
    _In_ const GUID* A,
    _In_ const GUID* B
    )
{
    ULONG i;

    if (A->Data1 != B->Data1 || A->Data2 != B->Data2 || A->Data3 != B->Data3) {
        return FALSE;
    }
    for (i = 0; i < 8; i++) {
        if (A->Data4[i] != B->Data4[i]) {
            return FALSE;
        }
    }
    return TRUE;
}

// 同じ機器の口か（ContainerId が両方あって同じ。仮想のキーボードはまとめない）。
static __inline BOOLEAN
PrioritySameGroup(
    _In_ const PRIORITY_DEVICE_DESC* A,
    _In_ const PRIORITY_DEVICE_DESC* B
    )
{
    if (A->IsVirtual || B->IsVirtual || A->ContainerId == NULL || B->ContainerId == NULL) {
        return FALSE;
    }
    return PriorityGuidEquals(A->ContainerId, B->ContainerId);
}

// Other が Self と同じ機器なら、Self の順位を上位のほうに、使用中を OR にする。
// *Rank・*HasInput は、Self 自身の値で初期化してから、ほかの全台について呼ぶ。
static __inline VOID
PriorityMergeGroup(
    _In_ const PRIORITY_DEVICE_DESC* Self,
    _In_ const PRIORITY_DEVICE_DESC* Other,
    _In_ ULONG OtherRank,
    _Inout_ ULONG* Rank,
    _Inout_ BOOLEAN* HasInput
    )
{
    if (!PrioritySameGroup(Self, Other)) {
        return;
    }
    if (OtherRank < *Rank) {
        *Rank = OtherRank;
    }
    if (Other->HasInput) {
        *HasInput = TRUE;
    }
}

// 一致した最初のエントリの位置（0始まり）。一致しなければ KBDLAYER_PRIORITY_RANK_NONE。
// INTERNAL では Entries を使わないが、表示のために順位は出す。
static __inline ULONG
PriorityRankOf(
    _In_ const KBDLAYER_PRIORITY_POLICY* Policy,
    _In_ const PRIORITY_DEVICE_DESC* Device
    )
{
    ULONG i;

    for (i = 0; i < Policy->EntryCount && i < KBDLAYER_PRIORITY_MAX_ENTRIES; i++) {
        const KBDLAYER_PRIORITY_ENTRY* e = &Policy->Entries[i];
        const WCHAR* target = (e->Match == KBDLAYER_PRIORITY_MATCH_MODEL) ? Device->HardwareId : Device->InstanceId;

        if (PriorityIdEquals(e->Id, target)) {
            return i;
        }
    }
    return KBDLAYER_PRIORITY_RANK_NONE;
}

static __inline VOID
PrioritySummaryInit(
    _Out_ PRIORITY_SUMMARY* Summary
    )
{
    Summary->BestPresentRank = KBDLAYER_PRIORITY_RANK_NONE;
    Summary->ExternalPresent = FALSE;
}

static __inline VOID
PrioritySummaryAdd(
    _Inout_ PRIORITY_SUMMARY* Summary,
    _In_ const PRIORITY_DEVICE_DESC* Device,
    _In_ ULONG Rank
    )
{
    if (Device->IsVirtual || !Device->HasInput) {
        return;
    }
    if (Rank < Summary->BestPresentRank) {
        Summary->BestPresentRank = Rank;
    }
    if (!Device->IsInternal) {
        Summary->ExternalPresent = TRUE;
    }
}

// このキーボードの入力を捨てるか。Summary は全台を PrioritySummaryAdd したもの。
static __inline BOOLEAN
PriorityShouldSuppress(
    _In_ const KBDLAYER_PRIORITY_POLICY* Policy,
    _In_ const PRIORITY_DEVICE_DESC* Device,
    _In_ ULONG Rank,
    _In_ const PRIORITY_SUMMARY* Summary
    )
{
    if (!Policy->Enabled || Device->IsVirtual) {
        return FALSE;
    }
    switch (Policy->Mode) {
    case KBDLAYER_PRIORITY_MODE_PRIORITY:
        // 使用中のキーボードがどれにも一致しなければ、通常どおり。
        if (Summary->BestPresentRank == KBDLAYER_PRIORITY_RANK_NONE) {
            return FALSE;
        }
        return Rank != Summary->BestPresentRank;
    case KBDLAYER_PRIORITY_MODE_ALLOWLIST:
        if (Rank != KBDLAYER_PRIORITY_RANK_NONE) {
            return FALSE;
        }
        if (Device->IsInternal && (Policy->Flags & KBDLAYER_PRIORITY_FLAG_ALLOW_INTERNAL)) {
            return FALSE;
        }
        return TRUE;
    case KBDLAYER_PRIORITY_MODE_INTERNAL:
        return Device->IsInternal && Summary->ExternalPresent;
    default:
        return FALSE;
    }
}

static __inline ULONG
PriorityKeySlot(
    _In_ USHORT MakeCode,
    _In_ USHORT Flags
    )
{
    ULONG index = MakeCode & 0xFF;
    if (Flags & PRIORITY_KEY_E1) {
        index |= 0x200;
    } else if (Flags & PRIORITY_KEY_E0) {
        index |= 0x100;
    }
    return index;
}

// 1件のキーイベントを捨てるか。Passed・Dropped は PRIORITY_KEY_BITMAP_SIZE バイトのビットマップで、
// キーボードごとに持ち、抑止の有無に関わらず毎回この関数を通す。
//   Passed:  押下を通して、まだ解放が来ていないキー。抑止を始めたあとも、離すまで通す（リピートも）。
//   Dropped: 押下を捨てて、まだ解放が来ていないキー。抑止をやめたあとも、解放・リピートを捨てる。
// DroppedCount は Dropped で立っているビットの数（呼び出し側が、0 なら素通しの判定に使える）。
static __inline BOOLEAN
PriorityFilterEvent(
    _Inout_updates_(PRIORITY_KEY_BITMAP_SIZE) UCHAR* Passed,
    _Inout_updates_(PRIORITY_KEY_BITMAP_SIZE) UCHAR* Dropped,
    _Inout_ ULONG* DroppedCount,
    _In_ USHORT MakeCode,
    _In_ USHORT Flags,
    _In_ BOOLEAN Suppressed
    )
{
    ULONG index = PriorityKeySlot(MakeCode, Flags);
    UCHAR mask = (UCHAR)(1u << (index & 7));
    UCHAR* passedByte = &Passed[index >> 3];
    UCHAR* droppedByte = &Dropped[index >> 3];

    if (Flags & PRIORITY_KEY_BREAK) {
        if (*droppedByte & mask) {
            *droppedByte &= (UCHAR)~mask;
            if (*DroppedCount > 0) {
                (*DroppedCount)--;
            }
            return TRUE;
        }
        *passedByte &= (UCHAR)~mask;
        return FALSE;
    }

    if (*droppedByte & mask) {
        return TRUE; // 抑止中に押したキーのリピート（抑止をやめたあとも含む）
    }
    if (*passedByte & mask) {
        return FALSE; // 抑止の前から押しているキーのリピート
    }
    if (Suppressed) {
        *droppedByte |= mask;
        (*DroppedCount)++;
        return TRUE;
    }
    *passedByte |= mask;
    return FALSE;
}

#endif // _KBDLAYER_PRIORITY_CORE_H_
