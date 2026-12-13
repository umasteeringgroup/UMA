using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// Shows the size of everything under Assets as a treemap (flat colours, nested folders).
    /// Double-click a folder to drill into it; the view never goes above the scanned folder.
    /// Browse picks any folder on disk instead, inside the project or not; such a folder is read from disk only
    /// (file kinds come from the extension, never from the asset database).
    /// </summary>
    public sealed class UMATreemapWindow : EditorWindow
    {
        const string RootAssetPath = "Assets";
        const float HeaderHeight = 16f;
        const float Padding = 3f;
        const float MinNestWidth = 40f;
        const float MinNestHeight = 34f;
        const int MaxCells = 30000;
        const float TooltipWidth = 320f;

        static readonly string[] depthLabels = { "Depth 1", "Depth 2", "Depth 3", "Depth 4", "Depth 5", "Depth 6" };

        static readonly Color[] categoryColors =
        {
            new Color(0.36f, 0.60f, 0.86f), // Textures
            new Color(0.93f, 0.60f, 0.30f), // Models
            new Color(0.86f, 0.46f, 0.62f), // Materials
            new Color(0.62f, 0.80f, 0.30f), // Shaders
            new Color(0.40f, 0.74f, 0.46f), // Scripts
            new Color(0.66f, 0.52f, 0.86f), // Audio
            new Color(0.33f, 0.76f, 0.74f), // Animation
            new Color(0.92f, 0.80f, 0.34f), // Scenes & Prefabs
            new Color(0.78f, 0.66f, 0.50f), // Data assets
            new Color(0.62f, 0.68f, 0.76f), // Text & Docs
            new Color(0.48f, 0.48f, 0.48f), // Meta
            new Color(0.62f, 0.62f, 0.62f), // Other
        };

        static readonly string[] categoryNames =
        {
            "Textures", "Models", "Materials", "Shaders", "Scripts", "Audio & Video", "Animation",
            "Scenes & Prefabs", "Data assets (.asset)", "Text & Docs", ".meta", "Other",
        };

        struct Cell
        {
            public Rect Rect;
            public UMATreemapNode Node;
            public int Depth;
            public bool IsContainer;
        }

        [SerializeField] string currentPath = RootAssetPath;
        [SerializeField] string selectedPath;
        [SerializeField] int maxDepth = 3;
        [SerializeField] bool includeMeta;
        /// <summary>Full disk path of the folder picked with Browse; empty while the window shows the project's Assets.</summary>
        [SerializeField] string browsedFolder;

        [NonSerialized] UMATreemapNode root;
        [NonSerialized] UMATreemapNode current;
        [NonSerialized] UMATreemapNode selected;
        [NonSerialized] UMATreemapNode hovered;
        [NonSerialized] readonly List<Cell> cells = new List<Cell>();
        [NonSerialized] Rect layoutRect;
        [NonSerialized] bool layoutDirty = true;
        [NonSerialized] bool cellsCapped;

        [NonSerialized] Task<UMATreemapNode> scanTask;
        [NonSerialized] CancellationTokenSource scanCancel;
        [NonSerialized] UMATreemapScanProgress scanProgress;
        [NonSerialized] double nextScanRepaint;
        [NonSerialized] string scanError;
        [NonSerialized] DateTime scanTime;
        [NonSerialized] int scanSkipped;

        [NonSerialized] GUIStyle labelStyle;
        [NonSerialized] GUIStyle boldLabelStyle;
        [NonSerialized] GUIStyle centeredStyle;
        [NonSerialized] readonly GUIContent tempContent = new GUIContent();

        [MenuItem("UMA/View Treemap", priority = 23)]
        public static void Open()
        {
            OpenWindow();
        }

        /// <summary>
        /// Opens the treemap on a folder under Assets. Before the scan finishes the folder is remembered and
        /// shown when it does; a folder the last scan did not see shows its nearest parent until Rescan.
        /// A window showing a browsed folder goes back to Assets.
        /// </summary>
        public static UMATreemapWindow Open(string assetFolder)
        {
            UMATreemapWindow window = OpenWindow();
            window.ShowProjectFolder(assetFolder);
            return window;
        }

        [MenuItem("Assets/UMA/View Treemap", false, 2001)]
        static void OpenForSelectedFolder()
        {
            string folder = SelectedFolder();
            if (folder != null)
            {
                Open(folder);
            }
        }

        [MenuItem("Assets/UMA/View Treemap", true)]
        static bool CanOpenForSelectedFolder()
        {
            return SelectedFolder() != null;
        }

        /// <summary>The folder selected in the Project window when it is Assets or a folder under it.</summary>
        static string SelectedFolder()
        {
            string path = UMAProjectSelection.GetSelectedFolder();
            if (path == null)
            {
                return null;
            }
            // Package folders are not scanned; the treemap only covers Assets.
            return path == RootAssetPath || path.StartsWith(RootAssetPath + "/", StringComparison.Ordinal) ? path : null;
        }

        static UMATreemapWindow OpenWindow()
        {
            var window = GetWindow<UMATreemapWindow>();
            window.titleContent = new GUIContent("UMA Treemap");
            window.minSize = new Vector2(420f, 300f);
            window.Show();
            return window;
        }

        void ShowFolder(string assetFolder)
        {
            if (string.IsNullOrEmpty(assetFolder))
            {
                return;
            }
            if (root == null)
            {
                // Still scanning (or the scan failed): the scan shows currentPath when it completes.
                currentPath = assetFolder;
                SetSelected(null);
                Repaint();
                return;
            }
            UMATreemapNode node = root.FindNearestFolder(assetFolder);
            if (node != null && node != current)
            {
                NavigateTo(node);
                SetSelected(null);
            }
        }

        bool IsBrowsing => !string.IsNullOrEmpty(browsedFolder);

        /// <summary>The name of the scanned folder, for messages.</summary>
        string RootLabel
        {
            get
            {
                if (root != null)
                {
                    return root.Name;
                }
                return IsBrowsing ? browsedFolder : RootAssetPath;
            }
        }

        /// <summary>A browsed folder's tree path: its full path with forward slashes, no trailing separator except for "/".</summary>
        static string TreePathOf(string fullPath)
        {
            string path = fullPath.Replace('\\', '/');
            return path.Length > 1 ? path.TrimEnd('/') : path;
        }

        /// <summary>The project path ("Assets" or "Assets/...") of a full disk path, or null when it is not under Assets.</summary>
        static string AssetFolderOf(string fullPath)
        {
            string dataPath;
            try
            {
                dataPath = TreePathOf(Path.GetFullPath(Application.dataPath));
            }
            catch (Exception)
            {
                return null;
            }
            string path = TreePathOf(fullPath);
            if (string.Equals(path, dataPath, StringComparison.OrdinalIgnoreCase))
            {
                return RootAssetPath;
            }
            if (path.StartsWith(dataPath + "/", StringComparison.OrdinalIgnoreCase))
            {
                return RootAssetPath + path.Substring(dataPath.Length);
            }
            return null;
        }

        /// <summary>Forgets the current tree, so the next scan's result (or its error) is what the window shows.</summary>
        void ClearTree()
        {
            CancelScan();
            root = null;
            current = null;
            hovered = null;
            SetSelected(null);
            cells.Clear();
            layoutDirty = true;
            scanError = null;
            scanSkipped = 0;
        }

        /// <summary>Shows a folder under Assets, switching back from a browsed folder (and rescanning Assets) when needed.</summary>
        void ShowProjectFolder(string assetFolder)
        {
            if (!IsBrowsing)
            {
                ShowFolder(assetFolder);
                return;
            }
            browsedFolder = null;
            ClearTree();
            currentPath = string.IsNullOrEmpty(assetFolder) ? RootAssetPath : assetFolder;
            StartScan();
        }

        /// <summary>Scans a folder anywhere on disk and shows it as the top of the treemap.</summary>
        void ShowDiskFolder(string fullPath)
        {
            browsedFolder = fullPath;
            ClearTree();
            currentPath = TreePathOf(fullPath);
            StartScan();
        }

        void BrowseForFolder()
        {
            string start = IsBrowsing ? browsedFolder : Path.GetDirectoryName(Application.dataPath);
            string picked;
            try
            {
                picked = EditorUtility.OpenFolderPanel("Choose a folder to show in the treemap", start, string.Empty);
            }
            catch (Exception e)
            {
                Debug.LogWarning("UMA Treemap: could not open the folder browser. " + e.Message);
                return;
            }
            if (string.IsNullOrEmpty(picked))
            {
                return;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(picked);
                if (!Directory.Exists(fullPath))
                {
                    ShowNotification(new GUIContent("Folder not found:\n" + picked));
                    return;
                }
            }
            catch (Exception e)
            {
                ShowNotification(new GUIContent("Cannot open that folder:\n" + e.Message));
                return;
            }

            // Assets or a folder under it is the project view, drilled in; anything else is read from disk only.
            string assetFolder = AssetFolderOf(fullPath);
            if (assetFolder != null)
            {
                ShowProjectFolder(assetFolder);
            }
            else
            {
                ShowDiskFolder(fullPath);
            }
        }

        void OnEnable()
        {
            wantsMouseMove = true;
            EditorApplication.update += OnEditorUpdate;
            if (root == null && scanTask == null)
            {
                StartScan();
            }
        }

        void OnDisable()
        {
            EditorApplication.update -= OnEditorUpdate;
            CancelScan();
        }

        // ---------------------------------------------------------------- scanning

        void StartScan()
        {
            CancelScan();
            scanError = null;
            scanProgress = new UMATreemapScanProgress();
            scanCancel = new CancellationTokenSource();
            bool disk = IsBrowsing;
            string fullPath = disk ? browsedFolder : Application.dataPath;
            string treePath = disk ? TreePathOf(browsedFolder) : RootAssetPath;
            bool meta = includeMeta;
            UMATreemapScanProgress progress = scanProgress;
            CancellationToken token = scanCancel.Token;
            scanTask = Task.Run(() => UMATreemapScanner.Scan(fullPath, treePath, meta, progress, token, disk), token);
            Repaint();
        }

        void CancelScan()
        {
            if (scanCancel != null)
            {
                scanCancel.Cancel();
                scanCancel.Dispose();
                scanCancel = null;
            }
            scanTask = null;
        }

        void OnEditorUpdate()
        {
            if (scanTask == null)
            {
                return;
            }
            if (!scanTask.IsCompleted)
            {
                if (EditorApplication.timeSinceStartup >= nextScanRepaint)
                {
                    nextScanRepaint = EditorApplication.timeSinceStartup + 0.25;
                    Repaint();
                }
                return;
            }

            Task<UMATreemapNode> finished = scanTask;
            scanTask = null;
            if (scanCancel != null)
            {
                scanCancel.Dispose();
                scanCancel = null;
            }
            if (finished.Status == TaskStatus.RanToCompletion)
            {
                root = finished.Result;
                scanTime = DateTime.Now;
                scanSkipped = scanProgress != null ? scanProgress.Skipped : 0;
                current = root.FindNearestFolder(currentPath);
                currentPath = current.AssetPath;
                selected = string.IsNullOrEmpty(selectedPath) ? null : root.Find(selectedPath);
                hovered = null;
                layoutDirty = true;
            }
            else if (finished.IsFaulted)
            {
                Exception error = finished.Exception != null ? finished.Exception.GetBaseException() : null;
                scanError = error != null ? error.Message : "Scan failed.";
                Debug.LogWarning("UMA Treemap: scan of " + RootLabel + " failed. " + error);
            }
            Repaint();
        }

        // ---------------------------------------------------------------- navigation

        void NavigateTo(UMATreemapNode node)
        {
            if (node == null || !node.IsFolder || node == current)
            {
                return;
            }
            current = node;
            currentPath = node.AssetPath;
            if (selected != null && !IsUnder(selected, current))
            {
                SetSelected(null);
            }
            hovered = null;
            layoutDirty = true;
            Repaint();
        }

        void GoUp()
        {
            // The root is the scanned folder; there is nothing above it to go to.
            if (current != null && current.Parent != null)
            {
                UMATreemapNode previous = current;
                NavigateTo(current.Parent);
                SetSelected(previous);
            }
        }

        void SetSelected(UMATreemapNode node)
        {
            selected = node;
            selectedPath = node != null ? node.AssetPath : null;
        }

        static bool IsUnder(UMATreemapNode node, UMATreemapNode folder)
        {
            for (UMATreemapNode n = node; n != null; n = n.Parent)
            {
                if (n == folder)
                {
                    return true;
                }
            }
            return false;
        }

        void Activate(UMATreemapNode node)
        {
            if (node == null)
            {
                return;
            }
            if (node.IsFolder)
            {
                NavigateTo(node);
            }
            else if (IsBrowsing)
            {
                ShowInExplorer(node);
            }
            else
            {
                PingInProject(node);
            }
        }

        string FullPathOf(UMATreemapNode node)
        {
            if (!IsBrowsing)
            {
                string projectRoot = Path.GetDirectoryName(Application.dataPath);
                return Path.GetFullPath(Path.Combine(projectRoot, node.AssetPath));
            }
            UMATreemapNode top = node;
            while (top.Parent != null)
            {
                top = top.Parent;
            }
            string relative = node.AssetPath.Length > top.AssetPath.Length ? node.AssetPath.Substring(top.AssetPath.Length).TrimStart('/') : string.Empty;
            return relative.Length == 0 ? browsedFolder : Path.Combine(browsedFolder, relative.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>The path shown to the user and copied: project-relative for Assets, the full disk path for a browsed folder.</summary>
        string DisplayPathOf(UMATreemapNode node)
        {
            if (!IsBrowsing)
            {
                return node.AssetPath;
            }
            try
            {
                return FullPathOf(node);
            }
            catch (Exception)
            {
                return node.AssetPath;
            }
        }

        /// <summary>Opens the OS file browser at a folder, or at a file's folder with the file selected.</summary>
        void ShowInExplorer(UMATreemapNode node)
        {
            if (node == null)
            {
                return;
            }
            try
            {
                string fullPath = FullPathOf(node);
                if (node.IsFolder)
                {
                    if (!Directory.Exists(fullPath))
                    {
                        Debug.LogWarning("UMA Treemap: folder no longer exists: " + fullPath);
                        return;
                    }
                    if (Application.platform == RuntimePlatform.WindowsEditor)
                    {
                        System.Diagnostics.Process.Start("explorer.exe", "\"" + fullPath.Replace('/', '\\') + "\"");
                    }
                    else
                    {
                        EditorUtility.OpenWithDefaultApp(fullPath);
                    }
                }
                else
                {
                    EditorUtility.RevealInFinder(fullPath);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("UMA Treemap: could not show " + DisplayPathOf(node) + " in the file browser. " + e.Message);
            }
        }

        void PingInProject(UMATreemapNode node)
        {
            // A browsed folder is read from disk only; its files are not looked up in the asset database.
            if (node == null || IsBrowsing)
            {
                return;
            }
            string path = node.AssetPath;
            if (!node.IsFolder && node.Category == UMATreemapCategory.Meta)
            {
                path = path.Substring(0, path.Length - ".meta".Length);
            }
            UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset != null)
            {
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            }
        }

        void OpenAsset(UMATreemapNode node)
        {
            UnityEngine.Object asset = node != null && !IsBrowsing ? AssetDatabase.LoadMainAssetAtPath(node.AssetPath) : null;
            if (asset != null)
            {
                AssetDatabase.OpenAsset(asset);
            }
        }

        void ShowContextMenu(UMATreemapNode node)
        {
            var menu = new GenericMenu();
            if (node != null)
            {
                string name = node.Name.Replace("/", "∕");
                if (node.IsFolder)
                {
                    menu.AddItem(new GUIContent("Drill into " + name), false, () => NavigateTo(node));
                }
                else if (node.Parent != null && node.Parent != current)
                {
                    menu.AddItem(new GUIContent("Drill into its folder (" + node.Parent.Name.Replace("/", "∕") + ")"), false, () => NavigateTo(node.Parent));
                }
                menu.AddItem(new GUIContent(node.IsFolder ? "Open folder in Explorer" : "Show file in Explorer"), false, () => ShowInExplorer(node));
                if (!IsBrowsing)
                {
                    menu.AddItem(new GUIContent("Show in Project window"), false, () => PingInProject(node));
                    if (!node.IsFolder && node.Category != UMATreemapCategory.Meta)
                    {
                        menu.AddItem(new GUIContent("Open asset"), false, () => OpenAsset(node));
                    }
                }
                menu.AddItem(new GUIContent("Copy path"), false, () => EditorGUIUtility.systemCopyBuffer = DisplayPathOf(node));
                menu.AddSeparator(string.Empty);
            }
            if (current != null)
            {
                menu.AddItem(new GUIContent("Open this view's folder in Explorer"), false, () => ShowInExplorer(current));
                if (current.Parent != null)
                {
                    menu.AddItem(new GUIContent("Up one level"), false, GoUp);
                }
                else
                {
                    menu.AddDisabledItem(new GUIContent("Up one level"));
                }
            }
            menu.ShowAsContext();
        }

        // ---------------------------------------------------------------- GUI

        void EnsureStyles()
        {
            if (labelStyle != null)
            {
                return;
            }
            labelStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                clipping = TextClipping.Clip,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            };
            boldLabelStyle = new GUIStyle(labelStyle) { fontStyle = FontStyle.Bold };
            centeredStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
        }

        void OnGUI()
        {
            EnsureStyles();
            DrawToolbar();
            DrawBreadcrumbs();

            Rect mapRect = GUILayoutUtility.GetRect(10f, 100000f, 10f, 100000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            Rect legendRect = GUILayoutUtility.GetRect(10f, 100000f, 18f, 18f, GUILayout.ExpandWidth(true));
            Rect statusRect = GUILayoutUtility.GetRect(10f, 100000f, 18f, 18f, GUILayout.ExpandWidth(true));

            if (Event.current.type == EventType.Layout)
            {
                return;
            }

            if (root == null || current == null)
            {
                EditorGUI.DrawRect(mapRect, BackgroundColor());
                string message;
                if (scanError != null)
                {
                    message = "Scan failed: " + scanError + (IsBrowsing
                        ? "\nPress Rescan to try again, Browse to pick another folder, or Assets to go back to the project."
                        : "\nPress Rescan to try again.");
                }
                else if (scanProgress != null)
                {
                    message = string.Format("Scanning {0}…  {1:N0} files in {2:N0} folders", RootLabel, scanProgress.Files, scanProgress.Folders);
                }
                else
                {
                    message = "Press Rescan to scan " + RootLabel + ".";
                }
                GUI.Label(mapRect, message, centeredStyle);
                return;
            }

            if (Event.current.type == EventType.Repaint && (layoutDirty || layoutRect != mapRect))
            {
                RebuildLayout(mapRect);
            }

            HandleMapInput(mapRect);

            if (Event.current.type == EventType.Repaint)
            {
                DrawMap(mapRect);
                DrawLegend(legendRect);
                DrawStatus(statusRect);
                DrawTooltip(mapRect);
            }
        }

        void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(scanTask != null))
                {
                    if (GUILayout.Button(new GUIContent("Rescan", "Scan the folder again"), EditorStyles.toolbarButton, GUILayout.Width(56f)))
                    {
                        StartScan();
                    }
                }
                if (GUILayout.Button(new GUIContent("Browse…", "Pick any folder to show, inside the project or not. "
                    + "A folder outside Assets is read from disk only: every file counts, linked folders are not followed, "
                    + "and files or folders that cannot be read are skipped."), EditorStyles.toolbarButton, GUILayout.Width(60f)))
                {
                    BrowseForFolder();
                    GUIUtility.ExitGUI();
                }
                if (IsBrowsing && GUILayout.Button(new GUIContent("Assets", "Go back to the project's Assets folder"), EditorStyles.toolbarButton, GUILayout.Width(48f)))
                {
                    ShowProjectFolder(RootAssetPath);
                }
                if (scanTask != null && GUILayout.Button("Cancel", EditorStyles.toolbarButton, GUILayout.Width(52f)))
                {
                    CancelScan();
                    scanProgress = null;
                }

                int depthIndex = Mathf.Clamp(maxDepth - 1, 0, depthLabels.Length - 1);
                int newDepthIndex = EditorGUILayout.Popup(depthIndex, depthLabels, EditorStyles.toolbarPopup, GUILayout.Width(72f));
                if (newDepthIndex != depthIndex)
                {
                    maxDepth = newDepthIndex + 1;
                    layoutDirty = true;
                }

                bool newMeta = GUILayout.Toggle(includeMeta, new GUIContent("Count .meta", "Include .meta files in the sizes (needs a rescan)"), EditorStyles.toolbarButton, GUILayout.Width(78f));
                if (newMeta != includeMeta)
                {
                    includeMeta = newMeta;
                    StartScan();
                }

                GUILayout.FlexibleSpace();

                if (root != null && scanTask == null)
                {
                    GUILayout.Label("Scanned " + scanTime.ToString("HH:mm:ss"), EditorStyles.miniLabel);
                }

                using (new EditorGUI.DisabledScope(current == null))
                {
                    if (GUILayout.Button(new GUIContent("Show in Explorer", "Open the folder shown in the treemap in the file browser"), EditorStyles.toolbarButton, GUILayout.Width(104f)))
                    {
                        ShowInExplorer(current);
                    }
                }
            }
        }

        void DrawBreadcrumbs()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(current == null || current.Parent == null))
                {
                    if (GUILayout.Button(new GUIContent("▲ Up", "Up one folder (Backspace). The scanned folder is the top."), EditorStyles.toolbarButton, GUILayout.Width(40f)))
                    {
                        GoUp();
                    }
                }

                if (current == null)
                {
                    GUILayout.Label(RootLabel, EditorStyles.miniLabel);
                    GUILayout.FlexibleSpace();
                    return;
                }

                var chain = new List<UMATreemapNode>();
                for (UMATreemapNode n = current; n != null; n = n.Parent)
                {
                    chain.Add(n);
                }
                chain.Reverse();

                for (int i = 0; i < chain.Count; i++)
                {
                    if (i > 0)
                    {
                        GUILayout.Label("›", EditorStyles.miniLabel, GUILayout.Width(8f));
                    }
                    UMATreemapNode crumb = chain[i];
                    bool isCurrent = i == chain.Count - 1;
                    if (GUILayout.Toggle(isCurrent, crumb.Name, EditorStyles.toolbarButton) && !isCurrent)
                    {
                        NavigateTo(crumb);
                    }
                }
                GUILayout.FlexibleSpace();
            }
        }

        void RebuildLayout(Rect mapRect)
        {
            layoutRect = mapRect;
            layoutDirty = false;
            cellsCapped = false;
            cells.Clear();
            Rect inner = new Rect(mapRect.x + 1f, mapRect.y + 1f, mapRect.width - 2f, mapRect.height - 2f);
            LayoutChildren(current, inner, 0);
        }

        void LayoutChildren(UMATreemapNode folder, Rect rect, int depth)
        {
            var placed = new List<KeyValuePair<UMATreemapNode, Rect>>();
            UMATreemapLayout.Squarify(folder.Children, rect, placed);
            foreach (KeyValuePair<UMATreemapNode, Rect> pair in placed)
            {
                Rect r = pair.Value;
                if (r.width < 1f || r.height < 1f)
                {
                    continue;
                }
                if (cells.Count >= MaxCells)
                {
                    cellsCapped = true;
                    return;
                }
                UMATreemapNode node = pair.Key;
                bool nest = node.IsFolder && node.Children.Count > 0 && depth + 1 < maxDepth
                    && r.width >= MinNestWidth && r.height >= MinNestHeight;
                cells.Add(new Cell { Rect = r, Node = node, Depth = depth, IsContainer = nest });
                if (nest)
                {
                    Rect inner = new Rect(r.x + Padding, r.y + HeaderHeight, r.width - Padding * 2f, r.height - HeaderHeight - Padding);
                    LayoutChildren(node, inner, depth + 1);
                }
            }
        }

        UMATreemapNode HitTest(Vector2 point)
        {
            for (int i = cells.Count - 1; i >= 0; i--)
            {
                if (cells[i].Rect.Contains(point))
                {
                    return cells[i].Node;
                }
            }
            return null;
        }

        void HandleMapInput(Rect mapRect)
        {
            Event e = Event.current;
            switch (e.type)
            {
                case EventType.MouseMove:
                {
                    UMATreemapNode hit = mapRect.Contains(e.mousePosition) ? HitTest(e.mousePosition) : null;
                    if (hit != hovered)
                    {
                        hovered = hit;
                    }
                    Repaint();
                    break;
                }
                case EventType.MouseDown:
                    if (!mapRect.Contains(e.mousePosition))
                    {
                        break;
                    }
                    if (e.button == 0)
                    {
                        UMATreemapNode hit = HitTest(e.mousePosition);
                        SetSelected(hit);
                        if (e.clickCount >= 2)
                        {
                            Activate(hit);
                        }
                        e.Use();
                        Repaint();
                    }
                    else if (e.button == 3)
                    {
                        // Mouse "back" button.
                        GoUp();
                        e.Use();
                    }
                    break;
                case EventType.ContextClick:
                    if (mapRect.Contains(e.mousePosition))
                    {
                        UMATreemapNode hit = HitTest(e.mousePosition);
                        if (hit != null)
                        {
                            SetSelected(hit);
                        }
                        ShowContextMenu(hit);
                        e.Use();
                    }
                    break;
                case EventType.KeyDown:
                    if (e.keyCode == KeyCode.Backspace)
                    {
                        GoUp();
                        e.Use();
                    }
                    else if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && selected != null)
                    {
                        Activate(selected);
                        e.Use();
                    }
                    break;
            }
        }

        void DrawMap(Rect mapRect)
        {
            EditorGUI.DrawRect(mapRect, BorderColor());
            if (cells.Count == 0)
            {
                EditorGUI.DrawRect(new Rect(mapRect.x + 1f, mapRect.y + 1f, mapRect.width - 2f, mapRect.height - 2f), BackgroundColor());
                GUI.Label(mapRect, current.Size > 0 ? "Nothing to show at this size." : "This folder is empty.", centeredStyle);
                return;
            }

            Color border = BorderColor();
            Rect selectedRect = default;
            Rect hoveredRect = default;
            bool hasSelected = false;
            bool hasHovered = false;

            for (int i = 0; i < cells.Count; i++)
            {
                Cell cell = cells[i];
                Rect r = cell.Rect;
                Color fill = CellColor(cell);
                EditorGUI.DrawRect(r, border);
                if (r.width > 2f && r.height > 2f)
                {
                    EditorGUI.DrawRect(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), fill);
                }

                if (cell.IsContainer)
                {
                    DrawLabel(new Rect(r.x + Padding, r.y + 1f, r.width - Padding * 2f, HeaderHeight - 2f),
                        cell.Node.Name + "   " + EditorUtility.FormatBytes(cell.Node.Size), fill, true);
                }
                else if (r.width >= 30f && r.height >= 14f)
                {
                    string name = cell.Node.IsFolder ? cell.Node.Name + "/" : cell.Node.Name;
                    DrawLabel(new Rect(r.x + 3f, r.y + 1f, r.width - 6f, 13f), name, fill, cell.Node.IsFolder);
                    if (r.height >= 28f)
                    {
                        DrawLabel(new Rect(r.x + 3f, r.y + 14f, r.width - 6f, 13f), EditorUtility.FormatBytes(cell.Node.Size), fill, false);
                    }
                }

                if (cell.Node == selected)
                {
                    selectedRect = r;
                    hasSelected = true;
                }
                if (cell.Node == hovered)
                {
                    hoveredRect = r;
                    hasHovered = true;
                }
            }

            if (hasHovered && hovered != selected)
            {
                DrawOutline(hoveredRect, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.9f) : new Color(0f, 0f, 0f, 0.8f), 1f);
            }
            if (hasSelected)
            {
                DrawOutline(selectedRect, new Color(1f, 0.85f, 0.1f), 2f);
            }
        }

        void DrawLabel(Rect rect, string text, Color background, bool bold)
        {
            if (rect.width <= 4f)
            {
                return;
            }
            GUIStyle style = bold ? boldLabelStyle : labelStyle;
            style.normal.textColor = Luminance(background) > 0.5f ? new Color(0.08f, 0.08f, 0.08f) : new Color(0.95f, 0.95f, 0.95f);
            tempContent.text = text;
            GUI.Label(rect, tempContent, style);
        }

        static void DrawOutline(Rect r, Color color, float width)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, width), color);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - width, r.width, width), color);
            EditorGUI.DrawRect(new Rect(r.x, r.y, width, r.height), color);
            EditorGUI.DrawRect(new Rect(r.xMax - width, r.y, width, r.height), color);
        }

        void DrawLegend(Rect rect)
        {
            EditorGUI.DrawRect(rect, BackgroundColor());
            if (current == null || current.CategorySizes == null)
            {
                return;
            }
            var order = new List<int>();
            for (int i = 0; i < current.CategorySizes.Length; i++)
            {
                if (current.CategorySizes[i] > 0)
                {
                    order.Add(i);
                }
            }
            order.Sort((a, b) => current.CategorySizes[b].CompareTo(current.CategorySizes[a]));

            float x = rect.x + 4f;
            labelStyle.normal.textColor = EditorStyles.label.normal.textColor;
            foreach (int i in order)
            {
                tempContent.text = categoryNames[i] + " " + EditorUtility.FormatBytes(current.CategorySizes[i]);
                float width = labelStyle.CalcSize(tempContent).x;
                if (x + 14f + width > rect.xMax)
                {
                    break;
                }
                Rect swatch = new Rect(x, rect.y + 4f, 10f, 10f);
                EditorGUI.DrawRect(swatch, BorderColor());
                EditorGUI.DrawRect(new Rect(swatch.x + 1f, swatch.y + 1f, 8f, 8f), categoryColors[i]);
                GUI.Label(new Rect(x + 14f, rect.y + 2f, width + 2f, 14f), tempContent, labelStyle);
                x += 14f + width + 12f;
            }
        }

        void DrawStatus(Rect rect)
        {
            EditorGUI.DrawRect(rect, BackgroundColor());
            string text = string.Format("{0}   {1} in {2:N0} files", DisplayPathOf(current), EditorUtility.FormatBytes(current.Size), current.FileCount);
            if (scanSkipped > 0)
            {
                text += string.Format("   ({0:N0} unreadable skipped)", scanSkipped);
            }
            if (selected != null)
            {
                text += "   |   Selected: " + selected.Name + " " + EditorUtility.FormatBytes(selected.Size);
            }
            if (cellsCapped)
            {
                text += "   (too many blocks; lower the depth)";
            }
            if (scanTask != null && scanProgress != null)
            {
                text += string.Format("   |   Rescanning… {0:N0} files", scanProgress.Files);
            }
            labelStyle.normal.textColor = EditorStyles.label.normal.textColor;
            tempContent.text = text;
            GUI.Label(new Rect(rect.x + 4f, rect.y + 2f, rect.width - 8f, 14f), tempContent, labelStyle);
        }

        void DrawTooltip(Rect mapRect)
        {
            if (hovered == null || !mapRect.Contains(Event.current.mousePosition))
            {
                return;
            }
            UMATreemapNode node = hovered;
            var lines = new List<string>
            {
                node.IsFolder ? node.Name + "/" : node.Name,
                DisplayPathOf(node),
            };
            double percent = current.Size > 0 ? 100.0 * node.Size / current.Size : 0.0;
            lines.Add(string.Format("{0}  ({1:0.0}% of {2})", EditorUtility.FormatBytes(node.Size), percent, current.Name));
            if (node.IsFolder)
            {
                lines.Add(string.Format("{0:N0} files, mostly {1}", node.FileCount, categoryNames[(int)node.DominantCategory]));
                lines.Add("Double-click to drill in, right-click for more");
            }
            else
            {
                lines.Add(categoryNames[(int)node.Category]);
                lines.Add(IsBrowsing ? "Double-click to show in Explorer, right-click for more" : "Double-click to show in Project, right-click for more");
            }

            float lineHeight = 14f;
            float height = lines.Count * lineHeight + 8f;
            Vector2 mouse = Event.current.mousePosition;
            float x = mouse.x + 16f;
            float y = mouse.y + 18f;
            if (x + TooltipWidth > mapRect.xMax)
            {
                x = Mathf.Max(mapRect.x, mouse.x - TooltipWidth - 8f);
            }
            if (y + height > mapRect.yMax)
            {
                y = Mathf.Max(mapRect.y, mouse.y - height - 8f);
            }
            Rect box = new Rect(x, y, TooltipWidth, height);
            Color back = EditorGUIUtility.isProSkin ? new Color(0.13f, 0.13f, 0.13f, 0.96f) : new Color(0.97f, 0.97f, 0.97f, 0.97f);
            EditorGUI.DrawRect(box, BorderColor());
            EditorGUI.DrawRect(new Rect(box.x + 1f, box.y + 1f, box.width - 2f, box.height - 2f), back);
            for (int i = 0; i < lines.Count; i++)
            {
                DrawLabel(new Rect(box.x + 6f, box.y + 4f + i * lineHeight, box.width - 12f, lineHeight), lines[i], back, i == 0);
            }
        }

        // ---------------------------------------------------------------- colours (flat, no gradients)

        static Color CellColor(Cell cell)
        {
            if (cell.IsContainer)
            {
                return FolderColor(cell.Depth);
            }
            if (cell.Node.IsFolder)
            {
                // A folder too small or too deep to open up: tinted by what it mostly holds.
                return categoryColors[(int)cell.Node.DominantCategory] * 0.72f + new Color(0f, 0f, 0f, 0.28f);
            }
            return categoryColors[(int)cell.Node.Category];
        }

        static Color FolderColor(int depth)
        {
            bool odd = (depth & 1) == 1;
            if (EditorGUIUtility.isProSkin)
            {
                return odd ? new Color(0.30f, 0.30f, 0.30f) : new Color(0.24f, 0.24f, 0.24f);
            }
            return odd ? new Color(0.80f, 0.80f, 0.80f) : new Color(0.72f, 0.72f, 0.72f);
        }

        static Color BorderColor()
        {
            return EditorGUIUtility.isProSkin ? new Color(0.08f, 0.08f, 0.08f) : new Color(0.35f, 0.35f, 0.35f);
        }

        static Color BackgroundColor()
        {
            return EditorGUIUtility.isProSkin ? new Color(0.19f, 0.19f, 0.19f) : new Color(0.84f, 0.84f, 0.84f);
        }

        static float Luminance(Color c)
        {
            return 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
        }
    }
}
