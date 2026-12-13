#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

namespace UMA.ClothesDesigner.Editor.Tests
{
    /// <summary>The try-on's raised arms: split between collarbone and upper arm as a body moves.</summary>
    public sealed class TryOnPoseTests
    {
        [TestCase(90f, 180f)]
        public void Split_AddsUpToTheWholeMove(float from, float to)
        {
            DesignerSession.SplitArmRaise(from, to, true, out float shoulder, out float arm);
            Assert.That(shoulder + arm, Is.EqualTo(to - from).Within(1e-4f));
        }

        [Test]
        public void WithoutShoulderBones_TheArmDoesItAll()
        {
            DesignerSession.SplitArmRaise(90f, 150f, false, out float shoulder, out float arm);
            Assert.That(shoulder, Is.EqualTo(0f));
            Assert.That(arm, Is.EqualTo(60f));
        }
    }
}
#endif
