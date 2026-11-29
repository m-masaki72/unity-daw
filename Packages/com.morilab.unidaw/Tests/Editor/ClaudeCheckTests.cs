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

        [Test]
        public void Assist_ComparesKnowledgeBlindAndTallies()
        {
            var song = Song.CreateDefault(16);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            var platform = w.Session.Platform;
            string[] keys = { "UniDAW.Claude.Compare.Knowledge", "UniDAW.Claude.Compare.Plain", "UniDAW.Claude.Compare.Tie" };
            var saved = new int[3];
            for (int i = 0; i < 3; i++) saved[i] = platform.GetInt(keys[i], 0);
            try
            {
                w.SetSong(song);
                ClaudeAssist c = null;
                var knowledge = new List<bool>();
                var pending = new List<Action<string, string>>();
                c = new ClaudeAssist(w.Session, w.Roll, (model, msg, done) => { knowledge.Add(c.SendingKnowledge); pending.Add(done); return () => { }; });
                c.Rng = new System.Random(1);
                c.ResetTally();
                w.State.cursorCh = 0;
                w.State.cursorRow = 0;
                w.State.assistRows = 16;
                w.State.aiTarget = AiTarget.Melody;
                c.SetCompare(true);
                Assert.IsTrue(c.Request());
                Assert.AreEqual(2, pending.Count, "2 通りを同時に送る");
                CollectionAssert.AreEquivalent(new[] { true, false }, knowledge, "片方だけ知識あり");
                pending[1](Reply(Cands(Notes((0, 2, 71)), Notes((0, 2, 72)))), null);
                Assert.IsTrue(c.Busy, "両方そろうまで待つ");
                pending[0](Reply(Cands(Notes((0, 2, 60)), Notes((0, 2, 62)), Notes((0, 2, 64)))), null);
                Assert.IsFalse(c.Busy);
                Assert.AreEqual(5, c.CandidateCount);
                Assert.AreEqual(("A1", "A3", "B1", "B2"), (c.CandidateLabel(0), c.CandidateLabel(2), c.CandidateLabel(3), c.CandidateLabel(4)));
                Assert.AreEqual(60, song.patterns[0].tracks[0].cells[0].note, "A1 を書き込む");
                Assert.IsTrue(c.Choose(4));
                Assert.AreEqual(72, song.patterns[0].tracks[0].cells[0].note);
                var cmp = c.Comparison;
                Assert.IsNotNull(cmp);
                Assert.AreEqual(knowledge[0], cmp.aHasKnowledge, "A 組は先に送った方");
                Assert.AreEqual((3, 2), (cmp.counts[0], cmp.counts[1]));
                StringAssert.Contains("input 12", cmp.usage[0]);

                Assert.IsTrue(c.Vote(0));
                Assert.IsFalse(c.Vote(1), "投票は 1 回");
                StringAssert.Contains(cmp.aHasKnowledge ? "知識ありの勝ち" : "知識なしの勝ち", c.Status.Replace("knowledge won", "知識ありの勝ち").Replace("no 知識ありの勝ち", "知識なしの勝ち"));
                Assert.AreEqual(cmp.aHasKnowledge ? (1, 0, 0) : (0, 1, 0), c.Tally);

                // 片方が失敗したら比べずに、届いた方だけ並べる
                pending.Clear();
                Assert.IsTrue(c.Request());
                pending[0](null, "net down");
                pending[1](Reply(Cands(Notes((0, 2, 65)))), null);
                Assert.IsNull(c.Comparison);
                Assert.AreEqual(1, c.CandidateCount);
                Assert.IsTrue(c.StatusIsError);

                // 比べる設定でも講評は 1 通り
                pending.Clear();
                c.SetTarget(AiTarget.Critique);
                Assert.IsTrue(c.Request());
                Assert.AreEqual(1, pending.Count);
            }
            finally
            {
                for (int i = 0; i < 3; i++)
                    if (saved[i] != 0) platform.SetInt(keys[i], saved[i]);
                    else platform.DeleteKey(keys[i]);
                Object.DestroyImmediate(w);
                Object.DestroyImmediate(song);
            }
        }
    }
}
