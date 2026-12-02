using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace UniDAW.Composer
{
    /// <summary>
    /// 曲の構成についての依頼文と、返答を曲に組み立てる処理。2 種類ある：
    /// 構成アレンジ（今あるパターンだけで順序表を組み直す。並べ替え・繰り返し・転調、新しいパターンは作らない）と、
    /// セクション（編集中のエントリの後ろに新しいセクションを 1 つ足す。パートは後で下書きが書く）。
    /// 既存のパターンの中身は変えない。通信はしない（テスト可能）。
    /// </summary>
    public static class ClaudeStructure
    {
        public const int MaxSections = 32, MaxNameLength = 16, MaxEntries = 64;

        const string SectionItemSchema =
            "{\"type\":\"object\",\"properties\":{" +
            "\"name\":{\"type\":\"string\"},\"source\":{\"type\":\"integer\"},\"bars\":{\"type\":\"integer\"}," +
            "\"chords\":{\"type\":\"string\"},\"transpose\":{\"type\":\"integer\"}}," +
            "\"required\":[\"name\",\"source\",\"bars\",\"chords\",\"transpose\"],\"additionalProperties\":false}";

        const string CandidateSchema =
            "{\"type\":\"object\",\"properties\":{\"comment\":{\"type\":\"string\"}," +
            "\"sections\":{\"type\":\"array\",\"items\":" + SectionItemSchema + "}}," +
            "\"required\":[\"comment\",\"sections\"],\"additionalProperties\":false}";

        /// <summary>セクションの返答の形。</summary>
        public const string SectionSchema =
            "{\"type\":\"object\",\"properties\":{\"candidates\":{\"type\":\"array\",\"items\":" + CandidateSchema + "}}," +
            "\"required\":[\"candidates\"],\"additionalProperties\":false}";

        const string ArrangeItemSchema =
            "{\"type\":\"object\",\"properties\":{\"pattern\":{\"type\":\"integer\"},\"transpose\":{\"type\":\"integer\"}}," +
            "\"required\":[\"pattern\",\"transpose\"],\"additionalProperties\":false}";

        const string ArrangeCandidateSchema =
            "{\"type\":\"object\",\"properties\":{\"comment\":{\"type\":\"string\"}," +
            "\"sections\":{\"type\":\"array\",\"items\":" + ArrangeItemSchema + "}}," +
            "\"required\":[\"comment\",\"sections\"],\"additionalProperties\":false}";

        /// <summary>構成アレンジの返答の形。</summary>
        public const string ArrangeSchema =
            "{\"type\":\"object\",\"properties\":{\"candidates\":{\"type\":\"array\",\"items\":" + ArrangeCandidateSchema + "}}," +
            "\"required\":[\"candidates\"],\"additionalProperties\":false}";

        /// <summary>構成アレンジ：今あるパターンだけで順序表を組み直す。</summary>
        public const string ArrangePrompt =
            "You are an arrangement assistant inside UniDAW, a chiptune tracker. A song is a list of patterns (sections) and an order " +
            "that plays them in sequence. You rearrange the song: using ONLY the existing patterns, decide the order they play in, " +
            "which ones repeat, and per-entry transposition. You never write notes and never create new patterns.\n\n" +
            "Reply with JSON only, following the schema: an object whose candidates array holds clearly different arrangements, as many as the Options section of the request asks for " +
            "(for example a tight game loop, a full form with repeats, a build-up with a key change on the last chorus), best first. Each candidate has:\n" +
            "- comment: one or two short sentences in Japanese explaining the plan and how the energy develops.\n" +
            "- sections: the new order, first to last. Each entry has:\n" +
            "  - pattern: the index of an existing pattern (from the Existing patterns list). The same index may appear many times.\n" +
            "  - transpose: semitones for this entry only (for example +1 or +2 on the last chorus), usually 0.\n\n" +
            "Use the pattern names and contents to tell their roles (intro, verse, chorus...). Avoid blank patterns unless the request asks for silence. " +
            "Keep the song musically coherent: build contrast and energy over time, and make it loop or end naturally as the request asks.";

        /// <summary>セクション：編集中のエントリの後ろに新しいセクションを 1 つ足す。</summary>
        public const string SectionPrompt =
            "You are an arrangement assistant inside UniDAW, a chiptune tracker. A song is a list of patterns (sections) and an order " +
            "that plays them in sequence. You plan one new section (intro, verse = Aメロ, pre-chorus = Bメロ, " +
            "chorus = サビ, interlude = 間奏, bridge = Cメロ, outro...) to add to the song.\n\n" +
            "Reply with JSON only, following the schema: an object whose candidates array holds as many plans as the Options section of the request asks for, best first. Each candidate has:\n" +
            "- comment: one or two short sentences in Japanese explaining the plan.\n" +
            "- sections: one entry, the new section. It has:\n" +
            "  - name: a short section name (at most 16 characters) such as Intro, Aメロ, Bメロ, サビ, 間奏, Outro.\n" +
            "  - source: for a new section, the index of the existing pattern to copy as its starting material (pick the closest in " +
            "role), or -1 to start empty. Ignored when the name is an existing pattern.\n" +
            "  - bars: length of a new section in 4/4 bars (usually 4 or 8). Ignored for existing patterns.\n" +
            "  - chords: the chord progression of a new section as space-separated chord symbols spread evenly over it " +
            "(qualities: major, m, dim, aug, sus2, sus4, 7, maj7, m7, m7b5, 5, slash chords like C/E). Empty keeps the copied chords. " +
            "Ignored for existing patterns.\n" +
            "  - transpose: semitones for this entry only (for example +1 or +2 on the last chorus), usually 0.\n\n" +
            "Stay in the song's key unless the request asks otherwise; make sections contrast (the chorus should lift: brighter chords, " +
            "a strong tonic arrival) and keep the whole song musically coherent.";

        /// <summary>音もコードも無いパターン（新しい曲の仮置きなど）。</summary>
        static bool IsBlank(Pattern p) =>
            string.IsNullOrWhiteSpace(p.chords) && p.tracks.All(t => t.cells.All(c => !c.HasNote));

        static string ChannelSummary(Song song, Pattern p, int ch)
        {
            var notes = MelodyModel.Extract(p, ch).ToList();
            if (notes.Count == 0) return "-";
            if (!song.IsPitched(ch)) return $"{notes.Count} hits";
            return $"{notes.Count} notes {ClaudePrompt.NoteName(notes.Min(n => n.pitch))}-{ClaudePrompt.NoteName(notes.Max(n => n.pitch))}";
        }

        /// <summary>パターンの表示名（無名は P0, P1…）。</summary>
        public static string PatternName(Song song, int i)
        {
            string n = song.patterns[i]?.name?.Trim();
            return string.IsNullOrEmpty(n) ? "P" + i : n;
        }

        /// <summary>構成アレンジ・セクションの依頼文。after ≥ 0 なら、順序表のそのエントリの後ろに足す 1 セクションだけを頼む。</summary>
        public static string BuildUserMessage(Song song, string request, int after = -1)
        {
            var key = song.Key;
            int rpb = song.BeatRows;
            var sb = new StringBuilder();
            sb.AppendLine("## Song");
            sb.AppendLine($"Tempo {song.bpm:0} BPM, {rpb} rows per beat ({rpb * 4} rows per 4/4 bar). Key: {(key.IsChromatic ? "not set" : key.ToString())}.");
            sb.AppendLine();
            sb.Append(ClaudePrompt.ChipSection(song));
            sb.AppendLine();
            sb.AppendLine("## Existing patterns (index: name, length, chords, channel contents)");
            for (int i = 0; i < song.patterns.Count; i++)
            {
                var p = song.patterns[i];
                if (p == null) continue;
                var parts = Enumerable.Range(0, song.Channels).Select(ch => $"{song.ChannelName(ch)} {ChannelSummary(song, p, ch)}");
                string chords = string.IsNullOrWhiteSpace(p.chords) ? "(none)" : p.chords.Trim();
                string blank = !IsBlank(p) ? "" : after >= 0 ? " (blank placeholder: not material; its name and length need not be kept)" : " (blank)";
                sb.AppendLine($"{i}: {PatternName(song, i)}, {p.length} rows ({p.length / (double)(rpb * 4):0.#} bars), chords {chords}; {string.Join("; ", parts)}{blank}");
            }
            sb.AppendLine();
            sb.AppendLine("## Current order");
            sb.AppendLine(string.Join(" -> ", song.order.Select((pi, i) =>
                (pi >= 0 && pi < song.patterns.Count ? PatternName(song, pi) : "?") + (song.TransposeAtOrder(i) != 0 ? $"({song.TransposeAtOrder(i):+0;-0})" : ""))));
            sb.AppendLine();
            sb.AppendLine("## Task");
            if (after >= 0 && after < song.order.Count)
            {
                int pi = song.order[after];
                bool blank = pi >= 0 && pi < song.patterns.Count && IsBlank(song.patterns[pi]);
                string prev = pi >= 0 && pi < song.patterns.Count ? PatternName(song, pi) : "?";
                string next = after + 1 < song.order.Count && song.order[after + 1] >= 0 && song.order[after + 1] < song.patterns.Count
                    ? PatternName(song, song.order[after + 1]) : null;
                sb.AppendLine(blank
                    ? $"Plan exactly one new section that takes the place of order entry {after + 1} (\"{prev}\", a blank placeholder)" +
                      (next != null ? $", before \"{next}\"" : "") + ". "
                    : $"Plan exactly one new section to insert right after order entry {after + 1} (\"{prev}\")" +
                      (next != null ? $" and before \"{next}\"" : ", at the end of the song") +
                      $". It must continue naturally from \"{prev}\" (its chords lead into the new section). ");
                sb.AppendLine("The composer builds the song one section at a time. Each candidate's sections array holds only this one new section, " +
                              "with a new name not used by the existing patterns; its parts will be filled in later.");
            }
            else
                sb.AppendLine("Rearrange the whole song using only the existing patterns above (refer to them by index): reorder, repeat and " +
                              "transpose entries. Do not invent new sections; no notes are written.");
            sb.AppendLine();
            sb.AppendLine("## Request");
            sb.AppendLine(string.IsNullOrWhiteSpace(request) ? "(no specific request: a complete, natural song form)" : request.Trim());
            return sb.ToString();
        }

        /// <summary>
        /// 最初のセクションを 1 つ、順序表のエントリ after の後ろに足す（新しいパターンを作って並べる）。
        /// after のパターンが空の仮置きなら、それを枠として使う。entry は書いたエントリ。返り値は表示名、足せなければ null。
        /// </summary>
        public static string AddSection(Song song, IEnumerable<ClaudeReply.Section> sections, int sourceCount, int after, out int entry)
        {
            entry = -1;
            var sec = sections?.FirstOrDefault(x => x != null);
            if (sec == null || song.patterns.Count == 0 || song.order.Count == 0) return null;
            after = Math.Max(0, Math.Min(after, song.order.Count - 1));
            string name = (sec.name ?? "").Trim();
            if (name.Length == 0) name = "Section";
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);
            sourceCount = Math.Min(sourceCount, song.patterns.Count);
            int pi = song.order[after];
            int bars = Math.Min(sec.bars, Pattern.MaxRows);
            Pattern p;
            if (pi >= 0 && pi < song.patterns.Count && IsBlank(song.patterns[pi]))
            {
                p = song.patterns[pi];
                if (bars > 0) p.Resize(Math.Min(Pattern.MaxRows, bars * song.BarRows));
                entry = after;
            }
            else
            {
                var src = sec.source >= 0 && sec.source < sourceCount ? song.patterns[sec.source] : null;
                int len = bars > 0 ? Math.Min(Pattern.MaxRows, bars * song.BarRows) : src?.length ?? song.patterns[Math.Max(0, pi)].length;
                p = src != null ? src.Clone() : new Pattern(len, "", song.Channels);
                if (p.length != len) p.Resize(len);
                song.patterns.Add(p);
                entry = after + 1;
                song.InsertOrder(entry, song.patterns.Count - 1);
            }
            p.name = name;
            if (!string.IsNullOrWhiteSpace(sec.chords)) p.chords = sec.chords.Trim();
            int t = Math.Max(-12, Math.Min(12, sec.transpose));
            song.SetOrderTranspose(entry, t);
            return name + (t != 0 ? $"({t:+0;-0})" : "");
        }

        /// <summary>
        /// 構成アレンジ：エントリ列（パターン番号と転調）で順序表を置き換える。無いパターンの番号は飛ばし、パターンは足さない。
        /// 返り値は順序の表示（例 "Intro → Aメロ → サビ(+1)"）、1 つも並べられなければ null（曲は変えない）。
        /// </summary>
        public static string Arrange(Song song, IEnumerable<ClaudeReply.Section> entries)
        {
            var order = new List<int>();
            var transpose = new List<int>();
            var labels = new List<string>();
            foreach (var e in (entries ?? Enumerable.Empty<ClaudeReply.Section>()).Where(x => x != null))
            {
                if (order.Count >= MaxEntries) break;
                int pi = e.pattern;
                if (pi < 0 || pi >= song.patterns.Count || song.patterns[pi] == null) continue;
                int t = Math.Max(-12, Math.Min(12, e.transpose));
                order.Add(pi);
                transpose.Add(t);
                labels.Add(PatternName(song, pi) + (t != 0 ? $"({t:+0;-0})" : ""));
            }
            if (order.Count == 0) return null;
            song.order = order;
            song.orderTranspose = transpose;
            return string.Join(" → ", labels);
        }
    }
}
