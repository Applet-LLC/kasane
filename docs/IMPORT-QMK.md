# QMK の取り込み・書き出し

QMK のキーボードの keymap.json を kasane に取り込み、kasane の設定を keymap.json と keymap.c 一式（keymap.c・config.h・rules.mk）に書き出せる（2026-12-17 に追加）。
使い方は、マニュアル 14 章「QMK の keymap.json・keymap.c」。ここには、作りと決めごとを書く。キーコードの対応と、変換できない理由は [QMK-KEYCODES.md](QMK-KEYCODES.md)、ブリッジとの約束は [QMK-BRIDGE-PROTOCOL.md](QMK-BRIDGE-PROTOCOL.md)。

## ライセンスの隔離（最初に守ること）

kasane は Apache-2.0、QMK は GPLv2（以降）で、両立しない。そこで次を守る。

| 範囲 | QMK のソース・データを読むこと | ライセンス | 置き場所 |
|---|---|---|---|
| kasane 本体（C#） | **しない**。使ってよいのは、公開ドキュメント（docs.qmk.fm）にある形式とキーコード名（インターフェースとしての名前・事実）だけ。文章やコードは写さない | Apache-2.0 | このフォルダ |
| ブリッジ（`kasane-qmk-bridge.exe`） | してよい（QMK の Python のライブラリを使う、など） | GPL-2.0-or-later | **別のローカルフォルダ** `C:\Users\applet\Documents\GitHub\kasane-qmk-bridge`（kasane のフォルダの外。kasane.sln にもインストーラーにも入れない） |
| 両者の通信 | コマンドライン引数、標準出力の JSON、終了コード | プロトコルは kasane 側の文書（Apache-2.0） | [QMK-BRIDGE-PROTOCOL.md](QMK-BRIDGE-PROTOCOL.md) |

- **DLL・ライブラリとしてのリンクは使わない。** プロセスを起動するだけ。
- kasane に、QMK のキーボード情報（info.json の中身など）を同梱しない。利用者の PC で、実行時に読むだけ。
- 試験のフィクスチャは、架空のキーボード（`kasane_test/mini`）を手で書いたもの。qmk_firmware のファイルは写さない。
- 書き出した keymap.c などには、QMK のコードを含めない（kasane が組み立てた文字列だけ）。先頭の `SPDX-License-Identifier: GPL-2.0-or-later` は、QMK に入れてビルドしたファームウェアが GPL になるためで、外せる。
- ブリッジの exe を渡すときは、同じ版のソースも一緒に渡す（GPL）。この PC では git が使えないので、ブリッジは新しいフォルダに保存するだけにし、版は `CHANGELOG.md` と `__version__` で管理する。

## ファイル

| ファイル | 役目 |
|---|---|
| `kasane/Import/Qmk/QmkKeycodes.cs` | キーコードの対応表と、変換（意味を経由する）。表の各行に、状態・理由・確認元を持たせる |
| `kasane/Import/Qmk/QmkKeycodeDoc.cs` | 表から [QMK-KEYCODES.md](QMK-KEYCODES.md) の表を作る（試験が、コードと文書の一致を確かめる） |
| `kasane/Import/Qmk/QmkKeymapJson.cs` | keymap.json の読み書き（keyboard・keymap・layout・layers・macros・host_language） |
| `kasane/Import/Qmk/QmkBoardMap.cs` | 位置 → 物理キーの対応表 |
| `kasane/Import/Qmk/QmkImporter.cs` | 取り込み |
| `kasane/Export/Qmk/QmkJsonExporter.cs` | keymap.json の書き出し（キーの並びの計算は、keymap.c と共通） |
| `kasane/Export/Qmk/QmkCExporter.cs` | keymap.c・config.h・rules.mk の書き出し |
| `kasane/Interop/QmkBridgeClient.cs` | ブリッジの起動と、出力の検証 |
| `kasane/Views/QmkBoardMapPanel.cs` | 取り込み・書き出しの画面の「位置の対応」の部品 |
| `kasane.Tests/QmkTests.cs`・`QmkCExporterTests.cs`・`QmkKeycodeDocTests.cs`・`QmkBridgeClientTests.cs` | 試験 |

## 位置の対応

QMK の keymap は `LAYOUT` の位置で並び、kasane はスキャンコードで持つ。位置 i のレイヤー 0 のキーコードから、物理キーを決める。

- 基本のキーなら、そのキー。`LT(1,KC_SPC)`・`MT(MOD_LSFT,KC_A)`・`LSFT(KC_1)` のようにタップのキー（中のキー）があれば、それ。
- `MO(1)`・`QK_BOOT` のように物理キーに当たらないものは「ファームウェアだけのキー」（null）。
- 同じキーが 2 か所にあるとき（分割スペースなど）、取り込みでは最初の位置を使い、ほかは報告する。書き出しでは、両方の位置に同じ割り当てを置く。

対応表の作り方は 3 つ。(1) 取り込むファイル自身のレイヤー 0（取り込みだけ）、(2) テンプレートの keymap.json、(3) ブリッジの `describe`（キーボード名から引く）。

## 変換の規則

**取り込み（keymap.json → kasane）**
1. レイヤー 0 では、その位置の物理キーそのもの（変えていないキー）は書かない。レイヤー 1 以降では、`KC_TRNS` を書かない。レイヤーは 16 枚まで（超えた分はエラーにして読まない）。
2. マクロ（最大 32 個）は、`QK_MACRO_n` の n と `MACRO(n)` の番号をそろえる（`PortableBuilder.AddMacroAt`）。文字列は US 配列のキーの列に、`tap` はキー（修飾キーつきは 1 つのキー）にする。`down`・`up`・`delay`・`beep` は省いて報告する。
3. `config` と `host_language` は、docs に形が書かれていないので、読まずに報告する。

