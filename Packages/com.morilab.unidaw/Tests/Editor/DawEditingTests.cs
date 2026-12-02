using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UniDAW.Composer;
using UniDAW.Editor;
using UnityEngine;
using static UniDAW.Tests.TestUtil;

namespace UniDAW.Tests
{
    /// <summary>DAW 準拠の操作：ピアノロールのノート編集（RollNotes / RollEditor）とトランスポートのキー。</summary>
    public class DawEditingTests
    {
        static Pattern MakePattern(params (int row, int note)[] cells)
        {
            var p = new Pattern(16, "T");
            foreach (var (row, note) in cells) p.tracks[0].cells[row] = Cell.NoteCell(note, 1);
            return p;
        }

        static string Dump(IEnumerable<RollNote> notes) => string.Join(" ", notes.Select(n => n.ToString()));

        // ---- RollNotes（純粋な変換） ---------------------------------------------------

        [Test]
        public void Extract_NoteRunsToNextNoteOffOrTrackEnd()
        {
            var p = MakePattern((0, 60), (4, 62));
            p.tracks[0].cells[6] = Cell.NoteCell(Cell.Off);
            p.tracks[0].cells[10] = Cell.NoteCell(64);
            Assert.AreEqual("60@0+4 62@4+2 64@10+6", Dump(RollNotes.Extract(p, 0)));
        }

        [Test]
        public void Write_PlacesOffAtEnd_KeepsFxOnlyCells()
        {
            var p = MakePattern();
            var fxOnly = Cell.Blank;
            fxOnly.fx1 = new Fx(FxType.Vibrato, 0x44);
            p.tracks[0].cells[3] = fxOnly;
            RollNotes.Write(p, 0, new[]
            {
                new RollNote(0, 2, 60, Cell.NoteCell(60, 1)),
                new RollNote(2, 1, 62, Cell.NoteCell(62, 1)),
                new RollNote(8, 20, 64, Cell.NoteCell(64, 1)),
            });
            var c = p.tracks[0].cells;
            Assert.AreEqual(60, c[0].note);
            Assert.AreEqual(62, c[2].note, "すぐ次のノートが始まるならオフは置かない");
            Assert.IsTrue(c[3].IsOff, "ノートの終わりにオフ");
            Assert.AreEqual(FxType.Vibrato, c[3].fx1.type, "エフェクトだけのセルは残る");
            Assert.AreEqual(64, c[8].note);
            Assert.AreEqual("60@0+2 62@2+1 64@8+8", Dump(RollNotes.Extract(p, 0)), "長さはトラック終端で切る");
        }

        [Test]
        public void Move_ClampsGroupAndOverwritesTarget()
        {
            var notes = RollNotes.Extract(MakePattern((0, 60), (4, 62), (8, 64)), 0);
            var moved = RollNotes.Move(notes, new[] { 0, 4 }, 4, 1, false, 16, 0, 127, out var sel);
            Assert.AreEqual("61@4+4 63@8+4", Dump(moved), "行 8 の既存ノートは動かした側が上書き（長さは保つ）");
            CollectionAssert.AreEquivalent(new[] { 4, 8 }, sel);

            var clamped = RollNotes.Move(notes, new[] { 8 }, 100, 0, false, 16, 0, 127, out _);
            Assert.AreEqual("60@0+4 62@4+4 64@15+1", Dump(clamped), "群ごと範囲内に収める（他ノートの長さは保つ）");
        }

        [Test]
        public void Move_CopyKeepsOriginal()
        {
            var notes = RollNotes.Extract(MakePattern((0, 60)), 0);
            var r = RollNotes.Move(notes, new[] { 0 }, 8, 0, true, 16, 0, 127, out var sel);
            Assert.AreEqual("60@0+8 60@8+8", Dump(r));
            CollectionAssert.AreEquivalent(new[] { 8 }, sel, "複製した側が選択される");
        }

