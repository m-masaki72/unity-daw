using System;
using System.Collections.Generic;

namespace UniDAW
{
    /// <summary>本体の音源。</summary>
    public enum ChipBase { Famicom, GameBoy }

    /// <summary>FC の拡張音源（カートリッジ側の音源）。</summary>
    public enum ChipExpansion { None, Vrc6, N163 }

    /// <summary>
    /// 曲の音源構成とチャンネルの並び。
    /// 先頭 4 チャンネル（矩形波 2・三角波（GB は波形メモリ）・ノイズ）は固定で、続けて DPCM、拡張音源が並ぶ。
    /// 構成を変えると <see cref="SetChips"/> が「スロット」（音源の中の位置）でトラックとミキサーを付け替えるので、
    /// DPCM を外して戻しても拡張音源のトラックは消えない（外したチャンネルの中身は捨てる）。
    /// </summary>
    public partial class Song
    {
        /// <summary>どの構成でも先頭にある 4 チャンネル。</summary>
        public const int BaseChannels = 4;
        /// <summary>チャンネル数の上限（エンジン・ミキサーの配列の大きさ）。</summary>
        public const int MaxChannels = 16;
        public const int MaxN163Channels = 8;

        // スロット：0-3 本体、4 DPCM、5-7 VRC6（矩形波 2・ノコギリ波）、8-15 N163
        const int SlotDpcm = 4, SlotVrc6 = 5, SlotN163 = 8;

        public ChipBase chip;
        /// <summary>FC の DPCM（サンプル）チャンネルを使う。</summary>
        public bool dpcm;
        public ChipExpansion expansion;
        /// <summary>N163 のチャンネル数（1-8）。</summary>
        public int n163Channels = 4;
        /// <summary>DPCM のサンプル（ノート番号 = 添字）。</summary>
        public List<DpcmSample> samples = new List<DpcmSample>();

        public DpcmSample GetSample(int index)
        {
            var s = samples;
            return s != null && index >= 0 && index < s.Count ? s[index] : null;
        }

        bool HasDpcm => chip == ChipBase.Famicom && dpcm;
        ChipExpansion Expansion => chip == ChipBase.Famicom ? expansion : ChipExpansion.None;
        int ExpansionChannels => Expansion == ChipExpansion.Vrc6 ? 3
            : Expansion == ChipExpansion.N163 ? Math.Max(1, Math.Min(MaxN163Channels, n163Channels)) : 0;

        /// <summary>この曲のチャンネル数。</summary>
        public int Channels => BaseChannels + (HasDpcm ? 1 : 0) + ExpansionChannels;

        /// <summary>FC 実機準拠の丸めを掛けるか（GB では掛けない）。</summary>
        public bool NesHardware => hardwareAccurate && chip == ChipBase.Famicom;

        /// <summary>波形メモリのチャンネル（GB の Wave・N163）があるか。楽器エディタが波形の欄を出すのに使う。</summary>
        public bool HasWaveChannel
        {
            get
            {
                for (int c = 0; c < Channels; c++)
                    if (Kind(c) == ChannelKind.Wave) return true;
                return false;
            }
        }

        /// <summary>チャンネルの音源内の位置（範囲外は -1）。</summary>
        int Slot(int ch)
        {
            if (ch < 0 || ch >= Channels) return -1;
            if (ch < BaseChannels) return ch;
            int i = ch - BaseChannels;
            if (HasDpcm)
            {
                if (i == 0) return SlotDpcm;
                i--;
            }
            return (Expansion == ChipExpansion.Vrc6 ? SlotVrc6 : SlotN163) + i;
        }

        /// <summary>FC 本体の 4 チャンネルの種類（MIDI・FamiTracker の取り込み用）。</summary>
        public static ChannelKind BaseKind(int ch) => ch == 2 ? ChannelKind.Triangle : ch == 3 ? ChannelKind.Noise : ChannelKind.Pulse;

