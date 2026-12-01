using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace UniDAW.Composer
{
    // 小節コメントの「全部対応」と、その直しの確認、小節単位の固定・範囲指定。
    // 全部対応：今のパターンの未対応コメントをチャンネルごとにまとめ、コメントの無い小節を固定して順に頼む。
    // 書き終えたら、対応したチャンネルごとの依頼前（AiChange）と書き終えた姿を控え、その 2 つの差分を案と同じ変更欄・差分の印で採用 / 却下する。
    // 確認中の手直しは差分に出さない（比べる相手は控えた姿で、却下したときだけ同じように書き換える）。
    public sealed partial class ClaudeAssist
    {
        Song commentSong;
        int commentPattern, commentNext, commentSkipped;
        List<int> commentChannels;
        HashSet<int> commentBars;

        // 直しの確認：対応したチャンネルごとの依頼前（トラック全体）と書き終えた姿
        sealed class ReviewEntry
        {
            public AiChange before;
            public List<RollNote> after;
        }

        readonly List<ReviewEntry> review = new List<ReviewEntry>();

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
            int rpb = s.Song.BarRows;
            Unpin();
            roll.ClearSelection();
            State.assistRows = Math.Max(1, (to - from + 1) * rpb);
            if (!ClaudePrompt.IsNoteTarget(State.aiTarget)) State.aiTarget = AiTarget.Melody;
            s.SetCursor(Math.Max(0, from) * rpb, ch, 0);
            s.ShowRightTab(RightTab.Assist);
        }

        // ---- 全部対応

        /// <summary>今のパターンの未対応コメントを、チャンネルごとに Claude に直してもらう（止まっていたら続きから）。</summary>
        public bool AddressComments()
        {
            var song = s.Song;
            var p = s.CurrentPattern;
            if (song == null || p == null || Busy || !Enabled || !s.CanEdit()) return false;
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
            // 前の確認で決めずに残っていた分は採用扱いにして、新しく比べ直す
            ClearReview();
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
            int rpb = s.Song.BarRows;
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
            // 依頼前（返答が届いたときに控えたもの）と書き終えた姿を確認用に残す（書き込まなかった・飛ばしたチャンネルは出ない）
            if (change != null && change.notes != null && change.request.scope.pattern == pi && change.request.scope.channel == ch)
            {
                review.RemoveAll(e => e.before.request.scope.channel == ch);
                review.Add(new ReviewEntry { before = change, after = change.NotesNow() });
            }
            commentNext++;
            CommentNext();
        }

        void EndComments(string message, bool error)
        {
            if (!AddressingComments) return;
            AddressingComments = false;
            commentChannels = null;
            // 直しは対応したチャンネルぶんまとめて変更欄に並べる（最後のチャンネルの案は残さない：切り替えると直しの確認と食い違う）
            candidates.Clear();
            Chosen = -1;
            ResetDiff();
            if (ChangeItems().Count == 0) review.Clear();
            if (message == null)
            {
                int n = ChangeItems().Count;
                message = Loc.T($"コメントに対応しましたわ。変わった音が {n} 箇所あります。差分を見て採用 / 却下してくださいまし", $"Comments addressed. {n} note change(s); review the diff and accept or reject each") +
                          (commentSkipped > 0 ? Loc.T($"（固定中などで飛ばしたチャンネル {commentSkipped}）", $" ({commentSkipped} channel(s) skipped: locked or not writable)") : "");
            }
            SetStatus(message, error);
        }

        // ---- 直しの確認

        /// <summary>コメントの直しを確認中か（変更欄にはチャンネルごとのノートの差分が並ぶ）。</summary>
        public bool ReviewingComments => !AddressingComments && review.Count > 0 && review[0].before.song == s.Song;

        void ClearReview() => review.Clear();

        /// <summary>差分の項目を決めた後：確認中で残りが無くなれば終わる。終えて表示を更新したら true。</summary>
        bool ReviewDecided()
        {
            if (!ReviewingComments || ChangeItems().Count > 0) return false;
            ClearReview();
            SetStatus(Loc.T("コメントの直しの確認が終わりましたわ", "Comment fix review finished"), false);
            return true;
        }
    }
}
