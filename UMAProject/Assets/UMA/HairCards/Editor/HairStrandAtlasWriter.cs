using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    /// <summary>Writes a strand bake to PNG textures and an atlas profile, and updates an existing atlas in place.</summary>
    internal static class HairStrandAtlasWriter
    {
        /// <summary>Baked strips draw roots at the top of the image, so their UV sets flip V.</summary>
        internal const bool RegionFlipV = true;
        internal const float AlbedoAlphaReference = 0.4f;

        internal enum Map { Albedo, Normal, AO, StrandID, Flow }
        internal static readonly string[] Suffixes = { "_Albedo", "_Normal", "_AO", "_StrandID", "_Flow" };

        internal static string TexturePath(string folder, string baseName, Map map) => folder + "/" + baseName + Suffixes[(int)map] + ".png";
        internal static string AtlasPath(string folder, string baseName) => folder + "/" + baseName + " Atlas.asset";

        /// <summary>Bake the settings and write the textures and atlas. Returns null when the bake produced nothing.</summary>
        internal static HairAtlasProfileAsset Write(HairStrandAtlasSettings settings, string folder, string baseName, HairAtlasProfileAsset existing = null)
        {
            if (settings == null) { Debug.LogWarning("Strand atlas: no settings to bake."); return null; }
            HairStrandAtlasBake bake = HairStrandTextureBaker.Bake(settings);
            return Write(bake, settings, folder, baseName, existing);
        }

        /// <summary>Write an already computed bake. Split from the bake so the file and atlas logic can be checked on its own.</summary>
        internal static HairAtlasProfileAsset Write(HairStrandAtlasBake bake, HairStrandAtlasSettings settings, string folder, string baseName, HairAtlasProfileAsset existing)
        {
            if (!IsUsable(bake, settings?.strips?.Count ?? 0, out string problem))
            {
                Debug.LogWarning("Strand atlas: nothing baked (" + problem + ").");
                return null;
            }
            folder = (folder ?? "Assets").Replace('\\', '/').TrimEnd('/');
            if (string.IsNullOrWhiteSpace(baseName)) baseName = "Hair Strands";
            foreach (char c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
            EnsureFolder(folder);

            int maxSize = MaxTextureSize(Mathf.Max(bake.width, bake.height));
            Texture2D albedo = WriteTexture(TexturePath(folder, baseName, Map.Albedo), bake.albedo, bake.width, bake.height, true, importer =>
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.mipMapsPreserveCoverage = true;
                importer.alphaTestReferenceValue = AlbedoAlphaReference;
                Common(importer, maxSize);
            });
            Texture2D normal = WriteTexture(TexturePath(folder, baseName, Map.Normal), bake.normal, bake.width, bake.height, false, importer =>
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.alphaSource = TextureImporterAlphaSource.None;
                Common(importer, maxSize);
            });
            Texture2D ao = WriteTexture(TexturePath(folder, baseName, Map.AO), bake.occlusion, bake.width, bake.height, false, importer => Linear(importer, maxSize));
            Texture2D strandId = WriteTexture(TexturePath(folder, baseName, Map.StrandID), bake.strandId, bake.width, bake.height, false, importer => Linear(importer, maxSize));
            Texture2D flow = WriteTexture(TexturePath(folder, baseName, Map.Flow), bake.flow, bake.width, bake.height, false, importer => Linear(importer, maxSize));

            HairAtlasProfileAsset atlas = existing;
            bool created = false;
            if (atlas == null)
            {
                string atlasPath = AtlasPath(folder, baseName);
                atlas = AssetDatabase.LoadAssetAtPath<HairAtlasProfileAsset>(atlasPath);
                if (atlas == null)
                {
                    atlas = ScriptableObject.CreateInstance<HairAtlasProfileAsset>();
                    atlas.name = baseName + " Atlas";
                    atlas.EnsureIntegrity();
                    created = true;
                    if (AssetDatabase.LoadMainAssetAtPath(atlasPath) != null) atlasPath = AssetDatabase.GenerateUniqueAssetPath(atlasPath);
                    AssetDatabase.CreateAsset(atlas, atlasPath);
                }
            }
            if (!created) Undo.RecordObject(atlas, "Bake Strand Atlas");

            atlas.albedo = albedo; atlas.normal = normal; atlas.mask = ao; atlas.strandIdMap = strandId; atlas.flowMap = flow;
            UpdateRegions(atlas, settings.strips, bake.stripRects);
            atlas.EnsureIntegrity();
            EditorUtility.SetDirty(atlas);

            if (atlas.material == null)
            {
                Material material = HairSweptShaderGUI.CreateMaterial(atlas, folder, baseName + " Hair");
                if (material != null)
                {
                    ApplyStrandDefaults(material, false);
                    EditorUtility.SetDirty(material);
                    AssetDatabase.SaveAssetIfDirty(material);
                }
                else Debug.LogWarning("Strand atlas: shader '" + HairSweptShaderGUI.ShaderName + "' not found; the atlas has no material.");
            }
            else
            {
                Rebind(atlas, atlas.material);
            }
            if (atlas.secondPassMaterial != null) Rebind(atlas, atlas.secondPassMaterial);
            AssetDatabase.SaveAssetIfDirty(atlas);
            return atlas;
        }

        /// <summary>Bake a recipe next to its asset, named after it, and remember the atlas in the recipe.</summary>
        internal static HairAtlasProfileAsset BakeRecipe(HairStrandAtlasRecipeAsset recipe)
        {
            if (recipe == null) return null;
            string path = AssetDatabase.GetAssetPath(recipe);
            if (string.IsNullOrEmpty(path)) { Debug.LogWarning("Strand atlas: save the recipe as an asset before baking."); return null; }
            HairAtlasProfileAsset atlas = Write(recipe.settings, RecipeFolder(recipe), recipe.name, recipe.output);
            if (atlas == null) return null;
            if (recipe.output != atlas) { Undo.RecordObject(recipe, "Bake Strand Atlas"); recipe.output = atlas; }
            // The recipe keeps the settings that made the atlas.
            EditorUtility.SetDirty(recipe);
            AssetDatabase.SaveAssetIfDirty(recipe);
            return atlas;
        }

        /// <summary>Recipe, atlas, textures and material from a library style. No stage needed.</summary>
        internal static HairAtlasProfileAsset BakeLibraryAtlas(HairStrandStyle style, string folder, string baseName)
        {
            folder = (folder ?? "Assets").Replace('\\', '/').TrimEnd('/');
            if (string.IsNullOrWhiteSpace(baseName)) baseName = style + " Strands";
            foreach (char c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
            EnsureFolder(folder);
            HairStrandAtlasRecipeAsset recipe = ScriptableObject.CreateInstance<HairStrandAtlasRecipeAsset>();
            recipe.name = baseName;
            recipe.style = style;
            recipe.settings = HairStrandLibrary.Create(style) ?? new HairStrandAtlasSettings();
            AssetDatabase.CreateAsset(recipe, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + baseName + ".asset"));
            return BakeRecipe(recipe);
        }

        internal static string RecipeFolder(HairStrandAtlasRecipeAsset recipe)
        {
            string path = AssetDatabase.GetAssetPath(recipe);
            return string.IsNullOrEmpty(path) ? null : Path.GetDirectoryName(path).Replace('\\', '/');
        }

        internal static bool IsUsable(HairStrandAtlasBake bake, int stripCount, out string problem)
        {
            problem = null;
            if (stripCount == 0) { problem = "no strips"; return false; }
            if (bake == null) { problem = "the baker returned no data"; return false; }
            if (bake.width <= 0 || bake.height <= 0) { problem = "the bake has no size"; return false; }
            int count = bake.width * bake.height;
            if (!Sized(bake.albedo, count) || !Sized(bake.normal, count) || !Sized(bake.occlusion, count) || !Sized(bake.strandId, count) || !Sized(bake.flow, count))
            { problem = "the baker returned no pixels"; return false; }
            if (bake.stripRects == null || bake.stripRects.Length != stripCount) { problem = "strip rectangles do not match the strips"; return false; }
            return true;
        }

        private static bool Sized(Color32[] pixels, int count) => pixels != null && pixels.Length == count;

        /// <summary>Strip regions are matched by name, so their stable Id, weight and flips survive a bake.
        /// Regions that match no strip are left untouched.</summary>
        internal static void UpdateRegions(HairAtlasProfileAsset atlas, List<HairStrandStrip> strips, Rect[] rects)
        {
            atlas.regions ??= new List<HairAtlasRegion>();
            var used = new HashSet<HairAtlasRegion>();
            for (int i = 0; i < strips.Count; i++)
            {
                HairStrandStrip strip = strips[i];
                string name = string.IsNullOrWhiteSpace(strip?.name) ? "Strip" : strip.name;
                HairAtlasRegion region = null;
                foreach (HairAtlasRegion candidate in atlas.regions)
                    if (candidate != null && !used.Contains(candidate) && string.Equals(candidate.name, name, StringComparison.Ordinal)) { region = candidate; break; }
                if (region == null)
                {
                    region = atlas.CreateRegion(name, rects[i]);
                    region.flipV = RegionFlipV;
                }
                region.uvRect = rects[i];
                region.tags = strip?.tags != null ? (string[])strip.tags.Clone() : Array.Empty<string>();
                used.Add(region);
            }
        }

        /// <summary>Strand map strengths so the new maps are visible. onlyIfZero leaves values the user set.</summary>
        internal static void ApplyStrandDefaults(Material material, bool onlyIfZero)
        {
            if (material == null) return;
            void Set(string property, float value)
            {
                if (!material.HasProperty(property)) return;
                if (onlyIfZero && Mathf.Abs(material.GetFloat(property)) > 1e-6f) return;
                material.SetFloat(property, value);
            }
            // Albedo RGB is a depth shade, already used by Atlas R Depth Shading; using it as colour too darkens twice.
            Set("_OcclusionStrength", 0.4f);
            Set("_RootDarkening", 0.2f);
            Set("_StrandIdColor", 0.12f);
            Set("_StrandIdShift", 0.05f);
            Set("_FlowStrength", 0.6f);
            Set("_StrandVariation", 0.08f);
            Set("_ClumpVariation", 0.05f);
            EditorUtility.SetDirty(material);
        }

        private static void Rebind(HairAtlasProfileAsset atlas, Material material)
        {
            if (material == null) return;
            Undo.RecordObject(material, "Bind Strand Atlas Textures");
            atlas.ApplyTexturesTo(material);
            EditorUtility.SetDirty(material);
            if (EditorUtility.IsPersistent(material)) AssetDatabase.SaveAssetIfDirty(material);
        }

        private static void Common(TextureImporter importer, int maxSize)
        {
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = maxSize;
        }

        private static void Linear(TextureImporter importer, int maxSize)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = false;
            Common(importer, maxSize);
        }

        internal static int MaxTextureSize(int size)
        {
            int result = 32;
            while (result < size && result < 16384) result *= 2;
            return result;
        }

        private static Texture2D WriteTexture(string path, Color32[] pixels, int width, int height, bool alpha, Action<TextureImporter> configure)
        {
            var texture = new Texture2D(width, height, alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false, true);
            byte[] png;
            try
            {
                texture.SetPixels32(pixels);
                texture.Apply(false);
                png = texture.EncodeToPNG();
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }

            bool isNew = AssetImporter.GetAtPath(path) == null;
            File.WriteAllBytes(FullPath(path), png);
            if (isNew)
            {
                // No AssetPostprocessor on purpose: adding one makes Unity reimport every texture in the project.
                // A new file is imported once with defaults and once more only if the settings differ.
                // An existing importer is left as the user set it.
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                if (AssetImporter.GetAtPath(path) is TextureImporter importer)
                {
                    string before = Snapshot(importer);
                    configure(importer);
                    if (Snapshot(importer) != before) importer.SaveAndReimport();
                }
            }
            else AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>The import settings this writer enforces, as one comparable string.</summary>
        internal static string Snapshot(TextureImporter importer) => string.Join("|",
            importer.textureType, importer.sRGBTexture, importer.alphaSource, importer.alphaIsTransparency,
            importer.mipmapEnabled, importer.mipMapsPreserveCoverage, importer.alphaTestReferenceValue.ToString("R"),
            importer.wrapMode, importer.maxTextureSize);

        private static string FullPath(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath), assetPath);

        internal static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
