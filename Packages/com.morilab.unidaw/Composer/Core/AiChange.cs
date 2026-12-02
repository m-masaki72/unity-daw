using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    /// <summary>
    /// AI の依頼で書き換える前の状態と、そこから今までに変わった場所。
    /// 候補の切り替え・「元に戻す」はこの状態に戻してから書き、差分の表示もこの状態と比べる（候補を替えても比べる相手は依頼前のまま）。
    /// </summary>
    public sealed class AiChange
    {
        public readonly AiRequest request;
        public readonly Song song;

        // ノート・コード（ノートの依頼）
        public readonly List<RollNote> notes;
        public readonly string chords;
        // 構成アレンジ・セクション
        public readonly int patternCount;
        public readonly List<int> order, transpose, ids;
        // ミックス・マスター
        public readonly List<ChannelMix> mixer;
        public readonly SongEffects effects;
        public readonly SongMaster master;
        // 音色：書き換える楽器と、依頼前の中身
        public readonly int instrument = -1;
        public readonly Instrument instrumentBefore;

        AiChange(Song song, AiRequest request, List<RollNote> notes, string chords, SongMaster master, int instrument)
        {
            this.song = song;
            this.request = request;
            this.notes = notes;
            this.chords = chords;
            switch (request.target)
            {
                case AiTarget.Structure:
                    patternCount = song.patterns.Count;
                    order = new List<int>(song.order);
                    transpose = new List<int>(song.orderTranspose);
                    ids = new List<int>(song.orderIds);
                    break;
                case AiTarget.Mix:
                    song.Validate();
                    mixer = song.mixer.Select(m => m.Clone()).ToList();
                    effects = song.effects.Clone();
                    break;
                case AiTarget.Master:
                    this.master = (master ?? song.master).Clone();
                    break;
                case AiTarget.Instrument:
                    this.instrument = instrument;
                    instrumentBefore = song.instruments[instrument].Clone();
                    break;
            }
        }

        /// <summary>依頼前の状態を写す。master はマスタリングの解析前に控えたチェーン、instrument は音色の依頼で書き換える楽器。</summary>
        public static AiChange Capture(Song song, AiRequest request, SongMaster master = null, int instrument = -1)
        {
            List<RollNote> notes = null;
            string chords = null;
            if (ClaudePrompt.IsNoteTarget(request.target))
            {
                var p = song.GetPattern(request.scope.pattern);
                chords = p?.chords ?? "";
                if (request.target != AiTarget.Chords && p != null)
                    notes = InRange(RollNotes.Extract(p, request.scope.channel), request.scope);
            }
            return new AiChange(song, request, notes, chords, master, instrument);
        }

        static List<RollNote> InRange(List<RollNote> list, AiScope sc) =>
            list.Where(n => n.start >= sc.from && n.start < sc.to).ToList();

        /// <summary>
        /// 控えた姿を曲へ書き戻す（ミックス・マスター・音色。ミュート / ソロは今のまま）。書き戻せる種類でなければ false。
        /// </summary>
        public bool WriteBack(Song song)
        {
            switch (request.target)
            {
                case AiTarget.Mix:
                    song.Validate();
                    for (int c = 0; c < mixer.Count && c < song.mixer.Count; c++)
                    {
                        var m = mixer[c].Clone();
                        m.mute = song.mixer[c].mute;
                        m.solo = song.mixer[c].solo;
                        song.mixer[c] = m;
                    }
                    song.effects = effects.Clone();
                    return true;
                case AiTarget.Master:
                    song.master = master.Clone();
                    return true;
                case AiTarget.Instrument:
                    if (instrument < 0 || instrument >= song.instruments.Count) return false;
                    song.instruments[instrument] = instrumentBefore.Clone();
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>書き込み先のパターン（ノートの依頼。無くなっていれば null）。</summary>
        public Pattern Pattern => request.scope.pattern >= 0 ? song.GetPattern(request.scope.pattern) : null;

        /// <summary>コードが依頼前と変わったか。</summary>
        public bool ChordsChanged => chords != null && Pattern is Pattern p && (p.chords ?? "") != chords;

        /// <summary>依頼の範囲にいまあるノート（ノートの依頼でなければ、書き込み先が無くなっていれば null）。</summary>
        public List<RollNote> NotesNow()
        {
            var p = Pattern;
            if (notes == null || p == null || request.scope.channel >= p.tracks.Length) return null;
            return InRange(RollNotes.Extract(p, request.scope.channel), request.scope);
        }

        /// <summary>依頼の範囲のノートの、依頼前からの変化（開始行で対応を取る）。now を渡せばいまの代わりにそれと比べる。</summary>
        public NoteDiff NoteChanges(List<RollNote> now = null)
        {
            var diff = new NoteDiff();
            now = now ?? NotesNow();
            if (notes == null || now == null) return diff;
            var before = notes.ToDictionary(n => n.start);
            foreach (var n in now)
            {
                if (!before.TryGetValue(n.start, out var b)) diff.added.Add(n);
                else if (!Same(b, n)) diff.changed.Add((b, n));
                before.Remove(n.start);
            }
            diff.removed.AddRange(before.Values.OrderBy(n => n.start));
            return diff;
        }

        static bool Same(RollNote a, RollNote b) =>
            a.pitch == b.pitch && a.length == b.length && a.cell.instrument == b.cell.instrument && a.cell.volume == b.cell.volume &&
            SameFx(a.cell, b.cell);

        /// <summary>2 つのセルのエフェクト列が同じか。</summary>
        public static bool SameFx(in Cell a, in Cell b) =>
            a.fx1.type == b.fx1.type && a.fx1.param == b.fx1.param && a.fx2.type == b.fx2.type && a.fx2.param == b.fx2.param;
    }

    /// <summary>
    /// 順序表の差分：いまの順序表の各エントリの印（Added / Removed、変わらなければ null）と、
    /// いまの順序表に無い側のエントリ（影。at 番目のエントリの前に入る位置）。
    /// </summary>
    public sealed class OrderDiff
    {
        public AiDiffKind?[] entries;
        public readonly List<(int at, int pattern, AiDiffKind kind)> ghosts = new List<(int, int, AiDiffKind)>();

        public bool IsEmpty => ghosts.Count == 0 && entries.All(e => e == null);

        /// <summary>
        /// other（比べる相手）と now を最長共通部分列で突き合わせる。now にだけあるエントリは nowOnly、
        /// other にだけあるエントリは影として otherOnly の印を付ける。
        /// </summary>
        public static OrderDiff Of(List<(int, int)> other, List<(int, int)> now, AiDiffKind nowOnly, AiDiffKind otherOnly)
        {
            int n = other.Count, m = now.Count;
            var len = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--)
                for (int j = m - 1; j >= 0; j--)
                    len[i, j] = other[i].Equals(now[j]) ? len[i + 1, j + 1] + 1 : System.Math.Max(len[i + 1, j], len[i, j + 1]);
            var d = new OrderDiff { entries = new AiDiffKind?[m] };
            int a = 0, b = 0;
            while (a < n || b < m)
            {
                if (a < n && b < m && other[a].Equals(now[b]))
                {
                    a++;
                    b++;
                }
                else if (b < m && (a >= n || len[a, b + 1] > len[a + 1, b])) d.entries[b++] = nowOnly;
                else d.ghosts.Add((b, other[a++].Item1, otherOnly));
            }
            return d;
        }
    }

    /// <summary>ノートの差分：足した・消した・変えた（高さ・長さ・楽器・音量・エフェクト）。</summary>
    public sealed class NoteDiff
    {
        public readonly List<RollNote> added = new List<RollNote>();
        public readonly List<RollNote> removed = new List<RollNote>();
        public readonly List<(RollNote before, RollNote after)> changed = new List<(RollNote, RollNote)>();
        public bool IsEmpty => added.Count == 0 && removed.Count == 0 && changed.Count == 0;
        public int Count => added.Count + removed.Count + changed.Count;
    }
}
