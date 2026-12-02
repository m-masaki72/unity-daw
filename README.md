# unity-daw

**日本語** | [English](README.en.md)

[![Tests](https://github.com/m-masaki72/unity-daw/actions/workflows/tests.yml/badge.svg)](https://github.com/m-masaki72/unity-daw/actions/workflows/tests.yml)

Unity エディタ内で動くチップチューン DAW「UniDAW」の開発用 Unity プロジェクトです。

![再生中のデモ（トラッカー → ピアノロール）](Packages/com.morilab.unidaw/Documentation~/images/demo.gif)

![UniDAW のトラッカー表示](Packages/com.morilab.unidaw/Documentation~/images/tracker.png)

| ピアノロール | ステップ | 楽器エディタ |
|---|---|---|
| ![ピアノロール](Packages/com.morilab.unidaw/Documentation~/images/pianoroll.png) | ![ステップ](Packages/com.morilab.unidaw/Documentation~/images/step.png) | ![楽器エディタ](Packages/com.morilab.unidaw/Documentation~/images/instrument.png) |

- NES 風 4ch（Pulse1 / Pulse2 / Triangle / Noise）に DPCM・拡張音源（VRC6 / N163）、Game Boy の音源。トラッカー・ステップ・ピアノロールの 3 表示で同じ曲を編集
- ミキサー・EQ・センド・サイドチェイン・マスタリング、MIDI 入出力、WAV / ステム / FamiTracker テキスト / NSF / MP4 動画の書き出し
- Claude による作曲支援（メロディ・セクション・構成アレンジ・ミックス・音色・講評）
- 日本語 / 英語 UI、ゲームへの組み込み（UniDAWPlayer）とゲーム内 DAW（UniDAWComposer）

詳しくは：

- ライブラリ本体：[Packages/com.morilab.unidaw](Packages/com.morilab.unidaw/README.md)（UPM パッケージ）
- デモ曲：パッケージの UPM サンプル（`Samples~/Demo`）。≡ メニューの Import Demo Songs か開始画面の Demo Songs… で取り込めます
- 今後の方向性：[docs/vision.md](docs/vision.md)
