using System.Collections.Generic;
using System.Text;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 編集エリアの上の楽器の帯：カーソルのチャンネルでこのパターンが使う楽器を色の丸と名前で並べる。
    /// カーソルの楽器は枠で示し、クリックでその楽器の音符だけ強調（もう一度で解除）、ダブルクリックで楽器エディタに開く。
    /// </summary>
    public sealed class InstrumentStrip : VisualElement
    {
        readonly ComposerContext ctx;
        readonly Label title, note;
        readonly VisualElement chips;
        readonly Button clear;
        string built;

        public InstrumentStrip(ComposerContext ctx)
        {
            this.ctx = ctx;
            AddToClassList("cd-inststrip");
            title = new Label();
            title.AddToClassList("cd-inststrip-title");
            Add(title);
            chips = new VisualElement();
            chips.AddToClassList("cd-inststrip-chips");
            Add(chips);
            note = new Label();
            note.AddToClassList("cd-inststrip-note");
            chips.Add(note);
            clear = new Button(() => { ctx.Session.FocusInstrument(-1); ctx.FocusMain(); })
            {
                text = Loc.T("強調を解除", "Clear highlight"),
                tooltip = Loc.T("楽器の強調を解除して、すべての音符を普通に表示", "Stop highlighting an instrument and show every note normally"),
            };
            clear.AddToClassList("cd-inststrip-clear");
            Add(clear);
        }

        public void Refresh()
        {
            var st = ctx.State;
            var song = st.song;
            var p = st.CurrentPattern;
            if (song == null || p == null) return;
            int ch = st.cursorCh;
            if (st.focusInstrument >= song.instruments.Count) st.focusInstrument = -1;
            int focus = st.focusInstrument;
            bool exempt = InstrumentPlace.Exempt(song.Kind(ch));
            var used = InstrumentUse.InTrack(song, p, ch);
            int here = exempt ? -1 : ctx.Session.InstrumentAt(ch, st.cursorRow);

            // 中身が変わったときだけ作り直す
            var key = new StringBuilder();
            key.Append(ch).Append('|').Append(here).Append('|').Append(focus).Append('|').Append(Loc.T("ja", "en"));
            foreach (var (k, n) in used)
            {
                var ins = song.GetInstrument(k);
                key.Append('|').Append(k).Append(':').Append(n).Append(':').Append(ins?.name).Append(':').Append(InstrumentColors.Of(song, ch, k));
            }
            if (here >= 0) key.Append("|h:").Append(song.GetInstrument(here)?.name);
            clear.style.display = focus >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (key.ToString() == built) return;
            built = key.ToString();

            title.text = Loc.T($"{st.ChannelName(ch)} の楽器", $"{st.ChannelName(ch)} instruments");
            for (int i = chips.childCount - 1; i >= 0; i--)
                if (chips[i] != note) chips.RemoveAt(i);
            note.style.display = DisplayStyle.None;
            if (exempt)
            {
                note.text = Loc.T("DPCM はサンプル番号で鳴らします", "DPCM plays by sample number");
                note.style.display = DisplayStyle.Flex;
                return;
            }
            foreach (var (k, n) in used) chips.Add(Chip(song, ch, k, n, k == here, focus));
            // カーソルの楽器がこのパターンの音符に無い（次に置く音の楽器）ときも出す
            if (here >= 0 && !used.Exists(x => x.instrument == here)) chips.Add(Chip(song, ch, here, 0, true, focus));
            if (chips.childCount == 1)
            {
                note.text = Loc.T("このパターンにはまだ音符がありません", "No notes in this pattern yet");
                note.style.display = DisplayStyle.Flex;
            }
        }

        VisualElement Chip(Song song, int ch, int k, int notes, bool here, int focus)
        {
            var ins = song.GetInstrument(k);
            var chip = new VisualElement();
            chip.AddToClassList("cd-inststrip-chip");
            chip.EnableInClassList("here", here);
            chip.EnableInClassList("focus", focus == k);
            chip.EnableInClassList("dimmed", focus >= 0 && focus != k);
            chip.EnableInClassList("input", notes == 0);
            var dot = new VisualElement();
            dot.AddToClassList("cd-inststrip-dot");
            dot.style.backgroundColor = InstrumentColors.Of(song, ch, k);
            chip.Add(dot);
            chip.Add(new Label($"{k:X2} {ins?.name}"));
            var count = new Label(notes > 0 ? $"×{notes}" : Loc.T("次に置く音", "next note"));
            count.AddToClassList("cd-inststrip-count");
            chip.Add(count);
            chip.tooltip = (here ? Loc.T("カーソルの位置で鳴る楽器。", "The instrument at the cursor. ") : "")
                           + Loc.T("クリック：この楽器の音符だけ強調（もう一度で解除。ほかのチャンネルでも効く）　ダブルクリック：楽器エディタで開く",
                               "Click: highlight only this instrument's notes (click again to clear; works across channels)   Double-click: open in the instrument editor");
            chip.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                if (e.clickCount == 2) ctx.Session.EditInstrument(ch, k);
                else ctx.Session.FocusInstrument(ctx.State.focusInstrument == k ? -1 : k);
                ctx.FocusMain();
                e.StopPropagation();
            });
            return chip;
        }
    }
}
