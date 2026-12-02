using UniDAW.Midi;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 上部のトランスポートバー：メニュー・曲・再生操作・位置表示（BPM・キー）・レベル・MIDI 入力・ゾーンの開閉。
    /// 編集中のパターンに関する操作は <see cref="EditorHeader"/>、曲の設定は右パネルの <see cref="SongPanel"/> に置く。
    /// Unity 標準のツールバー部品は使わず、<c>Controls/</c> の自作部品で組む。
    /// </summary>
    public sealed class ComposerToolbar : VisualElement
    {

        readonly ComposerContext ctx;
        readonly MenuChip songChip, midiChip;
        readonly IconButton playButton, recButton, loopButton;
        readonly Label lcdState, lcdOrder, lcdPattern, lcdRow, lcdBpm, lcdKey;
        readonly VisualElement lcd;
        readonly NumberEntry bpmEdit;
        readonly IconButton clickChip, preChip, leftChip, bandChip, lowerChip, rightChip;
        readonly LevelMeter meter;

        public ComposerToolbar(ComposerContext ctx)
        {
            this.ctx = ctx;
            var s = ctx.Session;
            var t = ctx.Transport;
            AddToClassList("cd-tbar");

            // ---- メニュー・曲 ----
            var left = Group();
            var menuButton = new IconButton(Glyph.Menu, null, null, Loc.T("ファイル", "File"));
            menuButton.AddToClassList("flat");
            menuButton.AddManipulator(new Clickable(() => ShowFileMenu(menuButton)));
            left.Add(menuButton);
            songChip = new MenuChip(ShowSongMenu, Loc.T("編集する Song（Project からドラッグでも開けます）", "Song to edit (you can also drag one in from the Project)"));
            songChip.AddToClassList("cd-songchip");
            left.Add(songChip);
            Add(left);
            Add(Separator());

            // ---- 再生操作 ----
            var transport = Group();
            // Cubase / Studio One と同じ並び：先頭へ・停止・再生・録音・サイクル
            var toStart = new IconButton(Glyph.ToStart, "START", () => { s.GoToStart(); ctx.FocusMain(); }, Loc.T("先頭へ (Num .)", "To start (Num .)"));
            var stop = new IconButton(Glyph.Stop, "STOP", () => { t.Stop(); ctx.FocusMain(); }, Loc.T("停止 (Num 0 / Esc)", "Stop (Num 0 / Esc)"));
            playButton = new IconButton(Glyph.Play, "PLAY", () => { t.TogglePlay(); ctx.FocusMain(); },
                Loc.T("再生／停止 (Space)。サイクルがオンならパターンをループ、オフなら順序表の位置から曲を再生", "Play / stop (Space). With cycle on, loops the pattern; with it off, plays the song from the order position"));
            recButton = new IconButton(Glyph.Record, "REC", () => s.SetRecording(!ctx.State.recording),
                Loc.T("MIDI 入力を記録 (Num *)。停止中はステップ入力、再生中はリアルタイム録音", "Record MIDI input (Num *). Step input while stopped, real-time while playing"));
            loopButton = new IconButton(Glyph.Loop, "CYCLE", () => { t.ToggleLoop(); ctx.FocusMain(); },
                Loc.T("サイクル (Num /)。オン＝パターンをループ、オフ＝曲を通して再生", "Cycle (Num /). On = loop the pattern, off = play through the song"));
            playButton.AddToClassList("play");
            recButton.AddToClassList("rec");
            loopButton.AddToClassList("loop");
            transport.Add(toStart);
            transport.Add(stop);
            transport.Add(playButton);
            transport.Add(recButton);
            transport.Add(loopButton);
            clickChip = new IconButton(Glyph.Metronome, "CLICK", () => { t.ToggleMetronome(); ctx.FocusMain(); }, Loc.T("メトロノーム (Alt+C)。再生中に拍ごとにクリック（書き出しには入りません）", "Metronome (Alt+C). Clicks each beat while playing (not in exports)"));
            preChip = new IconButton(Glyph.CountIn, "PRE", () => { t.ToggleCountIn(); ctx.FocusMain(); }, Loc.T("プリカウント。録音オンで再生を始めると 1 小節数えてから始めます", "Count-in. With record on, counts one bar before playback starts"));
            transport.Add(clickChip);
            transport.Add(preChip);
            Add(transport);

            // ---- 位置表示（液晶風） ----
            lcd = new VisualElement();
            lcd.AddToClassList("cd-lcd");
            lcdState = new Label();
            lcdState.AddToClassList("cd-lcd-state");
            lcd.Add(lcdState);
            lcdOrder = LcdField("ORDER");
            lcdPattern = LcdField("PATTERN");
            lcdRow = LcdField("ROW");
            lcdBpm = LcdField("BPM");
            lcdKey = LcdField("KEY");
            // BPM はその場で編集（クリックで入力・ホイールで増減）、キーはクリックで右パネルの Song 欄を開く
            bpmEdit = new NumberEntry(lcdBpm,
                () => ctx.State.song != null ? ctx.State.song.bpm.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "",
                NumberEntry.ParseNumber, v => { if (v > 0 && ctx.State.song != null) s.SetBpm(v); }, "cd-lcd",
                () => { s.NotifyChanged(); ctx.FocusMain(); });
            lcdBpm.parent.tooltip = Loc.T("クリックで BPM を入力（Enter で確定・Esc で取り消し）。ホイールで ±1、Shift+ホイールで ±10、Ctrl+ホイールで ±0.1",
                "Click to type the BPM (Enter applies, Esc cancels). Wheel ±1, Shift+wheel ±10, Ctrl+wheel ±0.1");
            lcdBpm.parent.RegisterCallback<WheelEvent>(e =>
            {
                var song = ctx.State.song;
                if (song == null || bpmEdit.Editing) return;
                float step = e.shiftKey ? 10f : e.ctrlKey || e.commandKey ? 0.1f : 1f;
                float dir = e.delta.y < 0 ? 1f : -1f;
                s.SetBpm(UnityEngine.Mathf.Round((song.bpm + dir * step) * 10f) / 10f);
                e.StopPropagation();
            });
            lcdKey.parent.AddToClassList("cd-lcd-link");
            lcdKey.parent.tooltip = Loc.T("クリックで右パネルの Song 欄を開く（キー / Rows/Beat / Speed）", "Click to open Song in the right panel (key / Rows/Beat / Speed)");
            lcdKey.parent.AddManipulator(new Clickable(s.ShowRightZone));
            Add(lcd);
            Add(Separator());

            var spacer = new VisualElement();
            spacer.AddToClassList("cd-tb-spacer");
            Add(spacer);

            // ---- レベル・MIDI 入力 ----
            meter = new LevelMeter(ctx.State.Channels) { tooltip = Loc.T("チャンネルごとの出力レベル", "Output level per channel") };
            Add(meter);
            midiChip = new MenuChip(ShowMidiMenu, Loc.T("MIDI 入力デバイス", "MIDI input device"));
            midiChip.AddToClassList("cd-midichip");
            Add(midiChip);

            // ---- ゾーンの開閉（Cubase の Left / Lower / Right Zone）----
            var zones = Group();
            leftChip = IconButton.Mini(Glyph.PanelLeft, s.ToggleLeftZone, Loc.T("左ゾーン：パターン一覧（Ctrl+Alt+L）", "Left zone: pattern list (Ctrl+Alt+L)"));
            bandChip = IconButton.Mini(Glyph.PanelTop, s.ToggleBandZone, Loc.T("上部のアレンジ帯（Ctrl+Alt+A）", "Arrangement strip at the top (Ctrl+Alt+A)"));
            lowerChip = IconButton.Mini(Glyph.PanelBottom, s.ToggleLowerZone, Loc.T("下ゾーン：ミキサーなど（Ctrl+Alt+E）", "Lower zone: mixer and more (Ctrl+Alt+E)"));
            rightChip = IconButton.Mini(Glyph.PanelRight, s.ToggleRightZone, Loc.T("右ゾーン：インスペクター（Ctrl+Alt+R）", "Right zone: inspector (Ctrl+Alt+R)"));
            zones.Add(leftChip);
            zones.Add(bandChip);
            zones.Add(lowerChip);
            zones.Add(rightChip);
            Add(zones);
            var keys = new Button(() => s.SetKeyHelp(!ctx.State.keyHelpOpen)) { text = "?", tooltip = Loc.T("キー操作の一覧（F1）", "Key commands (F1)") };
            keys.AddToClassList("cd-tb-help");
            Add(keys);
        }

        static VisualElement Group()
        {
            var g = new VisualElement();
            g.AddToClassList("cd-tb-group");
            return g;
        }

        static VisualElement Separator()
        {
            var v = new VisualElement();
            v.AddToClassList("cd-tb-sep");
            return v;
        }

        Label LcdField(string caption)
        {
            var f = new VisualElement();
            f.AddToClassList("cd-lcd-field");
            var cap = new Label(caption);
            cap.AddToClassList("cd-lcd-cap");
            var val = new Label("--");
            val.AddToClassList("cd-lcd-val");
            f.Add(cap);
            f.Add(val);
            lcd.Add(f);
            return val;
        }

        // =====================================================================
        // メニュー
        // =====================================================================

        static void Item(DawMenu m, string path, bool enabled, System.Action action, bool on = false)
        {
            if (enabled) m.AddItem(path, on, action);
            else m.AddDisabledItem(path, on);
        }

        void ShowFileMenu(VisualElement anchor)
        {
            var f = ctx.Files;
            bool has = ctx.Session.Song != null;
            var m = ctx.NewMenu();
            Item(m, "New Song...", true, f.NewSong);
            Item(m, "Import Demo Songs", true, f.OpenSamples);
            m.AddSeparator("");
            Item(m, "Import MIDI.../Auto", true, () => f.ImportMidi(VoiceAssignMode.Auto));
            Item(m, "Import MIDI.../By Track", true, () => f.ImportMidi(VoiceAssignMode.ByTrack));
            Item(m, "Import MIDI.../Split By Pitch", true, () => f.ImportMidi(VoiceAssignMode.SplitByPitch));
            Item(m, "Import FamiTracker Text (.txt)...", true, f.ImportFamiTracker);
            m.AddSeparator("");
            Item(m, "Export WAV...", has, f.ExportWav);
            Item(m, "Export Stems (WAV per channel)...", has, f.ExportStems);
            Item(m, "Export MIDI...", has, f.ExportMidi);
            bool hw = has && SongFilesBase.HardwareExportBlock(ctx.State.song) == null;
            Item(m, "Export FamiTracker Text (.txt)...", hw, f.ExportFamiTracker);
            Item(m, "Export NSF (.nsf)...", hw, f.ExportNsf);
            if (f.CanExportVideo)
            {
                var st = ctx.State;
                const string V = "Export Video (MP4)/";
                Item(m, V + "Window Size...", has, () => f.ExportVideo(VideoOptions.From(st, false, st.videoOverlay, st.videoRange)));
                Item(m, V + "Vertical 9:16 (Shorts)...", has, () => f.ExportVideo(VideoOptions.From(st, true, st.videoOverlay, st.videoRange)));
                m.AddSeparator(V);
                Item(m, V + "Title and Credit", true, () => st.videoOverlay = !st.videoOverlay, st.videoOverlay);
                Item(m, V + "Only Start Marker to Selected Entry", true, () => st.videoRange = !st.videoRange, st.videoRange);
            }
            m.AddSeparator("");
            foreach (DawKeyPreset p in System.Enum.GetValues(typeof(DawKeyPreset)))
            {
                var preset = p;
                Item(m, "Key Commands/" + DawKeys.DisplayName(preset), true, () => ctx.Session.SetKeyPreset(preset), DawKeys.Preset == preset);
            }
            foreach (UiLanguage l in System.Enum.GetValues(typeof(UiLanguage)))
            {
                var lang = l;
                Item(m, "Language/" + UiLanguagePref.DisplayName(lang), true, () => ctx.Session.SetLanguage(lang), Loc.Language == lang);
            }
            m.DropDown(anchor.worldBound);
        }

        void ShowSongMenu(VisualElement anchor)
        {
            var s = ctx.Session;
            var current = s.Song;
            var m = ctx.NewMenu();
            var f = ctx.Files;
            var songs = f.ListSongs();
            if (songs.Count == 0) Item(m, Loc.T("(Song がありません)", "(no Songs)"), false, null);
            string currentId = f.IdOf(current);
            foreach (var e in songs)
            {
                string id = e.id;
                // メニューの区切り文字 "/" を避けて「名前  —  フォルダ」の形で出す
                string label = e.name + "   —   " + e.folder.Replace('/', '∕');
                Item(m, label, true, () => f.Open(id), currentId == id);
            }
            m.AddSeparator("");
            if (f.CanReveal) Item(m, "Ping in Project", current != null, () => f.Reveal(current));
            Item(m, "New Song...", true, f.NewSong);
            m.DropDown(anchor.worldBound);
        }

        void ShowMidiMenu(VisualElement anchor)
        {
            var s = ctx.Session;
            var m = ctx.NewMenu();
            var names = MidiInput.GetDeviceNames();
            if (names.Length == 0) Item(m, Loc.T("(デバイスなし)", "(no devices)"), false, null);
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                string n = names[i];
                Item(m, $"{i}: {n}", true, () =>
                {
                    if (!MidiInput.Open(idx)) s.Notify(Loc.T($"MIDI デバイス {n} を開けませんでした", $"Could not open MIDI device {n}"));
                    s.NotifyChanged();
                }, MidiInput.OpenDeviceName == n);
            }
            m.AddSeparator("");
            Item(m, "Close", MidiInput.IsOpen, () => { MidiInput.Close(); s.NotifyChanged(); });
            m.DropDown(anchor.worldBound);
        }

        // =====================================================================
        // 再表示
        // =====================================================================

        public void Refresh()
        {
            var st = ctx.State;
            songChip.Text = st.song != null ? st.song.name : Loc.T("Song を選択", "Select Song");
            songChip.EnableInClassList("empty", st.song == null);
            recButton.Active = st.recording;
            loopButton.Active = st.loop;
            clickChip.Active = st.metronome;
            preChip.Active = st.countIn;
            leftChip.Active = st.leftOpen;
            bandChip.Active = st.bandOpen;
            lowerChip.Active = st.lowerOpen;
            rightChip.Active = st.rightOpen;
            midiChip.Text = MidiInput.IsOpen ? "MIDI  " + MidiInput.OpenDeviceName : "MIDI  —";
            midiChip.EnableInClassList("on", MidiInput.IsOpen);
            if (st.song != null)
            {
                if (!bpmEdit.Editing) Set(lcdBpm, st.song.bpm.ToString("0.#"));
                var key = st.song.Key;
                Set(lcdKey, key.IsChromatic ? "—" : Scale.RootNames[key.root] + " " + Scale.ModeNames[(int)key.mode]);
            }
            UpdatePlayhead();
        }

        /// <summary>毎フレーム呼ぶ：再生状態・位置・レベル。</summary>
        public void UpdatePlayhead()
        {
            var st = ctx.State;
            var e = ctx.Transport.Engine;
            bool playing = e != null && e.IsPlaying;
            playButton.Active = playing;
            meter.Push(playing ? e.Levels : null);

            lcd.EnableInClassList("playing", playing);
            Set(lcdState, playing ? (e.CountingIn ? "COUNT" : e.IsPatternMode ? "LOOP" : "PLAY") : "STOP");
            Set(lcdOrder, (playing ? e.PlayingOrder : st.orderIndex).ToString("X2"));
            Set(lcdPattern, (playing ? e.PlayingPattern : st.patternIndex).ToString("X2"));
            Set(lcdRow, (playing ? e.PlayingRow : st.cursorRow).ToString("X2"));
        }

        static void Set(Label l, string text)
        {
            if (l.text != text) l.text = text;
        }
    }
}
