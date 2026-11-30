using System.Collections.Generic;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>トラッカー・ステップのセルに付ける AI の印（依頼の範囲と、依頼前からの差分）。</summary>
    public static class AiMarks
    {
        /// <summary>
        /// 行 row・チャンネル ch のセル e に印を付ける。scope は <see cref="ClaudeAssist.ShownScope"/>、
        /// rows / rowsCh は <see cref="ClaudeAssist.DiffRows"/> の結果。
        /// </summary>
        public static void Apply(VisualElement e, in AiScope scope, Dictionary<int, AiDiffKind> rows, int rowsCh, int row, int ch)
        {
            e.EnableInClassList("ai-scope", ClaudeAssist.InScope(scope, row, ch));
            if (rows == null || ch != rowsCh || !rows.TryGetValue(row, out var dk)) dk = AiDiffKind.Whole;
            e.EnableInClassList("ai-added", dk == AiDiffKind.Added);
            e.EnableInClassList("ai-removed", dk == AiDiffKind.Removed);
            e.EnableInClassList("ai-changed", dk == AiDiffKind.Changed);
        }
    }
}
