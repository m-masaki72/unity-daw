using System;
using System.Linq;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 入力支援（右ゾーンの Assist タブ）：スケール補正 / コード進行から伴奏生成 / メロディの続きの提案 / Claude。
    /// キー（主音・スケール）は Inspector タブの Song で決める。
    /// 操作はすべて <see cref="AssistCommands"/> に渡す。
    /// </summary>
    public sealed class AssistPanel : VisualElement
    {
        readonly ComposerContext ctx;
        readonly MenuChip bassChip, chordChip, drumChip;
        readonly ToggleChip fillChip;
        readonly TextField chordField;
        readonly Label chordInfo;
        readonly NumberBox rowsBox, tempBox;
        readonly Button rerollButton;
        readonly MenuChip aiModelChip, aiBackendChip, templateChip;
        readonly Button[] taskButtons = new Button[ClaudePrompt.Tasks.Length];
        readonly Label taskHelp, scopeInfo;
        readonly NumberBox aiRowsBox;
        readonly VisualElement scopeRow, candBox;
        string shownPlaceholder;
        readonly TextField aiPrompt, keyField;
        readonly Button aiSend, aiCancel;
        readonly Label aiStatus, keyInfo, scaleInfo;
        // 比較では 2 組分の案が並ぶ
        readonly Button[] candButtons = new Button[ClaudePrompt.CandidateCount * 2 + 1];
        readonly ToggleChip compareChip;
        readonly VisualElement candTable, compareBox, voteRow, tallyRow;
        readonly Label checkInfo, compareInfo, tallyInfo;
        string shownTableKey;
        readonly VisualElement keyRow;
        readonly Button refineButton, draftNextButton;
        readonly ToggleChip draftAutoChip, draftFinishChip;
        readonly ToggleChip[] lockChips;
        readonly TextField lockBars;
        readonly VisualElement draftRow, critiqueBox, nextRow, candRow;
        readonly Label draftInfo, critiqueText;
        readonly CommentBox commentBox;
        ClaudeReply.Suggestion shownCritique;

        AssistCommands A => ctx.Assist;

        public AssistPanel(ComposerContext ctx)
        {
            this.ctx = ctx;
            lockChips = new ToggleChip[ctx.State.Channels];
            AddToClassList("cd-assist");

            // ---- Claude：① 何を頼む → ② どんな感じに → ③ 頼む → 結果、の順に上から並べる
            var ai = Section(Loc.T("Claude に頼む", "Ask Claude"));
            ai.AddToClassList("cd-assist-ai");

            ai.Add(Step(Loc.T("① 何を頼む？", "① What to ask for?")));
            foreach (var (title, tasks) in ClaudePrompt.TaskGroups)
            {
                var g = Row(ai);
                var gl = new Label(title);
                gl.AddToClassList("cd-assist-group");
                g.Add(gl);
                foreach (int t in tasks)
                {
                    int k = t;
                    var b = new Button(() => { C.SetTask(k); Refresh(); }) { text = ClaudePrompt.TaskShortNames[k], tooltip = ClaudePrompt.TaskNames[k] + "\n" + ClaudePrompt.TaskHelp[k] };
                    b.AddToClassList("cd-assist-task");
                    taskButtons[k] = b;
                    g.Add(b);
                }
            }
            taskHelp = new Label();
            taskHelp.AddToClassList("cd-assist-help");
            ai.Add(taskHelp);
            scopeRow = Row(ai);
            scopeInfo = Info();
            scopeRow.Add(scopeInfo);
            aiRowsBox = new NumberBox(Loc.T("長さ（行）", "Rows"), 1, Pattern.MaxRows, 1, "0", v => A.SetRows((int)v), Loc.T("選択がないときに書く長さ（カーソル行から）", "Length to write from the cursor row when nothing is selected"));
            scopeRow.Add(aiRowsBox);

            var promptHead = Row(ai);
            promptHead.Add(Step(Loc.T("② どんな感じに？", "② How should it sound?")));
            templateChip = new MenuChip(a => ctx.ShowChoiceMenu(a, ClaudePrompt.DraftPresets.Select(p => p.name).ToArray(), -1, i => { C.UseDraftPreset(i); aiPrompt.SetValueWithoutNotify(ctx.State.aiPrompt); Refresh(); }),
                Loc.T("曲の下書きのひな形（ボス戦・フィールドなど）。選ぶと依頼欄に入る。書き足してから頼んでよい", "Song draft templates (boss battle, overworld, ...). Picking one fills the request box; edit it before sending if you like")) { Text = Loc.T("ひな形から選ぶ", "Pick a template") };
            promptHead.Add(templateChip);
            aiPrompt = new TextField { multiline = true, tooltip = Loc.T("頼みたいことを自由に書く。空欄でも頼めます", "Describe what you want in your own words. It can be left empty") };
            aiPrompt.AddToClassList("cd-assist-prompt");
            aiPrompt.textEdition.hidePlaceholderOnFocus = true;
            aiPrompt.RegisterValueChangedCallback(e => C.SetPrompt(e.newValue));
            ai.Add(aiPrompt);

            ai.Add(Step(Loc.T("③ 頼む", "③ Send")));
            aiSend = new Button(() => { C.Request(); ctx.FocusMain(); }) { tooltip = Loc.T("曲の内容と頼みごとを送り、3 案を書き込みます（Ctrl+Z で戻せます）", "Send the song and your request, then write 3 options in (Ctrl+Z undoes)") };
            aiSend.AddToClassList("cd-assist-send");
            aiCancel = new Button(C.Cancel) { text = Loc.T("中止", "Cancel"), tooltip = Loc.T("Claude への依頼を取り消す", "Cancel the request to Claude") };
            compareChip = new ToggleChip(Loc.T("知識あり／なしで比べる", "Compare knowledge"), C.SetCompare,
                Loc.T("オン：同じ依頼を「共通の音楽知識あり」と「なし」の 2 通りで同時に送り、A 組・B 組を目隠しで聴き比べて投票する（API 代は約 2 倍）。曲の下書き・講評は比べない",
                    "On: send the same request with and without the shared music knowledge, then compare groups A and B blind and vote (about twice the API cost). Drafts and critiques are not compared"));
            var sendRow = Row(ai);
            sendRow.Add(aiSend);
            sendRow.Add(aiCancel);
            sendRow.Add(compareChip);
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

            // 結果：候補の切り替え（元 / 案1..）と試聴・手直し
            candBox = new VisualElement();
            ai.Add(candBox);
            candBox.Add(Step(Loc.T("結果：聴き比べて選ぶ", "Result: compare and pick")));
            candRow = Row(candBox);
            for (int i = 0; i < candButtons.Length; i++)
            {
                int k = i - 1;
                var b = new Button(() => { C.Choose(k); ctx.FocusMain(); })
                {
                    text = k < 0 ? Loc.T("元に戻す", "Original") : Loc.T($"案{k + 1}", $"#{k + 1}"),
                    tooltip = k < 0 ? Loc.T("依頼前の内容に戻す", "Back to before the request") : Loc.T($"候補 {k + 1} を書き込む（切り替えるたびに Ctrl+Z で戻せます）", $"Write option {k + 1} (each switch can be undone with Ctrl+Z)"),
                };
                b.AddToClassList("cd-assist-cand");
                candButtons[i] = b;
                candRow.Add(b);
            }
            // 案ごとの数値と自動チェックの結果
            candTable = new VisualElement();
            candTable.AddToClassList("cd-assist-table");
            candBox.Add(candTable);
            checkInfo = Info();
            candBox.Add(checkInfo);
            // ブラインド比較の投票
            compareBox = new VisualElement();
            compareBox.AddToClassList("cd-assist-compare");
            candBox.Add(compareBox);
            compareInfo = Info();
            compareBox.Add(compareInfo);
            voteRow = Row(compareBox);
            string[] voteText = { Loc.T("A 組が良い", "A is better"), Loc.T("B 組が良い", "B is better"), Loc.T("同じくらい", "About the same") };
            for (int v = 0; v < voteText.Length; v++)
            {
                int k = v;
                var b = new Button(() => { C.Vote(k); Refresh(); }) { text = voteText[v], tooltip = Loc.T("投票すると、どちらが知識ありだったかと使ったトークンを明かします", "Voting reveals which group had the knowledge and the tokens each used") };
                b.AddToClassList("cd-assist-vote");
                voteRow.Add(b);
            }
            tallyRow = Row(compareBox);
            tallyInfo = Info();
            tallyRow.Add(tallyInfo);
            var resetTally = new Button(() => { C.ResetTally(); Refresh(); }) { text = Loc.T("通算を消す", "Reset"), tooltip = Loc.T("この PC に残した勝敗の通算を消す", "Clear the win/loss totals stored on this PC") };
            tallyRow.Add(resetTally);
            var candRow2 = Row(candBox);
            candRow2.Add(new Button(() => { ctx.Transport.PlayPatternFrom(C.AuditionRow); ctx.FocusMain(); }) { text = Loc.T("▶ 試聴", "▶ Preview"), tooltip = Loc.T("提案した範囲の頭からパターンを鳴らす", "Play the pattern from the start of the suggested range") });
            refineButton = new Button(() => { C.Refine(); ctx.FocusMain(); })
            {
                text = Loc.T("この案を直す", "Refine This"),
                tooltip = Loc.T("いま書き込まれている案を、依頼欄の言葉（例：後半をもっと跳ねて / 最後は主音で終わって）で直した 3 案をもらう。「元に戻す」は最初の依頼の前に戻る", "Get 3 revisions of the current option, following the request box (e.g. more bounce in the second half / end on the tonic). Original returns to before the first request"),
            };
            candRow2.Add(refineButton);
            var candHint = Info(Loc.T("案を押すと書き込まれます。直したいことを ② に書いて「この案を直す」も使えますわ。", "Pressing an option writes it in. Write what to change in ② and press Refine This to tweak it."));
            candBox.Add(candHint);

            // 講評と次の一手
            critiqueBox = new VisualElement();
            ai.Add(critiqueBox);
            critiqueText = Info();
            critiqueBox.Add(critiqueText);
            nextRow = Row(critiqueBox);

            // 細かい設定はたたんでおく
            var more = new Foldout { text = Loc.T("詳しい設定（書き換えない場所・モデル・接続）", "More settings (locks, model, connection)"), value = false };
            more.AddToClassList("cd-assist-more");
            ai.Add(more);
            var lockRow = Row(more);
            var lockLabel = Info(Loc.T("書き換えないチャンネル", "Keep channels"));
            lockRow.Add(lockLabel);
            for (int ch = 0; ch < lockChips.Length; ch++)
            {
                int c = ch;
                lockChips[ch] = new ToggleChip(ctx.State.ChannelName(ch), on => C.SetChannelLock(c, on), Loc.T($"ch{ch} {ctx.State.ChannelName(ch)} を Claude に書き換えさせない（下書きでも飛ばす）", $"Keep Claude from rewriting ch{ch} {ctx.State.ChannelName(ch)} (skipped in drafts too)"));
                lockRow.Add(lockChips[ch]);
            }
            var barRow = Row(more);
            var barLabel = Info(Loc.T("書き換えない小節", "Keep bars"));
            barRow.Add(barLabel);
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

            // ---- スケール補正（キーは Inspector タブの Song で選ぶ）
            var key = Section("Scale");
            scaleInfo = Info();
            key.Add(scaleInfo);
            key.Add(ComposerContext.ButtonRow(
                new Button(() => { A.ConformToScale(false); ctx.FocusMain(); }) { text = "Conform", tooltip = Loc.T("ピアノロールの選択（なければカーソルのチャンネル）のスケール外の音を最寄りの音へ", "Move out-of-scale notes in the piano roll selection (or the cursor channel) to the nearest scale note") },
                new Button(() => { A.ConformToScale(true); ctx.FocusMain(); }) { text = "Whole Pattern", tooltip = Loc.T("パターンの全チャンネル（ノイズ以外）をスケールに合わせる", "Fit every channel of the pattern (except noise) to the scale") }));

            // ---- コード・伴奏
            var acc = Section(Loc.T("Chords → 伴奏", "Chords → Backing"));
            chordField = new TextField { isDelayed = true, tooltip = Loc.T("コード進行（パターンに均等割り付け）。例: C G Am F / I V vi IV / Dm7 G7 Cmaj7 %  （% = 直前の繰り返し）", "Chord progression (spread evenly over the pattern). e.g. C G Am F / I V vi IV / Dm7 G7 Cmaj7 %  (% = repeat previous)") };
            chordField.AddToClassList("cd-assist-chords");
            chordField.RegisterValueChangedCallback(e => A.SetChords(e.newValue));
            acc.Add(chordField);
            var partRow = Row(acc);
            bassChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Accompaniment.BassNames, (int)ctx.State.assistBass, i => A.SetBassStyle((BassStyle)i)), Loc.T("ベース（役割がベースのチャンネル）", "Bass (the channel with the bass role)"));
            chordChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Accompaniment.ChordNames, (int)ctx.State.assistChord, i => A.SetChordStyle((ChordStyle)i)), Loc.T("和音（役割が伴奏、無ければサブのチャンネル）", "Chords (the backing channel, or the sub channel)"));
            drumChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Accompaniment.DrumNames, (int)ctx.State.assistDrums, i => A.SetDrumStyle((DrumStyle)i)), Loc.T("ドラム（役割がリズムのノイズチャンネル）", "Drums (the noise channel with the rhythm role)"));
            fillChip = new ToggleChip("Fill", A.SetFill, Loc.T("最後の 1 拍をスネアのフィルに", "Turn the last beat into a snare fill"));
            partRow.Add(bassChip);
            partRow.Add(chordChip);
            partRow.Add(drumChip);
            partRow.Add(fillChip);
            acc.Add(ComposerContext.ButtonRow(
                new Button(() => { A.GenerateAccompaniment(); ctx.FocusMain(); }) { text = Loc.T("伴奏を生成", "Generate Backing"), tooltip = Loc.T("伴奏・ベース・リズムの役割のチャンネルを作り直す（「なし」のパートはそのまま。Ctrl+Z で戻せます）", "Rewrite the backing, bass and rhythm channels (parts set to None are kept; Ctrl+Z undoes)") }));
            chordInfo = Info();
            acc.Add(chordInfo);

            // ---- メロディ
            var mel = Section("Melody");
            var melRow = Row(mel);
            rowsBox = new NumberBox("Rows", 1, Pattern.MaxRows, 1, "0", v => A.SetRows((int)v), Loc.T("提案する長さ（行）", "Length to suggest (rows)"));
            tempBox = new NumberBox(Loc.T("ばらつき", "Variety"), 0.2f, 2f, 0.1f, "0.0", A.SetTemperature, Loc.T("小さいほど曲の傾向どおり、大きいほど冒険", "Low follows the song closely, high takes more risks"));
            melRow.Add(rowsBox);
            melRow.Add(tempBox);
            rerollButton = new Button(() => { A.ContinueMelody(true); ctx.FocusMain(); }) { text = Loc.T("別案", "Reroll"), tooltip = Loc.T("直前の提案を作り直す", "Redo the last suggestion") };
            mel.Add(ComposerContext.ButtonRow(
                new Button(() => { A.ContinueMelody(false); ctx.FocusMain(); }) { text = Loc.T("続きを提案", "Continue"), tooltip = Loc.T("カーソルのチャンネルで、選択の直後（なければカーソル行）からメロディを提案。曲中のフレーズから学習します", "Suggest a melody on the cursor channel, after the selection (or from the cursor row). Learns from phrases in the song") },
                rerollButton));
            var hint = Info(Loc.T("曲の中のフレーズから音の動きとリズムを学びます。キーとコードを入れると、より音楽的になりますわ。", "Learns note movement and rhythm from phrases in the song. Setting a key and chords makes it more musical."));
            mel.Add(hint);

        }

        ClaudeAssist C => A.Claude;

        VisualElement Section(string title)
        {
            var sec = new VisualElement();
            sec.AddToClassList("cd-assist-sec");
            sec.Add(ComposerContext.Title(title));
            Add(sec);
            return sec;
        }

        static Label Step(string text) => ComposerContext.StyledLabel(text, "cd-assist-step");
        static Label Info(string text = "") => ComposerContext.StyledLabel(text, "cd-assist-info");

        /// <summary>依頼がどこを書き換えるかを一行で示す。音符を書く依頼は範囲（選択 / カーソルから Rows 行）まで。</summary>
        void RefreshScope(ComposerState st)
        {
            var t = st.aiTarget;
            bool notes = ClaudePrompt.IsNoteTarget(t);
            bool selected = false;
            string ch = st.cursorCh >= 0 && st.cursorCh < ctx.State.Channels ? ctx.State.ChannelName(st.cursorCh) : "";
            if (notes && st.CurrentPattern != null)
            {
                C.NoteScope(out int from, out int to, out selected);
                string pat = st.CurrentPattern.name;
                scopeInfo.text = Loc.T($"書く場所：パターン「{pat}」の {ch}・行 {from}〜{Math.Max(from, to - 1)}", $"Writes to: pattern \"{pat}\", {ch}, rows {from}-{Math.Max(from, to - 1)}")
                    + (selected ? Loc.T("（ピアノロールの選択範囲）", " (piano roll selection)") : Loc.T("（カーソル行から）", " (from the cursor row)"));
            }
            else if (t == AiTarget.Instrument)
                scopeInfo.text = Loc.T($"対象：{ch} で使う楽器", $"Target: the instrument used on {ch}");
            else
                scopeInfo.text = Loc.T("対象：曲全体", "Target: the whole song");
            aiRowsBox.style.display = notes && !selected ? DisplayStyle.Flex : DisplayStyle.None;
            aiRowsBox.SetValueWithoutNotify(st.assistRows);
        }

        static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("cd-assist-row");
            parent.Add(row);
            return row;
        }

        /// <summary>講評を表示し、次の一手をボタンにする（講評が変わったときだけ作り直す）。</summary>
        void RefreshCritique()
        {
            var cr = C.Critique;
            critiqueBox.style.display = cr != null ? DisplayStyle.Flex : DisplayStyle.None;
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
            for (int k = 0; k < C.CandidateCount; k++) sb.Append('|').Append(C.CandidateLabel(k)).Append(C.CandidateStats(k));
            string key = sb.ToString();
            bool any = Enumerable.Range(0, C.CandidateCount).Any(k => C.CandidateStats(k).Length > 0);
            candTable.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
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

        public void Refresh()
        {
            var st = ctx.State;
            bool has = st.song != null && st.CurrentPattern != null;
            SetEnabled(has);
            if (has) commentBox.Refresh();
            var key = A.Key;
            scaleInfo.text = key.IsChromatic
                ? Loc.T("キー未指定（Chromatic）。Inspector タブの Song でキーを選ぶとスケール外の音を直せます", "No key (Chromatic). Pick a key under Song in the Inspector tab to fix out-of-scale notes")
                : Loc.T($"キー: {Scale.RootNames[key.root]} {Scale.ModeNames[(int)key.mode]}（Inspector タブの Song で変更）", $"Key: {Scale.RootNames[key.root]} {Scale.ModeNames[(int)key.mode]} (change under Song in the Inspector tab)");
            bassChip.Text = "Bass: " + Accompaniment.BassNames[(int)st.assistBass];
            chordChip.Text = "Chord: " + Accompaniment.ChordNames[(int)st.assistChord];
            drumChip.Text = "Drums: " + Accompaniment.DrumNames[(int)st.assistDrums];
            fillChip.Value = st.assistFill;
            rowsBox.SetValueWithoutNotify(st.assistRows);
            tempBox.SetValueWithoutNotify(st.assistTemperature);
            rerollButton.SetEnabled(A.CanReroll);
            int task = ClaudePrompt.TaskIndex(st.aiTarget, st.cursorCh);
            for (int i = 0; i < taskButtons.Length; i++)
            {
                taskButtons[i].EnableInClassList("on", i == task);
                taskButtons[i].SetEnabled(!C.Busy);
            }
            taskHelp.text = task >= 0 ? ClaudePrompt.TaskHelp[task] : "";
            RefreshScope(st);
            templateChip.style.display = st.aiTarget == AiTarget.Draft ? DisplayStyle.Flex : DisplayStyle.None;
            string ph = task >= 0 ? ClaudePrompt.TaskExamples[task] : "";
            if (ph != shownPlaceholder) { shownPlaceholder = ph; aiPrompt.textEdition.placeholder = ph; }
            aiSend.text = C.Busy ? Loc.T("Claude が考え中…", "Claude is thinking…") : Loc.T("Claude に頼む：", "Ask Claude: ") + ClaudePrompt.TaskLabel(st.aiTarget, st.song, st.cursorCh);
            aiModelChip.Text = ClaudePrompt.ModelNames[System.Math.Max(0, System.Math.Min(ClaudePrompt.ModelNames.Length - 1, st.aiModel))];
            aiPrompt.SyncValue(st.aiPrompt);
            aiSend.SetEnabled(!C.Busy);
            aiCancel.SetEnabled(C.Busy || C.Drafting);
            refineButton.SetEnabled(C.CanRefine);
            for (int ch = 0; ch < lockChips.Length; ch++) lockChips[ch].Value = C.IsChannelLocked(ch);
            lockBars.SyncValue(st.aiLockBars);
            bool draftUi = C.Drafting || st.aiTarget == AiTarget.Draft;
            draftRow.style.display = draftUi ? DisplayStyle.Flex : DisplayStyle.None;
            draftNextButton.SetEnabled(C.Drafting && !C.Busy);
            draftAutoChip.Value = st.aiDraftAuto;
            draftFinishChip.Value = st.aiDraftFinish;
            draftInfo.text = C.DraftProgress;
            draftInfo.style.display = C.Drafting ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshCritique();
            aiStatus.text = C.Status;
            candBox.style.display = C.CandidateCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < candButtons.Length; i++)
            {
                int k = i - 1;
                candButtons[i].SetEnabled(!C.Busy && k < C.CandidateCount);
                candButtons[i].EnableInClassList("on", k == C.Chosen);
                candButtons[i].style.display = k < Math.Max(ClaudePrompt.CandidateCount, C.CandidateCount) ? DisplayStyle.Flex : DisplayStyle.None;
                if (k >= 0)
                {
                    candButtons[i].text = C.CandidateLabel(k);
                    candButtons[i].tooltip = C.CandidateComment(k);
                }
            }
            RefreshTable();
            checkInfo.text = C.CheckSummary ?? "";
            checkInfo.style.display = C.CheckSummary != null ? DisplayStyle.Flex : DisplayStyle.None;
            var cmp = C.Comparison;
            compareBox.style.display = cmp != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (cmp != null)
            {
                compareInfo.text = cmp.Voted
                    ? cmp.Reveal()
                    : Loc.T($"目隠しの聴き比べ：A 組 {cmp.counts[0]} 案・B 組 {cmp.counts[1]} 案。片方は共通の音楽知識あり、もう片方はなし。聴いてから選んでくださいまし（正体は投票で明かします）",
                        $"Blind comparison: group A has {cmp.counts[0]} options, group B {cmp.counts[1]}. One had the shared music knowledge, the other did not. Listen, then vote (voting reveals which)");
                voteRow.style.display = cmp.Voted ? DisplayStyle.None : DisplayStyle.Flex;
                voteRow.SetEnabled(!C.Busy);
                tallyInfo.text = C.TallyLine();
            }
            compareChip.Value = st.aiCompare;
            aiStatus.EnableInClassList("error", C.StatusIsError);
            aiBackendChip.Text = Loc.T("接続: ", "Connection: ") + ClaudeClient.BackendNames[(int)ClaudeClient.Backend];
            keyInfo.text = ClaudeClient.Describe();
            if (!has) return;

            chordField.SyncValue(A.ChordText);
            var chords = A.Chords(out string error);
            chordInfo.text = error ?? (chords.Count == 0
                ? Loc.T("例: C G Am F / I V vi IV（ローマ数字はキー基準）", "e.g. C G Am F / I V vi IV (Roman numerals follow the key)")
                : Loc.T($"{chords.Count} コード × {Math.Max(1, st.CurrentPattern.length / chords.Count)} 行: ", $"{chords.Count} chords × {Math.Max(1, st.CurrentPattern.length / chords.Count)} rows: ") + string.Join(" ", chords.ConvertAll(c => c.Name)));
            chordInfo.EnableInClassList("error", error != null);
        }
    }
}
