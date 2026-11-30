using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// ミキサー用の小さなノブ（名前・つまみ・値）。上下ドラッグ（Shift で微調整）・ホイールで変更、
    /// ダブルクリック / Ctrl+クリックで既定値、値の数字をクリックで直接入力。
    /// 既定値から動かしていると値が明るく光る（<c>moved</c> クラス）。
    /// </summary>
    public sealed class Knob : VisualElement
    {
        static readonly Color TrackColor = new Color(0.07f, 0.07f, 0.09f);
        static readonly Color ArcColor = new Color(0.45f, 0.62f, 1f);
        static readonly Color PointerColor = new Color(0.88f, 0.9f, 0.96f);
        const float StartDeg = 135f, SweepDeg = 270f, DragPixels = 120f, FineFactor = 0.1f;

        readonly VisualElement dial;
        readonly Label valueLabel;
        readonly NumberEntry entry;
        readonly bool bipolar;
        readonly float min, max, defaultValue, wheelStep;
        readonly Func<float, string> format;
        float value, startValue, startPointer;
        float? compare;
        bool dragging;

        public event Action<float> Dragged;
        public event Action<float, float> Committed;

        public Knob(string caption, float min, float max, float defaultValue, float wheelStep, Func<float, string> format,
            Func<string, float?> parse = null, bool bipolar = false)
        {
            this.min = min;
            this.max = max;
            this.defaultValue = defaultValue;
            this.wheelStep = wheelStep;
            this.format = format;
            this.bipolar = bipolar;
            value = defaultValue;
            AddToClassList("cd-knob");

            if (!string.IsNullOrEmpty(caption)) Add(ComposerContext.StyledLabel(caption, "cd-knob-cap"));
            dial = new VisualElement();
            dial.AddToClassList("cd-knob-dial");
            dial.generateVisualContent += Draw;
            dial.RegisterCallback<PointerDownEvent>(OnPointerDown);
            dial.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            dial.RegisterCallback<PointerUpEvent>(OnPointerUp);
            Add(dial);
            valueLabel = ComposerContext.StyledLabel("", "cd-knob-val");
            Add(valueLabel);
            entry = new NumberEntry(valueLabel, () => format(value), parse ?? NumberEntry.ParseNumber, v =>
            {
                float before = value;
                Show(v);
                if (before != value) Committed?.Invoke(before, value);
            });
            RegisterCallback<WheelEvent>(OnWheel);
            UpdateText();
        }

        /// <summary>ツールチップ（操作の説明を後ろに足す）。</summary>
        public string Tip
        {
            set => tooltip = value + "\n" + Loc.T("上下ドラッグ（Shift で微調整）・ホイールで変更\nダブルクリック / Ctrl+クリックで既定値、数字をクリックで入力",
                "Drag up/down (Shift for fine) or wheel to change\nDouble-click / Ctrl+click for default, click the number to type");
        }

        public float Value => value;
        public bool IsDragging => dragging || entry.Editing;

        public void SetValueWithoutNotify(float v)
        {
            if (IsDragging) return;
            Show(v);
        }

        /// <summary>
        /// 比べる相手の値（AI の差分）：つまみの外に橙の印を描き、値の文字を橙にして相手の値をツールチップに出す。
        /// 今の値とほぼ同じなら出さない。null で消す。caption は「前」「案」など。
        /// </summary>
        public void SetCompare(float? v, string caption = null)
        {
            if (v.HasValue && Mathf.Abs(v.Value - value) <= (max - min) * 0.002f) v = null;
            valueLabel.EnableInClassList("ai-diff", v.HasValue);
            valueLabel.tooltip = v.HasValue ? $"{caption} {format(v.Value)}" : null;
            if (v == compare) return;
            compare = v;
            dial.MarkDirtyRepaint();
        }

        void Show(float v)
        {
            v = Mathf.Clamp(v, min, max);
            if (v == value) return;
            value = v;
            dial.MarkDirtyRepaint();
            UpdateText();
        }

        void UpdateText()
        {
            string t = format(value);
            if (valueLabel.text != t) valueLabel.text = t;
            EnableInClassList("moved", Mathf.Abs(value - defaultValue) > (max - min) * 0.001f);
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            e.StopPropagation();
            if (e.clickCount >= 2 || e.actionKey || e.altKey)
            {
                float before = value;
                Show(defaultValue);
                if (before != value) Committed?.Invoke(before, value);
                return;
            }
            dragging = true;
            startValue = value;
            startPointer = e.position.y;
            dial.CapturePointer(e.pointerId);
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (!dragging || !dial.HasPointerCapture(e.pointerId)) return;
            float delta = (startPointer - e.position.y) / DragPixels * (max - min) * (e.shiftKey ? FineFactor : 1f);
            float before = value;
            Show(startValue + delta);
            if (value != before) Dragged?.Invoke(value);
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (!dragging) return;
            dragging = false;
            dial.ReleasePointer(e.pointerId);
            if (value != startValue) Committed?.Invoke(startValue, value);
        }

        void OnWheel(WheelEvent e)
        {
            if (IsDragging || e.delta.y == 0) return;
            e.StopPropagation();
            float before = value;
            Show(value - Mathf.Sign(e.delta.y) * wheelStep * (e.shiftKey ? FineFactor : 1f));
            if (value != before) Committed?.Invoke(before, value);
        }

        float AngleOf(float v) => StartDeg + (v - min) / (max - min) * SweepDeg;

        void Draw(MeshGenerationContext mgc)
        {
            var r = dial.contentRect;
            if (r.width < 4 || r.height < 4) return;
            var p = mgc.painter2D;
            var c = r.center;
            float rad = Mathf.Min(r.width, r.height) * 0.5f - 2.5f;
            p.lineWidth = 3f;
            p.lineCap = LineCap.Butt;
            p.strokeColor = TrackColor;
            p.BeginPath();
            p.Arc(c, rad, StartDeg, StartDeg + SweepDeg);
            p.Stroke();

            float a0 = AngleOf(bipolar ? Mathf.Clamp(0f, min, max) : min), a1 = AngleOf(value);
            if (Mathf.Abs(a1 - a0) > 0.5f)
            {
                p.strokeColor = ArcColor;
                p.BeginPath();
                p.Arc(c, rad, Mathf.Min(a0, a1), Mathf.Max(a0, a1));
                p.Stroke();
            }

            if (compare.HasValue)
            {
                float ca = AngleOf(Mathf.Clamp(compare.Value, min, max)) * Mathf.Deg2Rad;
                var cd = new Vector2(Mathf.Cos(ca), Mathf.Sin(ca));
                p.lineWidth = 2f;
                p.strokeColor = Fader.CompareColor;
                p.BeginPath();
                p.MoveTo(c + cd * (rad - 2.5f));
                p.LineTo(c + cd * (rad + 2.5f));
                p.Stroke();
            }

            float ang = a1 * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            p.lineWidth = 2f;
            p.strokeColor = PointerColor;
            p.BeginPath();
            p.MoveTo(c + dir * rad * 0.25f);
            p.LineTo(c + dir * (rad - 1f));
            p.Stroke();
        }
    }
}
