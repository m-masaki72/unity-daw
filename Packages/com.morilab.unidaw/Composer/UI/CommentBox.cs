using System.Text;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// Assist タブの「小節コメント」：カーソルの小節にメモを付け、まとめて Claude に直してもらい、
    /// 直しを小節×チャンネルごとに採用 / 却下する。
    /// </summary>
    public sealed class CommentBox : VisualElement
    {
        readonly ComposerContext ctx;
        readonly Label whereLabel, progress, reviewInfo;
        readonly TextField field;
        readonly VisualElement list, reviewBox, reviewList;
        readonly Button addressButton;
        string listKey = "", reviewKey = "";

        CommentCommands Cm => ctx.Comments;
        ClaudeAssist C => ctx.Assist.Claude;

        public CommentBox(ComposerContext ctx)
        {
            this.ctx = ctx;
            AddToClassList("cd-comments");
            Add(ComposerContext.StyledLabel(Loc.T("小節を右クリックでもコメント・固定できますわ", "Right-click a bar to comment or lock it as well"), "cd-assist-info"));

            var row = new VisualElement();
            row.AddToClassList("cd-assist-row");
            whereLabel = ComposerContext.StyledLabel("", "cd-comment-where");
            row.Add(whereLabel);
            Add(row);
            var inRow = new VisualElement();
            inRow.AddToClassList("cd-assist-row");
            field = new TextField { tooltip = Loc.T("カーソルの小節・チャンネルへのメモ。例: ここもっと跳ねて / 終わりを解決させたい", "A note on the cursor's bar and channel. e.g. make this bouncier / resolve the ending") };
            field.AddToClassList("cd-comment-field");
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == UnityEngine.KeyCode.Return || e.keyCode == UnityEngine.KeyCode.KeypadEnter) { AddFromField(); e.StopPropagation(); }
            }, TrickleDown.TrickleDown);
            inRow.Add(field);
            inRow.Add(new Button(AddFromField) { text = Loc.T("追加", "Add"), tooltip = Loc.T("カーソルの小節にコメントを付ける（Enter でも）", "Attach the comment to the cursor's bar (or press Enter)") });
            Add(inRow);

            list = new VisualElement();
            list.AddToClassList("cd-comment-list");
            Add(list);

            addressButton = new Button(() => { C.AddressComments(); ctx.Session.NotifyChanged(); })
            {
                tooltip = Loc.T("未対応のコメントをチャンネルごとに Claude に直してもらう。コメントの無い小節は固定され、終わると差分を小節ごとに採用 / 却下できます",
                    "Have Claude address the open comments channel by channel. Bars without comments are locked; afterwards accept or reject the changes bar by bar")
            };
            Add(ComposerContext.ButtonRow(addressButton));
            progress = ComposerContext.StyledLabel("", "cd-assist-info");
            Add(progress);

            reviewBox = new VisualElement();
            reviewBox.AddToClassList("cd-comment-review");
            reviewBox.Add(ComposerContext.StyledLabel(Loc.T("直しの確認（緑＝足した音、赤枠＝消した音）", "Review the changes (green = added, red outline = removed)"), "cd-assist-step"));
            reviewList = new VisualElement();
            reviewBox.Add(reviewList);
            reviewBox.Add(ComposerContext.ButtonRow(
                new Button(() => C.AcceptAll()) { text = Loc.T("全部採用", "Accept All"), tooltip = Loc.T("残りの直しをすべてそのまま使う", "Keep every remaining change") },
                new Button(() => C.RejectAll()) { text = Loc.T("全部却下", "Reject All"), tooltip = Loc.T("残りの直しをすべて元に戻す（Ctrl+Z で戻せます）", "Restore every remaining bar (Ctrl+Z undoes)") }));
            reviewInfo = ComposerContext.StyledLabel("", "cd-assist-info");
            Add(reviewInfo);
            Add(reviewBox);
        }

        void AddFromField()
        {
            if (Cm.Add(field.value)) field.SetValueWithoutNotify("");
        }

        public void Refresh()
        {
            var song = ctx.State.song;
            if (song == null) return;
            whereLabel.text = Loc.T("ここに書く：", "Comment on: ") + CommentCommands.Where(song, Cm.CursorBar, ctx.State.cursorCh);
            if (Cm.FocusRequested)
            {
                Cm.FocusRequested = false;
                schedule.Execute(() => field.Focus());
            }
            RefreshList(song);
            int open = Cm.OpenCount;
            addressButton.text = C.AddressingComments
                ? Loc.T("コメント対応中…", "Addressing comments…")
                : Loc.T($"全部 Claude に直してもらう（{open} 件）", $"Have Claude address all ({open})");
            addressButton.SetEnabled(open > 0 && !C.Busy && ctx.Session.CanEdit());
            progress.text = C.CommentProgress;
            RefreshReview(song);
        }

        void RefreshList(Song song)
        {
            var items = Cm.List;
            var sb = new StringBuilder();
            foreach (var c in items) sb.Append(c?.bar).Append('|').Append(c?.channel).Append('|').Append(c?.resolved).Append('|').Append(c?.text).Append('|').Append(c?.reply).Append('\n');
            string key = sb.ToString();
            if (key == listKey) return;
            listKey = key;
            list.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                var c = items[i];
                if (c == null) continue;
                int idx = i;
                var item = new VisualElement();
                item.AddToClassList("cd-comment");
                item.EnableInClassList("resolved", c.resolved);
                var head = new VisualElement();
                head.AddToClassList("cd-assist-row");
                var jump = new Button(() => { Cm.Jump(idx); ctx.FocusMain(); }) { text = CommentCommands.Where(song, c.bar, c.channel), tooltip = Loc.T("この小節へ移動", "Go to this bar") };
                jump.AddToClassList("cd-comment-jump");
                head.Add(jump);
                var text = new Label(c.text);
                text.AddToClassList("cd-comment-text");
                head.Add(text);
                head.Add(new Button(() => Cm.SetResolved(idx, !c.resolved))
                {
                    text = c.resolved ? "↺" : "✓",
                    tooltip = c.resolved ? Loc.T("未対応に戻す", "Reopen") : Loc.T("済みにする", "Mark as done")
                });
                head.Add(new Button(() => Cm.Remove(idx)) { text = "×", tooltip = Loc.T("コメントを消す", "Delete the comment") });
                item.Add(head);
                if (!string.IsNullOrEmpty(c.reply))
                    item.Add(ComposerContext.StyledLabel("Claude: " + c.reply, "cd-comment-reply"));
                list.Add(item);
            }
        }

        void RefreshReview(Song song)
        {
            var items = C.ReviewItems;
            bool here = C.ReviewBase != null;
            reviewBox.style.display = here && items.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            reviewInfo.text = items.Count > 0 && !here
                ? Loc.T($"パターン「{C.ReviewPatternName}」に確認待ちの直しが {items.Count} 件あります", $"{items.Count} change(s) awaiting review in pattern \"{C.ReviewPatternName}\"")
                : "";
            var sb = new StringBuilder();
            foreach (var (bar, ch) in items) sb.Append(bar).Append(',').Append(ch).Append(';');
            string key = sb.ToString();
            if (key == reviewKey) return;
            reviewKey = key;
            reviewList.Clear();
            foreach (var (bar, ch) in items)
            {
                int b = bar, c = ch;
                var row = new VisualElement();
                row.AddToClassList("cd-assist-row");
                var jump = new Button(() => { ctx.Session.SetCursor(b * CommentCommands.RowsPerBar(song), c, 0); ctx.FocusMain(); }) { text = CommentCommands.Where(song, b, c), tooltip = Loc.T("この小節へ移動", "Go to this bar") };
                jump.AddToClassList("cd-comment-jump");
                row.Add(jump);
                row.Add(new Button(() => C.AcceptBar(b, c)) { text = Loc.T("採用", "Accept"), tooltip = Loc.T("この直しを使う", "Keep this change") });
                row.Add(new Button(() => C.RejectBar(b, c)) { text = Loc.T("却下", "Reject"), tooltip = Loc.T("この小節を直す前に戻す", "Restore this bar to before the fix") });
                reviewList.Add(row);
            }
        }
    }
}
