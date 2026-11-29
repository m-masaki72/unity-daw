using NUnit.Framework;
using UniDAW.Composer;
using UnityEngine.UIElements;

namespace UniDAW.Tests
{
    public class MixerKnobTests
    {
        [Test]
        public void ParseNumber_IgnoresUnitsAndFullWidth()
        {
            Assert.AreEqual(-3.5f, NumberEntry.ParseNumber("-3.5 dB"));
            Assert.AreEqual(2f, NumberEntry.ParseNumber("＋２"));
            Assert.AreEqual(40f, NumberEntry.ParseNumber("40%"));
            Assert.AreEqual(1.5f, NumberEntry.ParseNumber("1,5"));
            Assert.IsNull(NumberEntry.ParseNumber("abc"));
            Assert.IsNull(NumberEntry.ParseNumber(""));
        }

        [Test]
        public void ParsePan_AcceptsLeftRightCentre()
        {
            Assert.AreEqual(0f, NumberEntry.ParsePan("c"));
            Assert.AreEqual(-0.5f, NumberEntry.ParsePan("L32"));
            Assert.AreEqual(1f, NumberEntry.ParsePan("R64"));
            Assert.AreEqual(1f, NumberEntry.ParsePan("R99"), "範囲外は丸める");
            Assert.AreEqual(-0.25f, NumberEntry.ParsePan("-16"));
            Assert.IsNull(NumberEntry.ParsePan("x"));
        }

        [Test]
        public void Knob_ShowsValueAndMarksMovedFromDefault()
        {
            var k = new Knob("LO", -12f, 12f, 0f, 0.5f, v => v.ToString("0"));
            var val = k.Q<Label>(className: "cd-knob-val");
            Assert.AreEqual("0", val.text);
            Assert.IsFalse(k.ClassListContains("moved"));
            k.SetValueWithoutNotify(30f);
            Assert.AreEqual(12f, k.Value, "範囲に丸める");
            Assert.AreEqual("12", val.text);
            Assert.IsTrue(k.ClassListContains("moved"));
            k.SetValueWithoutNotify(0f);
            Assert.IsFalse(k.ClassListContains("moved"));
        }
    }
}
