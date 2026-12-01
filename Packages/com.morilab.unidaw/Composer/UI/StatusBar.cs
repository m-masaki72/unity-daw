using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    /// <summary>
    /// 下端の状態表示：左に操作の結果メッセージ（数秒で消える）、右にカーソル位置でできる操作の説明。
    /// 再生位置・BPM・キーはツールバーの液晶、オクターブ・ステップは編集エリアの見出しにあるので、ここには出さない。
    /// </summary>
    public sealed class StatusBar : VisualElement
    {
        const double MessageSeconds = 5;

        readonly ComposerContext ctx;
        readonly Label message, hint;
        double messageUntil;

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
        }

        public string Message => message.text;

        /// <summary>結果のメッセージを出す（<see cref="MessageSeconds"/> 秒で消える）。</summary>
        public void ShowMessage(string text, bool error = false)
        {
            message.text = text ?? "";
            message.EnableInClassList("error", error);
            messageUntil = ctx.Session.Platform.Now + MessageSeconds;
        }

        /// <summary>毎フレーム：時間が来たらメッセージを消す。</summary>
        public void Tick()
        {
            if (messageUntil > 0 && ctx.Session.Platform.Now >= messageUntil)
            {
                messageUntil = 0;
                message.text = "";
            }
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
                        case RollTool.Draw: return Loc.T("クリック：作成 / 削除（ドラッグで長さ）   右クリック：メニュー   F1 キー一覧", "Click: add / delete (drag for length)   Right-click: menu   F1 keys");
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
