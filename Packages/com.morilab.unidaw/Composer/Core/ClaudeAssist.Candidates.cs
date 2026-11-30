using System.Collections.Generic;

namespace UniDAW.Composer
{
    /// <summary>案ごとの数値・自動チェックの結果と、依頼の履歴。</summary>
    public sealed partial class ClaudeAssist
    {
        /// <summary>履歴に残す依頼の数。</summary>
        public const int MaxHistory = 10;

        List<string> candidateStats;
        readonly List<(int action, string text)> history = new List<(int, string)>();

        /// <summary>候補 i の呼び名（案1…）。</summary>
        public string CandidateLabel(int i) => Loc.T($"案{i + 1}", $"#{i + 1}");

        /// <summary>候補 i の数値（音数・キー内の割合など）。ノートの依頼でなければ空。</summary>
        public string CandidateStats(int i) => candidateStats != null && i >= 0 && i < candidateStats.Count ? candidateStats[i] : "";

        /// <summary>自動チェックで頼み直したときの一行（なければ null）。</summary>
        public string CheckSummary { get; private set; }

        /// <summary>1 回の依頼の結果（自動チェックで頼み直したか・問題の数も持つ）。</summary>
        internal sealed class Side
        {
            public List<ClaudeReply.Suggestion> list;
            public string error;
            public bool retried;
            public int problemsBefore, problemsAfter;
        }

        // ---- 履歴：Assist から送った依頼（操作と言葉）。新しい順、同じものは先頭へ寄せる

        public int HistoryCount => history.Count;

        /// <summary>履歴 i の一行（操作名：依頼の頭）。</summary>
        public string HistoryLabel(int i)
        {
            if (i < 0 || i >= history.Count) return "";
            var (a, text) = history[i];
            string line = text.Replace('\n', ' ');
            if (line.Length > 40) line = line.Substring(0, 40) + "…";
            return AiAction.All[a].Name + Loc.T("：", ": ") + line;
        }

        void AddHistory(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var e = (ActionIndex, text.Trim());
            history.Remove(e);
            history.Insert(0, e);
            if (history.Count > MaxHistory) history.RemoveAt(history.Count - 1);
        }

        /// <summary>履歴 i の操作と言葉を依頼欄に戻す（送りはしない）。</summary>
        public void UseHistory(int i)
        {
            if (i < 0 || i >= history.Count) return;
            var (a, text) = history[i];
            SetOption(() =>
            {
                State.aiAction = a;
                State.aiTarget = AiAction.All[a].target;
                State.aiPrompt = text;
                if (!Pinnable(AiAction.All[a].area)) Unpin();
            });
        }
    }
}
