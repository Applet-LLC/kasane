// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  PriorityCoreTest.c

  kbdlayer/PriorityCore.h（優先キーボードの判定）のユーザーモードテスト。
  Priority.c の PriorityEvaluateLocked と同じ3段階（全台の順位 → 同じ機器でまとめて集計 → 全台の抑止）を、
  デバイスの表で再現して確かめる。キーイベントの扱い（PriorityFilterEvent）も確かめる。
*/

#include <windows.h>
#include <stdio.h>
#include <string.h>
#include "..\kbdlayer\PriorityCore.h"

static int g_failures = 0;

#define CHECK(cond, msg) \
    do { if (!(cond)) { printf("FAIL: %s (line %d)\n", msg, __LINE__); g_failures++; } } while (0)

#define MAX_DEVICES 8

// Priority.c の PriorityEvaluateLocked と同じ手順で、各デバイスの抑止を決める。
static void Recompute(const KBDLAYER_PRIORITY_POLICY* policy, const PRIORITY_DEVICE_DESC* devices, int count,
                      BOOLEAN* suppressed)
{
    PRIORITY_SUMMARY summary;
    ULONG ownRanks[MAX_DEVICES];
    ULONG groupRanks[MAX_DEVICES];
    BOOLEAN groupInput[MAX_DEVICES];

    PrioritySummaryInit(&summary);
    for (int i = 0; i < count; i++) {
        ownRanks[i] = PriorityRankOf(policy, &devices[i]);
    }
    for (int i = 0; i < count; i++) {
        PRIORITY_DEVICE_DESC d = devices[i];
        groupRanks[i] = ownRanks[i];
        groupInput[i] = d.HasInput;
        for (int j = 0; j < count; j++) {
            if (j != i) {
                PriorityMergeGroup(&devices[i], &devices[j], ownRanks[j], &groupRanks[i], &groupInput[i]);
            }
        }
        d.HasInput = groupInput[i];
        PrioritySummaryAdd(&summary, &d, groupRanks[i]);
    }
    for (int i = 0; i < count; i++) {
        PRIORITY_DEVICE_DESC d = devices[i];
        d.HasInput = groupInput[i];
        suppressed[i] = PriorityShouldSuppress(policy, &d, groupRanks[i], &summary);
    }
}

static void InitPolicy(KBDLAYER_PRIORITY_POLICY* policy, ULONG mode)
{
    memset(policy, 0, sizeof(*policy));
    policy->Version = KBDLAYER_PRIORITY_POLICY_VERSION;
    policy->Enabled = 1;
    policy->Mode = mode;
}

static void AddEntry(KBDLAYER_PRIORITY_POLICY* policy, ULONG match, const WCHAR* id)
{
    KBDLAYER_PRIORITY_ENTRY* e = &policy->Entries[policy->EntryCount++];
    e->Match = match;
    wcscpy_s(e->Id, KBDLAYER_PRIORITY_ID_CHARS, id);
}

static PRIORITY_DEVICE_DESC Dev(const WCHAR* instanceId, const WCHAR* hardwareId, BOOLEAN internal, BOOLEAN hasInput)
{
    PRIORITY_DEVICE_DESC d;
    d.InstanceId = instanceId;
    d.HardwareId = hardwareId;
    d.IsInternal = internal;
    d.IsVirtual = PriorityIsVirtualInstanceId(instanceId);
    d.HasInput = hasInput;
    d.ContainerId = NULL;
    return d;
}

static const GUID g_ContainerX = { 0x11111111, 0x2222, 0x3333, { 1, 2, 3, 4, 5, 6, 7, 8 } };
static const GUID g_ContainerY = { 0x11111111, 0x2222, 0x3333, { 1, 2, 3, 4, 5, 6, 7, 9 } };

