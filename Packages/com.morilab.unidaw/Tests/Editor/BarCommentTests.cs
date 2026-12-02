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
    public class BarCommentTests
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
        public void Pattern_CloneCopiesComments()
        {
            var p = new Pattern();
            p.EnsureShape(4);
            p.comments.Add(new BarComment { bar = 1, channel = 2, text = "a" });
            var q = p.Clone();
            Assert.AreEqual(1, q.comments.Count);
            q.comments[0].text = "b";
            Assert.AreEqual("a", p.comments[0].text, "深いコピー");
        }

        [Test]
        public void FormatBars_JoinsRuns()
        {
            Assert.AreEqual("1, 3-4, 7", ClaudeAssist.FormatBars(new[] { 3, 0, 2, 6, 2 }));
            Assert.AreEqual("", ClaudeAssist.FormatBars(new int[0]));
        }

        [Test]
        public void Comments_AddResolveRemoveAndLockToggle()
        {
            var song = Song.CreateDefault(64);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                var cm = new CommentCommands(w.Session);
                var c = new ClaudeAssist(w.Session, w.Roll, (m, msg, done) => () => { });
                w.State.cursorRow = 20;
                w.State.cursorCh = 1;
                Assert.IsTrue(cm.Add("  もっと跳ねて "));
                Assert.IsFalse(cm.Add("   "));
                var list = song.patterns[0].comments;
                Assert.AreEqual(1, list.Count);
                Assert.AreEqual(1, list[0].bar, "行 20 は小節 2（0 始まりで 1）");
                Assert.AreEqual(1, list[0].channel);
                Assert.AreEqual("もっと跳ねて", list[0].text);
                Assert.AreEqual(1, cm.OpenCount);
                cm.SetResolved(0, true);
                Assert.AreEqual(0, cm.OpenCount);
                list[0].reply = "x";
                cm.SetResolved(0, false);
                Assert.AreEqual("", song.patterns[0].comments[0].reply, "未対応に戻すとひとことは消す");
                cm.Remove(0);
                Assert.AreEqual(0, song.patterns[0].comments.Count);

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
        public void AddressComments_FixesEachChannelThenReviewsBars()
        {
            var song = Song.CreateDefault(64);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                var p = song.patterns[0];
                p.tracks[0].cells[0].note = 60; // 小節 1（コメント無し＝固定）の音は残る
                p.tracks[0].cells[0].instrument = 0; // パターン先頭の楽器（編集操作なら自動で入る）
                p.comments.Add(new BarComment { bar = 1, channel = 0, text = "more bounce" });
                p.comments.Add(new BarComment { bar = 2, channel = 1, text = "resolve here" });
                var sent = new List<string>();
                Action<string, string> pending = null;
                var c = new ClaudeAssist(w.Session, w.Roll, (model, msg, done) => { sent.Add(msg); pending = done; return () => { }; });

                Assert.IsTrue(c.AddressComments());
                Assert.IsTrue(c.AddressingComments);
                Assert.AreEqual(1, sent.Count);
                StringAssert.Contains("Bar comments", sent[0]);
                StringAssert.Contains("more bounce", sent[0]);
                StringAssert.DoesNotContain("resolve here", sent[0], "チャンネルごとに頼む");
                StringAssert.Contains("Locked bars", sent[0]);
                pending(Reply(Cands(Notes("bouncier", (16, 2, 67), (20, 2, 69)))), null);

                Assert.AreEqual(2, sent.Count, "次のチャンネルへ");
                StringAssert.Contains("resolve here", sent[1]);
                pending(Reply(Cands(Notes("resolved", (32, 4, 64)))), null);

                Assert.IsFalse(c.AddressingComments);
                p = song.patterns[0];
                Assert.AreEqual(60, p.tracks[0].cells[0].note, "固定した小節は残る");
                Assert.AreEqual(67, p.tracks[0].cells[16].note);
                Assert.AreEqual(64, p.tracks[1].cells[32].note);
                Assert.IsTrue(p.comments[0].resolved);
                Assert.AreEqual("bouncier", p.comments[0].reply);
                Assert.IsTrue(p.comments[1].resolved);

                // 直しは案と同じノートの差分で、対応したチャンネルぶん並ぶ（固定した小節の音は次の音で切れた長さだけが変わる）
                var items = c.ChangeItems();
                CollectionAssert.AreEqual(new[] { (0, 0), (0, 16), (0, 20), (1, 32) }, items.Select(x => (x.channel, x.Row)).ToArray());
                CollectionAssert.AreEqual(new[] { AiDiffKind.Changed, AiDiffKind.Added, AiDiffKind.Added, AiDiffKind.Added }, items.Select(x => x.kind).ToArray());
                Assert.AreEqual(3, c.BarItems(1, 0).Count + c.BarItems(2, 1).Count);
                Assert.AreEqual(AiDiffKind.Added, c.DiffRows()[(1, 32)]);
                // 確認中の手直しは直しの差分に出さない
                w.Session.ModifySong("Hand Edit", s => s.patterns[0].tracks[0].cells[48].note = 72);
                Assert.AreEqual(4, c.ChangeItems().Count, "手直しは差分に出さない");
                Assert.AreEqual(0, c.CandidateCount, "最後のチャンネルの案は残さない");
                Assert.IsFalse(c.Choose(0));
                // 送れなかった依頼では確認を閉じない
                c.SetAction(AiAction.Find(AiTarget.Melody, -1));
                w.State.cursorCh = 3;
                c.SetChannelLock(3, true);
                Assert.IsFalse(c.Request());
                Assert.IsTrue(c.ReviewingComments, "送れなければ確認は残る");
                c.SetChannelLock(3, false);
                Assert.AreEqual(4, c.ChangeItems().Count);
                Assert.IsTrue(c.CanReject(items[1]));
                StringAssert.Contains(song.ChannelName(0), c.DiffLabel(items[1]));
                // 却下：固定した小節の音の長さを戻すと、その内側に Claude が足した音（小節 2 の 2 音）も一緒に下げる
                Assert.AreEqual(AiDiffKind.Changed, items[0].kind);
                Assert.IsTrue(c.Reject(items[0]));
                p = song.patterns[0];
                Assert.AreEqual(60, p.tracks[0].cells[0].note);
                Assert.IsFalse(p.tracks[0].cells[16].HasNote, "却下で直す前に戻す");
                Assert.IsFalse(p.tracks[0].cells[16].IsOff, "戻した音は後の Claude の音で切れない");
                Assert.IsFalse(p.tracks[0].cells[20].HasNote);
                Assert.AreEqual(72, p.tracks[0].cells[48].note, "手直しは残る");
                Assert.AreEqual(0, c.BarItems(1, 0).Count);
                Assert.IsTrue(c.ReviewingComments, "他の直しは残る");
                // 小節単位の却下
                Assert.IsTrue(c.RejectBar(2, 1));
                Assert.IsFalse(song.patterns[0].tracks[1].cells[32].HasNote);
                Assert.IsFalse(c.ReviewingComments, "全部決めたら終わる");
                Assert.AreEqual(0, c.ChangeItems().Count);
                Assert.IsNull(c.DiffRows());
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
                song.patterns[0].comments.Add(new BarComment { bar = 0, channel = 0, text = "x" });
                int sent = 0;
                var c = new ClaudeAssist(w.Session, w.Roll, (model, msg, done) => { sent++; return () => { }; }) { Enabled = false };
                w.State.aiPrompt = "brighter";
                Assert.IsFalse(c.Request());
                Assert.IsFalse(c.AddressComments());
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

        [Test]
        public void SaveAsComment_LeavesRequestOnFirstBar()
        {
            var song = Song.CreateDefault(64);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                var c = new ClaudeAssist(w.Session, w.Roll, (m, msg, done) => () => { });
                c.SetAction(AiAction.Find(AiTarget.Melody, -1));
                w.State.cursorCh = 2;
                w.State.cursorRow = 36;
                w.State.aiPrompt = "  ";
                Assert.IsFalse(c.SaveAsComment(), "空なら残さない");
                w.State.aiPrompt = "もっと明るく";
                Assert.IsTrue(c.SaveAsComment());
                var list = song.patterns[0].comments;
                Assert.AreEqual(1, list.Count);
                Assert.AreEqual((2, 2, "もっと明るく"), (list[0].bar, list[0].channel, list[0].text));
                Assert.AreEqual("", w.State.aiPrompt);

                c.SetArea(AiArea.Mix);
                w.State.aiPrompt = "x";
                Assert.IsFalse(c.SaveAsComment(), "ノートの対象だけ");
            }
            finally
            {
                Object.DestroyImmediate(w);
                Object.DestroyImmediate(song);
            }
        }
    }
}
