// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  KanaCoreTest.c

  kbdlayer/KanaCore.c（かな配列エンジンの判定）のユーザーモードテスト。

  - 押下式: NicolaCoreTest の全ケースを、NICOLA を新しい表の形式に移して流し、同じ結果になること。
  - 離鍵式: docs/KANA-ENGINE.md の「実物で確かめた打鍵」を、同じ時刻の列で流し、DvorakJ と同じ
    出力になること。「DvorakJ と合わせないもの」は、手順どおりの出力を期待値にする。
  - ブロブの検証。

  出力の表記: 項目の出力は、表を作るときに付けた名前（ローマ字など）。T+L / T-L は親指左の
  単独打鍵キーの押下・解放（R は親指右）、P は生イベントを通常経路へ流す。
*/

#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "..\\kbdlayer\\KanaCore.h"

#define SC_THUMB_L 0x7B
#define SC_THUMB_R 0x79

static int g_failed = 0;
static int g_passed = 0;

// ------------------------------------------------------------------
// 表を作る
// ------------------------------------------------------------------

typedef struct _TKEY {
    USHORT Sc;
    UCHAR Flags;
    USHORT Tap;
} TKEY;

typedef struct _TENTRY {
    UCHAR State;
    UCHAR Next;
    USHORT Sc[3];     // 0 = 空き
    const char* Out;  // NULL = 何も出さない（前置キー）
} TENTRY;

typedef struct _BUILT {
    UCHAR Blob[KBDLAYER_MAX_KANA_BLOB_BYTES];
    ULONG Length;
    const char* Names[KBDLAYER_KANA_MAX_ENTRIES];
    KANA_CORE_TABLE Table;
} BUILT;

static BUILT g_built;

typedef struct _SORTENTRY {
    KBDLAYER_KANA_ENTRY E;
    const char* Name;
} SORTENTRY;

static int
CompareSortEntry(const void* a, const void* b)
{
    const KBDLAYER_KANA_ENTRY* x = &((const SORTENTRY*)a)->E;
    const KBDLAYER_KANA_ENTRY* y = &((const SORTENTRY*)b)->E;
    if (x->State != y->State) {
        return x->State - y->State;
    }
    for (int i = 0; i < KBDLAYER_KANA_MAX_CHORD; i++) {
        if (x->Keys[i] != y->Keys[i]) {
            return x->Keys[i] - y->Keys[i];
        }
    }
    return 0;
}

static int
CompareKey(const void* a, const void* b)
{
    return ((const TKEY*)a)->Sc - ((const TKEY*)b)->Sc;
}

static UCHAR
KeyIndexOf(const TKEY* keys, ULONG count, USHORT sc)
{
    for (ULONG i = 0; i < count; i++) {
        if (keys[i].Sc == sc) {
            return (UCHAR)i;
        }
    }
    printf("test table error: key %02X not in keys\n", sc);
    exit(2);
}

// 表を作って検証し、g_built.Table に結ぶ。
static void
Build(ULONG mode, ULONG flags, ULONG term, ULONG ratio, ULONG minOverlap, ULONG states,
      const TKEY* inKeys, ULONG keyCount, const TENTRY* inEntries, ULONG entryCount)
{
    static TKEY keys[KBDLAYER_KANA_MAX_KEYS];
    static SORTENTRY entries[64];
    KBDLAYER_KANA_HEADER* h = (KBDLAYER_KANA_HEADER*)g_built.Blob;
    KBDLAYER_KANA_KEY* outKeys;
    KBDLAYER_KANA_ENTRY* outEntries;
    KBDLAYER_MACRO_STEP* outSteps;
    ULONG stepCount = 0;

    memcpy(keys, inKeys, keyCount * sizeof(TKEY));
    qsort(keys, keyCount, sizeof(TKEY), CompareKey);

    for (ULONG i = 0; i < entryCount; i++) {
        UCHAR k[3] = { KBDLAYER_KANA_NO_KEY, KBDLAYER_KANA_NO_KEY, KBDLAYER_KANA_NO_KEY };
        ULONG n = 0;
        memset(&entries[i], 0, sizeof(entries[i]));
        for (ULONG j = 0; j < 3 && inEntries[i].Sc[j] != 0; j++) {
            UCHAR idx = KeyIndexOf(keys, keyCount, inEntries[i].Sc[j]);
            ULONG p = n++;
            while (p > 0 && k[p - 1] > idx) {
                k[p] = k[p - 1];
                p--;
            }
            k[p] = idx;
        }
        entries[i].E.State = inEntries[i].State;
        entries[i].E.NextState = inEntries[i].Next;
        memcpy(entries[i].E.Keys, k, 3);
        entries[i].Name = inEntries[i].Out;
    }
    qsort(entries, entryCount, sizeof(SORTENTRY), CompareSortEntry);

    memset(&g_built, 0, sizeof(g_built));
    h->Version = KBDLAYER_KANA_VERSION;
    h->Enabled = 1;
    h->Layer = 1;
    h->Mode = mode;
    h->Flags = flags;
    h->TermMs = term;
    h->RatioPercent = ratio;
    h->MinOverlapMs = minOverlap;
    h->KeyCount = keyCount;
    h->StateCount = states;
    h->EntryCount = entryCount;

    outKeys = (KBDLAYER_KANA_KEY*)(h + 1);
    outEntries = (KBDLAYER_KANA_ENTRY*)(outKeys + keyCount);
    for (ULONG i = 0; i < keyCount; i++) {
        outKeys[i].ScanCode = keys[i].Sc;
        outKeys[i].Flags = keys[i].Flags;
        outKeys[i].TapScanCode = keys[i].Tap;
        outKeys[i].MaxChord = 1;
    }
    for (ULONG i = 0; i < entryCount; i++) {
        ULONG n = 0;
        outEntries[i] = entries[i].E;
        while (n < 3 && outEntries[i].Keys[n] != KBDLAYER_KANA_NO_KEY) {
            n++;
        }
        for (ULONG j = 0; j < n; j++) {
            if (outKeys[outEntries[i].Keys[j]].MaxChord < n) {
                outKeys[outEntries[i].Keys[j]].MaxChord = (UCHAR)n;
            }
        }
        if (entries[i].Name != NULL) {
            outEntries[i].StepIndex = (USHORT)stepCount;
            outEntries[i].StepCount = 1;
            stepCount++;
        }
        g_built.Names[i] = entries[i].Name;
    }
    h->StepCount = stepCount;
    outSteps = (KBDLAYER_MACRO_STEP*)(outEntries + entryCount);
    for (ULONG i = 0; i < stepCount; i++) {
        outSteps[i].ScanCode = 0x1E;
        outSteps[i].IsBreak = 0;
    }
    g_built.Length = (ULONG)((UCHAR*)(outSteps + stepCount) - g_built.Blob);

    if (!KanaCoreValidate(g_built.Blob, g_built.Length)) {
        printf("test table error: KanaCoreValidate rejected the table\n");
        exit(2);
    }
    KanaCoreBind(g_built.Blob, &g_built.Table);
}

