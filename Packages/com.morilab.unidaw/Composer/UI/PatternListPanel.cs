using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 左パネル：パターン一覧（番号・名前・行数・曲中で使われている回数）。
    /// クリックで編集対象にし、ダブルクリックで曲中のその位置から再生、上のアレンジ帯へドラッグするとその位置に並べる。並び自体の編集はアレンジ帯で行う。
    /// 右クリックで名前・行数の変更、複製、削除（曲中のエントリも外す）、使っていないパターンの一括削除、並べ替え、使われている場所へ移動。
    /// 一覧の中へドラッグすると並べ替え。クリックすると一覧がキーを受ける（↑↓ 選択・Alt+↑↓ 並べ替え・Delete 削除・F2 名前・Enter / Esc で編集へ戻る。ほかのキーはいつも通り）。
    /// ドラッグはポインタのキャプチャで行い、ウィンドウの MIDI / Song ファイルのドロップ（DragAndDrop）とは混ぜない。
    /// </summary>
    public sealed class PatternListPanel : VisualElement
    {
        const float DragThreshold = 4f;

        readonly ComposerContext ctx;
        readonly ArrangeView band;
        readonly VisualElement list;
        readonly List<VisualElement> items = new List<VisualElement>();
        string builtKey;
        int selected = -1;

        int dragPattern = -1;
        Vector2 dragStart;
        bool dragging;
        VisualElement dropMark;
        int dropTo = -1;

        ComposerSession S => ctx.Session;

        public PatternListPanel(ComposerContext ctx, ArrangeView band)
        {
            this.ctx = ctx;
            this.band = band;
            AddToClassList("cd-left");
            focusable = true;
            tabIndex = -1;
            var title = ComposerContext.Title("Patterns");
            title.tooltip = Loc.T("クリックで編集、ダブルクリックで曲中のその位置から再生、上のアレンジ帯へドラッグで曲に並べる、一覧の中へドラッグで並べ替え、右クリックでメニュー\n選択後のキー：↑↓ 選択 / Alt+↑↓ 並べ替え / Delete 削除 / F2 名前 / Enter・Esc 編集へ", "Click to edit, double-click to play from its place in the song, drag onto the arrangement strip to add it, drag within the list to reorder, right-click for menu\nKeys after clicking: Up/Down select / Alt+Up/Down reorder / Delete delete / F2 rename / Enter, Esc back to editing");
            Add(title);
            var sv = new ScrollView();
            sv.style.flexGrow = 1;
            list = new VisualElement();
            sv.Add(list);
            Add(sv);
            Add(ComposerContext.ButtonRow(
                IconButton.Mini(Glyph.Plus, () => { S.NewPattern(); ctx.FocusMain(); }, Loc.T("新しいパターン：空のパターンを追加", "New pattern: add an empty pattern")),
                IconButton.Mini(Glyph.Duplicate, () => { S.ClonePattern(); ctx.FocusMain(); }, Loc.T("パターンを複製：編集中のパターンを複製", "Clone pattern: duplicate the pattern being edited")),
                new Button(ctx.Order.Insert) { text = "→ Song", tooltip = Loc.T("編集中のパターンを、アレンジ帯で選択中のエントリの後ろに並べる（Alt+Insert）", "Place the pattern being edited after the selected arrangement entry (Alt+Insert)") }));
        }

        public void Refresh()
        {
            var song = ctx.State.song;
            if (song == null)
            {
                list.Clear();
                items.Clear();
                builtKey = null;
                return;
            }
            var uses = ComposerSession.PatternUses(song);

            var sb = new System.Text.StringBuilder();
            sb.Append(song.GetHashCode());
            for (int i = 0; i < song.patterns.Count; i++)
                sb.Append('|').Append(song.patterns[i].name).Append(',').Append(song.patterns[i].length).Append(',').Append(uses[i]);
            string key = sb.ToString();
            if (key != builtKey)
            {
                builtKey = key;
                selected = -1;
                list.Clear();
                items.Clear();
                for (int i = 0; i < song.patterns.Count; i++)
                {
                    var v = BuildItem(song.patterns[i], i, uses[i]);
                    list.Add(v);
                    items.Add(v);
                }
            }
            int sel = ctx.State.patternIndex;
            if (sel == selected) return;
            if (selected >= 0 && selected < items.Count) items[selected].RemoveFromClassList("selected");
            if (sel >= 0 && sel < items.Count) items[sel].AddToClassList("selected");
            selected = sel;
        }

        VisualElement BuildItem(Pattern p, int index, int uses)
        {
            var v = new VisualElement();
            v.AddToClassList("cd-patitem");
            var name = new Label($"{index:X2}  {p.name}") { pickingMode = PickingMode.Ignore };
            name.AddToClassList("cd-patitem-name");
            v.Add(name);
            var meta = new Label(uses == 0 ? $"{p.length}" : $"{p.length} ×{uses}") { pickingMode = PickingMode.Ignore };
            meta.AddToClassList("cd-patitem-meta");
            v.Add(meta);
            v.EnableInClassList("unused", uses == 0);
            v.tooltip = Loc.T($"パターン {index:X2} {p.name}：{p.length} 行、曲中で {uses} 回使用\nクリック：編集   ダブルクリック：そこから再生   アレンジ帯へドラッグ：並べる   右クリック：メニュー", $"Pattern {index:X2} {p.name}: {p.length} rows, used {uses} times\nClick: edit   Double-click: play from there   Drag to arrangement: place   Right-click: menu");
            v.RegisterCallback<PointerDownEvent>(e => OnDown(e, v, index));
            v.RegisterCallback<PointerMoveEvent>(e => OnMove(e, v));
            v.RegisterCallback<PointerUpEvent>(e => OnUp(e, v, index));
            v.RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag(v));
            return v;
        }

        void OnDown(PointerDownEvent e, VisualElement v, int index)
        {
            if (e.button == 1)
            {
                S.SelectPattern(index);
                ShowMenu(index);
                e.StopPropagation();
                return;
            }
            if (e.button != 0) return;
            if (e.clickCount == 2)
            {
                S.PlayFromPattern(index);
                ctx.FocusMain();
                e.StopPropagation();
                return;
            }
            dragPattern = index;
            dragStart = e.position;
            dragging = false;
            v.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnMove(PointerMoveEvent e, VisualElement v)
        {
            if (dragPattern < 0 || !v.HasPointerCapture(e.pointerId)) return;
            if (!dragging && ((Vector2)e.position - dragStart).magnitude < DragThreshold) return;
            dragging = true;
            v.AddToClassList("drag");
            if (list.worldBound.Contains(e.position))
            {
                band.ShowPatternDrop(null);
                ShowListDrop(e.position.y);
            }
            else
            {
                ShowListDrop(float.NaN);
                band.ShowPatternDrop(e.position);
            }
        }

        /// <summary>一覧の中のドロップ位置（項目の間の線）を出し、移り先の番号を dropTo に。NaN で消す。</summary>
        void ShowListDrop(float y)
        {
            dropMark?.RemoveFromClassList("drop-above");
            dropMark?.RemoveFromClassList("drop-below");
            dropMark = null;
            dropTo = -1;
            if (float.IsNaN(y) || items.Count == 0) return;
            int slot = items.Count;
            for (int i = 0; i < items.Count; i++)
                if (y < items[i].worldBound.center.y) { slot = i; break; }
            dropMark = slot < items.Count ? items[slot] : items[items.Count - 1];
            dropMark.AddToClassList(slot < items.Count ? "drop-above" : "drop-below");
            dropTo = slot > dragPattern ? slot - 1 : slot;
        }

        void OnUp(PointerUpEvent e, VisualElement v, int index)
        {
            if (dragPattern < 0) return;
            bool moved = dragging;
            int pattern = dragPattern, to = dropTo;
            if (v.HasPointerCapture(e.pointerId)) v.ReleasePointer(e.pointerId);
            EndDrag(v);
            if (moved && list.worldBound.Contains(e.position)) S.MovePattern(pattern, to);
            else if (moved) band.DropPattern(e.position, pattern);
            else
            {
                S.SelectPattern(index);
                Focus();
            }
            e.StopPropagation();
        }

        void EndDrag(VisualElement v)
        {
            dragPattern = -1;
            dragging = false;
            v.RemoveFromClassList("drag");
            band.ShowPatternDrop(null);
            ShowListDrop(float.NaN);
        }

        /// <summary>一覧にフォーカスがあるときのキー。処理したら true（ほかはいつものキー操作へ）。</summary>
        public bool HandleKey(KeyCode k, bool ctrl, bool shift, bool alt)
        {
            var song = ctx.State.song;
            if (song == null || ctrl || shift) return false;
            int i = ctx.State.patternIndex;
            switch (k)
            {
                case KeyCode.UpArrow:
                case KeyCode.DownArrow:
                    int d = k == KeyCode.UpArrow ? -1 : 1;
                    if (alt) S.MovePattern(i, i + d);
                    else S.SelectPattern(i + d);
                    return true;
                case KeyCode.Delete:
                    if (alt) return false;
                    if (S.DeletePattern(i)) S.Notify(Loc.T("パターンを消しました（Ctrl+Z で戻せます）", "Deleted the pattern (Ctrl+Z undoes)"));
                    return true;
                case KeyCode.F2:
                    if (alt) return false;
                    Rename(i);
                    return true;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                case KeyCode.Escape:
                    if (alt) return false;
                    ctx.FocusMain();
                    return true;
            }
            return false;
        }

        void Rename(int index)
        {
            var p = ctx.State.song?.GetPattern(index);
            if (p == null) return;
            ctx.ShowPrompt(Loc.T("パターンの名前", "Pattern Name"), Loc.T($"パターン {index:X2} の新しい名前", $"New name for pattern {index:X2}"), p.name,
                name => S.RenamePattern(index, name));
        }

        void ShowMenu(int index)
        {
            var song = ctx.State.song;
            var m = ctx.NewMenu();
            m.AddItem(Loc.T("アレンジの選択中エントリの後ろに並べる", "Place after the selected arrangement entry"), false, ctx.Order.Insert);
            m.AddItem(Loc.T("曲の最後に並べる", "Place at the end of the song"), false, () => ctx.Order.InsertPattern(song.order.Count, index));
            m.AddSeparator("");
            var p = song.patterns[index];
            m.AddItem(Loc.T("名前を変える…（F2）", "Rename… (F2)"), false, () => Rename(index));
            foreach (int rows in Lengths(song))
            {
                int r = rows;
                m.AddItem(Loc.T($"行数/{r} 行（{r / (double)song.BarRows:0.#} 小節）", $"Length/{r} rows ({r / (double)song.BarRows:0.#} bars)"), p.length == r, () => S.ResizePattern(index, r));
            }
            m.AddItem(Loc.T("行数/ほかの行数…", "Length/Other…"), false, () =>
                ctx.ShowPrompt(Loc.T("パターンの行数", "Pattern Length"), Loc.T($"1〜{Pattern.MaxRows}", $"1-{Pattern.MaxRows}"), p.length.ToString(), text =>
                {
                    if (int.TryParse(text, out int r)) S.ResizePattern(index, r);
                }));
            m.AddItem(Loc.T("複製", "Duplicate"), false, S.ClonePattern);
            m.AddItem(Loc.T("新規パターン", "New pattern"), false, S.NewPattern);
            m.Item(Loc.T("上へ移動（Alt+↑）", "Move up (Alt+Up)"), index > 0, () => S.MovePattern(index, index - 1));
            m.Item(Loc.T("下へ移動（Alt+↓）", "Move down (Alt+Down)"), index < song.patterns.Count - 1, () => S.MovePattern(index, index + 1));
            m.AddSeparator("");
            int songRow = 0;
            for (int o = 0; o < song.order.Count; o++)
            {
                int bar = songRow / song.BarRows + 1;
                songRow += song.GetPattern(song.order[o])?.length ?? 0;
                if (song.order[o] != index) continue;
                int entry = o;
                m.AddItem(Loc.T($"使われている場所へ/エントリ {o + 1}（{bar} 小節目〜）", $"Go to where it is used/Entry {o + 1} (bar {bar}~)"),
                    ctx.State.orderIndex == o, () => { S.SelectOrder(entry); ctx.FocusMain(); });
            }
            if (!song.order.Contains(index)) m.AddDisabledItem(Loc.T("使われている場所へ（曲に並んでいません）", "Go to where it is used (not in the song)"));
            m.AddSeparator("");
            int uses = ComposerSession.PatternUses(song)[index];
            if (song.patterns.Count > 1)
                m.AddItem(uses > 0 ? Loc.T($"削除（曲中の {uses} か所も外す）", $"Delete (also removes its {uses} place(s) in the song)") : Loc.T("削除", "Delete"), false, () => S.DeletePattern(index));
            else m.AddDisabledItem(Loc.T("削除（最後の 1 つは消せません）", "Delete (the last one cannot be deleted)"));
            if (ComposerSession.PatternUses(song).Any(u => u == 0))
                m.AddItem(Loc.T("使っていないパターンをすべて削除", "Delete all unused patterns"), false, () =>
                {
                    int n = S.DeleteUnusedPatterns();
                    if (n > 0) S.Notify(Loc.T($"使っていないパターンを {n} 個消しました（Ctrl+Z で戻せます）", $"Deleted {n} unused pattern(s) (Ctrl+Z undoes)"));
                });
            m.ShowAsContext();
        }

        /// <summary>行数メニューの候補：1・2・4・8 小節と 16〜128 行（重複なし、最大行数まで）。</summary>
        static IEnumerable<int> Lengths(Song song) =>
            new[] { 1, 2, 4, 8, 16 }.Select(b => b * song.BarRows).Concat(new[] { 16, 32, 64, 128 })
                .Where(r => r <= Pattern.MaxRows).Distinct().OrderBy(r => r);
    }
}
