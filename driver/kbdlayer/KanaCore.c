// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  kbdlayer/KanaCore.c

  かな配列エンジンの判定（KanaCore.h、docs/KANA-ENGINE.md 参照）。カーネルの API は使わない。

  離鍵式は DvorakJ の 3 段の手順を移したもの:
    1. 離鍵キーの一覧（OnReleaseMake / OnReleaseBreak）: DvorakJ の key_down・key_up
    2. 時間の窓（WindowAdd / WindowFlush）: DvorakJ の onKeyDown・onKeyUp
    3. 打鍵の列の引き当て（Stroke）: DvorakJ の send_str_by_sequential_strokes
  押下式は、組の判定を NicolaCore に任せ、その結果（文字キーと親指の面）を 3. に渡す。

  表はすべて検証済み（KanaCoreValidate）として扱う。引き当ては、並べ替え済みの項目の表の
  二分探索で、メモリを確保しない。
*/

#include "KanaCore.h"

// ------------------------------------------------------------------
// 表
// ------------------------------------------------------------------

static const KBDLAYER_KANA_KEY*
BlobKeys(
    _In_ const KBDLAYER_KANA_HEADER* Header
    )
{
    return (const KBDLAYER_KANA_KEY*)(Header + 1);
}

static const KBDLAYER_KANA_ENTRY*
BlobEntries(
    _In_ const KBDLAYER_KANA_HEADER* Header
    )
{
    return (const KBDLAYER_KANA_ENTRY*)(BlobKeys(Header) + Header->KeyCount);
}

static const KBDLAYER_MACRO_STEP*
BlobSteps(
    _In_ const KBDLAYER_KANA_HEADER* Header
    )
{
    return (const KBDLAYER_MACRO_STEP*)(BlobEntries(Header) + Header->EntryCount);
}

// 項目の並びの比較（State、Keys[0..2] の順）。
static LONG
CompareEntryKey(
    _In_ UCHAR StateA,
    _In_reads_(KBDLAYER_KANA_MAX_CHORD) const UCHAR* KeysA,
    _In_ UCHAR StateB,
    _In_reads_(KBDLAYER_KANA_MAX_CHORD) const UCHAR* KeysB
    )
{
    if (StateA != StateB) {
        return (StateA < StateB) ? -1 : 1;
    }
    for (ULONG i = 0; i < KBDLAYER_KANA_MAX_CHORD; i++) {
        if (KeysA[i] != KeysB[i]) {
            return (KeysA[i] < KeysB[i]) ? -1 : 1;
        }
    }
    return 0;
}

static ULONG
EntryKeyCount(
    _In_ const KBDLAYER_KANA_ENTRY* Entry
    )
{
    ULONG n = 0;
    while (n < KBDLAYER_KANA_MAX_CHORD && Entry->Keys[n] != KBDLAYER_KANA_NO_KEY) {
        n++;
    }
    return n;
}

