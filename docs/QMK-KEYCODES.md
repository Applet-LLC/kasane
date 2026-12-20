# QMK のキーコードと kasane の対応表

QMK の keymap.json の取り込み・書き出し（`kasane/Import/Qmk/`、`kasane/Export/Qmk/`）が、キーコードをどう変換するかの一覧。
あとから「なぜこのキーコードは変換できないのか」を調べたり、機能を足すことを考えたりするときに使う（開発者向け。インストーラーには入れない）。

> **この文書の表（`GENERATED` の印の間）は、`kasane/Import/Qmk/QmkKeycodes.cs` から生成している**。直接は編集しない。
> 表を直すときは `QmkKeycodes.cs` を直し、`tools/Update-QmkKeycodeDoc.ps1` で生成し直す。コードと食い違うと、試験 `QmkKeycodeDocTests` が失敗する。
> 設計は [IMPORT-QMK.md](IMPORT-QMK.md)、ブリッジとの約束は [QMK-BRIDGE-PROTOCOL.md](QMK-BRIDGE-PROTOCOL.md)。

## 1. はじめに

### 考え方: 名前ではなく意味で変換する

kasane のトークン名（`KC_BSPACE`・`KC_LCTRL` など）は、kasane の設定ファイルとドライバ（KeymapTool の C++ の表）で共有する kasane 独自の語彙なので、変えない。
QMK との変換は、名前の文字列どうしを対応させず、**意味**（動作の種類・修飾キー・スキャンコード）を経由する。

- 書き出し: kasane のトークン → `KeycodeTable.TryResolve`（意味）→ `QmkKeycodes.ToQmk`（QMK の今の名前）。
- 取り込み: QMK の名前 → `QmkKeycodes.ToKasane`（意味）→ kasane のトークン。

こうすると、kasane の古い名前が QMK 側へ出ることはなく、QMK 側の名前の変化は、`QmkKeycodes.cs` の表の中だけで吸収できる。

### 状態

| 状態 | 意味 | 書き出し | 取り込み |
|---|---|---|---|
| Current | 今の QMK の名前で、意味も同じ | この名前を使う（1 つのキーに 1 つ） | 変換する |
| Alias | 今の QMK でも使える別名 | 使わない | 変換する |
| Legacy | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | 使わない | 変換し、「古い名前です」と報告する |
| Approx | QMK では別の意味だが、Windows では kasane の同じ動作になるもの | 使わない | 「近似」と報告して変換する |
| Unsupported | QMK にはあるが、kasane に対応する動作が無いもの | — | 「変換できない」と報告し、そのキーには何も置かない |

表に無い名前は「認識できないキーコード」として、Unsupported とは別に報告する。

### 確かめた版と資料

- 確かめた日: 2026-12-17。資料は公開ドキュメント（docs.qmk.fm）だけ。QMK のソースは、kasane 本体の作業では読まない（[IMPORT-QMK.md](IMPORT-QMK.md) の「ライセンスの隔離」）。
- 表の各行の「確認元」に、確かめたページを書く。**「未確認」と書いた行は、docs.qmk.fm のページに載っておらず、QMK 0.19 までの知識から書いたもの**。ブリッジの `keycodes`（その QMK の版にある名前の一覧）で確かめられる。
- docs.qmk.fm の `keycodes_basic`・`keycodes`・`ChangeLog/20221126`・`feature_macros`・`mod_tap`・`feature_layers` を読んだ。ページに無かったもの: 古い名前の改名の一覧（`KC_BSPACE` → `KC_BACKSPACE` など）、`MC_n`・`MACRO_n`、`C_S_T`・`ALL_T`、keymap.json の `config`。

### 更新のしかた

1. docs.qmk.fm の Keycodes と ChangeLog を読み、`QmkKeycodes.cs` の表（`BaseTable`・`ApproxTable`・`UnsupportedTable`・`ShiftedTable`）を直す。確かめたら、その行の確認元を更新する（`ConfirmedAliases` に足す）。
2. `pwsh tools/Update-QmkKeycodeDoc.ps1` で、この文書の表を生成し直す。
3. 「9. 変更履歴」に、日付と確かめた QMK の版、変えた行を書く。
4. ブリッジがあれば、`kasane-qmk-bridge keycodes` の出力と、Current の行を突き合わせる（ブリッジの出力を読むだけで、QMK のファイルは読まない）。

## 2. キーごとの対応表（QMK → kasane）

<!-- BEGIN GENERATED: rows -->
#### 英字

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_A` | Current | — | `KC_A` | SC_001E | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_B` | Current | — | `KC_B` | SC_0030 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_C` | Current | — | `KC_C` | SC_002E | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_D` | Current | — | `KC_D` | SC_0020 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_E` | Current | — | `KC_E` | SC_0012 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F` | Current | — | `KC_F` | SC_0021 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_G` | Current | — | `KC_G` | SC_0022 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_H` | Current | — | `KC_H` | SC_0023 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_I` | Current | — | `KC_I` | SC_0017 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_J` | Current | — | `KC_J` | SC_0024 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_K` | Current | — | `KC_K` | SC_0025 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_L` | Current | — | `KC_L` | SC_0026 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_M` | Current | — | `KC_M` | SC_0032 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_N` | Current | — | `KC_N` | SC_0031 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_O` | Current | — | `KC_O` | SC_0018 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P` | Current | — | `KC_P` | SC_0019 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_Q` | Current | — | `KC_Q` | SC_0010 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_R` | Current | — | `KC_R` | SC_0013 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_S` | Current | — | `KC_S` | SC_001F | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_T` | Current | — | `KC_T` | SC_0014 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_U` | Current | — | `KC_U` | SC_0016 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_V` | Current | — | `KC_V` | SC_002F | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_W` | Current | — | `KC_W` | SC_0011 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_X` | Current | — | `KC_X` | SC_002D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_Y` | Current | — | `KC_Y` | SC_0015 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_Z` | Current | — | `KC_Z` | SC_002C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |

#### 数字

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_1` | Current | — | `KC_1` | SC_0002 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_2` | Current | — | `KC_2` | SC_0003 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_3` | Current | — | `KC_3` | SC_0004 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_4` | Current | — | `KC_4` | SC_0005 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_5` | Current | — | `KC_5` | SC_0006 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_6` | Current | — | `KC_6` | SC_0007 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_7` | Current | — | `KC_7` | SC_0008 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_8` | Current | — | `KC_8` | SC_0009 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_9` | Current | — | `KC_9` | SC_000A | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_0` | Current | — | `KC_0` | SC_000B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |

#### ファンクション

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_F1` | Current | — | `KC_F1` | SC_003B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F2` | Current | — | `KC_F2` | SC_003C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F3` | Current | — | `KC_F3` | SC_003D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F4` | Current | — | `KC_F4` | SC_003E | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F5` | Current | — | `KC_F5` | SC_003F | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F6` | Current | — | `KC_F6` | SC_0040 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F7` | Current | — | `KC_F7` | SC_0041 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F8` | Current | — | `KC_F8` | SC_0042 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F9` | Current | — | `KC_F9` | SC_0043 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F10` | Current | — | `KC_F10` | SC_0044 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F11` | Current | — | `KC_F11` | SC_0057 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F12` | Current | — | `KC_F12` | SC_0058 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F13` | Current | — | `KC_F13` | SC_0064 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F14` | Current | — | `KC_F14` | SC_0065 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F15` | Current | — | `KC_F15` | SC_0066 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F16` | Current | — | `KC_F16` | SC_0067 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F17` | Current | — | `KC_F17` | SC_0068 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F18` | Current | — | `KC_F18` | SC_0069 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F19` | Current | — | `KC_F19` | SC_006A | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F20` | Current | — | `KC_F20` | SC_006B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F21` | Current | — | `KC_F21` | SC_006C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F22` | Current | — | `KC_F22` | SC_006D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F23` | Current | — | `KC_F23` | SC_006E | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_F24` | Current | — | `KC_F24` | SC_0076 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |

