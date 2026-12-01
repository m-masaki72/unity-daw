using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace UniDAW.Composer
{
    public static class TextSync
    {
        /// <summary>入力欄（の内側の要素）にフォーカスがあるか。TextField のフォーカスは内側の TextInput に乗る。</summary>
        public static bool IsFocused(this TextField field)
        {
            for (var v = field.focusController?.focusedElement as VisualElement; v != null; v = v.parent)
                if (v == field) return true;
            return false;
        }

        /// <summary>
        /// 状態の文字列を入力欄に映す。入力中は触らない
        /// （IME の変換中に値を書き戻すと確定した文字が末尾に残り、打ちかけの文字も消える）。
        /// </summary>
        public static void SyncValue(this TextField field, string text)
        {
            text ??= "";
            if (field.value == text || field.IsFocused()) return;
            field.SetValueWithoutNotify(text);
        }

        /// <summary>
        /// IME の確定文字を自前で差し込む（Unity 6.6 の UI Toolkit の不具合よけ）。
        /// Unity は変換中の文字列を値の中に入れて表示し、確定時に 1 文字ずつ届く KeyDown で「変換中の分を消して差し込む」が、
        /// 変換中の文字列がフレームの終わりまで残るため 2 文字目以降の位置を誤り（「あいう」→「あうい」）、
        /// そのあとカーソルも変換中の文字数ぶん戻してしまう。確定の処理は Unity に任せ（止めると IME の状態が戻らず
        /// 候補ウィンドウが出なくなる）、変換中の文字列が消えたあとで値とカーソルを正しいものに置き直す。
        /// </summary>
        public static void FixImeCommit(this TextField field)
        {
            int frame = -1, compStart = 0, compLength = 0;
            string before = "", committed = "";
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                char c = e.character;
                if (e.keyCode != KeyCode.None || c < ' ' || field.isReadOnly || field.isDelayed) return;
                string comp = CompositionString();
                if (comp.Length == 0) return;
                if (frame != Time.frameCount)
                {
                    frame = Time.frameCount;
                    before = field.value ?? "";
                    compLength = comp.Length;
                    compStart = field.cursorIndex - compLength;
                    if (compStart < 0 || compStart + compLength > before.Length || string.CompareOrdinal(before, compStart, comp, 0, compLength) != 0)
                    {
                        compStart = Math.Clamp(field.cursorIndex, 0, before.Length);
                        compLength = 0;
                    }
                    committed = "";
                    field.schedule.Execute(() =>
                    {
                        string fixedText = before.Substring(0, compStart) + committed + before.Substring(compStart + compLength);
                        if (field.value != fixedText) field.value = fixedText;
                        int caret = compStart + committed.Length;
                        field.SelectRange(caret, caret);
                    });
                }
                committed += c;
            }, TrickleDown.TrickleDown);
        }

        static string CompositionString()
        {
            try { return Input.compositionString ?? ""; }
            catch (InvalidOperationException) { return ""; } // 新しい Input System だけのプロジェクト
        }
    }
}
