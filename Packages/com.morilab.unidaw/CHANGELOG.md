# Changelog

## [0.75.0] - 2026-11-30

### Added
- 楽器の色。既定は鳴らす波形の種類で決まり（矩形波 青・ノコギリ波 橙・三角波 緑・ノイズ 灰・波形メモリ 紫、同じ種類は番号で明るさ違い）、楽器エディタの見出しで選び直せる。ピアノロールのノート・トラッカーの楽器欄・ステップの音量バー・楽器一覧に出る
- MIDI の Program Change。書き出しは楽器の波形の種類が替わるところで音色（矩形波 80・ノコギリ波 81・三角波 79・波形メモリ 82）を書き、取り込みはチャンネルの種類と違う音色のノートにその波形の楽器の複製を使う

### Changed
- 実機準拠（ファミコン）では楽器の波形の指定でチャンネルの種類を替えない。波形メモリ（N163）のチャンネルは楽器の種類の形の波形を鳴らす
- 自由モードで波形の指定を使っている曲は NSF / FamiTracker に書き出せない（メニューを無効にし、理由を出す）

## [0.74.0] - 2026-11-30

### Added
- 楽器が鳴らす波形の種類（トラックに従う / 矩形波 / 矩形波 VRC6 / 三角波 / ノコギリ波 / 波形メモリ）。楽器エディタの見出しで選ぶ。音程のあるチャンネルでだけ効き、ノートを鳴らすときに切り替わる（ノイズ・DPCM では無視）。波形メモリを選んだ楽器は波形エディタを出す

## [0.73.0] - 2026-11-30

### Added
- チャンネルの役割（メロディ / サブ / 伴奏 / ベース / リズム / 自動）。トラッカー・ステップ・ピアノロールの見出しとミキサーのストリップから選ぶ。自動はチャンネルの種類から決まり、薄く表示する（ノイズ・DPCM はリズム、三角波・GB の波形はベース、Pulse 1 はメロディ、Pulse 2 はサブ、拡張音源は伴奏）
- 役割は曲に保存し、音源構成を変えてもチャンネルに付いて行く

### Changed
- 伴奏生成は書き込むチャンネルを役割で選ぶ（和音は伴奏、無ければサブ / ベースはベース / ドラムはリズムのノイズ）。以前は Pulse 2 / Triangle / Noise に固定
- Claude 提案（メロディ・ミックス）にチャンネルの役割を伝え、書き方の注文も役割に合わせる

## [0.72.0] - 2026-11-30

### Changed
- 楽器は「場所の変化点」で決まるように：トラッカーの楽器欄はその行からの変化点で、ノートは楽器を持たず今いる場所の楽器で鳴る。再生エンジンもノートごとに場所の楽器を引くので、途中から再生しても表示どおりの楽器で鳴る（以前は直前に通った楽器を持ち越していた）
- ノートの入力・削除・ピアノロールでの移動・MIDI 録音・AI の書き込み・伴奏生成は変化点を残し、ノートには楽器を書かない（ノイズ＝ドラムだけはノートごとに楽器を持つ）
- どのパターンも先頭に楽器を置く。編集で先頭より前の楽器が無くなったら、編集前の楽器を自動で補う
- FamiTracker / MIDI の取り込みは持ち越しの楽器を変化点に直し、違う楽器で使われるパターンは複製する。FamiTracker 書き出しは鳴る楽器が持ち越しと違うノートに楽器を書く
- コメント対応の差分レビューは楽器を「鳴る楽器」で比べる（先頭の楽器の補完だけで小節を並べない）
- セルに「この音だけ」の印（`instrumentOnce`）を追加（編集画面は今後）。同梱デモ曲を変換

## [0.71.0] - 2026-11-30

### Changed
- ミキサーをラック式のチャンネルストリップに：横バーの並びをやめ、EQ（LO / MID / HI）・SEND（DLY / REV）・DUCK を小さなラックのノブにまとめ、右にパン・フェーダーを全高で置く。見出しはピアノロールと同じチャンネル色で、M / S もそこへ
- 「表示：EQ / SEND / DUCK」で要らないラックと Send FX のカード（Delay / Reverb / Sidechain）を畳める（設定は保存）
- ノブ・dB 表示は数字をクリックで直接入力（パンは L32 / C / R64）、既定値から動かした値は明るく表示。マスターの M/S 解除・Reset は小さなボタンに
- 下ゾーンが狭くてもはみ出さないよう、ストリップが横に収まらないときは横スクロール

## [0.70.0] - 2026-11-30

### Changed
- ツールバー液晶の BPM をその場で編集：クリックで入力（Enter で確定・Esc で取り消し）、ホイールで ±1（Shift で ±10、Ctrl で ±0.1）

## [0.69.0] - 2026-11-29

### Added
- 小節コメント（`BarComment`・`CommentCommands`）：カーソルの小節・チャンネルにメモを付け、済み / 未対応を切り替える。トラッカー・ピアノロールの両方に印とツールチップ
- 「全部 Claude に直してもらう」（`ClaudeAssist.AddressComments`）：未対応のコメントをチャンネルごとに順に頼み、コメントの無い小節を固定、直したコメントを済みにして Claude のひとことを残す
- 差分のレビュー：直した小節×チャンネルを一覧にし、トラッカーは変わったセルを緑、ピアノロールは足した音を緑枠・消した音を赤枠で表示。小節ごと・全部まとめて採用 / 却下（却下は直す前に戻す）
- 小節の右クリックメニュー（トラッカーの行番号・セル、ピアノロールのルーラー）：固定 / 解除・コメント・その小節から 1 / 2 / 4 小節を Claude に頼む・固定をすべて外す・差分の採用 / 却下。固定した小節を両ビューで表示

## [0.68.0] - 2026-11-29

### Added
- Claude 提案の自動チェックと頼み直し（`ClaudeCheck`）：ノートの返答を書き込む前に、範囲外の行・同じ行の重なり・音域外・固定小節・キー外の多さ・読めないコード・重複した案を確かめ、見つかれば前の答えと問題を添えて 1 回だけ直してもらう（問題が減らなければ最初の答えを使う）
- 知識あり／なしのブラインド比較：同じ依頼を共通の知識あり・なしで同時に送り A1〜B3 の 6 案を並べ、投票で正体とトークン数を明かし、通算の勝敗をこの PC に残す
- 案ごとの数値の表（音数・キー内の割合・音域・音価の種類・休符の割合 / ドラムの内訳 / 和音の数）。行を押すとその案に切り替わる

## [0.67.0] - 2026-11-29

### Changed
- Claude 提案の共通知識（`ClaudeKnowledge`）を Web 調査をもとに書き直し：近藤浩治のインタビュー（リズム先行・休符・open voicing）、limited polyphony の作曲戦略（Famichord・高速アルペジオ・チャンネル共有）、FamiTracker / NESdev / Hugi のトラッカー技法（エコーの遅れと音量・ドラムの優先順位・三角波キック・デューティの動き）、Mega Man 2 の和声分析（順次進行のベース・借用和音・Phrygian）。和声・メロディ・ベース・ドラムのグルーヴ・楽器マクロ・ミックス・場面別の作り方・ループの形を足し、ピッチマクロの値を UniDAW の単位（1/16 半音）に合わせた

