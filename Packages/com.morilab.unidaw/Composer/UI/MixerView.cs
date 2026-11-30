using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// ミキサー（ラック式のチャンネルストリップ）：チャンネル毎にパン・ミュート/ソロ、EQ / SEND / DUCK の小さなラック（ノブ）、
    /// フェーダーとメーター。上の「表示」で要らないラックを畳むとフェーダーが長くなる。
    /// 値は曲に保存され、操作は <see cref="MixerCommands"/> に任せる。
    /// </summary>
    public sealed class MixerView : VisualElement
    {
        /// <summary>畳めるラック（ビットで保存）。</summary>
        enum Rack { Eq, Send, Duck }

        const string RackPrefKey = "MixerRacks";
        static readonly string[] RackNames = { "EQ", "SEND", "DUCK" };

        sealed class Strip
        {
            public VisualElement root;
            public Fader volume;
            public Knob pan, delay, reverb;
            public readonly Knob[] param = new Knob[4];
            public Label db;
            public Button mute, solo;
            public MenuChip role;
            public LevelMeter meter;
        }

        readonly ComposerContext ctx;
        readonly Strip[] strips;
        readonly Fader master;
        readonly Label masterDb;
        readonly VisualElement fxEmpty;
        readonly LevelMeter masterMeter;
        readonly float[] one = new float[1];
        readonly Knob[] fxKnobs = new Knob[6];
        readonly MenuChip delayTime, scSource;
        readonly ToggleChip pingPong;
        readonly List<VisualElement>[] racks = { new List<VisualElement>(), new List<VisualElement>(), new List<VisualElement>() };
        readonly ToggleChip[] rackToggles = new ToggleChip[3];
        int shownRacks;

        public MixerView(ComposerContext ctx)
        {
            this.ctx = ctx;
            strips = new Strip[ctx.State.Channels];
            AddToClassList("cd-mixer");
            var m = ctx.Mixer;

            // ---- 表示するラック
            var bar = new VisualElement();
            bar.AddToClassList("cd-mixer-bar");
            bar.Add(ComposerContext.StyledLabel(Loc.T("表示", "Show"), "cd-mixer-bar-cap"));
            for (int i = 0; i < RackNames.Length; i++)
            {
                int k = i;
                rackToggles[i] = new ToggleChip(RackNames[i], v => SetRackShown((Rack)k, v), RackTip((Rack)i));
                bar.Add(rackToggles[i]);
            }
            Add(bar);

            var scroll = new ScrollView(ScrollViewMode.Horizontal);
            scroll.AddToClassList("cd-mixer-scroll");
            Add(scroll);
            var row = scroll.contentContainer;
            row.AddToClassList("cd-mixer-strips");

            for (int c = 0; c < strips.Length; c++)
            {
                int ch = c;
                var s = strips[c] = new Strip { root = new VisualElement() };
                s.root.AddToClassList("cd-strip");
                s.root.AddToClassList("ch" + c);

                // 見出し：チャンネル色の帯に名前と M / S
                var head = new VisualElement();
                head.AddToClassList("cd-strip-head");
                var col = PianoRollView.ChColors[c % PianoRollView.ChColors.Length];
                head.style.backgroundColor = new Color(col.r, col.g, col.b, 0.26f);
                head.style.borderBottomColor = col;
                head.Add(ComposerContext.StyledLabel(ctx.State.ChannelName(c), "cd-strip-name"));
                s.mute = MsButton("M", Loc.T("ミュート", "Mute"), () => m.ToggleMute(ch), null);
                s.solo = MsButton("S", Loc.T("ソロ（Ctrl+クリックで単独ソロ）", "Solo (Ctrl+click for exclusive solo)"), () => m.ToggleSolo(ch), () => m.ExclusiveSolo(ch));
                head.Add(s.mute);
                head.Add(s.solo);
                s.root.Add(head);
                s.role = ctx.RoleChip(() => ch);
                s.root.Add(s.role);

                // 本体：左にラック、右にパン・フェーダー
                var body = new VisualElement();
                body.AddToClassList("cd-strip-body");
                s.root.Add(body);
                var rackCol = new VisualElement();
                rackCol.AddToClassList("cd-strip-racks");
                body.Add(rackCol);
                var main = new VisualElement();
                main.AddToClassList("cd-strip-main");
                body.Add(main);

                s.pan = new Knob("PAN", -1f, 1f, 0f, 1f / 16f, ChannelMix.FormatPan, NumberEntry.ParsePan, bipolar: true)
                {
                    Tip = Loc.T("パン（左右の定位）。L64〜C〜R64 で入力", "Pan (left/right). Type L64 to C to R64")
                };
                s.pan.Dragged += v => m.PreviewPan(ch, v);
                s.pan.Committed += (a, b) => m.CommitPan(ch, a, b);
                main.Add(s.pan);

                var eq = RackBox(rackCol, Rack.Eq, "EQ");
                ParamKnob(s, eq, "LO", ch, MixParam.EqLow, Loc.T("EQ ロー（120 Hz シェルフ、±12 dB）", "EQ low (120 Hz shelf, ±12 dB)"));
                ParamKnob(s, eq, "MID", ch, MixParam.EqMid, Loc.T("EQ ミッド（1 kHz、±12 dB）", "EQ mid (1 kHz, ±12 dB)"));
                ParamKnob(s, eq, "HI", ch, MixParam.EqHigh, Loc.T("EQ ハイ（6 kHz シェルフ、±12 dB）", "EQ high (6 kHz shelf, ±12 dB)"));

                var pair = new VisualElement();
                pair.AddToClassList("cd-rackrow");
                rackCol.Add(pair);
                var send = RackBox(pair, Rack.Send, "SEND");
                s.delay = SendKnob(send, "DLY", ch, SendKind.Delay);
                s.reverb = SendKnob(send, "REV", ch, SendKind.Reverb);
                var duck = RackBox(pair, Rack.Duck, "DUCK");
                ParamKnob(s, duck, "", ch, MixParam.Duck, Loc.T("サイドチェイン：トリガー元（Send FX の Sidechain）が鳴ったときに下げる深さ", "Sidechain: how far to duck when the trigger (Sidechain in Send FX) plays"));

                var faderRow = new VisualElement();
                faderRow.AddToClassList("cd-strip-faderrow");
                s.volume = new Fader(true, ChannelMix.MinDb, ChannelMix.MaxDb, 0f, 1f);
                s.volume.tooltip = Loc.T("音量（dB）\n", "Volume (dB)\n") + s.volume.tooltip;
                s.volume.Dragged += v => m.PreviewVolume(ch, v);
                s.volume.Committed += (a, b) => m.CommitVolume(ch, a, b);
                faderRow.Add(s.volume);
                s.meter = new LevelMeter(1, "c" + c);
                s.meter.AddToClassList("cd-strip-meter");
                faderRow.Add(s.meter);
                main.Add(faderRow);
                s.db = DbLabel(main);
                new NumberEntry(s.db, () => ChannelMix.FormatDb(s.volume.Value), NumberEntry.ParseNumber, v =>
                {
                    float before = s.volume.Value;
                    m.CommitVolume(ch, before, ChannelMix.ClampDb(v));
                });
                row.Add(s.root);
            }

            // ---- センドエフェクト（小さなカード）
            var fx = new VisualElement();
            fx.AddToClassList("cd-strip");
            fx.AddToClassList("cd-fxstrip");
            var fxHead = new VisualElement();
            fxHead.AddToClassList("cd-strip-head");
            fxHead.Add(ComposerContext.StyledLabel("Send FX", "cd-strip-name"));
            fx.Add(fxHead);
            var fxBody = new VisualElement();
            fxBody.AddToClassList("cd-fx-cards");
            fx.Add(fxBody);

            var dCard = FxCard(fxBody, Rack.Send, "Delay");
            var dRow = new VisualElement();
            dRow.AddToClassList("cd-btnrow");
            delayTime = new MenuChip(a => ctx.ShowChoiceMenu(a, SongEffects.DelayBeatNames, ctx.Mixer.DelayChoice, ctx.Mixer.SetDelayChoice), Loc.T("ディレイタイム（拍、テンポに同期）", "Delay time (beats, tempo-synced)"));
            dRow.Add(delayTime);
            pingPong = new ToggleChip("PING", v => m.SetPingPong(v), Loc.T("左右に交互に跳ねる", "Bounce left and right"));
            dRow.Add(pingPong);
            dCard.Add(dRow);
            var dKnobs = KnobRow(dCard);
            FxKnob(dKnobs, "FB", FxParam.DelayFeedback);
            FxKnob(dKnobs, "RET", FxParam.DelayReturn);

            var rKnobs = KnobRow(FxCard(fxBody, Rack.Send, "Reverb"));
            FxKnob(rKnobs, "SIZE", FxParam.ReverbSize);
            FxKnob(rKnobs, "DAMP", FxParam.ReverbDamp);
            FxKnob(rKnobs, "RET", FxParam.ReverbReturn);

            var scCard = FxCard(fxBody, Rack.Duck, "Sidechain");
            var scRow = new VisualElement();
            scRow.AddToClassList("cd-btnrow");
            scSource = new MenuChip(a => ctx.ShowChoiceMenu(a, ctx.State.ChannelNameList(), ctx.Mixer.SidechainSource, ctx.Mixer.SetSidechainSource), Loc.T("サイドチェインのトリガー元（フェーダー前の音で検出、ミュートしても効く）\n各チャンネルの DUCK で下げる深さを決める", "Sidechain trigger (detected pre-fader, works even when muted)\nEach channel's DUCK sets how far it ducks"));
            scRow.Add(scSource);
            scCard.Add(scRow);
            FxKnob(KnobRow(scCard), "REL", FxParam.DuckRelease);
            var noFx = ComposerContext.StyledLabel(Loc.T("SEND / DUCK を表示すると\nここに設定が出ます", "Show SEND / DUCK\nto see the settings here"), "cd-fx-empty");
            fxBody.Add(noFx);
            fxEmpty = noFx;
            row.Add(fx);

            // ---- マスター
            var mr = new VisualElement();
            mr.AddToClassList("cd-strip");
            mr.AddToClassList("master");
            var mHead = new VisualElement();
            mHead.AddToClassList("cd-strip-head");
            mHead.Add(ComposerContext.StyledLabel("Master", "cd-strip-name"));
            mr.Add(mHead);
            var btns = new VisualElement();
            btns.AddToClassList("cd-strip-ms");
            var clear = new Button(m.ClearMuteSolo) { text = "M/S", tooltip = Loc.T("すべてのミュートとソロを解除", "Clear all mutes and solos") };
            clear.AddToClassList("cd-strip-clear");
            btns.Add(clear);
            var reset = new Button(m.ResetMixer) { text = "Reset", tooltip = Loc.T("ミキサーを初期値（0 dB・センター）に戻す", "Reset the mixer (0 dB, centred)") };
            reset.AddToClassList("cd-strip-clear");
            btns.Add(reset);
            mr.Add(btns);
            var mrow = new VisualElement();
            mrow.AddToClassList("cd-strip-faderrow");
            master = new Fader(true, ChannelMix.MinDb, ChannelMix.MaxDb, 0f, 1f);
            master.tooltip = Loc.T("マスター音量（dB）\n", "Master volume (dB)\n") + master.tooltip;
            master.Dragged += m.PreviewMaster;
            master.Committed += m.CommitMaster;
            mrow.Add(master);
            masterMeter = new LevelMeter(2, "cm");
            masterMeter.AddToClassList("cd-strip-meter");
            mrow.Add(masterMeter);
            mr.Add(mrow);
            masterDb = DbLabel(mr);
            new NumberEntry(masterDb, () => ChannelMix.FormatDb(master.Value), NumberEntry.ParseNumber,
                v => m.CommitMaster(master.Value, ChannelMix.ClampDb(v)));
            row.Add(mr);

            shownRacks = ctx.Session.Platform.GetInt(RackPrefKey, 7);
            ApplyRacks();
        }


        static string RackTip(Rack r) =>
            r == Rack.Eq ? Loc.T("EQ（LO / MID / HI）のラックを表示", "Show the EQ rack (LO / MID / HI)")
            : r == Rack.Send ? Loc.T("SEND（ディレイ・リバーブへの送り）のラックと Delay / Reverb の設定を表示", "Show the SEND rack (delay / reverb sends) and the Delay / Reverb settings")
            : Loc.T("DUCK（サイドチェイン）のラックと Sidechain の設定を表示", "Show the DUCK rack (sidechain) and the Sidechain settings");

        void SetRackShown(Rack r, bool on)
        {
            int bit = 1 << (int)r;
            shownRacks = on ? shownRacks | bit : shownRacks & ~bit;
            ctx.Session.Platform.SetInt(RackPrefKey, shownRacks);
            ApplyRacks();
        }

        void ApplyRacks()
        {
            for (int i = 0; i < racks.Length; i++)
            {
                bool on = (shownRacks & (1 << i)) != 0;
                rackToggles[i].Value = on;
                foreach (var e in racks[i])
                    if (e != null) e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            }
            bool anyFx = (shownRacks & ((1 << (int)Rack.Send) | (1 << (int)Rack.Duck))) != 0;
            fxEmpty.style.display = anyFx ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>小さなラック（題＋ノブの列）。</summary>
        VisualElement RackBox(VisualElement parent, Rack kind, string title)
        {
            var box = new VisualElement();
            box.AddToClassList("cd-rack");
            box.Add(ComposerContext.StyledLabel(title, "cd-rack-title"));
            parent.Add(box);
            racks[(int)kind].Add(box);
            return KnobRow(box);
        }

        VisualElement FxCard(VisualElement parent, Rack kind, string title)
        {
            var card = new VisualElement();
            card.AddToClassList("cd-fxcard");
            card.Add(ComposerContext.Caption(title));
            parent.Add(card);
            racks[(int)kind].Add(card);
            return card;
        }

        static VisualElement KnobRow(VisualElement parent)
        {
            var r = new VisualElement();
            r.AddToClassList("cd-knobrow");
            parent.Add(r);
            return r;
        }

        static string Percent(float v) => Mathf.RoundToInt(v * 100) + "%";
        static float? ParsePercent(string s) => NumberEntry.ParseNumber(s) is float v ? v / 100f : (float?)null;

        Knob SendKnob(VisualElement parent, string caption, int ch, SendKind kind)
        {
            var m = ctx.Mixer;
            var k = new Knob(caption, 0f, 1f, 0f, 1f / 32f, Percent, ParsePercent)
            {
                Tip = kind == SendKind.Delay ? Loc.T("ディレイへの送り量", "Send to delay") : Loc.T("リバーブへの送り量", "Send to reverb")
            };
            k.Dragged += v => m.PreviewSend(ch, kind, v);
            k.Committed += (a, b) => m.CommitSend(ch, kind, a, b);
            parent.Add(k);
            return k;
        }

        void ParamKnob(Strip s, VisualElement parent, string caption, int ch, MixParam p, string tip)
        {
            var m = ctx.Mixer;
            var (min, max, def) = ChannelMix.Range(p);
            bool duck = p == MixParam.Duck;
            var k = new Knob(caption, min, max, def, duck ? 1f / 32f : 0.5f, v => ParamText(p, v), duck ? ParsePercent : (Func<string, float?>)null, bipolar: !duck)
            {
                Tip = tip
            };
            k.Dragged += v => m.PreviewParam(ch, p, v);
            k.Committed += (a, b) => m.CommitParam(ch, p, a, b);
            parent.Add(k);
            s.param[(int)p] = k;
        }

        static string ParamText(MixParam p, float v) =>
            p == MixParam.Duck ? Percent(v) : v.ToString("+0.#;-0.#;0", System.Globalization.CultureInfo.InvariantCulture);

        void FxKnob(VisualElement parent, string caption, FxParam p)
        {
            var m = ctx.Mixer;
            var (min, max, def) = SongEffects.Range(p);
            Func<string, float?> parse =
                p == FxParam.DelayReturn || p == FxParam.ReverbReturn ? NumberEntry.ParseNumber
                : p == FxParam.DuckRelease ? s => NumberEntry.ParseNumber(s) is float ms ? (ms - 30f) / 570f : (float?)null
                : ParsePercent;
            var k = new Knob(caption, min, max, def, (max - min) / 48f, v => FxText(p, v), parse) { Tip = FxTip(p) };
            k.Dragged += v => m.PreviewFx(p, v);
            k.Committed += (a, b) => m.CommitFx(p, a, b);
            parent.Add(k);
            fxKnobs[(int)p] = k;
        }

        static string FxText(FxParam p, float v) =>
            p == FxParam.DelayReturn || p == FxParam.ReverbReturn ? ChannelMix.FormatDb(v)
            : p == FxParam.DuckRelease ? Mathf.RoundToInt(SongEffects.ReleaseMs(v)) + "ms"
            : Percent(v);

        static string FxTip(FxParam p) =>
            p == FxParam.DelayFeedback ? Loc.T("ディレイのフィードバック（繰り返しの量）", "Delay feedback (amount of repeats)")
            : p == FxParam.DelayReturn ? Loc.T("ディレイの戻り音量（dB）", "Delay return level (dB)")
            : p == FxParam.ReverbSize ? Loc.T("リバーブの広さ（残響の長さ）", "Reverb size (tail length)")
            : p == FxParam.ReverbDamp ? Loc.T("リバーブの高域の減衰（大きいほどこもる）", "Reverb high damping (higher is darker)")
            : p == FxParam.ReverbReturn ? Loc.T("リバーブの戻り音量（dB）", "Reverb return level (dB)")
            : p == FxParam.DuckRelease ? Loc.T("サイドチェインで下げた音量が戻るまでの時間（ms）", "Time for a ducked level to recover (ms)")
            : p.ToString();

        static Label DbLabel(VisualElement parent)
        {
            var l = ComposerContext.StyledLabel("", "cd-strip-db");
            l.tooltip = Loc.T("クリックで dB を入力", "Click to type the level in dB");
            parent.Add(l);
            return l;
        }

        static Button MsButton(string text, string tip, Action click, Action ctrlClick)
        {
            var b = new Button { text = text, tooltip = tip };
            b.AddToClassList("cd-ms");
            b.clickable = null;
            b.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                if (e.actionKey && ctrlClick != null) ctrlClick();
                else click();
                e.StopPropagation();
            });
            return b;
        }

        public void Refresh()
        {
            var m = ctx.Mixer;
            var claude = ctx.Assist.Claude;
            string cap = claude.CompareCaption;
            for (int c = 0; c < strips.Length; c++)
            {
                var s = strips[c];
                if (!s.volume.IsDragging) s.volume.SetValueWithoutNotify(m.VolumeDb(c));
                s.pan.SetValueWithoutNotify(m.Pan(c));
                s.delay.SetValueWithoutNotify(m.SendLevel(c, SendKind.Delay));
                s.reverb.SetValueWithoutNotify(m.SendLevel(c, SendKind.Reverb));
                for (int i = 0; i < s.param.Length; i++) s.param[i].SetValueWithoutNotify(m.Param(c, (MixParam)i));
                // AI の差分：比べる相手（依頼前 / 案）の位置に橙の印
                var mc = claude.MixCompare(c);
                s.volume.SetCompare(mc?.volumeDb);
                s.pan.SetCompare(mc?.pan, cap);
                s.delay.SetCompare(mc?.Send(SendKind.Delay), cap);
                s.reverb.SetCompare(mc?.Send(SendKind.Reverb), cap);
                for (int i = 0; i < s.param.Length; i++) s.param[i].SetCompare(mc?.Get((MixParam)i), cap);
                // トリガー元自身は下げない
                s.param[(int)MixParam.Duck].SetEnabled(c != m.SidechainSource);
                s.mute.EnableInClassList("on", m.IsMuted(c));
                s.solo.EnableInClassList("on", m.IsSoloed(c));
                ctx.ShowRole(s.role, c);
                s.root.EnableInClassList("silenced", m.IsSilenced(c));
            }
            master.SetValueWithoutNotify(m.MasterDb);
            var fc = claude.EffectsCompare;
            for (int i = 0; i < fxKnobs.Length; i++)
            {
                fxKnobs[i].SetValueWithoutNotify(m.Fx((FxParam)i));
                fxKnobs[i].SetCompare(fc?.Get((FxParam)i), cap);
            }
            delayTime.Text = SongEffects.DelayBeatNames[m.DelayChoice];
            pingPong.Value = m.PingPong;
            scSource.Text = "← " + ctx.State.ChannelName(m.SidechainSource);
            UpdateLabels();
        }

        /// <summary>毎フレーム：メーターと dB 表示（ドラッグ中の値も追う）。ノブは自分で値を描く。</summary>
        public void UpdateMeters()
        {
            var e = ctx.Transport.Engine;
            for (int c = 0; c < strips.Length; c++)
            {
                one[0] = e != null ? e.Levels[c] : 0f;
                strips[c].meter.Push(one);
            }
            masterMeter.Push(e?.OutputLevels);
            UpdateLabels();
        }

        void UpdateLabels()
        {
            foreach (var s in strips)
            {
                // AI の差分は比べる相手からの差を添える
                var cmp = s.volume.Compare;
                string t = ChannelMix.FormatDb(s.volume.Value);
                SetText(s.db, cmp.HasValue ? $"{t}\n{s.volume.Value - cmp.Value:+0.0;-0.0}" : t);
                s.db.EnableInClassList("moved", s.volume.Value != 0f);
                s.db.EnableInClassList("ai-diff", cmp.HasValue);
            }
            SetText(masterDb, ChannelMix.FormatDb(master.Value));
            masterDb.EnableInClassList("moved", master.Value != 0f);
        }

        static void SetText(Label l, string t)
        {
            if (l.text != t) l.text = t;
        }
    }
}
