using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>ピアノロールの小節の印：固定した小節・コメント・Claude の直しと案の差分（足した音＝緑、消した音＝赤の点線、変えた音＝橙）。</summary>
    public partial class PianoRollView
    {
        static readonly Color LockTint = new Color(0.55f, 0.6f, 0.75f, 0.10f);
        static readonly Color LockStripe = new Color(0.65f, 0.7f, 0.85f, 0.16f);
        static readonly Color CommentColor = new Color(1f, 0.82f, 0.3f);
        static readonly Color ReviewTint = new Color(0.3f, 0.9f, 0.45f, 0.07f);
        static readonly Color AddedColor = new Color(0.35f, 1f, 0.5f);
        static readonly Color RemovedColor = new Color(1f, 0.35f, 0.35f);
        static readonly Color ChangedColor = new Color(1f, 0.68f, 0.25f);
        static readonly Color ScopeTint = new Color(0.35f, 0.65f, 1f, 0.08f);
        static readonly Color ScopeEdge = new Color(0.45f, 0.72f, 1f, 0.75f);

        ClaudeAssist Claude => ctx.Assist.Claude;

        /// <summary>ルーラー：固定した小節に下線と錠の四角、未対応コメントのある小節に旗。</summary>
        void DrawBarMarks(MeshGenerationContext mgc, Painter2D p, Pattern pat, int rpBar, float h)
        {
            int ch = ctx.State.cursorCh;
            DrawScope(p, ch, h, true);
            for (int b = 0; b * rpBar < pat.length; b++)
            {
                float x = b * rpBar * CellW;
                float w = Math.Min(rpBar, pat.length - b * rpBar) * CellW;
                if (Claude.IsBarLocked(b))
                {
                    p.FillRect(x, h - 3f, w, 3f, new Color(0.65f, 0.7f, 0.85f, 0.6f));
                    p.FillRect(x + w - 11f, 2f, 8f, 7f, new Color(0.75f, 0.8f, 0.95f, 0.9f));
                }
                bool here = false, other = false;
                foreach (var c in pat.comments)
                {
                    if (c == null || c.resolved || c.bar != b) continue;
                    if (c.channel == ch) here = true; else other = true;
                }
                if (here || other)
                {
                    var col = here ? CommentColor : new Color(CommentColor.r, CommentColor.g, CommentColor.b, 0.45f);
                    float fx = x + 16f;
                    p.FillRect(fx, 2f, 1.5f, h - 4f, col);
                    p.FillRect(fx + 1.5f, 2f, 7f, 5f, col);
                }
            }
        }

        /// <summary>依頼の範囲（ShownScope）を青で示す：キャンバスは薄く塗って両端に線、ルーラーは下端の帯。</summary>
        void DrawScope(Painter2D p, int ch, float height, bool ruler)
        {
            if (!Claude.ShownScope(out var sc) || sc.channel != ch) return;
            float x = sc.from * CellW, w = (sc.to - sc.from) * CellW;
            if (ruler)
            {
                p.FillRect(x, height - 4f, w, 4f, ScopeEdge);
                return;
            }
            p.FillRect(x, 0, w, height, ScopeTint);
            p.FillRect(x, 0, 2f, height, ScopeEdge);
            p.FillRect(x + w - 2f, 0, 2f, height, ScopeEdge);
        }

        /// <summary>キャンバス：固定した小節に斜線、レビュー中の小節を薄い緑、コメントのある小節の上端に帯。</summary>
        void DrawBarTints(Painter2D p, Pattern pat, int ch, int rpBar, float height)
        {
            for (int b = 0; b * rpBar < pat.length; b++)
            {
                float x = b * rpBar * CellW;
                float w = Math.Min(rpBar, pat.length - b * rpBar) * CellW;
                if (Claude.IsBarLocked(b))
                {
                    p.FillRect(x, 0, w, height, LockTint);
                    // 斜線（小節の中だけ）：左下から右上へ 14px 間隔
                    for (float s = -height; s < w; s += 14f)
                    {
                        float x0 = x + Math.Max(0f, s), y0 = s < 0 ? -s : 0f;
                        float len = Math.Min(w - Math.Max(0f, s), height - y0);
                        if (len <= 0) continue;
                        p.Line(new Vector2(x0, height - y0), new Vector2(x0 + len, height - y0 - len), LockStripe);
                    }
                }
                if (Claude.InReview(b, ch)) p.FillRect(x, 0, w, height, ReviewTint);
                if (pat.comments.Any(c => c != null && !c.resolved && c.bar == b && c.channel == ch))
                    p.FillRect(x, 0, w, 2f, CommentColor);
            }
            DrawScope(p, ch, height, false);
        }

        /// <summary>レビュー中の小節で、直す前に無かった音を緑枠、消えた音を赤枠の影で描く。</summary>
        void DrawReviewDiff(Painter2D p, Pattern pat, int ch, int rpBar, IEnumerable<RollNote> notes)
        {
            var before = Claude.ReviewBase;
            if (before == null || ch >= before.tracks.Length) return;
            bool InBar(RollNote n) => n.start < pat.length && Claude.InReview(n.start / rpBar, ch);
            var old = RollNotes.Extract(before, ch).Where(InBar).ToList();
            var now = notes.Where(InBar).ToList();
            bool Same(RollNote a, RollNote b) => a.start == b.start && a.pitch == b.pitch && a.length == b.length;
            foreach (var n in old)
                if (!now.Any(m => Same(m, n))) Outline(p, n, RemovedColor, true);
            foreach (var n in now)
                if (!old.Any(m => Same(m, n))) Outline(p, n, AddedColor, false);
        }

        /// <summary>
        /// AI の案と依頼前の差分：足した音を緑枠、消した音を赤の点線の影、変えた音を橙枠（元の位置は橙の点線）。
        /// 依頼前を鳴らしている間も案との差分を描く（緑枠は案で鳴る場所）。
        /// </summary>
        void DrawAiDiff(Painter2D p, int ch)
        {
            var change = Claude.LastChange;
            if (change == null || change.request.scope.pattern != ctx.State.patternIndex || change.request.scope.channel != ch) return;
            var d = Claude.ShownNoteDiff();
            if (d == null) return;
            foreach (var n in d.removed) Dashed(p, n, RemovedColor, true);
            foreach (var (before, after) in d.changed)
            {
                if (before.pitch != after.pitch || before.length != after.length) Dashed(p, before, ChangedColor, false);
                Outline(p, after, ChangedColor, false);
            }
            foreach (var n in d.added) Outline(p, n, AddedColor, false);
        }

        /// <summary>点線の枠（fill なら薄く塗る）。</summary>
        void Dashed(Painter2D p, RollNote n, Color c, bool fill)
        {
            if (n.pitch < lo || n.pitch > hi) return;
            float x = n.start * CellW + 1, y = YOf(n.pitch) + 1;
            float w = n.length * CellW - 2, h = RowH - 2;
            if (fill) p.FillRect(x, y, w, h, new Color(c.r, c.g, c.b, 0.16f));
            const float dash = 4f, gap = 3f;
            for (float t = 0; t < w; t += dash + gap)
            {
                float len = Math.Min(dash, w - t);
                p.FillRect(x + t, y, len, 1, c);
                p.FillRect(x + t, y + h - 1, len, 1, c);
            }
            for (float t = 0; t < h; t += dash + gap)
            {
                float len = Math.Min(dash, h - t);
                p.FillRect(x, y + t, 1, len, c);
                p.FillRect(x + w - 1, y + t, 1, len, c);
            }
        }

        void Outline(Painter2D p, RollNote n, Color c, bool removed)
        {
            if (n.pitch < lo || n.pitch > hi) return;
            float x = n.start * CellW + 1, y = YOf(n.pitch) + 1;
            float w = n.length * CellW - 2, h = RowH - 2;
            if (removed) p.FillRect(x, y, w, h, new Color(c.r, c.g, c.b, 0.18f));
            p.FillRect(x, y, w, 1, c);
            p.FillRect(x, y + h - 1, w, 1, c);
            p.FillRect(x, y, 1, h, c);
            p.FillRect(x + w - 1, y, 1, h, c);
        }

        /// <summary>ルーラーの右クリック：その小節のメニュー（固定・コメント・Claude に頼む）。</summary>
        void ShowRulerMenu(PointerDownEvent e)
        {
            var song = ctx.State.song;
            if (song == null) return;
            int bar = Mathf.FloorToInt(e.localPosition.x / CellW) / CommentCommands.RowsPerBar(song);
            BarMenu.Show(ctx, bar, ctx.State.cursorCh, new Rect(ruler.LocalToWorld(e.localPosition), Vector2.zero));
        }
    }
}