#### テンキー

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_P0` | Current | — | `KC_KP_0` | SC_0052 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_0` | Alias | `KC_P0` | `KC_KP_0` | SC_0052 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P1` | Current | — | `KC_KP_1` | SC_004F | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_1` | Alias | `KC_P1` | `KC_KP_1` | SC_004F | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P2` | Current | — | `KC_KP_2` | SC_0050 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_2` | Alias | `KC_P2` | `KC_KP_2` | SC_0050 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P3` | Current | — | `KC_KP_3` | SC_0051 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_3` | Alias | `KC_P3` | `KC_KP_3` | SC_0051 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P4` | Current | — | `KC_KP_4` | SC_004B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_4` | Alias | `KC_P4` | `KC_KP_4` | SC_004B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P5` | Current | — | `KC_KP_5` | SC_004C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_5` | Alias | `KC_P5` | `KC_KP_5` | SC_004C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P6` | Current | — | `KC_KP_6` | SC_004D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_6` | Alias | `KC_P6` | `KC_KP_6` | SC_004D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P7` | Current | — | `KC_KP_7` | SC_0047 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_7` | Alias | `KC_P7` | `KC_KP_7` | SC_0047 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P8` | Current | — | `KC_KP_8` | SC_0048 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_8` | Alias | `KC_P8` | `KC_KP_8` | SC_0048 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_P9` | Current | — | `KC_KP_9` | SC_0049 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_9` | Alias | `KC_P9` | `KC_KP_9` | SC_0049 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_NUM` | Current | — | `KC_NUMLOCK` | SC_0045 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_NUM_LOCK` | Alias | `KC_NUM` | `KC_NUMLOCK` | SC_0045 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_NUMLOCK` | Legacy | `KC_NUM` | `KC_NUMLOCK` | SC_0045 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_PSLS` | Current | — | `KC_KP_SLASH` | SC_E035 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_SLASH` | Alias | `KC_PSLS` | `KC_KP_SLASH` | SC_E035 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_PAST` | Current | — | `KC_KP_ASTERISK` | SC_0037 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_ASTERISK` | Alias | `KC_PAST` | `KC_KP_ASTERISK` | SC_0037 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_PMNS` | Current | — | `KC_KP_MINUS` | SC_004A | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_MINUS` | Alias | `KC_PMNS` | `KC_KP_MINUS` | SC_004A | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_PPLS` | Current | — | `KC_KP_PLUS` | SC_004E | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_PLUS` | Alias | `KC_PPLS` | `KC_KP_PLUS` | SC_004E | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_PENT` | Current | — | `KC_KP_ENTER` | SC_E01C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_ENTER` | Alias | `KC_PENT` | `KC_KP_ENTER` | SC_E01C | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_PDOT` | Current | — | `KC_KP_DOT` | SC_0053 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KP_DOT` | Alias | `KC_PDOT` | `KC_KP_DOT` | SC_0053 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |

#### 基本

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_ENT` | Current | — | `KC_ENTER` | SC_001C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_ENTER` | Alias | `KC_ENT` | `KC_ENTER` | SC_001C | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_ESC` | Current | — | `KC_ESCAPE` | SC_0001 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_ESCAPE` | Alias | `KC_ESC` | `KC_ESCAPE` | SC_0001 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_BSPC` | Current | — | `KC_BSPACE` | SC_000E | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_BACKSPACE` | Alias | `KC_BSPC` | `KC_BSPACE` | SC_000E | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_BSPACE` | Legacy | `KC_BSPC` | `KC_BSPACE` | SC_000E | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_TAB` | Current | — | `KC_TAB` | SC_000F | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_SPC` | Current | — | `KC_SPACE` | SC_0039 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_SPACE` | Alias | `KC_SPC` | `KC_SPACE` | SC_0039 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_CAPS` | Current | — | `KC_CAPSLOCK` | SC_003A | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_CAPS_LOCK` | Alias | `KC_CAPS` | `KC_CAPSLOCK` | SC_003A | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_CAPSLOCK` | Legacy | `KC_CAPS` | `KC_CAPSLOCK` | SC_003A | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_APP` | Current | — | `KC_APP` | SC_E05D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_APPLICATION` | Alias | `KC_APP` | `KC_APP` | SC_E05D | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |

