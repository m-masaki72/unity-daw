using UnityEngine;

namespace UniDAW.Composer
{
    /// <summary>画面の言語の保存と読み込み（ホストの設定に保存。未設定なら OS の言語：日本語以外は英語）。</summary>
    public static class UiLanguagePref
    {
        const string PrefKey = "UniDAW.Language";

        public static UiLanguage SystemDefault =>
            Application.systemLanguage == SystemLanguage.Japanese ? UiLanguage.Japanese : UiLanguage.English;

        public static void Load(IDawPlatform platform) =>
            Loc.Language = (UiLanguage)platform.GetInt(PrefKey, (int)SystemDefault);

        public static void Save(IDawPlatform platform, UiLanguage language)
        {
            Loc.Language = language;
            platform.SetInt(PrefKey, (int)language);
        }

        public static string DisplayName(UiLanguage language) => language == UiLanguage.English ? "English" : "日本語";
    }
}
