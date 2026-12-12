using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UMA.Editors;
using UnityEditor;
using UnityEngine;

namespace UMA.TexturePaint.Editor.Tests
{
    public sealed class TexturePaintMigrationTests
    {
        [Test] public void InstallationAnchorResolvesPackagedResources()
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<ComputeShader>(
                TexturePaintAssets.ResolveInstallAssetPath("OverlayPainter/Shaders/StrokeRasterize.compute")), Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>(
                TexturePaintAssets.ResolveInstallAssetPath("OverlayPainter/Editor/Icons/TexturePaintIcons.png")), Is.Not.Null);
            Assert.Throws<ArgumentException>(() => TexturePaintAssets.ResolveInstallAssetPath("../Core"));
        }

        [Test] public void PersistentAvatarAssetsCannotLaunchScenePainting()
        {
            string path = UMAPathUtility.ResolveInstallAssetPath("Core/Defaults/UMADynamicCharacterAvatar.prefab");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null);
            var avatar = prefab.GetComponent<UMA.CharacterSystem.DynamicCharacterAvatar>();
            Assert.That(avatar, Is.Not.Null);
            var editor = UnityEditor.Editor.CreateEditor(avatar);
            try
            {
                var validate = typeof(TexturePaintPluginActions).GetMethod("CanPaintAvatar", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(validate.Invoke(null, new object[] { editor }), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(editor); }
        }
    }
}