static PRIORITY_DEVICE_DESC DevIn(const WCHAR* instanceId, const WCHAR* hardwareId, BOOLEAN hasInput,
                                  const GUID* container)
{
    PRIORITY_DEVICE_DESC d = Dev(instanceId, hardwareId, FALSE, hasInput);
    d.ContainerId = container;
    return d;
}

// 内蔵（PS/2）・外付けA・外付けB（Aと同じ型番の2台目）・外付けC（別の型番）
#define ID_INTERNAL L"ACPI\\MSF0001\\4&2E0E4A7A&0"
#define HW_INTERNAL L"ACPI\\VEN_MSF&DEV_0001"
#define ID_A1 L"HID\\VID_046D&PID_C31C&MI_00\\7&1A2B3C4D&0&0000"
#define ID_A2 L"HID\\VID_046D&PID_C31C&MI_00\\7&5E6F7A8B&0&0000"
#define HW_A  L"HID\\VID_046D&PID_C31C&REV_6400&MI_00"
#define ID_C  L"HID\\VID_04FE&PID_0021&MI_00\\8&11223344&0&0000"
#define HW_C  L"HID\\VID_04FE&PID_0021&REV_0111&MI_00"
#define ID_RDP L"ROOT\\RDP_KBD\\0000"
#define HW_RDP L"ROOT\\RDP_KBD"

static void TestIdHelpers(void)
{
    WCHAR entry[KBDLAYER_PRIORITY_ID_CHARS] = L"hid\\vid_046d&pid_c31c&mi_00\\7&1a2b3c4d&0&0000";

    CHECK(PriorityIdEquals(entry, ID_A1), "大文字・小文字を区別しない");
    CHECK(!PriorityIdEquals(entry, ID_A2), "インスタンスが違えば一致しない");
    CHECK(!PriorityIdEquals(entry, ID_A1 L"X"), "デバイス側が長ければ一致しない");
    CHECK(!PriorityIdEquals(entry, L"HID\\VID_046D"), "デバイス側が短ければ一致しない");
    CHECK(!PriorityIdEquals(entry, L""), "空のデバイスIDには一致しない");
    {
        WCHAR empty[KBDLAYER_PRIORITY_ID_CHARS] = L"";
        CHECK(!PriorityIdEquals(empty, L""), "空のエントリは、空のIDにも一致しない");
    }

    CHECK(PriorityIsVirtualInstanceId(L"ROOT\\RDP_KBD\\0000"), "ROOT\\ は仮想");
    CHECK(PriorityIsVirtualInstanceId(L"root\\kbd\\0000"), "root\\ も仮想（大文字・小文字を区別しない）");
    CHECK(!PriorityIsVirtualInstanceId(ID_A1), "HID\\ は仮想ではない");
    CHECK(!PriorityIsVirtualInstanceId(L"ROO"), "途中で終わる文字列は仮想ではない");
    CHECK(!PriorityIsVirtualInstanceId(L""), "空は仮想ではない");
    CHECK(PriorityIsAcpiHardwareId(HW_INTERNAL), "ACPI\\ は PS/2");
    CHECK(!PriorityIsAcpiHardwareId(HW_A), "HID\\ は PS/2 ではない");
}

