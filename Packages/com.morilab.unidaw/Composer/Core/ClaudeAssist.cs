using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UniDAW.Composer
{
    /// <summary>
    /// Claude への依頼（メロディ・コード進行）。範囲を決めて送り、返ってきた候補の 1 つ目を Undo 付きで書き込む。
    /// 書き込み先は依頼したときのパターン・チャンネルで固定（返答を待つ間にカーソルを動かしても、そこへ書く）。
    /// <see cref="Choose"/> で別の候補や元の内容に切り替えて聴き比べられる（書き込むのは曲のデータなので、トラッカーでもピアノロールでも同じに見える）。
    /// 文章化は <see cref="ClaudePrompt"/>、返答の検証は <see cref="ClaudeReply"/>、通信は差し替え可能な送信関数（既定は <see cref="ClaudeClient.Send"/>）。
    /// </summary>
    public sealed partial class ClaudeAssist
    {
        /// <summary>依頼文をモデルに送り、done(返答, 通信エラー) を呼ぶ。戻り値は中止。</summary>
        public delegate Action Sender(string model, string userMessage, Action<string, string> done);

        readonly ComposerSession s;
        readonly RollEditor roll;
        readonly Sender send;
        Action cancel;
        int requestId;

        public bool Busy
        {
            get => busy;
            private set
            {
                if (value && !busy) BusySince = DateTime.UtcNow;
                busy = value;
            }
        }
        bool busy;

        /// <summary>考え始めた時刻（UTC。経過秒の表示用）。</summary>
        public DateTime BusySince { get; private set; }
        // 返答待ちの依頼の範囲（ノートの依頼のときだけ IsTrack）
        AiScope pendingScope = AiScope.Whole;
        /// <summary>直近の状態（表示用）。</summary>
        public string Status { get; private set; } = "";
        public bool StatusIsError { get; private set; }

        // ---- 直近の候補（切り替え用）
        List<ClaudeReply.Suggestion> candidates = new List<ClaudeReply.Suggestion>();
        // 直近の依頼の文面（候補の書き込み・手直しに使う）
        ClaudePrompt.Request lastReq;
        AiChange change;

        /// <summary>直近の依頼と、依頼前の状態（無ければ null）。候補を替えても依頼前のまま。差分の表示に使う。</summary>
        public AiChange LastChange => change;
        int LastPattern => change.request.scope.pattern;

        /// <summary>直近の講評（指摘と次の一手）。無ければ null。</summary>
        public ClaudeReply.Suggestion Critique { get; private set; }

        /// <summary>重い処理（曲の解析・ラウドネス合わせ）を走らせる。テストでは同期実行に差し替える。</summary>
        public Func<Action, Task> RunBackground = a => Task.Run(a);
        /// <summary>送る依頼の種類（既定の送信関数がシステムプロンプトとスキーマを選ぶ）。</summary>
        AiTarget sendingTarget;
        /// <summary>いま送っている依頼の種類（独自の送り手がプロンプトを選ぶため）。</summary>
        public AiTarget SendingTarget => sendingTarget;

        /// <summary>候補を覚えたときのパターン削除の回数（消すと番号がずれるので、候補は切り替えない）。</summary>
        int rememberedRemovals;

        /// <summary>頼む案の数：下書き・コメント対応のように何パートも続けて頼むときは 1 つ、ほかは 3 つ。</summary>
        int OptionCount => Drafting || AddressingComments ? 1 : ClaudePrompt.CandidateCount;

        /// <summary>候補の数（0 なら切り替えるものがない）。</summary>
        public int CandidateCount => candidates.Count;
        /// <summary>いま書き込まれている候補（-1 は元の内容）。</summary>
        public int Chosen { get; private set; } = -1;
        /// <summary>試聴の開始行（直近の依頼範囲の頭）。</summary>
        public int AuditionRow => candidates.Count > 0 ? lastReq.from : State.cursorRow;
        public string CandidateComment(int i) => i >= 0 && i < candidates.Count ? candidates[i].comment : "";

        /// <summary>Claude に頼む機能を使うか（ゲームに組み込むときに切れる）。false なら依頼を送らず、画面にも出さない。</summary>
        public bool Enabled { get; set; } = true;

        public ClaudeAssist(ComposerSession session, RollEditor roll, Sender sender = null)
        {
            s = session;
            this.roll = roll;
            send = sender ?? ((model, msg, done) =>
            {
                var (system, schema) = PromptFor(sendingTarget);
                return ClaudeClient.Send(model, new[] { ClaudeKnowledge.Text, system }, schema, msg, done, session.Platform);
            });
        }

        /// <summary>依頼の種類ごとのシステムプロンプトと返答の形。</summary>
        public static (string system, string schema) PromptFor(AiTarget t)
        {
            switch (t)
            {
                case AiTarget.Structure: return (ClaudeStructure.ArrangePrompt, ClaudeStructure.ArrangeSchema);
                case AiTarget.Section: return (ClaudeStructure.SectionPrompt, ClaudeStructure.SectionSchema);
                case AiTarget.Mix: return (ClaudeMix.SystemPrompt, ClaudeMix.Schema);
                case AiTarget.Master: return (ClaudeMaster.SystemPrompt, ClaudeMaster.Schema);
                case AiTarget.Instrument: return (ClaudeInstrument.SystemPrompt, ClaudeInstrument.Schema);
                case AiTarget.Critique: return (ClaudeCritique.SystemPrompt, ClaudeCritique.Schema);
                case AiTarget.Accompany: return (ClaudeAccompany.SystemPrompt, ClaudeAccompany.Schema);
                case AiTarget.Duty: return (ClaudeDuty.SystemPrompt, ClaudeDuty.Schema);
                default: return (ClaudePrompt.SystemPrompt, ClaudePrompt.Schema);
            }
        }

        ComposerState State => s.State;

        public void SetTarget(AiTarget t) => SetOption(() => State.aiTarget = t);

        /// <summary>今の「できること」（<see cref="AiAction.All"/> の添字）。</summary>
        public int ActionIndex => Math.Max(0, Math.Min(State.aiAction, AiAction.All.Length - 1));
        public AiAction Action => AiAction.All[ActionIndex];

        /// <summary>できること i を選ぶ（対象もそれに合わせる）。</summary>
        public void SetAction(int index)
        {
            if (index < 0 || index >= AiAction.All.Length) return;
            SetOption(() => State.aiAction = index);
        }

        /// <summary>対象の区分を選ぶ（その区分の最初の操作になる。同じ区分なら今の操作のまま）。</summary>
        public void SetArea(AiArea area)
        {
            if (Action.area != area) SetAction(AiAction.First(area));
        }

        /// <summary>パート・音色を頼むチャンネルを選ぶ（カーソルをそのチャンネルへ。AI 編集範囲もそのチャンネルへ移す）。</summary>
        public void SetPartChannel(int ch) => SetOption(() =>
        {
            if (RangeBars(out int p, out _, out int f, out int t)) SetRange(p, ch, f, t, rangeOrder);
            State.cursorCh = ch;
            State.Clamp();
        });

        /// <summary>AI 編集範囲を作ったあと：Assist タブを開き、ノートを頼む対象にする。</summary>
        public void FocusRange()
        {
            if (!Busy && !ClaudePrompt.IsNoteTarget(State.aiTarget)) State.aiTarget = AiTarget.Melody;
            s.ShowRightTab(RightTab.Assist);
        }

        /// <summary>
        /// 今の対象がどこを書き換えるかの一行（パンくずのチャンネルより後ろ）。
        /// パートはパターンと小節の範囲（AI 編集範囲）、音色は楽器、ほかは曲全体・ミキサー・マスター。
        /// </summary>
        public string ScopeLine()
        {
            var song = s.Song;
            if (song == null || State.CurrentPattern == null) return "";
            var t = State.aiTarget;
            var sc = PartScope;
            if (ClaudePrompt.IsNoteTarget(t))
            {
                if (!RangeBars(out int rp, out _, out int f, out int to)) return Loc.T("AI 編集範囲なし：ルーラー下の青い帯をドラッグして作る", "No AI Edit Range: drag in the blue lane under the ruler");
                string bars = to - f > 1 ? $"{f + 1}〜{to}" : $"{f + 1}";
                return Loc.T($"パターン「{song.GetPattern(rp).name}」 › 小節 {bars}", $"Pattern \"{song.GetPattern(rp).name}\" › bar {bars.Replace('〜', '-')}");
            }
            switch (t)
            {
                case AiTarget.Instrument:
                    int i = s.ChannelInstrument(sc.channel);
                    return i >= 0 && i < song.instruments.Count
                        ? Loc.T($"楽器 {i:X2} {song.instruments[i].name}", $"Instrument {i:X2} {song.instruments[i].name}")
                        : Loc.T("楽器なし", "No instrument");
                case AiTarget.Mix: return Loc.T("ミキサー（全チャンネル）", "Mixer (every channel)");
                case AiTarget.Master: return Loc.T("マスターチェーン", "Master chain");
                default: return Loc.T("曲全体", "The whole song");
            }
        }

        /// <summary>パンくずのチャンネル部分（チャンネル名・パート名）。</summary>
        public string PartLabel(int ch) =>
            s.Song != null && ch >= 0 && ch < s.Song.Channels ? State.ChannelName(ch) + Loc.T("・", " · ") + ClaudePrompt.PartName(s.Song, ch) : "";

        public void SetModel(int i) => SetOption(() => State.aiModel = Math.Max(0, Math.Min(ClaudePrompt.ModelIds.Length - 1, i)));
        public void SetPrompt(string text) => State.aiPrompt = text ?? "";
        public void SetLockBars(string text) => SetOption(() => State.aiLockBars = text ?? "");
        public void SetDraftAuto(bool on) => SetOption(() => State.aiDraftAuto = on);
        public bool IsChannelLocked(int ch) => (State.aiLockChannels >> ch & 1) != 0;
        public void SetChannelLock(int ch, bool on) =>
            SetOption(() => State.aiLockChannels = on ? State.aiLockChannels | 1 << ch : State.aiLockChannels & ~(1 << ch));

        void SetOption(Action set)
        {
            set();
            s.NotifyChanged();
        }

        void SetStatus(string text, bool error)
        {
            Status = text;
            StatusIsError = error;
            if (error) s.Notify(text);
            s.NotifyChanged();
        }

        /// <summary>依頼欄・カーソル・選択から今の依頼を作る（Assist の送信ボタン）。</summary>
        public AiRequest CurrentRequest()
        {
            var target = State.aiTarget;
            var r = new AiRequest { target = target, text = AiAction.Compose(Action.hint, State.aiPrompt) };
            if (ClaudePrompt.IsNoteTarget(target)) r.scope = PartScope;
            else if (target == AiTarget.Instrument) r.scope = AiScope.Channel(PartScope.channel);
            return r;
        }

        /// <summary>依頼欄の内容で送る。送れたら true（結果は後で書き込まれる）。</summary>
        public bool Request()
        {
            if (ClaudePrompt.IsNoteTarget(State.aiTarget) && !HasRange && !Busy)
            {
                SetStatus(Loc.T("先に AI 編集範囲を作ってください：ルーラー下の青い帯（トラッカーは行番号の左）をドラッグ", "Make an AI Edit Range first: drag in the blue lane under the ruler (left of the row numbers in the tracker)"), true);
                return false;
            }
            if (!Request(CurrentRequest())) return false;
            AddHistory(State.aiPrompt);
            return true;
        }

        /// <summary>依頼を送る。送れたら true（結果は後で書き込まれる）。</summary>
        public bool Request(AiRequest r)
        {
            var song = s.Song;
            if (song == null || s.CurrentPattern == null || Busy || r == null) return false;
            if (!Enabled || !s.CanEdit()) return false;
            if (r.target == AiTarget.Section)
            {
                if (AddressingComments) EndComments(null, false);
                if (!StartDraft(song, r.text)) return false;
                ClearReview();
                return true;
            }
            // 下書きの途中でほかの依頼をしたら、下書きはそこで終える（ここまでの内容は残る）
            if (AddressingComments) EndComments(null, false);
            if (Drafting) EndDraft(null, false);
            if (!Dispatch(song, r)) return false;
            // 決めていないコメントの直しは、新しい依頼で採用扱いにする（変更欄は直近の依頼の分だけ出す）
            ClearReview();
            return true;
        }

        /// <summary>依頼の種類ごとに送る（下書き・コメント対応の途中の段もここから。進行中の流れは止めない）。</summary>
        bool Dispatch(Song song, AiRequest r)
        {
            pendingScope = r.scope;
            switch (r.target)
            {
                case AiTarget.Structure: return RequestStructure(song, r);
                case AiTarget.Mix: return RequestMix(song, r);
                case AiTarget.Master: return RequestMaster(song, r);
                case AiTarget.Instrument: return RequestInstrument(song, r);
                case AiTarget.Critique: return RequestCritique(song, r);
                case AiTarget.Draft:
                case AiTarget.Section: return false;
                default: return RequestNotes(song, r);
            }
        }

        /// <summary>
        /// 表示で光らせる依頼の範囲：返答待ちならその依頼の範囲、ほかは AI 編集範囲。
        /// 今のパターンの範囲でなければ false。
        /// </summary>
        public bool ShownScope(out AiScope scope)
        {
            scope = AiScope.Whole;
            var p = State.CurrentPattern;
            if (s.Song == null || p == null) return false;
            if (Busy) scope = pendingScope;
            else RangeScope(out scope);
            return scope.IsTrack && scope.pattern == State.patternIndex && scope.to > scope.from;
        }

        /// <summary>行 row・チャンネル ch が光らせる範囲に入るか（<see cref="ShownScope"/> の結果で判定）。</summary>
        public static bool InScope(in AiScope scope, int row, int ch) =>
            scope.IsTrack && ch == scope.channel && row >= scope.from && row < scope.to;

        /// <summary>固定した小節（設定の分に、この依頼だけの extra を足す）。</summary>
        HashSet<int> LockedBars(HashSet<int> extra = null)
        {
            var set = new HashSet<int>(LockedBarsSetting());
            if (extra != null) set.UnionWith(extra);
            return set;
        }

        static string JoinExtra(string a, string b) =>
            string.IsNullOrWhiteSpace(a) ? b : string.IsNullOrWhiteSpace(b) ? a : a.TrimEnd() + "\n" + b;

        /// <summary>ノートの依頼文に添える文脈（固定した小節の注意は今の設定から作る）。</summary>
        string NoteExtra(string baseExtra, AiTarget target, int from, int to, HashSet<int> lockExtra = null) =>
            JoinExtra(baseExtra, target == AiTarget.Chords ? null : ClaudePrompt.LockNote(LockedBars(lockExtra), s.Song.BarRows, from, to));

        /// <summary>範囲（パターン・チャンネル・行 from..to-1）にノート（とコード）を頼む。</summary>
        bool RequestNotes(Song song, AiRequest r)
        {
            var target = r.target;
            var sc = r.scope;
            int ch = sc.channel, from = sc.from, to = sc.to, pi = sc.pattern;
            if (song.GetPattern(pi) == null || ch < 0 || ch >= song.Channels)
            {
                SetStatus(Loc.T("書き込み先のパターン・チャンネルがありません", "The target pattern / channel does not exist"), true);
                return false;
            }
            // 伴奏はメロディのチャンネルを書かない（固定・DPCM でもよい）
            bool accompany = target == AiTarget.Accompany;
            if (!accompany && target != AiTarget.Chords && IsChannelLocked(ch))
            {
                SetStatus(Loc.T($"ch{ch} {s.Song.ChannelName(ch)} は固定中です。固定を外してから頼んでください", $"ch{ch} {s.Song.ChannelName(ch)} is locked. Unlock it before asking"), true);
                return false;
            }
            if (!accompany && target != AiTarget.Chords && s.Song.Kind(ch) == ChannelKind.Dpcm)
            {
                SetStatus(Loc.T("DPCM のチャンネルには提案を書けません。サンプルの番号は手で置いてください", "Suggestions cannot be written on the DPCM channel. Place the sample numbers by hand"), true);
                return false;
            }
            if (target != AiTarget.Chords && to <= from)
            {
                SetStatus(Loc.T("トラックの終わりです。カーソルを手前に置いてください", "End of the track. Move the cursor earlier"), true);
                return false;
            }

            if (target == AiTarget.Duty)
            {
                if (!ClaudeDuty.Supports(song.Kind(ch)))
                {
                    SetStatus(Loc.T("デューティ（Vxx）は矩形波のチャンネルだけに付けられます", "Duty (Vxx) can only be set on pulse channels"), true);
                    return false;
                }
                if (!RollNotes.Extract(song.GetPattern(pi), ch).Any(n => n.start >= from && n.start < to))
                {
                    SetStatus(Loc.T("範囲に音符がありません。先に音を置いてください", "No notes in the range. Write some notes first"), true);
                    return false;
                }
            }
            int[] parts = null;
            if (accompany)
            {
                parts = ClaudeAccompany.Channels(song, song.GetPattern(pi), ch, from, IsChannelLocked).ToArray();
                if (parts.Length == 0)
                {
                    SetStatus(Loc.T("伴奏を書けるチャンネルがありません（ほかのチャンネルが固定中か、役割がメロディです）", "No channel to write the accompaniment on (the others are locked or have the melody role)"), true);
                    return false;
                }
            }
            var (min, max) = ClaudeAccompany.Range(song, ch);
            var req = new ClaudePrompt.Request
            {
                target = target, channel = ch, from = from, to = to, minPitch = min, maxPitch = max, text = r.text,
                extra = NoteExtra(r.context, target, from, to, r.lockBars), parts = parts,
            };
            pendingScope = sc;
            return Send(target, ClaudePrompt.BuildUserMessage(song, pi, sc.order, req),
                Loc.T($"{ClaudePrompt.TargetLabel(target, song, ch)}、行 {from}〜{to - 1}", $"{ClaudePrompt.TargetLabel(target, song, ch)}, rows {from}-{to - 1}"),
                NoteStale(song, pi, req),
                () => Remember(req, AiChange.Capture(song, r)),
                written: r.written, check: accompany || target == AiTarget.Duty ? null : NoteCheck(req, r.lockBars));
        }

        /// <summary>ノートの依頼の返答を調べる条件。</summary>
        ClaudeCheck.Context NoteCheck(ClaudePrompt.Request req, HashSet<int> lockExtra = null) => new ClaudeCheck.Context
        {
            target = req.target, from = req.from, to = req.to, minPitch = req.minPitch, maxPitch = req.maxPitch,
            drums = s.Song.IsDrum(req.channel), key = s.Song.Key, rowsPerBar = s.Song.BarRows,
            lockedBars = req.target == AiTarget.Chords ? new HashSet<int>() : LockedBars(lockExtra),
        };

        /// <summary>ノートの依頼：書き込み先（依頼したパターン・チャンネル）がまだあるか。カーソルがよそへ移っていても書き込む。</summary>
        Func<string> NoteStale(Song song, int pi, ClaudePrompt.Request req) =>
            () => s.Song == song && NoteTargetExists(pi, req.channel)
                ? null : Loc.T("返答の間に曲が変わったか、書き込み先のパターン・チャンネルが無くなったので、提案は書き込みませんでした", "The song changed or the target pattern / channel is gone, so the suggestion was not written");

        bool NoteTargetExists(int pi, int ch) => s.Song?.GetPattern(pi) != null && ch >= 0 && ch < s.Song.Channels;

        /// <summary>曲全体への依頼：返答までに曲が替わっていたら書き込まない。</summary>
        Func<string> SongStale(Song song) =>
            () => s.Song == song ? null : Loc.T("返答の間に曲が変わったので、提案は書き込みませんでした", "The song changed while waiting, so the suggestion was not written");

        /// <summary>返答が届いて書き込む直前に、依頼の文面と依頼前の状態を覚える。</summary>
        void Remember(ClaudePrompt.Request req, AiChange c)
        {
            rememberedRemovals = s.PatternRemovals;
            lastReq = req;
            change = c;
            ResetDiff();
            accompanyBefore = req.parts?.Select(ch =>
            {
                var rc = c.request.Clone();
                rc.target = AiTarget.Melody;
                rc.scope.channel = ch;
                rc.scope.to = Math.Min(rc.scope.to, c.song.GetPattern(rc.scope.pattern)?.TrackLength(ch) ?? rc.scope.to);
                return AiChange.Capture(c.song, rc);
            }).ToList();
        }

        /// <summary>伴奏の依頼で書き換えるチャンネルごとの依頼前（伴奏の依頼でなければ null）。</summary>
        List<AiChange> accompanyBefore;

        /// <summary>構成アレンジを頼む。after ≥ 0 なら、そのエントリの後ろに足すセクションを 1 つだけ頼む（プロンプトも替わる）。</summary>
        bool RequestStructure(Song song, AiRequest r, int after = -1) =>
            Send(after >= 0 ? AiTarget.Section : AiTarget.Structure, ClaudeStructure.BuildUserMessage(song, r.text, after),
                after >= 0 ? Loc.T("セクション", "section") : Loc.T("構成アレンジ", "rearrangement"),
                SongStale(song),
                () =>
                {
                    Remember(new ClaudePrompt.Request { target = AiTarget.Structure }, AiChange.Capture(song, r));
                    structureAfter = after;
                },
                written: r.written);

        /// <summary>覚えている構成アレンジ・セクションの依頼が「このエントリの後ろに 1 セクション」なら、そのエントリ（曲全体なら -1）。</summary>
        int structureAfter = -1;

        /// <summary>直近のセクションの候補で書いたセクションのエントリ（1 セクションの依頼のとき）。</summary>
        int structureEntry = -1;

        bool RequestInstrument(Song song, AiRequest r)
        {
            int ch = r.scope.channel >= 0 && r.scope.channel < song.Channels ? r.scope.channel : State.cursorCh, index = s.ChannelInstrument(ch);
            r.scope = AiScope.Channel(ch);
            var inst = index >= 0 && index < song.instruments.Count ? song.instruments[index] : null;
            if (inst == null)
            {
                SetStatus(Loc.T("このチャンネルの楽器がありません", "This channel has no instrument"), true);
                return false;
            }
            string text = r.text;
            return Send(AiTarget.Instrument, ClaudeInstrument.BuildUserMessage(song, ch, index, text), Loc.T($"音色 #{index} {inst.name}", $"sound #{index} {inst.name}"),
                InstrumentStale(song, ch, index),
                () => Remember(new ClaudePrompt.Request { target = AiTarget.Instrument, channel = ch, text = text }, AiChange.Capture(song, r, instrument: index)),
                written: r.written);
        }

        Func<string> InstrumentStale(Song song, int ch, int index) =>
            () => s.Song == song && s.ChannelInstrument(ch) == index && index < song.instruments.Count
                ? null : Loc.T("返答の間に曲かチャンネルの楽器が変わったので、提案は書き込みませんでした", "The song or the channel instrument changed while waiting, so the suggestion was not written");

        bool RequestCritique(Song song, AiRequest r) =>
            Send(AiTarget.Critique, ClaudeCritique.BuildUserMessage(song, r.text), Loc.T("講評", "critique"),
                () => s.Song == song ? null : Loc.T("返答の間に曲が変わったので、講評は捨てました", "The song changed while waiting, so the critique was dropped"), () => { }, written: r.written);

        // ---- 講評の「次の一手」

        /// <summary>講評の次の一手 i をそのまま頼む（対象のパターン・チャンネルへ移ってから送る）。</summary>
        public bool RunNext(int i)
        {
            var next = Critique?.next;
            var song = s.Song;
            if (Busy || song == null || next == null || i < 0 || i >= next.Length || next[i] == null) return false;
            var n = next[i];
            var target = ClaudeCritique.ParseTarget(n.target);
            if (target == null)
            {
                SetStatus(Loc.T($"知らない依頼の種類です（{n.target}）", $"Unknown request type ({n.target})"), true);
                return false;
            }
            if (n.pattern >= 0 && n.pattern < song.patterns.Count)
            {
                s.SelectPattern(n.pattern);
                int oi = song.order.IndexOf(n.pattern);
                if (oi >= 0) State.orderIndex = oi;
            }
            if (n.channel >= 0 && n.channel < s.Song.Channels) State.cursorCh = n.channel;
            State.aiTarget = target.Value;
            State.aiPrompt = n.request ?? "";
            State.Clamp();
            s.NotifyChanged();
            var r = new AiRequest { target = target.Value, text = State.aiPrompt };
            int ch = State.cursorCh;
            if (ClaudePrompt.IsNoteTarget(target.Value))
            {
                // パターンについての提案なので、トラック全体を頼む
                State.cursorRow = 0;
                roll.ClearSelection();
                r.scope = AiScope.Track(State.patternIndex, State.orderIndex, ch, 0, s.CurrentPattern.TrackLength(ch));
            }
            else if (target.Value == AiTarget.Instrument) r.scope = AiScope.Channel(ch);
            return Request(r);
        }

        bool RequestMix(Song song, AiRequest r) =>
            Send(AiTarget.Mix, ClaudeMix.BuildUserMessage(song, r.text), Loc.T("ミックス", "mix"),
                SongStale(song),
                () => Remember(new ClaudePrompt.Request { target = AiTarget.Mix }, AiChange.Capture(song, r)), written: r.written);

        /// <summary>
        /// マスタリング：まず曲をチェーンなしで解析し（バックグラウンド）、結果を添えて送る。
        /// 返ってきた候補はそれぞれ目標ラウドネスにゲインを合わせてから書き込む（音量差でなく音色で聴き比べられるように）。
        /// </summary>
        bool RequestMaster(Song song, AiRequest r)
        {
            song.Validate();
            var original = song.master.Clone();
            var dry = original.Clone();
            dry.enabled = false;
            string request = r.text;
            var written = r.written;
            int id = ++requestId;
            Busy = true;
            SetStatus(Loc.T("曲を解析しています…（マスタリング）", "Analyzing the song… (mastering)"), false);
            Run();
            return true;

            async void Run()
            {
                MasterReport report = null;
                string error = null;
                try { await RunBackground(() => report = MasterAnalysis.Analyze(song, dry)); }
                catch (Exception ex) { error = ex.GetBaseException().Message; }
                if (id != requestId) return;
                Busy = false;
                if (error != null)
                {
                    SetStatus(Loc.T("解析に失敗しました：", "Analysis failed: ") + error, true);
                    return;
                }
                if (report.mix.Silent)
                {
                    SetStatus(Loc.T("音が出ていないので、マスタリングできません", "The song is silent, so it cannot be mastered"), true);
                    written?.Invoke(); // 下書きの仕上げなら、マスタリングを飛ばして次へ
                    return;
                }
                if (s.Song != song)
                {
                    SetStatus(Loc.T("解析の間に曲が変わったので、送りませんでした", "The song changed during analysis, so nothing was sent"), true);
                    return;
                }
                Send(AiTarget.Master, ClaudeMaster.BuildUserMessage(song, report, request), Loc.T("マスタリング", "mastering"),
                    SongStale(song),
                    () => Remember(new ClaudePrompt.Request { target = AiTarget.Master }, AiChange.Capture(song, r, original)),
                    list => RunBackground(() => ClaudeMaster.MatchGains(song, original, list)),
                    Loc.T("案のラウドネスをそろえています…", "Matching the loudness of the options…"), written);
            }
        }

        /// <summary>
        /// 送って、返答を読み、まだ書き込める状態なら（stale が null を返せば）記録して候補 1 を書き込む。
        /// prepare があれば、書き込む前に候補へ重い下ごしらえをする（その間も Busy）。
        /// </summary>
        bool Send(AiTarget target, string message, string what, Func<string> stale, Action remember,
            Func<List<ClaudeReply.Suggestion>, Task> prepare = null, string preparing = null, Action written = null, ClaudeCheck.Context check = null)
        {
            string model = ClaudePrompt.ModelIds[Math.Max(0, Math.Min(ClaudePrompt.ModelIds.Length - 1, State.aiModel))];
            int count = OptionCount;
            if (target != AiTarget.Critique) message += ClaudePrompt.OptionsSection(count);
            int id = ++requestId;
            Busy = true;
            SetStatus(Loc.T($"Claude が考えています…（{what}）", $"Claude is thinking… ({what})"), false);
            sendingTarget = target;
            var side = new Side();
            Ask(id, model, message, side, check, c => cancel = c, () => Finish(id, target, count, side, stale, remember, prepare, preparing, written, check));
            return true;
        }

        /// <summary>返ってきたら、候補を記録して案 1 を書き込む。</summary>
        async void Finish(int id, AiTarget target, int count, Side side, Func<string> stale, Action remember,
            Func<List<ClaudeReply.Suggestion>, Task> prepare, string preparing, Action written, ClaudeCheck.Context check)
        {
            {
                Busy = false;
                cancel = null;
                if (side.list == null)
                {
                    SetStatus(side.error, true);
                    return;
                }
                var list = side.list.Count > count ? side.list.GetRange(0, count) : side.list;
                string why = stale();
                if (why == null && prepare != null)
                {
                    Busy = true;
                    SetStatus(preparing ?? Loc.T("仕上げています…", "Finishing…"), false);
                    string error2 = null;
                    try { await prepare(list); }
                    catch (Exception ex) { error2 = ex.GetBaseException().Message; }
                    if (id != requestId) return;
                    Busy = false;
                    if (error2 != null)
                    {
                        SetStatus(error2, true);
                        return;
                    }
                    why = stale();
                }
                if (why != null)
                {
                    SetStatus(why, true);
                    return;
                }
                if (target == AiTarget.Critique)
                {
                    // 講評は曲を書き換えない（候補にも入れない）
                    var c = list[0];
                    c.points = (c.points ?? new string[0]).Where(x => !string.IsNullOrWhiteSpace(x)).Take(ClaudeCritique.MaxPoints).ToArray();
                    c.next = (c.next ?? new ClaudeReply.NextAction[0]).Where(x => x != null && ClaudeCritique.ParseTarget(x.target) != null)
                        .Take(ClaudeCritique.MaxNext).ToArray();
                    Critique = c;
                    SetStatus(Loc.T($"講評が届きました（指摘 {c.points.Length} 件・次の一手 {c.next.Length} 件）", $"Critique received ({c.points.Length} notes, {c.next.Length} next steps)"), false);
                    s.Notify(Status);
                    written?.Invoke();
                    return;
                }
                candidates = list;
                candidateStats = check != null ? list.Select(sg => ClaudeCheck.Stats(sg, check)).ToList()
                    : target == AiTarget.Accompany ? list.Select(sg => ClaudeAccompany.Stats(s.Song, sg)).ToList()
                    : target == AiTarget.Duty ? list.Select(sg => ClaudeDuty.Stats(s.Song.Kind(pendingScope.channel), sg)).ToList() : null;
                CheckSummary = CheckLine(side);
                remember();
                Chosen = -1;
                if (!Choose(0)) return;
                s.Notify(Loc.T("Claude の返答が届きました ・ ", "Claude replied · ") + Status);
                written?.Invoke();
            }
        }

        /// <summary>
        /// 頼む：送って読み、手元のチェックで問題が見つかれば前の答えと問題を添えて 1 回だけ頼み直す。
        /// 直しの方が問題が多ければ最初の答えを使い、直しが失敗しても最初の答えを使う。
        /// </summary>
        void Ask(int id, string model, string message, Side side, ClaudeCheck.Context check, Action<Action> setCancel, Action done)
        {
            Go(message, false);

            void Go(string msg, bool retry)
            {
                setCancel(send(model, msg, (json, netError) =>
                {
                    if (id != requestId) return;
                    string error = netError;
                    List<ClaudeReply.Suggestion> list = null;
                    if (error == null) list = ClaudeReply.Parse(json, out error);
                    if (list == null)
                    {
                        if (!retry) side.error = error;
                        done();
                        return;
                    }
                    var report = check != null ? ClaudeCheck.Run(list, check) : null;
                    if (!retry)
                    {
                        side.list = list;
                        side.problemsBefore = side.problemsAfter = report?.count ?? 0;
                        if (report?.feedback != null)
                        {
                            side.retried = true;
                            SetStatus(Loc.T($"自動チェックで {report.count} 件の問題が見つかったので、直してもらっています…", $"The automatic check found {report.count} problem(s); asking Claude to fix them…"), false);
                            Go(message + ClaudeCheck.RetrySection(list, report), true);
                            return;
                        }
                    }
                    else if (report != null && report.count <= side.problemsBefore)
                    {
                        side.list = list;
                        side.problemsAfter = report.count;
                    }
                    done();
                }));
            }
        }

        /// <summary>自動チェックの結果を一行に（頼み直さなかったら null）。</summary>
        static string CheckLine(Side x) =>
            x.list == null || !x.retried
                ? null
                : Loc.T($"自動チェック: {x.problemsBefore} 件見つけて頼み直し → 残り {x.problemsAfter} 件", $"Automatic check: found {x.problemsBefore}, asked again → {x.problemsAfter} left");

        /// <summary>中止できるか（返答待ち・下書きの途中・コメント対応の途中）。</summary>
        public bool CanCancel => Busy || Drafting || AddressingComments;

        /// <summary>依頼を中止する。下書きの途中なら下書きも止める（ここまで書いた内容は残る）。</summary>
        public void Cancel()
        {
            if (!CanCancel) return;
            bool wasDrafting = Drafting, wasComments = AddressingComments;
            if (Busy)
            {
                requestId++;
                Busy = false;
                var c = cancel;
                cancel = null;
                c?.Invoke();
            }
            if (wasComments) EndComments(Loc.T("コメント対応を止めました。ここまでの直しは差分で確かめられます", "Comment pass stopped. Review what was changed so far in the diff"), false);
            else if (wasDrafting) EndDraft(Loc.T("セクションを止めました。ここまでの内容は残っています", "Section stopped. What was written so far is kept"), false);
            else SetStatus(Loc.T("中止しました", "Cancelled"), false);
        }

        /// <summary>候補を書き込める状態か（だめなら理由）。</summary>
        string Mismatch()
        {
            if (change == null || s.Song != change.song) return Loc.T("曲が変わったので、候補は切り替えられません", "The song changed, so options cannot be switched");
            if (s.PatternRemovals != rememberedRemovals) return Loc.T("パターンを消したので、候補は切り替えられません", "A pattern was deleted, so options cannot be switched");
            switch (lastReq.target)
            {
                case AiTarget.Structure:
                    return s.Song.patterns.Count < change.patternCount ? Loc.T("パターンが減ったので、候補は切り替えられません", "Patterns were removed, so options cannot be switched") : null;
                case AiTarget.Mix:
                case AiTarget.Master:
                    return null;
                case AiTarget.Instrument:
                    return change.instrument < s.Song.instruments.Count ? null : Loc.T("楽器が減ったので、候補は切り替えられません", "Instruments were removed, so options cannot be switched");
                default:
                    return NoteTargetExists(LastPattern, lastReq.channel)
                        ? null : Loc.T("書き込み先のパターン・チャンネルが無くなったので、候補は切り替えられません", "The target pattern / channel is gone, so options cannot be switched");
            }
        }

        /// <summary>
        /// 今の候補で決める：案を選んでいればそれを残し、原曲なら依頼前のまま、どちらも候補を捨てる（切り替えも差分も終わる）。
        /// </summary>
        public bool Confirm()
        {
            if (Busy || candidates.Count == 0) return false;
            int chosen = Chosen;
            string label = chosen >= 0 ? CandidateLabel(chosen) : null;
            candidates.Clear();
            candidateStats = null;
            CheckSummary = null;
            Chosen = -1;
            ResetDiff();
            SetStatus(label != null ? Loc.T($"{label}で決めました", $"Kept {label}") : Loc.T("案を捨てて、依頼前のままにしました", "Discarded the options and kept the original"), false);
            return true;
        }

        /// <summary>候補 i を書き込む（-1 で依頼前の内容に戻す）。それぞれ 1 つの Undo になる。</summary>
        public bool Choose(int i)
        {
            if (Busy || candidates.Count == 0 || i < -1 || i >= candidates.Count || i == Chosen) return false;
            var req = lastReq;
            string why = Mismatch();
            if (why != null)
            {
                SetStatus(why, true);
                return false;
            }
            if (!s.CanEdit()) return false;
            int was = Chosen;
            Chosen = i;
            NoteChosen(was, i);
            switch (req.target)
            {
                case AiTarget.Master: ChooseMaster(i); return true;
                case AiTarget.Mix: ChooseMix(i); return true;
                case AiTarget.Structure: ChooseStructure(i); return true;
                case AiTarget.Instrument: ChooseInstrument(i); return true;
            }
            if (i < 0)
            {
                var target = s.Song.GetPattern(LastPattern);
                if (req.target != AiTarget.Melody && target.chords != change.chords)
                    s.ModifySong("AI Original", _ => target.chords = change.chords);
                if (change.notes != null) roll.ReplaceRange("AI Original", LastPattern, req.channel, req.from, req.to, change.notes);
                foreach (var e in accompanyBefore ?? new List<AiChange>())
                    roll.ReplaceRange("AI Original", LastPattern, e.request.scope.channel, e.request.scope.from, e.request.scope.to, e.notes);
                SetStatus(Loc.T("依頼前の内容に戻しました", "Restored the content from before the request"), false);
                return true;
            }
            ShowOption(i, ApplyNotes(candidates[i], req));
            SnapAfter();
            return true;
        }

        /// <summary>構成アレンジ・セクションの候補 i（-1 は依頼前）にする：足したパターンを外し順序表を戻してから組み立てる（1 回の Undo）。</summary>
        void ChooseStructure(int i)
        {
            string order = null;
            s.ModifySong(i < 0 ? "AI Original" : "AI Structure", song =>
            {
                song.patterns.RemoveRange(change.patternCount, song.patterns.Count - change.patternCount);
                song.order = new List<int>(change.order);
                song.orderTranspose = new List<int>(change.transpose);
                song.orderIds = new List<int>(change.ids);
                if (i < 0) return;
                order = structureAfter >= 0
                    ? ClaudeStructure.AddSection(song, candidates[i].sections, change.patternCount, structureAfter, out structureEntry)
                    : ClaudeStructure.Arrange(song, candidates[i].sections);
            });
            // 順序表が組み直されたので開始位置は曲の頭へ（1 セクションなら、つながりを聴けるよう前のエントリから）
            if (s.Song != null)
            {
                int start = structureAfter >= 0 ? Math.Min(structureAfter, s.Song.order.Count - 1) : 0;
                State.SetStart(start, s.Song.order[start], 0);
            }
            if (i < 0) SetStatus(Loc.T("依頼前の構成に戻しました", "Restored the structure from before the request"), false);
            else if (order == null) SetStatus(OptionPrefix(i) + Loc.T("構成が空でした", "the structure was empty"), true);
            else ShowOption(i, order);
        }

        /// <summary>音色の候補 i（-1 は依頼前）を楽器に書き込む（1 回の Undo）。</summary>
        void ChooseInstrument(int i)
        {
            var inst = i < 0
                ? change.instrumentBefore.Clone()
                : ClaudeInstrument.Build(change.instrumentBefore, candidates[i].instrument, s.Song.Kind(lastReq.channel));
            s.ModifySong(i < 0 ? "AI Original" : "AI Instrument", song => song.instruments[change.instrument] = inst);
            if (i < 0) SetStatus(Loc.T("依頼前の音色に戻しました", "Restored the sound from before the request"), false);
            else ShowOption(i, $"#{change.instrument} {inst.name}");
        }

        /// <summary>マスタリングの候補 i（-1 は依頼前）にする（1 回の Undo）。</summary>
        void ChooseMaster(int i)
        {
            var m = i < 0 ? change.master.Clone() : ClaudeMaster.Build(change.master, candidates[i].master);
            s.ModifySong(i < 0 ? "AI Original" : "AI Master", song => song.master = m.Clone());
            if (i < 0) SetStatus(Loc.T("依頼前のマスターに戻しました", "Restored the master from before the request"), false);
            else ShowOption(i, ClaudeMaster.Label(m));
        }

        /// <summary>ミックスの候補 i（-1 は依頼前）にする：ミキサーを依頼前に戻してから書く（1 回の Undo）。ミュート / ソロは今のまま。</summary>
        void ChooseMix(int i)
        {
            string label = null;
            s.ModifySong(i < 0 ? "AI Original" : "AI Mix", song =>
            {
                change.WriteBack(song);
                if (i >= 0) label = ClaudeMix.Apply(song, candidates[i]);
            });
            if (i < 0) SetStatus(Loc.T("依頼前のミックスに戻しました", "Restored the mix from before the request"), false);
            else if (label == null) SetStatus(OptionPrefix(i) + Loc.T("ミックスが空でした", "the mix was empty"), true);
            else ShowOption(i, label);
        }

        /// <summary>「案 i/n: 」の頭書き。</summary>
        string OptionPrefix(int i) => CandidateLabel(i) + "/" + candidates.Count + ": ";

        /// <summary>候補 i を書き込んだ報告：頭書き・Claude のひとこと・[書いた内容]。</summary>
        void ShowOption(int i, string written)
        {
            string c = candidates[i].comment;
            SetStatus(OptionPrefix(i) + (c.Length > 0 ? c + "  " : "") + $"[{written}]", false);
        }

        /// <summary>GM ドラム番号 → ノイズのピッチと楽器。音は次の打点まで伸ばす（減衰を切らない）。</summary>
        IEnumerable<RollNote> DrumNotes(List<RollNote> notes, int to)
        {
            for (int i = 0; i < notes.Count; i++)
            {
                var hit = UniDAW.Midi.DrumMap.Map(notes[i].pitch);
                int end = i + 1 < notes.Count ? notes[i + 1].start : to;
                yield return new RollNote(notes[i].start, Math.Max(1, end - notes[i].start), hit.pitch, Cell.NoteCell(hit.pitch, DrumInstrument(hit.instrument)));
            }
        }

        /// <summary>既定の楽器番号を、この曲で同じ名前の楽器に読み替える（無ければ番号のまま、範囲外ならチャンネルの楽器）。</summary>
        static string[] defaultNames;

        int DrumInstrument(int defaultIndex)
        {
            var defaults = defaultNames ??= Song.DefaultInstruments().Select(i => i.name).ToArray();
            var list = s.Song.instruments;
            if (defaultIndex >= 0 && defaultIndex < defaults.Length)
            {
                string name = defaults[defaultIndex];
                int found = list.FindIndex(i => i != null && string.Equals(i.name, name, StringComparison.OrdinalIgnoreCase));
                if (found >= 0) return found;
            }
            return defaultIndex >= 0 && defaultIndex < list.Count ? defaultIndex : s.ChannelInstrument(s.Song.Channels - 1);
        }

        /// <summary>ノート・コードの候補を書き込み、書いた内容の説明を返す。</summary>
        string ApplyNotes(ClaudeReply.Suggestion sg, ClaudePrompt.Request req)
        {
            if (req.target == AiTarget.Duty) return ApplyDuty(sg, req);
            string done = "";
            if (req.target != AiTarget.Melody && sg.chords.Trim().Length > 0)
            {
                ChordProgression.Parse(sg.chords, s.Song.Key, out string chordError);
                var target = s.Song.GetPattern(LastPattern);
                s.ModifySong("AI Chords", _ => target.chords = sg.chords.Trim());
                done += Loc.T($"コード {sg.chords.Trim()}", $"Chords {sg.chords.Trim()}") + (chordError != null ? Loc.T($"（{chordError}）", $" ({chordError})") : "");
            }
            if (req.target == AiTarget.Accompany)
            {
                // 返答に無いチャンネルは依頼前に戻す（前の案の音を残さない）
                foreach (var e in accompanyBefore ?? new List<AiChange>())
                {
                    var sc = e.request.scope;
                    var part = sg.parts.FirstOrDefault(x => x != null && x.channel == sc.channel);
                    if (part == null)
                    {
                        roll.ReplaceRange("AI Suggest", LastPattern, sc.channel, sc.from, sc.to, e.notes);
                        continue;
                    }
                    var (min, max) = ClaudeAccompany.Range(s.Song, sc.channel);
                    int n = WriteNotes(sc.channel, part.notes ?? new ClaudeReply.SuggestedNote[0], sc.from, sc.to, min, max, out _);
                    done += (done.Length > 0 ? " / " : "") + ClaudePrompt.PartName(s.Song, sc.channel) + Loc.T($" {n} 音", $" {n} notes");
                }
            }
            else if (req.target != AiTarget.Chords)
            {
                int n = WriteNotes(req.channel, sg.notes, req.from, req.to, req.minPitch, req.maxPitch, out int kept);
                done += (done.Length > 0 ? " / " : "") + Loc.T($"{n} 音（行 {req.from}〜{req.to - 1}）", $"{n} notes (rows {req.from}-{req.to - 1})") + (kept > 0 ? Loc.T($"・固定 {kept} 音", $", {kept} locked") : "");
            }
            return done;
        }

        /// <summary>依頼前の音符に案のデューティ（Vxx）を付ける。固定した小節の音はそのまま。</summary>
        string ApplyDuty(ClaudeReply.Suggestion sg, ClaudePrompt.Request req)
        {
            var bars = LockedBars(change.request.lockBars);
            int rpb = s.Song.BarRows;
            var written = ClaudeDuty.Apply(change.notes, sg.duties, ClaudeDuty.MaxDuty(s.Song.Kind(req.channel)),
                row => bars.Contains(row / rpb), out int set, out int full);
            roll.ReplaceRange("AI Duty", LastPattern, req.channel, req.from, req.to, written);
            return Loc.T($"Vxx {set} 音", $"Vxx on {set} notes") +
                   (full > 0 ? Loc.T($"（エフェクト列が埋まっていて {full} 音は飛ばしました）", $" ({full} skipped: effect columns full)") : "");
        }

        /// <summary>提案のノートをチャンネル ch の行 from..to-1 に書く（音域に収め、ドラムは打点に、固定小節は守る）。書いた新しい音の数を返す。</summary>
        int WriteNotes(int ch, IEnumerable<ClaudeReply.SuggestedNote> suggested, int from, int to, int min, int max, out int kept)
        {
            var notes = ClaudeReply.FitNotes(suggested, from, to, min, max);
            int inst = s.ChannelInstrument(ch);
            var written = KeepLockedBars(ch, (s.Song.IsDrum(ch)
                ? DrumNotes(notes, to)
                : notes.Select(n => new RollNote(n.start, n.length, n.pitch, Cell.NoteCell(n.pitch, inst)))).ToList(), from, to, out kept);
            roll.ReplaceRange("AI Suggest", LastPattern, ch, from, to, written);
            return written.Count - kept;
        }

        /// <summary>
        /// 固定した小節を守る：そこに始まる新しいノートは捨て、固定小節にはみ出すノートはその手前で切り、
        /// 固定小節に始まる今のノートはそのまま残す。kept は残した今のノートの数。
        /// </summary>
        List<RollNote> KeepLockedBars(int ch, List<RollNote> added, int from, int to, out int kept)
        {
            kept = 0;
            var bars = LockedBars(change.request.lockBars);
            if (bars.Count == 0) return added;
            int rowsPerBar = s.Song.BarRows;
            bool Locked(int row) => bars.Contains(row / rowsPerBar);
            var result = new List<RollNote>();
            foreach (var n in added)
            {
                if (Locked(n.start)) continue;
                int len = n.length;
                for (int r = n.start + 1; r < n.start + n.length; r++)
                    if (Locked(r))
                    {
                        len = r - n.start;
                        break;
                    }
                result.Add(new RollNote(n.start, len, n.pitch, n.cell));
            }
            var current = roll.NotesAt(LastPattern, ch).Where(n => n.start >= from && n.start < to && Locked(n.start)).ToList();
            kept = current.Count;
            result.AddRange(current);
            return result.OrderBy(n => n.start).ToList();
        }
    }
}
