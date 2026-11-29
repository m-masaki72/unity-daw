# UniDAW — Unity エディタ内チップチューン DAW（プロトタイプ）

**日本語** | [English](README.en.md)

![再生中のデモ（トラッカー → ピアノロール）](Documentation~/images/demo.gif)

![トラッカー表示（再生中）](Documentation~/images/tracker.png)

| ピアノロール | ステップ | 楽器エディタ |
|---|---|---|
| ![ピアノロール](Documentation~/images/pianoroll.png) | ![ステップ](Documentation~/images/step.png) | ![楽器エディタ](Documentation~/images/instrument.png) |

スクリーンショットと GIF はデモ曲 IronFortress（Samples~/Demo）。

## インストール
Package Manager の「Add package from git URL」で次を指定します：
`<リポジトリURL>.git?path=Packages/com.morilab.unidaw`

アセンブリ：`UniDAW.Runtime`（モデル・音源・MIDI・再生コンポーネント）／`UniDAW.Composer`（作曲画面の状態・操作・UI。エディタ限定ではなくプレイヤーにも入る）／`UniDAW.Editor`（エディタウィンドウ・アセット入出力・MIDI インポーター）

Unity をエディタとして使う音楽制作向けの DAW です。ステップシーケンサーとトラッカーのよいところを組み合わせ、曲データはアセットとしてシーン・映像表現から直接参照できます。

## 構成
- 4ch：Pulse1 / Pulse2 / Triangle / Noise（NES 風）。Song 欄の「DPCM」で 5 本目のサンプルチャンネルを足せる
- **Window > UniDAW > Composer** でエディタを開く
  - 上部のトランスポートバー：再生（PATTERN / SONG / STOP / REC）、再生位置・BPM・キーの表示（BPM / KEY をクリックすると右パネルの Song 欄を開く）、チャンネルごとのレベルメーター
  - エディタ見出し：表示切替（Tracker / Step / Piano）、表示ごとの道具（ピアノロールのチャンネル切替＝波形アイコン付きのボタンで、選ぶとチャンネルの色になる・ツール）、OCT / STEP（ドラッグ・ホイールで変更、ダブルクリックで直接入力）・FOLLOW、編集中のパターン（◀▶・名前・LEN・New / Clone）
  - 右パネルの Song 欄：曲名（Title）・作者名（Artist）、BPM / Rows/Beat / Speed とキー・スケール。作者名は NSF・FamiTracker の AUTHOR と動画のクレジットに入る
  - 「FC 実機準拠」（曲ごとの設定）：音程を実機の 11 ビット周期レジスタに、音量を 4 ビットに丸め、実機の DAC の非線形で鳴らす。三角波は音量を持たず鳴るか無音か、矩形波の約 12 kHz より上は鳴らず、低い音はレジスタの下限（矩形波 約 55 Hz・三角波 約 27 Hz）で頭打ち。拡張音源の VRC6 も 12 ビットの周期レジスタに丸め、下限は矩形波 約 27 Hz（A0）・ノコギリ波 約 33 Hz（C1）。チャンネル間の DAC の干渉はミキサーのチャンネル別処理と両立しないので入れていない。オンの間は、実機の範囲外の音（低すぎ・高すぎ）と三角波に書いた途中の音量（1〜E）をトラッカーでは橙の字、ピアノロールでは橙の枠で示し、ツールチップに理由を出す
  - 「DPCM」（曲ごとの設定）：FC の 1 ビット差分サンプルのチャンネルを足す。ノート番号 `S00`〜`S3F` がサンプルの番号で、最初は内蔵のドラム（Kick / Snare / Tom / Clap）が入る。Song 欄の一覧で名前・再生レート（0〜15、15 = 33.1 kHz）・ループを変え、番号をクリックで試聴、× で消す（後ろの番号のノートは 1 つ詰まる）。「＋ WAV を読み込む」で WAV（PCM 8/16/24/32 ビット・float）をモノラルにまとめ、ピークを揃えて DPCM に変換する（1 サンプル最長 4081 バイト）。トラッカーではピアノキーの位置がサンプル番号、ピアノロールでは段にサンプル名が出る。NSF 書き出しでは $C000- の 16 KB に置いて実機と同じ $4010-$4013 で鳴らす（入らないサンプルは対象外）。FamiTracker テキストでは DPCMDEF と鍵盤割り当て（KEYDPCM）で往復する
  - 「Chip」（曲ごとの設定）：音源を Famicom / Game Boy から選ぶ。Game Boy は Pulse1 / Pulse2 / Wave（4 ビット 32 段の波形メモリ）/ Noise で、切り替えてもトラックはそのまま。Wave の波形は楽器ごとに楽器エディタの「Wave」欄で描く（ドラッグ、ひな形、16 進 32 桁のテキスト）。GB では「FC 実機準拠」「DPCM」は出ず、NSF 書き出しでは Wave が入らない
  - 拡張音源（Famicom のとき「Chip」の隣）：VRC6 = 矩形波 2 本（デューティ 0〜7 = 1/16〜8/16）＋ノコギリ波、N163 = 波形メモリ 1〜8 本（チャンネル数は隣のメニュー、波形は楽器エディタの Wave 欄）。チャンネルは 2A03（と DPCM）の後ろに並び、トラッカー・ピアノロールのどちらでも書ける
  - トラッカー／ステップ／ピアノロールの 3 表示（同じデータを編集、エディタ見出しの Tracker / Step / Piano で切替）。ピアノロールは左クリックで置く・消す、右クリックでノートオフ
  - パラメータロック（ステップごとの音量・エフェクト・確率・条件 A:B）
  - チャンネルごとのトラック長（ポリメーター）
  - トラッカーエフェクト：`0xy` アルペジオ / `1xx` `2xx` スライド / `3xx` ポルタメント / `4xy` ビブラート / `Axy` 音量スライド / `Vxx` デューティ / `Fxx` スピード・BPM / `Sxx` ノートカット / `Gxx` ノートディレイ / `Qxy` `Rxy` ノートスライド（速度 x・y 半音）/ `Lxx` `Mxx` `Hxx` EQ ロー・ミッド・ハイ（00-18 → -12〜+12 dB）/ `Dxx` サイドチェインの深さ / `Ixy` `Jxy` スイープ（矩形波だけ。音程が上がり / 下がり続け、範囲を出ると止まる。x = 速さ 0 最速〜7、y = シフト 1 急〜7）。エフェクト列にカーソルを置くとステータスバーに説明を表示
  - 順序表のトランスポーズ（`Tr −` `Tr +` `+12`）：同じパターンを移調して使い回す（ノイズは対象外）
  - 下ゾーン（F3 / Ctrl+Alt+E で開閉、境界ドラッグで高さ変更）
  - 左ゾーン（パターン一覧、Ctrl+Alt+L）・右ゾーン（Ctrl+Alt+R）も境界ドラッグで幅を変えられ、ダブルクリックで閉じる。ツールバー右端の LEFT / ARRANGE / LOWER / RIGHT でも開閉
  - 右ゾーンは上にカーソル位置の要約（チャンネル・行・音・楽器）を常に出し、その下を **Inspector**（セル・楽器・Song 設定）／ **Assist**（入力支援）のタブで切り替える
  - ステータスバーは左に操作の結果（数秒で消える）、右にカーソル位置でできる操作の説明。キー操作の一覧は F1 かツールバー右端の ? で重ねて表示（Esc で閉じる）。いまの表示の区画を先頭に枠付きで出し、検索欄で絞り込める（空白区切りで AND）
  - Song を開いていないときは中央に開始画面（New Song / Open… / Import MIDI… / Demo Songs… と、プロジェクト内の Song 一覧）。デモ曲を勝手に開くことはしない
  - 編集エリアの上にアレンジ帯（Ctrl+Alt+A で開閉、境界ドラッグで高さ変更。ブロックは高さに合わせて伸縮）
  - 左ゾーンはパターン一覧：番号・名前・行数・曲中の使用回数（未使用は薄く表示）。クリックで編集、ダブルクリックで曲中のその位置から再生（選択中のエントリ優先、曲に無ければパターンをループ）、アレンジ帯へドラッグでその位置に並べる、New / Clone / → Song（選択中のエントリの後ろに並べる）
  - ウィンドウが狭いと編集エリアの幅（トラッカー 700px、他 360px）と高さ（160px）を残すよう、右 → 左、下ゾーンの順に自動で畳む
    - **ミキサー**：チャンネルごとの音量フェーダー（-∞〜+6 dB）・パン・ミュート / ソロ（Ctrl+クリックで単独ソロ）・メーター、マスター。設定は曲に保存され、再生・WAV 書き出しに反映（ドラッグ 1 回で Undo 1 回）。フェーダーはダブルクリック / Ctrl+クリックで既定値、Shift ドラッグで微調整
    - **Master**：マスターチェーン（EQ → 幅 → コンプ → ゲイン → リミッター）と曲の解析（ラウドネス・ピーク・帯域・チャンネルごとの音量・ヒント）、目標ラウドネスへの自動調整。詳しくは「マスタリング」
    - **楽器エディタ**：楽器一覧（クリックでカーソルのチャンネルに割り当て、ダブルクリックで試聴）と、Volume / Arp / Pitch / Duty マクロのバーグラフ編集（ドラッグで描画、右の空き列で延長、下段レーンでループ / リリース、右クリックでメニュー）。テキストでも編集可（`|` ループ、`/` リリース）。波形メモリのチャンネル（GB の Wave）がある曲では、下に 32 段の波形（0〜15）の欄が出る
    - **プリセット**：楽器一覧の上の「Presets」で内蔵（Lead / Bass / Chord / Pad / Drum / FX の 22 種）と保存したものの一覧。クリックで曲に入れずに試聴（分類に合う音源で鳴る：リードは矩形波、ドラムは Noise）、ダブルクリックか Load で選択中の楽器を置き換え、Add で新しい楽器として追加。「Song」側の Save で今の楽器を保存（Unity の設定フォルダに置くのでプロジェクトをまたいで使える）
    - Pitch マクロは 1/16 半音単位で tick ごとに積み上がる（ピッチエンベロープ・キック等）
  - WAV 書き出しはステレオ（パン反映）