### Fixed
- お手本パターンでエコーがコードの変わり目をまたいでぶつかっていた・ベースが低すぎた

## [0.66.0] - 2026-11-29

### Added
- Claude 提案に共通の事前知識（`ClaudeKnowledge`）：少ないチャンネルでの和音の聞かせ方・エコー・1 行アルペジオ・オクターブベースと半音の経過音・ピックアップ・ドラムのシンコペーションとフィル・楽器マクロの定番・ミックスの作法と、それらを詰め込んだ 4 小節のお手本パターン（C minor）をどの依頼にも先頭に付ける
- API キー接続でプロンプトキャッシュ：システムプロンプトを「共通の知識」と「依頼ごとのプロンプト」の 2 塊に分け、それぞれに 1 時間のキャッシュの区切りを付ける（依頼の種類をまたいで共通部分を共有）。返答の usage を Console に出す（`ClaudeClient.UsageLine`）

## [0.65.0] - 2026-11-29

### Added
- Claude 提案（メロディ・構成・ミックス・楽器・講評）が曲の音源を知る：依頼の文脈に「Sound chip」（Famicom / Game Boy、DPCM・VRC6・N163 と各チャンネルの種類・DPCM のサンプル一覧）を入れ、システムプロンプトの「4 チャンネル固定」をやめた（`ClaudePrompt.ChipSection`）。拡張チャンネルは足し色のパート、GB の Wave はベースとして書く。ミックスは曲の全チャンネル分を頼む。楽器の提案に VRC6 のデューティ 0〜7 を説明

### Fixed
- DPCM のチャンネルにメロディを頼めてしまっていた（サンプル番号にならないので断る）

## [0.64.0] - 2026-11-29

### Added
- 「FC 実機準拠」が VRC6 にも効く：音程を 12 ビットの周期レジスタに丸め、範囲外の音（矩形波は A0、ノコギリ波は C1 より下）をトラッカー・ピアノロールで警告する（`NesApu.NoteRange` が VrcPulse / Saw に対応）

### Fixed
- VRC6 の矩形波で Vxx（デューティ）が V04〜V07 に届かなかった（0〜3 に丸めていた）

## [0.63.0] - 2026-11-29

### Added
- FamiTracker テキストの書き出し・取り込みが DPCM と拡張音源（VRC6 / N163）に対応。書き出しは EXPANSION・N163CHANNELS と FamiTracker の列の並び（2A03 → VRC6 → N163）で書き、拡張音源のチャンネルで使った楽器は INSTVRC6 / INSTN163（波形は N163WAVE）の複製を作る。DPCM はサンプルを DPCMDEF / DPCM に、サンプル n を音名 C-0 + n に割り当てた DPCM 用の楽器（KEYDPCM）を作る。取り込みは VRC6 か N163（両方あれば VRC6）を読み、ほかの拡張音源の列は落とす。DPCM は鍵盤割り当てからサンプルを引く（レート・ループが違えば別のサンプル）

## [0.62.0] - 2026-11-29

### Added
- 動画書き出しをサブメニューに：Window Size / Vertical 9:16 (Shorts)（1080×1920、上下に帯）。「Title and Credit」で曲名と「♪ 作者名 · Made with UniDAW」を帯に入れる（OS のフォントを CPU で貼る。フレームはメモリ上だけ）。「Only Start Marker to Selected Entry」で再生開始位置のエントリ〜選択中のエントリだけを録る（`VideoOptions`、`OfflineRenderer.RenderOrdersStereo`）
- Song 欄に曲名（Title）・作者名（Artist）。`Song.artist` は NSF のヘッダ・FamiTracker テキストの AUTHOR に書き、取り込みでも読む（`ComposerSession.SetTitle` / `SetArtist`）

### Changed
- `ISongFiles.ExportVideo` が `VideoOptions` を受け取る

## [0.61.0] - 2026-11-29

### Added
- 拡張音源の選択（Song 欄、Famicom のとき）：なし / VRC6（矩形波 2・ノコギリ波）/ N163（波形メモリ 1〜8 本）。`ComposerSession.SetExpansion`
- NSF 書き出しが VRC6 に対応（ヘッダの拡張音源ビット、ドライバが $9000-$B002 にも書く）。VRC6 の周期は 12 ビット（`NesApu.Vrc6PulsePeriod` / `SawPeriod`）

## [0.60.0] - 2026-11-29

### Added
- GB モード：Song 欄の「Chip」で Famicom / Game Boy を選ぶ（Pulse1 / Pulse2 / Wave / Noise）。GB では「FC 実機準拠」「DPCM」を隠し、実機の警告も出さない
- 楽器エディタの「Wave」欄：32 段 × 0〜15 の波形メモリを描く・ひな形（Sine / Triangle / Saw / Square / Pulse 25%）・16 進テキスト（`Instrument.WavePreset` / `WaveToText` / `TryParseWave`、`ComposerSession.SetWave`）

## [0.59.0] - 2026-11-29

### Added
- DPCM チャンネル（Song 欄の「DPCM」、曲ごと）。ノート `S00`〜 がサンプル番号。内蔵ドラム 4 つ、WAV 読み込み（`WavReader` / `Dpcm.FromWav`）、サンプルの名前・レート・ループ・削除。ピアノロールは段にサンプル名。NSF では $C000- に置いて $4010-$4013 で鳴らす
- 音源構成（`Song.chip` / `dpcm` / `expansion`、`Song.SetChips`）とチャンネル数の可変化。チャンネル数が変わると画面を作り直す（Undo でも）

## [0.58.0] - 2026-11-29

### Added
- スイープ `Ixy`（上）/ `Jxy`（下）。実機のスイープの速さ・シフトで矩形波の音程を動かし続け、範囲を出たら止める（三角波・ノイズでは無視）。FamiTracker の H / I と相互に変換し、ピアノロールのエフェクトレーンでも書ける

## [0.57.0] - 2026-11-29

### Added
- 「FC 実機準拠」の警告：実機の範囲外の音（矩形波 A1 未満・三角波 A0 未満・約 12 kHz 超）と、効かない三角波の音量（1〜E）を、トラッカーでは橙の字、ピアノロールでは橙の枠で示す。ツールチップに理由を出す（`HardwareWarning` / `NesApu.NoteRange`）

## [0.56.0] - 2026-11-29

### Added
- File > Export NSF (.nsf)。2A03 のレジスタ値を 1/60 秒ごとに記録して流す 6502 ドライバ付き（`NsfExport`）。テストでは小さな 6502 で実際に動かし、周期・バンク切り替え・ループを確かめる

## [0.55.0] - 2026-11-29

### Added
- Song 欄に「FC 実機準拠」（曲ごと、`Song.hardwareAccurate`）。音程を 2A03 の 11 ビット周期レジスタ、音量を 4 ビットに丸め、非線形 DAC（`NesApu`）で鳴らす。三角波は音量なし、鳴らない周期は無音。プレイヤー・書き出しにも効く

## [0.54.1] - 2026-11-29

