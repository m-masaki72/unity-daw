using NUnit.Framework;
using UniDAW.Composer;
using Object = UnityEngine.Object;

namespace UniDAW.Tests
{
    /// <summary>楽器の場所の編集：範囲に塗る・この音だけ・一括差し替え。</summary>
    public class InstrumentCommandsTests
    {
        static Song Four(out Pattern p)
        {
            var s = Song.CreateDefault(16);
            while (s.instruments.Count < 4) s.instruments.Add(new Instrument { name = "x" });
            p = s.patterns[0];
            for (int c = 0; c < p.tracks.Length; c++)
                for (int r = 0; r < p.tracks[c].cells.Length; r++) p.tracks[c].cells[r] = Cell.Blank;
            for (int r = 0; r < 16; r += 4) p.tracks[0].cells[r] = Cell.NoteCell(60 + r, -1);
            p.tracks[0].cells[0].instrument = 0;
            return s;
        }

        static int[] Sounding(Pattern p, int ch = 0) => new[]
        {
            InstrumentPlace.SoundingAt(p, ch, 0), InstrumentPlace.SoundingAt(p, ch, 4),
            InstrumentPlace.SoundingAt(p, ch, 8), InstrumentPlace.SoundingAt(p, ch, 12),
        };

        [Test]
        public void Paint_OnlyChangesTheRange()
        {
            var s = Four(out var p);
            p.tracks[0].cells[6].instrument = 2; // 範囲内の変化点は消える
            Assert.IsTrue(InstrumentCommands.PaintRange(s, p, 0, 4, 8, 1));
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 2 }, Sounding(p), "終わりで元の楽器（範囲内の最後の変化点）に戻る");