#### 記号

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_MINS` | Current | — | `KC_MINUS` | SC_000C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_MINUS` | Alias | `KC_MINS` | `KC_MINUS` | SC_000C | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_EQL` | Current | — | `KC_EQUAL` | SC_000D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_EQUAL` | Alias | `KC_EQL` | `KC_EQUAL` | SC_000D | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LBRC` | Current | — | `KC_LBRACKET` | SC_001A | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_LEFT_BRACKET` | Alias | `KC_LBRC` | `KC_LBRACKET` | SC_001A | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LBRACKET` | Legacy | `KC_LBRC` | `KC_LBRACKET` | SC_001A | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_RBRC` | Current | — | `KC_RBRACKET` | SC_001B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_RIGHT_BRACKET` | Alias | `KC_RBRC` | `KC_RBRACKET` | SC_001B | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_RBRACKET` | Legacy | `KC_RBRC` | `KC_RBRACKET` | SC_001B | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_BSLS` | Current | — | `KC_BSLASH` | SC_002B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_BACKSLASH` | Alias | `KC_BSLS` | `KC_BSLASH` | SC_002B | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_BSLASH` | Legacy | `KC_BSLS` | `KC_BSLASH` | SC_002B | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_SCLN` | Current | — | `KC_SCOLON` | SC_0027 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_SEMICOLON` | Alias | `KC_SCLN` | `KC_SCOLON` | SC_0027 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_SCOLON` | Legacy | `KC_SCLN` | `KC_SCOLON` | SC_0027 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_QUOT` | Current | — | `KC_QUOTE` | SC_0028 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_QUOTE` | Alias | `KC_QUOT` | `KC_QUOTE` | SC_0028 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_GRV` | Current | — | `KC_GRAVE` | SC_0029 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_GRAVE` | Alias | `KC_GRV` | `KC_GRAVE` | SC_0029 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_ZKHK` | Legacy | `KC_GRV` | `KC_GRAVE` | SC_0029 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_COMM` | Current | — | `KC_COMMA` | SC_0033 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_COMMA` | Alias | `KC_COMM` | `KC_COMMA` | SC_0033 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_DOT` | Current | — | `KC_DOT` | SC_0034 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_SLSH` | Current | — | `KC_SLASH` | SC_0035 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_SLASH` | Alias | `KC_SLSH` | `KC_SLASH` | SC_0035 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_NUBS` | Current | — | `KC_NONUS_BSLASH` | SC_0056 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_NONUS_BACKSLASH` | Alias | `KC_NUBS` | `KC_NONUS_BSLASH` | SC_0056 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_NONUS_BSLASH` | Legacy | `KC_NUBS` | `KC_NONUS_BSLASH` | SC_0056 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_NUHS` | Approx | — | `KC_BSLASH` | SC_002B | — / — | QMK では KC_BSLS（HID 0x31）と別のキー（HID 0x32）だが、Windows ではどちらも同じスキャンコード（0x2B）になる。往復すると KC_BSLS になる | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_NONUS_HASH` | Approx | — | `KC_BSLASH` | SC_002B | — / — | KC_NUHS と同じ | — | docs.qmk.fm/keycodes_basic (2026-12-17) |

#### JIS

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_INT1` | Current | — | `KC_RO` | SC_0073 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_INTERNATIONAL_1` | Alias | `KC_INT1` | `KC_RO` | SC_0073 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_RO` | Legacy | `KC_INT1` | `KC_RO` | SC_0073 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_INT2` | Current | — | `KC_KANA` | SC_0070 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_INTERNATIONAL_2` | Alias | `KC_INT2` | `KC_KANA` | SC_0070 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_KANA` | Legacy | `KC_INT2` | `KC_KANA` | SC_0070 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_INT3` | Current | — | `KC_JYEN` | SC_007D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_INTERNATIONAL_3` | Alias | `KC_INT3` | `KC_JYEN` | SC_007D | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_JYEN` | Legacy | `KC_INT3` | `KC_JYEN` | SC_007D | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_INT4` | Current | — | `KC_HENK` | SC_0079 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_INTERNATIONAL_4` | Alias | `KC_INT4` | `KC_HENK` | SC_0079 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_HENK` | Legacy | `KC_INT4` | `KC_HENK` | SC_0079 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_INT5` | Current | — | `KC_MHEN` | SC_007B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_INTERNATIONAL_5` | Alias | `KC_INT5` | `KC_MHEN` | SC_007B | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_MHEN` | Legacy | `KC_INT5` | `KC_MHEN` | SC_007B | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LNG1` | Current | — | `KC_LNG1` | SC_E0F2 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_LANGUAGE_1` | Alias | `KC_LNG1` | `KC_LNG1` | SC_E0F2 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_LANG1` | Legacy | `KC_LNG1` | `KC_LNG1` | SC_E0F2 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_HAEN` | Legacy | `KC_LNG1` | `KC_LNG1` | SC_E0F2 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LNG2` | Current | — | `KC_LNG2` | SC_E0F1 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_LANGUAGE_2` | Alias | `KC_LNG2` | `KC_LNG2` | SC_E0F1 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_LANG2` | Legacy | `KC_LNG2` | `KC_LNG2` | SC_E0F1 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_HANJ` | Legacy | `KC_LNG2` | `KC_LNG2` | SC_E0F1 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LNG5` | Approx | — | `KC_GRAVE` | SC_0029 | — / — | QMK の JIS 全角/半角。kasane では全角/半角のキー（スキャンコード 0x29。JIS 配列で全角/半角になる）にした。HID の Lang5 そのものは出さない | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_LNG3` | Unsupported | — | — | — | — / — | JIS のカタカナ。kasane の表に対応するキーが無い | SC_XXXX で出せるか、実機で確かめる | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LNG4` | Unsupported | — | — | — | — / — | JIS のひらがな。kasane の表に対応するキーが無い | 同上 | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LNG6` | Unsupported | — | — | — | — / — | 言語 6（意味なし） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LNG7` | Unsupported | — | — | — | — / — | 言語 7（意味なし） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LNG8` | Unsupported | — | — | — | — / — | 言語 8（意味なし） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LNG9` | Unsupported | — | — | — | — / — | 言語 9（意味なし） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_INT6` | Unsupported | — | — | — | — / — | JIS のテンキーの「,」。kasane の表に対応するキーが無い | SC_XXXX で出せるか、実機で確かめる | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_INT7` | Unsupported | — | — | — | — / — | 国際 7（意味なし） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_INT8` | Unsupported | — | — | — | — / — | 国際 8（意味なし） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_INT9` | Unsupported | — | — | — | — / — | 国際 9（意味なし） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |

#### 修飾キー

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_LCTL` | Current | — | `KC_LCTRL` | SC_001D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_LEFT_CTRL` | Alias | `KC_LCTL` | `KC_LCTRL` | SC_001D | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_LCTRL` | Legacy | `KC_LCTL` | `KC_LCTRL` | SC_001D | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LSFT` | Current | — | `KC_LSHIFT` | SC_002A | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_LEFT_SHIFT` | Alias | `KC_LSFT` | `KC_LSHIFT` | SC_002A | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LSHIFT` | Legacy | `KC_LSFT` | `KC_LSHIFT` | SC_002A | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LALT` | Current | — | `KC_LALT` | SC_0038 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_LEFT_ALT` | Alias | `KC_LALT` | `KC_LALT` | SC_0038 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_LOPT` | Alias | `KC_LALT` | `KC_LALT` | SC_0038 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_LGUI` | Current | — | `KC_LGUI` | SC_E05B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_LEFT_GUI` | Alias | `KC_LGUI` | `KC_LGUI` | SC_E05B | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_LCMD` | Alias | `KC_LGUI` | `KC_LGUI` | SC_E05B | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_LWIN` | Alias | `KC_LGUI` | `KC_LGUI` | SC_E05B | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_RCTL` | Current | — | `KC_RCTRL` | SC_E01D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_RIGHT_CTRL` | Alias | `KC_RCTL` | `KC_RCTRL` | SC_E01D | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_RCTRL` | Legacy | `KC_RCTL` | `KC_RCTRL` | SC_E01D | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_RSFT` | Current | — | `KC_RSHIFT` | SC_0036 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_RIGHT_SHIFT` | Alias | `KC_RSFT` | `KC_RSHIFT` | SC_0036 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_RSHIFT` | Legacy | `KC_RSFT` | `KC_RSHIFT` | SC_0036 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_RALT` | Current | — | `KC_RALT` | SC_E038 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_RIGHT_ALT` | Alias | `KC_RALT` | `KC_RALT` | SC_E038 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_ROPT` | Alias | `KC_RALT` | `KC_RALT` | SC_E038 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_ALGR` | Alias | `KC_RALT` | `KC_RALT` | SC_E038 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_RGUI` | Current | — | `KC_RGUI` | SC_E05C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_RIGHT_GUI` | Alias | `KC_RGUI` | `KC_RGUI` | SC_E05C | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_RCMD` | Alias | `KC_RGUI` | `KC_RGUI` | SC_E05C | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_RWIN` | Alias | `KC_RGUI` | `KC_RGUI` | SC_E05C | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |

#### ナビゲーション

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_PSCR` | Current | — | `KC_PSCREEN` | SC_E037 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_PRINT_SCREEN` | Alias | `KC_PSCR` | `KC_PSCREEN` | SC_E037 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_PSCREEN` | Legacy | `KC_PSCR` | `KC_PSCREEN` | SC_E037 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_SCRL` | Current | — | `KC_SCROLLLOCK` | SC_0046 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_SCROLL_LOCK` | Alias | `KC_SCRL` | `KC_SCROLLLOCK` | SC_0046 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_SCROLLLOCK` | Legacy | `KC_SCRL` | `KC_SCROLLLOCK` | SC_0046 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_PAUS` | Current | — | `KC_PAUSE` | SC_E11D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_PAUSE` | Alias | `KC_PAUS` | `KC_PAUSE` | SC_E11D | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_BRK` | Alias | `KC_PAUS` | `KC_PAUSE` | SC_E11D | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_INS` | Current | — | `KC_INSERT` | SC_E052 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_INSERT` | Alias | `KC_INS` | `KC_INSERT` | SC_E052 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_HOME` | Current | — | `KC_HOME` | SC_E047 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_PGUP` | Current | — | `KC_PGUP` | SC_E049 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_PAGE_UP` | Alias | `KC_PGUP` | `KC_PGUP` | SC_E049 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_DEL` | Current | — | `KC_DELETE` | SC_E053 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_DELETE` | Alias | `KC_DEL` | `KC_DELETE` | SC_E053 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_END` | Current | — | `KC_END` | SC_E04F | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_PGDN` | Current | — | `KC_PGDOWN` | SC_E051 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_PAGE_DOWN` | Alias | `KC_PGDN` | `KC_PGDOWN` | SC_E051 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_PGDOWN` | Legacy | `KC_PGDN` | `KC_PGDOWN` | SC_E051 | — / 0.19.0 | QMK 0.19（2022-11）の改名より前の名前。意味は今の名前と同じ | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_RGHT` | Current | — | `KC_RIGHT` | SC_E04D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_RIGHT` | Alias | `KC_RGHT` | `KC_RIGHT` | SC_E04D | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_LEFT` | Current | — | `KC_LEFT` | SC_E04B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_DOWN` | Current | — | `KC_DOWN` | SC_E050 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_UP` | Current | — | `KC_UP` | SC_E048 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |

#### メディア

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_MUTE` | Current | — | `KC_MUTE` | SC_E020 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_AUDIO_MUTE` | Alias | `KC_MUTE` | `KC_MUTE` | SC_E020 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_VOLD` | Current | — | `KC_VOLD` | SC_E02E | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_AUDIO_VOL_DOWN` | Alias | `KC_VOLD` | `KC_VOLD` | SC_E02E | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_VOLU` | Current | — | `KC_VOLU` | SC_E030 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_AUDIO_VOL_UP` | Alias | `KC_VOLU` | `KC_VOLU` | SC_E030 | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_MPLY` | Current | — | `KC_MPLY` | SC_E022 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_MEDIA_PLAY_PAUSE` | Alias | `KC_MPLY` | `KC_MPLY` | SC_E022 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_MSTP` | Current | — | `KC_MSTP` | SC_E024 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_MEDIA_STOP` | Alias | `KC_MSTP` | `KC_MSTP` | SC_E024 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_MNXT` | Current | — | `KC_MNXT` | SC_E019 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_MEDIA_NEXT_TRACK` | Alias | `KC_MNXT` | `KC_MNXT` | SC_E019 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_MPRV` | Current | — | `KC_MPRV` | SC_E010 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_MEDIA_PREV_TRACK` | Alias | `KC_MPRV` | `KC_MPRV` | SC_E010 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_KB_MUTE` | Approx | — | `KC_MUTE` | SC_E020 | — / — | QMK ではキーボードページの消音（主に macOS・Linux 用）で、KC_MUTE（コンシューマーページ）と別。Windows で効く KC_MUTE にした | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KB_VOLUME_UP` | Approx | — | `KC_VOLU` | SC_E030 | — / — | KC_KB_MUTE と同じ（音量を上げる） | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_KB_VOLUME_DOWN` | Approx | — | `KC_VOLD` | SC_E02E | — / — | KC_KB_MUTE と同じ（音量を下げる） | — | docs.qmk.fm/keycodes_basic (2026-12-17) |

