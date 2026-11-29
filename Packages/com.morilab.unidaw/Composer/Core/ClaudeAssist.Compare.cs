using System;
using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    /// <summary>
    /// 知識あり / なしのブラインド比較と、案ごとの数値。
    /// 比べる設定なら同じ依頼を 2 通りで同時に送り、A 組・B 組（どちらが知識ありかは投票まで伏せる）の案を並べる。
    /// 投票すると正体と使ったトークンを明かし、通算の勝敗をこの PC に残す。
    /// </summary>
    public sealed partial class ClaudeAssist
    {
        const string TallyKnowledge = "UniDAW.Claude.Compare.Knowledge", TallyPlain = "UniDAW.Claude.Compare.Plain", TallyTie = "UniDAW.Claude.Compare.Tie";

        /// <summary>比べる組を決める乱数（テストで固定できる）。</summary>
        public Random Rng = new Random();

        bool compareNext, sendingKnowledge = true;
        /// <summary>いま送っている依頼に共通の音楽知識を付けるか（独自の送り手がプロンプトを選ぶため）。</summary>
        public bool SendingKnowledge => sendingKnowledge;

        List<string> candidateLabels = new List<string>();
        List<string> candidateStats;

        /// <summary>候補 i の呼び名（案1… / 比較なら A1…B3）。</summary>
        public string CandidateLabel(int i) =>
            i >= 0 && i < candidateLabels.Count ? candidateLabels[i] : Loc.T($"案{i + 1}", $"#{i + 1}");

        /// <summary>候補 i の数値（音数・キー内の割合など）。ノートの依頼でなければ空。</summary>
        public string CandidateStats(int i) => candidateStats != null && i >= 0 && i < candidateStats.Count ? candidateStats[i] : "";

        /// <summary>自動チェックで頼み直したときの一行（なければ null）。</summary>
        public string CheckSummary { get; private set; }

        /// <summary>直近の比較（比べなかったら null）。</summary>
        public CompareResult Comparison { get; private set; }

        public void SetCompare(bool on) => SetOption(() => State.aiCompare = on);

        /// <summary>1 回の依頼の片側（知識あり / なし）の結果。</summary>
        internal sealed class Side
        {
            public bool knowledge;
            public List<ClaudeReply.Suggestion> list;
            public string error;
            public readonly List<string> usage = new List<string>();
            public bool retried;
            public int problemsBefore, problemsAfter;
        }

        /// <summary>比較の結果：A 組が知識ありか・各組の案の数・トークン・投票。</summary>
        public sealed class CompareResult
        {
            public readonly bool aHasKnowledge;
            public readonly string model;
            public readonly int[] counts = new int[2];
            public readonly string[] usage = new string[2];
            public readonly int[] problems = new int[2];
            /// <summary>-1 = まだ、0 = A、1 = B、2 = 引き分け。</summary>
            public int vote = -1;

            public bool Voted => vote >= 0;

            internal CompareResult(Side[] sides, string model)
            {
                this.model = model;
                aHasKnowledge = sides[0].knowledge;
                for (int k = 0; k < 2; k++)
                {
                    counts[k] = sides[k].list.Count;
                    usage[k] = sides[k].usage.Count > 0 ? string.Join(" + ", sides[k].usage) : null;
                    problems[k] = sides[k].problemsAfter;
                }
            }

            /// <summary>組 k（0 = A）の正体。</summary>
            public string Name(int k) => (k == 0) == aHasKnowledge ? Loc.T("知識あり", "with knowledge") : Loc.T("知識なし", "without knowledge");

            /// <summary>投票後に明かす説明。</summary>
            public string Reveal()
            {
                string Part(int k) => (k == 0 ? "A" : "B") + " = " + Name(k) + (usage[k] != null ? $"（{usage[k]}）" : "");
                string verdict = vote == 2 ? Loc.T("引き分け", "a tie")
                    : (vote == 0) == aHasKnowledge ? Loc.T("知識ありの勝ち", "the knowledge won") : Loc.T("知識なしの勝ち", "no knowledge won");
                return Loc.T($"正体：{Part(0)}／{Part(1)} → {verdict}", $"Reveal: {Part(0)} / {Part(1)} → {verdict}");
            }
        }

        /// <summary>通算の勝敗（知識あり・知識なし・引き分け）。</summary>
        public (int knowledge, int plain, int tie) Tally =>
            (s.Platform.GetInt(TallyKnowledge, 0), s.Platform.GetInt(TallyPlain, 0), s.Platform.GetInt(TallyTie, 0));

        /// <summary>通算の勝敗の一行。</summary>
        public string TallyLine()
        {
            var (k, p, t) = Tally;
            int games = k + p + t;
            return games == 0
                ? Loc.T("通算：まだ比べていません", "Total: no comparisons yet")
                : Loc.T($"通算 {games} 回：知識あり {k} 勝・知識なし {p} 勝・引き分け {t}（知識ありの勝率 {k * 100 / Math.Max(1, k + p)}%）",
                    $"Total {games}: knowledge {k} wins, no knowledge {p} wins, {t} ties (knowledge win rate {k * 100 / Math.Max(1, k + p)}%)");
        }

        /// <summary>A 組（0）・B 組（1）・引き分け（2）に投票する。正体を明かし、通算に足す。</summary>
        public bool Vote(int v)
        {
            var c = Comparison;
            if (c == null || c.Voted || v < 0 || v > 2) return false;
            c.vote = v;
            string key = v == 2 ? TallyTie : (v == 0) == c.aHasKnowledge ? TallyKnowledge : TallyPlain;
            s.Platform.SetInt(key, s.Platform.GetInt(key, 0) + 1);
            SetStatus(c.Reveal(), false);
            return true;
        }

        /// <summary>通算の勝敗を消す。</summary>
        public void ResetTally()
        {
            s.Platform.DeleteKey(TallyKnowledge);
            s.Platform.DeleteKey(TallyPlain);
            s.Platform.DeleteKey(TallyTie);
            s.NotifyChanged();
        }
    }
}
