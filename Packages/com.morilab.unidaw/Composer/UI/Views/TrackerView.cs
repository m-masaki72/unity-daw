using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// トラッカー表示。行 × (Note Ins Vol FxT FxP FxT FxP Flag)。
    /// ポリメーターでトラック長を超えた行はループ内容を薄く表示（ゴースト）。
    /// </summary>
    public class TrackerView : VisualElement, IPatternView, ITooltipSource
    {
        public const int Cols = ComposerState.TrackerColumns; // カーソルが乗る列数
        static readonly string[] ColClass = { "cd-note", "cd-inst", "cd-vol", "cd-fxt", "cd-fxp", "cd-fxt", "cd-fxp" };

        class RowUI
        {
            public VisualElement root;
            // 行番号の左の AI 編集範囲の帯
            public VisualElement ai;
            public Label num;
            public VisualElement[] g = new VisualElement[Song.MaxChannels];
            public readonly Label[,] f = new Label[Song.MaxChannels, Cols + 1];
        }

        readonly ComposerContext ctx;
        readonly ScrollView scroll;
        readonly List<RowUI> rows = new List<RowUI>();
        readonly Button[] mute;
        readonly Button[] solo;
        readonly MenuChip[] role;
        int lastPlayRow = -1;
        int lastCursorRow = -1, lastReveal;
        readonly AiRangeDrag aiDrag;
        VisualElement aiCaptured;
        int aiPointer = -1, aiRow;

        public TrackerView(ComposerContext context)
        {
            ctx = context;
            // チャンネル数は作るときに決まる（構成を変えるとホストが画面ごと作り直す）
            mute = new Button[ctx.State.Channels];
            solo = new Button[mute.Length];
            role = new MenuChip[mute.Length];
            AddToClassList("cd-tracker");
            style.flexGrow = 1;
            aiDrag = new AiRangeDrag(ctx);

            var head = new VisualElement();
            head.AddToClassList("cd-trow");
            head.AddToClassList("cd-thead");
            var aiPad = new VisualElement();
            aiPad.AddToClassList("cd-tai");
            head.Add(aiPad);
            var rn = new Label("Row");
            rn.AddToClassList("cd-cell");
            rn.AddToClassList("cd-num");
            head.Add(rn);
            for (int c = 0; c < mute.Length; c++)
            {
                int ch = c;
                var box = new VisualElement();
                box.AddToClassList("cd-chhead-t");
                box.AddToClassList("ch" + c);
                var name = new Label(ctx.State.ChannelName(c)) { tooltip = Loc.T("列：ノート / 楽器 / 音量 / エフェクト 1 / エフェクト 2", "Columns: note / instrument / volume / effect 1 / effect 2") };
                name.AddToClassList("cd-chname");
                box.Add(name);
                role[c] = ctx.RoleChip(() => ch);
                box.Add(role[c]);
                mute[c] = new Button(() => ctx.Mixer.ToggleMute(ch)) { text = "M", tooltip = Loc.T("ミュート", "Mute") };
                solo[c] = new Button(() => ctx.Mixer.ToggleSolo(ch)) { text = "S", tooltip = Loc.T("ソロ", "Solo") };
                mute[c].AddToClassList("cd-ms");
                solo[c].AddToClassList("cd-ms");
                box.Add(mute[c]);
                box.Add(solo[c]);
                head.Add(box);
            }
            Add(head);

            scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("cd-tscroll");
            scroll.style.flexGrow = 1;
            Add(scroll);
        }

        void EnsureRows(int count)
        {
            while (rows.Count < count)
            {
                int r = rows.Count;
                var ui = new RowUI { root = new VisualElement() };
                ui.root.AddToClassList("cd-trow");
                ui.num = new Label(r.ToString("X2"));
                ui.num.AddToClassList("cd-cell");
                ui.num.AddToClassList("cd-num");
                ui.num.tooltip = Loc.T("クリックで再生開始位置にする（Shift+Space でカーソル行から再生）。右クリックで小節メニュー（固定・コメント・Claude に頼む）", "Click to set the play start (Shift+Space plays from the cursor row). Right-click for the bar menu (lock, comment, ask Claude)");
                int startAt = r;
                ui.num.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button == 1) { ShowBarMenu(startAt, ctx.State.cursorCh, ui.num, e.localPosition); e.StopPropagation(); return; }
                    if (e.button != 0) return;
                    ctx.Session.SetStartRow(startAt);
                    ctx.FocusMain();
                    e.StopPropagation();
                });
                ui.ai = new VisualElement { tooltip = AiRangeDrag.Tooltip };
                ui.ai.AddToClassList("cd-tai");
                var aiEl = ui.ai;
                aiEl.RegisterCallback<PointerDownEvent>(e => OnAiDown(e, aiEl, startAt));
                aiEl.RegisterCallback<PointerMoveEvent>(e => OnAiMove(e));
                aiEl.RegisterCallback<PointerUpEvent>(e => OnAiUp(e));
                aiEl.RegisterCallback<PointerCaptureOutEvent>(_ => { aiPointer = -1; aiDrag.Cancel(); });
                ui.root.Add(ui.ai);
                ui.root.Add(ui.num);
                for (int c = 0; c < mute.Length; c++)
                {
                    var group = new VisualElement();
                    group.AddToClassList("cd-tgroup");
                    for (int k = 0; k <= Cols; k++)
                    {
                        var l = new Label { userData = new Vector3Int(r, c, k) };
                        l.AddToClassList("cd-cell");
                        l.AddToClassList(k < Cols ? ColClass[k] : "cd-flag");
                        int ch = c, col = k < Cols ? k : 0, row = r;
                        l.RegisterCallback<PointerDownEvent>(e =>
                        {
                            bool inSel = ctx.State.InSelection(row, ch);
                            if (e.button != 1 || !inSel) ctx.Session.SetCursor(row, ch, col, e.button == 0 && e.shiftKey);
                            if (e.button == 1) ShowCellMenu(row, ch, l, e.localPosition);
                            ctx.FocusMain();
                            e.StopPropagation();
                        });
                        // 押したままなぞると範囲選択
                        l.RegisterCallback<PointerEnterEvent>(e =>
                        {
                            if ((e.pressedButtons & 1) != 0) ctx.Session.SetCursor(row, ch, ctx.State.cursorCol, true);
                        });
                        ui.f[c, k] = l;
                        group.Add(l);
                    }
                    ui.g[c] = group;
                    ui.root.Add(group);
                }
                rows.Add(ui);
                scroll.Add(ui.root);
            }
        }

        public void Refresh()
        {
            var song = ctx.State.song;
            var p = ctx.State.CurrentPattern;
            int n = p != null ? p.length : 0;
            EnsureRows(n);
            int rpb = song != null ? song.BeatRows : 4;
            int rpBar = rpb * 4;
            var claude = ctx.Assist.Claude;
            claude.ShownScope(out var scope);
            var aiRows = claude.DiffRows();
            int aiFrom = -1, aiTo = -1;
            bool aiHere = false;
            if (song != null && claude.RangeBars(out int aiP, out int aiCh, out int aiF, out int aiT) && aiP == ctx.State.patternIndex)
            {
                aiFrom = aiF * rpBar;
                aiTo = aiT * rpBar;
                aiHere = aiCh == ctx.State.cursorCh;
            }
            for (int r = 0; r < rows.Count; r++)
            {
                var ui = rows[r];
                bool vis = r < n;
                ui.root.style.display = vis ? DisplayStyle.Flex : DisplayStyle.None;
                if (!vis) continue;
                ui.root.EnableInClassList("beat", r % rpb == 0);
                ui.root.EnableInClassList("bar", r % (rpb * 4) == 0);
                ui.root.EnableInClassList("cursor-row", r == ctx.State.cursorRow);
                ui.num.EnableInClassList("start", r == ctx.State.ShownStartRow);
                bool inAi = r >= aiFrom && r < aiTo;
                ui.ai.EnableInClassList("on", inAi);
                ui.ai.EnableInClassList("other", inAi && !aiHere);
                ui.ai.EnableInClassList("first", inAi && r == aiFrom);
                ui.ai.EnableInClassList("last", inAi && (r == aiTo - 1 || r == n - 1));
                int bar = r / rpBar;
                bool locked = claude.IsBarLocked(bar);
                ui.num.EnableInClassList("locked", locked);
                ui.num.EnableInClassList("commented", r % rpBar == 0 && HasOpenComment(p, bar, -1));
                int focus = ctx.State.focusInstrument;
                for (int c = 0; c < mute.Length; c++)
                {
                    int tl = p.TrackLength(c);
                    bool ghost = r >= tl;
                    var cell = p.tracks[c].cells[ghost ? r % tl : r];
                    ui.g[c].EnableInClassList("locked", locked);
                    ui.g[c].EnableInClassList("sel", ctx.State.InSelection(r, c));
                    ui.g[c].EnableInClassList("commented", HasOpenComment(p, bar, c));
                    AiMarks.Apply(ui.g[c], scope, aiRows, r, c);
                    var kind = ctx.State.Kind(c);
                    Set(ui.f[c, 0], cell.HasNote || cell.IsOff ? NoteText.Format(cell.note, kind) : "---", !(cell.HasNote || cell.IsOff), ghost);
                    SetInstrument(ui.f[c, 1], song, p, c, ghost ? r % tl : r, cell, ghost);
                    // 楽器の帯で強調中なら、その楽器の音符の行だけ普通に、ほかは薄く
                    ui.g[c].EnableInClassList("inst-dim", focus >= 0 && !(cell.HasNote && InstrumentUse.OfNote(song, p.tracks[c], c, ghost ? r % tl : r) == focus));
                    Set(ui.f[c, 2], cell.volume >= 0 ? cell.volume.ToString("X") : ".", cell.volume < 0, ghost);
                    ui.f[c, 0].EnableInClassList("hw-warn", HardwareWarning.NoteRange(song, c, cell) != 0);
                    ui.f[c, 2].EnableInClassList("hw-warn", HardwareWarning.IgnoredVolume(song, c, cell));
                    SetFx(ui.f[c, 3], ui.f[c, 4], cell.fx1, ghost);
                    SetFx(ui.f[c, 5], ui.f[c, 6], cell.fx2, ghost);
                    string flag = cell.HasCondition ? "?" : (cell.probability < 100 ? "%" : "");
                    Set(ui.f[c, 7], flag, flag.Length == 0, ghost);
                    for (int k = 0; k < Cols; k++)
                        ui.f[c, k].EnableInClassList("cursor", r == ctx.State.cursorRow && c == ctx.State.cursorCh && k == ctx.State.cursorCol);
                }
            }
            for (int c = 0; c < mute.Length; c++)
            {
                mute[c].EnableInClassList("on", ctx.Mixer.IsMuted(c));
                solo[c].EnableInClassList("on", ctx.Mixer.IsSoloed(c));
                ctx.ShowRole(role[c], c);
            }
            // 行要素は使い回すので、前回のハイライトを外してから再設定する
            if (lastPlayRow >= 0 && lastPlayRow < rows.Count) rows[lastPlayRow].root.RemoveFromClassList("playing");
            lastPlayRow = -1;
            UpdatePlayhead(ctx.Transport.PlayheadRow);
            if (lastCursorRow != ctx.State.cursorRow || lastReveal != ctx.State.revealSerial)
            {
                lastCursorRow = ctx.State.cursorRow;
                lastReveal = ctx.State.revealSerial;
                ScrollToRow(ctx.State.cursorRow);
            }
        }

        // ---- AI 編集範囲の帯：押した行の要素で捕まえ、そこからの縦の距離で行を数える
        float AiBarAt(VisualElement el, int row, float y)
        {
            float h = Mathf.Max(1f, el.layout.height);
            return (row + y / h) / Mathf.Max(1, ctx.State.song?.BarRows ?? 16);
        }

        void OnAiDown(PointerDownEvent e, VisualElement el, int row)
        {
            int rpb = Mathf.Max(1, ctx.State.song?.BarRows ?? 16);
            if (!aiDrag.Down(e, ctx.State.patternIndex, -1, ctx.State.cursorCh, AiBarAt(el, row, e.localPosition.y), 1f / rpb)) return;
            aiCaptured = el;
            aiRow = row;
            aiPointer = e.pointerId;
            el.CapturePointer(aiPointer);
        }

        void OnAiMove(PointerMoveEvent e)
        {
            if (e.pointerId != aiPointer || !aiDrag.Active) return;
            aiDrag.Drag(AiBarAt(aiCaptured, aiRow, e.localPosition.y));
        }

        void OnAiUp(PointerUpEvent e)
        {
            if (e.pointerId != aiPointer) return;
            aiDrag.Up();
            if (aiCaptured.HasPointerCapture(aiPointer)) aiCaptured.ReleasePointer(aiPointer);
            aiPointer = -1;
        }

        /// <summary>
        /// 楽器欄：変化点は明るく「03」、「この音だけ」は「03!」、楽器の無いノートには効いている場所の楽器を薄く出す。
        /// </summary>
        static void SetInstrument(Label l, Song song, Pattern p, int ch, int idx, in Cell cell, bool ghost)
        {
            bool once = cell.instrument >= 0 && cell.instrumentOnce;
            int shown = cell.instrument >= 0 ? cell.instrument
                : cell.HasNote && !InstrumentPlace.Exempt(song.Kind(ch)) ? InstrumentPlace.PlaceAt(p.tracks[ch], idx) : -1;
            bool inherit = cell.instrument < 0 && shown >= 0;
            Set(l, shown >= 0 ? shown.ToString("X2") + (once ? "!" : "") : "..", shown < 0, ghost);
            l.EnableInClassList("inherit", inherit);
            l.EnableInClassList("once", once);
            l.EnableInClassList("redundant", InstrumentCommands.IsRedundant(p.tracks[ch], idx, song.Kind(ch)));
            l.style.color = shown >= 0 ? new StyleColor(InstrumentColors.Of(song, ch, shown)) : new StyleColor(StyleKeyword.Null);
            l.tooltip = shown >= 0 ? $"{shown:X2} {song.GetInstrument(shown)?.name}" : null;
        }

        static void Set(Label l, string text, bool empty, bool ghost)
        {
            if (l.text != text) l.text = text;
            l.EnableInClassList("empty", empty);
            l.EnableInClassList("ghost", ghost);
        }

        static void SetFx(Label t, Label p, Fx fx, bool ghost)
        {
            bool e = fx.IsEmpty;
            Set(t, e ? "." : FxText.TypeChar(fx.type).ToString(), e, ghost);
            Set(p, e ? ".." : fx.param.ToString("X2"), e, ghost);
        }

        public PatternViewKind Kind => PatternViewKind.Tracker;
        public VisualElement HeaderTools => null;

        public string TooltipAt(VisualElement picked, Vector2 worldPos)
        {
            var p = ctx.State.CurrentPattern;
            if (!(picked?.userData is Vector3Int v) || p == null || v.x >= p.length) return null;
            int tl = p.TrackLength(v.y);
            if (tl <= 0) return null;
            bool ghost = v.x >= tl;
            var cell = p.tracks[v.y].cells[v.x % tl];
            string text = CellDescription.Describe(ctx.State.song, v.y, cell);
            if (v.z == 3 || v.z == 5)
            {
                var fx = v.z == 3 ? cell.fx1 : cell.fx2;
                string help = FxText.Help(fx.type);
                text = text == null ? help : text + "\n\n" + help;
            }
            if (text != null && ghost) text += Loc.T($"\n（ポリメーター：行 {v.x % tl:X2} の繰り返し）", $"\n(polymeter: repeats row {v.x % tl:X2})");
            int bar = v.x / ctx.State.song.BarRows;
            var extra = new System.Text.StringBuilder();
            foreach (var c in CommentCommands.At(p, bar, v.y))
                extra.Append(c.resolved ? Loc.T("\n✓ コメント（済み）：", "\n✓ Comment (done): ") : Loc.T("\n💬 コメント：", "\n💬 Comment: ")).Append(c.text);
            if (!ghost && ctx.Assist.Claude.DiffBefore(v.y, v.x, out var before))
                extra.Append(Loc.T("\nClaude の変更前：", "\nBefore Claude's change: ")).Append(CellDescription.Describe(ctx.State.song, v.y, before.cell) ?? Loc.T("（空）", "(empty)"));
            if (ctx.Assist.Claude.IsBarLocked(bar)) extra.Append(Loc.T("\n🔒 固定した小節（Claude は書き換えません）", "\n🔒 Locked bar (Claude keeps it)"));
            if (extra.Length > 0) text = (text ?? "").TrimEnd() + extra.ToString();
            return string.IsNullOrEmpty(text) ? null : text.TrimStart('\n');
        }

        static bool HasOpenComment(Pattern p, int bar, int ch)
        {
            if (p?.comments == null) return false;
            foreach (var c in p.comments)
                if (c != null && !c.resolved && c.bar == bar && (ch < 0 || c.channel == ch)) return true;
            return false;
        }

        void ShowBarMenu(int row, int ch, VisualElement el, Vector2 local)
        {
            if (ctx.State.song == null) return;
            BarMenu.Show(ctx, row / ctx.State.song.BarRows, ch, new Rect(el.LocalToWorld(local), Vector2.zero));
        }

        /// <summary>セルの右クリック：音符があれば「この音から新しい楽器」（選択中なら選択の音符すべて）、続けて小節のメニュー。</summary>
        void ShowCellMenu(int row, int ch, VisualElement el, Vector2 local)
        {
            var song = ctx.State.song;
            var p = ctx.Session.CurrentPattern;
            if (song == null || p == null) return;
            var cells = new List<int>();
            bool inSel = ctx.State.InSelection(row, ch);
            for (int r = 0; r < p.length; r++)
            {
                if (inSel ? !ctx.State.InSelection(r, ch) : r != row) continue;
                int i = p.CellIndex(ch, r);
                if (i >= 0 && i < p.tracks[ch].cells.Length && p.tracks[ch].cells[i].HasNote && !cells.Contains(i)) cells.Add(i);
            }
            System.Action<DawMenu> head = null;
            if (cells.Count > 0 && !InstrumentPlace.Exempt(song.Kind(ch)))
                head = m => m.AddItem(Loc.T(cells.Count > 1 ? $"この音符（{cells.Count} 個）から新しい楽器を作る" : "この音から新しい楽器を作る",
                    cells.Count > 1 ? $"New instrument from these {cells.Count} notes" : "New instrument from this note"),
                    false, () => ctx.Session.NewInstrumentFromNotes(ch, cells));
            BarMenu.Show(ctx, row / song.BarRows, ch, new Rect(el.LocalToWorld(local), Vector2.zero), head);
        }

        public void UpdatePlayhead() => UpdatePlayhead(ctx.Transport.PlayheadRow);

        public void UpdatePlayhead(int playRow)
        {
            if (playRow == lastPlayRow) return;
            if (lastPlayRow >= 0 && lastPlayRow < rows.Count) rows[lastPlayRow].root.RemoveFromClassList("playing");
            lastPlayRow = playRow;
            if (playRow >= 0 && playRow < rows.Count)
            {
                rows[playRow].root.AddToClassList("playing");
                if (ctx.State.follow && ctx.Transport.IsPlaying) ScrollToRow(playRow);
            }
        }

        public void ScrollToRow(int row)
        {
            if (row < 0 || row >= rows.Count) return;
            var el = rows[row].root;
            schedule.Execute(() =>
            {
                if (float.IsNaN(el.layout.height) || el.layout.height <= 0) return;
                scroll.ScrollTo(el);
            });
        }
    }
}