- MIDI
  - `.mid` を Assets に置くと読み取り専用の Song として自動インポート（Inspector で割り当て方式などを変更可）
  - File > Import MIDI（Auto / By Track / Split By Pitch）、Export MIDI / WAV
  - File > Import FamiTracker Text (.txt)：FamiTracker / 0CC の「Export text」を Song に変換（UTF-8 / Shift_JIS）。2A03 の 5ch（DPCM は楽器の鍵盤割り当てからサンプルを引く）と拡張音源の VRC6 か N163（両方あれば VRC6。ほかの拡張音源は無視）、先頭の曲、楽器のマクロ（音量・アルペジオ・ピッチ・デューティ。Fixed アルペジオは落とす）と N163 の波形を読む。チャンネルごとのパターンは順序表の行ごとに 1 パターンへまとめ、同じ意味のエフェクト（0 1 2 3 4 A V S G Q R、スイープ H / I は UniDAW の I / J に）を持ち込む。鳴り方を合わせるため、FamiTracker がチャンネルに持ち越す音量と 0 / 1 / 2 / 3 / 4 / A / V はノートの行に書き足し、Fxx は同じ速さの BPM（Fxx ≥ 20）に、Bxx / Cxx / Dxx はパターンの長さに直す。三角波は 1 オクターブ下げ、`---` は即カット、`===` はリリース点のある楽器だけノートオフ。テンポは tempo × 24 ÷ speed（行/分）を BPM × 行/拍 にする
  - File > Export FamiTracker Text (.txt)：取り込みの逆で、FamiTracker / 0CC の「Import text」で読める .txt を書き出す（実機・NSF へはそこから）。楽器のマクロ、順序表（トランスポーズは音名に焼き込み）、セルを書き、DPCM・VRC6・N163 のチャンネルも FamiTracker の列の並びで書く（拡張音源で使う楽器は INSTVRC6 / INSTN163 の複製、DPCM はサンプルと鍵盤割り当ての楽器を足す。GB の曲は 2A03 の列に近似）。UniDAW が発音で戻す音量と 0 / 1 / 2 / 3 / 4 / A / V は打ち消しを書き足す。BPM・speed は tempo / speed に直して DPCM 列の Fxx に、短いパターンは D00 で終える。ミキサー系（L M H D）・確率・条件トリガーは書けないので落とす（Console に件数）
  - File > Export NSF (.nsf)：実機・NSF プレイヤー・エミュレーターで鳴る NSF を書き出す。エンジンを 1/60 秒ずつ進めて 2A03（拡張音源が VRC6 なら VRC6 も）のレジスタ値を記録し、それを流す小さな 6502 ドライバを付ける（4 KB バンク切り替え、最大約 1 MB）。音程・音量は「FC 実機準拠」と同じ丸めなので、そのモードで聴いた音と同じになる。曲の終わりで頭に戻る。ミキサーは音量とミュート・ソロだけ反映（パン・EQ・センド・マスターは入らない）。エフェクトの細かい動きは 1/60 秒単位になる。N163 と GB の Wave は入らない
  - File > Export Video (MP4)（エディタのみ）：作曲画面が曲を再生する様子を MP4（H.264 30 fps + AAC 48 kHz）に録る。SNS への共有用。「Window Size」はウィンドウの見た目そのまま（長辺 1920 まで縮小）、「Vertical 9:16 (Shorts)」は 1080×1920 の縦長で、画面を幅いっぱいに置いて上下を帯にする。「Title and Credit」（既定オン）で上の帯に曲名、下の帯に「♪ 作者名 · Made with UniDAW」を入れる（横長では上下に帯を足す）。「Only Start Marker to Selected Entry」をオンにすると、再生開始位置のエントリ〜順序表で選択中のエントリだけを録る。音は曲をオフラインでレンダリングしたものなので、録画がもたついても音と尺は正確。曲の終わりで自動で止まり、途中で停止すればそこまでを書き出す
  - MIDI 入力（Windows / WinMM）：ツールバーの MIDI In からデバイスを選ぶ。● Rec がオンのとき、停止中はステップ入力、再生中はリアルタイム録音
