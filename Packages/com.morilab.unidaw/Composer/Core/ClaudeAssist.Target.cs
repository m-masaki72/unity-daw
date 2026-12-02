namespace UniDAW.Composer
{
    // 頼む場所の決め方：パート（ノート）は AI 編集範囲だけ。範囲が無ければノートの依頼は送れない。
    // AI 編集範囲は小節単位・1 チャンネル・1 パターン（アレンジでは 1 エントリ）。カーソルを動かしても残る。
    // 追従は下ゾーンで開いている画面（ミキサー・Master・楽器）に合う「できること」を勧めるだけで、勝手には切り替えない。
    public sealed partial class ClaudeAssist
    {
        Song rangeSong;
        int rangePattern, rangeOrder, rangeCh, rangeFrom, rangeTo, rangeRemovals;
        bool rangeOn;

        /// <summary>AI 編集範囲があるか（範囲を作ったパターン・チャンネルがまだあり、パターンを消していない）。</summary>
        public bool HasRange => rangeOn && rangeSong == s.Song && s.Song != null && rangeRemovals == s.PatternRemovals
                                && s.Song.GetPattern(rangePattern) != null && rangeCh >= 0 && rangeCh < s.Song.Channels;

        /// <summary>AI 編集範囲（小節。toBar は含まない）。無ければ false。</summary>
        public bool RangeBars(out int pattern, out int channel, out int fromBar, out int toBar)
        {
            pattern = rangePattern;
            channel = rangeCh;
            int n = HasRange ? BarCount(rangePattern, rangeCh) : 0;
            fromBar = System.Math.Min(rangeFrom, System.Math.Max(0, n - 1));
            toBar = System.Math.Max(fromBar + 1, System.Math.Min(rangeTo, n));
            return HasRange;
        }

        /// <summary>AI 編集範囲を作ったエントリ（順序表が変わって合わなくなったら、そのパターンの最初のエントリ）。</summary>
        public int RangeOrder
        {
            get
            {
                var order = s.Song?.order;
                if (order == null) return -1;
                if (rangeOrder >= 0 && rangeOrder < order.Count && order[rangeOrder] == rangePattern) return rangeOrder;
                return order.IndexOf(rangePattern);
            }
        }

        /// <summary>パターン pattern のチャンネル ch の小節数（端の半端な小節も 1 つ）。</summary>
        public int BarCount(int pattern, int ch)
        {
            var p = s.Song?.GetPattern(pattern);
            if (p == null || ch < 0 || ch >= s.Song.Channels) return 0;
            int rpb = System.Math.Max(1, s.Song.BarRows);
            return (p.TrackLength(ch) + rpb - 1) / rpb;
        }

        /// <summary>AI 編集範囲を小節 fromBar〜toBar（toBar は含まない）にする。order は文脈に使うエントリ（-1 なら今のエントリか、そのパターンの最初）。</summary>
        public void SetRange(int pattern, int ch, int fromBar, int toBar, int order = -1)
        {
            int n = BarCount(pattern, ch);
            if (n <= 0) return;
            if (toBar < fromBar) (fromBar, toBar) = (toBar, fromBar);
            fromBar = System.Math.Max(0, System.Math.Min(fromBar, n - 1));
            toBar = System.Math.Max(fromBar + 1, System.Math.Min(toBar, n));
            if (order < 0) order = State.patternIndex == pattern ? State.orderIndex : -1;
            if (HasRange && rangePattern == pattern && rangeCh == ch && rangeFrom == fromBar && rangeTo == toBar && rangeOrder == order) return;
            rangeSong = s.Song;
            rangeRemovals = s.PatternRemovals;
            rangePattern = pattern;
            rangeOrder = order;
            rangeCh = ch;
            rangeFrom = fromBar;
            rangeTo = toBar;
            rangeOn = true;
            s.NotifyChanged();
        }

        /// <summary>AI 編集範囲を消す。</summary>
        public void ClearRange()
        {
            if (!rangeOn) return;
            rangeOn = false;
            s.NotifyChanged();
        }

        /// <summary>AI 編集範囲を行の範囲にしたもの（無ければ false）。</summary>
        bool RangeScope(out AiScope scope)
        {
            scope = AiScope.Whole;
            if (!RangeBars(out int p, out int ch, out int f, out int t)) return false;
            int rpb = s.Song.BarRows;
            int tl = s.Song.GetPattern(p).TrackLength(ch);
            scope = AiScope.Track(p, RangeOrder, ch, f * rpb, System.Math.Min(t * rpb, tl));
            return true;
        }

        /// <summary>パート・音色を頼む場所：AI 編集範囲があればそれ、無ければカーソルのチャンネル（行の範囲は空）。</summary>
        public AiScope PartScope => RangeScope(out var sc) ? sc : AiScope.Track(State.patternIndex, State.orderIndex, State.cursorCh, 0, 0);

        /// <summary>
        /// 下ゾーンで開いている画面に合う「できること」（<see cref="AiAction.All"/> の添字）。
        /// 今と同じ・返答待ち・合う画面が無いときは -1。
        /// </summary>
        public int SuggestedAction
        {
            get
            {
                if (Busy || !State.lowerOpen) return -1;
                AiTarget t;
                switch (State.lowerTab)
                {
                    case LowerTab.Mixer: t = AiTarget.Mix; break;
                    case LowerTab.Master: t = AiTarget.Master; break;
                    case LowerTab.Instrument: t = AiTarget.Instrument; break;
                    default: return -1;
                }
                return State.aiTarget == t ? -1 : AiAction.Find(t, -1);
            }
        }

        /// <summary>依頼欄の言葉を、頼む場所の頭の小節（範囲が無ければカーソルの小節）へコメントとして残す（あとで「全部 Claude に直してもらう」でまとめて頼む）。</summary>
        public bool SaveAsComment()
        {
            var song = s.Song;
            if (song == null || !ClaudePrompt.IsNoteTarget(State.aiTarget)) return false;
            var sc = PartScope;
            int bar = (HasRange ? sc.from : State.cursorRow) / song.BarRows;
            if (!CommentCommands.Add(s, sc.pattern, bar, sc.channel, State.aiPrompt)) return false;
            State.aiPrompt = "";
            SetStatus(Loc.T($"{CommentCommands.Where(song, bar, sc.channel)} にコメントとして残しました。小節コメントの「全部 Claude に直してもらう」でまとめて頼めます",
                $"Saved as a comment on {CommentCommands.Where(song, bar, sc.channel)}. Use \"Have Claude address all\" under Bar Comments to ask later"), false);
            return true;
        }
    }
}
