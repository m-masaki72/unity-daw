using System;
using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    /// <summary>
    /// 入力支援（ネット不要）：キーへの音の補正、コード進行からの伴奏生成、メロディの続きの提案。
    /// 理論と生成は Runtime の <see cref="Scale"/> / <see cref="Accompaniment"/> / <see cref="MelodyModel"/> に任せ、
    /// ここは対象の決定と Undo 付きの書き込みだけを行う。
    /// </summary>
    public sealed class AssistCommands
    {
        /// <summary>和音を書き込むチャンネル（役割が伴奏の音程チャンネル、無ければサブ。無ければ -1）。</summary>
        public static int ChordChannel(Song song)
        {
            int c = song.FindRole(TrackRole.Accomp, pitched: true);
            return c >= 0 ? c : song.FindRole(TrackRole.Sub, pitched: true);
        }

        /// <summary>ベースを書き込むチャンネル（役割がベースの音程チャンネル。無ければ -1）。</summary>
        public static int BassChannel(Song song) => song.FindRole(TrackRole.Bass, pitched: true);

        /// <summary>ドラムを書き込むチャンネル（役割がリズムのノイズチャンネル。無ければ -1）。</summary>
        public static int DrumChannel(Song song) => song.FindRole(TrackRole.Rhythm, ChannelKind.Noise);

        readonly ComposerSession s;
        readonly RollEditor roll;
        (Song song, int pattern, int ch, int from, int rows) last;

        /// <summary>Claude への依頼（ネットを使う提案）。</summary>
        public ClaudeAssist Claude { get; }

        public AssistCommands(ComposerSession session, RollEditor roll)
        {
            s = session;
            this.roll = roll;
            Claude = new ClaudeAssist(session, roll);
        }

        ComposerState State => s.State;

        public Scale Key => s.Song != null ? s.Song.Key : default;

        // ---- キー・コード ------------------------------------------------------------

        public void SetKey(int root, ScaleMode mode) => s.ModifySong("Key", x =>
        {
            x.keyRoot = Scale.Pc(root);
            x.scaleMode = mode;
        });

        public string ChordText => s.CurrentPattern?.chords ?? "";

        public void SetChords(string text)
        {
            text = text?.Trim() ?? "";
            if (text == ChordText) return;
            s.ModifyPattern("Chords", p => p.chords = text);
        }

        public List<Chord> Chords(out string error) => ChordProgression.Parse(ChordText, Key, out error);

        /// <summary>今のパターンの row にあるコード。</summary>
        public Chord? ChordAt(int row)
        {
            var p = s.CurrentPattern;
            return p != null ? ChordProgression.At(Chords(out _), row, p.length) : null;
        }

        // ---- スケール補正 ------------------------------------------------------------

        /// <summary>
        /// スケール外の音を最寄りの音へ。wholePattern でなければ、ピアノロールの選択（なければカーソルのチャンネル全体）。
        /// 戻り値は直した音の数。
        /// </summary>
        public int ConformToScale(bool wholePattern)
        {
            var key = Key;
            if (s.Song == null) return 0;
            if (key.IsChromatic)
            {
                s.Notify(Loc.T("先にキー（スケール）を選んでくださいまし", "Pick a key (scale) first"));
                return 0;
            }
            if (!s.CanEdit()) return 0;
            int cur = State.cursorCh;
            HashSet<int> sel = null;
            if (!wholePattern && State.view == PatternViewKind.PianoRoll)
            {
                sel = roll.Selection;
                if (sel.Count == 0) sel = null;
            }

            int Visit(Pattern p, bool write)
            {
                int n = 0;
                for (int ch = 0; ch < s.Song.Channels; ch++)
                {
                    if (s.Song.Kind(ch) == ChannelKind.Noise || (!wholePattern && ch != cur)) continue;
                    var cells = p.tracks[ch].cells;
                    for (int r = 0; r < cells.Length; r++)
                    {
                        if (!cells[r].HasNote || key.Contains(cells[r].note) || (sel != null && !sel.Contains(r))) continue;
                        n++;
                        if (write) cells[r].note = Math.Max(NoteText.MinNote, Math.Min(NoteText.MaxNote, key.Snap(cells[r].note)));
                    }
                }
                return n;
            }

            int count = Visit(s.CurrentPattern, false);
            if (count > 0) s.ModifyPattern("Conform To Scale", p => Visit(p, true));
            s.Notify(count > 0 ? Loc.T($"{count} 音を {key} に合わせましたわ", $"Fitted {count} notes to {key}") : Loc.T($"すべて {key} の音ですわ", $"All notes are already in {key}"));
            return count;
        }

        // ---- 伴奏 --------------------------------------------------------------------

        public void SetBassStyle(BassStyle v) => SetOption(() => State.assistBass = v);
        public void SetChordStyle(ChordStyle v) => SetOption(() => State.assistChord = v);
        public void SetDrumStyle(DrumStyle v) => SetOption(() => State.assistDrums = v);
        public void SetFill(bool v) => SetOption(() => State.assistFill = v);
        public void SetRows(int v) => SetOption(() => State.assistRows = Math.Max(1, Math.Min(Pattern.MaxRows, v)));
        public void SetTemperature(float v) => SetOption(() => State.assistTemperature = Math.Max(0.2f, Math.Min(2f, v)));

        void SetOption(Action set)
        {
            set();
            s.NotifyChanged();
        }

        static int Inst(Song song, int index) => song.instruments.Count == 0 ? -1 : Math.Min(index, song.instruments.Count - 1);

        /// <summary>コード進行から伴奏（無ければサブ）・ベース・リズムの役割のチャンネルを作り直す（「なし」のパートは触らない）。</summary>
        public bool GenerateAccompaniment()
        {
            var song = s.Song;
            var p = s.CurrentPattern;
            if (song == null || p == null) return false;
            var chords = Chords(out string error);
            var st = State;
            bool needChords = st.assistBass != BassStyle.None || st.assistChord != ChordStyle.None;
            if (needChords && chords.Count == 0)
            {
                s.Notify(error ?? Loc.T("コード進行を入力してくださいまし（例: C G Am F / I V vi IV）", "Enter a chord progression (e.g. C G Am F / I V vi IV)"));
                return false;
            }
            if (!needChords && st.assistDrums == DrumStyle.None)
            {
                s.Notify(Loc.T("作るパートを選んでくださいまし", "Pick the parts to generate"));
                return false;
            }
            if (!s.CanEdit()) return false;

            int len = p.length, rpb = song.rowsPerBeat;
            int chordCh = st.assistChord != ChordStyle.None ? ChordChannel(song) : -1;
            int bassCh = st.assistBass != BassStyle.None ? BassChannel(song) : -1;
            int drumCh = st.assistDrums != DrumStyle.None ? DrumChannel(song) : -1;
            if (chordCh < 0 && bassCh < 0 && drumCh < 0)
            {
                s.Notify(Loc.T("書き込む役割（伴奏・サブ / ベース / リズム）のチャンネルがありませんわ", "No channel has the role to write to (backing / sub, bass, rhythm)"));
                return false;
            }
            s.ModifyPattern("Generate Accompaniment", pat =>
            {
                if (chordCh >= 0) Put(pat, chordCh, Accompaniment.Chords(chords, len, rpb, st.assistChord, Inst(song, Song.InstSoft)), song.Kind(chordCh));
                if (bassCh >= 0) Put(pat, bassCh, Accompaniment.Bass(chords, len, rpb, st.assistBass, Inst(song, Song.InstBass)), song.Kind(bassCh));
                if (drumCh >= 0) Put(pat, drumCh, Accompaniment.Drums(len, rpb, st.assistDrums, st.assistFill), song.Kind(drumCh));
            });
            s.Notify(error != null ? Loc.T($"伴奏を作りましたわ（{error}）", $"Generated the backing ({error})") : Loc.T($"伴奏を作りましたわ（{chords.Count} コード）", $"Generated the backing ({chords.Count} chords)"));
            return true;
        }

        /// <summary>
        /// 生成したトラックで置き換える。楽器は場所に従うので、元の変化点はそのまま残し、
        /// 元に変化点が無いときだけ生成した楽器を先頭に置く（ノイズはノートごとの楽器のまま）。
        /// </summary>
        static void Put(Pattern p, int ch, Cell[] cells, ChannelKind kind)
        {
            var old = p.tracks[ch].cells;
            if (!InstrumentPlace.NotesCarry(kind) && !InstrumentPlace.Exempt(kind))
            {
                int generated = -1;
                foreach (var c in cells)
                    if (c.HasNote && c.instrument >= 0) { generated = c.instrument; break; }
                bool hadPoints = false;
                for (int i = 0; i < cells.Length; i++)
                {
                    cells[i].instrumentOnce = false;
                    cells[i].instrument = -1;
                    if (old != null && i < old.Length && InstrumentPlace.IsChangePoint(old[i]))
                    {
                        cells[i].instrument = old[i].instrument;
                        hadPoints = true;
                    }
                }
                if (!hadPoints && cells.Length > 0) cells[0].instrument = generated;
            }
            p.tracks[ch].cells = cells;
            p.tracks[ch].length = 0;
        }

        // ---- メロディ ----------------------------------------------------------------

        /// <summary>チャンネルの音域（提案で使う範囲）と、文脈がないときの中心。</summary>
        internal static (int min, int max, int center) PitchRange(ChannelKind kind) =>
            kind == ChannelKind.Triangle ? (28, 67, 45) : (48, 96, 72);

        /// <summary>
        /// カーソルのチャンネルで、続きのメロディを提案する。開始はピアノロールの選択の直後（なければカーソル行）。
        /// reroll なら直前に提案した区間を別の案で作り直す。書いたノートは選択状態になる。
        /// </summary>
        public int ContinueMelody(bool reroll)
        {
            var song = s.Song;
            var p = s.CurrentPattern;
            if (song == null || p == null) return 0;
            int ch = State.cursorCh;
            if (s.Song.Kind(ch) == ChannelKind.Noise)
            {
                s.Notify(Loc.T("メロディの提案は音程のあるチャンネル（Pulse / Triangle）で使ってくださいまし", "Melody suggestions work on pitched channels (Pulse / Triangle)"));
                return 0;
            }
            if (!s.CanEdit()) return 0;

            int tl = p.TrackLength(ch), from, rows;
            if (reroll && last.song == song && last.pattern == State.patternIndex && last.ch == ch && last.from < tl)
            {
                from = last.from;
                rows = Math.Min(last.rows, tl - from);
            }
            else
            {
                var sel = roll.Selection;
                from = sel.Count > 0 ? roll.Notes().Where(n => sel.Contains(n.start)).Max(n => n.End) : State.cursorRow % Math.Max(1, tl);
                rows = Math.Min(State.assistRows, tl - from);
            }
            if (rows <= 0)
            {
                s.Notify(Loc.T("トラックの終わりですわ。カーソルを手前に置いてくださいまし", "End of the track. Move the cursor earlier"));
                return 0;
            }

            int pi = State.patternIndex, to = from + rows;
            var model = MelodyModel.FromSong(song, (xp, xc, n) => xp == pi && xc == ch && n.start >= from && n.start < to);
            var context = MelodyModel.Extract(p, ch).Where(n => n.start < from).ToList();
            if (context.Count > 8) context = context.GetRange(context.Count - 8, 8);
            var (min, max, center) = PitchRange(song.Kind(ch));
            var chords = Chords(out _);
            State.assistSeed++;
            var opts = new MelodyModel.Options
            {
                key = Key,
                chordAt = row => ChordProgression.At(chords, row, p.length),
                rowsPerBeat = song.rowsPerBeat,
                temperature = State.assistTemperature,
                seed = State.assistSeed,
                minPitch = min,
                maxPitch = max,
                center = center,
            };
            var notes = model.Continue(context, from, rows, opts);
            int inst = s.ChannelInstrument(ch);
            roll.ReplaceRange(reroll ? "AI Reroll" : "AI Continue", pi, ch, from, to,
                notes.Select(n => new RollNote(n.start, n.length, n.pitch, Cell.NoteCell(n.pitch, inst))));
            last = (song, pi, ch, from, rows);
            s.Notify(Loc.T($"{notes.Count} 音を提案しましたわ（行 {from}〜{to - 1}、学習 {model.TrainedSteps} 手）。別案は Reroll", $"Suggested {notes.Count} notes (rows {from}-{to - 1}, learned from {model.TrainedSteps} steps). Reroll for another"));
            return notes.Count;
        }

        /// <summary>直前の提案を作り直せるか。</summary>
        public bool CanReroll => last.song != null && last.song == s.Song && last.pattern == State.patternIndex && last.ch == State.cursorCh;
    }
}
