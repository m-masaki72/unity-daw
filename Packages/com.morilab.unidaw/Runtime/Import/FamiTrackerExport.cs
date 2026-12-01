using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UniDAW
{
    /// <summary>FamiTracker 書き出しの結果（表せずに落とした要素の数など）。</summary>
    public struct FamiTrackerExportReport
    {
        public int frames, patterns, instruments, samples, skippedFx, clampedNotes, clampedTempo, ignoredTriggers, droppedInstruments;

        public override string ToString() =>
            $"{frames} frames, {patterns} patterns, {instruments} instruments" +
            (samples > 0 ? $", {samples} DPCM samples" : "") +
            (skippedFx > 0 ? Loc.T($", 書けないエフェクト {skippedFx}", $", unsupported fx {skippedFx}") : "") +
            (clampedNotes > 0 ? Loc.T($", 音域外のノート {clampedNotes}", $", out-of-range notes {clampedNotes}") : "") +
            (clampedTempo > 0 ? Loc.T($", 範囲外テンポ {clampedTempo}", $", out-of-range tempo {clampedTempo}") : "") +
            (ignoredTriggers > 0 ? Loc.T($", 確率・条件トリガー {ignoredTriggers}（常に鳴る）", $", chance/condition triggers {ignoredTriggers} (always play)") : "") +
            (droppedInstruments > 0 ? Loc.T($", 楽器 64 個を超えた {droppedInstruments}", $", instruments over 64: {droppedInstruments}") : "");
    }

    /// <summary>
    /// Song を FamiTracker / 0CC-FamiTracker の「Import text」で読める .txt にする（<see cref="FamiTrackerImport"/> の逆）。
    /// チャンネルは FamiTracker の並び（2A03 の 5 列 → VRC6 → N163）に置く。GB の曲は 2A03 の列に近似で書く。
    /// 順序表の順にたどり、鳴り方を合わせるため次を変換する：
    /// ・UniDAW は発音で音量とエフェクト（0 1 2 3 4 A V）を戻すが FamiTracker は持ち越すので、ノートの行で打ち消す
    /// ・BPM / speed は FamiTracker の tempo / speed に直し、DPCM 列に Fxx で書く（UniDAW の speed は行の長さを変えない）
    /// ・三角波は 1 オクターブ上げて書く、トランスポーズは音名に焼き込む
    /// ・パターンの長さは揃えて、短いものは DPCM 列の D00 で終える。チャンネルごとのループ長は展開する
    /// ・FamiTracker の楽器は音源ごとなので、拡張音源のチャンネルで使う楽器は INSTVRC6 / INSTN163 の複製を作る
    /// ・DPCM はサンプル番号 n を音名 C-0 + n に置き、全サンプルを割り当てた DPCM 用の楽器を 1 つ作る
    /// ・ミキサー系（L M H D）・確率・条件トリガーは書けないので落とす
    /// </summary>
    public static class FamiTrackerExport
    {
        const int FxColumns = 4; // 2 つは曲のエフェクト、残りは持ち越しの打ち消し
        const int DpcmFxColumns = 3; // tempo / speed / D00
        const int MaxInstruments = 64;
        const int MinFtNote = 12, MaxFtNote = 107; // C-0 .. B-7
        const int DpcmColumn = 4; // 2A03 の 5 列目
        const int N163WaveSize = Instrument.WaveLength;
        public const int ExpansionVrc6 = 1, ExpansionN163 = 16;
        static readonly FxType[] Carried = { FxType.Arpeggio, FxType.Vibrato, FxType.Duty, FxType.Portamento, FxType.SlideUp, FxType.SlideDown, FxType.VolumeSlide };

        enum FtChip { A03, Vrc6, N163 }

        /// <summary>順序表をたどるあいだの FamiTracker 側の状態。</summary>
        sealed class Playhead
        {
            public float bpm;
            public int uniSpeed, ftSpeed, ftTempo;
            public readonly int[] volume = new int[Song.MaxChannels];
            public readonly int[] instrument = new int[Song.MaxChannels];
            public readonly Dictionary<FxType, Fx>[] fx = new Dictionary<FxType, Fx>[Song.MaxChannels];

            public Playhead()
            {
                for (int c = 0; c < Song.MaxChannels; c++)
                {
                    volume[c] = 15;
                    instrument[c] = -1;
                    fx[c] = new Dictionary<FxType, Fx>();
                }
            }
        }

        /// <summary>FamiTracker の楽器番号の割り当て。2A03 は Song の番号のまま、拡張音源と DPCM は使ったときに後ろへ足す。</summary>
        sealed class InstrumentTable
        {
            public readonly List<(int inst, FtChip chip)> list = new List<(int, FtChip)>();
            readonly Dictionary<(int, FtChip), int> map = new Dictionary<(int, FtChip), int>();
            public int dpcm = -1;
            public int dropped;

            public int Get(int inst, FtChip chip)
            {
                if (inst < 0) return -1;
                if (map.TryGetValue((inst, chip), out int i)) return i;
                if (list.Count >= MaxInstruments)
                {
                    dropped++;
                    return -1;
                }
                i = list.Count;
                map[(inst, chip)] = i;
                list.Add((inst, chip));
                return i;
            }

            /// <summary>DPCM のサンプルを鳴らす楽器（Song には無いので inst = -1 の 2A03 楽器）。</summary>
            public int Dpcm()
            {
                if (dpcm >= 0) return dpcm;
                if (list.Count >= MaxInstruments)
                {
                    dropped++;
                    return -1;
                }
                dpcm = list.Count;
                list.Add((-1, FtChip.A03));
                return dpcm;
            }
        }

        /// <summary>FamiTracker の列の並び。columns[i] はその列に書く Song のチャンネル（2A03 の DPCM 列で曲に DPCM が無ければ -1）。</summary>
        sealed class Layout
        {
            public int[] columns;
            public FtChip[] chips;
            public int expansion, n163;
        }

        static Layout MakeLayout(Song song)
        {
            var cols = new List<int> { 0, 1, 2, 3, -1 };
            var chips = new List<FtChip> { FtChip.A03, FtChip.A03, FtChip.A03, FtChip.A03, FtChip.A03 };
            var l = new Layout();
            if (song.chip == ChipBase.Famicom)
                for (int c = Song.BaseChannels; c < song.Channels; c++)
                {
                    var k = song.Kind(c);
                    if (k == ChannelKind.Dpcm) cols[DpcmColumn] = c;
                    else if (k == ChannelKind.VrcPulse || k == ChannelKind.Saw)
                    {
                        cols.Add(c);
                        chips.Add(FtChip.Vrc6);
                        l.expansion |= ExpansionVrc6;
                    }
                    else if (k == ChannelKind.Wave)
                    {
                        cols.Add(c);
                        chips.Add(FtChip.N163);
                        l.expansion |= ExpansionN163;
                        l.n163++;
                    }
                }
            l.columns = cols.ToArray();
            l.chips = chips.ToArray();
            return l;
        }

        public static string Export(Song song, out FamiTrackerExportReport report)
        {
            report = default;
            var layout = MakeLayout(song);
            var sb = new StringBuilder();
            sb.Append("# FamiTracker text export 0.4.2\n# UniDAW\n\n# Song information\n");
            sb.Append("TITLE           ").Append(Quote(song.title)).Append('\n');
            sb.Append("AUTHOR          ").Append(Quote(song.artist ?? "")).Append("\nCOPYRIGHT       \"\"\n\n# Song comment\nCOMMENT \"\"\n\n");
            sb.Append(F("# Global settings\nMACHINE         0\nFRAMERATE       0\nEXPANSION       {0}\nVIBRATO         1\nSPLIT           32\n\n", layout.expansion));
            if (layout.n163 > 0) sb.Append(F("# Namco 163 global settings\nN163CHANNELS    {0}\n\n", layout.n163));

            // 2A03 の楽器は Song の番号のまま（楽器 i のマクロ番号も i）
            var table = new InstrumentTable();
            for (int i = 0; i < Math.Min(MaxInstruments, song.instruments.Count); i++) table.Get(i, FtChip.A03);

            // 速さ：FamiTracker の行/分 = tempo * 24 / speed、UniDAW は bpm * rowsPerBeat
            int rpb = Math.Max(1, song.rowsPerBeat);
            var head = new Playhead { bpm = song.bpm, uniSpeed = Math.Max(1, song.speed) };
            head.ftSpeed = PickSpeed(song.bpm, rpb, head.uniSpeed);
            head.ftTempo = Tempo(song.bpm, rpb, head.ftSpeed, ref report);
            int startSpeed = head.ftSpeed, startTempo = head.ftTempo;

            int rows = 1;
            foreach (int pi in song.order)
                if (pi >= 0 && pi < song.patterns.Count) rows = Math.Max(rows, Math.Min(256, song.patterns[pi].length)); // FamiTracker の上限

            // フレームごとに列を作り、同じ中身は同じパターン番号にする
            int ncol = layout.columns.Length;
            var channelPats = new List<string[]>[ncol];
            var known = new Dictionary<string, int>[ncol];
            for (int c = 0; c < ncol; c++)
            {
                channelPats[c] = new List<string[]>();
                known[c] = new Dictionary<string, int>();
            }
            var frames = new List<int[]>();
            for (int o = 0; o < song.order.Count; o++)
            {
                int pi = song.order[o];
                if (pi < 0 || pi >= song.patterns.Count) continue;
                var cols = BuildFrame(song, layout, table, song.patterns[pi], song.TransposeAtOrder(o), rows, rpb, head, ref report);
                var frame = new int[ncol];
                for (int c = 0; c < ncol; c++)
                {
                    var key = string.Join("\n", cols[c]);
                    if (!known[c].TryGetValue(key, out int idx))
                    {
                        idx = channelPats[c].Count;
                        known[c][key] = idx;
                        channelPats[c].Add(cols[c]);
                    }
                    frame[c] = idx;
                }
                frames.Add(frame);
            }
            if (frames.Count == 0)
            {
                for (int c = 0; c < ncol; c++) channelPats[c].Add(EmptyRows(rows, FxCount(c)));
                frames.Add(new int[ncol]);
            }
            report.frames = frames.Count;

            WriteInstruments(sb, song, table, layout, ref report);

            sb.Append("# Tracks\n\n");
            sb.Append(F("TRACK {0,3} {1,3} {2,3} ", rows, startSpeed, startTempo)).Append(Quote(song.title)).Append('\n');
            sb.Append("COLUMNS :");
            for (int c = 0; c < ncol; c++) sb.Append(' ').Append(FxCount(c));
            sb.Append("\n\n");
            for (int f = 0; f < frames.Count; f++)
            {
                sb.Append(F("ORDER {0:X2} :", f));
                foreach (int p in frames[f]) sb.Append(F(" {0:X2}", p));
                sb.Append('\n');
            }
            sb.Append('\n');

            int patCount = 0;
            for (int c = 0; c < ncol; c++) patCount = Math.Max(patCount, channelPats[c].Count);
            report.patterns = patCount;
            for (int p = 0; p < patCount; p++)
            {
                sb.Append(F("PATTERN {0:X2}\n", p));
                for (int r = 0; r < rows; r++)
                {
                    sb.Append(F("ROW {0:X2}", r));
                    for (int c = 0; c < ncol; c++)
                        sb.Append(" : ").Append(p < channelPats[c].Count ? channelPats[c][p][r] : EmptyColumn(FxCount(c)));
                    sb.Append('\n');
                }
                sb.Append('\n');
            }
            sb.Append("# End of export\n");
            return sb.ToString();
        }

        static int FxCount(int column) => column == DpcmColumn ? DpcmFxColumns : FxColumns;

        /// <summary>マクロ・DPCM サンプル・楽器の節。</summary>
        static void WriteInstruments(StringBuilder sb, Song song, InstrumentTable table, Layout layout, ref FamiTrackerExportReport report)
        {
            var macros = new StringBuilder();
            var insts = new StringBuilder();
            int n163Slots = Math.Max(1, (128 - 8 * Math.Max(1, layout.n163)) * 2 / N163WaveSize);
            int n163Count = 0;
            for (int k = 0; k < table.list.Count; k++)
            {
                var (i, chip) = table.list[k];
                if (i < 0)
                {
                    insts.Append(F("INST2A03 {0,3} {1,5} {2,3} {3,3} {4,3} {5,3} ", k, -1, -1, -1, -1, -1)).Append(Quote("DPCM")).Append('\n');
                    for (int s = 0; s < Math.Min(DpcmSample.MaxSamples, song.samples?.Count ?? 0); s++)
                    {
                        var smp = song.samples[s];
                        if (smp == null) continue;
                        // KEYDPCM inst octave note sample pitch loop loop_point delta（サンプル n は C-0 + n）
                        insts.Append(F("KEYDPCM {0,3} {1,3} {2,3} {3,3} {4,3} {5,3} {6,5} {7,3}\n", k, s / 12, s % 12, s, Math.Clamp(smp.rate, 0, 15), smp.loop ? 1 : 0, 0, -1));
                    }
                    continue;
                }
                var inst = song.instruments[i] ?? new Instrument();
                string macro = chip == FtChip.A03 ? "MACRO" : chip == FtChip.Vrc6 ? "MACROVRC6" : "MACRON163";
                int vol = WriteMacro(macros, macro, 0, k, inst.volume, v => Math.Clamp(v, 0, 15));
                int arp = WriteMacro(macros, macro, 1, k, inst.arpeggio, v => v);
                int pitch = WriteMacro(macros, macro, 2, k, inst.pitch, v => -v); // FamiTracker は周期の増減（+ で下がる）
                switch (chip)
                {
                    case FtChip.A03:
                    {
                        int duty = WriteMacro(macros, macro, 4, k, inst.duty, v => Math.Clamp(v, 0, 3));
                        insts.Append(F("INST2A03 {0,3} {1,5} {2,3} {3,3} {4,3} {5,3} ", k, vol, arp, pitch, -1, duty)).Append(Quote(inst.name)).Append('\n');
                        break;
                    }
                    case FtChip.Vrc6:
                    {
                        int duty = WriteMacro(macros, macro, 4, k, inst.duty, v => Math.Clamp(v, 0, 7));
                        insts.Append(F("INSTVRC6 {0,3} {1,5} {2,3} {3,3} {4,3} {5,3} ", k, vol, arp, pitch, -1, duty)).Append(Quote(inst.name)).Append('\n');
                        break;
                    }
                    default:
                    {
                        // 波形は 1 つ。楽器ごとに波形 RAM の位置をずらす（同時に鳴る別の楽器と重ならないように）
                        int pos = n163Count++ % n163Slots * N163WaveSize;
                        insts.Append(F("INSTN163 {0,3} {1,5} {2,3} {3,3} {4,3} {5,3} {6,3} {7,3} {8,3} ", k, vol, arp, pitch, -1, -1, N163WaveSize, pos, 1))
                            .Append(Quote(inst.name)).Append('\n');
                        insts.Append(F("N163WAVE {0,3} {1,3} :", k, 0));
                        foreach (int v in inst.PlayWave) insts.Append(' ').Append(Math.Clamp(v, 0, 15).ToString(CultureInfo.InvariantCulture));
                        insts.Append('\n');
                        break;
                    }
                }
            }
            report.instruments = table.list.Count;
            report.droppedInstruments = table.dropped;

            var samples = new StringBuilder();
            if (table.dpcm >= 0)
                for (int s = 0; s < Math.Min(DpcmSample.MaxSamples, song.samples?.Count ?? 0); s++)
                {
                    var smp = song.samples[s];
                    if (smp == null) continue;
                    var data = smp.data ?? Array.Empty<byte>();
                    samples.Append(F("DPCMDEF {0,3} {1,5} ", s, data.Length)).Append(Quote(smp.name)).Append('\n');
                    for (int b = 0; b < data.Length; b += 32)
                    {
                        samples.Append("DPCM :");
                        for (int j = b; j < Math.Min(data.Length, b + 32); j++) samples.Append(F(" {0:X2}", data[j]));
                        samples.Append('\n');
                    }
                    report.samples++;
                }
            sb.Append("# Macros\n").Append(macros).Append("\n# DPCM samples\n").Append(samples).Append("\n# Instruments\n").Append(insts).Append('\n');
        }

        /// <summary>1 フレーム分の列（並びは <see cref="Layout.columns"/>）。DPCM 列にはテンポとフレーム終わりも書く。</summary>
        static string[][] BuildFrame(Song song, Layout layout, InstrumentTable table, Pattern p, int transpose, int rows, int rpb, Playhead head,
            ref FamiTrackerExportReport report)
        {
            int ncol = layout.columns.Length;
            var cols = new string[ncol][];
            for (int c = 0; c < ncol; c++) cols[c] = new string[rows];
            int length = Math.Min(rows, p.length);
            for (int r = 0; r < rows; r++)
            {
                if (r >= length)
                {
                    for (int c = 0; c < ncol; c++) cols[c][r] = EmptyColumn(FxCount(c));
                    continue;
                }
                int oldSpeed = head.ftSpeed, oldTempo = head.ftTempo;
                string dpcmNote = "...", dpcmInst = "..";
                for (int c = 0; c < ncol; c++)
                {
                    int ch = layout.columns[c];
                    if (ch < 0 || ch >= p.tracks.Length) continue;
                    var track = p.tracks[ch];
                    int idx = p.CellIndex(ch, r);
                    var cell = track.cells.Length > 0 ? track.cells[idx] : Cell.Blank;
                    int sounding = cell.HasNote ? InstrumentPlace.SoundingAt(track, idx) : -1;
                    if (c == DpcmColumn) DpcmCell(song, table, cell, rpb, head, ref report, out dpcmNote, out dpcmInst);
                    else cols[c][r] = Column(song, ch, c, layout.chips[c], table, cell, sounding, transpose, rpb, head, ref report);
                }
                var dpcm = new List<string>();
                if (head.ftSpeed != oldSpeed) dpcm.Add(F("F{0:X2}", head.ftSpeed));
                if (head.ftTempo != oldTempo) dpcm.Add(F("F{0:X2}", head.ftTempo));
                if (r == length - 1 && length < rows) dpcm.Add("D00");
                cols[DpcmColumn][r] = Column(dpcmNote, dpcmInst, ".", dpcm, DpcmFxColumns);
                for (int c = 0; c < ncol; c++)
                    if (cols[c][r] == null) cols[c][r] = EmptyColumn(FxCount(c));
            }
            return cols;
        }

        /// <summary>DPCM チャンネルのセル：サンプル n → C-0 + n（DPCM 用の楽器）。BPM 以外のエフェクトは書かない。</summary>
        static void DpcmCell(Song song, InstrumentTable table, Cell cell, int rpb, Playhead head, ref FamiTrackerExportReport report,
            out string note, out string inst)
        {
            note = "...";
            inst = "..";
            if ((cell.HasNote || cell.IsOff) && (cell.probability < 100 || cell.condB > 1)) report.ignoredTriggers++;
            if (cell.HasNote)
            {
                int k = table.Dpcm();
                note = NoteText.Format(MinFtNote + Math.Clamp(cell.note, 0, DpcmSample.MaxSamples - 1), ChannelKind.Pulse);
                if (k >= 0) inst = k.ToString("X2", CultureInfo.InvariantCulture);
            }
            else if (cell.IsOff) note = "---";
            foreach (var f in new[] { cell.fx1, cell.fx2 })
            {
                if (f.IsEmpty) continue;
                if (f.type == FxType.Speed) ApplySpeed(f, rpb, head, ref report);
                else report.skippedFx++;
            }
        }

        static void ApplySpeed(Fx f, int rpb, Playhead head, ref FamiTrackerExportReport report)
        {
            if (f.param == 0) return;
            if (f.param < 0x20) head.uniSpeed = f.param;
            else head.bpm = f.param;
            // UniDAW の speed は tick の細かさだけ。FamiTracker では行の長さも変わるので tempo で埋め合わせる
            if (f.param < 0x20) head.ftSpeed = f.param;
            head.ftTempo = Tempo(head.bpm, rpb, head.ftSpeed, ref report);
        }

        static string Column(Song song, int c, int column, FtChip chip, InstrumentTable table, Cell cell, int sounding, int transpose, int rpb,
            Playhead head, ref FamiTrackerExportReport report)
        {
            var kind = song.Kind(c);
            if ((cell.HasNote || cell.IsOff) && (cell.probability < 100 || cell.condB > 1)) report.ignoredTriggers++;
            // FamiTracker は楽器を持ち越す。鳴る楽器（場所・この音だけ）が持ち越しと違うノートには書き直す（この音だけの後は場所の楽器に戻す）
            if (cell.HasNote && sounding >= 0 && sounding != head.instrument[c]) cell.instrument = sounding;
            if (cell.instrument >= song.instruments.Count) cell.instrument = -1;
            if (cell.instrument >= 0) head.instrument[c] = cell.instrument;

            string note = "...";
            if (cell.HasNote)
            {
                int n = song.TransposeNote(c, cell.note, transpose);
                if (kind == ChannelKind.Noise) note = NoteText.Format(n, kind);
                else
                {
                    if (column == 2) n += 12; // FamiTracker の三角波は書いた音名より 1 オクターブ低く鳴る（GB の Wave もこの列）
                    if (n < MinFtNote || n > MaxFtNote) report.clampedNotes++;
                    note = NoteText.Format(Math.Clamp(n, MinFtNote, MaxFtNote), ChannelKind.Pulse);
                }
            }
            else if (cell.IsOff)
            {
                // リリース点のある楽器は === でリリース、無ければ --- で止める
                var inst = head.instrument[c] >= 0 ? song.GetInstrument(head.instrument[c]) : null;
                note = inst != null && inst.volume.release > 0 ? "===" : "---";
            }

            var fx = new List<string>();
            foreach (var f in new[] { cell.fx1, cell.fx2 })
            {
                if (f.IsEmpty) continue;
                if (f.type == FxType.Speed)
                {
                    ApplySpeed(f, rpb, head, ref report);
                    continue;
                }
                if (f.TryGetMix(out _, out _))
                {
                    report.skippedFx++;
                    continue;
                }
                string t = FxText.Format(f);
                if (f.type == FxType.SweepUp || f.type == FxType.SweepDown) t = (f.type == FxType.SweepUp ? "H" : "I") + t.Substring(1); // FamiTracker のスイープは H / I
                fx.Add(t);
                Remember(head, c, f);
            }

            int volume = cell.volume;
            if (cell.HasNote && !cell.HasFx(FxType.Portamento))
            {
                // UniDAW は発音で音量とエフェクトを戻す。FamiTracker は持ち越すので打ち消す
                if (volume < 0 && head.volume[c] != 15) volume = 15;
                foreach (var type in Carried)
                {
                    if (!head.fx[c].ContainsKey(type) || cell.fx1.type == type || cell.fx2.type == type) continue;
                    if (fx.Count >= FxColumns)
                    {
                        report.skippedFx++;
                        continue;
                    }
                    // デューティは楽器のマクロが無いときの既定値（パルス 50%、VRC6 は 50%（7）、ノイズはロング）に戻す
                    int duty = kind == ChannelKind.Noise ? 0 : kind == ChannelKind.VrcPulse ? 7 : 2;
                    fx.Add(FxText.Format(new Fx(type, type == FxType.Duty ? duty : 0)));
                    head.fx[c].Remove(type);
                }
            }
            if (volume >= 0) head.volume[c] = volume;
            if (fx.Count > FxColumns)
            {
                report.skippedFx += fx.Count - FxColumns;
                fx.RemoveRange(FxColumns, fx.Count - FxColumns);
            }

            int ft = table.Get(cell.instrument, chip);
            string inst2 = ft >= 0 ? ft.ToString("X2", CultureInfo.InvariantCulture) : "..";
            string vol = volume >= 0 ? Math.Clamp(volume, 0, 15).ToString("X", CultureInfo.InvariantCulture) : ".";
            return Column(note, inst2, vol, fx, FxColumns);
        }

        static void Remember(Playhead head, int c, Fx fx)
        {
            if (Array.IndexOf(Carried, fx.type) < 0) return;
            if (fx.type == FxType.SlideUp || fx.type == FxType.SlideDown || fx.type == FxType.Portamento)
            {
                head.fx[c].Remove(FxType.SlideUp);
                head.fx[c].Remove(FxType.SlideDown);
                head.fx[c].Remove(FxType.Portamento);
            }
            bool off = fx.type != FxType.Duty && fx.param == 0;
            if (off) head.fx[c].Remove(fx.type);
            else head.fx[c][fx.type] = fx;
        }

        static string Column(string note, string inst, string vol, List<string> fx, int columns)
        {
            var sb = new StringBuilder();
            sb.Append(note).Append(' ').Append(inst).Append(' ').Append(vol);
            for (int i = 0; i < columns; i++) sb.Append(' ').Append(i < fx.Count ? fx[i] : "...");
            return sb.ToString();
        }

        static string EmptyColumn(int columns) => Column("...", "..", ".", new List<string>(), columns);

        static string[] EmptyRows(int rows, int columns)
        {
            var a = new string[rows];
            for (int r = 0; r < rows; r++) a[r] = EmptyColumn(columns);
            return a;
        }

        /// <summary>マクロを 1 行書いて番号を返す。空なら書かずに -1。リリースは UniDAW の R（手前で保持）→ FamiTracker の R-1。</summary>
        static int WriteMacro(StringBuilder sb, string keyword, int type, int index, Sequence seq, Func<int, int> map)
        {
            if (seq == null || seq.IsEmpty) return -1;
            int n = seq.values.Length;
            int loop = seq.loop >= 0 && seq.loop < n ? seq.loop : -1;
            int release = seq.release >= 1 && seq.release < n ? seq.release - 1 : -1;
            sb.Append(keyword).Append(F(" {0,3} {1,3} {2,3} {3,3} {4,3} :", type, index, loop, release, 0));
            foreach (int v in seq.values) sb.Append(' ').Append(map(v).ToString(CultureInfo.InvariantCulture));
            sb.Append('\n');
            return index;
        }

        /// <summary>tempo が 32〜255 に収まる speed（曲の speed に近いものを優先）。</summary>
        static int PickSpeed(float bpm, int rpb, int speed)
        {
            for (int d = 0; d < 31; d++)
                foreach (int s in new[] { speed - d, speed + d })
                {
                    if (s < 1 || s > 31) continue;
                    double t = bpm * rpb * s / 24.0;
                    if (t >= 32 && t <= 255) return s;
                }
            return speed;
        }

        static int Tempo(float bpm, int rpb, int speed, ref FamiTrackerExportReport report)
        {
            int t = (int)Math.Round(bpm * rpb * speed / 24.0);
            if (t < 32 || t > 255) report.clampedTempo++;
            return Math.Clamp(t, 32, 255);
        }

        static string Quote(string s) => "\"" + (s ?? "").Replace("\"", "\"\"").Replace("\n", " ") + "\"";
        static string F(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);
    }
}