BOOLEAN
KanaCoreValidate(
    _In_reads_bytes_(Length) const VOID* Blob,
    _In_ ULONG Length
    )
{
    const KBDLAYER_KANA_HEADER* h = (const KBDLAYER_KANA_HEADER*)Blob;
    const KBDLAYER_KANA_KEY* keys;
    const KBDLAYER_KANA_ENTRY* entries;
    const KBDLAYER_MACRO_STEP* steps;
    UCHAR maxChord[KBDLAYER_KANA_MAX_KEYS];
    ULONG thumbs[2] = { 0, 0 };
    BOOLEAN press;

    if (Blob == NULL || Length < sizeof(KBDLAYER_KANA_HEADER)) {
        return FALSE;
    }
    if (h->Version != KBDLAYER_KANA_VERSION ||
        h->Layer >= KBDLAYER_MAX_LAYERS ||
        h->Mode > KBDLAYER_KANA_MODE_RELEASE ||
        (h->Flags & ~KBDLAYER_KANA_FLAG_MASK) != 0) {
        return FALSE;
    }
    press = (h->Mode == KBDLAYER_KANA_MODE_PRESS);
    if (press ? (h->Flags & KBDLAYER_KANA_FLAG_ALL_RELEASE_KEYS) != 0
              : (h->Flags & KBDLAYER_KANA_FLAG_CONTINUOUS_SHIFT) != 0) {
        return FALSE;
    }
    // 極端な値は設定ミスとして弾く。離鍵式の割合は DvorakJ と同じく 1〜100。
    if (h->TermMs > 1000 || h->MinOverlapMs > 1000 || h->RepeatDelayMs > 10000 ||
        h->RatioPercent > (press ? 1000u : 100u)) {
        return FALSE;
    }
    if (h->KeyCount == 0 || h->KeyCount > KBDLAYER_KANA_MAX_KEYS ||
        h->StateCount == 0 || h->StateCount > KBDLAYER_KANA_MAX_STATES ||
        h->EntryCount > KBDLAYER_KANA_MAX_ENTRIES ||
        h->StepCount > KBDLAYER_KANA_MAX_STEPS) {
        return FALSE;
    }
    // 各数は上限で抑えたので、足し算はあふれない。
    if (Length != sizeof(KBDLAYER_KANA_HEADER) +
                  h->KeyCount * sizeof(KBDLAYER_KANA_KEY) +
                  h->EntryCount * sizeof(KBDLAYER_KANA_ENTRY) +
                  h->StepCount * sizeof(KBDLAYER_MACRO_STEP)) {
        return FALSE;
    }

    keys = BlobKeys(h);
    entries = BlobEntries(h);
    steps = BlobSteps(h);

    for (ULONG i = 0; i < h->KeyCount; i++) {
        UCHAR f = keys[i].Flags;
        BOOLEAN thumbLeft = (f & KBDLAYER_KANA_KEY_THUMB_LEFT) != 0;
        BOOLEAN thumbRight = (f & KBDLAYER_KANA_KEY_THUMB_RIGHT) != 0;

        if (keys[i].ScanCode == 0 || (i > 0 && keys[i].ScanCode <= keys[i - 1].ScanCode)) {
            return FALSE;
        }
        if ((f & ~KBDLAYER_KANA_KEY_FLAG_MASK) != 0 || (thumbLeft && thumbRight)) {
            return FALSE;
        }
        if (press ? (f & KBDLAYER_KANA_KEY_RELEASE) != 0 : (thumbLeft || thumbRight)) {
            return FALSE;
        }
        if (!thumbLeft && !thumbRight && keys[i].TapScanCode != 0) {
            return FALSE;
        }
        if (thumbLeft) {
            thumbs[NICOLA_SIDE_LEFT]++;
        }
        if (thumbRight) {
            thumbs[NICOLA_SIDE_RIGHT]++;
        }
        maxChord[i] = 1;
    }
    if (thumbs[NICOLA_SIDE_LEFT] > 1 || thumbs[NICOLA_SIDE_RIGHT] > 1) {
        return FALSE;
    }

    for (ULONG i = 0; i < h->EntryCount; i++) {
        const KBDLAYER_KANA_ENTRY* e = &entries[i];
        ULONG n = EntryKeyCount(e);
        ULONG thumbCount = 0;

        if (n == 0 || e->State >= h->StateCount || e->NextState >= h->StateCount) {
            return FALSE;
        }
        for (ULONG k = n; k < KBDLAYER_KANA_MAX_CHORD; k++) {
            if (e->Keys[k] != KBDLAYER_KANA_NO_KEY) {
                return FALSE;
            }
        }
        for (ULONG k = 0; k < n; k++) {
            if (e->Keys[k] >= h->KeyCount || (k > 0 && e->Keys[k] <= e->Keys[k - 1])) {
                return FALSE;
            }
            if ((keys[e->Keys[k]].Flags & (KBDLAYER_KANA_KEY_THUMB_LEFT | KBDLAYER_KANA_KEY_THUMB_RIGHT)) != 0) {
                thumbCount++;
            }
            if (maxChord[e->Keys[k]] < n) {
                maxChord[e->Keys[k]] = (UCHAR)n;
            }
        }
        // 押下式の組は「文字キー」か「文字キー＋親指キー 1 つ」だけ。
        if (press && !((n == 1 && thumbCount == 0) || (n == 2 && thumbCount == 1))) {
            return FALSE;
        }
        // StepCount = 0 かつ NextState = 0 は「この組では何も出さない」（旧形式の NICOLA の空の面）。
        if (e->StepCount > KBDLAYER_MAX_MACRO_STEPS ||
            (ULONG)e->StepIndex + e->StepCount > h->StepCount) {
            return FALSE;
        }
        if (i > 0 && CompareEntryKey(entries[i - 1].State, entries[i - 1].Keys, e->State, e->Keys) >= 0) {
            return FALSE;
        }
    }

    for (ULONG i = 0; i < h->KeyCount; i++) {
        if (keys[i].MaxChord != maxChord[i]) {
            return FALSE;
        }
    }
    for (ULONG i = 0; i < h->StepCount; i++) {
        if (steps[i].ScanCode == 0 || steps[i].IsBreak > 1) {
            return FALSE;
        }
    }
    return TRUE;
}

VOID
KanaCoreBind(
    _In_ const VOID* Blob,
    _Out_ PKANA_CORE_TABLE Table
    )
{
    const KBDLAYER_KANA_HEADER* h = (const KBDLAYER_KANA_HEADER*)Blob;
    BOOLEAN press = (h->Mode == KBDLAYER_KANA_MODE_PRESS);

    RtlZeroMemory(Table, sizeof(*Table));
    Table->Header = h;
    Table->Keys = BlobKeys(h);
    Table->Entries = BlobEntries(h);
    Table->Steps = BlobSteps(h);
    Table->Mode = h->Mode;
    Table->Flags = h->Flags;
    Table->TermMs = h->TermMs != 0 ? h->TermMs
                  : (press ? KBDLAYER_NICOLA_DEFAULT_SIMUL_TERM_MS : KBDLAYER_KANA_DEFAULT_WINDOW_MS);
    Table->RatioPercent = h->RatioPercent != 0 ? h->RatioPercent
                        : (press ? KBDLAYER_NICOLA_DEFAULT_OVERLAP_RATIO_PCT : KBDLAYER_KANA_DEFAULT_PROPORTION_PCT);
    Table->RepeatDelayMs = h->RepeatDelayMs != 0 ? h->RepeatDelayMs : KBDLAYER_KANA_DEFAULT_REPEAT_DELAY_MS;

    Table->ThumbKey[NICOLA_SIDE_LEFT] = KBDLAYER_KANA_NO_KEY;
    Table->ThumbKey[NICOLA_SIDE_RIGHT] = KBDLAYER_KANA_NO_KEY;
    for (ULONG i = 0; i < h->KeyCount; i++) {
        if (Table->Keys[i].Flags & KBDLAYER_KANA_KEY_THUMB_LEFT) {
            Table->ThumbKey[NICOLA_SIDE_LEFT] = (UCHAR)i;
        }
        if (Table->Keys[i].Flags & KBDLAYER_KANA_KEY_THUMB_RIGHT) {
            Table->ThumbKey[NICOLA_SIDE_RIGHT] = (UCHAR)i;
        }
    }

    Table->NicolaParams.SimulTermMs = Table->TermMs;
    Table->NicolaParams.OverlapRatioPercent = Table->RatioPercent;
    Table->NicolaParams.MinOverlapMs = h->MinOverlapMs;
    Table->NicolaParams.Flags = (h->Flags & KBDLAYER_KANA_FLAG_CONTINUOUS_SHIFT) ? KBDLAYER_NICOLA_FLAG_CONTINUOUS_SHIFT : 0;
}