static void TestValidate(void)
{
    KBDLAYER_PRIORITY_POLICY p;

    InitPolicy(&p, KBDLAYER_PRIORITY_MODE_PRIORITY);
    AddEntry(&p, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_A1);
    CHECK(PriorityValidatePolicy(&p), "正しいポリシー");

    p.Version = 2;
    CHECK(!PriorityValidatePolicy(&p), "Version が違えば不可");
    p.Version = KBDLAYER_PRIORITY_POLICY_VERSION;

    p.Enabled = 2;
    CHECK(!PriorityValidatePolicy(&p), "Enabled は 0/1");
    p.Enabled = 1;

    p.Mode = 4;
    CHECK(!PriorityValidatePolicy(&p), "知らない Mode は不可");
    p.Mode = KBDLAYER_PRIORITY_MODE_NONE;
    CHECK(!PriorityValidatePolicy(&p), "Mode=NONE は有効にできない");
    p.Enabled = 0;
    CHECK(PriorityValidatePolicy(&p), "Mode=NONE でも無効なら可");
    p.Enabled = 1;
    p.Mode = KBDLAYER_PRIORITY_MODE_PRIORITY;

    p.Flags = 0x2;
    CHECK(!PriorityValidatePolicy(&p), "知らない Flags は不可");
    p.Flags = 0;

    p.Entries[0].Match = 2;
    CHECK(!PriorityValidatePolicy(&p), "知らない Match は不可");
    p.Entries[0].Match = KBDLAYER_PRIORITY_MATCH_INSTANCE;

    p.Entries[0].Id[0] = L'\0';
    CHECK(!PriorityValidatePolicy(&p), "空の Id は不可");
    for (int i = 0; i < KBDLAYER_PRIORITY_ID_CHARS; i++) {
        p.Entries[0].Id[i] = L'A';
    }
    CHECK(!PriorityValidatePolicy(&p), "NUL 終端していない Id は不可");
    wcscpy_s(p.Entries[0].Id, KBDLAYER_PRIORITY_ID_CHARS, ID_A1);

    p.EntryCount = KBDLAYER_PRIORITY_MAX_ENTRIES + 1;
    CHECK(!PriorityValidatePolicy(&p), "EntryCount の上限を超えたら不可");
    p.EntryCount = 0;
    CHECK(!PriorityValidatePolicy(&p), "PRIORITY はエントリが必要");
    p.Enabled = 0;
    CHECK(PriorityValidatePolicy(&p), "無効ならエントリが無くてもよい");

    InitPolicy(&p, KBDLAYER_PRIORITY_MODE_ALLOWLIST);
    CHECK(!PriorityValidatePolicy(&p), "ALLOWLIST はエントリか内蔵の許可が必要");
    p.Flags = KBDLAYER_PRIORITY_FLAG_ALLOW_INTERNAL;
    CHECK(PriorityValidatePolicy(&p), "ALLOWLIST は内蔵の許可だけでもよい");

    InitPolicy(&p, KBDLAYER_PRIORITY_MODE_INTERNAL);
    CHECK(PriorityValidatePolicy(&p), "INTERNAL はエントリ不要");
}

