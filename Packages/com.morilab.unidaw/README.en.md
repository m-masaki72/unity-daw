# UniDAW — a chiptune DAW inside the Unity Editor (prototype)

[日本語](README.md) | **English**

![Demo playing (tracker → piano roll)](Documentation~/images/demo.gif)

![Tracker view (playing)](Documentation~/images/tracker.png)

| Piano roll | Step | Instrument editor |
|---|---|---|
| ![Piano roll](Documentation~/images/pianoroll.png) | ![Step](Documentation~/images/step.png) | ![Instrument editor](Documentation~/images/instrument.png) |

Screenshots and the GIF show the demo song IronFortress (Samples~/Demo).

## Installation
In the Package Manager, choose "Add package from git URL" and enter:
`<repository URL>.git?path=Packages/com.morilab.unidaw`

UniDAW is a DAW for making music with Unity as the editor. It combines the strengths of a step sequencer and a tracker, and songs are assets that scenes and visuals can reference directly.

Assemblies: `UniDAW.Runtime` (model, synth, MIDI, playback components) / `UniDAW.Composer` (state, commands and UI of the composer screen; not editor-only, it also ships in players) / `UniDAW.Editor` (editor window, asset import/export, MIDI importer)

## Overview
- 4 channels: Pulse1 / Pulse2 / Triangle / Noise (NES style). "DPCM" in the Song section adds a fifth sample channel
- Open the editor with **Window > UniDAW > Composer**
  - Transport bar at the top: START (to the start) / STOP / PLAY / REC / CYCLE (loop the pattern), CLICK (metronome) / PRE (count-in), position, BPM and key (click BPM to type it in place, Enter applies / Esc cancels, wheel ±1, Shift ±10, Ctrl ±0.1; click KEY to open the Song section of the right panel), a level meter per channel
  - Editor header: view switch (Tracker / Step / Piano), per-view tools (the piano roll's channel switch — buttons with waveform icons that take the channel's color when selected — and tools), OCT / STEP (drag or wheel to change, double-click to type), FOLLOW (follow playback; lit yellow when on, the tracker scrolls down and the piano roll pages across with the play position), and the pattern being edited (◀▶, name, LEN, + (new) / duplicate)
  - Song section of the right panel: Title and Artist, BPM / Rows/Beat / Speed, key and scale. The artist goes into the NSF and FamiTracker AUTHOR and the video credit
  - "FC hardware" (per song): rounds pitch to the real 11-bit period register and volume to 4 bits, and plays through the real nonlinear DAC. Triangle has no volume (on or off), pulse above ~12 kHz is silent, and low notes stop at the register limit (pulse ~55 Hz, triangle ~27 Hz). The VRC6 expansion is also rounded to its 12-bit period register, with lower limits of ~27 Hz (A0) for pulse and ~33 Hz (C1) for sawtooth. Cross-channel DAC interaction is left out because it conflicts with the mixer's per-channel processing. While it is on, notes outside the hardware range (too low or too high) and in-between triangle volumes (1-E) are marked in orange (text in the tracker, an outline in the piano roll), and the tooltip says why
  - "DPCM" (per song): adds the FC 1-bit delta sample channel. Note numbers `S00`-`S3F` pick the sample, and it starts with built-in drums (Kick / Snare / Tom / Clap). The list in the Song section edits each sample's name, playback rate (0-15, 15 = 33.1 kHz) and loop; click the number to preview and × to delete (notes on later samples shift down by one). "+ Import WAV" mixes a WAV (PCM 8/16/24/32-bit or float) to mono, normalizes the peak and converts it to DPCM (up to 4081 bytes per sample). In the tracker the piano key position is the sample number, and the piano roll shows sample names on its rows. NSF export places the samples in the 16 KB at $C000- and plays them through $4010-$4013 as on the hardware (samples that do not fit are left out). FamiTracker text round-trips them through DPCMDEF and the key assignments (KEYDPCM)
  - "Chip" (per song): picks the sound chip, Famicom or Game Boy. Game Boy is Pulse1 / Pulse2 / Wave (4-bit, 32-step wave RAM) / Noise, and tracks are kept when switching. Each instrument's wave is drawn in the "Wave" section of the instrument editor (drag, presets, or 32 hex digits as text). On GB, "FC hardware" and "DPCM" are hidden, and NSF export leaves out the Wave channel
  - Expansion chip (next to "Chip" on Famicom): VRC6 = 2 pulse (duty 0-7 = 1/16-8/16) + saw; N163 = 1-8 wave RAM channels (count in the menu next to it, waves in the instrument editor's Wave section). The channels come after the 2A03 (and DPCM) and can be written in both the tracker and the piano roll
  - Adding instruments: the + button in the instrument editor and inspector offers Blank instrument, Duplicate the selected instrument and Templates (built-in presets and saved instruments by category); the new instrument becomes the input instrument and is auditioned. Right-click selected notes in the piano roll or a tracker cell and choose "New instrument from this note" to copy the instrument those notes play and move just those notes to the copy (this note only; one undo step), ready to tune in the instrument editor
  - Easy tuning in the instrument editor (toggle with "Knobs"): volume (ATK attack, PEAK, DEC decay, SUS sustain, REL release), vibrato (DEPTH, SPEED period, DELAY) and DUTY (fixed value, Auto = empty). Turning a knob rebuilds only that group's macro (undoable; the knobs read approximate values from the current macros). "⟳ Loop" solos the instrument and loops a pattern that uses it, so you can tweak while listening (changes are heard from the next note; press again to stop and clear the solo)
  - Instrument list in the instrument editor: each instrument shows how many notes it plays in the song (×n; unused ones are faded) plus S (solo) and M (mute). Click the count to jump to the next place it is used (and highlight it); right-click for jump, highlight, audition, solo, mute and tidy unused. The trash button (Tidy unused) removes instruments no cell uses and renumbers the rest (undoable). Instrument solo / mute only affects playback; it is not saved in the song and does not affect exports
  - Instrument strip (below the header): the instruments this pattern uses on the cursor's channel, with colour dot, number, name and note count. The one sounding at the cursor has a yellow outline (on empty rows, the instrument for the next note). Click to highlight only that instrument's notes (the piano roll darkens other instruments and the tracker fades other rows, across all channels; click again or "Clear highlight" to undo), double-click to open it in the lower zone's instrument editor. Hovering the tracker's instrument column shows the instrument's name
  - Three views of the same data: tracker / step / piano roll (switch with Tracker / Step / Piano in the editor header). In the piano roll, double-click places or erases notes (with the length last created or resized). With the pencil tool, click places a note — even on an existing note it redraws from where you pressed (the earlier note is cut there) — and right-click or Alt+click erases (drag to keep erasing), right-click opens a menu and clicking a key auditions it. Ctrl+wheel zooms horizontally and Alt+wheel vertically, as do the − / + buttons at the end of each scrollbar (the keyboard stays pinned on the left). In the step view, dragging places or erases every step you sweep
  - Parameter locks (per-step volume, effects, probability and A:B conditions)
  - Per-channel track length (polymeter)
  - Tracker effects: `0xy` arpeggio / `1xx` `2xx` slide / `3xx` portamento / `4xy` vibrato / `Axy` volume slide / `Vxx` duty / `Fxx` speed or BPM / `Sxx` note cut / `Gxx` note delay / `Qxy` `Rxy` note slide (speed x, y semitones) / `Lxx` `Mxx` `Hxx` EQ low, mid, high (00-18 → -12 to +12 dB) / `Ixy` `Jxy` sweep (pulse only; the pitch keeps rising or falling and the note stops when it leaves the range; x = speed 0 fastest to 7, y = shift 1 steep to 7). Put the cursor on an effect column to see its description in the status bar
  - Order transpose (`Tr −` `Tr +` `+12`): reuse a pattern transposed (noise is not affected)
  - Channel roles: pick melody / sub / backing / bass / rhythm per channel from the tracker, step and piano roll headers or the mixer strip (Auto picks it from the channel type and is shown dimmed). Backing generation writes to the channels with those roles, and Claude suggestions follow them too
  - Instrument waveform: pick the waveform an instrument plays (pulse / VRC6 pulse / triangle / sawtooth / wavetable) in the instrument editor header. The default, Follow track, keeps the channel's own voice. It applies only to pitched channels and is ignored on noise / DPCM
  - Instrument colours: by default the colour follows the waveform (pulse blue, sawtooth orange, triangle green, noise gray, wavetable purple) and can be changed in the instrument editor header. The piano roll, tracker, step view and instrument list share it. In hardware-accurate mode the waveform pick only affects wavetable channels; songs that use it in free mode cannot be exported to NSF / FamiTracker. MIDI reads and writes it as Program Change
  - Editing instrument places: Shift+[ ] steps the instrument from the cursor to the next change point (the selection in the piano roll) and previews it; Shift+1 (!) toggles "this note only" / change point. The piano roll's right-click menu has "Instrument over range" and "This note only". In the right instrument panel, "Here" shows the instrument at the cursor and picking one puts a change point there (the instrument being edited also follows the cursor); "Replace…" swaps an instrument everywhere, and "Make unique" detaches a shared pattern. The tracker instrument column shows change points as `03`, this-note-only as `03!`, and the inherited instrument faintly
  - Instrument lane: set the lane under the piano roll to "Inst" to see place instruments as colour bands and change points as ▸ with the instrument name. Click to pick an instrument, drag to paint a range, drag a ▸ to move it, right-click to remove it. A change point in the middle of a note is dotted (it takes effect from the next note). Change points that repeat the previous instrument are shown faint, and "Tidy" in the instrument panel removes them all
  - Instruments belong to places: a number in the tracker's instrument column is a **change point** from that row on, and notes carry no instrument; they play with the instrument of where they sit (deleting or moving a note keeps the change point, and notes moved in the piano roll or written by AI take the instrument of their new place). A change point in the middle of a note applies from the next note. Every pattern starts with an instrument (if an edit removes it, the previous instrument is filled in). Only noise (drums) keeps an instrument per note. FamiTracker / MIDI import duplicates patterns that are played with different carried instruments so they sound the same
  - Lower zone (F3 / Ctrl+Alt+E to toggle, drag the border to resize)
  - The left zone (pattern list, Ctrl+Alt+L) and right zone (Ctrl+Alt+R) can also be resized by dragging their borders and closed by double-clicking. The panel icons (left / arrange / lower / right) at the right end of the toolbar toggle them too
  - The right zone always shows a summary of the cursor position (channel, row, note, instrument) at the top, and below it tabs for **Inspector** (cell, instrument, Song settings) / **Assist** (ask Claude, bar comments) / **Tools** (scale fix, backing, melody)
  - The status bar shows the result of the last action on the left (fades after a few seconds) and what can be done at the cursor on the right; while Claude is thinking, "Claude is thinking..." and the elapsed seconds appear at the right end. F1 or the ? at the right end of the toolbar overlays the key command list (Esc closes it). The section for the current view comes first, framed, and a search box filters it (space-separated terms are ANDed)
  - With no Song open, the center shows a start screen (New Song / Open… / Import MIDI… / Demo Songs… and the Songs in the project). It never opens a demo song on its own
  - An arrange band above the editing area (Ctrl+Alt+A to toggle, drag the border to resize; blocks stretch to its height)
  - The left zone is the pattern list: number, name, rows and how often each is used in the song (unused ones are dimmed). Click to edit, double-click to open the start of that place in the song in the editor (the selected entry first; the cursor and playback start move there; nothing plays), drag onto the arrange band to place it there, + (new) / duplicate / → Song (place after the selected entry). Right-click to rename, set the length (1, 2, 4, 8, 16 bars, ...; up to 1024 rows), duplicate, delete (also removes its entries from the song and renumbers later patterns; the last one cannot be deleted), delete all unused patterns, move up / down, or go to where it is used (selects its entry in the song). Drag within the list to reorder (the song keeps pointing at the same patterns). After clicking an item the list takes keys: Up/Down select, Alt+Up/Down reorder, Delete deletes, F2 renames, Enter / Esc return to editing (other keys work as usual)
  - When the window is narrow, panels fold automatically — right → left, then the lower zone — to keep room for the editing area (700px wide for the tracker, 360px for the others, 160px tall)
    - **Mixer**: rack-style channel strips. The header (in the same channel colour as the piano roll) holds the name and M / S (Ctrl+click for exclusive solo); small racks on the left hold knobs for "EQ (LO / MID / HI)", "SEND (DLY / REV)" and "DUCK", with pan, the volume fader (-∞ to +6 dB) and a meter on the right. "Show: EQ / SEND / DUCK" on the left folds away racks you don't need (along with the Delay / Reverb / Sidechain cards in Send FX). Drag a knob up/down (Shift for fine) or use the wheel, double-click / Ctrl+click for its default, and click the number to type a value (pan takes L32 / C / R64; the volume's dB readout can be typed too). Values moved from their default are shown bright. Settings are saved in the song and used for playback and WAV export (one drag = one Undo). Master has Clear M/S and Reset
    - **Master**: the master chain (EQ → width → compressor → gain → limiter), song analysis (loudness, peak, bands, per-channel levels, hints) and automatic adjustment to a target loudness. See "Mastering"
    - **Instrument editor**: the instrument list (click to assign to the cursor's channel, double-click to audition) and bar-graph editing of the Volume / Arp / Pitch / Duty macros (drag to draw, the empty column on the right extends, the lower lane sets loop / release, right-click for a menu). Text editing also works (`|` loop, `/` release). Songs with a wave RAM channel (GB Wave) also show a 32-step wave (0-15) below
    - **Presets**: "Presets" above the instrument list shows the built-in ones (22 in Lead / Bass / Chord / Pad / Drum / FX) and saved ones. Click to audition without adding to the song (played on a fitting voice: square for leads, Noise for drums); double-click or the folder icon (load) replaces the selected instrument, + adds it as a new instrument. The save icon on the "Song" side saves the current instrument (stored in Unity's settings folder, so it works across projects)
    - The Pitch macro is in 1/16 semitones and accumulates every tick (pitch envelopes, kicks, etc.)
  - WAV export is stereo (with pan)
- MIDI
  - A `.mid` placed in Assets is imported automatically as a read-only Song (the assignment mode etc. can be changed in the Inspector)
  - File > Import MIDI (Auto / By Track / Split By Pitch), Export MIDI / WAV
  - File > Import FamiTracker Text (.txt): converts FamiTracker / 0CC "Export text" into a Song (UTF-8 / Shift_JIS). Reads the five 2A03 channels (DPCM samples are looked up through the instrument's key assignments) and the VRC6 or N163 expansion (VRC6 if both; other expansion chips are ignored), the first song, the instrument macros (volume, arpeggio, pitch, duty; fixed arpeggios are dropped) and N163 waves. Each channel's patterns are merged into one pattern per order row, and effects with the same meaning (0 1 2 3 4 A V S G Q R, plus sweeps H / I as UniDAW I / J) are carried over. To sound the same, the volume and 0 / 1 / 2 / 3 / 4 / A / V that FamiTracker carries over on a channel are written onto note rows, Fxx becomes the equivalent BPM (Fxx ≥ 20), and Bxx / Cxx / Dxx become pattern lengths. Triangle is lowered by an octave, `---` cuts immediately, and `===` is a note-off only for instruments with a release point. Tempo becomes tempo × 24 ÷ speed (rows per minute) expressed as BPM × rows per beat
  - File > Export FamiTracker Text (.txt): the reverse — writes a .txt that FamiTracker / 0CC "Import text" can read (go from there to hardware / NSF). Writes the instrument macros, the order (transposes baked into the note names) and cells, including the DPCM, VRC6 and N163 channels in FamiTracker's column order (instruments used on expansion channels get INSTVRC6 / INSTN163 copies, and DPCM adds the samples and an instrument with the key assignments; Game Boy songs are approximated on the 2A03 columns), and adds cancellations for the volume and 0 / 1 / 2 / 3 / 4 / A / V that UniDAW resets on each note. BPM and speed become tempo / speed as Fxx in the DPCM column, and short patterns end with D00. Mixer effects (L M H D), probabilities and conditional triggers can't be written and are dropped (counted in the Console)
  - File > Export NSF (.nsf): writes an NSF that plays on hardware, NSF players and emulators. The engine is stepped 1/60 s at a time to record the 2A03 register values (plus VRC6 when that is the expansion chip), and a small 6502 driver streams them (4 KB bank switching, up to about 1 MB). Pitch and volume use the same rounding as "FC hardware", so it sounds like that mode. It loops to the top at the end. Only mixer volume, mute and solo are kept (no pan, EQ, sends or master), and effect motion is quantized to 1/60 s. N163 and GB Wave are not included
  - File > Export Video (MP4) (editor only): records the composer playing the song to an MP4 (H.264 30 fps + AAC 48 kHz), for sharing on social media. "Window Size" is the window as it looks (scaled down to 1920 on the long side); "Vertical 9:16 (Shorts)" is 1080×1920, with the window at full width and bands above and below. "Title and Credit" (on by default) puts the song title in the top band and "♪ artist · Made with UniDAW" in the bottom band (landscape videos get bands added). With "Only Start Marker to Selected Entry" on, only the entries from the start marker's entry to the entry selected in the order list are recorded. Either way, the sound is an offline render of the song, so sound and length are exact even if recording stutters. It stops automatically at the end of the song; stopping early exports up to that point
  - MIDI input (Windows / WinMM): pick a device from MIDI In on the toolbar. With ● Rec on, it does step input while stopped and real-time recording while playing
- Visuals: `UniDAWPlayer` (AudioSource) + `UniDAWVisualizer`, `onNote` UnityEvent

## Code layers
Dependencies only go from top to bottom. `Runtime/`, `Composer/` and `Editor/` are each an asmdef (`UniDAW.Runtime`, `UniDAW.Composer`, `UniDAW.Editor`), and the folders inside them are the layer boundaries. `UniDAW.Composer` can't use UnityEditor (it is also compiled for players), so editor features live in `Editor/UI/Host/` as implementations of `IDawPlatform` / `ISongFiles`, and the in-game implementations live in `Composer/Runtime/`.

| Layer | Folder | Role | May depend on |
|---|---|---|---|
| Model | `Runtime/Model` | Song / Pattern / Cell / Instrument / ChannelMix, notation (`Notation`: NoteText, FxText) | UnityEngine (ScriptableObject only) |
| Audio | `Runtime/Audio` | `ChipEngine` (sequencer), `ChipChannel` (voices), `ChipMixer`, `TriggerConditions`, `OfflineRenderer`, WAV | Model (no UnityEngine) |
| Midi | `Runtime/Midi` | SMF read/write, Song conversion, MIDI input (`UniDAW.Midi`) | Model |
| Theory | `Runtime/Theory` | Scales, chords, accompaniment and melody generation (for the Tools tab) | Model |
| Unity | `Runtime/Unity` | `UniDAWPlayer` / `UniDAWVisualizer` (scene components) | Model, Audio |
| Composer Services | `Composer/Services` | Sending to Claude (`ClaudeClient`, `ClaudeCodeClient`), instrument presets, MIDI input bridge | All of Runtime, `Platform/` |
| Composer | `Composer/Core` | Composer state and commands, independent of UIElements (`ComposerState`, `ComposerSession`, `Transport`, `CellCommands`, `ComposerKeymap`, `MidiRecorder`). Host-dependent features go through `IDawPlatform` (clock, per-frame tick, settings, Undo, menus, audio output) and `ISongFiles` (song files) in `Platform/` | Composer Services |
| UI | `Composer/UI` | `ComposerRoot` (root element of the whole screen; hosted in the editor window and in an in-game UIDocument), panels, `Views/` (tracker, step, piano roll), `Controls/` (custom widgets: `IconButton`, `NumberBox`, `SegmentedControl`, `LevelMeter`, etc.; no dependency on Composer), `UniDAW.uss` | Composer (through `ComposerContext`) |
| Editor Services | `Editor/Services` | Asset import/export, importers, CLI, preview audio (`UniDAWPreview`) | Runtime, Composer |
| Runtime Host | `Composer/Runtime` | `UniDAWComposer` (in-game DAW MonoBehaviour), `RuntimeDawPlatform`, `RuntimeSongFiles`: in-game implementations of `IDawPlatform` / `ISongFiles` | Composer, UI |
| Editor Host | `Editor/UI` | `UniDAWWindow` (hosts `ComposerRoot` in an EditorWindow and only wires styles, shortcuts and drag & drop), `UniDAWShortcuts`, `Host/` (`EditorDawPlatform`, `SongFileCommands`: editor implementations of `IDawPlatform` / `ISongFiles`) | Everything |

- Add new editing commands to Composer and only call them from the UI (`ComposerSession` handles Undo and read-only checks in one place)
- A new view implements `IPatternView` (returning its own `PatternViewKind` from `Kind`), is added in `ComposerRoot.BuildCenter`, and **appends** a value to `PatternViewKind`
- Hosts are per screen: use `ComposerSession.Platform` (Undo, dirty, read-only, clock, menus, audio), and use `DawPlatform.Current` only for global settings such as key bindings and the API key. `ComposerSession.SongModified` fires when the song changes (subscribe to it for auto-save etc.)
- Shared UI helpers live in `ComposerContext` (`ShowChoiceMenu`: pick-one menu, `Title` / `Caption` / `StyledLabel`: headings). Do not re-create them per panel
- Song files are read and written by `SongIO` (Runtime); the import / export / duplicate flows are in `SongFilesBase`. A new host only implements how files are picked and where they go (`PickImportFile` / `Store` / `PickExportPath` / `PickExportFolder`). Hosts that need snapshot Undo use `SnapshotUndo`
- Only one screen receives MIDI input (the one where the cursor last moved; `ComposerSession.ClaimMidiInput`)
- Audio / Midi / Model don't use UnityEngine runtime APIs (they run on the audio thread, in tests and from the CLI)

## Key commands (Cubase / Studio One style)
Switch presets with ≡ menu → Key Commands (they differ in piano roll tools, duplicate and nudge).

Switch the UI language (日本語 / English) with ≡ menu → Language. The first run follows the OS language and starts in English unless it is Japanese (requests and system prompts sent to Claude work in any language).

### Transport (everywhere)
| Key | Action |
|---|---|
| Space | Toggle play / stop (works wherever the focus is in the window; text fields keep typing) |
| Enter (keypad too) | Play (from the playback start) |
| Shift+Space | Set the playback start to the cursor row and play |
| Num 0 / Esc | Stop |
| Num . | Go to the top (also moves the playback start to the top) |
| Num / | Toggle cycle (loop): on plays the pattern, off plays the song |
| Num * | Toggle recording |
| Num - / Num + | Previous / next order entry |
| F1 | Key command list (searchable, current view first; Esc closes) |
| F3 | Toggle the mixer |
| Alt+C | Toggle the metronome |
| Ctrl+Alt+E | Toggle the lower zone (mixer / instrument editor / master) |
| Ctrl+Alt+A | Toggle the arrange band |
| Ctrl+Alt+L / Ctrl+Alt+R | Toggle the left zone (pattern list) / right zone (Inspector / Assist / Tools) |

> **Playback start**: set it by clicking / dragging the ruler above the piano roll, clicking a row number in the tracker, or clicking the ruler of the arrange band (that row of that entry; also the block's right-click "Set the playback start here (top)"). It shows as a green triangle, a green row number, and a green line in the arrange band. The start is remembered as "arrangement (order entry) + row". Song playback starts at that row of that entry, and it doesn't change when follow moves the view to another entry. Cycle playback starts from that row if the shown pattern has the start. The marker only shows while its entry is shown (even when the same pattern appears many times). Selecting an entry in the arrange band moves the start to its top. The marker sticks to its entry: inserting, duplicating and moving order entries carry it along, and replacing the entry's pattern keeps it on that entry. Removing its entry moves it to the top of the entry that slides in. Each order entry has its own ID, so the marker stays on the same entry across Undo / Redo (only if the entry itself is gone does it move to the nearest entry with the same pattern). Setting it during playback jumps there, so you can fix the middle of a pattern while listening. Hovering the ruler shows a faint green line where it would go (separate from the blue AI range lane).
>
> Playback, keypad keys, F1 / F3, Alt+C and Ctrl+Alt+E / A / L / R are registered in Unity's Shortcut Manager; rebind them under "UniDAW" in Edit > Shortcuts (Enter can't be changed due to a Unity limitation).
>
> Hover over buttons and faders for descriptions. Tracker cells and piano roll notes show their contents (instrument name, effect meaning, etc.).

### Order (all views)
| Key | Action |
|---|---|
| Alt+Insert | Add the current pattern after the selected entry |
| Alt+Delete | Remove the selected entry (the pattern stays) |
| Alt+PageUp / PageDown | Move the selected entry earlier / later |
| Alt+[ / ] | Pattern number of the selected entry ±1 |
| Ctrl+Alt+↑↓ | Transpose the selected entry (Shift for an octave) |
| Ctrl+Alt+←→ | Switch between Claude's candidates (and before the request) |

### Piano roll
| Action | Cubase | Studio One |
|---|---|---|
| Select / pencil / eraser | 1 / 8 / 5 | 1 / 5 / 4 |
| Duplicate | Ctrl+D | D |
| Deselect | — | Ctrl+D |
| Nudge one row | Ctrl+←→ | Alt+←→ |

Common: drag to move (Alt+drag to copy), drag the right edge for length, drag on empty space to box-select, Shift/Ctrl+click to add to the selection,
double-click to create / delete a note, ↑↓ to transpose (Shift for an octave), ←→ to select the previous / next note,
Ctrl+A / C / X / V, Del to delete, right-click for a menu.

The lanes below (Vol / Fx) hold the same values as the tracker's volume and effect columns. Drag to draw, Shift+drag for a straight line (ramp), right-drag or Alt to erase (one drag = one Undo).

**Automation**: the per-row values in the volume and effect columns are the automation (they work on rows without notes too).
In the tracker, write values at both ends and press **Ctrl+I** with the cursor between them (or at the start) to interpolate linearly (fade in / out, tempo changes with `Fxx`, duty changes with `Vxx`, etc.).
It writes to the same columns as Shift+drag in the piano roll lanes, so whichever you use, both can edit it.
For Fx, choose the effect type (V duty, 4 vibrato, etc.) and draw values of that type.

## Key commands (tracker)
| Key | Action |
|---|---|
| Z–M / Q–P | Note input (two-row keyboard), `1` note-off, Del clear |
| Shift+1 (!) / Shift+`[` `]` | Toggle "this note only" / previous / next instrument (preview) |
| 0-9 A-F | Number columns (hex); the Fx column takes `0 1 2 3 4 A V F S G Q R L M H D I J` |
| `[` `]` | Octave; Tab next channel (while playing with AI ideas: before ⇄ idea) |
| Ctrl+↑↓ (+Shift) | Transpose by a semitone (an octave) |
| Shift+arrows / Ctrl+A | Select a range / all (also drag or Shift+click; Esc clears) |
| Ctrl+C / X / V | Copy / cut / paste the range (or the track); Del and Ctrl+↑↓ also act on the range. The clipboard is shared with the piano roll |

## Recording, arrangement and effects
- **Metronome / count-in**: CLICK (Alt+C) on the transport bar clicks on every beat (higher on the bar's first beat).
  With PRE on, recording (REC) counts one bar (4 beats) before playback starts, and MIDI input during it isn't recorded. Clicks are not in WAV exports
- **Arrange band** (above the editing area): lays the order out on a timeline with a miniature of every channel's notes in each block. Click to select, double-click to open that spot in the editor (across = row, down = the channel's lane: the cursor and playback start move there and the tracker / piano roll scroll to it; play with Space or "Play from here" on the right-click menu),
  drag to reorder, right-click to insert, duplicate, delete, make unique (copy the pattern so only this entry changes), switch to the previous / next pattern, transpose, or set the playback start. Ctrl+wheel zooms; click the ruler to set the playback start.
  Ins / duplicate / trash / Unique / ◀ ▶ on the band do the same
- **Send effects**: DLY / REV on each mixer channel send to a tempo-synced delay (1/16 to 1/2, ping-pong, feedback) and
  a reverb (size, damping). Settings are saved in the song and also apply to in-game playback and WAV export. Nothing is processed without sends
- **EQ**: LO (120 Hz shelf) / MID (1 kHz) / HI (6 kHz shelf) per channel, ±12 dB. Bands at 0 dB pass through
- **Sidechain**: pick the trigger source (Noise by default) under Sidechain in Send FX; DUCK on each channel sets the depth and REL the recovery speed.
  Detection runs the trigger's pre-fader signal through a low-pass, so it reacts to kicks more than hi-hats, and it still works with the trigger muted (ghost kick).
  It's a mixer setting, so it sounds the same from the tracker and the piano roll
- **Automation**: effects `Lxx` `Mxx` `Hxx` (EQ, 0C = 0 dB) and `Dxx` (DUCK) move the EQ and ducking during playback.
  The piano roll lanes can draw the same values, and Ctrl+I interpolates. Stopping restores the mixer values

## Mastering (Master tab of the lower zone)
- **Master chain**: after the master volume, EQ (LO 120 Hz / MID 1 kHz / HI 6 kHz, ±12 dB) → WIDTH (0% mono to 200%) → compressor (THR, RATIO, linked L/R) → GAIN → limiter (about 1.5 ms look-ahead, never exceeds CEIL).
  Turning ON off bypasses it for comparison. Settings are saved in the song and apply to previews, WAV export and in-game playback (not to stem export). GR is how much the compressor and limiter are reducing during playback
- **Loudness meter** (while playing): shows M (momentary 0.4 s), S (short-term 3 s), I (integrated since playback started, gated) and PEAK after the master,
  with a graph of the short-term history below (blue = after the master, gray = before, orange = target). Playing again measures again
- **A/B**: listen without the master chain. The level change caused by the chain (difference over the last 8 seconds) is compensated automatically, so you compare tone and dynamics without the louder-sounds-better illusion (not saved in the song)
- **Analysis**: renders the song once and shows integrated loudness (LUFS, EBU R128 gated), sample peak, PLR (peak-to-loudness ratio), max short-term (3 s),
  band balance (low < 200 Hz / high > 4 kHz), stereo correlation and per-channel loudness, with hints such as clipping, distance from target, muddy / harsh highs, near-mono and buried parts.
  It runs in the background, so you can keep editing
- **Match loudness**: sets GAIN to hit the target (-14 streaming / -16 / -11 game BGM / -9 / -23 broadcast) (the master and limiter are turned ON too; Ctrl+Z undoes)
- **3 ideas from AI**: Claude looks at the analysis and makes three chains (same as "Mastering" in Assist; see "Suggestions from Claude")

## Input assistance (Tools tab, works offline)
Used from the **Tools** tab of the right zone. Everything can be undone with Ctrl+Z.
- **Scale**: the song's key (tonic + scale) is set under Song in the Inspector tab. The piano roll darkens rows outside the scale and highlights tonic rows.
  Conform snaps out-of-scale notes in the selection (or the cursor's channel) to the nearest note; Whole Pattern does it for all channels
- **Chords → accompaniment**: spreads a per-pattern chord progression (`C G Am F`, `I V vi IV`, `Dm7 G7 Cmaj7 %`, `C/E`, etc.) evenly and
  generates chords (0xy arpeggio / broken) on the backing channel (or the sub channel), a bass line on the bass channel and drums on the rhythm noise channel (by default Pulse 2, Triangle and Noise). The piano roll colors the chord tones
**Melody**: a simple Markov model learned from phrases in the song (interval movement, rhythm) continues right after the selection (or the cursor row).
  It follows the key and chords and leans toward chord tones on strong beats. "Another" redoes the same range

## Suggestions from Claude (Assist tab, Claude Code or an API key)
Sends words like "make it chorus-like" or "sad and slow" together with the song (key, chords, each channel's notes, the previous pattern) to Claude,
and gets a **melody** (the bars and channel of the AI Edit Range), or ideas for the song structure, sounds and mix.
While Claude is thinking, the right zone shows moving dots, the elapsed seconds and a Cancel button.
The sound chip (Famicom / Game Boy, DPCM, VRC6 / N163) and each channel's type are sent too, so expansion channels can be asked for as well (they are written as extra-colour parts; DPCM cannot be written).
Every request starts with a chiptune craft reference (principles such as rhythm first, rests and open voicing; implied harmony on few channels via the Famichord, fast arpeggios, echo and channel sharing; game-music progressions; motif development; triangle bass; drum priority and grooves; instrument macro recipes; mixing; scene recipes and loop form) and one example pattern packed with these techniques. Over an API key this shared part and the system prompt get a 1-hour prompt cache, so later requests are cheaper and faster (the Console shows the tokens used as `[UniDAW] Claude input …, cache read …`).
The request follows the role of the cursor's channel: a bass channel asks for a **bass** (built around the chord roots, rhythm locked to the kick), a sub channel for a counter-line or harmony, a backing channel for chords or arpeggios, and Noise for **drums** (kick, snare, hi-hat, toms and crash come back as GM drum numbers and are mapped to noise sounds and instruments).
The channel with the cursor is the target, in the tracker and the piano roll alike.
"Ask Claude" in the Assist tab runs top to bottom: **target → what it can do → ask in words → ideas**.
- **Target**: pick an area (Part / Song / Sound / Mix) and a breadcrumb appears below it (e.g. `Pulse 2 · Sub › Pattern "A" › bar 1-2`). Part works on the channel of the AI Edit Range and Sound on the cursor channel; the channel chip picks another one (and moves the cursor and the range; × clears the range). With the mixer, Master or an instrument open in the lower zone, a button such as "Match the open view: Mix" appears and switches to that target when pressed (it never switches on its own)
- **What it can do**: buttons per area (Part: New, Variation, Accompany / Song: Section, Rearrange, Critique / Sound: Design, Tweak, Duty / Mix: Mix, Mastering). The selected one explains what will happen. New writes the range from scratch; Variation writes another version that keeps the feel and movement of the current notes. Accompany keeps the melody in the range, picks chords that fit it and writes the other channels (sub, backing, bass and rhythm roles that are not locked); the 3 ideas differ in their chords, the table shows each progression, and the chosen one also goes into the chord column. Duty keeps the notes in the range and sets a per-note Vxx on a pulse channel (0-3 on 2A03 / Game Boy, 0-7 on VRC6) for expression (notes whose two effect columns are both taken are skipped)
- **Ask in words**: the request box shows an example for each action and may be left empty. "History" puts an earlier action and request back (10 entries, until the window is closed). For part requests, "Later" saves the request text as a bar comment on the first bar of the place
- **Ideas**: three ideas come back and the first is written in. Pick one directly with the coloured buttons "Orig · 1 · 2 · 3" (Ctrl+Alt+←→ also steps through them), and "▶ Preview" plays from the start of the requested range. "Confirm" settles on the current choice and closes the ideas (1-3 keeps that idea; Orig discards them and keeps the song as before the request). The status bar also tells you when a reply arrives. To change something, edit the request box and ask again (sections get one idea, with the buttons "Orig · Option")
- **Diff and changes list**: the differences between the idea and the version before the request show in the tracker, step and piano roll views (added notes green, removed red, changed orange; the piano roll draws removed notes and old positions dotted). Press **Tab** while playing to switch between before and the idea; the diff stays visible while the earlier version plays. The changes list under the ideas offers "Keep" (clear the mark) and "Reject" (put just that item back; rejections survive switching back with Tab) per item, and "Accept All" closes the diff. Mix, master, sound and rearrangement changes are one item each
- **Mix and other diffs**: mixer and master faders and knobs show an orange mark at the value being compared against (the version before the request while the idea plays, the idea while Tab plays the earlier version), and volume shows the difference under the dB. The instrument editor overlays the earlier macro and wave shapes in faint orange, rearrangement ideas mark added arrangement blocks green and show removed ones as struck-through ghosts, and the arrangement view also puts an orange band on top of blocks the idea touched

Locked channels / bars, model, connection and the API key are folded under "Settings". Suggestions are written to the pattern and channel you asked about, so you can move the cursor while waiting for the reply. 

**AI Edit Range**: part requests rewrite only this range (whole bars, one channel, one pattern). Without a range, parts cannot be requested. Make it in the blue lane under the ruler of the piano roll and the arrange view (labeled "AI" at its left), or left of the row numbers in the tracker (the lane shows only while the Assist tab is open): drag on an empty spot to create it, drag an edge to resize it by bars, drag the middle to move it, right-click to clear it. It stays when the cursor moves and glows blue in each view (fainter when it is on another channel). "AI Edit Range from here" in the bar right-click menu sets 1 / 2 / 4 bars, and "Clear AI Edit Range" removes it.
**Rearrange** rebuilds the order from the existing patterns only (reordering, repeats and per-entry transposition). It writes no new notes or patterns, and leaves blank patterns out unless asked.
Compare the ideas and the state before the request with "Orig · 1 · 2 · 3" or Ctrl+Alt+←→. To get a new section, add one at a time with **Section**.
**Mix** looks at what each channel plays and the current mixer, and proposes three settings for volume, pan, EQ, DUCK, delay / reverb sends and the sidechain.
Compare them with "Orig · 1 · 2 · 3" or Ctrl+Alt+←→; mute / solo are left as they are.
**Mastering** (or "3 ideas from AI" in the Master tab) first analyzes the song without the master chain, then sends loudness, peak, bands, correlation, per-channel levels and observations,
and gets three master chains (EQ, width, compressor, limiter). Each returned idea has its gain matched to the target loudness before it is written, so you compare tone without being fooled by level.
**Design** (Sound) proposes three versions of the four macros (volume, arpeggio, duty, pitch) of the instrument used on the cursor's channel, fitted to the tempo and ticks per second (values are clamped, at most 64 steps).
**Critique** looks at the whole song and returns what works, what to fix, and up to four follow-up requests you can send as they are. Pressing one moves to its pattern and channel and sends it (the review itself doesn't change the song).
Suggestions are written straight into the song and can be undone with Ctrl+Z. The model is Opus 5.5 (default, high quality) or Sonnet 5.5 (fast).

### Building one section at a time
Choose **Section**, write the section you want in the request box (e.g. chorus, lifting from the current bridge) and send it.
It adds one new pattern after the entry being edited (or uses the edited pattern if it is a blank placeholder) and writes melody → harmony → bass → drums.
It continues from the previous section's melody and chords, so you can build a song a section at a time: write the verse and then decide what comes next, or add a chorus that follows the current bridge.
Channels that already have notes and locked channels are skipped.

- **Auto** (default): runs to the end on its own. Turn it off to listen to each step and advance with "Next ▶". Each step gets one idea
- "Cancel" keeps everything written so far. Each step's write is one Undo

### Locking
- **Lock**: turn on a channel chip (Pulse1 to Noise) and that channel won't be rewritten (sections skip it too).
  Enter bars (1-based within the pattern, like `1, 3-4`) to keep the notes in those bars, cut notes that would run into them, and have the rest written to connect

### Bar comments and fixing them in one go
- **Right-click a bar**: right-click a tracker row number or cell, or the piano roll ruler, for the bar menu:
  "Lock bar N" (Claude keeps it), "Comment on…", "AI Edit Range from here" (sets 1 / 2 / 4 bars as the range and opens the Assist tab), "Clear AI Edit Range" and "Unlock all bars".
  Locked bars are tinted blue in the tracker and hatched with a ruler mark in the piano roll (the same setting as the bars field under advanced options)
- **Bar comments**: in the "Bar Comments" box on the Assist tab, attach a note ("make this bouncier", "resolve the ending"…) to the cursor's bar and channel.
  Commented bars show a yellow line in the tracker and a yellow strip and flag in the piano roll; hover a cell to read them. ✓ marks one done, ↺ reopens it
- **Have Claude address all**: sends the open comments channel by channel. Bars without comments are locked automatically, and addressed comments are marked done with Claude's note
- **Reviewing the diff**: afterwards the changed notes are listed, with their channel names, in the changes list of the Ask Claude box (the same list and marks as normal suggestions). The tracker and step view show added notes in green and removed ones in red, the piano roll outlines added notes in green and removed ones in red, and the cell tooltip shows "Before Claude's change".
  Accept or reject each note, right-click a bar to accept or reject that bar and channel at once (this also works for normal suggestions), or "Accept All" for the rest; rejecting restores the notes from before the fix (Ctrl+Z undoes). Sending another request while reviewing accepts what is left

### Automatic check and comparing ideas
- **Automatic check and re-ask**: melody, bass, drum and chord replies are checked before they are written (no notes, starts outside the row range, two notes on one row, pitch outside the channel range / drum keys, notes in locked bars, more than 30% out-of-key notes, unreadable chords, an idea identical to an earlier one).
  If anything is found, Claude is asked once to fix it, with its previous answer and the problems attached; if the problems don't go down, the first answer is used. A line "Automatic check: found N, re-asked → M left" appears under the result
- **Per-idea stats**: under the idea buttons, a table shows each idea's note count, in-key share, range, number of note lengths and rest share (drums: kick / snare / hat counts; chords: chord count). Click a row to switch to that idea

- The "Connection" chip chooses the route. **Auto** (default) uses the API if there is an API key, otherwise the local Claude Code
- **Claude Code**: runs the installed `claude` command as `claude -p`. No API key needed; it uses the account logged into Claude Code (subscription etc.).
  It's a one-shot call that loads no tools, settings or MCP, in an empty temporary folder. On Windows, an npm-installed `claude.cmd` is launched directly with the node in the same folder
- **API**: enter the API key with "API key…" in the Assist tab (saved in this PC's EditorPrefs) or set the environment variable `ANTHROPIC_API_KEY`. It is never written to project files
- Only the song's notes, chords, tempo and the request text are sent. Costs are Anthropic API usage for the API, or that account's usage for Claude Code
- Refusals, cut-off replies and network errors are shown in the status, and the song is not changed

## Using it in games (UniDAWPlayer)
- Receive beats, bars and section starts with `onBeat(bar, beatInBar)` / `onBar(bar)` / `onSection(order)` (UnityEvent) and `BeatTriggered` (C# event) (counted as 4/4)
- `QueueSection(order)` / `QueueSection("B")`: move to another section at the next bar. With `atNextBar: false`, at the end of the current pattern. `-1` cancels
- `SetLayer(channel, on)`: add or drop parts (the song's mixer settings stay)
- `PlaySfx(sfx, priority)` / `StopSfx()`: sound effects. Plays a short Song once and borrows the channels that have notes from the BGM for that time (as NES drivers do). The BGM keeps running underneath, and the channels return to it when the effect ends. A sound effect on the same channel replaces the current one if its priority is the same or higher, otherwise it doesn't play. Effects on different channels play together. They also play with the BGM stopped and on channels dropped with `SetLayer`
> **WebGL**: browsers can't use `OnAudioFilterRead`, so `UniDAWPlayer` automatically switches to sending audio to Web Audio from the main thread (`Runtime/Unity/Plugins/WebGL/UniDAWWebAudio.jslib`; `UsesMainThreadAudio` is true). It buffers 0.1 to 0.5 seconds ahead, so it lags a little more than other platforms (more when heavy frames continue). Because of browser autoplay rules, there is no sound and the song doesn't advance until the first click, key press or touch.

> Sound effects are made in the DAW like any song (a short one-pattern Song; instruments and effects sound the same as in songs). They play through the same `UniDAWPlayer` as the BGM, so they go through the borrowed channels' mixer (volume, pan, EQ).

- If the audio device changes during playback, position, mutes, metronome etc. carry over. If audio processing throws, that block is silenced and the error is logged to the Console once

```csharp
player.onBar.AddListener(bar => Debug.Log($"bar {bar}"));
player.QueueSection("Boss");   // entering a battle: go to the Boss section from the next bar
player.SetLayer(3, false);     // drop the noise channel
player.PlaySfx(jumpSfx);       // jump sound (a Song written only on Pulse 2 borrows Pulse 2)
player.PlaySfx(hitSfx, 10);    // raise the hit sound's priority so other effects don't cut it
```

## In-game DAW (UniDAWComposer)
The same composer screen as the editor can appear inside a game. Place it with GameObject > UniDAW > Composer (In-Game) and enter Play to open it (`UIDocument`, `AudioSource` and `UniDAWPlayer` are added).

- Songs live in `persistentDataPath/UniDAW/Songs/*.json` and are auto-saved one second after a change. On start it opens the last song (`openLastSong`; set `startSong` to open a copy of that song). Change the location with `dataFolder`
- Ctrl+Z / Ctrl+Y (Ctrl+Shift+Z) for Undo / Redo (snapshots of the whole song, 100 steps; older steps are kept as diffs; continuous operations like slider drags become one step)
- There is no file dialog, so Open Song is a menu of saved songs, and MIDI / FamiTracker import is a menu of files placed in `UniDAW/Import/`. WAV, stems and MIDI are exported to `UniDAW/Export/` (it asks for a file name; the default is the song name, and stems go in a folder of that name)
- The scale is `uiScale` (0 picks it from the screen DPI: 96 dpi on desktop and 160 dpi on mobile are 1×). A panel you assign yourself keeps its own settings
- On touch screens, press the "R" button at the bottom right and the next touch acts as a right-click (piano roll erase, menus). With `touchRightClick` on Auto it only appears on mobile
- If the UIDocument has no PanelSettings, it copies the bundled panel (`UniDAWPanel.asset`, with ICU data for Japanese line breaking), applies the theme (`UniDAWRuntimeTheme.tss`) and uses it. It uses the bundled fonts (below); set `font` to replace them
- Window-wide keys (Ctrl+Alt+L etc.) work inside the screen too. Claude suggestions use the API key route (`claude -p` only works on desktop; each game decides how to handle the API key when shipping). Turn off `enableClaude` to remove the Claude features from the screen (always removed on WebGL, since the browser cannot call the API directly)
- Undo and saving are per screen. Opening the in-game DAW during Play in the editor doesn't mix with the Undo of the editor's UniDAW window

From game scripts:

```csharp
var daw = GetComponent<UniDAWComposer>();
daw.OpenSong(fieldTheme);        // open a copy of the asset (if a song of the same name was opened before, that one = keeps the player's edits)
daw.PlaySong();                  // play from the top (PlayPattern / Stop / IsPlaying)
daw.SongModified += s => { };    // when the song changes
daw.Visible = false;             // hide (saves when hidden). Save() saves right away
```

`OpenFile(path)` opens a saved JSON. All of these may be called before Start (then `startSong` / the last song are not opened).

## Fonts

The editor window and the in-game DAW use the same fonts (set in `UniDAW.uss`; they don't rely on OS fonts, so Japanese doesn't go missing on mobile).

| Use | Font | File |
|---|---|---|
| Whole UI | BIZ UDPGothic (Morisawa) | `Fonts/BIZUDPGothic-Regular.ttf` |
| Tracker digits and note names (monospace) | JetBrains Mono | `Fonts/JetBrainsMono-Regular.ttf` |

Both are under the SIL Open Font License 1.1 and can be shipped with games (license texts in `Fonts/OFL-*.txt`; include them with your build). Setting a FontAsset in the in-game DAW's `font` replaces the whole UI (the tracker stays monospace).

## Song data versions

A Song has a `formatVersion`. Old songs without one load as 0 and are upgraded to the current version (`Song.CurrentFormat`) when opened. Songs saved by a newer UniDAW open read-only so fields it can't read aren't lost (update UniDAW to edit them). When changing the meaning of a field, bump `CurrentFormat` and add the conversion to `Song.Upgrade`.

## Demos
Demos are not part of the package itself; they ship as a UPM sample. Select UniDAW in the Package Manager and Import **Demo** under Samples to get them in `Assets/Samples/UniDAW/<version>/Demo/`. File > Import Demo Songs / Demo Songs… on the start screen imports them to the same place and opens a demo song (use this when an embedded or local package shows no Import button in the Package Manager; if they're already imported, only missing files are added).

- `PixelParade.asset`: the feature tour "Pixel Parade" (instrument macros, effects, probability / conditional triggers, track lengths, mixer automation and key changes)
- `SunsetLoFi.asset`: a laid-back 84 BPM song (broken seventh chords, Gxx swing, record noise played by probability, an ending that slows down with Fxx, a muffled mix and a -16 LUFS master)
- `IronFortress.asset`: a 168 BPM boss battle in 7/8 (14 rows per bar) (2+2+3 bass and drums, 0xy chords, a polymeter break cycling every 10 rows, semitone key changes in the order, a dense -11 LUFS master)
- `CrimsonDuel.asset`: a driving 120 BPM boss battle in D minor (16th-note octave-jumping bass, offbeat 0xy chords, a relentless lead, a Neapolitan chord, a whole-step key change via the order in the second half, a -11 LUFS master)
- `UniDAWDemo.unity`: a scene that plays and visualizes with `UniDAWPlayer` + `UniDAWVisualizer`

## CLI

```
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.RenderMidi -unidawMidi in.mid -unidawWav out.wav
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.AnalyzeSong -unidawAsset Assets/x.asset [-unidawMatch]
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.AiSmoke [-unidawBrief outline] [-unidawAsset Assets/UniDAW/AiSmoke.asset] [-unidawModel 0|1]
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.CompilePlayer [-unidawOut Temp/UniDAWPlayerCompile]
Unity.exe -batchmode -projectPath . -executeMethod UniDAW.Editor.UniDAWCli.BuildPlayerSmoke [-unidawOut Builds/UniDAWPlayerSmoke] [-unidawData song folder]
```
`AiSmoke` runs the AI assistance end to end with the local Claude Code (`claude -p`) (section → melody with locks → instrument → review → next steps). It logs the requests and replies and saves the song.
`CompilePlayer` compiles only the scripts for players (without UNITY_EDITOR) to check that `UniDAW.Composer` builds without editor APIs (exit code 1 on failure).
`BuildPlayerSmoke` creates a scene with only the in-game DAW (`Assets/_Smoke/PlayerSmoke.unity`) and builds a Windows player. On launch it copies the song "Player Smoke" into the Songs folder and opens it, so if that .json appears and Player.log has no exceptions, it started fine (Temp is cleared when the editor quits, so don't use it as the output).

## Tests
`Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults results.xml` (in a consuming project, add `com.morilab.unidaw` to `testables` in manifest.json)

## Roadmap
- Audio backend with the Scriptable Audio Pipeline / Burst
- MIDI input on macOS
- Game-side uses such as rhythm-game charts and Timeline integration are in the repository's `docs/vision.md` (Japanese)