- 映像連携：`UniDAWPlayer`（AudioSource）＋`UniDAWVisualizer`、`onNote` UnityEvent

## コードの層構成
依存は上から下への一方向のみ。`Runtime/`・`Composer/`・`Editor/` がそれぞれ asmdef（`UniDAW.Runtime`・`UniDAW.Composer`・`UniDAW.Editor`）の境界で、その中のフォルダが層の境界です。`UniDAW.Composer` は UnityEditor を使えない（プレイヤー用にもコンパイルされる）ので、エディタの機能は `IDawPlatform` / `ISongFiles` の実装として `Editor/UI/Host/` に、ゲーム内の実装は `Composer/Runtime/` に置きます。

| 層 | フォルダ | 役割 | 依存してよい先 |
|---|---|---|---|
| Model | `Runtime/Model` | Song / Pattern / Cell / Instrument、記法（NoteText・FxText） | UnityEngine（ScriptableObject のみ） |
| Audio | `Runtime/Audio` | `ChipEngine`（シーケンサー）・`ChipChannel`（発音）・`ChipMixer`・`TriggerConditions`・`OfflineRenderer`・WAV | Model（UnityEngine 非依存） |
| Midi | `Runtime/Midi` | SMF 読み書き・Song 変換・MIDI 入力（`UniDAW.Midi`） | Model |
| Unity | `Runtime/Unity` | `UniDAWPlayer` / `UniDAWVisualizer`（シーン用コンポーネント） | Model・Audio |
| Composer Services | `Composer/Services` | Claude への送信（`ClaudeClient`・`ClaudeCodeClient`）・楽器プリセット・MIDI 入力の橋渡し | Runtime 全体・`Platform/` |
| Composer | `Composer/Core` | 作曲の状態と操作。UIElements に依存しない（`ComposerState`・`ComposerSession`・`Transport`・`CellCommands`・`ComposerKeymap`・`MidiRecorder`）。ホスト依存の機能は `Platform/` の `IDawPlatform`（時計・毎フレーム・設定・Undo・メニュー・音の出口）と `ISongFiles`（曲ファイル）越しに呼ぶ | Composer Services |
| UI | `Composer/UI` | `ComposerRoot`（画面一式のルート要素。エディタのウィンドウにもゲーム内の UIDocument にも載る）、パネル、`Views/`（トラッカー・ステップ・ピアノロール）、`Controls/`（自作部品：`IconButton`・`NumberBox`・`SegmentedControl`・`LevelMeter` など。Composer に依存しない）、`UniDAW.uss` | Composer（`ComposerContext` 経由） |
| Editor Services | `Editor/Services` | アセット入出力・インポーター・CLI・プレビュー音声（`UniDAWPreview`） | Runtime・Composer |
| Runtime Host | `Composer/Runtime` | `UniDAWComposer`（ゲーム内 DAW の MonoBehaviour）・`RuntimeDawPlatform`・`RuntimeSongFiles`：`IDawPlatform` / `ISongFiles` のゲーム内実装 | Composer・UI |
| Editor Host | `Editor/UI` | `UniDAWWindow`（EditorWindow に `ComposerRoot` を載せ、スタイル・ショートカット・ドラッグ＆ドロップを配線するだけ）、`UniDAWShortcuts`、`Host/`（`EditorDawPlatform`・`SongFileCommands`：`IDawPlatform` / `ISongFiles` のエディタ実装） | すべて |

- 新しい編集操作は Composer に足し、UI からは呼ぶだけにする（Undo・読み取り専用チェックは `ComposerSession` が一括で行う）
- 新しい表示は `IPatternView` を実装して（`Kind` で自分の `PatternViewKind` を返す）`ComposerRoot.BuildCenter` に並べ、`PatternViewKind` に値を**追記**する
- ホストは画面ごと：`ComposerSession.Platform`（Undo・dirty・読み取り専用・時計・メニュー・音）を使い、`DawPlatform.Current` はキー割り当てや API キーなど全体の設定だけに使う。曲が変わったら `ComposerSession.SongModified` が飛ぶ（自動保存などはこれを購読）
- UI の共通部品は `ComposerContext` に置く（`ShowChoiceMenu`：一覧から 1 つ選ぶメニュー、`Title` / `Caption` / `StyledLabel`：見出し）。パネルごとに同じ関数を作らない
- 曲ファイルの読み書きは `SongIO`（Runtime）、取り込み・書き出し・複製の流れは `SongFilesBase`。新しいホストはファイルの選び方と保存先（`PickImportFile` / `Store` / `PickExportPath` / `PickExportFolder`）だけ実装する。スナップショット Undo が要るホストは `SnapshotUndo` を使う
- MIDI 入力は 1 画面だけが受け取る（最後にカーソルを動かした画面。`ComposerSession.ClaimMidiInput`）
- Audio / Midi / Model は UnityEngine の実行時 API を使わない（オーディオスレッド・テスト・CLI から使うため）