### Changed
- コードの整理（動作は変わらない）：選択メニュー・見出しラベルを `ComposerContext` に共通化、ラウドネスの BS.1770 ゲートを `LoudnessMeter` に一本化、自作の Clamp を `Math.Clamp` に、`ClaudeAssist` の曲の下書きを `ClaudeAssist.Draft.cs` に分け、候補の報告文と「曲が変わった」判定をまとめた

## [0.54.0] - 2026-11-29

### Changed
- Assist の「Claude に頼む」を ① 何を頼む（ボタン）→ ② どんな感じに（依頼ごとの例つき）→ ③ 頼む → 結果 の順に並べ直した。書き換える場所（パターン・チャンネル・行の範囲）を表示し、細かい設定は「詳しい設定」にたたんだ。Claude 欄を Assist タブの先頭へ

## [0.53.0] - 2026-11-29

### Added
- Assist の対象チップを直接的な依頼メニューに（メロディ / ハモリ / ベース / ドラムを書く・コード進行を直す・曲を下書き など）。パートを選ぶとカーソルがそのチャンネルへ移る
- 「ひな形」チップ：ボス戦・フィールド・町などの曲の下書き依頼文を入れる
- デモ曲 Crimson Duel（120 BPM・ニ短調のボス戦）

## [0.52.5] - 2026-11-29

### Fixed
- 日本語入力（IME）で Assist タブの依頼欄などに打つと、変換を確定した文字が末尾に残ることがあったのを直した。画面の描き直しで入力中の欄を書き戻していた（フォーカスは TextField の内側に乗るため入力中と判定できていなかった）。パターン名・楽器名・セル欄も同様

## [0.52.4] - 2026-11-29

### Fixed
- 順序表のエントリに ID（`Song.orderIds`）を持たせ、再生開始位置を ID で覚えるようにした。同じパターンが並んでいるときに Undo / Redo で印が隣のエントリへずれることがあったのを根本から直した（古い曲は読み込み時に ID を振る）

## [0.52.3] - 2026-11-29

### Added
- GitHub Actions で push / PR ごとに EditMode テストを回す（リポジトリの `.github/workflows/tests.yml`、game-ci）。Unity のライセンスをシークレット `UNITY_LICENSE` / `UNITY_EMAIL` / `UNITY_PASSWORD` に入れると動き、無いうちは飛ばす

## [0.52.2] - 2026-11-29

### Added
- README に再生中のデモの GIF（`Documentation~/images/demo.gif`。IronFortress をトラッカー → ピアノロールで 12 秒）

## [0.52.1] - 2026-11-29

### Added
- 英語版の README（`README.en.md`。リポジトリのルートにも）。日本語版との切り替えリンクを先頭に

## [0.52.0] - 2026-11-29

### Added
- アレンジ帯で再生開始位置を扱えるように。ルーラーをクリックするとそのエントリのその行を開始位置にし（エントリも選ぶ）、開始位置は緑の縦線で表示。ブロックの右クリックに「ここ（頭）を再生開始位置にする」。`ComposerSession.SetStartAt(order, row)`

### Changed
- デモ曲の名前をそれぞれ固有に。`DemoSong.asset`（UniDAW Demo）→ `PixelParade.asset`（Pixel Parade）、ゲーム内 DAW の Demo Songs… で作る曲は「Starter Tune」

## [0.51.2] - 2026-11-29

### Fixed
- 順序表を編集すると再生開始位置が別のエントリを指すことがあった。印は置いたエントリに貼り付き、挿入・複製・移動ではエントリと一緒に動き、パターンの差し替え・Make Unique ではそのエントリに残る（はみ出す行なら頭へ）。印のエントリを外すと詰めて入ったエントリの頭へ、曲に並べていないパターンの印はそのパターンを並べたエントリに付く。Undo / Redo でずれたら同じパターンのいちばん近いエントリへ付け直し、AI の曲構成を選んだら曲の頭へ

## [0.51.1] - 2026-11-29

### Fixed
- 再生開始位置が行だけを覚えていて、再生追従などでアレンジメントをまたぐと別のエントリの同じ行から鳴っていた。開始位置を「順序表のエントリ＋パターン＋行」（`ComposerState.startOrder` / `startPattern` / `startRow`）で持つようにし、印もそのエントリを表示しているときだけ出す。エントリの選択・ダブルクリック再生・先頭へで開始位置もそこへ移る

## [0.51.0] - 2026-11-29

### Added
- File > Export Video (MP4)...（エディタ）：作曲画面が曲を再生する様子を MP4 に録る（SNS 共有用）。映像はウィンドウの画素を GPU 上で取り（`GUIView.GrabPixels`、無ければ画面読み取り）、音はオフラインレンダリングを重ねるので音ずれしない。長辺 1920 まで縮小、停止で打ち切り
- `ISongFiles.CanExportVideo` / `ExportVideo`（ゲーム内ホストは非対応）

## [0.50.0] - 2026-11-29

### Added
- 画面の英語表示。≡ メニュー → Language で日本語 / English を切り替え（設定は保存、初回は OS の言語）。ボタン・ツールチップ・ステータス・キー早見表・エフェクトのヘルプ・解析の所見・伴奏や目標ラウドネスの選択肢まで訳す
- `Loc.T("日本語", "English")`（Runtime）と `UiLanguagePref`（Composer）

## [0.49.0] - 2026-11-29

### Added
- File > Export FamiTracker Text (.txt)：FamiTracker / 0CC の Import text で読める形式へ書き出す（`FamiTrackerExport`）。持ち越しの違い・テンポ・パターン長・三角波のオクターブ・トランスポーズを変換し、取り込みと往復できる

## [0.48.0] - 2026-11-29

### Added
- WebGL 対応：ブラウザでは `UniDAWPlayer` がメインスレッドで音を作り、Web Audio（jslib）へ送る（`PcmPump` / `IPcmSink`）。フレームの重さに合わせて 0.1〜0.5 秒先まで溜める。最初のユーザー操作で AudioContext を resume する

## [0.47.0] - 2026-11-29

### Added
- 効果音：`UniDAWPlayer.PlaySfx(sfx, priority)` / `StopSfx()`（`ChipEngine` にも同名）。短い Song を 1 回鳴らし、その間はノートのあるチャンネルを BGM から借りて、終わったら返す。BGM は裏で進み続ける。優先度で置き換え・却下を決め、重ならないチャンネルなら同時に鳴る

## [0.46.0] - 2026-11-29

### Added
- 曲データの版（`Song.formatVersion` / `Song.CurrentFormat`）。版のない古い曲は開いたときに今の版へ上がり、新しい版の UniDAW で保存された曲は読み取り専用で開く（読めない項目を保存で消さないため）

## [0.45.0] - 2026-11-28

### Added
- 再生開始位置：ピアノロール上のルーラー（小節番号つき）をクリック／ドラッグ、またはトラッカーの行番号をクリックで置く。パターンのループも曲の再生もその行から始まり、再生中に置き直すとそこへ飛ぶ。Num . で頭に戻る
- Shift+Space：カーソル行から再生