// ------------------------------------------------------------------
// 流す
// ------------------------------------------------------------------

typedef struct _SIM {
    KANA_CORE_STATE State;
    char Log[512];
    const char* Sep;
} SIM;

static void
AppendResult(SIM* sim, const KANA_CORE_RESULT* r)
{
    for (ULONG i = 0; i < r->Count; i++) {
        char buf[64];
        const KANA_CORE_OUTPUT* o = &r->Items[i];
        switch (o->Type) {
        case KANA_OUT_ENTRY:
            sprintf_s(buf, sizeof(buf), "%s%s", g_built.Names[o->Value], sim->Sep);
            break;
        case KANA_OUT_TAP_MAKE:
            sprintf_s(buf, sizeof(buf), "T+%c%s", o->Value == SC_THUMB_L ? 'L' : 'R', sim->Sep);
            break;
        case KANA_OUT_TAP_BREAK:
            sprintf_s(buf, sizeof(buf), "T-%c%s", o->Value == SC_THUMB_L ? 'L' : 'R', sim->Sep);
            break;
        case KANA_OUT_PASS:
            sprintf_s(buf, sizeof(buf), "P%s", sim->Sep);
            break;
        default:
            sprintf_s(buf, sizeof(buf), "?%s", sim->Sep);
            break;
        }
        strcat_s(sim->Log, sizeof(sim->Log), buf);
    }
}

// DPC の代わり: 時刻 t までに来る期限を順に発火させる。
static void
AdvanceTo(SIM* sim, ULONGLONG t)
{
    while (sim->State.Deadline != 0 && sim->State.Deadline <= t) {
        KANA_CORE_RESULT r;
        KanaCoreOnTimeout(&sim->State, &g_built.Table, sim->State.Deadline, &r);
        AppendResult(sim, &r);
    }
}

static void
KeyEx(SIM* sim, ULONGLONG t, USHORT sc, BOOLEAN isBreak, BOOLEAN bypass)
{
    KANA_CORE_RESULT r;
    AdvanceTo(sim, t);
    KanaCoreOnKey(&sim->State, &g_built.Table, sc, isBreak, bypass, t, &r);
    AppendResult(sim, &r);
}

static void Down(SIM* s, ULONGLONG t, USHORT sc) { KeyEx(s, t, sc, FALSE, FALSE); }
static void Up(SIM* s, ULONGLONG t, USHORT sc)   { KeyEx(s, t, sc, TRUE, FALSE); }

static void
Begin(SIM* sim, const char* sep)
{
    KanaCoreInit(&sim->State);
    sim->Log[0] = '\0';
    sim->Sep = sep;
}

static void
ResetCore(SIM* sim)
{
    KANA_CORE_RESULT r;
    KanaCoreReset(&sim->State, &g_built.Table, &r);
    AppendResult(sim, &r);
}

static void
Expect(SIM* sim, const char* name, const char* expected)
{
    size_t len = strlen(sim->Log);
    while (len > 0 && sim->Log[len - 1] == ' ') {
        sim->Log[--len] = '\0';
    }
    if (strcmp(sim->Log, expected) == 0) {
        printf("PASS  %s\n", name);
        g_passed++;
    } else {
        printf("FAIL  %s\n      expected: \"%s\"\n      actual:   \"%s\"\n", name, expected, sim->Log);
        g_failed++;
    }
}

static void
Check(const char* name, BOOLEAN ok)
{
    if (ok) {
        printf("PASS  %s\n", name);
        g_passed++;
    } else {
        printf("FAIL  %s\n", name);
        g_failed++;
    }
}

// docs/KANA-ENGINE.md の書き方の打鍵の列（"dK.0 dA.20 uK.80 uA.100"）を流す。
static USHORT
ScOf(const char* name)
{
    static const struct { const char* Name; USHORT Sc; } map[] = {
        { "Shift", 0x2A }, { "K", 0x25 }, { "A", 0x1E }, { "D", 0x20 }, { "J", 0x24 }, { "F", 0x21 },
        { "H", 0x23 }, { ";", 0x27 }, { "Z", 0x2C }, { "Y", 0x15 }, { "Q", 0x10 }, { "1", 0x02 },
        { "L", 0x26 }, { "B", 0x30 }, { "C", 0x2E }, { "X", 0x2D }, { "Enter", 0x1C },
    };
    for (size_t i = 0; i < sizeof(map) / sizeof(map[0]); i++) {
        if (strcmp(map[i].Name, name) == 0) {
            return map[i].Sc;
        }
    }
    printf("test error: unknown key %s\n", name);
    exit(2);
}

static void
Play(SIM* sim, const char* timeline)
{
    char buf[256];
    char* ctx = NULL;
    ULONGLONG last = 0;
    strcpy_s(buf, sizeof(buf), timeline);
    for (char* tok = strtok_s(buf, " ", &ctx); tok != NULL; tok = strtok_s(NULL, " ", &ctx)) {
        char* dot = strrchr(tok, '.');
        ULONGLONG t;
        if (dot == NULL) {
            printf("test error: bad token %s\n", tok);
            exit(2);
        }
        *dot = '\0';
        t = _strtoui64(dot + 1, NULL, 10);
        if (tok[0] == 'd') {
            Down(sim, t, ScOf(tok + 1));
        } else {
            Up(sim, t, ScOf(tok + 1));
        }
        last = t;
    }
    AdvanceTo(sim, last + 5000);
}

