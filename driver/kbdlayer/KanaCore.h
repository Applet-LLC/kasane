// Copyright (c) 2026 Applet LLC
// SPDX-License-Identifier: Apache-2.0

/*
  kbdlayer/KanaCore.h

  かな配列エンジンの判定（docs/KANA-ENGINE.md）。NicolaCore と同じく、ロック・タイマー・
  送出を持たない純粋な状態機械で、driver/KanaCoreTest（ユーザーモードのテスト EXE）でも
  同じソースをビルドする。

  判定の方式は 2 つ（KBDLAYER_KANA_HEADER.Mode）:
  - 押下式: NICOLA の規格の判定（NicolaCore）で「文字キー」か「文字キー＋親指キー」の組を決め、
    表を引く。
  - 離鍵式: DvorakJ の 3 段の判定（離鍵キーの一覧、時間の窓、打鍵の列の引き当て）。

  どちらも、組を決めた後は同じ「打鍵の列の引き当て」（状態 × キーの組 → 出力と次の状態）を通る。

  呼び出し規約:
  - ブロブを KanaCoreValidate で検証してから KanaCoreBind で KANA_CORE_TABLE を作る。
    KANA_CORE_TABLE はブロブを指すだけなので、ブロブは判定を止めるまで解放しない。
  - キーイベントごとに KanaCoreOnKey、期限の時刻に KanaCoreOnTimeout を呼ぶ。
    時刻はミリ秒の単調増加カウンタ。
  - 結果の Items を先頭から処理し、Deadline が 0 でなければその時刻にタイマーを張り直す。
    Items の末尾が KANA_OUT_PASS なら、今回の生イベントを通常経路へ流す。
*/

#ifndef _KBDLAYER_KANA_CORE_H_
#define _KBDLAYER_KANA_CORE_H_

#include "NicolaCore.h"

