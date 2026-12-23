// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  DebounceCoreTest.c

  kbdlayer/DebounceCore.h（チャタリング防止の判定）のユーザーモードテスト。
  時刻は 100ns 単位。MS(n) で書く。
*/

#include <windows.h>
#include <stdio.h>
#include <string.h>
#include "..\kbdlayer\DebounceCore.h"

static int g_failures = 0;

#define CHECK(cond, msg) \
    do { if (!(cond)) { printf("FAIL: %s (line %d)\n", msg, __LINE__); g_failures++; } } while (0)

#define MS(n) ((ULONGLONG)(n) * 10000ULL)
#define T0 MS(100000)

static DEBOUNCE_SLOT g_slots[KBDLAYER_MAX_DEBOUNCE_COUNT];
static BOOLEAN g_skip;

static void Init(void)
{
    memset(g_slots, 0, sizeof(g_slots));
    g_skip = FALSE;
    g_slots[0].ScanCode = 0x001E; // A
    g_slots[0].TimeMs = 30;
}

// イベント1件。戻り値 TRUE = 捨てた。
static BOOLEAN Ev(USHORT code, USHORT flags, ULONGLONG now)
{
    return DebounceFilterEvent(g_slots, KBDLAYER_MAX_DEBOUNCE_COUNT, &g_skip, code, flags, now);
}
#define DOWN(code, at) Ev((code), 0, T0 + (at))
#define UP(code, at)   Ev((code), DEBOUNCE_KEY_BREAK, T0 + (at))

static void TestNormalTyping(void)
{
    Init();
    CHECK(!DOWN(0x1E, 0), "最初の押下は通す");
    CHECK(!UP(0x1E, MS(80)), "解放は通す");
    CHECK(!DOWN(0x1E, MS(110)), "ちょうど T（30ms）あとの押下は通す");
    CHECK(!UP(0x1E, MS(180)), "その解放も通す");
    CHECK(g_slots[0].DropCount == 0, "回数は増えない");
}

static void TestFirstPressNearZero(void)
{
    // 起動直後で時刻が小さくても、離した記録が無ければ捨てない
    Init();
    CHECK(!Ev(0x1E, 0, 5), "離した記録が無い最初の押下は、時刻に関わらず通す");
}

static void TestReleaseChatter(void)
{
    // 離し時: ↓ … ↑↓↑
    Init();
    CHECK(!DOWN(0x1E, 0), "押下");
    CHECK(!UP(0x1E, MS(80)), "解放");
    CHECK(DOWN(0x1E, MS(88)), "8ms あとの押下は捨てる");
    CHECK(UP(0x1E, MS(96)), "その解放も捨てる");
    CHECK(DOWN(0x1E, MS(120)), "捨てた解放からも T を数える（24ms）");
    CHECK(UP(0x1E, MS(124)), "その解放も捨てる");
    CHECK(!DOWN(0x1E, MS(300)), "次の打鍵は通す");
    CHECK(!UP(0x1E, MS(380)), "その解放も通す");
    CHECK(g_slots[0].DropCount == 2, "捨てた押下を2回と数える");
    CHECK(g_slots[0].ShortestIntervalUs == 8000, "最短の間隔は 8ms");
}

static void TestPressChatterThenHold(void)
{
    // 押し始め: ↓↑↓ そのまま保持
    Init();
    CHECK(!DOWN(0x1E, 0), "押下");
    CHECK(!UP(0x1E, MS(5)), "チャタの解放は通る");
    CHECK(DOWN(0x1E, MS(9)), "2回目の押下は捨てる");
    CHECK(DOWN(0x1E, MS(20)), "T の間のリピートは捨てる");
    CHECK(g_slots[0].DropCount == 1, "リピートは数えない");
    CHECK(!DOWN(0x1E, MS(509)), "T を過ぎたオートリピートは通す（押しっぱなしに戻す）");
    CHECK(!DOWN(0x1E, MS(540)), "続くリピートも通す");
    CHECK(!UP(0x1E, MS(900)), "通した押下の解放は通す");
}

static void TestSameBatch(void)
{
    // 同じバッチの ↑↓ は時刻が同じ
    Init();
    CHECK(!DOWN(0x1E, 0), "押下");
    CHECK(!UP(0x1E, MS(50)), "解放");
    CHECK(DOWN(0x1E, MS(50)), "同じ時刻の押下は捨てる");
    CHECK(UP(0x1E, MS(50)), "その解放も捨てる");
    CHECK(g_slots[0].ShortestIntervalUs == 0 && g_slots[0].DropCount == 1, "間隔 0 も最短として記録する");
}

static void TestStrayBreak(void)
{
    Init();
    CHECK(!UP(0x1E, 0), "対の無い解放は通す");
    CHECK(!DOWN(0x1E, MS(3)), "対の無い解放からは時間を数えない");
    CHECK(!UP(0x1E, MS(80)), "解放");
}

static void TestReset(void)
{
    // 捨てている最中に状態を戻したら、残った解放は通り、次の押下は捨てない
    Init();
    DOWN(0x1E, 0);
    UP(0x1E, MS(50));
    CHECK(DOWN(0x1E, MS(55)), "捨てる");
    DebounceResetState(&g_slots[0]);
    CHECK(!UP(0x1E, MS(60)), "戻したあとの解放は通す");
    CHECK(!DOWN(0x1E, MS(62)), "戻したあとの押下は通す");
    CHECK(g_slots[0].DropCount == 1, "回数は残す");
}

