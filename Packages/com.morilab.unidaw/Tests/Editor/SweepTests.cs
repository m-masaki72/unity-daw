using NUnit.Framework;

namespace UniDAW.Tests
{
    public class SweepTests
    {
        [Test]
        public void SweepPerTick_DirectionAndSpeed()
        {
            Assert.Greater(NesApu.SweepPerTick(0, 7, true), 0f);
            Assert.Less(NesApu.SweepPerTick(0, 7, false), 0f);
            Assert.Greater(NesApu.SweepPerTick(0, 7, true), NesApu.SweepPerTick(7, 7, true), "速さ 0 が最速");
            Assert.AreEqual(0f, NesApu.SweepPerTick(0, 0, true), "シフト 0 は動かない");
        }

        static double TailEnergy(Song s)
        {
            var buf = OfflineRenderer.RenderSong(s, 48000, 1);
            double e = 0;
            for (int i = buf.Length / 2; i < buf.Length; i++) e += buf[i] * buf[i];
            return e;
        }

        static Song OneNote(int track, FxType fx, int param)
        {
            var s = Song.CreateDefault(16);
            var c = Cell.NoteCell(60, track == 2 ? Song.InstBass : Song.InstLead);
            if (fx != FxType.None) c.fx1 = new Fx(fx, param);
            s.patterns[0].tracks[track].cells[0] = c;
            return s;
        }

        [Test]
        public void SweepDown_FallsOutOfRangeAndSilences()
        {
            Assert.Greater(TailEnergy(OneNote(0, FxType.None, 0)), 1.0);
            Assert.Less(TailEnergy(OneNote(0, FxType.SweepDown, 0x01)), 1e-3, "下限を越えたら止まる");
        }

        [Test]
        public void Sweep_IgnoredOnTriangle()
        {
            Assert.AreEqual(TailEnergy(OneNote(2, FxType.None, 0)), TailEnergy(OneNote(2, FxType.SweepDown, 0x01)), 1e-6);
        }

        [Test]
        public void FamiTracker_RoundTripsSweepAsHI()
        {
            var s = Song.CreateDefault(16);
            var c = Cell.NoteCell(60, Song.InstLead);
            c.fx1 = new Fx(FxType.SweepUp, 0x25);
            s.patterns[0].tracks[0].cells[0] = c;
            var d = Cell.NoteCell(64, Song.InstLead);
            d.fx1 = new Fx(FxType.SweepDown, 0x13);
            s.patterns[0].tracks[1].cells[0] = d;
            string text = FamiTrackerExport.Export(s, out _);
            StringAssert.Contains("H25", text);
            StringAssert.Contains("I13", text);
            var back = FamiTrackerImport.Import(text, "x", out _);
            Assert.IsTrue(back.patterns[0].tracks[0].cells[0].HasFx(FxType.SweepUp));
            Assert.IsTrue(back.patterns[0].tracks[1].cells[0].HasFx(FxType.SweepDown));
        }
    }
}