            var t = Four(out var q);
            InstrumentCommands.PaintRange(t, q, 0, 4, 16, 3);
            CollectionAssert.AreEqual(new[] { 0, 3, 3, 3 }, Sounding(q));
            Object.DestroyImmediate(s);
            Object.DestroyImmediate(t);
        }

        [Test]
        public void Paint_KeepsOnceNoteAfterRangeAndRestoresBehindIt()
        {
            var s = Four(out var p);
            p.tracks[0].cells[8].instrument = 2;
            p.tracks[0].cells[8].instrumentOnce = true;
            InstrumentCommands.PaintRange(s, p, 0, 0, 8, 1);
            CollectionAssert.AreEqual(new[] { 1, 1, 2, 0 }, Sounding(p), "この音だけは保ち、その後ろで元の楽器に戻す");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void SetOnce_DoesNotChangeOtherNotes()
        {
            var s = Four(out var p);
            Assert.IsTrue(InstrumentCommands.SetOnce(s, p, 0, 0, 1));
            CollectionAssert.AreEqual(new[] { 1, 0, 0, 0 }, Sounding(p), "変化点のノートでも後ろは元の楽器");
            Assert.IsTrue(InstrumentCommands.SetOnce(s, p, 0, 8, 2));
            CollectionAssert.AreEqual(new[] { 1, 0, 2, 0 }, Sounding(p));
            Assert.IsTrue(InstrumentCommands.SetOnce(s, p, 0, 8, 0), "場所と同じ楽器を選ぶと外れる");
            Assert.AreEqual(-1, p.tracks[0].cells[8].instrument);
            Assert.IsFalse(InstrumentCommands.SetOnce(s, p, 0, 2, 1), "ノートの無いセルは対象外");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void ToggleOnce_SwitchesChangePointAndOnce()
        {
            var s = Four(out var p);
            p.tracks[0].cells[4].instrument = 1;
            Assert.IsTrue(InstrumentCommands.ToggleOnce(s, p, 0, 4, 3));
            CollectionAssert.AreEqual(new[] { 0, 1, 0, 0 }, Sounding(p), "この音だけになると後ろは元に戻る");
            Assert.IsTrue(InstrumentCommands.ToggleOnce(s, p, 0, 4, 3));
            CollectionAssert.AreEqual(new[] { 0, 1, 1, 1 }, Sounding(p));
            Assert.IsTrue(InstrumentCommands.ToggleOnce(s, p, 0, 8, 3), "楽器の無いノートには編集中の楽器を付ける");
            CollectionAssert.AreEqual(new[] { 0, 1, 3, 1 }, Sounding(p));
            Assert.IsFalse(InstrumentCommands.ToggleOnce(s, p, 3, 0, 3), "ノイズは対象外");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void ToggleOnce_AtPatternHead_KeepsFollowingNotes()
        {
            var s = Four(out var p);
            p.tracks[0].cells[0].instrument = 1;
            Assert.IsTrue(InstrumentCommands.ToggleOnce(s, p, 0, 0, 3));
            Assert.IsTrue(p.tracks[0].cells[0].instrumentOnce);
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1 }, Sounding(p), "先頭をこの音だけにしても後ろの楽器は失わない");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void Replace_ChangesEveryUse()
        {
            var s = Four(out var p);
            p.tracks[0].cells[8].instrument = 2;
            p.tracks[0].cells[8].instrumentOnce = true;
            p.tracks[1].cells[0] = Cell.NoteCell(60, 0);
            Assert.AreEqual(2, InstrumentCommands.ReplaceInstrument(s, 0, 3));
            Assert.AreEqual(1, InstrumentCommands.ReplaceInstrument(s, 2, 1));
            CollectionAssert.AreEqual(new[] { 3, 3, 1, 3 }, Sounding(p));
            Assert.IsTrue(p.tracks[0].cells[8].instrumentOnce);
            Object.DestroyImmediate(s);
        }

        [Test]
        public void Paint_NoiseWritesNotes()
        {
            var s = Four(out var p);
            p.tracks[3].cells[0] = Cell.NoteCell(5, 3);
            p.tracks[3].cells[4] = Cell.NoteCell(5, 3);
            Assert.IsTrue(InstrumentCommands.PaintRange(s, p, 3, 0, 16, 2));
            Assert.AreEqual(2, p.tracks[3].cells[0].instrument);
            Assert.AreEqual(2, p.tracks[3].cells[4].instrument);
            Assert.AreEqual(-1, p.tracks[3].cells[2].instrument, "ノートの無いセルには書かない");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void MoveAndRemoveChangePoint()
        {
            var s = Four(out var p);
            p.tracks[0].cells[4].instrument = 1;
            Assert.IsTrue(InstrumentCommands.MoveChangePoint(s, p, 0, 4, 8));
            CollectionAssert.AreEqual(new[] { 0, 0, 1, 1 }, Sounding(p));
            Assert.IsFalse(InstrumentCommands.MoveChangePoint(s, p, 0, 0, 4), "先頭の変化点は動かさない");
            Assert.IsFalse(InstrumentCommands.MoveChangePoint(s, p, 0, 8, 0), "先頭へは動かさない");
            p.tracks[0].cells[12].instrument = 2;
            p.tracks[0].cells[12].instrumentOnce = true;
            Assert.IsFalse(InstrumentCommands.MoveChangePoint(s, p, 0, 8, 12), "この音だけのノートには置けない");
            Assert.IsTrue(InstrumentCommands.RemoveChangePoint(s, p, 0, 8));
            CollectionAssert.AreEqual(new[] { 0, 0, 0, 2 }, Sounding(p));
            Assert.IsFalse(InstrumentCommands.RemoveChangePoint(s, p, 0, 0), "先頭は消さない");
            Assert.IsFalse(InstrumentCommands.RemoveChangePoint(s, p, 0, 12), "この音だけは変化点ではない");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void IsRedundant_MarksRepeatedChangePoint()
        {
            var s = Four(out var p);
            var t = p.tracks[0];
            t.cells[4].instrument = 0;
            t.cells[8].instrument = 1;
            Assert.IsFalse(InstrumentCommands.IsRedundant(t, 0, ChannelKind.Pulse));
            Assert.IsTrue(InstrumentCommands.IsRedundant(t, 4, ChannelKind.Pulse));
            Assert.IsFalse(InstrumentCommands.IsRedundant(t, 8, ChannelKind.Pulse));
            Assert.IsFalse(InstrumentCommands.IsRedundant(t, 4, ChannelKind.Noise), "ノイズはノートごとに楽器を持つ");
            Assert.AreEqual(1, InstrumentPlace.Tidy(s));
            Assert.IsFalse(InstrumentCommands.IsRedundant(t, 4, ChannelKind.Pulse));
            Object.DestroyImmediate(s);
        }

        [Test]
        public void Clip_FitsWidth()
        {
            Assert.AreEqual("", CellLaneView.Clip("Lead", 5f));
            Assert.AreEqual("Lead", CellLaneView.Clip("Lead", 40f));
            Assert.AreEqual("Le", CellLaneView.Clip("Lead", 12f));
            Assert.AreEqual("", CellLaneView.Clip(null, 40f));
        }
    }
}
