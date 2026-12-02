using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// ピアノロール下の音量／エフェクト／楽器のレーン。トラッカーの列と同じセルを描き、ドラッグで描き込む。
    /// 音量・エフェクトは棒グラフで、右ドラッグ（または Alt）で消す。ドラッグ 1 回が Undo 1 回。
    /// 楽器は場所の楽器を帯で、変化点を ▸ で描く（トラッカーの楽器欄と 1 対 1）。クリックで楽器を選び、▸ のドラッグで動かし、右クリックで消す。
    /// </summary>
    public sealed class CellLaneView : VisualElement
    {
        const float LaneH = 64f;
        static readonly FxType[] FxChoices =
        {
            FxType.Duty, FxType.Vibrato, FxType.VolumeSlide, FxType.Arpeggio, FxType.NoteCut, FxType.NoteDelay,
            FxType.SlideUp, FxType.SlideDown, FxType.Portamento, FxType.SweepUp, FxType.SweepDown,
            FxType.EqLow, FxType.EqMid, FxType.EqHigh, FxType.Duck,
        };

        readonly ComposerContext ctx;
        readonly SegmentedControl kindSeg;
        readonly DropdownField fxField;
        readonly Label hint;
        readonly ScrollView scroll;
        readonly VisualElement canvas;
        LaneKind kind;
        FxType fx = FxType.Duty;

        // ドラッグ中の描き込み（離したときにまとめて書く）
        Dictionary<int, int> pending;
        /// <summary>Shift ドラッグ：押した点から今の点までの直線（ランプ）だけを描く。</summary>
        bool line;
        int anchorRow, anchorValue;
        int lastRow = -1, lastValue, pointer;
        bool erasing;

        // 楽器レーンのドラッグ：押した行・今の行、▸ を掴んでいるか
        int instDown = -1, instHover = -1;
        bool instMarker;

        public CellLaneView(ComposerContext context)
        {
            ctx = context;
            AddToClassList("cd-lane");

            var head = new VisualElement();
            head.AddToClassList("cd-chhead");
            kindSeg = new SegmentedControl(new[] { "Vol", "Fx", "Inst" }, i => { kind = (LaneKind)i; Refresh(); });
            kindSeg.AddToClassList("cd-roll-tools");
            head.Add(kindSeg);
            fxField = new DropdownField(new List<string>(Array.ConvertAll(FxChoices, FxLabel)), 0);
            fxField.RegisterValueChangedCallback(e => { fx = ParseLabel(e.newValue); Refresh(); });
            fxField.AddToClassList("cd-lane-fx");
            head.Add(fxField);
            hint = new Label();
            hint.AddToClassList("cd-chinfo");
            head.Add(hint);
            Add(head);

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            var gutter = new VisualElement();
            gutter.style.width = 34;
            row.Add(gutter);
            scroll = new ScrollView(ScrollViewMode.Horizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
            };
            scroll.style.flexGrow = 1;
            scroll.style.height = LaneH;
            canvas = new VisualElement();
            canvas.AddToClassList("cd-lane-canvas");
            canvas.style.height = LaneH;
            canvas.generateVisualContent += Draw;
            canvas.RegisterCallback<PointerDownEvent>(OnDown);
            canvas.RegisterCallback<PointerMoveEvent>(OnMove);
            canvas.RegisterCallback<PointerUpEvent>(OnUp);
            canvas.RegisterCallback<PointerCaptureOutEvent>(_ => Cancel());
            canvas.RegisterCallback<ContextClickEvent>(e => e.StopPropagation());
            scroll.Add(canvas);
            row.Add(scroll);
            Add(row);
        }

        static string FxLabel(FxType t) => FxText.TypeChar(t) + " " + FxText.Describe(t);
        static FxType ParseLabel(string label) => string.IsNullOrEmpty(label) ? FxType.Duty : FxText.TypeFromChar(label[0]);

        /// <summary>ピアノロールの横スクロールに合わせる。</summary>
        public void SyncScroll(float x) => scroll.scrollOffset = new Vector2(x, 0);

        public void Refresh()
        {
            var p = ctx.State.CurrentPattern;
            kindSeg.SetIndex((int)kind);
            fxField.style.display = kind == LaneKind.Effect ? DisplayStyle.Flex : DisplayStyle.None;
            fxField.tooltip = FxText.Help(fx);
            hint.text = kind == LaneKind.Instrument
                ? Loc.T("クリック: 楽器を選ぶ（次の変化点まで）   ドラッグ: 範囲   ▸ ドラッグ: 移動   右クリック: 変化点を消す",
                    "Click: pick instrument (to the next change)   Drag: range   Drag ▸: move   Right-click: remove change")
                : Loc.T("ドラッグ: 描く   Shift: 直線   右ドラッグ / Alt: 消す", "Drag: draw   Shift: line   Right-drag / Alt: erase");
            canvas.style.width = (p?.length ?? 0) * PianoRollView.CellWFor(ctx.State);
            canvas.MarkDirtyRepaint();
        }

        int Max => CellLane.Max(kind, fx);
        int RowAt(float x) => Mathf.FloorToInt(x / PianoRollView.CellWFor(ctx.State));
        int ValueAt(float y) => Mathf.Clamp(Mathf.RoundToInt((1f - y / LaneH) * Max), 0, Max);

        void OnDown(PointerDownEvent e)
        {
            ctx.FocusMain();
            e.StopPropagation();
            if (ctx.State.CurrentPattern == null || (e.button != 0 && e.button != 1)) return;
            if (kind == LaneKind.Instrument)
            {
                InstDown(e);
                return;
            }
            erasing = e.button == 1 || e.altKey;
            line = e.shiftKey;
            pending = new Dictionary<int, int>();
            pointer = e.pointerId;
            canvas.CapturePointer(pointer);
            lastRow = -1;
            Paint(e.localPosition);
            anchorRow = lastRow;
            anchorValue = lastValue;
        }

        void OnMove(PointerMoveEvent e)
        {
            if (pending != null) Paint(e.localPosition);
            else if (instDown >= 0)
            {
                int tl = ctx.State.CurrentPattern?.TrackLength(ctx.State.cursorCh) ?? 0;
                int row = Mathf.Clamp(RowAt(e.localPosition.x), 0, Math.Max(0, tl - 1));
                if (row != instHover)
                {
                    instHover = row;
                    canvas.MarkDirtyRepaint();
                }
            }
        }

        void OnUp(PointerUpEvent e)
        {
            if (instDown >= 0)
            {
                InstUp(e.localPosition);
                return;
            }
            if (pending == null) return;
            var values = pending;
            Cancel();
            CellLane.Apply(ctx.Session, ctx.State.cursorCh, kind, fx, values);
        }

        void Cancel()
        {
            pending = null;
            instDown = instHover = -1;
            if (canvas.HasPointerCapture(pointer)) canvas.ReleasePointer(pointer);
            canvas.MarkDirtyRepaint();
        }

        /// <summary>前の位置から今の位置まで、飛ばした行も直線で埋める。</summary>
        void Paint(Vector2 pos)
        {
            int len = ctx.State.CurrentPattern?.length ?? 0;
            int row = Mathf.Clamp(RowAt(pos.x), 0, Math.Max(0, len - 1));
            int value = erasing ? -1 : ValueAt(pos.y);
            if (line && lastRow >= 0)
            {
                pending.Clear();
                lastRow = anchorRow;
                lastValue = anchorValue;
            }
            if (lastRow < 0) pending[row] = value;
            else
            {
                int step = row >= lastRow ? 1 : -1;
                for (int r = lastRow; r != row + step; r += step)
                {
                    float t = row == lastRow ? 1f : (float)(r - lastRow) / (row - lastRow);
                    pending[r] = erasing ? -1 : Mathf.RoundToInt(Mathf.Lerp(lastValue, value, t));
                }
            }
            lastRow = row;
            lastValue = value;
            canvas.MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext mgc)
        {
            var song = ctx.State.song;
            var pat = ctx.State.CurrentPattern;
            if (song == null || pat == null) return;
            var p = mgc.painter2D;
            int ch = ctx.State.cursorCh, len = pat.length, rpb = song.BeatRows, max = Max;
            float w = PianoRollView.CellWFor(ctx.State);
            p.FillRect(0, 0, len * w, LaneH, new Color(0.14f, 0.14f, 0.16f));
            for (int r = 0; r <= len; r++)
                p.FillRect(r * w, 0, 1, LaneH, r % rpb == 0 ? new Color(0.32f, 0.32f, 0.36f) : new Color(0.2f, 0.2f, 0.23f));

            if (kind == LaneKind.Instrument)
            {
                DrawInstruments(mgc, song, pat, ch);
                return;
            }
            var cells = pat.tracks[ch].cells;
            for (int r = 0; r < len; r++)
            {
                var c = cells[pat.CellIndex(ch, r)];
                if (c.HasNote) p.FillRect(r * w + 1, LaneH - 3, w - 2, 3, new Color(0.45f, 0.75f, 1f, 0.5f)); // 発音位置
                int v = pending != null && pending.TryGetValue(r, out int pv) ? pv : CellLane.Get(c, kind, fx);
                if (v < 0)
                {
                    // 音量は省略時 15 として鳴るので、発音行には薄く示す
                    if (kind == LaneKind.Volume && c.HasNote) p.FillRect(r * w + 4, 0, w - 8, LaneH - 4, new Color(1f, 1f, 1f, 0.06f));
                    continue;
                }
                float h = Mathf.Max(2f, (LaneH - 4) * v / max);
                var col = kind == LaneKind.Volume ? new Color(0.45f, 0.95f, 0.55f, 0.85f) : new Color(1f, 0.7f, 0.3f, 0.85f);
                p.FillRect(r * w + 3, LaneH - 4 - h, w - 6, h, col);
            }
        }

        // ---- 楽器レーン ------------------------------------------------------------

        bool Carry => InstrumentPlace.NotesCarry(ctx.State.song.Kind(ctx.State.cursorCh));

        void InstDown(PointerDownEvent e)
        {
            var song = ctx.State.song;
            var pat = ctx.State.CurrentPattern;
            int ch = ctx.State.cursorCh;
            if (InstrumentPlace.Exempt(song.Kind(ch))) return;
            int row = RowAt(e.localPosition.x);
            if (row < 0 || row >= pat.TrackLength(ch)) return;
            var c = pat.tracks[ch].cells[row];
            if (e.button == 1 || e.altKey)
            {
                if (InstrumentPlace.IsChangePoint(c) && !Carry) ctx.Instruments.Remove(ch, row);
                return;
            }
            instDown = instHover = row;
            instMarker = row > 0 && !Carry && InstrumentPlace.IsChangePoint(c);
            pointer = e.pointerId;
            canvas.CapturePointer(pointer);
            canvas.MarkDirtyRepaint();
        }

        void InstUp(Vector2 local)
        {
            int a = instDown, b = instHover, ch = ctx.State.cursorCh;
            bool marker = instMarker;
            Cancel();
            if (marker && a != b)
            {
                ctx.Instruments.Move(ch, a, b);
                return;
            }
            ShowInstrumentMenu(local, ch, Math.Min(a, b), a == b ? -1 : Math.Max(a, b) + 1);
        }

        /// <summary>楽器を選ぶメニュー。to &lt; 0 なら from から次の変化点まで、そうでなければ [from, to) に塗る。</summary>
        void ShowInstrumentMenu(Vector2 local, int ch, int from, int to)
        {
            var song = ctx.State.song;
            var pat = ctx.State.CurrentPattern;
            if (song == null || pat == null || song.instruments.Count == 0) return;
            int cur = InstrumentPlace.SoundingAt(pat, ch, from);
            var m = ctx.NewMenu();
            for (int i = 0; i < song.instruments.Count; i++)
            {
                int inst = i;
                string label = $"{i:X2} {song.instruments[i].name}".Replace("/", " ");
                m.AddItem(label, i == cur, () =>
                {
                    if (to < 0) ctx.Instruments.PaintAt(ch, from, inst);
                    else ctx.Instruments.Paint(ch, from, to, inst);
                });
            }
            m.DropDown(new Rect(canvas.LocalToWorld(local), Vector2.zero));
        }

        const float BandY = 20f, BandH = 24f;

        /// <summary>場所の楽器を帯で、変化点を ▸ と名前で描く。「この音だけ」は上に「!」、音の途中の変化点（ノートの無い行）は点線。</summary>
        void DrawInstruments(MeshGenerationContext mgc, Song song, Pattern pat, int ch)
        {
            var p = mgc.painter2D;
            float w = PianoRollView.CellWFor(ctx.State);
            int len = pat.length, tl = pat.TrackLength(ch);
            var kind = song.Kind(ch);
            if (InstrumentPlace.Exempt(kind) || tl <= 0)
            {
                mgc.DrawText(Loc.T("DPCM は楽器を使わない", "DPCM does not use instruments"), new Vector2(6f, BandY + 4f), 10f, new Color(1f, 1f, 1f, 0.5f));
                return;
            }
            var t = pat.tracks[ch];
            bool carry = InstrumentPlace.NotesCarry(kind);
            for (int r = 0; r < len; r++)
            {
                int idx = pat.CellIndex(ch, r);
                var c = t.cells[idx];
                float a = r >= tl ? 0.4f : 1f;
                int place = carry ? (c.HasNote ? c.instrument : -1) : InstrumentPlace.PlaceAt(t, idx);
                if (place >= 0) p.FillRect(r * w, BandY, w, BandH, Fade(InstrumentColors.Of(song, ch, place), 0.32f * a));
                if (c.HasNote) p.FillRect(r * w + 1, LaneH - 3, w - 2, 3, new Color(0.45f, 0.75f, 1f, 0.5f * a));
                if (!carry && c.instrument >= 0 && c.instrumentOnce)
                {
                    p.FillRect(r * w + 2, 3, w - 4, 13, Fade(InstrumentColors.Of(song, ch, c.instrument), 0.9f * a));
                    mgc.DrawText("!", new Vector2(r * w + 6f, 3f), 10f, new Color(0f, 0f, 0f, 0.85f * a));
                }
            }
            for (int r = 0; r < len; r++)
            {
                int idx = pat.CellIndex(ch, r);
                var c = t.cells[idx];
                if (!InstrumentPlace.IsChangePoint(c) || (carry && !c.HasNote)) continue;
                bool dim = r >= tl || InstrumentCommands.IsRedundant(t, idx, kind);
                var col = Fade(InstrumentColors.Of(song, ch, c.instrument), dim ? 0.45f : 1f);
                float x = r * w;
                if (!carry) DrawMarker(p, x, col, c.HasNote);
                int next = r + 1;
                while (next < len && !InstrumentPlace.IsChangePoint(t.cells[pat.CellIndex(ch, next)])) next++;
                var inst = song.GetInstrument(c.instrument);
                string text = Clip($"{c.instrument:X2} {inst?.name}", (next - r) * w - (carry ? 4f : 11f));
                if (text.Length > 0) mgc.DrawText(text, new Vector2(x + (carry ? 2f : 9f), BandY + 5f), 9f, Fade(Color.white, dim ? 0.45f : 0.95f));
            }
            if (instDown >= 0)
            {
                if (instMarker) DrawMarker(p, instHover * w, new Color(1f, 1f, 1f, 0.6f), true);
                else
                {
                    int a = Math.Min(instDown, instHover), b = Math.Max(instDown, instHover);
                    p.FillRect(a * w, 0, (b - a + 1) * w, LaneH, new Color(1f, 1f, 1f, 0.12f));
                }
            }
        }

        /// <summary>変化点の ▸ と縦線。ノートの無い行（音の途中の変化点：次のノートから替わる）は点線。</summary>
        static void DrawMarker(Painter2D p, float x, Color col, bool solid)
        {
            if (solid) p.FillRect(x, 0, 2, LaneH, col);
            else
                for (float y = 0; y < LaneH; y += 4f) p.FillRect(x, y, 2, 2, col);
            p.fillColor = col;
            p.BeginPath();
            p.MoveTo(new Vector2(x, BandY - 2f));
            p.LineTo(new Vector2(x + 8f, BandY + BandH * 0.5f));
            p.LineTo(new Vector2(x, BandY + BandH + 2f));
            p.ClosePath();
            p.Fill();
        }

        static Color Fade(Color c, float a)
        {
            c.a = a;
            return c;
        }

        /// <summary>幅に収まるところまで切る（ASCII は約 5px、それ以外は約 9px で見積もる）。</summary>
        public static string Clip(string s, float width)
        {
            if (string.IsNullOrEmpty(s) || width < 10f) return "";
            float x = 0;
            for (int i = 0; i < s.Length; i++)
            {
                x += s[i] < 128 ? 5.2f : 9f;
                if (x > width) return s.Substring(0, i).TrimEnd();
            }
            return s;
        }
    }
}
