using NUnit.Framework;
using UniDAW.Composer;

namespace UniDAW.Tests
{
    public class HardwareWarningTests
    {
        [Test]
        public void NoteRange_MatchesApuLimits()
        {
            Assert.AreEqual(0, NesApu.NoteRange(ChannelKind.Pulse, 33), "A1 は矩形波で鳴る");
            Assert.AreEqual(-1, NesApu.NoteRange(ChannelKind.Pulse, 32));
            Assert.AreEqual(0, NesApu.NoteRange(ChannelKind.Triangle, 21), "A0 は三角波で鳴る");
            Assert.AreEqual(-1, NesApu.NoteRange(ChannelKind.Triangle, 20));
            Assert.AreEqual(1, NesApu.NoteRange(ChannelKind.Pulse, 128), "12.4 kHz より上は鳴らない");
            Assert.AreEqual(0, NesApu.NoteRange(ChannelKind.Noise, 0));
        }

        [Test]
        public void NoteRange_Vrc6GoesLower()
        {
            Assert.AreEqual(0, NesApu.NoteRange(ChannelKind.VrcPulse, 21), "VRC6 の矩形波は 12 ビットで A0 まで");
            Assert.AreEqual(-1, NesApu.NoteRange(ChannelKind.VrcPulse, 20));
            Assert.AreEqual(0, NesApu.NoteRange(ChannelKind.Saw, 24), "ノコギリ波は C1 まで");
            Assert.AreEqual(-1, NesApu.NoteRange(ChannelKind.Saw, 23));
            Assert.AreEqual(0, NesApu.NoteRange(ChannelKind.VrcPulse, 127));

            var s = Song.CreateDefault(16);
            s.SetChips(ChipBase.Famicom, false, ChipExpansion.Vrc6, 4);
            s.hardwareAccurate = true;
            var low = Cell.NoteCell(20, 0);
            Assert.AreEqual(-1, HardwareWarning.NoteRange(s, 4, low));
            Assert.AreEqual(-1, HardwareWarning.NoteRange(s, 6, Cell.NoteCell(23, 0)));
            StringAssert.Contains("VRC6", CellDescription.Describe(s, 4, low));
            UnityEngine.Object.DestroyImmediate(s);
        }

        [Test]
        public void Warnings_OnlyInHardwareMode()
        {
            var s = Song.CreateDefault(16);
            var low = Cell.NoteCell(24, Song.InstLead);
            var tri = Cell.NoteCell(45, Song.InstBass);
            tri.volume = 8;
            Assert.IsFalse(HardwareWarning.Any(s, 0, low));
            Assert.IsFalse(HardwareWarning.Any(s, 2, tri));
            s.hardwareAccurate = true;
            Assert.AreEqual(-1, HardwareWarning.NoteRange(s, 0, low));
            Assert.IsTrue(HardwareWarning.IgnoredVolume(s, 2, tri));
            Assert.IsFalse(HardwareWarning.IgnoredVolume(s, 0, tri), "矩形波の音量は効く");
            StringAssert.Contains("⚠", CellDescription.Describe(s, 2, tri));
            tri.volume = 0;
            Assert.IsFalse(HardwareWarning.Any(s, 2, tri), "0 は止まるので効く");
        }
    }
}