// 1 つずつ押し離す打鍵（"K A"）。120 ms ごとに押し、60 ms 後に離す。
static void
PlaySeq(SIM* sim, const char* keys)
{
    char buf[128];
    char* ctx = NULL;
    ULONGLONG t = 0;
    strcpy_s(buf, sizeof(buf), keys);
    for (char* tok = strtok_s(buf, " ", &ctx); tok != NULL; tok = strtok_s(NULL, " ", &ctx)) {
        USHORT sc = ScOf(tok);
        Down(sim, t, sc);
        Up(sim, t + 60, sc);
        t += 120;
    }
    AdvanceTo(sim, t + 5000);
}

static void
Trace(const char* name, const char* timeline, const char* expected)
{
    SIM s;
    Begin(&s, "");
    Play(&s, timeline);
    Expect(&s, name, expected);
}

static void
TraceSeq(const char* name, const char* keys, const char* expected)
{
    SIM s;
    Begin(&s, "");
    PlaySeq(&s, keys);
    Expect(&s, name, expected);
}

// ------------------------------------------------------------------
// 押下式: NicolaCoreTest の全ケース
// ------------------------------------------------------------------

#define SC_A 0x1E
#define SC_B 0x30
#define SC_X 0x2D // 表に無いキー

static void
BuildNicola(ULONG flags, ULONG minOverlap)
{
    static const TKEY keys[] = {
        { SC_A, 0, 0 }, { SC_B, 0, 0 },
        { SC_THUMB_L, KBDLAYER_KANA_KEY_THUMB_LEFT, SC_THUMB_L },
        { SC_THUMB_R, KBDLAYER_KANA_KEY_THUMB_RIGHT, SC_THUMB_R },
    };
    static const TENTRY entries[] = {
        { 0, 0, { SC_A }, "C1E/0" }, { 0, 0, { SC_A, SC_THUMB_L }, "C1E/1" }, { 0, 0, { SC_A, SC_THUMB_R }, "C1E/2" },
        { 0, 0, { SC_B }, "C30/0" }, { 0, 0, { SC_B, SC_THUMB_L }, "C30/1" }, { 0, 0, { SC_B, SC_THUMB_R }, "C30/2" },
    };
    Build(KBDLAYER_KANA_MODE_PRESS, flags, 100, 100, minOverlap, 1, keys, 4, entries, 6);
}

static void LDown(SIM* s, ULONGLONG t) { Down(s, t, SC_THUMB_L); }
static void LUp(SIM* s, ULONGLONG t)   { Up(s, t, SC_THUMB_L); }
static void RDown(SIM* s, ULONGLONG t) { Down(s, t, SC_THUMB_R); }
static void RUp(SIM* s, ULONGLONG t)   { Up(s, t, SC_THUMB_R); }

static void
PressModeTests(void)
{
    SIM s;

    BuildNicola(0, 0);
    Begin(&s, " "); Down(&s, 0, SC_A); AdvanceTo(&s, 1000); Up(&s, 1200, SC_A);
    Expect(&s, "press 5.3 fig1: char ON -> timeout = single", "C1E/0");

    Begin(&s, " "); Down(&s, 0, SC_A); Up(&s, 30, SC_A); AdvanceTo(&s, 1000);
    Expect(&s, "press 5.3 fig2: char ON -> char OFF within term = single", "C1E/0");

    Begin(&s, " "); Down(&s, 0, SC_A); Down(&s, 30, SC_B); Up(&s, 40, SC_A); AdvanceTo(&s, 1000);
    Expect(&s, "press 5.3 fig3: char a ON -> char b ON = a single, b pending", "C1E/0 C30/0");

    Begin(&s, " "); LDown(&s, 0); Down(&s, 30, SC_A); AdvanceTo(&s, 1000); Up(&s, 1100, SC_A); LUp(&s, 1200);
    Expect(&s, "press 5.4.1 fig4: thumb ON -> char ON (prefix)", "C1E/1");

    Begin(&s, " "); Down(&s, 0, SC_A); RDown(&s, 40); AdvanceTo(&s, 1000); Up(&s, 1100, SC_A); RUp(&s, 1200);
    Expect(&s, "press 5.4.1 fig5: char ON -> thumb ON (postfix)", "C1E/2");

    Begin(&s, " "); Down(&s, 0, SC_A); RDown(&s, 20); Down(&s, 60, SC_B); AdvanceTo(&s, 1000);
    Expect(&s, "press 5.4.2 fig6: t1 <= t2 -> a+s, b single", "C1E/2 C30/0");

    Begin(&s, " "); Down(&s, 0, SC_A); RDown(&s, 40); Down(&s, 60, SC_B); AdvanceTo(&s, 1000);
    Expect(&s, "press 5.4.2 fig6: t1 > t2 -> a single, s+b", "C1E/0 C30/2");

    Begin(&s, " "); LDown(&s, 0); Down(&s, 40, SC_A); RDown(&s, 50); AdvanceTo(&s, 1000); LUp(&s, 1100);
    Expect(&s, "press 5.4.2: thumb a -> char -> thumb b, closer to b", "T+L C1E/2 T-L");

    Begin(&s, " "); LDown(&s, 0); Down(&s, 20, SC_A); RDown(&s, 60); AdvanceTo(&s, 1000);
    Expect(&s, "press 5.4.2: thumb a -> char -> thumb b, closer to a", "C1E/1 T+R");

    Begin(&s, " "); Down(&s, 0, SC_A); RDown(&s, 40); Up(&s, 50, SC_A); AdvanceTo(&s, 1000); RUp(&s, 1100);
    Expect(&s, "press 5.5.2 fig7: t1 > t2*n -> sequential", "C1E/0 T+R T-R");

    Begin(&s, " "); Down(&s, 0, SC_A); RDown(&s, 10); Up(&s, 100, SC_A); RUp(&s, 120);
    Expect(&s, "press 5.5.2 fig7: t1 <= t2*n -> simultaneous", "C1E/2");

    BuildNicola(0, 30);
    Begin(&s, " "); Down(&s, 0, SC_A); RDown(&s, 5); Up(&s, 20, SC_A); RUp(&s, 25);
    Expect(&s, "press 5.5.2: overlap < MinOverlapMs -> sequential", "C1E/0 T+R T-R");

    BuildNicola(0, 0);
    Begin(&s, " "); LDown(&s, 0); Down(&s, 60, SC_A); LUp(&s, 70); AdvanceTo(&s, 1000);
    Expect(&s, "press 5.5.2 mirrored: thumb -> char -> thumb OFF quickly = sequential", "T+L T-L C1E/0");

    Begin(&s, " "); LDown(&s, 0); LUp(&s, 50);
    Expect(&s, "press 5.5: thumb single tap", "T+L T-L");

    Begin(&s, " "); LDown(&s, 0); AdvanceTo(&s, 300); Down(&s, 300, SC_A); AdvanceTo(&s, 1000); LUp(&s, 1100);
    Expect(&s, "press thumb held past term (no continuous shift): tap, char single", "T+L C1E/0 T-L");

    Begin(&s, " "); LDown(&s, 0); AdvanceTo(&s, 200); LDown(&s, 250); LDown(&s, 280); LUp(&s, 300);
    Expect(&s, "press thumb tap key repeat while held", "T+L T+L T+L T-L");

    BuildNicola(KBDLAYER_KANA_FLAG_CONTINUOUS_SHIFT, 0);
    Begin(&s, " "); LDown(&s, 0); Down(&s, 300, SC_A); Up(&s, 350, SC_A); Down(&s, 400, SC_B); Up(&s, 450, SC_B); LUp(&s, 500);
    LDown(&s, 600); LUp(&s, 650);
    Expect(&s, "press 6.1 continuous shift", "C1E/1 C30/1 T+L T-L");

    BuildNicola(0, 0);
    Begin(&s, " "); Down(&s, 0, SC_A); Down(&s, 10, SC_X); Up(&s, 20, SC_X); Up(&s, 30, SC_A);
    Expect(&s, "press other key flushes pending first", "C1E/0 P P");

    Begin(&s, " "); Up(&s, 0, SC_A);
    Expect(&s, "press break of a key not owned passes through", "P");

    Begin(&s, " "); Down(&s, 0, SC_A); AdvanceTo(&s, 500); Down(&s, 500, SC_A); Down(&s, 530, SC_A); Up(&s, 560, SC_A);
    Expect(&s, "press ref 7: char key repeat repeats confirmed output", "C1E/0 C1E/0 C1E/0");

    Begin(&s, " "); RDown(&s, 0); Down(&s, 20, SC_A); ResetCore(&s);
    Expect(&s, "press reset flushes pending pair", "C1E/2");

    Begin(&s, " "); LDown(&s, 0); AdvanceTo(&s, 200); ResetCore(&s); LUp(&s, 300);
    Expect(&s, "press reset releases held tap key; later thumb break passes", "T+L T-L P");

    Begin(&s, " "); Down(&s, 0, SC_A); KeyEx(&s, 10, SC_B, FALSE, TRUE); AdvanceTo(&s, 1000);
    Expect(&s, "press bypassed table key acts like other key", "C1E/0 P");
}

