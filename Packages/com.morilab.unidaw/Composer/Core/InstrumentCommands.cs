using System;
using System.Collections.Generic;

namespace UniDAW.Composer
{
    /// <summary>
    /// 楽器の「場所」を編集する操作（変化点の設置・範囲に塗る・一括差し替え・「この音だけ」）。
    /// トラッカー・ステップ・ピアノロールのどれからも同じ操作を呼ぶ。行はセル番号（ポリメーターでは折り返し後）。
    /// </summary>
    public sealed class InstrumentCommands
    {
        readonly ComposerSession s;

        public InstrumentCommands(ComposerSession session) => s = session;

        ComposerState State => s.State;

        /// <summary>今のパターンの ch・セル idx の場所の楽器（無ければ -1）。</summary>
        public int PlaceAt(int ch, int idx) => InstrumentPlace.PlaceAt(s.CurrentPattern, ch, idx);

        /// <summary>カーソルのセル番号。</summary>
        int CursorIndex(Pattern p) => p.CellIndex(State.cursorCh, State.cursorRow);

        /// <summary>今のパターンが順序表に何回出てくるか（2 回以上なら楽器の変更は他の出現にも効く）。</summary>
        public int SharedCount()
        {
            var song = s.Song;
            if (song?.order == null) return 0;
            int n = 0;
            foreach (int pi in song.order) if (pi == State.patternIndex) n++;
            return n;
        }

        // ---- 範囲に楽器を塗る ------------------------------------------------------

        /// <summary>
        /// セル [from, to) で鳴る楽器を inst にする：from に変化点を置き、範囲内の変化点・「この音だけ」を消し、
        /// to から元の楽器に戻す。ノイズは範囲内のノートの楽器を書き替える。DPCM は何もしない。変えたら true。
        /// </summary>
        public static bool PaintRange(Song song, Pattern p, int ch, int from, int to, int inst)
        {
            if (song == null || p == null || ch < 0 || ch >= p.tracks.Length || inst < 0) return false;
            var kind = song.Kind(ch);
            if (InstrumentPlace.Exempt(kind)) return false;
            var t = p.tracks[ch];
            int tl = Math.Min(p.TrackLength(ch), t.cells.Length);
            from = Math.Max(0, from);
            to = Math.Min(tl, to);
            if (from >= to) return false;
            var cells = t.cells;
            if (InstrumentPlace.NotesCarry(kind))
            {
                bool any = false;
                for (int i = from; i < to; i++)
                {
                    if (!cells[i].HasNote) continue;
                    cells[i].instrument = inst;
                    cells[i].instrumentOnce = false;
                    any = true;
                }
                return any;
            }
            int after = to < tl ? InstrumentPlace.PlaceAt(t, to) : -1;
            for (int i = from; i < to; i++)
            {
                if (cells[i].instrument < 0) continue;
                cells[i].instrument = -1;
                cells[i].instrumentOnce = false;
            }
            cells[from].instrument = inst;
            if (after >= 0 && after != inst) RestoreFrom(t, to, tl, after);
            return true;
        }

        /// <summary>セル at 以降の最初の「この音だけ」でないセルに変化点 inst を置く（先に変化点があれば何もしない）。</summary>
        static void RestoreFrom(Track t, int at, int tl, int inst)
        {
            var cells = t.cells;
            for (int i = at; i < tl; i++)
            {
                if (InstrumentPlace.IsChangePoint(cells[i])) return;
                if (cells[i].instrumentOnce && cells[i].instrument >= 0) continue;
                cells[i].instrument = inst;
                return;
            }
        }

        /// <summary>範囲に楽器を塗る（1 回の Undo）。変えたら true。</summary>
        public bool Paint(int ch, int from, int to, int inst)
        {
            if (!s.CanEdit() || s.Song == null) return false;
            bool changed = false;
            s.ModifyPattern("Paint Instrument", p => changed = PaintRange(s.Song, p, ch, from, to, inst));
            return changed;
        }

