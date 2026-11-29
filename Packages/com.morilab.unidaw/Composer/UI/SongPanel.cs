using System;
using System.Linq;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>右パネルの「Song」欄：テンポ（BPM / Rows/Beat / Speed）とキー・スケール。曲全体の設定はここに集める。</summary>
    public sealed class SongPanel : VisualElement
    {
        readonly ComposerContext ctx;
        readonly TextField titleField, artistField;
        readonly FloatField bpmField;
        readonly IntegerField rpbField, speedField;
        readonly MenuChip rootChip, modeChip, chipChip, expChip, n163Chip;
        readonly ToggleChip hardwareChip, dpcmChip;
        readonly VisualElement samplesBox;
        string samplesBuilt;

        static readonly string[] ChipNames = { "Famicom", "Game Boy" };
        static readonly string[] ExpansionNames = { "No expansion", "VRC6", "N163" };
        static readonly string[] N163Names = { "1 ch", "2 ch", "3 ch", "4 ch", "5 ch", "6 ch", "7 ch", "8 ch" };

        public SongPanel(ComposerContext ctx)
        {
            this.ctx = ctx;
            var s = ctx.Session;
            AddToClassList("cd-songpanel");
            Add(ComposerContext.Title("Song"));

            titleField = new TextField("Title") { isDelayed = true, tooltip = Loc.T("曲名（書き出しのファイル名・NSF・動画のタイトルに使う）", "Song title (used for export file names, NSF and video titles)") };
            titleField.RegisterValueChangedCallback(e => s.SetTitle(e.newValue));
            Add(titleField);
            artistField = new TextField("Artist") { isDelayed = true, tooltip = Loc.T("作者名（NSF・FamiTracker・動画のクレジットに使う）", "Artist (used for NSF, FamiTracker and video credits)") };
            artistField.RegisterValueChangedCallback(e => s.SetArtist(e.newValue));
            Add(artistField);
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

            var chipRow = new VisualElement();
            chipRow.style.flexDirection = FlexDirection.Row;
            chipRow.style.alignItems = Align.Center;
            var chipCap = new Label("Chip");
            chipCap.AddToClassList("cd-songpanel-cap");
            chipRow.Add(chipCap);
            chipChip = new MenuChip(a => ctx.ShowChoiceMenu(a, ChipNames, (int)(ctx.State.song?.chip ?? ChipBase.Famicom), i => s.SetChip((ChipBase)i)),
                Loc.T("音源。Famicom = 矩形波 2・三角波・ノイズ、Game Boy = 矩形波 2・波形メモリ（Wave）・ノイズ。切り替えてもトラックはそのまま", "Sound chip. Famicom = 2 pulse, triangle, noise; Game Boy = 2 pulse, wave RAM, noise. Tracks are kept when switching"));
            chipRow.Add(chipChip);
            expChip = new MenuChip(a => ctx.ShowChoiceMenu(a, ExpansionNames, (int)(ctx.State.song?.expansion ?? ChipExpansion.None), i => s.SetExpansion((ChipExpansion)i, ctx.State.song?.n163Channels ?? 4)),
                Loc.T("FC の拡張音源。VRC6 = 矩形波 2（デューティ 0〜7）＋ノコギリ波、N163 = 波形メモリ 1〜8 本（楽器エディタの Wave 欄で描く）。NSF 書き出しは VRC6 まで", "FC expansion chip. VRC6 = 2 pulse (duty 0-7) + saw; N163 = 1-8 wave RAM channels (draw them in the instrument editor's Wave section). NSF export covers VRC6"));
            chipRow.Add(expChip);
            n163Chip = new MenuChip(a => ctx.ShowChoiceMenu(a, N163Names, (ctx.State.song?.n163Channels ?? 4) - 1, i => s.SetExpansion(ChipExpansion.N163, i + 1)),
                Loc.T("N163 のチャンネル数（実機は本数が多いほど 1 本あたりの音が粗くなる）", "Number of N163 channels (on hardware, more channels means a coarser sound for each)"));
            chipRow.Add(n163Chip);
            Add(chipRow);

            hardwareChip = new ToggleChip(Loc.T("FC 実機準拠", "FC hardware"), s.SetHardwareAccurate,
                Loc.T("オン：音程を実機の周期レジスタ（11 ビット）に、音量を 4 ビットに丸め、実機の DAC の鳴り方にする。三角波は音量を持たず鳴るか無音か。実機と同じく、矩形波の約 12 kHz より上は鳴らず、低い音はレジスタの下限（矩形波 約 55 Hz・三角波 約 27 Hz）で頭打ち",
                    "On: round pitch to the real 11-bit period register and volume to 4 bits, and use the real DAC response. Triangle has no volume (on or off). As on the hardware, pulse above ~12 kHz is silent and low notes stop at the register limit (pulse ~55 Hz, triangle ~27 Hz)"));
            Add(hardwareChip);

            dpcmChip = new ToggleChip("DPCM", s.SetDpcm,
                Loc.T("オン：FC の DPCM（1 ビット差分のサンプル）チャンネルを足す。ノート番号 S00〜 がサンプルの番号。最初は内蔵のドラム 4 つが入る",
                    "On: add the FC DPCM (1-bit delta sample) channel. Note numbers S00- pick the sample. Starts with 4 built-in drums"));
            Add(dpcmChip);
            samplesBox = new VisualElement();
            samplesBox.AddToClassList("cd-samples");
            Add(samplesBox);
        }

        public void Refresh()
        {
            var song = ctx.State.song;
            if (song == null) return;
            titleField.SetValueWithoutNotify(song.title);
            artistField.SetValueWithoutNotify(song.artist ?? "");
            bpmField.SetValueWithoutNotify(song.bpm);
            rpbField.SetValueWithoutNotify(song.rowsPerBeat);
            speedField.SetValueWithoutNotify(song.speed);
            var key = song.Key;
            rootChip.Text = key.IsChromatic ? "—" : Scale.RootNames[key.root];
            modeChip.Text = Scale.ModeNames[(int)key.mode];
            chipChip.Text = ChipNames[(int)song.chip];
            bool fc = song.chip == ChipBase.Famicom;
            hardwareChip.style.display = fc ? DisplayStyle.Flex : DisplayStyle.None;
            dpcmChip.style.display = fc ? DisplayStyle.Flex : DisplayStyle.None;
            expChip.style.display = fc ? DisplayStyle.Flex : DisplayStyle.None;
            expChip.Text = ExpansionNames[(int)song.expansion];
            n163Chip.style.display = fc && song.expansion == ChipExpansion.N163 ? DisplayStyle.Flex : DisplayStyle.None;
            n163Chip.Text = $"{song.n163Channels} ch";
            hardwareChip.Value = song.hardwareAccurate;
            dpcmChip.Value = song.dpcm;
            RefreshSamples(song);
        }

        /// <summary>DPCM のサンプル一覧（中身が変わったときだけ作り直す）。</summary>
        void RefreshSamples(Song song)
        {
            int dpcmCh = -1;
            for (int c = 0; c < song.Channels; c++) if (song.Kind(c) == ChannelKind.Dpcm) dpcmCh = c;
            string key = dpcmCh < 0 ? "" : string.Join("|", song.samples.Select(x => $"{x.name}/{x.rate}/{x.loop}/{x.data.Length}"));
            if (key == samplesBuilt) return;
            samplesBuilt = key;
            samplesBox.Clear();
            if (dpcmCh < 0) return;
            var s = ctx.Session;
            for (int i = 0; i < song.samples.Count; i++)
            {
                int idx = i;
                var smp = song.samples[i];
                var row = new VisualElement();
                row.AddToClassList("cd-sample-row");
                var num = new Label($"S{i:X2}") { tooltip = Loc.T("クリックで試聴", "Click to preview") };
                num.AddToClassList("cd-sample-num");
                num.AddManipulator(new Clickable(() => ctx.Transport.PreviewNote(dpcmCh, idx, -1, Math.Min(2.0, smp.Seconds + 0.05))));
                row.Add(num);
                var name = new TextField { isDelayed = true, value = smp.name, tooltip = Loc.T($"{smp.Seconds:0.00} 秒・{smp.data.Length} バイト", $"{smp.Seconds:0.00} s, {smp.data.Length} bytes") };
                name.AddToClassList("cd-sample-name");
                name.RegisterValueChangedCallback(e => s.RenameSample(idx, e.newValue));
                row.Add(name);
                var rate = new MenuChip(a => ctx.ShowChoiceMenu(a, RateNames, smp.rate, r => s.SetSampleRate(idx, r)),
                    Loc.T("再生レート（高いほど速く・高く鳴る。15 = 33.1 kHz）", "Playback rate (higher plays faster and higher; 15 = 33.1 kHz)")) { Text = smp.rate.ToString() };
                row.Add(rate);
                row.Add(new ToggleChip("Loop", on => s.SetSampleLoop(idx, on), Loc.T("ノートオフまで繰り返す", "Repeat until note off")) { Value = smp.loop });
                var del = new Button(() => s.RemoveSample(idx)) { text = "×", tooltip = Loc.T("このサンプルを消す（後ろの番号は 1 つ詰まる）", "Delete this sample (later numbers shift down)") };
                row.Add(del);
                samplesBox.Add(row);
            }
            samplesBox.Add(new Button(ctx.Files.ImportDpcmSample) { text = Loc.T("＋ WAV を読み込む", "+ Import WAV"), tooltip = Loc.T("WAV を DPCM に変換して足す（最長 4081 バイト）", "Convert a WAV to DPCM and add it (up to 4081 bytes)") });
        }

        static readonly string[] RateNames = Enumerable.Range(0, 16).Select(r => $"{r}  {Dpcm.RateHz(r) / 1000:0.0} kHz").ToArray();

    }
}
