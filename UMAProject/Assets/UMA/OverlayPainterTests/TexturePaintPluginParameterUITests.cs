#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UMA.TexturePaint.Editor.Tests
{
    public sealed class TexturePaintPluginParameterUITests
    {
        [Test]
        public void AssigningClothPatternEnablesLegacyZeroOpacityWithoutOverwritingAuthoredAppearance()
        {
            var texture = new Texture2D(2, 2);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f);
            try
            {
                var saved = new TexturePaintPluginParameterSet();
                saved.Get("patternOpacity", true).number = 0;
                saved.Get("usePatternColor", true).boolean = false;
                var editing = saved.Clone();
                PluginManagerWindow.SetClothPatternSprite(editing, sprite);
                Assert.That(editing.Float("patternOpacity"), Is.EqualTo(1));
                Assert.That(saved.Float("patternOpacity"), Is.Zero, "The cloned inspector edit must not mutate saved state.");
                Assert.That(editing.Boolean("usePatternColor"), Is.False, "Preserve authored tint mode.");
                editing.Get("patternOpacity").number = .35f;
                PluginManagerWindow.SetClothPatternSprite(editing, null);
                PluginManagerWindow.SetClothPatternSprite(editing, sprite);
                Assert.That(editing.Float("patternOpacity"), Is.EqualTo(.35f));
                editing.Get("patternOpacity").number = 0;
                PluginManagerWindow.SetClothPatternSprite(editing, sprite);
                Assert.That(editing.Float("patternOpacity"), Is.Zero, "Reading or replacing an existing sprite must not re-enable it.");
            }
            finally { UnityEngine.Object.DestroyImmediate(sprite); UnityEngine.Object.DestroyImmediate(texture); }
        }
    }

    internal sealed class TexturePaintPluginParameterInputTestWindow:EditorWindow
    {
        internal Action draw;
        private void OnGUI()=>draw?.Invoke();
    }
}
#endif