        /// <summary>カーソルの位置に変化点を置く（ここから次の変化点までがこの楽器になる）。</summary>
        public void SetHere(int inst)
        {
            var p = s.CurrentPattern;
            if (p == null || inst < 0) return;
            int ch = State.cursorCh, at = CursorIndex(p);
            Paint(ch, at, NextChangePoint(p, ch, at), inst);
        }

        /// <summary>セル idx に変化点を置く（ここから次の変化点までがこの楽器になる）。ピアノロールの楽器レーンから使う。</summary>
        public void PaintAt(int ch, int idx, int inst)
        {
            var p = s.CurrentPattern;
            if (p == null || ch < 0 || ch >= p.tracks.Length) return;
            Paint(ch, idx, NextChangePoint(p, ch, idx), inst);
        }

        /// <summary>セル at より後の最初の変化点（無ければトラックの長さ）。</summary>
        public static int NextChangePoint(Pattern p, int ch, int at)
        {
            var cells = p.tracks[ch].cells;
            int tl = Math.Min(p.TrackLength(ch), cells.Length);
            for (int i = at + 1; i < tl; i++)
                if (InstrumentPlace.IsChangePoint(cells[i])) return i;
            return tl;
        }

        /// <summary>
        /// 範囲（null ならカーソルから次の変化点まで）の楽器を前後の番号へ替えて試聴する。
        /// 止まっていれば範囲の頭から再生し、再生中ならそのまま（エンジンは曲を直接読むので次のノートから替わる）。
        /// </summary>
        public void Cycle(int dir, (int from, int to)? range = null)
        {
            var song = s.Song;
            var p = s.CurrentPattern;
            if (song == null || p == null || song.instruments.Count == 0 || !s.CanEdit()) return;
            int ch = State.cursorCh;
            int from = range?.from ?? CursorIndex(p);
            int to = range?.to ?? NextChangePoint(p, ch, from);
            int cur = InstrumentPlace.SoundingAt(p, ch, from);
            if (cur < 0) cur = s.ChannelInstrument(ch);
            int n = song.instruments.Count;
            int next = ((cur + dir) % n + n) % n;
            if (!Paint(ch, from, to, next))
            {
                s.Notify(Loc.T("ここには替えられる楽器が無い（DPCM・ノートの無いノイズ）", "Nothing to change here (DPCM, or noise without notes)"));
                return;
            }
            var inst = song.GetInstrument(next);
            s.Notify(Loc.T($"楽器 {next:X2} {inst?.name}", $"Instrument {next:X2} {inst?.name}"));
            if (!s.Transport.IsPlaying && from < p.length) s.Transport.PlayPatternFrom(from);
        }

        // ---- 変化点の移動・削除・整理 ----------------------------------------------

        /// <summary>
        /// 変化点を from から to へ動かす（場所に従うチャンネルだけ）。先頭行の変化点は動かさない（パターン先頭には必ず楽器が要る）。
        /// 行き先が「この音だけ」のノートなら置けない。行き先の変化点は上書きする。変えたら true。
        /// </summary>
        public static bool MoveChangePoint(Song song, Pattern p, int ch, int from, int to)
        {
            if (song == null || p == null || ch < 0 || ch >= p.tracks.Length || from == to) return false;
            var kind = song.Kind(ch);
            if (InstrumentPlace.Exempt(kind) || InstrumentPlace.NotesCarry(kind)) return false;
            var cells = p.tracks[ch].cells;
            int tl = Math.Min(p.TrackLength(ch), cells.Length);
            if (from <= 0 || from >= tl || to <= 0 || to >= tl) return false;
            if (!InstrumentPlace.IsChangePoint(cells[from]) || cells[to].instrumentOnce) return false;
            cells[to].instrument = cells[from].instrument;
            cells[from].instrument = -1;
            return true;
        }

