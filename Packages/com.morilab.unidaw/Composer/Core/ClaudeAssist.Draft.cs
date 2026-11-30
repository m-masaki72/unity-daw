using System;
using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    // 曲の下書き：概要から曲構成を頼み、順序表に出るパターンごとに各チャンネル、最後に仕上げ（ミックス → マスタリング → 講評）を順に頼む。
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

        /// <summary>下書きの進み具合（表示用）。</summary>
        public string DraftProgress
        {
            get
            {
                if (!Drafting) return "";
                if (draftSteps == null) return Busy ? Loc.T("下書き：曲構成を考えています", "Draft: planning the structure") : Loc.T("下書き：曲構成の案を選んで「次へ」", "Draft: pick a structure, then Next");
                if (draftNext >= draftSteps.Count)
                    return State.aiDraftFinish && draftFinish < FinishNames.Length
                        ? Loc.T($"下書き：仕上げ ・ 次は{FinishNames[draftFinish]}", $"Draft: finishing · next: {FinishNames[draftFinish]}") + (Busy ? Loc.T("（考えています）", " (thinking)") : "")
                        : Loc.T("下書き：仕上げ", "Draft: finishing");
                var st = draftSteps[draftNext];
                return Loc.T($"下書き {draftNext}/{draftSteps.Count} 済み ・ 次は {st.section} の{ClaudePrompt.PartName(s.Song, st.channel)}", $"Draft {draftNext}/{draftSteps.Count} done · next: {ClaudePrompt.PartName(s.Song, st.channel)} for {st.section}");
            }
        }


        int draftPatternCount;
        bool draftStructured;

        /// <summary>依頼欄の概要から曲の下書きを始める：まず曲構成を頼む。</summary>
        bool StartDraft(Song song, string text)
        {
            string brief = (text ?? "").Trim();
            if (brief.Length == 0)
            {
                SetStatus(Loc.T("どんな曲にしたいか依頼欄に書いてくださいまし（例：明るいフィールド曲、BPM 150、イントロ・A・B・サビ）", "Describe the song in the request box (e.g. bright overworld theme, BPM 150, intro / verse / bridge / chorus)"), true);
                return false;
            }
            Drafting = true;
            draftSong = song;
            draftBrief = brief;
            draftSteps = null;
            draftStructured = false;
            draftNext = 0;
            draftLead = -1;
            draftFinish = 0;
            draftPatternCount = song.patterns.Count;
            return RequestStructure(song, DraftRequest(AiTarget.Structure));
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
                EndDraft(Loc.T("曲が変わったので、下書きを終えましたわ", "The song changed, so the draft was stopped"), true);
                return false;
            }
            if (!s.CanEdit()) return false;
            if (draftSteps == null)
            {
                if (!draftStructured) return RequestStructure(song, DraftRequest(AiTarget.Structure));
                draftSteps = DraftSteps(song);
            }
            while (draftNext < draftSteps.Count &&
                   (IsChannelLocked(draftSteps[draftNext].channel) || draftSteps[draftNext].pattern >= song.patterns.Count))
                draftNext++;
            if (draftNext >= draftSteps.Count)
            {
                if (State.aiDraftFinish && draftFinish < FinishNames.Length)
                {
                    switch (draftFinish)
                    {
                        case 0: return RequestMix(song, DraftRequest(AiTarget.Mix));
                        case 1: return RequestMaster(song, DraftRequest(AiTarget.Master));
                        default: return RequestCritique(song, DraftRequest(AiTarget.Critique));
                    }
                }
                EndDraft(draftFinish > 0
                    ? Loc.T("仕上げまでできましたわ。講評の「次の一手」から気になるところを直してくださいまし", "Finished. Use the critique's next steps to polish what bothers you")
                    : Loc.T("下書きができましたわ。気になるところは「この案を直す」や講評で整えてくださいまし", "Draft done. Polish it with Refine This or a critique"), false);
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
            for (int oi = 0; oi < song.order.Count; oi++)
            {
                int pi = song.order[oi];
                if (pi < 0 || pi >= song.patterns.Count || song.patterns[pi] == null || !seen.Add(pi)) continue;
                var p = song.patterns[pi];
                for (int ch = 0; ch < Song.BaseChannels; ch++)
                {
                    if (IsChannelLocked(ch)) continue;
                    if (pi < draftPatternCount && RollNotes.Extract(p, ch).Count > 0) continue;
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
            sb.AppendLine("This is one step of drafting a whole new song section by section. Brief from the composer: " + draftBrief);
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