UCHAR
KanaCoreFindKey(
    _In_ const KANA_CORE_TABLE* Table,
    _In_ USHORT ScanCode
    )
{
    ULONG lo = 0;
    ULONG hi = Table->Header->KeyCount;

    while (lo < hi) {
        ULONG mid = (lo + hi) / 2;
        USHORT sc = Table->Keys[mid].ScanCode;
        if (sc == ScanCode) {
            return (UCHAR)mid;
        }
        if (sc < ScanCode) {
            lo = mid + 1;
        } else {
            hi = mid;
        }
    }
    return KBDLAYER_KANA_NO_KEY;
}

// 状態と組（昇順・空きは NO_KEY）から項目を引く。無ければ -1。
static LONG
FindEntry(
    _In_ const KANA_CORE_TABLE* Table,
    _In_ UCHAR State,
    _In_reads_(KBDLAYER_KANA_MAX_CHORD) const UCHAR* Keys
    )
{
    ULONG lo = 0;
    ULONG hi = Table->Header->EntryCount;

    while (lo < hi) {
        ULONG mid = (lo + hi) / 2;
        const KBDLAYER_KANA_ENTRY* e = &Table->Entries[mid];
        LONG c = CompareEntryKey(e->State, e->Keys, State, Keys);
        if (c == 0) {
            return (LONG)mid;
        }
        if (c < 0) {
            lo = mid + 1;
        } else {
            hi = mid;
        }
    }
    return -1;
}

// ------------------------------------------------------------------
// 結果
// ------------------------------------------------------------------

static VOID
Push(
    _Inout_ PKANA_CORE_RESULT Result,
    _In_ UCHAR Type,
    _In_ USHORT Value
    )
{
    if (Result->Count < KANA_CORE_MAX_OUTPUTS) {
        Result->Items[Result->Count].Type = Type;
        Result->Items[Result->Count].Reserved = 0;
        Result->Items[Result->Count].Value = Value;
        Result->Count++;
    }
}

static ULONG
OwnedIndex(
    _In_ USHORT ScanCode
    )
{
    ULONG index = ScanCode & 0xFF;
    UCHAR prefix = (UCHAR)(ScanCode >> 8);
    if (prefix == 0xE1) {
        index |= 0x200;
    } else if (prefix == 0xE0) {
        index |= 0x100;
    }
    return index;
}

static BOOLEAN
IsOwned(
    _In_ const KANA_CORE_STATE* State,
    _In_ USHORT ScanCode
    )
{
    ULONG index = OwnedIndex(ScanCode);
    return (State->OwnedDown[index >> 3] & (1u << (index & 7))) != 0;
}

static VOID
SetOwned(
    _Inout_ PKANA_CORE_STATE State,
    _In_ USHORT ScanCode,
    _In_ BOOLEAN Owned
    )
{
    ULONG index = OwnedIndex(ScanCode);
    UCHAR mask = (UCHAR)(1u << (index & 7));
    if (Owned) {
        State->OwnedDown[index >> 3] |= mask;
    } else {
        State->OwnedDown[index >> 3] &= (UCHAR)~mask;
    }
}

// ------------------------------------------------------------------
// 3. 打鍵の列の引き当て
// ------------------------------------------------------------------

/*
  Keys は押した順（1〜3 個）。引けた項目の出力を送り、状態を進める。
  組が引けなければ、最後に押したキーを外して残りを引き直す。外したキーは LeftCount を増やして
  返す（外したキーは、いつも Keys の末尾の LeftCount 個になる）。
  前置キーの途中で単打が引けなければ、状態を 0 に戻して引き直す（前置キーは何も出さない）。
*/
static VOID
Stroke(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_reads_(Count) const UCHAR* Keys,
    _In_ ULONG Count,
    _Inout_ PKANA_CORE_RESULT Result,
    _Inout_ PULONG LeftCount
    )
{
    UCHAR sorted[KBDLAYER_KANA_MAX_CHORD] = { KBDLAYER_KANA_NO_KEY, KBDLAYER_KANA_NO_KEY, KBDLAYER_KANA_NO_KEY };
    LONG found;

    if (Count == 0 || Count > KBDLAYER_KANA_MAX_CHORD) {
        return;
    }
    for (ULONG i = 0; i < Count; i++) {
        // 挿入して昇順に保つ（3 個まで）
        ULONG j = i;
        while (j > 0 && sorted[j - 1] > Keys[i]) {
            sorted[j] = sorted[j - 1];
            j--;
        }
        sorted[j] = Keys[i];
    }

    found = FindEntry(Table, State->SeqState, sorted);
    if (found >= 0) {
        const KBDLAYER_KANA_ENTRY* e = &Table->Entries[found];
        if (e->StepCount != 0) {
            Push(Result, KANA_OUT_ENTRY, (USHORT)found);
        }
        State->SeqState = e->NextState;
        return;
    }

    if (Count > 1) {
        Stroke(State, Table, Keys, Count - 1, Result, LeftCount);
        (*LeftCount)++;
        return;
    }

    if (State->SeqState != 0) {
        State->SeqState = 0;
        Stroke(State, Table, Keys, 1, Result, LeftCount);
    }
    // 状態 0 で引けない単打は、何も出さない。
}

