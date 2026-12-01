using NUnit.Framework;
using UniDAW.Composer;
using UniDAW.Editor;
using UnityEngine;
using static UniDAW.Tests.TestUtil;

namespace UniDAW.Tests
{
    /// <summary>UI 刷新の下準備：パネルの自動折りたたみと、順序表・Claude 候補のキー操作。</summary>
    public class LayoutTests
    {
        static readonly PanelVisibility All = new PanelVisibility(true, true, true, true);

        static PanelVisibility Fit(float w, float h, PatternViewKind view = PatternViewKind.Tracker) =>
            PanelLayout.Fit(w, h, All, 150, 270, 80, 230, view);

        [Test]
        public void Fit_WideWindow_KeepsEverything()
        {
            Assert.AreEqual(All.ToString(), Fit(1400, 900).ToString());
        }

        [Test]
        public void Fit_Narrow_CollapsesRightThenLeft()
        {
            Assert.AreEqual("L1 R0 B1 Z1", Fit(900, 900).ToString(), "トラッカー 700 + 左 150 は入る");
            Assert.AreEqual("L0 R0 B1 Z1", Fit(800, 900).ToString());
            Assert.AreEqual("L1 R1 B1 Z1", Fit(800, 900, PatternViewKind.PianoRoll).ToString(), "ピアノロールは 360 で足りる");
        }

        [Test]
        public void Fit_Short_CollapsesBandThenLower()
        {
            Assert.AreEqual("L1 R1 B0 Z1", Fit(1400, 420).ToString());
            Assert.AreEqual("L1 R1 B0 Z0", Fit(1400, 300).ToString());
        }

        [Test]
        public void Fit_BeforeLayout_ReturnsWanted()
        {
            Assert.AreEqual(All.ToString(), Fit(float.NaN, float.NaN).ToString());
            Assert.AreEqual(All.ToString(), Fit(0, 0).ToString());
            Assert.AreEqual("L1 R1 B1 Z1", PanelLayout.Fit(1400, 900, All, float.NaN, 270, 80, 230, PatternViewKind.Tracker).ToString());
        }

        [Test]
        public void OrderKeys_WorkInEveryView()
        {
            foreach (PatternViewKind view in System.Enum.GetValues(typeof(PatternViewKind)))
            {
                WithWindow((w, song) =>
                {
                    w.State.view = view;
                    int n = song.order.Count;
                    Assert.IsTrue(w.HandleKey(KeyCode.Insert, false, false, true), view + ": Alt+Ins");
                    Assert.AreEqual(n + 1, song.order.Count);
                    Assert.AreEqual(1, w.State.orderIndex, "追加したエントリを選択");

                    Assert.IsTrue(w.HandleKey(KeyCode.UpArrow, true, false, true), view + ": Ctrl+Alt+↑");
                    Assert.AreEqual(1, song.TransposeAtOrder(1));
                    Assert.IsTrue(w.HandleKey(KeyCode.DownArrow, true, true, true));
                    Assert.AreEqual(-11, song.TransposeAtOrder(1), "Shift で 1 オクターブ");

                    Assert.IsTrue(w.HandleKey(KeyCode.PageUp, false, false, true), view + ": Alt+PgUp");
                    Assert.AreEqual(0, w.State.orderIndex);
                    Assert.AreEqual(-11, song.TransposeAtOrder(0), "移調も一緒に動く");

                    int octave = w.State.octave;
                    Assert.IsTrue(w.HandleKey(KeyCode.RightBracket, false, false, true), view + ": Alt+]");
                    Assert.AreEqual(octave, w.State.octave, "Alt+] はオクターブを変えない");

                    Assert.IsTrue(w.HandleKey(KeyCode.Delete, false, false, true), view + ": Alt+Del");
                    Assert.AreEqual(n, song.order.Count);
                });
            }
        }

        [Test]
        public void ZoneKeys_ToggleSidePanels_SizesAreClamped()
        {
            WithWindow((w, song) =>
            {
                Assert.IsTrue(w.HandleKey(KeyCode.L, true, false, true));
                Assert.IsFalse(w.State.leftOpen, "Ctrl+Alt+L で左ゾーン");
                Assert.IsTrue(w.HandleKey(KeyCode.R, true, false, true));
                Assert.IsFalse(w.State.rightOpen, "Ctrl+Alt+R で右ゾーン");
                Assert.IsTrue(w.HandleKey(KeyCode.L, true, false, true));
                Assert.IsTrue(w.State.leftOpen);

                w.Session.SetPanelSize(PanelEdge.Left, 10);
                Assert.AreEqual(ComposerState.MinSideWidth, w.State.leftWidth);
                w.Session.SetPanelSize(PanelEdge.Lower, 300);
                Assert.AreEqual(300, w.State.lowerHeight);
            });
        }