static void TestPriorityMode(void)
{
    KBDLAYER_PRIORITY_POLICY p;
    PRIORITY_DEVICE_DESC devs[4];
    BOOLEAN s[4];

    InitPolicy(&p, KBDLAYER_PRIORITY_MODE_PRIORITY);
    AddEntry(&p, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_A1); // 1番
    AddEntry(&p, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_C);  // 2番

    CHECK(PriorityRankOf(&p, &(PRIORITY_DEVICE_DESC){ ID_C, HW_C, FALSE, FALSE, FALSE }) == 1, "2番目のエントリは順位1");
    CHECK(PriorityRankOf(&p, &(PRIORITY_DEVICE_DESC){ ID_A2, HW_A, FALSE, FALSE, FALSE }) == KBDLAYER_PRIORITY_RANK_NONE,
          "同じ型番でも、インスタンス指定なら一致しない");

    // 1番・2番とも使用中: 1番だけ通す
    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(ID_A1, HW_A, FALSE, TRUE);
    devs[2] = Dev(ID_C, HW_C, FALSE, TRUE);
    Recompute(&p, devs, 3, s);
    CHECK(s[0] && !s[1] && s[2], "最上位の使用中だけを通し、下位とリスト外を捨てる");

    // 1番を抜いた: 2番へ繰り上がる
    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(ID_C, HW_C, FALSE, TRUE);
    Recompute(&p, devs, 2, s);
    CHECK(s[0] && !s[1], "1番が無ければ2番を通す");

    // 1番はつながっているが、まだ押していない: 2番が最上位
    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(ID_A1, HW_A, FALSE, FALSE);
    devs[2] = Dev(ID_C, HW_C, FALSE, TRUE);
    Recompute(&p, devs, 3, s);
    CHECK(s[0] && s[1] && !s[2], "使用中でない1番は数えない（1番自身も捨てる側になる）");

    // リストのキーボードが1台も使用中でない: 通常どおり
    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(ID_A1, HW_A, FALSE, FALSE);
    Recompute(&p, devs, 2, s);
    CHECK(!s[0] && !s[1], "リストのキーボードが使用中でなければ、何も捨てない");

    // 仮想は捨てない
    devs[0] = Dev(ID_A1, HW_A, FALSE, TRUE);
    devs[1] = Dev(ID_RDP, HW_RDP, TRUE, TRUE);
    Recompute(&p, devs, 2, s);
    CHECK(!s[0] && !s[1], "仮想のキーボードは捨てない");

    // 無効なら何もしない
    p.Enabled = 0;
    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(ID_A1, HW_A, FALSE, TRUE);
    Recompute(&p, devs, 2, s);
    CHECK(!s[0] && !s[1], "無効なら何も捨てない");

    // 型番の指定: 同じ型番の2台とも通す
    InitPolicy(&p, KBDLAYER_PRIORITY_MODE_PRIORITY);
    AddEntry(&p, KBDLAYER_PRIORITY_MATCH_MODEL, L"hid\\vid_046d&pid_c31c&rev_6400&mi_00");
    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(ID_A1, HW_A, FALSE, TRUE);
    devs[2] = Dev(ID_A2, HW_A, FALSE, FALSE);
    devs[3] = Dev(ID_C, HW_C, FALSE, TRUE);
    Recompute(&p, devs, 4, s);
    CHECK(s[0] && !s[1] && !s[2] && s[3], "型番の指定は、同じ型番の全部を通す（使用中でない2台目も）");

    // 同じキーボードが複数のエントリに一致: 最初のエントリの順位
    InitPolicy(&p, KBDLAYER_PRIORITY_MODE_PRIORITY);
    AddEntry(&p, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_C);
    AddEntry(&p, KBDLAYER_PRIORITY_MATCH_MODEL, HW_C);
    CHECK(PriorityRankOf(&p, &devs[3]) == 0, "複数のエントリに一致したら、最初のエントリの順位");
}

static void TestAllowlistMode(void)
{
    KBDLAYER_PRIORITY_POLICY p;
    PRIORITY_DEVICE_DESC devs[4];
    BOOLEAN s[4];

    InitPolicy(&p, KBDLAYER_PRIORITY_MODE_ALLOWLIST);
    AddEntry(&p, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_A1);

    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(ID_A1, HW_A, FALSE, FALSE);
    devs[2] = Dev(ID_C, HW_C, FALSE, FALSE);
    devs[3] = Dev(ID_RDP, HW_RDP, TRUE, TRUE);
    Recompute(&p, devs, 4, s);
    CHECK(s[0] && !s[1] && s[2] && !s[3], "リストにあるものだけ通す（使用中かどうかに依らない）。仮想は通す");

    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(ID_C, HW_C, FALSE, TRUE);
    Recompute(&p, devs, 2, s);
    CHECK(s[0] && s[1], "許可したキーボードが無くても、通常には戻らない");

    p.Flags = KBDLAYER_PRIORITY_FLAG_ALLOW_INTERNAL;
    Recompute(&p, devs, 2, s);
    CHECK(!s[0] && s[1], "内蔵の許可があれば、内蔵は通す");

    // 型番の指定
    InitPolicy(&p, KBDLAYER_PRIORITY_MODE_ALLOWLIST);
    AddEntry(&p, KBDLAYER_PRIORITY_MATCH_MODEL, HW_A);
    devs[0] = Dev(ID_A1, HW_A, FALSE, FALSE);
    devs[1] = Dev(ID_A2, HW_A, FALSE, FALSE);
    devs[2] = Dev(ID_C, HW_C, FALSE, FALSE);
    Recompute(&p, devs, 3, s);
    CHECK(!s[0] && !s[1] && s[2], "型番の指定は、同じ型番の全部を通す");

    // インスタンスIDが取れなかったキーボードは、どれにも一致しない（捨てる）
    devs[0] = Dev(L"", HW_C, FALSE, TRUE);
    Recompute(&p, devs, 1, s);
    CHECK(s[0], "IDの無いキーボードは捨てる");
}