        [Test]
        public void Resize_And_Duplicate()
        {
            var notes = RollNotes.Extract(MakePattern((0, 60), (4, 62)), 0);
            Assert.AreEqual("60@0+4 62@4+12", Dump(notes));
            Assert.AreEqual("60@0+2 62@4+12", Dump(RollNotes.Resize(notes, new[] { 0 }, -2, 16)));
            Assert.AreEqual("60@0+1 62@4+12", Dump(RollNotes.Resize(notes, new[] { 0 }, -9, 16)), "最短 1 行");

            var shortNotes = RollNotes.Resize(notes, new[] { 4 }, -10, 16); // 62@4+2
            var dup = RollNotes.Duplicate(shortNotes, new[] { 0, 4 }, 16, out var copies);
            Assert.AreEqual("60@0+4 62@4+2 60@6+4 62@10+2", Dump(dup), "範囲（0〜6）のすぐ後ろへ");
            CollectionAssert.AreEquivalent(new[] { 6, 10 }, copies);
        }

        // ---- ウィンドウ経由（マウス・キーと同じ入口） --------------------------------------

        [Test]
        public void StepClick_ExpansionChannels_UseKindDefaultNote()
        {
            WithWindow((w, song) =>
            {
                w.Session.SetExpansion(ChipExpansion.Vrc6, 4);
                for (int ch = Song.BaseChannels; ch < song.Channels; ch++)
                {
                    w.Composer.Cells.StepClick(ch, 0, true);
                    Assert.IsTrue(song.patterns[0].tracks[ch].cells[0].HasNote, "ch " + ch);
                }
                Assert.AreEqual(60, song.patterns[0].tracks[song.Channels - 1].cells[0].note, "ノコギリ波");
            });
        }

        [Test]
        public void Roll_NewNoteLength_RemembersLastResize()
        {
            WithWindow((w, song) =>
            {
                w.SetCursor(0, 0, 0);
                Assert.AreEqual(Mathf.Max(1, w.State.editStep), w.Roll.NewNoteLength, "まだ無ければ編集ステップ");
                w.Roll.Create(0, 60, 2);
                w.Roll.ResizeSelected(3);
                Assert.AreEqual(5, w.Roll.NewNoteLength);
            });
        }

        [Test]
        public void Roll_CreateOverwritesNoteOnTheSameRow()
        {
            WithWindow((w, song) =>
            {
                var t = song.patterns[0].tracks[0];
                for (int r = 0; r < t.cells.Length; r++) t.cells[r] = Cell.Blank;
                w.SetCursor(0, 0, 0);
                w.Roll.Create(0, 60, 8);
                w.Roll.Create(0, 64, 2);
                Assert.AreEqual(64, t.cells[0].note, "同じ行は上書き");
                Assert.AreEqual(1, w.Roll.Notes().Count);
                w.Roll.Create(4, 60, 8);
                w.Roll.Create(6, 67, 2);
                var notes = w.Roll.Notes();
                Assert.AreEqual(3, notes.Count);
                Assert.AreEqual(2, notes.Find(n => n.start == 4).length, "途中から描き直すと前の音はそこで切れる");
            });
        }

        [Test]
        public void Selection_CopyPasteDeleteTranspose_ActOnRectangle()
        {
            WithWindow((w, song) =>
            {
                var cmd = new CellCommands(w.Session);
                var p = song.patterns[0];
                for (int c = 0; c < 2; c++)
                    for (int r = 0; r < 4; r++) p.tracks[c].cells[r].note = 60 + r;
                w.SetCursor(0, 0, 0);
                w.Session.SetCursor(1, 1, 0, true);
                Assert.IsTrue(w.State.InSelection(1, 1) && !w.State.InSelection(2, 0));
                cmd.Copy();
                Assert.AreEqual(2, CellCommands.Clipboard.Length);
                Assert.AreEqual(2, CellCommands.Clipboard[0].Length);

                w.SetCursor(8, 1, 0);
                Assert.IsFalse(w.State.HasSelection, "Shift 無しで動かすと選択が外れる");
                cmd.Paste();
                Assert.AreEqual(60, p.tracks[1].cells[8].note);
                Assert.AreEqual(61, p.tracks[2].cells[9].note);

                w.SetCursor(2, 0, 0);
                w.Session.SetCursor(3, 1, 0, true);
                cmd.Transpose(1);
                Assert.AreEqual(63, p.tracks[0].cells[2].note);
                Assert.AreEqual(64, p.tracks[1].cells[3].note);
                Assert.AreEqual(60, p.tracks[0].cells[0].note, "範囲外は変えない");

                cmd.Delete(0);
                Assert.IsFalse(p.tracks[0].cells[2].HasNote);
                Assert.IsFalse(p.tracks[1].cells[3].HasNote);
                Assert.IsTrue(p.tracks[0].cells[1].HasNote);
            });
        }

