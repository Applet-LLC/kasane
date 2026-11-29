// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  kbdlayer/Priority.c

  優先キーボード（2026-11-29）。規則は common/kbdlayer_ioctl.h の「優先キーボード」、ロックは Priority.h。
*/

#include <ntddk.h>
#include <wdm.h>
#include <ntstrsafe.h>
#include "..\\common\\devprop.h"
#include "..\\common\\regutil.h"
#include "..\\common\\kbdlayer_ioctl.h"
#include "DeviceExtension.h"
#include "Priority.h"
#include "token.h"

#define PRIORITY_SERVICE_NAME      L"kbdlayer"
#define PRIORITY_POLICY_VALUE_NAME L"PriorityPolicy"

// ポリシー本体。g_PriorityLock で守る。書くのは g_PriorityMutex も保持している間だけなので、
// g_PriorityMutex の保持中は、スピンロック無しで読んでよい（保存のときに使う）。
static KBDLAYER_PRIORITY_POLICY g_PriorityPolicy;
static KSPIN_LOCK g_PriorityLock;
static KMUTEX g_PriorityMutex;

// ホットパス用の写し（ロック無しで読む）。g_PriorityLock 保持中に書く。
static volatile LONG g_PriorityEnabled = 0;
static volatile LONG g_PriorityMode = KBDLAYER_PRIORITY_MODE_NONE;

// コンピューター本体のコンテナID。内蔵のデバイスはこれを持つ。
static const GUID g_MachineContainerId =
    { 0x00000000, 0x0000, 0x0000, { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF } };

static BOOLEAN PriorityGetContainerId(_In_ PDEVICE_OBJECT Pdo, _Out_ GUID* ContainerId);

#ifdef ALLOC_PRAGMA
#pragma alloc_text(PAGE, InitializePriority)
#pragma alloc_text(PAGE, PriorityInitDevice)
#pragma alloc_text(PAGE, PriorityGetContainerId)
// PriorityEmergencyDisable・SetPriorityPolicy・SetPriorityEnabled は、PASSIVE_LEVEL で呼ぶが
// g_PriorityLock を取るので、PAGE に置かない（A-1: PAGE の関数の中でスピンロックを持たない）。
#endif

// g_PriorityLock 保持中に呼ぶ。
static VOID
PriorityPublishLocked(
    VOID
    )
{
    InterlockedExchange(&g_PriorityEnabled, g_PriorityPolicy.Enabled ? 1 : 0);
    InterlockedExchange(&g_PriorityMode, (LONG)g_PriorityPolicy.Mode);
}

static VOID
PriorityDescFromDevice(
    _In_ PDEVICE_EXTENSION devExt,
    _Out_ PRIORITY_DEVICE_DESC* Desc
    )
{
    Desc->InstanceId = devExt->InstanceId;
    Desc->HardwareId = devExt->HardwareId; // MULTI_SZ の先頭の文字列として読む
    Desc->IsInternal = devExt->PriorityIsInternal;
    Desc->IsVirtual = devExt->PriorityIsVirtual;
    Desc->HasInput = devExt->PriorityHasInput;
    Desc->ContainerId = devExt->PriorityHasContainerId ? &devExt->PriorityContainerId : NULL;
}

