using UnityEngine;

namespace UniDAW.Composer
{
    /// <summary>
    /// 楽器の色。楽器に色を決めてあればそれ、無ければ鳴らす波形の種類で決める（矩形波 青・ノコギリ波 橙・三角波 緑・
    /// ノイズ 灰・波形メモリ 紫）。同じ種類の楽器は番号で明るさを変えて見分ける。ピアノロール・トラッカー・ステップが使う。
    /// </summary>
    public static class InstrumentColors
    {
        /// <summary>楽器エディタで選べる色（0 番は自動）。</summary>
        static readonly (string ja, string en, int rgb)[] Palette =
        {
            ("自動（波形で決める）", "Auto (from the waveform)", 0),
            ("青", "Blue", 0x4C9BFF), ("水色", "Cyan", 0x55D6E8), ("緑", "Green", 0x5ED97A), ("黄", "Yellow", 0xF0D451),
            ("橙", "Orange", 0xFF9A3C), ("赤", "Red", 0xFF5C5C), ("紫", "Purple", 0xB57CFF), ("桃", "Pink", 0xFF85C8), ("灰", "Gray", 0xA0A4AE),
        };

        public static string[] PaletteNames
        {
            get
            {
                var n = new string[Palette.Length];
                for (int i = 0; i < n.Length; i++) n[i] = Loc.T(Palette[i].ja, Palette[i].en);
                return n;
            }
        }

        /// <summary>楽器の色の値（<see cref="Instrument.color"/>）がパレットの何番か（無ければ -1、自動は 0）。</summary>
        public static int PaletteIndex(int color)
        {
            if (color == 0) return 0;
            for (int i = 1; i < Palette.Length; i++) if ((Palette[i].rgb | Instrument.ColorSet) == color) return i;
            return -1;
        }

        public static int PaletteColor(int index) =>
            index <= 0 || index >= Palette.Length ? 0 : Palette[index].rgb | Instrument.ColorSet;

        public static Color Base(ChannelKind k)
        {
            switch (k)
            {
                case ChannelKind.Saw: return new Color(1f, 0.6f, 0.25f);
                case ChannelKind.Triangle: return new Color(0.4f, 0.88f, 0.5f);
                case ChannelKind.Noise:
                case ChannelKind.Dpcm: return new Color(0.68f, 0.7f, 0.75f);
                case ChannelKind.Wave: return new Color(0.72f, 0.5f, 1f);
                default: return new Color(0.35f, 0.65f, 1f);
            }
        }

        static Color Rgb(int v) => new Color(((v >> 16) & 0xFF) / 255f, ((v >> 8) & 0xFF) / 255f, (v & 0xFF) / 255f);

        /// <summary>チャンネル ch で楽器 index を鳴らすときの色（楽器が無ければチャンネルの種類の色）。</summary>
        public static Color Of(Song song, int ch, int index)
        {
            if (song == null) return Base(ChannelKind.Pulse);
            var inst = song.GetInstrument(index);
            if (inst == null || index < 0) return Base(song.Kind(ch));
            if ((inst.color & Instrument.ColorSet) != 0) return Rgb(inst.color);
            var c = Base(song.VoiceKind(ch, inst));
            // 番号ごとに明るさをずらす（黄金比で散らし、隣の番号が似ないように）
            float t = index * 0.618034f % 1f;
            return t < 0.5f ? Color.Lerp(c, Color.white, t * 0.55f) : Color.Lerp(c, Color.black, (t - 0.5f) * 0.45f);
        }
    }
}
