using System;

namespace UniDAW.Composer
{
    /// <summary>Assist で頼む対象の区分：パート（カーソルのチャンネル）・曲全体・音色・ミックス。</summary>
    public enum AiArea { Part = 0, Song = 1, Sound = 2, Mix = 3 }

    /// <summary>
    /// Assist の「できること」チップ 1 つ：どの区分の何を頼むか（<see cref="target"/>）と、依頼文の頭に足す指示（<see cref="hint"/>）。
    /// 対象を選ぶとその区分の操作が並び、何ができるかが見える（自然言語の依頼はその後に書く）。
    /// </summary>
    public sealed class AiAction
    {
        public readonly AiArea area;
        public readonly AiTarget target;
        /// <summary>依頼文の頭に足す英語の指示（無ければ null）。</summary>
        public readonly string hint;
        readonly string nameJa, nameEn, helpJa, helpEn, exampleJa, exampleEn;

        public string Name => Loc.T(nameJa, nameEn);
        public string Help => Loc.T(helpJa, helpEn);
        /// <summary>依頼欄が空のときに薄く出す例。</summary>
        public string Example => Loc.T(exampleJa, exampleEn);

        AiAction(AiArea area, AiTarget target, string hint, string nameJa, string nameEn, string helpJa, string helpEn, string exampleJa, string exampleEn)
        {
            this.area = area;
            this.target = target;
            this.hint = hint;
            this.nameJa = nameJa;
            this.nameEn = nameEn;
            this.helpJa = helpJa;
            this.helpEn = helpEn;
            this.exampleJa = exampleJa;
            this.exampleEn = exampleEn;
        }

        public static string[] AreaNames => new[] { Loc.T("パート", "Part"), Loc.T("曲全体", "Song"), Loc.T("音色", "Sound"), Loc.T("ミックス", "Mix") };

