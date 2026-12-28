# VM での撮影(インストーラー、ライセンス、トレイなど)

インストール、アンインストール、ライセンス、トレイ、ドライバが動いた状態のエディタは、ホストでは撮れないので、Windows 11 の VM(HLK クライアント)で撮った(2026-10-22)。ここに、そのときの部品とジョブを残す。再撮影の手順の参考にする。

## 仕組み

1. ホストに、撮影専用の SMB 共有(`kasanevm`)と専用ユーザーを作る。ホストを変更するので、管理者が自分で実行する。
2. VM に、リモート デスクトップ(RDP)でつなぐ。ドライブの共有は使わない(ホストのドライブ全体が見えてしまう)。
3. VM のデスクトップで、共有の `out\agent.ps1` を起動する(Win+R に、`net use` と起動のコマンドを打つ)。`agent.ps1` は、共有の `jobs\*.ps1` を 1 つずつ実行する。
4. インストーラーやエディタは、昇格したウィンドウなので、昇格していないスクリプトからは操作できない。そのため、`jobs` の最初のジョブで、昇格した `agent2.ps1` を起動する(UAC の確認が出る)。以降は、`jobs2\*.ps1` を、昇格した側で実行する。
5. ジョブは、`vmlib.ps1` を読み込み、画面を撮って、共有の `out\img\` に保存する。

`vmlib.ps1` は、`kasane.Tests/UiAutomation/UiaLib.ps1` を、共有の `out\lib\` に置いて使う。

## 注意

- **ライセンスキーは、`<LICENSE_KEY>` に置き換えてある。** 実際に使うときは、撮影用のキーを入れる。サブスクリプションのキーは、画像に写さない(ユーザー名とキーの欄は、`SnapMasked` で塗りつぶす)。
- ライセンス画面には、購入時のメールアドレスが出る。必ず `SnapMasked` で塗りつぶす。
- Windows の設定の画面は、左のプロフィール欄に、アカウント名とメールアドレスが出る。右側の内容だけを切り出す。
- (修正前のトレイの動作。2026-10-22 に修正済み。古い版のトレイで撮り直すときのための記録) RDP のセッションでは、トレイが「操作中のコンソールではない」と判断して、キーボードのリマップを OFF にする。トレイのメニューを撮るときは、設定の「トレイが動いている間だけ、キーのリマップを有効にする」を OFF にしてから、キーボードに適用し直す(`jobs\52-remap-setting-off.ps1`)。
- 以前のテストの設定が残っていると、エディタを開いたときに読み込まれて、適用されてしまう。撮影の前に、`%LOCALAPPDATA%\LayerDriver` と `%LOCALAPPDATA%\applet\kasane` を確かめる(`jobs\45-clean-state.ps1`)。
- 撮影が終わったら、`jobs\70-cleanup.ps1` で、作業用のフォルダを消して、再起動する(ドライバの削除が、再起動後に完了する)。
- ホストの共有は、撮影のあとに、`teardown-share.ps1` で削除する(共有、ユーザー、フォルダ)。

## ジョブの順序

| 番号 | 内容 |
|---|---|
| 10 | 配布物を、VM のローカルにコピーする |
| 13、16〜17 | インストーラーの起動画面と、失敗の画面 |
| 20〜26 | ウィザードの各ページ。設定ファイルの取り込みの警告。インストールの実行 |
| 27 | インストール後の確認(スタートメニュー、サービス、自動起動) |
| 30〜34 | License Manager。エラー、試用版、認証済み(キーは塗りつぶす) |
| 35〜36 | バージョン情報、表示言語の確認、実行中のアプリの一覧 |
| 41、52〜54 | トレイのアイコン、メニュー、レイヤー、一時停止、「準備しています」 |
| 43、48 | キーの入れ替えと適用(クリアしてから) |
| 55 | のどかの設定の取り込み |
| 62 | 閉じるときの確認(管理者) |
| 63、65、66 | アンインストール(OFF、設定の画面、実行) |
| 70 | 後片付け |


## 1.02 の撮り直し（`jobs-1.02\`。日本語と英語）

1.02 で、画面が変わった（版の表記 1.02、エディタのボタンの並び、ろキーの表示「_」、トレイの「設定/エディタ」、インストーラーの「参照...」、使用許諾の見出し）。日本語は変わった分だけ、英語は全画像を撮る。`jobs-1.02\` は、上の表のジョブを、日本語と英語の両方で動くように作り直したもの（言語の切り替えは、`vmlib.ps1` の `T '日本語' 'English'` と、共有の `out\lang.txt`）。上の `jobs\` は、2026-10-22 の記録として残してある。

**まだ VM で動かしていない。** 最初の 1 回は、`results\*.log` を見て、止まったジョブを直しながら進める（画面の文言を、名前で探しているところが多い）。

### 撮る画像

| 言語 | 画像 | 撮るジョブ |
|---|---|---|
| ja、en | `editor-main`、`editor-readonly` | `90-capture-manual`（昇格していない。表示倍率 150%） |
| ja、en | `editor-main-admin` | `91-capture-manual-admin`（昇格。表示倍率 150%） |
| ja、en | `editor-keyboard-list`、`editor-swapped`、`editor-applied` | `48-editor-swap` |
| ja、en | `editor-close-confirm-admin` | `62-close-confirm`（`editor-close-confirm-readonly` は、昇格していないエディタで手動） |
| ja、en | `tray-menu`、`tray-menu-paused`、`tray-layers`、`tray-strip-*` | `53-tray-shots` |
| ja、en | `install-wizard-welcome`、`-license`、`-features`、`-datadir` | `20-wizard-pages` |
| ja、en | `install-wizard-import`、`-import-filled`、`-import-missing`、`-ready` | `22-import-pages` |
| ja、en | `install-wizard-progress`、`-finish` | `26-install` |
| ja、en | `settings-about`、`settings-language-restart` | `35-about-language` |
| ja、en | `uninstall-off-raw`（`uninstall-off` の元） | `63-uninstall-off` |
| en のみ | `install-launcher`、`install-launcher-failed` | `13-launcher` |
| en のみ | `license-input`、`license-error`、`license-trial`、`license-activated` | `30`〜`32` |
| en のみ | `tray-starting`、`apprules-picker`、`nodoka-import`、`nodoka-result`、`uninstall-confirm` | `54`、`36`、`55`、`66` |
| en のみ | `90`・`91` の、残りの画面（`-Only` を付けない） | `90-capture-manual`、`91-capture-manual-admin` |

日本語で、リポジトリの画像に置き換えるのは、1.02 で見た目が変わった次の 15 枚（と、そこから作る派生画像 3 枚）だけ: `editor-main`、`editor-readonly`、`editor-main-admin`、`editor-keyboard-list`、`editor-swapped`、`editor-applied`、`editor-close-confirm-admin`、`editor-close-confirm-readonly`（手動）、`tray-menu`、`tray-menu-paused`、`tray-layers`、`install-wizard-license`、`install-wizard-datadir`、`settings-about`、`uninstall-off-raw`。派生画像は、`editor-main-labeled`、`editor-statusbar`、`uninstall-off`。
同じジョブが、ほかの画像も撮るが、日本語では置き換えない（`install-launcher` など、1.02 で変わっていないため）。`uninstall-apps` と `uninstall-apps-menu` は、Windows の設定の画面なので、英語のヘルプも日本語の画像を使う（`65-apps-shot` は、日本語のときだけ撮る）。

撮ったあとに、ホストで作る派生画像: `pwsh docs/manual/annotate-images.ps1 -Lang <言語>` が、`editor-main-labeled`、`editor-statusbar`、`tray-icons`、`uninstall-off`、`license-diagnostics` を作る。editor-main の座標は、1902x891（表示倍率 150%）の画像に合わせてある。

### 準備

ホストでは、昇格した PowerShell で、`setup-share.ps1` を実行する。`C:\kasanevm` に、撮影専用の共有 `kasanevm`（専用ユーザーだけがアクセスできる。ドライブ全体は公開しない）と、`out\` などのフォルダを作り、下の表のファイルのうち、スクリプト類を置く。専用ユーザーのパスワードは、最後に 1 回だけ表示する（保存しない）。ジョブの中の、ホストのアドレス（`100.64.1.22`）は、実際のアドレスに置き換えて写す（リポジトリのファイルは変えない）。撮影が終わったら、`teardown-share.ps1` で、共有とユーザーを消す（`-RemoveFolder` でフォルダも消す）。

```
.\setup-share.ps1 -DistFolder <1.02 の配布物のフォルダ>
```

**配布物は、1.02 でビルドし直したものを使う。** `setup\dist\kasane-subscription` に、以前のビルド（Install-kasane.exe が 1.0.0.0、使用許諾が 1.01）が残っていることがある。

共有の `out\` には、次が置かれる（`setup-share.ps1` が置かないものは、手で置く）。

| 場所 | 中身 |
|---|---|
| `lib\vmlib.ps1` | このフォルダの `vmlib.ps1` |
| `lib\UiaLib.ps1`、`lib\Capture-Manual.ps1` | `kasane.Tests\UiAutomation\` の同名のファイル |
| `dist\` | 1.02 の配布物（Subscription 版: `Install-kasane.exe`、`KasaneSetup-ja-JP.msi`、`KasaneSetup-en-US.msi`） |
| `keys\trial.txt`、`subscription.txt`(無効なキーは、`30` に偽のキーを書いてある) | 撮影用のキー（1 行に、キーだけ）。スクリプトにも、画像にも、キーは残さない（License Manager の画像は、塗りつぶす） |
| `lang.txt` | `ja` か `en`（無ければ `ja`） |
| `only.txt`（任意） | `90`・`91` で撮る画面の前方一致（カンマ区切り）。無ければ、日本語は変わった分だけ、英語は全部 |

画像は、`out\img\<言語>\` に保存される。

### 手順

1. VM を、何も入っていない状態にする（以前の kasane を、アンインストールして、再起動済み）。表示倍率は、100%。
2. `out\lang.txt` に、`ja` か `en` を書く。
3. 昇格したエージェント（`agent2.ps1`）で、`10`、`13`、`20`、`22`、`26`、`28` を、`out\jobs2\` に 1 つずつ入れて実行する（名前順に動く。止まったら、ログを見て直す）。
4. 表示倍率を 150% にして、昇格していないエージェント（`agent.ps1`）で、`90-capture-manual` を、`out\jobs\` に入れて実行する。
5. `agent2.ps1` で、`91-capture-manual-admin` を実行する。表示倍率を 100% に戻す。
6. `agent2.ps1` で、`30`〜`32`（License Manager）、`35`、`36`、`41`、`45`、`48`、`53`、`54`、`55`、`62`、`63`、`65`、`66` を順に実行する。
7. `70-cleanup` で、後片付けと再起動をする。
8. ホストで、`out\img\<言語>\` から、上の表の画像を、`docs/manual/img/<言語>/` へ写し、`annotate-images.ps1` を実行する。画像を見て、個人情報（アカウント名、メールアドレス、キー、デバイス ID）が写っていないことを確かめる。

英語の画像ができたら、原稿（`src/en/*.md`）の `../img/ja/…` を `../img/en/…` に変える（撮っていない画像は、日本語のまま）。

## 1.03 の撮り直し（`jobs-1.03\`。日本語と英語）

1.03 で、エディタのタイトルバーの版（1.03）と、設定ダイアログのタブの並び（「文字入力の速さ」と「優先キーボード」が増えて 2 段になった）が変わったので、`90`・`91` の画面は、日本語も英語もすべて撮る。License Manager（版の表示、評価版の表記、「別のキーを入れる」）、バージョン情報（ライセンスの版と「License Manager を開く」）、インストーラー（製品名「かさね」、新しい使用許諾）も撮り直す。

`Capture-Manual.ps1` に足した画面（2026-12-02。ホストの Debug ビルドで動くことを確かめた）:

| 画像 | 内容 |
|---|---|
| `settings-typing` | 設定の「文字入力の速さ」タブ |
| `settings-priority`、`settings-priority-admin` | 設定の「優先キーボード」タブ。管理者のほうは、方式を「優先順位」にした状態（保存はしない） |
| `helper-text` | ヘルパー動作の「文字列を入力する」（日付・時刻を挿入、入力のあとも OFF のままにする） |
| `keyoverride-editor`（撮り方を変えた） | レイヤーを 2 枚足し、Ctrl+L → Ctrl+PageUp をレイヤー 2 に限った例。適用はしない |
| `impexp-import-offset` | 同梱の Emacs の設定例を読み込んだ状態（読み込み先の先頭レイヤー） |
| `impexp-import-layer` | レイヤー 1 枚のファイル（撮影用に、設定フォルダに作る）を選んだ状態（行き先） |

`Capture-Manual.ps1` には `-DataDir` を足した（撮影中の設定フォルダ。既定は `C:\kasane-data`。ホストで試すときに、別のフォルダを使う）。

### 1.02 との違い

- VM には、1.03 がインストール済みの状態から始める。インストーラーとアンインストールの画面は、最後に撮る（終わると、1.03 が入った状態に戻る）。
- `05-backup-vm-state`（新規。昇格）: 撮影の前に、VM の設定フォルダと、ドライバの設定（`HKLM\SYSTEM\CurrentControlSet\Services\kbdlayer\Parameters`）を、`C:\kasane-vm-backup\<日時>` へ退避する。`45` がエディタとドライバの設定を初期化し、`30`・`31b`・`32` がライセンスの状態を消すため。撮影のあとに戻すときは、設定フォルダを写し戻し、`.reg` を読み込んで再起動する。ライセンスは、使っていたキーで認証し直す。
- `31b-license-free`（新規）: フリー版のキーで認証した状態（`license-free`）。`keysree.txt` が無ければ飛ばす。`32`（サブスク）の前に流し、残りはサブスクの状態で撮る。
- `35`: バージョン情報のライセンスの版は、サービスに聞いてから出るので、4 秒待ってから撮る。
- `90`・`91`: 既定で、すべての画面を撮る（`only.txt` があれば、それに従う）。
- `setup-share.ps1` は、`-Jobs`（既定 `jobs-1.03`）で、写すジョブのフォルダを選ぶ。

### 撮ってみてわかったこと（2026-12-02）

- `30`〜`32` は、最後に License Manager を閉じる。開いたままだと、あとの `90` の画面に重なって写る（エディタの画像に、メールアドレスが写った）。`90` は、License Manager が開いていたら止まる。
- 表示倍率を変えたら、VM を再起動するか、サインアウトしてから、エージェントを起動し直す。起動したときの倍率のまま動くので、画面の大きさを取り違える。Windows Installer の画面（インストーラーとアンインストール）も、サインインしたときの倍率で出る。100% に戻したあとに再起動しないと、1.5 倍の大きさで写る。
- VM の画面は 1920x1080 より大きくできない。150% だと、縦に長いウィンドウ（設定のエクスポート／インポート、KLE から追加）の下がタスクバーに隠れる。`90` の前に `92-taskbar-autohide`（タスクバーを自動で隠し、カーソルを右端に置く）を、後に `92b-taskbar-show` を実行する。
- NICOLA の表は、タスクバーを隠しても入らない（高さ 1097）。ホストで、昇格していない PowerShell から `Capture-Manual.ps1 -Lang <言語> -Only nicola-editor -Exe <Release の kasane.exe>` で撮る（`runas /trustlevel:0x20000` で昇格を外せる）。ホストで撮るのは、キーボードとパスが写らない画面だけにする。初期化（`impexp-clear`）にはホストのキーボードの名前とデバイス ID が、Emacs の設定例（`impexp-import-offset`）にはリポジトリのパス（ユーザー名を含む）が写る。
- `65` の Windows の設定は、全画面で開くので、撮ったあとに、1.02 の画像と同じくらいの範囲に切り抜いた。
- 英語の撮影のあとは、表示言語が English のまま残る。日本語で撮り直すときは、先に `28` を実行する。
- インストールの完了画面が開いたままだと、`35` などが、題名が「かさね」で始まるそのウィンドウをエディタと取り違える。`26` のあとは再起動する。

### 手順

1. ホストで、昇格した PowerShell から `setup-share.ps1 -DistFolder <1.03 の配布物>` を実行する。
2. 共有の `out\keys\` に、`trial.txt`、`free.txt`、`subscription.txt`（1 行にキーだけ）を置く。評価版のキーは、VM で 1 回有効にする。
3. VM を起動し、リモート デスクトップでつなぐ。表示倍率は 100%。`out\lang.txt` に `ja` か `en` を書く。
4. 昇格したエージェント（`agent2.ps1`）で、`05`、`28`、`45`、`30`、`31`、`31b`、`32`、`35`、`36`、`41`、`48`、`53`、`54`、`55`、`62`、`63` を順に実行する。
5. 表示倍率を 150% にして、昇格していないエージェント（`agent.ps1`）で `90` を実行する。続けて `agent2.ps1` で `91` を実行する。表示倍率を 100% に戻す。
6. `agent2.ps1` で、`65`、`66`（アンインストール）を実行し、VM を再起動する。
7. 再起動のあと、`agent2.ps1` で、`10`、`13`、`20`、`22`、`26` を実行する（インストーラーの画面。終わると 1.03 が入る）。再起動する。
8. 英語でも撮るときは、`lang.txt` を `en` にして、4〜7 を繰り返す（`05` と `45` は、2 回目は要らない）。
9. 作業用のフォルダを消す。1.03 では、`71-cleanup-1.03`（昇格）を実行する。`05` の退避から設定フォルダとドライバの設定を戻し、作業用のフォルダと、共有の資格情報（cmdkey）を消して、再起動する。kasane は消さない。退避（`C:\kasane-vm-backup`）は残るので、要らなくなったら手で消す（1.02 の `70-cleanup` は、`C:\kasane-dist` などと、撮影中に作った設定フォルダを消して、再起動する。VM の設定を戻すなら、その前に `05` の退避から戻す）。
10. ホストで、`out\img\<言語>\` の画像を `docs/manual/img/<言語>/` へ写し、`annotate-images.ps1` を実行する。個人情報（アカウント名、メールアドレス、キー、デバイス ID）が写っていないことを、1 枚ずつ確かめる。新しい画像は、原稿に入れる。撮影が終わったら、`teardown-share.ps1` で共有とユーザーを消す。

## 1.04 の撮り直し（2026-12-28。日本語と英語）

「チャタリング防止...」のボタンが付いたので、`editor-keyboard-list`、`editor-swapped`、`editor-applied`、`uninstall-off` を撮り直した。ジョブは `jobs-1.03\` のものを使い、`05`、`28`、`45`、`48`、`63` の順に流した。表示倍率は 125%。

- 1.04 から、表示言語は `_config\tray.json` に書く。`28` を直した。
- `71-cleanup-1.03` は、`C:\kasane-dist` なども消す。VM に元からあるときは使わず、`05` の控えから、設定フォルダとドライバの設定だけを戻す。
- 使用許諾の画面（`install-wizard-license`）は、ホストで撮った。MSI の写しの ProductCode とパッケージコードを変えてから開く。変えないと、インストール済みのかさねの「変更、修復、削除」の画面が出る。
