using NUnit.Framework;
using Object = UnityEngine.Object;

namespace UniDAW.Tests
{
    /// <summary>楽器が持つ波形の種類（音程のあるチャンネルでだけ効く）。</summary>
    public class InstrumentVoiceTests
    {
        const int Rate = 48000;

        static Song Blank()
        {
            var s = Song.CreateDefault(16);
            s.bpm = 150;
            foreach (var p in s.patterns)
                for (int c = 0; c < p.tracks.Length; c++)
                    for (int r = 0; r < p.tracks[c].cells.Length; r++) p.tracks[c].cells[r] = Cell.Blank;
            return s;
        }

        static float[] Render(Song s, int frames)
        {
            var e = new ChipEngine(Rate) { Song = s, EmitNoteEvents = false };
            e.Play(0, 0);
            var buf = new float[frames * 2];
            e.Render(buf, 0, frames, 2);
            return buf;
        }

        static float Peak(float[] b, int from, int to)
        {
            float m = 0;
            for (int i = from; i < to; i++) m = System.Math.Max(m, System.Math.Abs(b[i]));
            return m;
        }

        [Test]
        public void VoiceKind_OnlyOverridesPitchedChannels()
        {
            var s = Blank();
            var inst = new Instrument { voice = InstrumentVoice.Saw };
            Assert.AreEqual(ChannelKind.Saw, s.VoiceKind(0, inst));
            Assert.AreEqual(ChannelKind.Saw, s.VoiceKind(2, inst));
            Assert.AreEqual(ChannelKind.Noise, s.VoiceKind(3, inst), "ノイズは無視");
            Assert.AreEqual(ChannelKind.Pulse, s.VoiceKind(0, new Instrument()), "Track はチャンネルに従う");
            Assert.AreEqual(ChannelKind.Pulse, s.VoiceKind(0, null));
            Assert.AreEqual(InstrumentVoice.Saw, inst.Clone().voice);
            Object.DestroyImmediate(s);
        }

        [Test]
        public void OverrideChangesTheSound_OnPulseButNotOnNoise()
        {
            var a = Blank();
            a.patterns[0].tracks[0].cells[0] = Cell.NoteCell(60, 0);
            a.patterns[0].tracks[3].cells[0] = Cell.NoteCell(9, 3);
            var plain = Render(a, Rate / 4);

            a.GetInstrument(0).voice = InstrumentVoice.Triangle;
            Assert.AreNotEqual(plain, Render(a, Rate / 4), "矩形波のチャンネルが三角波で鳴る");

            a.GetInstrument(0).voice = InstrumentVoice.Track;
            a.GetInstrument(3).voice = InstrumentVoice.Saw;
            CollectionAssert.AreEqual(plain, Render(a, Rate / 4), "ノイズは楽器の波形指定を無視");
            Object.DestroyImmediate(a);
        }

        [Test]
        public void VolumeOnlyCell_DoesNotCutOverriddenVoice()
        {
            var s = Blank();
            s.GetInstrument(0).voice = InstrumentVoice.Saw;
            s.patterns[0].tracks[0].cells[0] = Cell.NoteCell(60, 0);
            var v = Cell.Blank;
            v.volume = 12;
            s.patterns[0].tracks[0].cells[2] = v;
            var buf = Render(s, Rate / 2);
            int rowFrames = (int)(Rate * 60.0 / s.bpm / 4);
            Assert.Greater(Peak(buf, rowFrames * 2 * 2 + 2000, rowFrames * 3 * 2), 0.01f, "音量だけのセルで音が切れない");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void SetChips_SameInstrumentFollowsVoiceOnEveryChip()
        {
            var s = Blank();
            s.GetInstrument(0).voice = InstrumentVoice.Wave;
            s.SetChips(ChipBase.Famicom, false, ChipExpansion.Vrc6, 0);
            Assert.AreEqual(ChannelKind.Wave, s.VoiceKind(s.Channels - 1, s.GetInstrument(0)), "VRC6 のノコギリ波チャンネルも波形メモリで鳴る");
            Object.DestroyImmediate(s);
        }
    }
}
