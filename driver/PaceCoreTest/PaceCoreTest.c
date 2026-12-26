// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  PaceCoreTest.c

  kbdlayer/PaceCore.h（マクロの送出間隔）のユーザーモードテスト。LayerEngine.c の SendToClassService と
  PaceTimerCallback と同じ手順を、時刻とタイマーを偽物にして動かす。
*/

#include <windows.h>
#include <winioctl.h>
#include <ntddkbd.h>
#include <stdio.h>
#include <string.h>
#include "..\kbdlayer\PaceCore.h"

static int g_failures = 0;

#define CHECK(cond, msg) \
    do { if (!(cond)) { printf("FAIL: %s (line %d)\n", msg, __LINE__); g_failures++; } } while (0)

#define MS(n) ((ULONGLONG)(n) * 10000ULL)
#define MAX_OUT 2048

static PACE_QUEUE q;
static ULONGLONG g_now;
static ULONGLONG g_interval;
static USHORT g_out[MAX_OUT];
static ULONGLONG g_at[MAX_OUT];
static ULONG g_outCount;

static void Init(ULONG intervalMs)
{
    memset(&q, 0, sizeof(q));
    g_now = MS(100000);
    g_interval = MS(intervalMs);
    g_outCount = 0;
}

static void Out(USHORT code, BOOLEAN paced)
{
    g_out[g_outCount] = code;
    g_at[g_outCount++] = g_now;
    PaceNoteSent(&q, paced, g_now);
}

static void Send(USHORT code, BOOLEAN paced)
{
    KEYBOARD_INPUT_DATA d;
    PACE_ITEM item;

    memset(&d, 0, sizeof(d));
    d.MakeCode = code;
    if (PaceCanSendNow(&q, paced, g_now, g_interval)) {
        Out(code, paced);
        return;
    }
    if (!PacePush(&q, &d, paced)) {
        if (PacePop(&q, &item)) {
            Out(item.Data.MakeCode, item.Paced);
        }
        CHECK(PacePush(&q, &d, paced), "push after pop");
    }
}

// 列が空になるまで、期限ごとにタイマーを満了させる。
static void Drain(void)
{
    PACE_ITEM item;

    while (q.Count != 0) {
        g_now += PaceHeadRemaining(&q, g_now, g_interval);
        CHECK(PaceHeadRemaining(&q, g_now, g_interval) == 0, "due after waiting");
        if (PacePop(&q, &item)) {
            Out(item.Data.MakeCode, item.Paced);
        }
    }
}

static void CheckOrder(ULONG count, const char* msg)
{
    CHECK(g_outCount == count, msg);
    for (ULONG i = 0; i < g_outCount; i++) {
        CHECK(g_out[i] == (USHORT)i, msg);
    }
}

static void TestPlainKeysAreNotDelayed(void)
{
    Init(10);
    for (USHORT i = 0; i < 20; i++) {
        Send(i, FALSE);
    }
    CHECK(q.Count == 0, "plain keys never queue");
    CheckOrder(20, "plain order");
}

static void TestIntervalZeroIsImmediate(void)
{
    Init(0);
    for (USHORT i = 0; i < 64; i++) {
        Send(i, TRUE);
    }
    CHECK(q.Count == 0, "interval 0 never queues");
    CheckOrder(64, "interval 0 order");
}

static void TestMacroSpacing(void)
{
    Init(10);
    for (USHORT i = 0; i < 64; i++) {
        Send(i, TRUE);
    }
    CHECK(g_outCount == 1, "first step goes out at once");
    Drain();
    CheckOrder(64, "macro order");
    for (ULONG i = 1; i < g_outCount; i++) {
        CHECK(g_at[i] - g_at[i - 1] == MS(10), "spacing is 10ms");
    }
}

// マクロの途中で打ったキーは、マクロの後に、打った順で出る。後ろのキーどうしは待たない。
static void TestTypedDuringMacro(void)
{
    Init(10);
    for (USHORT i = 0; i < 4; i++) {
        Send(i, TRUE);
    }
    g_now += MS(5);
    Send(4, FALSE);
    Send(5, FALSE);
    CHECK(g_outCount == 1, "typed keys wait behind the macro");
    Drain();
    CheckOrder(6, "typed keys keep the order");
    CHECK(g_at[4] - g_at[3] == MS(10), "one interval after the last step");
    CHECK(g_at[5] == g_at[4], "no interval between typed keys");
    Send(6, FALSE);
    CHECK(q.Count == 0 && g_outCount == 7, "back to normal after the macro");
}

// マクロを送り終わった直後のキーも、最後のステップから間隔を空ける。
static void TestKeyRightAfterMacro(void)
{
    Init(10);
    Send(0, TRUE);
    g_now += MS(3);
    Send(1, FALSE);
    CHECK(q.Count == 1, "queued right after the last step");
    Drain();
    CHECK(g_at[1] - g_at[0] == MS(10), "spaced from the last step");
    g_now += MS(50);
    Send(2, FALSE);
    CheckOrder(3, "order right after the macro");
}

static void TestHurry(void)
{
    Init(50);
    for (USHORT i = 0; i < 64; i++) {
        Send(i, TRUE);
    }
    q.Hurry = TRUE;
    Drain();
    CheckOrder(64, "hurry order");
    CHECK(g_at[63] - g_at[0] == MS(63), "hurry uses 1ms");
    CHECK(!q.Hurry, "hurry ends when the queue is empty");
}

// 送っている途中で「間隔なし」に変えても、順番は変わらない。
static void TestIntervalTurnedOff(void)
{
    Init(10);
    for (USHORT i = 0; i < 8; i++) {
        Send(i, TRUE);
    }
    g_interval = 0;
    Send(8, FALSE);
    CHECK(q.Count == 8, "still behind the rest");
    Drain();
    CheckOrder(9, "order after turning the interval off");
}

// あふれても、1件も捨てず、順番も変わらない。
static void TestOverflow(void)
{
    Init(10);
    for (USHORT i = 0; i < 1000; i++) {
        Send(i, TRUE);
    }
    CHECK(q.Count == PACE_QUEUE_SIZE, "queue is full");
    CHECK(g_outCount == 1000 - PACE_QUEUE_SIZE, "the oldest go out early");
    Drain();
    CheckOrder(1000, "nothing is lost on overflow");
}

// 押し直しの待ちの起点に足す見積もりは、実際に出ていく時刻より短くならない。
static void TestBacklogEstimate(void)
{
    ULONGLONG estimate = 0;

    Init(10);
    CHECK(PaceBacklog(&q, g_interval) == 0, "no backlog when empty");
    for (USHORT i = 0; i < 64; i++) {
        Send(i, TRUE);
        estimate = g_now + PaceBacklog(&q, g_interval);
    }
    Drain();
    CHECK(g_at[63] <= estimate, "estimate is not too short");
}

int main(void)
{
    TestPlainKeysAreNotDelayed();
    TestIntervalZeroIsImmediate();
    TestMacroSpacing();
    TestTypedDuringMacro();
    TestKeyRightAfterMacro();
    TestHurry();
    TestIntervalTurnedOff();
    TestOverflow();
    TestBacklogEstimate();

    if (g_failures == 0) {
        printf("PaceCoreTest: all tests passed\n");
        return 0;
    }
    printf("PaceCoreTest: %d failure(s)\n", g_failures);
    return 1;
}