### Removed
- デモの `Demo.mid` と `DemoFromMidi.asset`（テスト用の簡単な MIDI と、それを取り込んだだけの曲）。デモは作り込んだ 3 曲（DemoSong / SunsetLoFi / IronFortress）に絞った

## [0.44.0] - 2026-11-28

### Added
- フォントを同梱：画面全体は BIZ UDPGothic、トラッカーの数字・音名は等幅の JetBrains Mono（どちらも SIL OFL 1.1、`Fonts/`）。エディタのウィンドウとゲーム内 DAW の両方で同じ見た目になる

### Changed
- ゲーム内 DAW は OS のフォント（Yu Gothic UI / Meiryo 等）を探さず、同梱フォントを使う。`font` は差し替えたいときだけ指定する

## [0.43.0] - 2026-11-28

### Changed
- ゲーム内 DAW の Undo 履歴（`SnapshotUndo`）は、一番新しい段だけを全文で持ち、それより古い段は差分で持つ（100 段でも曲 1〜2 曲ぶん程度のメモリ）。`StoredChars` で量を見られる
- キーを入力欄に譲るかの判定を部品の種類（文字入力・操作部品）で見分けるようにした。Long / Double の入力欄・小数のスライダー・Enum のドロップダウンにフォーカスがあるときもショートカットが割り込まない

## [0.42.0] - 2026-11-28

### Added
- CLI `BuildPlayerSmoke`：ゲーム内 DAW だけのシーンを作って Windows プレイヤーをビルドする（起動確認用）

### Fixed
- ゲーム内 DAW：実行時に作ったパネルに ICU データが入らず、日本語の改行が簡易になっていた。同梱の `UniDAWPanel.asset`（`panelTemplate`）を複製して使う

## [0.41.0] - 2026-11-28

### Fixed
- 音声の処理（`ChipEngine.Render`）で例外が出てもオーディオスレッドに投げず、そのブロックを無音にする。例外は `LastError` に残し、`UniDAWPlayer` が Console に出す
- 再生中にパターンが無くなったとき、停止と同じく予約・オートメーション・プリカウントも片付ける
- 音声デバイスの変更でエンジンを作り直すとき、試聴用の楽器・ラウドネスメーター・マスターの差し替え・メトロノーム・A/B 試聴・イベント通知の設定を引き継ぐ。プリカウント中のパターン再生が止まっていたのを直した
- Windows で npm から入れた Claude Code（`claude.cmd`）を見つけられなかった（node と cli.js を直接起動する）
- 長いシステムプロンプトは `--system-prompt-file` で渡す（コマンドラインの長さ制限）
- API キー経路の通信を、スクリプトの再読み込みで中止・破棄する
- 曲構成の提案で極端な小節数が来ても桁あふれしない

## [0.40.0] - 2026-11-28

### Added
- ゲーム内 DAW：書き出すときにファイル名を聞く（WAV・MIDI はファイル名、ステムはフォルダ名。既定は曲名）。`NamePrompt`（名前を 1 つ聞く画面）を追加
- ゲーム内 DAW：拡大率 `uiScale`（0 なら DPI から自動）、タッチで右クリックを使う「右」ボタン（`touchRightClick`）
- ゲーム内 DAW：ゲームから使う API（`OpenSong`・`OpenFile`・`PlaySong`・`PlayPattern`・`Stop`・`IsPlaying`・`CurrentSong`・`SongModified`・`Visible`・`Save`）と起動時に開く曲 `startSong`。`RuntimeSongFiles.OpenCopy`

### Changed
- `SongFilesBase.PickExportPath` / `PickExportFolder` は決まったら呼ぶコールバック形式にした（あとから名前を聞くホストのため）

## [0.39.0] - 2026-11-28

### Added
- 曲の下書きに「仕上げまで」を追加。オンにすると、ノートを書き終えた後に続けてミックス → マスタリング → 講評まで頼む（おまかせがオフなら段ごとに「次へ」で進む）。音が出ていない曲ではマスタリングを飛ばす

## [0.38.0] - 2026-11-28

### Changed
- ホストを画面ごとに持つようにした。`ComposerRoot` / `ComposerSession` / `Transport` が `IDawPlatform` を受け取り、Undo・dirty・時計・メニュー・Claude への送信はその画面のホストを使う（エディタ上でゲーム内 DAW を動かしても互いの Undo が混ざらない）。`UniDAWComposer` は共通のホストが未設定のときだけ `DawPlatform.Current` に入る
- MIDI 入力は最後にカーソルを動かした画面だけが受け取る（`ComposerSession.ClaimMidiInput`）。チャンネルごとの楽器も画面ごと
- 曲の変更は `ComposerSession.SongModified` で知らせる（`RuntimeDawPlatform.Dirtied` は廃止）。`RuntimeSongFiles` は `IDisposable` で、画面の破棄で購読を外す
- 曲ファイルの読み書きを `SongIO`（Runtime）に、取り込み・書き出し・複製の流れを `SongFilesBase` にまとめ、`SongFileCommands` と `RuntimeSongFiles` はファイルの選び方と保存先だけを実装する。`ISongFiles.ImportMidiFrom` を追加
- スナップショット Undo を `SnapshotUndo` に切り出した
- `IPatternView.Kind` を追加し、表示の並び順に頼らず `PatternViewKind` で引くようにした。`ComposerContext` は `ComposerRoot` から作る
- 共通画面の文言からエディタ固有の言い回し（アセット・Assets/Samples）を外した

## [0.37.0] - 2026-11-28

### Added
- **ゲーム内 DAW**（段階 3）。`UniDAWComposer`（GameObject > UniDAW > Composer (In-Game)）で、エディタと同じ作曲画面を UIDocument に出す。曲は `persistentDataPath/UniDAW/Songs` に JSON で自動保存、Undo / Redo は曲のスナップショット（Ctrl+Z / Ctrl+Y）、音は同じ GameObject の `UniDAWPlayer` から出す。取り込みは `UniDAW/Import/` のファイルを一覧から選び、書き出しは `UniDAW/Export/` へ
- `RuntimeDawPlatform`（PlayerPrefs・スナップショット Undo・`GenericDropdownMenu` のメニュー）と `RuntimeSongFiles`（JSON の曲ファイル）。同梱のランタイムテーマ `UniDAWRuntimeTheme.tss`

### Changed
- 画面のレイアウトと配線を `UniDAWWindow` から `ComposerRoot`（`UniDAW.Composer` の VisualElement）へ移した。`UniDAWWindow` はスタイル・Shortcut Manager・ドラッグ＆ドロップだけを受け持つ
- `FamiTrackerImport` を `UniDAW.Runtime`（名前空間 `UniDAW`）へ移し、ゲーム内でも取り込めるようにした
- `Transport` は音の出口が無くても（`IAudioHost` が null）落ちない

## [0.36.0] - 2026-11-28

