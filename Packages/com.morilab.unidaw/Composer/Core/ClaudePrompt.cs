using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace UniDAW.Composer
{
    /// <summary>Claude に頼む内容。</summary>
    public enum AiTarget { Melody = 0, Chords = 1, MelodyAndChords = 2, Structure = 3, Mix = 4, Master = 5, Draft = 6, Instrument = 7, Critique = 8 }

    /// <summary>
    /// Claude への依頼文：曲の文脈の文章化と、返答の形（スキーマ）・システムプロンプト。返答の読み取りは <see cref="ClaudeReply"/>。
    /// 通信も編集もしない（テスト可能）。
    /// </summary>
    public static class ClaudePrompt
    {
        public static string[] TargetNames => Loc.English ? TargetNamesEn : TargetNamesJa;
        static readonly string[] TargetNamesJa = { "メロディ", "コード進行", "メロディ＋コード", "曲構成", "ミックス", "マスタリング", "曲の下書き", "音色", "講評と次の一手" };
        static readonly string[] TargetNamesEn = { "Melody", "Chords", "Melody + Chords", "Structure", "Mix", "Mastering", "Song Draft", "Sound", "Critique & Next Steps" };

        /// <summary>ノートかコードを書く依頼か（範囲・チャンネルを持つ）。</summary>
        public static bool IsNoteTarget(AiTarget t) => t == AiTarget.Melody || t == AiTarget.Chords || t == AiTarget.MelodyAndChords;

        /// <summary>"1, 3-4" のような小節の指定（1 始まり）を 0 始まりの集合にする。読めない語は飛ばす。</summary>
        public static HashSet<int> ParseBars(string text)
        {
            var set = new HashSet<int>();
            if (string.IsNullOrWhiteSpace(text)) return set;
            foreach (var tok in text.Split(new[] { ',', ' ', '、', '，' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var ab = tok.Split('-', '〜', '~');
                if (!int.TryParse(ab[0], out int a)) continue;
                int b = a;
                if (ab.Length > 1 && !int.TryParse(ab[ab.Length - 1], out b)) b = a;
                for (int i = Math.Max(1, Math.Min(a, b)); i <= Math.Min(Math.Max(a, b), Pattern.MaxRows); i++) set.Add(i - 1);
            }
            return set;
        }
        /// <summary>チャンネルのパート名（役割から。ノイズはドラム）。チャンネル数・並びに依らない。</summary>
        public static string PartName(Song song, int ch) =>
            song != null && ch >= 0 && ch < song.Channels && song.Kind(ch) == ChannelKind.Noise
                ? Loc.T("ドラム", "Drums")
                : TrackRoles.Name(song != null && ch >= 0 && ch < song.Channels ? song.Role(ch) : TrackRole.Melody);

        /// <summary>Claude への依頼文に書くパート名（UI の言語に依らず英語）。</summary>
        internal static string PartNameEn(Song song, int ch) =>
            song.Kind(ch) == ChannelKind.Noise ? "drums" : TrackRoles.English(song.Role(ch));

        /// <summary>ドラムは GM ドラム番号で頼み、<see cref="UniDAW.Midi.DrumMap"/> でノイズの音に置き換える。</summary>
        public const int DrumMinKey = 35, DrumMaxKey = 59;

        /// <summary>頼む内容の表示名（メロディの部分はカーソルのチャンネルの役割に置き換える）。</summary>
        public static string TargetLabel(AiTarget t, Song song, int ch)
        {
            string part = song != null && ch >= 0 && ch < song.Channels ? PartName(song, ch) : TargetNames[0];
            return t == AiTarget.Melody ? part : t == AiTarget.MelodyAndChords ? part + Loc.T("＋コード", " + Chords") : TargetNames[(int)t];
        }

        /// <summary>曲の下書きの依頼文のひな形（名前, 依頼文）。</summary>
        public static (string name, string brief)[] DraftPresets => Loc.English ? DraftPresetsEn : DraftPresetsJa;
        static readonly (string, string)[] DraftPresetsJa =
        {
            ("ボス戦（速い・激しい）", "ボス戦の曲。BPM 160 前後、ニ短調。ベースは 16 分で刻み、リードは速いフレーズで畳みかける。ドラムはキックとスネアを強く、フィルを多めに。イントロ短め → A → B（転調して盛り上げ）→ A に戻ってループ"),
            ("フィールド（明るい）", "冒険のフィールド曲。BPM 140、ト長調。前向きで覚えやすいメロディ、ハモリは 3 度下、ベースはルートと 5 度で跳ねる。イントロ・A・B・サビでループ"),
            ("町（のどか）", "のどかな町の曲。BPM 110、ヘ長調。ゆったりした 3 拍子っぽい揺れ、ハモリはアルペジオ、ドラムは控えめ。A・B の繰り返しでループ"),
            ("ダンジョン（不穏）", "地下ダンジョンの曲。BPM 100、ホ短調。半音の動きと減和音で不穏に、ベースは低くうねる。メロディは少なめ、ドラムは間を空けて。A・B でループ"),
            ("タイトル画面", "ゲームのタイトル画面の曲。BPM 120、ハ長調。壮大で期待感のある主題、終盤に盛り上げ。イントロ・主題・展開でループ"),
            ("勝利ファンファーレ", "戦闘勝利のファンファーレ。BPM 150、変ロ長調。短く華やかに 4 小節、最後は主和音で伸ばして終わる（ループしない）"),
            ("ゲームオーバー", "ゲームオーバーの曲。BPM 80、イ短調。下降するメロディで切なく、4〜8 小節で静かに終わる（ループしない）"),
        };
        static readonly (string, string)[] DraftPresetsEn =
        {
            ("Boss battle (fast, fierce)", "Boss battle theme. About BPM 160, D minor. 16th-note driving bass, fast relentless lead phrases. Strong kick and snare with plenty of fills. Short intro → A → B (modulate up to build) → back to A and loop"),
            ("Overworld (bright)", "Adventure overworld theme. BPM 140, G major. Upbeat, catchy melody, harmony a third below, bass bouncing on root and fifth. Intro, verse, bridge, chorus, then loop"),
            ("Town (peaceful)", "Peaceful town theme. BPM 110, F major. Relaxed lilting feel, arpeggiated harmony, light drums. Repeat A and B and loop"),
            ("Dungeon (ominous)", "Underground dungeon theme. BPM 100, E minor. Chromatic motion and diminished chords, low rolling bass. Sparse melody, drums with space. A and B, then loop"),
            ("Title screen", "Game title screen theme. BPM 120, C major. Grand, hopeful main theme building toward the end. Intro, theme, development, then loop"),
            ("Victory fanfare", "Battle victory fanfare. BPM 150, B-flat major. Short and bright, 4 bars, ending on a held tonic chord (no loop)"),
            ("Game over", "Game over theme. BPM 80, A minor. Sad descending melody, ends quietly in 4-8 bars (no loop)"),
        };
        public static readonly string[] ModelIds = { "claude-opus-5-5", "claude-sonnet-5-5" };
        public static string[] ModelNames => Loc.English ? ModelNamesEn : ModelNamesJa;
        static readonly string[] ModelNamesJa = { "Opus 5.5（高品質）", "Sonnet 5.5（速い）" };
        static readonly string[] ModelNamesEn = { "Opus 5.5 (best)", "Sonnet 5.5 (fast)" };


        /// <summary>頼む範囲（対象チャンネルの行 from..to-1）。</summary>
        public struct Request
        {
            public AiTarget target;
            public int channel, from, to, minPitch, maxPitch;
            public string text;
            /// <summary>依頼の前に添える文脈（下書きの曲の概要・固定した小節など）。</summary>
            public string extra;
        }

        /// <summary>頼む候補の数。</summary>
        public const int CandidateCount = 3;

        const string CandidateSchema =
            "{\"type\":\"object\",\"properties\":{" +
            "\"comment\":{\"type\":\"string\"}," +
            "\"chords\":{\"type\":\"string\"}," +
            "\"notes\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"properties\":{" +
            "\"start\":{\"type\":\"integer\"},\"length\":{\"type\":\"integer\"},\"pitch\":{\"type\":\"integer\"}}," +
            "\"required\":[\"start\",\"length\",\"pitch\"],\"additionalProperties\":false}}}," +
            "\"required\":[\"comment\",\"chords\",\"notes\"],\"additionalProperties\":false}";

        public const string Schema =
            "{\"type\":\"object\",\"properties\":{\"candidates\":{\"type\":\"array\",\"items\":" + CandidateSchema + "}}," +
            "\"required\":[\"candidates\"],\"additionalProperties\":false}";

        public const string SystemPrompt =
            "You are a composition assistant inside UniDAW, a chiptune tracker. The base channels are Pulse 1 (lead), Pulse 2 (harmony), Triangle (bass; a 4-bit Wave channel on Game Boy) " +
            "and Noise (drums); a song may add a DPCM sample channel and expansion channels (VRC6 pulses and sawtooth, N163 wavetables). " +
            "The Sound chip section of the context lists the channels of this song. " +
            "Time is a grid of rows; the song context states how many rows make a beat. " +
            "Each channel is monophonic: one note at a time.\n\n" +
            "Reply with JSON only, following the schema: an object whose candidates array holds exactly 3 clearly different ideas " +
            "(for example different contour, rhythm or harmonic colour), best first. Each candidate has:\n" +
            "- comment: one or two short sentences in Japanese explaining your musical idea.\n" +
            "- notes: the new notes for the requested channel and row range. start is an absolute row inside the range, " +
            "length is in rows, pitch is a MIDI note number (60 = C4) inside the allowed range. Notes must not overlap. " +
            "Leave notes empty when only chords were requested.\n" +
            "- chords: a new chord progression for the whole pattern as space-separated chord symbols, spread evenly over the pattern " +
            "(for example \"C G Am F\" or \"Dm7 G7 Cmaj7 Cmaj7\"). Supported qualities: major, m, dim, aug, sus2, sus4, 7, maj7, m7, m7b5, 5, " +
            "and slash chords like C/E. Leave chords empty when only a melody was requested.\n\n" +
            "Follow the song's key and chords unless the request asks to change them. Make the result idiomatic for the request " +
            "and consistent with the surrounding material: motifs, rhythm, register and phrase length. " +
            "Prefer singable lines with clear phrasing and some rests. " +
            "When the task is a drum part for the Noise channel, pitch is a General MIDI drum key instead of a note (the task lists them).";

        // ---- 文脈 --------------------------------------------------------------------

        public static string NoteName(int midi) => Scale.RootNames[Scale.Pc(midi)] + (midi / 12 - 1);

        static string Notes(IEnumerable<MelodyModel.Note> notes, bool noise)
        {
            var parts = notes.Select(n => noise ? $"{n.start}" : $"{n.start}+{n.length} {NoteName(n.pitch)}({n.pitch})").ToList();
            return parts.Count == 0 ? "(empty)" : string.Join(", ", parts);
        }

        /// <summary>ドラムの打点を「行 楽器名」で並べる（ノイズのピッチより楽器名のほうが伝わる）。</summary>
        static string DrumHits(Song song, Pattern p, int ch)
        {
            var parts = new List<string>();
            int tl = p.TrackLength(ch);
            for (int r = 0; r < tl; r++)
                if (p.tracks[ch].cells[r].HasNote)
                    parts.Add($"{r} {song.GetInstrument(InstrumentPlace.SoundingAt(p, ch, r))?.name ?? "hit"}");
            return parts.Count == 0 ? "(empty)" : string.Join(", ", parts);
        }

        internal static string Part(Song song, Pattern p, int ch) =>
            !song.IsPitched(ch) ? DrumHits(song, p, ch) : Notes(MelodyModel.Extract(p, ch), false);

        /// <summary>チャンネルの役割（<see cref="Song.Role"/>）に応じた書き方の注文。</summary>
        static string RoleHint(Song song, int ch) =>
            (ch >= Song.BaseChannels && song.Kind(ch) != ChannelKind.Dpcm ? "This is an extra voice from the expansion chip. " : "") + RoleText(song, ch);

        static string RoleText(Song song, int ch)
        {
            var kind = song.Kind(ch);
            if (kind == ChannelKind.Noise)
                return "This is the drum part. For each hit, pitch is a General MIDI drum key: 36 kick, 38 snare, 42 closed hi-hat, " +
                       "46 open hi-hat, 49 crash, 45 / 48 / 50 toms. One hit per row (the channel is monophonic); length is ignored, use 1. " +
                       "Lock the kick with the bass rhythm and keep a clear backbeat unless the request says otherwise; use fills and crashes " +
                       "to mark phrase ends.";
            int melody = song.FindRole(TrackRole.Melody, pitched: true);
            string lead = melody >= 0 && melody != ch ? $"ch{melody}" : "the lead";
            int drums = song.FindRole(TrackRole.Rhythm, ChannelKind.Noise);
            string kick = drums >= 0 ? $"the kick drum hits listed for ch{drums}" : "the beat";
            switch (song.Role(ch))
            {
                case TrackRole.Bass:
                    return kind == ChannelKind.Triangle
                        ? $"This is the bass line (triangle wave, no volume control). Ground the harmony: chord roots on strong beats, with fifths, octaves and passing tones between them, and lock the rhythm with {kick}."
                        : kind == ChannelKind.Wave
                        ? $"This is the bass line on the wavetable channel. Ground the harmony with chord roots on strong beats and lock the rhythm with {kick}."
                        : $"This is the bass line. Ground the harmony with chord roots on strong beats and lock the rhythm with {kick}.";
                case TrackRole.Sub:
                    return $"This channel is the harmony / counter-line: complement {lead} (answer its phrases, harmonise in thirds or sixths, or echo it) rather than doubling it.";
                case TrackRole.Accomp:
                    return $"This channel is the backing: chords, arpeggios or sustained pads that outline the harmony without crowding {lead}.";
                case TrackRole.Rhythm:
                    return "This channel is a rhythm part: short, percussive notes that drive the groove (stabs, ostinato) rather than a melody.";
                default:
                    return "This is the lead melody.";
            }
        }

        internal static string Chords(Pattern p, Scale key)
        {
            var list = ChordProgression.Parse(p.chords ?? "", key, out _);
            if (list.Count == 0) return "(none)";
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
                sb.Append(i == 0 ? "" : ", ").Append(list[i].Name).Append(" @").Append(ChordProgression.StartRow(i, list.Count, p.length));
            return sb.ToString();
        }

        /// <summary>選んだ案を言葉で直す依頼（依頼文の後ろに足す）。案はすでに曲に書き込まれているので、文脈に載っている。</summary>
        public static string RefineSection(string comment, string feedback)
        {
            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine("## Revision");
            sb.AppendLine("The song context above already contains the proposal being revised" +
                          (string.IsNullOrWhiteSpace(comment) ? "." : $" (its idea: \"{comment.Trim()}\")."));
            sb.AppendLine("Revise that proposal following the feedback below: change what the feedback asks for and keep everything it does not mention. " +
                          "The 3 candidates are 3 variations of the revision, not new ideas.");
            sb.AppendLine();
            sb.AppendLine("## Feedback");
            sb.AppendLine(feedback.Trim());
            return sb.ToString();
        }

        /// <summary>固定した小節の注意書き（無ければ null）。</summary>
        public static string LockNote(HashSet<int> bars, int rowsPerBar, int from, int to)
        {
            var hit = bars.Where(b => b * rowsPerBar < to && (b + 1) * rowsPerBar > from).OrderBy(b => b).ToList();
            if (hit.Count == 0) return null;
            return "Locked bars (their current notes are kept and anything you write there is discarded): " +
                   string.Join(", ", hit.Select(b => $"bar {b + 1} = rows {b * rowsPerBar}-{(b + 1) * rowsPerBar - 1}")) +
                   ". Write the other rows so that they connect smoothly with the locked material.";
        }

        /// <summary>曲の音源とチャンネルの一覧（DPCM・拡張音源を含む）。どの依頼の文脈にも入れる。</summary>
        public static string ChipSection(Song song)
        {
            var sb = new StringBuilder();
            sb.AppendLine("## Sound chip");
            sb.Append(song.chip == ChipBase.GameBoy ? "Game Boy" : "Famicom (NES 2A03)");
            if (song.chip == ChipBase.Famicom && song.dpcm) sb.Append(" + DPCM");
            if (song.chip == ChipBase.Famicom && song.expansion == ChipExpansion.Vrc6) sb.Append(" + Konami VRC6");
            else if (song.chip == ChipBase.Famicom && song.expansion == ChipExpansion.N163) sb.Append($" + Namco 163 ({song.n163Channels} channels)");
            sb.AppendLine(". Channels:");
            for (int ch = 0; ch < song.Channels; ch++) sb.AppendLine($"- ch{ch} {song.ChannelName(ch)}: {KindText(song, ch)}; role: {TrackRoles.English(song.Role(ch))}");
            return sb.ToString();
        }

        static string KindText(Song song, int ch)
        {
            switch (song.Kind(ch))
            {
                case ChannelKind.Pulse: return "pulse wave (duty 0-3), 16 volume levels";
                case ChannelKind.Triangle: return "triangle wave, no volume control; the bass";
                case ChannelKind.Noise: return "noise; the drums";
                case ChannelKind.Dpcm:
                    var names = song.samples.Select((x, i) => $"{i} {x?.name}");
                    return "DPCM sample player: note number n plays sample n (" + string.Join(", ", names) + "). The assistant does not write this channel";
                case ChannelKind.Wave:
                    return ch < Song.BaseChannels
                        ? "4-bit 32-step wavetable (the instrument draws the wave); the bass"
                        : "Namco 163 4-bit 32-step wavetable (the instrument draws the wave), 16 volume levels";
                case ChannelKind.VrcPulse: return "VRC6 pulse wave (duty 0-7 = 1/16 to 8/16 width), 16 volume levels";
                case ChannelKind.Saw: return "VRC6 sawtooth, bright and buzzy; strong as a bass or a bold lead";
                default: return song.Kind(ch).ToString();
            }
        }

        /// <summary>曲と頼みごとを Claude 向けの文章にする。</summary>
        public static string BuildUserMessage(Song song, int patternIndex, int orderIndex, Request req)
        {
            var p = song.GetPattern(patternIndex);
            var key = song.Key;
            int rpb = Math.Max(1, song.rowsPerBeat);
            var sb = new StringBuilder();
            sb.AppendLine("## Song");
            sb.AppendLine($"Tempo {song.bpm:0} BPM, {rpb} rows per beat ({rpb * 4} rows per 4/4 bar). Key: {(key.IsChromatic ? "not set" : key.ToString())}.");
            sb.AppendLine($"Current pattern {patternIndex} ({p.length} rows), order position {orderIndex + 1} of {song.order.Count}.");
            sb.AppendLine($"Chords (symbol @start row): {Chords(p, key)}");
            sb.AppendLine();
            sb.Append(ChipSection(song));
            sb.AppendLine();
            sb.AppendLine("## Current pattern (notes as start+length name(MIDI); drums as hit rows)");
            for (int ch = 0; ch < song.Channels; ch++)
            {
                sb.AppendLine($"ch{ch} {song.ChannelName(ch)}: {Part(song, p, ch)}");
            }

            if (req.target != AiTarget.Chords && orderIndex > 0 && orderIndex - 1 < song.order.Count)
            {
                int prev = song.PatternAtOrder(orderIndex - 1);
                var pp = song.GetPattern(prev);
                if (pp != null && prev != patternIndex)
                {
                    sb.AppendLine();
                    sb.AppendLine($"## Previous pattern in the order (pattern {prev}, {pp.length} rows, chords: {Chords(pp, key)})");
                    sb.AppendLine($"ch{req.channel} {song.ChannelName(req.channel)}: {Part(song, pp, req.channel)}");
                }
            }

            sb.AppendLine();
            sb.AppendLine("## Task");
            if (req.target != AiTarget.Chords)
            {
                sb.AppendLine($"Write notes for ch{req.channel} {song.ChannelName(req.channel)}, rows {req.from} to {req.to - 1} " +
                              $"(existing notes there will be replaced). Allowed pitch range: {req.minPitch}-{req.maxPitch}.");
                sb.AppendLine(RoleHint(song, req.channel));
            }
            if (req.target != AiTarget.Melody)
                sb.AppendLine($"Write a chord progression for the whole pattern ({p.length} rows).");
            if (req.target == AiTarget.MelodyAndChords)
                sb.AppendLine("The melody must fit the new chords.");
            if (!string.IsNullOrWhiteSpace(req.extra))
            {
                sb.AppendLine();
                sb.AppendLine(req.extra.Trim());
            }
            sb.AppendLine();
            sb.AppendLine("## Request");
            sb.AppendLine(string.IsNullOrWhiteSpace(req.text) ? "(no specific request: continue naturally)" : req.text.Trim());
            return sb.ToString();
        }
    }
}
