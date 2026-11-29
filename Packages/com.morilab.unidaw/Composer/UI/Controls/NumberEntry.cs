using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 数値表示のラベルをクリックするとその場で入力欄に変わる（Enter / フォーカスを外すと確定、Esc で取り消し）。
    /// ミキサーのノブ・フェーダーの値表示で使う。
    /// </summary>
    public sealed class NumberEntry
    {
        readonly Label label;
        readonly TextField input;
        readonly Func<string> current;
        readonly Func<string, float?> parse;
        readonly Action<float> apply;
        bool cancel;

        public bool Editing { get; private set; }

        public NumberEntry(Label label, Func<string> current, Func<string, float?> parse, Action<float> apply)
        {
            this.label = label;
            this.current = current;
            this.parse = parse;
            this.apply = apply;
            label.AddToClassList("cd-entry-link");
            input = new TextField { isDelayed = false };
            input.AddToClassList("cd-entry-input");
            input.style.display = DisplayStyle.None;
            label.parent.Insert(label.parent.IndexOf(label) + 1, input);

            label.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || Editing) return;
                Begin();
                e.StopPropagation();
            });
            input.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { End(true); e.StopPropagation(); }
                else if (e.keyCode == KeyCode.Escape) { End(false); e.StopPropagation(); }
            }, TrickleDown.TrickleDown);
            input.RegisterCallback<FocusOutEvent>(_ => End(!cancel));
        }

        void Begin()
        {
            Editing = true;
            cancel = false;
            input.SetValueWithoutNotify(current());
            label.style.display = DisplayStyle.None;
            input.style.display = DisplayStyle.Flex;
            input.schedule.Execute(() => { input.Focus(); input.SelectAll(); });
        }

        void End(bool ok)
        {
            if (!Editing) return;
            Editing = false;
            cancel = !ok;
            input.style.display = DisplayStyle.None;
            label.style.display = DisplayStyle.Flex;
            if (ok && parse(input.value.Trim()) is float v) apply(v);
        }

        /// <summary>"+3.5" "-2 dB" "50%" などから数値を取り出す（単位・空白は無視、全角も可）。</summary>
        public static float? ParseNumber(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            s = s.Normalize(System.Text.NormalizationForm.FormKC).Replace(',', '.').Replace('−', '-');
            int end = 0;
            while (end < s.Length && ("+-.0123456789".IndexOf(s[end]) >= 0 || char.IsWhiteSpace(s[end]))) end++;
            string num = s.Substring(0, end).Replace(" ", "");
            return float.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : (float?)null;
        }

        /// <summary>パン："C" / "L32" / "R64" / "-32"（-64〜64）→ -1〜1。</summary>
        public static float? ParsePan(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            s = s.Normalize(System.Text.NormalizationForm.FormKC).Trim().ToUpperInvariant();
            if (s == "C") return 0f;
            float sign = 1f;
            if (s.StartsWith("L")) { sign = -1f; s = s.Substring(1); }
            else if (s.StartsWith("R")) s = s.Substring(1);
            return ParseNumber(s) is float v ? Mathf.Clamp(sign * v / 64f, -1f, 1f) : (float?)null;
        }
    }
}
