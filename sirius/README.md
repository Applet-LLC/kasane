# sirius（天狼）

TSF（Text Services Framework）で IME の状態（ON/OFF・変換モード）を読むための、フック用の DLL のソースです。
kasane-tray が、前面のアプリの IME の状態を、IMM32 に加えて TSF でも読むために使います（計画: フェーズ2 で組み込み）。

- 出典: のどか（nodoka）で使っている天狼（sirius）の `sirius_hook`・`include\sirius`・`sdk\getCommonValues`
  （http://www.sirius.spline.tv/wiki/WikiStart ）。
- ライセンス: MIT License, Copyright (C) 2008-2010, MATSUMOTO Reiji。全ファイルの冒頭に表記しています。
  ライセンス全文は `third-party\sirius-MIT-LICENSE.txt`。

## 構成

| フォルダ | 内容 |
|---|---|
| `sirius_hook\` | DLL 本体（x64 のみ）。出力: `sirius\bin\<構成>\sirius_hook_for_kasane_x64.dll` |
| `include\sirius\` | 共通ヘッダ（`commonValues.h` ほか） |
| `sdk\getCommonValues\` | DLL をロードして、共有メモリの IME の状態を表示するサンプル（診断用。元のまま） |

ビルド: `MSBuild sirius\sirius_hook\sirius_hook.vcxproj -p:Configuration=Release -p:Platform=x64`（VS 2022、v143、CRT は `/MT`）。

## 仕組み

`SiriusSetupHook` が、`SetWindowsHookEx` のグローバルフック（`WH_CALLWNDPROCRET` の 1 本）を入れる。
同じデスクトップの GUI スレッドに DLL が読み込まれ、前面のウィンドウがフォーカスを受けたスレッドで、TSF のコンパートメント
（`KEYBOARD_OPENCLOSE`・`INPUTMODE_CONVERSION`・`INPUTMODE_SENTENCE`）に sink を張り、値を共有メモリ（`CcommonValues`）に書く。
別プロセスの TSF の値は、プロセスの外からは読めないため、この方式をとる。

- `DllMain` は何もしない（`DisableThreadLibraryCalls` だけ）。初期化は、最初のフックの呼び出しまで遅らせている。
- フックが見るメッセージは `WM_SETFOCUS` と `WM_IME_SETCONTEXT`・`WM_IME_NOTIFY` だけ。ほかはすぐ次へ渡す。
- TSF の監視はスレッドごとに 1 回。そのスレッドがすでに TSF（`msctf.dll`・ThreadMgr）を使っているときだけ作る（こちらから TSF を起こさない）。
- コンパートメントの値が空でも sink は張る。IME が OFF のあいだは変換モードが空のことがあり、ON にしたときに値が入るのを受け取るため。
  値を読めたコンパートメントだけ「対応あり」（`m_supportTsf*`）にする。空のままのときは、ホストが IMM32 に任せる。
- 共有メモリを開けないプロセス（AppContainer など）は、プロセスごとに 1 回だけ試して、以後は何もしない。
  ホストは共有メモリを、ALL APPLICATION PACKAGES に読み書きを許し、整合性レベルを低にして作る（作れなければ NULL DACL）。
- sink を張ったプロセスでは、DLL を固定する（`GetModuleHandleEx` の PIN）。フックが外れて DLL がアンロードされると、
  TSF が持つ sink のコードが消えるため。そのため、TSF を使うプロセス（Explorer など）には、フックを外しても DLL が残る。

## のどかの元のソースとの違い

取り込みのコミット（元のまま）の後に、次を変えました（変更は `git log -- sirius` で追えます）。

- x64 だけにした（`sirius_hook.vcxproj`）。出力先は `sirius\bin\`。
- 共有メモリ名・登録メッセージ名を kasane 専用にした。のどかへの通知（`nodokaTasktray`）を削除した。
- Explorer の起動の遅延の改善（調査は下記）。`DllMain` の最小化、フックを 1 本に、制御メッセージのコマンド・nature buffer・
  composition の取得（`TsfText`・`TsfEdit`）・ファイルログ・`WH_GETMESSAGE` の削除、TSF の監視の書き直し（スレッドごとに 1 回・
  標準の参照カウント・値が空でも sink）、解除時の待ちを `PostMessage` に。共有メモリの形（`SIRIUS_LAYOUT_VERSION` 1）は変えていない。

## 調査の記録: Explorer の起動の遅延

- 以前の測定は、動いている Explorer で新しい窓が出るまでの時間で、
  `DllMain` の処理を止めても差が出なかった。窓を開く時間と、`explorer.exe` の起動の時間は別。
- 計測（`C:\Users\Public\sirius-timing.on` があるときだけ、`sirius-timing.log` に記録）では、Explorer での
  `WM_SETFOCUS` の処理は 5 秒で約 8000 通・合計 1〜2 ms と軽く、1 通ずつの重さは原因ではない。
- 元の `DllMain` は、ローダーロックの中で `SHGetSpecialFolderLocation(GetDesktopWindow())`・`CreateMutex`・`LoadLibrary("msctf.dll")` を
  呼んでいた（MS の DLL Best Practices で禁止）。Explorer が自分の初期化をしているあいだに注入されると、待ちが起きうる。
  最有力の原因として、これを取り除いた。
- 再起動の測定（2026-12-14）: `explorer.exe` を強制終了してから、新しい Explorer の `Shell_TrayWnd`（通知領域つき）が出るまでを、
  フックなし・旧 DLL・新 DLL で 10 回ずつ、順序をランダムにして測った。テスト用のホストが DLL を読み込んでフックを入れた（トレイはフックなし）。
  各回の 3 秒後に、新しい Explorer のモジュール一覧から、sirius の DLL のパスを確かめた（フックなしは入っていない、旧・新は意図した DLL が入っている。
  例外: 旧 DLL の最初の 1 回は、新 DLL も入っていた）。

  | 条件 | 10 回（ms） | 中央値 | 平均 |
  |---|---|---|---|
  | フックなし | 1602, 1938, 2202, 1552, 1634, 1889, 1657, 2031, 2017, 2085 | 1938 | 1861 |
  | 旧 DLL | 2406, 2296, 1461, 1359, 2134, 2230, 2128, 2248, 1172, 1632 | 2134 | 1907 |
  | 新 DLL | 3544, 2423, 1374, 1935, 2853, 2676, 1159, 1387, 2335, 1257 | 2335 | 2094 |

  フックありは、中央値で 200〜400 ms 遅く見えるが、ばらつき（新 DLL は 1.2〜3.5 秒）の範囲で、新旧 DLL の差も区別できない。
  計画の「約 2 秒の遅延」は再現しなかった。先に 5 回ずつで測った結果（DLL の確認なし）も、同じ傾向だった。
  コールドスタート（ログオン直後）の Explorer は、下の ETW の測定で調べた。

- ログオン直後（2026-12-17、ETW のブートトレース）: トレイの IME の取得方法を「IMM32 のみ」（DLL なし）と
  「TSF を先に、取れなければ IMM32」（新 DLL）に交互に替え、4 回ずつ再起動して記録した（`wpr -boottrace -addboot GeneralProfile`、
  ログオンして 2 分待ってから停止）。のどかは自動起動しない状態。記録は TraceProcessing で読んだ（`xperf -a boot` は、この記録では使えなかった）。
  時刻は、ログオン（userinit.exe の起動）からの経過。

  | 出来事 | DLL なし | 新 DLL |
  |---|---|---|
  | Explorer がスタートアップのアプリを起動し終える（中央値） | 106.5 秒 | 107.3 秒 |
  | kasane-tray の起動 | 127〜165 秒 | 172〜188 秒 |
  | sirius の DLL が Explorer に入る | なし | 174〜193 秒 |

  Windows はスタートアップのアプリを Explorer から 1 つずつ間をあけて起動し、kasane-tray はその最後のほうになる。
  フックが入るのは、Explorer がスタートアップのアプリを起動し終えて 1 分以上たってからなので、ログオン直後の Explorer の立ち上がりは
  DLL では遅れない。新 DLL の条件では、DLL は 34〜45 個のプロセスに入った。
  Explorer の CPU 時間（ログオンから 2 分間）は新 DLL の条件のほうが多めで（中央値 52.9 秒と 41.4 秒）、kasane-tray の起動も遅めだった
  （中央値 177 秒と 160 秒）。どちらも DLL が入る前のことで、理由は分からない。新 DLL の 1 回目は Explorer のプロセスを選び損ねたので、
  スタートアップと CPU の比較から外した。どの回も ETW のイベントの一部が失われていた（主に CPU のスタック）。
- 判断: 利用者が感じるのは、トレイが動いたあとにユーザーが開く Explorer の遅れで、上の再起動の測定の中央値の差（200〜400 ms）が
  それにあたると見る。今回の DLL は、できるだけ軽くしたものであることも踏まえ、ヘルプの「Explorer を開くのが遅く感じられる場合がある」
  という記述は残す（2026-12-17）。

## 調査の記録: かな入力（変換モード）が取れない

- 原因は、コンパートメントが空のときに sink を張らなかったこと。IME が OFF のあいだは変換モードが空のことがあり、
  あとで ON にしても値が更新されず、`m_supportTsfConversion` が偽のまま残った（トレイでは `ConversionUnsupported`）。
- 修正後の実測（.NET の `TextBox` を前面に置き、OFF のまま起動して `VK_IME_ON`/`VK_IME_OFF` を送る）:
  起動時は `supOC=0 supConv=0`、ON にすると `ime=1 conv=0x9 supOC=1 supConv=1` になった。
- ローマ字／かな入力（`TF_CONVERSIONMODE_ROMAN`＝0x10）のビットは、この確認では切り替えていない。IME が TSF に出しているかは未確認
  （出していなければ、DLL では直せない）。

## 既知の不具合・未確認

- Explorer の起動の遅延は、再起動の測定では中央値で 200〜400 ms 遅く見える（ばらつきの範囲）。ログオン直後は DLL が入る前に Explorer が立ち上がる（上記）。
- 32bit（x86）のプロセスには、x64 の DLL は入らない（IMM32 のみ）。
- UWP（電卓など）は、共有メモリを開けるかを、新しい ACL で確かめていない。
