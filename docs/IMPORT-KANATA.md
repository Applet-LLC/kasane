# Kanata の設定の取り込み・書き出し

Kanata（クロスプラットフォームのキーリマッパー）の設定ファイル（`.kbd`、S式）を、kasane の設定に変換して取り込めます。また、このキーボードの設定を `.kbd` に書き出せます（2026-12-11 に追加）。使い方と対応表は、マニュアル 14 章「Kanata・Karabiner-Elements の設定を取り込む」にあります。ここには、作りと決めごとを書きます。

## ファイル

| ファイル | 役目 |
|---|---|
| `kasane/Import/ConversionReport.cs` | 報告の型（`ConvLevel`・`ConvLine`・`SourceRef`・`ImportConversion`・`ExportConversion`）。のどか・Karabiner と共通 |
| `kasane/Import/PortableBuilder.cs` | 交換モデル（`PortableKeyboard`）の組み立て。マクロ・タップダンス・ヘルパー動作を、同じ中身なら同じ番号にする。上限の確認も |
| `kasane/Import/Kanata/KanataSexpr.cs` | S式を読む（`;;`、`#| |#`、`"…"`、`r#"…"#`、括弧）。どの要素にもファイル名と行がある |
| `kasane/Import/Kanata/KanataKeys.cs` | キー名 ↔ スキャンコード。書き出しの前置き（`C-` など） |
| `kasane/Import/Kanata/KanataConverter.cs` | 取り込み（`KanataImporter.ImportFile` / `ImportText`） |
| `kasane/Export/Kanata/KanataExporter.cs` | 書き出し |
| `kasane/Views/ExternalImportWindow.cs` / `ExternalExportWindow.cs` / `ConversionReportView.cs` | 画面 |
| `kasane.Tests/KanataTests.cs`、`kasane.Tests/UiAutomation/T30-ExternalImportExport.ps1` | 試験 |

## キー名

Kanata の `parser/src/keys/mod.rs`（`str_to_oscode`）の、Windows での意味に合わせます。大文字・小文字は区別します（Kanata と同じ）。

- `kana`（`katakanahiragana`）は、Windows では カタカナひらがな のキー（スキャンコード 0x70）。
- `yen` は Kanata では `\` のキー（0x2B）。JIS の ￥ のキー（0x7D）は `¥`。
- `Lang1` / `Lang2`・`eisu` は macOS だけの名前。取り込みでは IME オン / オフ（`KC_LANG1` / `KC_LANG2`）として読みますが、書き出しには使いません（Windows の Kanata では読めないため、そのキーの割り当ては書き出さずに報告します）。
- 半角/全角 の名前は Kanata に無いので、`grv`（0x29。JIS では 半角/全角 のキー）になります。

## 取り込み

1. `include` と `platform` を展開します（`platform` は `win`・`winiov2`・`wintercept` を含むものだけ）。
2. 名前の表を先に作ります（`defalias`・`defvar`・レイヤー名）。後ろで定義したものを前で使えるようにするためです。
3. `defsrc` と各 `deflayer` を位置で突き合わせます。`deflayermap` はキーと動作の組で読みます。
4. レイヤー 0 で、元のキーをそのまま出す位置は、書きません（割り当てなしと同じ）。レイヤー 1 以降の `_` は透過なので、書きません。
5. タップホールドの時間・タップダンスの時間・同時押しの時間は、キーボードで1つなので、いちばん多い値を使います。値がまちまちなら「近似」として報告します。

`tap-hold` は、タップが修飾キーなしのキーで、ホールドが修飾キー1つなら `MT`、`layer-while-held` なら `LT` にします。それ以外は、タップダンスの「1回タップ」と「1回ホールド」にします。

## 書き出し

- `defsrc` には、どこかのレイヤーで割り当てのあるキー（レイヤー 0 では、元のキーと違うもの）と、コンボのキーだけを並べます。並びはスキャンコード順（おおむね物理配列の行の順）です。`process-unmapped-keys yes` を付けるので、並べないキーはそのまま通ります。
- 複雑な動作（括弧を含むもの）は `defalias` に出し、`deflayer` にはエイリアスの名前を置きます。列の幅をそろえて、`defsrc` と見比べやすくします。
- レイヤー名は `LayerNames` を、英数字と `-` `_` だけの形に直したもの（無ければレイヤー 0 は `base`、ほかは `layerN`）。
- `TG` は Kanata に無いので `layer-switch` にし、戻し方を報告に書きます。`TT` は `layer-while-held`、`TO`・`DF` は `layer-switch` です。
- コンボがあるときは、`defcfg` に `concurrent-tap-hold yes` を付けて `defchordsv2` を書きます。
- 書き出せないもの（`HLP`、`MARK`、アプリ別レイヤー、ヘルパーのトリガー、IME 連動、NICOLA、Kanata に名前の無いキー）は、報告に出し、ファイルの先頭にもコメントで残します。

書き出したものを取り込み直すと、対応する範囲で元に戻ることを、`KanataTests.Export_ThenImport_RoundTrips` で確かめています。

## 確かめていないこと

- 書き出した `.kbd` を、実際の Kanata（`kanata --cfg out.kbd --check`）で読ませる確認は、まだしていません。
