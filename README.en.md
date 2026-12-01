# unity-daw

[日本語](README.md) | **English**

[![Tests](https://github.com/m-masaki72/unity-daw/actions/workflows/tests.yml/badge.svg)](https://github.com/m-masaki72/unity-daw/actions/workflows/tests.yml)

A Unity project for developing "UniDAW", a chiptune DAW that runs inside the Unity Editor.

![Demo playing (tracker → piano roll)](Packages/com.morilab.unidaw/Documentation~/images/demo.gif)

![UniDAW tracker view](Packages/com.morilab.unidaw/Documentation~/images/tracker.png)

| Piano roll | Step | Instrument editor |
|---|---|---|
| ![Piano roll](Packages/com.morilab.unidaw/Documentation~/images/pianoroll.png) | ![Step](Packages/com.morilab.unidaw/Documentation~/images/step.png) | ![Instrument editor](Packages/com.morilab.unidaw/Documentation~/images/instrument.png) |

- NES-style 4 channels (Pulse1 / Pulse2 / Triangle / Noise) plus DPCM, expansion chips (VRC6 / N163) and a Game Boy chip. Edit the same song in three views: tracker, step and piano roll
- Mixer, EQ, sends, sidechain and mastering; MIDI in/out; export to WAV / stems / FamiTracker text / NSF / MP4 video
- Composition assistance with Claude (melody, structure, mix, instruments, review)
- Japanese / English UI; embedding in games (UniDAWPlayer) and an in-game DAW (UniDAWComposer)

More:

- The library itself: [Packages/com.morilab.unidaw](Packages/com.morilab.unidaw/README.en.md) (UPM package)
- Demo songs: the package's UPM sample (`Samples~/Demo`). Import them with Import Demo Songs in the ≡ menu or Demo Songs… on the start screen
- Future directions: [docs/vision.md](docs/vision.md) (Japanese)