## キー操作（Cubase / Studio One 準拠）
≡ メニュー → Key Commands でプリセットを切り替えられます（差があるのはピアノロールのツール・複製・ナッジ）。

≡ メニュー → Language で画面の言語（日本語 / English）を切り替えられます。初回は OS の言語に合わせ、日本語以外なら英語で始まります（Claude への依頼文やシステムプロンプトは言語を問いません）。

### トランスポート（共通）
| キー | 動作 |
|---|---|
| Space | 再生／停止の切替（ウィンドウ内のどこにフォーカスがあっても効く。文字入力欄では入力を優先） |
| Enter（テンキーも） | 再生開始（再生開始位置から） |
| Shift+Space | カーソル行を再生開始位置にして再生 |
| Num 0 / Esc | 停止 |
| Num . | 先頭へ（再生開始位置も頭に戻す） |
| Num / | サイクル（ループ）切替：オンでパターン、オフで曲を再生 |
| Num * | 録音切替 |
| Num - / Num + | 前／次の順序 |
| F1 | キー操作の一覧（検索・いまの表示を先頭に。Esc で閉じる） |
| F3 | ミキサーの表示切替 |
| Alt+C | メトロノーム切替 |
| Ctrl+Alt+E | 下ゾーン（ミキサー / 楽器エディタ / マスター）の開閉 |
| Ctrl+Alt+A | アレンジ帯の開閉 |
| Ctrl+Alt+L / Ctrl+Alt+R | 左ゾーン（パターン一覧）／右ゾーン（Inspector / Assist）の開閉 |

> **再生開始位置**：ピアノロール上のルーラーをクリック／ドラッグ、トラッカーの行番号をクリック、またはアレンジ帯のルーラーをクリック（そのエントリのその行。ブロックの右クリック「ここ（頭）を再生開始位置にする」でも）で置く（緑の三角・緑の行番号、アレンジ帯では緑の縦線）。開始位置は「アレンジメント（順序表のエントリ）＋行」で覚える。曲の再生は置いたエントリのその行から始まり、再生追従で表示が別のエントリへ移っても変わらない。サイクル再生は表示中のパターンに開始位置があればその行から。印は置いたエントリを表示しているときだけ出る（同じパターンが何度も並んでいても）。アレンジ帯でエントリを選ぶと開始位置はその頭へ移る。印はエントリに貼り付くので、順序表の挿入・複製・移動ではエントリと一緒に動き、パターンを差し替えてもそのエントリに残る。印のエントリを外すと詰めて入ったエントリの頭へ。順序表のエントリはそれぞれ ID を持つので、Undo / Redo を挟んでも印は同じエントリに残る（エントリ自体が無くなったときだけ同じパターンのいちばん近いエントリへ）。再生中に置き直すとそこへ飛ぶので、パターンの途中を聞きながら直せる。
>
> 再生・テンキー・F1 / F3・Alt+C・Ctrl+Alt+E / A / L / R は Unity の Shortcut Manager に登録しており、Edit > Shortcuts の「UniDAW」で割り当てを変えられます（Enter は Unity の制約で変更不可）。
>
> ボタンやフェーダーにマウスを乗せると説明が出ます。トラッカーのセルとピアノロールのノートでは、そのセルの中身（楽器名・エフェクトの意味など）を表示します。

### 順序表（どのビューでも共通）
| キー | 動作 |
|---|---|
| Alt+Insert | 現在のパターンを選択中の順序の後ろに追加 |
| Alt+Delete | 選択中の順序を外す（パターンは残る） |
| Alt+PageUp / PageDown | 選択中の順序を前／後ろへ移動 |
| Alt+[ / ] | 選択中の順序のパターン番号 ±1 |
| Ctrl+Alt+↑↓ | 選択中の順序を移調（Shift で 1 オクターブ） |
| Ctrl+Alt+←→ | Claude の提案候補（と依頼前）を切り替え |

### ピアノロール
| 操作 | Cubase | Studio One |
|---|---|---|
| 選択／鉛筆／消しゴム | 1 / 8 / 5 | 1 / 5 / 4 |
| 複製 | Ctrl+D | D |
| 選択解除 | — | Ctrl+D |
| 1 行ずらす | Ctrl+←→ | Alt+←→ |

共通：ドラッグで移動（Alt+ドラッグで複製）、右端ドラッグで長さ、空き地ドラッグで範囲選択、Shift/Ctrl+クリックで追加選択、
ダブルクリックでノート作成・削除、↑↓ で移調（Shift で 1 オクターブ）、←→ で前後のノートを選択、
Ctrl+A / C / X / V、Del で削除、右クリックでメニュー。

下のレーン（Vol / Fx）はトラッカーの音量列・エフェクト列と同じ値。ドラッグで描き込み、Shift+ドラッグで直線（ランプ）、右ドラッグか Alt で消す（1 回のドラッグが 1 回の Undo）。

**オートメーション**：音量列・エフェクト列の行ごとの値がそのままオートメーション（音符の無い行でも効く）。
トラッカーでは両端に値を書き、間（または始点）にカーソルを置いて **Ctrl+I** で直線補間（フェードイン / アウト、`Fxx` のテンポ変化、`Vxx` のデューティ変化など）。
ピアノロールのレーンの Shift+ドラッグと同じ列に書くので、どちらで作っても両方で編集できる。
Fx はエフェクトの種類（V デューティ、4 ビブラートなど）を選んで、その種類の値を描く。