#### アプリ

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_CALC` | Current | — | `KC_CALC` | SC_E021 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_CALCULATOR` | Alias | `KC_CALC` | `KC_CALC` | SC_E021 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_MAIL` | Current | — | `KC_MAIL` | SC_E06C | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_MSEL` | Current | — | `KC_MSEL` | SC_E06D | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_MEDIA_SELECT` | Alias | `KC_MSEL` | `KC_MSEL` | SC_E06D | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_MYCM` | Current | — | `KC_MYCM` | SC_E06B | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_MY_COMPUTER` | Alias | `KC_MYCM` | `KC_MYCM` | SC_E06B | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |

#### ブラウザー

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_WSCH` | Current | — | `KC_WSCH` | SC_E065 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_WWW_SEARCH` | Alias | `KC_WSCH` | `KC_WSCH` | SC_E065 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_WHOM` | Current | — | `KC_WHOM` | SC_E032 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_WWW_HOME` | Alias | `KC_WHOM` | `KC_WHOM` | SC_E032 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_WBAK` | Current | — | `KC_WBAK` | SC_E06A | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_WWW_BACK` | Alias | `KC_WBAK` | `KC_WBAK` | SC_E06A | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_WFWD` | Current | — | `KC_WFWD` | SC_E069 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_WWW_FORWARD` | Alias | `KC_WFWD` | `KC_WFWD` | SC_E069 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_WSTP` | Current | — | `KC_WSTP` | SC_E068 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_WWW_STOP` | Alias | `KC_WSTP` | `KC_WSTP` | SC_E068 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_WREF` | Current | — | `KC_WREF` | SC_E067 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_WWW_REFRESH` | Alias | `KC_WREF` | `KC_WREF` | SC_E067 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_WFAV` | Current | — | `KC_WFAV` | SC_E066 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_WWW_FAVORITES` | Alias | `KC_WFAV` | `KC_WFAV` | SC_E066 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |

#### システム

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_PWR` | Current | — | `KC_PWR` | SC_E05E | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_SYSTEM_POWER` | Alias | `KC_PWR` | `KC_PWR` | SC_E05E | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_SLEP` | Current | — | `KC_SLEP` | SC_E05F | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_SYSTEM_SLEEP` | Alias | `KC_SLEP` | `KC_SLEP` | SC_E05F | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_WAKE` | Current | — | `KC_WAKE` | SC_E063 | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_SYSTEM_WAKE` | Alias | `KC_WAKE` | `KC_WAKE` | SC_E063 | — / — | — | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_KB_POWER` | Approx | — | `KC_PWR` | SC_E05E | — / — | QMK ではキーボードページの電源キー（macOS では約 3 秒の長押しが要る）で、KC_PWR（システムの電源）と別。KC_PWR にした | — | docs.qmk.fm/keycodes_basic (2026-12-17) |

#### Shift つきの記号

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_EXLM` | Alias | `LSFT(KC_1)` | `LSFT(KC_1)` | SC_0002 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_EXCLAIM` | Alias | `KC_EXLM` | `LSFT(KC_1)` | SC_0002 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_AT` | Alias | `LSFT(KC_2)` | `LSFT(KC_2)` | SC_0003 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_HASH` | Alias | `LSFT(KC_3)` | `LSFT(KC_3)` | SC_0004 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_DLR` | Alias | `LSFT(KC_4)` | `LSFT(KC_4)` | SC_0005 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_DOLLAR` | Alias | `KC_DLR` | `LSFT(KC_4)` | SC_0005 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_PERC` | Alias | `LSFT(KC_5)` | `LSFT(KC_5)` | SC_0006 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_PERCENT` | Alias | `KC_PERC` | `LSFT(KC_5)` | SC_0006 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_CIRC` | Alias | `LSFT(KC_6)` | `LSFT(KC_6)` | SC_0007 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_CIRCUMFLEX` | Alias | `KC_CIRC` | `LSFT(KC_6)` | SC_0007 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_AMPR` | Alias | `LSFT(KC_7)` | `LSFT(KC_7)` | SC_0008 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_AMPERSAND` | Alias | `KC_AMPR` | `LSFT(KC_7)` | SC_0008 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_ASTR` | Alias | `LSFT(KC_8)` | `LSFT(KC_8)` | SC_0009 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_ASTERISK` | Alias | `KC_ASTR` | `LSFT(KC_8)` | SC_0009 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_LPRN` | Alias | `LSFT(KC_9)` | `LSFT(KC_9)` | SC_000A + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_LEFT_PAREN` | Alias | `KC_LPRN` | `LSFT(KC_9)` | SC_000A + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_RPRN` | Alias | `LSFT(KC_0)` | `LSFT(KC_0)` | SC_000B + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_RIGHT_PAREN` | Alias | `KC_RPRN` | `LSFT(KC_0)` | SC_000B + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_UNDS` | Alias | `LSFT(KC_MINUS)` | `LSFT(KC_MINUS)` | SC_000C + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_UNDERSCORE` | Alias | `KC_UNDS` | `LSFT(KC_MINUS)` | SC_000C + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_PLUS` | Alias | `LSFT(KC_EQUAL)` | `LSFT(KC_EQUAL)` | SC_000D + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_LCBR` | Alias | `LSFT(KC_LBRACKET)` | `LSFT(KC_LBRACKET)` | SC_001A + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_LEFT_CURLY_BRACE` | Alias | `KC_LCBR` | `LSFT(KC_LBRACKET)` | SC_001A + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_RCBR` | Alias | `LSFT(KC_RBRACKET)` | `LSFT(KC_RBRACKET)` | SC_001B + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_RIGHT_CURLY_BRACE` | Alias | `KC_RCBR` | `LSFT(KC_RBRACKET)` | SC_001B + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_PIPE` | Alias | `LSFT(KC_BSLASH)` | `LSFT(KC_BSLASH)` | SC_002B + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_COLN` | Alias | `LSFT(KC_SCOLON)` | `LSFT(KC_SCOLON)` | SC_0027 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_COLON` | Alias | `KC_COLN` | `LSFT(KC_SCOLON)` | SC_0027 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_DQUO` | Alias | `LSFT(KC_QUOTE)` | `LSFT(KC_QUOTE)` | SC_0028 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_DOUBLE_QUOTE` | Alias | `KC_DQUO` | `LSFT(KC_QUOTE)` | SC_0028 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_DQT` | Alias | `KC_DQUO` | `LSFT(KC_QUOTE)` | SC_0028 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_LABK` | Alias | `LSFT(KC_COMMA)` | `LSFT(KC_COMMA)` | SC_0033 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_LEFT_ANGLE_BRACKET` | Alias | `KC_LABK` | `LSFT(KC_COMMA)` | SC_0033 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_LT` | Alias | `KC_LABK` | `LSFT(KC_COMMA)` | SC_0033 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_RABK` | Alias | `LSFT(KC_DOT)` | `LSFT(KC_DOT)` | SC_0034 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_RIGHT_ANGLE_BRACKET` | Alias | `KC_RABK` | `LSFT(KC_DOT)` | SC_0034 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_GT` | Alias | `KC_RABK` | `LSFT(KC_DOT)` | SC_0034 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_QUES` | Alias | `LSFT(KC_SLASH)` | `LSFT(KC_SLASH)` | SC_0035 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_QUESTION` | Alias | `KC_QUES` | `LSFT(KC_SLASH)` | SC_0035 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_TILD` | Alias | `LSFT(KC_GRAVE)` | `LSFT(KC_GRAVE)` | SC_0029 + LSFT | — / — | QMK のキーコードは文字ではなく、キーの位置と Shift を表す。JIS 配列の PC では、出る文字が US と違う（例: KC_AT = Shift+2 は JIS では「"」） | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |
| `KC_TILDE` | Alias | `KC_TILD` | `LSFT(KC_GRAVE)` | SC_0029 + LSFT | — / — | — | — | docs.qmk.fm/keycodes_us_ansi_shifted (2026-12-17) |

