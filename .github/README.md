# OtoRoom（オトルーム）

Windows 10 / 11 x64 向けの作曲ソフトです。ピアノロールでの打ち込み、歌声の調声、録音、ミックス、音声・動画の書き出しができます。

[使い方](https://github.com/sodane001/OtoRoom/blob/main/README.md) ・ [ビルドとテスト](https://github.com/sodane001/OtoRoom/blob/main/README.md#ソースからのビルドとテスト) ・ [0.0.16 の新機能](https://github.com/sodane001/OtoRoom/blob/v0.0.16/installer/ReleaseNotes.md)

## バージョン別のソース

開発用の `main` と、各版のソースを保存したブランチがあります。バージョン番号を押すとその版のファイルと説明書を開けます。「前の版と比較」では変更したファイルとコードを確認できます。

| バージョン | 主な変更 | 差分 |
| --- | --- | --- |
| [0.0.16](https://github.com/sodane001/OtoRoom/tree/v0.0.16) | 中間点と移動方法、テンポマップ、伴奏生成、録音、マスタリング、歌唱表現 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.15...v0.0.16) |
| [0.0.15](https://github.com/sodane001/OtoRoom/tree/v0.0.15) | 選択した音符の歌い方と自動調声を改善 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.14...v0.0.15) |
| [0.0.14](https://github.com/sodane001/OtoRoom/tree/v0.0.14) | ビート、アイテムの長さ調整、トラック別の MP3・WAV 出力 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.13...v0.0.14) |
| [0.0.13](https://github.com/sodane001/OtoRoom/tree/v0.0.13) | 音作り、歌詞メモ、タイムスタンプ、コード、アルペジオ | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.12...v0.0.13) |
| [0.0.12](https://github.com/sodane001/OtoRoom/tree/v0.0.12) | シンセサイザーの追加で内蔵音源が 256 音色に | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.11...v0.0.12) |
| [0.0.11](https://github.com/sodane001/OtoRoom/tree/v0.0.11) | トラック全体のピアノロール、ピッチの手動調整 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.10...v0.0.11) |
| [0.0.10](https://github.com/sodane001/OtoRoom/tree/v0.0.10) | 内蔵音源を 200 音色に拡充、エフェクトの追加 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.9...v0.0.10) |
| [0.0.9](https://github.com/sodane001/OtoRoom/tree/v0.0.9) | プロジェクト一覧と作業フォルダー、拡張子の関連付け | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.8...v0.0.9) |
| [0.0.8](https://github.com/sodane001/OtoRoom/tree/v0.0.8) | 歌詞と音符の表示、歌声合成、自動調声 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.7...v0.0.8) |
| [0.0.7](https://github.com/sodane001/OtoRoom/tree/v0.0.7) | VOCALOID7 Editor のドッキング | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.6...v0.0.7) |
| [0.0.6](https://github.com/sodane001/OtoRoom/tree/v0.0.6) | UTAU 音源の保存と編集モード | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.5...v0.0.6) |
| [0.0.5](https://github.com/sodane001/OtoRoom/tree/v0.0.5) | VOCALOID7 Editor との接続 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.4...v0.0.5) |
| [0.0.4](https://github.com/sodane001/OtoRoom/tree/v0.0.4) | アイテムごとの楽器とエフェクト、UTAU、MCP | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.3...v0.0.4) |
| [0.0.3](https://github.com/sodane001/OtoRoom/tree/v0.0.3) | OtoRoom に改名。選択モードと VST エフェクト | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.2...v0.0.3) |
| [0.0.2](https://github.com/sodane001/OtoRoom/tree/v0.0.2) | ショートカット設定、演奏ビュー、五線譜 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.1...v0.0.2) |
| [0.0.1](https://github.com/sodane001/OtoRoom/tree/v0.0.1) | 音声素材の重ね合わせ、音源の試聴、エフェクト | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.01...v0.0.1) |
| [0.01](https://github.com/sodane001/OtoRoom/tree/v0.01) | 初期版。タイムライン、ピアノロール、ドッキング | 初期版 |

0.01 は採番を変更する前の初期版です。0.0.2 までの製品名は OtoLoom です。

## 以前の版を手元で確認する

作業中のファイルを開いたまま旧版を確認するには、リポジトリのルートで次のコマンドを実行します。例では、隣に `OtoRoom-0.0.15` フォルダーを作ります。

```powershell
git fetch origin
git worktree add --detach ../OtoRoom-0.0.15 origin/v0.0.15
```

各版のビルド手順はその版の `README.md` にあります。過去の版で曲を開く場合は、新しい設定や音色が失われるのを防ぐため、プロジェクトのコピーを使ってください。

## 保存元

各版のコミットに元の ZIP ファイル名と SHA-256 を記録し、作成者日時にはそのファイルの更新日時を使いました。0.01 と 0.0.1 はビルド設定に合わせてフォルダーを復元し、ファイルの内容をそのまま収録しました。0.0.2 以降は各版のソース ZIP と同じ構成です。

インストーラーの実行ファイル、個人の楽曲、追加の歌声音源、外部プラグインは含みません。
