using System;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 右ゾーンの Tools タブ：Claude を使わない入力の道具（スケール補正 / コード進行から伴奏生成 / メロディの続きの提案）。
    /// キー（主音・スケール）は Inspector タブの Song で決める。操作はすべて <see cref="AssistCommands"/> に渡す。
    /// </summary>
    public sealed class ToolsPanel : VisualElement
    {
        readonly ComposerContext ctx;
        readonly MenuChip bassChip, chordChip, drumChip;
        readonly ToggleChip fillChip;
        readonly TextField chordField;
        readonly Label chordInfo, scaleInfo;
        readonly NumberBox rowsBox, tempBox;
        readonly Button rerollButton;

        AssistCommands A => ctx.Assist;

        public ToolsPanel(ComposerContext ctx)
        {
            this.ctx = ctx;
            AddToClassList("cd-assist");

            // ---- スケール補正（キーは Inspector タブの Song で選ぶ）
            var key = Section("Scale");
            scaleInfo = Info();
            key.Add(scaleInfo);
            key.Add(ComposerContext.ButtonRow(
                new Button(() => { A.ConformToScale(false); ctx.FocusMain(); }) { text = "Conform", tooltip = Loc.T("ピアノロールの選択（なければカーソルのチャンネル）のスケール外の音を最寄りの音へ", "Move out-of-scale notes in the piano roll selection (or the cursor channel) to the nearest scale note") },
                new Button(() => { A.ConformToScale(true); ctx.FocusMain(); }) { text = "Whole Pattern", tooltip = Loc.T("パターンの全チャンネル（ノイズ以外）をスケールに合わせる", "Fit every channel of the pattern (except noise) to the scale") }));

            // ---- コード・伴奏
            var acc = Section(Loc.T("Chords → 伴奏", "Chords → Backing"));
            chordField = new TextField { isDelayed = true, tooltip = Loc.T("コード進行（パターンに均等割り付け）。例: C G Am F / I V vi IV / Dm7 G7 Cmaj7 %  （% = 直前の繰り返し）", "Chord progression (spread evenly over the pattern). e.g. C G Am F / I V vi IV / Dm7 G7 Cmaj7 %  (% = repeat previous)") };
            chordField.AddToClassList("cd-assist-chords");
            chordField.RegisterValueChangedCallback(e => A.SetChords(e.newValue));
            acc.Add(chordField);
            var partRow = Row(acc);
            bassChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Accompaniment.BassNames, (int)ctx.State.assistBass, i => A.SetBassStyle((BassStyle)i)), Loc.T("ベース（役割がベースのチャンネル）", "Bass (the channel with the bass role)"));
            chordChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Accompaniment.ChordNames, (int)ctx.State.assistChord, i => A.SetChordStyle((ChordStyle)i)), Loc.T("和音（役割が伴奏、無ければサブのチャンネル）", "Chords (the backing channel, or the sub channel)"));
            drumChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Accompaniment.DrumNames, (int)ctx.State.assistDrums, i => A.SetDrumStyle((DrumStyle)i)), Loc.T("ドラム（役割がリズムのノイズチャンネル）", "Drums (the noise channel with the rhythm role)"));
            fillChip = new ToggleChip("Fill", A.SetFill, Loc.T("最後の 1 拍をスネアのフィルに", "Turn the last beat into a snare fill"));
            partRow.Add(bassChip);
            partRow.Add(chordChip);
            partRow.Add(drumChip);
            partRow.Add(fillChip);
            acc.Add(ComposerContext.ButtonRow(
                new Button(() => { A.GenerateAccompaniment(); ctx.FocusMain(); }) { text = Loc.T("伴奏を生成", "Generate Backing"), tooltip = Loc.T("伴奏・ベース・リズムの役割のチャンネルを作り直す（「なし」のパートはそのまま。Ctrl+Z で戻せます）", "Rewrite the backing, bass and rhythm channels (parts set to None are kept; Ctrl+Z undoes)") }));
            chordInfo = Info();
            acc.Add(chordInfo);

            // ---- メロディ
            var mel = Section("Melody");
            var melRow = Row(mel);
            rowsBox = new NumberBox("Rows", 1, Pattern.MaxRows, 1, "0", v => A.SetRows((int)v), Loc.T("提案する長さ（行）", "Length to suggest (rows)"));
            tempBox = new NumberBox(Loc.T("ばらつき", "Variety"), 0.2f, 2f, 0.1f, "0.0", A.SetTemperature, Loc.T("小さいほど曲の傾向どおり、大きいほど冒険", "Low follows the song closely, high takes more risks"));
            melRow.Add(rowsBox);
            melRow.Add(tempBox);
            rerollButton = new Button(() => { A.ContinueMelody(true); ctx.FocusMain(); }) { text = Loc.T("別案", "Reroll"), tooltip = Loc.T("直前の提案を作り直す", "Redo the last suggestion") };
            mel.Add(ComposerContext.ButtonRow(
                new Button(() => { A.ContinueMelody(false); ctx.FocusMain(); }) { text = Loc.T("続きを提案", "Continue"), tooltip = Loc.T("カーソルのチャンネルで、選択の直後（なければカーソル行）からメロディを提案。曲中のフレーズから学習します", "Suggest a melody on the cursor channel, after the selection (or from the cursor row). Learns from phrases in the song") },
                rerollButton));
            mel.Add(Info(Loc.T("曲の中のフレーズから音の動きとリズムを学びます。キーとコードを入れると、より音楽的になりますわ。", "Learns note movement and rhythm from phrases in the song. Setting a key and chords makes it more musical.")));
        }

        VisualElement Section(string title)
        {
            var sec = new VisualElement();
            sec.AddToClassList("cd-assist-sec");
            sec.Add(ComposerContext.Title(title));
            Add(sec);
            return sec;
        }

        static Label Info(string text = "") => ComposerContext.StyledLabel(text, "cd-assist-info");

        static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("cd-assist-row");
            parent.Add(row);
            return row;
        }

        public void Refresh()
        {
            var st = ctx.State;
            bool has = st.song != null && st.CurrentPattern != null;
            SetEnabled(has);
            var key = A.Key;
            scaleInfo.text = key.IsChromatic
                ? Loc.T("キー未指定（Chromatic）。Inspector タブの Song でキーを選ぶとスケール外の音を直せます", "No key (Chromatic). Pick a key under Song in the Inspector tab to fix out-of-scale notes")
                : Loc.T($"キー: {Scale.RootNames[key.root]} {Scale.ModeNames[(int)key.mode]}（Inspector タブの Song で変更）", $"Key: {Scale.RootNames[key.root]} {Scale.ModeNames[(int)key.mode]} (change under Song in the Inspector tab)");
            bassChip.Text = "Bass: " + Accompaniment.BassNames[(int)st.assistBass];
            chordChip.Text = "Chord: " + Accompaniment.ChordNames[(int)st.assistChord];
            drumChip.Text = "Drums: " + Accompaniment.DrumNames[(int)st.assistDrums];
            fillChip.Value = st.assistFill;
            rowsBox.SetValueWithoutNotify(st.assistRows);
            tempBox.SetValueWithoutNotify(st.assistTemperature);
            rerollButton.SetEnabled(A.CanReroll);
            if (!has) return;

            chordField.SyncValue(A.ChordText);
            var chords = A.Chords(out string error);
            chordInfo.text = error ?? (chords.Count == 0
                ? Loc.T("例: C G Am F / I V vi IV（ローマ数字はキー基準）", "e.g. C G Am F / I V vi IV (Roman numerals follow the key)")
                : Loc.T($"{chords.Count} コード × {Math.Max(1, st.CurrentPattern.length / chords.Count)} 行: ", $"{chords.Count} chords × {Math.Max(1, st.CurrentPattern.length / chords.Count)} rows: ") + string.Join(" ", chords.ConvertAll(c => c.Name)));
            chordInfo.EnableInClassList("error", error != null);
        }
    }
}
