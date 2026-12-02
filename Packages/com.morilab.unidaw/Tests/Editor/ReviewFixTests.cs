using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UniDAW.Composer;
using UniDAW.Editor;
using UniDAW.Midi;
using UnityEngine;
using static UniDAW.Tests.TestUtil;

namespace UniDAW.Tests
{
    /// <summary>コードレビュー指摘の回帰テスト。</summary>
    public class ReviewFixTests
    {
        const int Rate = 48000;

        sealed class TestHost : IAudioHost
        {
            public ChipEngine Engine { get; } = new ChipEngine(Rate) { EmitNoteEvents = false };
            public void EnsureRunning() { }
            public void DispatchEvents() { }
        }

        static Song MakeSfx(int ch, int note, int rows = 4)
        {
            var s = MakeSong(rows);
            s.patterns[0].tracks[ch].cells[0].note = note;
            s.patterns[0].tracks[ch].cells[0].instrument = ch == 3 ? Song.InstSnare : Song.InstLead;
            return s;
        }

        static float Peak(float[] buf)
        {
            float m = 0f;
            foreach (var v in buf) m = Math.Max(m, Math.Abs(v));
            return m;
        }

        /// <summary>ブラウザの Web Audio の代わり：一定の速さで消費する出口。</summary>
        sealed class FakeSink : IPcmSink
        {
            public int SampleRate => Rate;
            public int QueuedFrames { get; set; }
            public int Pushed;
            public float Peak;
            public void Push(float[] interleaved, int frames)
            {
                for (int i = 0; i < frames * 2; i++) Peak = Math.Max(Peak, Math.Abs(interleaved[i]));
                QueuedFrames += frames;
                Pushed += frames;
            }
            public void Consume(double seconds) => QueuedFrames = Math.Max(0, QueuedFrames - (int)(Rate * seconds));
        }

