using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace UniDAW.Composer
{
    // 小節コメントの「全部対応」と差分レビュー、小節単位の固定・範囲指定。
    // 全部対応：今のパターンの未対応コメントをチャンネルごとにまとめ、コメントの無い小節を固定して順に頼む。
    // 書き終えたら依頼前と比べ、変わった小節×チャンネルごとに採用 / 却下できる（却下は依頼前のセルに戻す）。
    public sealed partial class ClaudeAssist
    {
        Song commentSong;
        int commentPattern, commentNext, commentSkipped;
        List<int> commentChannels;
        HashSet<int> commentBars;

        // 差分レビュー：依頼前のパターンと、まだ決めていない小節×チャンネル
        Song reviewSong;
        int reviewPattern = -1;
        Pattern reviewBefore;
        readonly List<(int bar, int ch)> reviewItems = new List<(int bar, int ch)>();

        /// <summary>コメントの全部対応の途中か。</summary>
        public bool AddressingComments { get; private set; }

        /// <summary>全部対応の進み具合（表示用）。</summary>
        public string CommentProgress => !AddressingComments || commentChannels == null ? "" :
            Loc.T($"コメント対応 {commentNext}/{commentChannels.Count} チャンネル済み", $"Comments: {commentNext}/{commentChannels.Count} channels done") +
            (Busy ? Loc.T("（考えています）", " (thinking)") : Loc.T("（止まっています。もう一度押すと続きから）", " (stopped; press again to resume)"));

        // ---- 小節の固定と範囲（ルーラー・行番号の右クリックから）

        string lockCacheText;
        HashSet<int> lockCache = new HashSet<int>();

        /// <summary>依頼欄の「書き換えない小節」で固定された小節（0 始まり）。</summary>
        HashSet<int> LockedBarsSetting()
        {
            if (State.aiLockBars != lockCacheText)
            {
                lockCacheText = State.aiLockBars;
                lockCache = ClaudePrompt.ParseBars(lockCacheText);
            }
            return lockCache;
        }

        public bool IsBarLocked(int bar) => LockedBarsSetting().Contains(bar);

        /// <summary>小節の固定を切り替える（「書き換えない小節」の欄も書き換わる）。</summary>
        public void ToggleBarLock(int bar)
        {
            if (bar < 0) return;
            var set = new HashSet<int>(LockedBarsSetting());
            if (!set.Add(bar)) set.Remove(bar);
            SetLockBars(FormatBars(set));
        }

        public void ClearBarLocks() => SetLockBars("");

        /// <summary>0 始まりの小節の集合を "1, 3-4" の形（1 始まり）にする。</summary>
        public static string FormatBars(IEnumerable<int> bars)
        {
            var list = bars.Where(b => b >= 0).Distinct().OrderBy(b => b).ToList();
            var parts = new List<string>();
            for (int i = 0; i < list.Count;)
            {
                int j = i;
                while (j + 1 < list.Count && list[j + 1] == list[j] + 1) j++;
                parts.Add(j > i ? $"{list[i] + 1}-{list[j] + 1}" : $"{list[i] + 1}");
                i = j + 1;
            }
            return string.Join(", ", parts);
        }

        /// <summary>小節 from〜to（0 始まり・両端含む）を依頼の範囲にする：カーソルを頭へ、長さをその小節数に。</summary>
        public void ScopeBars(int from, int to, int ch)
        {
            var song = s.Song;
            if (song == null || s.CurrentPattern == null) return;
            if (to < from) (from, to) = (to, from);
            int rpb = RowsPerBar;
            roll.ClearSelection();
            State.assistRows = Math.Max(1, (to - from + 1) * rpb);
            if (State.aiTarget != AiTarget.Melody && State.aiTarget != AiTarget.MelodyAndChords && State.aiTarget != AiTarget.Chords)
                State.aiTarget = AiTarget.Melody;
            s.SetCursor(Math.Max(0, from) * rpb, ch, 0);
            s.ShowRightTab(RightTab.Assist);
        }

        // ---- 全部対応

        /// <summary>今のパターンの未対応コメントを、チャンネルごとに Claude に直してもらう（止まっていたら続きから）。</summary>
        public bool AddressComments()
        {
            var song = s.Song;
            var p = s.CurrentPattern;
            if (song == null || p == null || Busy || !s.CanEdit()) return false;
            if (AddressingComments && commentSong == song && State.patternIndex == commentPattern) return CommentNext();
            var open = p.comments.Where(c => c != null && !c.resolved && c.channel >= 0 && c.channel < song.Channels).ToList();
            if (open.Count == 0)
            {
                SetStatus(Loc.T("未対応のコメントがありませんわ。小節を右クリックしてコメントを付けてくださいまし", "No open comments. Right-click a bar to add one"), true);
                return false;
            }
            if (Drafting) EndDraft(null, false);
            commentSong = song;
            commentPattern = State.patternIndex;
            commentChannels = open.Select(c => c.channel).Distinct().OrderBy(c => c).ToList();
            commentNext = 0;
            commentSkipped = 0;
            AddressingComments = true;
            // 前のレビューは決めずに残っていた分を採用扱いにして、新しく比べ直す
            reviewSong = song;
            reviewPattern = commentPattern;
            reviewBefore = p.Clone();
            reviewItems.Clear();
            return CommentNext();
        }

        bool CommentNext()
        {
            var song = s.Song;
            if (song != commentSong || commentPattern >= song.patterns.Count)
            {
                EndComments(Loc.T("曲かパターンが変わったので、コメント対応を止めましたわ", "The song or pattern changed, so the comment pass was stopped"), true);
                return false;
            }
            var p = song.patterns[commentPattern];
            int rpb = RowsPerBar;
            while (commentNext < commentChannels.Count)
            {
                int c = commentChannels[commentNext];
                bool usable = !IsChannelLocked(c) && song.Kind(c) != ChannelKind.Dpcm &&
                              OpenAt(p, c).Any(x => x.bar * rpb < p.TrackLength(c));
                if (usable) break;
                commentSkipped++;
                commentNext++;
            }
            if (commentNext >= commentChannels.Count)
            {
                EndComments(null, false);
                return true;
            }
            int ch = commentChannels[commentNext];
            int tl = p.TrackLength(ch), bars = (tl + rpb - 1) / rpb;
            var open = OpenAt(p, ch).Where(x => x.bar < bars).OrderBy(x => x.bar).ToList();
            commentBars = new HashSet<int>(open.Select(x => x.bar));
            var locked = new HashSet<int>(Enumerable.Range(0, bars).Where(b => !commentBars.Contains(b)));
            s.SelectPattern(commentPattern);
            State.cursorCh = ch;
            State.cursorRow = open[0].bar * rpb;
            State.Clamp();
            roll.ClearSelection();
            string text = "Address the composer's bar comments listed below.";
            return Dispatch(song, new AiRequest
            {
                target = AiTarget.Melody, scope = AiScope.Track(commentPattern, State.orderIndex, ch, 0, tl), text = text,
                context = CommentSection(song, ch, open, rpb), lockBars = locked, written = CommentWritten,
            });
        }

        static IEnumerable<BarComment> OpenAt(Pattern p, int ch) =>
            p.comments.Where(c => c != null && !c.resolved && c.channel == ch);

        /// <summary>依頼文に添えるコメントの一覧。</summary>
        static string CommentSection(Song song, int ch, List<BarComment> open, int rpb)
        {
            var sb = new StringBuilder();
            sb.AppendLine("## Bar comments from the composer");
            sb.AppendLine($"Rewrite only the commented bars of {ClaudePrompt.PartNameEn(song, ch)} part (ch{ch} {song.ChannelName(ch)}) so that every comment is addressed. " +
                          "Every other bar is locked: its notes stay as they are, so make the rewritten bars connect smoothly with them.");
            foreach (var c in open)
                sb.AppendLine($"- bar {c.bar + 1} (rows {c.bar * rpb}-{(c.bar + 1) * rpb - 1}): {c.text.Replace('\n', ' ')}");
            sb.AppendLine("In each candidate's comment, say briefly what you changed in each bar.");
            return sb.ToString();
        }

        /// <summary>1 チャンネル分が書き込めた：そのコメントを済みにして（Claude のひとことを添える）次へ。</summary>
        void CommentWritten()
        {
            if (!AddressingComments) return;
            int ch = commentChannels[commentNext], pi = commentPattern;
            var bars = commentBars;
            string reply = Chosen >= 0 && Chosen < candidates.Count ? candidates[Chosen].comment ?? "" : "";
            s.ModifySong("Resolve Comments", song =>
            {
                foreach (var c in song.patterns[pi].comments)
                    if (c != null && !c.resolved && c.channel == ch && bars.Contains(c.bar))
                    {
                        c.resolved = true;
                        c.reply = reply;
                    }
            });
            commentNext++;
            CommentNext();
        }

        void EndComments(string message, bool error)
        {
            if (!AddressingComments) return;
            AddressingComments = false;
            commentChannels = null;
            BuildReview();
            if (message == null)
            {
                int n = reviewItems.Count;
                message = Loc.T($"コメントに対応しましたわ。変わった小節が {n} 箇所あります。差分を見て採用 / 却下してくださいまし", $"Comments addressed. {n} bar(s) changed; review the diff and accept or reject each") +
                          (commentSkipped > 0 ? Loc.T($"（固定中などで飛ばしたチャンネル {commentSkipped}）", $" ({commentSkipped} channel(s) skipped: locked or not writable)") : "");
            }
            SetStatus(message, error);
        }

        // ---- 差分レビュー

        /// <summary>依頼前と今を比べ、行の中身が変わった小節×チャンネルを並べる。</summary>
        void BuildReview()
        {
            reviewItems.Clear();
            var now = ReviewTarget();
            if (now == null) return;
            int rpb = RowsPerBar;
            for (int ch = 0; ch < now.tracks.Length; ch++)
                for (int bar = 0; bar * rpb < now.length; bar++)
                    if (BarDiffers(reviewBefore, now, bar, ch, rpb)) reviewItems.Add((bar, ch));
        }

        /// <summary>
        /// 小節の鳴り方が変わったか。楽器はセルの値ではなく鳴る楽器で比べる（先頭の楽器の補完や、
        /// 場所の変化点だけの違いで関係ない小節を並べない。後ろのノートの楽器が変われば、そのノートの小節で拾う）。
        /// </summary>
        static bool BarDiffers(Pattern a, Pattern b, int bar, int ch, int rpb)
        {
            for (int r = bar * rpb; r < Math.Min(a.length, (bar + 1) * rpb); r++)
            {
                var x = a.tracks[ch].cells[r];
                var y = b.tracks[ch].cells[r];
                if (x.HasNote && InstrumentPlace.SoundingAt(a.tracks[ch], r) != InstrumentPlace.SoundingAt(b.tracks[ch], r)) return true;
                x.instrument = y.instrument;
                x.instrumentOnce = y.instrumentOnce;
                if (!x.ContentEquals(y)) return true;
            }
            return false;
        }

        /// <summary>レビュー中のパターン（形が変わっていたら null：もう比べられない）。</summary>
        Pattern ReviewTarget()
        {
            var song = s.Song;
            if (reviewBefore == null || song != reviewSong || reviewPattern < 0 || reviewPattern >= song.patterns.Count) return null;
            var p = song.patterns[reviewPattern];
            return p != null && p.length == reviewBefore.length && p.tracks.Length == reviewBefore.tracks.Length ? p : null;
        }

        bool ReviewLive => reviewItems.Count > 0 && !AddressingComments && ReviewTarget() != null;

        /// <summary>まだ決めていない小節×チャンネル（レビュー中でなければ空）。</summary>
        public IReadOnlyList<(int bar, int ch)> ReviewItems => ReviewLive ? reviewItems : (IReadOnlyList<(int bar, int ch)>)Array.Empty<(int, int)>();

        /// <summary>今表示中のパターンがレビュー中なら依頼前の姿（差分の表示用）。違えば null。</summary>
        public Pattern ReviewBase => ReviewLive && State.patternIndex == reviewPattern ? reviewBefore : null;

        /// <summary>確認待ちの直しがあるパターンの名前。</summary>
        public string ReviewPatternName => ReviewTarget()?.name ?? "";

        public bool InReview(int bar, int ch) => ReviewBase != null && reviewItems.Contains((bar, ch));

        /// <summary>この小節×チャンネルの直しを採用する（曲はそのまま、レビューから外す）。</summary>
        public bool AcceptBar(int bar, int ch)
        {
            if (!ReviewLive || !reviewItems.Remove((bar, ch))) return false;
            ReviewDecided();
            return true;
        }

        /// <summary>この小節×チャンネルを依頼前に戻す（1 回の Undo）。</summary>
        public bool RejectBar(int bar, int ch)
        {
            if (!ReviewLive || !reviewItems.Contains((bar, ch)) || !s.CanEdit()) return false;
            Restore(new[] { (bar, ch) }, "Reject Comment Fix");
            reviewItems.Remove((bar, ch));
            ReviewDecided();
            return true;
        }

        public bool AcceptAll()
        {
            if (!ReviewLive) return false;
            reviewItems.Clear();
            ReviewDecided();
            return true;
        }

        public bool RejectAll()
        {
            if (!ReviewLive || !s.CanEdit()) return false;
            Restore(reviewItems.ToList(), "Reject Comment Fixes");
            reviewItems.Clear();
            ReviewDecided();
            return true;
        }

        void Restore(IList<(int bar, int ch)> items, string undo)
        {
            int rpb = RowsPerBar, pi = reviewPattern;
            var before = reviewBefore;
            s.ModifySong(undo, song =>
            {
                var p = song.patterns[pi];
                foreach (var (bar, ch) in items)
                    for (int r = bar * rpb; r < Math.Min(p.length, (bar + 1) * rpb); r++)
                        p.tracks[ch].cells[r] = before.tracks[ch].cells[r];
            });
        }

        void ReviewDecided()
        {
            if (reviewItems.Count == 0)
            {
                reviewBefore = null;
                SetStatus(Loc.T("差分のレビューが終わりましたわ", "Diff review finished"), false);
            }
            else s.NotifyChanged();
        }
    }
}
