using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>カーソルのチャンネルで使うインストゥルメントの選択（詳しい編集は下ゾーンの楽器エディタ）。</summary>
    public sealed class InstrumentPanel : VisualElement
    {
        readonly ComposerContext ctx;
        readonly DropdownField dropdown;

        public InstrumentPanel(ComposerContext ctx)
        {
            this.ctx = ctx;
            var s = ctx.Session;
            Add(ComposerContext.Title("Instrument"));

            dropdown = new DropdownField("Channel Inst") { tooltip = Loc.T("カーソルのあるチャンネルで入力に使うインストゥルメント", "Instrument used for input on the cursor channel") };
            dropdown.RegisterValueChangedCallback(_ => s.SetChannelInstrument(ctx.State.cursorCh, dropdown.index));
            Add(dropdown);

            Add(ComposerContext.ButtonRow(
                new Button(() => s.ShowLowerTab(LowerTab.Instrument)) { text = "Edit…", tooltip = Loc.T("楽器エディタを開く", "Open the instrument editor") },
                new Button(() => s.AddInstrument(false)) { text = "New", tooltip = Loc.T("楽器を追加", "Add an instrument") },
                new Button(s.Audition) { text = "▶", tooltip = Loc.T("選択中の楽器を試聴", "Preview the selected instrument") }));
        }

        public void Refresh()
        {
            var song = ctx.State.song;
            if (song == null) return;
            var names = song.instruments.Select((ins, i) => $"{i:X2} {ins.name}").ToList();
            dropdown.choices = names;
            int ci = Mathf.Clamp(ctx.Session.ChannelInstrument(ctx.State.cursorCh), 0, Math.Max(0, names.Count - 1));
            if (names.Count > 0) dropdown.SetValueWithoutNotify(names[ci]);
        }
    }
}
