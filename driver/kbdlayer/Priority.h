// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  kbdlayer/Priority.h

  優先キーボード（2026-11-29）。特定のキーボードが使われている間、ほかのキーボードの入力を捨てる。
  規則は common/kbdlayer_ioctl.h の「優先キーボード」、判定の純粋な関数は PriorityCore.h。

  ロック:
    - g_PriorityLock（スピンロック）: ポリシーと、各デバイスの PrioritySuppressed・PriorityRank を守る。
      順序は devExt->OutputLock → g_PriorityLock → g_listLock の一方向（ServiceCallback から
      PriorityRecompute を呼ぶため）。g_PriorityLock 保持中に OutputLock・EngineLock は取らない。
    - g_PriorityMutex（KMUTEX）: ポリシーの変更と保存を直列化する（PASSIVE_LEVEL のまま待てる）。
*/

#ifndef _KBDLAYER_PRIORITY_H_
#define _KBDLAYER_PRIORITY_H_

#include "DeviceExtension.h"

// DriverEntry から。レジストリの PriorityPolicy を読む（無い・壊れていれば無効）。
_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
InitializePriority(
    VOID
    );

// AddDevice から（g_deviceList へ載せる前）。InstanceId・内蔵・仮想を決める。
// InstanceId が NULL なら、デバイスインスタンスIDは取得できなかったものとして扱う。
// devExt->HardwareId は設定済みであること。
_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
PriorityInitDevice(
    _In_ PDEVICE_EXTENSION devExt,
    _In_ PDEVICE_OBJECT PhysicalDeviceObject,
    _In_opt_z_ PCWSTR InstanceId
    );

// 全台の抑止を決め直す。接続・取り外し（g_deviceList の変更の後）、使用中になったとき、ポリシーの変更で呼ぶ。
_IRQL_requires_max_(DISPATCH_LEVEL)
VOID
PriorityRecompute(
    VOID
    );

// --- ServiceCallback（devExt->OutputLock 保持中）から ---

// ポリシーが有効か（ロック無しの読み出し）。
_IRQL_requires_max_(DISPATCH_LEVEL)
BOOLEAN
PriorityIsEnabled(
    VOID
    );

// このキーボードの緊急解除を無視するか（許可リストで捨てているキーボード）。
_IRQL_requires_max_(DISPATCH_LEVEL)
BOOLEAN
PriorityBlocksEmergency(
    _In_ PDEVICE_EXTENSION devExt
    );

// 最初の押下で、このキーボードを使用中にする（ポリシーが有効なら決め直す）。
_IRQL_requires_max_(DISPATCH_LEVEL)
VOID
PriorityNoteInput(
    _In_ PDEVICE_EXTENSION devExt,
    _In_ PKEYBOARD_INPUT_DATA InputDataStart,
    _In_ PKEYBOARD_INPUT_DATA InputDataEnd
    );

// 捨てるイベントを配列から取り除き、新しい終端を返す。抑止していなくても毎回呼ぶ
// （押下を通したキーを記録し、抑止を始めたあとも、その解放を通すため）。
_IRQL_requires_max_(DISPATCH_LEVEL)
PKEYBOARD_INPUT_DATA
PriorityFilterInput(
    _In_ PDEVICE_EXTENSION devExt,
    _In_ PKEYBOARD_INPUT_DATA InputDataStart,
    _In_ PKEYBOARD_INPUT_DATA InputDataEnd
    );

// --- 緊急解除（LayerEngine.c の EmergencyReleaseWorkRoutine）から ---

// ポリシーを無効にして保存する（有効でなければ何もしない）。
_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
PriorityEmergencyDisable(
    VOID
    );

// --- IOCTL（ControlDevice.c）から ---

_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
GetPriorityPolicy(
    _Out_ PKBDLAYER_PRIORITY_POLICY OutPolicy
    );

// Policy は SystemBuffer（非ページ）を直接指してよい。
_IRQL_requires_max_(PASSIVE_LEVEL)
NTSTATUS
SetPriorityPolicy(
    _In_ const KBDLAYER_PRIORITY_POLICY* Policy
    );

_IRQL_requires_max_(PASSIVE_LEVEL)
NTSTATUS
SetPriorityEnabled(
    _In_ ULONG Enabled
    );

// OutBuffer は SystemBuffer（非ページ）であること（スピンロック保持中に書く）。
_IRQL_requires_max_(PASSIVE_LEVEL)
NTSTATUS
GetPriorityState(
    _Out_writes_bytes_to_opt_(OutBufferLength, *BytesReturned) PVOID OutBuffer,
    _In_ ULONG OutBufferLength,
    _Out_ PULONG BytesReturned
    );

#endif // _KBDLAYER_PRIORITY_H_
