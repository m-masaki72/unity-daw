using System;
using System.Collections.Generic;

namespace UniDAW
{
    /// <summary>
    /// かんたん調整：アタック・ピーク・ディケイ・サステイン・リリース（音量）とビブラート（ピッチ）を数個の値で表し、
    /// マクロを作り直す。今のマクロからおおよその値を読み取る（読めない形なら既定値）。
    /// </summary>
    public struct EnvelopeShape
    {
        /// <summary>立ち上がりの tick 数（0 = いきなりピーク）。</summary>
        public int attack;
        /// <summary>いちばん大きい音量（1〜15）。</summary>
        public int peak;
        /// <summary>ピークからサステインまで下がる tick 数。</summary>
        public int decay;
        /// <summary>押している間の音量（0 = 鳴らし切り）。</summary>
        public int sustain;
        /// <summary>離してから消えるまでの tick 数（0 = すぐ消える）。</summary>
        public int release;

        public static EnvelopeShape Default => new EnvelopeShape { attack = 0, peak = 15, decay = 4, sustain = 10, release = 0 };
    }

    public struct VibratoShape
    {
        /// <summary>揺れの大きさ（1 tick に動く 1/16 半音。0 = なし）。</summary>
        public int depth;
        /// <summary>1 周期の tick 数（4 の倍数）。</summary>
        public int period;
        /// <summary>揺れ始めるまでの tick 数。</summary>
        public int delay;

        public static VibratoShape Default => new VibratoShape { depth = 0, period = 8, delay = 6 };
    }

    public static class InstrumentShape
    {
        /// <summary>音量マクロを作る：attack で 0 から peak へ、decay で sustain へ下がって保ち、離したら release で 0 へ。</summary>
        public static Sequence Envelope(EnvelopeShape e)
        {
            int peak = Clamp(e.peak, 1, 15), sus = Clamp(e.sustain, 0, peak);
            int attack = Clamp(e.attack, 0, 32), decay = Clamp(e.decay, 0, 64), release = Clamp(e.release, 0, 64);
            var v = new List<int>();
            for (int i = 0; i < attack; i++) v.Add(Round(peak * (i + 1) / (double)(attack + 1)));
            v.Add(peak);
            for (int i = 1; i <= decay; i++) v.Add(Round(peak + (sus - peak) * i / (double)decay));
            var seq = new Sequence();
            if (sus > 0)
            {
                // サステインの値で止める（ループ）。ディケイが 0 ならピークがそのまま続く
                if (v[v.Count - 1] != sus) v.Add(sus);
                seq.loop = v.Count - 1;
                if (release > 0)
                {
                    seq.release = v.Count;
                    for (int i = 1; i <= release; i++) v.Add(Round(sus * (release - i) / (double)release));
                }
            }
            else if (v[v.Count - 1] != 0) v.Add(0);
            seq.values = v.ToArray();
            return seq;
        }

        /// <summary>音量マクロからおおよその形を読む（空なら既定値）。</summary>
        public static EnvelopeShape ReadEnvelope(Sequence s)
        {
            if (s == null || s.IsEmpty) return EnvelopeShape.Default;
            var v = s.values;
            int bodyEnd = s.release >= 0 ? s.release : v.Length;
            if (bodyEnd <= 0) return EnvelopeShape.Default;
            int peakAt = 0;
            for (int i = 1; i < bodyEnd; i++) if (v[i] > v[peakAt]) peakAt = i;
            int peak = Clamp(v[peakAt], 1, 15);
            int susAt = s.loop >= 0 && s.loop < bodyEnd ? s.loop : bodyEnd - 1;
            int sus = Clamp(v[susAt], 0, peak);
            // ディケイは、ピークの後でサステインの値に初めて届くまで
            int reach = susAt;
            for (int i = peakAt; i <= susAt; i++) if (v[i] == sus) { reach = i; break; }
            return new EnvelopeShape
            {
                attack = peakAt,
                peak = peak,
                decay = Math.Max(0, reach - peakAt),
                sustain = sus,
                release = s.release >= 0 ? v.Length - s.release : 0,
            };
        }

        /// <summary>
        /// ピッチマクロ（1 tick ごとに積み上がる 1/16 半音）でビブラートを作る：delay の 0 の後、
        /// +d を周期の 1/4、-d を 1/2、+d を 1/4 繰り返す（中心の音程の上下を三角波で揺れる）。depth 0 なら空。
        /// </summary>
        public static Sequence Vibrato(VibratoShape s)
        {
            int d = Clamp(s.depth, 0, 15);
            if (d == 0) return new Sequence();
            int q = Math.Max(1, Clamp(s.period, 4, 64) / 4), delay = Clamp(s.delay, 0, 64);
            var v = new List<int>();
            for (int i = 0; i < delay; i++) v.Add(0);
            int loop = v.Count;
            for (int i = 0; i < q; i++) v.Add(d);
            for (int i = 0; i < 2 * q; i++) v.Add(-d);
            for (int i = 0; i < q; i++) v.Add(d);
            return new Sequence { values = v.ToArray(), loop = loop };
        }

        /// <summary>ピッチマクロがこのビブラートの形なら読む。違う形・空なら depth 0（delay と period は既定値）。</summary>
        public static VibratoShape ReadVibrato(Sequence s)
        {
            var none = VibratoShape.Default;
            if (s == null || s.IsEmpty || s.loop < 0) return none;
            var v = s.values;
            for (int i = 0; i < s.loop; i++) if (v[i] != 0) return none;
            int len = v.Length - s.loop;
            if (len < 4 || len % 4 != 0) return none;
            int d = v[s.loop];
            if (d <= 0) return none;
            var guess = new VibratoShape { depth = d, period = len, delay = s.loop };
            var made = Vibrato(guess).values;
            if (made.Length != v.Length) return none;
            for (int i = 0; i < v.Length; i++) if (made[i] != v[i]) return none;
            return guess;
        }

        /// <summary>デューティを固定値のマクロに（-1 なら空 = 楽器の既定）。</summary>
        public static Sequence Duty(int duty) => duty < 0 ? new Sequence() : new Sequence { values = new[] { duty } };

        /// <summary>デューティマクロの最初の値（空なら -1）。</summary>
        public static int ReadDuty(Sequence s) => s == null || s.IsEmpty ? -1 : s.values[0];

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
        static int Round(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);
    }
}
