using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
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

    /// <summary>One file or folder under the scanned folder (Assets, or a folder picked with Browse), with its size on disk.</summary>
    internal sealed class UMATreemapNode
    {
        public static readonly int CategoryCount = Enum.GetValues(typeof(UMATreemapCategory)).Length;

        public readonly string Name;
        /// <summary>
        /// Path with forward slashes: project-relative starting with "Assets", or for a browsed folder the folder's
        /// full disk path followed by the path inside it.
        /// </summary>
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
            assetPath = assetPath.Replace('\\', '/');
            if (assetPath.Length > 1)
            {
                assetPath = assetPath.TrimEnd('/');
            }
            if (string.Equals(assetPath, AssetPath, StringComparison.OrdinalIgnoreCase))
            {
                return this;
            }
            // Only a file-system root ("/") already ends in a separator.
            string prefix = AssetPath.EndsWith("/", StringComparison.Ordinal) ? AssetPath : AssetPath + "/";
            if (!assetPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            string[] parts = assetPath.Substring(prefix.Length).Split('/');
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
        /// <summary>Folders and files that could not be read (no access, gone, path too long).</summary>
        public int Skipped;
    }

    /// <summary>Tells a linked folder (symbolic link, junction) from a real one. Safe to call off the main thread.</summary>
    internal static class UMATreemapFolderLinks
    {
        const uint ReparseTagMountPoint = 0xA0000003; // junctions and mounted volumes
        const uint ReparseTagSymlink = 0xA000000C;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Win32FindData
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint Reserved0; // the reparse tag when FILE_ATTRIBUTE_REPARSE_POINT is set
            public uint Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string FileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string AlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileW(string fileName, out Win32FindData data);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool FindClose(IntPtr handle);

        /// <summary>
        /// True for a folder that points somewhere else. On Windows only symbolic links and junctions count:
        /// cloud-file folders (OneDrive and the like) are reparse points too, but hold their own files.
        /// When the kind cannot be read, the folder is treated as a link (skipped rather than risk a loop).
        /// </summary>
        internal static bool IsLink(DirectoryInfo dir)
        {
            FileAttributes attributes;
            try
            {
                attributes = dir.Attributes;
            }
            catch (Exception)
            {
                // Unreadable; ScanFolder reports it as skipped when it tries to list it.
                return false;
            }
            if ((attributes & FileAttributes.ReparsePoint) == 0)
            {
                return false;
            }
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return true;
            }
            try
            {
                IntPtr handle = FindFirstFileW(dir.FullName, out Win32FindData data);
                if (handle == IntPtr.Zero || handle == new IntPtr(-1))
                {
                    return true;
                }
                FindClose(handle);
                return data.Reserved0 == ReparseTagMountPoint || data.Reserved0 == ReparseTagSymlink;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }

    /// <summary>Walks a folder on disk and builds a <see cref="UMATreemapNode"/> tree. Safe to run off the main thread.</summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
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
        /// Children of every folder are sorted largest first. Folders and files that cannot be read are left out and
        /// counted in <see cref="UMATreemapScanProgress.Skipped"/>; a root that cannot be read throws.
        /// </summary>
        /// <param name="diskFolder">
        /// True for a folder that is not the project's Assets folder: every file counts (the asset database's ignore
        /// rules do not apply) and linked folders (symbolic links, junctions) are not followed, so nothing is counted
        /// twice and link loops cannot run away.
        /// </param>
        internal static UMATreemapNode Scan(string fullPath, string assetPath, bool includeMeta, UMATreemapScanProgress progress, CancellationToken token, bool diskFolder = false)
        {
            assetPath = assetPath.Replace('\\', '/');
            if (assetPath.Length > 1)
            {
                assetPath = assetPath.TrimEnd('/');
            }
            int slash = assetPath.LastIndexOf('/');
            string name = slash < 0 || slash == assetPath.Length - 1 ? assetPath : assetPath.Substring(slash + 1);
            var root = new UMATreemapNode(name, assetPath, true, null);
            ScanFolder(new DirectoryInfo(fullPath), root, includeMeta, diskFolder, progress, token, 0);
            return root;
        }

        static void ScanFolder(DirectoryInfo dir, UMATreemapNode node, bool includeMeta, bool diskFolder, UMATreemapScanProgress progress, CancellationToken token, int depth)
        {
            FileSystemInfo[] entries;
            try
            {
                entries = dir.GetFileSystemInfos();
            }
            catch (Exception e)
            {
                if (depth == 0)
                {
                    throw new IOException("Cannot read " + dir.FullName + ": " + e.Message, e);
                }
                CountSkipped(progress);
                return;
            }

            // A node's own path ends in "/" only for a file-system root ("/"); never double the separator.
            string prefix = node.AssetPath.EndsWith("/", StringComparison.Ordinal) ? node.AssetPath : node.AssetPath + "/";

            foreach (FileSystemInfo entry in entries)
            {
                token.ThrowIfCancellationRequested();
                string entryName;
                try
                {
                    entryName = entry.Name;
                }
                catch (Exception)
                {
                    CountSkipped(progress);
                    continue;
                }
                if (string.IsNullOrEmpty(entryName) || (!diskFolder && IsIgnored(entryName)))
                {
                    continue;
                }

                if (entry is DirectoryInfo subDir)
                {
                    if (depth >= MaxFolderDepth)
                    {
                        continue;
                    }
                    if (diskFolder && UMATreemapFolderLinks.IsLink(subDir))
                    {
                        continue;
                    }
                    var child = new UMATreemapNode(entryName, prefix + entryName, true, node);
                    ScanFolder(subDir, child, includeMeta, diskFolder, progress, token, depth + 1);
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
                        CountSkipped(progress);
                        continue;
                    }
                    var child = new UMATreemapNode(entryName, prefix + entryName, false, node)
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

        static void CountSkipped(UMATreemapScanProgress progress)
        {
            if (progress != null)
            {
                Interlocked.Increment(ref progress.Skipped);
            }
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
