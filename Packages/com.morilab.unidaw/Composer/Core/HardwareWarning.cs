namespace UniDAW.Composer
{
    /// <summary>
    /// 「FC 実機準拠」のとき、実機（と NSF 書き出し）で思った通りに鳴らないセルを見つける。
    /// トラッカーとピアノロールの両方が印とツールチップに使う。
    /// </summary>
    public static class HardwareWarning
    {
        /// <summary>音程が実機の範囲外か（-1 低すぎる / 1 高すぎる / 0 問題なし）。実機準拠でなければいつも 0。</summary>
        public static int NoteRange(Song song, int ch, Cell cell)
        {
            if (song == null || !song.NesHardware || !cell.HasNote) return 0;
            return NesApu.NoteRange(song.Kind(ch), cell.note);
        }

        /// <summary>三角波に途中の音量（1〜E）を書いたか。実機の三角波は鳴る / 止まるだけで、音量は効かない。</summary>
        public static bool IgnoredVolume(Song song, int ch, Cell cell) =>
            song != null && song.NesHardware && song.Kind(ch) == ChannelKind.Triangle && cell.volume > 0 && cell.volume < 15;

        public static bool Any(Song song, int ch, Cell cell) => NoteRange(song, ch, cell) != 0 || IgnoredVolume(song, ch, cell);

        /// <summary>警告の文章（無ければ null）。</summary>
        public static string Describe(Song song, int ch, Cell cell)
        {
            string s = null;
            switch (NoteRange(song, ch, cell))
            {
                case -1:
                    var kind = song.Kind(ch);
                    s = kind == ChannelKind.VrcPulse
                        ? Loc.T("⚠ 実機では低すぎます（VRC6 の矩形波は A0 = 27.5 Hz くらいまで）。音程が頭打ちになります", "⚠ Too low for hardware (VRC6 pulse goes down to about A0 = 27.5 Hz). The pitch is clamped")
                        : kind == ChannelKind.Saw
                        ? Loc.T("⚠ 実機では低すぎます（ノコギリ波は C1 = 32.7 Hz くらいまで）。音程が頭打ちになります", "⚠ Too low for hardware (sawtooth goes down to about C1 = 32.7 Hz). The pitch is clamped")
                        : kind == ChannelKind.Triangle
                        ? Loc.T("⚠ 実機では低すぎます（三角波は A0 = 27.5 Hz くらいまで）。音程が頭打ちになります", "⚠ Too low for hardware (triangle goes down to about A0 = 27.5 Hz). The pitch is clamped")
                        : Loc.T("⚠ 実機では低すぎます（矩形波は A1 = 55 Hz くらいまで）。音程が頭打ちになります", "⚠ Too low for hardware (pulse goes down to about A1 = 55 Hz). The pitch is clamped");
                    break;
                case 1:
                    s = Loc.T("⚠ 実機では高すぎて鳴りません", "⚠ Too high to sound on hardware");
                    break;
            }
            if (IgnoredVolume(song, ch, cell))
            {
                string v = Loc.T("⚠ 実機の三角波は音量が効きません（0 で止まる以外は最大音量）", "⚠ The hardware triangle has no volume control (anything but 0 plays at full volume)");
                s = s == null ? v : s + "\n" + v;
            }
            return s;
        }
    }
}