        /// <summary>全部の操作（区分の順）。どの <see cref="AiTarget"/> も 1 つ以上ある。</summary>
        public static readonly AiAction[] All =
        {
            new AiAction(AiArea.Part, AiTarget.Melody, null, "新規", "New",
                "範囲を空から書きます。このチャンネルの役割（メロディ・ハモリ・ベース・ドラム）に合うパートを新しく作ります。",
                "Writes the range from scratch: a new part for this channel's role (melody, harmony, bass or drums).",
                "例：サビっぽく盛り上げて / 8 分で刻んで", "e.g. build it up like a chorus / steady eighth notes"),
            new AiAction(AiArea.Part, AiTarget.Melody,
                "Write a variation of the notes already in the range: keep their rhythm feel, contour and main motifs, but change the details so it sounds fresh.",
                "バリエーション", "Variation",
                "今の音を元に、雰囲気と動きを残して別の版を書きます。",
                "Keeps the feel and contour of the notes in the range and writes a varied version.",
                "例：2 回目なので少し華やかに", "e.g. the second time round, a bit fancier"),
            new AiAction(AiArea.Song, AiTarget.Section, null, "セクション", "Section",
                "依頼欄のセクション（A メロ・B メロ・サビなど）を 1 つ作り、編集中のエントリの後ろに並べて各パートまで書きます。前のセクションから続けます。",
                "Makes one section from the request box (verse, bridge, chorus, ...), places it after the entry being edited and writes every part, continuing from the previous section.",
                "例：サビ。今の B メロから盛り上げて続ける", "e.g. chorus, lifting from the current bridge"),
            new AiAction(AiArea.Song, AiTarget.Structure, null, "構成アレンジ", "Rearrange",
                "今あるパターンで順序表を組み直します（並べ替え・繰り返し・転調）。新しい音は書きません。",
                "Rebuilds the order from the existing patterns (reorder, repeat, transpose). No new notes are written.",
                "例：2 分くらい、最後のサビは転調して盛り上げて", "e.g. about 2 minutes, modulate the last chorus up"),
            new AiAction(AiArea.Song, AiTarget.Critique, null, "講評", "Critique",
                "曲全体の良い点・直す点と、次に頼めることを返します（曲は書き換えません）。",
                "Returns what works, what to fix and what to ask next (the song is not changed).",
                "空欄で OK（気になる点を書いてもよい）", "Can be empty (or mention what bothers you)"),
            new AiAction(AiArea.Sound, AiTarget.Instrument, null, "作る", "Design",
                "このチャンネルで使う楽器の音色（音量・アルペジオ・デューティ・ピッチ）を作ります。",
                "Designs the sound (volume, arpeggio, duty, pitch) of the instrument used on this channel.",
                "例：柔らかいリード / 歯切れのいいベース", "e.g. soft lead / punchy bass"),
            new AiAction(AiArea.Sound, AiTarget.Instrument,
                "Keep this instrument's character and change only what the request asks for (small, focused edits).",
                "少し直す", "Tweak",
                "今の音色の性格は残して、頼んだところだけ直します。",
                "Keeps the current sound's character and changes only what you ask for.",
                "例：アタックを強く / 余韻を短く", "e.g. harder attack / shorter tail"),
            new AiAction(AiArea.Mix, AiTarget.Mix, null, "ミックス", "Mix",
                "全チャンネルの音量・パン・EQ・DUCK・ディレイ / リバーブの送りを整えます。",
                "Balances volume, pan, EQ, DUCK and delay / reverb sends of every channel.",
                "例：ベースを太く、リードを前に", "e.g. fatter bass, lead upfront"),
            new AiAction(AiArea.Mix, AiTarget.Master, null, "マスタリング", "Mastering",
                "曲を解析して、マスターチェーン（EQ・幅・コンプ・リミッター）を作ります。",
                "Analyses the song and builds a master chain (EQ, width, compressor, limiter).",
                "例：ラウドに、でも潰しすぎず", "e.g. loud but not squashed"),
            // 履歴・設定は添字で持つので、後から足した操作は末尾に（区分の中では並びの順に出る）
            new AiAction(AiArea.Part, AiTarget.Accompany, null, "伴奏", "Accompany",
                "伴奏＝メロディに合わせて伴奏チャンネルを書く。範囲のメロディはそのままに、合うコードを決めてサブ・伴奏・ベース・リズムのチャンネル（固定していないもの）を書きます。3 案はコード付けの違いで、採用するとコード欄にも入ります。",
                "Accompany = write the backing channels for the melody. Keeps the melody in the range, picks chords that fit it and writes the sub, backing, bass and rhythm channels (unlocked ones). The 3 ideas differ in their chords, and the chosen one also goes into the chord column.",
                "例：8 ビートで軽快に / しっとりバラード風", "e.g. upbeat 8-beat / a gentle ballad"),
            new AiAction(AiArea.Sound, AiTarget.Duty, null, "デューティ", "Duty",
                "デューティ＝音ごとの Vxx。範囲の音符はそのままに、矩形波の音ごとにデューティ（音の細さ）を付けて表情を出します。矩形波のチャンネルだけ。",
                "Duty = per-note Vxx. Keeps the notes in the range and sets a pulse duty (how thin the tone is) on each note for expression. Pulse channels only.",
                "例：強拍だけ太く / フレーズの終わりで開く", "e.g. fuller on strong beats / open up at the end of each phrase"),
        };

        /// <summary>区分の最初の操作。</summary>
        public static int First(AiArea area) => Array.FindIndex(All, a => a.area == area);

        /// <summary>対象 target の操作：preferred がその対象の操作ならそれ、違えば対象の最初の操作。</summary>
        public static int Find(AiTarget target, int preferred)
        {
            if (preferred >= 0 && preferred < All.Length && All[preferred].target == target) return preferred;
            int i = Array.FindIndex(All, a => a.target == target);
            return i >= 0 ? i : 0;
        }

        /// <summary>操作の指示と自然言語の依頼をつなぐ。</summary>
        public static string Compose(string hint, string text)
        {
            text = text ?? "";
            if (string.IsNullOrEmpty(hint)) return text;
            return string.IsNullOrWhiteSpace(text) ? hint : hint + "\n" + text;
        }
    }
}