// ------------------------------------------------------------------
// 離鍵式: 実物の DvorakJ で確かめた打鍵（docs/KANA-ENGINE.md）
// ------------------------------------------------------------------

static void
BuildShinGeta(ULONG flags)
{
    static const TKEY keys[] = { { 0x25, 0, 0 }, { 0x1E, 0, 0 }, { 0x20, 0, 0 }, { 0x24, 0, 0 } };
    static const TENTRY entries[] = {
        { 0, 0, { 0x25 }, "i" }, { 0, 0, { 0x1E }, "no" }, { 0, 0, { 0x20 }, "ka" }, { 0, 0, { 0x24 }, "u" },
        { 0, 0, { 0x25, 0x1E }, "ho" }, { 0, 0, { 0x25, 0x20 }, "re" }, { 0, 0, { 0x20, 0x24 }, "a" },
    };
    Build(KBDLAYER_KANA_MODE_RELEASE, flags, 40, 100, 0, 1, keys, 4, entries, 7);
}

static void
BuildNaginata(ULONG ratio)
{
    static const TKEY keys[] = {
        { 0x21, KBDLAYER_KANA_KEY_RELEASE, 0 }, { 0x23, KBDLAYER_KANA_KEY_RELEASE, 0 }, { 0x24, KBDLAYER_KANA_KEY_RELEASE, 0 },
        { 0x25, KBDLAYER_KANA_KEY_RELEASE, 0 }, { 0x27, KBDLAYER_KANA_KEY_RELEASE, 0 }, { 0x2A, KBDLAYER_KANA_KEY_RELEASE, 0 },
    };
    static const TENTRY entries[] = {
        { 0, 0, { 0x24 }, "a" }, { 0, 0, { 0x21 }, "ka" }, { 0, 0, { 0x23 }, "ku" }, { 0, 0, { 0x25 }, "i" },
        { 0, 0, { 0x21, 0x23 }, "gu" }, { 0, 0, { 0x21, 0x27 }, "du" }, { 0, 0, { 0x21, 0x24 }, "ga" },
        { 0, 0, { 0x2A, 0x24 }, "no" }, { 0, 0, { 0x2A, 0x25 }, "mo" },
    };
    Build(KBDLAYER_KANA_MODE_RELEASE, 0, 40, ratio, 0, 1, keys, 6, entries, 9);
}

static void
BuildAzik(void)
{
    static const TKEY keys[] = {
        { 0x25, 0, 0 }, { 0x1E, 0, 0 }, { 0x2C, 0, 0 }, { 0x15, 0, 0 }, { 0x10, 0, 0 }, { 0x02, 0, 0 },
    };
    static const TENTRY entries[] = {
        { 0, 0, { 0x1E }, "a" }, { 0, 0, { 0x02 }, "1" }, { 0, 1, { 0x25 }, NULL },
        { 1, 0, { 0x1E }, "ka" }, { 1, 0, { 0x2C }, "kann" }, { 1, 0, { 0x10 }, "kai" }, { 1, 0, { 0x25 }, "kinn" },
        { 1, 2, { 0x15 }, NULL }, { 2, 0, { 0x1E }, "kya" },
    };
    Build(KBDLAYER_KANA_MODE_RELEASE, 0, 40, 100, 0, 3, keys, 6, entries, 9);
}

