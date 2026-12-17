// 天狼（sirius）: MIT License, Copyright (C) 2008-2010, MATSUMOTO Reiji
#pragma once
#include <windows.h>
#include <sirius/commonValues.h>

// いまのスレッドの TSF のコンパートメント（OPENCLOSE・CONVERSION・SENTENCE）を監視して、フォーカスのスレッドの値を共有メモリに書く。
// スレッドごとに 1 回だけ作る（フォーカスのたびに作り直さない）。このスレッドが TSF を使っていなければ、何もしない
// （TSF を新しく起こさない）。

// フォーカスを受けたスレッドの値を、共有メモリに書く。必要なら、このスレッドの監視を（まだなら）始める。
void tsfOnFocus(CcommonValues* pCv);

// IME のメッセージのとき。このスレッドの監視が未完了なら、もう一度試す。
void tsfRetryIfIncomplete(CcommonValues* pCv);
