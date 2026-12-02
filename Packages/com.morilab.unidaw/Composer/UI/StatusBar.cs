using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 下端の状態表示：左に操作の結果メッセージ（数秒で消える）、右にカーソル位置でできる操作の説明、
    /// 右端に Claude が考えている間の表示（経過秒つき）。
    /// 再生位置・BPM・キーはツールバーの液晶、オクターブ・ステップは編集エリアの見出しにあるので、ここには出さない。
    /// </summary>
    public sealed class StatusBar : VisualElement
    {
        const double MessageSeconds = 5;

        readonly ComposerContext ctx;
        readonly Label message, hint, busy;
        double messageUntil, busySince = -1;

        public StatusBar(ComposerContext ctx)
        {
            this.ctx = ctx;
            AddToClassList("cd-status");
            message = new Label();
            message.AddToClassList("cd-status-msg");
            Add(message);
            hint = new Label();
            hint.AddToClassList("cd-status-hint");
            Add(hint);
            busy = new Label();
            busy.AddToClassList("cd-status-busy");
            busy.style.display = DisplayStyle.None;
            Add(busy);
        }

        public string Message => message.text;
        public string BusyText => busy.style.display == DisplayStyle.None ? "" : busy.text;

        /// <summary>結果のメッセージを出す（<see cref="MessageSeconds"/> 秒で消える）。</summary>
        public void ShowMessage(string text, bool error = false)
        {
            message.text = text ?? "";
            message.EnableInClassList("error", error);
            messageUntil = ctx.Session.Platform.Now + MessageSeconds;
        }

        /// <summary>毎フレーム：時間が来たらメッセージを消し、Claude の考え中表示を進める。</summary>
        public void Tick()
        {
            double now = ctx.Session.Platform.Now;
            if (messageUntil > 0 && now >= messageUntil)
            {
                messageUntil = 0;
                message.text = "";
            }
            TickBusy(now);
        }

        void TickBusy(double now)
        {
            var claude = ctx.Assist.Claude;
            if (!claude.Busy)
            {
                if (busySince < 0) return;
                busySince = -1;
                busy.style.display = DisplayStyle.None;
                return;
            }
            if (busySince < 0)
            {
                busySince = now;
                busy.style.display = DisplayStyle.Flex;
            }
            double t = now - busySince;
            string text = BusyLabel(t);
            if (busy.text != text) busy.text = text;
            busy.tooltip = claude.Status;
        }

        /// <summary>考え中表示の文字列（点が 0.4 秒ごとに増え、経過秒を添える）。</summary>
        public static string BusyLabel(double seconds)
        {
            int dots = 1 + (int)(seconds / 0.4) % 3;
            return Loc.T("Claude が考え中", "Claude is thinking") + new string('.', dots).PadRight(3, ' ') + $" {(int)seconds}s";
        }

        public void Refresh() => hint.text = Hint(ctx.State, ctx.Session.FxHelpAtCursor());

        /// <summary>カーソル位置・表示に応じた操作の説明（テストからも使う）。</summary>
        public static string Hint(ComposerState st, string fxHelp)
        {
            if (st.song == null) return Loc.T("New / Open / Import MIDI から始めてください   F1 キー一覧", "Start with New / Open / Import MIDI   F1 keys");
            if (!string.IsNullOrEmpty(fxHelp)) return fxHelp + Loc.T("   F1 キー一覧", "   F1 keys");
            switch (st.view)
            {
                case PatternViewKind.PianoRoll:
                    switch (st.rollTool)
                    {
                        case RollTool.Draw: return Loc.T("クリック：作成・上書き（ドラッグで長さ）   右クリック / Alt＋クリック：削除（なぞって続けて）   F1 キー一覧", "Click: add / overwrite (drag for length)   Right-click / Alt+click: delete (drag to keep deleting)   F1 keys");
                        case RollTool.Erase: return Loc.T("クリック・ドラッグ：消す   右クリック：メニュー   F1 キー一覧", "Click or drag: erase   Right-click: menu   F1 keys");
                        default: return Loc.T("ダブルクリック：作成 / 削除   ドラッグ：移動（Alt で複製）・右端で長さ   空き地ドラッグ：範囲選択   右クリック：メニュー   F1 キー一覧", "Double-click: add / delete   Drag: move (Alt copies), right edge for length   Drag empty space: select   Right-click: menu   F1 keys");
                    }
                case PatternViewKind.Step:
                    return Loc.T("クリック：ステップのオン / オフ   Tab：次のチャンネル   F1 キー一覧", "Click: step on / off   Tab: next channel   F1 keys");
                default:
                    switch (st.cursorCol)
                    {
                        case 0: return Loc.T("Z〜M / Q〜P：ノート入力   1：ノートオフ   Del：消去   [ ]：オクターブ   F1 キー一覧", "Z-M / Q-P: notes   1: note off   Del: clear   [ ]: octave   F1 keys");
                        case 1: return Loc.T("0-9 A-F：楽器番号（16進）   Del：消去   F1 キー一覧", "0-9 A-F: instrument (hex)   Del: clear   F1 keys");
                        case 2: return Loc.T("0-9 A-F：音量（16進）   Ctrl+I：上下の値の間を補間   F1 キー一覧", "0-9 A-F: volume (hex)   Ctrl+I: interpolate between values   F1 keys");
                        default: return Loc.T("エフェクト：0 1 2 3 4 A V F S などの文字と 16 進の値   F1 キー一覧", "Effect: a letter such as 0 1 2 3 4 A V F S plus a hex value   F1 keys");
                    }
            }
        }
    }
}
