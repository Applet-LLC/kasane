# kasane の設定ファイルの書き方（リファレンス）

kasane の設定ファイルの、項目と値の書き方をまとめます。ファイルの置き場所、バックアップと移行は [SETTINGS-FILES.md](SETTINGS-FILES.md)、ヘルパー設定（`helper.json`）の書き方は [HELPER.md](HELPER.md) にあります。

設定はふつう、エディタの画面で編集します。この資料は、ファイルを手で直すとき、ほかのツールで作るとき、中身を確かめるときのためのものです。手で直すときは、先にエクスポートで今の設定を取っておいてください。

| ファイル | 中身 | 説明 |
|---|---|---|
| `<設定フォルダ>\_keyboards\<UniqId>\project.json` | キーボード1台分の設定 | [3. project.json](#3-projectjson) |
| `*.kasane.json` | エクスポート／インポートの交換ファイル | [4. 交換ファイル](#4-交換ファイルkasanejson) |
| `<設定フォルダ>\tray.json` | トレイの設定 | [5. tray.json](#5-trayjson) |
| `<設定フォルダ>\_keyboards\<UniqId>\helper.json` | ヘルパー動作・トリガー・アプリ別レイヤー | [HELPER.md](HELPER.md) |

どのファイルでも、キーの動作は同じ書き方（キーコード）で書きます。まずそれを説明します。

## 1. 共通の決まり

- 文字コードは UTF-8（BOM なし）の JSON です。
- 読み込みの決まりは、ファイルによって違います。

| ファイル | コメント（`//`）・末尾のカンマ | 項目名の大文字・小文字 |
|---|---|---|
| `project.json`、`tray.json` | 書けない（読めなくなる） | 区別する（`TapTermMs` を `taptermms` と書くと無視される） |
| `*.kasane.json`、`helper.json` | 書ける | 区別しない |

- 知らない項目は無視されます。書かなかった項目は、既定の値になります。
- 数の上限は、ドライバと同じです。

| 項目 | 上限 |
|---|---|
| レイヤー | 16 枚（番号 0〜15） |
| 割り当てのあるキー（どれかのレイヤーで割り当てのある物理キーの数） | 256 |
| マクロ | 128 個（番号 0〜127）。1 つにつき 64 ステップ |
| コンボ | 16 個（番号 0〜15）。2 キーだけ |
| タップダンス | 16 個（番号 0〜15） |
| キー置換 | 128 個（番号 0〜127） |
| TT の回数 | 32 |

## 2. キーコード（キーの動作の書き方）

キーの動作は、QMK（自作キーボードのファームウェア）と似た書き方の文字列で書きます。空白は入れません（`MT(MOD_LSFT,KC_A)`）。大文字・小文字は区別します。

### 2.1 書き方の一覧

| 書き方 | 意味 | 例 |
|---|---|---|
| `KC_*` | そのキー | `KC_A`、`KC_ESC` |
| `SC_XXXX` | スキャンコードで指定したキー（表に名前の無いキー用）。16 進 4 桁で、上 2 桁は `00`・`E0`・`E1`、下 2 桁は 0 以外 | `SC_E06A` |
| `KC_TRNS`（`_______`、`KC_TRANSPARENT`） | 透過。下のレイヤーの割り当てを使う | |
| `KC_NO`（`XXXXXXX`） | 何もしない | |
| `LCTL(kc)` など | 修飾キーを押しながらそのキー。入れ子にできる | `LCTL(KC_C)`、`LCTL(LSFT(KC_T))` |
| `MT(mod,kc)` | タップで kc、長押しで修飾キー（mod は 1 つだけ） | `MT(MOD_LSFT,KC_SPC)` |
| `LT(n,kc)` | タップで kc、長押しでレイヤー n | `LT(1,KC_SPC)` |
| `MO(n)` | 押している間だけレイヤー n | `MO(1)` |
| `TG(n)` | 押すたびに、レイヤー n を ON / OFF | `TG(2)` |
| `TO(n)` | レイヤー n だけを有効にする | `TO(0)` |
| `TT(n)` | 押している間はレイヤー n。続けてタップすると固定・解除（回数は `TappingToggle`） | `TT(1)` |
| `DF(n)` | 基本のレイヤーを n にする | `DF(1)` |
| `OSL(n)` | 次の 1 キーだけレイヤー n。次に押したキーの出力が Ctrl・Shift・Alt・Win だけのとき（修飾キーそのもの）は、その 1 キーに数えず、レイヤーを保ちます（QMK と同じ）。MT・LT をタップしたときも、タップ側のキーが修飾キー以外なら、その 1 キーに数えます | `OSL(1)` |
| `LM(n,mods)` | 押している間、レイヤー n と修飾キー | `LM(1,MOD_LCTL)` |
| `OSM(mods)` | 次の 1 キーだけ修飾キー | `OSM(MOD_LSFT)`、`OSM(MOD_LCTL\|MOD_LSFT)` |
| `MACRO(n)` | マクロ n を打つ | `MACRO(0)` |
| `TAPDANCE(n)` | タップダンス n | `TAPDANCE(0)` |
| `HLP(n)` | ヘルパー動作 n（トレイが実行する。n は 0〜65535、10 進か `0x` 付きの 16 進） | `HLP(1)` |
| `MARK(on\|off\|toggle)`、`MARK(on\|off\|toggle, レイヤー)` | Emacs のマークモード。第 2 引数のレイヤー(0〜15)は、マークが有効の間だけ立つ。そのレイヤーに `Esc → MARK(off)` を置くと、マーク中だけ Esc でマークを解除できる(Esc は出力しない) | `MARK(toggle)`、`MARK(toggle,2)` |

- `MT` と `LT` のタップのキー（kc）は、修飾キーの付かないキー（`KC_*` か `SC_XXXX`）だけです。
- レイヤー番号 n は 0〜15 です。

### 2.2 修飾キー

修飾キーを押しながらのキー（`LCTL(kc)` など）の関数名:

| 関数名 | 修飾キー | 短い別名 |
|---|---|---|
| `LCTL` | 左 Ctrl | `C` |
| `LSFT` | 左 Shift | `S` |
| `LALT` | 左 Alt | `A` |
| `LGUI` | 左 Win | `G` |
| `RCTL` | 右 Ctrl | |
| `RSFT` | 右 Shift | |
| `RALT` | 右 Alt | |
| `RGUI` | 右 Win | |

`MT`・`LM`・`OSM`・キー置換の `Mods` では、修飾キーを `MOD_*` で書きます: `MOD_LCTL`、`MOD_LSFT`、`MOD_LALT`、`MOD_LGUI`、`MOD_RCTL`、`MOD_RSFT`、`MOD_RALT`、`MOD_RGUI`。`LM`・`OSM`・`Mods` では、`|` で複数つなげられます（`MOD_LCTL|MOD_LSFT`）。`MT` は 1 つだけです。

### 2.3 キー名の一覧

同じキーに複数の名前があるものは、どれで書いてもかまいません。kasane が書き出すときは、先頭の名前を使います。

| 種類 | 名前 |
|---|---|
| 英字 | `KC_A` 〜 `KC_Z` |
| 数字（最上段） | `KC_1` 〜 `KC_9`、`KC_0` |
| Enter | `KC_ENTER`、`KC_ENT` |
| Esc | `KC_ESCAPE`、`KC_ESC` |
| Back Space | `KC_BSPACE`、`KC_BSPC` |
| Tab | `KC_TAB` |
| スペース | `KC_SPACE`、`KC_SPC` |
| `-` | `KC_MINUS`、`KC_MINS` |
| `=`（JIS では `^`） | `KC_EQUAL`、`KC_EQL` |
| `[`（JIS では `@`） | `KC_LBRACKET`、`KC_LBRC` |
| `]`（JIS では `[`） | `KC_RBRACKET`、`KC_RBRC` |
| `\`（JIS では `]`） | `KC_BSLASH`、`KC_BSLS`、`KC_NONUS_HASH`、`KC_NUHS` |
| `;` | `KC_SCOLON`、`KC_SCLN` |
| `'`（JIS では `:`） | `KC_QUOTE`、`KC_QUOT` |
| `` ` ``（JIS では 半角/全角） | `KC_GRAVE`、`KC_GRV`、`KC_ZKHK` |
| `,` | `KC_COMMA`、`KC_COMM` |
| `.` | `KC_DOT` |
| `/` | `KC_SLASH`、`KC_SLSH` |
| ISO の `\`（左 Shift の右） | `KC_NONUS_BSLASH`、`KC_NUBS` |
| Caps Lock | `KC_CAPSLOCK`、`KC_CAPS` |
| JIS の ろ | `KC_RO`、`KC_INT1` |
| カタカナひらがな | `KC_KANA`、`KC_INT2` |
| JIS の ￥ | `KC_JYEN`、`KC_INT3` |
| 変換 | `KC_HENK`、`KC_INT4` |
| 無変換 | `KC_MHEN`、`KC_INT5` |
| IME オン（LANG1） | `KC_LNG1`、`KC_LANG1`、`KC_HAEN` |
| IME オフ（LANG2） | `KC_LNG2`、`KC_LANG2`、`KC_HANJ` |
| ファンクションキー | `KC_F1` 〜 `KC_F24` |
| 左 Ctrl | `KC_LCTRL`、`KC_LCTL` |
| 左 Shift | `KC_LSHIFT`、`KC_LSFT` |
| 左 Alt | `KC_LALT` |
| 左 Win | `KC_LGUI`、`KC_LCMD`、`KC_LWIN` |
| 右 Ctrl | `KC_RCTRL`、`KC_RCTL` |
| 右 Shift | `KC_RSHIFT`、`KC_RSFT` |
| 右 Alt | `KC_RALT`、`KC_ALGR` |
| 右 Win | `KC_RGUI`、`KC_RCMD`、`KC_RWIN` |
| アプリケーション | `KC_APP`、`KC_APPLICATION` |
| Print Screen | `KC_PSCREEN`、`KC_PSCR` |
| Scroll Lock | `KC_SCROLLLOCK`、`KC_SCRL` |
| Pause | `KC_PAUSE`、`KC_PAUS`、`KC_BRK` |
| Insert | `KC_INSERT`、`KC_INS` |
| Home | `KC_HOME` |
| Page Up | `KC_PGUP` |
| Delete | `KC_DELETE`、`KC_DEL` |
| End | `KC_END` |
| Page Down | `KC_PGDOWN`、`KC_PGDN` |
| → | `KC_RIGHT`、`KC_RGHT` |
| ← | `KC_LEFT` |
| ↓ | `KC_DOWN` |
| ↑ | `KC_UP` |
| Num Lock | `KC_NUMLOCK`、`KC_NUM` |
| テンキーの `/` | `KC_KP_SLASH`、`KC_PSLS` |
| テンキーの `*` | `KC_KP_ASTERISK`、`KC_PAST` |
| テンキーの `-` | `KC_KP_MINUS`、`KC_PMNS` |
| テンキーの `+` | `KC_KP_PLUS`、`KC_PPLS` |
| テンキーの Enter | `KC_KP_ENTER`、`KC_PENT` |
| テンキーの 1〜9、0 | `KC_KP_1`〜`KC_KP_9`、`KC_KP_0`（`KC_P1`〜`KC_P9`、`KC_P0`） |
| テンキーの `.` | `KC_KP_DOT`、`KC_PDOT` |
| ミュート | `KC_MUTE`、`KC_KB_MUTE` |
| 音量を下げる | `KC_VOLD`、`KC_KB_VOLUME_DOWN` |
| 音量を上げる | `KC_VOLU`、`KC_KB_VOLUME_UP` |
| 再生 / 一時停止 | `KC_MPLY`、`KC_MEDIA_PLAY_PAUSE` |
| 停止 | `KC_MSTP`、`KC_MEDIA_STOP` |
| 次の曲 | `KC_MNXT`、`KC_MEDIA_NEXT_TRACK` |
| 前の曲 | `KC_MPRV`、`KC_MEDIA_PREV_TRACK` |
| 電卓 | `KC_CALC`、`KC_CALCULATOR` |
| ブラウザーの検索 | `KC_WSCH`、`KC_WWW_SEARCH` |
| ブラウザーのホーム | `KC_WHOM`、`KC_WWW_HOME` |
| ブラウザーの戻る | `KC_WBAK`、`KC_WWW_BACK` |
| ブラウザーの進む | `KC_WFWD`、`KC_WWW_FORWARD` |
| ブラウザーの中止 | `KC_WSTP`、`KC_WWW_STOP` |
| ブラウザーの更新 | `KC_WREF`、`KC_WWW_REFRESH` |
| ブラウザーのお気に入り | `KC_WFAV`、`KC_WWW_FAVORITES` |
| メール | `KC_MAIL` |
| メディアの選択 | `KC_MSEL`、`KC_MEDIA_SELECT` |
| コンピューター | `KC_MYCM`、`KC_MY_COMPUTER` |
| 電源（OS の設定によってはシャットダウン） | `KC_PWR`、`KC_SYSTEM_POWER` |
| スリープ | `KC_SLEP`、`KC_SYSTEM_SLEEP` |
| 復帰 | `KC_WAKE`、`KC_SYSTEM_WAKE` |

表に無いキーは、`SC_XXXX` で書けます。キーの名前は、`kasane/Keycodes/KeycodeTable.cs` と `driver/KeymapTool/KeycodeTable.cpp` の表で決まっています。この一覧に全部の名前が載っていることは、単体テスト（`ConfigReferenceTests`）で確かめています。

## 3. project.json

キーボード 1 台分の設定です。エディタが、閉じるとき・別のキーボードへ切り替えるとき・適用のときに保存します。キーボードに効いているのはドライバの設定なので、このファイルを直したあとは、エディタで開いて **キーボードに適用(ON)** を押してください。

### 3.1 例

```json
{
  "Version": 1,
  "UniqId": 3454795776,
  "HardwareId": "HID\\VID_046D&PID_C31C",
  "KeyboardName": "会社のキーボード",
  "LayoutName": "jp109",
  "LayoutPath": null,
  "MeasuredScanCodes": {},
  "Layers": [
    [ "KC_ESC", "KC_F1", "…（レイアウトのキーの数だけ）" ],
    [ "KC_TRNS", "KC_TRNS", "…" ]
  ],
  "LayerNames": [ null, "記号" ],
  "MacroNames": { "0": "署名" },
  "ComboNames": null,
  "TapDanceNames": null,
  "KeyOverrideNames": null,
  "DebounceNames": null,
  "Macros": [
    { "Id": 0, "Keys": [ "KC_A", "LSFT(KC_B)" ] },
    { "Id": 1, "Text": "user@example.com{KC_ENTER}" }
  ],
  "TextLayout": null,
  "Combos": [ { "Id": 0, "Slot1": 30, "Slot2": 31, "Output": "KC_ESC" } ],
  "TapDances": [ { "Id": 0, "SingleTap": "KC_X", "SingleHold": "KC_LCTL", "DoubleTap": "KC_Y", "TripleTap": "" } ],
  "KeyOverrides": [ { "Id": 0, "Mods": "MOD_LCTL", "Key": "KC_H", "Replacement": "KC_BSPC", "Layers": [ 1 ] } ],
  "Debounces": [ { "Id": 0, "Slot": 30, "TimeMs": 30 } ],
  "TapTermMs": 0,
  "ComboTermMs": 0,
  "TapDanceTermMs": 0,
  "TapHoldMode": 0,
  "QuickTapTermMs": 0,
  "TappingToggle": 0,
  "RepressDelayMs": null,
  "MacroIntervalMs": null,
  "EnabledFeatures": null,
  "Nicola": null,
  "ClearNicola": false
}
```

### 3.2 項目

| 項目 | 型 | 意味 |
|---|---|---|
| `Version` | 数 | ファイルの版。今は 1 |
| `UniqId` | 数 | キーボードの UniqId（10 進。フォルダ名の 8 桁の 16 進と同じ値。例の 3454795776 は CDEC0000。[SETTINGS-FILES.md](SETTINGS-FILES.md) 第 4 節） |
| `HardwareId` | 文字列 / null | キーボードのハードウェア ID（表示と確認用） |
| `KeyboardName` | 文字列 / null | 利用者がつけたキーボードの名前（画面の表示だけ） |
| `LayoutName` | 文字列 | レイアウトの名前（`Layouts\kle-<名前>.json` の `<名前>`。例 `jp109`） |
| `LayoutPath` | 文字列 / null | 同梱以外のレイアウトファイルのフルパス（同梱なら null） |
| `MeasuredScanCodes` | オブジェクト | 実測したスキャンコード。キーはスロット番号（文字列）、値はスキャンコード（10 進の数。例 E0 4B は 57419）。既定と違うキーだけ |
| `Layers` | 配列の配列 | レイヤーごとの、スロット順のキーコード（第 2 節）。レイヤー 0 が最初 |
| `LayerNames` | 配列 / null | レイヤーの名前（`Layers` と同じ並び。名前の無いレイヤーは null） |
| `MacroNames`・`ComboNames`・`TapDanceNames`・`KeyOverrideNames`・`DebounceNames` | オブジェクト / null | 番号 → 名前（画面の表示だけ）。中身の無い番号にも付けられる |
| `Macros` | 配列 | マクロ（3.4） |
| `TextLayout` | 文字列 / null | テキストマクロの文字を翻訳する出力配列の Id（`jis`・`us`・自分で足した配列。3.10）。null か `auto` なら、`LayoutName` に `jp` を含めば `jis`、それ以外は `us`。書かれていないときは null |
| `Combos` | 配列 | コンボ（3.5） |
| `TapDances` | 配列 | タップダンス（3.6） |
| `KeyOverrides` | 配列 | キー置換（3.7） |
| `Debounces` | 配列 | チャタリング防止（3.11） |
| `TapTermMs` | 数 | `MT`・`LT` で、これより長く押すと長押し（ms。0 = 既定の 200。0〜10000） |
| `ComboTermMs` | 数 | コンボの 2 キーを押す間隔の上限（ms。0 = 既定の 50。0〜10000） |
| `TapDanceTermMs` | 数 | タップダンスのタップの間隔と長押しの判定（ms。0 = 既定の 200。0〜10000） |
| `TapHoldMode` | 数 | `MT`・`LT` の判定方式。0 = 別のキーを押したらすぐ長押し（既定）、1 = 別のキーを押して離したら長押し、2 = 時間内に離せばタップ |
| `QuickTapTermMs` | 数 | Quick Tap の時間（ms）。0 = `TapTermMs` と同じ、4294967295（0xFFFFFFFF）= 使わない |
| `TappingToggle` | 数 | `TT` の固定に要るタップの回数。0 = 既定（5）。0〜32 |
| `RepressDelayMs` | 数 / null | Key Override とヘルパーが離した修飾キーを、押し直すまでの待ち（ms）。null = 既定（600）、0 = 待たない。0〜2000 |
| `MacroIntervalMs` | 数 / null | マクロがキーを押す・離すたびに空ける時間（ms）。null = 既定（15）、0 = 空けない。0〜50 |
| `EnabledFeatures` | 数 / null | 機能の ON/OFF（ビットの和）。1 = マクロ、2 = コンボ、4 = タップダンス、8 = キー置換。null = エディタでは管理しない（ドライバの値を変えない） |
| `Nicola` | オブジェクト / null | NICOLA（親指シフト。3.8）。null = エディタでは管理しない |
| `ClearNicola` | 真偽 | true なら、適用のときにドライバのかな配列（NICOLA を含む）を消す |
| `KanaLayout` | オブジェクト | NICOLA 以外のかな配列（3.9）。無ければ書かれない |

### 3.3 レイヤーとスロット

`Layers` の各レイヤーは、レイアウトのキー（スロット）の数だけの文字列の配列です。何番目がどのキーかは、レイアウトファイル（KLE の JSON）に出てくるキーの順番で決まります。数が合わないときは、開いたときに、足りない分を既定で埋め、余りを捨てます。

- レイヤー 0 の既定は、そのキーの刻印のとおりのキーコード、レイヤー 1 以降の既定は `KC_TRNS` です。
- ドライバに送るときは、スロットのスキャンコード（実測値があればそれ、無ければレイアウトの既定）で送ります。

### 3.4 マクロ（`Macros`）

| 項目 | 意味 |
|---|---|
| `Id` | 番号（0〜127。`MACRO(n)` の n） |
| `Keys` | 順にタップするキー。キー（`KC_*`・`SC_XXXX`）か、修飾キーつきのキー（`LCTL(KC_C)` など）だけ。テキストマクロでは使わず、空のままにする |
| `Text` | 打ちたい文字をそのまま書く（テキストマクロ）。`{KC_ENTER}`・`{LCTL(KC_V)}` のように、`{}` で囲んでキーも混ぜられる。書かれていれば、このマクロはテキストマクロになる。キー列のマクロでは書かれない |
| `Disabled` | true なら、定義は残すが適用しない（false のときは書かれない） |

ステップの数は、キー 1 つが 2（押す・離す）、修飾キー 1 つにつき 2 で数え、64 までです。

テキストマクロは、適用のときに、`TextLayout` の翻訳表（3.10）で文字をキーに直してからドライバへ送ります。翻訳した結果はファイルに保存しません。

- 改行（`\n`・`\r\n`）は Enter、タブ文字は Tab キーになります。全角の英数字・記号は、半角にすれば打てるときに限り、半角として扱います。
- Shift が要る文字は、1 文字ごとに Shift を押して離すので、4 ステップ使います。Shift が要らない文字は 2 ステップです。目安は、Shift が要らない文字で 32 文字、Shift が要る文字で 16 文字までです。
- 表に無い文字（かな・漢字など）があると、適用はエラーになります。エラーには、打てなかった文字と配列の名前が出ます。
- `{KC_A}` という文字列そのものは書けません（キーとして読まれます）。
- 制限として、Shift を押したままマクロを起動すると、Shift が要らない文字にも Shift が掛かります。CapsLock が ON だと、英字の大文字と小文字が入れ替わります。IME が ON のときは、入力が IME に渡ります。

### 3.5 コンボ（`Combos`）

| 項目 | 意味 |
|---|---|
| `Id` | 番号（0〜15） |
| `Slot1`・`Slot2` | 同時に押す 2 キーのスロット番号（スキャンコードではない） |
| `Output` | 出すもの。キー、修飾キーつきのキー、`MACRO(n)` のどれか |
| `Disabled` | 3.4 と同じ |

### 3.6 タップダンス（`TapDances`）

| 項目 | 意味 | 書けるもの |
|---|---|---|
| `Id` | 番号（0〜15。`TAPDANCE(n)` の n） | |
| `SingleTap`・`DoubleTap`・`TripleTap` | 1・2・3 回タップ | キー、修飾キーつきのキー、`MACRO(n)`、`TO(n)`・`TG(n)`・`DF(n)`・`OSL(n)`、空（動作なし） |
| `SingleHold` | 1 回目の長押し | キー、修飾キーつきのキー、`MT(…)`、`LT(…)`、`LM(…)`、`MACRO(n)`、`TO(n)`・`TG(n)`・`DF(n)`・`OSL(n)`、空 |
| `Disabled` | 3.4 と同じ | |

`KC_NO` も、空と同じく「動作なし」です。
長押しの `TO`・`TG`・`DF`・`OSL` は、長押しが決まったときに 1 回だけ働き、離しても戻りません。押している間だけレイヤーを変えるには `LT(n,KC_NO)` を使います。タップダンスでのレイヤー操作には、1.04 以降のドライバが必要です。

### 3.7 キー置換（`KeyOverrides`）

`Mods` を押しながら `Key` を押すと、`Replacement` に置き換えます。

| 項目 | 意味 |
|---|---|
| `Id` | 番号（0〜127） |
| `Mods` | 条件の修飾キー（`MOD_LSFT`、`MOD_LCTL\|MOD_LSFT` など。左右は区別しない） |
| `Key` | 条件のキー（修飾キーの付かない `KC_*`）。レイヤーで置き換えたあとの、出力のキーです。`Physical` が true なら、押したキー自身です |
| `Physical` | true なら、`Key` を、押したキー自身（物理キー）と比べる（既定 false。false のときは書かれない）。1.04 以降のドライバが必要 |
| `Replacement` | 置き換え先。キー、修飾キーつきのキー、`MACRO(n)`、`OSL(n)`・`TG(n)`・`TO(n)`・`DF(n)`、`HLP(n)`、`MARK(…)` のどれか |
| `RepeatMacro` | true なら、置き換え先がマクロのとき、押し続けるとマクロを繰り返す（既定 false。false のときは書かれない） |
| `Layers` | 効くレイヤーの番号の配列（0〜15）。無ければ、すべてのレイヤーで効く |
| `Disabled` | 3.4 と同じ |

同じキーと修飾キーに、レイヤーの条件つきと条件なしの置き換えがあるときは、条件つきが優先され、条件つき同士は上のレイヤーが勝ちます。`Physical` のものは、`Physical` でないものより、いつも優先されます。

### 3.8 NICOLA（`Nicola`）

| 項目 | 意味（既定） |
|---|---|
| `Output` | `"romaji"`（ローマ字入力の IME 向け。既定）か `"jis-kana"`（JIS かな入力の IME 向け） |
| `Enabled` | false なら、設定はドライバに置いたまま判定しない（true） |
| `Layer` | このレイヤーが有効な間だけ、親指シフトの判定をする（1） |
| `ThumbLeft`・`ThumbRight` | 左・右の親指キー（`KC_MHEN`・`KC_HENK`） |
| `ThumbLeftTap`・`ThumbRightTap` | 親指キーを単独で打ったときに送るキー。空なら何も送らない（`KC_MHEN`・`KC_HENK`） |
| `OnEnter`・`OnExit` | 判定が有効・無効になったときに 1 回タップするキー。空ならなし（空） |
| `SimulTermMs` | 同時打鍵の判定の時間（ms。100） |
| `OverlapRatio` | 同時打鍵と判定する重なりの割合（1.0） |
| `MinOverlapMs` | 同時打鍵と判定する重なりの最小（ms。0） |
| `ContinuousShift` | 親指キーを押し続けている間、続けてシフトする（false） |
| `Keys` | 文字キーごとの定義の配列。各要素は `Key`（文字キーの `KC_*`）、`RightHand`（右手側なら true）、`Single`（単独）、`ThumbLeft`（左親指と同時）、`ThumbRight`（右親指と同時）。値は出す「かな」で、空なら何も出さない |

`Keys` の中身は、コマンド版の `nicola.json`（`driver/KeymapTool/samples/nicola.json`）と同じ内容を、親指の左右で持ち替えたものです。

### 3.9 NICOLA 以外のかな配列（`KanaLayout`）

DvorakJ から取り込んだ配列など、NICOLA 以外のかな配列です。キーボードに置けるかな配列は 1 つなので、`Nicola` と両方あると、適用でエラーになります。判定の手順は [KANA-ENGINE.md](KANA-ENGINE.md) にあります。

| 項目 | 意味（既定） |
|---|---|
| `Name` | 配列の名前。画面の表示だけに使う（空） |
| `Output`・`Enabled`・`Layer`・`OnEnter`・`OnExit` | `Nicola` と同じ（3.8） |
| `Mode` | `"press"`（押下式。NICOLA と同じ判定。既定）か `"release"`（離鍵式。DvorakJ と同じ判定） |
| `TermMs` | 押下式では同時打鍵の判定の時間、離鍵式では時間の窓（ms。0 = 押下式 100、離鍵式 40。0〜1000） |
| `RatioPercent` | 押下式では重なりの割合、離鍵式では割合（%。0 = 100。押下式は 1000 まで、離鍵式は 100 まで） |
| `MinOverlapMs` | 押下式で、同時打鍵と判定する重なりの最小（ms。0） |
| `RepeatDelayMs` | 離鍵式で、キーリピートが始まるまでの時間（ms。0 = 1000。0〜10000） |
| `ContinuousShift` | 押下式で、親指キーを押し続けている間、続けてシフトする（false） |
| `AllReleaseKeys` | 離鍵式で、すべてのキーを離鍵キーにする（DvorakJ の `proportion_mode`。false） |
| `Keys` | 配列が使うキー（128 個まで）。各要素は `Key`（`KC_*`）、`Thumb`（押下式の親指キーなら `"left"` か `"right"`）、`Tap`（親指キーを単独で打ったときに送るキー）、`Release`（離鍵式の離鍵キーなら true） |
| `Entries` | 項目（8192 個まで）。各要素は `State`（働く状態。0〜254）、`Keys`（同時に打つキー。`Keys` にあるキーを 1〜3 個）、`Output`（出す「かな」。キーそのものは `{KC_ENTER}`・`{LCTL(KC_V)}` のように `{}` で囲んで書く。空なら何も出さない）、`NextState`（引いた後の状態。0 なら前置キーの途中でなくなる） |

押下式の組は、文字キー 1 つか、文字キーと親指キーの 2 つだけです。出力のうち `{}` の外の文字は、`Output` の形式（ローマ字入力か JIS かな入力か）で IME に打つキーにします。そのまま打てない文字（空白など）を含む項目は、出力を空にして注意を出します。空白は `{KC_SPACE}` と書きます。1 つの出力は、送るキーの押し離しで 64 手順までです。

### 3.10 テキストマクロの翻訳表（`text-layouts`）

文字をどのキーで打つかを決める表です。JIS（`jis`）と US（`us`）は kasane に組み込まれています。ドイツ語（QWERTZ）のように、ほかの配列で使いたいときは、JSON ファイルを `<設定フォルダ>\text-layouts\` に置きます。マクロの画面の **フォルダを開く** で、このフォルダが開きます。

```json
{
  "Id": "de",
  "Name": "Deutsch (QWERTZ)",
  "Chars": {
    "a": "KC_A", "A": "LSFT(KC_A)",
    "z": "KC_Y", "y": "KC_Z",
    "@": "RALT(KC_Q)",
    "^": ["KC_GRAVE", "KC_SPACE"]
  },
  "Alts": { "\\": ["KC_RO"] }
}
```

| 項目 | 意味 |
|---|---|
| `Id` | 表の識別子。`project.json` の `TextLayout` に書く名前 |
| `Name` | 画面に出す名前（省略すると `Id`） |
| `Chars` | 文字 → キー。値はキーコード（`KC_*`、`LSFT(KC_2)`、AltGr は `RALT(KC_Q)`）。配列で書くと、そのキーを順に打つ。デッドキー（`^` は、デッドキーを打ってから Space）はこれで表す |
| `Alts` | 同じ文字を打てる別のキー（省略可）。DvorakJ の取り込みと書き出しで、JIS の `\` を ¥ キーとろキーのどちらでも扱うために使う |

- 書かれていない文字は、打てない文字としてエラーになります。足りない文字を、ほかの配列で補うことはしません。
- 1 つの文字に使えるのは、64 ステップまでです。
- 組み込みと同じ `Id` のファイルを置くと、そのファイルが優先されます。
- 適用の結果は、`project.json` と、この表のファイルだけで決まります。OS が今使っている配列は見ません。インストーラーやコマンドラインから適用しても、同じ結果になります。
- ファイルが読めない、キーコードが解決できない、`TextLayout` の `Id` が見つからないときは、適用がエラーになります。別の配列に黙って切り替えることはしません。
- 交換ファイルに書き出すとき、自分で足した表は、ファイルの中身ごと同梱します。取り込むときは、同じ `Id` の表が手元に無ければ `text-layouts` に保存します。あって中身が違うときは、上書きせずに警告します。

### 3.11 チャタリング防止（`Debounces`）

キーを離してから `TimeMs` より短い間隔で来た、同じキーの押下を捨てます。1.04 以降のドライバが必要です。

| 項目 | 意味 |
|---|---|
| `Id` | 番号（0〜15） |
| `Slot` | 対象のキーのスロット番号（スキャンコードではない） |
| `TimeMs` | 時間（ms。5〜200。既定 30） |
| `Disabled` | 3.4 と同じ |

有効な件どうしで同じキーを使うと、適用はエラーになります。Pause キーには使えません。`EnabledFeatures` の対象ではなく、リマップが OFF の間も働きます。

## 4. 交換ファイル（*.kasane.json）

エクスポートで書き出し、インポートで読み込むファイルです。キーはスロット番号ではなく、スキャンコード（`SC_XXXX`）で持つので、レイアウトの違うキーボードにも持っていけます。

### 4.1 null と空の違い

- 項目が無い（null）: ファイルに含まれていない。読み込んでも、今の設定のその項目には触らない。
- 空のリスト（`[]`）: 含まれているが、空。「置き換え」で読み込むと、今の設定のその項目が空になる。

### 4.2 例

```json
{
  "Format": "kasane-export",
  "Version": 1,
  "Scope": "Keyboard",
  "Exported": "2026-12-11T14:00:00",
  "App": "kasane",
  "Keyboards": [
    {
      "UniqId": "0xCDEC0000",
      "Name": "会社のキーボード",
      "LayoutName": "jp109",
      "Layers": [
        { "Index": 0, "Keys": { "SC_003A": "MT(MOD_LCTL,KC_ESC)", "SC_001E": "KC_A" } },
        { "Index": 1, "Name": "記号", "Keys": { "SC_0023": "KC_LEFT" } }
      ],
      "Macros": [ { "Id": 0, "Keys": [ "KC_H", "KC_I" ] } ],
      "Combos": [ { "Id": 0, "Key1": "SC_0024", "Key2": "SC_0025", "Output": "KC_ESC" } ],
      "TapDances": [],
      "KeyOverrides": [],
      "Timing": { "TapTermMs": 180, "ComboTermMs": 0, "TapDanceTermMs": 0, "TapHoldMode": 0, "QuickTapTermMs": 0, "TappingToggle": 0 }
    }
  ]
}
```

### 4.3 いちばん外側

| 項目 | 意味 |
|---|---|
| `Format` | 必ず `"kasane-export"`（違うと読めない） |
| `Version` | ファイルの版。ふつうは 1。`Physical` のキー置換を含むときは 2 で、対応していない古い kasane は読み込まない。2 より新しい版のファイルは読めない |
| `Scope` | `"All"`（全体一括）、`"Keyboard"`（このキーボード）、`"Layer"`（レイヤー 1 枚） |
| `Exported` | 書き出した日時（表示だけ） |
| `App` | 書き出したもの（表示だけ。ほかのソフトから変換したときは `"kanata import: …"` など） |
| `Keyboards` | キーボードの配列（4.4）。全体一括以外は 1 つ |
| `Tray` | トレイの設定（全体一括のときだけ）。`ImeLink`（真偽）と `Helper`（全キーボード共通のヘルパー設定。[HELPER.md](HELPER.md)） |
| `Recovery` | 復旧用の設定（全体一括で、選んだときだけ。4.6） |

### 4.4 キーボード（`Keyboards` の要素）

| 項目 | 意味 |
|---|---|
| `UniqId` | `"0xCDEC0000"` の形。インポートで、接続中のキーボードとの対応づけに使う |
| `HardwareId`・`Name`・`LayoutName` | project.json と同じ（表示と対応づけの手がかり） |
| `Layers` | レイヤーの配列（4.5） |
| `Macros`・`TapDances`・`KeyOverrides` | project.json と同じ形（3.4・3.6・3.7） |
| `Debounces` | チャタリング防止。`Id`、`Key`（スキャンコード `SC_XXXX`）、`TimeMs`、`Disabled`（3.11） |
| `Combos` | コンボ。`Id`、`Key1`・`Key2`（スキャンコード `SC_XXXX`）、`Output`、`Disabled` |
| `MacroNames`・`ComboNames`・`TapDanceNames`・`KeyOverrideNames`・`DebounceNames` | project.json と同じ |
| `Timing` | `TapTermMs`・`ComboTermMs`・`TapDanceTermMs`・`TapHoldMode`・`QuickTapTermMs`・`TappingToggle`・`RepressDelayMs`・`MacroIntervalMs`（意味は 3.2） |
| `EnabledFeatures`・`Nicola`・`KanaLayout` | project.json と同じ |
| `Helper` | そのキーボードの helper.json の中身（[HELPER.md](HELPER.md)） |
| `MeasuredScanCodes` | 実測したスキャンコード。スロット番号（文字列）→ `"SC_XXXX"`。同じ機器へのバックアップのときだけ |

### 4.5 レイヤー（`Layers` の要素）

| 項目 | 意味 |
|---|---|
| `Index` | 元のキーボードでのレイヤー番号 |
| `Name` | レイヤーの名前（無くてもよい） |
| `Keys` | `"SC_XXXX"` → キーコード。書き出しでは、レイヤー 0 は全部のキー（刻印のままのキーも）、レイヤー 1 以降は透過のキーを省く |

`Layers` の要素は、レイヤー 1 枚分のファイルでは 1 つです。そのレイヤーが使うマクロ・タップダンス・ヘルパー動作も一緒に入ります。

### 4.6 復旧用の設定（`Recovery`）

同じパソコンへ戻すための設定です。項目が無いものは、読み込みで触りません。

| 項目 | 意味 |
|---|---|
| `TraySettings` | tray.json のうち、`ImeSource`・`ImeSwitch`・`ImeKeyPath`・`ImeMemory`・`ColorMode`・`UiLanguage`・`ShowLayerOnIcon`・`RemapOnlyWhileTrayRuns`・`DesktopViewMode`（意味は第 5 節） |
| `EmergencyRelease` | 緊急解除の組み合わせ（スキャンコードの数の配列） |
| `I8042` | i8042prt の設定（`Enabled` と、型番ごとの `Profiles`） |
| `Priority` | 優先キーボードの設定（`Enabled`、`Mode`、`AllowInternal`、`Entries`） |
| `DeviceScopes` | キーボードごとの共有範囲（`UniqId` と `Binding`。0 = 同じ型番で共有、1 = この 1 台だけ、2 = すべてのキーボードで共有） |
| `Layouts` | 利用者が追加したレイアウト（`Name` と、KLE の JSON の中身 `Json`） |

緊急解除、i8042prt、優先キーボード、共有範囲は、管理者として開いているときだけ読み込まれます。

## 5. tray.json

トレイの設定です。エディタの設定ダイアログが書き、トレイが数秒ごとに読み直します。ファイルが無い・壊れているときは、すべて既定の値で動きます。

| 項目 | 意味（既定） |
|---|---|
| `ImeLink` | IME が日本語入力モードのときだけ、NICOLA のレイヤーを立てる（false） |
| `ImeSource` | IME の状態の取り方。`Imm32`（既定）、`ImmThenTsf`、`TsfThenImm` |
| `ImeSwitch` | ヘルパー動作の IME の切り替え方。`Auto`（既定。書かない場合も）、`ImeKeys`、`Henkan`、`Toggle`、`Imm` |
| `ImeKeyPath` | IME を切り替えるキーの送り方。`Auto`（既定。書かない場合も）、`Driver`、`SendInput` |
| `ImeMemory` | ウィンドウを切り替えたときの IME の状態。`Off`（既定。書かない場合も）、`PerWindow`（ウィンドウごとに覚える）、`Carry`（直前の状態を引き継ぐ） |
| `ColorMode` | 色。`Light`（既定）か `Dark` |
| `UiLanguage` | 表示言語。`Auto`（既定。Windows に合わせる）、`Japanese`、`English`。変更は再起動後に効く |
| `ShowLayerOnIcon` | トレイのアイコンに、今のレイヤー番号を重ねる（true） |
| `NotifyStateByBalloon` | レイヤーの切り替えなどを、バルーンでも知らせる（false） |
| `KeyboardScalePercent` | キーボード図の表示倍率（%。100。50〜300） |
| `RemapOnlyWhileTrayRuns` | トレイが動いている間だけ、リマップを有効にする（true） |
| `DesktopViewMode` | トレイの起動時に、デスクトップのアイコンの表示方法を合わせる。0 = 通常表示、1 = 詳細表示、2 = 小さなアイコン表示、3 = リスト表示、4 = タイル表示。無ければ何もしない |
| `Helper` | 全キーボード共通のヘルパー設定（[HELPER.md](HELPER.md)） |

`ImeSource`・`ImeSwitch`・`ImeKeyPath`・`ImeMemory`・`ColorMode`・`UiLanguage` の値は、大文字・小文字を区別しません。知らない値は既定として扱います。

## 6. 関連するコード

| ファイル | 中身 |
|---|---|
| `kasane/Keycodes/KeycodeTable.cs` | キーコードの解釈とキー名の表（第 2 節） |
| `kasane/Model/KeymapProject.cs`、`kasane/Model/NicolaDef.cs` | project.json の形（第 3 節） |
| `kasane/Model/ProjectService.cs` | project.json の読み書きと、適用の前の検証 |
| `kasane/Model/Portable/PortableFormat.cs` | 交換ファイルの形と読み書き（第 4 節） |
| `kasane/Model/TrayConfig.cs` | tray.json の形（第 5 節） |
| `kasane/Model/HelperConfig.cs` | helper.json の形（[HELPER.md](HELPER.md)） |
