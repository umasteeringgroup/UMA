using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// A trim to paint onto a slot's texture: a zipper, a row of stitching, piping, a hem, drawn along a path in
    /// the slot's UVs. Tools that know where trims go (the Clothes Designer, from a sewing pattern) describe
    /// them; a texture painter that is installed (the Overlay Painter) paints them, as editable layers.
    /// </summary>
    [Serializable]
    public sealed class UMATrimPath
    {
        /// <summary>The layer's name, for the artist.</summary>
        public string name;
        /// <summary>Which construction draws it: an id from <see cref="IUMATrimPainter.Constructions"/>.</summary>
        public string constructionId;
        /// <summary>The path, in the slot's UVs (0 to 1), in order.</summary>
        public List<Vector2> uv = new List<Vector2>();
        public bool closed;
        /// <summary>How wide the trim is, in UV units across the path.</summary>
        public float widthUV;
    }

    /// <summary>One way a trim can be drawn (a metal zipper, a twin-needle stitch...), as the painter lists it.</summary>
    public readonly struct UMATrimConstruction
    {
        public readonly string id;
        /// <summary>Where it sits in the painter's menu, "Fasteners and Distress/Metal Zipper" for example.</summary>
        public readonly string menuPath;

        public UMATrimConstruction(string id, string menuPath)
        {
            this.id = id;
            this.menuPath = menuPath;
        }
    }

    /// <summary>A texture painter that can paint trims onto a slot.</summary>
    public interface IUMATrimPainter
    {
        /// <summary>The painter's name, for buttons and messages.</summary>
        string Name { get; }
        /// <summary>The constructions trims can use.</summary>
        IReadOnlyList<UMATrimConstruction> Constructions { get; }
        /// <summary>
        /// Opens the painter on <paramref name="slot"/>, drawn with <paramref name="overlay"/>, with one editable
        /// layer for each trim. False, with the reason in <paramref name="message"/>, when it could not.
        /// </summary>
        bool PaintTrims(SlotDataAsset slot, OverlayDataAsset overlay, IReadOnlyList<UMATrimPath> trims, out string message);
    }

    /// <summary>
    /// Where a trim painter registers itself, so tools that describe trims can hand them over without
    /// depending on it. Null while no painter is installed.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMATrimPainting
    {
        public static IUMATrimPainter Painter { get; private set; }

        public static void Register(IUMATrimPainter painter) => Painter = painter;

        public static void Unregister(IUMATrimPainter painter)
        {
            if (Painter == painter) Painter = null;
        }

        /// <summary>The menu path of a construction, or null when the painter (or the construction) is missing.</summary>
        public static string MenuPathOf(string constructionId)
        {
            if (Painter == null || string.IsNullOrEmpty(constructionId)) return null;
            foreach (UMATrimConstruction c in Painter.Constructions) if (c.id == constructionId) return c.menuPath;
            return null;
        }

        // ---- Trims kept with a slot ---------------------------------------------------------------

        /// <summary>Starts the line of the slot importer's user data that holds its trims.</summary>
        private const string StoreMarker = "UMA.TrimPaths:";

        [Serializable]
        private sealed class StoredTrimPaths
        {
            public int version = 1;
            public List<UMATrimPath> trims = new List<UMATrimPath>();
        }

        /// <summary>
        /// The trims kept with <paramref name="slot"/> (<see cref="StoreTrims"/>), or null when it has none. They are in
        /// the slot's .meta file, in its importer's user data: editor-only, never in a build, and they move, rename and
        /// export with the slot.
        /// </summary>
        public static List<UMATrimPath> StoredTrims(SlotDataAsset slot)
        {
            AssetImporter importer = ImporterOf(slot);
            if (importer == null || string.IsNullOrEmpty(importer.userData)) return null;
            foreach (string line in importer.userData.Replace("\r", string.Empty).Split('\n'))
            {
                if (!line.StartsWith(StoreMarker, StringComparison.Ordinal)) continue;
                try
                {
                    StoredTrimPaths stored = JsonUtility.FromJson<StoredTrimPaths>(line.Substring(StoreMarker.Length));
                    return stored != null && stored.version == 1 && stored.trims != null && stored.trims.Count > 0 ? stored.trims : null;
                }
                catch (ArgumentException)
                {
                    return null;
                }
            }
            return null;
        }

        /// <summary>
        /// Keeps <paramref name="trims"/> with <paramref name="slot"/>, in place of any it had (none or empty takes them
        /// away), so a texture painter can be handed them whenever the slot is opened later. Other user data on the
        /// importer is kept. False when the slot is not the main asset of a file in the project.
        /// </summary>
        public static bool StoreTrims(SlotDataAsset slot, IReadOnlyList<UMATrimPath> trims)
        {
            AssetImporter importer = ImporterOf(slot);
            if (importer == null) return false;
            string before = importer.userData ?? string.Empty;
            var lines = new List<string>();
            foreach (string line in before.Replace("\r", string.Empty).Split('\n'))
            {
                if (line.Length > 0 && !line.StartsWith(StoreMarker, StringComparison.Ordinal)) lines.Add(line);
            }
            if (trims != null && trims.Count > 0)
            {
                lines.Add(StoreMarker + JsonUtility.ToJson(new StoredTrimPaths { trims = new List<UMATrimPath>(trims) }));
            }
            string after = string.Join("\n", lines);
            if (after == before) return true;
            // The import that writes the .meta loads the slot again from its file: what is only in memory would be lost.
            if (EditorUtility.IsDirty(slot)) AssetDatabase.SaveAssetIfDirty(slot);
            importer.userData = after;
            importer.SaveAndReimport();
            return true;
        }

        /// <summary>Gives <paramref name="to"/> (a copy of <paramref name="from"/> with the same UVs) the trims kept with <paramref name="from"/>.</summary>
        public static bool CopyStoredTrims(SlotDataAsset from, SlotDataAsset to) => StoreTrims(to, StoredTrims(from));

        private static AssetImporter ImporterOf(SlotDataAsset slot)
        {
            if (slot == null || !EditorUtility.IsPersistent(slot) || !AssetDatabase.IsMainAsset(slot)) return null;
            string path = AssetDatabase.GetAssetPath(slot);
            return string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path);
        }
    }
}