        /// <summary>チャンネルの種類（範囲外は矩形波）。オーディオスレッドからも読むのでアロケーションしない。</summary>
        public ChannelKind Kind(int ch)
        {
            int s = Slot(ch);
            switch (s)
            {
                case 2: return chip == ChipBase.GameBoy ? ChannelKind.Wave : ChannelKind.Triangle;
                case 3: return ChannelKind.Noise;
                case SlotDpcm: return ChannelKind.Dpcm;
                case SlotVrc6:
                case SlotVrc6 + 1: return ChannelKind.VrcPulse;
                case SlotVrc6 + 2: return ChannelKind.Saw;
                default: return s >= SlotN163 ? ChannelKind.Wave : ChannelKind.Pulse;
            }
        }

        /// <summary>チャンネルの表示名。</summary>
        public string ChannelName(int ch)
        {
            int s = Slot(ch);
            switch (s)
            {
                case 0: return "Pulse 1";
                case 1: return "Pulse 2";
                case 2: return chip == ChipBase.GameBoy ? "Wave" : "Triangle";
                case 3: return "Noise";
                case SlotDpcm: return "DPCM";
                case SlotVrc6: return "VRC6 P1";
                case SlotVrc6 + 1: return "VRC6 P2";
                case SlotVrc6 + 2: return "Saw";
                default: return s >= SlotN163 ? $"N163 {s - SlotN163 + 1}" : $"Ch {ch + 1}";
            }
        }

        /// <summary>チャンネルの役割（指定が無ければ <see cref="AutoRole"/>）。</summary>
        public TrackRole Role(int ch)
        {
            var r = roles != null && ch >= 0 && ch < roles.Count ? roles[ch] : TrackRole.Auto;
            return r == TrackRole.Auto ? AutoRole(ch) : r;
        }

        /// <summary>チャンネルの役割を指定しているか（Auto でないか）。</summary>
        public bool HasRole(int ch) => roles != null && ch >= 0 && ch < roles.Count && roles[ch] != TrackRole.Auto;

        /// <summary>種類と位置から決める既定の役割（ノイズ・DPCM はリズム、三角波・GB の波形はベース、Pulse 1 はメロディ、Pulse 2 はサブ、拡張音源は伴奏）。</summary>
        public TrackRole AutoRole(int ch)
        {
            switch (Kind(ch))
            {
                case ChannelKind.Noise:
                case ChannelKind.Dpcm: return TrackRole.Rhythm;
                case ChannelKind.Triangle: return TrackRole.Bass;
            }
            int s = Slot(ch);
            if (s == 2) return TrackRole.Bass; // GB の波形チャンネル
            if (s == 0) return TrackRole.Melody;
            if (s == 1) return TrackRole.Sub;
            return TrackRole.Accomp;
        }

        /// <summary>役割 r の最初のチャンネル（pitched なら音程のあるチャンネル、kind を渡せばその種類だけ）。無ければ -1。</summary>
        public int FindRole(TrackRole r, ChannelKind? kind = null, bool pitched = false)
        {
            for (int c = 0; c < Channels; c++)
                if (Role(c) == r && (kind == null || Kind(c) == kind) && (!pitched || IsPitched(c))) return c;
            return -1;
        }

        /// <summary>全チャンネルの表示名。</summary>
        public string[] ChannelNameList()
        {
            var a = new string[Channels];
            for (int c = 0; c < a.Length; c++) a[c] = ChannelName(c);
            return a;
        }

        /// <summary>ノートが音程か（ノイズ・DPCM は番号なので移調・スケール補正しない）。</summary>
        public bool IsPitched(int ch) => Kind(ch).IsPitched();
        public bool IsDrum(int ch) => Kind(ch).IsDrum();