// ------------------------------------------------------------------
// 2. 時間の窓（離鍵式）
// ------------------------------------------------------------------

static VOID
WindowFlush(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _Inout_ PKANA_CORE_RESULT Result
    )
{
    UCHAR keys[KANA_CORE_MAX_WINDOW];
    ULONGLONG times[KANA_CORE_MAX_WINDOW];
    ULONG count = State->WindowCount;
    ULONG chord;
    ULONG left = 0;

    if (count == 0) {
        return;
    }
    for (ULONG i = 0; i < count; i++) {
        keys[i] = State->WindowKey[i];
        times[i] = State->WindowTime[i];
    }
    State->WindowCount = 0;

    // 窓には 3 キーまでしか溜まらない（WindowAdd 参照）が、念のため組の上限で切る。
    chord = (count > KBDLAYER_KANA_MAX_CHORD) ? KBDLAYER_KANA_MAX_CHORD : count;
    Stroke(State, Table, keys, chord, Result, &left);
    left += count - chord;

    // 外したキーは、渡された時刻のまま窓に戻す（DvorakJ と同じく、窓の残りの時間だけ待つ）。
    for (ULONG i = count - left; i < count; i++) {
        State->WindowKey[State->WindowCount] = keys[i];
        State->WindowTime[State->WindowCount] = times[i];
        State->WindowCount++;
    }
}

static VOID
WindowAdd(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ UCHAR Key,
    _In_ ULONGLONG NowMs,
    _Inout_ PKANA_CORE_RESULT Result
    )
{
    if (State->WindowCount >= KANA_CORE_MAX_WINDOW) {
        WindowFlush(State, Table, Result);
    }
    // WindowFlush は窓のキーを必ず 1 つ以上引くので、ここには来ない（静的解析と念のための防御）。
    if (State->WindowCount >= KANA_CORE_MAX_WINDOW) {
        return;
    }
    State->WindowKey[State->WindowCount] = Key;
    State->WindowTime[State->WindowCount] = NowMs;
    State->WindowCount++;

    // 窓のキーの数が、どれかのキーを含む最大の組の大きさに届いたら、窓を待たずに引く。
    for (ULONG i = 0; i < State->WindowCount; i++) {
        if (State->WindowCount >= Table->Keys[State->WindowKey[i]].MaxChord) {
            WindowFlush(State, Table, Result);
            break;
        }
    }
}

// ------------------------------------------------------------------
// 1. 離鍵キーの一覧（離鍵式）
// ------------------------------------------------------------------

// 一覧に入れるキーか（離鍵キー、または、すべてのキーを離鍵キーにする設定）。
static BOOLEAN
IsHeldKey(
    _In_ const KANA_CORE_TABLE* Table,
    _In_ UCHAR Key
    )
{
    return (Table->Flags & KBDLAYER_KANA_FLAG_ALL_RELEASE_KEYS) != 0 ||
           (Table->Keys[Key].Flags & KBDLAYER_KANA_KEY_RELEASE) != 0;
}

static LONG
FindHeld(
    _In_ const KANA_CORE_STATE* State,
    _In_ UCHAR Key
    )
{
    for (ULONG i = 0; i < State->HeldCount; i++) {
        if (State->Held[i].Key == Key) {
            return (LONG)i;
        }
    }
    return -1;
}

static VOID
RemoveHeld(
    _Inout_ PKANA_CORE_STATE State,
    _In_ ULONG Index
    )
{
    for (ULONG i = Index + 1; i < State->HeldCount; i++) {
        State->Held[i - 1] = State->Held[i];
    }
    State->HeldCount--;
}

// 一覧のキーをすべて組に使ったことにして、押した順に窓に渡す。
static VOID
PassAllHeld(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ ULONGLONG NowMs,
    _Inout_ PKANA_CORE_RESULT Result
    )
{
    for (ULONG i = 0; i < State->HeldCount; i++) {
        State->Held[i].Used = TRUE;
        WindowAdd(State, Table, State->Held[i].Key, NowMs, Result);
    }
}

static VOID
OnReleaseMake(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ UCHAR Key,
    _In_ ULONGLONG NowMs,
    _Inout_ PKANA_CORE_RESULT Result
    )
{
    if (IsHeldKey(Table, Key)) {
        if (FindHeld(State, Key) >= 0) {
            // 押したままの離鍵キーのキーリピート: 時間を過ぎたら、一覧のキーを渡し直す。
            if (NowMs - State->LastEventTime > Table->RepeatDelayMs) {
                PassAllHeld(State, Table, NowMs, Result);
            }
            return;
        }
        if (State->HeldCount < KANA_CORE_MAX_HELD) {
            State->Held[State->HeldCount].Key = Key;
            State->Held[State->HeldCount].Used = FALSE;
            State->Held[State->HeldCount].DownTime = NowMs;
            State->HeldCount++;
            State->LastEventTime = NowMs;
            return;
        }
        // 一覧があふれたら、離鍵キーでないキーとして扱う。
    }

    // 離鍵キーでないキー: 押している離鍵キーをすべて組に使い、続けてこのキーを渡す。
    State->LastEventTime = NowMs;
    PassAllHeld(State, Table, NowMs, Result);
    WindowAdd(State, Table, Key, NowMs, Result);
}

