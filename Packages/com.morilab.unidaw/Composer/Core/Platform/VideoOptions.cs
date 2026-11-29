using System;

namespace UniDAW.Composer
{
    /// <summary>動画書き出しの設定（向き・タイトルとクレジットの重ね表示・録る範囲）。</summary>
    public sealed class VideoOptions
    {
        /// <summary>縦長 9:16（1080×1920。ショート動画向け）。オフならウィンドウの縦横比のまま。</summary>
        public bool vertical;
        /// <summary>上に曲名、下に作者名とクレジットを入れる。</summary>
        public bool overlay;
        /// <summary>録る順序表のエントリの範囲（両端を含む）。toOrder が -1 なら曲の終わりまで。</summary>
        public int fromOrder, toOrder = -1;

        /// <summary>画面の状態から作る。range がオンなら再生開始位置のエントリ〜選択中のエントリ（逆順なら入れ替える）。</summary>
        public static VideoOptions From(ComposerState state, bool vertical, bool overlay, bool range)
        {
            var o = new VideoOptions { vertical = vertical, overlay = overlay };
            int n = state?.song?.order.Count ?? 0;
            if (range && n > 0)
            {
                int a = Math.Max(0, Math.Min(n - 1, state.startOrder >= 0 ? state.startOrder : 0));
                int b = Math.Max(0, Math.Min(n - 1, state.orderIndex));
                o.fromOrder = Math.Min(a, b);
                o.toOrder = Math.Max(a, b);
            }
            return o;
        }

        /// <summary>重ね表示の下の行（作者名があれば「♪ 作者名 · Made with UniDAW」）。</summary>
        public static string Credit(Song song) =>
            string.IsNullOrWhiteSpace(song?.artist) ? "Made with UniDAW" : $"♪ {song.artist.Trim()}  ·  Made with UniDAW";
    }
}