static void
ReleaseModeTraces(void)
{
    BuildShinGeta(0);
    Trace("shingeta: 2 keys in the window make a chord", "dK.0 dA.20 uK.80 uA.100", "ho");
    Trace("shingeta: press order does not matter", "dA.0 dK.20 uA.80 uK.100", "ho");
    Trace("shingeta: no chord -> drop the last pressed key", "dK.0 dJ.20 uK.80 uJ.100", "iu");
    Trace("shingeta: release is not looked at", "dK.0 uK.30 dA.35 uA.70", "ho");
    Trace("shingeta: a key after the window is a new stroke", "dK.0 dA.200 uA.260 uK.300", "ino");
    Trace("shingeta: K+D", "dK.0 dD.15 uK.40 uD.50 dA.300 uA.330", "reno");
    Trace("shingeta: held key does not shift", "dJ.0 dA.80 uJ.150 uA.170", "uno");
    Trace("shingeta (not like DvorakJ): K held, A at 60", "dK.0 dA.60 uK.80 uA.100", "ino");
    Trace("shingeta (not like DvorakJ): K held, A at 80", "dK.0 dA.80 uK.150 uA.170", "ino");
    Trace("shingeta (not like DvorakJ): D held, A at 80", "dD.0 dA.80 uD.150 uA.170", "kano");

    BuildShinGeta(KBDLAYER_KANA_FLAG_ALL_RELEASE_KEYS);
    Trace("shingeta all release keys: overlap makes a chord", "dK.0 dA.60 uK.80 uA.100", "ho");
    Trace("shingeta all release keys: no overlap", "dK.0 uK.50 dA.150 uA.200", "ino");

    BuildNaginata(100);
    Trace("naginata: single key on release", "dJ.0 uJ.40", "a");
    Trace("naginata: overlap makes a chord", "dF.0 dH.30 uF.80 uH.120", "gu");
    Trace("naginata: press order does not matter", "dH.0 dF.30 uH.100 uF.120", "gu");
    Trace("naginata: ratio 100, small overlap", "dF.0 dJ.60 uF.80 uJ.140", "ga");
    Trace("naginata: continuous shift", "dF.0 dH.50 uH.100 d;.200 u;.250 uF.400", "gudu");
    Trace("naginata: no overlap", "dF.0 uF.50 dH.150 uH.200", "kaku");
    Trace("naginata: center shift", "dShift.0 dJ.30 uJ.70 uShift.100 dShift.220 dK.250 uK.290 uShift.320", "nomo");
    Trace("naginata (not like DvorakJ): next key 10 ms after", "dF.0 uF.50 dH.60 uH.100", "kaku");
    Trace("naginata (not like DvorakJ): shift held, 2nd key", "dShift.0 dJ.30 uJ.70 dK.120 uK.160 uShift.200", "nomo");
    Trace("naginata (not like DvorakJ): shift held, 2nd key later", "dShift.0 dJ.30 uJ.70 dK.300 uK.340 uShift.500", "nomo");

    BuildNaginata(50);
    Trace("naginata ratio 50: pressed before the basic time", "dF.0 dH.30 uF.100 uH.160", "gu");
    Trace("naginata ratio 50: deferred, then chord", "dF.0 dH.70 uF.100 uH.160", "gu");
    Trace("naginata ratio 50: deferred, then chord (long)", "dF.0 dH.70 uF.100 uH.300", "gu");
    Trace("naginata ratio 50: deferred key is dropped", "dF.0 dH.70 uF.100 uH.120", "ku");

    BuildAzik();
    TraceSeq("azik: prefix", "K A", "ka");
    TraceSeq("azik: after prefix", "K Z", "kann");
    TraceSeq("azik: 2-step prefix", "K Y A", "kya");
    TraceSeq("azik: undefined key after prefix", "K 1", "1");
    TraceSeq("azik: undefined key after 2-step prefix", "K Y 1", "1");
    TraceSeq("azik: K K", "K K", "kinn");
    Trace("azik: overlapping keys are still sequential", "dK.0 dA.20 uK.40 uA.60", "ka");
}

// ------------------------------------------------------------------
// 離鍵式: そのほか
// ------------------------------------------------------------------

static void
BuildTriple(void)
{
    // A・B・C（離鍵キーでない）と、J・K・L（離鍵キー）の 3 キーの組。
    static const TKEY keys[] = {
        { 0x1E, 0, 0 }, { 0x30, 0, 0 }, { 0x2E, 0, 0 },
        { 0x24, KBDLAYER_KANA_KEY_RELEASE, 0 }, { 0x25, KBDLAYER_KANA_KEY_RELEASE, 0 }, { 0x26, KBDLAYER_KANA_KEY_RELEASE, 0 },
    };
    static const TENTRY entries[] = {
        { 0, 0, { 0x1E }, "a" }, { 0, 0, { 0x30 }, "b" }, { 0, 0, { 0x2E }, "c" },
        { 0, 0, { 0x1E, 0x30 }, "AB" }, { 0, 0, { 0x1E, 0x30, 0x2E }, "ABC" },
        { 0, 0, { 0x24 }, "j" }, { 0, 0, { 0x25 }, "k" }, { 0, 0, { 0x26 }, "l" },
        { 0, 0, { 0x24, 0x25, 0x26 }, "JKL" },
    };
    Build(KBDLAYER_KANA_MODE_RELEASE, 0, 40, 100, 0, 1, keys, 6, entries, 9);
}

