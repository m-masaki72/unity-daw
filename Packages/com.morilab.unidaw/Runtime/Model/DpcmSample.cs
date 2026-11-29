using System;

namespace UniDAW
{
    /// <summary>
    /// FC の DPCM サンプル：1 ビット差分（1 = +2、0 = -2）の列を 7 ビットのカウンタに積んで鳴らす。
    /// DPCM チャンネルのノート番号がサンプルの番号（S00, S01 …）。
    /// </summary>
    [Serializable]
    public class DpcmSample
    {
        public const int MaxSamples = 64;
        /// <summary>実機のサンプルは 16 x + 1 バイト、最大 4081 バイト。</summary>
        public const int MaxBytes = 4081;

        public string name = "Sample";
        /// <summary>差分ビット（各バイトの下位ビットから鳴らす）。</summary>
        public byte[] data = Array.Empty<byte>();
        /// <summary>再生レート（0-15。15 = 33.1 kHz が最も速い）。</summary>
        public int rate = 15;
        public bool loop;

        public DpcmSample() { }

        public DpcmSample(string name, byte[] data, int rate = 15, bool loop = false)
        {
            this.name = name;
            this.data = data ?? Array.Empty<byte>();
            this.rate = Math.Max(0, Math.Min(15, rate));
            this.loop = loop;
        }

        public DpcmSample Clone() => new DpcmSample(name, (byte[])data.Clone(), rate, loop);

        /// <summary>鳴る長さ（秒）。</summary>
        public double Seconds => data.Length * 8.0 / Dpcm.RateHz(rate);
    }
}
