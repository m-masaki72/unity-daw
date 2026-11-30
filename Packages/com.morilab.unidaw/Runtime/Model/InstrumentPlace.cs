using System;
using System.Collections.Generic;

namespace UniDAW
{
    /// <summary>
    /// 楽器は「場所」に付く：トラックの楽器欄に楽器がある行が変化点で、そこから次の変化点までのノートがその楽器で鳴る。
    /// ノートは楽器を持たない（書き直し・移動・AI の書き込みは置き先の楽器になる）。例外：
    /// ・「この音だけ」（<see cref="Cell.instrumentOnce"/>）は、そのノートだけ別の楽器で鳴らす（変化点にはならない）
    /// ・ノイズはノートごとに楽器を持つ（全ノートに楽器を書く）
    /// ・DPCM は楽器を使わない
    /// 表示・エンジン・書き出しは同じ関数（<see cref="PlaceAt(Track,int)"/> / <see cref="SoundingAt(Track,int)"/>）で楽器を求める。
    /// </summary>
    public static class InstrumentPlace
    {
        /// <summary>そのセルが楽器の変化点か（楽器があって「この音だけ」ではない）。</summary>
        public static bool IsChangePoint(in Cell c) => c.instrument >= 0 && !c.instrumentOnce;

        /// <summary>ノートが自分の楽器を持つチャンネル（ノイズ：打楽器ごとに楽器を替えるため）。</summary>
        public static bool NotesCarry(ChannelKind k) => k == ChannelKind.Noise;

        /// <summary>楽器の決まりの対象外（DPCM はサンプル番号で鳴らす）。</summary>
        public static bool Exempt(ChannelKind k) => k == ChannelKind.Dpcm;

        /// <summary>場所の楽器：セル <paramref name="idx"/> から前へ探した最初の変化点（無ければ -1）。</summary>
        public static int PlaceAt(Track t, int idx)
        {
            var cells = t?.cells;
            if (cells == null) return -1;
            for (int i = Math.Min(idx, cells.Length - 1); i >= 0; i--)
                if (IsChangePoint(cells[i])) return cells[i].instrument;
            return -1;
        }

        public static int PlaceAt(Pattern p, int ch, int idx) =>
            p != null && ch >= 0 && ch < p.tracks.Length ? PlaceAt(p.tracks[ch], idx) : -1;

        /// <summary>鳴る楽器：「この音だけ」ならその楽器、そうでなければ場所の楽器。</summary>
        public static int SoundingAt(Track t, int idx)
        {
            var cells = t?.cells;
            if (cells == null || idx < 0 || idx >= cells.Length) return -1;
            if (cells[idx].instrument >= 0 && cells[idx].instrumentOnce) return cells[idx].instrument;
            return PlaceAt(t, idx);
        }

        public static int SoundingAt(Pattern p, int ch, int idx) =>
            p != null && ch >= 0 && ch < p.tracks.Length ? SoundingAt(p.tracks[ch], idx) : -1;

        /// <summary>ノートを消す（音量・ノートを空に）。場所の楽器（変化点）は残し、ノートが持つ楽器（ノイズ・この音だけ）は一緒に消す。</summary>
        public static void ClearNote(ref Cell c, ChannelKind kind)
        {
            bool keep = IsChangePoint(c) && !NotesCarry(kind);
            int inst = c.instrument;
            c = Cell.Blank;
            if (keep) c.instrument = inst;
        }

        /// <summary>
        /// ノートを置き先のセルへ書く形にする：場所に従うチャンネルでは置き先の変化点を残し、ノートの楽器は捨てる
        /// （「この音だけ」とノイズはノートの楽器のまま）。
        /// </summary>
        public static Cell Land(Cell note, in Cell under, ChannelKind kind)
        {
            if (NotesCarry(kind) || Exempt(kind) || (note.instrumentOnce && note.instrument >= 0)) return note;
            note.instrument = IsChangePoint(under) ? under.instrument : -1;
            note.instrumentOnce = false;
            return note;
        }