**keymap.json の書き出し（kasane → QMK）**
1. 位置ごとに、物理キーの kasane の割り当てを QMK の名前にする。割り当てが無ければ、レイヤー 0 はテンプレートの値（無ければそのキー自身）、レイヤー 1 以降は `KC_TRNS`。
2. 変えていないキーは、テンプレートのまま残す（`LT` などを壊さない）。ファームウェアだけのキーは、テンプレートの値を残す。
3. タップダンス・コンボ・キー置換・タイミング・ヘルパー動作・NICOLA・かな配列は書けないので、報告する。

**keymap.c 一式の書き出し**
- `keymap.c`: レイヤーの `enum`（名前から識別子を作る）、`keymaps[]`、マクロ（独自のキーコード `KSN_MACRO_n` と `process_record_user`）、タップダンス（`ACTION_TAP_DANCE_FN_ADVANCED`。kasane の「1 回タップ・1 回ホールド・2 回・3 回」を `tap_dance_state_t` の count・pressed・interrupted で判定する近似）、コンボ（メンバーは、レイヤー 0 のキーコード）、キー置換（`ko_make_with_layers`）。
- `config.h`: `TAPPING_TERM`・`QUICK_TAP_TERM`・`TAPPING_TOGGLE`・`COMBO_TERM`・`COMBO_ONLY_FROM_LAYER 0`、判定方式（kasane の「別のキーを押したらすぐホールド」は `HOLD_ON_OTHER_KEY_PRESS`、「別のキーを押して離したらホールド」は `PERMISSIVE_HOLD`）。タップダンスの時間が違うときは `TAPPING_TERM_PER_KEY` と `get_tapping_term`（`QK_TAP_DANCE ... QK_TAP_DANCE_MAX`）。
- `rules.mk`: 使った機能の `COMBO_ENABLE`・`TAP_DANCE_ENABLE`・`KEY_OVERRIDE_ENABLE`。
- 前提とした QMK: 0.19 以降（docs.qmk.fm の combo・tap_dance・key_overrides・tap_hold・custom_quantum_functions に書かれた形）。

## 確かめたこと・確かめていないこと

- **確かめた**: キーコードの往復（kasane の全キー → QMK の名前 → 同じキー）、取り込み・書き出しの往復、keymap.c の構造（括弧の釣り合い、位置の数、機能ごとの有効化）。これらは単体試験にある。
- **実際の QMK で確かめた**（2026-12-19。QMK MSYS 1.2.0 の CLI、qmk_firmware の commit 8c04f471f6dd、キーボードは `planck/rev6`）:
  - ブリッジの `env`・`list-keyboards`・`describe`（位置・別名のレイアウト・既定の keymap.c）・`c2json`・`normalize`・`keycodes`・`validate`（json2c）が、kasane の `QmkBridgeClient` から動く（`QmkBridgeRealQmkTests`。環境変数 `KASANE_QMK_REAL_EXE` を設定したときだけ動く）。
  - kasane が書き出した keymap.c 一式（タップダンス・コンボ・キー置換・マクロ・判定方式を含む）を、`qmk compile` でファームウェア（約 66 KB）にできる。
  - 分割型の `crkbd/rev1`（42 キー、AVR）: `describe` の位置、kasane の書き出し（keymap.json は json2c、keymap.c 一式は `qmk compile`）が通る。`keyboard.json` だけのキーボード（`0xc7/61key`）と、別名で改名されたキーボード（`2_milk`→`spaceman/2_milk`、`crkbd`→`crkbd/rev1`、別名の連鎖）の `describe` も通る。
- **確かめていない**: 実機への書き込み（レイヤー・タップダンス・コンボの動き）。`QMK_USERSPACE`、ほかの版の QMK、`qmk c2json` が失敗するキーマップを持つキーボード（`1k` など。ブリッジは警告にして、既定のキーマップなしで続ける）。UI Automation（T30）は、QMK の画面をテンプレートを使う形で確かめたが、ブリッジを使う画面（実機の QMK を探す部分）は確かめていない。表の「未確認」の行（docs.qmk.fm に無い、古い名前の改名の一覧など）。docs.qmk.fm に書かれていない次の点: `COMBO_COUNT` の有無（使わない書き方にした）、keymap.json の `macros` と手書きの keymap.c の併用。
- 確かめる手順: ブリッジで `describe` → kasane で読み込み → keymap.json を書き出して `qmk json2c` → keymap.c 一式を `keyboards/<kb>/keymaps/kasane/` に置いて `qmk compile -kb <kb> -km kasane`。ブリッジの `validate` が、前の 2 つを行う。

## kasane だけにある機能（書き出されないもの）

次の機能は QMK に同じものが無いため、書き出しでは「変換できない」と報告し、keymap.json と keymap.c には出しません。

- `MARK(mode,layer)` のマーク連動レイヤー（マークが立っている間だけ、指定のレイヤーを重ねる）。
- アプリ別レイヤーの規則。テキストの選択の有無（`Match.Selection`）で決める規則も含みます。選択の検出はパソコン側のトレイが行うので、キーボードのファームウェアには移せません。

`OSL(n)` は、次に押したキーの出力が修飾キーだけのとき、その 1 キーに数えずレイヤーを保ちます。QMK の OSL と同じ動きです。「レイヤー 1 の間だけ Ctrl+F は Ctrl+F のまま」というキーオーバーライドは、`ko_make_with_layers` として書き出します。

## 対象外

keymap.c の取り込み（ブリッジの `c2json` の出力を、この取り込みに渡せば足せる）、VIA / Vial の JSON、ファームウェアへの書き込み（flash）。
