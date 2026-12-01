using System;
using System.Linq;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 右ゾーンの Assist タブ（AI コンソール）：対象（区分・チャンネル・範囲のパンくず）→ できること → 自然言語の依頼 → 案 ‹›。
    /// その下に小節コメント。Claude を使わない道具は <see cref="ToolsPanel"/>。
    /// </summary>
    public sealed class AssistPanel : VisualElement
    {
        readonly ComposerContext ctx;
        readonly SegmentedControl areaTabs;
        readonly MenuChip channelChip, templateChip, historyChip, aiModelChip, aiBackendChip;
        readonly Label crumb, actionHelp;
        readonly NumberBox aiRowsBox;
        readonly Button[] actionButtons = new Button[AiAction.All.Length];
        string shownPlaceholder;
        readonly TextField aiPrompt, keyField;
        readonly Button aiSend, aiNew, aiCancel, aiLater, pinButton, suggestButton;
        readonly Label aiStatus, keyInfo;
        readonly VisualElement candBox, candTable, keyRow;
        readonly Button candOriginal, candPrev, candNext;
        readonly Label candName, candComment, checkInfo;
        string shownTableKey;
        readonly VisualElement changeBox, changeList;
        readonly Label changeHead;
        string shownChangeKey;
        const int MaxChangeRows = 12;
        readonly Button draftNextButton;
        readonly ToggleChip draftAutoChip, draftFinishChip;
        readonly ToggleChip[] lockChips;
        readonly TextField lockBars;
        readonly VisualElement draftRow, critiqueBox, nextRow;
        readonly Label draftInfo, critiqueText;
        readonly CommentBox commentBox;
        ClaudeReply.Suggestion shownCritique;
        readonly VisualElement aiSection;

        AssistCommands A => ctx.Assist;
        ClaudeAssist C => A.Claude;

        public AssistPanel(ComposerContext ctx)
        {
            this.ctx = ctx;
            lockChips = new ToggleChip[ctx.State.Channels];
            AddToClassList("cd-assist");

            var ai = aiSection = Section(Loc.T("Claude に頼む", "Ask Claude"));
            ai.AddToClassList("cd-assist-ai");

            // ---- 対象：区分 → パンくず（チャンネル › 範囲）
            areaTabs = new SegmentedControl(AiAction.AreaNames, i => { C.SetArea((AiArea)i); Refresh(); });
            areaTabs.AddToClassList("cd-assist-areas");
            areaTabs.tooltip = Loc.T("何を頼むか：パート（カーソルのチャンネル）/ 曲全体 / 音色 / ミックス", "What to ask about: a part (the cursor channel) / the whole song / a sound / the mix");
            ai.Add(areaTabs);
            var crumbRow = Row(ai);
            crumbRow.AddToClassList("cd-assist-crumb");
            channelChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Enumerable.Range(0, ctx.State.Channels).Select(C.PartLabel).ToArray(), C.PartScope.channel, C.SetPartChannel),
                Loc.T("頼むチャンネル（カーソルのチャンネル）。パート名は役割から", "The channel to ask about (the cursor channel). The part name comes from its role"));
            crumbRow.Add(channelChip);
            pinButton = new Button(() => { C.TogglePin(); Refresh(); })
            {
                text = Loc.T("ピン", "Pin"),
                tooltip = Loc.T("今の場所（パターン・チャンネル・範囲）を留める。留めている間はカーソルを動かしても頼む場所は変わらない",
                    "Pin the current place (pattern, channel, range). While pinned, moving the cursor does not change where the request goes")
            };
            pinButton.AddToClassList("cd-assist-pin");
            crumbRow.Add(pinButton);
            crumb = Info();
            crumb.AddToClassList("cd-assist-crumb-text");
            crumbRow.Add(crumb);
            aiRowsBox = new NumberBox(Loc.T("長さ（行）", "Rows"), 1, Pattern.MaxRows, 1, "0", v => A.SetRows((int)v), Loc.T("選択がないときに書く長さ（カーソル行から）。範囲は 3 表示で青く光ります", "Length to write from the cursor row when nothing is selected. The range glows blue in every view"));
            crumbRow.Add(aiRowsBox);

            // ---- できること
            var actionRow = Row(ai);
            for (int i = 0; i < actionButtons.Length; i++)
            {
                int k = i;
                var act = AiAction.All[i];
                var b = new Button(() => { C.SetAction(k); Refresh(); }) { text = act.Name, tooltip = act.Help };
                b.AddToClassList("cd-assist-task");
                actionButtons[i] = b;
                actionRow.Add(b);
            }
            actionHelp = Info();
            actionHelp.AddToClassList("cd-assist-help");
            ai.Add(actionHelp);
            // 下ゾーンで開いている画面に合う「できること」を勧める（押したときだけ切り替える）
            suggestButton = new Button(() => { int k = C.SuggestedAction; if (k >= 0) C.SetAction(k); Refresh(); })
            {
                tooltip = Loc.T("下で開いている画面に合わせて、頼むことを切り替える", "Switch what to ask to match the view open below")
            };
            suggestButton.AddToClassList("cd-assist-suggest");
            ai.Add(suggestButton);

            // ---- 自然言語の依頼
            aiPrompt = new TextField { multiline = true, tooltip = Loc.T("頼みたいことを自由に書く。空欄でも頼めます", "Describe what you want in your own words. It can be left empty") };
            aiPrompt.AddToClassList("cd-assist-prompt");
            aiPrompt.textEdition.hidePlaceholderOnFocus = true;
            aiPrompt.RegisterValueChangedCallback(e => C.SetPrompt(e.newValue));
            ai.Add(aiPrompt);

            // 送信：案があって同じ対象なら「案 n を直す」が主、「新しく頼む」が副
            var sendRow = Row(ai);
            aiSend = new Button(() => { if (C.RefinesCurrent) C.Refine(); else C.Request(); ctx.FocusMain(); });
            aiSend.AddToClassList("cd-assist-send");
            aiNew = new Button(() => { C.Request(); ctx.FocusMain(); })
            {
                text = Loc.T("新しく頼む", "New Request"),
                tooltip = Loc.T("今の案を直すのでなく、依頼欄の言葉で新しく 3 案をもらう", "Get 3 new options from the request box instead of revising the current one"),
            };
            aiLater = new Button(() => { C.SaveAsComment(); Refresh(); })
            {
                text = Loc.T("あとで頼む", "Later"),
                tooltip = Loc.T("依頼欄の言葉を、頼む場所の頭の小節へコメントとして残す。小節コメントの「全部 Claude に直してもらう」でまとめて頼めます",
                    "Save the request as a comment on the first bar of the place. Ask for all of them later with \"Have Claude address all\" under Bar Comments")
            };
            aiCancel = new Button(C.Cancel) { text = Loc.T("中止", "Cancel"), tooltip = Loc.T("Claude への依頼を取り消す", "Cancel the request to Claude") };
            historyChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Enumerable.Range(0, C.HistoryCount).Select(C.HistoryLabel).ToArray(), -1, i => { C.UseHistory(i); Refresh(); }),
                Loc.T("前に頼んだ操作と言葉を依頼欄に戻す（送りはしない）", "Put an earlier action and request back in the box (does not send)")) { Text = Loc.T("履歴", "History") };
            templateChip = new MenuChip(a => ctx.ShowChoiceMenu(a, ClaudePrompt.DraftPresets.Select(p => p.name).ToArray(), -1, i => { C.UseDraftPreset(i); Refresh(); }),
                Loc.T("曲の下書きのひな形（ボス戦・フィールドなど）。選ぶと依頼欄に入る。書き足してから頼んでよい", "Song draft templates (boss battle, overworld, ...). Picking one fills the request box; edit it before sending if you like")) { Text = Loc.T("ひな形", "Template") };
            sendRow.Add(aiSend);
            sendRow.Add(aiNew);
            sendRow.Add(aiLater);
            sendRow.Add(aiCancel);
            sendRow.Add(historyChip);
            sendRow.Add(templateChip);
            aiStatus = Info();
            ai.Add(aiStatus);

            // 曲の下書きの進行
            draftRow = Row(ai);
            draftNextButton = new Button(() => { C.DraftNext(); ctx.FocusMain(); }) { text = Loc.T("次へ ▶", "Next ▶"), tooltip = Loc.T("いまの案で決めて、下書きの次の段を頼む", "Keep this option and ask for the next draft step") };
            draftAutoChip = new ToggleChip(Loc.T("おまかせ", "Auto"), C.SetDraftAuto, Loc.T("オン：最後まで自動で進める / オフ：段ごとに 3 案から選んで「次へ」", "On: run to the end automatically / Off: pick from 3 options at each step, then Next"));
            draftFinishChip = new ToggleChip(Loc.T("仕上げまで", "Finish"), C.SetDraftFinish, Loc.T("オン：下書きの後、続けてミックス・マスタリング・講評まで頼む", "On: after the draft, also ask for mix, mastering and critique"));
            draftRow.Add(draftNextButton);
            draftRow.Add(draftAutoChip);
            draftRow.Add(draftFinishChip);
            draftInfo = Info();
            ai.Add(draftInfo);

            // ---- 案：‹ 案 n / 3 › と元に戻す・試聴
            candBox = new VisualElement();
            candBox.AddToClassList("cd-assist-cands");
            ai.Add(candBox);
            var candRow = Row(candBox);
            candOriginal = new Button(() => { C.Choose(-1); ctx.FocusMain(); }) { text = Loc.T("元に戻す", "Original"), tooltip = Loc.T("依頼前の内容に戻す", "Back to before the request") };
            candPrev = new Button(() => { C.Choose(Math.Max(0, C.Chosen - 1)); ctx.FocusMain(); }) { text = "‹", tooltip = Loc.T("前の案（Ctrl+Alt+←）", "Previous option (Ctrl+Alt+Left)") };
            candName = ComposerContext.StyledLabel("", "cd-assist-cand-name");
            candNext = new Button(() => { C.Choose(Math.Min(C.CandidateCount - 1, C.Chosen + 1)); ctx.FocusMain(); }) { text = "›", tooltip = Loc.T("次の案（Ctrl+Alt+→）", "Next option (Ctrl+Alt+Right)") };
            candOriginal.AddToClassList("cd-assist-cand");
            candPrev.AddToClassList("cd-assist-cand");
            candNext.AddToClassList("cd-assist-cand");
            candRow.Add(candOriginal);
            candRow.Add(candPrev);
            candRow.Add(candName);
            candRow.Add(candNext);
            candRow.Add(new Button(() => { ctx.Transport.PlayPatternFrom(C.AuditionRow); ctx.FocusMain(); }) { text = Loc.T("▶ 試聴", "▶ Preview"), tooltip = Loc.T("提案した範囲の頭からパターンを鳴らす", "Play the pattern from the start of the suggested range") });
            candComment = Info();
            candBox.Add(candComment);
            // 案ごとの数値（押すとその案を書き込む）と自動チェックの結果
            candTable = new VisualElement();
            candTable.AddToClassList("cd-assist-table");
            candBox.Add(candTable);
            checkInfo = Info();
            candBox.Add(checkInfo);
            // 変更欄：項目ごとの採用・却下（差分の印は 3 表示に出る）
            changeBox = new VisualElement();
            changeBox.AddToClassList("cd-assist-changes");
            ai.Add(changeBox);
            var changeTop = Row(changeBox);
            changeHead = ComposerContext.StyledLabel("", "cd-assist-change-head");
            changeTop.Add(changeHead);
            changeTop.Add(new Button(() => { C.AcceptAllChanges(); ctx.FocusMain(); })
            {
                text = Loc.T("すべて採用", "Accept All"),
                tooltip = Loc.T("差分の印と変更欄を閉じる（曲はそのまま）", "Close the diff marks and this list (the song stays as is)")
            });
            changeList = new VisualElement();
            changeBox.Add(changeList);

            // 講評と次の一手
            critiqueBox = new VisualElement();
            ai.Add(critiqueBox);
            critiqueText = Info();
            critiqueBox.Add(critiqueText);
            nextRow = Row(critiqueBox);

            // ---- 設定はたたんでおく
            var more = new Foldout { text = Loc.T("設定（書き換えない場所・モデル・接続）", "Settings (locks, model, connection)"), value = false };
            more.AddToClassList("cd-assist-more");
            ai.Add(more);
            var lockRow = Row(more);
            lockRow.Add(Info(Loc.T("書き換えないチャンネル", "Keep channels")));
            for (int ch = 0; ch < lockChips.Length; ch++)
            {
                int c = ch;
                lockChips[ch] = new ToggleChip(ctx.State.ChannelName(ch), on => C.SetChannelLock(c, on), Loc.T($"ch{ch} {ctx.State.ChannelName(ch)} を Claude に書き換えさせない（下書きでも飛ばす）", $"Keep Claude from rewriting ch{ch} {ctx.State.ChannelName(ch)} (skipped in drafts too)"));
                lockRow.Add(lockChips[ch]);
            }
            var barRow = Row(more);
            barRow.Add(Info(Loc.T("書き換えない小節", "Keep bars")));
            lockBars = new TextField { isDelayed = true, tooltip = Loc.T("書き換えさせない小節（パターン内の 1 始まり）。例: 1, 3-4。そこにある音は残し、提案はつながるように書かせます", "Bars to keep (1-based within the pattern). e.g. 1, 3-4. Notes there stay and the suggestion is written to connect with them") };
            lockBars.AddToClassList("cd-assist-bars");
            lockBars.RegisterValueChangedCallback(e => C.SetLockBars(e.newValue));
            barRow.Add(lockBars);
            var setRow = Row(more);
            aiModelChip = new MenuChip(a => ctx.ShowChoiceMenu(a, ClaudePrompt.ModelNames, ctx.State.aiModel, C.SetModel), Loc.T("使うモデル", "Model"));
            aiBackendChip = new MenuChip(a => ctx.ShowChoiceMenu(a, ClaudeClient.BackendNames, (int)ClaudeClient.Backend, i => { ClaudeClient.Backend = (ClaudeBackend)i; Refresh(); }),
                Loc.T("接続方法：自動（API キーがあれば API、なければローカルの Claude Code）/ Claude Code（claude -p、ログイン済みのアカウントを使う）/ API キー", "Connection: Auto (API if a key is set, otherwise local Claude Code) / Claude Code (claude -p, uses the logged-in account) / API key"));
            setRow.Add(aiModelChip);
            setRow.Add(aiBackendChip);
            setRow.Add(new Button(() => keyRow.style.display = keyRow.style.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None) { text = Loc.T("API キー…", "API Key…"), tooltip = Loc.T("Anthropic の API キーを入力・消去する欄を開く", "Open the field to enter or clear the Anthropic API key") });
            keyRow = Row(more);
            keyRow.style.display = DisplayStyle.None;
            keyField = new TextField { isPasswordField = true, tooltip = Loc.T("Anthropic の API キー。この PC の EditorPrefs に保存し、プロジェクトには書きません", "Anthropic API key. Stored in this PC's prefs, never in the project") };
            keyField.AddToClassList("cd-assist-key");
            keyRow.Add(keyField);
            keyRow.Add(new Button(() => { ClaudeClient.StoredKey = keyField.value; keyField.SetValueWithoutNotify(""); keyRow.style.display = DisplayStyle.None; Refresh(); }) { text = Loc.T("保存", "Save"), tooltip = Loc.T("API キーをこの PC に保存", "Save the API key on this PC") });
            keyRow.Add(new Button(() => { ClaudeClient.StoredKey = ""; Refresh(); }) { text = Loc.T("消去", "Clear"), tooltip = Loc.T("保存した API キーを消す", "Remove the saved API key") });
            keyInfo = Info();
            more.Add(keyInfo);

            // ---- 小節コメント：メモを付けて、まとめて Claude に直してもらう
            var com = Section(Loc.T("小節コメント", "Bar Comments"));
            commentBox = new CommentBox(ctx);
            com.Add(commentBox);
        }

        VisualElement Section(string title)
        {
            var sec = new VisualElement();
            sec.AddToClassList("cd-assist-sec");
            sec.Add(ComposerContext.Title(title));
            Add(sec);
            return sec;
        }

        static Label Info(string text = "") => ComposerContext.StyledLabel(text, "cd-assist-info");

        static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("cd-assist-row");
            parent.Add(row);
            return row;
        }

        static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>講評を表示し、次の一手をボタンにする（講評が変わったときだけ作り直す）。</summary>
        void RefreshCritique()
        {
            var cr = C.Critique;
            Show(critiqueBox, cr != null);
            nextRow.SetEnabled(!C.Busy);
            if (cr == shownCritique) return;
            shownCritique = cr;
            nextRow.Clear();
            if (cr == null) return;
            critiqueText.text = Loc.T("講評: ", "Critique: ") + cr.comment + (cr.points.Length > 0 ? "\n・" + string.Join("\n・", cr.points) : "");
            for (int i = 0; i < cr.next.Length; i++)
            {
                int k = i;
                var n = cr.next[i];
                var b = new Button(() => { C.RunNext(k); ctx.FocusMain(); }) { text = n.label, tooltip = $"{n.target}: {n.request}" };
                b.AddToClassList("cd-assist-next");
                nextRow.Add(b);
            }
        }

        /// <summary>案ごとの数値の表（案・選択・数値が変わったときだけ作り直す）。行を押すとその案を書き込む。</summary>
        void RefreshTable()
        {
            var sb = new System.Text.StringBuilder().Append(C.Chosen).Append(C.Busy);
            for (int k = 0; k < C.CandidateCount; k++) sb.Append('|').Append(C.CandidateStats(k));
            string key = sb.ToString();
            bool any = Enumerable.Range(0, C.CandidateCount).Any(k => C.CandidateStats(k).Length > 0);
            Show(candTable, any);
            if (key == shownTableKey) return;
            shownTableKey = key;
            candTable.Clear();
            if (!any) return;
            for (int i = 0; i < C.CandidateCount; i++)
            {
                int k = i;
                var row = new Button(() => { C.Choose(k); ctx.FocusMain(); }) { tooltip = C.CandidateComment(k) };
                row.AddToClassList("cd-assist-table-row");
                row.EnableInClassList("on", k == C.Chosen);
                row.SetEnabled(!C.Busy);
                row.Add(ComposerContext.StyledLabel(C.CandidateLabel(k), "cd-assist-table-name"));
                row.Add(ComposerContext.StyledLabel(C.CandidateStats(k), "cd-assist-table-stats"));
                candTable.Add(row);
            }
        }

        /// <summary>変更欄（項目・選択が変わったときだけ作り直す）。文面を押すとその行へ、採用で印を消し、却下でその項目を依頼前に戻す。</summary>
        void RefreshChanges()
        {
            var items = C.ChangeItems();
            Show(changeBox, items.Count > 0);
            if (items.Count == 0) return;
            changeHead.text = C.ReviewingComments
                ? Loc.T($"コメントの直し {items.Count} 件", $"{items.Count} comment fix(es)")
                : (C.ShowingBefore ? Loc.T("依頼前を再生中・", "Playing before · ") : "")
                  + Loc.T($"変更 {items.Count} 件（再生中 Tab で前⇄後）", $"{items.Count} change(s) (Tab while playing: before ⇄ after)");
            var labels = items.Select(it => C.DiffLabel(it)).ToList();
            string key = C.Chosen + "|" + C.Busy + "|" + string.Join("\n", labels);
            if (key == shownChangeKey) return;
            shownChangeKey = key;
            changeList.Clear();
            for (int i = 0; i < items.Count && i < MaxChangeRows; i++)
            {
                var it = items[i];
                bool canReject = C.CanReject(it);
                var row = Row(changeList);
                row.AddToClassList("cd-assist-change-row");
                var text = ComposerContext.StyledLabel(labels[i], "cd-assist-change-text");
                text.enableRichText = true;
                text.EnableInClassList(it.kind.ToString().ToLowerInvariant(), true);
                if (it.Row >= 0) text.RegisterCallback<PointerDownEvent>(_ => { C.GoToChange(it); ctx.FocusMain(); });
                row.Add(text);
                row.Add(new Button(() => { C.Accept(it); ctx.FocusMain(); }) { text = Loc.T("採用", "Keep"), tooltip = Loc.T("この変更を残して印を消す", "Keep this change and clear its mark") });
                var reject = new Button(() => { C.Reject(it); ctx.FocusMain(); })
                {
                    text = Loc.T("却下", "Reject"),
                    tooltip = canReject ? Loc.T("この変更だけ依頼前に戻す", "Put just this back to before the request") : Loc.T("案を書き込んでいるときに使えます", "Available while an option is written")
                };
                reject.SetEnabled(canReject);
                row.Add(reject);
            }
            if (items.Count > MaxChangeRows) changeList.Add(Info(Loc.T($"ほか {items.Count - MaxChangeRows} 件", $"{items.Count - MaxChangeRows} more")));
        }

        /// <summary>対象の区分・パンくず・できることの表示。</summary>
        void RefreshTarget(ComposerState st)
        {
            var act = C.Action;
            int index = C.ActionIndex;
            areaTabs.SetIndex((int)act.area);
            areaTabs.SetEnabled(!C.Busy);
            bool perChannel = act.area == AiArea.Part || act.area == AiArea.Sound;
            bool pinned = C.Pinned;
            Show(channelChip, perChannel);
            channelChip.Text = C.PartLabel(C.PartScope.channel);
            Show(pinButton, perChannel);
            pinButton.EnableInClassList("on", pinned);
            pinButton.SetEnabled(!C.Busy);
            crumb.text = C.ScopeLine();
            bool notes = ClaudePrompt.IsNoteTarget(st.aiTarget);
            bool selected = false;
            if (notes && st.CurrentPattern != null) C.NoteScope(out _, out _, out selected);
            Show(aiRowsBox, notes && !selected && !pinned);
            aiRowsBox.SetValueWithoutNotify(st.assistRows);
            for (int i = 0; i < actionButtons.Length; i++)
            {
                Show(actionButtons[i], AiAction.All[i].area == act.area);
                actionButtons[i].EnableInClassList("on", i == index);
                actionButtons[i].SetEnabled(!C.Busy);
            }
            actionHelp.text = act.Help;
            int suggest = C.SuggestedAction;
            Show(suggestButton, suggest >= 0);
            if (suggest >= 0) suggestButton.text = Loc.T("開いている画面に合わせる：", "Match the open view: ") + AiAction.All[suggest].Name;
        }

        public void Refresh()
        {
            var st = ctx.State;
            bool has = st.song != null && st.CurrentPattern != null;
            SetEnabled(has);
            aiSection.style.display = C.Enabled ? DisplayStyle.Flex : DisplayStyle.None;
            if (has) commentBox.Refresh();
            RefreshTarget(st);

            bool refine = C.RefinesCurrent;
            string ph = refine ? Loc.T("直したいことを書く（例：後半をもっと跳ねて / 最後は主音で終わって）", "What to change (e.g. more bounce in the second half / end on the tonic)") : C.Action.Example;
            if (ph != shownPlaceholder) { shownPlaceholder = ph; aiPrompt.textEdition.placeholder = ph; }
            aiPrompt.SyncValue(st.aiPrompt);
            aiSend.text = C.Busy ? Loc.T("Claude が考え中…", "Claude is thinking…")
                : refine ? Loc.T($"{C.CandidateLabel(C.Chosen)} を直す", $"Refine {C.CandidateLabel(C.Chosen)}")
                : Loc.T("Claude に頼む：", "Ask Claude: ") + C.Action.Name;
            aiSend.tooltip = refine
                ? Loc.T("いま書き込まれている案を、依頼欄の言葉で直した 3 案をもらう。「元に戻す」は最初の依頼の前に戻る", "Get 3 revisions of the current option, following the request box. Original returns to before the first request")
                : Loc.T("曲の内容と頼みごとを送り、3 案を書き込みます（Ctrl+Z で戻せます）", "Send the song and your request, then write 3 options in (Ctrl+Z undoes)");
            aiSend.SetEnabled(!C.Busy);
            Show(aiNew, refine && !C.Busy);
            Show(aiLater, ClaudePrompt.IsNoteTarget(st.aiTarget) && !refine && !C.Busy);
            aiLater.SetEnabled(!string.IsNullOrWhiteSpace(st.aiPrompt) && ctx.Session.CanEdit());
            aiCancel.SetEnabled(C.CanCancel);
            historyChip.SetEnabled(!C.Busy && C.HistoryCount > 0);
            Show(templateChip, st.aiTarget == AiTarget.Draft);
            aiStatus.text = C.Status;
            aiStatus.EnableInClassList("error", C.StatusIsError);

            bool draftUi = C.Drafting || st.aiTarget == AiTarget.Draft;
            Show(draftRow, draftUi);
            draftNextButton.SetEnabled(C.Drafting && !C.Busy);
            draftAutoChip.Value = st.aiDraftAuto;
            draftFinishChip.Value = st.aiDraftFinish;
            draftInfo.text = C.DraftProgress;
            Show(draftInfo, C.Drafting);
            RefreshCritique();

            int n = C.CandidateCount, chosen = C.Chosen;
            Show(candBox, n > 0);
            candOriginal.SetEnabled(!C.Busy && chosen >= 0);
            candOriginal.EnableInClassList("on", chosen < 0);
            candPrev.SetEnabled(!C.Busy && chosen > 0);
            candNext.SetEnabled(!C.Busy && chosen < n - 1);
            candName.text = chosen >= 0 ? $"{C.CandidateLabel(chosen)} / {n}" : Loc.T($"元 / {n}", $"Orig / {n}");
            candComment.text = chosen >= 0 ? C.CandidateComment(chosen) : "";
            Show(candComment, chosen >= 0 && !string.IsNullOrEmpty(candComment.text));
            RefreshTable();
            RefreshChanges();
            checkInfo.text = C.CheckSummary ?? "";
            Show(checkInfo, C.CheckSummary != null);

            aiModelChip.Text = ClaudePrompt.ModelNames[Math.Max(0, Math.Min(ClaudePrompt.ModelNames.Length - 1, st.aiModel))];
            for (int ch = 0; ch < lockChips.Length; ch++) lockChips[ch].Value = C.IsChannelLocked(ch);
            lockBars.SyncValue(st.aiLockBars);
            aiBackendChip.Text = Loc.T("接続: ", "Connection: ") + ClaudeClient.BackendNames[(int)ClaudeClient.Backend];
            keyInfo.text = ClaudeClient.Describe();
        }
    }
}
