using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    /// <summary>AI の変更の 1 項目の種類：足した・消した・変えたノート、コード進行、まとめて 1 つ（ミックス・マスター・音色・構成アレンジ）。</summary>
    public enum AiDiffKind { Added, Removed, Changed, Chords, Whole }

    /// <summary>変更欄の 1 項目。ノートは依頼前（before）と案（after）の姿と、書き込み先のチャンネルを持つ。</summary>
    public readonly struct AiDiffItem
    {
        public readonly AiDiffKind kind;
        public readonly RollNote before, after;
        public readonly int channel;

        public AiDiffItem(AiDiffKind kind, RollNote before = default, RollNote after = default, int channel = -1)
        {
            this.kind = kind;
            this.before = before;
            this.after = after;
            this.channel = channel;
        }

        public bool IsNote => kind == AiDiffKind.Added || kind == AiDiffKind.Removed || kind == AiDiffKind.Changed;

        /// <summary>項目の頭の行（ノートは開始行。それ以外は -1）。</summary>
        public int Row => kind == AiDiffKind.Added ? after.start : IsNote ? before.start : -1;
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
        // 伴奏の依頼で書いたチャンネルごとの案の姿（accompanyBefore と同じ並び）
        List<List<RollNote>> afterParts;
        // ミックス・マスター・音色・構成アレンジの案の姿（依頼前を鳴らす間の比べる相手）
        AiChange afterWhole;
        // 依頼前へ切り替える直前の案（-1 は無し）
        int afterChosen = -1;
        readonly HashSet<string> accepted = new HashSet<string>();
        bool diffClosed;

        void ResetDiff()
        {
            afterNotes = null;
            afterChords = null;
            afterParts = null;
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
            afterParts = accompanyBefore?.Select(e => e.NotesNow()).ToList();
        }

        /// <summary>依頼前を鳴らしているか（案に戻れるとき）。</summary>
        public bool ShowingBefore => candidates.Count > 0 && Chosen < 0 && afterChosen >= 0;

        /// <summary>差分を出すか：案があり、まだ「すべて採用」していない。</summary>
        bool DiffLive => change != null && !diffClosed && candidates.Count > 0 && s.Song == change.song && (Chosen >= 0 || afterChosen >= 0);

        /// <summary>
        /// ノートの差分を出す相手：依頼前（AiChange）と、比べる今の姿。コメントの直しの確認中は対応したチャンネルぶんの書き終えた姿（確認中の手直しは出さない）、
        /// それ以外は今の案（依頼前を鳴らしている間は控えた案の姿）。
        /// </summary>
        IEnumerable<(AiChange before, List<RollNote> now)> NoteSources()
        {
            if (ReviewingComments)
            {
                foreach (var e in review)
                    if (e.after != null && e.before.Pattern != null) yield return (e.before, e.after);
                yield break;
            }
            if (!DiffLive || change.notes == null) yield break;
            var now = Chosen >= 0 ? change.NotesNow() : afterNotes;
            if (now != null) yield return (change, now);
            if (accompanyBefore == null) yield break;
            for (int k = 0; k < accompanyBefore.Count; k++)
            {
                var part = Chosen >= 0 ? accompanyBefore[k].NotesNow() : afterParts != null && k < afterParts.Count ? afterParts[k] : null;
                if (part != null) yield return (accompanyBefore[k], part);
            }
        }

        /// <summary>依頼前と今の差分（採用した項目を除く）。</summary>
        NoteDiff Diff(AiChange before, List<RollNote> now)
        {
            int ch = before.request.scope.channel;
            var d = before.NoteChanges(now);
            d.added.RemoveAll(n => accepted.Contains(new AiDiffItem(AiDiffKind.Added, after: n, channel: ch).Key));
            d.removed.RemoveAll(n => accepted.Contains(new AiDiffItem(AiDiffKind.Removed, n, channel: ch).Key));
            d.changed.RemoveAll(x => accepted.Contains(new AiDiffItem(AiDiffKind.Changed, x.before, x.after, ch).Key));
            return d;
        }

        /// <summary>パターン pattern・チャンネル ch に見せるノートの差分。無ければ null。</summary>
        public NoteDiff ShownNoteDiff(int pattern, int ch)
        {
            foreach (var (before, now) in NoteSources())
                if (before.request.scope.pattern == pattern && before.request.scope.channel == ch) return Diff(before, now);
            return null;
        }

        /// <summary>いま表示中のパターンで差分の印を付けるセル（(チャンネル, 行) → 種類）。無ければ null。</summary>
        public Dictionary<(int ch, int row), AiDiffKind> DiffRows()
        {
            Dictionary<(int, int), AiDiffKind> rows = null;
            foreach (var (before, now) in NoteSources())
            {
                if (before.request.scope.pattern != State.patternIndex) continue;
                int ch = before.request.scope.channel;
                var d = Diff(before, now);
                if (d.IsEmpty) continue;
                rows ??= new Dictionary<(int, int), AiDiffKind>();
                foreach (var n in d.added) rows[(ch, n.start)] = AiDiffKind.Added;
                foreach (var n in d.removed) rows[(ch, n.start)] = AiDiffKind.Removed;
                foreach (var x in d.changed) rows[(ch, x.before.start)] = AiDiffKind.Changed;
            }
            return rows;
        }

        /// <summary>表示中のパターンの (ch, row) で、依頼前に鳴っていた音（消した・変えた音のとき）。</summary>
        public bool DiffBefore(int ch, int row, out RollNote before)
        {
            before = default;
            var d = ShownNoteDiff(State.patternIndex, ch);
            if (d == null) return false;
            foreach (var n in d.removed)
                if (n.start == row)
                {
                    before = n;
                    return true;
                }
            foreach (var x in d.changed)
                if (x.before.start == row)
                {
                    before = x.before;
                    return true;
                }
            return false;
        }

        /// <summary>チャンネル ch のノートの差分を出している依頼前（無ければ null）。</summary>
        AiChange SourceOf(int ch) => NoteSources().Select(x => x.before).FirstOrDefault(c => c.request.scope.channel == ch);

        // ---- ミックス・マスター・音色・構成アレンジ：比べる相手 -----------------------------------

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
        /// 順序表の差分（構成アレンジ・セクションの依頼）。依頼前と案を (パターン, 移調) の並びで突き合わせ、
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

        /// <summary>変更欄の項目（チャンネル・行の順。コメントの直しの確認中は対応したチャンネルぶん）。</summary>
        public List<AiDiffItem> ChangeItems()
        {
            var items = new List<AiDiffItem>();
            if (!ReviewingComments)
            {
                if (!DiffLive) return items;
                if (!ClaudePrompt.IsNoteTarget(change.request.target))
                {
                    if (!accepted.Contains(new AiDiffItem(AiDiffKind.Whole).Key)) items.Add(new AiDiffItem(AiDiffKind.Whole));
                    return items;
                }
                if (change.chords != null && ChordsAfter != null && ChordsAfter != change.chords && !accepted.Contains(new AiDiffItem(AiDiffKind.Chords).Key))
                    items.Add(new AiDiffItem(AiDiffKind.Chords));
            }
            foreach (var (before, now) in NoteSources())
            {
                int ch = before.request.scope.channel;
                var d = Diff(before, now);
                items.AddRange(d.added.Select(n => new AiDiffItem(AiDiffKind.Added, after: n, channel: ch)));
                items.AddRange(d.removed.Select(n => new AiDiffItem(AiDiffKind.Removed, n, channel: ch)));
                items.AddRange(d.changed.Select(x => new AiDiffItem(AiDiffKind.Changed, x.before, x.after, ch)));
            }
            items.Sort((a, b) => a.channel != b.channel ? a.channel.CompareTo(b.channel) : a.Row.CompareTo(b.Row));
            return items;
        }

        /// <summary>表示中のパターンの小節 bar・チャンネル ch にある変更（小節の右クリックで採用 / 却下する）。</summary>
        public List<AiDiffItem> BarItems(int bar, int ch)
        {
            int rpb = s.Song.BarRows;
            var src = SourceOf(ch);
            if (src == null || src.request.scope.pattern != State.patternIndex) return new List<AiDiffItem>();
            return ChangeItems().FindAll(it => it.IsNote && it.channel == ch && it.Row / rpb == bar);
        }

        /// <summary>小節 bar・チャンネル ch の変更をまとめて採用する。</summary>
        public bool AcceptBar(int bar, int ch)
        {
            var its = BarItems(bar, ch);
            if (its.Count == 0) return false;
            foreach (var it in its) accepted.Add(it.Key);
            if (!ReviewDecided()) s.NotifyChanged();
            return true;
        }

        /// <summary>小節 bar・チャンネル ch の変更をまとめて依頼前に戻す（1 回の Undo）。</summary>
        public bool RejectBar(int bar, int ch) => RejectNotes(BarItems(bar, ch));

        /// <summary>変更欄の 1 行の文面（消えた側は取り消し線）。</summary>
        public string DiffLabel(in AiDiffItem it)
        {
            var kind = it.channel >= 0 ? s.Song.Kind(it.channel) : ChannelKind.Pulse;
            string head = ReviewingComments && it.channel >= 0 ? s.Song.ChannelName(it.channel) + "  " : "";
            string N(RollNote n) => NoteText.Format(n.cell.note, kind);
            string L(RollNote n) => Loc.T($"{n.length} 行", $"{n.length} rows");
            switch (it.kind)
            {
                case AiDiffKind.Added: return head + Loc.T($"＋ 行 {it.Row:X2}  {N(it.after)}（{L(it.after)}）", $"+ Row {it.Row:X2}  {N(it.after)} ({L(it.after)})");
                case AiDiffKind.Removed: return head + Loc.T($"－ 行 {it.Row:X2}  <s>{N(it.before)}</s>", $"- Row {it.Row:X2}  <s>{N(it.before)}</s>");
                case AiDiffKind.Changed:
                {
                    string what = it.before.pitch != it.after.pitch || it.before.cell.note != it.after.cell.note ? $"<s>{N(it.before)}</s> → {N(it.after)}" : N(it.after);
                    if (it.before.length != it.after.length) what += Loc.T($"  長さ {it.before.length}→{it.after.length}", $"  length {it.before.length}→{it.after.length}");
                    if (it.before.cell.instrument != it.after.cell.instrument) what += Loc.T("  楽器", "  instrument");
                    if (it.before.cell.volume != it.after.cell.volume) what += Loc.T("  音量", "  volume");
                    if (!AiChange.SameFx(it.before.cell, it.after.cell)) what += Loc.T("  エフェクト", "  effect");
                    return head + Loc.T($"～ 行 {it.Row:X2}  ", $"~ Row {it.Row:X2}  ") + what;
                }
                case AiDiffKind.Chords:
                    return Loc.T("コード  ", "Chords  ") + $"<s>{Blank(ChordsBefore)}</s> → {Blank(ChordsAfter)}";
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
                case AiTarget.Structure: return Loc.T("構成アレンジ（順序表）", "Rearrangement (order list)");
                case AiTarget.Instrument: return Loc.T($"音色 #{change.instrument:X2}", $"Sound #{change.instrument:X2}");
                default: return Loc.T("変更", "Change");
            }
        }

        /// <summary>この項目を採用する（印を消すだけで、曲はそのまま）。</summary>
        public void Accept(in AiDiffItem it)
        {
            accepted.Add(it.Key);
            if (!ReviewDecided()) s.NotifyChanged();
        }

        /// <summary>その項目の行へカーソルを移す（ほかのパターンならそのパターンと順序表の位置も）。</summary>
        public void GoToChange(in AiDiffItem it)
        {
            if (it.Row < 0 || SourceOf(it.channel) is not AiChange src) return;
            int pi = src.request.scope.pattern;
            if (State.patternIndex != pi)
            {
                s.SelectPattern(pi);
                int oi = s.Song.order.IndexOf(pi);
                if (oi >= 0) State.orderIndex = oi;
            }
            s.SetCursor(it.Row, it.channel, 0);
        }

        /// <summary>この項目を今却下できるか（コメントの直しの確認中はいつでも、ほかは案を書き込んでいるとき）。</summary>
        public bool CanReject(in AiDiffItem it) => !Busy && (ReviewingComments || Chosen >= 0);

        /// <summary>すべて採用：差分の表示と変更欄を閉じる（別の案を選ぶとまた出る）。コメントの直しは確認を終える。</summary>
        public void AcceptAllChanges()
        {
            if (ReviewingComments)
            {
                ClearReview();
                SetStatus(Loc.T("コメントの直しの確認が終わりました", "Comment fix review finished"), false);
                return;
            }
            if (!DiffLive) return;
            diffClosed = true;
            SetStatus(Loc.T("変更をすべて採用しました", "Accepted all changes"), false);
        }

        /// <summary>
        /// この項目を却下する：ノートはその 1 音だけ依頼前に戻し、コードは依頼前のコードに、まとめての項目は依頼前に戻す（1 回の Undo）。
        /// 案を書き込んでいるとき（コメントの直しは確認中ずっと）だけ。
        /// </summary>
        public bool Reject(in AiDiffItem it)
        {
            if (it.IsNote) return RejectNotes(new List<AiDiffItem> { it });
            if (!CanReject(it) || ReviewingComments || !CanWriteBack() || !s.CanEdit()) return false;
            if (it.kind == AiDiffKind.Whole) return Choose(-1);
            var p = change.Pattern;
            s.ModifySong("AI Reject", _ => p.chords = change.chords);
            SnapAfter();
            SetStatus(Loc.T("1 件を依頼前に戻しました", "Reverted one change to before the request"), false);
            return true;
        }

        /// <summary>
        /// 同じチャンネルのノートの項目を依頼前に戻す（1 回の Undo）。戻す音の長さの内側に始まる、まだ決めていない
        /// Claude の足した音も一緒に下げる（残すと戻した音がそこで切れて、戻らない）。
        /// </summary>
        bool RejectNotes(List<AiDiffItem> items)
        {
            bool reviewing = ReviewingComments;
            if (items.Count == 0 || !CanReject(items[0]) || (!reviewing && !CanWriteBack())) return false;
            int ch = items[0].channel;
            var src = SourceOf(ch);
            var list = src?.NotesNow();
            if (list == null || !s.CanEdit()) return false;
            var restored = items.Where(it => it.kind != AiDiffKind.Added).Select(it => it.before).ToList();
            var drop = new HashSet<int>(items.Select(it => it.Row));
            foreach (var it in ChangeItems())
                if (it.kind == AiDiffKind.Added && it.channel == ch && restored.Any(b => it.Row > b.start && it.Row < b.End))
                    drop.Add(it.Row);
            List<RollNote> Revert(IEnumerable<RollNote> notes)
            {
                var l = notes.Where(n => !drop.Contains(n.start)).Concat(restored).ToList();
                l.Sort((a, b) => a.start.CompareTo(b.start));
                return l;
            }
            var sc = src.request.scope;
            // 確認中は比べる相手（書き終えた姿）も同じように戻す
            var entry = reviewing ? review.Find(e => e.before == src) : null;
            if (entry != null) entry.after = RollNotes.Normalize(Revert(entry.after), sc.from, sc.to);
            roll.ReplaceRange(reviewing ? "Reject Comment Fix" : "AI Reject", sc.pattern, sc.channel, sc.from, sc.to, Revert(list),
                restored.Select(n => n.start));
            if (reviewing)
            {
                ReviewDecided();
                return true;
            }
            SnapAfter();
            SetStatus(items.Count == 1 ? Loc.T("1 件を依頼前に戻しました", "Reverted one change to before the request")
                : Loc.T($"{items.Count} 件を依頼前に戻しました", $"Reverted {items.Count} changes to before the request"), false);
            return true;
        }

        /// <summary>案を書き戻せるか（曲・書き込み先が依頼のときのまま）。だめなら理由を出す。</summary>
        bool CanWriteBack()
        {
            if (change == null) return false;
            string why = Mismatch();
            if (why == null) return true;
            SetStatus(why, true);
            return false;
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
                SetStatus(Loc.T($"依頼前を鳴らしています（Tab で{CandidateLabel(back)}へ）", $"Playing the version before the request (Tab: back to {CandidateLabel(back)})"), false);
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
            SetStatus(Loc.T($"{CandidateLabel(Chosen)}を鳴らしています（Tab で依頼前へ）", $"Playing {CandidateLabel(Chosen)} (Tab: before the request)"), false);
            return true;
        }
    }
}
