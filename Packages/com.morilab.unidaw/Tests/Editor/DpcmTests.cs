using System;
using System.Linq;
using NUnit.Framework;

namespace UniDAW.Tests
{
    public class DpcmTests
    {
        static float[] Sine(int sr, double hz, double seconds)
        {
            var a = new float[(int)(sr * seconds)];
            for (int i = 0; i < a.Length; i++) a[i] = (float)(0.8 * Math.Sin(2 * Math.PI * hz * i / sr));
            return a;
        }

        [Test]
        public void Encode_FollowsWaveAndHasHardwareLength()
        {
            var pcm = Sine(33144, 200, 0.05);
            var data = Dpcm.Encode(pcm, 33144, 15);
            Assert.AreEqual(1, data.Length % 16, "16 x + 1 バイト");
            var dec = Dpcm.Decode(data);
            double dot = 0, a2 = 0, b2 = 0;
            for (int i = 0; i < pcm.Length && i < dec.Length; i++)
            {
                dot += pcm[i] * dec[i];
                a2 += pcm[i] * pcm[i];
                b2 += dec[i] * dec[i];
            }
            Assert.Greater(dot / Math.Sqrt(a2 * b2), 0.9, "元の波形に沿う");
            Assert.LessOrEqual(Dpcm.Encode(Sine(33144, 200, 5), 33144, 15).Length, DpcmSample.MaxBytes, "長すぎる音は打ち切る");
        }

        static byte[] Wav16(short[] frames, int channels, int sr)
        {
            var b = new System.Collections.Generic.List<byte>();
            void Tag(string t) => b.AddRange(System.Text.Encoding.ASCII.GetBytes(t));
            void I32(int v) => b.AddRange(BitConverter.GetBytes(v));
            void I16(int v) => b.AddRange(BitConverter.GetBytes((short)v));
            Tag("RIFF"); I32(36 + 6 + frames.Length * 2); Tag("WAVE");
            Tag("LIST"); I32(5); Tag("abcd"); b.Add(0); b.Add(0); // 奇数長のチャンクは 1 バイト詰める
            Tag("fmt "); I32(16); I16(1); I16(channels); I32(sr); I32(sr * channels * 2); I16(channels * 2); I16(16);
            Tag("data"); I32(frames.Length * 2);
            foreach (var f in frames) I16(f);
            return b.ToArray();
        }

        [Test]
        public void WavReader_MixesToMonoAndSkipsChunks()
        {
            var pcm = WavReader.ReadMono(Wav16(new short[] { 16384, -16384, 32767, 32767 }, 2, 22050), out int sr);
            Assert.AreEqual(22050, sr);
            CollectionAssert.AreEqual(new[] { 0f, 32767 / 32768f }, pcm);
            Assert.Throws<FormatException>(() => WavReader.ReadMono(new byte[20], out _));

            var frames = new short[2205];
            for (int i = 0; i < frames.Length; i++) frames[i] = (short)(8000 * Math.Sin(2 * Math.PI * 300 * i / 22050.0));
            var smp = Dpcm.FromWav(Wav16(frames, 1, 22050), "  Bell  ");
            Assert.AreEqual("Bell", smp.name);
            Assert.AreEqual(1, smp.data.Length % 16);
            Assert.AreEqual(0.1, smp.Seconds, 0.02);
        }

        [Test]
        public void SetChips_AddsChannelsAndKeepsTracksBySlot()
        {
            var s = Song.CreateDefault(16);
            s.patterns[0].tracks[3].cells[0] = Cell.NoteCell(5);
            s.SetChips(ChipBase.Famicom, true, ChipExpansion.Vrc6, 4);
            Assert.AreEqual(8, s.Channels);
            Assert.AreEqual(ChannelKind.Dpcm, s.Kind(4));
            Assert.AreEqual(ChannelKind.VrcPulse, s.Kind(5));
            Assert.AreEqual(ChannelKind.Saw, s.Kind(7));
            Assert.AreEqual(8, s.mixer.Count);
            Assert.AreEqual(4, s.samples.Count, "内蔵ドラムが入る");
            Assert.AreEqual(5, s.patterns[0].tracks[3].cells[0].note, "ノイズはそのまま");

            s.patterns[0].tracks[7].cells[2] = Cell.NoteCell(60);
            s.mixer[7].volumeDb = -6f;
            s.SetChips(ChipBase.Famicom, false, ChipExpansion.Vrc6, 4);
            Assert.AreEqual(7, s.Channels);
            Assert.AreEqual(ChannelKind.Saw, s.Kind(6));
            Assert.AreEqual(60, s.patterns[0].tracks[6].cells[2].note, "DPCM を外してもノコギリ波のトラックは残る");
            Assert.AreEqual(-6f, s.mixer[6].volumeDb);

            s.SetChips(ChipBase.GameBoy, true, ChipExpansion.Vrc6, 4);
            Assert.AreEqual(4, s.Channels, "GB には DPCM・拡張音源がない");
            Assert.AreEqual(ChannelKind.Wave, s.Kind(2));
            Assert.AreEqual("Wave", s.ChannelName(2));
            Assert.IsFalse(s.NesHardware);
        }

        [Test]
        public void Render_PlaysSampleOnDpcmChannel()
        {
            var s = Song.CreateDefault(16);
            s.SetChips(ChipBase.Famicom, true, ChipExpansion.None, 4);
            for (int c = 0; c < 4; c++)
                for (int r = 0; r < 16; r++) s.patterns[0].tracks[c].cells[r] = Cell.Blank;
            float Energy() => OfflineRenderer.RenderSong(s, 48000, 1).Sum(v => v * v);
            Assert.AreEqual(0f, Energy(), 1e-6f, "空なら無音");
            s.patterns[0].tracks[4].cells[0] = Cell.NoteCell(0);
            Assert.Greater(Energy(), 1f, "キックが鳴る");
        }

        [Test]
        public void NoteText_SampleNumbers()
        {
            Assert.AreEqual("S03", NoteText.Format(3, ChannelKind.Dpcm));
            Assert.IsTrue(NoteText.TryParse("S0A", ChannelKind.Dpcm, out int n));
            Assert.AreEqual(10, n);
            Assert.IsFalse(NoteText.TryParse("S40", ChannelKind.Dpcm, out _), "64 個まで");
        }

        [Test]
        public void Validate_KeepsSamplesSafe()
        {
            var s = Song.CreateDefault(16);
            s.samples = null;
            s.Validate();
            Assert.IsNotNull(s.samples);
            s.samples.Add(null);
            s.samples.Add(new DpcmSample { data = null });
            s.Validate();
            Assert.AreEqual(1, s.samples.Count);
            Assert.IsNotNull(s.samples[0].data);
        }
    }
}