static void
ReleaseModeOther(void)
{
    SIM s;

    BuildTriple();
    Trace("triple: 3 keys in the window", "dA.0 dB.10 dC.20 uA.60 uB.70 uC.80", "ABC");
    Trace("triple: reverse order", "dC.0 dB.10 dA.20 uA.60 uB.70 uC.80", "ABC");
    Trace("triple: 2 keys wait for the window", "dA.0 dB.10 uA.60 uB.70", "AB");
    // A と C の組は無い: A だけで引き、C は窓に戻って残りの時間（C を渡した 10 から 40）を待つ。
    Begin(&s, ""); Down(&s, 0, 0x1E); Down(&s, 10, 0x2E); AdvanceTo(&s, 40);
    Expect(&s, "triple: dropped key waits for the rest of its window (before)", "a");
    AdvanceTo(&s, 49);
    Expect(&s, "triple: dropped key waits for the rest of its window (49)", "a");
    AdvanceTo(&s, 50);
    Expect(&s, "triple: dropped key waits for the rest of its window (50)", "ac");
    Trace("triple: release keys, 3 overlap", "dJ.0 dK.10 dL.20 uJ.100 uK.110 uL.120", "JKL");
    Trace("triple: release keys, J alone first", "dJ.0 uJ.40 dK.100 dL.110 uK.200 uL.210", "jkl");

    // 表に無いキーが割り込んだら、窓を先に引く。前置キーの続きも打ち切る。
    Begin(&s, " "); Down(&s, 0, 0x1E); Down(&s, 10, 0x1C); Up(&s, 20, 0x1C); Up(&s, 30, 0x1E); AdvanceTo(&s, 1000);
    Expect(&s, "other key flushes the window first", "a P P");

    BuildAzik();
    Begin(&s, ""); Down(&s, 0, 0x25); Up(&s, 30, 0x25); Down(&s, 100, 0x1C); Up(&s, 130, 0x1C);
    Down(&s, 200, 0x1E); Up(&s, 230, 0x1E); AdvanceTo(&s, 1000);
    Expect(&s, "other key cancels the prefix", "PPa");

    BuildNaginata(100);
    // 押したままの離鍵キーのキーリピート（1000 ms を過ぎたら、一覧のキーを渡し直す）
    Begin(&s, ""); Down(&s, 0, 0x24); Down(&s, 500, 0x24); Down(&s, 1100, 0x24); Down(&s, 1130, 0x24); Up(&s, 1150, 0x24);
    AdvanceTo(&s, 5000);
    Expect(&s, "release key repeat after the delay", "aa");

    // 修飾キーの押下中（迂回）に離した、押下を飲み込んだキーは、エンジンで受ける。
    Begin(&s, " "); Down(&s, 0, 0x24); KeyEx(&s, 50, 0x24, TRUE, TRUE); AdvanceTo(&s, 1000);
    Down(&s, 2000, 0x24); Up(&s, 2040, 0x24); AdvanceTo(&s, 5000);
    Expect(&s, "owned key released while bypassed", "a a");

    // リセット: 窓のキーを引き、押している離鍵キーは捨てる。後の解放は流す。
    BuildShinGeta(0);
    Begin(&s, " "); Down(&s, 0, 0x25); ResetCore(&s); Up(&s, 50, 0x25);
    Expect(&s, "reset flushes the window", "i P");
    BuildNaginata(100);
    Begin(&s, " "); Down(&s, 0, 0x21); ResetCore(&s); Up(&s, 50, 0x21);
    Expect(&s, "reset drops held release keys", "P");
}

// ------------------------------------------------------------------
// 旧形式の NICOLA からの変換（ドライバの読み込み時の移行と KeymapTool の --set-nicola）
// ------------------------------------------------------------------

#define SC_C 0x2E

static void
SetPlane(KBDLAYER_NICOLA_OUTPUT* o, USHORT sc)
{
    o->StepCount = 2;
    o->Steps[0].ScanCode = sc;
    o->Steps[0].IsBreak = 0;
    o->Steps[1].ScanCode = sc;
    o->Steps[1].IsBreak = 1;
}

// 変換した表を g_built に入れ、項目の名前を最初のステップのスキャンコード（16 進）にする。
static BOOLEAN
LoadConverted(const UCHAR* blob, ULONG length)
{
    static char names[KBDLAYER_NICOLA_MAX_KEYS * KBDLAYER_NICOLA_PLANE_COUNT][8];
    const KBDLAYER_KANA_HEADER* h = (const KBDLAYER_KANA_HEADER*)blob;
    const KBDLAYER_KANA_ENTRY* entries;
    const KBDLAYER_MACRO_STEP* steps;

    if (!KanaCoreValidate(blob, length)) {
        return FALSE;
    }
    memset(&g_built, 0, sizeof(g_built));
    memcpy(g_built.Blob, blob, length);
    g_built.Length = length;
    KanaCoreBind(g_built.Blob, &g_built.Table);
    entries = g_built.Table.Entries;
    steps = g_built.Table.Steps;
    for (ULONG i = 0; i < h->EntryCount && i < KBDLAYER_NICOLA_MAX_KEYS * KBDLAYER_NICOLA_PLANE_COUNT; i++) {
        if (entries[i].StepCount == 0) {
            strcpy_s(names[i], sizeof(names[i]), "-");
        } else {
            sprintf_s(names[i], sizeof(names[i]), "%02X", steps[entries[i].StepIndex].ScanCode);
        }
        g_built.Names[i] = names[i];
    }
    return TRUE;
}

