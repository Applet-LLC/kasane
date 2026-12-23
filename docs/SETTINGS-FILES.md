# kasane の設定ファイルと、バックアップ・移行

kasane の設定が、どこに・何として保存されているか、バックアップや別のPCへの移行で何が要るかをまとめる。
内容はソース（`KeymapProject.cs`・`HelperConfig.cs`・`TrayConfig.cs`・`Portable/*`・`LayoutFolders.cs`・`LayerEngine.c`）から書いた。
実機で確認できていない項目は第7節にまとめ、本文でも「未確認」と書く。

## 1. 設定の置き場所は3つ

| 置き場所 | 何が入るか | 誰が書く |
|---|---|---|
| ドライバのレジストリ `HKLM\SYSTEM\CurrentControlSet\Services\kbdlayer\Parameters` | 実際にキー入力に効いている設定の本体 | ドライバ（エディタの「適用」やKeymapToolの書き込み系IOCTLのとき。管理者権限が要る） |
| ユーザーごとのファイル（設定フォルダ） | エディタで編集する設定の元データ、トレイの設定、トレイの状態の記録 | エディタ（kasane.exe）、トレイ（kasane-tray.exe） |
| ライセンス `%ProgramData%\kbdlayer-license\…`（DPAPI で保護） | ライセンスのトークン、署名鍵 | ライセンスサービス（kasane-license-svc） |

- キーを実際にリマップしているのは、ドライバのレジストリの設定。ユーザーごとのファイル（`project.json`）は、エディタで編集するための元データで、「キーボードに適用」でドライバに書き込む。
  レジストリに設定が無い場合（再インストール後など）の予備にもなるが、適用しなくても、レジストリにある設定は動き続ける。
  エディタに保存ボタンは無い。`project.json` は、閉じるとき・別のキーボードへ切り替えるとき・適用のときに自動で保存される。保存したが適用していない設定がある状態で閉じると、確認が出る（`docs/TUTORIAL-GUI.md`）。
- ライセンスは、バックアップ・持ち出しの対象外（再インストール後、サービスが保存済みのライセンスキーで再確認する）。

## 2. ユーザーごとのファイル（設定フォルダ）

設定フォルダは、環境変数 `KASANE`（絶対パス。インストーラーで指定できる）があればそこ、無ければ `%LOCALAPPDATA%\applet\kasane`（`HelperConfig.BaseDirectory`）。
以下、このフォルダを `<設定フォルダ>` と書く。`<UniqId>` は8桁の16進数（例 `CDEC0000`。第4節）。

