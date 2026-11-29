using System;

namespace UniDAW
{
    /// <summary>
    /// 1チャンネル分の発振器（2A03 風）。値型・アロケーションなしで Burst 移植しやすい形にしてある。
    /// </summary>
    public struct ChipVoice
    {
        public const double NesCpuClock = NesApu.CpuClock;
        static readonly double[] DutyTable = { 0.125, 0.25, 0.5, 0.75 };
        /// <summary>NTSC ノイズ周期テーブル（index 0 が最も高い）</summary>
        public static readonly int[] NoisePeriods = { 4, 8, 16, 32, 64, 96, 128, 160, 202, 254, 380, 508, 762, 1016, 2034, 4068 };

        public ChannelKind kind;
        public bool gate;
        public float volume;      // 0..1
        public double freq;       // Hz (Pulse/Triangle)
        public int duty;          // 0..3
        public double noiseRate;  // LFSR クロック Hz
        public bool shortMode;
        /// <summary>FC 実機準拠（三角波の段を実機の DAC で出す）。周期・音量の丸めは <see cref="ChipChannel"/> が掛ける。</summary>
        public bool hardware;
        /// <summary>波形メモリ（Wave、32 段 0-15）。</summary>
        public int[] wave;
        /// <summary>DPCM の差分ビット列・ビット/秒・ループ。</summary>
        public byte[] dpcmData;
        public double dpcmHz;
        public bool dpcmLoop;
        int dpcmBit, dpcmCounter;

        /// <summary>DPCM を頭から鳴らす。</summary>
        public void StartSample(byte[] data, double hz, bool loop)
        {
            dpcmData = data;
            dpcmHz = hz;
            dpcmLoop = loop;
            dpcmBit = 0;
            dpcmCounter = Dpcm.Center;
            noiseAcc = 0;
        }

        /// <summary>DPCM が最後まで鳴り終わったか（ループするものは終わらない）。</summary>
        public bool SampleDone => dpcmData == null || dpcmBit >= dpcmData.Length * 8;

        double phase;
        uint lfsr;
        double noiseAcc;

        public static ChipVoice Create(ChannelKind kind) => new ChipVoice { kind = kind, lfsr = 1, duty = 2 };

        public float Next(double sampleRate)
        {
            if (!gate || volume <= 0f) return 0f;
            switch (kind)
            {
                case ChannelKind.Pulse: return NextPulse(sampleRate, -1) * volume;
                case ChannelKind.Triangle: return NextTriangle(sampleRate) * volume;
                case ChannelKind.VrcPulse: return NextPulse(sampleRate, (duty & 7) + 1) * volume;
                case ChannelKind.Saw: return NextSaw(sampleRate) * volume;
                case ChannelKind.Wave: return NextWave(sampleRate) * volume;
                case ChannelKind.Dpcm: return NextDpcm(sampleRate) * volume;
                default: return NextNoise(sampleRate) * volume;
            }
        }

        float NextPulse(double sr, int sixteenths)
        {
            double dt = freq / sr;
            if (dt <= 0 || dt >= 0.5) return 0f;
            double d = sixteenths > 0 ? sixteenths / 16.0 : DutyTable[duty & 3];
            double t = phase;
            double v = t < d ? 1.0 : -1.0;
            // PolyBLEP で立ち上がり／立ち下がりのエイリアスを抑える
            v += PolyBlep(t, dt);
            double t2 = t - d;
            if (t2 < 0) t2 += 1.0;
            v -= PolyBlep(t2, dt);
            phase += dt;
            if (phase >= 1.0) phase -= 1.0;
            return (float)v;
        }

        float NextTriangle(double sr)
        {
            double dt = freq / sr;
            if (dt <= 0 || dt >= 0.5) return 0f;
            int step = (int)(phase * 32.0) & 31; // 32段の階段三角波
            int val = step < 16 ? 15 - step : step - 16;
            phase += dt;
            if (phase >= 1.0) phase -= 1.0;
            return hardware ? NesApu.TriangleLevel(val) * 2f - 1f : (float)(val / 7.5 - 1.0);
        }

        float NextNoise(double sr)
        {
            noiseAcc += noiseRate / sr;
            int guard = 64;
            while (noiseAcc >= 1.0 && guard-- > 0)
            {
                noiseAcc -= 1.0;
                uint bit = (lfsr ^ (lfsr >> (shortMode ? 6 : 1))) & 1u;
                lfsr = (lfsr >> 1) | (bit << 14);
            }
            if (lfsr == 0) lfsr = 1;
            return (lfsr & 1u) == 0 ? 1f : -1f;
        }

        /// <summary>VRC6 のノコギリ波：1 周期 7 段の階段。</summary>
        float NextSaw(double sr)
        {
            double dt = freq / sr;
            if (dt <= 0 || dt >= 0.5) return 0f;
            int step = (int)(phase * 7.0);
            phase += dt;
            if (phase >= 1.0) phase -= 1.0;
            return step / 3f - 1f;
        }

        /// <summary>波形メモリ（GB の Wave・N163）：32 段の 4 ビット波形をそのまま読む。</summary>
        float NextWave(double sr)
        {
            double dt = freq / sr;
            var w = wave;
            if (dt <= 0 || dt >= 0.5 || w == null || w.Length == 0) return 0f;
            int v = w[(int)(phase * w.Length) % w.Length];
            phase += dt;
            if (phase >= 1.0) phase -= 1.0;
            return (v & 15) / 7.5f - 1f;
        }

        float NextDpcm(double sr)
        {
            var d = dpcmData;
            if (d == null || d.Length == 0) return 0f;
            int bits = d.Length * 8;
            noiseAcc += dpcmHz / sr;
            int guard = 64;
            while (noiseAcc >= 1.0 && guard-- > 0)
            {
                noiseAcc -= 1.0;
                if (dpcmBit >= bits)
                {
                    if (!dpcmLoop) break;
                    dpcmBit = 0;
                }
                dpcmCounter = Dpcm.Step(dpcmCounter, (d[dpcmBit >> 3] >> (dpcmBit & 7) & 1) != 0);
                dpcmBit++;
            }
            return (dpcmCounter - Dpcm.Center) / 64f;
        }

        static double PolyBlep(double t, double dt)
        {
            if (t < dt)
            {
                t /= dt;
                return t + t - t * t - 1.0;
            }
            if (t > 1.0 - dt)
            {
                t = (t - 1.0) / dt;
                return t * t + t + t + 1.0;
            }
            return 0.0;
        }

        public static double NoiseRateForPitch(int pitch)
        {
            int idx = Math.Max(0, Math.Min(15, pitch));
            return NesCpuClock / NoisePeriods[15 - idx];
        }
    }
}