        /// <summary>トラックに「最初の変化点より前で鳴るノート」があるか（先頭に楽器が要るか）。</summary>
        static bool NeedsHead(Track t, int tl)
        {
            var cells = t.cells;
            for (int i = 0; i < tl && i < cells.Length; i++)
            {
                if (IsChangePoint(cells[i])) return false;
                if (cells[i].HasNote && !(cells[i].instrumentOnce && cells[i].instrument >= 0)) return true;
            }
            return false;
        }

        /// <summary>最初のノートが鳴る楽器（ノートが無ければ -1）。</summary>
        static int FirstNoteInstrument(Track t, int tl)
        {
            var cells = t.cells;
            for (int i = 0; i < tl && i < cells.Length; i++)
            {
                if (!cells[i].HasNote) continue;
                int k = PlaceAt(t, i);
                return k >= 0 ? k : FirstChangePoint(t, tl);
            }
            return -1;
        }

        static int FirstChangePoint(Track t, int tl)
        {
            var cells = t.cells;
            for (int i = 0; i < tl && i < cells.Length; i++)
                if (IsChangePoint(cells[i])) return cells[i].instrument;
            return -1;
        }

        /// <summary>編集前に、各パターン・各チャンネルの「最初のノートの楽器」を控える（<see cref="FillHeads"/> で使う）。</summary>
        public static Dictionary<Pattern, int[]> SnapshotHeads(Song s)
        {
            var map = new Dictionary<Pattern, int[]>();
            if (s?.patterns == null) return map;
            foreach (var p in s.patterns)
            {
                if (p?.tracks == null || map.ContainsKey(p)) continue;
                var heads = new int[p.tracks.Length];
                for (int c = 0; c < heads.Length; c++)
                    heads[c] = p.tracks[c]?.cells != null ? FirstNoteInstrument(p.tracks[c], p.TrackLength(c)) : -1;
                map[p] = heads;
            }
            return map;
        }

        /// <summary>
        /// パターン先頭の楽器を補う：最初の変化点より前にノートがあるトラックの先頭行へ、編集前の楽器
        /// （無ければ後ろの最初の変化点、それも無ければ <paramref name="fallback"/>(ch)）を置く。補ったセル数を返す。
        /// </summary>
        public static int FillHeads(Song s, Dictionary<Pattern, int[]> before, Func<int, int> fallback)
        {
            int filled = 0;
            if (s?.patterns == null) return 0;
            foreach (var p in s.patterns)
            {
                if (p?.tracks == null) continue;
                int[] heads = null;
                before?.TryGetValue(p, out heads);
                for (int c = 0; c < p.tracks.Length; c++)
                {
                    var t = p.tracks[c];
                    if (t?.cells == null || t.cells.Length == 0 || Exempt(s.Kind(c))) continue;
                    int tl = p.TrackLength(c);
                    if (!NeedsHead(t, tl)) continue;
                    int inst = heads != null && c < heads.Length ? heads[c] : -1;
                    if (inst < 0) inst = FirstChangePoint(t, tl);
                    if (inst < 0 && fallback != null) inst = fallback(c);
                    if (inst < 0) continue;
                    if (t.cells[0].instrumentOnce) continue; // 先頭が「この音だけ」なら触らない（そのノートは自分の楽器で鳴る）
                    t.cells[0].instrument = inst;
                    filled++;
                }
            }
            return filled;
        }

        /// <summary>
        /// 重複した変化点（直前と同じ楽器）を消す。先頭行・ノイズ・「この音だけ」は残す。消した数を返す。
        /// 手動の「整理」と取り込み後だけで使う（編集のたびには使わない：2 桁入力の途中などを壊すため）。
        /// </summary>
        public static int Tidy(Song s)
        {
            int removed = 0;
            if (s?.patterns == null) return 0;
            foreach (var p in s.patterns)
            {
                if (p?.tracks == null) continue;
                for (int c = 0; c < p.tracks.Length; c++)
                {
                    var t = p.tracks[c];
                    var kind = s.Kind(c);
                    if (t?.cells == null || NotesCarry(kind) || Exempt(kind)) continue;
                    int prev = -1;
                    for (int i = 0; i < t.cells.Length; i++)
                    {
                        if (!IsChangePoint(t.cells[i])) continue;
                        if (i > 0 && t.cells[i].instrument == prev)
                        {
                            t.cells[i].instrument = -1;
                            removed++;
                            continue;
                        }
                        prev = t.cells[i].instrument;
                    }
                }
            }
            return removed;
        }