        [Test]
        public void PcmPump_KeepsWebAudioBufferFilled()
        {
            var song = MakeSong(16);
            try
            {
                song.patterns[0].tracks[0].cells[0].note = 60;
                var e = new ChipEngine(Rate) { Song = song };
                var sink = new FakeSink();
                var pump = new PcmPump(sink);
                e.Play();
                int lead = (int)(Rate * PcmPump.MinLeadSeconds);
                Assert.AreEqual(lead, pump.Pump(e, 1 / 60.0), "最初は最低量まで溜める");
                Assert.Greater(sink.Peak, 0.01f, "エンジンの音が出口へ届く");
                for (int f = 0; f < 120; f++)
                {
                    sink.Consume(1 / 60.0);
                    pump.Pump(e, 1 / 60.0);
                    Assert.GreaterOrEqual(sink.QueuedFrames, lead, "毎フレーム目標量まで埋め直す（音切れしない）");
                }
                Assert.AreEqual(sink.Pushed - sink.QueuedFrames, (int)(Rate / 60.0) * 120, "消費した分だけ作る");
                Assert.AreEqual((int)(Rate * 0.3), pump.TargetFrames(0.1), "フレームが重いほど多めに溜める");
                Assert.AreEqual((int)(Rate * PcmPump.MaxLeadSeconds), pump.TargetFrames(2.0), "溜め過ぎない");
                sink.QueuedFrames = Rate * 10;
                Assert.AreEqual(0, pump.Pump(e, 1 / 60.0), "止まっている（満杯の）間は作らない");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void Sfx_BorrowsChannelOnceAndGivesBack()
        {
            var sfx = MakeSfx(0, 72);
            var noise = MakeSfx(3, 8);
            var both = MakeSfx(0, 60);
            both.patterns[0].tracks[3].cells[0].note = 4;
            try
            {
                Assert.AreEqual(1, ChipEngine.SfxChannelMask(sfx));
                Assert.AreEqual(9, ChipEngine.SfxChannelMask(both));
                var e = new ChipEngine(Rate);
                e.Mute[0] = true; // BGM のレイヤーを抜いていても効果音は鳴る
                Assert.IsTrue(e.PlaySfx(sfx));
                var head = Render(e, Rate / 20);
                Assert.AreEqual(1, e.SfxChannels, "鳴っている間はチャンネル 0 を借りる");
                Assert.Greater(Peak(head), 0.01f, "BGM を止めていても鳴る");
                Render(e, Rate); // 4 行（150bpm・4 行/拍）は 0.4 秒で終わる
                Assert.AreEqual(0, e.SfxChannels, "1 回鳴らしたらチャンネルを返す");

                e.PlaySfx(sfx, 5);
                Render(e, 64);
                e.PlaySfx(both, 0);
                Render(e, 64);
                Assert.AreEqual(1, e.SfxChannels, "優先度の高い効果音が鳴っていれば重なるものは鳴らさない");
                e.PlaySfx(noise, 0);
                Render(e, 64);
                Assert.AreEqual(9, e.SfxChannels, "重ならないチャンネルは同時に鳴らせる");
                e.PlaySfx(both, 5);
                Render(e, 64);
                Assert.AreEqual(9, e.SfxChannels, "同じ優先度なら置き換える");
                e.StopSfx();
                Render(e, 64);
                Assert.AreEqual(0, e.SfxChannels);
                Assert.IsFalse(e.PlaySfx(MakeSong(4)), "ノートのない効果音は鳴らせない");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sfx);
                UnityEngine.Object.DestroyImmediate(noise);
                UnityEngine.Object.DestroyImmediate(both);
            }
        }

        [Test]
        public void Sfx_BgmKeepsRunningUnderneath()
        {
            var song = MakeSong(64);
            var sfx = MakeSfx(0, 84);
            try
            {
                for (int r = 0; r < 64; r += 4) song.patterns[0].tracks[0].cells[r].note = 48;
                var e = new ChipEngine(Rate) { Song = song };
                e.Play();
                Render(e, Rate / 10);
                e.PlaySfx(sfx);
                Render(e, Rate / 20);
                Assert.AreEqual(48f, e.GetChannelPitch(0), 0.6f, "BGM のチャンネルは裏で 48 のまま進む");
                int before = e.PlayingRow;
                Render(e, Rate);
                Assert.Greater(e.PlayingRow, before, "効果音の間も BGM は進む");
                Assert.AreEqual(0, e.SfxChannels);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
                UnityEngine.Object.DestroyImmediate(sfx);
            }
        }

        [Test]
        public void FormatVersion_UpgradesOldAndLocksNewer()
        {
            var song = MakeSong(16);
            try
            {
                Assert.AreEqual(Song.CurrentFormat, song.formatVersion, "新しい曲は今の版");
                song.formatVersion = 0;
                song.Validate();
                Assert.AreEqual(Song.CurrentFormat, song.formatVersion, "版のない古いデータは今の版へ上がる");

                var old = ScriptableObject.CreateInstance<Song>();
                UnityEngine.JsonUtility.FromJsonOverwrite("{\"title\":\"Old\"}", old);
                Assert.AreEqual(0, old.formatVersion, "版番号を持たない JSON は 0 として読まれる");
                old.Validate();
                Assert.AreEqual(Song.CurrentFormat, old.formatVersion);
                UnityEngine.Object.DestroyImmediate(old);

                song.formatVersion = Song.CurrentFormat + 1;
                song.Validate();
                Assert.AreEqual(Song.CurrentFormat + 1, song.formatVersion, "新しい版は下げない");
                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, new TestHost()), DawPlatform.Current);
                session.SetSong(song);
                Assert.IsTrue(session.IsReadOnly, "新しい版の曲は読み取り専用");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void StartPosition_UndoKeepsTheSameEntry_AmongRepeatedPatterns()
        {
            var song = MakeSong(32);
            try
            {
                song.order.Clear();
                song.orderTranspose.Clear();
                song.order.AddRange(new[] { 0, 0, 0 });
                var host = new TestHost();
                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, host), DawPlatform.Current);
                session.SetSong(song);
                var order = new OrderCommands(session);
                CollectionAssert.AllItemsAreUnique(song.orderIds);
                Assert.AreEqual(3, song.orderIds.Count);

                session.SetStartAt(1, 4);
                var before = new System.Collections.Generic.List<int>(song.orderIds);
                order.InsertPattern(0, 0);
                Assert.AreEqual(2, state.startOrder);
                CollectionAssert.AllItemsAreUnique(song.orderIds);

                // Undo で挿入前の順序表に戻る（同じパターンが並ぶので番号だけでは区別できない）
                song.order.RemoveAt(0);
                song.orderTranspose.RemoveAt(0);
                song.orderIds = before;
                session.OnUndoRedo();
                Assert.AreEqual(1, state.startOrder, "隣の同じパターンへずれない");
                Assert.AreEqual(4, state.startRow);

                // Redo 側：前のエントリが消えた状態に戻っても同じエントリ
                song.order.RemoveAt(0);
                song.orderTranspose.RemoveAt(0);
                song.orderIds.RemoveAt(0);
                session.OnUndoRedo();
                Assert.AreEqual(0, state.startOrder);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void FocusAt_OpensTheSpotWithoutPlaying()
        {
            var song = MakeSong(32);
            try
            {
                song.order.Clear();
                song.orderTranspose.Clear();
                song.order.AddRange(new[] { 0, 0, 0 });
                var state = new ComposerState();
                var transport = new Transport(state, new TestHost());
                var session = new ComposerSession(state, transport, DawPlatform.Current);
                session.SetSong(song);
                int reveal = state.revealSerial;

                session.FocusAt(2, 12, 1);
                Assert.AreEqual(2, state.orderIndex);
                Assert.AreEqual(2, state.startOrder);
                Assert.AreEqual(12, state.startRow);
                Assert.AreEqual(12, state.cursorRow);
                Assert.AreEqual(1, state.cursorCh);
                Assert.AreNotEqual(reveal, state.revealSerial, "表示にスクロールの合図");
                Assert.IsFalse(transport.IsPlaying, "鳴らさない");

                session.FocusAt(1, 999, 0);
                Assert.AreEqual(31, state.cursorRow, "行はパターンの中に収める");

                // パターン一覧のダブルクリック：選択中のエントリの頭を開く（鳴らさない）
                state.cursorCh = 2;
                session.OpenPattern(0);
                Assert.AreEqual(1, state.orderIndex, "選択中のエントリを優先");
                Assert.AreEqual(0, state.cursorRow);
                Assert.AreEqual(0, state.startRow);
                Assert.AreEqual(2, state.cursorCh, "チャンネルは今のまま");
                Assert.IsFalse(transport.IsPlaying);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void InstrumentStrip_ListsUsedInstrumentsAndFocuses()
        {
            var song = MakeSong(16);
            try
            {
                Assert.GreaterOrEqual(song.instruments.Count, 2);
                var p = song.patterns[0];
                p.tracks[0].cells[0] = Cell.NoteCell(60, 1);
                p.tracks[0].cells[2] = Cell.NoteCell(62, -1);
                p.tracks[0].cells[4] = Cell.NoteCell(64, 0);
                var used = InstrumentUse.InTrack(song, p, 0);
                Assert.AreEqual(2, used.Count);
                Assert.AreEqual((1, 2), used[0], "場所の楽器が次の音符にも続く");
                Assert.AreEqual((0, 1), used[1]);
                Assert.AreEqual(1, InstrumentUse.OfNote(song, p.tracks[0], 0, 2));

                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, new TestHost()), DawPlatform.Current);
                session.SetSong(song);
                Assert.AreEqual(-1, state.focusInstrument);
                session.FocusInstrument(1);
                Assert.AreEqual(1, state.focusInstrument);
                session.FocusInstrument(999);
                Assert.AreEqual(-1, state.focusInstrument, "無い楽器は解除扱い");
                session.EditInstrument(0, 1);
                Assert.AreEqual(1, state.focusInstrument);
                Assert.AreEqual(1, session.ChannelInstrument(0), "その楽器を編集する楽器に");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void NewInstrument_FromTemplateAndFromNotes()
        {
            var song = MakeSong(16);
            try
            {
                foreach (var p0 in song.patterns)
                    foreach (var t in p0.tracks)
                        for (int r = 0; r < t.cells.Length; r++) t.cells[r] = Cell.Blank;
                var p = song.patterns[0];
                p.tracks[0].cells[0] = Cell.NoteCell(60, 0);
                p.tracks[0].cells[4] = Cell.NoteCell(62, -1);
                p.tracks[0].cells[8] = Cell.NoteCell(64, -1);
                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, new TestHost()), DawPlatform.Current);
                session.SetSong(song);

                int n = song.instruments.Count;
                var tpl = InstrumentLibrary.BuiltIn[0].instrument;
                session.AddInstrumentFrom(tpl);
                Assert.AreEqual(n + 1, song.instruments.Count);
                Assert.AreNotSame(tpl, song.instruments[n], "ひな形は写しを入れる");
                Assert.AreEqual(tpl.name, song.instruments[n].name);
                Assert.AreEqual(n, session.ChannelInstrument(state.cursorCh));

                session.NewInstrumentFromNotes(0, new[] { 4 });
                int made = n + 1;
                Assert.AreEqual(made + 1, song.instruments.Count);
                Assert.AreEqual(song.instruments[0].name + " 2", song.instruments[made].name, "鳴っていた楽器 00 の複製");
                Assert.AreEqual(made, InstrumentPlace.SoundingAt(p, 0, 4), "その音符だけ新しい楽器");
                Assert.AreEqual(0, InstrumentPlace.SoundingAt(p, 0, 8), "後ろの音符は元の楽器のまま");
                Assert.AreEqual(0, InstrumentPlace.SoundingAt(p, 0, 0));
                Assert.AreEqual(made, session.ChannelInstrument(0));
                Assert.AreEqual(made, state.focusInstrument);

                int before = song.instruments.Count;
                session.NewInstrumentFromNotes(0, new[] { 2 });
                Assert.AreEqual(before, song.instruments.Count, "音符の無いセルでは作らない");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void InstrumentShape_RoundTripsAndLoopAudition()
        {
            var e = new EnvelopeShape { attack = 2, peak = 12, decay = 3, sustain = 6, release = 4 };
            var env = InstrumentShape.Envelope(e);
            Assert.AreEqual(12, env.values[2], "アタック 2 tick の後にピーク");
            Assert.AreEqual(6, env.values[env.loop], "サステインでループ");
            Assert.AreEqual(0, env.values[env.values.Length - 1], "リリースで 0 へ");
            var back = InstrumentShape.ReadEnvelope(env);
            Assert.AreEqual(e.attack, back.attack);
            Assert.AreEqual(e.peak, back.peak);
            Assert.AreEqual(e.sustain, back.sustain);
            Assert.AreEqual(e.release, back.release);

            var pluck = InstrumentShape.Envelope(new EnvelopeShape { peak = 15, decay = 5, sustain = 0 });
            Assert.AreEqual(-1, pluck.loop, "サステイン 0 は鳴らし切り");
            Assert.AreEqual(0, pluck.values[pluck.values.Length - 1]);

            var v = new VibratoShape { depth = 2, period = 8, delay = 4 };
            var vib = InstrumentShape.Vibrato(v);
            Assert.AreEqual(4, vib.loop);
            int sum = 0;
            for (int i = vib.loop; i < vib.values.Length; i++) sum += vib.values[i];
            Assert.AreEqual(0, sum, "1 周期で元の音程に戻る");
            var vb = InstrumentShape.ReadVibrato(vib);
            Assert.AreEqual((2, 8, 4), (vb.depth, vb.period, vb.delay));
            Assert.AreEqual(0, InstrumentShape.ReadVibrato(Sequence.Parse("1 2 3")).depth, "違う形は読まない");
            Assert.AreEqual(0, InstrumentShape.Vibrato(new VibratoShape { depth = 0 }).values.Length);
            Assert.AreEqual(-1, InstrumentShape.ReadDuty(InstrumentShape.Duty(-1)));
            Assert.AreEqual(2, InstrumentShape.ReadDuty(InstrumentShape.Duty(2)));

            var song = MakeSong(16);
            try
            {
                while (song.instruments.Count < 3) song.instruments.Add(new Instrument("X", "15"));
                foreach (var p0 in song.patterns)
                    foreach (var t in p0.tracks)
                        for (int r = 0; r < t.cells.Length; r++) t.cells[r] = Cell.Blank;
                song.patterns[0].tracks[0].cells[0] = Cell.NoteCell(60, 1);
                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, new TestHost()), DawPlatform.Current);
                session.SetSong(song);
                session.SetChannelInstrument(0, 2);
                session.ToggleLoopAudition();
                Assert.AreEqual(-1, state.soloInstrument, "使っていない楽器はループしない");
                session.SetChannelInstrument(0, 1);
                session.ToggleLoopAudition();
                Assert.AreEqual(1, state.soloInstrument, "その楽器だけソロに");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void InstrumentList_CountsJumpsSoloesAndTidies()
        {
            var song = MakeSong(16);
            try
            {
                while (song.instruments.Count < 4) song.instruments.Add(new Instrument("X", "15"));
                foreach (var p0 in song.patterns)
                    foreach (var t in p0.tracks)
                        for (int r = 0; r < t.cells.Length; r++) t.cells[r] = Cell.Blank;
                song.order.Clear();
                song.orderTranspose.Clear();
                song.order.AddRange(new[] { 0, 0 });
                var p = song.patterns[0];
                p.tracks[0].cells[0] = Cell.NoteCell(60, 1);
                p.tracks[0].cells[4] = Cell.NoteCell(62, 3);
                p.tracks[1].cells[8] = Cell.NoteCell(64, 3);

                var notes = InstrumentUse.NotesInSong(song);
                Assert.AreEqual(2, notes[1], "順序表に 2 回出る");
                Assert.AreEqual(4, notes[3]);
                Assert.AreEqual(0, notes[0]);

                Assert.AreEqual((0, 4, 0), InstrumentUse.NextUse(song, 3, 0, 0));
                Assert.AreEqual((0, 8, 1), InstrumentUse.NextUse(song, 3, 0, 4));
                Assert.AreEqual((1, 4, 0), InstrumentUse.NextUse(song, 3, 0, 8), "次のエントリへ");
                Assert.AreEqual((0, 0, 0), InstrumentUse.NextUse(song, 1, 1, 0), "末尾から頭へ戻る");
                Assert.IsNull(InstrumentUse.NextUse(song, 2, 0, 0));

                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, new TestHost()), DawPlatform.Current);
                session.SetSong(song);
                session.ToggleInstrumentSolo(3);
                Assert.AreEqual(3, state.soloInstrument);
                session.ToggleInstrumentSolo(3);
                Assert.AreEqual(-1, state.soloInstrument);
                session.ToggleInstrumentMute(1);
                Assert.IsTrue(state.mutedInstruments.Contains(1));

                int count = song.instruments.Count;
                var keep = song.instruments[3];
                session.RemoveUnusedInstruments();
                Assert.AreEqual(2, song.instruments.Count, $"使っている 1 と 3 だけ残る（元は {count} 個）");
                Assert.AreSame(keep, song.instruments[1]);
                Assert.AreEqual(1, p.tracks[0].cells[4].instrument, "番号を詰める");
                Assert.AreEqual(0, p.tracks[0].cells[0].instrument);
                Assert.AreEqual(0, state.mutedInstruments.Count, "ソロ・ミュートは解除");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void OrderIds_StayUniqueAndInStep()
        {
            var song = MakeSong(16);
            try
            {
                song.order.Clear();
                song.order.AddRange(new[] { 0, 0, 0 });
                song.orderIds = new System.Collections.Generic.List<int> { 5, 5 };
                song.Validate();
                Assert.AreEqual(3, song.orderIds.Count);
                CollectionAssert.AllItemsAreUnique(song.orderIds);
                Assert.AreEqual(5, song.orderIds[0], "使える ID はそのまま");
                int id1 = song.OrderId(1);
                song.SwapOrder(0, 1);
                Assert.AreEqual(0, song.OrderIndexOfId(id1));
                song.InsertOrder(0, 0);
                Assert.AreEqual(1, song.OrderIndexOfId(id1));
                CollectionAssert.AllItemsAreUnique(song.orderIds);
                song.RemoveOrder(1);
                Assert.AreEqual(-1, song.OrderIndexOfId(id1));
                Assert.AreEqual(song.order.Count, song.orderIds.Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void StartPosition_StaysOnItsEntry_WhenOrderIsEdited()
        {
            var song = MakeSong(32);
            try
            {
                song.patterns.Add(new Pattern(16));
                song.patterns.Add(new Pattern(32));
                song.order.Clear();
                song.orderTranspose.Clear();
                song.order.AddRange(new[] { 0, 0, 1, 0 });
                var host = new TestHost();
                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, host), DawPlatform.Current);
                session.SetSong(song);
                var order = new OrderCommands(session);

                session.SelectOrder(1);
                session.SetStartRow(20);
                Assert.AreEqual(1, state.startOrder);

                order.InsertPattern(0, 2);
                Assert.AreEqual(2, state.startOrder, "前に挿入されたら印も一緒にずれる");
                Assert.AreEqual(20, state.startRow);
                order.Duplicate(2);
                Assert.AreEqual(2, state.startOrder, "後ろへの複製では動かない");
                order.Remove(0);
                Assert.AreEqual(1, state.startOrder, "前が外れたら詰める");
                order.Move(1, 3);
                Assert.AreEqual(3, state.startOrder, "移動したエントリに付いて行く");
                Assert.True(state.StartInSong);
                order.Move(0, 4);
                Assert.AreEqual(2, state.startOrder, "ほかのエントリが後ろへ抜けたら詰める");

                order.SetPattern(2, 1);
                Assert.AreEqual(1, state.startPattern, "差し替えても印はそのエントリに残る");
                Assert.AreEqual(0, state.startRow, "16 行のパターンには 20 行目が無いので頭へ");
                state.startRow = 5;

                int count = song.order.Count;
                order.Remove(2);
                Assert.AreEqual(count - 1, song.order.Count);
                Assert.AreEqual(2, state.startOrder, "印のエントリが外れたら詰めて入ったエントリの頭へ");
                Assert.AreEqual(song.order[2], state.startPattern);
                Assert.AreEqual(0, state.startRow);

                // 曲に並べていないパターンの印は、並べたらそのエントリに付く
                Assert.False(song.order.Contains(2));
                session.SelectPattern(2);
                session.SetStartRow(3);
                Assert.AreEqual(-1, state.startOrder);
                order.InsertPattern(1, 2);
                Assert.AreEqual(1, state.startOrder);
                Assert.AreEqual(3, state.startRow);

                // Undo などで番号がずれたら ID で同じエントリを探し直す
                song.order.Insert(0, 0);
                song.orderTranspose.Insert(0, 0);
                song.orderIds.Insert(0, 999);
                session.OnUndoRedo();
                Assert.AreEqual(2, state.startOrder);
                Assert.True(state.StartInSong);
                // エントリ自体が無くなったら同じパターンの近いエントリへ
                int id = state.startOrderId;
                song.orderIds[2] = 1000;
                session.OnUndoRedo();
                Assert.AreEqual(2, state.startOrder);
                Assert.AreEqual(1000, state.startOrderId);
                Assert.AreNotEqual(id, state.startOrderId);

                // アレンジ帯のルーラー：エントリ＋行を指定して開始位置を置き、そのエントリを選ぶ
                session.SetStartAt(3, 999);
                Assert.AreEqual(3, state.startOrder);
                Assert.AreEqual(3, state.orderIndex);
                Assert.AreEqual(song.order[3], state.patternIndex);
                Assert.AreEqual(song.GetPattern(song.order[3]).length - 1, state.startRow, "はみ出す行はパターンの最後へ");
                Assert.AreEqual(state.startRow, state.ShownStartRow);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void DeletePattern_RemovesItsEntriesAndKeepsTheStart()
        {
            var song = MakeSong(32);
            try
            {
                song.patterns.Add(new Pattern(16));
                song.patterns.Add(new Pattern(32));
                song.order.Clear();
                song.orderTranspose.Clear();
                song.order.AddRange(new[] { 0, 1, 2, 1 });
                var host = new TestHost();
                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, host), DawPlatform.Current);
                session.SetSong(song);
                session.SelectOrder(2);
                session.SetStartRow(4);
                Assert.AreEqual(2, state.startOrder);

                Assert.IsTrue(session.DeletePattern(1));
                CollectionAssert.AreEqual(new[] { 0, 1 }, song.order, "使っていたエントリを外し、後ろの番号を詰める");
                Assert.AreEqual(2, song.patterns.Count);
                Assert.AreEqual(1, state.startOrder, "印はそのエントリに付いて行く");
                Assert.AreEqual(1, state.startPattern);
                Assert.AreEqual(1, session.PatternRemovals);

                song.patterns.Add(new Pattern(16));
                song.patterns.Add(new Pattern(16));
                Assert.AreEqual(2, session.DeleteUnusedPatterns());
                Assert.AreEqual(2, song.patterns.Count);
                CollectionAssert.AreEqual(new[] { 0, 1 }, song.order);

                Assert.IsTrue(session.DeletePattern(0));
                Assert.IsFalse(session.DeletePattern(0), "最後の 1 つは消せない");
                CollectionAssert.AreEqual(new[] { 0 }, song.order);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void MovePattern_RenumbersOrderAndKeepsTheStart()
        {
            var song = MakeSong(32);
            try
            {
                song.patterns.Add(new Pattern(16) { name = "B" });
                song.patterns.Add(new Pattern(32) { name = "C" });
                song.patterns[0].name = "A";
                song.order.Clear();
                song.orderTranspose.Clear();
                song.order.AddRange(new[] { 0, 1, 2, 1 });
                var host = new TestHost();
                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, host), DawPlatform.Current);
                session.SetSong(song);
                session.SelectOrder(2);
                session.SetStartRow(4);
                int removals = session.PatternRemovals;

                Assert.IsTrue(session.MovePattern(2, 0));
                CollectionAssert.AreEqual(new[] { "C", "A", "B" }, song.patterns.ConvertAll(p => p.name));
                CollectionAssert.AreEqual(new[] { 1, 2, 0, 2 }, song.order, "曲の並びは同じパターンを指したまま");
                Assert.AreEqual(0, state.patternIndex, "編集中のパターンも付いて行く");
                Assert.AreEqual((2, 0), (state.startOrder, state.startPattern), "印も付いて行く");
                Assert.AreEqual(removals + 1, session.PatternRemovals, "番号が変わったことを知らせる");

                Assert.IsTrue(session.MovePattern(0, 2));
                CollectionAssert.AreEqual(new[] { "A", "B", "C" }, song.patterns.ConvertAll(p => p.name));
                CollectionAssert.AreEqual(new[] { 0, 1, 2, 1 }, song.order);
                Assert.IsFalse(session.MovePattern(0, 3), "範囲外は動かさない");
                Assert.IsFalse(session.MovePattern(1, 1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void StartRow_PlaysFromLocator_InPatternAndSong()
        {
            var song = MakeSong(32);
            try
            {
                song.order.Clear();
                song.order.Add(0);
                song.order.Add(0);
                var host = new TestHost();
                var state = new ComposerState();
                var session = new ComposerSession(state, new Transport(state, host), DawPlatform.Current);
                session.SetSong(song);
                var e = host.Engine;
                var buf = new float[64];

                session.SetStartRow(12);
                Assert.AreEqual(12, state.startRow);
                state.loop = true;
                session.Transport.Start();
                e.Render(buf, 0, 32, 2);
                Assert.AreEqual(12, e.PlayingRow, "パターンのループも開始位置から");

                session.SetStartRow(20);
                e.Render(buf, 0, 32, 2);
                Assert.AreEqual(20, e.PlayingRow, "再生中に置き直すとそこへ飛ぶ");

                session.Transport.Stop();
                state.loop = false;
                session.Transport.Start();
                e.Render(buf, 0, 32, 2);
                Assert.AreEqual(0, e.PlayingOrder);
                Assert.AreEqual(20, e.PlayingRow, "曲の再生も開始位置（アレンジメント＋行）から");

                // 再生追従で表示が別のエントリへ移っても、開始位置はもとのアレンジメントのまま
                session.Transport.Stop();
                session.FollowPlayback(0, 1);
                Assert.AreEqual(-1, state.ShownStartRow, "同じパターンでも別のエントリには印を出さない");
                session.Transport.Start();
                e.Render(buf, 0, 32, 2);
                Assert.AreEqual(0, e.PlayingOrder, "追従で移った先ではなく置いたエントリから");
                Assert.AreEqual(20, e.PlayingRow);

                // エントリを選ぶと開始位置はその頭、そこで置き直せばそのエントリの行
                session.Transport.Stop();
                session.SelectOrder(1);
                Assert.AreEqual(1, state.startOrder);
                Assert.AreEqual(0, state.startRow);
                session.SetStartRow(7);
                session.Transport.Start();
                e.Render(buf, 0, 32, 2);
                Assert.AreEqual(1, e.PlayingOrder);
                Assert.AreEqual(7, e.PlayingRow);
                session.Transport.Stop();
                session.FollowPlayback(0, 0);
                Assert.AreEqual(-1, state.ShownStartRow);
                session.FollowPlayback(0, 1);
                Assert.AreEqual(7, state.ShownStartRow);

                session.Transport.Stop();
                state.cursorRow = 5;
                session.PlayFromCursor();
                e.Render(buf, 0, 32, 2);
                Assert.AreEqual(5, state.startRow);
                Assert.AreEqual(5, e.PlayingRow, "Shift+Space はカーソル行から");

                session.SetStartRow(999);
                Assert.AreEqual(31, state.startRow, "パターンの長さに収める");
                session.GoToStart();
                Assert.AreEqual(0, state.startRow, "先頭へで開始位置も頭に");
                session.Transport.Stop();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void StyleSheet_UsesBundledFonts()
        {
            const string dir = "Packages/com.morilab.unidaw/";
            var deps = UnityEditor.AssetDatabase.GetDependencies(dir + "Composer/UI/UniDAW.uss", false);
            foreach (var f in new[] { "Fonts/BIZUDPGothic-Regular.ttf", "Fonts/JetBrainsMono-Regular.ttf" })
            {
                CollectionAssert.Contains(deps, dir + f, "USS の url が同梱フォントを指す");
                Assert.IsNotNull(UnityEditor.AssetDatabase.LoadAssetAtPath<Font>(dir + f));
            }
        }

        [Test]
        public void SnapshotUndo_StoresDeltas_AndRestoresExactly()
        {
            var song = MakeSong(64);
            double t = 0;
            var h = new SnapshotUndo(() => t += 1);
            var states = new List<string>();
            for (int i = 0; i < 40; i++)
            {
                states.Add(JsonUtility.ToJson(song));
                h.Record(song, "edit");
                song.patterns[0].tracks[i % 4].cells[i].note = 40 + i;
            }
            var last = JsonUtility.ToJson(song);
            Assert.Less(h.StoredChars, last.Length * 3L, "古い段は差分だけ持つ");
            for (int i = states.Count - 1; i >= 0; i--)
            {
                Assert.IsTrue(h.Undo());
                Assert.AreEqual(states[i], JsonUtility.ToJson(song), $"{i} 段目に戻る");
            }
            Assert.IsFalse(h.Undo());
            for (int i = 1; i < states.Count; i++)
            {
                Assert.IsTrue(h.Redo());
                Assert.AreEqual(states[i], JsonUtility.ToJson(song));
            }
            Assert.IsTrue(h.Redo());
            Assert.AreEqual(last, JsonUtility.ToJson(song));
            Assert.IsFalse(h.Redo());

            // 途中まで戻して別の編集をすると Redo は消え、上限を超えた古い段は捨てる
            h.Undo();
            h.Record(song, "other");
            Assert.IsFalse(h.CanRedo);
            for (int i = 0; i < SnapshotUndo.MaxUndo + 10; i++)
            {
                h.Record(song, "bpm");
                song.bpm = 100 + i;
            }
            int n = 0;
            while (h.Undo()) n++;
            Assert.AreEqual(SnapshotUndo.MaxUndo, n);
        }

        [Test]
        public void Render_ExceptionBecomesSilence_AndIsReportedOnce()
        {
            var e = new ChipEngine(Rate) { Song = MakeSong() };
            e.Play();
            var data = new float[64];
            for (int i = 0; i < data.Length; i++) data[i] = 1f;
            Assert.DoesNotThrow(() => e.Render(data, 0, 4096, 2), "オーディオスレッドに例外を投げない");
            Assert.IsNotNull(e.LastError);
            Assert.IsTrue(data.All(v => v == 0f), "落ちたブロックは無音");
            var first = e.LastError;
            e.Render(new float[64], 0, 4096, 2);
            Assert.AreSame(first, e.LastError, "取り出すまでは最初の例外を残す");
            e.LastError = null;
            Assert.DoesNotThrow(() => e.Render(new float[512], 0, 256, 2), "次のブロックは普通に鳴る");
            Assert.IsNull(e.LastError);
        }

        [Test]
        public void PatternRemovedWhilePlaying_StopsLikeStop()
        {
            var song = MakeSong();
            var e = new ChipEngine(Rate) { Song = song };
            e.PlayPattern(0);
            var buf = new float[1024];
            e.Render(buf, 0, 512, 2);
            e.Queue(0);
            e.Render(buf, 0, 16, 2);
            Assert.AreEqual(0, e.Queued);
            song.patterns.Clear();
            for (int i = 0; i < 20; i++) e.Render(buf, 0, 512, 2);
            Assert.IsFalse(e.IsPlaying);
            Assert.AreEqual(-1, e.Queued, "予約も消す");
            Assert.AreEqual(-1, e.PlayingPattern);
            Assert.IsNull(e.LastError);
        }

        [Test]
        public void ClaudeCodeFind_UsesNodeForNpmShim()
        {
            if (System.IO.Path.DirectorySeparatorChar != '\\') Assert.Ignore("Windows だけ");
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "UniDAW-findtest-" + Guid.NewGuid().ToString("N"));
            try
            {
                var cliDir = System.IO.Path.Combine(dir, "node_modules", "@anthropic-ai", "claude-code");
                System.IO.Directory.CreateDirectory(cliDir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "claude.cmd"), "@echo off");
                var none = ClaudeCodeClient.Find(dir, out var noScript);
                Assert.IsFalse(none != null && none.StartsWith(dir), "cli.js と node が無ければ使わない");
                System.IO.File.WriteAllText(System.IO.Path.Combine(cliDir, "cli.js"), "");
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "node.exe"), "");
                var exe = ClaudeCodeClient.Find(dir, out var script);
                Assert.AreEqual(System.IO.Path.Combine(dir, "node.exe"), exe, "cmd.exe を通さず node で起動");
                Assert.AreEqual(System.IO.Path.Combine(cliDir, "cli.js"), script);
            }
            finally
            {
                System.IO.Directory.Delete(dir, true);
            }
        }

        [Test]
        public void MidiBridge_NoteOffGoesToChannelThatSounded()
        {
            var prevTarget = UniDAWMidiBridge.TargetChannel;
            var prevEngine = UniDAWMidiBridge.Engine;
            try
            {
                UniDAWMidiBridge.Engine = null;
                while (UniDAWMidiBridge.Pending.TryDequeue(out _)) { }
                UniDAWMidiBridge.TargetChannel = 0;
                UniDAWMidiBridge.OnMidi(new MidiMessage { status = 0x90, data1 = 60, data2 = 100 });
                UniDAWMidiBridge.TargetChannel = 1; // 押したままチャンネル移動
                UniDAWMidiBridge.OnMidi(new MidiMessage { status = 0x80, data1 = 60, data2 = 0 });
                var list = new List<LiveNote>();
                while (UniDAWMidiBridge.Pending.TryDequeue(out var n)) list.Add(n);
                Assert.AreEqual(2, list.Count);
                Assert.IsFalse(list[1].on);
                Assert.AreEqual(0, list[1].channel, "ノートオフは発音したチャンネルへ");
            }
            finally
            {
                UniDAWMidiBridge.TargetChannel = prevTarget;
                UniDAWMidiBridge.Engine = prevEngine;
            }
        }

        [Test]
        public void Window_EditOnGhostRow_WritesWrappedCell()
        {
            var song = Song.CreateDefault(16);
            var w = ScriptableObject.CreateInstance<UniDAWWindow>();
            try
            {
                w.SetSong(song);
                w.Session.SetTrackLength(0, 4);
                w.SetCursor(8, 0, 0);
                Assert.IsTrue(w.HandleKey(KeyCode.Z, false, false));
                var cells = song.patterns[0].tracks[0].cells;
                Assert.AreEqual(60, cells[0].note, "行 8 はトラック長 4 で折り返してセル 0");
                Assert.IsFalse(cells[8].HasNote);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(w);
                UnityEngine.Object.DestroyImmediate(song);
            }
        }

        [Test]
        public void Portamento_AfterRelease_RetriggersNote()
        {
            var s = MakeSong(8);
            s.instruments[Song.InstBass] = new Instrument("Rel", "15 / 8 4 0");
            var t = s.patterns[0].tracks[0].cells;
            t[0] = Cell.NoteCell(60, Song.InstBass);
            t[4] = Cell.NoteCell(Cell.Off, -1);
            var c = Cell.NoteCell(64, Song.InstBass);
            c.fx1 = new Fx(FxType.Portamento, 0x10);
            t[5] = c;
            var e = new ChipEngine(Rate) { Song = s };
            e.PlayPattern(0);
            Render(e, 4800 * 6);
            var row6 = Render(e, 4800);
            Assert.Greater(row6.Max(Math.Abs), 0.01f, "リリース後の 3xx ノートが鳴る");
            UnityEngine.Object.DestroyImmediate(s);
        }

        [Test]
        public void Sequence_LoopsAfterRelease()
        {
            var arp = Sequence.Parse("| 0 4 7");
            int pos = 0;
            var got = Enumerable.Range(0, 6).Select(_ => arp.Step(ref pos, true)).ToArray();
            CollectionAssert.AreEqual(new[] { 0, 4, 7, 0, 4, 7 }, got, "リリース指定なしのループはリリース後もループ");

            var vol = Sequence.Parse("15 / 10 | 5 0");
            pos = vol.release;
            got = Enumerable.Range(0, 5).Select(_ => vol.Step(ref pos, true)).ToArray();
            CollectionAssert.AreEqual(new[] { 10, 5, 0, 5, 0 }, got, "リリース部のループ");

            var hold = Sequence.Parse("| 15 12 / 6 3");
            pos = hold.release;
            got = Enumerable.Range(0, 4).Select(_ => hold.Step(ref pos, true)).ToArray();
            CollectionAssert.AreEqual(new[] { 6, 3, 3, 3 }, got, "サステイン部のループはリリース後に保持");
        }

        [Test]
        public void SongMode_ConditionAdvancesPerOccurrence()
        {
            var s = MakeSong(4);
            s.order = new List<int> { 0, 0, 0, 0 };
            var c = Cell.NoteCell(60, Song.InstLead);
            c.condA = 2;
            c.condB = 2;
            s.patterns[0].tracks[0].cells[0] = c;
            var e = new ChipEngine(Rate) { Song = s };
            e.Play();
            Render(e, 4800 * 4 * 4);
            Assert.AreEqual(2, Drain(e).Count(n => n.channel == 0), "順序表 4 回のうち 2, 4 回目で鳴る");
            UnityEngine.Object.DestroyImmediate(s);
        }

        [Test]
        public void SongMode_ProbabilityVariesPerOccurrence()
        {
            var s = MakeSong(16);
            s.order = new List<int> { 0, 0 };
            for (int r = 0; r < 16; r++)
            {
                var c = Cell.NoteCell(60, Song.InstLead);
                c.probability = 50;
                s.patterns[0].tracks[0].cells[r] = c;
            }
            var e = new ChipEngine(Rate) { Song = s };
            e.Play();
            Render(e, 4800 * 16 * 2);
            var ev = Drain(e).Where(n => n.channel == 0).ToList();
            // 1 回目と 2 回目の出現で鳴った行の並びが異なる（行番号が戻った所が 2 回目の始まり）
            int split = -1;
            for (int i = 1; i < ev.Count && split < 0; i++)
                if (ev[i].row <= ev[i - 1].row) split = i;
            Assert.Greater(split, 0);
            var a = ev.Take(split).Select(n => n.row).ToArray();
            var b = ev.Skip(split).Select(n => n.row).ToArray();
            CollectionAssert.AreNotEqual(a, b);
            UnityEngine.Object.DestroyImmediate(s);
        }

        [Test]
        public void SongToMidi_NonDivisibleRowsPerBeat_KeepsTempo()
        {
            var s = MakeSong(16);
            s.rowsPerBeat = 7;
            s.patterns[0].tracks[0].cells[0] = Cell.NoteCell(60, Song.InstLead);
            s.patterns[0].tracks[0].cells[7] = Cell.NoteCell(62, Song.InstLead);
            var data = SmfReader.Read(SongToMidi.Export(s));
            var ns = data.notes.Where(n => n.channel == 0).OrderBy(n => n.startTick).ToList();
            Assert.AreEqual(0, data.division % 7);
            Assert.AreEqual(data.division, ns[1].startTick, "7 行 = ちょうど 1 拍");
            UnityEngine.Object.DestroyImmediate(s);
        }
    }
}
