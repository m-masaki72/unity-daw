using System;

namespace UniDAW
{
    /// <summary>
    /// FC（2A03 APU、NTSC）の実機の値：周期レジスタ・4 ビット音量・非線形 DAC。
    /// 「実機準拠」モード（<see cref="Song.hardwareAccurate"/>）で発振器に掛ける。値は NESdev Wiki の APU の仕様に従う。
    /// </summary>
    public static class NesApu
    {
        public const double CpuClock = 1789773.0;
        /// <summary>周期レジスタは 11 ビット。</summary>
        public const int MaxPeriod = 0x7FF;
        /// <summary>これより短い周期の矩形波は実機では鳴らない（スイープユニットが止める）。</summary>
        public const int PulseMinPeriod = 8;
        /// <summary>これより短い周期の三角波は超音波になるので鳴らさない。</summary>
        public const int TriangleMinPeriod = 2;

        /// <summary>矩形波の周期レジスタ（f = CPU / (16 (t + 1))）。</summary>
        public static int PulsePeriod(double hz) => Period(hz, 16);
        /// <summary>三角波の周期レジスタ（f = CPU / (32 (t + 1))）。</summary>
        public static int TrianglePeriod(double hz) => Period(hz, 32);
        /// <summary>VRC6 の周期レジスタは 12 ビット。</summary>
        public const int Vrc6MaxPeriod = 0xFFF;
        /// <summary>VRC6 の矩形波（f = CPU / (16 (t + 1))）。</summary>
        public static int Vrc6PulsePeriod(double hz) => Period(hz, 16, Vrc6MaxPeriod);
        /// <summary>VRC6 のノコギリ波（f = CPU / (14 (t + 1))）。</summary>
        public static int SawPeriod(double hz) => Period(hz, 14, Vrc6MaxPeriod);
        public static double PulseHz(int period) => CpuClock / (16.0 * (period + 1));
        public static double TriangleHz(int period) => CpuClock / (32.0 * (period + 1));
        public static double SawHz(int period) => CpuClock / (14.0 * (period + 1));

        /// <summary>
        /// その音が実機の周期レジスタに収まるか：-1 = 低すぎる（11 ビットに入らず頭打ち）、1 = 高すぎる（鳴らない）、0 = 鳴る。
        /// 矩形波は約 54.6 Hz〜12.4 kHz、三角波は約 27.3 Hz〜18.6 kHz。VRC6 は 12 ビットで、矩形波は約 27.3 Hz、ノコギリ波は約 31.2 Hz まで下がる。
        /// ノイズ・DPCM・波形メモリはいつも 0。
        /// </summary>
        public static int NoteRange(ChannelKind kind, double midi)
        {
            int div, max, min;
            switch (kind)
            {
                case ChannelKind.Pulse: div = 16; max = MaxPeriod; min = PulseMinPeriod; break;
                case ChannelKind.Triangle: div = 32; max = MaxPeriod; min = TriangleMinPeriod; break;
                case ChannelKind.VrcPulse: div = 16; max = Vrc6MaxPeriod; min = 1; break;
                case ChannelKind.Saw: div = 14; max = Vrc6MaxPeriod; min = 1; break;
                default: return 0;
            }
            double raw = Math.Round(CpuClock / (div * NoteText.MidiToHz(midi))) - 1;
            if (raw > max) return -1;
            return raw < min ? 1 : 0;
        }

        /// <summary>
        /// 矩形波のスイープ（半フレーム = 1/120 秒の (速さ+1) 回ごとに周期 t を t ± (t >> シフト) にする）を、
        /// 1 tick（1/60 秒）あたりの音程の変化（半音、上が正）に直す。シフト 0 は実機でも動かないので 0。
        /// </summary>
        public static float SweepPerTick(int speed, int shift, bool up)
        {
            if (shift <= 0) return 0;
            double r = Math.Pow(2, -Math.Min(7, shift));
            double perStep = up ? -12 * Math.Log(1 - r, 2) : -12 * Math.Log(1 + r, 2);
            return (float)(perStep * 2.0 / (Math.Clamp(speed, 0, 7) + 1));
        }

        static int Period(double hz, int div, int max = MaxPeriod) =>
            hz <= 0 ? max : (int)Math.Max(0, Math.Min(max, Math.Round(CpuClock / (div * hz)) - 1));

        /// <summary>
        /// 実機に書く音量：チャンネル音量 × 音色の音量（各 0-15）を 4 ビットに丸める。
        /// どちらも 0 でなければ最低 1 は残す（FamiTracker と同じ）。
        /// </summary>
        public static int Volume(int channel, int envelope)
        {
            channel = Math.Clamp(channel, 0, 15);
            envelope = Math.Clamp(envelope, 0, 15);
            int v = channel * envelope / 15;
            return v == 0 && channel > 0 && envelope > 0 ? 1 : v;
        }

        static readonly float[] pulseLevel = Table(n => PulseDac(n));
        static readonly float[] noiseLevel = Table(n => TndDac(0, n));
        static readonly float[] triangleLevel = Table(n => TndDac(n, 0));

        /// <summary>矩形波の音量 0-15 → 振幅（15 = 1）。DAC の非線形で小さい音量が少し大きめに出る。</summary>
        public static float PulseLevel(int volume) => pulseLevel[Math.Clamp(volume, 0, 15)];
        /// <summary>ノイズの音量 0-15 → 振幅（15 = 1）。</summary>
        public static float NoiseLevel(int volume) => noiseLevel[Math.Clamp(volume, 0, 15)];
        /// <summary>三角波の段 0-15 → 出力（0..1）。DAC の非線形で波形がわずかに歪む。</summary>
        public static float TriangleLevel(int step) => triangleLevel[Math.Clamp(step, 0, 15)];

        static double PulseDac(int n) => n <= 0 ? 0 : 95.88 / (8128.0 / n + 100);

        static double TndDac(int triangle, int noise)
        {
            double x = triangle / 8227.0 + noise / 12241.0;
            return x <= 0 ? 0 : 159.79 / (1 / x + 100);
        }

        static float[] Table(Func<int, double> dac)
        {
            var t = new float[16];
            double full = dac(15);
            for (int i = 0; i < 16; i++) t[i] = (float)(dac(i) / full);
            return t;
        }
    }
}
