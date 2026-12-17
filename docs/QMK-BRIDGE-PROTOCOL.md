# QMK ブリッジとの約束（プロトコル）

kasane（Apache-2.0）は、QMK（GPLv2）のコードやデータを一切持たない。QMK の中身を知らなければできないこと（キーボード名の解決、info.json の合成、既定のキーマップの読み込み、キーコードの正規化、検証）は、
**別プロジェクトの別バイナリ `kasane-qmk-bridge.exe`（GPL-2.0-or-later）**が受け持つ。kasane とブリッジは、プロセスを起動して、引数を渡し、標準出力の JSON を受け取るだけでやり取りする。
**DLL・ライブラリとしてのリンクは使わない。** 設計は [IMPORT-QMK.md](IMPORT-QMK.md)、キーコードの対応は [QMK-KEYCODES.md](QMK-KEYCODES.md)。

この文書（と `docs/qmk-bridge/response.schema.json`）は kasane 側の著作物（Apache-2.0）で、ブリッジの側に写して使う。

## 起動のしかた

- 引数だけで渡す（標準入力は使わない）。kasane は `ProcessStartInfo` の `ArgumentList` で渡し、シェル（cmd・bash）を通さない。
- 出力は、標準出力に **UTF-8 の JSON を 1 つだけ**。標準エラーは人が読むログで、kasane は、失敗したときに先頭の数行を見せるだけ。
- 打ち切り: `describe`・`list-keyboards`・`keycodes`・`normalize`・`c2json` は 60 秒、`validate` は 10 分（`--timeout` で変えられる）。標準出力は 16 MiB まで。

## 共通の形（envelope）

```json
{ "format": "kasane-qmk-bridge", "protocol": 1, "command": "describe",
  "ok": true, "data": { },
  "warnings": [ "..." ],
  "error": null,
  "qmk": { "home": "C:/qmk_firmware", "version": "0.27.5", "commit": "abc1234" } }
```

- 失敗のとき: `ok` が false、`data` は null、`error` は `{ "code": "keyboard-not-found", "message": "..." }`。
- `qmk.version` と `qmk.commit` は、取れなければ `"unknown"`。
- 版: フィールドを足すだけなら `protocol` は据え置く（kasane は、知らないフィールドを無視する）。意味を変えるときは `protocol` を上げる（kasane は、知っている版だけを受け付ける）。今は 1。

### 終了コード

| コード | 意味 |
|---|---|
| 0 | 成功 |
| 1 | そのほか |
| 2 | 引数の誤り |
| 3 | QMK 環境が無い・壊れている |
| 4 | キーボード・レイアウト・キーマップが無い |
| 5 | 解析の失敗（c2json できない C など） |
| 6 | 検証の失敗 |
| 7 | ツールチェーンが無い |

### 安全のための約束

- 外部のコマンドは、引数のリストで起動する。`--keyboard` などの値は `^[A-Za-z0-9_/\-]+$` で確かめてから使う。
- 渡されたファイルは、存在と大きさ（上限 4 MiB）を確かめる。`validate` が書き込むのは、一時フォルダだけ。
- kasane は、ブリッジの出力を**信用しないデータ**として扱う。形（`format`・`protocol`・位置の数 1〜512・文字列の長さ）を確かめてから使う。

## コマンド

| コマンド | 役目 | `data` |
|---|---|---|
| `version` | プロトコルの版と、QMK 環境があるかを返す。kasane が最初に呼ぶ | `{ bridgeVersion, protocols: [1], python, qmkFound }` |
| `env [--qmk-home P]` | QMK 環境を確かめる（設定画面の「確かめる」） | `{ qmkHome, version, commit, userspace?, toolchain: { found, path? } }` |
| `list-keyboards [--contains S] [--limit N]` | キーボード名の候補 | `{ keyboards: [...], aliases: { "旧名": "新名" } }` |
| `describe --keyboard KB [--layout L] [--keymap default] [--normalize]` | 位置・座標・既定のキーマップ | 下のとおり |
| `c2json --keyboard KB --file keymap.c [--normalize]` | keymap.c を keymap.json にする（C 解析は QMK の c2json） | `{ keymapJson: { keyboard, layout, layers, ... } }` |
| `normalize --keycodes K1 K2 ...` | 別名・言語別の名前を、正式名にする（kasane の表に無い名前だけを問い合わせる） | `{ results: [ { in, out, known } ] }` |
| `keycodes [--prefix P]` | その QMK の版で使えるキーコードの一覧 | `{ keycodes: [ { name, aliases, value? } ] }` |
| `validate (--keymap-json F \| --keymap-dir D --keyboard KB) [--compile]` | 書き出した結果を、`qmk json2c` / `qmk compile` で確かめる | `{ ok, stage, messages: [ { level, file?, line?, text } ], firmwareSize?, logTail }` |

### describe の `data`

```json
{ "keyboard": "crkbd/rev1", "requested": "crkbd",
  "keyboardName": "Corne", "manufacturer": "foostan",
  "layouts": [ { "name": "LAYOUT_split_3x6_3", "keyCount": 42, "aliasOf": null } ],
  "layout": "LAYOUT_split_3x6_3",
  "keys": [ { "index": 0, "matrix": [0, 0], "x": 0, "y": 0.3, "w": 1, "h": 1, "label": "Tab" } ],
  "defaultKeymap": { "name": "default", "source": "keymap.c", "layout": "LAYOUT_split_3x6_3",
                     "layers": [ ["KC_TAB", "KC_Q"] ] },
  "features": { "combo": false, "tapDance": false, "keyOverride": false } }
```

- `keys.length` は、選んだ LAYOUT のキーの数と同じ。`defaultKeymap.layers` の各レイヤーも、同じ数。
- 既定のキーマップの LAYOUT が、選んだ LAYOUT と違うときは、`defaultKeymap` を null にして、`warnings` に理由を書く（位置の並びが違うため）。
- `--normalize` なら、`layers` のキーコードを QMK の正式名に直す。

## kasane が呼ぶ場面

| 場面 | コマンド |
|---|---|
| 設定画面の「確かめる」 | `version` → `env` |
| キーボード名を入れるとき | `list-keyboards` |
| 「読み込む」 | `describe --normalize` |
| テンプレートに keymap.c を選んだとき | `c2json` |
| 取り込みで、kasane の表に無いキーコードがあったとき | `normalize` |
| 書き出しの前 | `keycodes`（結果はキャッシュ） |
| 書き出しの画面の「QMK で検証」 | `validate`（`--compile` は別のボタン） |

ブリッジが無いときは、テンプレートの方式だけで、どの機能も使える。ブリッジがあると、正規化・名前の確認・検証の分だけ、確かめられることが増える。

## JSON Schema

共通の形と describe の `data` の Schema は [qmk-bridge/response.schema.json](qmk-bridge/response.schema.json)。ブリッジのリポジトリは、これを `schema\` に写し、写した日を `schema\SOURCE.txt` に書く。試験で、すべての出力を検証する。
