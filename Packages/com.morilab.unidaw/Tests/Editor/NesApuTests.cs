using NUnit.Framework;

namespace UniDAW.Tests
{
    public class NesApuTests
    {
        [Test]
        public void Period_MatchesFamiTrackerTable()
        {
            // A4 = 440 Hz：矩形波 $0FD、三角波 $07E
            Assert.AreEqual(0x0FD, NesApu.PulsePeriod(440));
            Assert.AreEqual(0x07E, NesApu.TrianglePeriod(440));
            Assert.AreEqual(440, NesApu.PulseHz(0x0FD), 1.0);
            // 低すぎる音はレジスタの上限で頭打ち
            Assert.AreEqual(NesApu.MaxPeriod, NesApu.TrianglePeriod(10));
        }

        [Test]
        public void Volume_IsFourBitWithFloorOfOne()
        {
            Assert.AreEqual(15, NesApu.Volume(15, 15));
            Assert.AreEqual(4, NesApu.Volume(8, 8));
            Assert.AreEqual(1, NesApu.Volume(1, 1));
            Assert.AreEqual(0, NesApu.Volume(0, 15));
        }

        [Test]
        public void Dac_IsNonlinear()
        {
            Assert.AreEqual(1f, NesApu.PulseLevel(15), 1e-6);
            Assert.AreEqual(0f, NesApu.PulseLevel(0));
            Assert.Greater(NesApu.PulseLevel(1), 1f / 15f, "小さい音量は線形より大きめに出る");
            Assert.Greater(NesApu.TriangleLevel(8), 8f / 15f);
            Assert.AreEqual(1f, NesApu.NoiseLevel(15), 1e-6);
        }

        [Test]
        public void HardwareMode_ChangesRenderButStillSounds()
        {
            var s = Song.CreateDefault(16);
            s.patterns[0].tracks[0].cells[0] = Cell.NoteCell(60, Song.InstLead);
            s.patterns[0].tracks[2].cells[0] = Cell.NoteCell(40, Song.InstBass);
            var soft = OfflineRenderer.RenderSong(s, 48000, 1);
            s.hardwareAccurate = true;
            var hard = OfflineRenderer.RenderSong(s, 48000, 1);
            double e = 0, diff = 0;
            for (int i = 0; i < hard.Length && i < soft.Length; i++)
            {
                e += hard[i] * hard[i];
                diff += (hard[i] - soft[i]) * (hard[i] - soft[i]);
            }
            Assert.Greater(e, 1.0, "実機準拠でも鳴る");
            Assert.Greater(diff, 1e-3, "音程・DAC の丸めで波形が変わる");
        }
    }
}
