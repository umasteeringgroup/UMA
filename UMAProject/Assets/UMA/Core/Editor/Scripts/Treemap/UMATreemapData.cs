using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>What kind of file a treemap block holds. Picks its flat colour and its legend entry.</summary>
    internal enum UMATreemapCategory
    {
        Textures,
        Models,
        Materials,
        Shaders,
        Scripts,
        Audio,
        Animation,
        ScenesPrefabs,
        DataAssets,
        TextDocs,
        Meta,
        Other,
    }

    /// <summary>One file or folder under Assets, with its size on disk.</summary>
    internal sealed class UMATreemapNode
    {
        public static readonly int CategoryCount = Enum.GetValues(typeof(UMATreemapCategory)).Length;

        public readonly string Name;
        /// <summary>Project-relative path with forward slashes, starting with "Assets".</summary>
        public readonly string AssetPath;
        public readonly bool IsFolder;
        public readonly UMATreemapNode Parent;
        public readonly List<UMATreemapNode> Children;
        public UMATreemapCategory Category;
        public long Size;
        public int FileCount;
        /// <summary>Folders only: bytes per <see cref="UMATreemapCategory"/> in the whole subtree.</summary>
        public readonly long[] CategorySizes;

        public UMATreemapNode(string name, string assetPath, bool isFolder, UMATreemapNode parent)
        {
            Name = name;
            AssetPath = assetPath;
            IsFolder = isFolder;
            Parent = parent;
            if (isFolder)
            {
                Children = new List<UMATreemapNode>();
                CategorySizes = new long[CategoryCount];
            }
            else
            {
                Children = new List<UMATreemapNode>(0);
            }
        }

        /// <summary>The category holding the most bytes (the file's own category for a file).</summary>
        public UMATreemapCategory DominantCategory
        {
            get
            {
                if (!IsFolder)
                {
                    return Category;
                }
                int best = (int)UMATreemapCategory.Other;
                long bestSize = -1;
                for (int i = 0; i < CategorySizes.Length; i++)
                {
                    if (CategorySizes[i] > bestSize)
                    {
                        bestSize = CategorySizes[i];
                        best = i;
                    }
                }
                return (UMATreemapCategory)best;
            }
        }

        /// <summary>Finds a descendant folder or file by project-relative path. Null when it is not in this tree.</summary>
        public UMATreemapNode Find(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return null;
            }
            assetPath = assetPath.Replace('\\', '/').TrimEnd('/');
            if (string.Equals(assetPath, AssetPath, StringComparison.OrdinalIgnoreCase))
            {
                return this;
            }
            if (!assetPath.StartsWith(AssetPath + "/", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            string[] parts = assetPath.Substring(AssetPath.Length + 1).Split('/');
            UMATreemapNode node = this;
            foreach (string part in parts)
            {
                UMATreemapNode next = null;
                foreach (UMATreemapNode child in node.Children)
                {
                    if (string.Equals(child.Name, part, StringComparison.OrdinalIgnoreCase))
                    {
                        next = child;
                        break;
                    }
                }
                if (next == null)
                {
                    return null;
                }
                node = next;
            }
            return node;
        }

        /// <summary>The deepest folder on the way to <paramref name="assetPath"/> that exists in this tree.</summary>
        public UMATreemapNode FindNearestFolder(string assetPath)
        {
            string path = (assetPath ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            while (!string.IsNullOrEmpty(path))
            {
                UMATreemapNode node = Find(path);
                if (node != null)
                {
                    return node.IsFolder ? node : node.Parent;
                }
                int slash = path.LastIndexOf('/');
                if (slash < 0)
                {
                    break;
                }
                path = path.Substring(0, slash);
            }
            return this;
        }
    }

    internal sealed class UMATreemapScanProgress
    {
        public int Files;
        public int Folders;
    }

    /// <summary>Walks a folder on disk and builds a <see cref="UMATreemapNode"/> tree. Safe to run off the main thread.</summary>
    internal static class UMATreemapScanner
    {
        const int MaxFolderDepth = 128;

        static readonly Dictionary<string, UMATreemapCategory> extensionCategories = BuildExtensionMap();

        /// <summary>True for names the Unity asset database ignores (hidden, "~" suffix, cvs, .tmp).</summary>
        internal static bool IsIgnored(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return true;
            }
            if (name[0] == '.' || name.EndsWith("~", StringComparison.Ordinal))
            {
                return true;
            }
            if (string.Equals(name, "cvs", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
        }

        internal static UMATreemapCategory CategoryOf(string fileName)
        {
            if (fileName.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
            {
                return UMATreemapCategory.Meta;
            }
            string ext = Path.GetExtension(fileName);
            if (string.IsNullOrEmpty(ext))
            {
                return UMATreemapCategory.Other;
            }
            return extensionCategories.TryGetValue(ext.ToLowerInvariant(), out UMATreemapCategory category) ? category : UMATreemapCategory.Other;
        }

        /// <summary>
        /// Scans <paramref name="fullPath"/> (a folder on disk) as the tree root named by <paramref name="assetPath"/>.
        /// Children of every folder are sorted largest first.
        /// </summary>
        internal static UMATreemapNode Scan(string fullPath, string assetPath, bool includeMeta, UMATreemapScanProgress progress, CancellationToken token)
        {
            assetPath = assetPath.Replace('\\', '/').TrimEnd('/');
            int slash = assetPath.LastIndexOf('/');
            string name = slash < 0 ? assetPath : assetPath.Substring(slash + 1);
            var root = new UMATreemapNode(name, assetPath, true, null);
            ScanFolder(new DirectoryInfo(fullPath), root, includeMeta, progress, token, 0);
            return root;
        }

        static void ScanFolder(DirectoryInfo dir, UMATreemapNode node, bool includeMeta, UMATreemapScanProgress progress, CancellationToken token, int depth)
        {
            FileSystemInfo[] entries;
            try
            {
                entries = dir.GetFileSystemInfos();
            }
            catch (Exception)
            {
                return;
            }

            foreach (FileSystemInfo entry in entries)
            {
                token.ThrowIfCancellationRequested();
                string entryName = entry.Name;
                if (IsIgnored(entryName))
                {
                    continue;
                }

                if (entry is DirectoryInfo subDir)
                {
                    if (depth >= MaxFolderDepth)
                    {
                        continue;
                    }
                    var child = new UMATreemapNode(entryName, node.AssetPath + "/" + entryName, true, node);
                    ScanFolder(subDir, child, includeMeta, progress, token, depth + 1);
                    node.Children.Add(child);
                    node.Size += child.Size;
                    node.FileCount += child.FileCount;
                    for (int i = 0; i < node.CategorySizes.Length; i++)
                    {
                        node.CategorySizes[i] += child.CategorySizes[i];
                    }
                    if (progress != null)
                    {
                        Interlocked.Increment(ref progress.Folders);
                    }
                }
                else if (entry is FileInfo file)
                {
                    UMATreemapCategory category = CategoryOf(entryName);
                    if (category == UMATreemapCategory.Meta && !includeMeta)
                    {
                        continue;
                    }
                    long length;
                    try
                    {
                        length = file.Length;
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    var child = new UMATreemapNode(entryName, node.AssetPath + "/" + entryName, false, node)
                    {
                        Category = category,
                        Size = length,
                        FileCount = 1,
                    };
                    node.Children.Add(child);
                    node.Size += length;
                    node.FileCount++;
                    node.CategorySizes[(int)category] += length;
                    if (progress != null)
                    {
                        Interlocked.Increment(ref progress.Files);
                    }
                }
            }

            node.Children.Sort(CompareLargestFirst);
        }

        static int CompareLargestFirst(UMATreemapNode a, UMATreemapNode b)
        {
            int bySize = b.Size.CompareTo(a.Size);
            return bySize != 0 ? bySize : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        static Dictionary<string, UMATreemapCategory> BuildExtensionMap()
        {
            var map = new Dictionary<string, UMATreemapCategory>(StringComparer.Ordinal);
            void Add(UMATreemapCategory category, params string[] extensions)
            {
                foreach (string ext in extensions)
                {
                    map[ext] = category;
                }
            }
            Add(UMATreemapCategory.Textures, ".png", ".jpg", ".jpeg", ".tga", ".tif", ".tiff", ".psd", ".exr", ".hdr", ".bmp", ".gif", ".iff", ".pict", ".dds", ".ktx", ".ktx2", ".astc", ".webp", ".cubemap", ".rendertexture");
            Add(UMATreemapCategory.Models, ".fbx", ".obj", ".blend", ".dae", ".3ds", ".max", ".ma", ".mb", ".dxf", ".skp", ".gltf", ".glb", ".usd", ".usda", ".usdc", ".abc", ".mesh");
            Add(UMATreemapCategory.Materials, ".mat", ".physicmaterial", ".physicsmaterial2d", ".terrainlayer");
            Add(UMATreemapCategory.Shaders, ".shader", ".shadergraph", ".shadersubgraph", ".hlsl", ".cginc", ".compute", ".glslinc", ".raytrace", ".shadervariants", ".vfx");
            Add(UMATreemapCategory.Scripts, ".cs", ".dll", ".pdb", ".asmdef", ".asmref", ".js", ".jslib", ".so", ".a", ".bundle", ".aar", ".jar", ".rsp");
            Add(UMATreemapCategory.Audio, ".wav", ".mp3", ".ogg", ".aif", ".aiff", ".flac", ".mod", ".it", ".s3m", ".xm", ".mixer", ".mp4", ".mov", ".webm", ".avi", ".m4v");
            Add(UMATreemapCategory.Animation, ".anim", ".controller", ".overridecontroller", ".mask", ".playable", ".signal");
            Add(UMATreemapCategory.ScenesPrefabs, ".unity", ".prefab", ".lighting");
            Add(UMATreemapCategory.DataAssets, ".asset", ".spriteatlas", ".spriteatlasv2", ".preset");
            Add(UMATreemapCategory.TextDocs, ".txt", ".json", ".md", ".xml", ".bytes", ".csv", ".yaml", ".yml", ".html", ".htm", ".pdf", ".uss", ".uxml", ".tss", ".rtf");
            return map;
        }
    }

    /// <summary>Squarified treemap layout (Bruls, Huizing, van Wijk).</summary>
    internal static class UMATreemapLayout
    {
        /// <summary>
        /// Lays <paramref name="items"/> (sorted largest first) into <paramref name="rect"/>, each block's area in
        /// proportion to its size. Items of size 0 get no block.
        /// </summary>
        internal static void Squarify(IList<UMATreemapNode> items, Rect rect, List<KeyValuePair<UMATreemapNode, Rect>> output)
        {
            int count = 0;
            double total = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Size <= 0)
                {
                    break;
                }
                total += items[i].Size;
                count++;
            }
            if (count == 0 || total <= 0 || rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            double scale = (double)rect.width * rect.height / total;
            double x = rect.x;
            double y = rect.y;
            double w = rect.width;
            double h = rect.height;
            int start = 0;

            while (start < count)
            {
                double side = Math.Min(w, h);
                if (side <= 0)
                {
                    break;
                }
                double side2 = side * side;
                double maxArea = items[start].Size * scale;
                int end = start;
                double rowArea = 0;
                double worst = double.MaxValue;
                while (end < count)
                {
                    double area = items[end].Size * scale;
                    double sum = rowArea + area;
                    double sum2 = sum * sum;
                    double ratio = Math.Max(side2 * maxArea / sum2, sum2 / (side2 * area));
                    if (end > start && ratio > worst)
                    {
                        break;
                    }
                    rowArea = sum;
                    worst = ratio;
                    end++;
                }

                bool lastRow = end >= count;
                double thickness = lastRow ? (w >= h ? w : h) : rowArea / side;
                if (w >= h)
                {
                    // A column on the left; blocks stacked top to bottom.
                    double cy = y;
                    for (int k = start; k < end; k++)
                    {
                        double length = k == end - 1 ? (y + h) - cy : side * (items[k].Size * scale) / rowArea;
                        output.Add(new KeyValuePair<UMATreemapNode, Rect>(items[k], new Rect((float)x, (float)cy, (float)thickness, (float)length)));
                        cy += length;
                    }
                    x += thickness;
                    w -= thickness;
                }
                else
                {
                    // A row along the top; blocks left to right.
                    double cx = x;
                    for (int k = start; k < end; k++)
                    {
                        double length = k == end - 1 ? (x + w) - cx : side * (items[k].Size * scale) / rowArea;
                        output.Add(new KeyValuePair<UMATreemapNode, Rect>(items[k], new Rect((float)cx, (float)y, (float)length, (float)thickness)));
                        cx += length;
                    }
                    y += thickness;
                    h -= thickness;
                }
                start = end;
            }
        }
    }
}
