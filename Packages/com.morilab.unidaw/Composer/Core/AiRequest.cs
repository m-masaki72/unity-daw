using System;
using System.Collections.Generic;

namespace UniDAW.Composer
{
    /// <summary>
    /// 依頼で書き換える場所。ノートの依頼はパターン・チャンネル・行の範囲、音色はチャンネル、曲全体の依頼は <see cref="Whole"/>。
    /// カーソルとは独立に持つので、返答を待つ間にカーソルが動いても書き込み先は変わらない。
    /// </summary>
    public struct AiScope
    {
        /// <summary>パターン番号（-1 は曲全体）。</summary>
        public int pattern;
        /// <summary>前後の文脈に使う順序表のエントリ。</summary>
        public int order;
        /// <summary>チャンネル（-1 はチャンネルに依らない）。</summary>
        public int channel;
        /// <summary>行の範囲 [from, to)。</summary>
        public int from, to;

        public static AiScope Track(int pattern, int order, int channel, int from, int to) =>
            new AiScope { pattern = pattern, order = order, channel = channel, from = from, to = to };

        public static AiScope Channel(int channel) => new AiScope { pattern = -1, order = -1, channel = channel };

        public static AiScope Whole => new AiScope { pattern = -1, order = -1, channel = -1 };

        public bool IsTrack => pattern >= 0 && channel >= 0;
    }

    /// <summary>
    /// Claude への 1 回の依頼：何を（<see cref="target"/>）・どこへ（<see cref="scope"/>）・どうしたい（<see cref="text"/>）。
    /// Assist の送信・講評の次の一手・小節コメント対応・曲の下書き・CLI のどれもこの形で <see cref="ClaudeAssist.Request(AiRequest)"/> に渡す。
    /// </summary>
    public sealed class AiRequest
    {
        public AiTarget target;
        public AiScope scope = AiScope.Whole;
        /// <summary>自然言語の依頼。</summary>
        public string text = "";
        /// <summary>依頼文に添える文脈（コメントの一覧・下書きの指示など。無ければ null）。</summary>
        public string context;
        /// <summary>この依頼だけで固定する小節（設定の固定小節に足す。無ければ null）。</summary>
        public HashSet<int> lockBars;
        /// <summary>書き込めた後に呼ぶ（下書き・コメント対応の次の手順）。</summary>
        public Action written;

        public AiRequest Clone() => (AiRequest)MemberwiseClone();
    }
}
