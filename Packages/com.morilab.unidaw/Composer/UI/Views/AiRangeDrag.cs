using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// AI 編集範囲の帯のドラッグ（ピアノロール・アレンジのルーラー下、トラッカーの行番号の左で共通）。
    /// 位置は小節（小数）で受け取る：範囲の外で押すと新しく作り、端なら伸び縮み、中なら移動。右クリックで消す。
    /// </summary>
    public sealed class AiRangeDrag
    {
        enum Mode { None, Resize, Move }

        /// <summary>帯の色（ピアノロール・アレンジで共通）。</summary>
        public static readonly Color LaneBack = new Color(0.10f, 0.14f, 0.22f);
        public static readonly Color RangeFill = new Color(0.30f, 0.58f, 1f, 0.85f);
        public static readonly Color RangeOther = new Color(0.30f, 0.58f, 1f, 0.35f);
        public static readonly Color RangeEdge = new Color(0.75f, 0.88f, 1f);
        /// <summary>帯の見出し「AI」と空のときの案内の色。</summary>
        public static readonly Color LaneLabel = new Color(0.55f, 0.72f, 1f, 0.9f);
        public static readonly Color LaneHint = new Color(0.55f, 0.72f, 1f, 0.45f);
        /// <summary>ルーラーのホバー（ここから再生）の影線。再生開始の印と同じ緑を薄く（AI の青と分ける）。</summary>
        public static readonly Color PlayHover = new Color(0.4f, 1f, 0.6f, 0.55f);

        /// <summary>ルーラー（再生開始位置）のツールチップ。</summary>
        public static string RulerTooltip => Loc.T("クリックでここから再生（再生開始位置を置く）", "Click to play from here (sets the play start)");

        /// <summary>帯のツールチップ。</summary>
        public static string Tooltip => Loc.T(
            "AI 編集範囲（青い帯）：ドラッグで作る、端で伸び縮み、中で移動、右クリックで消す。Claude にパートを頼むとこの小節だけ書き換える",
            "AI Edit Range (blue lane): drag to make it, drag an edge to resize, the middle to move, right-click to clear. Part requests to Claude rewrite only these bars");

        readonly ComposerContext ctx;
        Mode mode;
        int pattern, order, ch, anchor, grab, len;
        float bias;

        public AiRangeDrag(ComposerContext ctx) => this.ctx = ctx;

        ClaudeAssist C => ctx.Assist.Claude;
        public bool Active => mode != Mode.None;

        /// <summary>
        /// 押した：at は小節（小数）、edge は端とみなす幅（小節）。右クリックなら範囲を消して false。
        /// 作る・伸ばすのは ch（既存の範囲を動かすときはそのチャンネルのまま）。
        /// </summary>
        public bool Down(PointerDownEvent e, int pattern, int order, int ch, float at, float edge)
        {
            e.StopPropagation();
            ctx.FocusMain();
            if (e.button == 1) { C.ClearRange(); return false; }
            if (e.button != 0) return false;
            this.pattern = pattern;
            this.order = order;
            this.ch = ch;
            int bar = Mathf.FloorToInt(at);
            mode = Mode.Resize;
            anchor = bar;
            bias = 0f;
            if (C.RangeBars(out int p, out int rc, out int f, out int t) && p == pattern)
            {
                if (Mathf.Abs(at - f) <= edge) { anchor = t - 1; bias = 0.5f; this.ch = rc; }
                else if (Mathf.Abs(at - t) <= edge) { anchor = f; bias = -0.5f; this.ch = rc; }
                else if (bar >= f && bar < t) { mode = Mode.Move; grab = bar - f; len = t - f; this.ch = rc; }
            }
            Drag(at);
            return true;
        }

        /// <summary>動かした：at は小節（小数）。</summary>
        public void Drag(float at)
        {
            if (mode == Mode.Move)
            {
                int n = C.BarCount(pattern, ch);
                int f = Mathf.Clamp(Mathf.FloorToInt(at) - grab, 0, Mathf.Max(0, n - len));
                C.SetRange(pattern, ch, f, f + len, order);
            }
            else if (mode == Mode.Resize)
            {
                int b = Mathf.Max(0, Mathf.FloorToInt(at + bias));
                C.SetRange(pattern, ch, Mathf.Min(anchor, b), Mathf.Max(anchor, b) + 1, order);
            }
        }

        /// <summary>離した：Assist タブを開く。</summary>
        public void Up()
        {
            if (mode == Mode.None) return;
            mode = Mode.None;
            C.FocusRange();
        }

        public void Cancel() => mode = Mode.None;

        /// <summary>帯の中の範囲を描く（x0・x1 は範囲の左右、lane の y・高さ）。今のチャンネルでなければ薄く。</summary>
        public static void DrawRange(MeshGenerationContext mgc, float x0, float x1, float y, float h, bool current, string label)
        {
            var p = mgc.painter2D;
            p.FillRect(x0, y + 1f, x1 - x0, h - 2f, current ? RangeFill : RangeOther);
            p.FillRect(x0, y, 2f, h, RangeEdge);
            p.FillRect(x1 - 2f, y, 2f, h, RangeEdge);
            if (label != null && x1 - x0 > 30f) mgc.DrawText(label, new Vector2(x0 + 4f, y + (h - 12f) * 0.5f), 9f, Color.white);
        }
    }

    /// <summary>
    /// ルーラーの下端に置く AI 編集範囲の帯（ピアノロール・アレンジ）。座標の変換は持ち主に聞く。
    /// Assist タブが開いているときだけ出る（ComposerRoot が ai-off クラスで隠す）。
    /// </summary>
    public sealed class AiRangeLane : VisualElement
    {
        public const float Height = 14f;

        /// <summary>帯が出ているか（隠れていればルーラーは帯の分も使う）。</summary>
        public bool Shown => resolvedStyle.display != DisplayStyle.None;

        /// <summary>
        /// x の位置のパターン・エントリ・小節（小数）と 1 小節の幅（px）。order が 0 以上ならそのエントリの中で数える（ドラッグ中）。
        /// </summary>
        public delegate bool Locate(float x, int order, out int pattern, out int orderOut, out float bar, out float barWidth);
        /// <summary>今の AI 編集範囲の左右（px）。この帯に出さないなら false。</summary>
        public delegate bool RangeX(out float x0, out float x1);

        readonly ComposerContext ctx;
        readonly AiRangeDrag drag;
        readonly Locate locate;
        readonly RangeX rangeX;
        int pointer = -1, dragOrder = -1;

        public AiRangeLane(ComposerContext ctx, Locate locate, RangeX rangeX)
        {
            this.ctx = ctx;
            this.locate = locate;
            this.rangeX = rangeX;
            drag = new AiRangeDrag(ctx);
            tooltip = AiRangeDrag.Tooltip;
            AddToClassList("cd-ai-lane");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => { pointer = -1; drag.Cancel(); });
        }

        void OnDown(PointerDownEvent e)
        {
            if (!locate(e.localPosition.x, -1, out int p, out int o, out float bar, out float bw)) { e.StopPropagation(); return; }
            dragOrder = o;
            if (o >= 0 && o != ctx.State.orderIndex) ctx.Session.SelectOrder(o);
            if (!drag.Down(e, p, o, ctx.State.cursorCh, bar, 6f / Mathf.Max(1f, bw))) return;
            pointer = e.pointerId;
            this.CapturePointer(pointer);
        }

        void OnMove(PointerMoveEvent e)
        {
            if (e.pointerId != pointer || !drag.Active) return;
            if (locate(e.localPosition.x, dragOrder, out _, out _, out float bar, out _)) drag.Drag(bar);
        }

        void OnUp(PointerUpEvent e)
        {
            if (e.pointerId != pointer) return;
            drag.Up();
            if (this.HasPointerCapture(pointer)) this.ReleasePointer(pointer);
            pointer = -1;
        }

        void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            mgc.painter2D.FillRect(0, 0, r.width, r.height, AiRangeDrag.LaneBack);
            float ty = (r.height - 12f) * 0.5f;
            mgc.DrawText("AI", new Vector2(3f, ty), 9f, AiRangeDrag.LaneLabel);
            var c = ctx.Assist.Claude;
            if (!c.RangeBars(out _, out int ch, out _, out _) || !rangeX(out float x0, out float x1) || x1 <= x0)
            {
                mgc.DrawText(Loc.T("← ドラッグで AI 範囲を作る", "← Drag to set the AI range"), new Vector2(20f, ty), 9f, AiRangeDrag.LaneHint);
                return;
            }
            AiRangeDrag.DrawRange(mgc, x0, x1, 0f, r.height, ch == ctx.State.cursorCh, ctx.State.ChannelName(ch));
        }
    }
}
