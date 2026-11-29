using System;
using System.Collections.Generic;

namespace UniDAW
{
    /// <summary>DPCM の符号化・復号と内蔵のドラムサンプル。値は NESdev Wiki の APU DMC（NTSC）に従う。</summary>
    public static class Dpcm
    {
        /// <summary>レート 0-15 の 1 ビットあたりの CPU サイクル。</summary>
        public static readonly int[] RatePeriods = { 428, 380, 340, 320, 286, 254, 226, 214, 190, 160, 142, 128, 106, 84, 72, 54 };

        /// <summary>レートのビット/秒（0 = 4.18 kHz 〜 15 = 33.1 kHz）。</summary>
        public static double RateHz(int rate) => NesApu.CpuClock / RatePeriods[Math.Max(0, Math.Min(15, rate))];

        /// <summary>出力カウンタの初期値（中央）。</summary>
        public const int Center = 64;

        /// <summary>
        /// PCM（-1..1）を DPCM に符号化する。カウンタが目標より下なら +2、上なら -2 を選ぶ素直な方式。
        /// 長さは実機と同じ 16 x + 1 バイトに揃える（<see cref="DpcmSample.MaxBytes"/> で打ち切り）。
        /// </summary>
        public static byte[] Encode(float[] pcm, int sampleRate, int rate)
        {
            if (pcm == null || pcm.Length == 0 || sampleRate <= 0) return new byte[1] { 0x55 };
            double hz = RateHz(rate);
            long bits = (long)Math.Ceiling(pcm.Length / (double)sampleRate * hz);
            int bytes = (int)Math.Min(DpcmSample.MaxBytes, (bits + 7) / 8);
            bytes = Math.Max(1, (bytes + 14) / 16 * 16 + 1);
            if (bytes > DpcmSample.MaxBytes) bytes = DpcmSample.MaxBytes;
            var data = new byte[bytes];
            int counter = Center;
            for (int i = 0; i < bytes * 8; i++)
            {
                double pos = i / hz * sampleRate;
                int k = (int)pos;
                double x = k + 1 < pcm.Length ? pcm[k] + (pcm[k + 1] - pcm[k]) * (pos - k) : 0.0;
                double target = Center + Math.Max(-1, Math.Min(1, x)) * 63;
                bool up = target > counter;
                if (up) data[i >> 3] |= (byte)(1 << (i & 7));
                counter = Step(counter, up);
            }
            return data;
        }

        /// <summary>1 ビット進めたカウンタ（0-127 の外へは出ない）。</summary>
        public static int Step(int counter, bool up) =>
            up ? (counter <= 125 ? counter + 2 : counter) : (counter >= 2 ? counter - 2 : counter);

        /// <summary>DPCM を PCM（-1..1、レートの周波数）に復号する（確認・波形表示用）。</summary>
        public static float[] Decode(byte[] data)
        {
            var o = new float[(data?.Length ?? 0) * 8];
            int counter = Center;
            for (int i = 0; i < o.Length; i++)
            {
                counter = Step(counter, (data[i >> 3] >> (i & 7) & 1) != 0);
                o[i] = (counter - Center) / 64f;
            }
            return o;
        }

        /// <summary>内蔵のドラム（キック・スネア・タム・クラップ）。DPCM を有効にして曲にサンプルが無いときに入れる。</summary>
        public static List<DpcmSample> BuiltInKit()
        {
            const int sr = 33144;
            return new List<DpcmSample>
            {
                new DpcmSample("Kick", Encode(Synth(sr, 0.16, (t, n) => Math.Sin(2 * Math.PI * (55 * t + 95 * (1 - Math.Exp(-t * 30)) / 30)) * Math.Exp(-t * 18)), sr, 15), 15),
                new DpcmSample("Snare", Encode(Synth(sr, 0.14, (t, n) => (0.6 * n + 0.5 * Math.Sin(2 * Math.PI * 190 * t)) * Math.Exp(-t * 26)), sr, 15), 15),
                new DpcmSample("Tom", Encode(Synth(sr, 0.22, (t, n) => Math.Sin(2 * Math.PI * (90 * t + 60 * (1 - Math.Exp(-t * 12)) / 12)) * Math.Exp(-t * 12)), sr, 15), 15),
                new DpcmSample("Clap", Encode(Synth(sr, 0.15, (t, n) => n * (Math.Exp(-((t * 1000) % 11) / 3) * (t < 0.03 ? 1 : 0) + Math.Exp(-t * 25) * 0.8)), sr, 15), 15),
            };
        }

        /// <summary>WAV のバイト列から DPCM サンプルを作る（モノラルにまとめ、ピークを揃えて符号化）。</summary>
        public static DpcmSample FromWav(byte[] wav, string name, int rate = 15)
        {
            var pcm = WavReader.ReadMono(wav, out int sr);
            float peak = 0f;
            foreach (var v in pcm) peak = Math.Max(peak, Math.Abs(v));
            if (peak > 1e-4f)
                for (int i = 0; i < pcm.Length; i++) pcm[i] /= peak;
            string n = string.IsNullOrWhiteSpace(name) ? "Sample" : name.Trim();
            return new DpcmSample(n.Length > 16 ? n.Substring(0, 16) : n, Encode(pcm, sr, rate), rate);
        }

        static float[] Synth(int sr, double seconds, Func<double, double, double> f)
        {
            var a = new float[(int)(sr * seconds)];
            uint rng = 0x12345u;
            for (int i = 0; i < a.Length; i++)
            {
                rng = rng * 1664525u + 1013904223u;
                double noise = (rng >> 8) / 8388608.0 - 1.0;
                a[i] = (float)(f(i / (double)sr, noise) * 0.95);
            }
            return a;
        }
    }
}
