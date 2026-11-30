using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 楽器エディタ（下ゾーン）：左に楽器一覧、右にマクロ（Volume / Arp / Pitch / Duty）のグラフとテキスト。
    /// 編集対象はカーソルのチャンネルで入力に使う楽器（一覧のクリックで切り替え）。
    /// </summary>
    public sealed class InstrumentEditor : VisualElement
    {
        static readonly string[] MacroNames = { "Volume", "Arp", "Pitch", "Duty" };
        static string[] MacroHelp => Loc.English ? MacroHelpEn : MacroHelpJa;
        static readonly string[] MacroHelpJa =
        {
            "音量 0〜15。tick ごとに 1 つ進む",
            "半音オフセット（-24〜24）。| 0 4 7 で和音アルペジオ",
            "音程の微調整（1/16 半音、tick ごとに積み上がる）。正で上昇、負で下降",
            "デューティ 0〜3（12.5 / 25 / 50 / 75%）。VRC6 の矩形波は 0〜7（1/16〜8/16）。ノイズは 1 で短周期、三角波・波形メモリ・ノコギリ波は無効",
        };
        static readonly string[] MacroHelpEn = { "Volume 0-15, one step per tick", "Semitone offset (-24 to 24). | 0 4 7 makes a chord arpeggio", "Fine pitch (1/16 semitone, accumulates each tick). Positive rises, negative falls", "Duty 0-3 (12.5 / 25 / 50 / 75%). VRC6 pulse: 0-7 (1/16-8/16). Noise: 1 = short period; ignored on triangle, wave RAM and saw" };
        static readonly Color[] MacroColors =
        {
            new Color(0.45f, 0.65f, 1f), new Color(1f, 0.75f, 0.35f), new Color(0.5f, 0.9f, 0.6f), new Color(0.85f, 0.55f, 1f),
        };

        readonly ComposerContext ctx;
        readonly ScrollView list, presetList;
        readonly SegmentedControl sourceSeg;
        readonly VisualElement songButtons, presetButtons;
        readonly Button deleteButton;
        bool showPresets;
        List<InstrumentPreset> presets;
        int presetSel = -1;
        readonly TextField nameField, seqField;
        readonly SegmentedControl macroSeg;
        readonly MenuChip voiceChip, colorChip;
        readonly MacroGraph graph;
        readonly Label info;
        readonly VisualElement waveBox;
        readonly MacroGraph waveGraph;
        readonly TextField waveField;
        static readonly Color WaveColor = new Color(0.4f, 0.9f, 0.9f);
        int listCount = -1;

        public InstrumentEditor(ComposerContext ctx)
        {
            this.ctx = ctx;
            var s = ctx.Session;
            AddToClassList("cd-insted");

            // ---- 左：楽器一覧
            var left = new VisualElement();
            left.AddToClassList("cd-insted-left");
            sourceSeg = new SegmentedControl(new[] { "Song", "Presets" }, i => { showPresets = i == 1; Refresh(); });
            sourceSeg.AddToClassList("cd-roll-tools");
            left.Add(sourceSeg);
            list = new ScrollView();
            list.AddToClassList("cd-insted-list");
            left.Add(list);
            presetList = new ScrollView();
            presetList.AddToClassList("cd-insted-list");
            left.Add(presetList);
            songButtons = ComposerContext.ButtonRow(
                new Button(() => s.AddInstrument(false)) { text = "New", tooltip = Loc.T("新しい楽器を追加", "Add a new instrument") },
                new Button(() => s.AddInstrument(true)) { text = "Dup", tooltip = Loc.T("選択中の楽器を複製", "Duplicate the selected instrument") },
                new Button(SaveCurrent) { text = "Save", tooltip = Loc.T("選択中の楽器をプリセットに保存（同じ名前は上書き）", "Save the selected instrument as a preset (same name overwrites)") });
            left.Add(songButtons);
            deleteButton = new Button(DeletePreset) { text = "Del", tooltip = Loc.T("保存したプリセットを消す（内蔵は消せない）", "Delete a saved preset (built-ins cannot be deleted)") };
            presetButtons = ComposerContext.ButtonRow(
                new Button(() => s.LoadPreset(SelectedPreset?.instrument)) { text = "Load", tooltip = Loc.T("選択中の楽器をこのプリセットで置き換える（ダブルクリックでも）", "Replace the selected instrument with this preset (or double-click)") },
                new Button(() => s.AddPreset(SelectedPreset?.instrument)) { text = "Add", tooltip = Loc.T("新しい楽器として曲に足す", "Add it to the song as a new instrument") },
                deleteButton);
            left.Add(presetButtons);
            Add(left);

            // ---- 右：マクロ編集
            var right = new VisualElement();
            right.AddToClassList("cd-insted-right");
            var head = new VisualElement();
            head.AddToClassList("cd-insted-head");
            nameField = new TextField { isDelayed = true, tooltip = Loc.T("楽器名", "Instrument name") };
            nameField.AddToClassList("cd-insted-name");
            nameField.RegisterValueChangedCallback(e => s.ModifyInstrument("Rename Instrument", i => i.name = e.newValue));
            head.Add(nameField);
            macroSeg = new SegmentedControl(MacroNames, i => s.SetMacro((MacroKind)i));
            head.Add(macroSeg);
            voiceChip = new MenuChip(a =>
            {
                var cur = ctx.Session.CursorInstrument;
                ctx.ShowChoiceMenu(a, InstrumentVoices.Names, cur != null ? (int)cur.voice : 0, i => s.SetVoice((InstrumentVoice)i));
            }, Loc.T("この楽器が鳴らす波形（トラックに従う＝チャンネルの音源のまま。ノイズ・DPCM では無視）",
                "Waveform this instrument plays (Follow track = the channel's own voice; ignored on noise / DPCM)"));
            voiceChip.AddToClassList("cd-rolechip");
            head.Add(voiceChip);
            colorChip = new MenuChip(a =>
            {
                var cur = ctx.Session.CursorInstrument;
                ctx.ShowChoiceMenu(a, InstrumentColors.PaletteNames, cur != null ? InstrumentColors.PaletteIndex(cur.color) : 0,
                    i => s.SetInstrumentColor(InstrumentColors.PaletteColor(i)));
            }, Loc.T("ノートの色（自動は波形の種類で決める：矩形波 青・ノコギリ波 橙・三角波 緑・ノイズ 灰・波形メモリ 紫）",
                "Note colour (Auto follows the waveform: pulse blue, saw orange, triangle green, noise gray, wavetable purple)"));
            colorChip.AddToClassList("cd-rolechip");
            colorChip.Text = "■";
            head.Add(colorChip);
            var audition = new Button(s.Audition) { text = "▶ Audition", tooltip = Loc.T("楽器を試聴（曲で使っているチャンネル、無ければ楽器に合う音源で鳴らす）", "Preview the instrument (on a channel that uses it, otherwise a matching voice)") };
            head.Add(audition);
            right.Add(head);

            graph = new MacroGraph();
            graph.Committed += seq => s.SetMacro(ctx.State.macro, seq);
            right.Add(graph);

            var foot = new VisualElement();
            foot.AddToClassList("cd-insted-foot");
            seqField = new TextField { isDelayed = true, tooltip = Loc.T("テキストで直接編集。| = ループ開始、/ = リリース開始", "Edit as text. | = loop start, / = release start") };
            seqField.AddToClassList("cd-insted-seq");
            seqField.RegisterValueChangedCallback(e => s.SetMacro(ctx.State.macro, Sequence.Parse(e.newValue)));
            foot.Add(seqField);
            info = new Label();
            info.AddToClassList("cd-insted-info");
            foot.Add(info);
            right.Add(foot);

            // ---- 波形メモリ（GB の Wave・N163 があるときだけ）
            waveBox = new VisualElement();
            waveBox.AddToClassList("cd-insted-wave");
            var waveHead = new VisualElement();
            waveHead.AddToClassList("cd-insted-head");
            var waveCap = new Label("Wave");
            waveCap.AddToClassList("cd-insted-wavecap");
            waveHead.Add(waveCap);
            var presetChip = new MenuChip(a => ctx.ShowChoiceMenu(a, Instrument.WavePresetNames, -1, i => s.SetWave(Instrument.WavePreset(i))),
                Loc.T("ひな形の波形で置き換える", "Replace with a preset wave"));
            presetChip.Text = Loc.T("ひな形", "Preset");
            waveHead.Add(presetChip);
            waveField = new TextField { isDelayed = true, tooltip = Loc.T("16 進 32 桁（0〜F）。GB の波形 RAM と同じ並び", "32 hex digits (0-F), same layout as the GB wave RAM") };
            waveField.AddToClassList("cd-insted-seq");
            waveField.RegisterValueChangedCallback(e =>
            {
                if (Instrument.TryParseWave(e.newValue, out var w)) s.SetWave(w);
                else { s.Notify(Loc.T("波形は 16 進 32 桁で書いてくださいまし", "Write the wave as 32 hex digits")); Refresh(); }
            });
            waveHead.Add(waveField);
            waveBox.Add(waveHead);
            waveGraph = new MacroGraph();
            waveGraph.AddToClassList("cd-insted-wavegraph");
            waveGraph.Committed += seq => s.SetWave(seq.values);
            waveBox.Add(waveGraph);
            right.Add(waveBox);
            Add(right);
        }

        public void Refresh()
        {
            var song = ctx.State.song;
            if (song == null) return;
            int sel = ctx.Session.ChannelInstrument(ctx.State.cursorCh);
            sourceSeg.SetIndex(showPresets ? 1 : 0);
            Show(list, !showPresets);
            Show(songButtons, !showPresets);
            Show(presetList, showPresets);
            Show(presetButtons, showPresets);
            if (showPresets) RebuildPresets();
            else RebuildList(song, sel);

            var inst = song.GetInstrument(sel);
            var kind = ctx.State.macro;
            macroSeg.SetIndex((int)kind);
            nameField.SyncValue(inst?.name ?? "");
            var voice = inst?.voice ?? InstrumentVoice.Track;
            voiceChip.Text = InstrumentVoices.Name(voice);
            voiceChip.EnableInClassList("auto", voice == InstrumentVoice.Track);
            colorChip.style.color = InstrumentColors.Of(song, ctx.State.cursorCh, sel);
            string voiceNote = VoiceNote(song, ctx.State.cursorCh, inst);
            var seq = inst?.GetMacro(kind) ?? new Sequence();
            Instrument.MacroRange(kind, out int min, out int max);
            graph.SetData(seq, min, max, MacroColors[(int)kind]);
            // AI の差分：比べる相手（依頼前 / 案）の形を薄く重ねる
            var cmp = ctx.Assist.Claude.InstrumentCompare(sel);
            graph.SetCompare(cmp?.GetMacro(kind)?.values);
            seqField.SyncValue(seq.ToString());
            info.text = Loc.T($"{ctx.State.ChannelName(ctx.State.cursorCh)} の入力楽器 {sel:X2} ・ 長さ {seq.values.Length}\n{MacroHelp[(int)kind]}", $"{ctx.State.ChannelName(ctx.State.cursorCh)} input instrument {sel:X2} · length {seq.values.Length}\n{MacroHelp[(int)kind]}")
                        + (voiceNote != null ? "\n" + voiceNote : "");

            bool wave = song.HasWaveChannel || voice == InstrumentVoice.Wave;
            Show(waveBox, wave);
            if (wave && !waveGraph.IsDrawing)
            {
                var w = inst?.PlayWave ?? Instrument.DefaultWave;
                waveGraph.SetData(new Sequence { values = (int[])w.Clone() }, 0, 15, WaveColor);
                waveGraph.SetCompare(cmp?.PlayWave);
                waveField.SyncValue(Instrument.WaveToText(w));
            }
        }

        /// <summary>楽器の波形の指定がこのチャンネルでどう効くか（指定が無ければ null）。</summary>
        static string VoiceNote(Song song, int ch, Instrument inst)
        {
            if (inst == null || inst.voice == InstrumentVoice.Track || ch < 0 || ch >= song.Channels) return null;
            if (!song.IsPitched(ch)) return Loc.T("このチャンネル（ノイズ・DPCM）では波形の指定は効きません", "The waveform setting has no effect on this channel (noise / DPCM)");
            if (song.NesHardware)
                return song.Kind(ch) == ChannelKind.Wave
                    ? Loc.T("FC 実機準拠：波形メモリでこの形を鳴らします", "FC hardware: the wavetable plays this shape")
                    : Loc.T("FC 実機準拠では、波形の指定は波形メモリ（N163）のチャンネルでだけ効きます", "With FC hardware on, the waveform setting only applies on wavetable (N163) channels");
            return song.VoiceKind(ch, inst) != song.Kind(ch)
                ? Loc.T("⚠ 実機にない鳴らし方です。NSF・FamiTracker には書き出せません", "⚠ Not possible on hardware. NSF / FamiTracker export is disabled")
                : null;
        }

        static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        InstrumentPreset SelectedPreset => presets != null && presetSel >= 0 && presetSel < presets.Count ? presets[presetSel] : null;

        void SaveCurrent()
        {
            var inst = ctx.Session.CursorInstrument;
            if (inst == null) return;
            InstrumentPresets.Save(inst);
            presets = null;
            ctx.Session.Notify(Loc.T($"プリセット「{inst.name}」を保存しましたわ", $"Saved preset \"{inst.name}\""));
        }

        void DeletePreset()
        {
            var p = SelectedPreset;
            if (p == null || !p.user) return;
            InstrumentPresets.Delete(p.Name);
            presets = null;
            presetSel = -1;
            Refresh();
        }

        /// <summary>プリセット一覧。クリックで試聴、ダブルクリックで読み込み。</summary>
        void RebuildPresets()
        {
            if (presets == null)
            {
                presets = InstrumentPresets.All();
                presetList.Clear();
                for (int i = 0; i < presets.Count; i++)
                {
                    int idx = i;
                    var row = new Label((presets[i].user ? "★ " : "") + presets[i].Label);
                    row.AddToClassList("cd-insted-item");
                    row.RegisterCallback<PointerDownEvent>(e =>
                    {
                        if (e.button != 0) return;
                        presetSel = idx;
                        if (e.clickCount >= 2) ctx.Session.LoadPreset(presets[idx].instrument);
                        else ctx.Session.AuditionPreset(presets[idx]);
                        Refresh();
                    });
                    presetList.Add(row);
                }
            }
            for (int i = 0; i < presetList.childCount; i++) presetList[i].EnableInClassList("on", i == presetSel);
            deleteButton.SetEnabled(SelectedPreset?.user == true);
        }

        void RebuildList(Song song, int sel)
        {
            int n = song.instruments.Count;
            if (n != listCount)
            {
                listCount = n;
                list.Clear();
                for (int i = 0; i < n; i++)
                {
                    int idx = i;
                    var row = new Label();
                    row.AddToClassList("cd-insted-item");
                    row.RegisterCallback<PointerDownEvent>(e =>
                    {
                        if (e.button != 0) return;
                        ctx.Session.SetChannelInstrument(ctx.State.cursorCh, idx);
                        if (e.clickCount >= 2) ctx.Session.Audition();
                    });
                    list.Add(row);
                }
            }
            for (int i = 0; i < n; i++)
            {
                var row = (Label)list[i];
                string t = $"{i:X2} {song.instruments[i]?.name}";
                if (row.text != t) row.text = t;
                row.style.borderLeftColor = InstrumentColors.Of(song, ctx.State.cursorCh, i);
                row.EnableInClassList("on", i == Mathf.Clamp(sel, 0, Math.Max(0, n - 1)));
            }
        }
    }
}