        [Test]
        public void TrackerTyping_FxTypeAndHexDigits()
        {
            WithWindow((w, song) =>
            {
                var cmd = new CellCommands(w.Session);
                var cells = song.patterns[0].tracks[0].cells;
                w.SetCursor(0, 0, 3);
                cmd.SetFxType(3, FxType.Arpeggio);
                Assert.AreEqual(FxType.Arpeggio, cells[0].fx1.type);
                Assert.AreEqual(4, w.State.cursorCol, "パラメータ列へ移る");
                cmd.TypeHex(4, 3);
                cmd.TypeHex(4, 7);
                Assert.AreEqual(0x37, cells[0].fx1.param);
                cmd.TypeHex(6, 5);
                Assert.IsTrue(cells[0].fx2.IsEmpty, "種別の無い Fx2 へは書かない");
                cmd.TypeHex(1, 1);
                cmd.TypeHex(1, 2);
                Assert.AreEqual(0x12, cells[0].instrument);
                cmd.TypeHex(2, 9);
                Assert.AreEqual(9, cells[0].volume);
                Assert.Greater(w.State.cursorRow, 0, "音量の入力後は次の行へ");
            });
        }

        [Test]
        public void Order_ShiftSelectedPattern_ClampsToExistingPatterns()
        {
            WithWindow((w, song) =>
            {
                song.patterns.Add(new Pattern(16, "B", song.patterns[0].tracks.Length));
                var order = w.Composer.Order;
                w.State.orderIndex = 0;
                order.ShiftSelectedPattern(1);
                Assert.AreEqual(1, song.order[0]);
                Assert.AreEqual(1, w.State.patternIndex, "表示も付いて行く");
                order.ShiftSelectedPattern(5);
                Assert.AreEqual(1, song.order[0], "最後のパターンで止まる");
                order.ShiftSelectedPattern(-3);
                Assert.AreEqual(0, song.order[0]);
            });
        }

        [Test]
        public void Roll_SelectRectAndNeighbor()
        {
            WithWindow((w, song) =>
            {
                w.SetCursor(0, 0, 0);
                w.Roll.Create(0, 60, 2);
                w.Roll.Create(4, 64, 2);
                w.Roll.Create(8, 67, 2);
                w.Roll.SelectRect(5, 1, 65, 59, false);
                CollectionAssert.AreEquivalent(new[] { 0, 4 }, w.Roll.Selection, "行 1 に掛かる 0 開始のノートも入る（逆向きの指定でも）");
                w.Roll.SelectRect(8, 8, 67, 67, true);
                Assert.AreEqual(3, w.Roll.Selection.Count);
                w.Roll.SelectRect(0, 15, 70, 80, false);
                Assert.AreEqual(0, w.Roll.Selection.Count);

                w.Roll.SelectNeighbor(1, false);
                CollectionAssert.AreEquivalent(new[] { 0 }, w.Roll.Selection, "未選択なら先頭");
                w.Roll.SelectNeighbor(1, true);
                CollectionAssert.AreEquivalent(new[] { 0, 4 }, w.Roll.Selection);
                w.Roll.SelectNeighbor(1, false);
                CollectionAssert.AreEquivalent(new[] { 8 }, w.Roll.Selection);
                Assert.AreEqual(8, w.State.cursorRow);
                w.Roll.SelectNeighbor(1, false);
                CollectionAssert.AreEquivalent(new[] { 8 }, w.Roll.Selection, "末尾で止まる");
                w.Roll.SelectNeighbor(-1, false);
                CollectionAssert.AreEquivalent(new[] { 4 }, w.Roll.Selection);
            });
        }

