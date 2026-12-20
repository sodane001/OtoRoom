# <img src="../assets/OtoRoom.png" alt="" width="36" height="36"> OtoRoom（オトルーム）

**Windows 10 / 11 x64 向け作曲ソフト　｜　OtoRoom 1.0.0**

ピアノロールにメロディを打ち込み、伴奏と歌声を重ね、ミックスした曲を音声や歌詞付き動画に書き出せます。音源やエフェクトはアイテムごとに設定できるので、同じトラックでも A メロとサビで音色を変えられます。

**[Windows x64 版をダウンロード](https://github.com/sodane001/OtoRoom/releases/download/v1.0.0/OtoRoom-1.0.0-Setup-x64.exe)**　・　[1.0.0 のリリース情報と SHA-256](https://github.com/sodane001/OtoRoom/releases/tag/v1.0.0)

[最初の4小節](../README.md#4小節の練習曲) · [操作説明書](../README.md) · [利用規約](../TERMS.md) · [バグ報告](https://docs.google.com/forms/d/e/1FAIpQLSdoQotzB_e3wuvpzrbm6M7mXw-AEeAKbOCIV47WeYCTkg84yw/viewform) · [全バージョン](#バージョン別のソース)

![OtoRoom 0.0.17 で演奏中の画面。左上に音と連動する夜の街、下にピアノロール、右に選択したアイテムの設定が並びます。](images/visualizer.png)

[紹介映像を見る](https://otoroom.sodane.app/) · [デモ曲「光のしおり」を聴く](https://otoroom.sodane.app/#song)　紹介ページには以前の開発版の映像や音源も含まれます。

> **インストール**　作業中の曲を保存して旧版を閉じ、`OtoRoom-1.0.0-Setup-x64.exe` を実行してください。.NET ランタイムを同梱しています。インストーラーは未署名です。利用前に[利用規約](../TERMS.md)をご確認ください。

## 最初の一曲

1. **空の曲を作る**　プロジェクト名と作業フォルダーを指定します。最初は 120 BPM、4/4 拍子、4 小節にすると、1 小節が 2 秒で数えやすくなります。
2. **音を置く**　<kbd>F3</kbd> で音源を開き、▷ で試聴します。音色名を押して選び、ピアノロールの「入力」でマスをクリックします。<kbd>Space</kbd> で再生・一時停止、<kbd>Shift</kbd> + <kbd>Space</kbd> で先頭に戻ります。
3. **パートを重ねる**　<kbd>F4</kbd> から「伴奏」を開いてメロディのトラックを選びます。コードやベースを試聴し、「伴奏を配置」で別のトラックに追加します。ドラムは <kbd>B</kbd> の「ビート」でも作れます。
4. **保存して聴く**　<kbd>Ctrl</kbd> + <kbd>S</kbd> で編集用の曲を保存します。<kbd>Ctrl</kbd> + <kbd>E</kbd> から WAV・MP3・MP4 を選んで、プレーヤーで聴けるファイルを作ります。

音符の置き場所まで載せた[4小節の練習曲](../README.md#4小節の練習曲)は、内蔵楽器だけで試せます。

<details>
<summary>画面例　音源を試聴してピアノロールに入力する</summary>

![左上がタイムライン、左下がピアノロール、右上が音源の試聴と検索、右下がエフェクトの追加欄です。](images/instruments.png)

右上の「新着」がオンのときは追加音色だけが表示されます。全音色を探すときは絞り込みを解除してください。音色名で選択中のアイテムを変更し、＋ で新しいアイテムを追加します。

</details>

## 制作に使える機能

| やりたいこと | 開く場所と操作 |
| --- | --- |
| メロディを編集する | **ピアノロール**で同じトラックのアイテムをまとめて表示。数字キー 1〜5 で入力、選択、範囲選択、区間選択、消去を切り替えます。**五線譜**（F8）で全パートを確認できます。 |
| 和音やリズムを作る | **スケールガイド**で 18 種の音階から選び、**コード進行**（Ctrl + Shift + C）で和音を並べます。**伴奏**では 10 スタイルからパートを生成。ドラムは楽器名の付いたマスで編集できます。 |
| 楽器の音を作り込む | **音源**（F3）にはドラムキット 26 種を含む 400 音色があります。**シンセサイザー**（Shift + F3）で音を調整し、**マイプリセット**に保存すると別の曲でも使えます。 |
| エフェクトをかける | **エフェクト**（F5）で内蔵 224 種から追加し、**エフェクトパネル**（Shift + F5）でノブを調整。組み合わせや順番も保存できます。 |
| サビで雰囲気を変える | **中間点・移動方法**（Shift + A）で音量、パン、音程、シンセ、効果の値を時間に沿って変化させます。**テンポマップ**（Shift + T）で途中の BPM や拍子を変えられます。 |
| 歌詞を付けて歌わせる | **UTAU エディター**（F10）で音符を選び、Ctrl + Shift + L で歌詞を一括入力。**歌唱表現**（Ctrl + U）では感情カーブ、ブレス、ハモリを試聴できます。 |
| 録音して音量を整える | **録音**でマイク・予備拍・遅延補正を選び、テイクを聴いてから配置。**ミキサー**で各パート、**マスタリング**で曲全体の音量やピークを確認します。 |
| 録った歌を調整する | **MP3・WAV のクリップ**を選び、ピアノロールの「音程を解析」で音ごとに補正。プロパティには声の音圧と逆再生もあります。 |
| 歌詞を書き出す | **ファイル** → **歌詞ファイルを書き出す** で、時刻付きの LRC、字幕の SRT・WebVTT、文字だけの TXT を保存します。 |
| 作業画面を整える | **レイアウト**の 7 つの配置と自分で保存した配置を切り替え、**設定**（F9）から 7 テーマを選べます。 |
| 変更をさかのぼる | **ツール** → **操作履歴** で戻りたい時点を選択。**パフォーマンスモニター**では CPU、音声処理の負荷、メモリを確認できます。 |
| 演奏を映像にする | **ピアノロールビュー**（F7）で落下するノートの色や光を調整。**楽曲ビジュアライザー**で 18 種の演出、20 種の配色、歌詞字幕を選んで MP4 に書き出せます。 |

<details>
<summary>画面例　VOCALOID7 と同期して歌詞や音符を編集する</summary>

![OtoRoom のピアノロールで、同期した 8 音の冒頭にオレンジのピッチカーブを描いた例](images/vocaloid-piano.png)

Windows 版 VOCALOID7 VSTi に接続して「ボーカロイド → ピアノロールで編集」を開きます。「歌声」でパートを選び、音符をダブルクリックして「きらきら ひかるよ」と入力すると 8 音に分かれます。再生中も両方の画面の変更を自動同期します。歌声が一瞬途切れる場合は「歌声 → 再生中も同期」をオフにしてください。

「ピッチ」を押し、音符の中心から上に 1 段なぞると半音上がります。ドラッグを離して確定、描画中の Esc で中止、右クリックでその音のカーブを消去できます。音名は VOCALOID7 に合わせ、MIDI 72 を C4 と表示します。

![VOCALOID:AI の調声画面。発音記号、声量、音程、歌い始めと終わり、ビブラートを調整できます。](images/vocaloid-tuning.png)

「調声」で音符ごとに歌い方を変えられます。複数の音を選んだ場合は、変更した項目だけを一括で反映します。通常版のエディターとボイスバンクが別途必要です。大切な曲は VOCALOID7 側でも保存してください。詳しくは[同期の手順と競合の解消方法](../README.md#ピアノロールで歌詞と音符を同期する)をご覧ください。

</details>

<details>
<summary>画面例　鼻歌を採譜して歌い方を決め、UTAU から VOCALOID7 に渡す</summary>

![単独の歌声を 7 音に分け、揺れと歌詞を載せた採譜結果](images/hum-melody.png)

「ボーカロイド → 鼻歌を録音して採譜」で単独の声を録音します。録音を終えて「鼻歌を採譜」を押すと、音の区切りと高さをピアノで試聴できます。追加先を UTAU にし、歌詞を入れてトラックを追加します。手元の WAV・MP3 も「音声ファイルから採譜」で開けます。

![「切なく、語尾に深いビブラート」という指示で歌い方を比較する画面](images/voice-advice.png)

「AI 調声」では、よく使う指示は「ローカルで試す」で確認できます。自由な表現で依頼する場合は「AI 連携」で接続し、「AI に提案を依頼」を押します。設定したサービスには調声用の説明、指示文と音符数を送ります。変更前の線と比べ、「調声を反映」で確定します。

![選択した 2 音をピッチカーブとともに VOCALOID7 の既存パートへ追加する例](images/voice-conversion.png)

「ボーカロイド → 歌声の変換」で、UTAU の音符を VOCALOID7 のパートへコピーします。逆方向は新しい UTAU トラックに追加します。元の歌声も残るため、片方をミュートすると違いを聴き取れます。[変換できる調声と配置の詳細](../README.md#歌声の変換)をご確認ください。

</details>

<details>
<summary>画面例　MP3・WAV の歌声をピアノロールで補正する</summary>

![選んだ音を上下にドラッグして動かすピッチ補正の画面。下に元の波形、右上に逆再生の設定があります。](images/pitch.png)

伴奏の入っていない一人分の歌声に適しています。枠を上下にドラッグして半音ずつ動かし、Shift を押しながら微調整します。範囲選択して「自動補正」を押すと選んだ音だけに適用されます。「原音」で補正前と比較できます。

[録った歌のピッチ補正と逆再生](../README.md#録った歌のピッチ補正と逆再生) · [UTAU の自動調声と声の音圧](../README.md#utau-の自動調声と声の音圧)

</details>

<details>
<summary>画面例　中間点でフェードインを作る</summary>

![中間点・移動方法のパネルで、選択したシンセの音量をカーブと振動で変化させた例です。](images/automation.png)

アイテムを選び、Shift + A で「音量」を開きます。先頭に 0%、1 拍後に 100% の点を置き、左の点で「加減速移動」を選ぶと、音がゆっくり立ち上がります。移動方法は全部で 14 種類です。

</details>

ウィンドウはタブをドラッグして移動・分割し、独立した画面にもできます。見失ったときは右上の「ツール」（F4）で名前を検索します。ショートカットは F9 の設定で変更でき、F1 の操作ガイドには現在の割り当てが表示されます。

[1.0.0 の変更点](../installer/ReleaseNotes.md) · [キー早見表](../README.md#キー早見表) · [困ったとき](../README.md#困ったとき)

## 曲の保存と書き出し

起動画面の「整理」からプロジェクトを固定したり、名前の変更、移動、削除、復元を行ったりできます。削除前に対象のフォルダーを確認してください。

| 目的 | 形式とポイント |
| --- | --- |
| 後で編集する | **`.otoroom`** と作業フォルダーを保存。別の PC へ移すときは素材・音源・設定・バックアップを含むフォルダー全体をコピーします。 |
| 音声を取り込む | **WAV / MP3** を Ctrl + Shift + I で「音声素材」に読み込み、タイムラインへドラッグします。 |
| 他のソフトと音符をやり取りする | **MIDI** は音符やテンポ・拍子、**UST** は歌声の音符や歌詞の受け渡しに使います。音源や効果を含めた音を渡す場合は WAV が適しています。 |
| 音声を納品する | **WAV / MP3** は全体ミックス、選択ミックス、トラック別に対応。個別の WAV を重ねて使う場合はピークを個別にそろえる設定をオフにします。 |
| 歌詞付き動画を作る | **MP4**（H.264 / AAC）で横長・縦長・正方形、24 / 30 / 60 fps を選べます。「試写」で最大 8 秒間の仕上がりを確かめられます。 |

[プロジェクトの移動と復元](../README.md#作業フォルダーとプロジェクト一覧) · [音声素材と MIDI](../README.md#音声素材と-midi) · [演奏の映像化](../README.md#五線譜とピアノロールビュー)

## 専用プラグインを作る

`.otoroomp` ファイルでウィンドウ、楽器、エフェクトを追加できます。[最小の作例](../plugins/FirstStep.otoroomp)を編集画面にドロップして内容を確認し、登録後に F4 で開いてみてください。セットアップで関連付けるとダブルクリックでも読み込めます。

[作り方と仕様](../plugins/README.md) · [PDF ガイド](../output/pdf/OtoRoom-Plugin-Guide.pdf) · [楽器とエフェクトの一覧](../plugins/Catalog.md) · [JSON Schema](../plugins/otoroomp.schema.json) · [演奏できる作例](../plugins/GlassGarden.otoroomp)

## 外部音源と連携

- **UTAU**　利用する音源を自分で用意し、F10 の「音源を読み込む…」から登録します。登録後は「保存済み音源」から呼び出せます。[歌声と歌詞の編集](../README.md#歌声を作る)
- **VOCALOID7 / VST**　「ボーカロイド → ピアノロールで編集」から音符と歌詞を同期できます。[パートの選択・歌詞の入力・調声](../README.md#ピアノロールで歌詞と音符を同期する)を参照してください。VOCALOID7 Editor の対応製品・ボイスバンクや外部プラグインは別途必要です。対応形式は Windows x64 の VST3 楽器・エフェクトと VST2 エフェクトです。
- **歌声の編集**　[ピッチカーブと AI 調声](../README.md#ピッチカーブと-ai-調声)で「切なく」「力強く」などを試せます。[鼻歌から自動採譜](../README.md#鼻歌から自動採譜)して、[UTAU と VOCALOID7 の間で歌声を変換](../README.md#歌声の変換)できます。
- **声の音圧**　UTAU の「自動調声」から 0〜200 % に調整できます。伴奏を流しながら 100 % と「リードを強調」の 150 % を聴き比べてください。

## AI と一緒に曲を作る

Shift + F10 で [AI連携](../README.md#ai連携) を開きます。曲の確認だけを依頼する場合は「読み取り専用」を選び、作業範囲と送信先を確認してください。

- **API**　「＋ 添付」からファイルを選んで文章と一緒に送れます。公開 YouTube 動画の解析には Gemini を使用します。利用料金や入力上限は接続先によって異なります。
- **Astra で MP4 が送れないとき**　動画を添付して「MP4 互換モード（音声＋静止画）」をオンにします。20 分以内の動画から音声と時刻付きの静止画を作って送ります。[使い方と制約](../README.md#astra-で-mp4-を送れないとき)
- **MCP**　外部の AI アプリから接続できます。信頼できるクライアントだけに接続を許可してください。

API キーの保存を有効にすると、現在の Windows ユーザーの DPAPI で暗号化します。[保存先と削除方法](../README.md#保存した-api-キーを管理する)を確認し、API キー、MCP 接続キー、個人設定は共有しないでください。

## 利用条件と開発への参加

**制作した曲や動画は商用利用・収益化できます。OtoRoom のクレジット表記は任意です。** 外部音源、プラグイン、歌詞や素材はそれぞれの利用条件を確認してください。本体や独自コードの改変・再配布には事前に個別の許可が必要です。詳しくは[利用規約](../TERMS.md)をご覧ください。

| 連絡したいこと | 送る場所 |
| --- | --- |
| バグや動作不良 | **[バグ報告フォーム](https://docs.google.com/forms/d/e/1FAIpQLSdoQotzB_e3wuvpzrbm6M7mXw-AEeAKbOCIV47WeYCTkg84yw/viewform)**　バージョン、再現手順、期待した動き、実際の動きをお知らせください。Google へのログインを求められる場合があります。 |
| 改善案・機能の提案 | [GitHub Issues](https://github.com/sodane001/OtoRoom/issues)　どの操作をどう変えたいか、制作中の例があると助かります。 |
| 改変や再配布の許可 | [相談用の Issue](https://github.com/sodane001/OtoRoom/issues/new?template=permission.yml)　対象、目的、変更点や配布範囲をお知らせください。 |

**プルリクエスト（PR）も大歓迎です。** コードの変更を伴う場合は、着手前に上記の Issue で許可を得てください。許可された範囲で変更し、`main` 宛ての PR に変更理由と動作確認の手順を書いていただけると助かります。個人情報、MCP の接続キー、未公開曲、配布権のない音源は投稿しないでください。

## ソースから起動する

Windows x64 で Git、PowerShell 7、.NET 10 SDK、Visual Studio の「C++ によるデスクトップ開発」（MSVC x64 と Windows SDK）を用意してください。

```powershell
git clone https://github.com/sodane001/OtoRoom.git
Set-Location -LiteralPath .\OtoRoom
dotnet run --project src -c Release
```

初回は NuGet パッケージを復元し、VST ホスト、歌声合成、動画出力に使う C++ 部分もビルドします。インストーラーを作る場合は Inno Setup 7 も必要です。

| 場所 | 内容 |
| --- | --- |
| [src](../src/) | C# / WPF の画面、プロジェクト管理、演奏・編集処理 |
| [native](../native/) | C++ の VST ホスト、歌声合成、メディア出力、サンプルプラグイン |
| [assets](../assets/)・[vendor](../vendor/) | ロゴと譜面用フォント、WORLD、VST 3 Plug-in Interfaces |
| [plugins](../plugins/) | 専用プラグインの仕様、サンプル、検証用のスキーマ |
| [tests](../tests/) | 操作、保存・復元、音声、AI 連携、プラグイン、インストールなどの検証 |
| [installer](../installer/)・[build.ps1](../build.ps1) | セットアップ定義、図解ガイド、配布物の作成手順 |

画面を起動せずコンパイルを確かめるには `dotnet build tests/Smoke.csproj -c Release` を実行します。機能別の検証や配布物の作り方は[ビルドとテスト](../README.md#ソースからのビルドとテスト)にまとめています。

## バージョン別のソース

開発中の最新版は `main` にあります。1.0.0 のリンクはリリースタグ、0.0.18〜0.0.22 のリンクは各版を保存したコミット、0.0.17 までのリンクは各版のブランチを開きます。「前の版と比較」では変更したファイルとコードを確認できます。

| バージョン | 主な変更 | 差分 |
| --- | --- | --- |
| [1.0.0](https://github.com/sodane001/OtoRoom/tree/v1.0.0) | 0.0.22 の機能とプロジェクト形式を引き継ぎ、版番号と更新時のチュートリアルを整備 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/c4c098ad82768243357496950c4f3a37819dc1b0...v1.0.0) |
| [0.0.22](https://github.com/sodane001/OtoRoom/tree/c4c098ad82768243357496950c4f3a37819dc1b0) | VOCALOID7 の読み込み修正と再生中の同期、ピッチカーブ描画、鼻歌の採譜、AI 調声、UTAU との歌声変換 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/ff32027878e2d57fadf573704b72669d7b1ebf69...c4c098ad82768243357496950c4f3a37819dc1b0) |
| [0.0.21](https://github.com/sodane001/OtoRoom/tree/ff32027878e2d57fadf573704b72669d7b1ebf69) | VOCALOID7 のパートとピアノロールの双方向同期、歌詞・発音記号と調声の編集 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/f243ba0026c0b52ae088dfd78958c43cd181fc71...ff32027878e2d57fadf573704b72669d7b1ebf69) |
| [0.0.20](https://github.com/sodane001/OtoRoom/tree/f243ba0026c0b52ae088dfd78958c43cd181fc71) | Astra の MP4 互換モード、入力エラーに応じた対処方法の表示 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/756fd2dd6fd9d8f534e9b5edcb8ad4e3dd664e04...f243ba0026c0b52ae088dfd78958c43cd181fc71) |
| [0.0.19](https://github.com/sodane001/OtoRoom/tree/756fd2dd6fd9d8f534e9b5edcb8ad4e3dd664e04) | AI への長文の指示、ファイル添付、YouTube 動画の解析、API キーの暗号化保存 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/59a7df2de07a8aba3562b8ccc89d2fe55e6a3caa...756fd2dd6fd9d8f534e9b5edcb8ad4e3dd664e04) |
| [0.0.18](https://github.com/sodane001/OtoRoom/tree/59a7df2de07a8aba3562b8ccc89d2fe55e6a3caa) | 専用プラグインと開発ガイド、UTAU の音圧拡張、プロジェクト整理 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.17...59a7df2de07a8aba3562b8ccc89d2fe55e6a3caa) |
| [0.0.17](https://github.com/sodane001/OtoRoom/tree/v0.0.17) | 録音のピッチ補正・逆再生、歌詞ファイル、音圧と自動調声、演出 10 種・音色 48 種・エフェクト 32 種を追加、テーマ・レイアウト・履歴・負荷表示 | [前の版と比較](https://github.com/sodane001/OtoRoom/compare/v0.0.16...v0.0.17) |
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

インストーラーの実行ファイル、個人の楽曲や設定、認証情報、追加の歌声音源、第三者製のプラグインは含みません。
