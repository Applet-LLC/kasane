// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  kbdlayer/License.h

  ライセンスの状態はドライバ全体で1つ（トークンがマシン単位のため）。キーボードごとの
  DEVICE_EXTENSIONには持たない。

  起動直後のAddDeviceでは、ECDSA検証（BCrypt）が失敗する環境がある（同じトークンでも、起動の
  23秒後には成功する）。内蔵のACPI PS/2キーボードは起動時にしかAddDeviceが走らず、あとから
  やり直せないので、検証をAddDeviceから切り離した。AddDeviceは常にDeviceIdの算出と永続設定の
  復元を行い、ライセンスは「使うとき」にLicenseIsEffective()でゲートする。

  状態:
    VALID        検証に成功した。
    PROVISIONAL  前回はVALIDだった（Parameters\LicenseLastState=1）が、今回はまだ検証できていない。
                 期限（既定5分）まで有効。期限は判定側（LicenseIsEffective）が見るので、
                 再検証のタイマーが動かなくても、期限が過ぎれば自動で無効になる（フェイルクローズ）。
    INVALID      無効。

  再検証（ドライバ自身で完結。サービスに依存しない）:
    遅延タイマー(5秒) → DPC → 作業項目(PASSIVE_LEVEL)で、期限まで検証を繰り返す。
    成功でVALID。期限まで失敗が続けばINVALID。
  再検証IOCTL（サービスから。KBDLAYER_REVALIDATE_*）は、同期で検証する。

  INVALIDへの遷移では、全キーボードの生きた状態（押下中のmakeのbreak、保留中の判定、
  アクティブなレイヤー）を中止する。永続設定（LayerMaps\...\Enabled等）は書き換えない。

  制限（2026-11-30）: トークンの版（"ed"）から、KBDLAYER_LICENSE_FLAG_* が決まる。フリー版（"ed":"f"）は
  KBDLAYER_LICENSE_FLAG_GLOBAL_ONLY で、永続化の保存先が Global（すべてのキーボードで共有）のキーボード
  だけ機能が効く（LicenseIsEffectiveForDevice）。ほかのキーボードは、ライセンスが無効のときと同じく
  素通しになる（押下中のキーの解放の処理と、修飾キーの追跡は続ける。dev-notes D-19）。フラグは状態と
  一緒に更新し、Parameters\LicenseLastFlags に保存する（ドライバだけが書く）。PROVISIONAL の間は
  保存したフラグを使い、値が無ければ GLOBAL_ONLY として扱う（フェイルクローズ）。制限が付いたときは、
  Global 以外のキーボードの生きた状態を中止する。

  買い切り版（KBDLAYER_PRO）は、常にVALIDで制限なし。タイマーも永続化も無い。
*/

#ifndef _KBDLAYER_LICENSE_H_
#define _KBDLAYER_LICENSE_H_

#include <ntddk.h>
#include <wdm.h>
#include "..\\common\\kbdlayer_ioctl.h"
#include "DeviceExtension.h"

#ifndef KBDLAYER_PRO
// LicenseIsEffective()のインライン展開のために公開している。License.c以外から書かないこと。
extern volatile LONG g_LicenseState;
extern volatile LONGLONG g_LicenseProvisionalDeadline; // KeQueryInterruptTime()基準（100ns単位）
extern volatile LONG g_LicenseFlags;                   // KBDLAYER_LICENSE_FLAG_*
#endif

// ライセンスが今、実効（機能を使ってよい）かどうか。DISPATCH_LEVELまでで呼べる（非ページ）。
// VALIDのときはvolatileの読み出し1回で済む（ServiceCallbackのホットパスから呼ばれる）。
_IRQL_requires_max_(DISPATCH_LEVEL)
FORCEINLINE
BOOLEAN
LicenseIsEffective(
    VOID
    )
{
#ifdef KBDLAYER_PRO
    return TRUE;
#else
    LONG state = g_LicenseState;

    if (state == (LONG)KBDLAYER_LICENSE_STATE_VALID) {
        return TRUE;
    }
    if (state == (LONG)KBDLAYER_LICENSE_STATE_PROVISIONAL) {
        return (LONGLONG)KeQueryInterruptTime() < g_LicenseProvisionalDeadline;
    }
    return FALSE;
#endif
}

// このキーボードで、ライセンスが今、実効かどうか。LicenseIsEffective() に、版の制限（フリー版は
// 保存先が Global のキーボードだけ）を加えたもの。キー入力の処理（ServiceCallback から呼ばれる経路）と
// ExtraInformation の刻印は、こちらで判定する。DISPATCH_LEVELまでで呼べる（非ページ）。
_IRQL_requires_max_(DISPATCH_LEVEL)
FORCEINLINE
BOOLEAN
LicenseIsEffectiveForDevice(
    _In_ PDEVICE_EXTENSION devExt
    )
{
#ifdef KBDLAYER_PRO
    UNREFERENCED_PARAMETER(devExt);
    return TRUE;
#else
    if (!LicenseIsEffective()) {
        return FALSE;
    }
    if (((ULONG)g_LicenseFlags & KBDLAYER_LICENSE_FLAG_GLOBAL_ONLY) == 0) {
        return TRUE;
    }
    return devExt->PersistBinding == KBDLAYER_BINDING_GLOBAL;
#endif
}

// DriverEntryから呼ぶ（制御デバイスの作成の後）。ControlDeviceObjectは作業項目の確保に使う。
// NULLなら（制御デバイスの作成に失敗した場合）再検証はできず、暫定有効の期限で自動的に無効になる。
_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
InitializeLicense(
    _In_opt_ PDEVICE_OBJECT ControlDeviceObject
    );

// Unloadの最初に呼ぶ。タイマー取消 → DPCの完了待ち → 作業項目の完了待ち → 解放。
_IRQL_requires_max_(PASSIVE_LEVEL)
VOID
TeardownLicense(
    VOID
    );

// 再検証IOCTLの実処理。ModeはKBDLAYER_REVALIDATE_*。戻りのStateは、再検証の後のKBDLAYER_LICENSE_STATE_*、
// FlagsはKBDLAYER_LICENSE_FLAG_*（無効なら0）。
_IRQL_requires_max_(PASSIVE_LEVEL)
NTSTATUS
LicenseRevalidate(
    _In_ ULONG Mode,
    _Out_ PULONG State,
    _Out_ PULONG Flags
    );

// AddDeviceから呼ぶ。フリー版なら TRUE: 接続したキーボードを、保存先の設定に関わらず「すべての
// キーボードで共有」（Global）として扱う（保存はしない。サブスクや Pro のキーに替えれば、次に接続した
// ときから、そのキーボードの元の保存先に戻る）。今 VALID ならトークンの制限で、そうでなければ前回 VALID
// だったときの制限（LicenseLastFlags）で決める。値が分からない（以前のドライバから更新した直後など）
// ときは FALSE（保存先は変えず、制限はゲートの側で掛ける）。
_IRQL_requires_max_(PASSIVE_LEVEL)
BOOLEAN
LicenseForcesGlobalBinding(
    VOID
    );

// 今の制限（KBDLAYER_LICENSE_FLAG_*）。ライセンスが実効でなければ0。
_IRQL_requires_max_(DISPATCH_LEVEL)
ULONG
LicenseGetFlags(
    VOID
    );

// 現在の状態（診断用）。KBDLAYER_LICENSE_STATE_*。期限切れの暫定有効はINVALIDとして返す。
_IRQL_requires_max_(DISPATCH_LEVEL)
ULONG
LicenseGetState(
    VOID
    );

#endif // _KBDLAYER_LICENSE_H_