## キー操作（トラッカー）
| キー | 動作 |
|---|---|
| Z〜M / Q〜P | ノート入力（2段鍵盤）、`1` ノートオフ、Del 消去 |
| 0-9 A-F | 数値列（16進）、Fx 列は `0 1 2 3 4 A V F S G Q R` |
| `[` `]` | オクターブ、Tab 次チャンネル |
| Ctrl+↑↓（+Shift） | 半音（1オクターブ）移調 |
| Ctrl+C / Ctrl+V | トラックのコピー / ペースト |

## 録音・アレンジ・エフェクト
- **メトロノーム / プリカウント**：トランスポートバーの CLICK（Alt+C）で拍ごとにクリック（小節頭は高い音）。
  PRE をオンにすると、録音（REC）中の再生開始前に 1 小節（4 拍）カウントし、その間の MIDI 入力は記録しません。クリックは WAV 書き出しには入りません
- **アレンジ帯**（編集エリアの上）：順序表を時間軸に並べ、各ブロックに 4 チャンネルの音符を縮小表示。クリックで選択、ダブルクリックでそこから再生、
  ドラッグで並べ替え、右クリックで挿入・複製・削除・固有化（パターンを複製してここだけ別に編集）・前後のパターンへ差し替え・移調。Ctrl+ホイールでズーム。
  帯の Ins / Dup / Del / Unique / ◀ ▶ でも同じ操作ができる
- **センドエフェクト**：ミキサーの各チャンネルの DLY / REV で、テンポ同期ディレイ（1/16〜1/2、ピンポン、フィードバック）と
  リバーブ（サイズ・ダンプ）へ送ります。設定は曲に保存され、ゲーム内再生・WAV 書き出しにも効きます。送りがなければ処理しません
- **EQ**：各チャンネルの LO（120 Hz シェルフ）/ MID（1 kHz）/ HI（6 kHz シェルフ）を ±12 dB。0 dB のバンドは素通し
- **サイドチェイン**：Send FX の Sidechain でトリガー元（既定 Noise）を選び、各チャンネルの DUCK で下げる深さ、REL で戻る速さを決めます。
  検出はトリガー元のフェーダー前の音をローパスに通すので、ハイハットよりキックに強く反応し、トリガー元をミュートしても効きます（ゴーストキック）。
  ミキサーの設定なので、トラッカーでもピアノロールでも同じように鳴ります
- **オートメーション**：エフェクト `Lxx` `Mxx` `Hxx`（EQ、0C = 0 dB）と `Dxx`（DUCK）で、再生中に EQ とダッキングを動かせます。
  ピアノロール下のレーンでも同じ値を描け、Ctrl+I で補間できます。止めるとミキサーの値に戻ります

## マスタリング（下ゾーンの Master タブ）
- **マスターチェーン**：マスター音量の後に EQ（LO 120 Hz / MID 1 kHz / HI 6 kHz、±12 dB）→ WIDTH（0% モノラル〜200%）→ コンプ（THR・RATIO、L/R 連動）→ GAIN → リミッター（約 1.5 ms 先読み、CEIL を超えない）の順に掛かります。
  ON を外すと素通しなので聴き比べに使えます。設定は曲に保存され、試聴・WAV 書き出し・ゲーム内再生に効きます（ステム書き出しには掛けません）。GR は再生中にコンプ・リミッターが下げている量
- **ラウドネスメーター**（再生中）：マスターの後の M（モーメンタリー 0.4 秒）・S（ショートターム 3 秒）・I（再生を始めてからの統合、ゲート付き）・PEAK を表示し、
  その下にショートタームの推移をグラフにします（青 = マスターの後、灰 = マスターの前、橙 = 目標）。再生し直すと測り直します
- **A/B**：マスターチェーンを外して聴きます。チェーンで変わった音量（直近 8 秒の前後の差）を自動で補正するので、大きい方が良く聴こえる錯覚なしに音色・ダイナミクスだけで比べられます（曲には保存しない）
- **解析**：曲を 1 周レンダリングして、統合ラウドネス（LUFS、EBU R128 のゲート付き）・サンプルピーク・PLR（ピークと平均の差）・短時間（3 秒）最大・
  帯域の割合（低 < 200 Hz / 高 > 4 kHz）・左右の相関・チャンネルごとのラウドネスを表示し、音割れ・目標との差・こもり / 耳に痛い高域・ほぼモノラル・埋もれたパートなどのヒントを出します。
  バックグラウンドで動くので解析中も編集できます
- **ラウドネスを合わせる**：目標（-14 配信 / -16 / -11 ゲーム BGM / -9 / -23 放送）に合うように GAIN を決めます（マスターとリミッターも ON になる。Ctrl+Z で戻せる）
- **AI に 3 案**：Claude に解析結果を見せてチェーンを 3 案作ってもらいます（Assist の「マスタリング」と同じ。詳しくは「Claude に提案してもらう」）

## 入力支援（Assist タブ、ネット不要）
右ゾーンの **Assist** タブから使います。どれも Ctrl+Z で戻せます。
- **Scale**：曲のキー（主音 + スケール）は Inspector タブの Song で設定。ピアノロールはスケール外の段を暗く、主音の段を明るく表示。
  Conform で選択（なければカーソルのチャンネル）、Whole Pattern で全チャンネルのスケール外の音を最寄りの音へ補正
- **Chords → 伴奏**：パターンごとのコード進行（`C G Am F`、`I V vi IV`、`Dm7 G7 Cmaj7 %`、`C/E` など）を均等に割り付け、
  Pulse 2（和音：0xy アルペジオ / 分散）・Triangle（ベース）・Noise（ドラム）を生成。ピアノロールにコードの構成音を色付け
- **Melody**：曲の中のフレーズ（音程の動き・リズム）から学ぶ簡単なマルコフモデルで、選択の直後（なければカーソル行）から続きを提案。
  キー・コードに沿い、強拍はコードトーン寄り。「別案」で同じ区間を作り直し

