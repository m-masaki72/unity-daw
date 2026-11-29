using System;
using System.Collections.Generic;

namespace UniDAW
{
    /// <summary>リアルタイムを待たずに曲を PCM へ書き出す（WAV 書き出し・CLI・テスト用）。</summary>
    public static class OfflineRenderer
    {
        const int BlockFrames = 512;

        /// <summary>曲を 1 周レンダリング（モノラル。L/R を平均）。</summary>
        public static float[] RenderSong(Song song, int sampleRate, double maxSeconds = 600) =>
            Render(song, sampleRate, 1, maxSeconds);

        /// <summary>曲を 1 周レンダリング（ステレオ interleaved：L, R, L, R, …）。</summary>
        public static float[] RenderSongStereo(Song song, int sampleRate, double maxSeconds = 600) =>
            Render(song, sampleRate, 2, maxSeconds);

        /// <summary>曲を 1 周レンダリング（ステレオ）。<paramref name="setup"/> で再生前のエンジンを設定できる（マスターの差し替えなど）。</summary>
        public static float[] RenderSongStereo(Song song, int sampleRate, Action<ChipEngine> setup, double maxSeconds = 600) =>
            Render(song, sampleRate, 2, maxSeconds, setup);

        /// <summary>順序表のエントリ <paramref name="fromOrder"/>〜<paramref name="toOrder"/>（両端を含む）だけをレンダリング（ステレオ）。toOrder が -1 なら曲の終わりまで。</summary>
        public static float[] RenderOrdersStereo(Song song, int sampleRate, int fromOrder, int toOrder, double maxSeconds = 600) =>
            Render(song, sampleRate, 2, maxSeconds, null, fromOrder, toOrder);

        /// <summary>
        /// 1 チャンネルだけを曲 1 周ぶんレンダリング（ステム。ステレオ interleaved）。
        /// フェーダー・パン・センド（ディレイ / リバーブの返り）は通常どおり乗る。曲のミキサーのソロより優先する。
        /// マスターチェーンは通さない。
        /// </summary>
        public static float[] RenderChannelStereo(Song song, int sampleRate, int channel, double maxSeconds = 600)
        {
            if (channel < 0 || channel >= ChipEngine.Channels) throw new ArgumentOutOfRangeException(nameof(channel));
            return Render(song, sampleRate, 2, maxSeconds, e =>
            {
                for (int c = 0; c < ChipEngine.Channels; c++) e.Mute[c] = c != channel;
                e.Solo[channel] = true;
                e.BypassMaster = true;
            });
        }

        static float[] Render(Song song, int sampleRate, int channels, double maxSeconds, Action<ChipEngine> setup = null, int fromOrder = 0, int toOrder = -1)
        {
            var e = new ChipEngine(sampleRate) { Song = song, EmitNoteEvents = false };
            setup?.Invoke(e);
            e.Play(fromOrder);
            bool entered = false;
            var buf = new float[BlockFrames * channels];
            var outList = new List<float>(sampleRate * 10 * channels);
            long maxSamples = (long)(maxSeconds * sampleRate) * channels;
            while (outList.Count < maxSamples)
            {
                e.Render(buf, 0, BlockFrames, channels);
                outList.AddRange(buf);
                // 最後の行が終わったところで止める（ブロック単位なので軽く余韻が乗る）
                if (e.SongLoopCount >= 1) break;
                // 範囲の終わり：範囲に入ったあとでそこから出たら止める（ジャンプで戻った場合も）
                if (toOrder >= 0)
                {
                    bool inside = e.PlayingOrder >= fromOrder && e.PlayingOrder <= toOrder;
                    if (inside) entered = true;
                    else if (entered) break;
                }
            }
            // 短いフェードアウト
            int frames = outList.Count / channels;
            int fade = Math.Min(frames, sampleRate / 50);
            for (int i = 0; i < fade; i++)
                for (int c = 0; c < channels; c++)
                    outList[(frames - 1 - i) * channels + c] *= i / (float)fade;
            return outList.ToArray();
        }
    }
}
