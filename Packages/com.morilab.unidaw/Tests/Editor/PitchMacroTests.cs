using NUnit.Framework;

namespace UniDAW.Tests
{
    public class PitchMacroTests
    {
        const int Rate = 48000;

        /// <summary>三角波で note を 1 秒鳴らした後の音程（約 60 tick 進む）。</summary>
        static float Run(string pitch, int note = 48)
        {
            var s = Song.CreateDefault(16);
            s.instruments[0].pitch = Sequence.Parse(pitch);
            var e = new ChipEngine(Rate) { Song = s, EmitNoteEvents = false };
            e.NoteOn(2, note, 15, 0);
            var buf = new float[Rate * 2];
            e.Render(buf, 0, Rate, 2);
            return e.GetChannelPitch(2);
        }

        [Test]
        public void Pitch_WithoutLoop_StopsAtEnd()
        {
            // -2 半音から 0 へ戻るすくい上げ。終わった後も最後の +8 を足し続けてはいけない
            Assert.AreEqual(48f, Run("-32 8 8 8 8"), 1e-4);
            Assert.AreEqual(47f, Run("-16"), 1e-4, "1 値でも 1 回だけ");
        }

        [Test]
        public void Pitch_WithLoop_KeepsAccumulating()
        {
            Assert.Greater(Run("| 1"), 50f, "ループする値は足し続ける");
            Assert.AreEqual(48f, Run("| 1 -1"), 0.07f, "往復ループはビブラート");
        }
    }
}
