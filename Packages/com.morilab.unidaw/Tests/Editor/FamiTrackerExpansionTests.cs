using NUnit.Framework;
using UnityEngine;

namespace UniDAW.Tests
{
    /// <summary>FamiTracker テキストの DPCM・拡張音源（VRC6 / N163）の往復。</summary>
    public class FamiTrackerExpansionTests
    {
        [Test]
        public void Vrc6AndDpcm_RoundTrip()
        {
            var song = Song.CreateDefault(16);
            Song back = null;
            try
            {
                song.SetChips(ChipBase.Famicom, true, ChipExpansion.Vrc6, 4);
                Assert.AreEqual(8, song.Channels);
                song.instruments[0].duty = new Sequence { values = new[] { 5, 6 } };
                song.samples[1].rate = 12;
                var p = song.patterns[0];
                p.tracks[0].cells[0] = Cell.NoteCell(60, 0);
                p.tracks[4].cells[0] = Cell.NoteCell(1); // DPCM：サンプル 1
                p.tracks[4].cells[4] = Cell.NoteCell(0);
                p.tracks[5].cells[0] = Cell.NoteCell(64, 0, 9); // VRC6 P1
                p.tracks[7].cells[2] = Cell.NoteCell(36, 0); // Saw

                var text = FamiTrackerExport.Export(song, out var report);
                StringAssert.Contains("EXPANSION       1", text);
                StringAssert.Contains("COLUMNS : 4 4 4 4 3 4 4 4", text);
                StringAssert.Contains("INSTVRC6", text);
                StringAssert.IsMatch(@"MACROVRC6 +4 .*: 5 6", text, "VRC6 のデューティ 0-7 は MACROVRC6 に書く");
                StringAssert.Contains("KEYDPCM", text);
                StringAssert.Contains("DPCMDEF", text);
                Assert.AreEqual(song.samples.Count, report.samples);

                back = FamiTrackerImport.Import(text, "x", out var ir);
                Assert.AreEqual(0, ir.skippedChannels);
                Assert.AreEqual(ChipExpansion.Vrc6, back.expansion);
                Assert.IsTrue(back.dpcm);
                Assert.AreEqual(8, back.Channels);
                Assert.AreEqual(song.samples.Count, back.samples.Count);
                CollectionAssert.AreEqual(song.samples[1].data, back.samples[1].data);
                Assert.AreEqual(12, back.samples[1].rate);

                var q = back.patterns[0];
                Assert.AreEqual(60, q.tracks[0].cells[0].note);
                Assert.AreEqual(1, q.tracks[4].cells[0].note, "DPCM のサンプル番号が往復で一致");
                Assert.AreEqual(0, q.tracks[4].cells[4].note);
                Assert.AreEqual(64, q.tracks[5].cells[0].note);
                Assert.AreEqual(9, q.tracks[5].cells[0].volume);
                Assert.AreEqual(36, q.tracks[7].cells[2].note, "ノコギリ波はオクターブを変えない");
                var vrcInst = back.GetInstrument(q.tracks[5].cells[0].instrument);
                Assert.IsNotNull(vrcInst);
                CollectionAssert.AreEqual(new[] { 5, 6 }, vrcInst.duty.values);
                Assert.AreEqual(song.instruments.Count + 1, back.instruments.Count, "VRC6 用の複製が 1 つ増える（DPCM だけの楽器は作らない）");
            }
            finally
            {
                Object.DestroyImmediate(song);
                if (back != null) Object.DestroyImmediate(back);
            }
        }

        [Test]
        public void N163_RoundTripsWave()
        {
            var song = Song.CreateDefault(8);
            Song back = null;
            try
            {
                song.SetChips(ChipBase.Famicom, false, ChipExpansion.N163, 2);
                song.instruments[0].wave = Instrument.WavePreset(3);
                song.patterns[0].tracks[5].cells[0] = Cell.NoteCell(57, 0, 12);

                var text = FamiTrackerExport.Export(song, out _);
                StringAssert.Contains("EXPANSION       16", text);
                StringAssert.Contains("N163CHANNELS    2", text);
                StringAssert.Contains("COLUMNS : 4 4 4 4 3 4 4", text);
                StringAssert.Contains("N163WAVE", text);

                back = FamiTrackerImport.Import(text, "x", out _);
                Assert.AreEqual(ChipExpansion.N163, back.expansion);
                Assert.AreEqual(2, back.n163Channels);
                Assert.IsFalse(back.dpcm);
                var cell = back.patterns[0].tracks[5].cells[0];
                Assert.AreEqual(57, cell.note);
                Assert.AreEqual(12, cell.volume);
                CollectionAssert.AreEqual(Instrument.WavePreset(3), back.GetInstrument(cell.instrument).wave);
            }
            finally
            {
                Object.DestroyImmediate(song);
                if (back != null) Object.DestroyImmediate(back);
            }
        }

        [Test]
        public void Import_SkipsUnsupportedExpansionColumns()
        {
            // VRC6 と S5B の両方：VRC6 だけ読み、S5B の 3 列は落とす
            var song = Song.CreateDefault(8);
            Song back = null;
            try
            {
                song.SetChips(ChipBase.Famicom, false, ChipExpansion.Vrc6, 4);
                var text = FamiTrackerExport.Export(song, out _)
                    .Replace("EXPANSION       1", "EXPANSION       33")
                    .Replace("COLUMNS : 4 4 4 4 3 4 4 4", "COLUMNS : 4 4 4 4 3 4 4 4 1 1 1");
                back = FamiTrackerImport.Import(text, "x", out var report);
                Assert.AreEqual(ChipExpansion.Vrc6, back.expansion);
                Assert.AreEqual(3, report.skippedChannels);
            }
            finally
            {
                Object.DestroyImmediate(song);
                if (back != null) Object.DestroyImmediate(back);
            }
        }
    }
}
