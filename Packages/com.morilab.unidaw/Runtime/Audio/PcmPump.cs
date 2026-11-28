using System;

namespace UniDAW
{
    /// <summary>音声の出口（ブラウザの Web Audio など）。ステレオ interleaved のサンプルを受け取って鳴らす。</summary>
    public interface IPcmSink
    {
        /// <summary>出口のサンプルレート。</summary>
        int SampleRate { get; }
        /// <summary>まだ鳴らしていない（溜まっている）フレーム数。</summary>
        int QueuedFrames { get; }
        /// <summary>ステレオ interleaved の <paramref name="frames"/> フレームを末尾に足す。</summary>
        void Push(float[] interleaved, int frames);
    }

    /// <summary>
    /// オーディオスレッドのコールバック（OnAudioFilterRead）が使えない環境（WebGL）向け：
    /// メインスレッドで毎フレーム <see cref="ChipEngine"/> を必要な分だけ回し、出口のバッファを一定量に保つ。
    /// フレームの間隔が空くほど多めに溜めて、音切れを防ぐ。
    /// </summary>
    public sealed class PcmPump
    {
        /// <summary>最低限溜めておく秒数（遅延の下限）。</summary>
        public const double MinLeadSeconds = 0.1;
        /// <summary>溜める上限の秒数（フレームが大きく飛んでも遅延がこれ以上にならない）。</summary>
        public const double MaxLeadSeconds = 0.5;
        /// <summary>1 回に作る最大フレーム数。</summary>
        const int Chunk = 4096;

        readonly IPcmSink sink;
        readonly float[] buffer = new float[Chunk * 2];

        public PcmPump(IPcmSink sink) => this.sink = sink ?? throw new ArgumentNullException(nameof(sink));

        /// <summary>目標の溜め量（フレーム）。直前のフレーム時間の 3 倍か、最低量の多い方。</summary>
        public int TargetFrames(double deltaSeconds)
        {
            double lead = Math.Max(MinLeadSeconds, Math.Min(MaxLeadSeconds, deltaSeconds * 3.0));
            return (int)(sink.SampleRate * lead);
        }

        /// <summary>出口のバッファを目標量まで埋める。作ったフレーム数を返す。</summary>
        public int Pump(ChipEngine engine, double deltaSeconds)
        {
            if (engine == null) return 0;
            int want = TargetFrames(deltaSeconds) - sink.QueuedFrames;
            int made = 0;
            while (want > 0)
            {
                int n = Math.Min(Chunk, want);
                engine.Render(buffer, 0, n, 2);
                sink.Push(buffer, n);
                want -= n;
                made += n;
            }
            return made;
        }
    }
}
