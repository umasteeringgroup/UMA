using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// Converts textures to 8-bit RGBA PNG from their full-resolution, uncompressed source pixels.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMATexturePngConverter
    {
        public enum Mode
        {
            /// <summary>Replace the file with a PNG of the same name, keeping its GUID and import settings.</summary>
            ReplaceInPlace,
            /// <summary>Write a PNG next to the original and copy the original's import settings to it.</summary>
            CreateCopy
        }

        public sealed class Result
        {
            public string SourceGuid, SourcePath, OutputPath, OutputGuid, Message;
            public bool Converted, Failed;
            public long BytesBefore, BytesAfter;
        }

        private static readonly string[] HighDynamicRangeExtensions = { ".exr", ".hdr" };

        public static List<Result> Convert(IList<string> guids, Mode mode, bool relinkOverlays,
            Func<float, string, bool> progress = null)
        {
            var results = new List<Result>();
            var pendingMoves = new List<(Result result, byte[] png)>();
            for (int i = 0; i < guids.Count; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var result = new Result { SourceGuid = guids[i], SourcePath = path, BytesBefore = FileSize(path) };
                results.Add(result);
                if (progress != null && progress((float)i / Math.Max(1, guids.Count), path))
                {
                    result.Message = "Not processed (cancelled).";
                    continue;
                }

                try
                {
                    string skip = GetSkipReason(path, mode);
                    if (skip != null) { result.Message = "Skipped: " + skip; continue; }

                    byte[] png = EncodeSourceAsPng(path);
                    if (mode == Mode.ReplaceInPlace)
                    {
                        result.OutputPath = Path.ChangeExtension(path, ".png").Replace('\\', '/');
                        pendingMoves.Add((result, png));
                    }
                    else
                    {
                        WriteCopy(result, png, relinkOverlays);
                    }
                }
                catch (Exception exception)
                {
                    result.Failed = true;
                    result.Message = "Failed: " + exception.Message;
                }
            }

            if (pendingMoves.Count > 0) ReplaceInPlace(pendingMoves);
            return results;
        }

        /// <summary>Returns why a texture is not converted, or null when it can be.</summary>
        public static string GetSkipReason(string path, Mode mode)
        {
            string blocker = UMATextureToolsOperations.GetWriteBlocker(path);
            if (blocker != null) return blocker;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".png") return "already a PNG.";
            if (HighDynamicRangeExtensions.Contains(extension))
                return "HDR images would lose their range as 8-bit PNG.";
            string converted = GetConvertedPngPath(path);
            if (converted != null)
                return AlreadyConvertedReason + " to " + Path.GetFileName(converted) + ".";
            if (mode == Mode.ReplaceInPlace)
            {
                string target = Path.ChangeExtension(path, ".png");
                if (File.Exists(target) || File.Exists(target + ".meta"))
                    return Path.GetFileName(target) + " already exists. Use Create Copy, or move that file first.";
                if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                    return "the image file is read-only.";
            }
            return null;
        }

        /// <summary>
        /// Reads the image's own pixels: full resolution, uncompressed, no sRGB or normal-map
        /// conversion. The importer settings are put back afterwards.
        /// </summary>
        private static byte[] EncodeSourceAsPng(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".jpg" || extension == ".jpeg")
            {
                var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                try
                {
                    if (!decoded.LoadImage(File.ReadAllBytes(path), false)) throw new InvalidDataException("Unity could not decode the JPEG file.");
                    return EncodePixels(decoded.GetPixels32(), decoded.width, decoded.height);
                }
                finally { UnityEngine.Object.DestroyImmediate(decoded); }
            }

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var savedSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(savedSettings);
            var savedPlatforms = new List<TextureImporterPlatformSettings> { importer.GetDefaultPlatformTextureSettings() };
            savedPlatforms.AddRange(GetPlatformNames(importer).Select(importer.GetPlatformTextureSettings));
            try
            {
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.textureType = TextureImporterType.Default;
                settings.textureShape = TextureImporterShape.Texture2D;
                settings.readable = true;
                settings.mipmapEnabled = false;
                settings.npotScale = TextureImporterNPOTScale.None;
                settings.alphaSource = TextureImporterAlphaSource.FromInput;
                settings.alphaIsTransparency = false;
                importer.SetTextureSettings(settings);
                TextureImporterPlatformSettings defaults = importer.GetDefaultPlatformTextureSettings();
                defaults.maxTextureSize = 16384;
                defaults.textureCompression = TextureImporterCompression.Uncompressed;
                defaults.crunchedCompression = false;
                importer.SetPlatformTextureSettings(defaults);
                foreach (string platform in GetPlatformNames(importer))
                {
                    TextureImporterPlatformSettings overrideSettings = importer.GetPlatformTextureSettings(platform);
                    if (!overrideSettings.overridden) continue;
                    overrideSettings.overridden = false;
                    importer.SetPlatformTextureSettings(overrideSettings);
                }
                importer.SaveAndReimport();

                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null) throw new InvalidDataException("The texture could not be loaded.");
                if (!texture.isReadable) throw new InvalidDataException("The texture could not be made readable.");
                return EncodePixels(texture.GetPixels32(), texture.width, texture.height);
            }
            finally
            {
                // Put the original import settings back. The .meta file is never written directly:
                // Unity can hold it open right after an import.
                importer.SetTextureSettings(savedSettings);
                foreach (TextureImporterPlatformSettings platform in savedPlatforms) importer.SetPlatformTextureSettings(platform);
                importer.SaveAndReimport();
            }
        }

        /// <summary>Names of the platforms that have their own entry in the importer (not Default).</summary>
        public static List<string> GetPlatformNames(TextureImporter importer)
        {
            var names = new List<string>();
            using var serialized = new SerializedObject(importer);
            SerializedProperty platforms = serialized.FindProperty("m_PlatformSettings");
            string defaultName = importer.GetDefaultPlatformTextureSettings().name;
            for (int i = 0; platforms != null && i < platforms.arraySize; i++)
            {
                string name = platforms.GetArrayElementAtIndex(i).FindPropertyRelative("m_BuildTarget").stringValue;
                if (string.IsNullOrEmpty(name) || name == defaultName || names.Contains(name)) continue;
                names.Add(name);
            }
            return names;
        }

        private static byte[] EncodePixels(Color32[] pixels, int width, int height)
        {
            var output = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            try
            {
                output.SetPixels32(pixels);
                output.Apply(false, false);
                byte[] png = output.EncodeToPNG();
                if (png == null || png.Length == 0) throw new InvalidDataException("PNG encoding returned no data.");
                return png;
            }
            finally { UnityEngine.Object.DestroyImmediate(output); }
        }

        /// <summary>
        /// Renames each image to .png with AssetDatabase.MoveAsset, which keeps its .meta (GUID and
        /// import settings), and writes the PNG bytes before Unity imports the renamed file. Every
        /// reference to the texture therefore still works.
        /// </summary>
        private static void ReplaceInPlace(List<(Result result, byte[] png)> moves)
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var (result, png) in moves)
                {
                    string error = AssetDatabase.MoveAsset(result.SourcePath, result.OutputPath);
                    if (!string.IsNullOrEmpty(error))
                    {
                        result.Failed = true;
                        result.Message = "Failed: " + error;
                        continue;
                    }
                    try
                    {
                        File.WriteAllBytes(result.OutputPath, png);
                        result.Converted = true;
                    }
                    catch (Exception exception)
                    {
                        // Put the original back under its own name; its bytes were not touched.
                        AssetDatabase.MoveAsset(result.OutputPath, result.SourcePath);
                        result.Failed = true;
                        result.Message = "Failed: " + exception.Message;
                    }
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var (result, _) in moves)
                    if (result.Converted) AssetDatabase.ImportAsset(result.OutputPath, ImportAssetOptions.ForceUpdate);
            }
            finally { AssetDatabase.StopAssetEditing(); }

            foreach (var (result, _) in moves)
            {
                if (!result.Converted) continue;
                result.OutputGuid = AssetDatabase.AssetPathToGUID(result.OutputPath);
                result.BytesAfter = FileSize(result.OutputPath);
                result.Message = result.OutputGuid == result.SourceGuid
                    ? $"Replaced with {Path.GetFileName(result.OutputPath)}; GUID, references and import settings kept."
                    : $"Replaced with {Path.GetFileName(result.OutputPath)}, but Unity gave it a new GUID; check references.";
            }
        }

        private static void WriteCopy(Result result, byte[] png, bool relinkOverlays)
        {
            string source = result.SourcePath;
            string target = Path.ChangeExtension(source, ".png").Replace('\\', '/');
            if (File.Exists(target)) target = AssetDatabase.GenerateUniqueAssetPath(
                Path.Combine(Path.GetDirectoryName(source) ?? "Assets", Path.GetFileNameWithoutExtension(source) + "_converted.png").Replace('\\', '/'));
            File.WriteAllBytes(target, png);
            AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);

            var from = (TextureImporter)AssetImporter.GetAtPath(source);
            var to = AssetImporter.GetAtPath(target) as TextureImporter;
            if (to == null) throw new InvalidDataException("No texture importer was created for " + target);
            CopyImportSettings(from, to);
            to.SaveAndReimport();

            result.OutputPath = target;
            result.OutputGuid = AssetDatabase.AssetPathToGUID(target);
            result.BytesAfter = FileSize(target);
            result.Converted = true;
            result.Message = "Created " + Path.GetFileName(target) + " with the original's import settings.";
            if (relinkOverlays)
            {
                int relinked = RelinkOverlays(AssetDatabase.LoadAssetAtPath<Texture>(source), AssetDatabase.LoadAssetAtPath<Texture>(target));
                result.Message += relinked > 0 ? $" Updated {relinked} overlay(s) to use it." : " No overlays referenced the original.";
            }
        }

        /// <summary>Copies texture and per-platform import settings from one importer to another.</summary>
        public static void CopyImportSettings(TextureImporter from, TextureImporter to)
        {
            var settings = new TextureImporterSettings();
            from.ReadTextureSettings(settings);
            to.SetTextureSettings(settings);
            to.SetPlatformTextureSettings(from.GetDefaultPlatformTextureSettings());
            foreach (string name in GetPlatformNames(from)) to.SetPlatformTextureSettings(from.GetPlatformTextureSettings(name));
        }

        /// <summary>Points every overlay that uses <paramref name="oldTexture"/> at <paramref name="newTexture"/>.</summary>
        public static int RelinkOverlays(Texture oldTexture, Texture newTexture)
        {
            if (oldTexture == null || newTexture == null) return 0;
            string oldPath = AssetDatabase.GetAssetPath(oldTexture);
            IEnumerable<string> overlayPaths = AssetDatabase.FindAssets("t:OverlayDataAsset")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => AssetDatabase.GetDependencies(p, false).Contains(oldPath, StringComparer.OrdinalIgnoreCase));
            return RelinkOverlays(oldTexture, newTexture, overlayPaths);
        }

        /// <summary>Points the overlays in the given asset files that use <paramref name="oldTexture"/> at <paramref name="newTexture"/>.</summary>
        public static int RelinkOverlays(Texture oldTexture, Texture newTexture, IEnumerable<string> overlayPaths)
        {
            if (oldTexture == null || newTexture == null) return 0;
            int updated = 0;
            foreach (string overlayPath in overlayPaths)
            {
                foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(overlayPath))
                {
                    if (!(asset is OverlayDataAsset overlay)) continue;
                    Texture[] list = overlay.textureList;
                    bool uses = overlay.alphaMask == oldTexture || (list != null && list.Contains(oldTexture));
                    if (!uses) continue;
                    Undo.RecordObject(overlay, "Relink overlay texture");
                    for (int t = 0; list != null && t < list.Length; t++)
                    {
                        if (list[t] != oldTexture) continue;
                        list[t] = newTexture;
                        if (overlay.textureNames != null && t < overlay.textureNames.Length) overlay.textureNames[t] = newTexture.name;
                    }
                    overlay.textureList = list;
                    if (overlay.alphaMask == oldTexture) overlay.alphaMask = newTexture;
                    EditorUtility.SetDirty(overlay);
                    AssetDatabase.SaveAssetIfDirty(overlay);
                    updated++;
                }
            }
            return updated;
        }

        #region Images that were already converted

        public const string AlreadyConvertedReason = "already converted";

        /// <summary>
        /// An image (for example a .psd) with a PNG of the same name in the same folder: it was
        /// converted before, so the overlays can use the PNG and the original can go.
        /// </summary>
        public sealed class ConvertedPair
        {
            public string SourceGuid, SourcePath, PngPath, PngGuid;
            /// <summary>Overlay asset files that use the original.</summary>
            public readonly List<string> Overlays = new List<string>();
            /// <summary>Other assets (materials, prefabs, scenes...) that use the original. These are not changed, so the original is kept.</summary>
            public readonly List<string> OtherUsers = new List<string>();
            /// <summary>Assets that already use the PNG.</summary>
            public readonly List<string> PngUsers = new List<string>();
            /// <summary>True when the PNG's import settings differ from the original's.</summary>
            public bool SettingsDiffer;
            /// <summary>Why the pair is left alone, or null when it can be replaced.</summary>
            public string Blocker;
            public string Message;
            public bool Replaced, Failed;
        }

        // Files of these kinds hold no references to other assets, so the reference check skips them.
        private static readonly HashSet<string> NonReferencingExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cs", ".dll", ".asmdef", ".asmref", ".shader", ".hlsl", ".cginc", ".compute", ".txt", ".md", ".json", ".bytes", ".xml", ".pdf", ".csv",
            ".png", ".jpg", ".jpeg", ".tga", ".tif", ".tiff", ".psd", ".exr", ".hdr", ".bmp", ".gif", ".iff", ".pict", ".dds", ".ktx", ".ktx2", ".astc", ".webp",
            ".wav", ".mp3", ".ogg", ".aif", ".aiff", ".ttf", ".otf"
        };

        /// <summary>
        /// Returns the PNG of the same name next to a non-PNG image, or null when there is none.
        /// HDR images are left out: a PNG next to them is usually a preview, not a conversion.
        /// </summary>
        public static string GetConvertedPngPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".png" || HighDynamicRangeExtensions.Contains(extension)) return null;
            string png = Path.ChangeExtension(path, ".png").Replace('\\', '/');
            if (string.Equals(png, path, StringComparison.OrdinalIgnoreCase) || !File.Exists(png)) return null;
            return AssetImporter.GetAtPath(png) is TextureImporter ? png : null;
        }

        /// <summary>
        /// Finds, for each image that already has a PNG of the same name, every asset in the project
        /// that uses the original and whether the two import the same way. Nothing is changed.
        /// </summary>
        public static List<ConvertedPair> ReviewConvertedPairs(IList<string> guids, Func<float, string, bool> progress = null)
        {
            var pairs = new List<ConvertedPair>();
            var bySource = new Dictionary<string, ConvertedPair>(StringComparer.OrdinalIgnoreCase);
            var byPng = new Dictionary<string, List<ConvertedPair>>(StringComparer.OrdinalIgnoreCase);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string png = GetConvertedPngPath(path);
                if (png == null || bySource.ContainsKey(path)) continue;
                var pair = new ConvertedPair { SourceGuid = guid, SourcePath = path, PngPath = png, PngGuid = AssetDatabase.AssetPathToGUID(png) };
                pairs.Add(pair);
                bySource[path] = pair;
                if (!byPng.TryGetValue(png, out List<ConvertedPair> list)) byPng[png] = list = new List<ConvertedPair>();
                list.Add(pair);
            }
            if (pairs.Count == 0) return pairs;

            string[] assets = AssetDatabase.GetAllAssetPaths()
                .Where(p => p.StartsWith("Assets/", StringComparison.Ordinal) && !NonReferencingExtensions.Contains(Path.GetExtension(p)) && !AssetDatabase.IsValidFolder(p))
                .ToArray();
            for (int i = 0; i < assets.Length; i++)
            {
                if (progress != null && (i & 63) == 0 && progress((float)i / assets.Length, assets[i]))
                {
                    foreach (ConvertedPair pair in pairs) pair.Blocker = "the reference check was cancelled.";
                    return pairs;
                }
                foreach (string dependency in AssetDatabase.GetDependencies(assets[i], false))
                {
                    if (bySource.TryGetValue(dependency, out ConvertedPair pair))
                    {
                        if (IsOverlayFile(assets[i])) pair.Overlays.Add(assets[i]);
                        else pair.OtherUsers.Add(assets[i]);
                    }
                    if (byPng.TryGetValue(dependency, out List<ConvertedPair> pngPairs))
                        foreach (ConvertedPair p in pngPairs) p.PngUsers.Add(assets[i]);
                }
            }

            foreach (ConvertedPair pair in pairs)
            {
                var source = AssetImporter.GetAtPath(pair.SourcePath) as TextureImporter;
                var png = AssetImporter.GetAtPath(pair.PngPath) as TextureImporter;
                pair.SettingsDiffer = source != null && png != null && ImportSignature(source) != ImportSignature(png);
                pair.Blocker = GetPairBlocker(pair);
            }
            return pairs;
        }

        private static string GetPairBlocker(ConvertedPair pair)
        {
            string blocker = UMATextureToolsOperations.GetWriteBlocker(pair.SourcePath);
            if (blocker != null) return blocker;
            if ((File.GetAttributes(pair.SourcePath) & FileAttributes.ReadOnly) != 0) return "the image file is read-only.";
            if (pair.OtherUsers.Count > 0)
                return $"also used by {pair.OtherUsers.Count} asset(s) that are not overlays ({string.Join(", ", pair.OtherUsers.Take(3).Select(Path.GetFileName))}" +
                    (pair.OtherUsers.Count > 3 ? ", ..." : string.Empty) + "). Point them at the PNG first.";
            if (pair.SettingsDiffer && pair.Overlays.Count > 0)
            {
                if (pair.PngUsers.Count > 0)
                    return $"{Path.GetFileName(pair.PngPath)} imports differently and is already used by {pair.PngUsers.Count} other asset(s), so its settings are not changed.";
                string pngBlocker = UMATextureToolsOperations.GetWriteBlocker(pair.PngPath);
                if (pngBlocker != null) return Path.GetFileName(pair.PngPath) + " imports differently and its settings cannot be changed: " + pngBlocker;
            }
            return null;
        }

        /// <summary>
        /// Points the overlays that use each original at its PNG, gives the PNG the original's import
        /// settings when they differ (only when nothing else uses the PNG), saves only those overlays,
        /// and moves the original to the trash. A pair with a <see cref="ConvertedPair.Blocker"/> is
        /// left alone, and an original that any asset still references afterwards is kept.
        /// </summary>
        public static void ReplaceConvertedPairs(IList<ConvertedPair> pairs, Func<float, string, bool> progress = null)
        {
            for (int i = 0; i < pairs.Count; i++)
            {
                ConvertedPair pair = pairs[i];
                if (pair.Blocker != null) { pair.Message = "Left alone: " + pair.Blocker; continue; }
                if (progress != null && progress((float)i / Math.Max(1, pairs.Count), pair.SourcePath))
                {
                    pair.Message = "Not processed (cancelled).";
                    continue;
                }
                try
                {
                    var notes = new List<string>();
                    if (pair.SettingsDiffer && pair.Overlays.Count > 0)
                    {
                        var to = (TextureImporter)AssetImporter.GetAtPath(pair.PngPath);
                        CopyImportSettings((TextureImporter)AssetImporter.GetAtPath(pair.SourcePath), to);
                        to.SaveAndReimport();
                        notes.Add($"gave {Path.GetFileName(pair.PngPath)} the original's import settings");
                    }

                    var oldTexture = AssetDatabase.LoadAssetAtPath<Texture>(pair.SourcePath);
                    var newTexture = AssetDatabase.LoadAssetAtPath<Texture>(pair.PngPath);
                    if (pair.Overlays.Count > 0)
                    {
                        if (oldTexture == null || newTexture == null) throw new InvalidDataException("The original or the PNG could not be loaded.");
                        int relinked = RelinkOverlays(oldTexture, newTexture, pair.Overlays);
                        notes.Add($"updated {relinked} overlay(s)");
                        List<string> still = pair.Overlays.Where(p => ReferencesObject(p, oldTexture)).ToList();
                        if (still.Count > 0)
                        {
                            pair.Failed = true;
                            pair.Message = $"Kept: {string.Join(", ", still.Select(Path.GetFileName))} still use(s) the original in another field; {string.Join("; ", notes)}.";
                            continue;
                        }
                    }

                    if (!AssetDatabase.MoveAssetToTrash(pair.SourcePath))
                    {
                        pair.Failed = true;
                        pair.Message = "The original could not be moved to the trash" + (notes.Count > 0 ? "; " + string.Join("; ", notes) : string.Empty) + ".";
                        continue;
                    }
                    pair.Replaced = true;
                    notes.Add($"moved {Path.GetFileName(pair.SourcePath)} to the trash");
                    pair.Message = $"Now uses {Path.GetFileName(pair.PngPath)}: " + string.Join("; ", notes) + ".";
                }
                catch (Exception exception)
                {
                    pair.Failed = true;
                    pair.Message = "Failed: " + exception.Message;
                }
            }
        }

        private static bool IsOverlayFile(string path)
        {
            Type type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return type != null && typeof(OverlayDataAsset).IsAssignableFrom(type);
        }

        /// <summary>True when any serialized field of any object in the asset file points at <paramref name="target"/>.</summary>
        private static bool ReferencesObject(string assetPath, UnityEngine.Object target)
        {
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (asset == null) continue;
                using var serialized = new SerializedObject(asset);
                SerializedProperty property = serialized.GetIterator();
                bool enterChildren = true;
                while (property.Next(enterChildren))
                {
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == target) return true;
                    enterChildren = property.propertyType != SerializedPropertyType.String;
                }
            }
            return false;
        }

        /// <summary>The texture settings plus every overridden platform, as text, for comparing two importers.</summary>
        private static string ImportSignature(TextureImporter importer)
        {
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            var text = new System.Text.StringBuilder(EditorJsonUtility.ToJson(settings));
            TextureImporterPlatformSettings defaults = importer.GetDefaultPlatformTextureSettings();
            text.Append('|').Append(defaults.maxTextureSize).Append(',').Append(defaults.textureCompression).Append(',')
                .Append(defaults.crunchedCompression).Append(',').Append(defaults.compressionQuality).Append(',').Append(defaults.format)
                .Append(',').Append(defaults.resizeAlgorithm);
            foreach (string name in GetPlatformNames(importer).OrderBy(n => n, StringComparer.Ordinal))
            {
                TextureImporterPlatformSettings platform = importer.GetPlatformTextureSettings(name);
                if (!platform.overridden) continue;
                text.Append('|').Append(name).Append(':').Append(platform.maxTextureSize).Append(',').Append(platform.format)
                    .Append(',').Append(platform.compressionQuality).Append(',').Append(platform.textureCompression);
            }
            return text.ToString();
        }

        #endregion

        private static long FileSize(string path) => !string.IsNullOrEmpty(path) && File.Exists(path) ? new FileInfo(path).Length : 0;
    }
}
