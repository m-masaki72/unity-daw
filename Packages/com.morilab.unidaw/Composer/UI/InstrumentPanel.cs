using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// カーソル位置で鳴る楽器（選び直すとそこに変化点を置く）と、編集・ノイズ入力に使う楽器の選択（詳しい編集は下ゾーンの楽器エディタ）。
    /// 今のパターンが順序表の複数箇所で使われていれば、楽器の変更が他の出現にも効くことを知らせ、その場で複製できる。
    /// </summary>
    public sealed class InstrumentPanel : VisualElement
    {
        readonly ComposerContext ctx;
        readonly DropdownField dropdown;
        readonly DropdownField here;
        readonly VisualElement shared;
        readonly Label sharedText;

        public InstrumentPanel(ComposerContext ctx)
        {
            this.ctx = ctx;
            var s = ctx.Session;
            Add(ComposerContext.Title("Instrument"));

            here = new DropdownField(Loc.T("ここの楽器", "Here")) { tooltip = Loc.T("カーソル位置で鳴る楽器。選び直すとカーソルに変化点を置き、次の変化点までがその楽器になる", "Instrument sounding at the cursor. Picking another one puts a change point at the cursor, up to the next change point") };
            here.RegisterValueChangedCallback(_ => { if (here.index >= 0) ctx.Instruments.SetHere(here.index); });
            Add(here);

            dropdown = new DropdownField(Loc.T("編集する楽器", "Edit")) { tooltip = Loc.T("楽器エディタで編集する楽器（ノイズのノート入力にも使う）", "Instrument shown in the instrument editor (also used for noise note input)") };
            dropdown.RegisterValueChangedCallback(_ => s.SetChannelInstrument(ctx.State.cursorCh, dropdown.index));
            Add(dropdown);

            shared = new VisualElement();
            shared.style.flexDirection = FlexDirection.Row;
            shared.style.alignItems = Align.Center;
            sharedText = new Label();
            sharedText.AddToClassList("cd-shared-badge");
            shared.Add(sharedText);
            shared.Add(new Button(() => ctx.Order.MakeUnique(ctx.State.orderIndex))
            {
                text = Loc.T("ここだけ複製", "Make unique"),
                tooltip = Loc.T("順序表のこのエントリのパターンを複製して、ここだけ別の楽器にできるようにする", "Copy this order entry's pattern so its instruments can differ here only"),
            });
            Add(shared);

            IconButton addButton = null;
            addButton = IconButton.Mini(Glyph.Plus, () => InstrumentGallery.Show(ctx, addButton.worldBound),
                Loc.T("楽器を追加：空の楽器・複製・ひな形（分類ごとのプリセット）から選ぶ", "Add an instrument: blank, duplicate or a template (presets by category)"));
            Add(ComposerContext.ButtonRow(
                IconButton.Mini(Glyph.Pencil, () => s.ShowLowerTab(LowerTab.Instrument), Loc.T("楽器エディタを開く", "Open the instrument editor")),
                addButton,
                IconButton.Mini(Glyph.Play, s.Audition, Loc.T("試聴：選択中の楽器を鳴らす", "Audition the selected instrument")),
                new Button(ShowReplaceMenu) { text = Loc.T("差し替え…", "Replace…"), tooltip = Loc.T("編集する楽器を、曲全体（または今のパターン）で別の楽器へ一括で差し替える", "Replace the edited instrument with another one across the song (or this pattern)") },
                new Button(ctx.Instruments.Tidy) { text = Loc.T("整理", "Tidy"), tooltip = Loc.T("直前と同じ楽器の変化点（薄い斜体の表示）を曲全体から消す。音は変わらない", "Remove instrument changes that repeat the previous instrument (shown faint and italic) across the song. The sound does not change") }));
        }

        void ShowReplaceMenu()
        {
            var song = ctx.State.song;
            if (song == null) return;
            int from = ctx.Session.ChannelInstrument(ctx.State.cursorCh);
            var m = ctx.NewMenu();
            for (int i = 0; i < song.instruments.Count; i++)
            {
                if (i == from) continue;
                int to = i;
                string label = $"{i:X2} {song.instruments[i].name}".Replace("/", " ");
                m.AddItem(Loc.T("曲全体", "Whole song") + "/" + label, false, () => ctx.Instruments.Replace(from, to, true));
                m.AddItem(Loc.T("このパターン", "This pattern") + "/" + label, false, () => ctx.Instruments.Replace(from, to, false));
            }
            m.DropDown(worldBound);
        }

        public void Refresh()
        {
            var song = ctx.State.song;
            if (song == null) return;
            var names = song.instruments.Select((ins, i) => $"{i:X2} {ins.name}").ToList();
            dropdown.choices = names;
            here.choices = names;
            int ci = Mathf.Clamp(ctx.Session.ChannelInstrument(ctx.State.cursorCh), 0, Math.Max(0, names.Count - 1));
            if (names.Count > 0) dropdown.SetValueWithoutNotify(names[ci]);
            int ch = ctx.State.cursorCh;
            var p = ctx.Session.CurrentPattern;
            int at = p != null ? InstrumentPlace.SoundingAt(p, ch, p.CellIndex(ch, ctx.State.cursorRow)) : -1;
            here.SetValueWithoutNotify(at >= 0 && at < names.Count ? names[at] : "--");
            here.SetEnabled(!InstrumentPlace.Exempt(song.Kind(ch)));
            int n = ctx.Instruments.SharedCount();
            shared.style.display = n > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            sharedText.text = Loc.T($"共有 ×{n}", $"Shared ×{n}");
            sharedText.tooltip = Loc.T($"この楽器は {n} か所で使われている。楽器の変更はすべてに効く（ここだけ変えるなら「ここだけ複製」）", $"This instrument is used in {n} places. Changes affect all of them (use Make unique to change only this one)");
        }
    }
}
