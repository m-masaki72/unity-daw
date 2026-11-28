namespace UniDAW
{
    /// <summary>画面の言語（ホストの設定に int で保存されるので値は固定）。</summary>
    public enum UiLanguage { Japanese = 0, English = 1 }

    /// <summary>
    /// 画面の文言の切り替え。訳は使う所に <c>Loc.T("日本語", "English")</c> の対で書く（表を別に持たない）。
    /// 言語はホスト（作曲画面）が起動時に設定する。Runtime 側の既定は日本語。
    /// </summary>
    public static class Loc
    {
        public static UiLanguage Language = UiLanguage.Japanese;

        public static bool English => Language == UiLanguage.English;

        public static string T(string ja, string en) => Language == UiLanguage.English ? en : ja;
    }
}