        [Test]
        public void Roll_ReplaceRange_OnlyRangeAndSelectsWhenVisible()
        {
            WithWindow((w, song) =>
            {
                w.SetCursor(0, 0, 0);
                w.Roll.Create(0, 60, 2);
                w.Roll.Create(4, 62, 2);
                w.Roll.Create(8, 64, 2);
                var gen = new[] { new RollNote(4, 2, 70, Cell.NoteCell(70)), new RollNote(6, 2, 72, Cell.NoteCell(72)) };
                w.Roll.ReplaceRange("Generate", 0, 0, 4, 8, gen);
                CollectionAssert.AreEqual(new[] { 60, 70, 72, 64 }, w.Roll.Notes().Select(n => n.pitch));
                CollectionAssert.AreEquivalent(new[] { 4, 6 }, w.Roll.Selection);

                w.Roll.ReplaceRange("Generate", 0, 1, 0, 16, new[] { new RollNote(2, 2, 50, Cell.NoteCell(50)) });
                Assert.AreEqual(50, song.patterns[0].tracks[1].cells[2].note, "見ていないトラックにも書く");
                CollectionAssert.AreEquivalent(new[] { 4, 6 }, w.Roll.Selection, "見ているトラックの選択は変えない");
            });
        }

        [Test]
        public void Clipboard_SharedBetweenRollAndTracker()
        {
            WithWindow((w, song) =>
            {
                var cmd = new CellCommands(w.Session);
                w.SetCursor(0, 0, 0);
                w.Roll.Create(0, 60, 2);
                w.Roll.Create(4, 64, 2);
                w.Roll.SelectAll();
                w.Roll.Copy();
                w.SetCursor(8, 1, 0);
                cmd.Paste();
                var cells = song.patterns[0].tracks[1].cells;
                Assert.AreEqual(60, cells[8].note);
                Assert.IsTrue(cells[10].IsOff);
                Assert.AreEqual(64, cells[12].note);

                w.SetCursor(8, 1, 0);
                w.Session.SetCursor(9, 1, 0, true);
                cmd.Copy();
                w.SetCursor(2, 0, 0);
                w.Roll.Paste();
                Assert.IsTrue(w.Roll.Notes().Exists(n => n.start == 2 && n.pitch == 60));
            });
        }

        [Test]
        public void Cursor_EditingInstrumentFollowsSoundingInstrument()
        {
            WithWindow((w, song) =>
            {
                var cells = song.patterns[0].tracks[0].cells;
                cells[4].instrument = 1;
                cells[8].instrument = 2;
                w.SetCursor(9, 0, 0);
                Assert.AreEqual(2, w.Session.ChannelInstrument(0));
                w.SetCursor(5, 0, 0);
                Assert.AreEqual(1, w.Session.ChannelInstrument(0));
            });
        }

        [Test]
        public void Roll_CreateSelectMoveDeleteUndo_EditsTrackerCells()
        {
            WithWindow((w, song) =>
            {
                w.SetCursor(0, 1, 0);
                var cells = song.patterns[0].tracks[1].cells;
                w.Roll.Create(2, 64, 4);
                Assert.AreEqual(64, cells[2].note, "作成したノートはトラッカーのセル");
                Assert.IsTrue(cells[6].IsOff, "長さ 4 → 行 6 にオフ");
                CollectionAssert.AreEquivalent(new[] { 2 }, w.Roll.Selection, "作ったノートが選択される");

                w.Roll.MoveSelected(2, 3, false);
                Assert.IsFalse(cells[2].HasNote);
                Assert.AreEqual(67, cells[4].note);
                Assert.IsTrue(cells[8].IsOff);

                UnityEditor.Undo.IncrementCurrentGroup(); // 実際の操作はイベントごとに別グループ
                w.Roll.Delete(4);
                Assert.IsFalse(cells.Any(c => c.HasNote || c.IsOff), "ノートもオフも消える");

                UnityEditor.Undo.PerformUndo();
                Assert.AreEqual(67, cells[4].note, "Undo 1 回で 1 操作ぶん戻る");
            });
        }

