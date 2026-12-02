using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    public enum Glyph { Play, PlayFromStart, Stop, Record, Menu, ToStart, Loop, PulseWave, TriangleWave, NoiseWave, SawWave, TableWave, SampleWave, Close,
        Plus, Duplicate, Save, Trash, Folder, Reset, Pencil, Power, Metronome, CountIn, Follow,
        PanelLeft, PanelTop, PanelBottom, PanelRight }

    /// <summary>ベクター描画のアイコン＋小さな見出しのボタン。フォーカスを奪わない。</summary>
    public sealed class IconButton : VisualElement
    {
        readonly Glyph glyph;
        readonly VisualElement icon;

        public IconButton(Glyph glyph, string caption, Action onClick, string tooltip = null)
        {
            this.glyph = glyph;
            this.tooltip = tooltip;
            AddToClassList("cd-ibtn");
            icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("cd-ibtn-icon");
            icon.generateVisualContent += Draw;
            Add(icon);
            if (caption != null)
            {
                var l = new Label(caption) { pickingMode = PickingMode.Ignore };
                l.AddToClassList("cd-ibtn-cap");
                Add(l);
            }
            if (onClick != null) this.AddManipulator(new Clickable(onClick));
            // 色は USS の hover/on で変わるので、そのたびに描き直す
            RegisterCallback<PointerEnterEvent>(_ => icon.MarkDirtyRepaint());
            RegisterCallback<PointerLeaveEvent>(_ => icon.MarkDirtyRepaint());
        }

        /// <summary>小さいボタン（パネルの道具・閉じる・トグル）。caption はアイコンの右に出す。</summary>
        public static IconButton Mini(Glyph glyph, Action onClick, string tooltip, string caption = null)
        {
            var b = new IconButton(glyph, caption, onClick, tooltip);
            b.AddToClassList("mini");
            return b;
        }

        public bool Active
        {
            get => ClassListContains("on");
            set
            {
                if (Active == value) return;
                EnableInClassList("on", value);
                icon.MarkDirtyRepaint();
            }
        }

        void Draw(MeshGenerationContext mgc)
        {
            var r = icon.contentRect;
            float w = r.width, h = r.height;
            if (w <= 0 || h <= 0) return;
            var p = mgc.painter2D;
            p.fillColor = icon.resolvedStyle.color;
            p.strokeColor = p.fillColor;
            p.lineWidth = 1.4f;
            var c = new Vector2(w / 2, h / 2);
            float rad = Mathf.Min(w, h) / 2 - 1.5f;
            switch (glyph)
            {
                case Glyph.Play:
                    Tri(p, 1, 0, w, h);
                    break;
                case Glyph.PlayFromStart:
                    p.FillRect(0, 0, 2.5f, h, p.fillColor);
                    Tri(p, 4, 0, w, h);
                    break;
                case Glyph.Stop:
                    p.FillRect(1, 1, w - 2, h - 2, p.fillColor);
                    break;
                case Glyph.Record:
                    p.BeginPath();
                    p.Arc(new Vector2(w / 2, h / 2), Mathf.Min(w, h) / 2 - 0.5f, Angle.Degrees(0), Angle.Degrees(360));
                    p.Fill();
                    break;
                case Glyph.ToStart:
                    p.FillRect(0, 0, 2.5f, h, p.fillColor);
                    Tri(p, w, 0, 3, h);
                    break;
                case Glyph.Loop:
                    // 円弧＋矢じり（サイクル）
                    p.lineWidth = 2f;
                    p.BeginPath();
                    p.Arc(c, rad, Angle.Degrees(-60), Angle.Degrees(210));
                    p.Stroke();
                    var tip = c + new Vector2(Mathf.Cos(-60 * Mathf.Deg2Rad), Mathf.Sin(-60 * Mathf.Deg2Rad)) * rad;
                    p.BeginPath();
                    p.MoveTo(tip + new Vector2(-4.5f, -1f));
                    p.LineTo(tip + new Vector2(1.5f, -3.5f));
                    p.LineTo(tip + new Vector2(1f, 3f));
                    p.ClosePath();
                    p.Fill();
                    break;
                case Glyph.Close:
                    p.strokeColor = p.fillColor;
                    p.lineWidth = 1.6f;
                    p.BeginPath();
                    p.MoveTo(new Vector2(1, 1));
                    p.LineTo(new Vector2(w - 1, h - 1));
                    p.MoveTo(new Vector2(w - 1, 1));
                    p.LineTo(new Vector2(1, h - 1));
                    p.Stroke();
                    break;
                case Glyph.Plus:
                    p.FillRect(w / 2 - 0.9f, 1, 1.8f, h - 2, p.fillColor);
                    p.FillRect(1, h / 2 - 0.9f, w - 2, 1.8f, p.fillColor);
                    break;
                case Glyph.Duplicate:
                    Box(p, 0.7f, 3.5f, w - 4.2f, h - 4.2f);
                    Box(p, 3.5f, 0.7f, w - 4.2f, h - 4.2f);
                    break;
                case Glyph.Save:
                    // フロッピー：外枠・シャッター・ラベル
                    Box(p, 0.7f, 0.7f, w - 1.4f, h - 1.4f);
                    p.FillRect(3f, 0.7f, w - 6f, h * 0.3f, p.fillColor);
                    p.FillRect(2.5f, h * 0.58f, w - 5f, h * 0.42f - 1.2f, p.fillColor);
                    break;
                case Glyph.Trash:
                    Line(p, 0.5f, 2.5f, w - 0.5f, 2.5f);
                    p.FillRect(w * 0.35f, 0.3f, w * 0.3f, 1.4f, p.fillColor);
                    p.BeginPath();
                    p.MoveTo(new Vector2(1.8f, 3.5f));
                    p.LineTo(new Vector2(w - 1.8f, 3.5f));
                    p.LineTo(new Vector2(w - 2.8f, h - 0.7f));
                    p.LineTo(new Vector2(2.8f, h - 0.7f));
                    p.ClosePath();
                    p.Stroke();
                    Line(p, w / 2, 5.5f, w / 2, h - 2.5f);
                    break;
                case Glyph.Folder:
                    p.BeginPath();
                    p.MoveTo(new Vector2(0, 1.5f));
                    p.LineTo(new Vector2(w * 0.4f, 1.5f));
                    p.LineTo(new Vector2(w * 0.52f, 3.2f));
                    p.LineTo(new Vector2(w, 3.2f));
                    p.LineTo(new Vector2(w, h - 1));
                    p.LineTo(new Vector2(0, h - 1));
                    p.ClosePath();
                    p.Fill();
                    break;
                case Glyph.Reset:
                    // ↺：右上を空けた円弧、右端に上向きの矢じり
                    p.lineWidth = 1.6f;
                    p.BeginPath();
                    p.Arc(c, rad, Angle.Degrees(0), Angle.Degrees(270));
                    p.Stroke();
                    var rt = c + new Vector2(rad, 0);
                    p.BeginPath();
                    p.MoveTo(rt + new Vector2(-3f, 0.5f));
                    p.LineTo(rt + new Vector2(3f, 0.5f));
                    p.LineTo(rt + new Vector2(0, -3.5f));
                    p.ClosePath();
                    p.Fill();
                    break;
                case Glyph.Pencil:
                    p.lineWidth = 2.6f;
                    Line(p, w - 1.5f, 1.5f, 3.5f, h - 3.5f);
                    p.BeginPath();
                    p.MoveTo(new Vector2(0.5f, h - 0.5f));
                    p.LineTo(new Vector2(1.5f, h - 4.5f));
                    p.LineTo(new Vector2(4.5f, h - 1.5f));
                    p.ClosePath();
                    p.Fill();
                    break;
                case Glyph.Power:
                    p.lineWidth = 1.6f;
                    p.BeginPath();
                    p.Arc(c + new Vector2(0, 0.5f), rad, Angle.Degrees(-55), Angle.Degrees(235));
                    p.Stroke();
                    Line(p, w / 2, 0.3f, w / 2, h / 2);
                    break;
                case Glyph.Metronome:
                    p.BeginPath();
                    p.MoveTo(new Vector2(w * 0.32f, 0.7f));
                    p.LineTo(new Vector2(w * 0.68f, 0.7f));
                    p.LineTo(new Vector2(w - 1f, h - 0.7f));
                    p.LineTo(new Vector2(1f, h - 0.7f));
                    p.ClosePath();
                    p.Stroke();
                    Line(p, w / 2, h - 2.5f, w * 0.85f, 1.5f);
                    break;
                case Glyph.CountIn:
                    // 1 小節ぶんの拍（頭だけ高い）
                    for (int i = 0; i < 4; i++)
                    {
                        float bw = (w - 1) / 4f;
                        float top = i == 0 ? 0.5f : h * 0.45f;
                        p.FillRect(0.5f + i * bw, top, bw - 1.3f, h - 0.5f - top, p.fillColor);
                    }
                    break;
                case Glyph.Follow:
                    // 再生位置の線と、付いていく向きの三角
                    p.FillRect(1f, 0, 1.6f, h, p.fillColor);
                    Tri(p, 4.5f, h * 0.18f, w, h * 0.82f);
                    break;
                case Glyph.PanelLeft:
                case Glyph.PanelTop:
                case Glyph.PanelBottom:
                case Glyph.PanelRight:
                    Box(p, 0.7f, 0.7f, w - 1.4f, h - 1.4f);
                    float pw = (w - 1.4f) * 0.38f, ph = (h - 1.4f) * 0.38f;
                    if (glyph == Glyph.PanelLeft) p.FillRect(0.7f, 0.7f, pw, h - 1.4f, p.fillColor);
                    else if (glyph == Glyph.PanelRight) p.FillRect(w - 0.7f - pw, 0.7f, pw, h - 1.4f, p.fillColor);
                    else if (glyph == Glyph.PanelTop) p.FillRect(0.7f, 0.7f, w - 1.4f, ph, p.fillColor);
                    else p.FillRect(0.7f, h - 0.7f - ph, w - 1.4f, ph, p.fillColor);
                    break;
                case Glyph.Menu:
                    for (int i = 0; i < 3; i++) p.FillRect(0, h * (0.15f + i * 0.3f), w, 1.6f, p.fillColor);
                    break;
                case Glyph.PulseWave:
                    Wave(p, w, h, 0f, 0f, 0.25f, 0.25f, 1f, 0.25f, 1f, 0f, 0.5f, 0f, 0.5f, 1f, 0.75f, 1f, 0.75f, 0f, 1f, 0f);
                    break;
                case Glyph.TriangleWave:
                    Wave(p, w, h, 0f, 0.5f, 0.125f, 0f, 0.375f, 1f, 0.625f, 0f, 0.875f, 1f, 1f, 0.5f);
                    break;
                case Glyph.NoiseWave:
                    Wave(p, w, h, 0f, 0.5f, 0.1f, 0.1f, 0.2f, 0.8f, 0.3f, 0.3f, 0.4f, 1f, 0.5f, 0f, 0.6f, 0.65f, 0.7f, 0.2f, 0.8f, 0.9f, 0.9f, 0.35f, 1f, 0.6f);
                    break;
                case Glyph.SawWave:
                    Wave(p, w, h, 0f, 1f, 0.5f, 0f, 0.5f, 1f, 1f, 0f, 1f, 1f);
                    break;
                case Glyph.TableWave:
                    Wave(p, w, h, 0f, 0.5f, 0.15f, 0.5f, 0.15f, 0.1f, 0.35f, 0.1f, 0.35f, 0.3f, 0.5f, 0.3f, 0.5f, 0.9f, 0.7f, 0.9f, 0.7f, 0.6f, 0.85f, 0.6f, 0.85f, 0.5f, 1f, 0.5f);
                    break;
                case Glyph.SampleWave:
                    Wave(p, w, h, 0f, 0.5f, 0.1f, 0f, 0.2f, 1f, 0.3f, 0.15f, 0.4f, 0.85f, 0.5f, 0.3f, 0.6f, 0.7f, 0.7f, 0.4f, 0.8f, 0.6f, 1f, 0.5f);
                    break;
            }
        }

        /// <summary>0..1 の (x, y) の折れ線（y は上が 0）を線で描く。</summary>
        static void Wave(Painter2D p, float w, float h, params float[] xy)
        {
            const float pad = 1f;
            p.strokeColor = p.fillColor;
            p.lineWidth = 1.5f;
            p.lineJoin = LineJoin.Miter;
            p.BeginPath();
            for (int i = 0; i + 1 < xy.Length; i += 2)
            {
                var pt = new Vector2(pad + xy[i] * (w - 2 * pad), pad + xy[i + 1] * (h - 2 * pad));
                if (i == 0) p.MoveTo(pt);
                else p.LineTo(pt);
            }
            p.Stroke();
        }

        static void Box(Painter2D p, float x, float y, float w, float h)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + w, y));
            p.LineTo(new Vector2(x + w, y + h));
            p.LineTo(new Vector2(x, y + h));
            p.ClosePath();
            p.Stroke();
        }

        static void Line(Painter2D p, float x0, float y0, float x1, float y1)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x0, y0));
            p.LineTo(new Vector2(x1, y1));
            p.Stroke();
        }

        static void Tri(Painter2D p, float x0, float y0, float x1, float y1)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x0, y0));
            p.LineTo(new Vector2(x1, (y0 + y1) / 2));
            p.LineTo(new Vector2(x0, y1));
            p.ClosePath();
            p.Fill();
        }
    }
}
