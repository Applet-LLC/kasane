# kasane（かさね）

[English](README.en.md)

kasane は、Windows のキーボードの割り当てを変えるツールです。キーの入れ替え、レイヤーの切り替え、長押しとタップで動作を変える Mod-Tap と Layer-Tap、マクロ、コンボ、タップダンス、親指シフト（NICOLA）を、キーボードごとに設定できます。のどか（nodoka）の設定ファイルを取り込む機能もあります。

キー入力はキーボードフィルタドライバ（`kbdlayer.sys`）で処理します。

キーボードクラスのフィルタドライバーを使うことで、ユーザーモードの低レベルキーボードフックを使う一般的なキーリマップアプリでは難しい、システム全体での安定したキー処理を実現しています。また、ユーザーモードでの文字列入力には uiAccess="true" を設定した常駐ツールも使用しているため、SendInput() では UIPI の制限により入力できない、より高い整合性レベルのアプリケーションへのキー入力にも対応しています。1.03ではフリー版を用意し、Gumroadからどなたでも無償で、フリー版のライセンスキーを入手可能としました。

![kasane のエディタ](docs/manual/img/ja/editor-main-admin.png)

## 入手と動作環境

ビルド済みの kasane 1.03 は、Gumroad で配布しています。

インストーラーは 1 種類です。入れたライセンスキーの種類で、使える範囲が決まります。

- フリー版: 機能はほかの版と同じで、すべてのキーボードで同じ設定を使う版です（キーボードごとに分けられません）: https://applet.gumroad.com/l/izijw
- 評価版（評価用ライセンスキーと zip ファイル）: https://applet.gumroad.com/l/nbmmf
- サブスク: https://applet.gumroad.com/l/crijiq
- Pro（買い切り）: https://applet.gumroad.com/l/icbqj

評価版は 6 日間だけ使えます。あとでサブスクや Pro のライセンスキーを入れると、その版になります（License Manager の「別のキーを入れる」）。

動作環境は次のとおりです。

- Windows 11 25H2（x64 または ARM64）
- インストールのための管理者権限
- インターネット接続（ライセンスキーの確認に使います。詳しくはヘルプの「ライセンスの認証」を参照）
  - 接続先: `https://kasane-license.applet-llc.workers.dev`（HTTPS、443 番）。アクティベートのときと、サブスクとフリー版では約 24 時間ごとに接続します。Pro は、アクティベートのあとは接続しません
  - 社内のネットワークなどで止められていると、確認できません。

インストールから全機能の使い方までは、ヘルプにまとめています。ヘルプは日本語版と英語版があります。

- リリース中のヘルプ
  - [ヘルプの目次](https://appletllc.com/web/kasane-doc/ja/index.html)
  - [ヘルプの目次（英語版）](https://appletllc.com/web/kasane-doc/en/index.html)
- [チュートリアル（GUI）](docs/TUTORIAL-GUI.md)

## 構成

| フォルダ | 内容 |
|---|---|
| `driver/kbdlayer` | キーボードフィルタドライバ（x64、ARM64） |
| `kasane` | 設定エディタ（WPF） |
| `kasane-tray`、`kasane-tray-uia` | タスクトレイに常駐するツール |
| `kasane-license`、`kasane-license-svc` | ライセンス管理（4 種類のライセンスキーに共通） |
| `kasane-pro-activator` | 以前の Pro 版（ライセンスの絡まない素のドライバの版）のインストール時のライセンス確認 |
| `kasane-launcher` | インストーラーを起動するランチャー |
| `setup`、`setup-pro` | WiX によるインストーラー |
| `kasane.Tests` | 単体テストと UI Automation の試験 |
| `docs` | ヘルプとドキュメント |

## ビルド

Visual Studio 2022 と WDK を使います。`kasane.sln` を Release|x64 でビルドしてください。テストは次のコマンドで実行できます。

```powershell
dotnet test kasane.Tests
```

ビルドしたドライバを実機で読み込むには、署名が必要です。

## 貢献者

- Applet LLC: 企画、開発、実機での試験
- Claude（Anthropic の AI）: 設計の検討、実装、試験の補助、ドキュメントの作成。コミットには `Co-Authored-By` として記録しています

## ライセンス

このリポジトリのソースコードは [Apache License 2.0](LICENSE) で公開しています。

次のものは対象外です。

- Gumroad で配布しているビルド済みのバイナリには、別の使用許諾（`setup/License`）が付いています。
- のどか（nodoka4）のソースコードを移した一部のファイルは、Eclipse Public License 2.0 に従います。
- そのほかの第三者のソフトウェアは、[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) と `third-party` フォルダに記載しています。