### Changed
- ゲーム内 DAW に向けた段階 2。作曲画面の状態・操作・UI（旧 `Editor/Composer`・`Editor/UI`）を、エディタ限定でない新しいアセンブリ `UniDAW.Composer`（`Composer/Core`・`Composer/UI`・`Composer/Services`）へ移しました。名前空間は `UniDAW.Editor` から `UniDAW.Composer` に変わります（`using UniDAW.Composer;` を足してください）
- Claude への送信・楽器プリセット・MIDI 入力の橋渡しもエディタ API を使わなくなり、`UniDAW.Composer` に入りました。毎フレームの呼び出し・再読み込み前の後始末・ユーザーデータの置き場所・読み取り専用の判定・音の出口（`IAudioHost`）は `IDawPlatform` から受け取ります
- `IPatternView` を public に

### Added
- CLI `UniDAWCli.CompilePlayer`：プレイヤー用（UNITY_EDITOR なし）にスクリプトをコンパイルし、`UniDAW.Composer` がエディタ API なしで通るかを確かめる

## [0.35.2] - 2026-11-28

### Changed
- ゲーム内 DAW に向けた下準備（段階 1）。時計・設定の保存・Undo・ポップアップメニューを `IDawPlatform`（`DawPlatform.Current`）越しに、曲ファイルの操作を `ISongFiles` 越しに呼ぶようにしました。動作は変わりません
- `GenericMenu` を自前の `DawMenu` に置き換え、`SongFileCommands` を `Editor/UI/Host/` へ移動

## [0.35.1] - 2026-11-28

### Fixed
- Claude：空の曲で下書きを始めると、仮置きのパターン（A, 2 小節）を既存の素材と見なして名前と長さを引き継いでいた。空のパターンは仮置きと伝え、同名で使うときは依頼の小節数・コードに合わせる

### Added
- CLI：`UniDAWCli.AiSmoke`。ローカルの Claude Code で AI 支援を一通り試す

## [0.35.0] - 2026-11-27

### Added
- Claude：**曲の下書き**。概要から 曲構成 → セクションごとにメロディ（＋コード）・ハーモニー・ベース・ドラムを順に作る。おまかせ（自動）と、段ごとに 3 案から選んで「次へ」の 2 通り。モチーフを後のセクションへ引き継ぎ、中止してもそこまでの内容は残る
- Claude：**この案を直す**。書き込んだ案を言葉で直した 3 案をもらう（メロディ・コード・音色）
- Claude：**固定**。チャンネルと小節（`1, 3-4`）を書き換えさせない。固定小節の音は残し、はみ出す音は手前で切る
- Claude：**音色**。カーソルのチャンネルの楽器の音量・アルペジオ・デューティ・ピッチのマクロを 3 案
- Claude：**講評と次の一手**。曲全体の良い点・直す点と、ボタン 1 つで頼める次の依頼

## [0.34.1] - 2026-11-27

### Fixed
- FamiTracker 取り込みの鳴り方：チャンネルに持ち越される音量・エフェクトをノートの行に書き足す、Fxx を同じ速さの BPM に直す、三角波を 1 オクターブ下げる、`---` を即カット・`===` をリリース点のある楽器だけノートオフにする、Bxx / Cxx / Dxx でパターンを短くする、アルペジオ（Relative / Fixed）・ピッチ（Absolute）マクロの種類を見る、テンポが範囲外になる曲で行/拍を選び直す
- FamiTracker 取り込み：Shift_JIS のファイルと `""` でエスケープした名前を読めるようにした
- マスタリングの解析・ラウドネス合わせが編集中の曲を別スレッドで読んでいた：曲の複製を渡す
- Undo で楽器が消えたとき、チャンネルの選択楽器が範囲外のまま残っていた
- トラック貼り付けでクリップボードより長い行に元のセルが残っていた
- 読み取り専用の Song で Delete・エフェクト種別・16 進入力がカーソルだけ進めていた
- ピアノロールでノートを置くと、置き先の音量・楽器の指定が消えていた
- 再生中の編集と競合したとき音声スレッドが例外で止まることがあった。EQ を音声スレッドで new しないようにした
- MIDI 取り込みの speed を 1〜31 に収める

## [0.34.0] - 2026-11-26

### Added
- FamiTracker テキスト（File > Export text の .txt）の取り込み：File > Import FamiTracker Text。2A03 の Pulse1 / Pulse2 / Triangle / Noise、先頭の曲、2A03 楽器のマクロを Song にする。順序表の行ごとにパターンを作り（同じ組は使い回し）、意味が同じエフェクトだけ持ち込む（`FamiTrackerImport`）

## [0.33.0] - 2026-11-26

### Changed
- キー早見表（F1）を作り直した：キーを札にして説明と 2 列に並べ、いまの表示（トラッカー・ステップ / ピアノロール）の区画を先頭に枠付きで出す。検索欄で行を絞り込める（空白区切りで AND、見出しが合えば区画ごと）
- 早見表の中身を `KeyHelp.Sections` にデータとして持つ（`ComposerKeymap.Help` はそこから文字にする）。PgUp / PgDn・Home / End など漏れていた操作を足した

## [0.32.3] - 2026-11-26

### Changed
- よく使うボタンと小さい文字を大きくした
  - M / S（トラッカー・ステップ・ミキサー）を 24 × 20 px の太字に、ミキサーの Clear / Reset、Arrange・Master 解析のボタンを高さ 20〜22 px に
  - パターンの ◀ ▶ を 28 × 24 px に、番号を 13 px に。見出しの New / Clone も高さ 24 px に
  - ピアノロールのツール切替を高さ 26 px・11 px に、下ゾーンの閉じるボタンを広げた
  - アイコンボタン・OCT / STEP・液晶の見出しを 8 → 9 px、FOLLOW などの札を 9 → 11 px、ミキサーのセンドの文字を 9 / 10 px に

## [0.32.2] - 2026-11-26

### Changed
- ピアノロールのチャンネル切替を、トランスポートと同じアイコンボタンに（Pulse / Triangle / Noise の波形アイコン＋名前、選ぶとチャンネルの色）。幅 20 px の文字ボタンで窮屈だったのを広げた

## [0.32.1] - 2026-11-26

### Fixed
- 埋め込み・ローカルのパッケージでデモを取り込めなかった（Package Manager に Samples の Import が出ない）。File > Import Demo Songs / 開始画面の Demo Songs… で `Assets/Samples/UniDAW/<version>/Demo` に直接コピーしてデモ曲を開く。取り込み済みなら足りないファイル（新しいデモ曲など）だけ足す

## [0.32.0] - 2026-11-26

### Added
- Master タブに再生中のラウドネスメーター：M（0.4 秒）/ S（3 秒）/ I（統合、ゲート付き）/ PEAK と、ショートタームの推移グラフ（マスターの前と後、目標の線）
  - オーディオスレッドで K 特性を掛けて 100 ms ごとに区切り、集計はエディタ側で行う（`LiveLoudness` / `LoudnessTrack`）
- **A/B**：マスターチェーンを外して聴く。チェーンで変わった音量を直近 8 秒の前後の差から補正し、同じ音量で聴き比べられる（`ChipEngine.AuditionBypass` / `AuditionGainDb`。チェーンは裏で動き続ける）

## [0.31.0] - 2026-11-26

