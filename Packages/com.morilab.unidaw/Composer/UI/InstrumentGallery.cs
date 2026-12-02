using UnityEngine;

namespace UniDAW.Composer
{
    /// <summary>
    /// 楽器の＋ボタンのメニュー：空の楽器・複製・ひな形（内蔵プリセットと保存したプリセットを分類ごと）から曲に足す。
    /// 足した楽器は入力に使う楽器になり、すぐ試聴する。
    /// </summary>
    public static class InstrumentGallery
    {
        public static void Show(ComposerContext ctx, Rect worldRect)
        {
            var s = ctx.Session;
            if (ctx.State.song == null) return;
            var m = ctx.NewMenu();
            m.AddItem(Loc.T("空の楽器", "Blank instrument"), false, () => s.AddInstrument(false));
            m.Item(Loc.T("選択中の楽器を複製", "Duplicate the selected instrument"), s.CursorInstrument != null, () => s.AddInstrument(true));
            m.AddSeparator("");
            foreach (var p in InstrumentPresets.All())
            {
                var preset = p;
                if (preset?.instrument == null) continue;
                string cat = preset.user ? Loc.T("保存した楽器", "Saved") : preset.category;
                m.AddItem(Loc.T("ひな形", "Templates") + "/" + cat.Replace("/", " ") + "/" + preset.Name.Replace("/", " "), false, () =>
                {
                    s.AddInstrumentFrom(preset.instrument);
                    s.Audition();
                });
            }
            m.DropDown(worldRect);
        }
    }
}