static VOID
OnReleaseBreak(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ UCHAR Key,
    _In_ ULONGLONG NowMs,
    _Inout_ PKANA_CORE_RESULT Result
    )
{
    LONG index;
    ULONGLONG down;
    ULONGLONG basic;
    ULONG last;
    // 保留にするのは + の付いたキーだけ（DvorakJ の is_TRUE_key）。
    BOOLEAN trueKey = (Table->Keys[Key].Flags & KBDLAYER_KANA_KEY_RELEASE) != 0;

    State->LastEventTime = NowMs;
    index = FindHeld(State, Key);
    if (index < 0) {
        return;
    }

    // 基準時 = 押した時刻 + 押していた時間 × 割合（切り上げ）
    down = State->Held[index].DownTime;
    basic = down + ((NowMs - down) * Table->RatioPercent + 99) / 100;

    last = State->HeldCount;
    for (ULONG i = 0; i < State->HeldCount; i++) {
        if (State->DeferredValid) {
            if (basic <= State->DeferredTime) {
                State->DeferredValid = FALSE;
            }
            continue;
        }
        if (basic < State->Held[i].DownTime) {
            if (trueKey) {
                // 基準時より後に押されたキーがある: 何も渡さずに保留する。
                State->DeferredValid = TRUE;
                State->DeferredKey = Key;
                State->DeferredTime = NowMs;
                RemoveHeld(State, (ULONG)index);
                return;
            }
            break;
        }
        last = i + 1;
    }

    if (!State->Held[index].Used) {
        if (State->DeferredValid) {
            State->DeferredValid = FALSE;
            WindowAdd(State, Table, State->DeferredKey, NowMs, Result);
        }
        for (ULONG i = 0; i < last; i++) {
            State->Held[i].Used = TRUE;
            WindowAdd(State, Table, State->Held[i].Key, NowMs, Result);
        }
    }
    RemoveHeld(State, (ULONG)index);
}

static VOID
RecomputeDeadline(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table
    )
{
    State->Deadline = (State->WindowCount != 0) ? State->WindowTime[0] + Table->TermMs : 0;
}

static VOID
ProcessExpired(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ ULONGLONG NowMs,
    _Inout_ PKANA_CORE_RESULT Result
    )
{
    // 1 回引くたびに窓のキーは 1 つ以上減るので、ループは窓の大きさまでで終わる。
    RecomputeDeadline(State, Table);
    while (State->Deadline != 0 && NowMs >= State->Deadline) {
        WindowFlush(State, Table, Result);
        RecomputeDeadline(State, Table);
    }
}

static VOID
ReleaseOnKey(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ UCHAR Key,
    _In_ USHORT ScanCode,
    _In_ BOOLEAN IsBreak,
    _In_ ULONGLONG NowMs,
    _Inout_ PKANA_CORE_RESULT Result
    )
{
    ProcessExpired(State, Table, NowMs, Result);

    if (Key == KBDLAYER_KANA_NO_KEY) {
        // 表に無いキーが割り込んだら、窓に溜めたキーを先に引いて順序を守る。押したときは、
        // 前置キーの続きも打ち切る。押している離鍵キーは、離したときに出る（DvorakJ と同じ）。
        while (State->WindowCount != 0) {
            WindowFlush(State, Table, Result);
        }
        if (!IsBreak) {
            State->SeqState = 0;
        }
        Push(Result, KANA_OUT_PASS, 0);
    } else if (IsBreak) {
        if (!IsOwned(State, ScanCode)) {
            // このエンジンが押下を飲み込んでいないキーの解放は流す。
            Push(Result, KANA_OUT_PASS, 0);
        } else {
            SetOwned(State, ScanCode, FALSE);
            OnReleaseBreak(State, Table, Key, NowMs, Result);
        }
    } else {
        if (!IsOwned(State, ScanCode)) {
            SetOwned(State, ScanCode, TRUE);
        }
        // 押したままのキーリピートも、DvorakJ と同じく押下として扱う（離鍵キーは OnReleaseMake の中で区別する）。
        OnReleaseMake(State, Table, Key, NowMs, Result);
    }

    ProcessExpired(State, Table, NowMs, Result);
}

// ------------------------------------------------------------------
// 押下式
// ------------------------------------------------------------------