### Added
- デモ曲を 2 曲追加（サンプル Demo に同梱）
  - **Sunset Lo-Fi**：84 BPM・ヘ長調。セブンスの分散和音、ノートディレイのスウィング、確率トリガーのレコードノイズ、リタルダンドのエンディング。マスターは -16 LUFS
  - **Iron Fortress**：168 BPM・7/8 拍子・ニ短調（ハーモニックマイナー）のボス戦。2+2+3 のグルーヴ、0xy の和音、ポリメーターのブレイク、後半は半音上へ転調。マスターは -11 LUFS

## [0.30.0] - 2026-11-26

### Added
- AI マスタリング：Assist の頼む内容に **マスタリング** を追加（Master タブの「AI に 3 案」からも頼める）
  - 曲をマスターチェーンなしで解析し、ラウドネス・ピーク・PLR・帯域・相関・チャンネルごとの音量とヒントを添えて Claude に送る（`ClaudeMaster`）
  - 返ってきた 3 案（EQ・幅・コンプ・リミッター）はそれぞれゲインを目標ラウドネスに合わせてから書き込む。候補ボタン / Ctrl+Alt+←→ で依頼前と切り替え、Ctrl+Z で戻せる
  - 解析とラウドネス合わせはバックグラウンドで動く

## [0.29.0] - 2026-11-26

### Added
- マスタリング支援：下ゾーンに **Master** タブを追加
  - マスターチェーン（`SongMaster`、曲に保存）：EQ（LO / MID / HI）→ ステレオ幅 → コンプ（スレッショルド・レシオ）→ ゲイン → 先読みリミッター（上限 CEIL）。ON / OFF で聴き比べ、再生中はゲインリダクションを表示。試聴・WAV 書き出し・`UniDAWPlayer` のすべてに効く（ステムには掛けない）
  - 解析：曲を 1 周レンダリングして統合ラウドネス（BS.1770 / EBU R128、LUFS）・ピーク・PLR・短時間最大・帯域のバランス（低 / 中 / 高）・左右の相関・チャンネルごとのラウドネスを測り、改善のヒントを出す（`LoudnessMeter` / `MasterAnalysis`）。バックグラウンドで動くので解析中も編集できる
  - 「ラウドネスを合わせる」：目標（-14 / -16 / -11 / -9 / -23 LUFS）に合うようにマスターのゲインを自動で決める
- CLI：`UniDAWCli.AnalyzeSong`（`-unidawAsset` の曲を解析してログに出す。`-unidawMatch` でラウドネス合わせ後の値）
- `ChipEngine.BypassMaster` / `MasterOverride` / `MasterReductionDb`、`OfflineRenderer.RenderSongStereo(song, rate, setup)`

## [0.28.0] - 2026-11-26

### Added
- トラッカーのセルとピアノロールのノートにマウスを乗せると、中身（ノート・長さ・楽器名・音量・エフェクトの意味・確率・条件）を表示。エフェクト列では書式の説明も出す。`CellDescription` / `ITooltipSource`
- ミュート / ソロ・パン / 音量 / マスターフェーダー・Send FX のフェーダー・楽器の New / ▶・Clear Cell / Clear Locks・Assist の中止 / API キー欄などにツールチップを追加

### Fixed
- ツールチップが出るまでの時間がまちまちだったり出なかったりした。ウィンドウ内のツールチップを自前（`TooltipOverlay`）で出し、一定の待ち時間（約 0.45 秒）で表示、続けて別の要素へ移ったときはすぐ切り替える。クリック・ホイール・ドラッグで消える

## [0.27.0] - 2026-11-26

### Changed
- 再生・テンキーのトランスポート・F1 / F3・Alt+C・Ctrl+Alt+E / A / L / R を Unity の Shortcut Manager に登録。ウィンドウ内のどこにフォーカスがあっても効き、Edit > Shortcuts の「UniDAW」で割り当てを変えられる（文字入力欄にフォーカスがある間は入力を優先）。Enter（Return）は Shortcut Manager に割り当てられないため従来どおりキーマップで受ける
- ウィンドウ全体のキーの一覧を `ComposerKeymap.WindowCommands` / `IsWindowCommand` にまとめた

### Fixed
- フォーカスを持てない所をクリックしてもフォーカスがウィンドウの外へ抜けないよう、大枠（ツールバー・本体・ステータスバー等）がフォーカスを受け取るようにした。0.26.0 の「フォーカスが無くなったら編集面に戻す」処理は廃止
- フォーカスが残ったボタンが Space / Enter で押されないよう、文字入力中以外は Submit を止める

## [0.26.0] - 2026-11-26

### Added
- パターン一覧のダブルクリックで、曲中でそのパターンが出る位置から再生（選択中のエントリ優先。曲に並べていなければパターンをループ再生）。`ComposerSession.PlayFromPattern`

### Fixed
- アレンジ帯のブロックなどフォーカスを持てない所をクリックするとフォーカスが外れ、Space での停止などのキー操作が効かなくなっていた。フォーカスが無くなったら編集面に戻す

## [0.25.0] - 2026-11-26

### Fixed
- 楽器の試聴（Audition・プリセットのクリック・楽器のダブルクリック）がカーソルのチャンネルで鳴り、Noise にいると全部ノイズになっていた。曲で使っているチャンネル、無ければ楽器の分類・名前に合う音源（リードは矩形波、ドラムは Noise、三角波ベースは Triangle）で鳴らす
- ボタンにフォーカスが残っていると Space がそのボタンの Submit まで押してしまい、再生が無反応に見えた。スライダー・ドロップダウンを触った直後も Space で再生/停止できるように

### Added
- `AuditionTarget`（試聴チャンネルの決定）、`InstrumentPreset.Drum` / `Bass`（分類名の定数）

### Changed
- `ComposerSession.AuditionPreset` は `InstrumentPreset` を受け取る（分類も試聴チャンネルの推定に使う）
- デモ曲を作り込み直し：イントロ → ヴァース A/B → ビルド → サビ → ブレイクダウン → 転調サビ → アウトロの 52 秒。PWM・ディレイ風エコー・遅れビブラート・スライド／ベンド・コードスタブ（0xy）・ゴーストノートと確率・条件トリガー・シャッフル（Fxx 交互）・トラック長の違うポリリズム・ミキサーのオートメーション（Lxx / Hxx / Dxx）・リタルダンドなどを一通り使う

## [0.24.0] - 2026-11-26

### Changed
- デモ（デモ曲・デモ MIDI・MIDI 変換結果・デモシーン）を UPM サンプル `Samples~/Demo` に分離。Package Manager の Samples から Import する
- File メニューと開始画面の Demo は Package Manager を開くボタンに

### Removed
- `UniDAWAssets.CreateDemo` / `CreateDemoScene` / `Demo*Path`、`UniDAWCli.CreateDemo`、`SongFileCommands.CreateDemo`
- Runtime の `DemoSongs`（テスト用にテストアセンブリへ移動）

## [0.23.0] - 2026-11-26

### Added
- キー操作の一覧を F1 / ツールバーの ? で重ねて表示（Esc・背景クリックで閉じる）
- Song が無いときの開始画面（New Song / Open… / Import MIDI… / Demo Song、プロジェクト内の Song 一覧）
- `SongFileCommands.OpenSong`、`ComposerSession.SetKeyHelp`