        [Test]
        public void ArrangeBand_TogglesAndResizes()
        {
            WithWindow((w, song) =>
            {
                Assert.IsTrue(w.State.bandOpen);
                Assert.IsTrue(w.HandleKey(KeyCode.A, true, false, true));
                Assert.IsFalse(w.State.bandOpen, "Ctrl+Alt+A でアレンジ帯");
                w.Session.SetPanelSize(PanelEdge.Band, 1000);
                Assert.AreEqual(ComposerState.MaxBandHeight, w.State.bandHeight);
            });
        }

        [Test]
        public void PatternList_InsertPatternAtSlot()
        {
            WithWindow((w, song) =>
            {
                int n = song.order.Count, last = song.patterns.Count - 1;
                w.Composer.Order.InsertPattern(0, last);
                Assert.AreEqual(n + 1, song.order.Count);
                Assert.AreEqual(last, song.order[0], "先頭に並ぶ");
                Assert.AreEqual(0, w.State.orderIndex, "並べたエントリを選択");
                Assert.AreEqual(last, w.State.patternIndex);
                w.Composer.Order.InsertPattern(999, 0);
                Assert.AreEqual(0, song.order[song.order.Count - 1], "範囲外は末尾");
                w.Composer.Order.InsertPattern(0, 999);
                Assert.AreEqual(n + 2, song.order.Count, "存在しないパターンは無視");
            });
        }

        [Test]
        public void Tabs_ClampOutOfRange()
        {
            WithWindow((w, song) =>
            {
                w.Session.ShowRightTab(RightTab.Inspector);
                Assert.AreEqual(RightTab.Inspector, w.State.rightTab);
                w.State.lowerTab = (LowerTab)7;
                w.State.rightTab = (RightTab)7;
                w.State.Clamp();
                Assert.AreEqual(LowerTab.Mixer, w.State.lowerTab);
                Assert.AreEqual(RightTab.Inspector, w.State.rightTab);
            });
        }

        [Test]
        public void KeyHelp_F1TogglesAndEscClosesWithoutStopping()
        {
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                Assert.IsTrue(w.HandleKey(KeyCode.F1, false, false), "Song が無くても F1 は効く");
                Assert.IsTrue(w.State.keyHelpOpen);
                Assert.IsTrue(w.HandleKey(KeyCode.Escape, false, false));
                Assert.IsFalse(w.State.keyHelpOpen, "Esc で閉じる");
                Assert.IsFalse(w.HandleKey(KeyCode.Escape, false, false), "閉じた後の Esc は Song が無ければ何もしない");
            }
            finally
            {
                Object.DestroyImmediate(w);
            }
        }

        [Test]
        public void StatusHint_FollowsCursorAndView()
        {
            var st = new ComposerState();
            StringAssert.Contains("New / Open", StatusBar.Hint(st, null), "Song なし");
            WithWindow((w, song) =>
            {
                w.State.view = PatternViewKind.Tracker;
                w.State.cursorCol = 0;
                StringAssert.Contains("ノート入力", StatusBar.Hint(w.State, null));
                w.State.cursorCol = 2;
                StringAssert.Contains("音量", StatusBar.Hint(w.State, null));
                StringAssert.StartsWith("FXHELP", StatusBar.Hint(w.State, "FXHELP"), "エフェクトの説明を優先");
                w.State.view = PatternViewKind.PianoRoll;
                StringAssert.Contains("ダブルクリック", StatusBar.Hint(w.State, null));
            });
        }

        [Test]
        public void StatusBusyLabel_AnimatesDotsAndCountsSeconds()
        {
            StringAssert.EndsWith(".   0s", StatusBar.BusyLabel(0));
            StringAssert.EndsWith("..  0s", StatusBar.BusyLabel(0.5));
            StringAssert.EndsWith("... 12s", StatusBar.BusyLabel(12.9));
            Assert.AreEqual(StatusBar.BusyLabel(1).Length, StatusBar.BusyLabel(1.4).Length, "点の数で幅が変わらない");
        }

        [Test]
        public void PlainKeys_StillEditCells()
        {
            WithWindow((w, song) =>
            {
                int n = song.order.Count, octave = w.State.octave;
                Assert.IsTrue(w.HandleKey(KeyCode.RightBracket, false, false));
                Assert.AreEqual(octave + 1, w.State.octave, "修飾キーなしの ] はオクターブ");
                Assert.IsTrue(w.HandleKey(KeyCode.Delete, false, false));
                Assert.AreEqual(n, song.order.Count, "修飾キーなしの Del は順序表に触らない");
            });
        }
    }
}