static VOID
ConvertNicola(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ const NICOLA_CORE_RESULT* Nicola,
    _Inout_ PKANA_CORE_RESULT Result
    )
{
    for (ULONG i = 0; i < Nicola->Count; i++) {
        const NICOLA_CORE_OUTPUT* o = &Nicola->Items[i];
        switch (o->Type) {
        case NICOLA_OUT_CHAR: {
            UCHAR keys[2];
            ULONG count = 1;
            ULONG left = 0;
            keys[0] = KanaCoreFindKey(Table, o->ScanCode);
            if (keys[0] == KBDLAYER_KANA_NO_KEY) {
                break;
            }
            if (o->Arg == KBDLAYER_NICOLA_PLANE_THUMB_LEFT || o->Arg == KBDLAYER_NICOLA_PLANE_THUMB_RIGHT) {
                UCHAR thumb = Table->ThumbKey[(o->Arg == KBDLAYER_NICOLA_PLANE_THUMB_LEFT) ? NICOLA_SIDE_LEFT : NICOLA_SIDE_RIGHT];
                if (thumb != KBDLAYER_KANA_NO_KEY) {
                    keys[count++] = thumb;
                }
            }
            // 親指との組が無ければ、文字キーだけで引き直す。外した親指キーは何も出さない。
            Stroke(State, Table, keys, count, Result, &left);
            break;
        }
        case NICOLA_OUT_TAP_MAKE:
        case NICOLA_OUT_TAP_BREAK: {
            UCHAR thumb = Table->ThumbKey[o->Arg & 1];
            if (thumb != KBDLAYER_KANA_NO_KEY && Table->Keys[thumb].TapScanCode != 0) {
                Push(Result, (o->Type == NICOLA_OUT_TAP_MAKE) ? KANA_OUT_TAP_MAKE : KANA_OUT_TAP_BREAK,
                     Table->Keys[thumb].TapScanCode);
            }
            break;
        }
        case NICOLA_OUT_PASS:
            Push(Result, KANA_OUT_PASS, 0);
            break;
        default:
            break;
        }
    }
    State->Deadline = Nicola->Deadline;
}

static NICOLA_KEY_KIND
NicolaKind(
    _In_ const KANA_CORE_TABLE* Table,
    _In_ UCHAR Key
    )
{
    if (Key == KBDLAYER_KANA_NO_KEY) {
        return NICOLA_KEY_OTHER;
    }
    if (Table->Keys[Key].Flags & KBDLAYER_KANA_KEY_THUMB_LEFT) {
        return NICOLA_KEY_THUMB_LEFT;
    }
    if (Table->Keys[Key].Flags & KBDLAYER_KANA_KEY_THUMB_RIGHT) {
        return NICOLA_KEY_THUMB_RIGHT;
    }
    return NICOLA_KEY_CHAR;
}

// ------------------------------------------------------------------
// 公開
// ------------------------------------------------------------------

VOID
KanaCoreInit(
    _Out_ PKANA_CORE_STATE State
    )
{
    RtlZeroMemory(State, sizeof(*State));
}

VOID
KanaCoreOnKey(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ USHORT ScanCode,
    _In_ BOOLEAN IsBreak,
    _In_ BOOLEAN Bypass,
    _In_ ULONGLONG NowMs,
    _Out_ PKANA_CORE_RESULT Result
    )
{
    UCHAR key = KanaCoreFindKey(Table, ScanCode);

    Result->Count = 0;

    if (Table->Mode == KBDLAYER_KANA_MODE_PRESS) {
        NICOLA_CORE_RESULT nicola;
        if (Bypass) {
            key = KBDLAYER_KANA_NO_KEY;
        }
        if (key == KBDLAYER_KANA_NO_KEY && !IsBreak) {
            State->SeqState = 0;
        }
        NicolaCoreOnKey(&State->Nicola, &Table->NicolaParams, NicolaKind(Table, key), ScanCode, IsBreak, NowMs, &nicola);
        ConvertNicola(State, Table, &nicola, Result);
    } else {
        // 迂回するキーでも、押下を飲み込んだキーの解放は、このエンジンで受ける（一覧に残さないため）。
        if (Bypass && !(IsBreak && key != KBDLAYER_KANA_NO_KEY && IsOwned(State, ScanCode))) {
            key = KBDLAYER_KANA_NO_KEY;
        }
        ReleaseOnKey(State, Table, key, ScanCode, IsBreak, NowMs, Result);
    }
    Result->Deadline = State->Deadline;
}

VOID
KanaCoreOnTimeout(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ ULONGLONG NowMs,
    _Out_ PKANA_CORE_RESULT Result
    )
{
    Result->Count = 0;
    if (Table->Mode == KBDLAYER_KANA_MODE_PRESS) {
        NICOLA_CORE_RESULT nicola;
        NicolaCoreOnTimeout(&State->Nicola, &Table->NicolaParams, NowMs, &nicola);
        ConvertNicola(State, Table, &nicola, Result);
    } else {
        ProcessExpired(State, Table, NowMs, Result);
    }
    Result->Deadline = State->Deadline;
}

VOID
KanaCoreReset(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _Out_ PKANA_CORE_RESULT Result
    )
{
    Result->Count = 0;
    if (Table->Mode == KBDLAYER_KANA_MODE_PRESS) {
        NICOLA_CORE_RESULT nicola;
        NicolaCoreReset(&State->Nicola, &nicola);
        ConvertNicola(State, Table, &nicola, Result);
    } else {
        while (State->WindowCount != 0) {
            WindowFlush(State, Table, Result);
        }
    }
    RtlZeroMemory(State, sizeof(*State));
    Result->Deadline = 0;
}

BOOLEAN
KanaCoreNextOwned(
    _In_ const KANA_CORE_STATE* State,
    _Inout_ PULONG Cursor,
    _Out_ PUSHORT ScanCode
    )
{
    // 離鍵式は State->OwnedDown、押下式は State->Nicola.OwnedDown に記録する。使っていない方は 0 のまま。
    const ULONG perArray = sizeof(State->OwnedDown) * 8;

    *ScanCode = 0;
    while (*Cursor < perArray * 2) {
        ULONG i = (*Cursor)++;
        const UCHAR* bits = (i < perArray) ? State->OwnedDown : State->Nicola.OwnedDown;
        ULONG index = i % perArray;
        if (bits[index >> 3] & (1u << (index & 7))) {
            // OwnedIndex の逆（下位 8 ビット、E0: 0x100、E1: 0x200）
            USHORT sc = (USHORT)(index & 0xFF);
            if (index & 0x200) {
                sc |= 0xE100;
            } else if (index & 0x100) {
                sc |= 0xE000;
            }
            *ScanCode = sc;
            return TRUE;
        }
    }
    return FALSE;
}

