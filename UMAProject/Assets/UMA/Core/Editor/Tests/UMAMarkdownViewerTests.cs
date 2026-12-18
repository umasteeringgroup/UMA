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

        [TestCase("Assets/UMA/Docs/!GettingStarted.md", true, false, true)]
        [TestCase("Assets/Folder With Spaces/Guide.MD", true, false, true)]
        [TestCase("Assets/Notes/readme.markdown", true, false, true)]
        [TestCase("Assets/UMA/Docs/!GettingStarted.md", false, false, false)]
        [TestCase("Assets/UMA/Docs/!GettingStarted.md", true, true, false)]
        [TestCase("Assets/UMA/Core/Scripts/UMASettings.cs", true, false, false)]
        [TestCase("Assets/Notes/readme.txt", true, false, false)]
        [TestCase("", true, false, false)]
        [TestCase(null, true, false, false)]
        [Category("UMA")]
        [Category("MarkdownViewer")]
        public void OpenFromProjectWindowGoesToViewerOnlyForMarkdownWithSettingOn(
            string path,
            bool settingEnabled,
            bool textEditorRequested,
            bool expected)
        {
            MethodInfo shouldOpen = typeof(UMAMarkdownViewer).GetMethod(
                "ShouldOpenInViewer",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(shouldOpen);

            bool actual = (bool)shouldOpen.Invoke(
                null,
                new object[] { path, settingEnabled, textEditorRequested });

            Assert.AreEqual(expected, actual);
        }

        [Test]
        [Category("UMA")]
        [Category("MarkdownViewer")]
        public void OpenMarkdownInViewerSettingIsOnByDefault()
        {
            UMASettings settings = UnityEngine.ScriptableObject.CreateInstance<UMASettings>();
            try
            {
                Assert.IsTrue(settings.openMarkdownInViewer);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        [Category("UMA")]
        [Category("MarkdownViewer")]
        public void ViewerRegistersAnOpenAssetHandler()
        {
            MethodInfo handler = typeof(UMAMarkdownViewer).GetMethod(
                "OpenMarkdownAsset",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(handler);
            Assert.AreEqual(typeof(bool), handler.ReturnType);
            Assert.IsTrue(
                handler.IsDefined(typeof(UnityEditor.Callbacks.OnOpenAssetAttribute), false),
                "Double-click and Open reach the viewer through OnOpenAsset.");

            bool found = false;
            foreach (MethodInfo registered in UnityEditor.TypeCache.GetMethodsWithAttribute<UnityEditor.Callbacks.OnOpenAssetAttribute>())
            {
                if (registered.DeclaringType == typeof(UMAMarkdownViewer) && registered.Name == handler.Name)
                {
                    found = true;
                    break;
                }
            }

            Assert.IsTrue(found, "Unity must list the viewer's handler among its open-asset callbacks.");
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
