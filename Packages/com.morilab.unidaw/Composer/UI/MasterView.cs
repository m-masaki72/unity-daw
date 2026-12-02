using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 下ゾーンの Master タブ：マスターチェーン（EQ・幅・コンプ・ゲイン・リミッター）と、
    /// 曲の解析（ラウドネス・ピーク・帯域・チャンネルごとの音量・改善のヒント）、目標ラウドネスへの自動調整。
    /// </summary>
    public sealed class MasterView : VisualElement
    {
        readonly (MasterParam p, string cap, string tip)[] Params =
        {
            (MasterParam.EqLow, "LO", Loc.T("マスター EQ ロー（120 Hz シェルフ）", "Master EQ low (120 Hz shelf)")),
            (MasterParam.EqMid, "MID", Loc.T("マスター EQ ミッド（1 kHz）", "Master EQ mid (1 kHz)")),
            (MasterParam.EqHigh, "HI", Loc.T("マスター EQ ハイ（6 kHz シェルフ）", "Master EQ high (6 kHz shelf)")),
            (MasterParam.Width, "WIDTH", Loc.T("ステレオ幅（0% = モノラル、100% = そのまま、200% = 広げる）", "Stereo width (0% = mono, 100% = unchanged, 200% = wider)")),
            (MasterParam.Threshold, "THR", Loc.T("コンプのスレッショルド：これを超えた分を圧縮する", "Compressor threshold: signal above this is compressed")),
            (MasterParam.Ratio, "RATIO", Loc.T("コンプのレシオ（1:1 = 掛けない）。大きいほど強く圧縮する", "Compressor ratio (1:1 = off). Higher compresses harder")),
            (MasterParam.Gain, "GAIN", Loc.T("リミッター前のゲイン。上げるほど音が大きくなる（リミッターで頭を抑える）", "Gain before the limiter. Higher is louder (the limiter holds the peaks)")),
            (MasterParam.Ceiling, "CEIL", Loc.T("リミッターの上限（dBFS）。配信向けは -1 dB が目安", "Limiter ceiling (dBFS). Around -1 dB for streaming")),
        };

        readonly ComposerContext ctx;
        readonly ToggleChip limitChip;
        readonly IconButton onChip;
        readonly Fader[] faders = new Fader[SongMaster.ParamCount];
        string compareCaption = "";
        readonly Label[] values = new Label[SongMaster.ParamCount];
        readonly Label reduction, status, report, liveText, abText;
        readonly ToggleChip abChip;
        readonly LoudnessGraph graph;
        readonly MenuChip target;
        readonly Button analyze, match, ai;
        float grHold;

        MasteringCommands M => ctx.Mastering;

        public MasterView(ComposerContext ctx)
        {
            this.ctx = ctx;
            AddToClassList("cd-mixer");
            AddToClassList("cd-master");

            // ---- チェーン
            var chain = new VisualElement();
            chain.AddToClassList("cd-strip");
            chain.AddToClassList("cd-fxstrip");
            chain.AddToClassList("cd-master-chain");
            var title = new Label("Master Chain");
            title.AddToClassList("cd-strip-name");
            chain.Add(title);
            var row = new VisualElement();
            row.AddToClassList("cd-btnrow");
            onChip = IconButton.Mini(Glyph.Power, () => M.SetEnabled(!onChip.Active), Loc.T("マスターチェーンのオン／オフ（オフで素通し。聴き比べに）", "Master chain on/off (off bypasses it, for comparison)"));
            limitChip = new ToggleChip("LIMIT", v => M.SetLimiter(v), Loc.T("リミッター：上限（CEIL）を超えないように音量を抑える", "Limiter: keeps the level under the ceiling (CEIL)"));
            var reset = IconButton.Mini(Glyph.Reset, () => M.ResetChain(), Loc.T("リセット：EQ・幅・コンプ・ゲイン・リミッターを初期値に戻す", "Reset EQ, width, compressor, gain and limiter"));
            reset.AddToClassList("cd-strip-clear");
            row.Add(onChip);
            row.Add(limitChip);
            row.Add(reset);
            chain.Add(row);
            for (int i = 0; i < Params.Length; i++)
            {
                if (i == 0) chain.Add(ComposerContext.Caption("EQ / Width"));
                if (i == 4) chain.Add(ComposerContext.Caption("Comp / Limiter"));
                AddFader(chain, i);
            }
            reduction = new Label { tooltip = Loc.T("ゲインリダクション：コンプ・リミッターが下げている量（再生中）", "Gain reduction: how much the compressor and limiter pull down (while playing)") };
            reduction.AddToClassList("cd-master-gr");
            chain.Add(reduction);
            Add(chain);

            // ---- 解析
            var an = new VisualElement();
            an.AddToClassList("cd-master-analysis");

            // 再生中のメーターと A/B
            var lrow = new VisualElement();
            lrow.AddToClassList("cd-loud-row");
            liveText = new Label
            {
                tooltip = Loc.T("再生中のラウドネス（マスターの後）。M = モーメンタリー 0.4 秒、S = ショートターム 3 秒、", "Loudness while playing (after master). M = momentary 0.4 s, S = short-term 3 s, ") +
                          Loc.T("I = 再生を始めてからの統合（ゲート付き）、PEAK = サンプルピークの最大。再生し直すと測り直す", "I = integrated since play started (gated), PEAK = max sample peak. Restarting playback resets it")
            };
            liveText.AddToClassList("cd-loud-text");
            lrow.Add(liveText);
            abChip = new ToggleChip("A/B", v => M.SetAudition(v),
                Loc.T("A/B：マスターチェーンを外して聴く。チェーンで変わった音量（直近 8 秒）は自動で補正するので、", "A/B: listen without the master chain. The level change from the chain (last 8 s) is compensated, ") +
                Loc.T("音量差でなく音色・ダイナミクスの違いで比べられる（曲には保存しない）", "so you compare tone and dynamics rather than loudness (not saved in the song)"));
            lrow.Add(abChip);
            abText = new Label();
            abText.AddToClassList("cd-loud-ab");
            lrow.Add(abText);
            an.Add(lrow);
            graph = new LoudnessGraph();
            an.Add(graph);
            var at = new Label("Analysis");
            at.AddToClassList("cd-strip-name");
            an.Add(at);
            var arow = new VisualElement();
            arow.AddToClassList("cd-btnrow");
            target = new MenuChip(a => ctx.ShowChoiceMenu(a, SongMaster.TargetNames, System.Array.FindIndex(SongMaster.TargetChoices, v => Mathf.Approximately(M.TargetLufs, v)), i => M.SetTarget(SongMaster.TargetChoices[i])), Loc.T("目標ラウドネス（統合 LUFS）。配信サービスは -14 前後で再生音量をそろえる", "Target loudness (integrated LUFS). Streaming services normalise to about -14"));
            analyze = new Button(() => M.Analyze()) { text = Loc.T("解析", "Analyze"), tooltip = Loc.T("曲を 1 周レンダリングして、ラウドネス・ピーク・帯域・チャンネルごとの音量を測る", "Render the song once and measure loudness, peak, bands and per-channel level") };
            match = new Button(() => M.MatchLoudness()) { text = Loc.T("ラウドネスを合わせる", "Match Loudness"), tooltip = Loc.T("目標ラウドネスになるようにマスターのゲインを決める（マスターとリミッターも ON になる）", "Set the master gain to reach the target loudness (turns master and limiter on)") };
            arow.Add(target);
            arow.Add(analyze);
            arow.Add(match);
            ai = new Button(AskClaude)
            {
                text = Loc.T("AI に 3 案", "3 AI Options"),
                tooltip = Loc.T("Claude に曲の解析結果を見せてマスターチェーンを 3 案作ってもらう（それぞれ目標ラウドネスにそろえて書き込む）。", "Show Claude the analysis and get 3 master chains (each written matched to the target loudness). ") +
                          Loc.T("要望は Assist タブの入力欄、案の切り替えは Assist タブの候補ボタンか Ctrl+Alt+←→", "Put requests in the Assist tab; switch options with the Assist tab buttons or Ctrl+Alt+←→")
            };
            arow.Add(ai);
            an.Add(arow);
            status = new Label();
            status.AddToClassList("cd-master-status");
            an.Add(status);
            report = new Label();
            report.AddToClassList("cd-master-report");
            an.Add(report);
            Add(an);
        }

        void AddFader(VisualElement parent, int i)
        {
            var (p, cap, tip) = Params[i];
            var (min, max, def) = SongMaster.Range(p);
            var row = new VisualElement();
            row.AddToClassList("cd-send");
            var c = new Label(cap);
            c.AddToClassList("cd-send-cap");
            row.Add(c);
            float step = p == MasterParam.Width ? 0.05f : p == MasterParam.Ratio ? 0.5f : 0.5f;
            var f = new Fader(false, min, max, def, step, bipolar: p <= MasterParam.EqHigh || p == MasterParam.Gain);
            f.tooltip = tip + "\n" + f.tooltip;
            f.Dragged += v => M.Preview(p, v);
            f.Committed += (a, b) => M.Commit(p, a, b);
            row.Add(f);
            var val = new Label();
            val.AddToClassList("cd-send-val");
            row.Add(val);
            parent.Add(row);
            faders[i] = f;
            values[i] = val;
        }

        public void Refresh()
        {
            var m = M;
            bool has = m.Master != null;
            onChip.Active = m.Enabled;
            limitChip.Value = m.Limiter;
            var cmpMaster = ctx.Assist.Claude.MasterCompare;
            compareCaption = ctx.Assist.Claude.CompareCaption;
            for (int i = 0; i < faders.Length; i++)
            {
                if (!faders[i].IsDragging) faders[i].SetValueWithoutNotify(m.Get(Params[i].p));
                faders[i].SetCompare(cmpMaster?.Get(Params[i].p));
            }
            target.Text = Loc.T("目標 ", "Target ") + m.TargetLufs.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " LUFS";
            analyze.SetEnabled(has && !m.Busy);
            match.SetEnabled(has && !m.Busy && !ctx.Session.IsReadOnly);
            var claude = ctx.Assist.Claude;
            ai.SetEnabled(has && !claude.Busy && !ctx.Session.IsReadOnly);
            string st = m.Status;
            if (ctx.State.aiTarget == AiTarget.Master && !string.IsNullOrEmpty(claude.Status))
                st = (st.Length > 0 ? st + "\n" : "") + "AI: " + claude.Status;
            status.text = st;
            status.style.display = string.IsNullOrEmpty(st) ? DisplayStyle.None : DisplayStyle.Flex;
            report.text = m.Report != null ? m.Report.Text() : Loc.T("「解析」で曲のラウドネス・ピーク・帯域のバランスを測ります。", "Analyze measures the song's loudness, peaks and band balance.");
            EnableInClassList("off", !m.Enabled);
            abChip.Value = m.Audition;
            abChip.SetEnabled(has && m.Enabled);
            UpdateLabels();
        }

        void AskClaude()
        {
            var claude = ctx.Assist.Claude;
            claude.SetTarget(AiTarget.Master);
            claude.Request();
        }

        /// <summary>毎フレーム：数値表示とゲインリダクション。</summary>
        public void UpdateMeters()
        {
            var e = ctx.Transport.Engine;
            float gr = e != null && ctx.Transport.IsPlaying && M.Enabled ? e.MasterReductionDb : 0f;
            grHold = gr < grHold ? gr : grHold * 0.92f;
            UpdateLabels();
            UpdateLive();
        }

        void UpdateLive()
        {
            var live = M.Live;
            var post = live?.Post;
            string t = post == null || post.Seconds <= 0f
                ? Loc.T("再生するとラウドネスを測ります", "Loudness is measured during playback")
                : $"M {Db(post.MomentaryLufs)}  S {Db(post.ShortTermLufs)}  I {Db(post.IntegratedLufs)} LUFS   PEAK {Db(post.PeakDb)} dBFS";
            if (liveText.text != t) liveText.text = t;
            string ab = "";
            if (M.Audition && M.Enabled)
                ab = M.AuditionMeasured || Mathf.Abs(M.AuditionGainDb) > 0.01f
                    ? Loc.T($"マスターなし（{M.AuditionGainDb:+0.0;-0.0;0.0} dB で補正）", $"No master (compensated by {M.AuditionGainDb:+0.0;-0.0;0.0} dB)")
                    : Loc.T("マスターなし（補正量は再生中に測ります）", "No master (compensation is measured during playback)");
            if (abText.text != ab) abText.text = ab;
            graph.SetData(post?.History, live?.Pre.History, M.TargetLufs);
        }

        static string Db(float v) => LoudnessMeter.Format(v);

        void UpdateLabels()
        {
            for (int i = 0; i < faders.Length; i++)
            {
                string t = SongMaster.FormatParam(Params[i].p, faders[i].Value);
                var cmp = faders[i].Compare;
                if (values[i].text != t) values[i].text = t;
                values[i].tooltip = cmp.HasValue ? $"{compareCaption} {SongMaster.FormatParam(Params[i].p, cmp.Value)}" : null;
                values[i].EnableInClassList("ai-diff", cmp.HasValue);
            }
            string g = "GR " + (grHold > -0.05f ? "0.0" : grHold.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)) + " dB";
            if (reduction.text != g) reduction.text = g;
        }
    }
}
