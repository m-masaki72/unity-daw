using System;
using System.Collections.Generic;
using System.Linq;

namespace UniDAW.Composer
{
    // 小節単位の固定と AI 編集範囲（ルーラー・行番号の右クリックから）。
    public sealed partial class ClaudeAssist
    {
        string lockCacheText;
        HashSet<int> lockCache = new HashSet<int>();

        /// <summary>依頼欄の「書き換えない小節」で固定された小節（0 始まり）。</summary>
        HashSet<int> LockedBarsSetting()
        {
            if (State.aiLockBars != lockCacheText)
            {
                lockCacheText = State.aiLockBars;
                lockCache = ClaudePrompt.ParseBars(lockCacheText);
            }
            return lockCache;
        }

        public bool IsBarLocked(int bar) => LockedBarsSetting().Contains(bar);

        /// <summary>小節の固定を切り替える（「書き換えない小節」の欄も書き換わる）。</summary>
        public void ToggleBarLock(int bar)
        {
            if (bar < 0) return;
            var set = new HashSet<int>(LockedBarsSetting());
            if (!set.Add(bar)) set.Remove(bar);
            SetLockBars(FormatBars(set));
        }

        public void ClearBarLocks() => SetLockBars("");

        /// <summary>0 始まりの小節の集合を "1, 3-4" の形（1 始まり）にする。</summary>
        public static string FormatBars(IEnumerable<int> bars)
        {
            var list = bars.Where(b => b >= 0).Distinct().OrderBy(b => b).ToList();
            var parts = new List<string>();
            for (int i = 0; i < list.Count;)
            {
                int j = i;
                while (j + 1 < list.Count && list[j + 1] == list[j] + 1) j++;
                parts.Add(j > i ? $"{list[i] + 1}-{list[j] + 1}" : $"{list[i] + 1}");
                i = j + 1;
            }
            return string.Join(", ", parts);
        }

        /// <summary>小節 from〜to（0 始まり・両端含む）を AI 編集範囲にして、カーソルを頭へ。</summary>
        public void ScopeBars(int from, int to, int ch)
        {
            var song = s.Song;
            if (song == null || s.CurrentPattern == null) return;
            if (to < from) (from, to) = (to, from);
            SetRange(State.patternIndex, ch, from, to + 1, State.orderIndex);
            s.SetCursor(Math.Max(0, from) * s.Song.BarRows, ch, 0);
            FocusRange();
        }
    }
}