static void TestInternalMode(void)
{
    KBDLAYER_PRIORITY_POLICY p;
    PRIORITY_DEVICE_DESC devs[3];
    BOOLEAN s[3];

    InitPolicy(&p, KBDLAYER_PRIORITY_MODE_INTERNAL);

    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(ID_A1, HW_A, FALSE, FALSE);
    Recompute(&p, devs, 2, s);
    CHECK(!s[0] && !s[1], "外付けが使用中でなければ、内蔵は捨てない");

    devs[1] = Dev(ID_A1, HW_A, FALSE, TRUE);
    Recompute(&p, devs, 2, s);
    CHECK(s[0] && !s[1], "外付けが使用中なら、内蔵を捨てる");

    devs[1] = Dev(ID_RDP, HW_RDP, FALSE, TRUE);
    Recompute(&p, devs, 2, s);
    CHECK(!s[0] && !s[1], "仮想のキーボードは外付けに数えない");

    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = Dev(L"HID\\VID_045E&PID_0000\\INTERNAL", L"HID\\VID_045E&PID_0000", TRUE, TRUE);
    devs[2] = Dev(ID_C, HW_C, FALSE, TRUE);
    Recompute(&p, devs, 3, s);
    CHECK(s[0] && s[1] && !s[2], "内蔵が複数あれば、全部捨てる");
}

#define MAKE(sc)  (sc), 0
#define BREAK(sc) (sc), PRIORITY_KEY_BREAK

// 1つのキーボードが2つの口（MI_00 と MI_01&Col03）に見える場合（2026-11-29、実機の例）。
#define ID_K0 L"HID\\VID_3554&PID_F811&MI_00\\9&2103E01A&0&0000"
#define HW_K0 L"HID\\VID_3554&PID_F811&REV_0157&MI_00"
#define ID_K1 L"HID\\VID_3554&PID_F811&MI_01&COL03\\9&854840F&0&0002"
#define HW_K1 L"HID\\VID_3554&PID_F811&REV_0157&MI_01&COL03"

