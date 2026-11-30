using System;
using System.Collections.Generic;

namespace UniDAW.Midi
{
    /// <summary>Song → Standard MIDI File（順序表を1周展開。順序表トランスポーズと Gxx ディレイは反映、他のエフェクト・確率・条件は無視）。</summary>
    public static class SongToMidi
    {
        /// <summary>ノイズのピッチ → GM ドラム番号（DrumMap の逆の近似）。</summary>
        public static int NoiseToGm(int pitch, int instrument)
        {
            if (instrument == Song.InstKick) return 36;
            if (instrument == Song.InstSnare) return pitch < 8 ? 45 : 38;
            if (instrument == Song.InstCrash) return 49;
            if (instrument == Song.InstHat) return pitch >= 14 ? 42 : 51;
            if (pitch < 6) return 36;
            if (pitch < 12) return 38;
            return 42;
        }

        /// <summary>波形の種類 → GM の音色（矩形波 80 Square Lead・ノコギリ波 81 Saw Lead・三角波 79 Ocarina・波形メモリ 82 Calliope）。</summary>
        public static int ProgramOf(ChannelKind k)
        {
            switch (k)
            {
                case ChannelKind.Saw: return 81;
                case ChannelKind.Triangle: return 79;
                case ChannelKind.Wave: return 82;
                default: return 80;
            }
        }

        /// <summary>GM の音色 → 楽器の波形の種類（<see cref="ProgramOf"/> の逆。それ以外はトラックに従う）。</summary>
        public static InstrumentVoice VoiceOfProgram(int program)
        {
            switch (program)
            {
                case 80: return InstrumentVoice.Pulse;
                case 81: return InstrumentVoice.Saw;
                case 79: return InstrumentVoice.Triangle;
                case 82: return InstrumentVoice.Wave;
                default: return InstrumentVoice.Track;
            }
        }

        public static byte[] Export(Song song, int division = 480)
        {
            if (song == null) throw new ArgumentNullException(nameof(song));
            song.Validate();
            int rpb = Math.Max(1, song.rowsPerBeat);
            // 1 行の tick が整数になるよう division を rpb の倍数に切り上げる（端数切り捨てによるテンポずれ防止）
            if (division % rpb != 0) division = (division / rpb + 1) * rpb;
            int ticksPerRow = division / rpb;

            var tracks = new List<SmfWriter.TrackData>();
            var open = new MidiNote?[song.Channels];
            var lastInst = new int[song.Channels];
            var lastProgram = new int[song.Channels];
            for (int c = 0; c < song.Channels; c++)
            {
                tracks.Add(new SmfWriter.TrackData { name = song.ChannelName(c) });
                lastInst[c] = -1;
                lastProgram[c] = -1;
            }

            long tick = 0;
            int speed = Math.Max(1, song.speed);
            for (int oi = 0; oi < song.order.Count; oi++)
            {
                var p = song.GetPattern(song.order[oi]);
                if (p == null) continue;
                int transpose = song.TransposeAtOrder(oi);
                for (int row = 0; row < p.length; row++, tick += ticksPerRow)
                {
                    for (int c = 0; c < song.Channels; c++)
                    {
                        int idx = p.CellIndex(c, row);
                        var cell = p.tracks[c].cells[idx];
                        if (cell.HasNote) lastInst[c] = InstrumentPlace.SoundingAt(p.tracks[c], idx); // 鳴る楽器は場所で決まる
                        if (!cell.HasNote && !cell.IsOff) continue;
                        int delay = cell.DelayTicks(speed);
                        if (delay < 0) continue;
                        long at = tick + (long)ticksPerRow * delay / speed;
                        Close(tracks[c], ref open[c], at);
                        if (cell.IsOff) continue;
                        bool noise = !song.IsPitched(c);
                        int vol = cell.volume >= 0 ? cell.volume : 15;
                        open[c] = new MidiNote
                        {
                            channel = noise ? 9 : c < 9 ? c : Math.Min(15, c + 1),
                            note = noise ? NoiseToGm(cell.note, lastInst[c]) : song.TransposeNote(c, cell.note, transpose),
                            velocity = Math.Max(1, Math.Min(127, (int)Math.Round(vol / 15.0 * 127))),
                            startTick = at,
                        };
                        // 楽器の波形の種類が替わったら Program Change（ドラムは書かない）
                        int program = noise ? -1 : ProgramOf(song.VoiceKind(c, song.GetInstrument(lastInst[c])));
                        if (program >= 0 && program != lastProgram[c])
                        {
                            tracks[c].programs.Add((at, open[c].Value.channel, program));
                            lastProgram[c] = program;
                        }
                        if (noise)
                        {
                            // ドラムは短く
                            Close(tracks[c], ref open[c], at + Math.Max(1, ticksPerRow / 2));
                        }
                    }
                }
            }
            for (int c = 0; c < song.Channels; c++) Close(tracks[c], ref open[c], tick);
            return SmfWriter.Write(tracks, song.bpm, division);
        }

        static void Close(SmfWriter.TrackData t, ref MidiNote? n, long tick)
        {
            if (!n.HasValue) return;
            var v = n.Value;
            v.endTick = Math.Max(v.startTick + 1, tick);
            t.notes.Add(v);
            n = null;
        }
    }
}
