using System;

namespace UniDAW
{
    /// <summary>
    /// チャンネルの役割（曲全体で 1 チャンネル 1 つ）。Auto はチャンネルの種類と位置から決める（<see cref="Song.AutoRole"/>）。
    /// 値は保存されるので末尾に追記する。
    /// </summary>
    public enum TrackRole
    {
        Auto,
        /// <summary>主旋律。</summary>
        Melody,
        /// <summary>サブ（対旋律・ハモリ・エコー）。</summary>
        Sub,
        /// <summary>伴奏（和音・アルペジオ・パッド）。</summary>
        Accomp,
        Bass,
        /// <summary>リズム（ドラム・パーカッション）。</summary>
        Rhythm,
    }

    public static class TrackRoles
    {
        public static int Count => Enum.GetValues(typeof(TrackRole)).Length;

        public static string Name(TrackRole r)
        {
            switch (r)
            {
                case TrackRole.Melody: return Loc.T("メロディ", "Melody");
                case TrackRole.Sub: return Loc.T("サブ", "Sub");
                case TrackRole.Accomp: return Loc.T("伴奏", "Backing");
                case TrackRole.Bass: return Loc.T("ベース", "Bass");
                case TrackRole.Rhythm: return Loc.T("リズム", "Rhythm");
                default: return Loc.T("自動", "Auto");
            }
        }

        /// <summary>Claude への説明用の英語名（UI の言語に関係なく英語）。</summary>
        public static string English(TrackRole r)
        {
            switch (r)
            {
                case TrackRole.Melody: return "lead melody";
                case TrackRole.Sub: return "sub (counter-line / harmony / echo)";
                case TrackRole.Accomp: return "backing (chords / arpeggio / pad)";
                case TrackRole.Bass: return "bass";
                case TrackRole.Rhythm: return "rhythm";
                default: return "auto";
            }
        }

        /// <summary>選択メニュー用の名前（Auto は自動で決まった役割を添える）。</summary>
        public static string[] MenuNames(TrackRole auto)
        {
            var names = new string[Count];
            for (int i = 0; i < names.Length; i++) names[i] = Name((TrackRole)i);
            names[0] = Loc.T($"自動（{Name(auto)}）", $"Auto ({Name(auto)})");
            return names;
        }
    }
}