        /// <summary>変化点を消す（前の楽器が続く）。先頭行は消さない。変えたら true。</summary>
        public static bool RemoveChangePoint(Song song, Pattern p, int ch, int idx)
        {
            if (song == null || p == null || ch < 0 || ch >= p.tracks.Length || idx <= 0) return false;
            var kind = song.Kind(ch);
            if (InstrumentPlace.Exempt(kind) || InstrumentPlace.NotesCarry(kind)) return false;
            var cells = p.tracks[ch].cells;
            if (idx >= cells.Length || !InstrumentPlace.IsChangePoint(cells[idx])) return false;
            cells[idx].instrument = -1;
            return true;
        }

        /// <summary>変化点が直前の楽器と同じで、消しても音が変わらないか（表示で薄くする）。</summary>
        public static bool IsRedundant(Track t, int idx, ChannelKind kind) =>
            !InstrumentPlace.NotesCarry(kind) && !InstrumentPlace.Exempt(kind) && t?.cells != null && idx > 0 && idx < t.cells.Length && InstrumentPlace.IsChangePoint(t.cells[idx])
            && InstrumentPlace.PlaceAt(t, idx - 1) == t.cells[idx].instrument;

        public void Move(int ch, int from, int to)
        {
            if (!s.CanEdit() || s.Song == null) return;
            s.ModifyPattern("Move Instrument Change", p => MoveChangePoint(s.Song, p, ch, from, to));
        }

        public void Remove(int ch, int idx)
        {
            if (!s.CanEdit() || s.Song == null) return;
            if (idx <= 0)
            {
                s.Notify(Loc.T("パターン先頭の楽器は消せない（別の楽器を選ぶと替わる）", "The pattern's first instrument cannot be removed (pick another one to change it)"));
                return;
            }
            s.ModifyPattern("Remove Instrument Change", p => RemoveChangePoint(s.Song, p, ch, idx));
        }

        /// <summary>重複した変化点（直前と同じ楽器）を曲全体から消す。音は変わらない。</summary>
        public void Tidy()
        {
            if (!s.CanEdit() || s.Song == null) return;
            int n = 0;
            s.ModifySong("Tidy Instruments", song => n = InstrumentPlace.Tidy(song));
            s.Notify(Loc.T($"重複した楽器の変化点を {n} か所整理", $"Removed {n} duplicate instrument changes"));
        }

        // ---- 一括差し替え ----------------------------------------------------------

        /// <summary>楽器 from を to に替える（変化点・「この音だけ」・ノイズのノート）。only を渡せばそのパターンだけ。替えたセル数を返す。</summary>
        public static int ReplaceInstrument(Song song, int from, int to, Pattern only = null)
        {
            if (song?.patterns == null || from < 0 || to < 0 || from == to) return 0;
            int n = 0;
            var seen = new HashSet<Pattern>();
            foreach (var p in song.patterns)
            {
                if (p?.tracks == null || (only != null && p != only) || !seen.Add(p)) continue;
                for (int c = 0; c < p.tracks.Length; c++)
                {
                    if (InstrumentPlace.Exempt(song.Kind(c))) continue;
                    var cells = p.tracks[c].cells;
                    for (int i = 0; i < cells.Length; i++)
                        if (cells[i].instrument == from) { cells[i].instrument = to; n++; }
                }
            }
            return n;
        }

        public void Replace(int from, int to, bool wholeSong)
        {
            if (!s.CanEdit() || s.Song == null) return;
            int n = 0;
            s.ModifySong("Replace Instrument", song => n = ReplaceInstrument(song, from, to, wholeSong ? null : s.CurrentPattern));
            s.Notify(Loc.T($"楽器 {from:X2} → {to:X2}（{n} か所）", $"Instrument {from:X2} → {to:X2} ({n} places)"));
        }

        // ---- この音だけ ------------------------------------------------------------