### Changed
- ステータスバーを「結果メッセージ（5 秒で消える）」と「カーソル位置の操作説明」だけに。再生位置・オクターブ等は液晶と編集見出しに一本化
- 通知はウィンドウ中央のポップアップではなくステータスバーに出す

### Removed
- 起動時にデモ曲を自動で開く処理
- 右パネル下のキー一覧（F1 の一覧へ）

## [0.22.0] - 2026-11-26

### Changed
- 右ゾーンを Inspector / Assist のタブに。上にカーソル位置の要約（チャンネル・行・音・楽器）を常に表示
- Assist を下ゾーンから右ゾーンへ移動し、セクションを縦に並べた。下ゾーンは Mixer / Instrument のみ（以前に保存された Assist タブは Mixer で開く）
- Assist の Key / Scale からキー選択を外し（Inspector の Song に一本化）、スケール補正ボタンを Conform / Whole Pattern に

### Added
- `ComposerSession.ShowRightTab` / `RightTab`

## [0.21.0] - 2026-11-26

### Added
- 左ゾーンをパターン一覧に（行数・使用回数を表示、クリックで編集、アレンジ帯へドラッグして並べる、右クリックで末尾に並べる・複製・新規）
- `OrderCommands.InsertPattern(slot, pattern)`

### Removed
- 縦の順序表パネル（`OrderPanel`）。並びの編集はアレンジ帯と Alt 系のキーで行う

## [0.20.0] - 2026-11-26

### Added
- アレンジ帯：Arrange を下ゾーンのタブから編集エリアの上の帯へ移動（Ctrl+Alt+A・ツールバーの ARRANGE で開閉、境界ドラッグで高さ変更）
- 帯のボタン Ins / Dup / Del / Unique、右クリックメニューに「後ろに挿入」「前 / 次のパターン」

### Changed
- アレンジは並びが変わったときだけブロックを作り直し、選択は枠の色、音符は変わったパターンだけ描き直す（音符はキャッシュ）
- 以前の版で保存された下ゾーンの Arrange タブは Mixer として開く

## [0.19.0] - 2026-11-26

### Added
- エディタ見出し：表示切替・表示ごとの道具・OCT / STEP / FOLLOW・編集中のパターン操作を編集エリアの上にまとめた
- 右パネルに Song 欄（BPM / Rows/Beat / Speed・キー）。上部バーの液晶に BPM / KEY を表示し、クリックで Song 欄を開く

### Changed
- 上部バーは再生・位置表示・レベル・MIDI 入力・ゾーン開閉だけに整理。ピアノロールのチャンネル・ツールは見出しへ移動
- `PatternBar` を廃止（`EditorHeader` に統合）

## [0.18.0] - 2026-11-26

### Added
- 左・右・下ゾーンの境界をドラッグで可変に（離したときに大きさを保存、ダブルクリックで閉じる）
- Ctrl+Alt+L / Ctrl+Alt+R で左 / 右ゾーンを開閉、ツールバーに LEFT / LOWER / RIGHT
- ウィンドウが狭いと右 → 左 → 下ゾーンの順に自動で畳み、編集エリアの最小サイズを守る

### Changed
- 下ゾーンの分割を TwoPaneSplitView から独自の境界（`Splitter`）に置き換え。閉じているパネルは再描画しない

## [0.17.0] - 2026-11-26

### Added
- 順序表のキー操作（どのビューでも）：Alt+Insert 追加 / Alt+Delete 外す / Alt+PageUp・PageDown 移動 / Alt+[ ] パターン番号 / Ctrl+Alt+↑↓ 移調
- Claude の提案候補を Ctrl+Alt+←→ で切り替え（以前の「←→ で切り替え」という記述は誤りでボタンのみでした）
- `PanelLayout.Fit`：ウィンドウが狭いときに周辺パネルを畳む規則（UI 刷新の下準備。表示はまだ変わりません）

## [0.16.0] - 2026-11-26

### Added
- ミキサーのオートメーション：エフェクト `Lxx` `Mxx` `Hxx`（EQ ロー / ミッド / ハイ、00-18 → -12〜+12 dB）と `Dxx`（DUCK、00-FF → 0〜100%）。
  トラッカーでもピアノロールのレーンでも描け（Ctrl+I で補間）、停止・再生開始でミキサーの値に戻る
- Claude の「ミックス」提案：全チャンネルの音量・パン・EQ・DUCK・送りとサイドチェインのトリガー元・リリースを 3 案。
  ←→ で切り替え（ミュート / ソロは保持）、範囲外の値は丸める（`ClaudeMix`）

## [0.15.0] - 2026-11-26

### Added
- チャンネル EQ：ミキサーの各ストリップに LO / MID / HI（±12 dB、RBJ 双二次のシェルフ・ピーキング）。パン前のモノラル信号に掛け、0 dB のバンドは処理しない
- サイドチェイン・ダッキング：トリガー元チャンネル（`SongEffects.sidechainSource`、既定 Noise）のフェーダー前の音をローパス＋エンベロープで検出し、
  各チャンネルの DUCK（`ChannelMix.duck`）の深さで下げる。リリースは Send FX の REL（30〜600 ms）。試聴・ゲーム内再生・WAV 書き出しに効く
- `MixParam`（EQ 3 バンド・DUCK）と `MixerCommands.PreviewParam` / `CommitParam` / `SetSidechainSource`（ドラッグ 1 回で Undo 1 回）

## [0.14.0] - 2026-11-26

### Added
- Claude 提案に「曲構成」：既存パターンの要約と順序表を送り、セクション（名前・元パターン・小節数・コード・転調）の並びを複数案で受け取る。
  新しいセクションは元パターンを複製して長さとコードを設定、同じ名前は同じパターンを再利用し、順序表を書き換える（1 回の Undo）。
  ←→ で案／依頼前を切り替えると、前の案で足したパターンは外して元の順序表に戻す

## [0.13.0] - 2026-11-26
- オートメーションのランプ：トラッカーで Ctrl+I（音量列・Fx 列の上下の値の間を直線補間、Fx は同じ列に書く、1 回の Undo）、
  ピアノロールのレーンで Shift+ドラッグの直線。どちらも同じ列を読み書きする（`CellLane.Ramp`）

## [0.12.0] - 2026-11-26
- Claude 提案がベースとドラムに対応：カーソルが Triangle ならベース、Noise ならドラムとして頼む（チップの表示も切り替わる）。
  ドラムは GM ドラム番号で受け取り `DrumMap` でノイズのピッチと Kick / Snare / Hat / Crash 楽器に置き換え、既存の打点は楽器名で伝える。
  チャンネルの役割（リード／対旋律／ベース／ドラム）ごとの書き方をプロンプトに追加

## [0.11.0] - 2026-11-26
- 楽器プリセット：内蔵 22 種（`InstrumentLibrary`）と、ユーザー保存（`InstrumentPresets`、Unity の設定フォルダの JSON）。
  楽器エディタの「Presets」一覧でクリック試聴（曲に入れずに鳴らす `ChipEngine.PreviewSlot`）、Load で置き換え、Add で追加、Save で保存