#### ファームウェア

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `QK_BOOT` | Unsupported | — | — | — | — / — | ブートローダーへ入る QMK のファームウェアの機能。kasane（Windows のドライバ）には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `QK_REBOOT` | Unsupported | — | — | — | — / — | キーボードの再起動。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `QK_CLEAR_EEPROM` | Unsupported | — | — | — | — / — | キーボードの EEPROM を消す機能。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `QK_DEBUG_TOGGLE` | Unsupported | — | — | — | — / — | キーボードのデバッグ。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `RESET` | Unsupported | — | — | — | — / — | QMK 0.19 で廃止された（QK_BOOT になった）。QK_BOOT も kasane には対応する動作が無い | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |

#### マウス

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_MS_*` | Unsupported | — | — | — | — / — | kasane のドライバは、マウスの入力を作らない（キーボードの入力だけ） | ヘルパー動作（SendInput）でマウスを動かす | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_BTN*` | Unsupported | — | — | — | — / — | 同上 | ヘルパー動作でボタンを押す | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_WH_*` | Unsupported | — | — | — | — / — | 同上（ホイール） | ヘルパー動作でホイールを回す | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KC_ACL*` | Unsupported | — | — | — | — / — | 同上（加速） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |

#### ライト

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `RGB_*` | Unsupported | — | — | — | — / — | キーボードの LED の制御。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `RM_*` | Unsupported | — | — | — | — / — | 同上（RGB マトリックス） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `UG_*` | Unsupported | — | — | — | — / — | 同上（アンダーグロー） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `BL_*` | Unsupported | — | — | — | — / — | バックライトの制御。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |

#### オーディオ

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `AU_*` | Unsupported | — | — | — | — / — | ブザーなどの制御。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `MU_*` | Unsupported | — | — | — | — / — | 同上（ミュージックモード） | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |

