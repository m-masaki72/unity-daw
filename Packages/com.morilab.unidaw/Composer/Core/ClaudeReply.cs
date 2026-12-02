using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UniDAW.Composer
{
    /// <summary>
    /// Claude の返答の読み取りと検証：API（Messages）と Claude Code（claude -p の結果 JSON）の両方を読み、
    /// 提案のノートを範囲・音域・単音に収める。通信も編集もしない（テスト可能）。
    /// </summary>
    public static class ClaudeReply
    {
        [Serializable]
        public sealed class SuggestedNote
        {
            public int start, length, pitch;
        }

        /// <summary>デューティの依頼の 1 音分（音の頭の行と Vxx の値）。</summary>
        [Serializable]
        public sealed class NoteDuty
        {
            public int start, duty;
        }

        /// <summary>伴奏の 1 チャンネル分のノート。</summary>
        [Serializable]
        public sealed class PartNotes
        {
            public int channel = -1;
            public SuggestedNote[] notes;
        }

        /// <summary>セクション・構成アレンジの 1 エントリ（<see cref="ClaudeStructure"/>）。構成アレンジは pattern と transpose だけ使う。</summary>
        [Serializable]
        public sealed class Section
        {
            public string name, chords;
            public int source = -1, bars, transpose, pattern = -1;
        }

        [Serializable]
        public sealed class Suggestion
        {
            public string comment;
            public string chords;
            public SuggestedNote[] notes;
            /// <summary>伴奏の依頼のときだけ入る：チャンネルごとのノート。</summary>
            public PartNotes[] parts;
            /// <summary>デューティの依頼のときだけ入る：音ごとの Vxx。</summary>
            public NoteDuty[] duties;
            /// <summary>構成アレンジ・セクションの依頼のときだけ入る。</summary>
            public Section[] sections;
            /// <summary>ミックスの依頼のときだけ入る（-1 は変えない）。</summary>
            public ChannelSetting[] mix;
            public int sidechainSource = -1;
            public float duckRelease = -1f;
            /// <summary>マスタリングの依頼のときだけ使う。</summary>
            public MasterSetting master;
            /// <summary>音色の依頼のときだけ入る（<see cref="ClaudeInstrument"/>）。</summary>
            public InstrumentSetting instrument;
            /// <summary>講評のときだけ入る：指摘と、次にやること（<see cref="ClaudeCritique"/>）。</summary>
            public string[] points;
            public NextAction[] next;
        }

        /// <summary>音色の提案：マクロを UniDAW の表記（"15 12 | 10 / 6 0"）で。</summary>
        [Serializable]
        public sealed class InstrumentSetting
        {
            public string name, volume, arpeggio, duty, pitch;
        }

        /// <summary>講評が勧める次の依頼（ボタン 1 つで頼める）。target は melody / chords / melodyAndChords / structure / mix / master / instrument。</summary>
        [Serializable]
        public sealed class NextAction
        {
            public string label, target, request;
            public int channel, pattern = -1;
        }

        /// <summary>マスタリングの提案（マスターチェーンの設定）。gain は返答には含まれず、ラウドネス合わせで決める。</summary>
        [Serializable]
        public sealed class MasterSetting
        {
            public float eqLow, eqMid, eqHigh, width = 1f, threshold = -12f, ratio = 1f, ceiling = -1f, gain;
            public bool limiter = true;
        }

        /// <summary>ミックスの提案の 1 チャンネル分。</summary>
        [Serializable]
        public sealed class ChannelSetting
        {
            public int channel = -1;
            public float volumeDb, pan, eqLow, eqMid, eqHigh, duck, delaySend, reverbSend;
        }

        /// <summary>返答の本体：候補の配列（candidates）。</summary>
        [Serializable]
        sealed class Body
        {
            public Suggestion[] candidates;

            public bool HasContent => candidates != null && candidates.Any(c => c != null);

            public List<Suggestion> ToList()
            {
                var list = candidates.Where(c => c != null).ToList();
                foreach (var sg in list)
                {
                    sg.notes ??= Array.Empty<SuggestedNote>();
                    sg.parts ??= Array.Empty<PartNotes>();
                    sg.duties ??= Array.Empty<NoteDuty>();
                    sg.sections ??= Array.Empty<Section>();
                    sg.chords ??= "";
                    sg.comment ??= "";
                    sg.points ??= Array.Empty<string>();
                    sg.next ??= Array.Empty<NextAction>();
                }
                return list;
            }
        }

        [Serializable]
        sealed class ApiBlock
        {
            public string type;
            public string text;
        }

        [Serializable]
        sealed class ApiError
        {
            public string type;
            public string message;
        }

        [Serializable]
        sealed class ApiResponse
        {
            public string type;
            public ApiBlock[] content;
            public string stop_reason;
            public ApiError error;
            // Claude Code（claude -p --output-format json）の結果
            public string subtype, result;
            public bool is_error;
            public Body structured_output;
        }

        /// <summary>API（Messages）か Claude Code（claude -p の結果 JSON）の返答を読み、候補（1 つ以上）を返す。失敗なら null と理由。</summary>
        public static List<Suggestion> Parse(string json, out string error)
        {
            error = null;
            ApiResponse r;
            try { r = JsonUtility.FromJson<ApiResponse>(json); }
            catch (Exception) { r = null; }
            if (r == null)
            {
                error = Loc.T("返答を読めませんでした", "Could not read the reply");
                return null;
            }
            if (r.type == "error" || r.error != null && !string.IsNullOrEmpty(r.error.message))
            {
                error = Loc.T($"API エラー: {r.error?.type} {r.error?.message}", $"API error: {r.error?.type} {r.error?.message}").TrimEnd();
                return null;
            }
            if (r.stop_reason == "refusal")
            {
                error = Loc.T("この依頼には応えられないと返されました。言い方を変えてみてください", "Claude declined this request. Try wording it differently");
                return null;
            }
            if (r.stop_reason == "max_tokens")
            {
                error = Loc.T("返答が途中で切れました。範囲を短くしてください", "The reply was cut off. Try a shorter range");
                return null;
            }
            Body sg = null;
            if (r.type == "result")
            {
                if (r.is_error || r.subtype != "success")
                {
                    error = "Claude Code: " + (string.IsNullOrEmpty(r.result) ? r.subtype : r.result);
                    return null;
                }
                var so = r.structured_output;
                if (so != null && so.HasContent) sg = so;
            }
            if (sg == null)
            {
                var text = r.type == "result" ? r.result : r.content?.LastOrDefault(b => b != null && b.type == "text")?.text;
                if (string.IsNullOrEmpty(text))
                {
                    error = Loc.T("返答が空でした", "The reply was empty");
                    return null;
                }
                try { sg = JsonUtility.FromJson<Body>(text); }
                catch (Exception) { sg = null; }
            }
            if (sg == null || !sg.HasContent)
            {
                error = Loc.T("提案の形式を読めませんでした", "Could not read the suggestion format");
                return null;
            }
            return sg.ToList();
        }

        /// <summary>
        /// 提案のノートを範囲・音域・単音に収める：範囲外の開始は捨て、音域外はオクターブで寄せ、
        /// 重なりの扱いはピアノロールと同じ <see cref="RollNotes.Normalize(IEnumerable{RollNote}, int, int)"/>（同じ開始は後勝ち、次の音の手前で切る）。
        /// セルは空のまま（楽器は書き込む側で決める）。
        /// </summary>
        public static List<RollNote> FitNotes(IEnumerable<SuggestedNote> notes, int from, int to, int minPitch, int maxPitch)
        {
            return RollNotes.Normalize(notes.Where(n => n != null).Select(n =>
            {
                int p = n.pitch;
                while (p < minPitch && p + 12 <= maxPitch) p += 12;
                while (p > maxPitch && p - 12 >= minPitch) p -= 12;
                p = Math.Max(minPitch, Math.Min(maxPitch, p));
                return new RollNote(n.start, n.length, p, default);
            }), from, to);
        }
    }
}
