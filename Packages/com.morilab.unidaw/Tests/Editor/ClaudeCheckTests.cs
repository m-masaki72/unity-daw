using System;
using System.Collections.Generic;
using NUnit.Framework;
using UniDAW.Composer;
using UniDAW.Editor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UniDAW.Tests
{
    /// <summary>返答の自動チェックと頼み直し、知識あり / なしのブラインド比較（通信はしない）。</summary>
    public class ClaudeCheckTests
    {
        static string Reply(string innerJson) =>
            "{\"type\":\"message\",\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":12,\"output_tokens\":34},\"content\":[{\"type\":\"text\",\"text\":" + ClaudeClient.JsonString(innerJson) + "}]}";

        static string Notes(params (int start, int len, int pitch)[] notes)
        {
            var parts = new List<string>();
            foreach (var n in notes) parts.Add($"{{\"start\":{n.start},\"length\":{n.len},\"pitch\":{n.pitch}}}");
            return "{\"comment\":\"c\",\"chords\":\"\",\"notes\":[" + string.Join(",", parts) + "]}";
        }

        static string Cands(params string[] c) => "{\"candidates\":[" + string.Join(",", c) + "]}";

        static ClaudeReply.Suggestion Sg(string chords, params (int start, int len, int pitch)[] notes)
        {
            var list = new List<ClaudeReply.SuggestedNote>();
            foreach (var n in notes) list.Add(new ClaudeReply.SuggestedNote { start = n.start, length = n.len, pitch = n.pitch });
            return new ClaudeReply.Suggestion { comment = "", chords = chords, notes = list.ToArray() };
        }

        [Test]
        public void Check_FindsProblemsAndWritesRetry()
        {
            var c = new ClaudeCheck.Context
            {
                target = AiTarget.MelodyAndChords, from = 0, to = 16, minPitch = 48, maxPitch = 84,
                key = new Scale(0, ScaleMode.Major), lockedBars = new HashSet<int> { 0 }, rowsPerBar = 8,
            };
            var good = Sg("C G", (8, 2, 60), (10, 2, 64), (12, 2, 67), (14, 2, 72));
            Assert.AreEqual(0, ClaudeCheck.Problems(good, c).Count, string.Join("; ", ClaudeCheck.Problems(good, c)));

            var bad = Sg("C Q", (2, 2, 61), (8, 2, 63), (8, 1, 66), (10, 2, 68), (20, 2, 100));
            var p = string.Join("; ", ClaudeCheck.Problems(bad, c));
            StringAssert.Contains("outside rows 0-15", p);
            StringAssert.Contains("share a start row", p);
            StringAssert.Contains("outside the channel range", p);
            StringAssert.Contains("locked bars", p);
            StringAssert.Contains("outside C Major", p);
            StringAssert.Contains("unreadable", p);

            var report = ClaudeCheck.Run(new[] { good, Sg("C G", (8, 2, 60), (10, 2, 64), (12, 2, 67), (14, 2, 72)) }, c);
            Assert.AreEqual(1, report.count, "同じ案の重複も指摘する");
            StringAssert.Contains("identical to candidate 1", report.feedback);
            string retry = ClaudeCheck.RetrySection(new[] { good }, report);
            StringAssert.Contains("Automatic check", retry);
            StringAssert.Contains("8:2:60", retry, "前の答えを添える");
            Assert.IsNull(ClaudeCheck.Run(new[] { good }, c).feedback);

            string stats = ClaudeCheck.Stats(good, c);
            StringAssert.Contains("4", stats);
            StringAssert.Contains("100%", stats, "キー内の割合");
            var drums = new ClaudeCheck.Context { target = AiTarget.Melody, from = 0, to = 16, minPitch = 35, maxPitch = 59, drums = true };
            StringAssert.Contains("2", ClaudeCheck.Stats(Sg("", (0, 1, 36), (4, 1, 38)), drums));
            Assert.AreEqual(0, ClaudeCheck.Problems(Sg("", (0, 1, 36), (4, 1, 61)), drums).Count - 1, "ドラムは鍵盤の外だけ指摘");
        }

        [Test]
        public void Assist_ReasksOnceWithTheProblems()
        {
            var song = Song.CreateDefault(16);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                var sent = new List<string>();
                Action<string, string> pending = null;
                var c = new ClaudeAssist(w.Session, w.Roll, (model, msg, done) => { sent.Add(msg); pending = done; return () => { }; });
                w.State.cursorCh = 0;
                w.State.cursorRow = 0;
                w.State.assistRows = 16;
                w.State.aiTarget = AiTarget.Melody;
                Assert.IsTrue(c.Request());
                pending(Reply(Cands(Notes((0, 2, 64), (40, 2, 64)))), null);
                Assert.AreEqual(2, sent.Count, "問題があれば頼み直す");
                StringAssert.Contains("Automatic check", sent[1]);
                StringAssert.Contains("outside rows 0-15", sent[1]);
                Assert.IsTrue(c.Busy);
                pending(Reply(Cands(Notes((0, 2, 67), (8, 2, 69)))), null);
                Assert.AreEqual(2, sent.Count, "頼み直しは 1 回だけ");
                Assert.IsFalse(c.Busy);
                Assert.AreEqual(67, song.patterns[0].tracks[0].cells[0].note, "直した答えを書き込む");
                StringAssert.Contains("→", c.CheckSummary);
                StringAssert.Contains("2", c.CandidateStats(0));

                // 直しの方が悪ければ最初の答えを使う。きれいな答えなら頼み直さない
                Assert.IsTrue(c.Request());
                pending(Reply(Cands(Notes((0, 2, 60), (40, 2, 60)))), null);
                pending(Reply(Cands(Notes((4, 2, 200), (40, 2, 60)))), null);
                Assert.AreEqual(60, song.patterns[0].tracks[0].cells[0].note);
                sent.Clear();
                Assert.IsTrue(c.Request());
                pending(Reply(Cands(Notes((0, 2, 62)))), null);
                Assert.AreEqual(1, sent.Count);
                Assert.IsNull(c.CheckSummary);
                Assert.AreEqual(62, song.patterns[0].tracks[0].cells[0].note);
            }
            finally
            {
                Object.DestroyImmediate(w);
                Object.DestroyImmediate(song);
            }
        }
    }
}
