using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UniDAW
{
    /// <summary>FamiTracker 書き出しの結果（表せずに落とした要素の数など）。</summary>
    public struct FamiTrackerExportReport
    {
        public int frames, patterns, instruments, skippedFx, clampedNotes, clampedTempo, ignoredTriggers;

        public override string ToString() =>
            $"{frames} frames, {patterns} patterns, {instruments} instruments" +
            (skippedFx > 0 ? Loc.T($", 書けないエフェクト {skippedFx}", $", unsupported fx {skippedFx}") : "") +
            (clampedNotes > 0 ? Loc.T($", 音域外のノート {clampedNotes}", $", out-of-range notes {clampedNotes}") : "") +
            (clampedTempo > 0 ? Loc.T($", 範囲外テンポ {clampedTempo}", $", out-of-range tempo {clampedTempo}") : "") +
            (ignoredTriggers > 0 ? Loc.T($", 確率・条件トリガー {ignoredTriggers}（常に鳴る）", $", chance/condition triggers {ignoredTriggers} (always play)") : "");
    }

    /// <summary>
    /// Song を FamiTracker / 0CC-FamiTracker の「Import text」で読める .txt にする（<see cref="FamiTrackerImport"/> の逆）。
    /// 順序表の順にたどり、鳴り方を合わせるため次を変換する：
    /// ・UniDAW は発音で音量とエフェクト（0 1 2 3 4 A V）を戻すが FamiTracker は持ち越すので、ノートの行で打ち消す
    /// ・BPM / speed は FamiTracker の tempo / speed に直し、DPCM 列に Fxx で書く（UniDAW の speed は行の長さを変えない）
    /// ・三角波は 1 オクターブ上げて書く、トランスポーズは音名に焼き込む
    /// ・パターンの長さは揃えて、短いものは DPCM 列の D00 で終える。チャンネルごとのループ長は展開する
    /// ・ミキサー系（L M H D）・確率・条件トリガーは書けないので落とす
    /// </summary>
    public static class FamiTrackerExport
    {
        const int FxColumns = 4; // 2 つは曲のエフェクト、残りは持ち越しの打ち消し
        const int DpcmFxColumns = 3; // tempo / speed / D00
        const int MaxInstruments = 64;
        const int MinFtNote = 12, MaxFtNote = 107; // C-0 .. B-7
        static readonly FxType[] Carried = { FxType.Arpeggio, FxType.Vibrato, FxType.Duty, FxType.Portamento, FxType.SlideUp, FxType.SlideDown, FxType.VolumeSlide };

        /// <summary>順序表をたどるあいだの FamiTracker 側の状態。</summary>
        sealed class Playhead
        {
            public float bpm;
            public int uniSpeed, ftSpeed, ftTempo;
            public readonly int[] volume = { 15, 15, 15, 15 };
            public readonly int[] instrument = { -1, -1, -1, -1 };
            public readonly Dictionary<FxType, Fx>[] fx =
                { new Dictionary<FxType, Fx>(), new Dictionary<FxType, Fx>(), new Dictionary<FxType, Fx>(), new Dictionary<FxType, Fx>() };
        }

        public static string Export(Song song, out FamiTrackerExportReport report)
        {
            report = default;
            var sb = new StringBuilder();
            sb.Append("# FamiTracker text export 0.4.2\n# UniDAW\n\n# Song information\n");
            sb.Append("TITLE           ").Append(Quote(song.title)).Append('\n');
            sb.Append("AUTHOR          ").Append(Quote(song.artist ?? "")).Append("\nCOPYRIGHT       \"\"\n\n# Song comment\nCOMMENT \"\"\n\n");
            sb.Append("# Global settings\nMACHINE         0\nFRAMERATE       0\nEXPANSION       0\nVIBRATO         1\nSPLIT           32\n\n");

            // マクロと楽器（楽器 i のマクロ番号は i）
            int instCount = Math.Min(MaxInstruments, song.instruments.Count);
            report.instruments = instCount;
            var macros = new StringBuilder();
            var insts = new StringBuilder();
            for (int i = 0; i < instCount; i++)
            {
                var inst = song.instruments[i] ?? new Instrument();
                int vol = WriteMacro(macros, 0, i, inst.volume, v => Math.Clamp(v, 0, 15));
                int arp = WriteMacro(macros, 1, i, inst.arpeggio, v => v);
                int pitch = WriteMacro(macros, 2, i, inst.pitch, v => -v); // FamiTracker は周期の増減（+ で下がる）
                int duty = WriteMacro(macros, 4, i, inst.duty, v => Math.Clamp(v, 0, 3));
                insts.Append(F("INST2A03 {0,3} {1,5} {2,3} {3,3} {4,3} {5,3} ", i, vol, arp, pitch, -1, duty)).Append(Quote(inst.name)).Append('\n');
            }
            sb.Append("# Macros\n").Append(macros).Append("\n# DPCM samples\n\n# Instruments\n").Append(insts).Append('\n');

            // 速さ：FamiTracker の行/分 = tempo * 24 / speed、UniDAW は bpm * rowsPerBeat
            int rpb = Math.Max(1, song.rowsPerBeat);
            var head = new Playhead { bpm = song.bpm, uniSpeed = Math.Max(1, song.speed) };
            head.ftSpeed = PickSpeed(song.bpm, rpb, head.uniSpeed);
            head.ftTempo = Tempo(song.bpm, rpb, head.ftSpeed, ref report);
            int startSpeed = head.ftSpeed, startTempo = head.ftTempo;

            int rows = 1;
            foreach (int pi in song.order)
                if (pi >= 0 && pi < song.patterns.Count) rows = Math.Max(rows, Math.Min(Pattern.MaxRows, song.patterns[pi].length));

            // フレームごとにチャンネルの列を作り、同じ中身は同じパターン番号にする
            var channelPats = new List<string[]>[Song.BaseChannels + 1];
            var known = new Dictionary<string, int>[Song.BaseChannels + 1];
            for (int c = 0; c <= Song.BaseChannels; c++)
            {
                channelPats[c] = new List<string[]>();
                known[c] = new Dictionary<string, int>();
            }
            var frames = new List<int[]>();
            for (int o = 0; o < song.order.Count; o++)
            {
                int pi = song.order[o];
                if (pi < 0 || pi >= song.patterns.Count) continue;
                var cols = BuildFrame(song, song.patterns[pi], song.TransposeAtOrder(o), rows, rpb, head, ref report);
                var frame = new int[Song.BaseChannels + 1];
                for (int c = 0; c <= Song.BaseChannels; c++)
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
                var empty = new string[rows];
                for (int r = 0; r < rows; r++) empty[r] = EmptyColumn(FxColumns);
                for (int c = 0; c <= Song.BaseChannels; c++) channelPats[c].Add(c < Song.BaseChannels ? empty : DpcmEmpty(rows));
                frames.Add(new int[Song.BaseChannels + 1]);
            }
            report.frames = frames.Count;

            sb.Append("# Tracks\n\n");
            sb.Append(F("TRACK {0,3} {1,3} {2,3} ", rows, startSpeed, startTempo)).Append(Quote(song.title)).Append('\n');
            sb.Append(F("COLUMNS : {0} {0} {0} {0} {1}\n\n", FxColumns, DpcmFxColumns));
            for (int f = 0; f < frames.Count; f++)
            {
                sb.Append(F("ORDER {0:X2} :", f));
                foreach (int p in frames[f]) sb.Append(F(" {0:X2}", p));
                sb.Append('\n');
            }
            sb.Append('\n');

            int patCount = 0;
            for (int c = 0; c <= Song.BaseChannels; c++) patCount = Math.Max(patCount, channelPats[c].Count);
            report.patterns = patCount;
            for (int p = 0; p < patCount; p++)
            {
                sb.Append(F("PATTERN {0:X2}\n", p));
                for (int r = 0; r < rows; r++)
                {
                    sb.Append(F("ROW {0:X2}", r));
                    for (int c = 0; c <= Song.BaseChannels; c++)
                    {
                        string text = p < channelPats[c].Count ? channelPats[c][p][r] : c < Song.BaseChannels ? EmptyColumn(FxColumns) : EmptyColumn(DpcmFxColumns);
                        sb.Append(" : ").Append(text);
                    }
                    sb.Append('\n');
                }
                sb.Append('\n');
            }
            sb.Append("# End of export\n");
            return sb.ToString();
        }

        /// <summary>1 フレーム分。[0..3] が 2A03 の各チャンネル、[4] が DPCM（テンポとフレーム終わり）。</summary>
        static string[][] BuildFrame(Song song, Pattern p, int transpose, int rows, int rpb, Playhead head, ref FamiTrackerExportReport report)
        {
            var cols = new string[Song.BaseChannels + 1][];
            for (int c = 0; c <= Song.BaseChannels; c++) cols[c] = new string[rows];
            int length = Math.Min(rows, p.length);
            for (int r = 0; r < rows; r++)
            {
                if (r >= length)
                {
                    for (int c = 0; c < Song.BaseChannels; c++) cols[c][r] = EmptyColumn(FxColumns);
                    cols[Song.BaseChannels][r] = EmptyColumn(DpcmFxColumns);
                    continue;
                }
                var dpcm = new List<string>();
                int oldSpeed = head.ftSpeed, oldTempo = head.ftTempo;
                for (int c = 0; c < Song.BaseChannels; c++)
                {
                    var track = p.tracks[c];
                    var cell = track.cells.Length > 0 ? track.cells[p.CellIndex(c, r)] : Cell.Blank;
                    cols[c][r] = Column(song, c, cell, transpose, rpb, head, ref report);
                }
                if (head.ftSpeed != oldSpeed) dpcm.Add(F("F{0:X2}", head.ftSpeed));
                if (head.ftTempo != oldTempo) dpcm.Add(F("F{0:X2}", head.ftTempo));
                if (r == length - 1 && length < rows) dpcm.Add("D00");
                cols[Song.BaseChannels][r] = Column("...", "..", ".", dpcm, DpcmFxColumns);
            }
            return cols;
        }

        static string Column(Song song, int c, Cell cell, int transpose, int rpb, Playhead head, ref FamiTrackerExportReport report)
        {
            var kind = song.Kind(c);
            if ((cell.HasNote || cell.IsOff) && (cell.probability < 100 || cell.condB > 1)) report.ignoredTriggers++;
            if (cell.instrument >= MaxInstruments) cell.instrument = -1;
            if (cell.instrument >= 0) head.instrument[c] = cell.instrument;

            string note = "...";
            if (cell.HasNote)
            {
                int n = song.TransposeNote(c, cell.note, transpose);
                if (kind == ChannelKind.Noise) note = NoteText.Format(n, kind);
                else
                {
                    if (kind == ChannelKind.Triangle) n += 12; // FamiTracker の三角波は書いた音名より 1 オクターブ低く鳴る
                    if (n < MinFtNote || n > MaxFtNote) report.clampedNotes++;
                    note = NoteText.Format(Math.Clamp(n, MinFtNote, MaxFtNote), kind);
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
                    if (f.param == 0) continue;
                    if (f.param < 0x20) head.uniSpeed = f.param;
                    else head.bpm = f.param;
                    // UniDAW の speed は tick の細かさだけ。FamiTracker では行の長さも変わるので tempo で埋め合わせる
                    if (f.param < 0x20) head.ftSpeed = f.param;
                    head.ftTempo = Tempo(head.bpm, rpb, head.ftSpeed, ref report);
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
                    // デューティは楽器のマクロが無いときの既定値（パルス 50%、ノイズはロング）に戻す
                    var reset = new Fx(type, type == FxType.Duty && kind != ChannelKind.Noise ? 2 : 0);
                    fx.Add(FxText.Format(reset));
                    head.fx[c].Remove(type);
                }
            }
            if (volume >= 0) head.volume[c] = volume;
            if (fx.Count > FxColumns)
            {
                report.skippedFx += fx.Count - FxColumns;
                fx.RemoveRange(FxColumns, fx.Count - FxColumns);
            }

            string inst2 = cell.instrument >= 0 ? cell.instrument.ToString("X2", CultureInfo.InvariantCulture) : "..";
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

        static string[] DpcmEmpty(int rows)
        {
            var a = new string[rows];
            for (int r = 0; r < rows; r++) a[r] = EmptyColumn(DpcmFxColumns);
            return a;
        }

        /// <summary>マクロを 1 行書いて番号を返す。空なら書かずに -1。リリースは UniDAW の R（手前で保持）→ FamiTracker の R-1。</summary>
        static int WriteMacro(StringBuilder sb, int type, int index, Sequence seq, Func<int, int> map)
        {
            if (seq == null || seq.IsEmpty) return -1;
            int n = seq.values.Length;
            int loop = seq.loop >= 0 && seq.loop < n ? seq.loop : -1;
            int release = seq.release >= 1 && seq.release < n ? seq.release - 1 : -1;
            sb.Append(F("MACRO {0,7} {1,3} {2,3} {3,3} {4,3} :", type, index, loop, release, 0));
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
