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
    }
}