        /// <summary>
        /// その楽器でチャンネルが鳴らす波形の種類。音程のあるチャンネルで楽器が波形を指定していればそれ、
        /// それ以外はチャンネルの種類。「FC 実機準拠」では実機にない鳴らし方をしないので、いつもチャンネルの種類
        /// （波形メモリのチャンネルは <see cref="Instrument.PlayWave"/> で楽器の種類の形を鳴らす）。
        /// オーディオスレッドから読むのでアロケーションしない。
        /// </summary>
        public ChannelKind VoiceKind(int ch, Instrument inst)
        {
            var k = Kind(ch);
            if (inst == null || inst.voice == InstrumentVoice.Track || !k.IsPitched() || NesHardware) return k;
            return inst.voice.ToKind() ?? k;
        }

        /// <summary>
        /// 実機にない鳴らし方（楽器の波形の指定でチャンネルの種類を替える）を使っているか。
        /// 使っていると NSF・FamiTracker には書き出せない。
        /// </summary>
        public bool HasFreeVoices()
        {
            if (NesHardware || order == null) return false;
            foreach (int pi in order)
            {
                var p = GetPattern(pi);
                if (p == null) continue;
                for (int c = 0; c < Channels && c < p.tracks.Length; c++)
                {
                    if (!IsPitched(c)) continue;
                    var k = Kind(c);
                    var cells = p.tracks[c].cells;
                    int tl = Math.Min(p.TrackLength(c), cells.Length);
                    for (int i = 0; i < tl; i++)
                        if (cells[i].instrument >= 0 && VoiceKind(c, GetInstrument(cells[i].instrument)) != k) return true;
                }
            }
            return false;
        }

        /// <summary>チャンネル ch のノートを移調（ノイズ・DPCM は番号なので移調しない）。再生と書き出しで共用。</summary>
        public int TransposeNote(int ch, int note, int transpose) =>
            transpose == 0 || !IsPitched(ch) ? note : Math.Max(0, Math.Min(127, note + transpose));

        /// <summary>音源構成を変え、トラックとミキサーをスロットで付け替える。</summary>
        public void SetChips(ChipBase chip, bool dpcm, ChipExpansion expansion, int n163Channels)
        {
            var old = SlotList();
            this.chip = chip;
            this.dpcm = dpcm;
            this.expansion = expansion;
            this.n163Channels = Math.Max(1, Math.Min(MaxN163Channels, n163Channels));
            if (HasDpcm && (samples == null || samples.Count == 0)) samples = Dpcm.BuiltInKit();
            var now = SlotList();
            var map = new int[now.Length];
            for (int c = 0; c < now.Length; c++) map[c] = Array.IndexOf(old, now[c]);

            foreach (var p in patterns)
            {
                var t = new Track[now.Length];
                for (int c = 0; c < t.Length; c++)
                    t[c] = map[c] >= 0 && map[c] < p.tracks.Length ? p.tracks[map[c]] : new Track(p.length);
                p.tracks = t;
            }
            var mix = new List<ChannelMix>();
            for (int c = 0; c < now.Length; c++)
                mix.Add(map[c] >= 0 && map[c] < mixer.Count ? mixer[map[c]] : new ChannelMix());
            mixer = mix;
            var role = new List<TrackRole>();
            for (int c = 0; c < now.Length; c++)
                role.Add(roles != null && map[c] >= 0 && map[c] < roles.Count ? roles[map[c]] : TrackRole.Auto);
            roles = role;
            effects.sidechainSource = Math.Max(0, Array.IndexOf(now, old[Math.Min(old.Length - 1, Math.Max(0, effects.sidechainSource))]));
            Validate();
        }

        int[] SlotList()
        {
            var a = new int[Channels];
            for (int c = 0; c < a.Length; c++) a[c] = Slot(c);
            return a;
        }
    }

    public static class ChannelKindExt
    {
        /// <summary>ノートが音程か（ノイズはピッチ番号、DPCM はサンプル番号）。</summary>
        public static bool IsPitched(this ChannelKind k) => k != ChannelKind.Noise && k != ChannelKind.Dpcm;

        /// <summary>ドラムキットとして書くチャンネルか（AI はノートを GM ドラム番号で扱う）。</summary>
        public static bool IsDrum(this ChannelKind k) => k == ChannelKind.Noise;
    }
}
