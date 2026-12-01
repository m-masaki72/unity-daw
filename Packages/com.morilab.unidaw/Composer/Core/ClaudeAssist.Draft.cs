using System;
using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    // 曲の下書き：概要から曲構成を頼み、順序表に出るパターンごとに各チャンネル、最後に仕上げ（ミックス → マスタリング → 講評）を順に頼む。
    // セクション下書きは、編集中のエントリの後ろに足す 1 セクションの構成を頼み、そのセクションの各チャンネルだけを頼む（仕上げはしない）。
    // どちらも何段も続けて頼むので、案は 1 つずつ。
    public sealed partial class ClaudeAssist
    {
        sealed class DraftStep
        {
            public int pattern, channel, order;
            public AiTarget target;
            public string section;
        }

        Song draftSong;
        string draftBrief;
        List<DraftStep> draftSteps;
        int draftNext, draftLead = -1;
        /// <summary>仕上げ（ミックス → マスタリング → 講評）のうち済んだ段の数。</summary>
        int draftFinish;

        static string[] FinishNames => Loc.English ? FinishNamesEn : FinishNamesJa;
        static readonly string[] FinishNamesJa = { "ミックス", "マスタリング", "講評" };
        static readonly string[] FinishNamesEn = { "mix", "mastering", "critique" };

        /// <summary>曲の下書きの途中か（「次へ」で進める・中止で止める）。</summary>
        public bool Drafting { get; private set; }

        /// <summary>セクション下書きの途中か。</summary>
        public bool DraftingSection => Drafting && draftAfter >= 0;

        /// <summary>セクション下書きで、新しいセクションを後ろに足すエントリ（曲全体の下書きは -1）。</summary>
        int draftAfter = -1;

        /// <summary>下書きを始めたときのパターン削除の回数（途中で消したら番号がずれるので止める）。</summary>
        int draftRemovals;

        bool DraftFinishes => State.aiDraftFinish && !DraftingSection;

        /// <summary>下書きの進み具合（表示用）。</summary>
        public string DraftProgress
        {
            get
            {
                if (!Drafting) return "";
                if (draftSteps == null)
                    return DraftingSection
                        ? Busy ? Loc.T("下書き：セクションを考えています", "Draft: planning the section") : Loc.T("下書き：セクションを聴いて「次へ」", "Draft: check the section, then Next")
                        : Busy ? Loc.T("下書き：曲構成を考えています", "Draft: planning the structure") : Loc.T("下書き：曲構成を聴いて「次へ」", "Draft: check the structure, then Next");
                if (draftNext >= draftSteps.Count)
                    return DraftFinishes && draftFinish < FinishNames.Length
                        ? Loc.T($"下書き：仕上げ ・ 次は{FinishNames[draftFinish]}", $"Draft: finishing · next: {FinishNames[draftFinish]}") + (Busy ? Loc.T("（考えています）", " (thinking)") : "")
                        : Loc.T("下書き：仕上げ", "Draft: finishing");
                var st = draftSteps[draftNext];
                return Loc.T($"下書き {draftNext}/{draftSteps.Count} 済み ・ 次は {st.section} の{ClaudePrompt.PartName(s.Song, st.channel)}", $"Draft {draftNext}/{draftSteps.Count} done · next: {ClaudePrompt.PartName(s.Song, st.channel)} for {st.section}");
            }
        }


        int draftPatternCount;
        bool draftStructured;

        /// <summary>依頼欄の概要から曲の下書きを始める：まず曲構成（section なら編集中のエントリの後ろに足す 1 セクション）を頼む。</summary>
        bool StartDraft(Song song, string text, bool section = false)
        {
            string brief = (text ?? "").Trim();
            if (brief.Length == 0)
            {
                SetStatus(section
                    ? Loc.T("作りたいセクションを依頼欄に書いてください（例：サビ。今の B メロから盛り上げて続ける）", "Describe the section in the request box (e.g. chorus, lifting from the current bridge)")
                    : Loc.T("どんな曲にしたいか依頼欄に書いてください（例：明るいフィールド曲、BPM 150、イントロ・A・B・サビ）", "Describe the song in the request box (e.g. bright overworld theme, BPM 150, intro / verse / bridge / chorus)"), true);
                return false;
            }
            draftAfter = section ? Math.Max(0, Math.Min(State.orderIndex, song.order.Count - 1)) : -1;
            draftRemovals = s.PatternRemovals;
            Drafting = true;
            draftSong = song;
            draftBrief = brief;
            draftSteps = null;
            draftStructured = false;
            draftNext = 0;
            draftLead = -1;
            draftFinish = 0;
            draftPatternCount = song.patterns.Count;
            return RequestStructure(song, DraftRequest(AiTarget.Structure), draftAfter);
        }

        void EndDraft(string message, bool error)
        {
            Drafting = false;
            draftSong = null;
            draftSteps = null;
            if (message != null) SetStatus(message, error);
            else s.NotifyChanged();
        }

        /// <summary>下書きの 1 段が書き込めた：次へ進め、おまかせなら続けて頼む。</summary>
        void DraftWritten()
        {
            if (!Drafting) return;
            if (draftSteps == null) draftStructured = true;
            else if (draftNext >= draftSteps.Count) draftFinish++;
            else
            {
                if (draftSteps[draftNext].channel == 0 && draftLead < 0) draftLead = draftSteps[draftNext].pattern;
                draftNext++;
            }
            if (State.aiDraftAuto) DraftNext();
            else s.NotifyChanged();
        }

        /// <summary>
        /// 下書きの次の段を頼む（曲構成の後は、順序表に出るパターンごとに各チャンネル）。
        /// すでに書いてあるパターンのチャンネルと、固定したチャンネルは飛ばす。
        /// </summary>
        public bool DraftNext()
        {
            if (!Drafting || Busy) return false;
            var song = s.Song;
            if (song != draftSong)
            {
                EndDraft(Loc.T("曲が変わったので、下書きを終えました", "The song changed, so the draft was stopped"), true);
                return false;
            }
            if (s.PatternRemovals != draftRemovals)
            {
                EndDraft(Loc.T("パターンを消したので、下書きを終えました", "A pattern was deleted, so the draft was stopped"), true);
                return false;
            }
            if (!s.CanEdit()) return false;
            if (draftSteps == null)
            {
                if (!draftStructured) return RequestStructure(song, DraftRequest(AiTarget.Structure), draftAfter);
                draftSteps = DraftSteps(song);
            }
            while (draftNext < draftSteps.Count &&
                   (IsChannelLocked(draftSteps[draftNext].channel) || draftSteps[draftNext].pattern >= song.patterns.Count))
                draftNext++;
            if (draftNext >= draftSteps.Count)
            {
                if (DraftFinishes && draftFinish < FinishNames.Length)
                {
                    switch (draftFinish)
                    {
                        case 0: return RequestMix(song, DraftRequest(AiTarget.Mix));
                        case 1: return RequestMaster(song, DraftRequest(AiTarget.Master));
                        default: return RequestCritique(song, DraftRequest(AiTarget.Critique));
                    }
                }
                EndDraft(DraftingSection
                    ? Loc.T("セクションができました。続きは次のセクションを頼んでください", "Section done. Ask for the next section to continue")
                    : draftFinish > 0
                    ? Loc.T("仕上げまでできました。講評の「次の一手」から気になるところを直してください", "Finished. Use the critique's next steps to polish what bothers you")
                    : Loc.T("下書きができました。気になるところは頼み直すか、講評で整えてください", "Draft done. Ask again or use a critique to polish it"), false);
                return true;
            }
            var st = draftSteps[draftNext];
            s.SelectPattern(st.pattern);
            State.orderIndex = st.order;
            State.cursorCh = st.channel;
            State.cursorRow = 0;
            State.Clamp();
            roll.ClearSelection();
            var r = DraftRequest(st.target);
            r.scope = AiScope.Track(st.pattern, st.order, st.channel, 0, song.patterns[st.pattern].TrackLength(st.channel));
            r.context = DraftContext(song, st);
            return RequestNotes(song, r);
        }

        /// <summary>下書きの段の依頼（依頼文は曲の概要、書けたら次の段へ）。</summary>
        AiRequest DraftRequest(AiTarget target) => new AiRequest { target = target, text = draftBrief, written = DraftWritten };

        List<DraftStep> DraftSteps(Song song)
        {
            var steps = new List<DraftStep>();
            var seen = new HashSet<int>();
            int first = 0, last = song.order.Count - 1;
            if (DraftingSection)
            {
                // 足したセクションだけ。メロディは前のエントリのものを引き継ぐ
                if (structureEntry < 0 || structureEntry >= song.order.Count) return steps;
                first = last = structureEntry;
                int prev = structureEntry - 1 >= 0 ? song.order[structureEntry - 1] : -1;
                if (prev >= 0 && prev < song.patterns.Count && RollNotes.Extract(song.patterns[prev], 0).Count > 0) draftLead = prev;
            }
            for (int oi = first; oi <= last; oi++)
            {
                int pi = song.order[oi];
                if (pi < 0 || pi >= song.patterns.Count || song.patterns[pi] == null || !seen.Add(pi)) continue;
                var p = song.patterns[pi];
                for (int ch = 0; ch < Song.BaseChannels; ch++)
                {
                    if (IsChannelLocked(ch)) continue;
                    if ((pi < draftPatternCount || DraftingSection) && RollNotes.Extract(p, ch).Count > 0) continue;
                    steps.Add(new DraftStep
                    {
                        pattern = pi, channel = ch, order = oi, section = ClaudeStructure.PatternName(song, pi),
                        target = ch == 0 && string.IsNullOrWhiteSpace(p.chords) ? AiTarget.MelodyAndChords : AiTarget.Melody,
                    });
                }
            }
            return steps;
        }

        /// <summary>下書きの各段に添える文脈：曲の概要・構成・この段の役目・最初に書いたメロディ（モチーフをそろえる）。</summary>
        string DraftContext(Song song, DraftStep st)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("## Song draft");
            sb.AppendLine(DraftingSection
                ? "This is one step of adding one new section to the song; the composer builds the song a section at a time, so it must " +
                  "continue naturally from the section before it. Request from the composer: " + draftBrief
                : "This is one step of drafting a whole new song section by section. Brief from the composer: " + draftBrief);
            sb.AppendLine("Structure: " + string.Join(" -> ", song.order.Where(i => i >= 0 && i < song.patterns.Count)
                .Select(i => $"{ClaudeStructure.PatternName(song, i)}[{i}]")));
            sb.AppendLine($"Now writing section \"{st.section}\" (pattern {st.pattern}), {ClaudePrompt.PartNameEn(song, st.channel)} part, " +
                          "for the whole section. Give the section its own role in the song (intro, verse, chorus...) while staying in one style.");
            var lead = draftLead >= 0 && draftLead < song.patterns.Count ? song.patterns[draftLead] : null;
            if (st.channel == 0 && lead != null && draftLead != st.pattern)
                sb.AppendLine($"Keep the song's motif: develop the earlier lead melody below (rhythm and contour) instead of inventing an unrelated one. " +
                              $"Earlier lead melody (section \"{ClaudeStructure.PatternName(song, draftLead)}\"): {ClaudePrompt.Part(song, lead, 0)}");
            else if (st.channel != 0)
                sb.AppendLine("Support the lead melody (ch0) and the chords of this section.");
            return sb.ToString();
        }
    }
}
