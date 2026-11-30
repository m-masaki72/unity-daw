using NUnit.Framework;
using UniDAW.Composer;

namespace UniDAW.Tests
{
    public class LocTests
    {
        [TearDown]
        public void Reset() => Loc.Language = UiLanguage.Japanese;

        [Test]
        public void English_SwitchesArraysHelpAndKeyHelp()
        {
            Loc.Language = UiLanguage.English;
            Assert.AreEqual("Melody", ClaudePrompt.PartName(null, 0));
            StringAssert.StartsWith("0xy Arpeggio", FxText.Help(FxType.Arpeggio));
            StringAssert.StartsWith("Key commands (", KeyHelp.Text(DawKeyPreset.Cubase));

            Loc.Language = UiLanguage.Japanese;
            Assert.AreEqual("メロディ", ClaudePrompt.PartName(null, 0));
        }

        [Test]
        public void Pref_SavesAndLoadsThroughPlatform()
        {
            var p = new BasicDawPlatform();
            UiLanguagePref.Save(p, UiLanguage.English);
            Loc.Language = UiLanguage.Japanese;
            UiLanguagePref.Load(p);
            Assert.AreEqual(UiLanguage.English, Loc.Language);
        }
    }
}