## [0.10.0] - 2026-11-26
- ピアノロールの下に音量／エフェクトのレーン。トラッカーの音量列・エフェクト列と同じセルを棒グラフで描き、ドラッグで描き込める
  （右ドラッグか Alt で消す。ドラッグ 1 回が Undo 1 回）。エフェクトは種類を選んで、その種類が入っている列か空いている列へ書く

## [0.9.0] - 2026-11-26
- ゲーム連携：`UniDAWPlayer` に拍・小節・区間の頭の通知（`onBeat` / `onBar` / `onSection` / `BeatTriggered`）、
  次の小節の頭（またはパターンの終わり）で区間を切り替える予約 `QueueSection`、パートの抜き差し `SetLayer` を追加。
  エンジン側は `ChipEngine.BeatEvents` / `ChipEngine.Queue`

## [0.8.0] - 2026-11-26
- ステム書き出し（File > Export Stems）：チャンネルごとの WAV。フェーダー・パン・センドは乗り、曲のソロ設定に関係なく各チャンネルを書き出す。
  `OfflineRenderer.RenderChannelStereo` / `UniDAWAssets.ExportStems`
- Claude 提案が 3 案を返すように。Assist タブの「元 / 案1 / 案2 / 案3」で切り替え（それぞれ Ctrl+Z で戻せる）、「▶ 試聴」で範囲の頭から鳴らす。
  書き込むのは曲のデータなので、トラッカーでもピアノロールでも同じに見える。以前の 1 案だけの返答も読める

## [0.7.0] - 2026-11-25
- Claude 提案をローカルの Claude Code（`claude -p`）でも使えるように。API キー不要でログイン済みアカウントを使う。
  Assist タブの「接続」で 自動 / Claude Code / API を切り替え（自動は API キー優先、なければ Claude Code）
- 修正：選択が古くなって中のノートが消えていると Claude 提案が例外になっていたのを、カーソル範囲へ戻すように
- 修正：スクリプト再読み込み時に実行中の Claude Code プロセスを止める
- 順序表の Move は範囲外を丸め、最後の 1 つは削除しない
- 内部整理：順序表の編集を `OrderCommands` に、メトロノーム音を `ClickVoice` に、返答の読み取りを `ClaudeReply` に分離。
  下ゾーンを `LowerZone`、ピアノロールの描画を partial（`PianoRollView.Draw.cs`）に分け、Painter2D の描画ヘルパー `PaintUtil` を共通化

## [0.6.0] - 2026-11-25
- メトロノーム（CLICK / Alt+C）と録音時の 1 小節プリカウント（PRE）。`ChipEngine.Metronome` / `CountingIn`、`Play` / `PlayPattern` の `countInBeats`
- アレンジ表示（下ゾーンの Arrange タブ）：順序表をブロックで表示し、ドラッグで並べ替え、複製・削除・固有化・移調、ここから再生
- センドエフェクト：チャンネルごとのディレイ / リバーブ送り（`ChannelMix.delaySend` / `reverbSend`）と曲のエフェクト設定（`Song.effects`）。
  テンポ同期のステレオ（ピンポン）ディレイと軽量リバーブ。送りのない曲は従来と同じ音・同じ負荷

## [0.5.0] - 2026-11-25
- Claude による提案（Assist タブ）：言葉での依頼と曲の文脈から、メロディ・コード進行・両方を提案して Undo 付きで書き込み
  - Messages API（構造化出力、Opus 5.5 / Sonnet 5.5、拒否時はサーバー側フォールバック）。API キーは EditorPrefs か環境変数 `ANTHROPIC_API_KEY`
  - 提案は範囲・音域・単音に収めてから書き込み。考え中の中止、返答までにパターンやチャンネルが変わったときは書き込まない

## [0.4.0] - 2026-11-25
- 入力支援（下ゾーンの Assist タブ、ネット不要）
  - 曲のキー（`Song.keyRoot` / `scaleMode`）とスケール補正。ピアノロールでスケール外の段を暗く表示
  - パターンごとのコード進行（`Pattern.chords`、音名・ローマ数字・分数コード）から和音・ベース・ドラムを生成
  - 曲から学習するマルコフモデルによるメロディの続きの提案と「別案」
- Runtime に `Scale` / `Chord` / `ChordProgression` / `Accompaniment` / `MelodyModel`（UnityEngine 非依存）
- MIDI 読み込みの堅牢化：分解能 0・不正なヘッダ長を拒否、途中で切れたデータはトラックの終わりとして扱う、極端に長い時刻は上限（`SmfReader.MaxTick` / `MidiToSong.MaxImportRows`）で打ち切り

## [0.3.0] - 2026-11-24
- ミキサー（下ゾーン、F3）：チャンネルごとの音量・パン・ミュート / ソロとマスター音量を曲に保存。再生・書き出しに反映し Undo 可能。ゲーム側の `ChipEngine.Mute` / `Solo` は従来どおり上書きとして有効
- ステレオ出力：`ChipEngine.Render` が 2ch 以上で L/R を出力（センターはモノラルと同じ音量）。`ChipEngine.OutputLevels`、`RenderSongStereo`、`WavWriter.Write16` を追加。WAV 書き出しはステレオに
- 楽器エディタ：楽器一覧とマクロのバーグラフ編集（Volume / Arp / Pitch / Duty、ループ / リリースのレーン）
- Pitch マクロ（`Instrument.pitch`、1/16 半音単位で積算）
- 旧データは読み込み時に自動移行（ミキサーは 0 dB・センター）。ミュート / ソロはウィンドウの一時状態から曲の設定へ移動

## [0.2.0] - 2026-11-24
- エフェクト `Gxx` ノートディレイ、`Qxy` / `Rxy` ノートスライドを追加
- 順序表エントリごとのトランスポーズ（`Song.orderTranspose`）。再生・MIDI 書き出しに反映
- ピアノロール表示（トラッカー・ステップと同じデータの第3ビュー）
- エフェクト列のヘルプをステータスバーに表示
- 内部構成を層ごとに整理（Editor: Services / Composer / UI、Runtime/Audio: シーケンサー・チャンネル・ミキサー・オフラインレンダラー）。`UniDAWWindow` は配置と配線のみに。公開 API の互換は維持（`OfflineRenderer` を追加、`ChipEngine.RenderSong` はそのまま利用可）
- コンポーザーのツールバーを自作部品のトランスポートバーに刷新（大きな再生ボタン、液晶風の位置表示、ドラッグで変える数値欄、表示切替、レベルメーター）。ウィンドウ全体のボタン・入力欄も暗めのテーマに統一
- キー操作を Cubase / Studio One に準拠（Space で再生／停止、テンキーのトランスポート、プリセット切替）。トランスポートバーに先頭へ・サイクルを追加
- ピアノロールで直接編集（ドラッグ移動・長さ変更・範囲選択・ダブルクリック作成／削除・複製・コピー＆ペースト・ツール切替）
- コンポーザーウィンドウの保存状態の形式が変わったため、更新直後に一度だけカーソル位置などが初期化されます

## [0.1.0] - 2026-11-24
- 初回プロトタイプ（4ch チップ音源、ステップ／トラッカー編集、MIDI 入出力）