## Claude による提案（Assist タブ、Claude Code または API キー）
「サビっぽく」「切なく、ゆったり」などの言葉と曲の内容（キー・コード・各チャンネルの音符・前のパターン）を Claude に送り、
**メロディ**（カーソルのチャンネル。選択があればその範囲、なければカーソルから Rows 行）・**コード進行**・**両方**を提案させます。
音源（Famicom / Game Boy、DPCM、VRC6 / N163）と各チャンネルの種類も送るので、拡張音源のチャンネルにも頼めます（拡張チャンネルは足し色のパートとして書く。DPCM には書けない）。
どの依頼にもチップチューンの作法集（リズム先行・休符・open voicing といった原則、少ないチャンネルでの和音の聞かせ方〈Famichord・高速アルペジオ・エコー・チャンネル共有〉、ゲーム音楽の定番進行、モチーフの展開、三角波ベース、ドラムの優先順位とグルーヴ、楽器マクロの定番、ミックス、場面別の作り方とループの形）と、テクニックを詰め込んだお手本パターン 1 つを先頭に付けて送ります。API キー接続ではこの共通部分とシステムプロンプトに 1 時間のプロンプトキャッシュを付けるので、2 回目以降は安く速くなります（Console に `[UniDAW] Claude input …, cache read …` と使ったトークン数が出ます）。
カーソルが Triangle なら**ベース**（コードのルートを軸にキックとリズムを揃える）、Noise なら**ドラム**（キック・スネア・ハイハット・タム・クラッシュを GM ドラム番号で受け取り、ノイズの音と楽器に置き換え）として頼みます。
トラッカーでもピアノロールでも、カーソルのあるチャンネルが対象です。
Assist タブの「Claude に頼む」は上から ① 何を頼む → ② どんな感じに → ③ 頼む → 結果 の順に並びます。① はボタンで直接選びます（パートを書く：メロディ・ハモリ・ベース・ドラム・コード・メロ＋コード ／ 曲全体：曲を下書き・曲構成 ／ 仕上げ：音色・ミックス・マスタリング・講評）。選ぶと何が起きるかと書き換える場所（パターン・チャンネル・行の範囲）が下に出て、パートのボタンはカーソルをそのチャンネルへ移します。② には依頼ごとの例が薄く出ます。③ のボタンには頼む内容がそのまま書かれます。書き換えないチャンネル・小節、モデル、接続、API キーは「詳しい設定」にたたんであります。
曲を下書きを選ぶと出る「ひな形から選ぶ」でボス戦・フィールド・町・ダンジョン・タイトル画面・勝利ファンファーレ・ゲームオーバーの依頼文を選ぶと、曲の下書きの依頼欄に入ります（書き換えてから送れます）。
**曲構成**を選ぶと、既存のパターンを見て Intro・Aメロ・Bメロ・サビ・間奏・Outro などのセクションと順序表（転調つき）を提案します。
新しいセクションは近い既存パターンを複製して小節数とコード進行を設定し、既存パターンはそのまま再利用されます。
候補ボタンか Ctrl+Alt+←→ で案と依頼前を切り替えられ、できたセクションはメロディ／ベース／ドラムの提案で埋めていけます。
**ミックス**を選ぶと、各チャンネルが鳴らす内容と今のミキサーを見て、音量・パン・EQ・DUCK・ディレイ / リバーブの送りとサイドチェインの設定を 3 案提案します。
候補ボタンか Ctrl+Alt+←→ で聴き比べられ、ミュート / ソロはそのまま残ります。
**マスタリング**を選ぶ（または Master タブの「AI に 3 案」）と、まず曲をマスターチェーンなしで解析し、ラウドネス・ピーク・帯域・相関・チャンネルごとの音量と気づいた点を添えて、
マスターチェーン（EQ・幅・コンプ・リミッター）を 3 案提案します。返ってきた案はそれぞれゲインを目標ラウドネスに合わせてから書き込むので、音量差に惑わされず音色で聴き比べられます。
**音色**を選ぶと、カーソルのチャンネルで使う楽器の 4 マクロ（音量・アルペジオ・デューティ・ピッチ）をテンポと 1 秒あたりのティック数に合わせて 3 案提案します（値は範囲に収め、最大 64 ステップ）。
**講評と次の一手**を選ぶと、曲全体を見て良い点・直す点と、そのまま頼める次の依頼を最大 4 つ返します。依頼のボタンを押すと対象のパターン・チャンネルへ移って送ります（講評自体は曲を書き換えません）。
提案はそのまま書き込まれ、Ctrl+Z で戻せます。モデルは Opus 5.5（既定・高品質）か Sonnet 5.5（速い）。

### 曲の下書き
**曲の下書き**を選び、依頼欄に曲の概要（例：明るいフィールド曲、BPM 150、イントロ・A・B・サビ）を書いて頼むと、
曲構成 → 順序表に出るセクションごとに メロディ（コードが無ければメロディ＋コード）→ ハーモニー → ベース → ドラム の順に作ります。
2 つ目以降のセクションのメロディには最初に書いたメロディを添え、モチーフをそろえます。すでに音のあるパターンのチャンネルは飛ばします。

- **おまかせ**（既定）：最後まで自動で進めます。オフにすると段ごとに 3 案から選んで「次へ ▶」で進めます
- **仕上げまで**：オンにすると、下書きの後に続けてミックス → マスタリング → 講評まで頼みます（Claude への依頼が 3 回増えます）。講評の「次の一手」から直しに進めます
- 「中止」で止めても、それまでに書いた内容は残ります。各段の書き込みはそれぞれ 1 回の Undo です

### 案を直す・固定する
- **この案を直す**：書き込んだ案（メロディ・コード・音色）を、依頼欄の言葉（「後半をもっと跳ねて」など）で直した 3 案をもらいます。「元」は最初の依頼の前に戻ります
- **固定**：チャンネル（Pulse1〜Noise）のチップをオンにすると、そのチャンネルは書き換えさせません（下書きでも飛ばします）。
  小節欄（`1, 3-4` のようにパターン内の 1 始まり）を入れると、その小節の音は残し、はみ出す音は手前で切り、残りはつながるように書かせます

