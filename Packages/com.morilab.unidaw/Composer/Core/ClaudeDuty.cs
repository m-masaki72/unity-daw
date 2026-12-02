using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace UniDAW.Composer
{
    /// <summary>
    /// デューティの依頼：範囲の音符（音程・長さは書き換えない）に、音ごとの Vxx（デューティ）を付けてもらう。矩形波のチャンネルだけ
    /// （2A03 / Game Boy は 0-3、VRC6 は 0-7）。返答は候補ごとに duties（音の頭の行とデューティ）。通信も編集もしない（テスト可能）。
    /// </summary>
    public static class ClaudeDuty
    {
        public const string Schema =
            "{\"type\":\"object\",\"properties\":{\"candidates\":{\"type\":\"array\",\"items\":" +
            "{\"type\":\"object\",\"properties\":{" +
            "\"comment\":{\"type\":\"string\"}," +
            "\"duties\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"properties\":{" +
            "\"start\":{\"type\":\"integer\"},\"duty\":{\"type\":\"integer\"}}," +
            "\"required\":[\"start\",\"duty\"],\"additionalProperties\":false}}}," +
            "\"required\":[\"comment\",\"duties\"],\"additionalProperties\":false}}}," +
            "\"required\":[\"candidates\"],\"additionalProperties\":false}";

        public const string SystemPrompt =
            "You are a sound assistant inside UniDAW, a chiptune tracker. The user asks you to shape the timbre of a pulse-wave part note by note " +
            "with the tracker's Vxx effect (pulse duty cycle). The notes themselves (pitch, start, length) stay as they are: you only choose a duty for notes.\n\n" +
            "Reply with JSON only, following the schema: an object whose candidates array holds as many candidates as the Options section asks for, best first. " +
            "The candidates must be clearly different approaches (for example: steady and round, accents on strong beats, a phrase that opens up toward its end). Each candidate has:\n" +
            "- comment: one or two short sentences in Japanese on the idea.\n" +
            "- duties: entries of start (the start row of one of the listed notes) and duty (an allowed duty value from the task). " +
            "Leave out a note to keep its current duty. Use duty changes musically: narrow duties sound thin and nasal, 50% sounds hollow and round; " +
            "contrast accents, phrase peaks or echoes against the rest rather than changing every note at random.";

        /// <summary>デューティを付けられるチャンネルか（矩形波だけ）。</summary>
        public static bool Supports(ChannelKind kind) => kind == ChannelKind.Pulse || kind == ChannelKind.VrcPulse;

        /// <summary>Vxx の上限（VRC6 は 0-7、それ以外の矩形波は 0-3）。</summary>
        public static int MaxDuty(ChannelKind kind) => kind == ChannelKind.VrcPulse ? 7 : 3;

        /// <summary>デューティの値の割合（%）。</summary>
        public static double Percent(ChannelKind kind, int duty) =>
            kind == ChannelKind.VrcPulse ? (duty + 1) * 100.0 / 16 : new[] { 12.5, 25, 50, 75 }[Math.Max(0, Math.Min(3, duty))];

        /// <summary>依頼文の Task 節：範囲の音符（頭の行・音名・今の Vxx）と、使えるデューティ。</summary>
        internal static string Task(Song song, Pattern p, ClaudePrompt.Request req)
        {
            var kind = song.Kind(req.channel);
            var sb = new StringBuilder();
            sb.AppendLine($"Choose a duty (Vxx) for the notes of ch{req.channel} {song.ChannelName(req.channel)}, rows {req.from} to {req.to - 1}. Do not change the notes.");
            sb.Append("Allowed duty values:");
            for (int d = 0; d <= MaxDuty(kind); d++) sb.Append($" {d} = {Percent(kind, d)}%{(d < MaxDuty(kind) ? "," : ".")}");
            sb.AppendLine();
            sb.Append("Notes (start row: name, length, current duty or '-' for the instrument's own):");
            foreach (var n in RollNotes.Extract(p, req.channel).Where(n => n.start >= req.from && n.start < req.to))
            {
                int v = n.cell.FxParam(FxType.Duty);
                sb.Append($" {n.start}: {ClaudePrompt.NoteName(n.pitch)} {n.length} {(v >= 0 ? (v & MaxDuty(kind)).ToString() : "-")};");
            }
            sb.AppendLine();
            return sb.ToString();
        }

        /// <summary>
        /// 依頼前の音符 before に案のデューティを付けた音符を返す。固定した行（locked）の音と、案に無い音はそのまま。
        /// set は付けた音の数、full はエフェクト列が 2 つとも埋まっていて付けられなかった音の数。
        /// </summary>
        public static List<RollNote> Apply(IEnumerable<RollNote> before, IEnumerable<ClaudeReply.NoteDuty> duties, int maxDuty,
            Func<int, bool> locked, out int set, out int full)
        {
            set = full = 0;
            var map = new Dictionary<int, int>();
            foreach (var d in duties ?? Enumerable.Empty<ClaudeReply.NoteDuty>())
                if (d != null) map[d.start] = Math.Max(0, Math.Min(maxDuty, d.duty));
            var result = new List<RollNote>();
            foreach (var n in before ?? Enumerable.Empty<RollNote>())
            {
                if (!map.TryGetValue(n.start, out int duty) || (locked != null && locked(n.start)))
                {
                    result.Add(n);
                    continue;
                }
                var c = n.cell;
                var fx = new Fx(FxType.Duty, duty);
                if (c.fx1.type == FxType.Duty || (c.fx1.IsEmpty && c.fx2.type != FxType.Duty)) c.fx1 = fx;
                else if (c.fx2.type == FxType.Duty || c.fx2.IsEmpty) c.fx2 = fx;
                else
                {
                    full++;
                    result.Add(n);
                    continue;
                }
                set++;
                result.Add(new RollNote(n.start, n.length, n.pitch, c));
            }
            return result;
        }

        /// <summary>候補の見出し：デューティごとの音数（例「12.5% 3・50% 5」）。</summary>
        public static string Stats(ChannelKind kind, ClaudeReply.Suggestion sg)
        {
            var groups = (sg.duties ?? Array.Empty<ClaudeReply.NoteDuty>())
                .Where(d => d != null)
                .GroupBy(d => Math.Max(0, Math.Min(MaxDuty(kind), d.duty)))
                .OrderBy(g => g.Key)
                .Select(g => $"{Percent(kind, g.Key)}% {g.Count()}");
            string s = string.Join(Loc.T("・", " · "), groups);
            return s.Length > 0 ? s : Loc.T("（変更なし）", "(no change)");
        }
    }
}