static void TestGroups(void)
{
    KBDLAYER_PRIORITY_POLICY policy;
    PRIORITY_DEVICE_DESC devs[4];
    BOOLEAN sup[4];

    CHECK(PriorityGuidEquals(&g_ContainerX, &g_ContainerX), "同じGUID");
    CHECK(!PriorityGuidEquals(&g_ContainerX, &g_ContainerY), "Data4の最後だけ違うGUID");

    // PRIORITY: MI_00 だけを登録。両方の口が使用中でも、MI_01 の口は止まらず、内蔵は止まる。
    InitPolicy(&policy, KBDLAYER_PRIORITY_MODE_PRIORITY);
    AddEntry(&policy, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_K0);
    devs[0] = Dev(ID_INTERNAL, HW_INTERNAL, TRUE, TRUE);
    devs[1] = DevIn(ID_K0, HW_K0, TRUE, &g_ContainerX);
    devs[2] = DevIn(ID_K1, HW_K1, TRUE, &g_ContainerX);
    Recompute(&policy, devs, 3, sup);
    CHECK(sup[0] && !sup[1] && !sup[2], "同じ機器の別の口は、登録した口と同じ順位");

    // 登録していない口（MI_01）でキーを押しただけでも、機器ごと使用中になる。
    devs[1].HasInput = FALSE;
    Recompute(&policy, devs, 3, sup);
    CHECK(sup[0] && !sup[1] && !sup[2], "別の口の押下で、機器ごと使用中");

    // どちらの口も押していなければ、通常どおり。
    devs[2].HasInput = FALSE;
    Recompute(&policy, devs, 3, sup);
    CHECK(!sup[0] && !sup[1] && !sup[2], "機器のどの口も使用中でなければ止めない");

    // ContainerId が違えば、まとめない（別のキーボード）。
    devs[1].HasInput = TRUE;
    devs[2] = DevIn(ID_K1, HW_K1, TRUE, &g_ContainerY);
    Recompute(&policy, devs, 3, sup);
    CHECK(sup[0] && !sup[1] && sup[2], "ContainerIdが違えば別のキーボード");

    // ContainerId が無ければ、まとめない。
    devs[2] = DevIn(ID_K1, HW_K1, TRUE, NULL);
    Recompute(&policy, devs, 3, sup);
    CHECK(sup[2], "ContainerIdが無い口はまとめない");

    // 2つの口を別々のエントリに登録しても、まとめた順位（上位）で両方通る。
    InitPolicy(&policy, KBDLAYER_PRIORITY_MODE_PRIORITY);
    AddEntry(&policy, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_K0);
    AddEntry(&policy, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_K1);
    devs[1] = DevIn(ID_K0, HW_K0, TRUE, &g_ContainerX);
    devs[2] = DevIn(ID_K1, HW_K1, TRUE, &g_ContainerX);
    Recompute(&policy, devs, 3, sup);
    CHECK(sup[0] && !sup[1] && !sup[2], "両方の口を登録しても両方通る");

    // 優先順位が下の別のキーボード（C）は、上位の機器が使用中なら止まる。
    InitPolicy(&policy, KBDLAYER_PRIORITY_MODE_PRIORITY);
    AddEntry(&policy, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_K0);
    AddEntry(&policy, KBDLAYER_PRIORITY_MATCH_INSTANCE, ID_C);
    devs[3] = DevIn(ID_C, HW_C, TRUE, &g_ContainerY);
    Recompute(&policy, devs, 4, sup);
    CHECK(sup[0] && !sup[1] && !sup[2] && sup[3], "下位の別の機器は止まる");

    // ALLOWLIST: MI_00 だけを登録しても、同じ機器の MI_01 は通る。
    InitPolicy(&policy, KBDLAYER_PRIORITY_MODE_ALLOWLIST);
    AddEntry(&policy, KBDLAYER_PRIORITY_MATCH_MODEL, HW_K0);
    devs[1].HasInput = FALSE;
    devs[2].HasInput = FALSE;
    Recompute(&policy, devs, 4, sup);
    CHECK(sup[0] && !sup[1] && !sup[2] && sup[3], "許可リストでも同じ機器の口は通る");

    // INTERNAL: 外付けの別の口だけが使用中でも、内蔵を止める。
    InitPolicy(&policy, KBDLAYER_PRIORITY_MODE_INTERNAL);
    devs[2].HasInput = TRUE;
    Recompute(&policy, devs, 3, sup);
    CHECK(sup[0] && !sup[1] && !sup[2], "INTERNAL: 外付けのどの口でも使用中");

    // 仮想のキーボードは、ContainerId が同じでもまとめない。
    {
        PRIORITY_DEVICE_DESC rdp = DevIn(ID_RDP, HW_RDP, TRUE, &g_ContainerX);
        CHECK(!PrioritySameGroup(&rdp, &devs[1]), "仮想はまとめない");
    }
}