#### QMK 独自

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `QK_GESC` | Unsupported | — | — | — | — / — | Grave Escape（Shift・GUI を押しているときだけ ` にする）。kasane にはキー置換があるが、押している修飾キーで変わる動きを 1 つのキーにまとめる機能は無い | キー置換（Shift+Esc → ~）で近い動きにできる | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `CW_TOGG` | Unsupported | — | — | — | — / — | Caps Word。kasane には対応する動作が無い | ヘルパー動作で作る | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `QK_REPEAT_KEY` | Unsupported | — | — | — | — / — | 直前のキーを繰り返す。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `QK_LEAD` | Unsupported | — | — | — | — / — | リーダーキー。kasane には対応する動作が無い | ヘルパー動作で作る | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `QK_LOCK` | Unsupported | — | — | — | — / — | キーのロック。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `DM_*` | Unsupported | — | — | — | — / — | ダイナミックマクロ。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `UC(*)` | Unsupported | — | — | — | — / — | Unicode の入力。kasane には対応する動作が無い | ヘルパー動作（文字入力）で近い動きにできる | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `TD(*)` | Unsupported | — | — | — | — / — | keymap.json にはタップダンスの定義を書けない。kasane の TAPDANCE は、keymap.c 一式の書き出しで TD(n) と定義にする | keymap.c の取り込み（ブリッジの c2json） | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `QK_COMBO_*` | Unsupported | — | — | — | — / — | コンボの ON/OFF。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |
| `KO_*` | Unsupported | — | — | — | — / — | キー置換の ON/OFF。kasane には対応する動作が無い | — | 未確認: docs.qmk.fm のページに記載なし。QMK 0.19 までの知識。ブリッジの keycodes で確かめる |

#### 特別

| QMK の名前 | 状態 | 今の名前 | kasane のトークン | スキャンコード | 加わった版 / 消えた版 | 理由・備考 | 将来の対応案 | 確認元 |
|---|---|---|---|---|---|---|---|---|
| `KC_TRNS` | Current | — | `KC_TRNS` | — | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `KC_TRANSPARENT` | Alias | `KC_TRNS` | `KC_TRNS` | — | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `_______` | Alias | `KC_TRNS` | `KC_TRNS` | — | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
| `KC_NO` | Current | — | `KC_NO` | — | — / — | — | — | docs.qmk.fm/keycodes_basic (2026-12-17) |
| `XXXXXXX` | Alias | `KC_NO` | `KC_NO` | — | — / — | — | — | docs.qmk.fm/keycodes, /ChangeLog/20221126 (2026-12-17) |
<!-- END GENERATED: rows -->

## 3. kasane から QMK への対応表

<!-- BEGIN GENERATED: kasane-to-qmk -->
| kasane のトークン | スキャンコード | 書き出す QMK の名前 | 備考 |
|---|---|---|---|
| `KC_A` | SC_001E | `KC_A` |  |
| `KC_B` | SC_0030 | `KC_B` |  |
| `KC_C` | SC_002E | `KC_C` |  |
| `KC_D` | SC_0020 | `KC_D` |  |
| `KC_E` | SC_0012 | `KC_E` |  |
| `KC_F` | SC_0021 | `KC_F` |  |
| `KC_G` | SC_0022 | `KC_G` |  |
| `KC_H` | SC_0023 | `KC_H` |  |
| `KC_I` | SC_0017 | `KC_I` |  |
| `KC_J` | SC_0024 | `KC_J` |  |
| `KC_K` | SC_0025 | `KC_K` |  |
| `KC_L` | SC_0026 | `KC_L` |  |
| `KC_M` | SC_0032 | `KC_M` |  |
| `KC_N` | SC_0031 | `KC_N` |  |
| `KC_O` | SC_0018 | `KC_O` |  |
| `KC_P` | SC_0019 | `KC_P` |  |
| `KC_Q` | SC_0010 | `KC_Q` |  |
| `KC_R` | SC_0013 | `KC_R` |  |
| `KC_S` | SC_001F | `KC_S` |  |
| `KC_T` | SC_0014 | `KC_T` |  |
| `KC_U` | SC_0016 | `KC_U` |  |
| `KC_V` | SC_002F | `KC_V` |  |
| `KC_W` | SC_0011 | `KC_W` |  |
| `KC_X` | SC_002D | `KC_X` |  |
| `KC_Y` | SC_0015 | `KC_Y` |  |
| `KC_Z` | SC_002C | `KC_Z` |  |
| `KC_1` | SC_0002 | `KC_1` |  |
| `KC_2` | SC_0003 | `KC_2` |  |
| `KC_3` | SC_0004 | `KC_3` |  |
| `KC_4` | SC_0005 | `KC_4` |  |
| `KC_5` | SC_0006 | `KC_5` |  |
| `KC_6` | SC_0007 | `KC_6` |  |
| `KC_7` | SC_0008 | `KC_7` |  |
| `KC_8` | SC_0009 | `KC_8` |  |
| `KC_9` | SC_000A | `KC_9` |  |
| `KC_0` | SC_000B | `KC_0` |  |
| `KC_ENTER` | SC_001C | `KC_ENT` | kasane の別名: `KC_ENT` |
| `KC_ESCAPE` | SC_0001 | `KC_ESC` | kasane の別名: `KC_ESC` |
| `KC_BSPACE` | SC_000E | `KC_BSPC` | kasane の別名: `KC_BSPC` |
| `KC_TAB` | SC_000F | `KC_TAB` |  |
| `KC_SPACE` | SC_0039 | `KC_SPC` | kasane の別名: `KC_SPC` |
| `KC_MINUS` | SC_000C | `KC_MINS` | kasane の別名: `KC_MINS` |
| `KC_EQUAL` | SC_000D | `KC_EQL` | kasane の別名: `KC_EQL` |
| `KC_LBRACKET` | SC_001A | `KC_LBRC` | kasane の別名: `KC_LBRC` |
| `KC_RBRACKET` | SC_001B | `KC_RBRC` | kasane の別名: `KC_RBRC` |
| `KC_BSLASH` | SC_002B | `KC_BSLS` | kasane の別名: `KC_BSLS` `KC_NONUS_HASH` `KC_NUHS` |
| `KC_SCOLON` | SC_0027 | `KC_SCLN` | kasane の別名: `KC_SCLN` |
| `KC_QUOTE` | SC_0028 | `KC_QUOT` | kasane の別名: `KC_QUOT` |
| `KC_GRAVE` | SC_0029 | `KC_GRV` | kasane の別名: `KC_GRV` `KC_ZKHK` |
| `KC_COMMA` | SC_0033 | `KC_COMM` | kasane の別名: `KC_COMM` |
| `KC_DOT` | SC_0034 | `KC_DOT` |  |
| `KC_SLASH` | SC_0035 | `KC_SLSH` | kasane の別名: `KC_SLSH` |
| `KC_NONUS_BSLASH` | SC_0056 | `KC_NUBS` | kasane の別名: `KC_NUBS` |
| `KC_CAPSLOCK` | SC_003A | `KC_CAPS` | kasane の別名: `KC_CAPS` |
| `KC_RO` | SC_0073 | `KC_INT1` | kasane の別名: `KC_INT1` |
| `KC_KANA` | SC_0070 | `KC_INT2` | kasane の別名: `KC_INT2` |
| `KC_JYEN` | SC_007D | `KC_INT3` | kasane の別名: `KC_INT3` |
| `KC_HENK` | SC_0079 | `KC_INT4` | kasane の別名: `KC_INT4` |
| `KC_MHEN` | SC_007B | `KC_INT5` | kasane の別名: `KC_INT5` |
| `KC_LNG1` | SC_E0F2 | `KC_LNG1` | kasane の別名: `KC_LANG1` `KC_HAEN` |
| `KC_LNG2` | SC_E0F1 | `KC_LNG2` | kasane の別名: `KC_LANG2` `KC_HANJ` |
| `KC_F1` | SC_003B | `KC_F1` |  |
| `KC_F2` | SC_003C | `KC_F2` |  |
| `KC_F3` | SC_003D | `KC_F3` |  |
| `KC_F4` | SC_003E | `KC_F4` |  |
| `KC_F5` | SC_003F | `KC_F5` |  |
| `KC_F6` | SC_0040 | `KC_F6` |  |
| `KC_F7` | SC_0041 | `KC_F7` |  |
| `KC_F8` | SC_0042 | `KC_F8` |  |
| `KC_F9` | SC_0043 | `KC_F9` |  |
| `KC_F10` | SC_0044 | `KC_F10` |  |
| `KC_F11` | SC_0057 | `KC_F11` |  |
| `KC_F12` | SC_0058 | `KC_F12` |  |
| `KC_LCTRL` | SC_001D | `KC_LCTL` | kasane の別名: `KC_LCTL` |
| `KC_LSHIFT` | SC_002A | `KC_LSFT` | kasane の別名: `KC_LSFT` |
| `KC_LALT` | SC_0038 | `KC_LALT` |  |
| `KC_LGUI` | SC_E05B | `KC_LGUI` | kasane の別名: `KC_LCMD` `KC_LWIN` |
| `KC_RCTRL` | SC_E01D | `KC_RCTL` | kasane の別名: `KC_RCTL` |
| `KC_RSHIFT` | SC_0036 | `KC_RSFT` | kasane の別名: `KC_RSFT` |
| `KC_RALT` | SC_E038 | `KC_RALT` | kasane の別名: `KC_ALGR` |
| `KC_RGUI` | SC_E05C | `KC_RGUI` | kasane の別名: `KC_RCMD` `KC_RWIN` |
| `KC_APP` | SC_E05D | `KC_APP` | kasane の別名: `KC_APPLICATION` |
| `KC_PSCREEN` | SC_E037 | `KC_PSCR` | kasane の別名: `KC_PSCR` |
| `KC_SCROLLLOCK` | SC_0046 | `KC_SCRL` | kasane の別名: `KC_SCRL` |
| `KC_PAUSE` | SC_E11D | `KC_PAUS` | kasane の別名: `KC_PAUS` `KC_BRK` |
| `KC_INSERT` | SC_E052 | `KC_INS` | kasane の別名: `KC_INS` |
| `KC_HOME` | SC_E047 | `KC_HOME` |  |
| `KC_PGUP` | SC_E049 | `KC_PGUP` |  |
| `KC_DELETE` | SC_E053 | `KC_DEL` | kasane の別名: `KC_DEL` |
| `KC_END` | SC_E04F | `KC_END` |  |
| `KC_PGDOWN` | SC_E051 | `KC_PGDN` | kasane の別名: `KC_PGDN` |
| `KC_RIGHT` | SC_E04D | `KC_RGHT` | kasane の別名: `KC_RGHT` |
| `KC_LEFT` | SC_E04B | `KC_LEFT` |  |
| `KC_DOWN` | SC_E050 | `KC_DOWN` |  |
| `KC_UP` | SC_E048 | `KC_UP` |  |
| `KC_NUMLOCK` | SC_0045 | `KC_NUM` | kasane の別名: `KC_NUM` |
| `KC_KP_SLASH` | SC_E035 | `KC_PSLS` | kasane の別名: `KC_PSLS` |
| `KC_KP_ASTERISK` | SC_0037 | `KC_PAST` | kasane の別名: `KC_PAST` |
| `KC_KP_MINUS` | SC_004A | `KC_PMNS` | kasane の別名: `KC_PMNS` |
| `KC_KP_PLUS` | SC_004E | `KC_PPLS` | kasane の別名: `KC_PPLS` |
| `KC_KP_ENTER` | SC_E01C | `KC_PENT` | kasane の別名: `KC_PENT` |
| `KC_KP_1` | SC_004F | `KC_P1` | kasane の別名: `KC_P1` |
| `KC_KP_2` | SC_0050 | `KC_P2` | kasane の別名: `KC_P2` |
| `KC_KP_3` | SC_0051 | `KC_P3` | kasane の別名: `KC_P3` |
| `KC_KP_4` | SC_004B | `KC_P4` | kasane の別名: `KC_P4` |
| `KC_KP_5` | SC_004C | `KC_P5` | kasane の別名: `KC_P5` |
| `KC_KP_6` | SC_004D | `KC_P6` | kasane の別名: `KC_P6` |
| `KC_KP_7` | SC_0047 | `KC_P7` | kasane の別名: `KC_P7` |
| `KC_KP_8` | SC_0048 | `KC_P8` | kasane の別名: `KC_P8` |
| `KC_KP_9` | SC_0049 | `KC_P9` | kasane の別名: `KC_P9` |
| `KC_KP_0` | SC_0052 | `KC_P0` | kasane の別名: `KC_P0` |
| `KC_KP_DOT` | SC_0053 | `KC_PDOT` | kasane の別名: `KC_PDOT` |
| `KC_MUTE` | SC_E020 | `KC_MUTE` | kasane の別名: `KC_KB_MUTE` |
| `KC_VOLD` | SC_E02E | `KC_VOLD` | kasane の別名: `KC_KB_VOLUME_DOWN` |
| `KC_VOLU` | SC_E030 | `KC_VOLU` | kasane の別名: `KC_KB_VOLUME_UP` |
| `KC_MPLY` | SC_E022 | `KC_MPLY` | kasane の別名: `KC_MEDIA_PLAY_PAUSE` |
| `KC_MSTP` | SC_E024 | `KC_MSTP` | kasane の別名: `KC_MEDIA_STOP` |
| `KC_MNXT` | SC_E019 | `KC_MNXT` | kasane の別名: `KC_MEDIA_NEXT_TRACK` |
| `KC_MPRV` | SC_E010 | `KC_MPRV` | kasane の別名: `KC_MEDIA_PREV_TRACK` |
| `KC_CALC` | SC_E021 | `KC_CALC` | kasane の別名: `KC_CALCULATOR` |
| `KC_F13` | SC_0064 | `KC_F13` |  |
| `KC_F14` | SC_0065 | `KC_F14` |  |
| `KC_F15` | SC_0066 | `KC_F15` |  |
| `KC_F16` | SC_0067 | `KC_F16` |  |
| `KC_F17` | SC_0068 | `KC_F17` |  |
| `KC_F18` | SC_0069 | `KC_F18` |  |
| `KC_F19` | SC_006A | `KC_F19` |  |
| `KC_F20` | SC_006B | `KC_F20` |  |
| `KC_F21` | SC_006C | `KC_F21` |  |
| `KC_F22` | SC_006D | `KC_F22` |  |
| `KC_F23` | SC_006E | `KC_F23` |  |
| `KC_F24` | SC_0076 | `KC_F24` |  |
| `KC_WSCH` | SC_E065 | `KC_WSCH` | kasane の別名: `KC_WWW_SEARCH` |
| `KC_WHOM` | SC_E032 | `KC_WHOM` | kasane の別名: `KC_WWW_HOME` |
| `KC_WBAK` | SC_E06A | `KC_WBAK` | kasane の別名: `KC_WWW_BACK` |
| `KC_WFWD` | SC_E069 | `KC_WFWD` | kasane の別名: `KC_WWW_FORWARD` |
| `KC_WSTP` | SC_E068 | `KC_WSTP` | kasane の別名: `KC_WWW_STOP` |
| `KC_WREF` | SC_E067 | `KC_WREF` | kasane の別名: `KC_WWW_REFRESH` |
| `KC_WFAV` | SC_E066 | `KC_WFAV` | kasane の別名: `KC_WWW_FAVORITES` |
| `KC_MAIL` | SC_E06C | `KC_MAIL` |  |
| `KC_MSEL` | SC_E06D | `KC_MSEL` | kasane の別名: `KC_MEDIA_SELECT` |
| `KC_MYCM` | SC_E06B | `KC_MYCM` | kasane の別名: `KC_MY_COMPUTER` |
| `KC_PWR` | SC_E05E | `KC_PWR` | kasane の別名: `KC_SYSTEM_POWER` |
| `KC_SLEP` | SC_E05F | `KC_SLEP` | kasane の別名: `KC_SYSTEM_SLEEP` |
| `KC_WAKE` | SC_E063 | `KC_WAKE` | kasane の別名: `KC_SYSTEM_WAKE` |

`SC_XXXX`（表に名前の無いキー）は、QMK に名前があれば上の表のものになり、無ければ「QMK に、このキーの名前がありません」と報告して書き出さない。
<!-- END GENERATED: kasane-to-qmk -->

## 4. 関数の形（レイヤー・Mod-Tap・修飾キーつきのキー・マクロ）

<!-- BEGIN GENERATED: functions -->
| QMK の形 | kasane | 備考 | 確認元 |
|---|---|---|---|
| `MO(n) / TG(n) / TO(n) / TT(n) / DF(n) / OSL(n)` | `同じ形` | レイヤーは 0〜15 の数字。名前（_FN など）は keymap.json には書けないので、数字だけ読む | docs.qmk.fm/mod_tap, /feature_layers, /feature_advanced_keycodes (2026-12-17) |
| `PDF(n)` | `DF(n)` | 近似。電源を切っても残す指定（EEPROM）は kasane に無い | docs.qmk.fm/mod_tap, /feature_layers, /feature_advanced_keycodes (2026-12-17) |
| `LT(n, kc)` | `LT(n,kc)` | kc は基本のキーだけ（QMK も同じ制限） | docs.qmk.fm/mod_tap, /feature_layers, /feature_advanced_keycodes (2026-12-17) |
| `MT(mod, kc) / LCTL_T(kc) など` | `MT(MOD_xxx,kc)` | kasane の MT は修飾キー 1 つだけ。複数あれば最初の 1 つにして近似と報告する | docs.qmk.fm/mod_tap, /feature_layers, /feature_advanced_keycodes (2026-12-17) |
| `LM(n, mod)` | `LM(n,MOD_xxx)` | 同じ形 | docs.qmk.fm/mod_tap, /feature_layers, /feature_advanced_keycodes (2026-12-17) |
| `OSM(mod)` | `OSM(MOD_xxx)` | 同じ形 | docs.qmk.fm/mod_tap, /feature_layers, /feature_advanced_keycodes (2026-12-17) |
| `LCTL(kc) / C(kc) / LCA(kc) / MEH(kc) / HYPR(kc) など` | `LCTL(LALT(kc)) の入れ子` | キーに修飾キーを付ける | docs.qmk.fm/mod_tap, /feature_layers, /feature_advanced_keycodes (2026-12-17) |
| `QK_MACRO_n` | `MACRO(n)` | keymap.json の macros[n]（最大 32 個）。書き出しは MACRO(n) → QK_MACRO_n | docs.qmk.fm/feature_macros (2026-12-17) |
| `TD(n)` | `TAPDANCE(n)` | 定義は keymap.c に書く。keymap.json には書けないので、keymap.c 一式の書き出しだけで TD(n) にする | docs.qmk.fm/features/tap_dance (2026-12-17) |
<!-- END GENERATED: functions -->

## 5. 機能ごとの対応

| 機能 | keymap.json（取り込み） | keymap.json（書き出し） | keymap.c 一式（書き出し） | 理由・備考 |
|---|---|---|---|---|
| キーの割り当て（レイヤー 0〜15） | ○ | ○ | ○ | 位置 → 物理キーの対応が要る（テンプレート、またはブリッジ） |
| レイヤーの名前 | — | — | ○（enum） | keymap.json に、レイヤーの名前を書く場所が無い |
| マクロ | ○（最大 32 個。down・up・delay・beep は省く） | ○（tap だけ） | ○（`process_record_user`） | kasane のマクロは、キーを順にタップするだけ |
| タップダンス | ✕ | ✕ | ○ | keymap.json に定義を書けない。QMK の `TD(n)` は、定義が keymap.c にある |
| コンボ | ✕ | ✕ | ○ | 同上（`COMBO_ENABLE`）。メンバーは物理位置ではなくキーコードで決まる |
| キー置換 | ✕ | ✕ | ○ | 同上（`KEY_OVERRIDE_ENABLE`） |
| タイミング・判定方式 | ✕（config は docs に形が無い） | ✕ | ○（config.h） | `TAPPING_TERM`・`COMBO_TERM`・`HOLD_ON_OTHER_KEY_PRESS` など |
| ヘルパー動作・トリガー・アプリ別レイヤー・IME 連動 | ✕ | ✕ | ✕ | QMK（キーボードの中）には無い、Windows 側の機能 |
| NICOLA・かな配列 | ✕ | ✕ | ✕ | 同上 |

## 6. 意味がずれるもの

| QMK 側 | kasane 側 | 扱い | なぜそう決めたか |
|---|---|---|---|
| `KC_BSLS`（HID 0x31）と `KC_NUHS`（HID 0x32）は別のキー | どちらもスキャンコード 0x2B | 書き出しは `KC_BSLS`。`KC_NUHS` の取り込みは近似 | Windows では、どちらも同じスキャンコードになるため |
| `KC_MUTE`・`KC_VOLU`・`KC_VOLD`（コンシューマーページ）と `KC_KB_MUTE`・`KC_KB_VOLUME_UP`・`KC_KB_VOLUME_DOWN`（主に macOS・Linux 用） | `KC_KB_*` を別名にして、同じスキャンコードにしている | 書き出しは `KC_MUTE` など。`KC_KB_*` の取り込みは近似 | Windows で効くのは、コンシューマーページ側 |
| `KC_PWR`（システムの電源）と `KC_KB_POWER` | `KC_PWR` だけ | `KC_KB_POWER` の取り込みは近似 | 同上 |
| `KC_LNG5` = JIS の全角/半角（docs.qmk.fm） | 全角/半角は `KC_ZKHK`（0x29）。0x76 は F24 | `KC_LNG5` の取り込みは、全角/半角のキー（`KC_ZKHK`）に近似 | 利用者が意図するのは全角/半角。HID の Lang5 そのものは kasane の表に無い |
| `KC_GRV` | kasane の `KC_ZKHK` と同じスキャンコード | 書き出しは `KC_GRV` | JIS 配列の PC では、これが全角/半角のキーになる |
| `KC_EXLM` など、Shift つきの記号の別名 | スキャンコード + Shift | `LSFT(KC_1)` などにする | QMK のキーコードは、文字ではなく、キーの位置と Shift を表す。JIS の PC では、出る文字が US と違う（`KC_AT` = Shift+2 は「"」になる） |
| `JP_xxx` など言語別のキーコード（`host_language`） | 表に無い | 読めない。ブリッジの `normalize` で `KC_xxx` に直せれば読む | 取り込みは US の名前だけ |
| `MT(mod, kc)` の mod に複数の修飾キー | MT は修飾キー 1 つだけ | 最初の 1 つにして近似 | kasane のモデルの制限 |
| kasane の `MACRO(n)` と、古い QMK の `MACRO()`（action 系） | 名前が同じで意味が違う | 書き出しは必ず `QK_MACRO_n` | 混同を避ける |
| QMK 0.19 の改名より前の名前 | kasane の表は、古い名前を正式名にしている | 書き出しには出さない。取り込みは Legacy として受ける | QMK が受け付けなくなるため |

## 7. 未対応の一覧と、対応するには何が要るか

<!-- BEGIN GENERATED: unsupported -->
**近似になるもの(Approx)**

- `KC_NUHS` — QMK では KC_BSLS（HID 0x31）と別のキー（HID 0x32）だが、Windows ではどちらも同じスキャンコード（0x2B）になる。往復すると KC_BSLS になる
- `KC_NONUS_HASH` — KC_NUHS と同じ
- `KC_KB_MUTE` — QMK ではキーボードページの消音（主に macOS・Linux 用）で、KC_MUTE（コンシューマーページ）と別。Windows で効く KC_MUTE にした
- `KC_KB_VOLUME_UP` — KC_KB_MUTE と同じ（音量を上げる）
- `KC_KB_VOLUME_DOWN` — KC_KB_MUTE と同じ（音量を下げる）
- `KC_KB_POWER` — QMK ではキーボードページの電源キー（macOS では約 3 秒の長押しが要る）で、KC_PWR（システムの電源）と別。KC_PWR にした
- `KC_LNG5` — QMK の JIS 全角/半角。kasane では全角/半角のキー（スキャンコード 0x29。JIS 配列で全角/半角になる）にした。HID の Lang5 そのものは出さない

**変換できないもの(Unsupported): ファームウェア**

- `QK_BOOT` — ブートローダーへ入る QMK のファームウェアの機能。kasane（Windows のドライバ）には対応する動作が無い
- `QK_REBOOT` — キーボードの再起動。kasane には対応する動作が無い
- `QK_CLEAR_EEPROM` — キーボードの EEPROM を消す機能。kasane には対応する動作が無い
- `QK_DEBUG_TOGGLE` — キーボードのデバッグ。kasane には対応する動作が無い
- `RESET` — QMK 0.19 で廃止された（QK_BOOT になった）。QK_BOOT も kasane には対応する動作が無い

**変換できないもの(Unsupported): マウス**

- `KC_MS_*` — kasane のドライバは、マウスの入力を作らない（キーボードの入力だけ）  
  対応案: ヘルパー動作（SendInput）でマウスを動かす
- `KC_BTN*` — 同上  
  対応案: ヘルパー動作でボタンを押す
- `KC_WH_*` — 同上（ホイール）  
  対応案: ヘルパー動作でホイールを回す
- `KC_ACL*` — 同上（加速）

**変換できないもの(Unsupported): ライト**

- `RGB_*` — キーボードの LED の制御。kasane には対応する動作が無い
- `RM_*` — 同上（RGB マトリックス）
- `UG_*` — 同上（アンダーグロー）
- `BL_*` — バックライトの制御。kasane には対応する動作が無い

**変換できないもの(Unsupported): オーディオ**

- `AU_*` — ブザーなどの制御。kasane には対応する動作が無い
- `MU_*` — 同上（ミュージックモード）

**変換できないもの(Unsupported): JIS**

- `KC_LNG3` — JIS のカタカナ。kasane の表に対応するキーが無い  
  対応案: SC_XXXX で出せるか、実機で確かめる
- `KC_LNG4` — JIS のひらがな。kasane の表に対応するキーが無い  
  対応案: 同上
- `KC_LNG6` — 言語 6（意味なし）
- `KC_LNG7` — 言語 7（意味なし）
- `KC_LNG8` — 言語 8（意味なし）
- `KC_LNG9` — 言語 9（意味なし）
- `KC_INT6` — JIS のテンキーの「,」。kasane の表に対応するキーが無い  
  対応案: SC_XXXX で出せるか、実機で確かめる
- `KC_INT7` — 国際 7（意味なし）
- `KC_INT8` — 国際 8（意味なし）
- `KC_INT9` — 国際 9（意味なし）

**変換できないもの(Unsupported): QMK 独自**

- `QK_GESC` — Grave Escape（Shift・GUI を押しているときだけ ` にする）。kasane にはキー置換があるが、押している修飾キーで変わる動きを 1 つのキーにまとめる機能は無い  
  対応案: キー置換（Shift+Esc → ~）で近い動きにできる