フォルダの構造（版 2。2026-12-17）。置き場所は `kasane/Model/DataPaths.cs` に集めてあり、無いフォルダの作成と、旧い場所（版 1）からの移行は `kasane/Model/DataFolderLayout.cs` が行う。
**kasane が新しく作るフォルダの名前は `_` で始める**（キーボードごとのフォルダ＝8桁の16進数と見分けやすくするため）。`Layouts\` と `backup\` は、以前からあるので、そのまま。

```
<設定フォルダ>\
├─ README.txt  .kasane-layout    説明（kasane が書く）と、構造の版の印（{"layout":2}）
├─ _config\        tray.json
├─ _keyboards\     <UniqId>\project.json、helper.json
├─ Layouts\        利用者のレイアウト（kle-<名前>.json）
├─ backup\         自動のバックアップ
├─ _recovery\      kasane-recovery.kasane.json
├─ _pending\       kasane-import.json
├─ _state\         editor-state.json、tray-state.json、tray-mapoff.json、tray-autooff.json
├─ _logs\          tray.log、import.log（ユーザーごとの分）、migrate.log
├─ _exports\<形式>\   kasane・keymaptool・kanata・karabiner・nodoka・dvorakj・nicola・qmk
└─ _imports\<形式>\   kasane・kanata・karabiner・nodoka・dvorakj・kle・nicola・qmk（qmk の下に templates\）
```

読み書きの決まり（`DataFile.Resolved`）: 新しい場所にあればそれ、無くて旧い場所（版 1。設定フォルダの直下）にあれば旧い場所、どちらにも無ければ新しい場所。
移行は、起動時（エディタ・トレイ）と、インストール時（`kasane.exe --prepare-data-dir`）に行う。コピーしてから元を消し、移し先に同名のファイルがあれば移し先を優先する（中身が同じなら旧い方を消し、違えば旧い方は残して `_logs\migrate.log` に書く）。
使用中などで移せなかったものは残し、次の起動でもう一度試す。全部移せたときだけ印を書く。直下の、利用者が書き出したファイル（`*.kbd` など）は動かさない。

| ファイル | 中身 | バックアップ | 別のPCへの持ち出し |
|---|---|---|---|
| `<設定フォルダ>\_keyboards\<UniqId>\project.json` | キーボード1台分の設定の元データ: レイヤー（スロット順のキーコード）、マクロ、コンボ、タップダンス、キー置換（効くレイヤーは、各項目の `Layers`。レイヤー番号の配列で、無ければすべてのレイヤー）、チャタリング防止、タイミング（TapTerm など）、機能のON/OFF、NICOLA、レイアウト名（`LayoutName`）、実測したスキャンコード（`MeasuredScanCodes`）、`HardwareId`、利用者がつけたキーボード名（`KeyboardName`。画面の表示だけに使う）、レイヤー・マクロ・コンボ・タップダンス・キー置換の名前（`LayerNames`、各項目の `Name`。画面の表示だけに使う） | 要る | 直接コピーしない（UniqId が別の機器では別のフォルダになる）。エクスポート／インポートを使う（第5節） |
| `<設定フォルダ>\_keyboards\<UniqId>\helper.json` | そのキーボードのヘルパー動作、トリガー（F13〜F24 など）、アプリ別レイヤーの規則、文字入力の速さ（`TextTyping`。レイヤーごとの上書きを含む） | 要る | 同上 |
| `<設定フォルダ>\text-layouts\*.json` | テキストマクロの翻訳表（文字 → キー）。組み込みの JIS・US に、ほかの配列（ドイツ語など）を足すときに自分で置く。書き方は [CONFIG-REFERENCE.md](CONFIG-REFERENCE.md) 3.10 | 要る | コピーしてよい。交換ファイルには、使っている表が同梱される |
| `<設定フォルダ>\_config\tray.json` | トレイの設定: IME 連動のON/OFF、アイコンへのレイヤー番号表示、「トレイが動いている間だけリマップを有効にする」（`RemapOnlyWhileTrayRuns`。既定ON）、全キーボード共通のヘルパー設定（共通のトリガー・動作・アプリ別レイヤー・文字入力の速さ）、ヘルパー動作の IME の切り替え方（`ImeSwitch`）と IME のキーの送り方（`ImeKeyPath`）、ウィンドウ切り替え時の IME（`ImeMemory`） | 要る | コピーしてよい（キーボードに依存しない）。エクスポートの「全体」にも入る |
| `<設定フォルダ>\_state\tray-state.json` | トレイの「一時停止」で止めたキーボードの UniqId の記録 | 不要 | 持ち出さない（別のPCでは意味が無い） |
| `<設定フォルダ>\_state\tray-mapoff.json` | アプリ別の規則でリマップを OFF にしたキーボードの UniqId の記録 | 不要 | 持ち出さない |
| `<設定フォルダ>\_state\tray-autooff.json` | 「トレイが動いている間だけリマップを有効にする」で、トレイが OFF にしたキーボードの UniqId の記録（次の起動で ON に戻すため） | 不要 | 持ち出さない（持ち出すと、別のPCで意味の無いキーボードを ON にしようとする。害は小さいが不要） |
| `<設定フォルダ>\_logs\tray.log`（ほか `_logs\import.log`、`_logs\migrate.log`。`_state\editor-state.json` は、エディタが最後に選んだキーボードなどを覚える） | トレイの異常の記録 | 不要 | 不要 |
| `<設定フォルダ>\_pending\kasane-import.json` | インストール時の設定の取り込みで置かれたファイル（エディタ・トレイが、起動時に「まだ設定が無いものだけ」取り込む） | 不要（取り込み後は役目を終える） | — |
| `<設定フォルダ>\backup\before-import-<日時>.kasane.json` | インポートの前に自動で作る、今の設定のバックアップ（実測値・ヘルパー設定を含む。`PortableService.BackupAll`） | 取っておくとよい | エクスポートファイルと同じ形式なので、インポートできる |
| `<設定フォルダ>\Layouts\kle-<名前>.json` | 「KLEから追加」で保存した、利用者のキーボードレイアウト | 要る（これが無いと、そのレイアウトを使う `project.json` が開けない） | コピーしてよい |

注意:
- 利用者のレイアウトの置き場は `<設定フォルダ>\Layouts`（環境変数 `KASANE` があればその下）。`KASANE` を指定する前に保存したもの（`%LOCALAPPDATA%\applet\kasane\Layouts`）も読み込む（同じ名前は設定フォルダが優先。保存先は設定フォルダ）。同梱の3種（`kle-jp109`・`kle-us104`・`kle-10key`）は、インストール先の `Layouts\` から直接読むので、コピーはされない。
- `project.json` の `LayoutPath` に、同梱以外のレイアウトのフルパスが入ることがある。別のPCでは、そのパスが無いので開けない。持ち出すときは、レイアウトファイルも一緒に移す。
- 各ファイルの項目と、キーコードの書き方は [CONFIG-REFERENCE.md](CONFIG-REFERENCE.md)（helper.json は [HELPER.md](HELPER.md)）。
- ファイルは UTF-8（BOM なし）の JSON。手で編集できるが、壊れていると読めない（`helper.json` は、壊れたファイルを黙って上書きしない設計。`project.json` の扱いは未確認）。

## 3. ドライバのレジストリ

`HKLM\SYSTEM\CurrentControlSet\Services\kbdlayer\Parameters` の下。

| キー／値 | 中身 |
|---|---|
| `LayerMaps\M_<ModelKey>` | 既定の保存先。同じ型番のキーボードで共有する設定: レイヤーマップ、マクロ、コンボ、タップダンス、キー置換（`KeyOverrides`。効くレイヤーは、別の値 `KeyOverrideLayers` に、1 件あたり 2 バイトのビットマスクで入る。条件つきの件があるときだけ書く）、チャタリング防止（`Debounce`。64 バイト）、各タイミング、機能のON/OFF、NICOLA、`Enabled`（リマップのON/OFF） |
| `LayerMaps\I_<InstanceKey>` | 「この1台だけ」にしたキーボードの設定 |
| `LayerMaps\G_All` | 「すべてのキーボードで共有」にしたときの設定 |
| `LayerMaps\M_<ModelKey>.bak` | インストール時の取り込みで置き換える前の設定（1世代だけ。ドライバは読まない。設定ダイアログの「保存先」タブから戻せる） |
| `DeviceBinding`（値名 = InstanceKey） | そのキーボードの保存先の選択（Model / Instance / Global） |
| `EmergencyRelease` | 緊急解除の組み合わせ（ドライバ全体で1つ） |
| `PriorityPolicy`（REG_BINARY） | 優先キーボードの設定（ドライバ全体で1つ。2026-11-29）。`KBDLAYER_PRIORITY_POLICY` そのままの 3252 バイト（有効・方式・内蔵の許可・登録したキーボードの ID を最大8件）。ドライバは起動時に読み、形が合わなければ無効として扱う。緊急解除が発動すると、有効を0にして書き直す |
| i8042prt の設定 | PS/2（内蔵）キーボードのレイアウトの上書き。`Services\i8042prt\Parameters` と、ドライバ側のプロファイル |

- どの保存先を使うかは「設定の共有範囲」（設定ダイアログの「共有範囲」タブ、`Binding`）で決まる。共有範囲を変えても、すでに接続中の別のキーボードには、そのキーボードを接続し直すまで反映されない。
- バックアップは `reg export "HKLM\SYSTEM\CurrentControlSet\Services\kbdlayer\Parameters" kasane-driver.reg`（管理者権限）で取れる。ただし、インストール時のレジストリの構造に依存するので、
  別のPCへ戻すより、エクスポート／インポート（第5節）の方が確実。
- ドライバが見るのは、起動時・キーボードの接続時（`AddDevice`）。

## 4. UniqId・ModelKey・InstanceKey

| 名前 | 何のハッシュか | 性質 |
|---|---|---|
| `InstanceKey` | DeviceInstanceId（`HID\VID_…&PID_…\<接続位置から作られる部分>`） | 1台ごとに違う。同じキーボードでも、別の USB ポートに挿すと変わる |
| `ModelKey` | HardwareId の先頭の1件（`HID\VID_…&PID_…&REV_…`） | 同じ型番（同じ改訂番号）で同じ値。ポートを変えても変わらない |
| `UniqId` | `InstanceKey` と同じ値（`DeviceId`。キー入力の `ExtraInformation` の上位16bit にも載る） | 設定フォルダの名前 `<UniqId>` になる |

- いずれも16bitのハッシュ（8桁の16進のうち上位4桁だけが意味を持つ）。まれに別のキーボードと一致する。
- 詳しくは `docs/DEVICE-ID.md`。
- 以前のインストーラーは、`UniqId` を `ModelKey` にする「ハードウェアID」モードを選ばせていたが、今は選ばせない（`UniqId` は常に `InstanceKey`）。

つまり、USB ポートを変えると `UniqId` が変わり、`<設定フォルダ>\_keyboards\<UniqId>\` が別のフォルダになる。元のポートに戻せば、元の設定がそのまま使える。
ドライバのレジストリの設定は、共有範囲が「同じ型番」（既定）なら、ポートを変えても同じ設定を使う（`ModelKey` は変わらないため）。

## 5. バックアップと移行

### 5.1 基本: エクスポート／インポート

エディタの「エクスポート／インポート」で、「全体」を選ぶと、すべてのキーボードの設定とトレイの設定を、1つのファイル（`*.kasane.json`）に書き出せる。

入るもの（`PortableFile`）:
- 各キーボード（`Keyboards`）: UniqId、HardwareId、レイアウト名、レイヤー、マクロ、コンボ、タップダンス、キー置換、チャタリング防止、タイミング、機能のON/OFF、NICOLA、そのキーボードの `helper.json`。
  キーはスキャンコード（`SC_XXXX`）で持つので、レイアウト（JIS/US など）に依存しない。
- トレイの設定（`Tray`）: IME 連動、全キーボード共通のヘルパー設定。
- 実測値（`MeasuredScanCodes`）は、バックアップのとき（同じ機器へ戻すとき）だけ含める。

- 復旧用の設定（`Recovery`。全体一括のとき、利用者が「復旧用の設定を含める」を選んだときだけ。同じ PC への復元向け。レイヤーだけ・このキーボードだけの書き出しには入れない）:
  - `TraySettings`: トレイの設定のうち、`ImeLink` と共通のヘルパー設定以外（`ImeSource`・`ImeSwitch`・`ImeKeyPath`・`ImeMemory`・`ColorMode`・`UiLanguage`・`ShowLayerOnIcon`・`RemapOnlyWhileTrayRuns`・`DesktopViewMode`）。
  - `EmergencyRelease`: 緊急解除の組み合わせ（スキャンコード。ドライバ全体）。
  - `I8042`: i8042prt の設定（`Enabled` とプロファイル）。
  - `Priority`: 優先キーボードの設定（`Enabled`・`Mode`（`None` / `Priority` / `Allowlist` / `Internal`）・`AllowInternal`・`Entries`（`Match` が `Instance` か `Model`、`Id` がデバイスインスタンスID か HardwareId））。ID はその PC のデバイスのもの。
  - `DeviceScopes`: キーボードごとの共有範囲（0 = 同じ型番で共有、1 = この1台だけ、2 = すべてのキーボードで共有）。
  - `Layouts`: 利用者のレイアウト（`Layouts\kle-<名前>.json` の中身。同梱のレイアウトと名前が重なるものは入れない）。
  - 既定のファイル名は `kasane-recovery.kasane.json`（設定フォルダの `_recovery\`。エクスポートの保存の画面が、復旧用を含めるとき、これを既定にする）。インストーラーは、新規インストールのとき、設定フォルダ（`KASANE_DIR`）の `_recovery\`（以前の版の置き場所である直下も）にこのファイルがあれば、取り込むファイルに選ぶ（画面ではチェック済みで表示。画面を出さないインストールでは自動で取り込む。`IMPORT_SETTINGS=0` で止める。`setup/Product.wxs` の `CA_FindRecoveryFile`）。
  - インストール時の取り込み（`kasane.exe --install-import`）は、緊急解除（`Parameters\EmergencyRelease`）、i8042prt（`Parameters\I8042Override`。IOCTL と同じ形のバイト列）、共有範囲（`Parameters\DeviceBinding` の値。値名は UniqId の8桁の16進数）、優先キーボード（`Parameters\PriorityPolicy`）を、ドライバを介さずレジストリへ書く（`PersistedSettings.WriteEmergencyRelease` など）。優先キーボードの許可リストは、このとき無効にして書く（ドライバの確認を通らず、どのキーボードも入力できなくなるおそれがあるため。報告に警告を出す）。トレイの設定とレイアウトは、トレイの起動時の取り込み（`kasane-import.json`）が、まだ無いものだけ戻す（tray.json が無いときだけ、レイアウトはその名前のファイルが無いものだけ）。
  - 読み込み（エクスポート画面から）では、トレイの設定とレイアウトは管理者権限なしで戻る（トレイの設定は、ファイルにある項目だけ。レイアウトは、同じ名前のファイルがあれば上書きしない）。緊急解除・i8042prt・優先キーボード・共有範囲は、管理者権限でドライバを開いているときだけ戻る（共有範囲は、接続中のキーボードのうち UniqId が同じものだけ。優先キーボードの許可リストで、今つながっているキーボードが1台も入力できなくなるものは、ドライバが拒否する）。

入らないもの: `tray-state.json`・`tray-mapoff.json`・`tray-autooff.json`・`tray.log`、ライセンス。上の復旧用の設定は、選んだときだけ入る。

### 5.2 フォルダごとコピーする場合

- 同じPC・同じキーボードへ戻すなら、`<設定フォルダ>` の `_keyboards\`（`project.json`・`helper.json`）、`_config\`（`tray.json`）、`Layouts\` をコピーすればよい。`_state\`・`_logs\` は除く。
- 別のPCへは、フォルダの直接コピーより、エクスポート／インポートを使う（`UniqId` が違うため。第5.3節）。

### 5.3 別のPC・別のキーボードへの移行

1. 元のPCで「全体」をエクスポートする。
2. 新しいPCに kasane をインストールし、キーボードを接続する。
3. エディタの「インポート」でファイルを読み込む。ファイルのキーボードを、接続中のキーボードに対応づける（`PortableService.AutoMap`）:
   `UniqId` が同じものを先に、次に `HardwareId` が同じものを1台ずつ割り当てる。合わなければ、画面で手で選べる。
4. 配列の違うキーボード（JIS ↔ US、テンキー付きなど）へは、意図しない割り当てになることがある（キーマップは物理スキャンコードで決まる）。インポートの報告を確認する。
5. 実測値（`MeasuredScanCodes`）は、別の機器へは持ち越さない（キーボードごとに違うため）。必要ならキャリブレーションし直す。

### 5.4 インストール時に取り込む

インストーラーの「設定ファイルの取り込み」（既定はオフ）で、エクスポートしたファイルを指定すると、インストール時の管理者権限で、ドライバのレジストリ（`LayerMaps\M_<ModelKey>`）へ書く。
Windows 11 の管理者保護で、インストール後に「適用」できない環境のためのもの。環境変数 `KASANE` を指定している場合は、同じファイルが `kasane-import.json` として設定フォルダに置かれ、
エディタ・トレイの設定は、起動時に、まだ設定が無いものだけ取り込まれる。サイレントインストールでは `IMPORT_SETTINGS=1 IMPORT_SETTINGS_FILE=C:\path\x.kasane.json`。
取り込み前の設定は `.bak` に1世代だけ残り、設定ダイアログの「保存先」タブから戻せる。

## 6. 場面ごとの早見表

| 場面 | すること |
|---|---|
| PC を買い替える | 古いPCで「全体」をエクスポート → 新しいPCにインストール → キーボードを接続 → インポート。利用者のレイアウト（`Layouts\`）があれば、一緒にコピー |
| キーボードを買い替える | 古いキーボードの設定を、新しいキーボードへインポート（対応づけを手で選ぶ）。配列が違うときは報告を確認し、キャリブレーションし直す |
| USB ポートを変えた | エディタの設定とトレイの設定は引き継がれない。元のポートに戻すか、エクスポート／インポートで移す。ドライバの設定は、共有範囲が「同じ型番」なら引き継がれる |
| 再インストール | ドライバのレジストリ（`Parameters`）は残る（アップグレード時）。アンインストールして再起動した後は消える。事前に「全体」をエクスポートしておく |
| 設定を初期化したい | エディタで「OFF」→ 必要なら `<設定フォルダ>\_keyboards\<UniqId>\` を削除、レジストリの `LayerMaps\M_<ModelKey>` を削除（管理者）。トレイの設定は `_config\tray.json` を削除 |
| 管理者保護を有効にしている | 昇格したエディタとトレイは `ADMIN_<ユーザー名>` で動き、`%LOCALAPPDATA%` が別になる。インストーラーで設定フォルダを指定して `KASANE` を固定する。書けないときは、トレイのメニュー「保存先の権限を直す…」（`docs/ADMIN-PROTECTION.md`） |

## 7. 実機での確認（未確認の項目）

- 2026-10-13 時点では、上の表はソースを読んで書いたもので、実機で確かめたものではない。実機での `dir`・`reg query` との突き合わせは、まだ行っていない。
- 確認すること: (1) `<設定フォルダ>` の中のファイル一覧が、第2節の表と一致するか。(2) `reg query` で `LayerMaps` の下の構造が、第3節と一致するか。
  (3) `KASANE` 指定時に、「KLEから追加」の保存先が `<設定フォルダ>\Layouts` になり、旧置き場のレイアウトも一覧に出るか。(4) 別PC（またはキーボード違い）へのインポートの対応づけ。
