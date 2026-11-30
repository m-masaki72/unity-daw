namespace UniDAW.Composer
{
    // 頼む場所の決め方：ピン留め ＞ 返答待ちの依頼 ＞ カーソル（追従）。
    // ピン留めはパート・音色の場所（パターン・チャンネル・行の範囲）をカーソルから切り離す。
    // 追従は下ゾーンで開いている画面（ミキサー・Master・楽器）に合う「できること」を勧めるだけで、勝手には切り替えない。
    public sealed partial class ClaudeAssist
    {
        Song pinSong;
        AiScope pin;
        bool pinOn;

        static bool Pinnable(AiArea a) => a == AiArea.Part || a == AiArea.Sound;

        /// <summary>ピン留めが効いているか（パート・音色の対象で、留めたパターン・チャンネルがまだある）。</summary>
        public bool Pinned => pinOn && pinSong == s.Song && s.Song != null && Pinnable(Action.area)
                              && s.Song.GetPattern(pin.pattern) != null && pin.channel >= 0 && pin.channel < s.Song.Channels;

        /// <summary>ピン留めを切り替える（今のカーソル・選択の場所を留める）。</summary>
        public void TogglePin()
        {
            if (Pinned) pinOn = false;
            else if (s.Song != null && State.CurrentPattern != null && Pinnable(Action.area))
            {
                pin = CursorScope();
                pinSong = s.Song;
                pinOn = true;
            }
            s.NotifyChanged();
        }

        void Unpin() => pinOn = false;

        /// <summary>カーソル（と選択）から作る場所。</summary>
        AiScope CursorScope()
        {
            NoteScope(out int from, out int to, out _);
            return AiScope.Track(State.patternIndex, State.orderIndex, State.cursorCh, from, to);
        }

        /// <summary>パート・音色を頼む場所：ピン留めがあればそれ、無ければカーソル・選択から。</summary>
        public AiScope PartScope => Pinned ? ClampedPin() : CursorScope();

        AiScope ClampedPin()
        {
            int tl = s.Song.GetPattern(pin.pattern).TrackLength(pin.channel);
            var sc = pin;
            sc.to = System.Math.Min(sc.to, tl);
            sc.from = System.Math.Min(sc.from, sc.to);
            return sc;
        }

        /// <summary>
        /// 下ゾーンで開いている画面に合う「できること」（<see cref="AiAction.All"/> の添字）。
        /// 今と同じ・ピン留め中・返答待ち・案を直せるとき・合う画面が無いときは -1。
        /// </summary>
        public int SuggestedAction
        {
            get
            {
                if (Busy || Pinned || RefinesCurrent || !State.lowerOpen) return -1;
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

        /// <summary>依頼欄の言葉を、頼む場所の頭の小節へコメントとして残す（あとで「全部 Claude に直してもらう」でまとめて頼む）。</summary>
        public bool SaveAsComment()
        {
            var song = s.Song;
            if (song == null || !ClaudePrompt.IsNoteTarget(State.aiTarget)) return false;
            var sc = PartScope;
            int bar = sc.from / s.Song.BarRows;
            if (!CommentCommands.Add(s, sc.pattern, bar, sc.channel, State.aiPrompt)) return false;
            State.aiPrompt = "";
            SetStatus(Loc.T($"{CommentCommands.Where(song, bar, sc.channel)} にコメントとして残しましたわ。小節コメントの「全部 Claude に直してもらう」でまとめて頼めます",
                $"Saved as a comment on {CommentCommands.Where(song, bar, sc.channel)}. Use \"Have Claude address all\" under Bar Comments to ask later"), false);
            return true;
        }
    }
}