### 自動チェックと案の比べ方
- **自動チェックと頼み直し**：メロディ・ベース・ドラム・コードの返答は書き込む前に確かめます（音が無い・範囲の行の外・同じ行に 2 音・チャンネルの音域外 / ドラムの鍵盤外・固定小節に置いた音・キー外の音が 3 割超・読めないコード・前の案と同じ案）。
  見つかったら前の答えと問題を添えて 1 回だけ直してもらい、問題が減らなければ最初の答えを使います。結果の下に「自動チェック: N 件見つけて頼み直し → 残り M 件」と出ます
- **案ごとの数値**：候補ボタンの下に、案ごとの音数・キー内の割合・音域・音価の種類・休符の割合（ドラムはキック / スネア / ハット の数、コードは和音の数）を表で出します。行を押すとその案に切り替わります
- **知識あり／なしで比べる**：チップをオンにすると、同じ依頼を共通の知識あり・なしの 2 通りで同時に送り、A1〜A3・B1〜B3 の 6 案を並べます（講評は 1 通り。依頼は 2 倍かかります）。
  どちらが知識ありかは伏せてあり、「A 組が良い / B 組が良い / 同じくらい」で投票すると正体と使ったトークンが出て、通算の勝敗と知識ありの勝率をこの PC に残します（「通算を消す」で消せます）

- 「接続」チップで経路を選べます。**自動**（既定）は API キーがあれば API、なければローカルの Claude Code を使います
- **Claude Code**：インストール済みの `claude` コマンドを `claude -p` で呼び出します。API キーは不要で、Claude Code にログインしているアカウント（サブスクリプション等）を使います。
  ツール・設定・MCP を読み込まない一回きりの呼び出しで、作業フォルダは空の一時フォルダです。npm で入れた Windows の `claude.cmd` は、同じフォルダの node で直接起動します
- **API**：API キーは Assist タブの「API キー…」で入力（この PC の EditorPrefs に保存）するか、環境変数 `ANTHROPIC_API_KEY` に設定。プロジェクトのファイルには書きません
- 送るのは曲の音符・コード・テンポ・頼みごとの文章だけです。料金は API なら Anthropic の API 利用料、Claude Code ならそのアカウントの利用枠として扱われます
- 断られたとき・途中で切れたとき・通信エラーはステータスに表示し、曲は変更しません

## ゲームへの組み込み（UniDAWPlayer）
- `onBeat(bar, beatInBar)` / `onBar(bar)` / `onSection(order)`（UnityEvent）と `BeatTriggered`（C# event）で拍・小節・区間の頭を受け取れる（4/4 として数える）
- `QueueSection(order)` / `QueueSection("B")`：次の小節の頭で別の区間へ移る。`atNextBar: false` なら今のパターンの終わりで移る。`-1` で取り消し
- `SetLayer(channel, on)`：パートの抜き差し（曲のミキサー設定はそのまま）
- `PlaySfx(sfx, priority)` / `StopSfx()`：効果音。短い Song を 1 回だけ鳴らし、その間はノートのあるチャンネルを BGM から借りる（NES のドライバと同じ）。BGM は裏で進み続け、効果音が終わるとチャンネルは BGM に戻る。同じチャンネルの効果音は、優先度が同じか高ければ置き換え、低ければ鳴らさない。重ならないチャンネルの効果音は同時に鳴る。BGM を止めていても、`SetLayer` で抜いたチャンネルでも鳴る
> **WebGL**：ブラウザでは `OnAudioFilterRead` が使えないため、`UniDAWPlayer` は自動でメインスレッドから Web Audio へ音を送る方式に切り替わります（`Runtime/Unity/Plugins/WebGL/UniDAWWebAudio.jslib`。`UsesMainThreadAudio` が true）。0.1〜0.5 秒先まで溜めて鳴らすので、ほかの環境より少し遅れます（重いフレームが続くほど多めに溜めます）。ブラウザの自動再生の制限により、最初のクリック・キー入力・タッチまでは音が出ず、曲も進みません。

> 効果音は普通の曲と同じく DAW で作ります（1 パターンの短い Song。楽器・エフェクトは曲と同じに鳴ります）。BGM と同じ `UniDAWPlayer` で鳴らすので、借りたチャンネルのミキサー（音量・パン・EQ）を通ります。

- 再生中に音声デバイスが替わっても、再生位置・ミュート・メトロノーム等の設定を引き継ぐ。音声の処理で例外が出たらそのブロックは無音にして、Console に 1 度だけ出す

```csharp
player.onBar.AddListener(bar => Debug.Log($"bar {bar}"));
player.QueueSection("Boss");   // 戦闘に入ったら次の小節から Boss 区間へ
player.SetLayer(3, false);     // ノイズを抜く
player.PlaySfx(jumpSfx);       // ジャンプ音（Pulse 2 だけに書いた Song なら Pulse 2 を借りる）
player.PlaySfx(hitSfx, 10);    // 被弾音は優先度を上げて、ほかの効果音に消されないように
```

## ゲーム内 DAW（UniDAWComposer）
エディタと同じ作曲画面をゲームの中に出せます。GameObject > UniDAW > Composer (In-Game) で置き、Play で開きます（`UIDocument`・`AudioSource`・`UniDAWPlayer` が付きます）。

- 曲は `persistentDataPath/UniDAW/Songs/*.json` に置き、変更から 1 秒で自動保存。起動時は前回の曲を開く（`openLastSong`。`startSong` を入れればその曲を複製して開く）。置き場所は `dataFolder` で変えられる
- Ctrl+Z / Ctrl+Y（Ctrl+Shift+Z）で Undo / Redo（曲全体のスナップショット、100 段。古い段は差分で持つ。スライダーのドラッグ等の連続した操作は 1 段にまとめる）
- ファイルダイアログは無いので、Open Song は保存済みの曲の一覧メニュー、MIDI / FamiTracker の取り込みは `UniDAW/Import/` に置いたファイルの一覧メニューから選ぶ。WAV・ステム・MIDI は `UniDAW/Export/` に書き出す（書き出すときにファイル名を聞く。既定は曲名、ステムは同名のフォルダ）
- 拡大率は `uiScale`（0 なら画面の DPI から決める。デスクトップは 96 dpi、モバイルは 160 dpi を 1 倍）。パネルを自分で指定したときはそのパネルの設定のまま
- タッチ画面では右下の「右」ボタンを押してから触ると、その 1 回のタッチを右クリックとして扱う（ピアノロールの消去・各所のメニュー）。`touchRightClick` が Auto ならモバイルのときだけ出す
- UIDocument に PanelSettings が無ければ、同梱のパネル（`UniDAWPanel.asset`。日本語の改行に使う ICU データ入り）を複製し、テーマ（`UniDAWRuntimeTheme.tss`）を当てて使う。フォントは同梱のもの（下記）を使い、`font` に入れればそれに差し替える
- ウィンドウ全体のキー（Ctrl+Alt+L 等）も画面の中で効く。Claude による提案は API キー方式を使う（`claude -p` はデスクトップでのみ動く。配布するゲームでは API キーの扱いをゲームごとに決める）
- Undo・保存は画面ごと。エディタの Play 中にゲーム内 DAW を開いても、エディタの UniDAW ウィンドウの Undo とは混ざらない

