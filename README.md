# Unity + Android USB MIDI Sample

このサンプルは、Android（Xiaomi Redmi など）で USB OTG 経由の Casio ピアノ MIDI 入力を Unity で受け取るための基本構成です。

## 構成
- `Assets/Scripts/AndroidMidi.cs` : Unity から Android ネイティブプラグインを呼び出すブリッジ
- `Assets/Scripts/MidiReceiver.cs` : Unity 側で MIDI メッセージを受け取り、ログや UI 表示に変換
- `Assets/Scripts/PianoKeyboardUI.cs` : MIDI ノートに対応する鍵盤ハイライトと音源再生を行う
- `Assets/Plugins/Android/com/example/midiplugin/AndroidMidiPlugin.java` : Android MIDI API を使って MIDI 信号を受信し、Unity に送信
- `Assets/Plugins/Android/AndroidManifest.xml` : Android 用のマニフェスト設定（MIDI API 向け）

## 使い方
1. Unity プロジェクトを Android 向けに設定
2. `minSdkVersion` を 23 以上に設定
3. `Assets/Scripts/MidiReceiver.cs` を空の GameObject にアタッチ
4. `Assets/Scripts/PianoKeyboardUI.cs` を別の GameObject にアタッチ
5. `PianoKeyboardUI` の `audioSource` に `AudioSource` コンポーネントを割り当て、`noteAudioClips` に鍵盤ごとのサンプル音源を設定
6. Android 端末と Casio を OTG ケーブルで接続
7. ビルドしてアプリを実行

## シーン構成の作成
1. Unity エディタで `Tools > Create Piano Scenes` を実行します。
2. `Assets/Scenes` に `TopScene`, `SongSelectScene`, `ScoreScene` が作成されます。
3. `TopScene` はトップ画面、`SongSelectScene` は曲選択画面、`ScoreScene` は楽譜画面です。
4. シーンを開いて、必要に応じてレイアウトやボタンを編集してください。

### トップ画面
- `Song Select` ボタンで曲選択画面へ移動
- `Quit` ボタンでアプリ終了

### 曲選択画面
- `Under Construction` などの曲を選ぶと、選択情報が保存されます
- `Open Score` ボタンで楽譜画面に移動
- `Back` ボタンでトップ画面に戻る

### 楽譜画面
- 選択した曲名と説明を表示します
- シンプルな楽譜プレースホルダを置いています
- ここにピアノ楽譜のUIや `PianoKeyboardUI` を組み込めます

### スマホ上の鍵盤表示を有効にする
- Canvas に `Image` を並べて鍵盤表示を作成します。
- `PianoKeyboardUI.keys` に各鍵盤ごとに `midiNote` と `keyImage` を登録します。
- `pressedKeyColor` には押下時のハイライト色を設定します。
- 物理ピアノを押下すると、その MIDI ノート番号に対応したスマホ画面上の鍵盤がハイライトされます。
- `autoReleaseTime` を設定すると、MIDI OFF が来ない場合でも一定時間後に自動解除します。

### シーン設定の例
- Canvas に `Image` で鍵盤を用意し、`PianoKeyboardUI.keys` に MIDIノート番号と対応する Image を登録
- `lowestMidiNote` は `noteAudioClips` の先頭が対応する MIDI ノート番号
- `AudioSource` を同じ GameObject に追加して `PianoKeyboardUI.audioSource` に割り当てる
- `MidiReceiver` は `unityObjectName` が送信先の GameObject 名と一致するように設定する

## 注意
- このサンプルは MIDI 入力の受信処理を簡易実装しています。実際には MIDI メッセージをもっと丁寧に解析してください。
- `MIDI` デバイスのポート番号や機種依存の挙動により、`openOutputPort(0)` が正しくない場合があります。
- まずは `Debug.Log` で `on/off` が受信できるか確認してください。

## MusicXML を APK に同梱する運用手順
スマホ実機で曲データを確実に読み込むため、`Resources` 配下の `TextAsset`（`.bytes`）として同梱します。

### extract_tab.py の使い方（簡潔版）
PDF から TAB/音名トークンを抽出して MusicXML を生成します。

1. 依存ライブラリをインストール
```powershell
pip install PyPDF2
```

2. 基本コマンド
```powershell
python extract_tab.py "01-Under-Construction-GUITAR-1-TAB-Poly-Bridge-Original-Soundtrack-by-Adrian-Talens.pdf" -o "Assets/Resources/UnderConstruction-PianoTest.musicxml"
```

3. よく使う調整オプション
- `--mode auto|tab|tokens` : 解析モード（通常は `auto`）
- `--column-step 0.25` : TAB 1列の長さ（四分音符基準）。`0.25` は16分音符相当
- `--tempo 120` : PDFからテンポ検出できない場合のBPM
- `--divisions 480` : MusicXML の分解能

4. 解析失敗時の確認
```powershell
python extract_tab.py "input.pdf" -o "out.musicxml" --save-text "extracted.txt"
```
- `extracted.txt` を見て、PDF文字抽出結果にTABが含まれているか確認してください。

1. 変換元の MusicXML を用意
- 例: `Assets/Resources/MySong.musicxml`

2. `.bytes` を作成（または更新）
- PowerShell 例:
```powershell
Copy-Item "Assets\Resources\MySong.musicxml" "Assets\Resources\MySong.bytes" -Force
```
- Unity は `Resources.Load<TextAsset>("MySong")` で読み込めます。

3. 追加曲を確認
- `SongSelectScene` は `Resources` 内の `TextAsset` を走査し、`<score-partwise` を含むファイルを曲として動的に表示します。
- ボタン名は参照リソース名（例: `MySong`）になります。

4. 曲を選んで Score 画面へ
- 曲選択時に `SelectedMusicXmlResource` が保存され、`ScoreScreen` が対応する `Resources` の曲データを読み込みます。

5. Android ビルド
- そのまま Build すると `Assets/Resources/*.bytes` が APK に同梱されます。

### 補足
- 同じベース名で `.musicxml` と `.bytes` を並べる場合、実行時は `.bytes` の運用を基準にしてください。
- 選択リストに出したくない `TextAsset` がある場合は、`<score-partwise` を含まない形式にするか `Resources` 外へ移動してください。