static void
FromNicolaTests(void)
{
    static UCHAR oldBlob[KBDLAYER_MAX_NICOLA_BLOB_BYTES];
    static UCHAR newBlob[KANA_CORE_MAX_FROM_NICOLA_BYTES];
    KBDLAYER_NICOLA_HEADER* h = (KBDLAYER_NICOLA_HEADER*)oldBlob;
    KBDLAYER_NICOLA_KEY_ENTRY* e = (KBDLAYER_NICOLA_KEY_ENTRY*)(h + 1);
    const KBDLAYER_KANA_HEADER* k = (const KBDLAYER_KANA_HEADER*)newBlob;
    ULONG oldLength = sizeof(KBDLAYER_NICOLA_HEADER) + 3 * sizeof(KBDLAYER_NICOLA_KEY_ENTRY);
    ULONG needed = 0;
    ULONG written = 0;
    SIM s;

    memset(oldBlob, 0, sizeof(oldBlob));
    h->Version = KBDLAYER_NICOLA_VERSION;
    h->Enabled = 1;
    h->Layer = 2;
    h->ThumbLeftScanCode = SC_THUMB_L;
    h->ThumbRightScanCode = SC_THUMB_R;
    h->ThumbLeftTapKey = SC_THUMB_L;
    h->ThumbRightTapKey = SC_THUMB_R;
    h->OnEnterKey = 0x70;
    h->OnExitKey = 0x71;
    h->SimulTermMs = 0;
    h->OverlapRatioPercent = 0;
    h->MinOverlapMs = 0;
    h->Flags = KBDLAYER_NICOLA_FLAG_CONTINUOUS_SHIFT;
    h->KeyCount = 3;
    // B（0x30）を先に置き、スキャンコードの順でなくても並べ替えられることを見る。
    e[0].SourceScanCode = SC_B;
    SetPlane(&e[0].Planes[KBDLAYER_NICOLA_PLANE_NONE], 0x13);
    SetPlane(&e[0].Planes[KBDLAYER_NICOLA_PLANE_THUMB_LEFT], 0x14); // 右の面は空
    e[1].SourceScanCode = SC_A;
    SetPlane(&e[1].Planes[KBDLAYER_NICOLA_PLANE_NONE], 0x10);
    SetPlane(&e[1].Planes[KBDLAYER_NICOLA_PLANE_THUMB_LEFT], 0x11);
    SetPlane(&e[1].Planes[KBDLAYER_NICOLA_PLANE_THUMB_RIGHT], 0x12);
    // 旧形式は ScanCode 0 のステップを飛ばし、IsBreak は 0 以外を解放としていた。
    e[1].Planes[KBDLAYER_NICOLA_PLANE_THUMB_RIGHT].StepCount = 3;
    e[1].Planes[KBDLAYER_NICOLA_PLANE_THUMB_RIGHT].Steps[2] = e[1].Planes[KBDLAYER_NICOLA_PLANE_THUMB_RIGHT].Steps[1];
    e[1].Planes[KBDLAYER_NICOLA_PLANE_THUMB_RIGHT].Steps[1].ScanCode = 0;
    e[1].Planes[KBDLAYER_NICOLA_PLANE_THUMB_RIGHT].Steps[2].IsBreak = 5;
    e[2].SourceScanCode = SC_C; // どの面も空

    Check("from nicola: size query", KanaCoreFromNicola(oldBlob, oldLength, NULL, 0, &needed) && needed > 0);
    Check("from nicola: too small output", !KanaCoreFromNicola(oldBlob, oldLength, newBlob, needed - 1, &written));
    Check("from nicola: converts", KanaCoreFromNicola(oldBlob, oldLength, newBlob, sizeof(newBlob), &written) &&
                                   written == needed);
    Check("from nicola: header",
          k->Mode == KBDLAYER_KANA_MODE_PRESS && k->Layer == 2 && k->Enabled == 1 &&
          k->Flags == KBDLAYER_KANA_FLAG_CONTINUOUS_SHIFT && k->OnEnterKey == 0x70 && k->OnExitKey == 0x71 &&
          k->TermMs == 0 && k->RatioPercent == 0 && k->StateCount == 1);
    // A: 3 面、B: 単独と左、右は「何も出さない」、C: 項目なし
    Check("from nicola: counts", k->KeyCount == 5 && k->EntryCount == 6 && k->StepCount == 10);
    Check("from nicola: loads", LoadConverted(newBlob, written));
    {
        UCHAR a = KanaCoreFindKey(&g_built.Table, SC_A);
        UCHAR l = KanaCoreFindKey(&g_built.Table, SC_THUMB_L);
        const KBDLAYER_KANA_KEY* keys = g_built.Table.Keys;
        Check("from nicola: thumb keys and taps",
              (keys[l].Flags & KBDLAYER_KANA_KEY_THUMB_LEFT) && keys[l].TapScanCode == SC_THUMB_L &&
              keys[a].MaxChord == 2 && keys[KanaCoreFindKey(&g_built.Table, SC_C)].MaxChord == 1);
    }

    Begin(&s, " "); Down(&s, 0, SC_A); Up(&s, 30, SC_A); AdvanceTo(&s, 1000);
    Expect(&s, "from nicola: A single", "10");
    Begin(&s, " "); LDown(&s, 0); Down(&s, 30, SC_A); Up(&s, 80, SC_A); LUp(&s, 90);
    Expect(&s, "from nicola: A + left", "11");
    Begin(&s, " "); Down(&s, 0, SC_A); RDown(&s, 20); Up(&s, 80, SC_A); RUp(&s, 90);
    Expect(&s, "from nicola: A + right", "12");
    Begin(&s, " "); Down(&s, 0, SC_B); RDown(&s, 20); Up(&s, 80, SC_B); RUp(&s, 90);
    Expect(&s, "from nicola: B + right (empty plane) outputs nothing, not B single", "");
    Begin(&s, " "); Down(&s, 0, SC_C); Up(&s, 30, SC_C); AdvanceTo(&s, 1000);
    Expect(&s, "from nicola: C (no output) is swallowed", "");
    {
        UCHAR a = KanaCoreFindKey(&g_built.Table, SC_A);
        UCHAR r = KanaCoreFindKey(&g_built.Table, SC_THUMB_R);
        UCHAR chord[3] = { a < r ? a : r, a < r ? r : a, KBDLAYER_KANA_NO_KEY };
        const KBDLAYER_KANA_ENTRY* found = NULL;
        for (ULONG i = 0; i < k->EntryCount; i++) {
            if (memcmp(g_built.Table.Entries[i].Keys, chord, 3) == 0) {
                found = &g_built.Table.Entries[i];
            }
        }
        Check("from nicola: zero step dropped, IsBreak normalized",
              found != NULL && found->StepCount == 2 &&
              g_built.Table.Steps[found->StepIndex + 1].ScanCode == 0x12 &&
              g_built.Table.Steps[found->StepIndex + 1].IsBreak == 1);
    }

    h->ThumbRightScanCode = SC_THUMB_L;
    Check("from nicola: rejects same thumbs", !KanaCoreFromNicola(oldBlob, oldLength, NULL, 0, &needed));
    h->ThumbRightScanCode = SC_THUMB_R;
    Check("from nicola: rejects bad length", !KanaCoreFromNicola(oldBlob, oldLength - 1, NULL, 0, &needed));
    h->Version = 2;
    Check("from nicola: rejects version", !KanaCoreFromNicola(oldBlob, oldLength, NULL, 0, &needed));
    h->Version = KBDLAYER_NICOLA_VERSION;

    // 上限いっぱい（64 キー × 3 面 × 12 ステップ）でも、KANA_CORE_MAX_FROM_NICOLA_BYTES に収まる。
    h->KeyCount = KBDLAYER_NICOLA_MAX_KEYS;
    for (ULONG i = 0; i < KBDLAYER_NICOLA_MAX_KEYS; i++) {
        e[i].SourceScanCode = (USHORT)(0x100 + i);
        for (ULONG p = 0; p < KBDLAYER_NICOLA_PLANE_COUNT; p++) {
            e[i].Planes[p].StepCount = KBDLAYER_NICOLA_MAX_STEPS;
            for (ULONG t = 0; t < KBDLAYER_NICOLA_MAX_STEPS; t++) {
                e[i].Planes[p].Steps[t].ScanCode = 0x1E;
                e[i].Planes[p].Steps[t].IsBreak = (UCHAR)(t & 1);
            }
        }
    }
    oldLength = sizeof(KBDLAYER_NICOLA_HEADER) + KBDLAYER_NICOLA_MAX_KEYS * sizeof(KBDLAYER_NICOLA_KEY_ENTRY);
    Check("from nicola: largest table fits",
          KanaCoreFromNicola(oldBlob, oldLength, newBlob, sizeof(newBlob), &written) &&
          written == KANA_CORE_MAX_FROM_NICOLA_BYTES);
}

