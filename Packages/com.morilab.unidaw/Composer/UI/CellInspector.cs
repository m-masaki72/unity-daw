using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>カーソル位置のセルの全項目（パラメータロック・条件・トラック長）を編集する。</summary>
    public sealed class CellInspector : VisualElement
    {
        const string FxCheatSheet =
            "0xy Arp / 1xx↑ 2xx↓ Slide / 3xx Porta\n4xy Vibrato / Axy VolSlide / Vxx Duty\nFxx Speed(<20)・BPM / Sxx NoteCut";

        readonly ComposerContext ctx;
        readonly Label title, fxHelp;
        readonly TextField noteField, instField, volField, fx1Field, fx2Field;
        readonly IntegerField condAField, condBField, trackLenField;
        readonly SliderInt probField;

        public CellInspector(ComposerContext ctx)
        {
            this.ctx = ctx;
            var s = ctx.Session;

            title = ComposerContext.Title("");
            Add(title);

            noteField = new TextField("Note") { isDelayed = true, tooltip = Loc.T("C-4 / C#5 / === (オフ) / --- (空)。ノイズは 0-#〜F-#", "C-4 / C#5 / === (off) / --- (empty). Noise is 0-# to F-#") };
            noteField.RegisterValueChangedCallback(e =>
            {
                if (NoteText.TryParse(e.newValue, ctx.State.Kind(ctx.State.cursorCh), out int n)) s.ModifyCell("Edit Note", (ref Cell c) => c.note = n);
                else Refresh();
            });
            Add(noteField);
            instField = HexField("Instrument", 0xFF, Loc.T("16 進（トラッカーと同じ）。空 = 変更なし", "Hex (as in the tracker). Empty = no change"),
                (ref Cell c, int v) => c.instrument = v);
            volField = HexField("Volume", 0xF, Loc.T("16 進 0〜F。空 = 既定（パラメータロック解除）", "Hex 0-F. Empty = default (clears the lock)"),
                (ref Cell c, int v) => c.volume = v);
            fx1Field = FxField("Fx 1", (ref Cell c, Fx fx) => c.fx1 = fx);
            fx2Field = FxField("Fx 2", (ref Cell c, Fx fx) => c.fx2 = fx);
            probField = new SliderInt("Probability", 0, 100) { showInputField = true, tooltip = Loc.T("発音確率（%）", "Chance to play (%)") };
            probField.RegisterValueChangedCallback(e => s.ModifyCell("Edit Probability", (ref Cell c) => c.probability = e.newValue));
            Add(probField);

            var condRow = new VisualElement();
            condRow.AddToClassList("cd-condrow");
            condAField = new IntegerField("Cond A:B") { isDelayed = true, tooltip = Loc.T("条件：B 回に 1 回、A 回目だけ鳴らす（B ≤ 1 で無効）", "Condition: play only on pass A of every B (off when B ≤ 1)") };
            condBField = new IntegerField { isDelayed = true };
            condAField.RegisterValueChangedCallback(e => s.ModifyCell("Edit Condition", (ref Cell c) => c.condA = Mathf.Clamp(e.newValue, 0, 16)));
            condBField.RegisterValueChangedCallback(e => s.ModifyCell("Edit Condition", (ref Cell c) => c.condB = Mathf.Clamp(e.newValue, 0, 16)));
            condAField.AddToClassList("cd-cond-a");
            condRow.Add(condAField);
            condRow.Add(condBField);
            Add(condRow);

            trackLenField = new IntegerField("Loop") { isDelayed = true, tooltip = Loc.T("トラック長：このチャンネルのループ長（0 = パターン長）", "Track length: loop length of this channel (0 = pattern length)") };
            trackLenField.RegisterValueChangedCallback(e => s.SetTrackLength(ctx.State.cursorCh, e.newValue));
            Add(trackLenField);

            Add(ComposerContext.ButtonRow(
                new Button(ctx.Cells.ClearCell) { text = "Clear Cell", tooltip = Loc.T("カーソル位置のセルを空にする", "Clear the cell at the cursor") },
                new Button(ctx.Cells.ClearLocks) { text = "Clear Locks", tooltip = Loc.T("ノートは残し、音量・エフェクト・確率・条件を消す", "Keep the note, clear volume, effects, chance and condition") }));

            fxHelp = new Label();
            fxHelp.AddToClassList("cd-help");
            Add(fxHelp);
        }

        delegate void FxAssign(ref Cell c, Fx fx);
        delegate void IntAssign(ref Cell c, int v);

        /// <summary>16 進の数値欄。空・「-」で -1（未設定）。</summary>
        TextField HexField(string label, int max, string tip, IntAssign assign)
        {
            var f = new TextField(label) { isDelayed = true, tooltip = tip };
            f.RegisterValueChangedCallback(e =>
            {
                string t = e.newValue.Trim().TrimStart('-');
                if (t.Length == 0) ctx.Session.ModifyCell("Edit " + label, (ref Cell c) => assign(ref c, -1));
                else if (int.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out int v)) ctx.Session.ModifyCell("Edit " + label, (ref Cell c) => assign(ref c, Mathf.Clamp(v, 0, max)));
                else Refresh();
            });
            Add(f);
            return f;
        }

        static string Hex(int v, int digits) => v < 0 ? new string('-', digits) : v.ToString(digits == 1 ? "X1" : "X2");

        TextField FxField(string label, FxAssign assign)
        {
            var f = new TextField(label) { isDelayed = true };
            f.RegisterValueChangedCallback(e =>
            {
                if (FxText.TryParse(e.newValue, out var fx)) ctx.Session.ModifyCell("Edit Fx", (ref Cell c) => assign(ref c, fx));
                else Refresh();
            });
            Add(f);
            return f;
        }

        static string Describe(Fx fx) => fx.IsEmpty ? "" : $"{FxText.Format(fx)} = {FxText.Describe(fx.type)}\n";

        public void Refresh()
        {
            var st = ctx.State;
            var p = st.CurrentPattern;
            if (p == null) return;
            int ch = st.cursorCh;
            var c = st.CursorCell;
            title.text = $"Cell  {ctx.State.ChannelName(ch)}  Row {st.cursorRow:X2}";
            noteField.SyncValue(NoteText.Format(c.note, ctx.State.Kind(ch)));
            instField.SyncValue(Hex(c.instrument, 2));
            volField.SyncValue(Hex(c.volume, 1));
            fx1Field.SyncValue(FxText.Format(c.fx1));
            fx2Field.SyncValue(FxText.Format(c.fx2));
            probField.SetValueWithoutNotify(c.probability);
            condAField.SetValueWithoutNotify(c.condA);
            condBField.SetValueWithoutNotify(c.condB);
            trackLenField.SetValueWithoutNotify(p.tracks[ch].length);
            fxHelp.text = Describe(c.fx1) + Describe(c.fx2) + FxCheatSheet;
        }
    }
}