- `CW_TOGG` — Caps Word。kasane には対応する動作が無い  
  対応案: ヘルパー動作で作る
- `QK_REPEAT_KEY` — 直前のキーを繰り返す。kasane には対応する動作が無い
- `QK_LEAD` — リーダーキー。kasane には対応する動作が無い  
  対応案: ヘルパー動作で作る
- `QK_LOCK` — キーのロック。kasane には対応する動作が無い
- `DM_*` — ダイナミックマクロ。kasane には対応する動作が無い
- `UC(*)` — Unicode の入力。kasane には対応する動作が無い  
  対応案: ヘルパー動作（文字入力）で近い動きにできる
- `TD(*)` — keymap.json にはタップダンスの定義を書けない。kasane の TAPDANCE は、keymap.c 一式の書き出しで TD(n) と定義にする  
  対応案: keymap.c の取り込み（ブリッジの c2json）
- `QK_COMBO_*` — コンボの ON/OFF。kasane には対応する動作が無い
- `KO_*` — キー置換の ON/OFF。kasane には対応する動作が無い
<!-- END GENERATED: unsupported -->

### 対応に必要なもの（検討メモ）

| 変換できないもの | 対応に要るもの | 見通し |
|---|---|---|
| マウスキー（`KC_MS_*`・`KC_BTN*`・`KC_WH_*`） | ドライバ（kbdlayer）はキーボードの入力だけを作る。ヘルパー動作（トレイの SendInput）で、マウスを動かす動作を足す | ヘルパー動作の種類を増やせば可能。QMK へ書き出すときの対応は別の問題 |
| `QK_BOOT` などファームウェアの機能 | 対応する動作が Windows 側に無い | テンプレートの値を残す方式（実装済み）で足りる |
| `KC_LNG3`・`KC_LNG4`・`KC_INT6` | kasane の表にキーが無い。`SC_XXXX` で出せるかを実機で確かめる | 確かめれば、表に足せる |
| `CW_TOGG`（Caps Word）・`QK_LEAD` | ヘルパー動作で作る | 設計から |
| タップダンス・コンボ・キー置換（keymap.json） | keymap.json に定義を書く場所が無い | keymap.c 一式の書き出しで対応する（実装予定） |
| keymap.c の取り込み | ブリッジの `c2json`（QMK の C 解析）の出力を、この取り込みに渡す | ブリッジ側の機能を足すだけで可能 |

