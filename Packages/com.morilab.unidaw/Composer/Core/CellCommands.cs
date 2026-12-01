using System;
using UnityEngine;

namespace UniDAW.Composer
{
    /// <summary>
    /// セル単位の編集操作（ノート入力・ステップ切替・削除・数値入力・移調・トラックコピー）。
    /// キー・マウス・MIDI など入力手段に依存しない「何をするか」だけを持つ。
    /// </summary>
    public sealed class CellCommands
    {
        /// <summary>Ctrl+C/V のトラッククリップボード（ウィンドウ間で共有）。</summary>
        static Cell[] clipboard;
        static int clipboardLength;

        readonly ComposerSession s;

        public CellCommands(ComposerSession session) => s = session;

        ComposerState State => s.State;

        /// <summary>
        /// セルにノートを置いて試聴する（全ビュー共通）。楽器は場所に従う（セルの変化点はそのまま）。
        /// ノイズだけはノートが楽器を持つので、チャンネルの楽器を書く。
        /// </summary>
        public void PlaceNote(string undoName, int ch, int note, double previewSeconds)
        {
            bool carry = InstrumentPlace.NotesCarry(s.Song.Kind(ch));
            int inst = s.ChannelInstrument(ch);
            s.ModifyCell(undoName, (ref Cell c) =>
            {
                c.note = note;
                if (!carry) return;
                c.instrument = inst;
                c.instrumentOnce = false;
            });
            s.Transport.PreviewNote(ch, note, carry ? inst : s.InstrumentAt(ch, State.cursorRow), previewSeconds);
        }

        /// <summary>カーソル位置へノート（またはオフ）を入力して進む。</summary>
        public void EnterNote(int note)
        {
            if (!s.CanEdit()) return;
            if (note >= 0) PlaceNote("Enter Note", State.cursorCh, note, 0.25);
            else s.ModifyCell("Enter Note", (ref Cell c) => c.note = note);
            s.Advance();
        }

        /// <summary>鍵盤上の位置（オクターブ基準の半音）からノート番号を決めて入力する。</summary>
        public void EnterPianoKey(int offset)
        {
            var kind = s.Song.Kind(State.cursorCh);
            int note = kind == ChannelKind.Dpcm ? offset % DpcmSample.MaxSamples
                : kind == ChannelKind.Noise ? offset % 16
                : Mathf.Clamp((State.octave + 1) * 12 + offset, NoteText.MinNote, NoteText.MaxNote);
            EnterNote(note);
        }

        /// <summary>ステップクリック。toggle なら置く／消す、そうでなければ選択のみ。</summary>
        public void StepClick(int ch, int row, bool toggle)
        {
            if (s.Song == null) return;
            s.SetCursor(row, ch, 0);
            var p = s.CurrentPattern;
            if (!toggle || row >= p.TrackLength(ch)) return;
            var cell = p.tracks[ch].cells[row];
            var kind = s.Song.Kind(ch);
            if (cell.HasNote || cell.IsOff) s.ModifyCell("Toggle Step", (ref Cell c) => InstrumentPlace.ClearNote(ref c, kind));
            else PlaceNote("Toggle Step", ch, LastNoteInTrack(p, ch, row) ?? DefaultNote(kind), 0.15);
        }

        /// <summary>トラックに音が無いときの既定ノート（音源の種類ごと）。</summary>
        static int DefaultNote(ChannelKind kind) => kind switch
        {
            ChannelKind.Triangle or ChannelKind.Wave => 48,
            ChannelKind.Noise => 9,
            ChannelKind.Dpcm => 0,
            ChannelKind.Saw => 60,
            _ => 72,
        };

        static int? LastNoteInTrack(Pattern p, int ch, int row)
        {
            var cells = p.tracks[ch].cells;
            for (int i = row - 1; i >= 0; i--)
                if (cells[i].HasNote) return cells[i].note;
            for (int i = cells.Length - 1; i > row; i--)
                if (cells[i].HasNote) return cells[i].note;
            return null;
        }

        /// <summary>トラッカー列（0 = ノート…6 = Fx2 パラメータ）の内容を消す。ノート列なら進む。</summary>
        public void Delete(int col)
        {
            if (!s.CanEdit()) return;
            bool carry = InstrumentPlace.NotesCarry(s.Song.Kind(State.cursorCh));
            s.ModifyCell("Delete", (ref Cell c) =>
            {
                switch (col)
                {
                    case 0:
                        // 場所の楽器（変化点）は残す。ノートが持つ楽器（ノイズ・この音だけ）はノートと一緒に消す
                        c.note = Cell.Empty;
                        c.volume = -1;
                        if (carry || !InstrumentPlace.IsChangePoint(c)) { c.instrument = -1; c.instrumentOnce = false; }
                        break;
                    case 1: c.instrument = -1; c.instrumentOnce = false; break;
                    case 2: c.volume = -1; break;
                    case 3: case 4: c.fx1 = Fx.None; break;
                    default: c.fx2 = Fx.None; break;
                }
            });
            if (col == 0) s.Advance();
        }

        /// <summary>エフェクト種別列（3 または 5）へ種別を入力し、パラメータ列へ移る。</summary>
        public void SetFxType(int col, FxType t)
        {
            if (!s.CanEdit()) return;
            bool first = col == 3;
            s.ModifyCell("Edit Fx", (ref Cell c) =>
            {
                if (first) c.fx1 = new Fx(t, c.fx1.param);
                else c.fx2 = new Fx(t, c.fx2.param);
            });
            s.SetCursor(State.cursorRow, State.cursorCh, col + 1);
        }