        /// <summary>
        /// セル idx のノートだけを楽器 inst で鳴らす（後ろのノートの楽器は変えない）。inst が場所の楽器と同じなら「この音だけ」を外す。
        /// 場所に従うチャンネルだけ（ノイズはノートが楽器を持つので普通に書き替える）。変えたら true。
        /// </summary>
        public static bool SetOnce(Song song, Pattern p, int ch, int idx, int inst)
        {
            if (song == null || p == null || ch < 0 || ch >= p.tracks.Length || inst < 0) return false;
            var kind = song.Kind(ch);
            var t = p.tracks[ch];
            if (InstrumentPlace.Exempt(kind) || idx < 0 || idx >= t.cells.Length || !t.cells[idx].HasNote) return false;
            ref var c = ref t.cells[idx];
            if (InstrumentPlace.NotesCarry(kind))
            {
                c.instrument = inst;
                c.instrumentOnce = false;
                return true;
            }
            int tl = Math.Min(p.TrackLength(ch), t.cells.Length);
            if (InstrumentPlace.IsChangePoint(c))
            {
                // 変化点のノートなら、変化点を次のセルへずらして後ろのノートの楽器を保つ
                int place = c.instrument;
                if (place == inst) return false;
                c.instrumentOnce = true;
                c.instrument = inst;
                RestoreFrom(t, idx + 1, tl, place);
                return true;
            }
            int here = InstrumentPlace.PlaceAt(t, idx);
            if (inst == here)
            {
                if (c.instrument < 0) return false;
                c.instrument = -1;
                c.instrumentOnce = false;
                return true;
            }
            c.instrument = inst;
            c.instrumentOnce = true;
            return true;
        }

        /// <summary>今のパターンの ch のセル群（ピアノロールの選択）を「この音だけ」inst にする。</summary>
        public void SetOnce(int ch, IEnumerable<int> cells, int inst)
        {
            if (!s.CanEdit() || s.Song == null) return;
            var list = new List<int>(cells);
            list.Sort();
            list.Reverse(); // 後ろから：変化点をずらしても前のノートに影響しない
            s.ModifyPattern("This Note Only", p => { foreach (int i in list) SetOnce(s.Song, p, ch, i, inst); });
        }

        /// <summary>
        /// 「この音だけ」と変化点を切り替える（トラッカーの Shift+1）。楽器の無いノートには編集中の楽器を「この音だけ」で付ける。
        /// </summary>
        public static bool ToggleOnce(Song song, Pattern p, int ch, int idx, int fallback)
        {
            if (song == null || p == null || ch < 0 || ch >= p.tracks.Length) return false;
            var kind = song.Kind(ch);
            var t = p.tracks[ch];
            if (InstrumentPlace.Exempt(kind) || InstrumentPlace.NotesCarry(kind) || idx < 0 || idx >= t.cells.Length) return false;
            ref var c = ref t.cells[idx];
            if (c.instrument >= 0)
            {
                if (!c.HasNote && !c.instrumentOnce) return false; // ノートの無い変化点は「この音だけ」にできない
                c.instrumentOnce = !c.instrumentOnce;
                // 前に場所の楽器が無い（パターン先頭など）なら、後ろのノートが楽器を失わないよう次のセルに変化点を移す
                if (c.instrumentOnce && InstrumentPlace.PlaceAt(t, idx - 1) < 0)
                    RestoreFrom(t, idx + 1, Math.Min(p.TrackLength(ch), t.cells.Length), c.instrument);
                return true;
            }
            if (!c.HasNote || fallback < 0) return false;
            c.instrument = fallback;
            c.instrumentOnce = true;
            return true;
        }

        public void ToggleOnceAtCursor()
        {
            var p = s.CurrentPattern;
            if (!s.CanEdit() || s.Song == null || p == null) return;
            int ch = State.cursorCh, at = CursorIndex(p);
            var kind = s.Song.Kind(ch);
            if (InstrumentPlace.NotesCarry(kind) || InstrumentPlace.Exempt(kind))
            {
                s.Notify(Loc.T("ノイズ・DPCM はノートごとに楽器を持つので「この音だけ」は使わない", "Noise / DPCM notes carry their own instrument, so \"this note only\" is not used"));
                return;
            }
            s.ModifyPattern("This Note Only", q => ToggleOnce(s.Song, q, ch, at, s.ChannelInstrument(ch)));
        }
    }
}