static void TestOtherKeys(void)
{
    Init();
    g_slots[5].ScanCode = 0xE01D; // 右Ctrl
    g_slots[5].TimeMs = 100;
    // 登録していないキー
    CHECK(!DOWN(0x1F, 0) && !UP(0x1F, MS(1)) && !DOWN(0x1F, MS(2)) && !UP(0x1F, MS(3)), "登録していないキーは素通し");
    // E0 の区別
    CHECK(!DOWN(0x1D, 0) && !UP(0x1D, MS(1)) && !DOWN(0x1D, MS(2)), "左Ctrlは右Ctrlの登録に当たらない");
    CHECK(!Ev(0x1D, DEBOUNCE_KEY_E0, T0) && !Ev(0x1D, DEBOUNCE_KEY_E0 | DEBOUNCE_KEY_BREAK, T0 + MS(10)), "右Ctrlの打鍵");
    CHECK(Ev(0x1D, DEBOUNCE_KEY_E0, T0 + MS(90)), "時間は件ごと（100ms）");
    // ほかのキーが間に入っても、キーごとに数える
    Init();
    DOWN(0x1E, 0);
    UP(0x1E, MS(50));
    CHECK(!DOWN(0x1F, MS(52)), "別のキー");
    CHECK(DOWN(0x1E, MS(55)), "別のキーが入っても捨てる");
    // 空きの枠（ScanCode 0）に、MakeCode 0 のイベントが当たらない
    CHECK(!Ev(0, 0, T0) && !Ev(0, DEBOUNCE_KEY_BREAK, T0) && !Ev(0, 0, T0), "MakeCode 0 は素通し");
}

static void TestPause(void)
{
    Init();
    g_slots[1].ScanCode = 0x0045; // NumLock
    g_slots[1].TimeMs = 200;
    // Pause = {E1 1D}{45} {E1 9D}{C5}。まとめて届く
    for (int i = 0; i < 3; i++) {
        CHECK(!Ev(0x1D, DEBOUNCE_KEY_E1, T0 + MS(i)), "Pause の1件目");
        CHECK(!Ev(0x45, 0, T0 + MS(i)), "続きの {45} は NumLock として扱わない");
        CHECK(!Ev(0x1D, DEBOUNCE_KEY_E1 | DEBOUNCE_KEY_BREAK, T0 + MS(i)), "Pause の解放");
        CHECK(!Ev(0x45, DEBOUNCE_KEY_BREAK, T0 + MS(i)), "続きの解放");
    }
    CHECK(g_slots[1].State == DEBOUNCE_STATE_UP && !g_slots[1].HasLastBreak && g_slots[1].DropCount == 0, "NumLock の状態は変わらない");
    CHECK(!DOWN(0x45, MS(5)) && !UP(0x45, MS(60)) && DOWN(0x45, MS(70)), "NumLock 自身には効く");
    // 続きが来ずに別のキーが来たら、普通に扱う
    Init();
    DOWN(0x1E, 0);
    UP(0x1E, MS(50));
    Ev(0x1D, DEBOUNCE_KEY_E1, T0 + MS(51));
    CHECK(DOWN(0x1E, MS(52)), "E1 の次が別のキーなら、そのキーには効く");
    CHECK(!g_skip, "印は消える");
}

static void TestValidate(void)
{
    CHECK(DebounceIsValidEntry(0x001E, 30), "普通のキー");
    CHECK(DebounceIsValidEntry(0xE01D, 5) && DebounceIsValidEntry(0xE01D, 200), "下限と上限");
    CHECK(!DebounceIsValidEntry(0x001E, 4) && !DebounceIsValidEntry(0x001E, 201), "範囲外の時間");
    CHECK(!DebounceIsValidEntry(0, 30) && !DebounceIsValidEntry(0xE000, 30), "スキャンコードなし");
    CHECK(!DebounceIsValidEntry(0xE11D, 30) && !DebounceIsValidEntry(0x121E, 30), "Pause・知らない前置き");
}

// どんな並びでも、下流の make/break の対が崩れないこと（通した break の数が、押している記録と合うこと）。
static void TestPairing(void)
{
    ULONG seed = 12345;
    ULONGLONG now = T0;
    BOOLEAN physicalDown = FALSE, outputDown = FALSE;

    Init();
    for (int i = 0; i < 200000; i++) {
        seed = seed * 1103515245UL + 12345UL;
        now += MS((seed >> 16) % 60);
        BOOLEAN isBreak = physicalDown && ((seed >> 8) % 4) != 0; // 押している間は、ときどきリピート
        BOOLEAN dropped = Ev(0x1E, isBreak ? DEBOUNCE_KEY_BREAK : 0, now);
        physicalDown = !isBreak;
        if (!dropped) {
            if (isBreak) {
                CHECK(outputDown, "通した解放には、通した押下がある");
                outputDown = FALSE;
            } else {
                outputDown = TRUE;
            }
        }
        if (!physicalDown) {
            CHECK(!outputDown, "物理的に離したら、下流でも離れている");
        }
        if (g_failures > 10) return;
    }
    CHECK(g_slots[0].DropCount > 0, "この並びでは、捨てる押下がある");
}

int main(void)
{
    TestNormalTyping();
    TestFirstPressNearZero();
    TestReleaseChatter();
    TestPressChatterThenHold();
    TestSameBatch();
    TestStrayBreak();
    TestReset();
    TestOtherKeys();
    TestPause();
    TestValidate();
    TestPairing();

    if (g_failures == 0) {
        printf("DebounceCoreTest: all tests passed\n");
        return 0;
    }
    printf("DebounceCoreTest: %d failure(s)\n", g_failures);
    return 1;
}