// ------------------------------------------------------------------
// 押下を飲み込んだキーの列挙（ドライバが Reset の前に、解放を捨てる記録へ移す）
// ------------------------------------------------------------------

static void
OwnedTests(void)
{
    SIM s;
    ULONG cursor;
    USHORT sc;
    USHORT found[8];
    ULONG n;

#define COLLECT() do { cursor = 0; n = 0; \
        while (n < 8 && KanaCoreNextOwned(&s.State, &cursor, &sc)) { found[n++] = sc; } } while (0)

    BuildNicola(0, 0);
    Begin(&s, " "); LDown(&s, 0); Down(&s, 20, SC_A);
    COLLECT();
    Check("owned: press mode lists thumb and char", n == 2 && found[0] == SC_A && found[1] == SC_THUMB_L);
    Up(&s, 60, SC_A);
    COLLECT();
    Check("owned: press mode drops released key", n == 1 && found[0] == SC_THUMB_L);

    BuildNaginata(100);
    Begin(&s, " "); Down(&s, 0, 0x21); Down(&s, 10, 0x23);
    COLLECT();
    Check("owned: release mode lists held keys", n == 2 && found[0] == 0x21 && found[1] == 0x23);
    Begin(&s, " ");
    COLLECT();
    Check("owned: none after init", n == 0);

    // E0 付きのキー（右 Alt の位置の変換キーなど）も、プレフィックスつきで返す。
    {
        static const TKEY keys[] = {
            { SC_A, 0, 0 }, { 0x7B, KBDLAYER_KANA_KEY_THUMB_LEFT, 0 }, { 0xE038, KBDLAYER_KANA_KEY_THUMB_RIGHT, 0 },
        };
        static const TENTRY entries[] = { { 0, 0, { SC_A }, "a" }, { 0, 0, { SC_A, 0xE038 }, "A" } };
        Build(KBDLAYER_KANA_MODE_PRESS, 0, 100, 100, 0, 1, keys, 3, entries, 2);
    }
    Begin(&s, " "); Down(&s, 0, 0xE038);
    COLLECT();
    Check("owned: E0 prefix is kept", n == 1 && found[0] == 0xE038);
#undef COLLECT
}

// ------------------------------------------------------------------
// ブロブの検証
// ------------------------------------------------------------------

static void
ValidationTests(void)
{
    static UCHAR copy[KBDLAYER_MAX_KANA_BLOB_BYTES];
    KBDLAYER_KANA_HEADER* h = (KBDLAYER_KANA_HEADER*)copy;
    KBDLAYER_KANA_KEY* keys = NULL;
    KBDLAYER_KANA_ENTRY* entries = NULL;
    ULONG len = 0;

#define RESET_COPY() do { memcpy(copy, g_built.Blob, g_built.Length); len = g_built.Length; \
        keys = (KBDLAYER_KANA_KEY*)(h + 1); entries = (KBDLAYER_KANA_ENTRY*)(keys + h->KeyCount); } while (0)

    BuildAzik();
    RESET_COPY();
    Check("validate: built table is accepted", KanaCoreValidate(copy, len));
    Check("validate: short length", !KanaCoreValidate(copy, len - 1));
    Check("validate: header only", !KanaCoreValidate(copy, sizeof(KBDLAYER_KANA_HEADER)));
    RESET_COPY(); h->Version = 2;
    Check("validate: version", !KanaCoreValidate(copy, len));
    RESET_COPY(); h->Layer = KBDLAYER_MAX_LAYERS;
    Check("validate: layer", !KanaCoreValidate(copy, len));
    RESET_COPY(); h->RatioPercent = 101;
    Check("validate: release ratio over 100", !KanaCoreValidate(copy, len));
    RESET_COPY(); h->Flags = KBDLAYER_KANA_FLAG_CONTINUOUS_SHIFT;
    Check("validate: press-only flag in release mode", !KanaCoreValidate(copy, len));
    RESET_COPY(); h->StateCount = 2;
    Check("validate: state out of range", !KanaCoreValidate(copy, len));
    RESET_COPY(); keys[1].ScanCode = keys[0].ScanCode;
    Check("validate: keys not ascending", !KanaCoreValidate(copy, len));
    RESET_COPY(); keys[0].MaxChord = 2;
    Check("validate: MaxChord mismatch", !KanaCoreValidate(copy, len));
    RESET_COPY(); keys[0].Flags = KBDLAYER_KANA_KEY_THUMB_LEFT;
    Check("validate: thumb key in release mode", !KanaCoreValidate(copy, len));
    RESET_COPY(); entries[0].Keys[1] = entries[0].Keys[0];
    Check("validate: duplicate key in a chord", !KanaCoreValidate(copy, len));
    RESET_COPY(); entries[0].Keys[0] = (UCHAR)h->KeyCount;
    Check("validate: key index out of range", !KanaCoreValidate(copy, len));
    RESET_COPY(); entries[1] = entries[0];
    Check("validate: entries not ascending", !KanaCoreValidate(copy, len));
    RESET_COPY(); entries[0].StepIndex = (USHORT)h->StepCount;
    Check("validate: step range", !KanaCoreValidate(copy, len));
    RESET_COPY(); entries[0].StepCount = 0; entries[0].NextState = 0;
    Check("validate: entry that outputs nothing is accepted", KanaCoreValidate(copy, len));

    BuildNicola(0, 0);
    RESET_COPY();
    Check("validate: press table is accepted", KanaCoreValidate(copy, len));
    RESET_COPY(); keys[0].Flags = KBDLAYER_KANA_KEY_RELEASE;
    Check("validate: release key in press mode", !KanaCoreValidate(copy, len));
    RESET_COPY(); keys[0].TapScanCode = 0x1E;
    Check("validate: tap key on a non-thumb key", !KanaCoreValidate(copy, len));
#undef RESET_COPY
}

int
main(void)
{
    PressModeTests();
    ReleaseModeTraces();
    ReleaseModeOther();
    FromNicolaTests();
    OwnedTests();
    ValidationTests();
    printf("\n%d passed, %d failed\n", g_passed, g_failed);
    return g_failed == 0 ? 0 : 1;
}