// Policy で全台を判定する。g_PriorityLock 保持中（DISPATCH_LEVEL）に呼び、g_listLock をこの中で取る。
// Apply なら、各デバイスの PriorityRank・PrioritySuppressed に書く（Policy は g_PriorityPolicy であること）。
// Apply でなければ書かずに、捨てずに通す（仮想でない）キーボードの台数だけを返す（候補のポリシーの検査）。
// 同じ機器（ContainerId が同じ）の口は、順位と「使用中」を共有する（PriorityCore.h の PriorityMergeGroup）。
// 台数は少なく、呼ぶのは接続・取り外し・最初の押下・ポリシーの変更のときだけなので、総当たりで比べる。
static ULONG
PriorityEvaluateLocked(
    _In_ const KBDLAYER_PRIORITY_POLICY* Policy,
    _In_ BOOLEAN Apply
    )
{
    PRIORITY_SUMMARY summary;
    PRIORITY_DEVICE_DESC desc;
    PRIORITY_DEVICE_DESC otherDesc;
    PLIST_ENTRY entry;
    PLIST_ENTRY other;
    ULONG passing = 0;

    PrioritySummaryInit(&summary);

    KeAcquireSpinLockAtDpcLevel(&g_listLock);
    for (entry = g_deviceList.Flink; entry != &g_deviceList; entry = entry->Flink) {
        PDEVICE_EXTENSION devExt = CONTAINING_RECORD(entry, DEVICE_EXTENSION, ListEntry);
        PriorityDescFromDevice(devExt, &desc);
        devExt->PriorityWorkOwnRank = PriorityRankOf(Policy, &desc);
    }
    for (entry = g_deviceList.Flink; entry != &g_deviceList; entry = entry->Flink) {
        PDEVICE_EXTENSION devExt = CONTAINING_RECORD(entry, DEVICE_EXTENSION, ListEntry);
        ULONG rank = devExt->PriorityWorkOwnRank;
        BOOLEAN hasInput;

        PriorityDescFromDevice(devExt, &desc);
        hasInput = desc.HasInput;
        for (other = g_deviceList.Flink; other != &g_deviceList; other = other->Flink) {
            PDEVICE_EXTENSION otherExt = CONTAINING_RECORD(other, DEVICE_EXTENSION, ListEntry);
            if (otherExt == devExt) {
                continue;
            }
            PriorityDescFromDevice(otherExt, &otherDesc);
            PriorityMergeGroup(&desc, &otherDesc, otherExt->PriorityWorkOwnRank, &rank, &hasInput);
        }
        devExt->PriorityWorkGroupRank = rank;
        devExt->PriorityWorkGroupInput = hasInput;
        desc.HasInput = hasInput;
        PrioritySummaryAdd(&summary, &desc, rank);
    }
    for (entry = g_deviceList.Flink; entry != &g_deviceList; entry = entry->Flink) {
        PDEVICE_EXTENSION devExt = CONTAINING_RECORD(entry, DEVICE_EXTENSION, ListEntry);
        BOOLEAN suppress;

        PriorityDescFromDevice(devExt, &desc);
        desc.HasInput = devExt->PriorityWorkGroupInput;
        suppress = PriorityShouldSuppress(Policy, &desc, devExt->PriorityWorkGroupRank, &summary);
        if (!desc.IsVirtual && !suppress) {
            passing++;
        }
        if (Apply) {
            if (suppress != devExt->PrioritySuppressed) {
                KBDLAYER_TRACE("Priority: DeviceId=0x%08X suppressed=%d\n", devExt->DeviceId, suppress);
            }
            devExt->PriorityRank = devExt->PriorityWorkGroupRank;
            devExt->PrioritySuppressed = suppress;
        }
    }
    KeReleaseSpinLockFromDpcLevel(&g_listLock);
    return passing;
}

// g_PriorityLock 保持中（DISPATCH_LEVEL）に呼ぶ。
static VOID
PriorityRecomputeLocked(
    VOID
    )
{
    (VOID)PriorityEvaluateLocked(&g_PriorityPolicy, TRUE);
}

// 候補のポリシーで、捨てずに通す（仮想でない）キーボードが何台あるか。g_PriorityLock 保持中に呼ぶ。
static ULONG
PriorityCountPassingPhysicalLocked(
    _In_ const KBDLAYER_PRIORITY_POLICY* Candidate
    )
{
    return PriorityEvaluateLocked(Candidate, FALSE);
}

// g_PriorityMutex 保持中（PASSIVE_LEVEL）に呼ぶ。
static VOID
PriorityPersistLocked(
    VOID
    )
{
    NTSTATUS status = RegWriteBinary(PRIORITY_SERVICE_NAME, NULL, PRIORITY_POLICY_VALUE_NAME,
                                     &g_PriorityPolicy, sizeof(g_PriorityPolicy));
    if (!NT_SUCCESS(status)) {
        DbgPrintEx(DPFLTR_IHVDRIVER_ID, DPFLTR_ERROR_LEVEL,
                   "kbdlayer: failed to persist %ws, status=0x%08X\n", PRIORITY_POLICY_VALUE_NAME, status);
    }
}

static VOID
PriorityAcquireMutex(
    VOID
    )
{
    KeWaitForSingleObject(&g_PriorityMutex, Executive, KernelMode, FALSE, NULL);
}

static VOID
PriorityReleaseMutex(
    VOID
    )
{
    KeReleaseMutex(&g_PriorityMutex, FALSE);
}

