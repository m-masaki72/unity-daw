using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// ツールバー液晶の BPM をその場で編集する：クリックで数値入力（Enter / フォーカスを外すと確定、Esc で取り消し）、
    /// ホイールで ±1（Shift で ±10、Ctrl で ±0.1）。
    /// </summary>
    public sealed class BpmEditor
    {
        readonly ComposerContext ctx;
        readonly Label value;
        readonly TextField input;
        bool cancel;

        public bool Editing { get; private set; }

        public BpmEditor(ComposerContext ctx, Label value)
        {
            this.ctx = ctx;
            this.value = value;
            var field = value.parent;
            field.AddToClassList("cd-lcd-link");
            field.tooltip = Loc.T("クリックで BPM を入力（Enter で確定・Esc で取り消し）。ホイールで ±1、Shift+ホイールで ±10、Ctrl+ホイールで ±0.1",
                "Click to type the BPM (Enter applies, Esc cancels). Wheel ±1, Shift+wheel ±10, Ctrl+wheel ±0.1");

            input = new TextField { isDelayed = false };
            input.AddToClassList("cd-lcd-input");
            input.style.display = DisplayStyle.None;
            field.Add(input);

            field.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || Editing || ctx.State.song == null) return;
                Begin();
                e.StopPropagation();
            });
            field.RegisterCallback<WheelEvent>(e =>
            {
                var song = ctx.State.song;
                if (song == null || Editing) return;
                float step = e.shiftKey ? 10f : e.ctrlKey || e.commandKey ? 0.1f : 1f;
                float dir = e.delta.y < 0 ? 1f : -1f;
                ctx.Session.SetBpm(Mathf.Round((song.bpm + dir * step) * 10f) / 10f);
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
            input.SetValueWithoutNotify(ctx.State.song.bpm.ToString("0.#", CultureInfo.InvariantCulture));
            value.style.display = DisplayStyle.None;
            input.style.display = DisplayStyle.Flex;
            input.schedule.Execute(() => { input.Focus(); input.SelectAll(); });
        }

        void End(bool apply)
        {
            if (!Editing) return;
            Editing = false;
            cancel = !apply;
            string text = input.value.Trim().Replace(',', '.');
            input.style.display = DisplayStyle.None;
            value.style.display = DisplayStyle.Flex;
            if (apply && ctx.State.song != null && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float bpm) && bpm > 0)
                ctx.Session.SetBpm(bpm);
            else ctx.Session.NotifyChanged();
            ctx.FocusMain();
        }
    }
}
