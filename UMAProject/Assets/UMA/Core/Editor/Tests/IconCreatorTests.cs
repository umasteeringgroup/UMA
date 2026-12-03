#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.Tests
{
    public sealed class IconCreatorTests
    {

        [Test]
        [Category("UMA")]
        [Category("IconCreator")]
        public void CameraCaptureUsesIconDimensions()
        {
            GameObject gameObject = new GameObject("Icon Creator capture test");
            RenderTexture renderTexture = null;
            Texture2D loadedTexture = null;
            string outputPath = Path.Combine(
                Path.GetTempPath(),
                "UMAIconCreator_" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                Camera camera = gameObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.1f, 0.7f, 0.2f, 1f);
                camera.cullingMask = 0;
                renderTexture = new RenderTexture(32, 24, 24, RenderTextureFormat.ARGB32);
                renderTexture.Create();
                camera.targetTexture = renderTexture;

                IconCreator iconCreator = gameObject.AddComponent<IconCreator>();
                iconCreator.IconDimensions = new Vector2(19f, 11f);
                iconCreator.CaptureSupersampling = 2;

                bool captured = (bool)InvokePrivate(
                    iconCreator,
                    "CaptureRenderTextureToPng",
                    camera,
                    outputPath);

                Assert.IsTrue(captured);
                Assert.IsTrue(File.Exists(outputPath));

                loadedTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                Assert.IsTrue(loadedTexture.LoadImage(File.ReadAllBytes(outputPath)));
                Assert.AreEqual(19, loadedTexture.width);
                Assert.AreEqual(11, loadedTexture.height);
                Assert.AreSame(renderTexture, camera.targetTexture);

                Color centerPixel = loadedTexture.GetPixel(loadedTexture.width / 2, loadedTexture.height / 2);
                Assert.Greater(centerPixel.g, centerPixel.r);
                Assert.Greater(centerPixel.g, centerPixel.b);
            }
            finally
            {
                if (loadedTexture != null)
                {
                    UnityEngine.Object.DestroyImmediate(loadedTexture);
                }
                if (renderTexture != null)
                {
                    Camera camera = gameObject.GetComponent<Camera>();
                    if (camera != null)
                    {
                        camera.targetTexture = null;
                    }
                    renderTexture.Release();
                    UnityEngine.Object.DestroyImmediate(renderTexture);
                }
                UnityEngine.Object.DestroyImmediate(gameObject);
                if (File.Exists(outputPath))
                {
                    File.Delete(outputPath);
                }
            }
        }

        [Test]
        [Category("UMA")]
        [Category("IconCreator")]
        public void ThumbnailWriteOverwritesImportedTextureWithoutChangingGuid()
        {
            string folderName = "IconCreatorTests_" + Guid.NewGuid().ToString("N");
            string assetFolder = "Assets/" + folderName;
            string absoluteFolder = Path.Combine(Application.dataPath, folderName);
            string assetPath = assetFolder + "/ExistingThumbnail.png";
            string absolutePath = Path.Combine(absoluteFolder, "ExistingThumbnail.png");
            Texture2D initialTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Texture2D replacementTexture = new Texture2D(8, 4, TextureFormat.RGBA32, false);
            UMAWardrobeRecipe recipe = ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
            FileStream thumbnailLock = null;
            System.Threading.Tasks.Task releaseLock = null;
            try
            {
                AssetDatabase.CreateFolder("Assets", folderName);
                File.WriteAllBytes(absolutePath, initialTexture.EncodeToPNG());
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

                TextureImporter textureImporter = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                Assert.IsNotNull(textureImporter);
                textureImporter.textureType = TextureImporterType.Sprite;
                textureImporter.spriteImportMode = SpriteImportMode.Single;
                textureImporter.SaveAndReimport();

                string originalGuid = AssetDatabase.AssetPathToGUID(assetPath);
                Assert.IsNotEmpty(originalGuid);
                Sprite importedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                Assert.IsNotNull(importedSprite);
                Assert.IsNotNull(importedSprite.texture);
                recipe.wardrobeRecipeThumbs.Add(new WardrobeRecipeThumb("Test Race", importedSprite));

                byte[] replacementBytes = replacementTexture.EncodeToPNG();
                recipe.wardrobeRecipeThumbs[0].thumb = null;
                InvokePrivateStatic(
                    typeof(IconCreator),
                    "UnloadThumbnailAsset",
                    assetPath);
                importedSprite = null;
                EditorUtility.UnloadUnusedAssetsImmediate(false);

                thumbnailLock = File.Open(
                    absolutePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read);
                FileStream lockToRelease = thumbnailLock;
                releaseLock = System.Threading.Tasks.Task.Run(() =>
                {
                    System.Threading.Thread.Sleep(100);
                    lockToRelease.Dispose();
                });
                InvokePrivateStatic(
                    typeof(IconCreator),
                    "WriteThumbnailFile",
                    absolutePath,
                    replacementBytes);
                releaseLock.Wait();
                Assert.IsEmpty(Directory.GetFiles(absoluteFolder, "*.tmp"));
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

                importedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                Assert.IsNotNull(importedSprite);
                Assert.AreEqual(8, importedSprite.texture.width);
                Assert.AreEqual(4, importedSprite.texture.height);
                Assert.AreEqual(originalGuid, AssetDatabase.AssetPathToGUID(assetPath));
            }
            finally
            {
                thumbnailLock?.Dispose();
                releaseLock?.Wait(1000);
                if (recipe != null)
                {
                    UnityEngine.Object.DestroyImmediate(recipe);
                }
                if (replacementTexture != null)
                {
                    UnityEngine.Object.DestroyImmediate(replacementTexture);
                }
                if (initialTexture != null)
                {
                    UnityEngine.Object.DestroyImmediate(initialTexture);
                }
                AssetDatabase.DeleteAsset(assetFolder);
                if (Directory.Exists(absoluteFolder))
                {
                    Directory.Delete(absoluteFolder, true);
                }
            }
        }

        private static string NormalizePath(string path)
        {
            return Path.GetFullPath(path).Replace('\\', '/');
        }

        private static object InvokePrivate(object target, string methodName, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, "Missing method: " + methodName);
            return method.Invoke(target, arguments);
        }

        private static object InvokePrivateStatic(
            Type targetType,
            string methodName,
            params object[] arguments)
        {
            MethodInfo method = targetType.GetMethod(
                methodName,
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(method, "Missing method: " + methodName);
            return method.Invoke(null, arguments);
        }
    }

}
#endif