_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
InitializePriority(
    VOID
    )
{
    ULONG actualLength = 0;
    NTSTATUS status;

    PAGED_CODE();

    KeInitializeSpinLock(&g_PriorityLock);
    KeInitializeMutex(&g_PriorityMutex, 0);

    // まだキーボードは1台も無く（AddDeviceはDriverEntryの後）、ほかから触られないので、ロック無しで読む。
    RtlZeroMemory(&g_PriorityPolicy, sizeof(g_PriorityPolicy));
    status = RegReadBinary(PRIORITY_SERVICE_NAME, NULL, PRIORITY_POLICY_VALUE_NAME,
                           &g_PriorityPolicy, sizeof(g_PriorityPolicy), &actualLength);
    if (!NT_SUCCESS(status) || actualLength != sizeof(g_PriorityPolicy) ||
        !PriorityValidatePolicy(&g_PriorityPolicy)) {
        if (NT_SUCCESS(status)) {
            DbgPrintEx(DPFLTR_IHVDRIVER_ID, DPFLTR_ERROR_LEVEL,
                       "kbdlayer: %ws is corrupt (length=%lu); priority keyboard disabled\n",
                       PRIORITY_POLICY_VALUE_NAME, actualLength);
        }
        RtlZeroMemory(&g_PriorityPolicy, sizeof(g_PriorityPolicy));
    }
    g_PriorityPolicy.Version = KBDLAYER_PRIORITY_POLICY_VERSION;

    g_PriorityEnabled = g_PriorityPolicy.Enabled ? 1 : 0;
    g_PriorityMode = (LONG)g_PriorityPolicy.Mode;

    DbgPrintEx(DPFLTR_IHVDRIVER_ID, DPFLTR_INFO_LEVEL,
               "kbdlayer: priority keyboard loaded, Enabled=%lu Mode=%lu EntryCount=%lu\n",
               g_PriorityPolicy.Enabled, g_PriorityPolicy.Mode, g_PriorityPolicy.EntryCount);
}

// 機器のコンテナID。取得できなければ FALSE。
static BOOLEAN
PriorityGetContainerId(
    _In_ PDEVICE_OBJECT Pdo,
    _Out_ GUID* ContainerId
    )
{
    ULONG length = sizeof(*ContainerId);
    DEVPROPTYPE propertyType = 0;
    NTSTATUS status;

    PAGED_CODE();

    RtlZeroMemory(ContainerId, sizeof(*ContainerId));
    status = IoGetDevicePropertyData(Pdo, &DEVPKEY_Device_ContainerId, 0, 0,
                                     length, ContainerId, &length, &propertyType);
    if (!NT_SUCCESS(status) || propertyType != DEVPROP_TYPE_GUID || length != sizeof(*ContainerId)) {
        RtlZeroMemory(ContainerId, sizeof(*ContainerId));
        return FALSE;
    }
    return TRUE;
}

_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
PriorityInitDevice(
    _In_ PDEVICE_EXTENSION devExt,
    _In_ PDEVICE_OBJECT PhysicalDeviceObject,
    _In_opt_z_ PCWSTR InstanceId
    )
{
    PAGED_CODE();

    devExt->InstanceId[0] = L'\0';
    if (InstanceId != NULL) {
        size_t length = 0;
        // 収まらないIDは空のままにする（どのエントリにも一致しない。許可リストでは捨てる側になる）。
        if (NT_SUCCESS(RtlStringCchLengthW(InstanceId, KBDLAYER_PRIORITY_ID_CHARS, &length))) {
            RtlCopyMemory(devExt->InstanceId, InstanceId, (length + 1) * sizeof(WCHAR));
        }
    }

    devExt->PriorityIsVirtual = PriorityIsVirtualInstanceId(devExt->InstanceId);
    devExt->PriorityHasContainerId = PriorityGetContainerId(PhysicalDeviceObject, &devExt->PriorityContainerId);
    devExt->PriorityIsInternal =
        PriorityIsAcpiHardwareId(devExt->HardwareId) ||
        (devExt->PriorityHasContainerId &&
         RtlEqualMemory(&devExt->PriorityContainerId, &g_MachineContainerId, sizeof(GUID)));
    devExt->PriorityHasInput = FALSE;
    devExt->PriorityRank = KBDLAYER_PRIORITY_RANK_NONE;
    devExt->PriorityWorkOwnRank = KBDLAYER_PRIORITY_RANK_NONE;
    devExt->PriorityWorkGroupRank = KBDLAYER_PRIORITY_RANK_NONE;
    devExt->PriorityWorkGroupInput = FALSE;
    // 許可リストが有効なら、決め直すまでは捨てる側にしておく（AddDeviceの最後でPriorityRecomputeする）。
    devExt->PrioritySuppressed =
        (g_PriorityEnabled != 0 && g_PriorityMode == KBDLAYER_PRIORITY_MODE_ALLOWLIST && !devExt->PriorityIsVirtual);
    RtlZeroMemory(devExt->PriorityPassedDown, sizeof(devExt->PriorityPassedDown));
    RtlZeroMemory(devExt->PriorityDroppedDown, sizeof(devExt->PriorityDroppedDown));
    devExt->PriorityDroppedCount = 0;

    KBDLAYER_TRACE("Priority: AddDevice InstanceId=%ws internal=%d virtual=%d\n",
                   devExt->InstanceId, devExt->PriorityIsInternal, devExt->PriorityIsVirtual);
}

