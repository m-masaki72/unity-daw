using System;
using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    // セクション下書き：編集中のエントリの後ろに足す 1 セクションの構成を頼み、そのセクションの各チャンネルを順に頼む。
    // 何段も続けて頼むので、案は 1 つずつ。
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

        /// <summary>セクション下書きの途中か（「次へ」で進める・中止で止める）。</summary>
        public bool Drafting { get; private set; }

        /// <summary>新しいセクションを後ろに足すエントリ。</summary>
        int draftAfter = -1;

        /// <summary>下書きを始めたときのパターン削除の回数（途中で消したら番号がずれるので止める）。</summary>
        int draftRemovals;

        bool draftStructured;

        /// <summary>下書きの進み具合（表示用）。</summary>
        public string DraftProgress
        {
            get
            {
                if (!Drafting) return "";
                if (draftSteps == null)
                    return Busy ? Loc.T("セクション：構成を考えています", "Section: planning") : Loc.T("セクション：足した枠を見て「次へ」", "Section: check the new slot, then Next");
                if (draftNext >= draftSteps.Count) return "";
                var st = draftSteps[draftNext];
                return Loc.T($"セクション {draftNext}/{draftSteps.Count} 済み ・ 次は {st.section} の{ClaudePrompt.PartName(s.Song, st.channel)}", $"Section {draftNext}/{draftSteps.Count} done · next: {ClaudePrompt.PartName(s.Song, st.channel)} for {st.section}");
            }
        }

        /// <summary>依頼欄の言葉から、編集中のエントリの後ろに足す 1 セクションの下書きを始める（まず構成を頼む）。</summary>
        bool StartDraft(Song song, string text)
        {
            string brief = (text ?? "").Trim();
            if (brief.Length == 0)
            {
                SetStatus(Loc.T("作りたいセクションを依頼欄に書いてください（例：サビ。今の B メロから盛り上げて続ける）", "Describe the section in the request box (e.g. chorus, lifting from the current bridge)"), true);
                return false;
            }
            draftAfter = Math.Max(0, Math.Min(State.orderIndex, song.order.Count - 1));
            draftRemovals = s.PatternRemovals;
            Drafting = true;
            draftSong = song;
            draftBrief = brief;
            draftSteps = null;
            draftStructured = false;
            draftNext = 0;
            draftLead = -1;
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
            else if (draftNext < draftSteps.Count) draftNext++;
            if (State.aiDraftAuto) DraftNext();
            else s.NotifyChanged();
        }

        /// <summary>
        /// 下書きの次の段を頼む（構成の後は、足したセクションの各チャンネル）。
        /// すでに音のあるチャンネルと、固定したチャンネルは飛ばす。
        /// </summary>
        public bool DraftNext()
        {
            if (!Drafting || Busy) return false;
            var song = s.Song;
            if (song != draftSong)
            {
                EndDraft(Loc.T("曲が変わったので、セクションを終えました", "The song changed, so the section was stopped"), true);
                return false;
            }
            if (s.PatternRemovals != draftRemovals)
            {
                EndDraft(Loc.T("パターンを消したので、セクションを終えました", "A pattern was deleted, so the section was stopped"), true);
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
                EndDraft(Loc.T("セクションができました。続きは次のセクションを頼んでください", "Section done. Ask for the next section to continue"), false);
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

        /// <summary>下書きの段の依頼（依頼文はセクションの依頼、書けたら次の段へ）。</summary>
        AiRequest DraftRequest(AiTarget target) => new AiRequest { target = target, text = draftBrief, written = DraftWritten };

        /// <summary>足したセクションの、まだ音の無いチャンネル。メロディは前のエントリのものを引き継ぐ。</summary>
        List<DraftStep> DraftSteps(Song song)
        {
            var steps = new List<DraftStep>();
            int oi = structureEntry;
            if (oi < 0 || oi >= song.order.Count) return steps;
            int prev = oi - 1 >= 0 ? song.order[oi - 1] : -1;
            if (prev >= 0 && prev < song.patterns.Count && RollNotes.Extract(song.patterns[prev], 0).Count > 0) draftLead = prev;
            int pi = song.order[oi];
            if (pi < 0 || pi >= song.patterns.Count || song.patterns[pi] == null) return steps;
            var p = song.patterns[pi];
            for (int ch = 0; ch < Song.BaseChannels; ch++)
            {
                if (IsChannelLocked(ch) || RollNotes.Extract(p, ch).Count > 0) continue;
                steps.Add(new DraftStep
                {
                    pattern = pi, channel = ch, order = oi, section = ClaudeStructure.PatternName(song, pi),
                    target = ch == 0 && string.IsNullOrWhiteSpace(p.chords) ? AiTarget.MelodyAndChords : AiTarget.Melody,
                });
            }
            return steps;
        }

        /// <summary>下書きの各段に添える文脈：依頼・構成・この段の役目・前のメロディ（モチーフをそろえる）。</summary>
        string DraftContext(Song song, DraftStep st)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("## Song draft");
            sb.AppendLine("This is one step of adding one new section to the song; the composer builds the song a section at a time, so it must " +
                          "continue naturally from the section before it. Request from the composer: " + draftBrief);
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
