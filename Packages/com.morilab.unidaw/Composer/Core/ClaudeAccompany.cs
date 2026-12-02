using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace UniDAW.Composer
{
    /// <summary>
    /// 伴奏の依頼：範囲のメロディ（書き換えない）に合うコードを決め、ほかのチャンネル（サブ・伴奏・ベース・リズム）を書いてもらう。
    /// 3 案はコード付けの違い。返答は候補ごとに chords と parts（チャンネルごとのノート）。通信も編集もしない（テスト可能）。
    /// </summary>
    public static class ClaudeAccompany
    {
        const string NotesSchema =
            "{\"type\":\"array\",\"items\":{\"type\":\"object\",\"properties\":{" +
            "\"start\":{\"type\":\"integer\"},\"length\":{\"type\":\"integer\"},\"pitch\":{\"type\":\"integer\"}}," +
            "\"required\":[\"start\",\"length\",\"pitch\"],\"additionalProperties\":false}}";

        public const string Schema =
            "{\"type\":\"object\",\"properties\":{\"candidates\":{\"type\":\"array\",\"items\":" +
            "{\"type\":\"object\",\"properties\":{" +
            "\"comment\":{\"type\":\"string\"}," +
            "\"chords\":{\"type\":\"string\"}," +
            "\"parts\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"properties\":{" +
            "\"channel\":{\"type\":\"integer\"},\"notes\":" + NotesSchema + "}," +
            "\"required\":[\"channel\",\"notes\"],\"additionalProperties\":false}}}," +
            "\"required\":[\"comment\",\"chords\",\"parts\"],\"additionalProperties\":false}}}," +
            "\"required\":[\"candidates\"],\"additionalProperties\":false}";

        public const string SystemPrompt =
            "You are an arranging assistant inside UniDAW, a chiptune tracker. The base channels are Pulse 1 (lead), Pulse 2 (harmony), Triangle (bass; a 4-bit Wave channel on Game Boy) " +
            "and Noise (drums); a song may add a DPCM sample channel and expansion channels. The Sound chip section of the context lists the channels of this song. " +
            "Time is a grid of rows; the song context states how many rows make a beat. Each channel is monophonic: one note at a time.\n\n" +
            "The user has a melody and asks you to accompany it. The melody stays as it is: never write it. " +
            "Reply with JSON only, following the schema: an object whose candidates array holds as many candidates as the Options section asks for, best first. " +
            "The candidates must be clearly different harmonisations of the same melody (different chord choices and harmonic colour), each with parts that fit its own chords. Each candidate has:\n" +
            "- comment: one or two short sentences in Japanese on the harmonisation and the groove.\n" +
            "- chords: a chord progression for the whole pattern as space-separated chord symbols, spread evenly over the pattern " +
            "(for example \"C G Am F\"). Supported qualities: major, m, dim, aug, sus2, sus4, 7, maj7, m7, m7b5, 5, and slash chords like C/E.\n" +
            "- parts: one entry per channel listed in the task: channel is that channel number, notes are its new notes for the row range. " +
            "start is an absolute row inside the range, length is in rows, pitch is a MIDI note number (60 = C4) inside that channel's allowed range " +
            "(for the drum part, a General MIDI drum key). Notes in one channel must not overlap.\n\n" +
            "Choose chords whose tones agree with the melody notes on strong beats. Keep the parts out of the melody's way: " +
            "the bass outlines roots and fifths with a clear rhythm, harmony voices arpeggiate or hold chord tones below the melody, " +
            "the drums give a steady groove that suits the tempo. Follow the song's key unless the request asks otherwise.";

        /// <summary>
        /// 伴奏を書くチャンネル：メロディのチャンネル以外で、固定しておらず、DPCM でもなく、役割がメロディでなく、
        /// 範囲の頭がトラックの長さに収まるもの。
        /// </summary>
        public static List<int> Channels(Song song, Pattern p, int melody, int from, Func<int, bool> locked)
        {
            var list = new List<int>();
            if (song == null || p == null) return list;
            for (int c = 0; c < song.Channels && c < p.tracks.Length; c++)
            {
                if (c == melody || (locked != null && locked(c)) || song.Kind(c) == ChannelKind.Dpcm) continue;
                if (song.Role(c) == TrackRole.Melody || from >= p.TrackLength(c)) continue;
                list.Add(c);
            }
            return list;
        }

        /// <summary>チャンネルの音域（ドラムは GM ドラム番号の範囲）。</summary>
        public static (int min, int max) Range(Song song, int ch)
        {
            if (song.IsDrum(ch)) return (ClaudePrompt.DrumMinKey, ClaudePrompt.DrumMaxKey);
            var (min, max, _) = AssistCommands.PitchRange(song.Kind(ch));
            return (min, max);
        }

        /// <summary>依頼文の Task 節。</summary>
        internal static string Task(Song song, Pattern p, ClaudePrompt.Request req)
        {
            var sb = new StringBuilder();
            int m = req.channel;
            sb.AppendLine($"The melody is ch{m} {song.ChannelName(m)}, rows {req.from} to {req.to - 1}. It stays as it is: do not write it.");
            sb.AppendLine($"1. chords: decide a chord progression for the whole pattern ({p.length} rows) that fits this melody.");
            sb.AppendLine($"2. parts: accompany the melody in rows {req.from} to {req.to - 1} (existing notes there will be replaced) on each of these channels, one parts entry per channel:");
            foreach (int c in req.parts ?? Array.Empty<int>())
            {
                var (min, max) = Range(song, c);
                sb.AppendLine($"- ch{c} {song.ChannelName(c)} ({ClaudePrompt.PartNameEn(song, c)}), allowed pitch range {min}-{max}. {ClaudePrompt.RoleHintFor(song, c)}");
            }
            sb.AppendLine("The candidates differ mainly in their chords; the parts of each candidate follow its own chords.");
            return sb.ToString();
        }

        /// <summary>候補の見出し：コード進行と、チャンネルごとの音数。</summary>
        public static string Stats(Song song, ClaudeReply.Suggestion sg)
        {
            string chords = string.IsNullOrWhiteSpace(sg.chords) ? Loc.T("（コードなし）", "(no chords)") : sg.chords.Trim();
            var parts = (sg.parts ?? Array.Empty<ClaudeReply.PartNotes>())
                .Where(x => x != null && song != null && x.channel >= 0 && x.channel < song.Channels)
                .Select(x => ClaudePrompt.PartName(song, x.channel) + " " + (x.notes?.Length ?? 0));
            return chords + "  " + string.Join(Loc.T("・", " · "), parts);
        }
    }
}