_IRQL_requires_max_(DISPATCH_LEVEL)
VOID
PriorityRecompute(
    VOID
    )
{
    KIRQL oldIrql;

    KeAcquireSpinLock(&g_PriorityLock, &oldIrql);
    PriorityRecomputeLocked();
    KeReleaseSpinLock(&g_PriorityLock, oldIrql);
}

_IRQL_requires_max_(DISPATCH_LEVEL)
BOOLEAN
PriorityIsEnabled(
    VOID
    )
{
    return g_PriorityEnabled != 0;
}

_IRQL_requires_max_(DISPATCH_LEVEL)
BOOLEAN
PriorityBlocksEmergency(
    _In_ PDEVICE_EXTENSION devExt
    )
{
    return devExt->PrioritySuppressed && g_PriorityMode == KBDLAYER_PRIORITY_MODE_ALLOWLIST;
}

_IRQL_requires_max_(DISPATCH_LEVEL)
VOID
PriorityNoteInput(
    _In_ PDEVICE_EXTENSION devExt,
    _In_ PKEYBOARD_INPUT_DATA InputDataStart,
    _In_ PKEYBOARD_INPUT_DATA InputDataEnd
    )
{
    if (devExt->PriorityHasInput) {
        return;
    }
    for (PKEYBOARD_INPUT_DATA p = InputDataStart; p < InputDataEnd; p++) {
        if ((p->Flags & KEY_BREAK) == 0) {
            devExt->PriorityHasInput = TRUE;
            if (g_PriorityEnabled != 0) {
                PriorityRecompute();
            }
            return;
        }
    }
}

_IRQL_requires_max_(DISPATCH_LEVEL)
PKEYBOARD_INPUT_DATA
PriorityFilterInput(
    _In_ PDEVICE_EXTENSION devExt,
    _In_ PKEYBOARD_INPUT_DATA InputDataStart,
    _In_ PKEYBOARD_INPUT_DATA InputDataEnd
    )
{
    BOOLEAN suppressed = devExt->PrioritySuppressed; // このバッチでは1回だけ読む
    PKEYBOARD_INPUT_DATA write = InputDataStart;

    for (PKEYBOARD_INPUT_DATA p = InputDataStart; p < InputDataEnd; p++) {
        if (PriorityFilterEvent(devExt->PriorityPassedDown, devExt->PriorityDroppedDown,
                                &devExt->PriorityDroppedCount, p->MakeCode, p->Flags, suppressed)) {
            continue;
        }
        if (write != p) {
            *write = *p;
        }
        write++;
    }
    return write;
}

_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
PriorityEmergencyDisable(
    VOID
    )
{
    KIRQL oldIrql;
    BOOLEAN changed = FALSE;

    PriorityAcquireMutex();
    KeAcquireSpinLock(&g_PriorityLock, &oldIrql);
    if (g_PriorityPolicy.Enabled) {
        g_PriorityPolicy.Enabled = 0;
        PriorityPublishLocked();
        PriorityRecomputeLocked();
        changed = TRUE;
    }
    KeReleaseSpinLock(&g_PriorityLock, oldIrql);
    if (changed) {
        PriorityPersistLocked();
        DbgPrintEx(DPFLTR_IHVDRIVER_ID, DPFLTR_WARNING_LEVEL,
                   "kbdlayer: EMERGENCY RELEASE disabled the priority keyboard policy\n");
    }
    PriorityReleaseMutex();
}

