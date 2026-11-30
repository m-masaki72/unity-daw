using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UniDAW.Composer;
using Object = UnityEngine.Object;

namespace UniDAW.Tests
{
    /// <summary>楽器は「場所の変化点」で決まる（ノートは場所に従う・この音だけ・ノイズはノートが持つ）。</summary>
    public class InstrumentPlaceTests
    {
        const int Rate = 48000;
        const int Pulse = 0, Noise = 3;

        static Song Blank()
        {
            var s = Song.CreateDefault(16);
            s.bpm = 150;
            foreach (var p in s.patterns)
                for (int c = 0; c < p.tracks.Length; c++)
                    for (int r = 0; r < p.tracks[c].cells.Length; r++) p.tracks[c].cells[r] = Cell.Blank;
            return s; // 楽器 0 Lead / 1 Soft / 2 Bass は音が違う
        }

        static void Note(Song s, int pat, int ch, int row, int note, int inst = -1, bool once = false)
        {
            var c = Cell.NoteCell(note, inst);
            c.instrumentOnce = once;
            s.patterns[pat].tracks[ch].cells[row] = c;
        }

        static float[] Render(Song s, int row, int frames)
        {
            var e = new ChipEngine(Rate) { Song = s, EmitNoteEvents = false };
            e.Play(0, row);
            var buf = new float[frames * 2];
            e.Render(buf, 0, frames, 2);
            return buf;
        }

        // ---- 位置の関数 ------------------------------------------------------------------

        [Test]
        public void SoundingAt_FollowsPlaceAndOnce()
        {
            var s = Blank();
            var t = s.patterns[0].tracks[Pulse];
            Note(s, 0, Pulse, 0, 60, 1);
            Note(s, 0, Pulse, 4, 62);
            Note(s, 0, Pulse, 6, 64, 2, once: true);
            Note(s, 0, Pulse, 8, 65);
            t.cells[10] = Cell.Blank;
            t.cells[10].instrument = 0; // 楽器だけのセル（次のノートから）
            Note(s, 0, Pulse, 12, 67);

            Assert.AreEqual(1, InstrumentPlace.SoundingAt(t, 4));
            Assert.AreEqual(2, InstrumentPlace.SoundingAt(t, 6), "この音だけ");
            Assert.AreEqual(1, InstrumentPlace.SoundingAt(t, 8), "この音だけの次は場所の楽器に戻る");
            Assert.AreEqual(0, InstrumentPlace.SoundingAt(t, 12));
            Object.DestroyImmediate(s);
        }

        // ---- エンジンと表示の一致 ----------------------------------------------------------

        [Test]
        public void Engine_PlayFromMiddle_UsesPlaceInstrument()
        {
            var a = Blank();
            a.patterns[0].tracks[Pulse].cells[0].instrument = 1;
            Note(a, 0, Pulse, 8, 60);

            var b = Blank(); // 同じ楽器をノートの行に直接置いた曲
            Note(b, 0, Pulse, 8, 60, 1);

            var c = Blank(); // 場所の楽器が違う曲
            c.patterns[0].tracks[Pulse].cells[0].instrument = 0;
            Note(c, 0, Pulse, 8, 60);

            CollectionAssert.AreEqual(Render(b, 8, Rate / 4), Render(a, 8, Rate / 4), "途中から再生しても場所の楽器で鳴る");
            CollectionAssert.AreNotEqual(Render(c, 8, Rate / 4), Render(a, 8, Rate / 4));
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
            Object.DestroyImmediate(c);
        }

        [Test]
        public void Engine_ChangeDuringNote_AppliesFromNextNote()
        {
            var a = Blank();
            Note(a, 0, Pulse, 0, 60, 0);
            a.patterns[0].tracks[Pulse].cells[2].instrument = 1; // 音の途中の変化点
            Note(a, 0, Pulse, 4, 64);

            var b = Blank();
            Note(b, 0, Pulse, 0, 60, 0);
            Note(b, 0, Pulse, 4, 64, 1);

            CollectionAssert.AreEqual(Render(b, 0, Rate / 2), Render(a, 0, Rate / 2));
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
        }

        [Test]
        public void Engine_OnceNote_ReturnsToPlaceAfter()
        {
            var a = Blank();
            Note(a, 0, Pulse, 0, 60, 0);
            Note(a, 0, Pulse, 4, 62, 1, once: true);
            Note(a, 0, Pulse, 8, 64);

            var b = Blank();
            Note(b, 0, Pulse, 0, 60, 0);
            Note(b, 0, Pulse, 4, 62, 1);
            Note(b, 0, Pulse, 8, 64, 0);

            CollectionAssert.AreEqual(Render(b, 0, Rate), Render(a, 0, Rate));
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
        }

        // ---- 整える処理は音を変えない ----------------------------------------------------------

        [Test]
        public void ConvertAndTidy_AreIdempotent_AndKeepTheSound()
        {
            var s = DemoSongs.BuildPixelParade();
            var before = OfflineRenderer.RenderSong(s, 22050, 8);
            InstrumentPlace.ConvertCarried(s);
            InstrumentPlace.Tidy(s);
            CollectionAssert.AreEqual(before, OfflineRenderer.RenderSong(s, 22050, 8));
            Object.DestroyImmediate(s);
        }

