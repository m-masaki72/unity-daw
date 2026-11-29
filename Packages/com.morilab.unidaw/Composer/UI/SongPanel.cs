using System;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>右パネルの「Song」欄：テンポ（BPM / Rows/Beat / Speed）とキー・スケール。曲全体の設定はここに集める。</summary>
    public sealed class SongPanel : VisualElement
    {
        readonly ComposerContext ctx;
        readonly FloatField bpmField;
        readonly IntegerField rpbField, speedField;
        readonly MenuChip rootChip, modeChip;
        readonly ToggleChip hardwareChip;

        public SongPanel(ComposerContext ctx)
        {
            this.ctx = ctx;
            var s = ctx.Session;
            AddToClassList("cd-songpanel");
            Add(ComposerContext.Title("Song"));

            bpmField = new FloatField("BPM") { isDelayed = true, tooltip = Loc.T("テンポ（20〜400）", "Tempo (20-400)") };
            bpmField.RegisterValueChangedCallback(e => s.SetBpm(e.newValue));
            Add(bpmField);
            rpbField = new IntegerField("Rows/Beat") { isDelayed = true, tooltip = Loc.T("1 拍あたりの行数（1〜16）", "Rows per beat (1-16)") };
            rpbField.RegisterValueChangedCallback(e => s.SetRowsPerBeat(e.newValue));
            Add(rpbField);
            speedField = new IntegerField("Speed") { isDelayed = true, tooltip = Loc.T("1 行あたりの tick 数（エフェクトの細かさ、1〜31）", "Ticks per row (effect resolution, 1-31)") };
            speedField.RegisterValueChangedCallback(e => s.SetSpeed(e.newValue));
            Add(speedField);

            var keyRow = new VisualElement();
            keyRow.style.flexDirection = FlexDirection.Row;
            keyRow.style.alignItems = Align.Center;
            var cap = new Label("Key");
            cap.AddToClassList("cd-songpanel-cap");
            keyRow.Add(cap);
            var A = ctx.Assist;
            rootChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Scale.RootNames, A.Key.root, i => A.SetKey(i, A.Key.IsChromatic ? ScaleMode.Major : A.Key.mode)), Loc.T("主音", "Key root"));
            modeChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Scale.ModeNames, (int)A.Key.mode, i => A.SetKey(A.Key.root, (ScaleMode)i)), Loc.T("スケール（Chromatic = 指定なし）", "Scale (Chromatic = none)"));
            keyRow.Add(rootChip);
            keyRow.Add(modeChip);
            Add(keyRow);

            hardwareChip = new ToggleChip(Loc.T("FC 実機準拠", "FC hardware"), s.SetHardwareAccurate,
                Loc.T("オン：音程を実機の周期レジスタ（11 ビット）に、音量を 4 ビットに丸め、実機の DAC の鳴り方にする。三角波は音量を持たず鳴るか無音か。実機と同じく、矩形波の約 12 kHz より上は鳴らず、低い音はレジスタの下限（矩形波 約 55 Hz・三角波 約 27 Hz）で頭打ち",
                    "On: round pitch to the real 11-bit period register and volume to 4 bits, and use the real DAC response. Triangle has no volume (on or off). As on the hardware, pulse above ~12 kHz is silent and low notes stop at the register limit (pulse ~55 Hz, triangle ~27 Hz)"));
            Add(hardwareChip);
        }

        public void Refresh()
        {
            var song = ctx.State.song;
            if (song == null) return;
            bpmField.SetValueWithoutNotify(song.bpm);
            rpbField.SetValueWithoutNotify(song.rowsPerBeat);
            speedField.SetValueWithoutNotify(song.speed);
            var key = song.Key;
            rootChip.Text = key.IsChromatic ? "—" : Scale.RootNames[key.root];
            modeChip.Text = Scale.ModeNames[(int)key.mode];
            hardwareChip.Value = song.hardwareAccurate;
        }
    }
}
