// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  kbdlayer/PaceCore.h

  マクロの送出間隔（2026-12-26）。kbdclassへ送るイベントの順番待ちの列と、「次をいつ送れるか」の判定。
  ロック・タイマー・デバイス拡張に依らない純粋な関数だけを置く。LayerEngine.c の SendToClassService と
  PaceTimerCallback が使い、同じヘッダーを driver/PaceCoreTest（ユーザーモードのテストEXE）でも試す。

  なぜ要るか: マクロの全ステップを1回のDPCの中で続けて送ると、OSには全部届くが、受け取りきれずに文字を落とす
  アプリがある（Windows 11 のメモ帳。16文字のマクロで 8/20 回。15msずつ空けると、160回とも欠けなかった）。

  規則:
  - 間隔を空けるのは、マクロのステップ（Paced）と、マクロの直後のイベントだけ。普段の打鍵は待たせない。
  - 列に1件でもあれば、マクロでないイベントも列の後ろに並ぶ。送る順番は、間隔を空けないときと変わらない。
    レイヤー・修飾キーなどの判定は、これまでどおりイベントが届いた時点で済ませる（遅れるのは送出だけ）。
  - 列があふれるときは、先頭を（間隔を待たずに）送って場所を空ける。イベントは捨てない。
  - Hurry: OFF・緊急解除・ライセンスの無効化のとき。残りを短い間隔（PACE_HURRY_100NS）で送り切る。
    途中で打ち切ると、押したキーの解放が届かず、押しっぱなしになる。

  時刻は 100ns 単位の単調増加の値（カーネルでは KeQueryInterruptTimePrecise）。
*/

#ifndef _KBDLAYER_PACE_CORE_H_
#define _KBDLAYER_PACE_CORE_H_

#define PACE_QUEUE_SIZE 256           // マクロ1個（64ステップ）と、その間に打ったキーが入る大きさ
#define PACE_MAX_PER_TICK 16          // 1回のタイマーで送る上限（DPCを長くしない）
#define PACE_HURRY_100NS 10000ULL     // 1ms

typedef struct _PACE_ITEM {
    KEYBOARD_INPUT_DATA Data;
    BOOLEAN Paced;                    // マクロのステップか
} PACE_ITEM, *PPACE_ITEM;

typedef struct _PACE_QUEUE {
    PACE_ITEM Items[PACE_QUEUE_SIZE];
    ULONG Head;                       // 次に送る位置
    ULONG Count;
    ULONGLONG LastSent;               // 最後に送った時刻
    BOOLEAN LastPaced;                // 最後に送ったのがマクロのステップか
    BOOLEAN Hurry;                    // 列が空になるまで、短い間隔で送る
} PACE_QUEUE, *PPACE_QUEUE;

// 今、イベントを送るまでに待つ時間（0 = すぐ送れる）。Interval は 100ns 単位（0 = 間隔を空けない）。
static __inline ULONGLONG
PaceRemaining(
    _In_ const PACE_QUEUE* Queue,
    _In_ BOOLEAN Paced,
    _In_ ULONGLONG Now,
    _In_ ULONGLONG Interval
    )
{
    ULONGLONG elapsed;

    if (!Paced && !Queue->LastPaced) {
        return 0;
    }
    if (Queue->Hurry && Interval > PACE_HURRY_100NS) {
        Interval = PACE_HURRY_100NS;
    }
    elapsed = (Now > Queue->LastSent) ? (Now - Queue->LastSent) : 0;
    return (elapsed >= Interval) ? 0 : (Interval - elapsed);
}

// 列に並ばずに、すぐ送ってよいか。
static __inline BOOLEAN
PaceCanSendNow(
    _In_ const PACE_QUEUE* Queue,
    _In_ BOOLEAN Paced,
    _In_ ULONGLONG Now,
    _In_ ULONGLONG Interval
    )
{
    return (Queue->Count == 0 && PaceRemaining(Queue, Paced, Now, Interval) == 0) ? TRUE : FALSE;
}

// 送ったことを記録する。
static __inline VOID
PaceNoteSent(
    _Inout_ PPACE_QUEUE Queue,
    _In_ BOOLEAN Paced,
    _In_ ULONGLONG Now
    )
{
    Queue->LastSent = Now;
    Queue->LastPaced = Paced;
}

// 先頭を取り出す。空なら FALSE。空になったら Hurry を下ろす。
static __inline BOOLEAN
PacePop(
    _Inout_ PPACE_QUEUE Queue,
    _Out_ PPACE_ITEM Item
    )
{
    if (Queue->Count == 0) {
        RtlZeroMemory(Item, sizeof(*Item));
        return FALSE;
    }
    *Item = Queue->Items[Queue->Head];
    Queue->Head = (Queue->Head + 1) % PACE_QUEUE_SIZE;
    Queue->Count--;
    if (Queue->Count == 0) {
        Queue->Hurry = FALSE;
    }
    return TRUE;
}

// 末尾に足す。満杯なら FALSE（呼び出し側が、先に先頭を取り出して送る）。
static __inline BOOLEAN
PacePush(
    _Inout_ PPACE_QUEUE Queue,
    _In_ const KEYBOARD_INPUT_DATA* Data,
    _In_ BOOLEAN Paced
    )
{
    PPACE_ITEM item;

    if (Queue->Count >= PACE_QUEUE_SIZE) {
        return FALSE;
    }
    item = &Queue->Items[(Queue->Head + Queue->Count) % PACE_QUEUE_SIZE];
    item->Data = *Data;
    item->Paced = Paced;
    Queue->Count++;
    return TRUE;
}

// 先頭を送れるまでの時間。列が空なら 0。
static __inline ULONGLONG
PaceHeadRemaining(
    _In_ const PACE_QUEUE* Queue,
    _In_ ULONGLONG Now,
    _In_ ULONGLONG Interval
    )
{
    return (Queue->Count == 0) ? 0 : PaceRemaining(Queue, Queue->Items[Queue->Head].Paced, Now, Interval);
}

// 今、列にあるものがすべて出ていくまでの時間の見積もり（短くは見積もらない）。列が空なら 0。
static __inline ULONGLONG
PaceBacklog(
    _In_ const PACE_QUEUE* Queue,
    _In_ ULONGLONG Interval
    )
{
    return (ULONGLONG)Queue->Count * Interval;
}

#endif // _KBDLAYER_PACE_CORE_H_
