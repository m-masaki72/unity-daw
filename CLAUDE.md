# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 概要
Unity エディタ内で動くチップチューン DAW（NES 風 4ch：Pulse1 / Pulse2 / Triangle / Noise に DPCM・VRC6 / N163、Game Boy の音源）。
トラッカー・ピアノロールの 2 表示が同じ `Song` データを編集する（どの機能もトラッカーとピアノロールの両方で使える前提で作る。ステップ表示は 0.115.0 で撤去）。

- 本体は UPM パッケージ `Packages/com.morilab.unidaw`（埋め込みパッケージ）。ルートの Unity プロジェクトは開発用
- Unity 6000.6.7f1、UI は UI Toolkit
- 名前空間：`UniDAW`（Runtime）、`UniDAW.Composer`（作曲画面。Editor 限定でない asmdef）、`UniDAW.Editor`、`UniDAW.Midi`
- `Assets/UniDAW/` 以下は生成物・作業用の曲で、パッケージには含まれない

## テスト
EditMode テストのみ（`Packages/com.morilab.unidaw/Tests/Editor`、asmdef `UniDAW.Tests`）。

```sh
"/c/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Unity.exe" -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults results.xml -logFile test.log
```

- 単体実行は `-testFilter "UniDAW.Tests.MixerTests.Automation_EqFxOverridesMixerUntilStop"` を追加
- コンパイルエラーは `grep "error CS" test.log`、結果は results.xml の `<test-run ... passed= failed=>`
- エディタを GUI で開いている間はプロジェクトがロックされ、batchmode は失敗する
- テストではUndo グループが結合されるため、Undo 回数のアサーションは不安定
- CI：`.github/workflows/tests.yml`（game-ci で EditMode テスト。シークレット `UNITY_LICENSE` / `UNITY_EMAIL` / `UNITY_PASSWORD` が無ければ飛ばす）
- バッチ用エントリ：`UniDAW.Editor.UniDAWCli`（`-executeMethod`。RenderMidi / Stats など）

## コードの層構成
依存は上から下への一方向のみ（詳細はパッケージ README「コードの層構成」）。

| 層 | フォルダ | 役割 |
|---|---|---|
| Model | `Runtime/Model` | Song / Pattern / Cell / Instrument / ChannelMix、記法（`Notation`・`FxText`） |
| Audio | `Runtime/Audio` | `ChipEngine`（シーケンサー）・`ChipChannel`・`ChipMixer`・`ChipEq`・`OfflineRenderer`・WAV |
| Midi | `Runtime/Midi` | SMF 読み書き、Song ⇔ MIDI 変換、MIDI 入力（WinMM） |
| Theory | `Runtime/Theory` | スケール・コード・伴奏・メロディ生成（Assist 用） |
| Unity | `Runtime/Unity` | `UniDAWPlayer` / `UniDAWVisualizer`（ゲーム組み込み用コンポーネント） |
| Composer Services | `Composer/Services` | Claude クライアント・楽器プリセット・MIDI 入力の橋渡し |
| Composer | `Composer/Core` | 作曲画面の状態と編集操作。UIElements 非依存。ホスト機能は `Composer/Core/Platform/` の `IDawPlatform` / `ISongFiles` 越し |
| UI | `Composer/UI` | パネル、`Views/`、`Controls/`、`UniDAW.uss` |
| Runtime Host | `Composer/Runtime` | `UniDAWComposer`（ゲーム内 DAW）・`RuntimeDawPlatform` / `RuntimeSongFiles` |
| Editor Services | `Editor/Services` | アセット入出力・MIDI インポーター・CLI・プレビュー音声 |
| Editor Host | `Editor/UI` | `UniDAWWindow`（配置と配線のみ）、`Host/`（`IDawPlatform` / `ISongFiles` のエディタ実装） |

- Model / Audio / Midi は UnityEngine の実行時 API を使わない（オーディオスレッド・テスト・CLI から使うため）
- `UniDAW.Composer` では UnityEditor を使わない（プレイヤーにも入る）。確認は `-executeMethod UniDAW.Editor.UniDAWCli.CompilePlayer`
- 編集操作は Composer に足し、UI からは呼ぶだけ。Undo と読み取り専用チェックは `ComposerSession.ModifySong` が一括で行う
- 新しい表示は `IPatternView` を実装して（`Kind` で自分の `PatternViewKind` を返す）`ComposerRoot.BuildCenter` に並べ、`PatternViewKind` に値を**追記**する
- トラッカーエフェクトは `Cell` の `Fx`（`FxType`）。ミキサー系エフェクト（`Lxx` `Mxx` `Hxx` `Dxx`）は `Fx.TryGetMix` → `ChipMixer` のオートメーションで再生中だけ上書きし、停止でミキサー値に戻る
- UI の文言は日本語 / 英語の 2 言語。表示する文字列は必ず `Loc.T("日本語", "English")` で書く（`Runtime/Model/Loc.cs`。設定は `UiLanguagePref`、切替は `ComposerSession.SetLanguage` で UI を作り直す）。キー名・メニューの英語固定項目はそのままでよい
- 再生開始位置は「順序表のエントリ＋パターン＋行」（`ComposerState.startOrder` / `startPattern` / `startRow`）。印の表示は `ShownStartRow`。順序表を編集する操作を足したら `State.OnOrderInserted` / `OnOrderRemoved` / `OnOrderMoved` / `OnOrderPatternChanged` を呼び、印をエントリに付いて行かせる
- 動画書き出し（`Editor/UI/Host/VideoRecorder.cs`）は内部 API `GUIView.GrabPixels` をリフレクションで使う。Unity 更新で壊れたらまずここを疑う（無ければ遅い `ReadScreenPixel` に落ちる）
- Claude 提案（右ゾーンの Assist タブ）：`ClaudeAssist` が対象（`AiTarget`：パート〔新規・バリエーション〕/ セクション・構成アレンジ・講評 / 音色 / ミックス）ごとにシステムプロンプトと JSON スキーマ（`ClaudePrompt` / `ClaudeStructure` / `ClaudeMix`）を選び、`ClaudeClient`（API キー）か `ClaudeCodeClient`（`claude -p`）で送る。返答は `ClaudeReply` で解析し、3 案を「原曲・1・2・3」のボタン（Ctrl+Alt+←→）で切り替え、`Confirm` で確定する

## リリース作業
機能ごとに以下を揃えてコミットする。

- `Packages/com.morilab.unidaw/CHANGELOG.md` の先頭に `## [x.y.0] - YYYY-MM-DD`
- `package.json` の version を上げる
- パッケージ README（機能説明・キー操作）を更新。英語版 `README.en.md` も同じ内容に揃える

README のスクリーンショットと GIF（demo.gif）は `Packages/com.morilab.unidaw/Documentation~/images/`（`~` 付きなので Unity は取り込まない。ルート README からも参照）。撮り直すときは `Assets/_Smoke/Editor` に一時スクリプトを置き、デモ曲 IronFortress（`Samples~/Demo`）を `UniDAWWindow.OpenWith` で開いて再生しながら `GrabPixels` で撮り（GIF はフレームをディスクに置かず ffmpeg の標準入力へ rawvideo で流す）、`-executeMethod` で GUI 起動して終わったら消す。

`ProjectSettings/PackageManagerSettings.asset` と一時的な検証用フォルダ（`Assets/_Smoke` など）はコミットしない。
