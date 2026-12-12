#if UNITY_EDITOR

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;

namespace UMA.Editors.Tests
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public sealed class UMAMarkdownViewerTests
    {
        private static MethodInfo convertInlineMarkdown;
        private static MethodInfo applyLinkPresentation;
        private static Type linkTargetListType;

        [OneTimeSetUp]
        public void FindConverter()
        {
            convertInlineMarkdown = typeof(UMAMarkdownViewer).GetMethod(
                "ConvertInlineMarkdown",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(convertInlineMarkdown);
            applyLinkPresentation = typeof(UMAMarkdownViewer).GetMethod(
                "ApplyLinkPresentation",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(applyLinkPresentation);

            Type linkTargetType = typeof(UMAMarkdownViewer).GetNestedType(
                "LinkTarget",
                BindingFlags.NonPublic);
            Assert.NotNull(linkTargetType);
            linkTargetListType = typeof(List<>).MakeGenericType(linkTargetType);
        }

        [Test]
        [Category("UMA")]
        [Category("MarkdownViewer")]
        public void InlineCodePreservesMenuAndPathPunctuation()
        {
            string rendered = Convert("`Assets > Create/UMA/Core\\Material`");

            Assert.AreEqual(
                "<color=#c7254e>Assets > Create/UMA/Core\\Material</color>",
                rendered);
            Assert.IsFalse(rendered.Contains("&gt;"));
        }

        [Test]
        [Category("UMA")]
        [Category("MarkdownViewer")]
        public void AnchorLinkRendersLabelOnceAsClickableRichText()
        {
            const string label = "The essential mental model";
            string rendered = ConvertWithLinks(
                "[" + label + "](#the-essential-mental-model)",
                out int linkCount);

            Assert.AreEqual(1, linkCount);
            Assert.AreEqual(
                "<link=\"0\"><color=#2f75c0><b>" + label + "</b></color></link>",
                rendered);
            Assert.AreEqual(
                rendered.IndexOf(label, StringComparison.Ordinal),
                rendered.LastIndexOf(label, StringComparison.Ordinal));
        }

        private static string Convert(string markdown)
        {
            return (string)convertInlineMarkdown.Invoke(
                null,
                new object[] { markdown, null });
        }

        private static string ConvertWithLinks(string markdown, out int linkCount)
        {
            object links = Activator.CreateInstance(linkTargetListType);
            string rendered = (string)convertInlineMarkdown.Invoke(
                null,
                new[] { (object)markdown, links });
            linkCount = ((ICollection)links).Count;
            return rendered;
        }

        private static string PresentLinks(
            string richText,
            int linkCount,
            int hoveredLinkIndex,
            int animatedLinkIndex,
            int animatedSizePercent)
        {
            return (string)applyLinkPresentation.Invoke(
                null,
                new object[]
                {
                    richText,
                    linkCount,
                    hoveredLinkIndex,
                    animatedLinkIndex,
                    animatedSizePercent
                });
        }
    }
}

#endif
