# Karabiner-Elements の設定の取り込み・書き出し

Karabiner-Elements（Mac のキーリマッパー）の設定を、kasane の設定に変換して取り込めます。また、このキーボードの設定を、complex_modifications のルールファイルに書き出せます（2026-12-11 に追加）。使い方と対応表は、マニュアル 14 章「Kanata・Karabiner-Elements の設定を取り込む」にあります。ここには、作りと決めごとを書きます。共通の部品（報告の型、`PortableBuilder`、画面）は [IMPORT-KANATA.md](IMPORT-KANATA.md) を参照してください。

## ファイル

| ファイル | 役目 |
|---|---|
| `kasane/Import/Karabiner/KarabinerKeys.cs` | `key_code` / `consumer_key_code` ↔ スキャンコード。修飾キーの読み替え（`MacModifierMap`） |
| `kasane/Import/Karabiner/KarabinerConverter.cs` | 取り込み（`KarabinerImporter.ImportFile` / `ImportText` / `ListProfiles`） |
| `kasane/Export/Karabiner/KarabinerExporter.cs` | 書き出し |
| `kasane.Tests/KarabinerTests.cs` | 試験 |

## 読めるファイル

- `karabiner.json`（`profiles` があるもの）。プロファイルを選べます。既定は `selected: true` のもの、無ければ1つ目です。
- complex_modifications のルールファイル（`title` と `rules`）。`~/.config/karabiner/assets/complex_modifications/` に置くものです。
- `manipulators` だけを持つ、ルール1つ分の JSON。

JSON のコメントと末尾のカンマは許します。JSON の行番号は取れないので、報告の場所は `rules[0].manipulators[1]` のような JSON の中の場所で示します（`SourceRef.Path`）。

## 修飾キーの読み替え

Mac の command・control を、Windows のどのキーにするかは、取り込み・書き出しのたびに画面で選びます（`MacModifierMap`）。

- `CommandToWin`（既定）: command → Win、control → Ctrl。キーの名前と位置のとおり。
- `CommandToCtrl`: command → Ctrl、control → Win（入れ替え）。Cmd+C を Ctrl+C として使いたい人向け。両方を Ctrl にしないのは、区別がなくなり、書き出しで元に戻せなくなるためです。

この読み替えは、キーそのもの（`left_command` など）と、`modifiers` の名前の両方にかかります。option は Alt、shift は Shift です。`fn` と `caps_lock`（修飾キーとしての）は対応しません。

## キー名

- `japanese_eisuu` / `japanese_kana` は、Karabiner では `lang2` / `lang1` の別名です。Windows でも IME オフ / IME オン（`KC_LANG2` / `KC_LANG1`）にします。無変換 / 変換 にはしません（Mac の 英数 / かな は IME の切り替えのキーで、Windows の JIS キーボードの IME オフ / オン のキーと同じ働きのため）。
- `japanese_pc_nfer` / `japanese_pc_xfer` / `japanese_pc_katakana` は、無変換 / 変換 / カタカナひらがな です。
- `international1`〜`5` は、ろ / カタカナひらがな / ￥ / 変換 / 無変換 です。

## 取り込み

1. レイヤーにする変数を集めます（`variable_if` の条件と、値を 0 以外にする `set_variable`）。`kasane_layer_N` という名前の変数は番号 N のレイヤーに、ほかの変数は出てきた順に、空いている番号のレイヤーにします。kasane が書き出したファイルを取り込み直したとき、レイヤーの番号が元に戻るようにするためです。
2. manipulator を、上から順に変換します。Karabiner は上にある manipulator が先に当たるので、同じレイヤーの同じキーに2つあるときは、先のものを使い、後のものは報告します。
3. `simple_modifications` は、complex_modifications のあとで、レイヤー 0 の空いているキーにだけ置きます（Karabiner でも complex_modifications が先に効くため）。
4. `basic.to_if_alone_timeout_milliseconds` をタップの時間に、`basic.simultaneous_threshold_milliseconds` をコンボの時間にします（プロファイルの `parameters` と、manipulator の `parameters` の、いちばん多い値）。Karabiner の既定（1000ms）は kasane には長すぎるので、明示されているときだけ使います。

`to`・`to_if_alone`・`to_if_held_down` の組み合わせの扱い:

- `to` だけ: そのキー（複数ならマクロ）。
- `to`（修飾キー1つ）と `to_if_alone`（修飾キーなしのキー）: `MT`。`to` が押している間だけの変数なら `LT`。
- `to_if_alone` と `to_if_held_down`: 同じく `MT` / `LT`、どちらでもなければタップダンス（1回タップ・1回ホールド）。
- `set_variable` を 1 にするだけで、離したときに戻さないもの: `TG`。戻す側（`variable_if` が 1 のときに 0 にする manipulator）は、`TG` をもう一度押すと戻るので、読み飛ばします。

キー置換（`from.modifiers.mandatory`）の条件のキーは、kasane では「レイヤーで置き換えたあとのキー」、Karabiner では物理キーです。そのキーがレイヤー 0 で置き換わっているときは、「近似」として知らせます。

## 書き出し

- 形は `{ "title": "kasane: <キーボード名>", "rules": [ … ] }`。
- 並びは、同時押し → キー置換 → 上のレイヤー → レイヤー 0。Karabiner は上にある manipulator が先に当たるので、この順なら kasane と同じ優先順位になります（同時押しはキーを消費する、キー置換は修飾キーつきだけ、レイヤーの割り当ては下のレイヤーより先）。
- レイヤーは変数 `kasane_layer_N` で表します。`MO`・`LT` は、押すと 1、離すと 0（`to_after_key_up`）。`TG` は、`variable_unless`（立っていないとき）に 1 にする manipulator と、`variable_if`（立っているとき）に 0 にする manipulator の2つです。
- レイヤー 0 の割り当ては `modifiers.optional: ["any"]` を付けて、修飾キーを押しながらでも効くようにします（kasane のレイヤーと同じ）。
- `KC_NO` は `vk_none`、`OSM` は `sticky_modifier`（toggle）です。`OSL`・`TT` は押している間だけのレイヤー、`DF`・`TO` は変数を 1 にするだけ（ほかのレイヤーは下ろさない）にして、報告します。
- 書き出せないもの: `LM`、`HLP`、`MARK`、タップダンスの2回・3回のタップ、アプリ別レイヤー、ヘルパーのトリガー、IME 連動、NICOLA。

書き出したものを取り込み直すと、対応する範囲で元に戻ることを、`KarabinerTests.Export_ThenImport_RoundTrips`（読み替えの2通り）で確かめています。

## 確かめていないこと

- 書き出したルールファイルを、実際の Mac の Karabiner-Elements に読ませる確認は、まだしていません。
- `key_code` の名前は Karabiner の `simple_modifications.json` の一覧で確かめました。HID の使用番号との対応は、名前の意味から決めています。