        [Test]
        public void RollKeys_FollowPreset()
        {
            var prev = DawKeys.Preset;
            try
            {
                WithWindow((w, song) =>
                {
                    var cells = song.patterns[0].tracks[0].cells;
                    w.SetCursor(0, 0, 0);
                    w.State.view = PatternViewKind.PianoRoll;
                    w.Roll.Create(0, 60, 2);

                    Assert.IsFalse(w.HandleKey(KeyCode.Z, false, false), "ピアノロールでは文字キーでノート入力しない");
                    Assert.IsTrue(w.HandleKey(KeyCode.UpArrow, false, false));
                    Assert.AreEqual(61, cells[0].note, "↑ で選択ノートを半音上げる");
                    Assert.IsTrue(w.HandleKey(KeyCode.DownArrow, false, true));
                    Assert.AreEqual(49, cells[0].note, "Shift+↓ で 1 オクターブ");

                    DawKeys.Preset = DawKeyPreset.Cubase;
                    Assert.IsTrue(w.HandleKey(KeyCode.D, true, false), "Cubase: Ctrl+D で複製");
                    Assert.AreEqual(49, cells[2].note);
                    Assert.IsTrue(w.HandleKey(KeyCode.RightArrow, true, false), "Cubase: Ctrl+→ でナッジ");
                    Assert.AreEqual(49, cells[3].note);
                    Assert.IsTrue(w.HandleKey(KeyCode.Alpha8, false, false));
                    Assert.AreEqual(RollTool.Draw, w.State.rollTool, "Cubase: 8 で鉛筆");

                    DawKeys.Preset = DawKeyPreset.StudioOne;
                    Assert.IsTrue(w.HandleKey(KeyCode.Alpha5, false, false));
                    Assert.AreEqual(RollTool.Draw, w.State.rollTool, "Studio One: 5 でペイント");
                    Assert.IsTrue(w.HandleKey(KeyCode.Alpha4, false, false));
                    Assert.AreEqual(RollTool.Erase, w.State.rollTool, "Studio One: 4 で消しゴム");
                    Assert.IsTrue(w.HandleKey(KeyCode.D, false, false), "Studio One: D で複製");
                    Assert.AreEqual(49, cells[5].note);
                    Assert.IsTrue(w.HandleKey(KeyCode.D, true, false), "Studio One: Ctrl+D で選択解除");
                    Assert.AreEqual(0, w.Roll.Selection.Count);

                    Assert.IsTrue(w.HandleKey(KeyCode.A, true, false));
                    Assert.AreEqual(3, w.Roll.Selection.Count, "Ctrl+A で全選択");
                    Assert.IsTrue(w.HandleKey(KeyCode.Delete, false, false));
                    Assert.IsFalse(cells.Any(c => c.HasNote), "Del で選択ノートを削除");
                });
            }
            finally
            {
                DawKeys.Preset = prev;
            }
        }