        [Test]
        public void ConvertCarried_DuplicatesPatternPlayedWithDifferentInstruments()
        {
            var s = Blank();
            // パターン 0 は楽器なし。前のパターンが 1 と 2 を持ち越す
            s.patterns[0].tracks[Pulse].cells[0].note = 60;
            for (int i = 1; i <= 2; i++)
            {
                var p = new Pattern(16, "P" + i, s.Channels);
                for (int c = 0; c < p.tracks.Length; c++)
                    for (int r = 0; r < p.tracks[c].cells.Length; r++) p.tracks[c].cells[r] = Cell.Blank;
                p.tracks[Pulse].cells[0] = Cell.NoteCell(48, i);
                s.patterns.Add(p);
            }
            s.order.Clear();
            s.orderTranspose.Clear();
            foreach (int pi in new[] { 1, 0, 2, 0 })
            {
                s.order.Add(pi);
                s.orderTranspose.Add(0);
            }

            InstrumentPlace.ConvertCarried(s);

            var p1 = s.patterns[s.order[1]];
            var p3 = s.patterns[s.order[3]];
            Assert.AreNotSame(p1, p3, "持ち越す楽器が違うのでパターンを複製する");
            Assert.AreEqual(1, InstrumentPlace.SoundingAt(p1, Pulse, 0));
            Assert.AreEqual(2, InstrumentPlace.SoundingAt(p3, Pulse, 0));
            Object.DestroyImmediate(s);
        }

        // ---- 入力 ------------------------------------------------------------------

        [Test]
        public void RollWrite_KeepsChangePoint_AndNoteFollowsPlace()
        {
            var s = Blank();
            var p = s.patterns[0];
            Note(s, 0, Pulse, 0, 60, 1);
            // ノートを 4 行目へ動かす（ノートには別の楽器が付いていても場所に従う）
            RollNotes.Write(p, Pulse, new[] { new RollNote(4, 2, 62, Cell.NoteCell(62, 2)) }, ChannelKind.Pulse);

            Assert.IsFalse(p.tracks[Pulse].cells[0].HasNote);
            Assert.AreEqual(1, p.tracks[Pulse].cells[0].instrument, "ノートを消しても変化点は残る");
            Assert.AreEqual(-1, p.tracks[Pulse].cells[4].instrument);
            Assert.AreEqual(1, InstrumentPlace.SoundingAt(p, Pulse, 4));
            Object.DestroyImmediate(s);
        }

        [Test]
        public void RollWrite_NoiseNotesCarryTheirInstrument()
        {
            var s = Blank();
            var p = s.patterns[0];
            Note(s, 0, Noise, 0, 5, Song.InstKick);
            RollNotes.Write(p, Noise, new[] { new RollNote(4, 1, 5, Cell.NoteCell(5, Song.InstKick)) }, ChannelKind.Noise);

            Assert.IsTrue(p.tracks[Noise].cells[0].IsBlank, "ノイズは楽器ごと動く");
            Assert.AreEqual(Song.InstKick, p.tracks[Noise].cells[4].instrument);
            Object.DestroyImmediate(s);
        }

        [Test]
        public void ClearNote_KeepsPlace_ExceptNoiseAndOnce()
        {
            var c = Cell.NoteCell(60, 3);
            InstrumentPlace.ClearNote(ref c, ChannelKind.Pulse);
            Assert.IsFalse(c.HasNote);
            Assert.AreEqual(3, c.instrument);

            c = Cell.NoteCell(60, 3);
            c.instrumentOnce = true;
            InstrumentPlace.ClearNote(ref c, ChannelKind.Pulse);
            Assert.IsTrue(c.IsBlank, "この音だけの楽器はノートと一緒に消える");

            c = Cell.NoteCell(5, 3);
            InstrumentPlace.ClearNote(ref c, ChannelKind.Noise);
            Assert.IsTrue(c.IsBlank);
        }

        [Test]
        public void FillHeads_KeepsThePreviousInstrumentWhenTheHeadIsRemoved()
        {
            var s = Blank();
            var p = s.patterns[0];
            Note(s, 0, Pulse, 0, 60, 1);
            Note(s, 0, Pulse, 4, 62);
            var heads = InstrumentPlace.SnapshotHeads(s);
            p.tracks[Pulse].cells[0] = Cell.Blank; // 変化点ごと消す
            InstrumentPlace.FillHeads(s, heads, _ => 0);
            Assert.AreEqual(1, InstrumentPlace.SoundingAt(p, Pulse, 4), "消す前の楽器で先頭を補う");
            Object.DestroyImmediate(s);
        }

        // ---- 取り込み・書き出し ---------------------------------------------------------------

        [Test]
        public void FamiTracker_RoundTrip_KeepsSoundingInstruments()
        {
            var s = Blank();
            Note(s, 0, Pulse, 0, 60, 1);
            Note(s, 0, Pulse, 4, 62, 2, once: true);
            Note(s, 0, Pulse, 8, 64);
            var expect = Sounding(s);

            string text = FamiTrackerExport.Export(s, out _);
            var back = FamiTrackerImport.Import(text, "rt", out _);
            Assert.AreEqual(expect, Sounding(back));
            Object.DestroyImmediate(s);
            Object.DestroyImmediate(back);
        }

        static string Sounding(Song s)
        {
            var names = new List<string>();
            foreach (int pi in s.order)
            {
                var p = s.patterns[pi];
                for (int r = 0; r < p.length; r++)
                    if (p.tracks[Pulse].cells[p.CellIndex(Pulse, r)].HasNote)
                        names.Add(s.GetInstrument(InstrumentPlace.SoundingAt(p, Pulse, p.CellIndex(Pulse, r)))?.name ?? "-");
            }
            return string.Join(",", names);
        }
    }
}
