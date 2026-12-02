using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UniDAW.Composer;
using UniDAW.Editor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UniDAW.Tests
{
    public class BarLockTests
    {
        static string Reply(string innerJson) =>
            "{\"type\":\"message\",\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":12,\"output_tokens\":34},\"content\":[{\"type\":\"text\",\"text\":" + ClaudeClient.JsonString(innerJson) + "}]}";

        static string Notes(string comment, params (int start, int len, int pitch)[] notes)
        {
            var parts = new List<string>();
            foreach (var n in notes) parts.Add($"{{\"start\":{n.start},\"length\":{n.len},\"pitch\":{n.pitch}}}");
            return "{\"comment\":\"" + comment + "\",\"chords\":\"\",\"notes\":[" + string.Join(",", parts) + "]}";
        }

        static string Cands(params string[] c) => "{\"candidates\":[" + string.Join(",", c) + "]}";

        [Test]
        public void FormatBars_JoinsRuns()
        {
            Assert.AreEqual("1, 3-4, 7", ClaudeAssist.FormatBars(new[] { 3, 0, 2, 6, 2 }));
            Assert.AreEqual("", ClaudeAssist.FormatBars(new int[0]));
        }

        [Test]
        public void BarLock_ToggleAndScopeBars()
        {
            var song = Song.CreateDefault(64);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                var c = new ClaudeAssist(w.Session, w.Roll, (m, msg, done) => () => { });
                c.ToggleBarLock(2);
                c.ToggleBarLock(0);
                c.ToggleBarLock(1);
                Assert.AreEqual("1-3", w.State.aiLockBars);
                c.ToggleBarLock(1);
                Assert.AreEqual("1, 3", w.State.aiLockBars);
                Assert.IsTrue(c.IsBarLocked(2));
                Assert.IsFalse(c.IsBarLocked(1));
                c.ClearBarLocks();
                Assert.AreEqual("", w.State.aiLockBars);

                c.ScopeBars(1, 2, 3);
                Assert.IsTrue(c.RangeBars(out _, out int sch, out int sf, out int st));
                Assert.AreEqual((3, 1, 3), (sch, sf, st), "2 小節ぶん");
                Assert.AreEqual(16, w.State.cursorRow);
                Assert.AreEqual(3, w.State.cursorCh);
            }
            finally
            {
                Object.DestroyImmediate(w);
                Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void NoteChanges_IncludeEffects()
        {
            var song = Song.CreateDefault(64);
            try
            {
                var p = song.patterns[0];
                p.tracks[0].cells[0].note = 60;
                var ch = AiChange.Capture(song, new AiRequest { target = AiTarget.Melody, scope = AiScope.Track(0, 0, 0, 0, p.TrackLength(0)) });
                Assert.IsTrue(ch.NoteChanges().IsEmpty);
                p.tracks[0].cells[0].fx1 = new Fx(FxType.Arpeggio, 0x47);
                Assert.AreEqual(1, ch.NoteChanges().changed.Count, "エフェクトだけの変更も差分");
            }
            finally
            {
                Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void Disabled_SendsNothing()
        {
            var song = Song.CreateDefault(64);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                int sent = 0;
                var c = new ClaudeAssist(w.Session, w.Roll, (model, msg, done) => { sent++; return () => { }; }) { Enabled = false };
                w.State.aiPrompt = "brighter";
                Assert.IsFalse(c.Request());
                Assert.AreEqual(0, sent);
            }
            finally
            {
                Object.DestroyImmediate(w);
                Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void Range_KeepsPlaceWhenCursorMoves()
        {
            var song = Song.CreateDefault(64);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                var c = new ClaudeAssist(w.Session, w.Roll, (m, msg, done) => () => { });
                c.SetAction(AiAction.Find(AiTarget.Melody, -1));
                w.State.cursorCh = 1;
                w.State.cursorRow = 16;
                c.SetRange(0, 1, 1, 2);
                Assert.IsTrue(c.HasRange);
                w.State.cursorCh = 3;
                w.State.cursorRow = 40;
                Assert.AreEqual(1, c.PartScope.channel, "カーソルを動かしても範囲の場所");
                Assert.AreEqual(16, c.PartScope.from);
                c.SetArea(AiArea.Mix);
                c.SetArea(AiArea.Part);
                Assert.IsTrue(c.HasRange, "区分を移っても残る");
                c.ClearRange();
                Assert.IsFalse(c.HasRange);
                Assert.AreEqual(3, c.PartScope.channel, "消すとカーソルのチャンネル");

                c.SetRange(0, 1, 0, 1);
                w.Session.NewPattern();
                Assert.IsTrue(w.Session.DeletePattern(song.patterns.Count - 1));
                Assert.IsFalse(c.HasRange, "パターンを消すと範囲は消える");
            }
            finally
            {
                Object.DestroyImmediate(w);
                Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void SuggestedAction_FollowsLowerTab()
        {
            var song = Song.CreateDefault(64);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                var c = new ClaudeAssist(w.Session, w.Roll, (m, msg, done) => () => { });
                c.SetAction(AiAction.Find(AiTarget.Melody, -1));
                w.State.lowerOpen = false;
                Assert.AreEqual(-1, c.SuggestedAction, "下ゾーンが閉じていれば勧めない");
                w.State.lowerOpen = true;
                w.State.lowerTab = LowerTab.Mixer;
                int k = c.SuggestedAction;
                Assert.AreEqual(AiTarget.Mix, AiAction.All[k].target);
                w.State.lowerTab = LowerTab.Master;
                Assert.AreEqual(AiTarget.Master, AiAction.All[c.SuggestedAction].target);
                w.State.lowerTab = LowerTab.Mixer;
                c.SetAction(k);
                Assert.AreEqual(-1, c.SuggestedAction, "もう同じ対象なら勧めない");
            }
            finally
            {
                Object.DestroyImmediate(w);
                Object.DestroyImmediate(song);
            }
        }
    }
}
