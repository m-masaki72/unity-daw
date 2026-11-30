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

        public bool Busy { get; private set; }
        /// <summary>直近の状態（表示用）。</summary>
        public string Status { get; private set; } = "";
        public bool StatusIsError { get; private set; }

        // ---- 直近の候補（切り替え用）
        List<ClaudeReply.Suggestion> candidates = new List<ClaudeReply.Suggestion>();
        ClaudePrompt.Request lastReq;
        Song lastSong;
        int lastPattern, lastOrder;
        List<RollNote> originalNotes;
        string originalChords;
        // 曲構成の依頼前の状態（パターン数・順序表）
        int originalPatternCount;
        List<int> originalOrder, originalTranspose, originalIds;
        // ミックスの依頼前のミキサー
        List<ChannelMix> originalMixer;
        SongEffects originalEffects;
        // マスタリングの依頼前のマスターチェーン
        SongMaster originalMaster;
        // 音色の依頼：書き換える楽器と、依頼前の中身
        int lastInstrument;
        Instrument originalInstrument;
        // ノートの依頼に添えた文脈（固定小節の注意は送るたびに作り直す）
        string lastBaseExtra;

        /// <summary>直近の講評（指摘と次の一手）。無ければ null。</summary>
        public ClaudeReply.Suggestion Critique { get; private set; }

        /// <summary>重い処理（曲の解析・ラウドネス合わせ）を走らせる。テストでは同期実行に差し替える。</summary>
        public Func<Action, Task> RunBackground = a => Task.Run(a);
        /// <summary>送る依頼の種類（既定の送信関数がシステムプロンプトとスキーマを選ぶ）。</summary>
        AiTarget sendingTarget;
        /// <summary>いま送っている依頼の種類（独自の送り手がプロンプトを選ぶため）。</summary>
        public AiTarget SendingTarget => sendingTarget;

        /// <summary>候補の数（0 なら切り替えるものがない）。</summary>
        public int CandidateCount => candidates.Count;
        /// <summary>いま書き込まれている候補（-1 は元の内容）。</summary>
        public int Chosen { get; private set; } = -1;
        /// <summary>試聴の開始行（直近の依頼範囲の頭）。</summary>
        public int AuditionRow => candidates.Count > 0 ? lastReq.from : State.cursorRow;
        public string CandidateComment(int i) => i >= 0 && i < candidates.Count ? candidates[i].comment : "";

        public ClaudeAssist(ComposerSession session, RollEditor roll, Sender sender = null)
        {
            s = session;
            this.roll = roll;
            send = sender ?? ((model, msg, done) =>
            {
                var (system, schema) = PromptFor(sendingTarget);
                var blocks = sendingKnowledge ? new[] { ClaudeKnowledge.Text, system } : new[] { system };
                return ClaudeClient.Send(model, blocks, schema, msg, done, session.Platform);
            });
        }

        /// <summary>依頼の種類ごとのシステムプロンプトと返答の形。</summary>
        public static (string system, string schema) PromptFor(AiTarget t)
        {
            switch (t)
            {
                case AiTarget.Structure: return (ClaudeStructure.SystemPrompt, ClaudeStructure.Schema);
                case AiTarget.Mix: return (ClaudeMix.SystemPrompt, ClaudeMix.Schema);
                case AiTarget.Master: return (ClaudeMaster.SystemPrompt, ClaudeMaster.Schema);
                case AiTarget.Instrument: return (ClaudeInstrument.SystemPrompt, ClaudeInstrument.Schema);
                case AiTarget.Critique: return (ClaudeCritique.SystemPrompt, ClaudeCritique.Schema);
                default: return (ClaudePrompt.SystemPrompt, ClaudePrompt.Schema);
            }
        }

        ComposerState State => s.State;

        public void SetTarget(AiTarget t) => SetOption(() => State.aiTarget = t);

        /// <summary>メニューの項目を選ぶ：パートを名指しする項目ならカーソルもそのチャンネルへ。</summary>
        public void SetTask(int index)
        {
            if (index < 0 || index >= ClaudePrompt.Tasks.Length) return;
            var (target, ch) = ClaudePrompt.Tasks[index];
            SetOption(() =>
            {
                State.aiTarget = target;
                if (ch >= 0) { State.cursorCh = ch; State.Clamp(); }
            });
        }

        /// <summary>下書きのひな形を選ぶ：対象を「曲の下書き」にして依頼欄にひな形を入れる。</summary>
        public void UseDraftPreset(int index)
        {
            var presets = ClaudePrompt.DraftPresets;
            if (index < 0 || index >= presets.Length) return;
            SetOption(() =>
            {
                State.aiTarget = AiTarget.Draft;
                State.aiPrompt = presets[index].brief;
            });
        }
        public void SetModel(int i) => SetOption(() => State.aiModel = Math.Max(0, Math.Min(ClaudePrompt.ModelIds.Length - 1, i)));
        public void SetPrompt(string text) => State.aiPrompt = text ?? "";
        public void SetLockBars(string text) => SetOption(() => State.aiLockBars = text ?? "");
        public void SetDraftAuto(bool on) => SetOption(() => State.aiDraftAuto = on);
        public void SetDraftFinish(bool on) => SetOption(() => State.aiDraftFinish = on);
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

        /// <summary>依頼を送る。送れたら true（結果は後で書き込まれる）。</summary>
        public bool Request()
        {
            var song = s.Song;
            var p = s.CurrentPattern;
            if (song == null || p == null || Busy) return false;
            var target = State.aiTarget;
            int ch = State.cursorCh;
            if (!s.CanEdit()) return false;
            if (target == AiTarget.Draft) return StartDraft(song);
            // 下書きの途中でほかの依頼をしたら、下書きはそこで終える（ここまでの内容は残る）
            if (AddressingComments) EndComments(null, false);
            if (Drafting) EndDraft(null, false);
            // 比べる設定なら、この依頼だけ知識あり / なしの 2 通りで送る（講評は比べない）
            compareNext = State.aiCompare && target != AiTarget.Critique;
            try
            {
                switch (target)
                {
                    case AiTarget.Structure: return RequestStructure(song, State.aiPrompt);
                    case AiTarget.Mix: return RequestMix(song);
                    case AiTarget.Master: return RequestMaster(song);
                    case AiTarget.Instrument: return RequestInstrument(song);
                    case AiTarget.Critique: return RequestCritique(song);
                }

                NoteScope(out int from, out int to, out _);
                return RequestNotes(song, target, ch, from, to, State.aiPrompt, null, null);
            }
            finally { compareNext = false; }
        }

        /// <summary>音符を書く依頼で書き換える行の範囲（ピアノロールの選択があればその範囲、なければカーソル行から Rows 行）。</summary>
        public void NoteScope(out int from, out int to, out bool fromSelection)
        {
            var p = State.CurrentPattern;
            int tl = p != null ? p.TrackLength(State.cursorCh) : 0;
            var sel = roll.Selection;
            var picked = sel.Count > 0 ? roll.Notes().Where(n => sel.Contains(n.start)).ToList() : null;
            fromSelection = picked != null && picked.Count > 0;
            if (fromSelection)
            {
                from = picked.Min(n => n.start);
                to = picked.Max(n => n.End);
            }
            else
            {
                from = State.cursorRow % Math.Max(1, tl);
                to = from + State.assistRows;
            }
            to = Math.Min(to, tl);
        }

        int RowsPerBar => Math.Max(1, s.Song.rowsPerBeat) * 4;
        /// <summary>固定した小節（設定の分に、この依頼だけの extra を足す）。</summary>
        HashSet<int> LockedBars(HashSet<int> extra = null)
        {
            var set = new HashSet<int>(LockedBarsSetting());
            if (extra != null) set.UnionWith(extra);
            return set;
        }

        // 直近のノート依頼だけで固定した小節（コメント対応でコメントの無い小節）
        HashSet<int> lastLockExtra;

        static string JoinExtra(string a, string b) =>
            string.IsNullOrWhiteSpace(a) ? b : string.IsNullOrWhiteSpace(b) ? a : a.TrimEnd() + "\n" + b;

        /// <summary>ノートの依頼文に添える文脈（固定した小節の注意は今の設定から作る）。</summary>
        string NoteExtra(string baseExtra, AiTarget target, int from, int to, HashSet<int> lockExtra = null) =>
            JoinExtra(baseExtra, target == AiTarget.Chords ? null : ClaudePrompt.LockNote(LockedBars(lockExtra), RowsPerBar, from, to));

        /// <summary>今のパターンの ch・行 from..to-1 にノート（とコード）を頼む。written は書き込めた後に呼ぶ。</summary>
        bool RequestNotes(Song song, AiTarget target, int ch, int from, int to, string text, string baseExtra, Action written, HashSet<int> lockExtra = null)
        {
            if (target != AiTarget.Chords && IsChannelLocked(ch))
            {
                SetStatus(Loc.T($"ch{ch} {s.Song.ChannelName(ch)} は固定中ですわ。固定を外してから頼んでくださいまし", $"ch{ch} {s.Song.ChannelName(ch)} is locked. Unlock it before asking"), true);
                return false;
            }
            if (target != AiTarget.Chords && s.Song.Kind(ch) == ChannelKind.Dpcm)
            {
                SetStatus(Loc.T("DPCM のチャンネルには提案を書けませんわ。サンプルの番号は手で置いてくださいまし", "Suggestions cannot be written on the DPCM channel. Place the sample numbers by hand"), true);
                return false;
            }
            if (target != AiTarget.Chords && to <= from)
            {
                SetStatus(Loc.T("トラックの終わりですわ。カーソルを手前に置いてくださいまし", "End of the track. Move the cursor earlier"), true);
                return false;
            }

            var (min, max, _) = s.Song.Kind(ch) == ChannelKind.Noise
                ? (ClaudePrompt.DrumMinKey, ClaudePrompt.DrumMaxKey, 0)
                : AssistCommands.PitchRange(song.Kind(ch));
            var req = new ClaudePrompt.Request
            {
                target = target, channel = ch, from = from, to = to, minPitch = min, maxPitch = max, text = text,
                extra = NoteExtra(baseExtra, target, from, to, lockExtra),
            };
            int pi = State.patternIndex, oi = State.orderIndex;
            return Send(target, ClaudePrompt.BuildUserMessage(song, pi, oi, req),
                Loc.T($"{ClaudePrompt.TargetLabel(target, song, ch)}、行 {from}〜{to - 1}", $"{ClaudePrompt.TargetLabel(target, song, ch)}, rows {from}-{to - 1}"),
                NoteStale(song, pi, req),
                () =>
                {
                    lastReq = req;
                    lastSong = song;
                    lastPattern = pi;
                    lastOrder = oi;
                    lastBaseExtra = baseExtra;
                    lastLockExtra = lockExtra;
                    originalNotes = target != AiTarget.Chords ? roll.NotesAt(pi, ch).Where(n => n.start >= req.from && n.start < req.to).ToList() : null;
                    originalChords = song.GetPattern(pi).chords ?? "";
                },
                written: written, check: NoteCheck(req, lockExtra));
        }

        /// <summary>ノートの依頼の返答を調べる条件。</summary>
        ClaudeCheck.Context NoteCheck(ClaudePrompt.Request req, HashSet<int> lockExtra = null) => new ClaudeCheck.Context
        {
            target = req.target, from = req.from, to = req.to, minPitch = req.minPitch, maxPitch = req.maxPitch,
            drums = s.Song.Kind(req.channel) == ChannelKind.Noise, key = s.Song.Key, rowsPerBar = RowsPerBar,
            lockedBars = req.target == AiTarget.Chords ? new HashSet<int>() : LockedBars(lockExtra),
        };

        /// <summary>ノートの依頼：書き込み先（依頼したパターン・チャンネル）がまだあるか。カーソルがよそへ移っていても書き込む。</summary>
        Func<string> NoteStale(Song song, int pi, ClaudePrompt.Request req) =>
            () => s.Song == song && NoteTargetExists(pi, req.channel)
                ? null : Loc.T("返答の間に曲が変わったか、書き込み先のパターン・チャンネルが無くなったので、提案は書き込みませんでしたわ", "The song changed or the target pattern / channel is gone, so the suggestion was not written");

        bool NoteTargetExists(int pi, int ch) => s.Song?.GetPattern(pi) != null && ch >= 0 && ch < s.Song.Channels;

        /// <summary>曲全体への依頼：返答までに曲が替わっていたら書き込まない。</summary>
        Func<string> SongStale(Song song) =>
            () => s.Song == song ? null : Loc.T("返答の間に曲が変わったので、提案は書き込みませんでしたわ", "The song changed while waiting, so the suggestion was not written");

        /// <summary>パターンに依らない依頼（曲構成・ミックス・マスタリング・音色）を覚える。</summary>
        void RememberSongRequest(Song song, ClaudePrompt.Request req)
        {
            lastReq = req;
            lastSong = song;
            lastPattern = -1;
        }

        bool RequestStructure(Song song, string request, Action written = null) =>
            Send(AiTarget.Structure, ClaudeStructure.BuildUserMessage(song, request), Loc.T("曲構成", "structure"),
                SongStale(song),
                () =>
                {
                    RememberSongRequest(song, new ClaudePrompt.Request { target = AiTarget.Structure });
                    originalPatternCount = song.patterns.Count;
                    originalOrder = new List<int>(song.order);
                    originalTranspose = new List<int>(song.orderTranspose);
                    originalIds = new List<int>(song.orderIds);
                },
                written: written);

        bool RequestInstrument(Song song)
        {
            int ch = State.cursorCh, index = s.ChannelInstrument(ch);
            var inst = index >= 0 && index < song.instruments.Count ? song.instruments[index] : null;
            if (inst == null)
            {
                SetStatus(Loc.T("このチャンネルの楽器がありませんわ", "This channel has no instrument"), true);
                return false;
            }
            string text = State.aiPrompt;
            return Send(AiTarget.Instrument, ClaudeInstrument.BuildUserMessage(song, ch, index, text), Loc.T($"音色 #{index} {inst.name}", $"sound #{index} {inst.name}"),
                InstrumentStale(song, ch, index),
                () =>
                {
                    RememberSongRequest(song, new ClaudePrompt.Request { target = AiTarget.Instrument, channel = ch, text = text });
                    lastInstrument = index;
                    originalInstrument = inst.Clone();
                });
        }

        Func<string> InstrumentStale(Song song, int ch, int index) =>
            () => s.Song == song && s.ChannelInstrument(ch) == index && index < song.instruments.Count
                ? null : Loc.T("返答の間に曲かチャンネルの楽器が変わったので、提案は書き込みませんでしたわ", "The song or the channel instrument changed while waiting, so the suggestion was not written");

        bool RequestCritique(Song song, Action written = null) =>
            Send(AiTarget.Critique, ClaudeCritique.BuildUserMessage(song, State.aiPrompt), Loc.T("講評", "critique"),
                () => s.Song == song ? null : Loc.T("返答の間に曲が変わったので、講評は捨てましたわ", "The song changed while waiting, so the critique was dropped"), () => { }, written: written);

        // ---- 選んだ案を言葉で直す

        /// <summary>書き込んだ案を、依頼欄の言葉で直してもらえるか（ノートと音色の依頼）。</summary>
        public bool CanRefine => !Busy && Chosen >= 0 && Chosen < candidates.Count &&
                                 (ClaudePrompt.IsNoteTarget(lastReq.target) || lastReq.target == AiTarget.Instrument);

        /// <summary>
        /// いま書き込まれている案を、依頼欄の言葉（例「後半をもっと跳ねて」）で直してもらう。
        /// 新しい 3 案はこの案の変化形で、「元に戻す」は最初の依頼の前の内容に戻る。
        /// </summary>
        public bool Refine()
        {
            if (!CanRefine || !s.CanEdit()) return false;
            string feedback = State.aiPrompt;
            if (string.IsNullOrWhiteSpace(feedback))
            {
                SetStatus(Loc.T("直してほしいことを依頼欄に書いてくださいまし", "Write what to change in the request box"), true);
                return false;
            }
            string why = Mismatch();
            if (why != null)
            {
                SetStatus(why, true);
                return false;
            }
            var song = s.Song;
            string comment = candidates[Chosen].comment, message;
            Func<string> stale;
            ClaudeCheck.Context check = null;
            if (lastReq.target == AiTarget.Instrument)
            {
                message = ClaudeInstrument.BuildUserMessage(song, lastReq.channel, lastInstrument, lastReq.text);
                stale = InstrumentStale(song, lastReq.channel, lastInstrument);
            }
            else
            {
                var req = lastReq;
                req.extra = NoteExtra(lastBaseExtra, req.target, req.from, req.to, lastLockExtra);
                message = ClaudePrompt.BuildUserMessage(song, lastPattern, lastOrder, req);
                stale = NoteStale(song, lastPattern, req);
                check = NoteCheck(req, lastLockExtra);
            }
            // 元の内容（Choose(-1) で戻す先）は最初の依頼のまま残す
            return Send(lastReq.target, message + ClaudePrompt.RefineSection(comment, feedback), Loc.T("直し", "refine"), stale, () => { }, check: check);
        }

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
                SetStatus(Loc.T($"知らない依頼の種類ですわ（{n.target}）", $"Unknown request type ({n.target})"), true);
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
            if (!ClaudePrompt.IsNoteTarget(target.Value)) return Request();
            if (!s.CanEdit()) return false;
            if (Drafting) EndDraft(null, false);
            // パターンについての提案なので、トラック全体を頼む
            int ch = State.cursorCh;
            State.cursorRow = 0;
            roll.ClearSelection();
            return RequestNotes(song, target.Value, ch, 0, s.CurrentPattern.TrackLength(ch), State.aiPrompt, null, null);
        }

        bool RequestMix(Song song, Action written = null) =>
            Send(AiTarget.Mix, ClaudeMix.BuildUserMessage(song, State.aiPrompt), Loc.T("ミックス", "mix"),
                SongStale(song),
                () =>
                {
                    RememberSongRequest(song, new ClaudePrompt.Request { target = AiTarget.Mix });
                    song.Validate();
                    originalMixer = song.mixer.Select(m => m.Clone()).ToList();
                    originalEffects = song.effects.Clone();
                }, written: written);

        /// <summary>
        /// マスタリング：まず曲をチェーンなしで解析し（バックグラウンド）、結果を添えて送る。
        /// 返ってきた候補はそれぞれ目標ラウドネスにゲインを合わせてから書き込む（音量差でなく音色で聴き比べられるように）。
        /// </summary>
        bool RequestMaster(Song song, Action written = null)
        {
            song.Validate();
            var original = song.master.Clone();
            var dry = original.Clone();
            dry.enabled = false;
            string request = State.aiPrompt;
            bool compare = compareNext;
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
                    SetStatus(Loc.T("解析に失敗しましたわ：", "Analysis failed: ") + error, true);
                    return;
                }
                if (report.mix.Silent)
                {
                    SetStatus(Loc.T("音が出ていないので、マスタリングできませんわ", "The song is silent, so it cannot be mastered"), true);
                    written?.Invoke(); // 下書きの仕上げなら、マスタリングを飛ばして次へ
                    return;
                }
                if (s.Song != song)
                {
                    SetStatus(Loc.T("解析の間に曲が変わったので、送りませんでしたわ", "The song changed during analysis, so nothing was sent"), true);
                    return;
                }
                compareNext = compare;
                Send(AiTarget.Master, ClaudeMaster.BuildUserMessage(song, report, request), Loc.T("マスタリング", "mastering"),
                    SongStale(song),
                    () =>
                    {
                        RememberSongRequest(song, new ClaudePrompt.Request { target = AiTarget.Master });
                        originalMaster = original;
                    },
                    list => RunBackground(() => ClaudeMaster.MatchGains(song, original, list)),
                    Loc.T("3 案のラウドネスをそろえています…", "Matching the loudness of the 3 options…"), written);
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
            bool compare = compareNext && target != AiTarget.Critique;
            compareNext = false;
            int id = ++requestId;
            Busy = true;
            SetStatus(compare
                ? Loc.T($"Claude が考えています…（{what}・知識あり / なしの 2 通りを同時に）", $"Claude is thinking… ({what}, with and without the knowledge at once)")
                : Loc.T($"Claude が考えています…（{what}）", $"Claude is thinking… ({what})"), false);
            sendingTarget = target;
            int n = compare ? 2 : 1, left = n;
            bool aKnows = !compare || Rng.Next(2) == 0;
            var sides = new Side[n];
            var cancels = new Action[n];
            cancel = () => { foreach (var c in cancels) c?.Invoke(); };
            for (int k = 0; k < n; k++)
            {
                int side = k;
                sides[k] = new Side { knowledge = k == 0 ? aKnows : !aKnows };
                Ask(id, model, message, sides[k], check, c => cancels[side] = c, () =>
                {
                    if (--left == 0) Finish(id, target, sides, model, stale, remember, prepare, preparing, written, check);
                });
            }
            return true;
        }

        /// <summary>全部の片側が返ってきたら、候補をまとめて（比較なら A 組・B 組の順に）書き込む。</summary>
        async void Finish(int id, AiTarget target, Side[] sides, string model, Func<string> stale, Action remember,
            Func<List<ClaudeReply.Suggestion>, Task> prepare, string preparing, Action written, ClaudeCheck.Context check)
        {
            {
                Busy = false;
                cancel = null;
                var ok = sides.Where(x => x.list != null).ToList();
                if (ok.Count == 0)
                {
                    SetStatus(sides[0].error, true);
                    return;
                }
                bool compared = ok.Count == 2;
                var list = new List<ClaudeReply.Suggestion>();
                var labels = new List<string>();
                for (int k = 0; k < sides.Length; k++)
                {
                    if (sides[k].list == null) continue;
                    for (int j = 0; j < sides[k].list.Count; j++)
                    {
                        list.Add(sides[k].list[j]);
                        labels.Add(compared ? (k == 0 ? "A" : "B") + (j + 1) : Loc.T($"案{j + 1}", $"#{j + 1}"));
                    }
                }
                string failed = sides.Length == 2 && !compared
                    ? Loc.T("片方の依頼が失敗したので比べられませんでした（", "One of the two requests failed, so there is nothing to compare (") + sides.First(x => x.list == null).error + Loc.T("）", ")")
                    : null;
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
                    SetStatus(Loc.T($"講評が届きましたわ（指摘 {c.points.Length} 件・次の一手 {c.next.Length} 件）", $"Critique received ({c.points.Length} notes, {c.next.Length} next steps)"), false);
                    written?.Invoke();
                    return;
                }
                candidates = list;
                candidateLabels = labels;
                candidateStats = check != null ? list.Select(sg => ClaudeCheck.Stats(sg, check)).ToList() : null;
                CheckSummary = CheckLine(sides, compared);
                Comparison = compared ? new CompareResult(sides, model) : null;
                remember();
                Chosen = -1;
                bool chosen = Choose(0);
                if (failed != null) SetStatus(failed, true);
                if (chosen) written?.Invoke();
            }
        }

        /// <summary>
        /// 片側を頼む：送って読み、手元のチェックで問題が見つかれば前の答えと問題を添えて 1 回だけ頼み直す。
        /// 直しの方が問題が多ければ最初の答えを使い、直しが失敗しても最初の答えを使う。
        /// </summary>
        void Ask(int id, string model, string message, Side side, ClaudeCheck.Context check, Action<Action> setCancel, Action done)
        {
            Go(message, false);

            void Go(string msg, bool retry)
            {
                sendingKnowledge = side.knowledge;
                setCancel(send(model, msg, (json, netError) =>
                {
                    if (id != requestId) return;
                    if (ClaudeClient.UsageLine(json) is string u) side.usage.Add(u);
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
        static string CheckLine(Side[] sides, bool compared)
        {
            var parts = new List<string>();
            for (int k = 0; k < sides.Length; k++)
            {
                var x = sides[k];
                if (x.list == null || !x.retried) continue;
                string who = compared ? (k == 0 ? "A: " : "B: ") : "";
                parts.Add(who + Loc.T($"{x.problemsBefore} 件見つけて頼み直し → 残り {x.problemsAfter} 件", $"found {x.problemsBefore}, asked again → {x.problemsAfter} left"));
            }
            return parts.Count == 0 ? null : Loc.T("自動チェック: ", "Automatic check: ") + string.Join(Loc.T("／", " / "), parts);
        }

        /// <summary>依頼を中止する。下書きの途中なら下書きも止める（ここまで書いた内容は残る）。</summary>
        public void Cancel()
        {
            if (!Busy && !Drafting && !AddressingComments) return;
            bool wasDrafting = Drafting, wasComments = AddressingComments;
            if (Busy)
            {
                requestId++;
                Busy = false;
                var c = cancel;
                cancel = null;
                c?.Invoke();
            }
            if (wasComments) EndComments(Loc.T("コメント対応を止めましたわ。ここまでの直しは差分で確かめられます", "Comment pass stopped. Review what was changed so far in the diff"), false);
            else if (wasDrafting) EndDraft(Loc.T("下書きを止めましたわ。ここまでの内容は残っています", "Draft stopped. What was written so far is kept"), false);
            else SetStatus(Loc.T("中止しましたわ", "Cancelled"), false);
        }

        /// <summary>候補を書き込める状態か（だめなら理由）。</summary>
        string Mismatch()
        {
            if (s.Song != lastSong) return Loc.T("曲が変わったので、候補は切り替えられませんわ", "The song changed, so options cannot be switched");
            switch (lastReq.target)
            {
                case AiTarget.Structure:
                    return s.Song.patterns.Count < originalPatternCount ? Loc.T("パターンが減ったので、候補は切り替えられませんわ", "Patterns were removed, so options cannot be switched") : null;
                case AiTarget.Mix:
                case AiTarget.Master:
                    return null;
                case AiTarget.Instrument:
                    return lastInstrument < s.Song.instruments.Count ? null : Loc.T("楽器が減ったので、候補は切り替えられませんわ", "Instruments were removed, so options cannot be switched");
                default:
                    return NoteTargetExists(lastPattern, lastReq.channel)
                        ? null : Loc.T("書き込み先のパターン・チャンネルが無くなったので、候補は切り替えられませんわ", "The target pattern / channel is gone, so options cannot be switched");
            }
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
            Chosen = i;
            switch (req.target)
            {
                case AiTarget.Master: ChooseMaster(i); return true;
                case AiTarget.Mix: ChooseMix(i); return true;
                case AiTarget.Structure: ChooseStructure(i); return true;
                case AiTarget.Instrument: ChooseInstrument(i); return true;
            }
            if (i < 0)
            {
                var target = s.Song.GetPattern(lastPattern);
                if (req.target != AiTarget.Melody && target.chords != originalChords)
                    s.ModifySong("AI Original", _ => target.chords = originalChords);
                if (originalNotes != null) roll.ReplaceRange("AI Original", lastPattern, req.channel, req.from, req.to, originalNotes);
                SetStatus(Loc.T("依頼前の内容に戻しましたわ", "Restored the content from before the request"), false);
                return true;
            }
            ShowOption(i, ApplyNotes(candidates[i], req));
            return true;
        }

        /// <summary>曲構成の候補 i（-1 は依頼前）にする：足したパターンを外し順序表を戻してから組み立てる（1 回の Undo）。</summary>
        void ChooseStructure(int i)
        {
            string order = null;
            s.ModifySong(i < 0 ? "AI Original" : "AI Structure", song =>
            {
                song.patterns.RemoveRange(originalPatternCount, song.patterns.Count - originalPatternCount);
                song.order = new List<int>(originalOrder);
                song.orderTranspose = new List<int>(originalTranspose);
                song.orderIds = new List<int>(originalIds);
                if (i >= 0) order = ClaudeStructure.Build(song, candidates[i].sections, originalPatternCount);
            });
            // 順序表が組み直されたので開始位置は曲の頭へ
            if (s.Song != null) State.SetStart(0, s.Song.order[0], 0);
            if (i < 0) SetStatus(Loc.T("依頼前の構成に戻しましたわ", "Restored the structure from before the request"), false);
            else if (order == null) SetStatus(OptionPrefix(i) + Loc.T("構成が空でしたわ", "the structure was empty"), true);
            else ShowOption(i, order);
        }

        /// <summary>音色の候補 i（-1 は依頼前）を楽器に書き込む（1 回の Undo）。</summary>
        void ChooseInstrument(int i)
        {
            var inst = i < 0
                ? originalInstrument.Clone()
                : ClaudeInstrument.Build(originalInstrument, candidates[i].instrument, s.Song.Kind(lastReq.channel));
            s.ModifySong(i < 0 ? "AI Original" : "AI Instrument", song => song.instruments[lastInstrument] = inst);
            if (i < 0) SetStatus(Loc.T("依頼前の音色に戻しましたわ", "Restored the sound from before the request"), false);
            else ShowOption(i, $"#{lastInstrument} {inst.name}");
        }

        /// <summary>マスタリングの候補 i（-1 は依頼前）にする（1 回の Undo）。</summary>
        void ChooseMaster(int i)
        {
            var m = i < 0 ? originalMaster.Clone() : ClaudeMaster.Build(originalMaster, candidates[i].master);
            s.ModifySong(i < 0 ? "AI Original" : "AI Master", song => song.master = m.Clone());
            if (i < 0) SetStatus(Loc.T("依頼前のマスターに戻しましたわ", "Restored the master from before the request"), false);
            else ShowOption(i, ClaudeMaster.Label(m));
        }

        /// <summary>ミックスの候補 i（-1 は依頼前）にする：ミキサーを依頼前に戻してから書く（1 回の Undo）。ミュート / ソロは今のまま。</summary>
        void ChooseMix(int i)
        {
            string label = null;
            s.ModifySong(i < 0 ? "AI Original" : "AI Mix", song =>
            {
                song.Validate();
                for (int c = 0; c < originalMixer.Count && c < song.mixer.Count; c++)
                {
                    var m = originalMixer[c].Clone();
                    m.mute = song.mixer[c].mute;
                    m.solo = song.mixer[c].solo;
                    song.mixer[c] = m;
                }
                song.effects = originalEffects.Clone();
                if (i >= 0) label = ClaudeMix.Apply(song, candidates[i]);
            });
            if (i < 0) SetStatus(Loc.T("依頼前のミックスに戻しましたわ", "Restored the mix from before the request"), false);
            else if (label == null) SetStatus(OptionPrefix(i) + Loc.T("ミックスが空でしたわ", "the mix was empty"), true);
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
        IEnumerable<RollNote> DrumNotes(List<MelodyModel.Note> notes, int to)
        {
            for (int i = 0; i < notes.Count; i++)
            {
                var hit = UniDAW.Midi.DrumMap.Map(notes[i].pitch);
                int end = i + 1 < notes.Count ? notes[i + 1].start : to;
                yield return new RollNote(notes[i].start, Math.Max(1, end - notes[i].start), hit.pitch, Cell.NoteCell(hit.pitch, DrumInstrument(hit.instrument)));
            }
        }

        /// <summary>既定の楽器番号を、この曲で同じ名前の楽器に読み替える（無ければ番号のまま、範囲外ならチャンネルの楽器）。</summary>
        int DrumInstrument(int defaultIndex)
        {
            var defaults = Song.DefaultInstruments();
            var list = s.Song.instruments;
            if (defaultIndex >= 0 && defaultIndex < defaults.Count)
            {
                string name = defaults[defaultIndex].name;
                int found = list.FindIndex(i => i != null && string.Equals(i.name, name, StringComparison.OrdinalIgnoreCase));
                if (found >= 0) return found;
            }
            return defaultIndex >= 0 && defaultIndex < list.Count ? defaultIndex : s.ChannelInstrument(s.Song.Channels - 1);
        }

        /// <summary>ノート・コードの候補を書き込み、書いた内容の説明を返す。</summary>
        string ApplyNotes(ClaudeReply.Suggestion sg, ClaudePrompt.Request req)
        {
            string done = "";
            if (req.target != AiTarget.Melody && sg.chords.Trim().Length > 0)
            {
                ChordProgression.Parse(sg.chords, s.Song.Key, out string chordError);
                var target = s.Song.GetPattern(lastPattern);
                s.ModifySong("AI Chords", _ => target.chords = sg.chords.Trim());
                done += Loc.T($"コード {sg.chords.Trim()}", $"Chords {sg.chords.Trim()}") + (chordError != null ? Loc.T($"（{chordError}）", $" ({chordError})") : "");
            }
            if (req.target != AiTarget.Chords)
            {
                var notes = ClaudeReply.FitNotes(sg.notes, req.from, req.to, req.minPitch, req.maxPitch);
                int inst = s.ChannelInstrument(req.channel);
                var written = KeepLockedBars((s.Song.Kind(req.channel) == ChannelKind.Noise
                    ? DrumNotes(notes, req.to)
                    : notes.Select(n => new RollNote(n.start, n.length, n.pitch, Cell.NoteCell(n.pitch, inst)))).ToList(), req.from, req.to, out int kept);
                roll.ReplaceRange("AI Suggest", lastPattern, req.channel, req.from, req.to, written);
                done += (done.Length > 0 ? " / " : "") + Loc.T($"{written.Count - kept} 音（行 {req.from}〜{req.to - 1}）", $"{written.Count - kept} notes (rows {req.from}-{req.to - 1})") + (kept > 0 ? Loc.T($"・固定 {kept} 音", $", {kept} locked") : "");
            }
            return done;
        }

        /// <summary>
        /// 固定した小節を守る：そこに始まる新しいノートは捨て、固定小節にはみ出すノートはその手前で切り、
        /// 固定小節に始まる今のノートはそのまま残す。kept は残した今のノートの数。
        /// </summary>
        List<RollNote> KeepLockedBars(List<RollNote> added, int from, int to, out int kept)
        {
            kept = 0;
            var bars = LockedBars(lastLockExtra);
            if (bars.Count == 0) return added;
            int rowsPerBar = RowsPerBar;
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
            var current = roll.NotesAt(lastPattern, lastReq.channel).Where(n => n.start >= from && n.start < to && Locked(n.start)).ToList();
            kept = current.Count;
            result.AddRange(current);
            return result.OrderBy(n => n.start).ToList();
        }
    }
}
