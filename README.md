# unity-daw

**日本語** | [English](README.en.md)

[![Tests](https://github.com/m-masaki72/unity-daw/actions/workflows/tests.yml/badge.svg)](https://github.com/m-masaki72/unity-daw/actions/workflows/tests.yml)

Unity エディタ内で動くチップチューン DAW「UniDAW」の開発用 Unity プロジェクトです。

![再生中のデモ（トラッカー → ピアノロール）](Packages/com.morilab.unidaw/Documentation~/images/demo.gif)

![UniDAW のトラッカー表示](Packages/com.morilab.unidaw/Documentation~/images/tracker.png)

| ピアノロール | ステップ | 楽器エディタ |
|---|---|---|
| ![ピアノロール](Packages/com.morilab.unidaw/Documentation~/images/pianoroll.png) | ![ステップ](Packages/com.morilab.unidaw/Documentation~/images/step.png) | ![楽器エディタ](Packages/com.morilab.unidaw/Documentation~/images/instrument.png) |

- NES 風 4ch（Pulse1 / Pulse2 / Triangle / Noise）。トラッカー・ステップ・ピアノロールの 3 表示で同じ曲を編集
- ミキサー・EQ・センド・サイドチェイン・マスタリング、MIDI 入出力、WAV / ステム / FamiTracker テキスト / MP4 動画の書き出し
- Claude による作曲支援（メロディ・曲構成・ミックス・音色・講評）
- 日本語 / 英語 UI、ゲームへの組み込み（UniDAWPlayer）とゲーム内 DAW（UniDAWComposer）

詳しくは：

- ライブラリ本体：[Packages/com.morilab.unidaw](Packages/com.morilab.unidaw/README.md)（UPM パッケージ）
- `Assets/UniDAW/Demo`：File > Create Demo Assets で生成されるデモ（パッケージには含まれません）
