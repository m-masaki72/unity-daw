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
    }
}