#ifdef __cplusplus
extern "C" {
#endif

// 出力の種類
#define KANA_OUT_ENTRY     1 // 項目 Value の出力の手順を送る
#define KANA_OUT_TAP_MAKE  2 // 押下式の親指キーの単独打鍵キー Value（Enc16）を押下する
#define KANA_OUT_TAP_BREAK 3 // 同じく解放する
#define KANA_OUT_PASS      4 // 今回の生イベントを通常経路へ流す（常に末尾）

typedef struct _KANA_CORE_OUTPUT {
    UCHAR  Type;  // KANA_OUT_*
    UCHAR  Reserved;
    USHORT Value; // ENTRY: 項目の番号 / TAP_*: スキャンコード
} KANA_CORE_OUTPUT, *PKANA_CORE_OUTPUT;

#define KANA_CORE_MAX_OUTPUTS 64

typedef struct _KANA_CORE_RESULT {
    ULONG Count;
    KANA_CORE_OUTPUT Items[KANA_CORE_MAX_OUTPUTS];
    ULONGLONG Deadline; // 次に KanaCoreOnTimeout を呼ぶ時刻（ms）。0 = タイマー不要
} KANA_CORE_RESULT, *PKANA_CORE_RESULT;

// 検証済みのブロブを指す表。KanaCoreBind が作る。
typedef struct _KANA_CORE_TABLE {
    const KBDLAYER_KANA_HEADER* Header;
    const KBDLAYER_KANA_KEY*    Keys;
    const KBDLAYER_KANA_ENTRY*  Entries;
    const KBDLAYER_MACRO_STEP*  Steps;
    ULONG Mode;
    ULONG Flags;
    ULONG TermMs;        // 既定値に置き換え済み
    ULONG RatioPercent;  // 同上
    ULONG RepeatDelayMs; // 同上
    UCHAR ThumbKey[2];   // 押下式の親指キーの番号（NICOLA_SIDE_*。無ければ KBDLAYER_KANA_NO_KEY）
    NICOLA_CORE_PARAMS NicolaParams;
} KANA_CORE_TABLE, *PKANA_CORE_TABLE;

#define KANA_CORE_MAX_HELD   16 // 離鍵式: 押している離鍵キーの一覧の上限
#define KANA_CORE_MAX_WINDOW 4  // 離鍵式: 時間の窓に溜めるキーの上限（組は 3 キーまでなので足りる）

typedef struct _KANA_CORE_HELD {
    UCHAR     Key;  // キーの表の番号
    BOOLEAN   Used; // 組に使った（離しても何も渡さない）
    ULONGLONG DownTime;
} KANA_CORE_HELD;

typedef struct _KANA_CORE_STATE {
    // 打鍵の列の引き当て: 前置キーの途中の状態
    UCHAR SeqState;

    // 時間の窓（離鍵式）
    UCHAR     WindowCount;
    UCHAR     WindowKey[KANA_CORE_MAX_WINDOW];
    ULONGLONG WindowTime[KANA_CORE_MAX_WINDOW];

    // 離鍵キーの一覧（離鍵式）。押した順。
    UCHAR          HeldCount;
    KANA_CORE_HELD Held[KANA_CORE_MAX_HELD];
    // 保留したキー（基準時より後に押されたキーがあるうちに離した離鍵キー）
    BOOLEAN   DeferredValid;
    UCHAR     DeferredKey;
    ULONGLONG DeferredTime;
    ULONGLONG LastEventTime;

    // このエンジンが押下を飲み込んだキー（離鍵式。押下式は Nicola.OwnedDown を使う）
    UCHAR OwnedDown[96];

    // 押下式の判定
    NICOLA_CORE_STATE Nicola;

    ULONGLONG Deadline;
} KANA_CORE_STATE, *PKANA_CORE_STATE;

// ブロブの検証。長さ、上限、並び、参照先、各キーの MaxChord を確かめる。
BOOLEAN
KanaCoreValidate(
    _In_reads_bytes_(Length) const VOID* Blob,
    _In_ ULONG Length
    );

// 検証済みのブロブから表を作る。
VOID
KanaCoreBind(
    _In_ const VOID* Blob,
    _Out_ PKANA_CORE_TABLE Table
    );

// スキャンコードからキーの表の番号を引く。無ければ KBDLAYER_KANA_NO_KEY。
UCHAR
KanaCoreFindKey(
    _In_ const KANA_CORE_TABLE* Table,
    _In_ USHORT ScanCode
    );

VOID
KanaCoreInit(
    _Out_ PKANA_CORE_STATE State
    );

// Bypass = TRUE: 表にあるキーでも判定を迂回する（修飾キーの押下中など）。
VOID
KanaCoreOnKey(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ USHORT ScanCode,
    _In_ BOOLEAN IsBreak,
    _In_ BOOLEAN Bypass,
    _In_ ULONGLONG NowMs,
    _Out_ PKANA_CORE_RESULT Result
    );

VOID
KanaCoreOnTimeout(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _In_ ULONGLONG NowMs,
    _Out_ PKANA_CORE_RESULT Result
    );

// 判定を打ち切る（レイヤーを抜けた・設定変更など）。窓に溜めたキーを引き、押下送出済みの
// 単独打鍵キーを解放してから、状態を初期化する。押している離鍵キーは何も出さずに捨てる。
VOID
KanaCoreReset(
    _Inout_ PKANA_CORE_STATE State,
    _In_ const KANA_CORE_TABLE* Table,
    _Out_ PKANA_CORE_RESULT Result
    );

// このエンジンが押下を飲み込み、まだ解放が届いていないキーを 1 つずつ返す（Reset の前に、
// 解放を捨てる記録へ移すため）。*Cursor は 0 から始め、TRUE の間繰り返す。
BOOLEAN
KanaCoreNextOwned(
    _In_ const KANA_CORE_STATE* State,
    _Inout_ PULONG Cursor,
    _Out_ PUSHORT ScanCode
    );

// 旧形式の NICOLA のブロブ（KBDLAYER_NICOLA_HEADER と KeyCount 個の KBDLAYER_NICOLA_KEY_ENTRY）を、
// 押下式のかな配列のブロブに変える。Out が NULL なら、*Written に要るバイト数だけを返す。
// 旧形式として正しくないとき、Out が足りないときは FALSE。変換の結果は KanaCoreValidate を通る。
// 物理キー × 3 面（単独・親指左・親指右）の各出力が、{文字キー} と {文字キー, 親指キー} の項目になる。
// 出力の無い面は項目を作らない（判定の結果は旧形式と同じく、何も送らない）。
#define KANA_CORE_MAX_FROM_NICOLA_BYTES \
    (sizeof(KBDLAYER_KANA_HEADER) + \
     (KBDLAYER_NICOLA_MAX_KEYS + 2) * sizeof(KBDLAYER_KANA_KEY) + \
     (KBDLAYER_NICOLA_MAX_KEYS * KBDLAYER_NICOLA_PLANE_COUNT) * sizeof(KBDLAYER_KANA_ENTRY) + \
     (KBDLAYER_NICOLA_MAX_KEYS * KBDLAYER_NICOLA_PLANE_COUNT * KBDLAYER_NICOLA_MAX_STEPS) * sizeof(KBDLAYER_MACRO_STEP))

BOOLEAN
KanaCoreFromNicola(
    _In_reads_bytes_(NicolaLength) const VOID* Nicola,
    _In_ ULONG NicolaLength,
    _Out_writes_bytes_opt_(OutLength) VOID* Out,
    _In_ ULONG OutLength,
    _Out_ PULONG Written
    );

#ifdef __cplusplus
}
#endif

#endif // _KBDLAYER_KANA_CORE_H_
