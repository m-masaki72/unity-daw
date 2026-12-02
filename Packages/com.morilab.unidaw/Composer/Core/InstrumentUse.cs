using System.Collections.Generic;

namespace UniDAW.Composer
{
    /// <summary>
    /// 音符が鳴らす楽器と、トラックで使っている楽器の一覧（楽器の帯・ピアノロールの色・トラッカーの強調で共通）。
    /// </summary>
    public static class InstrumentUse
    {
        /// <summary>
        /// idx の音符が鳴らす楽器。「この音だけ」とノイズ（音符が自分の楽器を持つ）はセルの楽器、ほかは場所の楽器。
        /// </summary>
        public static int OfNote(Song song, Track t, int ch, int idx)
        {
            var cells = t?.cells;
            if (cells == null || idx < 0 || idx >= cells.Length) return -1;
            var c = cells[idx];
            if (c.instrument >= 0 && (c.instrumentOnce || !song.IsPitched(ch))) return c.instrument;
            return InstrumentPlace.PlaceAt(t, idx);
        }

        /// <summary>パターンの ch の音符が使う楽器と音符の数（出てきた順）。DPCM は空。</summary>
        public static List<(int instrument, int notes)> InTrack(Song song, Pattern p, int ch)
        {
            var list = new List<(int, int)>();
            if (song == null || p == null || ch < 0 || ch >= p.tracks.Length || InstrumentPlace.Exempt(song.Kind(ch))) return list;
            var t = p.tracks[ch];
            int tl = p.TrackLength(ch);
            for (int r = 0; r < tl && r < t.cells.Length; r++)
            {
                if (!t.cells[r].HasNote) continue;
                int k = OfNote(song, t, ch, r);
                if (k < 0) continue;
                int i = list.FindIndex(x => x.Item1 == k);
                if (i < 0) list.Add((k, 1));
                else list[i] = (k, list[i].Item2 + 1);
            }
            return list;
        }

        /// <summary>曲（順序表の順に、出てくる回数ぶん）で楽器ごとに鳴らす音符の数。</summary>
        public static int[] NotesInSong(Song song)
        {
            var counts = new int[song?.instruments.Count ?? 0];
            if (song == null) return counts;
            var perPattern = new Dictionary<int, List<(int instrument, int notes)>>();
            foreach (int pi in song.order)
            {
                var p = song.GetPattern(pi);
                if (p == null) continue;
                for (int ch = 0; ch < p.tracks.Length; ch++)
                {
                    int key = pi * 64 + ch;
                    if (!perPattern.TryGetValue(key, out var used)) perPattern[key] = used = InTrack(song, p, ch);
                    foreach (var (k, n) in used)
                        if (k < counts.Length) counts[k] += n;
                }
            }
            return counts;
        }

        /// <summary>どこかのパターンのセルが番号で指している楽器（順序表に無いパターンも含む。消すと困るもの）。</summary>
        public static bool[] Referenced(Song song)
        {
            var refd = new bool[song?.instruments.Count ?? 0];
            if (song == null) return refd;
            foreach (var p in song.patterns)
            {
                if (p?.tracks == null) continue;
                foreach (var t in p.tracks)
                {
                    if (t?.cells == null) continue;
                    foreach (var c in t.cells)
                        if (c.instrument >= 0 && c.instrument < refd.Length) refd[c.instrument] = true;
                }
            }
            return refd;
        }

        /// <summary>
        /// どのセルも指していない楽器を消し、後ろの楽器の番号を詰める。少なくとも 1 つは残す。
        /// 古い番号 → 新しい番号（消したものは -1）を返す。消すものが無ければ null。
        /// </summary>
        public static int[] RemoveUnused(Song song)
        {
            if (song == null || song.instruments.Count <= 1) return null;
            var refd = Referenced(song);
            int n = refd.Length;
            var map = new int[n];
            int next = 0;
            for (int i = 0; i < n; i++) map[i] = refd[i] ? next++ : -1;
            if (next == n) return null;
            if (next == 0) { map[0] = 0; next = 1; }
            for (int i = n - 1; i >= 0; i--)
                if (map[i] < 0) song.instruments.RemoveAt(i);
            foreach (var p in song.patterns)
            {
                if (p?.tracks == null) continue;
                foreach (var t in p.tracks)
                {
                    if (t?.cells == null) continue;
                    for (int r = 0; r < t.cells.Length; r++)
                    {
                        int k = t.cells[r].instrument;
                        if (k >= 0 && k < n) t.cells[r].instrument = map[k];
                    }
                }
            }
            return map;
        }

        /// <summary>
        /// 曲の中で楽器 inst を鳴らす次の音符（順序表のエントリ・行・チャンネル）。(order,row) の後から探し、末尾まで行ったら頭へ戻る。無ければ null。
        /// </summary>
        public static (int order, int row, int ch)? NextUse(Song song, int inst, int order, int row)
        {
            if (song == null || song.order.Count == 0) return null;
            int count = song.order.Count;
            order = System.Math.Max(0, System.Math.Min(order, count - 1));
            for (int step = 0; step <= count; step++)
            {
                int o = (order + step) % count;
                var p = song.GetPattern(song.order[o]);
                if (p == null) continue;
                int from = step == 0 ? row + 1 : 0;
                int to = step == count ? row + 1 : p.length;
                for (int r = from; r < to && r < p.length; r++)
                    for (int ch = 0; ch < p.tracks.Length; ch++)
                    {
                        if (InstrumentPlace.Exempt(song.Kind(ch))) continue;
                        var t = p.tracks[ch];
                        if (r >= p.TrackLength(ch) || r >= t.cells.Length || !t.cells[r].HasNote) continue;
                        if (OfNote(song, t, ch, r) == inst) return (o, r, ch);
                    }
            }
            return null;
        }
    }
}