// ------------------------------------------------------------------
// 旧形式の NICOLA からの変換
// ------------------------------------------------------------------

static BOOLEAN
ValidateNicolaBlob(
    _In_reads_bytes_(Length) const VOID* Blob,
    _In_ ULONG Length
    )
{
    const KBDLAYER_NICOLA_HEADER* h = (const KBDLAYER_NICOLA_HEADER*)Blob;
    const KBDLAYER_NICOLA_KEY_ENTRY* entries;

    if (Blob == NULL || Length < sizeof(KBDLAYER_NICOLA_HEADER)) {
        return FALSE;
    }
    if (h->Version != KBDLAYER_NICOLA_VERSION ||
        h->KeyCount > KBDLAYER_NICOLA_MAX_KEYS ||
        Length != sizeof(KBDLAYER_NICOLA_HEADER) + h->KeyCount * sizeof(KBDLAYER_NICOLA_KEY_ENTRY)) {
        return FALSE;
    }
    if (h->Layer >= KBDLAYER_MAX_LAYERS ||
        h->ThumbLeftScanCode == 0 || h->ThumbRightScanCode == 0 ||
        h->ThumbLeftScanCode == h->ThumbRightScanCode ||
        h->SimulTermMs > 1000 || h->OverlapRatioPercent > 1000 || h->MinOverlapMs > 1000) {
        return FALSE;
    }
    entries = (const KBDLAYER_NICOLA_KEY_ENTRY*)(h + 1);
    for (ULONG i = 0; i < h->KeyCount; i++) {
        USHORT sc = entries[i].SourceScanCode;
        if (sc == 0 || sc == h->ThumbLeftScanCode || sc == h->ThumbRightScanCode) {
            return FALSE;
        }
        for (ULONG j = 0; j < i; j++) {
            if (entries[j].SourceScanCode == sc) {
                return FALSE;
            }
        }
        for (ULONG p = 0; p < KBDLAYER_NICOLA_PLANE_COUNT; p++) {
            if (entries[i].Planes[p].StepCount > KBDLAYER_NICOLA_MAX_STEPS) {
                return FALSE;
            }
        }
    }
    return TRUE;
}

// 旧形式は ScanCode 0 のステップを送らずに飛ばしていた。新しい形式では持たない。
static ULONG
NicolaPlaneStepCount(
    _In_ const KBDLAYER_NICOLA_OUTPUT* Out
    )
{
    ULONG n = 0;
    for (ULONG s = 0; s < Out->StepCount; s++) {
        if (Out->Steps[s].ScanCode != 0) {
            n++;
        }
    }
    return n;
}

// 親指の面が空で、単独の面に出力があるキーは、「何も出さない」項目を作る。作らないと、組が
// 引けずに文字キーだけで引き直し、単独の面の出力が出てしまう（旧形式は何も出さなかった）。
static BOOLEAN
NicolaPlaneNeedsEmptyEntry(
    _In_ const KBDLAYER_NICOLA_KEY_ENTRY* Entry,
    _In_ ULONG Plane
    )
{
    return Plane != KBDLAYER_NICOLA_PLANE_NONE &&
           NicolaPlaneStepCount(&Entry->Planes[KBDLAYER_NICOLA_PLANE_NONE]) != 0;
}

static UCHAR
FindKeyIndex(
    _In_reads_(Count) const KBDLAYER_KANA_KEY* Keys,
    _In_ ULONG Count,
    _In_ USHORT ScanCode
    )
{
    for (ULONG i = 0; i < Count; i++) {
        if (Keys[i].ScanCode == ScanCode) {
            return (UCHAR)i;
        }
    }
    return KBDLAYER_KANA_NO_KEY;
}