        [Test]
        public void TransportKeys_DawNumpad()
        {
            WithWindow((w, song) =>
            {
                song.order.Add(0);
                song.order.Add(0);
                song.orderTranspose.Add(0);
                song.orderTranspose.Add(0);
                w.SetCursor(5, 0, 0);

                bool loop = w.State.loop;
                Assert.IsTrue(w.HandleKey(KeyCode.KeypadDivide, false, false));
                Assert.AreNotEqual(loop, w.State.loop, "Num / でサイクル切替");

                Assert.IsTrue(w.HandleKey(KeyCode.KeypadPlus, false, false));
                Assert.IsTrue(w.HandleKey(KeyCode.KeypadPlus, false, false));
                Assert.AreEqual(2, w.State.orderIndex, "Num + で次の順序");
                Assert.IsTrue(w.HandleKey(KeyCode.KeypadMinus, false, false));
                Assert.AreEqual(1, w.State.orderIndex);

                Assert.IsTrue(w.HandleKey(KeyCode.KeypadPeriod, false, false));
                Assert.AreEqual(0, w.State.orderIndex, "Num . で先頭へ");
                Assert.AreEqual(0, w.State.cursorRow);

                bool rec = w.State.recording;
                Assert.IsTrue(w.HandleKey(KeyCode.KeypadMultiply, false, false));
                Assert.AreNotEqual(rec, w.State.recording, "Num * で録音切替");

                Assert.IsTrue(w.HandleKey(KeyCode.Keypad0, false, false), "Num 0 は停止（16 進入力には使わない）");
                w.SetCursor(0, 0, 2);
                Assert.IsTrue(w.HandleKey(KeyCode.Keypad7, false, false));
                Assert.AreEqual(7, song.patterns[0].tracks[0].cells[0].volume, "Num 1〜9 は 16 進入力のまま");
            });
        }
    }

    public class ShortcutTests
    {
        /// <summary>Shortcut Manager に登録した既定キーが、キーマップのウィンドウ全体キーの一覧と一致する。</summary>
        [Test]
        public void ShortcutsMatchWindowCommands()
        {
            var type = typeof(UniDAWWindow).Assembly.GetType("UniDAW.Editor.UniDAWShortcuts");
            Assert.IsNotNull(type);
            var found = new List<(KeyCode, bool, bool)>();
            foreach (var m in type.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic))
                foreach (var a in m.CustomAttributes)
                {
                    if (a.AttributeType != typeof(UnityEditor.ShortcutManagement.ShortcutAttribute)) continue;
                    var args = a.ConstructorArguments;
                    var key = (KeyCode)(int)args[2].Value;
                    var mods = args.Count > 3 ? (UnityEditor.ShortcutManagement.ShortcutModifiers)(int)args[3].Value : 0;
                    found.Add((key, (mods & UnityEditor.ShortcutManagement.ShortcutModifiers.Action) != 0,
                        (mods & UnityEditor.ShortcutManagement.ShortcutModifiers.Alt) != 0));
                }
            CollectionAssert.AreEquivalent(ComposerKeymap.WindowCommands, found);
            Assert.IsTrue(ComposerKeymap.IsWindowCommand(KeyCode.Space, false, false, false));
            Assert.IsFalse(ComposerKeymap.IsWindowCommand(KeyCode.Space, false, true, false), "Shift 付きは今まで通りキーマップへ");
            Assert.IsFalse(ComposerKeymap.IsWindowCommand(KeyCode.C, false, false, false), "C はノート入力");
            Assert.IsTrue(ComposerKeymap.IsWindowCommand(KeyCode.L, true, false, true));
        }
    }

    public class CellDescriptionTests
    {
        [Test]
        public void DescribesNoteInstrumentAndFx()
        {
            var song = Song.CreateDefault();
            var cell = Cell.Blank;
            Assert.IsNull(CellDescription.Describe(song, 0, cell), "空のセルは説明なし");
            cell.note = 48;
            cell.instrument = 0;
            cell.fx1 = new Fx { type = FxType.Arpeggio, param = 0x37 };
            cell.probability = 50;
            string t = CellDescription.Describe(song, 0, cell, 4);
            StringAssert.Contains("長さ 4 行", t);
            StringAssert.Contains("楽器 00 " + song.GetInstrument(0).name, t);
            StringAssert.Contains(FxText.Format(cell.fx1) + " = ", t);
            StringAssert.Contains("50%", t);
        }
    }
}