        /// <summary>数値列（1 楽器 / 2 音量 / 4・6 Fx パラメータ）へ 16 進 1 桁を入力する。</summary>
        public void TypeHex(int col, int d)
        {
            if (!s.CanEdit()) return;
            switch (col)
            {
                case 1:
                    s.ModifyCell("Edit Instrument", (ref Cell c) => c.instrument = ((Math.Max(0, c.instrument) << 4) | d) & 0xFF);
                    break;
                case 2:
                    s.ModifyCell("Edit Volume", (ref Cell c) => c.volume = d);
                    s.Advance();
                    break;
                case 4:
                    s.ModifyCell("Edit Fx", (ref Cell c) =>
                    {
                        if (!c.fx1.IsEmpty) c.fx1 = new Fx(c.fx1.type, ((c.fx1.param << 4) | d) & 0xFF);
                    });
                    break;
                case 6:
                    s.ModifyCell("Edit Fx", (ref Cell c) =>
                    {
                        if (!c.fx2.IsEmpty) c.fx2 = new Fx(c.fx2.type, ((c.fx2.param << 4) | d) & 0xFF);
                    });
                    break;
            }
        }

        /// <summary>
        /// カーソル列の補間（Ctrl+I）：音量列か Fx 列で、上下に書いた値の間を直線で埋める（フェード・テンポ変化など）。
        /// Fx はカーソルのセル、無ければ上にある同じ列の種類を使う。
        /// </summary>
        public void Ramp(int col)
        {
            var p = s.CurrentPattern;
            if (p == null) return;
            int ch = State.cursorCh;
            var kind = col >= 3 ? LaneKind.Effect : LaneKind.Volume;
            bool second = col >= 5;
            var fx = FxType.None;
            if (kind == LaneKind.Effect)
            {
                for (int r = p.CellIndex(ch, State.cursorRow); r >= 0 && fx == FxType.None; r--)
                    fx = (second ? p.tracks[ch].cells[r].fx2 : p.tracks[ch].cells[r].fx1).type;
                if (fx == FxType.None)
                {
                    s.Notify(Loc.T("補間するエフェクトが見つかりません（この列の上と下に同じエフェクトを書いてください）", "No effect to interpolate (write the same effect above and below in this column)"));
                    return;
                }
            }
            var values = CellLane.Ramp(p, ch, kind, fx, State.cursorRow);
            if (values == null)
            {
                s.Notify(Loc.T("補間するには、カーソルの上と下（またはカーソルと下）に値を書いてください", "To interpolate, write values above and below the cursor (or at the cursor and below)"));
                return;
            }
            CellLane.Apply(s, ch, kind, fx, values, second, "Interpolate");
            s.Notify(Loc.T($"{values.Count} 行を補間しました", $"Interpolated {values.Count} rows"));
        }

        /// <summary>カーソルのノートを移調（ノイズは周期を 1 段ずつ）して試聴する。</summary>
        public void Transpose(int semis)
        {
            int ch = State.cursorCh;
            bool noise = !s.Song.IsPitched(ch);
            int top = s.Song.Kind(ch) == ChannelKind.Dpcm ? DpcmSample.MaxSamples - 1 : 15;
            s.ModifyCell("Transpose", (ref Cell c) =>
            {
                if (!c.HasNote) return;
                c.note = noise
                    ? Mathf.Clamp(c.note + Math.Sign(semis), 0, top)
                    : Mathf.Clamp(c.note + semis, NoteText.MinNote, NoteText.MaxNote);
            });
            var cell = State.CursorCell;
            if (cell.HasNote) s.Transport.PreviewNote(ch, cell.note, s.InstrumentAt(ch, State.cursorRow), 0.2);
        }

        public void CopyTrack()
        {
            var p = s.CurrentPattern;
            if (p == null) return;
            int ch = State.cursorCh;
            clipboard = (Cell[])p.tracks[ch].cells.Clone();
            clipboardLength = p.tracks[ch].length;
            s.Notify(Loc.T($"{s.Song.ChannelName(ch)} をコピーしました", $"Copied {s.Song.ChannelName(ch)}"));
        }

        public void PasteTrack()
        {
            if (clipboard == null) return;
            int ch = State.cursorCh;
            s.ModifyPattern("Paste Track", pat =>
            {
                var dst = pat.tracks[ch].cells;
                for (int i = 0; i < dst.Length; i++) dst[i] = Cell.Blank; // クリップボードより長い分は空に
                for (int i = 0; i < dst.Length && i < clipboard.Length; i++) dst[i] = clipboard[i];
                pat.tracks[ch].length = clipboardLength < pat.length ? clipboardLength : 0;
            });
        }

        // ---- インスペクタ用（カーソルのセルを直接編集） ---------------------------

        public void ClearCell() => s.ModifyCell("Clear Cell", (ref Cell c) => c = Cell.Blank);

        /// <summary>パラメータロック（音量・エフェクト・確率・条件）だけを外す。</summary>
        public void ClearLocks() => s.ModifyCell("Clear Locks", (ref Cell c) =>
        {
            c.volume = -1;
            c.fx1 = Fx.None;
            c.fx2 = Fx.None;
            c.probability = 100;
            c.condA = c.condB = 0;
        });
    }
}