_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
GetPriorityPolicy(
    _Out_ PKBDLAYER_PRIORITY_POLICY OutPolicy
    )
{
    KIRQL oldIrql;

    KeAcquireSpinLock(&g_PriorityLock, &oldIrql);
    RtlCopyMemory(OutPolicy, &g_PriorityPolicy, sizeof(*OutPolicy));
    KeReleaseSpinLock(&g_PriorityLock, oldIrql);
}

// ポリシーを差し替える（g_PriorityLock 保持中）。許可リストで、今つながっているキーボードが
// 1台も通らなくなるなら、差し替えずに FALSE を返す。
static BOOLEAN
PriorityApplyLocked(
    _In_ const KBDLAYER_PRIORITY_POLICY* Policy
    )
{
    if (Policy->Enabled && Policy->Mode == KBDLAYER_PRIORITY_MODE_ALLOWLIST &&
        PriorityCountPassingPhysicalLocked(Policy) == 0) {
        return FALSE;
    }
    RtlCopyMemory(&g_PriorityPolicy, Policy, sizeof(g_PriorityPolicy));
    // 使わないエントリは0にしておく（保存する値を、毎回同じ形にするため）。
    RtlZeroMemory(&g_PriorityPolicy.Entries[g_PriorityPolicy.EntryCount],
                  (KBDLAYER_PRIORITY_MAX_ENTRIES - g_PriorityPolicy.EntryCount) * sizeof(KBDLAYER_PRIORITY_ENTRY));
    PriorityPublishLocked();
    PriorityRecomputeLocked();
    return TRUE;
}

_IRQL_requires_max_(PASSIVE_LEVEL)
NTSTATUS
SetPriorityPolicy(
    _In_ const KBDLAYER_PRIORITY_POLICY* Policy
    )
{
    KIRQL oldIrql;
    BOOLEAN applied;

    if (!PriorityValidatePolicy(Policy)) {
        return STATUS_INVALID_PARAMETER;
    }

    PriorityAcquireMutex();
    KeAcquireSpinLock(&g_PriorityLock, &oldIrql);
    applied = PriorityApplyLocked(Policy);
    KeReleaseSpinLock(&g_PriorityLock, oldIrql);
    if (applied) {
        PriorityPersistLocked();
        DbgPrintEx(DPFLTR_IHVDRIVER_ID, DPFLTR_WARNING_LEVEL,
                   "kbdlayer: priority keyboard policy changed, Enabled=%lu Mode=%lu EntryCount=%lu\n",
                   Policy->Enabled, Policy->Mode, Policy->EntryCount);
    }
    PriorityReleaseMutex();

    // ライブの設定は保存の成否に関わらず反映済み（他のSet*と同じ方針）。
    return applied ? STATUS_SUCCESS : STATUS_INVALID_DEVICE_STATE;
}

_IRQL_requires_max_(PASSIVE_LEVEL)
NTSTATUS
SetPriorityEnabled(
    _In_ ULONG Enabled
    )
{
    KIRQL oldIrql;
    NTSTATUS status = STATUS_SUCCESS;
    BOOLEAN changed = FALSE;

    if (Enabled > 1) {
        return STATUS_INVALID_PARAMETER;
    }

    PriorityAcquireMutex();
    KeAcquireSpinLock(&g_PriorityLock, &oldIrql);
    if (g_PriorityPolicy.Mode == KBDLAYER_PRIORITY_MODE_ALLOWLIST) {
        // 許可リストは、管理者が SET_PRIORITY_POLICY で変える（このIOCTLは一般ユーザーも呼べる）。
        status = STATUS_ACCESS_DENIED;
    } else if (Enabled &&
               (g_PriorityPolicy.Mode == KBDLAYER_PRIORITY_MODE_NONE ||
                (g_PriorityPolicy.Mode == KBDLAYER_PRIORITY_MODE_PRIORITY && g_PriorityPolicy.EntryCount == 0))) {
        status = STATUS_INVALID_DEVICE_STATE;
    } else if (g_PriorityPolicy.Enabled != Enabled) {
        g_PriorityPolicy.Enabled = Enabled;
        PriorityPublishLocked();
        PriorityRecomputeLocked();
        changed = TRUE;
    }
    KeReleaseSpinLock(&g_PriorityLock, oldIrql);
    if (changed) {
        PriorityPersistLocked();
    }
    PriorityReleaseMutex();
    return status;
}

