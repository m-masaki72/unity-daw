using NUnit.Framework;
using UniDAW.Composer;
using UniDAW.Editor;
using UnityEngine;

namespace UniDAW.Tests
{
    /// <summary>FamiTracker テキストの取り込み。</summary>
    public class FamiTrackerImportTests
    {
        const string Text = @"# FamiTracker text export 0.4.2

# Song information
TITLE           ""Test Tune""
AUTHOR          """"

# Global settings
EXPANSION       0

# Macros
MACRO       0   0   1   2   0 : 15 12 10 8
MACRO       2   0  -1  -1   0 : 2 -1
MACRO       4   3  -1  -1   0 : 1

# Instruments
INST2A03   2     0  -1   0  -1   3 ""Lead""

# Tracks

TRACK   8   3 150 ""Main""
COLUMNS : 2 1 1 1 1

ORDER 00 : 00 00 00 00 00
ORDER 01 : 00 01 00 00 00
ORDER 02 : 00 00 00 00 00

PATTERN 00
ROW 00 : C-4 02 F 400 H01 : ... .. . ... : A-2 .. . ... : 1-# .. 8 ... : ... .. . ...
ROW 01 : --- .. . ... ... : ... .. . ... : === .. . ... : ... .. . ... : ... .. . ...

PATTERN 01
ROW 02 : ... .. . ... ... : D#5 02 . A0F : ... .. . ... : ... .. . ... : ... .. . ...
";

        [Test]
        public void Export_RoundTripsThroughImport()
        {
            var song = Song.CreateDefault(16);
            Song back = null;
            try
            {
                song.title = "Round \"Trip\"";
                song.bpm = 150f;
                song.speed = 6;
                song.instruments[0].volume = Sequence.Parse("15 12 | 10 / 8 4");
                song.instruments[0].pitch = Sequence.Parse("1 -2");
                var a = song.patterns[0];
                a.tracks[0].cells[0] = Cell.NoteCell(60, 0, 8);
                a.tracks[0].cells[0].fx1 = new Fx(FxType.Vibrato, 0x34);
                a.tracks[0].cells[0].fx2 = new Fx(FxType.EqLow, 0x10);
                a.tracks[0].cells[4] = Cell.NoteCell(62);
                a.tracks[0].cells[8] = Cell.Blank;
                a.tracks[0].cells[8].note = Cell.Off;
                a.tracks[2].cells[0] = Cell.NoteCell(45, 2);
                a.tracks[3].cells[2] = Cell.NoteCell(5, 3, 10);
                a.tracks[1].cells[3] = Cell.Blank;
                a.tracks[1].cells[3].fx1 = new Fx(FxType.Speed, 0xC8);
                var b = new Pattern(8, "B");
                b.tracks[0].cells[0] = Cell.NoteCell(64, 1);
                song.patterns.Add(b);
                song.order = new System.Collections.Generic.List<int> { 0, 1, 0 };
                song.orderTranspose = new System.Collections.Generic.List<int> { 0, 0, 2 };

                var text = FamiTrackerExport.Export(song, out var report);
                StringAssert.Contains("COLUMNS : 4 4 4 4 3", text);
                Assert.AreEqual(2, report.skippedFx, "ミキサー系の Lxx は書けない（A を 2 回通る）");
                back = FamiTrackerImport.Import(text, "x", out _);

                Assert.AreEqual("Round \"Trip\"", back.title);
                Assert.AreEqual(150f, back.bpm, 0.01f);
                Assert.AreEqual(6, back.speed);
                CollectionAssert.AreEqual(new[] { 0, 1, 2 }, back.order, "トランスポーズしたフレームは別のパターンになる");
                Assert.AreEqual(8, back.patterns[1].length, "短いパターンは D00 で終わる");
                CollectionAssert.AreEqual(song.instruments[0].volume.values, back.instruments[0].volume.values);
                Assert.AreEqual(song.instruments[0].volume.loop, back.instruments[0].volume.loop);
                Assert.AreEqual(song.instruments[0].volume.release, back.instruments[0].volume.release, "リリース点が往復で一致");
                CollectionAssert.AreEqual(song.instruments[0].pitch.values, back.instruments[0].pitch.values, "ピッチの符号が往復で一致");

                var p0 = back.patterns[0];
                var c0 = p0.tracks[0].cells[0];
                Assert.AreEqual(60, c0.note);
                Assert.AreEqual(0, c0.instrument);
                Assert.AreEqual(8, c0.volume);
                Assert.IsTrue(c0.HasFx(FxType.Vibrato));
                Assert.AreEqual(45, p0.tracks[2].cells[0].note, "三角波のオクターブが往復で一致");
                Assert.AreEqual(5, p0.tracks[3].cells[2].note, "ノイズのピッチ");
                Assert.AreEqual(62, p0.tracks[0].cells[4].note);
                Assert.IsTrue(p0.tracks[0].cells[3].HasFx(FxType.Speed), "BPM の変化が戻る");
                Assert.AreEqual(Cell.Off, p0.tracks[0].cells[8].note, "リリース点のある楽器のノートオフ");
                Assert.AreEqual(64, back.patterns[2].tracks[0].cells[4].note, "トランスポーズを音名に焼き込む");
            }
            finally
            {
                Object.DestroyImmediate(song);
                if (back != null) Object.DestroyImmediate(back);
            }
        }

        [Test]
        public void Export_CancelsEffectsFamiTrackerWouldCarry()
        {
            var song = Song.CreateDefault(8);
            try
            {
                var t = song.patterns[0].tracks[0];
                t.cells[0] = Cell.NoteCell(60, 0, 6);
                t.cells[0].fx1 = new Fx(FxType.Arpeggio, 0x37);
                t.cells[2] = Cell.NoteCell(62);
                var text = FamiTrackerExport.Export(song, out _);
                StringAssert.Contains("ROW 02 : D-4 .. F 000", text, "UniDAW では発音で音量 15・アルペジオ無しに戻るので書き足す");
            }
            finally
            {
                Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void Import_ConvertsTrackOrderAndCells()
        {
            var song = FamiTrackerImport.Import(Text, "fallback", out var report);
            try
            {
                Assert.AreEqual("Test Tune", song.title);
                Assert.AreEqual(3, song.speed);
                Assert.AreEqual(300f, song.bpm, 0.01f, "tempo 150 / speed 3 → 1 拍 4 行で 300");
                Assert.AreEqual(2, song.patterns.Count, "同じ組の順序はパターンを使い回す");
                CollectionAssert.AreEqual(new[] { 0, 1, 0 }, song.order);
                Assert.AreEqual(8, song.patterns[0].length);

                var c = song.patterns[0].tracks[0].cells[0];
                Assert.AreEqual(60, c.note);
                Assert.AreEqual(0, c.instrument, "楽器番号 02 → Song の 0 番");
                Assert.AreEqual(15, c.volume);
                Assert.AreEqual(FxType.Vibrato, c.fx1.type);
                Assert.AreEqual(new Fx(FxType.SweepUp, 0x01), c.fx2, "FamiTracker の H01（スイープ上）→ I01");
                Assert.AreEqual(0, report.skippedFx, "スイープも通すので落とすものは無い");
                Assert.AreEqual(Cell.Off, song.patterns[0].tracks[0].cells[1].note);
                Assert.AreEqual(FxType.NoteCut, song.patterns[0].tracks[0].cells[1].fx1.type, "--- は即カット");
                Assert.AreEqual(33, song.patterns[0].tracks[2].cells[0].note, "三角波は 1 オクターブ下");
                Assert.AreEqual(Cell.Off, song.patterns[0].tracks[2].cells[1].note);
                Assert.AreEqual(1, song.patterns[0].tracks[3].cells[0].note, "ノイズは 16 進のピッチ");
                Assert.AreEqual(8, song.patterns[0].tracks[3].cells[0].volume);
                var d = song.patterns[1].tracks[1].cells[2];
                Assert.AreEqual(75, d.note);
                Assert.AreEqual(FxType.VolumeSlide, d.fx1.type);
                Assert.AreEqual(0x0F, d.fx1.param);

                Assert.AreEqual(1, song.instruments.Count);
                var inst = song.instruments[0];
                Assert.AreEqual("Lead", inst.name);
                CollectionAssert.AreEqual(new[] { 15, 12, 10, 8 }, inst.volume.values);
                Assert.AreEqual(1, inst.volume.loop);
                Assert.AreEqual(3, inst.volume.release, "FamiTracker のリリース点 2 は UniDAW の 3");
                CollectionAssert.AreEqual(new[] { -2, 1 }, inst.pitch.values, "ピッチは符号を反転");
                CollectionAssert.AreEqual(new[] { 1 }, inst.duty.values);
            }
            finally
            {
                Object.DestroyImmediate(song);
            }
        }

        const string Carry = @"MACRO 0 0 -1 -1 0 : 15 10
INST2A03 0 0 -1 -1 -1 -1 ""Say """"Hi""""""
TRACK 8 6 150 ""T""
COLUMNS : 1 1 1 1 1
ORDER 00 : 00 00 00 00 00
PATTERN 00
ROW 00 : C-4 00 9 401 : ... .. . ... : C-4 00 7 ... : ... .. . ... : ... .. . ...
ROW 01 : ... .. . F0C : ... .. . ... : ... .. . ... : ... .. . ... : ... .. . ...
ROW 02 : D-4 .. . ... : ... .. . ... : === .. . ... : ... .. . ... : ... .. . ...
ROW 03 : ... .. . ... : ... .. . ... : ... .. . ... : ... .. . ... : ... .. . D00
ROW 04 : E-4 .. . ... : ... .. . ... : ... .. . ... : ... .. . ... : ... .. . ...
";

        [Test]
        public void Import_CarriesChannelStateAndConvertsTempo()
        {
            var song = FamiTrackerImport.Import(Carry, "x", out _);
            try
            {
                Assert.AreEqual("Say \"Hi\"", song.instruments[0].name, "\"\" のエスケープを戻す");
                Assert.AreEqual(150f, song.bpm, 0.01f);
                var p = song.patterns[0];
                Assert.AreEqual(4, p.length, "D00 の行でフレームが終わる");
                Assert.AreEqual(new Fx(FxType.Speed, 75), p.tracks[0].cells[1].fx1, "F0C → speed 12 と同じ速さの BPM 75");
                var d = p.tracks[0].cells[2];
                Assert.AreEqual(62, d.note);
                Assert.AreEqual(9, d.volume, "音量を持ち越す");
                Assert.AreEqual(new Fx(FxType.Vibrato, 0x01), d.fx1, "ビブラートを持ち越す");
                Assert.AreEqual(15, p.tracks[2].cells[0].volume, "三角波の音量は 0 か最大");
                Assert.AreEqual(Cell.Empty, p.tracks[2].cells[2].note, "リリース点の無い楽器の === は鳴り続ける");
            }
            finally
            {
                Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void Decode_ReadsUtf8WithBom()
        {
            var bytes = System.Text.Encoding.UTF8.GetPreamble();
            var text = System.Text.Encoding.UTF8.GetBytes("TITLE \"曲\"");
            var all = new byte[bytes.Length + text.Length];
            bytes.CopyTo(all, 0);
            text.CopyTo(all, bytes.Length);
            Assert.AreEqual("TITLE \"曲\"", FamiTrackerImport.Decode(all));
            Assert.IsNotNull(FamiTrackerImport.Decode(new byte[] { 0x82, 0xA0, 0xFF }), "UTF-8 でなくても例外にしない");
        }

        [Test]
        public void Import_RejectsNonFamiTrackerText()
        {
            Assert.Throws<System.FormatException>(() => FamiTrackerImport.Import("hello", "x", out _));
        }
    }
}