static void TestFilterEvent(void)
{
    UCHAR passed[PRIORITY_KEY_BITMAP_SIZE];
    UCHAR dropped[PRIORITY_KEY_BITMAP_SIZE];
    ULONG droppedCount = 0;

    memset(passed, 0, sizeof(passed));
    memset(dropped, 0, sizeof(dropped));

    // 抑止の前に押したキー（A=0x1E）は、抑止を始めたあともリピート・解放を通す
    CHECK(!PriorityFilterEvent(passed, dropped, &droppedCount, MAKE(0x1E), FALSE), "抑止前の押下は通す");
    CHECK(!PriorityFilterEvent(passed, dropped, &droppedCount, MAKE(0x1E), TRUE), "抑止前から押しているキーのリピートは通す");
    CHECK(!PriorityFilterEvent(passed, dropped, &droppedCount, BREAK(0x1E), TRUE), "抑止前から押しているキーの解放は通す");

    // 抑止中に押したキー（S=0x1F）は捨て、抑止をやめたあとのリピート・解放も捨てる
    CHECK(PriorityFilterEvent(passed, dropped, &droppedCount, MAKE(0x1F), TRUE), "抑止中の押下は捨てる");
    CHECK(droppedCount == 1, "捨てたキーを数える");
    CHECK(PriorityFilterEvent(passed, dropped, &droppedCount, MAKE(0x1F), FALSE), "抑止をやめても、そのキーのリピートは捨てる");
    CHECK(PriorityFilterEvent(passed, dropped, &droppedCount, BREAK(0x1F), FALSE), "抑止をやめても、そのキーの解放は捨てる");
    CHECK(droppedCount == 0, "解放で数を戻す");
    CHECK(!PriorityFilterEvent(passed, dropped, &droppedCount, MAKE(0x1F), FALSE), "解放のあとの押下は通す");
    CHECK(!PriorityFilterEvent(passed, dropped, &droppedCount, BREAK(0x1F), FALSE), "その解放も通す");

    // 抑止前から押しているキーを、解放のあと抑止中に押し直したら捨てる
    CHECK(!PriorityFilterEvent(passed, dropped, &droppedCount, MAKE(0x20), FALSE), "押下");
    CHECK(!PriorityFilterEvent(passed, dropped, &droppedCount, BREAK(0x20), TRUE), "抑止中の解放（抑止前の押下の分）は通す");
    CHECK(PriorityFilterEvent(passed, dropped, &droppedCount, MAKE(0x20), TRUE), "解放のあと、抑止中に押し直したら捨てる");
    CHECK(PriorityFilterEvent(passed, dropped, &droppedCount, BREAK(0x20), TRUE), "その解放も捨てる");

    // E0 付きは別のキー（右Ctrl=E0 1D と 左Ctrl=1D）
    CHECK(!PriorityFilterEvent(passed, dropped, &droppedCount, MAKE(0x1D), FALSE), "左Ctrlの押下を通す");
    CHECK(PriorityFilterEvent(passed, dropped, &droppedCount, 0x1D, PRIORITY_KEY_E0, TRUE), "右Ctrlは別のキー（抑止中の押下を捨てる）");
    CHECK(!PriorityFilterEvent(passed, dropped, &droppedCount, BREAK(0x1D), TRUE), "左Ctrlの解放は通す");
    CHECK(PriorityFilterEvent(passed, dropped, &droppedCount, 0x1D, PRIORITY_KEY_E0 | PRIORITY_KEY_BREAK, FALSE),
          "右Ctrlの解放は捨てる");
    CHECK(PriorityKeySlot(0x1D, PRIORITY_KEY_E1) == 0x21D, "E1 は 0x200 の枠");
    CHECK(droppedCount == 0, "最後はどれも押されていない");
}

int main(void)
{
    TestIdHelpers();
    TestValidate();
    TestPriorityMode();
    TestAllowlistMode();
    TestInternalMode();
    TestGroups();
    TestFilterEvent();

    if (g_failures == 0) {
        printf("PriorityCoreTest: all tests passed\n");
        return 0;
    }
    printf("PriorityCoreTest: %d failure(s)\n", g_failures);
    return 1;
}
