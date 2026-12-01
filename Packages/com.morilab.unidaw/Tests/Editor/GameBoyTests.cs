using System.Linq;
using NUnit.Framework;
using UniDAW.Composer;

namespace UniDAW.Tests
{
    public class GameBoyTests
    {
        [Test]
        public void WaveText_RoundTripsAndRejectsBadInput()
        {
            for (int k = 0; k < Instrument.WavePresetNames.Length; k++)
            {
                var w = Instrument.WavePreset(k);
                Assert.AreEqual(Instrument.WaveLength, w.Length);
                Assert.IsTrue(w.All(v => v >= 0 && v <= 15));
                Assert.IsTrue(Instrument.TryParseWave(Instrument.WaveToText(w), out var back));
                CollectionAssert.AreEqual(w, back);
            }
            Assert.AreEqual("FFFFFFFFFFFFFFFF0000000000000000", Instrument.WaveToText(Instrument.WavePreset(3)));
            Assert.IsTrue(Instrument.TryParseWave("0123 4567 89ab cdef 0123 4567 89AB CDEF", out var spaced));
            Assert.AreEqual(10, spaced[10]);
            Assert.IsFalse(Instrument.TryParseWave("0123", out _), "32 桁ちょうど");
            Assert.IsFalse(Instrument.TryParseWave(new string('G', 32), out _));
        }

        [Test]
        public void FitWave_PadsTruncatesAndClamps()
        {
            var w = Instrument.FitWave(new[] { 3, 20, -1 });
            Assert.AreEqual(Instrument.WaveLength, w.Length);
            Assert.AreEqual(3, w[0]);
            Assert.AreEqual(15, w[1]);
            Assert.AreEqual(0, w[2]);
            Assert.AreEqual(0, w[31], "最後の値で埋める");
            CollectionAssert.AreEqual(Instrument.DefaultWave, Instrument.FitWave(null));
            Assert.AreEqual(Instrument.WaveLength, Instrument.FitWave(new int[100]).Length);
        }

        [Test]
        public void Render_WaveChannelUsesInstrumentWave()
        {
            var s = Song.CreateDefault(16);
            s.SetChips(ChipBase.GameBoy, false, ChipExpansion.None, 4);
            for (int c = 0; c < s.Channels; c++)
                for (int r = 0; r < 16; r++) s.patterns[0].tracks[c].cells[r] = Cell.Blank;
            var cell = Cell.NoteCell(48, 0);
            s.patterns[0].tracks[2].cells[0] = cell;
            s.instruments[0].wave = Instrument.WavePreset(0);
            var sine = OfflineRenderer.RenderSong(s, 48000, 1);
            Assert.Greater(sine.Sum(v => v * v), 1f, "Wave チャンネルが鳴る");
            s.instruments[0].wave = Instrument.WavePreset(3);
            var square = OfflineRenderer.RenderSong(s, 48000, 1);
            double diff = 0;
            for (int i = 0; i < sine.Length; i++) diff += (sine[i] - square[i]) * (sine[i] - square[i]);
            Assert.Greater(diff, 1.0, "波形を変えると音が変わる");
        }

        [Test]
        public void HardwareWarning_OffOnGameBoy()
        {
            var s = Song.CreateDefault(16);
            s.hardwareAccurate = true;
            var low = Cell.NoteCell(0);
            Assert.AreNotEqual(0, HardwareWarning.NoteRange(s, 0, low), "FC では低すぎる");
            s.SetChips(ChipBase.GameBoy, false, ChipExpansion.None, 4);
            Assert.AreEqual(0, HardwareWarning.NoteRange(s, 0, low), "GB では FC の警告を出さない");
            Assert.IsTrue(s.HasWaveChannel);
        }

        [Test]
        public void N163_UsesWaveChannelsAndVrc6PeriodsAre12Bit()
        {
            var s = Song.CreateDefault(16);
            Assert.IsFalse(s.HasWaveChannel);
            s.SetChips(ChipBase.Famicom, false, ChipExpansion.N163, 3);
            Assert.AreEqual(7, s.Channels);
            Assert.IsTrue(s.HasWaveChannel, "N163 も楽器の波形で鳴る");
            Assert.Greater(NesApu.Vrc6PulsePeriod(30), NesApu.MaxPeriod, "VRC6 は 2A03 より低い音まで出る");
            Assert.LessOrEqual(NesApu.SawPeriod(1), NesApu.Vrc6MaxPeriod);
        }
    }
}