        /// <summary>
        /// 「楽器を前のパターンから持ち越す」書き方の曲（FamiTracker・MIDI の取り込み、古いデモ曲）を、場所の楽器の書き方へ変える。
        /// 順序表を頭から辿って各パターンの入口で効いていた楽器を先頭に書き、同じパターンが別の楽器で入られていれば複製する。
        /// ノイズは全ノートに楽器を書く。最後に重複した変化点を整理する。音は変わらない（ポリメーターの 2 周目以降を除く）。
        /// </summary>
        public static void ConvertCarried(Song s)
        {
            if (s?.patterns == null || s.order == null) return;
            int chs = s.Channels;
            var carry = new int[chs];
            for (int c = 0; c < chs; c++) carry[c] = -1;
            // パターン → 入口の楽器（-2 = どれでもよい）の割り当て済み一覧（元のパターンと複製）
            var variants = new Dictionary<int, List<(int pattern, int[] need)>>();
            int originalCount = s.patterns.Count;
            for (int o = 0; o < s.order.Count; o++)
            {
                int pi = s.order[o];
                var p = s.GetPattern(pi);
                if (p == null) continue;
                var need = new int[chs];
                for (int c = 0; c < chs; c++)
                {
                    need[c] = -2;
                    if (c >= p.tracks.Length || Exempt(s.Kind(c))) continue;
                    if (NeedsHead(p.tracks[c], p.TrackLength(c)) && carry[c] >= 0) need[c] = carry[c];
                }
                if (!variants.TryGetValue(pi, out var list)) variants[pi] = list = new List<(int, int[])>();
                int target = -1;
                foreach (var (vp, vneed) in list)
                {
                    if (!Compatible(vneed, need)) continue;
                    for (int c = 0; c < chs; c++) if (vneed[c] == -2) vneed[c] = need[c];
                    target = vp;
                    break;
                }
                if (target < 0)
                {
                    if (list.Count == 0) target = pi;
                    else
                    {
                        var copy = p.Clone();
                        copy.name = (p.name ?? "") + "'";
                        s.patterns.Add(copy);
                        target = s.patterns.Count - 1;
                    }
                    list.Add((target, (int[])need.Clone()));
                }
                s.order[o] = target;
                // 出口の楽器（最後の変化点）を次へ持ち越す
                for (int c = 0; c < chs && c < p.tracks.Length; c++)
                {
                    var cells = p.tracks[c].cells;
                    for (int i = Math.Min(p.TrackLength(c), cells.Length) - 1; i >= 0; i--)
                        if (IsChangePoint(cells[i])) { carry[c] = cells[i].instrument; break; }
                }
            }
            foreach (var list in variants.Values)
                foreach (var (vp, vneed) in list)
                {
                    var p = s.patterns[vp];
                    for (int c = 0; c < chs && c < p.tracks.Length; c++)
                        if (vneed[c] >= 0 && p.tracks[c].cells.Length > 0 && !p.tracks[c].cells[0].instrumentOnce)
                            p.tracks[c].cells[0].instrument = vneed[c];
                }
            // 順序表で使われていないパターンは、自分の最初の変化点を先頭に
            FillHeads(s, null, null);
            FillNoiseNotes(s);
            Tidy(s);
        }

        static bool Compatible(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (a[i] != -2 && b[i] != -2 && a[i] != b[i]) return false;
            return true;
        }

        /// <summary>ノイズの楽器の無いノートへ、その場所の楽器を書く。</summary>
        public static void FillNoiseNotes(Song s)
        {
            foreach (var p in s.patterns)
            {
                if (p?.tracks == null) continue;
                for (int c = 0; c < p.tracks.Length; c++)
                {
                    if (!NotesCarry(s.Kind(c))) continue;
                    var t = p.tracks[c];
                    int cur = -1;
                    for (int i = 0; i < t.cells.Length; i++)
                    {
                        if (t.cells[i].instrument >= 0 && !t.cells[i].instrumentOnce) cur = t.cells[i].instrument;
                        else if (t.cells[i].HasNote && t.cells[i].instrument < 0 && cur >= 0) t.cells[i].instrument = cur;
                    }
                }
            }
        }
    }
}