## 8. 位置の対応（参考）

keymap.json は、LAYOUT の位置（何番目のキーか）でキーを並べる。kasane はスキャンコードで持つので、位置 → 物理キーの対応（`QmkBoardMap`）を、次のどれかで得る。

1. 取り込むファイル自身のレイヤー 0（取り込みだけ）
2. テンプレートの keymap.json（そのキーボードの既定のもの。QMK Configurator で落とせる）
3. ブリッジ（キーボード名から、QMK の情報を引く）

位置のキーコードが `LT(1,KC_SPC)`・`MT(MOD_LSFT,KC_A)`・`LSFT(KC_1)` のときは、タップのキー（または中のキー）が物理キーになる。`MO(1)`・`QK_BOOT` のように物理キーに当たらないものは「ファームウェアだけのキー」で、取り込みでは読まず、書き出しではテンプレートの値を残す。

## 9. 変更履歴

| 日付 | 確かめた QMK の版・資料 | 変更 |
|---|---|---|
| 2026-12-17 | docs.qmk.fm の keycodes・keycodes_basic・ChangeLog/20221126・feature_macros・mod_tap・feature_layers | 最初の版。Legacy（旧名）と別名の多くは「未確認」。`KC_LNG5` は docs に従い、全角/半角として近似（計画の F24 から変更） |