// HardwareId（MULTI_SZ）の先頭の文字列を、収まれば Dest へ写す（収まらなければ空）。
static VOID
PriorityCopyFirstString(
    _Out_writes_(KBDLAYER_PRIORITY_ID_CHARS) PWCHAR Dest,
    _In_reads_(SourceChars) const WCHAR* Source,
    _In_ ULONG SourceChars
    )
{
    ULONG i;

    Dest[0] = L'\0';
    for (i = 0; i < SourceChars && i < KBDLAYER_PRIORITY_ID_CHARS; i++) {
        if (Source[i] == L'\0') {
            RtlCopyMemory(Dest, Source, (i + 1) * sizeof(WCHAR));
            return;
        }
    }
}

_IRQL_requires_max_(PASSIVE_LEVEL)
NTSTATUS
GetPriorityState(
    _Out_writes_bytes_to_opt_(OutBufferLength, *BytesReturned) PVOID OutBuffer,
    _In_ ULONG OutBufferLength,
    _Out_ PULONG BytesReturned
    )
{
    KIRQL oldIrql;
    PLIST_ENTRY entry;
    ULONG count = 0;
    ULONG required;
    PKBDLAYER_PRIORITY_STATE_OUTPUT out = (PKBDLAYER_PRIORITY_STATE_OUTPUT)OutBuffer;

    *BytesReturned = 0;

    // 数える走査と詰める走査の間に台数が変わらないよう、両方を1回のロック区間で行う。
    KeAcquireSpinLock(&g_PriorityLock, &oldIrql);
    KeAcquireSpinLockAtDpcLevel(&g_listLock);

    for (entry = g_deviceList.Flink; entry != &g_deviceList; entry = entry->Flink) {
        count++;
    }
    required = sizeof(KBDLAYER_PRIORITY_STATE_OUTPUT) + count * sizeof(KBDLAYER_PRIORITY_DEVICE_STATE);

    if (OutBuffer == NULL || OutBufferLength < required) {
        KeReleaseSpinLockFromDpcLevel(&g_listLock);
        KeReleaseSpinLock(&g_PriorityLock, oldIrql);
        *BytesReturned = required;
        return STATUS_BUFFER_TOO_SMALL;
    }

    RtlZeroMemory(out, required);
    out->Enabled = g_PriorityPolicy.Enabled;
    out->Mode = g_PriorityPolicy.Mode;
    out->DeviceCount = count;
    {
        PKBDLAYER_PRIORITY_DEVICE_STATE devices =
            (PKBDLAYER_PRIORITY_DEVICE_STATE)((PUCHAR)out + sizeof(KBDLAYER_PRIORITY_STATE_OUTPUT));
        ULONG i = 0;

        for (entry = g_deviceList.Flink; entry != &g_deviceList; entry = entry->Flink) {
            PDEVICE_EXTENSION devExt = CONTAINING_RECORD(entry, DEVICE_EXTENSION, ListEntry);
            ULONG flags = 0;

            if (devExt->PriorityIsInternal) {
                flags |= KBDLAYER_PRIORITY_DEV_INTERNAL;
            }
            if (devExt->PriorityIsVirtual) {
                flags |= KBDLAYER_PRIORITY_DEV_VIRTUAL;
            }
            if (devExt->PriorityHasInput) {
                flags |= KBDLAYER_PRIORITY_DEV_HAS_INPUT;
            }
            if (devExt->PrioritySuppressed) {
                flags |= KBDLAYER_PRIORITY_DEV_SUPPRESSED;
            }
            if (devExt->PriorityHasContainerId) {
                flags |= KBDLAYER_PRIORITY_DEV_HAS_CONTAINER;
                devices[i].ContainerId = devExt->PriorityContainerId;
            }
            devices[i].UniqId = devExt->DeviceId;
            devices[i].Flags = flags;
            devices[i].Rank = devExt->PriorityRank;
            RtlCopyMemory(devices[i].InstanceId, devExt->InstanceId, sizeof(devices[i].InstanceId));
            PriorityCopyFirstString(devices[i].HardwareId, devExt->HardwareId, RTL_NUMBER_OF(devExt->HardwareId));
            i++;
        }
    }

    KeReleaseSpinLockFromDpcLevel(&g_listLock);
    KeReleaseSpinLock(&g_PriorityLock, oldIrql);

    *BytesReturned = required;
    return STATUS_SUCCESS;
}
