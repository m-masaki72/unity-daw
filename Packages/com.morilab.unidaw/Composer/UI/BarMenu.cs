using UnityEngine;

namespace UniDAW.Composer
{
    /// <summary>
    /// 小節の右クリックメニュー（トラッカーの行番号・セル、ピアノロールのルーラーで共通）：
    /// 固定 / コメント / AI 編集範囲 / 差分の採用・却下。
    /// </summary>
    public static class BarMenu
    {
        /// <param name="head">メニューの先頭に足す項目（トラッカーのセルの「この音から新しい楽器」など）。</param>
        public static void Show(ComposerContext ctx, int bar, int ch, Rect worldRect, System.Action<DawMenu> head = null)
        {
            var song = ctx.State.song;
            if (song == null || bar < 0) return;
            var c = ctx.Assist.Claude;
            string where = CommentCommands.Where(song, bar, ch);
            var m = ctx.NewMenu();
            if (head != null)
            {
                head(m);
                m.AddSeparator("");
            }
            if (c.Enabled)
                m.AddItem(Loc.T($"小節 {bar + 1} を固定（Claude に書き換えさせない）", $"Lock bar {bar + 1} (Claude keeps it)"), c.IsBarLocked(bar), () => c.ToggleBarLock(bar));
            m.AddItem(Loc.T($"{where} にコメントを書く…", $"Comment on {where}…"), false, () => ctx.Comments.RequestWrite(bar, ch));
            int[] spans = c.Enabled ? new[] { 1, 2, 4 } : new int[0];
            foreach (int n in spans)
            {
                int k = n;
                m.AddItem(Loc.T($"AI 編集範囲：ここから（{song.ChannelName(ch)}）/{n} 小節", $"AI Edit Range from here ({song.ChannelName(ch)})/{n} bar(s)"), false, () => c.ScopeBars(bar, bar + k - 1, ch));
            }
            if (c.HasRange) m.AddItem(Loc.T("AI 編集範囲を消す", "Clear AI Edit Range"), false, c.ClearRange);
            var changes = c.BarItems(bar, ch);
            if (changes.Count > 0)
            {
                m.AddSeparator("");
                m.AddItem(Loc.T($"{where} の Claude の変更を採用", $"Keep Claude's changes in {where}"), false, () => c.AcceptBar(bar, ch));
                if (c.CanReject(changes[0]))
                    m.AddItem(Loc.T($"{where} の Claude の変更を却下（元に戻す）", $"Reject Claude's changes in {where} (restore)"), false, () => c.RejectBar(bar, ch));
            }
            if (ctx.State.aiLockBars.Trim().Length > 0)
            {
                m.AddSeparator("");
                m.AddItem(Loc.T("小節の固定をすべて外す", "Unlock all bars"), false, c.ClearBarLocks);
            }
            m.DropDown(worldRect);
        }
    }
}