BOOLEAN
KanaCoreFromNicola(
    _In_reads_bytes_(NicolaLength) const VOID* Nicola,
    _In_ ULONG NicolaLength,
    _Out_writes_bytes_opt_(OutLength) VOID* Out,
    _In_ ULONG OutLength,
    _Out_ PULONG Written
    )
{
    const KBDLAYER_NICOLA_HEADER* src = (const KBDLAYER_NICOLA_HEADER*)Nicola;
    const KBDLAYER_NICOLA_KEY_ENTRY* srcEntries;
    KBDLAYER_KANA_HEADER* h;
    KBDLAYER_KANA_KEY* keys;
    KBDLAYER_KANA_ENTRY* entries;
    KBDLAYER_MACRO_STEP* steps;
    ULONG keyCount;
    ULONG entryCount = 0;
    ULONG stepCount = 0;
    ULONG length;
    ULONG e;
    ULONG s;

    *Written = 0;
    if (!ValidateNicolaBlob(Nicola, NicolaLength)) {
        return FALSE;
    }
    srcEntries = (const KBDLAYER_NICOLA_KEY_ENTRY*)(src + 1);

    keyCount = src->KeyCount + 2;
    for (ULONG i = 0; i < src->KeyCount; i++) {
        for (ULONG p = 0; p < KBDLAYER_NICOLA_PLANE_COUNT; p++) {
            ULONG n = NicolaPlaneStepCount(&srcEntries[i].Planes[p]);
            if (n != 0 || NicolaPlaneNeedsEmptyEntry(&srcEntries[i], p)) {
                entryCount++;
                stepCount += n;
            }
        }
    }
    length = sizeof(KBDLAYER_KANA_HEADER) + keyCount * sizeof(KBDLAYER_KANA_KEY) +
             entryCount * sizeof(KBDLAYER_KANA_ENTRY) + stepCount * sizeof(KBDLAYER_MACRO_STEP);
    *Written = length;
    if (Out == NULL) {
        return TRUE;
    }
    if (OutLength < length) {
        return FALSE;
    }
    RtlZeroMemory(Out, length);

    h = (KBDLAYER_KANA_HEADER*)Out;
    h->Version = KBDLAYER_KANA_VERSION;
    h->Enabled = src->Enabled;
    h->Layer = src->Layer;
    h->Mode = KBDLAYER_KANA_MODE_PRESS;
    h->Flags = (src->Flags & KBDLAYER_NICOLA_FLAG_CONTINUOUS_SHIFT) ? KBDLAYER_KANA_FLAG_CONTINUOUS_SHIFT : 0;
    h->OnEnterKey = src->OnEnterKey;
    h->OnExitKey = src->OnExitKey;
    h->TermMs = src->SimulTermMs;
    h->RatioPercent = src->OverlapRatioPercent;
    h->MinOverlapMs = src->MinOverlapMs;
    h->RepeatDelayMs = 0;
    h->KeyCount = keyCount;
    h->StateCount = 1;
    h->EntryCount = entryCount;
    h->StepCount = stepCount;

    keys = (KBDLAYER_KANA_KEY*)(h + 1);
    entries = (KBDLAYER_KANA_ENTRY*)(keys + keyCount);
    steps = (KBDLAYER_MACRO_STEP*)(entries + entryCount);

    // キーの表: 文字キーと親指キー 2 つを、スキャンコードの昇順に並べる（挿入ソート、66 個まで）。
    for (ULONG i = 0; i < keyCount; i++) {
        KBDLAYER_KANA_KEY k;
        ULONG j;
        RtlZeroMemory(&k, sizeof(k));
        k.MaxChord = 1;
        if (i < src->KeyCount) {
            k.ScanCode = srcEntries[i].SourceScanCode;
        } else if (i == src->KeyCount) {
            k.ScanCode = src->ThumbLeftScanCode;
            k.Flags = KBDLAYER_KANA_KEY_THUMB_LEFT;
            k.TapScanCode = src->ThumbLeftTapKey;
        } else {
            k.ScanCode = src->ThumbRightScanCode;
            k.Flags = KBDLAYER_KANA_KEY_THUMB_RIGHT;
            k.TapScanCode = src->ThumbRightTapKey;
        }
        j = i;
        while (j > 0 && keys[j - 1].ScanCode > k.ScanCode) {
            keys[j] = keys[j - 1];
            j--;
        }
        keys[j] = k;
    }

    // 項目と出力の手順
    e = 0;
    s = 0;
    for (ULONG i = 0; i < src->KeyCount; i++) {
        UCHAR charKey = FindKeyIndex(keys, keyCount, srcEntries[i].SourceScanCode);
        for (ULONG p = 0; p < KBDLAYER_NICOLA_PLANE_COUNT; p++) {
            const KBDLAYER_NICOLA_OUTPUT* o = &srcEntries[i].Planes[p];
            ULONG n = NicolaPlaneStepCount(o);
            KBDLAYER_KANA_ENTRY* entry;
            if (n == 0 && !NicolaPlaneNeedsEmptyEntry(&srcEntries[i], p)) {
                continue;
            }
            entry = &entries[e++];
            entry->State = 0;
            entry->NextState = 0;
            entry->Keys[0] = charKey;
            entry->Keys[1] = KBDLAYER_KANA_NO_KEY;
            entry->Keys[2] = KBDLAYER_KANA_NO_KEY;
            if (p != KBDLAYER_NICOLA_PLANE_NONE) {
                UCHAR thumb = FindKeyIndex(keys, keyCount, (p == KBDLAYER_NICOLA_PLANE_THUMB_LEFT)
                                                           ? src->ThumbLeftScanCode : src->ThumbRightScanCode);
                if (thumb < charKey) {
                    entry->Keys[0] = thumb;
                    entry->Keys[1] = charKey;
                } else {
                    entry->Keys[1] = thumb;
                }
                keys[charKey].MaxChord = 2;
                keys[thumb].MaxChord = 2;
            }
            entry->StepIndex = (USHORT)s;
            entry->StepCount = (USHORT)n;
            for (ULONG t = 0; t < o->StepCount; t++) {
                if (o->Steps[t].ScanCode != 0) {
                    steps[s].ScanCode = o->Steps[t].ScanCode;
                    steps[s].IsBreak = o->Steps[t].IsBreak ? 1 : 0;
                    steps[s].Reserved = 0;
                    s++;
                }
            }
        }
    }

    // 項目を (State, Keys) の昇順に並べる（挿入ソート、192 件まで）。
    for (ULONG i = 1; i < entryCount; i++) {
        KBDLAYER_KANA_ENTRY x = entries[i];
        ULONG j = i;
        while (j > 0 && CompareEntryKey(entries[j - 1].State, entries[j - 1].Keys, x.State, x.Keys) > 0) {
            entries[j] = entries[j - 1];
            j--;
        }
        entries[j] = x;
    }

    return KanaCoreValidate(Out, length);
}
