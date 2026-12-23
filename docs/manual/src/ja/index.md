<div class="banner"><img src="../img/ja/editor-main-admin.png" alt="かさねのエディタの画面"></div>

<div class="title-row">
<h1 id="kasane">かさね ヘルプ</h1>
<img src="../assets/about.png" alt="かさね">
</div>

kasane（かさね）は、Windows のキーボードの割り当てを変えるツールです。キーの入れ替え、レイヤーの切り替え、長押しとタップで動作を変える Mod-Tap や Layer-Tap、マクロ、親指シフト（NICOLA）などを、キーボードごとに設定できます。

このヘルプは、画面の図を見ながら、インストールからアンインストールまでの全機能を説明します。

## 動作環境

- Windows 11 25H2（x64 または ARM64）
- インストールのための管理者権限
- インターネット接続。アクティベートのときと、サブスクとフリー版では約24時間ごとに、ライセンス管理サービスがライセンスサーバー(Applet LLC が運営)へ接続し、ライセンスが有効かどうかを確認します。直近の確認結果を使うので、ネットワークに接続できなくても、最大7日間はオフラインのまま使えます。Pro は、アクティベートのあとは接続しません。

## はじめての方へ

1. [インストール](01-install.html)して、再起動します。
2. [ライセンスの認証](03-license.html)をします。
3. [エディタの基本画面](05-editor-basics.html)で、キーボードを選び、キーを入れ替えて、キーボードに適用します。
4. 困ったときのために、[緊急解除](07-emergency.html)と[アンインストール](02-uninstall.html)の手順を先に見ておくと安心です。

## 名称とファイル名

| 部品 | 名前 | ファイル、場所 |
|---|---|---|
| 製品名 | かさね（kasane） | インストール先は `C:\Program Files\applet\kasane` |
| エディタ | kasane | `kasane.exe`（`keymap-gui` フォルダ） |
| トレイ（常駐） | kasane-tray | `kasane-tray.exe`（`tray` フォルダ。ログオン時に自動起動）。UI アクセスのない版は `kasane-tray-nua.exe`（手動で起動する） |
| デバイスドライバ | kbdlayer | `kbdlayer.sys`（内部名とサービス名は `kbdlayer`。`kbdlayer` フォルダ） |
| ライセンス管理（License Manager） | kasane-license | `kasane-license.exe`（`license-gui` フォルダ） |
| ライセンスサービス | kasaneLicenseSvc（表示名 kasane License Service） | `kasane-license-svc.exe`（`license-svc` フォルダ）。ライセンスの記録は `%ProgramData%\kbdlayer-license` |
| ドライバの管理ツール | DriverManager | `DriverManager.exe`（インストール先の直下） |
| コマンド版の設定ツール | KeymapTool | `KeymapTool.exe`（インストール先の直下）。使い方は [18. KeymapTool とサンプル](18-keymaptool.html) |
| インストーラー | Install-kasane | `Install-kasane.exe`、`KasaneSetup-ja-JP.msi`、`KasaneSetup-en-US.msi` |
| ヘルプ | | `manual\ja\index.html`（インストール先の直下。エディタの **ヘルプ** と、トレイのメニューの **ヘルプ** から開く） |
| 設定の保存先 | | `%LOCALAPPDATA%\applet\kasane`（環境変数 `KASANE` で変えられる） |

## やりたいことから探す

