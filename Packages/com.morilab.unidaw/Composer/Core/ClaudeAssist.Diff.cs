using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    /// <summary>
    /// AI の変更の 1 項目の種類：足した・消した・変えたノート、コード進行、まとめて 1 つ（ミックス・マスター・音色・曲構成）、
    /// 小節コメントの直し（小節×チャンネル）。
    /// </summary>
    public enum AiDiffKind { Added, Removed, Changed, Chords, Whole, Bar }

    /// <summary>変更欄の 1 項目。ノートは依頼前（before）と案（after）の姿、コメントの直しは小節とチャンネルを持つ。</summary>
    public readonly struct AiDiffItem
    {
        public readonly AiDiffKind kind;
        public readonly RollNote before, after;
        public readonly int bar, channel;
        readonly int row;

        public AiDiffItem(AiDiffKind kind, RollNote before = default, RollNote after = default)
        {
            this.kind = kind;
            this.before = before;
            this.after = after;
            bar = channel = -1;
            row = kind == AiDiffKind.Added ? after.start : kind == AiDiffKind.Removed || kind == AiDiffKind.Changed ? before.start : -1;
        }

        AiDiffItem(int bar, int channel, int row)
        {
            kind = AiDiffKind.Bar;
            before = after = default;
            this.bar = bar;
            this.channel = channel;
            this.row = row;
        }

        /// <summary>小節コメントの直し 1 つ（小節 bar・チャンネル channel、rowsPerBar は 1 小節の行数）。</summary>
        public static AiDiffItem BarFix(int bar, int channel, int rowsPerBar) => new AiDiffItem(bar, channel, bar * rowsPerBar);

        /// <summary>項目の頭の行（ノートは開始行、コメントの直しは小節の頭。それ以外は -1）。</summary>
        public int Row => row;
        internal string Key => kind + ":" + Row + ":" + channel + ":" + before.pitch + ":" + after.pitch + ":" + after.length;
    }

    /// <summary>
    /// AI の変更の見せ方：依頼前との差分（依頼前を鳴らしている間も案との差分を出し続ける）、
    /// 再生中の Tab で依頼前 ⇄ 案の切り替え、変更欄で項目ごとの採用・却下。
    /// </summary>
    public partial class ClaudeAssist
    {
        // 案を書き込んだ後の範囲のノートとコード（依頼前を鳴らす間の差分の相手、Tab で案へ戻す中身）。却下・手直しも含む
        List<RollNote> afterNotes;
        string afterChords;
        // ミックス・マスター・音色・曲構成の案の姿（依頼前を鳴らす間の比べる相手）
        AiChange afterWhole;
        // 依頼前へ切り替える直前の案（-1 は無し）
        int afterChosen = -1;
        readonly HashSet<string> accepted = new HashSet<string>();
        bool diffClosed;

        void ResetDiff()
        {
            afterNotes = null;
            afterChords = null;
            afterWhole = null;
            afterChosen = -1;
            accepted.Clear();
            diffClosed = false;
        }

        /// <summary>Choose の直前：案を選んだら採用の印を消し、依頼前へ移るなら今の案の姿を控える。</summary>
        void NoteChosen(int was, int now)
        {
            if (now >= 0)
            {
                afterChosen = now;
                accepted.Clear();
                diffClosed = false;
            }
            else if (was >= 0) SnapAfter();
        }

        /// <summary>今の姿を「案の姿」として控える（ノートの依頼は範囲のノートとコード、ほかは書き換える対象まるごと）。</summary>
        void SnapAfter()
        {
            if (change == null) return;
            if (!ClaudePrompt.IsNoteTarget(change.request.target))
            {
                if (change.request.target != AiTarget.Master || s.Song.master != null)
                    afterWhole = AiChange.Capture(s.Song, change.request, s.Song.master, change.instrument);
                return;
            }
            var p = change.Pattern;
            if (p == null) return;
            afterChords = p.chords ?? "";
            afterNotes = change.NotesNow();
        }

        /// <summary>依頼前を鳴らしているか（案に戻れるとき）。</summary>
        public bool ShowingBefore => candidates.Count > 0 && Chosen < 0 && afterChosen >= 0;

        /// <summary>差分を出すか：案があり、まだ「すべて採用」していない。</summary>
        bool DiffLive => change != null && !diffClosed && candidates.Count > 0 && s.Song == change.song && (Chosen >= 0 || afterChosen >= 0);

        /// <summary>見せるノートの差分（依頼前を鳴らしている間は控えた案と比べる）。採用した項目は除く。無ければ null。</summary>
        public NoteDiff ShownNoteDiff()
        {
            if (!DiffLive || change.notes == null) return null;
            var now = Chosen >= 0 ? change.NotesNow() : afterNotes;
            if (now == null) return null;
            var d = change.NoteChanges(now);
            d.added.RemoveAll(n => accepted.Contains(new AiDiffItem(AiDiffKind.Added, after: n).Key));
            d.removed.RemoveAll(n => accepted.Contains(new AiDiffItem(AiDiffKind.Removed, n).Key));
            d.changed.RemoveAll(x => accepted.Contains(new AiDiffItem(AiDiffKind.Changed, x.before, x.after).Key));
            return d;
        }

        /// <summary>いま表示中のパターンで、チャンネルごとに差分の印を付ける行（行 → 種類）。無ければ null。</summary>
        public Dictionary<int, AiDiffKind> DiffRows(out int channel)
        {
            channel = -1;
            if (change == null || State.patternIndex != change.request.scope.pattern) return null;
            var d = ShownNoteDiff();
            if (d == null || d.IsEmpty) return null;
            channel = change.request.scope.channel;
            var rows = new Dictionary<int, AiDiffKind>();
            foreach (var n in d.added) rows[n.start] = AiDiffKind.Added;
            foreach (var n in d.removed) rows[n.start] = AiDiffKind.Removed;
            foreach (var x in d.changed) rows[x.before.start] = AiDiffKind.Changed;
            return rows;
        }

        // ---- ミックス・マスター・音色・曲構成：比べる相手 -----------------------------------

        /// <summary>比べる相手（案を鳴らしているときは依頼前、依頼前を鳴らしているときは控えた案）。その対象の差分を出さないときは null。</summary>
        AiChange CompareWith(AiTarget target)
        {
            if (!DiffLive || change.request.target != target || accepted.Contains(new AiDiffItem(AiDiffKind.Whole).Key)) return null;
            return Chosen >= 0 ? change : afterWhole;
        }

        /// <summary>比べる相手の呼び名（ツールチップ用）。</summary>
        public string CompareCaption => Chosen >= 0 ? Loc.T("依頼前", "Before") : Loc.T("案", "Idea");

        /// <summary>ミキサーのチャンネル ch の比べる相手（無ければ null）。</summary>
        public ChannelMix MixCompare(int ch)
        {
            var c = CompareWith(AiTarget.Mix);
            return c?.mixer != null && ch >= 0 && ch < c.mixer.Count ? c.mixer[ch] : null;
        }

        /// <summary>Send FX の比べる相手（無ければ null）。</summary>
        public SongEffects EffectsCompare => CompareWith(AiTarget.Mix)?.effects;

        /// <summary>マスターの比べる相手（無ければ null）。</summary>
        public SongMaster MasterCompare => CompareWith(AiTarget.Master)?.master;

        /// <summary>楽器 index の比べる相手（AI が書き換えた楽器でなければ null）。</summary>
        public Instrument InstrumentCompare(int index)
        {
            var c = CompareWith(AiTarget.Instrument);
            return c != null && c.instrument == index ? c.instrumentBefore : null;
        }

        /// <summary>
        /// 順序表の差分（曲構成の依頼）。依頼前と案を (パターン, 移調) の並びで突き合わせ、
        /// いまの順序表の各エントリの印と、いまの順序表に無い側のエントリ（影）を返す。差分を出さないときは null。
        /// </summary>
        public OrderDiff OrderChanges()
        {
            var c = CompareWith(AiTarget.Structure);
            if (c?.order == null) return null;
            var song = s.Song;
            var now = new List<(int, int)>();
            for (int i = 0; i < song.order.Count; i++) now.Add((song.PatternAtOrder(i), song.TransposeAtOrder(i)));
            var other = new List<(int, int)>();
            for (int i = 0; i < c.order.Count; i++) other.Add((c.order[i], i < c.transpose.Count ? c.transpose[i] : 0));
            // 案を鳴らしているとき：いまにだけある＝足した、相手にだけある＝消した。依頼前を鳴らしているときは逆
            bool nowIsIdea = Chosen >= 0;
            return OrderDiff.Of(other, now, nowIsIdea ? AiDiffKind.Added : AiDiffKind.Removed, nowIsIdea ? AiDiffKind.Removed : AiDiffKind.Added);
        }

        /// <summary>
        /// 曲全体の変更帯：AI が書き換えたものが鳴るパターン（ノートの依頼は書き込み先、音色はその楽器を使うパターン）。
        /// ミックス・マスターは曲全体（whole = true）。差分を出さないときは null。
        /// </summary>
        public HashSet<int> TouchedPatterns(out bool whole)
        {
            whole = false;
            if (!DiffLive) return null;
            var song = s.Song;
            switch (change.request.target)
            {
                case AiTarget.Mix:
                case AiTarget.Master:
                    if (CompareWith(change.request.target) == null) return null;
                    whole = true;
                    return new HashSet<int>();
                case AiTarget.Instrument:
                {
                    if (CompareWith(AiTarget.Instrument) == null) return null;
                    var set = new HashSet<int>();
                    for (int pi = 0; pi < song.patterns.Count; pi++)
                        if (UsesInstrument(song.patterns[pi], change.instrument)) set.Add(pi);
                    return set;
                }
                case AiTarget.Structure:
                    return null;
                default:
                    return ChangeItems().Count > 0 ? new HashSet<int> { change.request.scope.pattern } : null;
            }
        }

        static bool UsesInstrument(Pattern p, int instrument)
        {
            foreach (var t in p.tracks)
                foreach (var cell in t.cells)
                    if (cell.HasNote && cell.instrument == instrument) return true;
            return false;
        }

        /// <summary>依頼前のコードと、案のコード（依頼前を鳴らしている間は控えた方）。</summary>
        public string ChordsBefore => change?.chords;
        public string ChordsAfter => Chosen >= 0 ? change?.Pattern?.chords ?? "" : afterChords;

        /// <summary>変更欄の項目（コメント対応の直しが残っていれば、小節×チャンネルごとの直し）。</summary>
        public List<AiDiffItem> ChangeItems()
        {
            var items = new List<AiDiffItem>();
            if (ReviewLive)
            {
                int rpb = s.Song.BarRows;
                items.AddRange(reviewItems.OrderBy(x => x.ch).ThenBy(x => x.bar).Select(x => AiDiffItem.BarFix(x.bar, x.ch, rpb)));
                return items;
            }
            if (!DiffLive) return items;
            if (!ClaudePrompt.IsNoteTarget(change.request.target))
            {
                if (!accepted.Contains(new AiDiffItem(AiDiffKind.Whole).Key)) items.Add(new AiDiffItem(AiDiffKind.Whole));
                return items;
            }
            if (change.chords != null && ChordsAfter != null && ChordsAfter != change.chords && !accepted.Contains(new AiDiffItem(AiDiffKind.Chords).Key))
                items.Add(new AiDiffItem(AiDiffKind.Chords));
            var d = ShownNoteDiff();
            if (d == null) return items;
            items.AddRange(d.added.Select(n => new AiDiffItem(AiDiffKind.Added, after: n)));
            items.AddRange(d.removed.Select(n => new AiDiffItem(AiDiffKind.Removed, n)));
            items.AddRange(d.changed.Select(x => new AiDiffItem(AiDiffKind.Changed, x.before, x.after)));
            items.Sort((a, b) => a.Row.CompareTo(b.Row));
            return items;
        }

        /// <summary>変更欄の 1 行の文面（消えた側は取り消し線）。</summary>
        public string DiffLabel(in AiDiffItem it)
        {
            var kind = change != null ? s.Song.Kind(change.request.scope.channel) : ChannelKind.Pulse;
            string N(RollNote n) => NoteText.Format(n.cell.note, kind);
            string L(RollNote n) => Loc.T($"{n.length} 行", $"{n.length} rows");
            switch (it.kind)
            {
                case AiDiffKind.Added: return Loc.T($"＋ 行 {it.Row:X2}  {N(it.after)}（{L(it.after)}）", $"+ Row {it.Row:X2}  {N(it.after)} ({L(it.after)})");
                case AiDiffKind.Removed: return Loc.T($"－ 行 {it.Row:X2}  <s>{N(it.before)}</s>", $"- Row {it.Row:X2}  <s>{N(it.before)}</s>");
                case AiDiffKind.Changed:
                {
                    string what = it.before.pitch != it.after.pitch || it.before.cell.note != it.after.cell.note ? $"<s>{N(it.before)}</s> → {N(it.after)}" : N(it.after);
                    if (it.before.length != it.after.length) what += Loc.T($"  長さ {it.before.length}→{it.after.length}", $"  length {it.before.length}→{it.after.length}");
                    if (it.before.cell.instrument != it.after.cell.instrument) what += Loc.T("  楽器", "  instrument");
                    if (it.before.cell.volume != it.after.cell.volume) what += Loc.T("  音量", "  volume");
                    return Loc.T($"～ 行 {it.Row:X2}  ", $"~ Row {it.Row:X2}  ") + what;
                }
                case AiDiffKind.Chords:
                    return Loc.T("コード  ", "Chords  ") + $"<s>{Blank(ChordsBefore)}</s> → {Blank(ChordsAfter)}";
                case AiDiffKind.Bar:
                    return CommentCommands.Where(s.Song, it.bar, it.channel) + Loc.T("  コメントの直し", "  comment fix");
                default:
                    return WholeLabel() + "  " + Loc.T("（まとめて）", "(as a whole)");
            }
        }

        static string Blank(string chords) => string.IsNullOrWhiteSpace(chords) ? Loc.T("（なし）", "(none)") : chords.Trim();

        string WholeLabel()
        {
            switch (change.request.target)
            {
                case AiTarget.Mix: return Loc.T("ミックス", "Mix");
                case AiTarget.Master: return Loc.T("マスター", "Master");
                case AiTarget.Structure: return Loc.T("曲構成（順序表）", "Structure (order list)");
                case AiTarget.Instrument: return Loc.T($"音色 #{change.instrument:X2}", $"Sound #{change.instrument:X2}");
                default: return Loc.T("変更", "Change");
            }
        }

        /// <summary>この項目を採用する（印を消すだけで、曲はそのまま）。</summary>
        public void Accept(in AiDiffItem it)
        {
            if (it.kind == AiDiffKind.Bar)
            {
                if (ReviewLive && reviewItems.Remove((it.bar, it.channel))) ReviewDecided();
                return;
            }
            accepted.Add(it.Key);
            s.NotifyChanged();
        }

        /// <summary>その項目の行へカーソルを移す（コメントの直しはそのパターンへ。ノートは書き込み先のパターンを表示しているとき）。</summary>
        public void GoToChange(in AiDiffItem it)
        {
            if (it.kind == AiDiffKind.Bar)
            {
                if (!ReviewLive) return;
                if (State.patternIndex != reviewPattern)
                {
                    s.SelectPattern(reviewPattern);
                    int oi = s.Song.order.IndexOf(reviewPattern);
                    if (oi >= 0) State.orderIndex = oi;
                }
                s.SetCursor(it.Row, it.channel, 0);
                return;
            }
            if (change == null || it.Row < 0 || State.patternIndex != change.request.scope.pattern) return;
            s.SetCursor(it.Row, change.request.scope.channel, 0);
        }

        /// <summary>この項目を今却下できるか（コメントの直しはいつでも、ほかは案を書き込んでいるとき）。</summary>
        public bool CanReject(in AiDiffItem it) => !Busy && (it.kind == AiDiffKind.Bar || Chosen >= 0);

        /// <summary>変更欄がコメント対応の直しを並べているか。</summary>
        public bool ReviewingComments => ReviewLive;

        /// <summary>すべて採用：差分の表示と変更欄を閉じる（別の案を選ぶとまた出る）。コメントの直しは残りを全部採用する。</summary>
        public void AcceptAllChanges()
        {
            if (ReviewLive)
            {
                reviewItems.Clear();
                ReviewDecided();
                return;
            }
            if (!DiffLive) return;
            diffClosed = true;
            SetStatus(Loc.T("変更をすべて採用しましたわ", "Accepted all changes"), false);
        }

        /// <summary>
        /// この項目を却下する：ノートはその 1 音だけ依頼前に戻し、コードは依頼前のコードに、まとめての項目は依頼前に戻す（1 回の Undo）。
        /// 案を書き込んでいるときだけ。
        /// </summary>
        public bool Reject(in AiDiffItem it)
        {
            if (it.kind == AiDiffKind.Bar) return !Busy && RejectBar(it.bar, it.channel);
            if (Busy || Chosen < 0 || change == null) return false;
            string why = Mismatch();
            if (why != null)
            {
                SetStatus(why, true);
                return false;
            }
            if (!s.CanEdit()) return false;
            var sc = change.request.scope;
            switch (it.kind)
            {
                case AiDiffKind.Whole:
                    return Choose(-1);
                case AiDiffKind.Chords:
                {
                    var p = change.Pattern;
                    s.ModifySong("AI Reject", _ => p.chords = change.chords);
                    break;
                }
                default:
                {
                    var list = change.NotesNow();
                    if (list == null) return false;
                    int row = it.Row;
                    list.RemoveAll(n => n.start == row);
                    if (it.kind != AiDiffKind.Added) list.Add(it.before);
                    list.Sort((a, b) => a.start.CompareTo(b.start));
                    roll.ReplaceRange("AI Reject", sc.pattern, sc.channel, sc.from, sc.to, list);
                    break;
                }
            }
            SnapAfter();
            SetStatus(Loc.T("1 件を依頼前に戻しましたわ", "Reverted one change to before the request"), false);
            return true;
        }

        /// <summary>
        /// 依頼前 ⇄ 案を切り替える（再生中の Tab）。案から依頼前へは今の姿（却下・手直し込み）を控え、戻るときはその姿を書き戻す。
        /// </summary>
        public bool ToggleBefore()
        {
            if (Busy || candidates.Count == 0) return false;
            if (Chosen >= 0)
            {
                int back = Chosen;
                if (!Choose(-1)) return false;
                SetStatus(Loc.T($"依頼前を鳴らしていますわ（Tab で{CandidateLabel(back)}へ）", $"Playing the version before the request (Tab: back to {CandidateLabel(back)})"), false);
                return true;
            }
            if (afterChosen < 0) return false;
            bool whole = afterWhole != null && afterWhole.request.target != AiTarget.Structure;
            if (afterNotes == null && afterChords == null && !whole) return Choose(afterChosen);
            string why = Mismatch();
            if (why != null)
            {
                SetStatus(why, true);
                return false;
            }
            if (!s.CanEdit()) return false;
            var sc = change.request.scope;
            var p = change.Pattern;
            if (whole) s.ModifySong("AI After", song => afterWhole.WriteBack(song));
            if (afterChords != null && (p.chords ?? "") != afterChords) s.ModifySong("AI After", _ => p.chords = afterChords);
            if (afterNotes != null) roll.ReplaceRange("AI After", sc.pattern, sc.channel, sc.from, sc.to, afterNotes);
            Chosen = afterChosen;
            SetStatus(Loc.T($"{CandidateLabel(Chosen)}を鳴らしていますわ（Tab で依頼前へ）", $"Playing {CandidateLabel(Chosen)} (Tab: before the request)"), false);
            return true;
        }
    }
}
