using System;
using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    /// <summary>
    /// Claude の返答（ノート・コードの案）を手元で調べる：範囲外・音域外・同じ行の重複・固定小節・キー外だらけ・
    /// 空の案・同じ案の重複・読めないコード。見つかれば頼み直しの文面を作る（<see cref="ClaudeAssist"/> が 1 回だけ頼み直す）。
    /// 案ごとの数値（音数・キー内の割合・音域など）も作る。通信も編集もしない（テスト可能）。
    /// </summary>
    public static class ClaudeCheck
    {
        /// <summary>キー外の音がこの割合を超えたら指摘する（経過音は普通にあるので緩め）。</summary>
        public const float MaxOutOfKey = 0.34f;

        /// <summary>調べる条件（依頼の範囲・音域・キー・固定小節）。</summary>
        public sealed class Context
        {
            public AiTarget target;
            public int from, to, minPitch, maxPitch, rowsPerBar = 16;
            public bool drums;
            public Scale key = new Scale(0, ScaleMode.Chromatic);
            public HashSet<int> lockedBars = new HashSet<int>();

            public bool WantsNotes => target != AiTarget.Chords;
            public bool WantsChords => target != AiTarget.Melody;
        }

        /// <summary>調べた結果：見つかった問題の数と、頼み直しに添える文面（問題がなければ null）。</summary>
        public sealed class Report
        {
            public int count;
            public string feedback;
        }

        /// <summary>案 1 つの問題（英語。Claude に返す）。</summary>
        public static List<string> Problems(ClaudeReply.Suggestion sg, Context c)
        {
            var list = new List<string>();
            var notes = (sg.notes ?? Array.Empty<ClaudeReply.SuggestedNote>()).Where(n => n != null).ToList();
            if (c.WantsNotes)
            {
                if (notes.Count == 0) list.Add("it has no notes");
                int outside = notes.Count(n => n.start < c.from || n.start >= c.to);
                if (outside > 0) list.Add($"{outside} note(s) start outside rows {c.from}-{c.to - 1} (they are dropped)");
                int dup = notes.Where(n => n.start >= c.from && n.start < c.to).GroupBy(n => n.start).Sum(g => g.Count() - 1);
                if (dup > 0) list.Add($"{dup} note(s) share a start row with another note (the channel is monophonic; only the first is kept)");
                int range = notes.Count(n => n.pitch < c.minPitch || n.pitch > c.maxPitch);
                if (range > 0)
                    list.Add(c.drums
                        ? $"{range} hit(s) are not drum keys {c.minPitch}-{c.maxPitch}"
                        : $"{range} note(s) are outside the channel range {c.minPitch}-{c.maxPitch} (MIDI)");
                int locked = c.lockedBars.Count == 0 ? 0 : notes.Count(n => c.lockedBars.Contains(n.start / Math.Max(1, c.rowsPerBar)));
                if (locked > 0) list.Add($"{locked} note(s) start inside locked bars (they are dropped; write around them)");
                if (!c.drums && !c.key.IsChromatic && notes.Count >= 4)
                {
                    int outKey = notes.Count(n => !c.key.Contains(n.pitch));
                    if (outKey > notes.Count * MaxOutOfKey)
                        list.Add($"{outKey} of {notes.Count} notes are outside {c.key} (keep chromatic notes to passing or leading tones)");
                }
            }
            if (c.WantsChords && !string.IsNullOrWhiteSpace(sg.chords))
            {
                ChordProgression.Parse(sg.chords, c.key, out string error);
                if (error != null) list.Add($"the chord text \"{sg.chords.Trim()}\" has unreadable symbols ({error})");
            }
            return list;
        }

        /// <summary>案の一覧を調べる。同じ案が並んでいたらそれも指摘する。</summary>
        public static Report Run(IList<ClaudeReply.Suggestion> list, Context c)
        {
            var lines = new List<string>();
            int count = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var p = Problems(list[i], c);
                for (int j = 0; j < i; j++)
                    if (c.WantsNotes && Signature(list[i]) == Signature(list[j]) && (list[i].notes?.Length ?? 0) > 0)
                    {
                        p.Add($"it is identical to candidate {j + 1} (make each candidate a different idea)");
                        break;
                    }
                count += p.Count;
                if (p.Count > 0) lines.Add($"- Candidate {i + 1}: " + string.Join("; ", p) + ".");
            }
            return new Report { count = count, feedback = count == 0 ? null : string.Join("\n", lines) };
        }

        static string Signature(ClaudeReply.Suggestion sg) =>
            string.Join(" ", (sg.notes ?? Array.Empty<ClaudeReply.SuggestedNote>()).Where(n => n != null).OrderBy(n => n.start).Select(n => $"{n.start}:{n.length}:{n.pitch}"));

        /// <summary>頼み直しに添える節：前の答え（ノートは start:length:pitch）と見つかった問題。</summary>
        public static string RetrySection(IList<ClaudeReply.Suggestion> previous, Report report)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("\n\n## Automatic check of your previous answer\n");
            sb.Append("Your previous answer was checked by the app and has problems. Here it is (notes as start:length:pitch):\n");
            for (int i = 0; i < previous.Count; i++)
            {
                var sg = previous[i];
                sb.Append($"Candidate {i + 1}: ");
                if (!string.IsNullOrWhiteSpace(sg.chords)) sb.Append($"chords \"{sg.chords.Trim()}\"; ");
                sb.Append("notes ").Append(Signature(sg)).Append('\n');
            }
            sb.Append("Problems found:\n").Append(report.feedback).Append('\n');
            sb.Append("Return all candidates again with these problems fixed. Keep what was musically good; change only what is needed.");
            return sb.ToString();
        }

        /// <summary>案の数値（表示用）：音数・キー内の割合・音域・音価の種類。ドラムは打点の内訳、コードは数。</summary>
        public static string Stats(ClaudeReply.Suggestion sg, Context c)
        {
            var parts = new List<string>();
            var notes = (sg.notes ?? Array.Empty<ClaudeReply.SuggestedNote>())
                .Where(n => n != null && n.start >= c.from && n.start < c.to).ToList();
            if (c.WantsNotes)
            {
                if (c.drums)
                {
                    int kick = notes.Count(n => n.pitch == 35 || n.pitch == 36);
                    int snare = notes.Count(n => n.pitch == 37 || n.pitch == 38 || n.pitch == 39 || n.pitch == 40);
                    int hat = notes.Count(n => n.pitch == 42 || n.pitch == 44 || n.pitch == 46);
                    parts.Add(Loc.T($"{notes.Count} 打（キック {kick}・スネア {snare}・ハット {hat}・他 {notes.Count - kick - snare - hat}）",
                        $"{notes.Count} hits (kick {kick}, snare {snare}, hat {hat}, other {notes.Count - kick - snare - hat})"));
                }
                else
                {
                    parts.Add(Loc.T($"{notes.Count} 音", $"{notes.Count} notes"));
                    if (notes.Count > 0)
                    {
                        if (!c.key.IsChromatic)
                            parts.Add(Loc.T($"キー内 {notes.Count(n => c.key.Contains(n.pitch)) * 100 / notes.Count}%", $"in key {notes.Count(n => c.key.Contains(n.pitch)) * 100 / notes.Count}%"));
                        parts.Add(NoteText.Format(notes.Min(n => n.pitch), ChannelKind.Pulse) + "〜" + NoteText.Format(notes.Max(n => n.pitch), ChannelKind.Pulse));
                        parts.Add(Loc.T($"音価 {notes.Select(n => n.length).Distinct().Count()} 種", $"{notes.Select(n => n.length).Distinct().Count()} lengths"));
                        int rows = Math.Max(1, c.to - c.from);
                        int sounding = notes.Sum(n => Math.Max(0, Math.Min(n.length, c.to - n.start)));
                        parts.Add(Loc.T($"休符 {Math.Max(0, rows - sounding) * 100 / rows}%", $"rests {Math.Max(0, rows - sounding) * 100 / rows}%"));
                    }
                }
            }
            if (c.WantsChords && !string.IsNullOrWhiteSpace(sg.chords))
                parts.Add(Loc.T($"コード {ChordProgression.Parse(sg.chords, c.key, out _).Count} 個", $"{ChordProgression.Parse(sg.chords, c.key, out _).Count} chords"));
            int problems = Problems(sg, c).Count;
            if (problems > 0) parts.Add(Loc.T($"⚠ {problems} 件", $"⚠ {problems} issue(s)"));
            return string.Join(Loc.T("・", ", "), parts);
        }
    }
}
