using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// ピアノロール表示（トラッカー／ステップと同じパターンデータの第3の見え方）。
    /// カーソルのあるチャンネルを 1 本ずつ表示し、Cubase / Studio One のキーエディタと同じ要領で編集する。
    /// 編集そのものは <see cref="RollEditor"/> が行い、ここはマウス操作の解釈を、描画は PianoRollView.Draw.cs が受け持つ。
    /// </summary>
    public partial class PianoRollView : VisualElement, IPatternView, ITooltipSource
    {
        const float BaseCellW = 18f, BaseRowH = 12f, KeysW = 34f;
        const float MinZoomX = 0.25f, MaxZoomX = 4f, MinZoomY = 0.5f, MaxZoomY = 3f;
        /// <summary>1 行の幅（横の倍率込み）。下のセルレーンも同じ幅で並べる。</summary>
        public static float CellWFor(ComposerState st) => BaseCellW * st.rollZoomX;
        float CellW => CellWFor(ctx.State);
        float RowH => BaseRowH * ctx.State.rollZoomY;
        const int DefaultLo = 36, DefaultHi = 84;
        /// <summary>ノート右端のこの幅（px）を掴むと長さ変更。</summary>
        const float EdgeGrab = 5f;
        static readonly string[] ToolNames = { "Select", "Draw", "Erase" };

        enum Drag { None, Move, Resize, Marquee, Erase }

        readonly ComposerContext ctx;
        readonly IconButton[] chButtons;
        readonly MenuChip roleChip;
        public static Glyph GlyphFor(ChannelKind k) => k switch
        {
            ChannelKind.Triangle => Glyph.TriangleWave,
            ChannelKind.Noise => Glyph.NoiseWave,
            ChannelKind.Saw => Glyph.SawWave,
            ChannelKind.Wave => Glyph.TableWave,
            ChannelKind.Dpcm => Glyph.SampleWave,
            _ => Glyph.PulseWave,
        };
        readonly SegmentedControl toolSeg;
        readonly Label info;
        readonly VisualElement keys;
        readonly VisualElement canvas;
        // 再生位置・カーソル列・範囲選択枠は重ね置きの要素にして、移動のたびにキャンバス全体を描き直さない
        readonly VisualElement playhead, cursorCol, marquee, startLine;
        readonly ScrollView scroll;
        // 上のルーラー（小節番号と再生開始位置。クリック／ドラッグで開始位置を置く）
        readonly VisualElement ruler;
        // ルーラー下端の AI 編集範囲の帯
        readonly AiRangeLane aiLane;
        int rulerPointer = -1;
        readonly CellLaneView lane;
        int lo = DefaultLo, hi = DefaultHi;
        (int lo, int hi, bool noise, string labels, float rowH) keysBuilt = (-1, -1, false, null, 0f);

        // ---- ドラッグ中の状態
        Drag drag;
        Vector2 dragFrom;
        int dragRow, dragPitch, dragDeltaRow, dragDeltaPitch, dragPointer, dragButton;
        bool dragCopy, dragAdditive;
        List<RollNote> preview;
        HashSet<int> previewSelection;

        internal static readonly Color[] ChColors =
        {
            new Color(0.35f, 0.75f, 1f), new Color(0.45f, 0.95f, 0.55f),
            new Color(1f, 0.7f, 0.3f), new Color(0.9f, 0.5f, 0.9f),
        };

        RollEditor Roll => ctx.Roll;

        public PatternViewKind Kind => PatternViewKind.PianoRoll;
        public VisualElement HeaderTools { get; }

        public PianoRollView(ComposerContext context)
        {
            ctx = context;
            chButtons = new IconButton[ctx.State.Channels];
            style.flexGrow = 1;

            // チャンネルとツールはエディタ見出しに並べる（HeaderTools）
            HeaderTools = new VisualElement();
            HeaderTools.AddToClassList("cd-roll-headtools");
            var chGroup = new VisualElement();
            chGroup.AddToClassList("cd-roll-chs");
            for (int c = 0; c < chButtons.Length; c++)
            {
                int ch = c;
                var b = new IconButton(GlyphFor(ctx.State.Kind(c)), ctx.State.ChannelName(c).ToUpperInvariant(), () => { ctx.Session.SetCursor(ctx.State.cursorRow, ch, 0); ctx.FocusMain(); },
                    Loc.T($"{ctx.State.ChannelName(c)} を編集する", $"Edit {ctx.State.ChannelName(c)}"));
                b.AddToClassList("cd-roll-ch");
                b.AddToClassList("ch" + c);
                chButtons[c] = b;
                chGroup.Add(b);
            }
            HeaderTools.Add(chGroup);
            roleChip = ctx.RoleChip(() => ctx.State.cursorCh);
            HeaderTools.Add(roleChip);
            toolSeg = new SegmentedControl(ToolNames, i => { ctx.Session.SetRollTool((RollTool)i); ctx.FocusMain(); });
            toolSeg.AddToClassList("cd-roll-tools");
            HeaderTools.Add(toolSeg);
            var head = new VisualElement();
            head.AddToClassList("cd-chhead");
            info = new Label();
            info.AddToClassList("cd-chinfo");
            head.Add(info);
            Add(head);

            var rulerRow = new VisualElement();
            rulerRow.AddToClassList("cd-roll-ruler-row");
            var rulerPad = new VisualElement();
            rulerPad.style.width = KeysW;
            rulerRow.Add(rulerPad);
            var rulerClip = new VisualElement();
            rulerClip.AddToClassList("cd-roll-ruler-clip");
            ruler = new VisualElement { tooltip = AiRangeDrag.RulerTooltip + Loc.T("。ドラッグでも動かせる（再生中はそこへ飛ぶ）。右クリックで小節メニュー", ". Drag works too (jumps there while playing). Right-click for the bar menu") };
            ruler.AddToClassList("cd-roll-ruler");
            ruler.generateVisualContent += DrawRuler;
            ruler.RegisterCallback<PointerDownEvent>(OnRulerDown);
            ruler.RegisterCallback<PointerMoveEvent>(OnRulerMove);
            ruler.RegisterCallback<PointerUpEvent>(OnRulerUp);
            ruler.RegisterCallback<PointerCaptureOutEvent>(_ => rulerPointer = -1);
            ruler.RegisterCallback<PointerLeaveEvent>(_ => SetRulerHover(-1f));
            aiLane = new AiRangeLane(ctx, LocateRange, RangeX);
            ruler.Add(aiLane);
            rulerClip.Add(ruler);
            rulerRow.Add(rulerClip);
            Add(rulerRow);

            // 鍵盤は横スクロールの外に置いて左に固定し、縦スクロールにだけ付いて行かせる
            var body = new VisualElement();
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexGrow = 1;
            var keysClip = new VisualElement();
            keysClip.style.width = KeysW;
            keysClip.style.flexShrink = 0;
            keysClip.style.overflow = Overflow.Hidden;
            keys = new VisualElement();
            keys.style.position = Position.Absolute;
            keys.style.left = 0;
            keys.style.right = 0;
            keysClip.Add(keys);
            body.Add(keysClip);
            scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal);
            scroll.style.flexGrow = 1;
            // Ctrl＋ホイールで横、Alt＋ホイールで縦の拡大縮小（スクロールより先に受け取る）
            scroll.RegisterCallback<WheelEvent>(OnZoomWheel, TrickleDown.TrickleDown);
            // スクロールバーの端に − / ＋（DAW と同じく横は横バー、縦は縦バー）。消えないようにバーは常に出す
            scroll.horizontalScrollerVisibility = ScrollerVisibility.AlwaysVisible;
            scroll.verticalScrollerVisibility = ScrollerVisibility.AlwaysVisible;
            AddZoomButtons(scroll.horizontalScroller, true);
            AddZoomButtons(scroll.verticalScroller, false);
            canvas = new VisualElement();
            canvas.AddToClassList("cd-roll-canvas");
            canvas.style.flexShrink = 0;
            canvas.generateVisualContent += Draw;
            canvas.RegisterCallback<PointerDownEvent>(OnPointerDown);
            canvas.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            canvas.RegisterCallback<PointerUpEvent>(OnPointerUp);
            canvas.RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            cursorCol = Overlay(CellW, new Color(1f, 1f, 1f, 0.07f));
            startLine = Overlay(1, new Color(0.4f, 1f, 0.6f, 0.6f));
            playhead = Overlay(2, new Color(1f, 0.85f, 0.2f, 0.9f));
            marquee = new VisualElement { pickingMode = PickingMode.Ignore };
            marquee.AddToClassList("cd-roll-marquee");
            marquee.style.position = Position.Absolute;
            marquee.style.display = DisplayStyle.None;
            canvas.Add(marquee);
            scroll.Add(canvas);
            body.Add(scroll);
            Add(body);
            lane = new CellLaneView(ctx);
            Add(lane);
            scroll.horizontalScroller.valueChanged += lane.SyncScroll;
            scroll.horizontalScroller.valueChanged += x => ruler.style.left = -x;
            scroll.verticalScroller.valueChanged += y => keys.style.top = -y;
        }

        void OnZoomWheel(WheelEvent e)
        {
            bool x = e.actionKey, y = e.altKey && !x;
            if (!x && !y) return;
            e.StopPropagation();
            float d = e.delta.y != 0 ? e.delta.y : e.delta.x;
            if (d == 0) return;
            Zoom(x, d < 0 ? 1.25f : 0.8f, canvas.WorldToLocal(e.mousePosition));
        }

        void AddZoomButtons(Scroller bar, bool horizontal)
        {
            var box = new VisualElement();
            box.AddToClassList("cd-roll-zoom");
            box.AddToClassList(horizontal ? "h" : "v");
            string hint = horizontal ? Loc.T("横", "horizontally") : Loc.T("縦", "vertically");
            string key = horizontal ? "Ctrl" : "Alt";
            foreach (var (text, f) in new[] { ("−", 0.8f), ("+", 1.25f) })
            {
                var b = new Button(() => { Zoom(horizontal, f, ViewCenter()); ctx.FocusMain(); })
                {
                    text = text,
                    focusable = false,
                    tooltip = f > 1f ? Loc.T($"{hint}に拡大（{key}＋ホイール）", $"Zoom in {hint} ({key}+wheel)")
                                     : Loc.T($"{hint}に縮小（{key}＋ホイール）", $"Zoom out {hint} ({key}+wheel)"),
                };
                b.AddToClassList("cd-roll-zoom-btn");
                box.Add(b);
            }
            bar.Add(box);
        }

        /// <summary>見えている範囲の中央（キャンバスの座標）。</summary>
        Vector2 ViewCenter()
        {
            var vp = scroll.contentViewport.layout;
            return scroll.scrollOffset + new Vector2(vp.width, vp.height) * 0.5f;
        }

        /// <summary>横（horizontal）または縦を f 倍にする。キャンバス上の at の位置が画面上で動かないようにスクロールを合わせる。</summary>
        void Zoom(bool horizontal, float f, Vector2 at)
        {
            var st = ctx.State;
            var off = scroll.scrollOffset;
            float oldW = CellW, oldH = RowH;
            if (horizontal) st.rollZoomX = Mathf.Clamp(st.rollZoomX * f, MinZoomX, MaxZoomX);
            else st.rollZoomY = Mathf.Clamp(st.rollZoomY * f, MinZoomY, MaxZoomY);
            float kx = CellW / oldW, ky = RowH / oldH;
            if (kx == 1f && ky == 1f) return;
            Refresh();
            var target = new Vector2(off.x + at.x * (kx - 1f), off.y + at.y * (ky - 1f));
            scroll.schedule.Execute(() => scroll.scrollOffset = new Vector2(Mathf.Max(0, target.x), Mathf.Max(0, target.y)));
        }

        VisualElement Overlay(float width, Color color)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.position = Position.Absolute;
            e.style.top = 0;
            e.style.bottom = 0;
            e.style.width = width;
            e.style.backgroundColor = color;
            canvas.Add(e);
            return e;
        }

        bool IsNoise => !ctx.State.Kind(ctx.State.cursorCh).IsPitched();
        bool IsDpcm => ctx.State.Kind(ctx.State.cursorCh) == ChannelKind.Dpcm;

        /// <summary>鍵盤の文字：ノイズは 16 進のピッチ、DPCM はサンプル名。</summary>
        string KeyLabel(int n)
        {
            if (!IsNoise) return NoteText.Format(n, ChannelKind.Pulse);
            if (!IsDpcm) return n.ToString("X");
            var name = ctx.State.song?.GetSample(n)?.name;
            return name == null ? $"S{n:X2}" : name.Length > 6 ? name.Substring(0, 6) : name;
        }

        public string TooltipAt(VisualElement picked, Vector2 worldPos)
        {
            if (picked != canvas || ctx.State.song == null || !NoteAt(canvas.WorldToLocal(worldPos), out var note, out _)) return null;
            return CellDescription.Describe(ctx.State.song, ctx.State.cursorCh, note.cell, note.length);
        }

        /// <summary>座標 → (表示上の行, ピッチ)。行はトラック長で折り返す前の値。</summary>
        public bool HitTest(Vector2 local, out int row, out int pitch)
        {
            row = Mathf.FloorToInt(local.x / CellW);
            pitch = hi - Mathf.FloorToInt(local.y / RowH);
            var p = ctx.State.CurrentPattern;
            return p != null && row >= 0 && row < p.length && pitch >= lo && pitch <= hi;
        }

        /// <summary>表示上の行 → 編集対象の行（ポリメーターの折り返し部分は元の行）。</summary>
        int Wrap(int row)
        {
            int tl = Roll.TrackLength;
            return tl > 0 ? row % tl : 0;
        }

        /// <summary>座標にあるノートと、右端（長さ変更の取っ手）を掴んだか。</summary>
        bool NoteAt(Vector2 local, out RollNote note, out bool edge)
        {
            edge = false;
            note = default;
            if (!HitTest(local, out int row, out int pitch) || !Roll.TryGetNote(Wrap(row), pitch, out note)) return false;
            int offset = row - Wrap(row);
            float endX = (note.End + offset) * CellW;
            edge = endX - local.x <= EdgeGrab;
            return true;
        }

        // =====================================================================
        // マウス
        // =====================================================================

        void OnPointerDown(PointerDownEvent e)
        {
            ctx.FocusMain();
            e.StopPropagation();
            if (ctx.State.song == null || !HitTest(e.localPosition, out int row, out int pitch)) return;

            if (e.button == 1)
            {
                bool onNote = NoteAt(e.localPosition, out var hitNote, out _);
                // 鉛筆：ノートの上の右クリックは消す（そのままなぞると続けて消す）。空き地ではメニュー
                if (onNote && ctx.State.rollTool == RollTool.Draw)
                {
                    Roll.Delete(hitNote.start);
                    BeginDrag(Drag.Erase, e, row, pitch);
                    return;
                }
                if (onNote && !Roll.IsSelected(hitNote.start)) Roll.Select(hitNote.start, false);
                ShowContextMenu(e.localPosition);
                return;
            }
            if (e.button != 0) return;

            bool hit = NoteAt(e.localPosition, out var note, out bool edge);
            var tool = ctx.State.rollTool;
            if (tool == RollTool.Erase || (tool == RollTool.Draw && e.altKey))
            {
                if (hit) Roll.Delete(note.start);
                BeginDrag(Drag.Erase, e, row, pitch);
                return;
            }
            // 鉛筆：ノートの上でも押した場所に作り直す（上書き。前の音はそこで切れる）、長さはドラッグで決める
            if (tool == RollTool.Draw)
            {
                Roll.Create(Wrap(row), pitch, Roll.NewNoteLength);
                BeginDrag(Drag.Resize, e, row, pitch);
                return;
            }
            // ダブルクリック（選択ツール）：ノートの上なら消す、空き地なら作って長さをドラッグで決める
            if (e.clickCount == 2)
            {
                if (hit)
                {
                    Roll.Delete(note.start);
                    return;
                }
                Roll.Create(Wrap(row), pitch, Roll.NewNoteLength);
                BeginDrag(Drag.Resize, e, row, pitch);
                return;
            }

            bool additive = e.shiftKey || e.actionKey;
            if (!hit)
            {
                dragAdditive = additive;
                if (!additive) Roll.ClearSelection();
                BeginDrag(Drag.Marquee, e, row, pitch);
                return;
            }
            if (additive && Roll.IsSelected(note.start))
            {
                Roll.ToggleSelect(note.start);
                return;
            }
            if (!Roll.IsSelected(note.start)) Roll.Select(note.start, additive);
            ctx.Session.SetCursor(note.start, ctx.State.cursorCh, 0);
            ctx.Transport.PreviewNote(ctx.State.cursorCh, note.pitch, ctx.Session.InstrumentAt(ctx.State.cursorCh, note.start), 0.15);
            BeginDrag(edge ? Drag.Resize : Drag.Move, e, row, pitch);
        }

        bool LocateRange(float x, int order, out int pattern, out int orderOut, out float bar, out float barWidth)
        {
            pattern = ctx.State.patternIndex;
            orderOut = -1;
            barWidth = CellW * (ctx.State.song?.BarRows ?? 16);
            bar = x / barWidth;
            return ctx.State.CurrentPattern != null;
        }

        bool RangeX(out float x0, out float x1)
        {
            x0 = x1 = 0;
            var p = ctx.State.CurrentPattern;
            if (!Claude.RangeBars(out int pi, out int ch, out int f, out int t) || pi != ctx.State.patternIndex || p == null) return false;
            int rpb = ctx.State.song.BarRows;
            x0 = f * rpb * CellW;
            x1 = Mathf.Min(t * rpb, p.TrackLength(ch)) * CellW;
            return true;
        }

        void OnRulerDown(PointerDownEvent e)
        {
            ctx.FocusMain();
            e.StopPropagation();
            if (e.button == 1) { ShowRulerMenu(e); return; }
            if (e.button != 0) return;
            rulerPointer = e.pointerId;
            ruler.CapturePointer(rulerPointer);
            ctx.Session.SetStartRow(Mathf.FloorToInt(e.localPosition.x / CellW));
        }

        float rulerHover = -1f;

        /// <summary>ルーラーのホバー位置（px、-1 で無し）。影線を描き直す。</summary>
        void SetRulerHover(float x)
        {
            if (x == rulerHover) return;
            rulerHover = x;
            ruler.MarkDirtyRepaint();
        }

        void OnRulerMove(PointerMoveEvent e)
        {
            SetRulerHover(e.target == ruler ? e.localPosition.x : -1f);
            if (e.pointerId != rulerPointer) return;
            ctx.Session.SetStartRow(Mathf.FloorToInt(e.localPosition.x / CellW));
        }

        void OnRulerUp(PointerUpEvent e)
        {
            if (e.pointerId != rulerPointer) return;
            if (ruler.HasPointerCapture(rulerPointer)) ruler.ReleasePointer(rulerPointer);
            rulerPointer = -1;
        }

        void BeginDrag(Drag kind, IPointerEvent e, int row, int pitch)
        {
            drag = kind;
            dragFrom = e.localPosition;
            dragRow = row;
            dragPitch = pitch;
            dragDeltaRow = dragDeltaPitch = 0;
            dragCopy = false;
            dragPointer = e.pointerId;
            dragButton = e.button;
            canvas.CapturePointer(dragPointer);
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (drag == Drag.None)
            {
                // 取っ手の上ではカーソルの形で長さ変更を知らせる
                bool edgeHover = ctx.State.rollTool == RollTool.Select && NoteAt(e.localPosition, out _, out bool edge) && edge;
                canvas.EnableInClassList("resize", edgeHover);
                return;
            }
            var pos = (Vector2)e.localPosition;
            int row = Mathf.FloorToInt(pos.x / CellW);
            int pitch = hi - Mathf.FloorToInt(pos.y / RowH);
            switch (drag)
            {
                case Drag.Move:
                    dragDeltaRow = row - dragRow;
                    dragDeltaPitch = pitch - dragPitch;
                    dragCopy = e.altKey;
                    preview = Roll.PreviewMove(dragDeltaRow, dragDeltaPitch, dragCopy, out previewSelection);
                    canvas.MarkDirtyRepaint();
                    break;
                case Drag.Resize:
                    dragDeltaRow = Mathf.RoundToInt((pos.x - dragFrom.x) / CellW);
                    preview = Roll.PreviewResize(dragDeltaRow);
                    previewSelection = null;
                    canvas.MarkDirtyRepaint();
                    break;
                case Drag.Marquee:
                    var r = Rect.MinMaxRect(Mathf.Min(dragFrom.x, pos.x), Mathf.Min(dragFrom.y, pos.y), Mathf.Max(dragFrom.x, pos.x), Mathf.Max(dragFrom.y, pos.y));
                    marquee.style.display = DisplayStyle.Flex;
                    marquee.style.left = r.x;
                    marquee.style.top = r.y;
                    marquee.style.width = r.width;
                    marquee.style.height = r.height;
                    dragDeltaRow = row - dragRow;
                    dragDeltaPitch = pitch - dragPitch;
                    break;
                case Drag.Erase:
                    if (NoteAt(pos, out var note, out _)) Roll.Delete(note.start);
                    break;
            }
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (drag == Drag.None || e.button != dragButton) return;
            var kind = drag;
            int dr = dragDeltaRow, dp = dragDeltaPitch;
            bool copy = e.altKey || dragCopy;
            EndDrag();
            switch (kind)
            {
                case Drag.Move: Roll.MoveSelected(dr, dp, copy); break;
                case Drag.Resize: Roll.ResizeSelected(dr); break;
                case Drag.Marquee:
                    if (dr != 0 || dp != 0 || Vector2.Distance(dragFrom, e.localPosition) > 3)
                        Roll.SelectRect(Wrap(dragRow), Wrap(dragRow + dr), dragPitch, dragPitch + dp, dragAdditive);
                    break;
            }
        }

        void EndDrag()
        {
            if (drag == Drag.None) return;
            drag = Drag.None;
            preview = null;
            previewSelection = null;
            marquee.style.display = DisplayStyle.None;
            if (canvas.HasPointerCapture(dragPointer)) canvas.ReleasePointer(dragPointer);
            canvas.MarkDirtyRepaint();
        }

        void ShowContextMenu(Vector2 local)
        {
            var s = ctx.Session;
            bool hasSel = Roll.Selection.Count > 0;
            var preset = DawKeys.Preset;
            var m = ctx.NewMenu();
            foreach (RollTool t in Enum.GetValues(typeof(RollTool)))
            {
                var tool = t;
                m.AddItem("Tool/" + DawKeys.ToolLabel(preset, tool), ctx.State.rollTool == tool, () => s.SetRollTool(tool));
            }
            m.AddSeparator("");
            Item(m, "Cut  (Ctrl+X)", hasSel, Roll.Cut);
            Item(m, "Copy  (Ctrl+C)", hasSel, Roll.Copy);
            Item(m, "Paste  (Ctrl+V)", Roll.HasClipboard, Roll.Paste);
            Item(m, "Duplicate  (" + (preset == DawKeyPreset.StudioOne ? "D" : "Ctrl+D") + ")", hasSel, Roll.Duplicate);
            Item(m, "Delete  (Del)", hasSel, Roll.DeleteSelected);
            m.AddSeparator("");
            AddInstrumentItems(m, hasSel);
            m.AddSeparator("");
            Item(m, "Select All  (Ctrl+A)", true, Roll.SelectAll);
            Item(m, "Deselect", hasSel, Roll.ClearSelection);
            m.DropDown(new Rect(canvas.LocalToWorld(local), Vector2.zero));
        }

        /// <summary>選択したノートの楽器：範囲に塗る（場所の楽器）／この音だけ。</summary>
        void AddInstrumentItems(DawMenu m, bool hasSel)
        {
            var song = ctx.State.song;
            string paint = Loc.T("範囲の楽器", "Instrument over range");
            string once = Loc.T("この音だけ", "This note only");
            if (song == null || !hasSel || song.instruments.Count == 0)
            {
                m.AddDisabledItem(paint);
                m.AddDisabledItem(once);
                return;
            }
            int ch = ctx.State.cursorCh;
            var selCells = new List<int>(Roll.Selection);
            m.AddItem(Loc.T("この音から新しい楽器を作る", "New instrument from these notes"), false, () => ctx.Session.NewInstrumentFromNotes(ch, selCells));
            var span = Roll.SelectionSpan();
            var sel = Roll.Selection;
            int first = span?.from ?? 0;
            int cur = ctx.Session.InstrumentAt(ch, first);
            for (int i = 0; i < song.instruments.Count; i++)
            {
                int idx = i;
                string label = $"{i:X2} {song.instruments[i].name}".Replace("/", " ");
                m.AddItem(paint + "  (Shift+[ ])/" + label, idx == cur, () => { if (span != null) ctx.Instruments.Paint(ch, span.Value.from, span.Value.to, idx); });
                m.AddItem(once + "/" + label, false, () => ctx.Instruments.SetOnce(ch, sel, idx));
            }
        }

        static void Item(DawMenu m, string label, bool enabled, System.Action action)
        {
            if (enabled) m.AddItem(label, false, action);
            else m.AddDisabledItem(label);
        }
    }
}
