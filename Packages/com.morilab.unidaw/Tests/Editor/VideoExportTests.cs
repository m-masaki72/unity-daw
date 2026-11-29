using NUnit.Framework;
using UniDAW.Composer;
using UniDAW.Editor;

namespace UniDAW.Tests
{
    public class VideoExportTests
    {
        [Test]
        public void RenderOrders_CoversOnlyTheRange()
        {
            var s = DemoSongs.BuildFortressSong();
            Assert.Greater(s.order.Count, 2);
            const int sr = 8000;
            int full = OfflineRenderer.RenderSongStereo(s, sr).Length / 2;
            int head = OfflineRenderer.RenderOrdersStereo(s, sr, 0, 0).Length / 2;
            int rest = OfflineRenderer.RenderOrdersStereo(s, sr, 1, s.order.Count - 1).Length / 2;
            Assert.Less(head, full / 2);
            Assert.That(head + rest, Is.InRange(full - 2048, full + 2048), "2 つの範囲を足すと曲 1 周");
            Assert.AreEqual(full, OfflineRenderer.RenderOrdersStereo(s, sr, 0, -1).Length / 2, "-1 = 曲の終わりまで");
        }

        [Test]
        public void Options_RangeFromStartMarkerToSelectedEntry()
        {
            var st = new ComposerState { song = DemoSongs.BuildFortressSong() };
            st.startOrder = 3;
            st.orderIndex = 1;
            var o = VideoOptions.From(st, true, true, true);
            Assert.AreEqual(1, o.fromOrder, "逆順なら入れ替える");
            Assert.AreEqual(3, o.toOrder);
            Assert.IsTrue(o.vertical);
            st.orderIndex = 999;
            Assert.AreEqual(st.song.order.Count - 1, VideoOptions.From(st, false, false, true).toOrder);
            var all = VideoOptions.From(st, false, false, false);
            Assert.AreEqual(0, all.fromOrder);
            Assert.AreEqual(-1, all.toOrder, "範囲オフは曲全体");
        }

        [Test]
        public void Credit_UsesArtist()
        {
            var s = Song.CreateDefault(16);
            Assert.AreEqual("Made with UniDAW", VideoOptions.Credit(s));
            s.artist = " China ";
            Assert.AreEqual("♪ China  ·  Made with UniDAW", VideoOptions.Credit(s));
        }

        [Test]
        public void Layout_FitsVerticalAndAddsBands()
        {
            var v = VideoRecorder.Layout.Make(1600, 900, true, true);
            Assert.AreEqual(1080, v.width);
            Assert.AreEqual(1920, v.height);
            Assert.AreEqual(1080, v.winW, "横長の画面は幅いっぱい");
            Assert.AreEqual(0, v.winH % 2);
            Assert.GreaterOrEqual(v.band, VideoRecorder.Layout.VerticalMinBand);
            Assert.AreEqual(v.height, v.winY * 2 + v.winH, "上下の中央");

            var tall = VideoRecorder.Layout.Make(600, 2000, true, true);
            Assert.LessOrEqual(tall.winH, 1920 - 2 * VideoRecorder.Layout.VerticalMinBand, "縦長の画面でも帯を残す");
            Assert.GreaterOrEqual(tall.winX, 0);

            var plain = VideoRecorder.Layout.Make(1600, 900, false, false);
            Assert.IsTrue(plain.Direct);
            Assert.AreEqual(1600, plain.width);

            var banded = VideoRecorder.Layout.Make(2400, 1200, false, true);
            Assert.IsFalse(banded.Direct);
            Assert.LessOrEqual(System.Math.Max(banded.width, banded.height), VideoRecorder.MaxSide);
            Assert.AreEqual(banded.height, banded.winH + 2 * banded.band);
            Assert.AreEqual(0, banded.width % 2);
            Assert.AreEqual(0, banded.height % 2);
        }

        [Test]
        public void Artist_GoesToNsfAndFamiTracker()
        {
            var s = Song.CreateDefault(16);
            s.artist = "China";
            var nsf = NsfExport.Export(s, out _);
            Assert.AreEqual("China", System.Text.Encoding.ASCII.GetString(nsf, 0x2E, 5));
            var text = FamiTrackerExport.Export(s, out _);
            StringAssert.Contains("AUTHOR          \"China\"", text);
            var back = FamiTrackerImport.Import(text, "x", out _);
            Assert.AreEqual("China", back.artist);
        }
    }
}
