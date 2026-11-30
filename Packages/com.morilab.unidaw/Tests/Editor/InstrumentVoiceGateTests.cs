using NUnit.Framework;
using UniDAW.Composer;
using UniDAW.Midi;
using Object = UnityEngine.Object;

namespace UniDAW.Tests
{
    /// <summary>実機準拠での波形指定の扱い・書き出しの制限・楽器の色・MIDI の Program Change。</summary>
    public class InstrumentVoiceGateTests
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

        [Test]
        public void Hardware_IgnoresOverrideOnPulse()
        {
            var s = Blank();
            s.hardwareAccurate = true;
            s.patterns[0].tracks[0].cells[0] = Cell.NoteCell(60, 0);
            var plain = Render(s, Rate / 4);
            s.GetInstrument(0).voice = InstrumentVoice.Saw;
            Assert.AreEqual(ChannelKind.Pulse, s.VoiceKind(0, s.GetInstrument(0)));
            CollectionAssert.AreEqual(plain, Render(s, Rate / 4), "実機準拠では矩形波のまま");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void HasFreeVoices_OnlyInFreeMode()
        {
            var s = Blank();
            s.patterns[0].tracks[0].cells[0] = Cell.NoteCell(60, 0);
            Assert.IsFalse(s.HasFreeVoices());
            Assert.IsNull(SongFilesBase.HardwareExportBlock(s));
            s.GetInstrument(0).voice = InstrumentVoice.Saw;
            Assert.IsTrue(s.HasFreeVoices());
            Assert.IsNotNull(SongFilesBase.HardwareExportBlock(s), "自由モードの波形指定は NSF / FT に書き出せない");
            s.hardwareAccurate = true;
            Assert.IsFalse(s.HasFreeVoices());
            Object.DestroyImmediate(s);
        }

        [Test]
        public void PlayWave_FollowsVoiceUnlessDrawn()
        {
            var inst = new Instrument { voice = InstrumentVoice.Saw };
            CollectionAssert.AreEqual(Instrument.WavePreset(2), inst.PlayWave);
            inst.voice = InstrumentVoice.Track;
            CollectionAssert.AreEqual(Instrument.DefaultWave, inst.PlayWave);
            inst.wave = Instrument.WavePreset(1);
            inst.voice = InstrumentVoice.Saw;
            CollectionAssert.AreEqual(Instrument.WavePreset(1), inst.PlayWave, "描いた波形が優先");
        }

        [Test]
        public void Colors_PaletteRoundTripAndAutoByVoice()
        {
            for (int i = 0; i < InstrumentColors.PaletteNames.Length; i++)
                Assert.AreEqual(i, InstrumentColors.PaletteIndex(InstrumentColors.PaletteColor(i)));
            var s = Blank();
            var a = InstrumentColors.Of(s, 0, 0);
            s.GetInstrument(0).voice = InstrumentVoice.Saw;
            Assert.AreNotEqual(a, InstrumentColors.Of(s, 0, 0), "波形の種類で色が変わる");
            s.GetInstrument(0).color = InstrumentColors.PaletteColor(6);
            var red = InstrumentColors.Of(s, 0, 0);
            Assert.Greater(red.r, red.b);
            Object.DestroyImmediate(s);
        }

        [Test]
        public void Midi_ProgramChangeRoundTripsVoice()
        {
            var s = Blank();
            s.GetInstrument(0).voice = InstrumentVoice.Saw;
            s.patterns[0].tracks[0].cells[0] = Cell.NoteCell(60, 0);
            s.patterns[0].tracks[0].cells[4] = Cell.NoteCell(64, 0);
            var bytes = SongToMidi.Export(s);
            var back = MidiToSong.Import(bytes, new MidiImportOptions { dedupePatterns = false, voiceFromProgram = true }, "t", out _);
            bool found = false;
            foreach (var inst in back.instruments) if (inst.voice == InstrumentVoice.Saw) found = true;
            Assert.IsTrue(found, "ノコギリ波の楽器が取り込まれる");
            Object.DestroyImmediate(s);
            Object.DestroyImmediate(back);
        }
    }
}