| やりたいこと | 見る章 |
|---|---|
| インストールする。設定の保存先を決める | [1. インストール](01-install.html) |
| 以前の設定を、インストールのときに取り込む | [1. インストール](01-install.html)、[14. エクスポート／インポート](14-import-export.html) |
| アンインストールする | [2. アンインストール](02-uninstall.html) |
| ライセンスを認証する。評価版やフリー版を使う。別のキーに入れ替える | [3. ライセンスの認証](03-license.html) |
| 一時的にキーの入れ替えを止める | [4. トレイ](04-tray.html)（一時停止）、[5. エディタの基本画面](05-editor-basics.html)（OFF） |
| キーを入れ替える | [5. エディタの基本画面](05-editor-basics.html)、[12. キーリマップ設定の例](12-recipes.html) |
| 別のキーボードを使う（配列を追加する） | [5. エディタの基本画面](05-editor-basics.html)（KLE から追加） |
| 画面に出る印（ON、未適用、閲覧専用、H、T など）の意味を知る。画面ごとの説明を見る | [5. エディタの基本画面](05-editor-basics.html)（状態の印、キーボード図の見方、ヘルプを開く） |
| 設定したのに、違うキーが入れ替わる | [6. キャリブレーション](06-calibration.html) |
| 設定を間違えて、キーボードから入力できなくなった | [7. 緊急解除](07-emergency.html) |
| 短く押したときと、長押ししたときで、動作を変える | [8. キーの割り当て](08-key-assign.html)、[12. キーリマップ設定の例](12-recipes.html) |
| キーを押している間だけ、別のキー配置にする | [8. キーの割り当て](08-key-assign.html)（レイヤー）、[12. キーリマップ設定の例](12-recipes.html) |
| 決まったキーの並びを、1 つのキーで出す | [9. マクロ・コンボ・タップダンス・キー置換](09-advanced.html)（マクロ） |
| 2 つのキーの同時押しで、別のキーを出す | [9. マクロ・コンボ・タップダンス・キー置換](09-advanced.html)（コンボ） |
| Ctrl+◯◯ のような組み合わせを、別の動作にする | [9. マクロ・コンボ・タップダンス・キー置換](09-advanced.html)（キー置換）、[12. キーリマップ設定の例](12-recipes.html) |
| 1 回押しただけで 2 回入力されるキーを直す | [9. マクロ・コンボ・タップダンス・キー置換](09-advanced.html#debounce)（チャタリング防止） |
| 日本語入力（IME）に合わせて、キー配置を切り替える。親指シフトを使う | [10. IME 連動とかな配列](10-ime-nicola.html) |
| キーで、プログラムを起動する。文字列を入力する | [11. ヘルパー動作とアプリ別レイヤー](11-helper-apprules.html) |
| アプリごとに、キー配置を変える。ゲームの間だけ止める | [11. ヘルパー動作とアプリ別レイヤー](11-helper-apprules.html) |
| 画面の色や表示言語を変える | [13. 設定ダイアログ](13-settings.html) |
| 設定をバックアップする。別のパソコンへ移す | [14. エクスポート／インポート](14-import-export.html)、[15. バックアップと移行](15-backup-migrate.html) |
| コマンドで設定する。サンプルのキーマップを使う | [18. KeymapTool とサンプル](18-keymaptool.html) |
| のどか（nodoka）の設定を使う | [14. エクスポート／インポート](14-import-export.html) |
| うまく動かない。ログを見たい | [16. トラブル対応、既知の制限など](16-reference.html) |
| ほかのリマップツールとの違いを知りたい | [17. よくある質問](17-faq.html) |
| 1.00 からの変更点を見る | [19. README、来歴](19-readme.html) |
| 使用許諾や、同梱しているソフトウェアのライセンスを確かめる | [20. 使用許諾](20-terms.html)、[21. サードパーティノーティス](21-third-party.html) |

## 章の案内

| 章 | 内容 |
|---|---|
| [1. インストール](01-install.html) | インストーラーの画面、設定フォルダの指定、設定ファイルの取り込み |
| [2. アンインストール](02-uninstall.html) | 手順、削除されるもの、残るもの |
| [3. ライセンスの認証](03-license.html) | License Manager、4 種類のライセンスキー（フリー版、評価版、サブスク、Pro） |
| [4. トレイ](04-tray.html) | 常駐するアイコン、一時停止、レイヤーの手動切り替え |
| [5. エディタの基本画面](05-editor-basics.html) | 画面の各部、状態の印、キーボード図の見方、キーの入れ替え、適用と OFF、割り当ての一覧 |
| [6. キャリブレーション](06-calibration.html) | キーの実測、入力確認 |
| [7. 緊急解除](07-emergency.html) | 誤った設定で入力できなくなったときの解除 |
| [8. キーの割り当て](08-key-assign.html) | 割り当ての画面、レイヤー、Mod-Tap、Layer-Tap |
| [9. マクロ・コンボ・タップダンス・キー置換](09-advanced.html) | 各エディタの使い方 |
| [10. IME 連動とかな配列](10-ime-nicola.html) | IME に合わせたレイヤーの切り替え、親指シフトと DvorakJ のかな配列 |
| [11. ヘルパー動作とアプリ別レイヤー](11-helper-apprules.html) | プログラムの起動、文字列の入力、前面のアプリに合わせた切り替え |
| [12. キーリマップ設定の例](12-recipes.html) | よくある設定を、手順つきで紹介する |
| [13. 設定ダイアログ](13-settings.html) | 全般、機能、タイミングなど各タブ |
| [14. エクスポート／インポート](14-import-export.html) | 設定の書き出し、読み込み、のどかの設定の取り込み |
| [15. バックアップと移行](15-backup-migrate.html) | 設定の置き場所、別のパソコンへの移行 |
| [16. トラブル対応、既知の制限など](16-reference.html) | トラブル対応、既知の制限、コマンドライン、環境変数、ログ |
| [17. よくある質問](17-faq.html) | 低レベルキーフックを使うリマップツールとの違い |
| [18. KeymapTool とサンプル](18-keymaptool.html) | コマンドで設定する手順、サンプルのキーマップ、キーボードIDの算出方法 |
| [19. README、来歴](19-readme.html) | インストール先にある README と、版ごとの変更点（来歴） |
| [20. 使用許諾](20-terms.html) | インストール先にある使用許諾契約書 |
| [21. サードパーティノーティス](21-third-party.html) | 同梱しているソフトウェアのライセンス |
