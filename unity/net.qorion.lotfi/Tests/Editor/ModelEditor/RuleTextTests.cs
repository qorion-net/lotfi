using Lotfi.Unity.Editor.ModelEditor;
using NUnit.Framework;

namespace Lotfi.Unity.Editor.Tests.ModelEditor
{
    /// <summary>Rewriting rule text: renames touch exactly the words the parser reads as that variable or term.</summary>
    public sealed class RuleTextTests
    {
        [TestCase("if speed is fast then alarm is on", "if velocity is fast then alarm is on")]
        [TestCase("if speedy is fast and speed is slow then alarm is on", "if speedy is fast and velocity is slow then alarm is on")]
        [TestCase("if (speed is fast or speed_2 is slow) and speed is not very slow then alarm is on", "if (velocity is fast or speed_2 is slow) and velocity is not very slow then alarm is on")]
        [TestCase("if Speed is fast then alarm is on", "if Speed is fast then alarm is on")]
        [TestCase("if a is speed then speed is speed", "if a is speed then velocity is speed")]
        [TestCase("IF speed IS fast THEN alarm IS on", "IF velocity IS fast THEN alarm IS on")]
        [TestCase("if speed is fast then alarm is on # speed is fast", "if velocity is fast then alarm is on # speed is fast")]
        [TestCase("if speed is", "if velocity is")]
        [TestCase("if speed", "if speed")]
        public void RenamingAVariableRewritesItsPropositionsAndConsequents(string text, string expected)
        {
            Assert.That(RuleText.RenameVariable(text, "speed", "velocity"), Is.EqualTo(expected));
        }

        [TestCase("if speed is low and load is low then alarm is low", "if speed is slow and load is low then alarm is low")]
        [TestCase("if speed is not very low then alarm is on", "if speed is not very slow then alarm is on")]
        [TestCase("if speed is somewhat lowest or speed is low then alarm is on", "if speed is somewhat lowest or speed is slow then alarm is on")]
        [TestCase("if speed is low load is low then alarm is on", "if speed is slow load is low then alarm is on")]
        [TestCase("if (speed is low) then alarm is low with 0.5", "if (speed is slow) then alarm is low with 0.5")]
        [TestCase("if low is low then alarm is on", "if low is low then alarm is on")]
        public void RenamingATermRewritesOnlyTheTermsOfItsVariable(string text, string expected)
        {
            Assert.That(RuleText.RenameTerm(text, "speed", "low", "slow"), Is.EqualTo(expected));
        }

        [Test]
        public void RenamingAConsequentTermRewritesItsConsequents()
        {
            Assert.That(
                RuleText.RenameTerm("if speed is low then alarm is low and siren is low", "alarm", "low", "quiet"),
                Is.EqualTo("if speed is low then alarm is quiet and siren is low"));
        }

        [Test]
        public void UnicodeNamesAreWholeWords()
        {
            const string text = "if obsługa is kiepska or obsługa_2 is dobra then napiwek is skąpy";

            Assert.That(RuleText.RenameVariable(text, "obsługa", "jakość"), Is.EqualTo("if jakość is kiepska or obsługa_2 is dobra then napiwek is skąpy"));
            Assert.That(RuleText.RenameTerm(text, "napiwek", "skąpy", "mały"), Is.EqualTo("if obsługa is kiepska or obsługa_2 is dobra then napiwek is mały"));
        }

        [TestCase("if a is b then c is d with 0.5", "if a is b then c is d", 0.5)]
        [TestCase("if a is b then c is d WITH .25", "if a is b then c is d", 0.25)]
        [TestCase("if a is b then c is d with 1", "if a is b then c is d", 1.0)]
        [TestCase("if a is b then c is d with 0", "if a is b then c is d", 0.0)]
        public void ATrailingWeightIsSplitOff(string text, string expected, double weight)
        {
            Assert.That(RuleText.SplitWeight(text, out var split), Is.EqualTo(expected));
            Assert.That(split, Is.EqualTo(weight));
        }

        [TestCase("if a is b then c is d with 1.5")]
        [TestCase("if a is b then c is d with")]
        [TestCase("if a is b then c is d with x")]
        [TestCase("if a is b then c is d with 0.5 # note")]
        [TestCase("if a is with then c is d")]
        public void TextWithoutAValidTrailingWeightIsLeftForTheParser(string text)
        {
            Assert.That(RuleText.SplitWeight(text, out var weight), Is.EqualTo(text));
            Assert.That(weight, Is.Null);
        }

        [Test]
        public void ARuleIsOneLine()
        {
            Assert.That(RuleText.SingleLine("  if a is b\r\nthen c is d\n"), Is.EqualTo("if a is b then c is d"));
        }
    }
}