ゲームのスクリプトから：

```csharp
var daw = GetComponent<UniDAWComposer>();
daw.OpenSong(fieldTheme);        // アセットを複製して開く（前に開いた同名の曲があればそれ＝プレイヤーの編集を残す）
daw.PlaySong();                  // 頭から鳴らす（PlayPattern / Stop / IsPlaying）
daw.SongModified += s => { };    // 曲が書き換えられたとき
daw.Visible = false;             // 隠す（隠すときに保存）。Save() ですぐ保存
```

`OpenFile(path)` で保存済みの JSON を開けます。どれも Start より前に呼んでかまいません（その場合 `startSong` / 前回の曲は開きません）。

## フォント

エディタのウィンドウとゲーム内 DAW は同じフォントで表示します（`UniDAW.uss` で指定。OS のフォントには頼らないので、モバイルでも日本語が欠けません）。

| 用途 | フォント | ファイル |
|---|---|---|
| 画面全体 | BIZ UDPGothic（Morisawa） | `Fonts/BIZUDPGothic-Regular.ttf` |
| トラッカーの数字・音名（等幅） | JetBrains Mono | `Fonts/JetBrainsMono-Regular.ttf` |

どちらも SIL Open Font License 1.1 で、ゲームに同梱して配布できます（ライセンス文は `Fonts/OFL-*.txt`。配布物にも添えてください）。ゲーム内 DAW の `font` に FontAsset を入れると画面全体をそれに差し替えます（トラッカーは等幅のまま）。

## 曲データの版

Song は `formatVersion`（データの版）を持ちます。版番号を持たない古い曲は 0 として読み込まれ、開いたときに今の版（`Song.CurrentFormat`）へ上がります。今の UniDAW より新しい版で保存された曲は、読めない項目を消してしまわないよう読み取り専用で開きます（UniDAW を更新すれば編集できます）。項目の意味を変えるときは `CurrentFormat` を上げ、`Song.Upgrade` に変換を足してください。

## デモ
デモはパッケージ本体に含めず、UPM のサンプルとして同梱しています。Package Manager で UniDAW を選び、Samples の **Demo** を Import すると `Assets/Samples/UniDAW/<version>/Demo/` に入ります。File > Import Demo Songs / 開始画面の Demo Songs… でも同じ場所に取り込んでデモ曲を開きます（埋め込み・ローカルのパッケージで Package Manager に Import ボタンが出ない場合もこちらで入ります。取り込み済みなら足りないファイルだけ足します）。

- `PixelParade.asset`：機能紹介用のデモ曲「Pixel Parade」（楽器マクロ・エフェクト・確率／条件トリガー・トラック長・ミキサーのオートメーション・転調を一通り使う）
- `SunsetLoFi.asset`：84 BPM のゆったりした曲（セブンスの分散和音、Gxx のスウィング、確率で鳴るレコードのノイズ、Fxx でテンポを落とすエンディング、こもらせたミックスと -16 LUFS のマスター）
- `IronFortress.asset`：168 BPM・7/8 拍子（14 行で 1 小節）のボス戦（2+2+3 のベースとドラム、0xy の和音、10 行で回るポリメーターのブレイク、順序表の半音転調、密度を上げた -11 LUFS のマスター）
- `CrimsonDuel.asset`：120 BPM・ニ短調の疾走するボス戦（オクターブで跳ねる 16 分のベース、0xy の裏打ち和音、畳みかけるリード、ナポリの II、後半は順序表で全音上へ転調、-11 LUFS のマスター）
- `UniDAWDemo.unity`：`UniDAWPlayer` + `UniDAWVisualizer` で再生と映像連携をするシーン

## CLI

```
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.RenderMidi -unidawMidi in.mid -unidawWav out.wav
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.AnalyzeSong -unidawAsset Assets/x.asset [-unidawMatch]
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.AiSmoke [-unidawBrief 概要] [-unidawAsset Assets/UniDAW/AiSmoke.asset] [-unidawModel 0|1]
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.CompilePlayer [-unidawOut Temp/UniDAWPlayerCompile]
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.BuildPlayerSmoke [-unidawOut Builds/UniDAWPlayerSmoke] [-unidawData 曲の置き場所]
```
`AiSmoke` はローカルの Claude Code（`claude -p`）で AI 支援を一通り試す（下書き → 固定付きメロディ → 直す → 音色 → 講評 → 次の一手）。送った依頼と返答をログに出し、曲を保存する。
`CompilePlayer` はプレイヤー用（UNITY_EDITOR なし）にスクリプトだけをコンパイルし、`UniDAW.Composer` がエディタ API なしで通るかを確かめる（失敗で終了コード 1）。
`BuildPlayerSmoke` はゲーム内 DAW だけのシーン（`Assets/_Smoke/PlayerSmoke.unity`）を作って Windows プレイヤーをビルドする。起動すると曲「Player Smoke」を Songs フォルダに複製して開くので、その .json ができ、Player.log に例外が無ければ起動できている（Temp はエディタの終了で消えるので出力先にしない）。

## テスト
`Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults results.xml`（利用側プロジェクトでは manifest.json の `testables` に `com.morilab.unidaw` を追加）

## 今後（フェーズ2）
- Scriptable Audio Pipeline / Burst によるオーディオバックエンド
- VFX Graph / Timeline 連携
- macOS の MIDI 入力
