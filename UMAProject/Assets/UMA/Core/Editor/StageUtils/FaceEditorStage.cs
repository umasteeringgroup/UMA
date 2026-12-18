using System;
using System.Collections.Generic;
using UMA.CharacterSystem;
using UMA.Editors;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;
using UnityEngine.Rendering;

namespace UMA
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class FaceEditorStage : PreviewSceneStage, IUMAEditingStage
    {
        private static bool eventsHooked;

        private static void EnsureEditorEvents()
        {
            if (eventsHooked)
            {
                return;
            }
            eventsHooked = true;
            AssemblyReloadEvents.beforeAssemblyReload += ExitStageIfActive;
            CompilationPipeline.compilationStarted += _ => ExitStageIfActive();
            EditorApplication.playModeStateChanged += _ => ExitStageIfActive();
        }

        private static void ExitStageIfActive()
        {
            try
            {
                if (StageUtility.GetCurrentStage() is FaceEditorStage)
                {
                    StageUtility.GoBackToPreviousStage();
                }
            }
            catch
            {
            }
        }

        private struct CachedSlotTriangle
        {
            public string slotName;
            public int slotSubmeshIndex;
            public int slotTriangleIndex;
            public int v0Slot;
            public int v1Slot;
            public int v2Slot;
        }

        private struct PaintScreenTriangle
        {
            public SlotTriangleKey slotKey;
            public Vector2 screen0;
            public Vector2 screen1;
            public Vector2 screen2;
            public Vector2 screenCenter;
            public Rect screenBounds;
        }

        public GUIContent titleContent;
        public SceneView openedSceneView;
        public GameObject selectedObject;

        public GameObject FaceObject;
        public GameObject cameraAnchor;
        private GameObject lightingObject;

        public bool NeedsCameraSetup;
        public bool closing;
        public bool hasSaved;

        public DynamicCharacterAvatar thisDCA;
        public Mesh BakedMesh;
        public MeshHideAsset CurrentHideAsset;
        public MeshHideAssetCollection CurrentHideCollection;
        [NonSerialized] private UnityEngine.Object[] selectionBeforeOpen;
        private readonly Dictionary<MeshHideAsset, string> meshHideLoadWarnings = new Dictionary<MeshHideAsset, string>();

        private int selectedLOD;
        private int originalLOD;
        [SerializeField]
        private MeshHideAsset.TriangleHideStrategy lodGenerationStrategy = MeshHideAsset.TriangleHideStrategy.Weighted;
        private MeshHideAsset.TriangleHideStrategy savedLODGenerationStrategy;

        private Vector3[] bakedVertices;
        private Vector3[] bakedNormals;
        private int[] bakedTriangles;

        private void RefreshBakedMeshCaches()
        {
            InvalidatePaintScreenTriangleCache();

            if (BakedMesh == null)
            {
                bakedVertices = null;
                bakedNormals = null;
                bakedTriangles = null;
                return;
            }

            bakedVertices = BakedMesh.vertices;
            bakedNormals = BakedMesh.normals;
            bakedTriangles = BakedMesh.triangles;
            bakedCacheMesh = BakedMesh;
        }

        private Mesh bakedCacheMesh;

        /// <summary>
        /// Refreshes the baked mesh arrays only when the mesh was replaced. The face editor
        /// never moves vertices, and every rebuild bakes into a new Mesh. Unlike
        /// RefreshBakedMeshCaches this keeps the brush's screen-space triangle cache, so the
        /// overlay can rebuild during a paint stroke without forcing every triangle to be
        /// projected again on the next mouse move.
        /// </summary>
        private void EnsureBakedMeshCaches()
        {
            if (BakedMesh == null || !ReferenceEquals(bakedCacheMesh, BakedMesh) ||
                bakedVertices == null || bakedVertices.Length != BakedMesh.vertexCount)
            {
                RefreshBakedMeshCaches();
            }
        }

        [Serializable]
        private class SlotSelectionEntry
        {
            public string slotName;
            public bool isSelected;
        }

        private enum selectMode { Add, Remove, InvertSelection, HideFaces, UnhideFaces, ToggleHide };
        private enum PaintBrushMode { Point, Circle, Square, Loadable };

        [Serializable]
        private struct SerializedSlotTriangleKey
        {
            public string slotName;
            public int slotSubmeshIndex;
            public int slotTriangleIndex;

            public SerializedSlotTriangleKey(string slotName, int slotSubmeshIndex, int slotTriangleIndex)
            {
                this.slotName = slotName;
                this.slotSubmeshIndex = slotSubmeshIndex;
                this.slotTriangleIndex = slotTriangleIndex;
            }
        }

        private struct TriangleKey : IEquatable<TriangleKey>
        {
            public int submeshIndex;
            public int triangleIndex;

            public TriangleKey(int submeshIndex, int triangleIndex)
            {
                this.submeshIndex = submeshIndex;
                this.triangleIndex = triangleIndex;
            }

            public bool Equals(TriangleKey other)
            {
                return submeshIndex == other.submeshIndex && triangleIndex == other.triangleIndex;
            }

            public override bool Equals(object obj)
            {
                if (obj is TriangleKey other)
                {
                    return Equals(other);
                }

                return false;
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (submeshIndex * 397) ^ triangleIndex;
                }
            }
        }

        private struct SlotTriangleAddress
        {
            public SlotData slot;
            public int slotSubmeshIndex;
            public int slotTriangleIndex;
        }

        // Key for slot-local triangle identity (survives mesh rebuilds)
        private struct SlotTriangleKey : IEquatable<SlotTriangleKey>
        {
            public string slotName;
            public int slotSubmeshIndex;
            public int slotTriangleIndex;

            public SlotTriangleKey(string slotName, int slotSubmeshIndex, int slotTriangleIndex)
            {
                this.slotName = slotName;
                this.slotSubmeshIndex = slotSubmeshIndex;
                this.slotTriangleIndex = slotTriangleIndex;
            }

            public bool Equals(SlotTriangleKey other)
            {
                return slotSubmeshIndex == other.slotSubmeshIndex &&
                       slotTriangleIndex == other.slotTriangleIndex &&
                       string.Equals(slotName, other.slotName, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return obj is SlotTriangleKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = slotName != null ? slotName.GetHashCode() : 0;
                    hash = (hash * 397) ^ slotSubmeshIndex;
                    hash = (hash * 397) ^ slotTriangleIndex;
                    return hash;
                }
            }
        }

        // Serialized backing store for selection so Undo/Redo and domain reload restore selections.
        // In-memory authoritative source is `selectedSlotTriangles`.
        [SerializeField]
        private List<SerializedSlotTriangleKey> selectedSlotTrianglesSerialized = new List<SerializedSlotTriangleKey>();

        private class LODSelectionDraft
        {
            public readonly HashSet<SlotTriangleKey> selection = new HashSet<SlotTriangleKey>();
            public readonly HashSet<SlotTriangleKey> savedSelection = new HashSet<SlotTriangleKey>();
            public readonly Dictionary<MeshHideAsset, string> loadWarnings = new Dictionary<MeshHideAsset, string>();
        }

        // Keep each topology's working selection separate until the user explicitly saves.
        private readonly Dictionary<int, LODSelectionDraft> lodSelectionDrafts = new Dictionary<int, LODSelectionDraft>();

        [SerializeField]
        private List<SlotSelectionEntry> slotSelectionEntries = new List<SlotSelectionEntry>();
        private bool paintMode = true;
        [SerializeField]
        private bool paintMirrorX;
        private bool paintAddMode = true;
        [NonSerialized] private bool lastDrawnShift;

        /// <summary>
        /// The brushes' mode for this event: Hide Faces or Unhide Faces from the toolbar, inverted while Shift is
        /// held, so a quick correction does not need a trip to the toolbar. The Select tool keeps its own
        /// Shift (hide) and Ctrl (unhide) drags.
        /// </summary>
        private bool BrushAddsFaces(Event evt) => paintMode && evt != null && evt.shift ? !paintAddMode : paintAddMode;
        private PaintBrushMode paintBrushMode = PaintBrushMode.Point;
        // Brush radius on the model, in meters (shown in millimeters).
        [SerializeField]
        private float paintBrushRadius = 0.01f;
        private Texture2D paintBrushTexture;
        private Texture2D cachedPaintBrushTexture;
        private Color32[] cachedPaintBrushPixels;
        private int cachedPaintBrushWidth;
        private int cachedPaintBrushHeight;
        private bool isPointerDown;
        private bool isPaintDragging;
        private Vector2 dragStartMousePos;
        private Rect currentDragRect;
        private bool rubberBandCullBackfaces = true;
        private const float ClickDragThreshold = 6f;
        // Limits for the brush's size on screen after converting it from millimeters.
        private const float MinPaintBrushRadiusPixels = 1f;
        private const float MaxPaintBrushRadiusPixels = 4096f;
        private const float PaintBrushMaskThreshold = 0.01f;
        private const int ParallelBrushSelectionThreshold = 8192;

        private GUIStyle centeredLabel;
        private readonly Color rubberBandColor = new Color(0.8f, 0.8f, 0.95f, 0.15f);

        private const int FaceEditorToolsWindowID = 0x2234;
        private const int VisibleWearablesID = 0x2235;
        private const int MeshHideAssetsWindowID = 0x2236;
        private const float LeftPanelWidthMin = 320f;
        private const float LeftPanelWidthMax = 460f;
        private const float LeftPanelPadding = 6f;
        private const float LeftPanelHeaderHeight = 18f;

        public Vector2 FaceEditorScrollLocation = Vector2.zero;
        public Rect FaceEditorToolsWindow = new Rect(10, 10, 300, 280);

        public Vector2 VisibleWearablesLocation = Vector2.zero;
        public Rect VisibleWearablesWindow = new Rect(10, 300, 250, 320);

        public Vector2 MeshHideAssetsScrollLocation = Vector2.zero;
        public Rect MeshHideAssetsWindow = new Rect(10, 630, 250, 260);

        public Rect FaceEditorToolsCollapsedWindow;
        public Rect VisibleWearablesCollapsedWindow;
        public Rect MeshHideAssetsCollapsedWindow;

        private Rect leftPanelRect;

        private const string PanelCollapsePrefKeyPrefix = "UMA.FaceEditorStage.PanelCollapse.";
        [SerializeField]
        private bool faceToolsPanelCollapsed;
        [SerializeField]
        private bool visibilityPanelCollapsed;
        [SerializeField]
        private bool meshHideAssetsPanelCollapsed;
        private bool collapsePrefsLoaded;
        private const float CollapsedWindowHeight = 26f;

        private string[] selectFrom = new string[] { "All Slots" };
        private int selectionSlot = 0;
        private string[] visibleSelectFrom = new string[] { "All Slots" };

        private Dictionary<string, bool> originalSlotSuppressed;
        private Dictionary<string, bool> originalWearableDisabled;

        private MeshCollider meshCollider;

        private static Material overlayMaterial;
        private static Material overlayLineMaterial;

        private Mesh overlayVisibleFillMesh;
        private Mesh overlayVisibleLineMesh;
        private Mesh overlayHiddenFillMesh;
        private Mesh overlayHiddenLineMesh;
        private bool overlayMeshDirty = true;
        private Mesh overlayCacheSourceMesh;
        private int overlayCacheSelectionVersion = -1;
        private int overlayCacheStartSubmesh = -1;
        private int overlayCacheSubmeshCount = -1;

        private Dictionary<string, SlotData> slotLookupByName = new Dictionary<string, SlotData>(StringComparer.Ordinal);
        private Dictionary<TriangleKey, SlotTriangleAddress> triangleSlotOwnership = new Dictionary<TriangleKey, SlotTriangleAddress>();
        // Reverse lookup: slot-local key -> current baked key (rebuilt when mesh changes)
        private Dictionary<SlotTriangleKey, TriangleKey> slotLocalToBaked = new Dictionary<SlotTriangleKey, TriangleKey>();

        private readonly List<(int start, int endExclusive, SlotData slot)> bakedVertexSlotRanges = new List<(int start, int endExclusive, SlotData slot)>(64);

        private int visibleSlotsSignature;
        private int visibleSlotsCount;

        private bool slotTriangleCacheBuilt;
        private readonly List<CachedSlotTriangle> slotTriangleCache = new List<CachedSlotTriangle>(4096);
        private readonly HashSet<string> selectedSlotNames = new HashSet<string>(StringComparer.Ordinal);
        private int slotSelectionVersion;
        private readonly List<PaintScreenTriangle> paintScreenTriangleCache = new List<PaintScreenTriangle>(4096);
        private readonly List<SlotTriangleKey> paintBrushSelectionBuffer = new List<SlotTriangleKey>(256);
        private bool paintScreenTriangleCacheValid;
        private Mesh paintScreenTriangleCacheMesh;
        private int paintScreenTriangleCacheSlotSelectionVersion = -1;
        private int paintScreenTriangleCacheTriangleCount = -1;
        private bool paintScreenTriangleCacheCullBackfaces;
        private bool paintScreenTriangleCacheMirrorX;
        private Vector3 paintScreenTriangleCacheCameraPosition;
        private Quaternion paintScreenTriangleCacheCameraRotation;
        private bool paintScreenTriangleCacheCameraOrthographic;
        private float paintScreenTriangleCacheCameraSize;
        private float paintScreenTriangleCacheCameraFieldOfView;
        private Rect paintScreenTriangleCacheCameraPixelRect;
        private Vector2 paintScreenTriangleCacheSceneSize;
        private Vector3 paintScreenTriangleCacheFacePosition;
        private Quaternion paintScreenTriangleCacheFaceRotation;
        private Vector3 paintScreenTriangleCacheFaceScale;
        private readonly HashSet<SlotTriangleKey> selectedSlotTriangles = new HashSet<SlotTriangleKey>();
        private int selectionVersion;

        private int SelectedSlotTriangleCount
        {
            get
            {
                return selectedSlotTriangles != null ? selectedSlotTriangles.Count : 0;
            }
        }

        private void RebuildSelectedSlotTrianglesFromSerialized()
        {
            selectedSlotTriangles.Clear();
            if (selectedSlotTrianglesSerialized == null || selectedSlotTrianglesSerialized.Count == 0)
            {
                return;
            }

            for (int i = 0; i < selectedSlotTrianglesSerialized.Count; i++)
            {
                var k = selectedSlotTrianglesSerialized[i];
                if (string.IsNullOrEmpty(k.slotName))
                {
                    continue;
                }
                selectedSlotTriangles.Add(new SlotTriangleKey(k.slotName, k.slotSubmeshIndex, k.slotTriangleIndex));
            }
        }

        private bool AddSelectedSlotTriangle(SlotTriangleKey key)
        {
            if (!selectedSlotTriangles.Add(key))
            {
                return false;
            }
            selectedSlotTrianglesSerialized.Add(new SerializedSlotTriangleKey(key.slotName, key.slotSubmeshIndex, key.slotTriangleIndex));
            return true;
        }

        private bool RemoveSelectedSlotTriangle(SlotTriangleKey key)
        {
            if (!selectedSlotTriangles.Remove(key))
            {
                return false;
            }

            if (selectedSlotTrianglesSerialized != null)
            {
                for (int i = selectedSlotTrianglesSerialized.Count - 1; i >= 0; i--)
                {
                    var k = selectedSlotTrianglesSerialized[i];
                    if (string.Equals(k.slotName, key.slotName, StringComparison.Ordinal) && k.slotSubmeshIndex == key.slotSubmeshIndex && k.slotTriangleIndex == key.slotTriangleIndex)
                    {
                        selectedSlotTrianglesSerialized.RemoveAt(i);
                        break;
                    }
                }
            }

            return true;
        }

        private static readonly Color OverlayFillGreen = new Color(0f, 1f, 0f, 0.33f);
        private static readonly Color OverlayLineGreen = new Color(0f, 1f, 0f, 1f);
        private static readonly Color OverlayFillRed = new Color(1f, 0f, 0f, 1f);
        private static readonly Color OverlayLineRed = new Color(0f, 0f, 0f, 1f);
        private static readonly Color OverlayLineBlack = new Color(0f, 0f, 0f, 1f);
        private const float OverlayVertexOffset = 0.0005f;

        private const string MeshHideAssetFolderPrefKeyPrefix = "UMA.FaceEditorStage.MeshHideAssetFolder.";

        private const string RaycastPrefKeyPrefix = "UMA.FaceEditorStage.RaycastOcclusion.";
        private const float RaycastDefaultOutward = 0.1f;
        private const float RaycastDefaultInward = 0.02f;
        private const float RaycastOriginEpsilon = 0.0005f;
        private const float RaycastHitEpsilon = 0.0001f;

        [SerializeField]
        private float raycastOcclusionOutward = RaycastDefaultOutward;
        [SerializeField]
        private float raycastOcclusionInward = RaycastDefaultInward;
        [SerializeField]
        private bool raycastOcclusionAdd = false;
        [SerializeField]
        private MeshHideAsset.TriangleHideStrategy raycastOcclusionStrategy = MeshHideAsset.TriangleHideStrategy.Conservative;
        [SerializeField]
        private string raycastOcclusionStatus;
        [SerializeField]
        private MessageType raycastOcclusionStatusType = MessageType.Info;

        [SerializeField]
        private bool raycastTestMode;
        [SerializeField]
        private string raycastTestSourceSlot;
        [SerializeField]
        private string raycastTestOccluderSlot;
        [SerializeField]
        private int raycastTestSlotVertexIndex;
        [SerializeField]
        private string raycastTestStatus;
        [SerializeField]
        private MessageType raycastTestStatusType = MessageType.Info;

        [SerializeField]
        private bool raycastDrawDebugRays;

        [SerializeField]
        private int raycastDebugRayCount = 2048;

        private struct DebugRay
        {
            public Vector3 origin;
            public Vector3 direction;
            public float distance;
            public Color color;
        }

        private readonly List<DebugRay> raycastDebugRays = new List<DebugRay>(2048);
        private int raycastDebugRaysAdded;

        [Serializable]
        private class SubmeshColorEntry
        {
            public string key;
            public Color color;
        }

        // Persist colors across rebuilds even if submesh order changes.
        [SerializeField]
        private List<SubmeshColorEntry> submeshColorEntries = new List<SubmeshColorEntry>();
        private Dictionary<string, Color> submeshColorCache;
        private int nextFallbackColorIndex;

        private readonly Color[] defaultColors = new Color[]
        {
            new Color(1.0f, 0.9f, 0.9f, 1.0f),
            new Color(0.9f, 1.0f, 0.9f, 1.0f),
            new Color(0.9f, 0.9f, 1.0f, 1.0f),
            new Color(1.0f, 1.0f, 0.9f, 1.0f),
            new Color(0.9f, 1.0f, 1.0f, 1.0f),
            new Color(1.0f, 0.9f, 1.0f, 1.0f)
        };

        const string RestPosePref = "UMA.MeshHideEditor.RestPose";

        /// <summary>
        /// True (the default) to show the character in its rest pose (the A-pose or T-pose of its race) in the
        /// Mesh Hide Editor; false for the first frame of its Animator, as it stands in the scene. Kept in the
        /// Editor preferences.
        /// </summary>
        public static bool RestPose
        {
            get { return EditorPrefs.GetBool(RestPosePref, true); }
            set { EditorPrefs.SetBool(RestPosePref, value); }
        }

        // Builds the character's mesh again without letting its Animator pose the skeleton, which leaves the rest pose.
        private void BuildInRestPose()
        {
            if (thisDCA == null || thisDCA.umaData == null) return;
            UMAGeneratorBuiltin gb = thisDCA.umaData.umaGenerator as UMAGeneratorBuiltin;
            if (gb == null) return;
            gb.Clear();
            thisDCA.umaData.Dirty(false, true, true);
            gb.GenerateSingleUMA(thisDCA.umaData, true, false);
        }

        /// <summary>Switches the stage between the rest pose and the Animator's pose. What is painted is kept.</summary>
        public void SetRestPose(bool rest)
        {
            if (RestPose == rest) return;
            RestPose = rest;
            RebuildMesh(false);
            SceneView.RepaintAll();
        }

        public static FaceEditorStage ShowStage(DynamicCharacterAvatar DCA, MeshHideAsset hideAsset)
        {
            if (!CanOpenForDynamicCharacterAvatar(DCA))
            {
                return null;
            }

            FaceEditorStage stage = ScriptableObject.CreateInstance<FaceEditorStage>();
            stage.titleContent = new GUIContent();
            stage.titleContent.text = "Mesh Hide Editor";
            stage.titleContent.image = EditorGUIUtility.IconContent("Mesh Icon").image;
            stage.thisDCA = DCA;
            stage.CurrentHideAsset = hideAsset;
            stage.selectionBeforeOpen = Selection.objects;
            StageUtility.GoToStage(stage, true);
            return stage;
        }

        public static FaceEditorStage ShowStage(DynamicCharacterAvatar DCA, MeshHideAssetCollection hideCollection)
        {
            if (!CanOpenForDynamicCharacterAvatar(DCA))
            {
                return null;
            }

            FaceEditorStage stage = ScriptableObject.CreateInstance<FaceEditorStage>();
            stage.titleContent = new GUIContent();
            stage.titleContent.text = "Mesh Hide Editor";
            stage.titleContent.image = EditorGUIUtility.IconContent("Mesh Icon").image;
            stage.thisDCA = DCA;
            stage.CurrentHideCollection = hideCollection;
            stage.selectionBeforeOpen = Selection.objects;
            StageUtility.GoToStage(stage, true);
            return stage;
        }

        private static bool CanOpenForDynamicCharacterAvatar(DynamicCharacterAvatar dca)
        {
            if (dca == null || PrefabStageUtility.GetPrefabStage(dca.gameObject) == null)
            {
                return true;
            }

            EditorUtility.DisplayDialog(
                "UMA Mesh Editors Are Unavailable in Prefab Mode",
                "The Face Editor and Vertex Editor work from a generated DynamicCharacterAvatar in an open scene. They cannot edit a DynamicCharacterAvatar while its prefab is open in Prefab Mode.\n\nExit Prefab Mode, then select a DynamicCharacterAvatar in the Scene Hierarchy and open this tool again.",
                "OK");
            return false;
        }

        protected override GUIContent CreateHeaderContent()
        {
            return new GUIContent("Face Editor");
        }

        protected override bool OnOpenStage()
        {
            base.OnOpenStage();

            EnsureEditorEvents();
            LoadToolPrefs();

            // centeredLabel is made where it is drawn: GUI.skin can only be read inside OnGUI, and the stage is
            // also opened from UI Toolkit buttons and from code, outside of it.

            lightingObject = new GameObject("Directional Light");
            lightingObject.transform.rotation = Quaternion.Euler(50, 330, 0);
            lightingObject.AddComponent<Light>().type = LightType.Directional;

            // An avatar with an Animator stands in the first frame of its clip after a build (an idle, arms down).
            if (RestPose) BuildInRestPose();

            SkinnedMeshRenderer smr = thisDCA != null ? thisDCA.gameObject.GetComponentInChildren<SkinnedMeshRenderer>() : null;
            if (smr == null)
            {
                return false;
            }

            BakedMesh = new Mesh();
            BakedMesh.name = "BakedMesh";
            originalLOD = selectedLOD = Mathf.Max(0, thisDCA.umaData.currentLODLevel);
            smr.BakeMesh(BakedMesh, true);
            RefreshBakedMeshCaches();

            GameObject go = new GameObject("FaceEditor");
            go.AddComponent<MeshFilter>().sharedMesh = BakedMesh;
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null)
            {
                renderer = go.AddComponent<MeshRenderer>();
            }

            renderer.sharedMaterials = new Material[BakedMesh.subMeshCount];
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            meshCollider = go.AddComponent<MeshCollider>();
            meshCollider.sharedMesh = BakedMesh;

            go.SetActive(true);
            smr.enabled = false;

            FaceObject = go;

            SetFaceMaterialColors(go);

            cameraAnchor = new GameObject("CameraAnchor");
            cameraAnchor.transform.position = new Vector3(0, 1, 2.5f);
            cameraAnchor.transform.rotation = Quaternion.Euler(0, 180, 0);

            SceneManager.MoveGameObjectToScene(FaceObject, scene);
            SceneManager.MoveGameObjectToScene(lightingObject, scene);
            SceneManager.MoveGameObjectToScene(cameraAnchor, scene);

            Tools.hidden = true;
            SceneView.duringSceneGui += OnSceneGUI;
            EditorApplication.modifierKeysChanged -= OnModifierKeysChanged;
            EditorApplication.modifierKeysChanged += OnModifierKeysChanged;
            Undo.undoRedoPerformed += OnUndoRedoSelection;
            NeedsCameraSetup = true;

            RefreshVisibleSlotLists();
            RefreshSlotSelectionEntries();
            RebuildTriangleSlotOwnership();

            CacheOriginalSlotVisibility();
            CacheOriginalWearableVisibility();

            ValidateMeshHideAssets();
            LoadLODGenerationStrategy();
            LoadSelections();
            CaptureSavedSelectionSnapshot();
            MarkOverlayMeshDirty();

            return true;
        }

        private void CacheOriginalWearableVisibility()
        {
            originalWearableDisabled = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (thisDCA == null)
            {
                return;
            }

            var wearables = thisDCA.GetVisibleWearables();
            if (wearables == null)
            {
                return;
            }

            foreach (var w in wearables)
            {
                if (w == null || string.IsNullOrEmpty(w.name))
                {
                    continue;
                }

                if (!originalWearableDisabled.ContainsKey(w.name))
                {
                    originalWearableDisabled.Add(w.name, w.disabled);
                }
            }
        }

        private void RestoreOriginalWearableVisibility()
        {
            if (originalWearableDisabled == null || originalWearableDisabled.Count == 0)
            {
                return;
            }
            if (thisDCA == null)
            {
                return;
            }

            bool changed = false;
            var wearables = thisDCA.GetVisibleWearables();
            if (wearables == null)
            {
                return;
            }

            foreach (var w in wearables)
            {
                if (w == null || string.IsNullOrEmpty(w.name))
                {
                    continue;
                }

                if (originalWearableDisabled.TryGetValue(w.name, out bool disabled) && w.disabled != disabled)
                {
                    w.disabled = disabled;
                    changed = true;
                }
            }

            if (changed)
            {
                RebuildMesh(true, true);
            }
        }

        private void CacheOriginalSlotVisibility()
        {
            originalSlotSuppressed = new Dictionary<string, bool>(StringComparer.Ordinal);
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return;
            }

            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                if (s == null || string.IsNullOrEmpty(s.slotName))
                {
                    continue;
                }
                if (!originalSlotSuppressed.ContainsKey(s.slotName))
                {
                    originalSlotSuppressed.Add(s.slotName, s.Suppressed);
                }
            }
        }

        private void RestoreOriginalSlotVisibility()
        {
            if (originalSlotSuppressed == null || originalSlotSuppressed.Count == 0)
            {
                return;
            }
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return;
            }

            bool changed = false;
            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                if (s == null || string.IsNullOrEmpty(s.slotName))
                {
                    continue;
                }

                if (originalSlotSuppressed.TryGetValue(s.slotName, out bool suppressed) && s.Suppressed != suppressed)
                {
                    s.Suppressed = suppressed;
                    changed = true;
                }
            }

            if (changed)
            {
                RebuildMesh(true, true);
            }
        }

        private void ValidateMeshHideAssets()
        {
            if (CurrentHideAsset != null)
            {
                ValidateMeshHideAsset(CurrentHideAsset);
                return;
            }

            if (CurrentHideCollection != null && CurrentHideCollection.Assets != null)
            {
                for (int i = 0; i < CurrentHideCollection.Assets.Count; i++)
                {
                    var mha = CurrentHideCollection.Assets[i];
                    if (mha == null) continue;
                    ValidateMeshHideAsset(mha);
                }
            }
        }

        private void ValidateMeshHideAsset(MeshHideAsset mha)
        {
            if (mha == null)
            {
                return;
            }

            if (!mha.NeedsRebuildFromUV())
            {
                return;
            }

            mha.RebuildFlagsFromEditorUVMask();
            EditorUtility.SetDirty(mha);
            AssetDatabase.SaveAssetIfDirty(mha);
        }

        private void SetFaceMaterialColors(GameObject faceObject)
        {
            MeshRenderer mr = faceObject != null ? faceObject.GetComponent<MeshRenderer>() : null;
            if (mr == null)
            {
                return;
            }

            EnsureSubmeshColorCache();

            List<Material> newMaterials = new List<Material>();
            for (int i = 0; i < mr.sharedMaterials.Length; i++)
            {
                Color color = GetSubmeshColor(i);
                Material mat = UMAUtils.GetDefaultDiffuseMaterial();
                if (mat != null)
                {
                    mat.SetColor("_BaseColor", color);
                    mat.SetFloat("_Smoothness", 0.1f);
                    newMaterials.Add(mat);
                }
            }

            if (newMaterials.Count > 0)
            {
                mr.sharedMaterials = newMaterials.ToArray();
            }
        }

        private void EnsureSubmeshColorCache()
        {
            if (submeshColorCache != null)
            {
                return;
            }

            submeshColorCache = new Dictionary<string, Color>(StringComparer.Ordinal);
            if (submeshColorEntries != null)
            {
                for (int i = 0; i < submeshColorEntries.Count; i++)
                {
                    var e = submeshColorEntries[i];
                    if (e == null || string.IsNullOrEmpty(e.key)) continue;
                    if (!submeshColorCache.ContainsKey(e.key))
                    {
                        submeshColorCache.Add(e.key, e.color);
                    }
                }
            }

            nextFallbackColorIndex = 0;
        }

        private Color GetSubmeshColor(int submeshIndex)
        {
            string key = GetSubmeshColorKey(submeshIndex);
            if (!string.IsNullOrEmpty(key) && submeshColorCache.TryGetValue(key, out var col))
            {
                return col;
            }

            // Assign a new stable color.
            Color newColor = defaultColors[nextFallbackColorIndex % defaultColors.Length];
            nextFallbackColorIndex++;

            if (string.IsNullOrEmpty(key))
            {
                // If we can't determine a stable key, fall back to index-based key.
                key = "submesh:" + submeshIndex;
            }

            submeshColorCache[key] = newColor;
            if (submeshColorEntries == null)
            {
                submeshColorEntries = new List<SubmeshColorEntry>();
            }
            submeshColorEntries.Add(new SubmeshColorEntry { key = key, color = newColor });
            return newColor;
        }

        private string GetSubmeshColorKey(int submeshIndex)
        {
            // Best-effort stable identity: Slot name + submesh index within that slot.
            // If we can't resolve, return null and we'll fall back to index-based key.
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return null;
            }

            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            int running = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;

                // Skip slots that don't contribute to baked mesh
                if (slot.Suppressed) continue;

                var asset = slot.asset;
                if (asset == null || UMAMeshData.IsNullOrEmptyMeshData(asset.meshData)) continue;

                int slotSubmeshCount = Mathf.Max(1, asset.meshData.subMeshCount);

                if (submeshIndex >= running && submeshIndex < running + slotSubmeshCount)
                {
                    int localSubmesh = submeshIndex - running;
                    return "slot:" + slot.slotName + "#" + localSubmesh;
                }
                running += slotSubmeshCount;
            }

            return null;
        }

        protected override void OnCloseStage()
        {
            SaveToolPrefsIfChanged();
            base.OnCloseStage();
            closing = true;

            if (thisDCA != null && thisDCA.umaData != null)
            {
                thisDCA.umaData.currentLODLevel = originalLOD;
                thisDCA.umaData.lodLevelHeld = false;
                if (selectedLOD != originalLOD) RebuildMesh(false);
            }

            RestoreOriginalSlotVisibility();
            RestoreOriginalWearableVisibility();

            SceneView.duringSceneGui -= OnSceneGUI;
            EditorApplication.modifierKeysChanged -= OnModifierKeysChanged;
            Undo.undoRedoPerformed -= OnUndoRedoSelection;
            Tools.hidden = false;

            if (thisDCA != null)
            {
                var smr = thisDCA.gameObject.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr != null)
                {
                    smr.enabled = true;
                }
                thisDCA.ignoreMeshHideAssets = false;
                if (thisDCA.editorTimeGeneration)
                {
                    thisDCA.GenerateSingleUMA();
                }
            }

            if (FaceObject != null)
            {
                DestroyImmediate(FaceObject);
                FaceObject = null;
            }

            if (lightingObject != null)
            {
                DestroyImmediate(lightingObject);
                lightingObject = null;
            }

            if (cameraAnchor != null)
            {
                DestroyImmediate(cameraAnchor);
                cameraAnchor = null;
            }

            if (BakedMesh != null)
            {
                DestroyImmediate(BakedMesh);
                BakedMesh = null;
            }

            RefreshBakedMeshCaches();

            ClearOverlayMeshCache();

            originalSlotSuppressed = null;
            originalWearableDisabled = null;

            RestoreSelectionAfterClose(selectionBeforeOpen);
            selectionBeforeOpen = null;
        }

        /// <summary>
        /// Unity clears the selection when it changes stages. Once the stage has closed, select again what was
        /// selected when it opened (for example the Mesh Hide Asset in the Project window) and ping an asset
        /// so its place in the Project window shows.
        /// </summary>
        private static void RestoreSelectionAfterClose(UnityEngine.Object[] selection)
        {
            if (selection == null || selection.Length == 0)
            {
                return;
            }

            void Restore()
            {
                if (StageUtility.GetCurrentStage() is FaceEditorStage)
                {
                    return; // still closing; try on the next update
                }

                EditorApplication.update -= Restore;
                var alive = new List<UnityEngine.Object>(selection.Length);
                foreach (var item in selection)
                {
                    if (item != null)
                    {
                        alive.Add(item);
                    }
                }
                if (alive.Count == 0)
                {
                    return;
                }

                Selection.objects = alive.ToArray();
                if (EditorUtility.IsPersistent(alive[0]))
                {
                    EditorGUIUtility.PingObject(alive[0]);
                }
            }

            EditorApplication.update += Restore;
        }

        private void OnUndoRedoSelection()
        {
            RebuildSelectedSlotTrianglesFromSerialized();
            selectionVersion++;
            MarkOverlayMeshDirty();
            SceneView.RepaintAll();
        }

        private void OnSceneGUI(SceneView view)
        {
            if (closing)
            {
                return;
            }

            openedSceneView = view;
            DoSceneGUI(view);
        }

        /// <summary>
        /// Unity reports a Shift press or release here even when the Scene view never gets the key event
        /// (released over a panel, over a slot that is not editable, or with another window focused), so the
        /// brush colour, the Hide/Unhide highlight and the tool label always follow Shift.
        /// </summary>
        private void OnModifierKeysChanged()
        {
            if (!closing)
            {
                SceneView.RepaintAll();
            }
        }

        private void DoSceneGUI(SceneView sceneView)
        {
            // Failsafe for the above: any event that arrives with a different Shift state redraws once.
            Event current = Event.current;
            if (current != null && current.shift != lastDrawnShift)
            {
                lastDrawnShift = current.shift;
                if (current.type != EventType.Repaint && current.type != EventType.Layout)
                {
                    sceneView.Repaint();
                }
            }

            if (NeedsCameraSetup)
            {
                SetupCamera(sceneView);
                NeedsCameraSetup = false;
            }

            Handles.BeginGUI();
            DrawGUIWindows(sceneView);
            Handles.EndGUI();

            DrawRaycastDebugRaysHandles(sceneView);

            DrawMeshHideOverlay(sceneView);
            DrawPaintBrush(sceneView, Event.current,
                leftPanelRect.Contains(Event.current.mousePosition) || IsMouseOverFaceToolbar(Event.current.mousePosition));
            HandleFacePick(Event.current, sceneView);
        }

        private void DrawRaycastDebugRaysHandles(SceneView sceneView)
        {
            if (!raycastDrawDebugRays)
            {
                return;
            }
            if (raycastDebugRays == null || raycastDebugRays.Count == 0)
            {
                return;
            }

            for (int i = 0; i < raycastDebugRays.Count; i++)
            {
                var r = raycastDebugRays[i];
                Handles.color = r.color;
                Handles.DrawLine(r.origin, r.origin + (r.direction * r.distance));
            }
        }

        /// <summary>
        /// The brush radius in Scene view GUI points: its size in millimeters, as seen at the
        /// surface under the cursor (or at the model's depth when the cursor is off the model).
        /// The selection tests work in screen space, so they use this.
        /// </summary>
        private float GetPaintBrushRadiusPixels(SceneView sceneView, Vector2 mousePosition)
        {
            float radius = Mathf.Clamp(paintBrushRadius, StageBrushSize.MinRadiusMm / 1000f, StageBrushSize.MaxRadiusMm / 1000f);
            Camera camera = sceneView != null ? sceneView.camera : (openedSceneView != null ? openedSceneView.camera : null);
            if (camera == null)
            {
                return MinPaintBrushRadiusPixels;
            }

            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
            Vector3 point;
            if (meshCollider != null && meshCollider.Raycast(ray, out RaycastHit hit, 1000f))
            {
                point = hit.point;
            }
            else if (FaceObject != null && BakedMesh != null)
            {
                Vector3 center = FaceObject.transform.TransformPoint(BakedMesh.bounds.center);
                point = ray.GetPoint(Mathf.Max(camera.nearClipPlane, Vector3.Dot(center - ray.origin, ray.direction)));
            }
            else
            {
                return MinPaintBrushRadiusPixels;
            }

            return Mathf.Clamp(StageBrushSize.PixelRadiusAt(point, radius, camera), MinPaintBrushRadiusPixels, MaxPaintBrushRadiusPixels);
        }

        private void DrawPaintBrush(SceneView sceneView, Event currentEvent, bool mouseOverAnyWindow)
        {
            if (currentEvent == null || mouseOverAnyWindow || !paintMode || paintBrushMode == PaintBrushMode.Point)
            {
                return;
            }

            if (currentEvent.type == EventType.MouseMove || currentEvent.type == EventType.MouseDrag)
            {
                sceneView.Repaint();
                return;
            }

            if (currentEvent.type != EventType.Repaint)
            {
                return;
            }

            Vector2 mousePosition = currentEvent.mousePosition;
            if (mousePosition.x < 0f || mousePosition.y < 0f || mousePosition.x > sceneView.position.width || mousePosition.y > sceneView.position.height)
            {
                return;
            }

            float brushRadius = GetPaintBrushRadiusPixels(sceneView, mousePosition);
            Color brushColor = BrushAddsFaces(currentEvent) ? new Color(0.25f, 0.75f, 1f, 0.9f) : new Color(1f, 0.35f, 0.25f, 0.9f);

            Handles.BeginGUI();
            try
            {
                if (paintBrushMode == PaintBrushMode.Circle)
                {
                    DrawPaintBrushCircle(mousePosition, brushRadius, brushColor);
                    return;
                }

                Rect brushRect = new Rect(mousePosition.x - brushRadius, mousePosition.y - brushRadius, brushRadius * 2f, brushRadius * 2f);
                if (paintBrushMode == PaintBrushMode.Loadable && paintBrushTexture != null)
                {
                    Color previousGuiColor = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, 0.18f);
                    GUI.DrawTexture(brushRect, paintBrushTexture, ScaleMode.StretchToFill, true);
                    GUI.color = previousGuiColor;
                }

                DrawPaintBrushSquare(brushRect, brushColor);
            }
            finally
            {
                Handles.EndGUI();
            }
        }

        private static void DrawPaintBrushCircle(Vector2 mousePosition, float brushRadius, Color brushColor)
        {
            const int segments = 64;
            Vector3[] points = new Vector3[segments + 1];
            for (int segmentIndex = 0; segmentIndex <= segments; segmentIndex++)
            {
                float angle = (segmentIndex / (float)segments) * Mathf.PI * 2f;
                points[segmentIndex] = new Vector3(mousePosition.x + Mathf.Cos(angle) * brushRadius, mousePosition.y + Mathf.Sin(angle) * brushRadius, 0f);
            }

            Color previousColor = Handles.color;
            Handles.color = new Color(0f, 0f, 0f, 0.7f);
            Handles.DrawAAPolyLine(3f, points);
            Handles.color = brushColor;
            Handles.DrawAAPolyLine(1.5f, points);
            Handles.color = previousColor;
        }

        private static void DrawPaintBrushSquare(Rect brushRect, Color brushColor)
        {
            Vector3[] points = new Vector3[]
            {
                new Vector3(brushRect.xMin, brushRect.yMin, 0f),
                new Vector3(brushRect.xMax, brushRect.yMin, 0f),
                new Vector3(brushRect.xMax, brushRect.yMax, 0f),
                new Vector3(brushRect.xMin, brushRect.yMax, 0f),
                new Vector3(brushRect.xMin, brushRect.yMin, 0f)
            };

            Color previousColor = Handles.color;
            Handles.color = new Color(0f, 0f, 0f, 0.7f);
            Handles.DrawAAPolyLine(3f, points);
            Handles.color = brushColor;
            Handles.DrawAAPolyLine(1.5f, points);
            Handles.color = previousColor;
        }

        private bool EnsurePaintBrushPixels()
        {
            if (paintBrushTexture == null)
            {
                InvalidatePaintBrushCache();
                return false;
            }

            if (cachedPaintBrushTexture == paintBrushTexture && cachedPaintBrushPixels != null)
            {
                return true;
            }

            InvalidatePaintBrushCache();
            Texture2D readableCopy = null;
            try
            {
                readableCopy = MakeReadableCopy(paintBrushTexture);
                cachedPaintBrushTexture = paintBrushTexture;
                cachedPaintBrushPixels = readableCopy.GetPixels32();
                cachedPaintBrushWidth = readableCopy.width;
                cachedPaintBrushHeight = readableCopy.height;
                return cachedPaintBrushPixels.Length > 0;
            }
            catch
            {
                InvalidatePaintBrushCache();
                return false;
            }
            finally
            {
                DestroyTexture(ref readableCopy);
            }
        }

        private static float GetPaintBrushTextureMask(float normalizedX, float normalizedY, Color32[] brushPixels, int brushWidth, int brushHeight)
        {
            if (brushPixels == null || brushWidth <= 0 || brushHeight <= 0 || normalizedX < 0f || normalizedX > 1f || normalizedY < 0f || normalizedY > 1f)
            {
                return 0f;
            }

            int textureX = Mathf.Clamp(Mathf.FloorToInt(normalizedX * brushWidth), 0, brushWidth - 1);
            int textureY = Mathf.Clamp(Mathf.FloorToInt((1f - normalizedY) * brushHeight), 0, brushHeight - 1);
            Color32 brushPixel = brushPixels[(textureY * brushWidth) + textureX];
            const float inv255 = 1f / 255f;
            float alpha = brushPixel.a * inv255;
            float luminance = ((0.2126f * brushPixel.r) + (0.7152f * brushPixel.g) + (0.0722f * brushPixel.b)) * inv255;
            return Mathf.Clamp01(luminance * alpha);
        }

        private void InvalidatePaintBrushCache()
        {
            cachedPaintBrushTexture = null;
            cachedPaintBrushPixels = null;
            cachedPaintBrushWidth = 0;
            cachedPaintBrushHeight = 0;
        }

        private static Texture2D MakeReadableCopy(Texture2D source)
        {
            int width = source.width;
            int height = source.height;
            RenderTexture renderTexture = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                Graphics.Blit(source, renderTexture);
                RenderTexture.active = renderTexture;
                Texture2D copy = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
                copy.name = source.name;
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                copy.Apply(false, false);
                return copy;
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(renderTexture);
            }
        }

        private static void DestroyTexture(ref Texture2D texture)
        {
            if (texture != null)
            {
                UnityEngine.Object.DestroyImmediate(texture);
                texture = null;
            }
        }

        private void DrawMeshHideOverlay(SceneView sceneView)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (FaceObject == null || BakedMesh == null)
            {
                return;
            }

            EnsureSlotTriangleCacheBuilt();

            int startSubmesh = 0;
            int endSubmeshExclusive = BakedMesh.subMeshCount;
            if (endSubmeshExclusive <= 0)
            {
                return;
            }

            EnsureOverlayMaterials();

            if (overlayMeshDirty || overlayCacheSourceMesh != BakedMesh || overlayCacheSelectionVersion != selectionVersion || overlayCacheStartSubmesh != startSubmesh || overlayCacheSubmeshCount != (endSubmeshExclusive - startSubmesh))
            {
                RebuildOverlayMeshes(startSubmesh, endSubmeshExclusive);
            }

            Matrix4x4 matrix = FaceObject.transform.localToWorldMatrix;

            if (overlayVisibleLineMesh != null && overlayVisibleLineMesh.vertexCount > 0)
            {
                // UMA/UMADiffuse reads _BaseColor; setting only _Color left the wireframe at the
                // material's default white until a hidden-face outline set _BaseColor.
                SetOverlayColor(overlayLineMaterial, OverlayLineBlack);
                overlayLineMaterial.SetPass(0);
                Graphics.DrawMesh(
                    overlayVisibleLineMesh,
                    matrix,
                    overlayLineMaterial,
                    0,
                    sceneView != null ? sceneView.camera : null,
                    0,
                    null,
                    ShadowCastingMode.Off,
                    false,
                    null,
                    false);
            }

            if (overlayHiddenFillMesh != null && overlayHiddenFillMesh.vertexCount > 0)
            {
                SetOverlayColor(overlayMaterial, OverlayFillRed);
                overlayMaterial.SetPass(0);
                Graphics.DrawMesh(
                    overlayHiddenFillMesh,
                    matrix,
                    overlayMaterial,
                    0,
                    sceneView != null ? sceneView.camera : null,
                    0,
                    null,
                    ShadowCastingMode.Off,
                    false,
                    null,
                    false);
            }

            if (overlayHiddenLineMesh != null && overlayHiddenLineMesh.vertexCount > 0)
            {
                SetOverlayColor(overlayLineMaterial, OverlayLineBlack);
                overlayLineMaterial.SetPass(0);
                Graphics.DrawMesh(
                    overlayHiddenLineMesh,
                    matrix,
                    overlayLineMaterial,
                    0,
                    sceneView != null ? sceneView.camera : null,
                    0,
                    null,
                    ShadowCastingMode.Off,
                    false,
                    null,
                    false);
            }
        }

        private void EnsureSlotTriangleCacheBuilt()
        {
            if (slotTriangleCacheBuilt)
            {
                return;
            }

            slotTriangleCacheBuilt = true;
            slotTriangleCache.Clear();
            slotTriangleCacheIndex.Clear();
            slotTriangleCacheVersion++;

            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return;
            }

            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot == null || slot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData))
                {
                    continue;
                }

                int submeshCount = Mathf.Max(1, slot.asset.meshData.subMeshCount);
                for (int sm = 0; sm < submeshCount; sm++)
                {
                    int[] tris = null;
                    try
                    {
                        tris = SlotToMesh.GetTriangles(slot.asset.meshData, sm, selectedLOD);
                    }
                    catch
                    {
                        tris = null;
                    }
                    if (tris == null || tris.Length == 0)
                    {
                        continue;
                    }

                    int triCount = tris.Length / 3;
                    for (int t = 0; t < triCount; t++)
                    {
                        int ti = t * 3;
                        slotTriangleCacheIndex[new SlotTriangleKey(slot.slotName, sm, t)] = slotTriangleCache.Count;
                        slotTriangleCache.Add(new CachedSlotTriangle
                        {
                            slotName = slot.slotName,
                            slotSubmeshIndex = sm,
                            slotTriangleIndex = t,
                            v0Slot = tris[ti],
                            v1Slot = tris[ti + 1],
                            v2Slot = tris[ti + 2]
                        });
                    }
                }
            }
        }

        // Index of each slot triangle in slotTriangleCache, so the hidden-face overlay can
        // walk only the hidden faces instead of every triangle.
        private readonly Dictionary<SlotTriangleKey, int> slotTriangleCacheIndex = new Dictionary<SlotTriangleKey, int>();
        private int slotTriangleCacheVersion;

        // The wireframe of every selectable triangle does not depend on which faces are
        // hidden, so it is rebuilt only when the mesh, the selectable slots, slot
        // visibility or the LOD change, not on every brush stroke.
        private bool overlayWireDirty = true;
        private Mesh overlayWireCacheMesh;
        private int overlayWireCacheSlotSelectionVersion = -1;
        private int overlayWireCacheTriangleVersion = -1;
        private int overlayWireCacheSuppressedHash;

        private readonly List<Vector3> overlayWireVertices = new List<Vector3>(4096);
        private readonly List<Vector3> overlayHiddenFillVertices = new List<Vector3>(1024);
        private readonly List<Vector3> overlayHiddenLineVertices = new List<Vector3>(2048);

        private int GetSuppressedSlotsHash()
        {
            var slots = thisDCA != null && thisDCA.umaData != null ? thisDCA.umaData.umaRecipe?.slotDataList : null;
            if (slots == null) return 0;
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < slots.Length; i++)
                {
                    hash = (hash * 31) + (slots[i] != null && slots[i].Suppressed ? 1 : 0);
                }
                return hash;
            }
        }

        /// <summary>
        /// The triangle's baked positions, pushed slightly along its normal so the overlay sits
        /// on the surface. False when the triangle should not be drawn (slot hidden, not
        /// selectable, or out of range).
        /// </summary>
        private bool TryGetOverlayTriangle(CachedSlotTriangle tri, Vector3[] vertices, out Vector3 v0, out Vector3 v1, out Vector3 v2)
        {
            v0 = v1 = v2 = Vector3.zero;
            if (string.IsNullOrEmpty(tri.slotName) ||
                !slotLookupByName.TryGetValue(tri.slotName, out var slot) || slot == null || slot.Suppressed ||
                // Per requirement: if slot is not selectable, do not draw any wireframe/overlay.
                !IsSlotSelected(tri.slotName))
            {
                return false;
            }

            int v0b = slot.vertexOffset + tri.v0Slot;
            int v1b = slot.vertexOffset + tri.v1Slot;
            int v2b = slot.vertexOffset + tri.v2Slot;
            if (v0b < 0 || v1b < 0 || v2b < 0 || v0b >= vertices.Length || v1b >= vertices.Length || v2b >= vertices.Length)
            {
                return false;
            }

            v0 = vertices[v0b];
            v1 = vertices[v1b];
            v2 = vertices[v2b];
            Vector3 n = Vector3.Cross(v1 - v0, v2 - v0);
            if (n.sqrMagnitude > 1e-24f)
            {
                n = UMAPreciseNormalize.Normalize(n);
                Vector3 offset = n * OverlayVertexOffset;
                v0 += offset;
                v1 += offset;
                v2 += offset;
            }
            return true;
        }

        private static void AddOverlayLines(List<Vector3> lines, Vector3 v0, Vector3 v1, Vector3 v2)
        {
            lines.Add(v0);
            lines.Add(v1);
            lines.Add(v1);
            lines.Add(v2);
            lines.Add(v2);
            lines.Add(v0);
        }

        private void RebuildOverlayMeshes(int startSubmesh, int endSubmeshExclusive)
        {
            EnsureOverlayMesh(ref overlayVisibleFillMesh, "OverlayVisibleFill");
            EnsureOverlayMesh(ref overlayVisibleLineMesh, "OverlayVisibleLine");
            EnsureOverlayMesh(ref overlayHiddenFillMesh, "OverlayHiddenFill");
            EnsureOverlayMesh(ref overlayHiddenLineMesh, "OverlayHiddenLine");

            EnsureBakedMeshCaches();
            Vector3[] bakedVertices = this.bakedVertices;
            if (bakedVertices == null)
            {
                return;
            }

            // Wireframe: every drawable triangle. Hidden faces also get their own outline
            // below, in the same black, drawn over their red fill.
            int suppressedHash = GetSuppressedSlotsHash();
            if (overlayWireDirty || !ReferenceEquals(overlayWireCacheMesh, BakedMesh) ||
                overlayWireCacheSlotSelectionVersion != slotSelectionVersion ||
                overlayWireCacheTriangleVersion != slotTriangleCacheVersion ||
                overlayWireCacheSuppressedHash != suppressedHash)
            {
                overlayWireVertices.Clear();
                for (int i = 0; i < slotTriangleCache.Count; i++)
                {
                    if (TryGetOverlayTriangle(slotTriangleCache[i], bakedVertices, out Vector3 v0, out Vector3 v1, out Vector3 v2))
                    {
                        AddOverlayLines(overlayWireVertices, v0, v1, v2);
                    }
                }
                ApplyLineMesh(overlayVisibleLineMesh, overlayWireVertices);
                overlayVisibleFillMesh.Clear();
                overlayWireDirty = false;
                overlayWireCacheMesh = BakedMesh;
                overlayWireCacheSlotSelectionVersion = slotSelectionVersion;
                overlayWireCacheTriangleVersion = slotTriangleCacheVersion;
                overlayWireCacheSuppressedHash = suppressedHash;
            }

            // Hidden faces: walk only the hidden set.
            overlayHiddenFillVertices.Clear();
            overlayHiddenLineVertices.Clear();
            foreach (SlotTriangleKey key in selectedSlotTriangles)
            {
                if (!slotTriangleCacheIndex.TryGetValue(key, out int cacheIndex))
                {
                    continue;
                }
                if (TryGetOverlayTriangle(slotTriangleCache[cacheIndex], bakedVertices, out Vector3 v0, out Vector3 v1, out Vector3 v2))
                {
                    overlayHiddenFillVertices.Add(v0);
                    overlayHiddenFillVertices.Add(v1);
                    overlayHiddenFillVertices.Add(v2);
                    AddOverlayLines(overlayHiddenLineVertices, v0, v1, v2);
                }
            }
            ApplyTriangleMesh(overlayHiddenFillMesh, overlayHiddenFillVertices);
            ApplyLineMesh(overlayHiddenLineMesh, overlayHiddenLineVertices);

            overlayCacheSourceMesh = BakedMesh;
            overlayCacheSelectionVersion = selectionVersion;
            overlayCacheStartSubmesh = startSubmesh;
            overlayCacheSubmeshCount = endSubmeshExclusive - startSubmesh;
            overlayMeshDirty = false;
        }

        private static void ApplyTriangleMesh(Mesh mesh, List<Vector3> vertices)
        {
            mesh.Clear();
            mesh.indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);

            int[] indices = new int[vertices.Count];
            for (int i = 0; i < indices.Length; i++)
            {
                indices[i] = i;
            }
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private static void ApplyLineMesh(Mesh mesh, List<Vector3> vertices)
        {
            mesh.Clear();
            mesh.indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);

            int[] indices = new int[vertices.Count];
            for (int i = 0; i < indices.Length; i++)
            {
                indices[i] = i;
            }
            mesh.SetIndices(indices, MeshTopology.Lines, 0, false);
            mesh.RecalculateBounds();
        }

        private static void EnsureOverlayMesh(ref Mesh mesh, string name)
        {
            if (mesh != null)
            {
                return;
            }

            mesh = new Mesh();
            mesh.name = name;
            mesh.hideFlags = HideFlags.HideAndDontSave;
        }

        private void MarkOverlayMeshDirty()
        {
            overlayMeshDirty = true;
            overlayWireDirty = true;
            overlayCacheSourceMesh = null;
            overlayCacheSelectionVersion = -1;
            overlayCacheStartSubmesh = -1;
            overlayCacheSubmeshCount = -1;
        }

        private void ClearOverlayMeshCache()
        {
            DestroyOverlayMesh(ref overlayVisibleFillMesh);
            DestroyOverlayMesh(ref overlayVisibleLineMesh);
            DestroyOverlayMesh(ref overlayHiddenFillMesh);
            DestroyOverlayMesh(ref overlayHiddenLineMesh);
            MarkOverlayMeshDirty();
        }

        private static void DestroyOverlayMesh(ref Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            DestroyImmediate(mesh);
            mesh = null;
        }

        /// <summary>Sets an overlay material's color on whichever color property its shader has.</summary>
        private static void SetOverlayColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }
            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }
        }

        private static void EnsureOverlayMaterials()
        {
            if (overlayMaterial == null)
            {
                Shader s = Shader.Find("UMA/UMADiffuse");
                overlayMaterial = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
                if (overlayMaterial.HasProperty("_BaseMap"))
                {
                    overlayMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
                }
                if (overlayMaterial.HasProperty("_ColorModulation"))
                {
                    overlayMaterial.SetFloat("_ColorModulation", 1f);
                }
                if (overlayMaterial.HasProperty("_Smoothness"))
                {
                    overlayMaterial.SetFloat("_Smoothness", 0.1f);
                }
            }
            if (overlayLineMaterial == null)
            {
                Shader s = Shader.Find("UMA/UMADiffuse");
                overlayLineMaterial = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
                if (overlayLineMaterial.HasProperty("_BaseMap"))
                {
                    overlayLineMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
                }
                if (overlayLineMaterial.HasProperty("_ColorModulation"))
                {
                    overlayLineMaterial.SetFloat("_ColorModulation", 1f);
                }
                if (overlayLineMaterial.HasProperty("_Smoothness"))
                {
                    overlayLineMaterial.SetFloat("_Smoothness", 0.1f);
                }
            }
        }

        private SlotData GetCurrentHideSlot()
        {
            return ResolveHideSlot(CurrentHideAsset);
        }

        private SlotData ResolveHideSlot(MeshHideAsset mha)
        {
            return mha != null ? mha.FindMatchingSlot(thisDCA?.umaData?.umaRecipe?.slotDataList) : null;
        }

        private bool TryGetSlotSubmeshRange(SlotData slot, out int startSubmesh, out int submeshCount)
        {
            startSubmesh = 0;
            submeshCount = 0;
            if (slot == null || thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null)
            {
                return false;
            }

            // Target slot must have valid mesh data to contribute submeshes
            var asset = slot.asset;
            if (asset == null || UMAMeshData.IsNullOrEmptyMeshData(asset.meshData))
            {
                return false;
            }
            int count = Mathf.Max(1, asset.meshData.subMeshCount);

            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            int running = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                if (s == null) continue;

                // Skip slots that don't contribute to baked mesh:
                // 1. Suppressed slots are hidden
                if (s.Suppressed) continue;

                // 2. Slots without valid mesh data (including utility slots)
                var sAsset = s.asset;
                if (sAsset == null || UMAMeshData.IsNullOrEmptyMeshData(sAsset.meshData)) continue;

                int sCount = Mathf.Max(1, sAsset.meshData.subMeshCount);

                if (s == slot)
                {
                    startSubmesh = running;
                    submeshCount = count;
                    return true;
                }

                running += sCount;
            }

            return false;
        }

        private void SetupCamera(SceneView view)
        {
            if (cameraAnchor == null)
            {
                return;
            }

            // Opened on a Mesh Hide Asset or collection (dropped on the avatar, or from the Rig Profile Editor):
            // face the avatar and frame the slots it hides, which loading has already made editable.
            if ((CurrentHideAsset != null || CurrentHideCollection != null) && FrameSelectedSlots(view, cameraAnchor.transform.rotation))
            {
                return;
            }

            view.LookAtDirect(cameraAnchor.transform.position, cameraAnchor.transform.rotation, 2.5f);
            view.Repaint();
        }

        private void DrawGUIWindows(SceneView sceneView)
        {
            AdjustWindowRects();

            DrawStageCloseButton(sceneView);

            DrawPanel(faceToolsPanelCollapsed ? FaceEditorToolsCollapsedWindow : FaceEditorToolsWindow, "Face Tools", ref faceToolsPanelCollapsed, PanelCollapsePrefKeyPrefix + "FaceTools", () => DoToolsWindow(0));
            DrawPanel(visibilityPanelCollapsed ? VisibleWearablesCollapsedWindow : VisibleWearablesWindow, "Slots", ref visibilityPanelCollapsed, PanelCollapsePrefKeyPrefix + "Visibility", () => DoSlotsWindow(0));
            DrawPanel(meshHideAssetsPanelCollapsed ? MeshHideAssetsCollapsedWindow : MeshHideAssetsWindow, "Mesh Hide Assets", ref meshHideAssetsPanelCollapsed, PanelCollapsePrefKeyPrefix + "MeshHideAssets", () => DoMeshHideAssetsWindow(0));
            DrawFaceToolbar(sceneView);
        }

        // ---------------------------------------------------------------
        // Floating face toolbar: tools, hide/unhide, options and actions.
        // ---------------------------------------------------------------

        private enum FaceTool { Select, Point, Circle, Square, Texture }

        private struct FaceToolbarItem
        {
            public FaceTool tool;
            public string icon;
            public string label;
            public string tooltip;

            public FaceToolbarItem(FaceTool tool, string icon, string label, string tooltip)
            {
                this.tool = tool;
                this.icon = icon;
                this.label = label;
                this.tooltip = tooltip;
            }
        }

        private static readonly FaceToolbarItem[] FaceToolItems =
        {
            new FaceToolbarItem(FaceTool.Select, "Select", "Select", "Click a face, or drag a rectangle, to hide or unhide faces. Hold Shift and drag to hide faces one at a time, or Ctrl to unhide them."),
            new FaceToolbarItem(FaceTool.Point, "Point", "Point Brush", "Drag to paint the single face under the cursor."),
            new FaceToolbarItem(FaceTool.Circle, "Circle", "Circle Brush", "Drag to paint every face inside a circle. Set its size with Radius."),
            new FaceToolbarItem(FaceTool.Square, "Square", "Square Brush", "Drag to paint every face inside a square. Set its size with Radius."),
            new FaceToolbarItem(FaceTool.Texture, "Texture", "Texture Brush", "Drag to paint with a custom brush shape. Choose the Brush Texture in the panel."),
        };

        private const int FaceToolbarButtonCount = 12;
        private const int FaceToolbarSeparatorCount = 3;

        private StageFloatingToolbar faceToolbar;

        private StageFloatingToolbar FaceToolbar =>
            faceToolbar ?? (faceToolbar = new StageFloatingToolbar("UMA.FaceEditorStage.ToolbarPosition", "UMAFace_"));

        private bool IsMouseOverFaceToolbar(Vector2 mousePosition) =>
            faceToolbar != null && faceToolbar.Contains(mousePosition);

        private FaceTool CurrentFaceTool
        {
            get
            {
                if (!paintMode)
                {
                    return FaceTool.Select;
                }
                switch (paintBrushMode)
                {
                    case PaintBrushMode.Circle: return FaceTool.Circle;
                    case PaintBrushMode.Square: return FaceTool.Square;
                    case PaintBrushMode.Loadable: return FaceTool.Texture;
                    default: return FaceTool.Point;
                }
            }
        }

        private void SetFaceTool(FaceTool tool)
        {
            paintMode = tool != FaceTool.Select;
            switch (tool)
            {
                case FaceTool.Point: paintBrushMode = PaintBrushMode.Point; break;
                case FaceTool.Circle: paintBrushMode = PaintBrushMode.Circle; break;
                case FaceTool.Square: paintBrushMode = PaintBrushMode.Square; break;
                case FaceTool.Texture: paintBrushMode = PaintBrushMode.Loadable; break;
            }
            SceneView.RepaintAll();
        }

        private FaceToolbarItem CurrentFaceToolItem
        {
            get
            {
                FaceTool tool = CurrentFaceTool;
                foreach (FaceToolbarItem item in FaceToolItems)
                {
                    if (item.tool == tool) return item;
                }
                return FaceToolItems[0];
            }
        }

        private void DrawFaceToolbar(SceneView sceneView)
        {
            if (sceneView == null || closing)
            {
                return;
            }

            // Every way of changing the tool or a setting ends in a Scene view repaint, which comes through here.
            SaveToolPrefsIfChanged();

            StageFloatingToolbar toolbar = FaceToolbar;
            float height = StageFloatingToolbar.HeightFor(FaceToolbarButtonCount, FaceToolbarSeparatorCount);
            toolbar.Layout(GetSceneViewUsableRect(sceneView), leftPanelRect, height, LeftPanelPadding);
            float y = toolbar.BeginFrame();

            FaceTool current = CurrentFaceTool;
            foreach (FaceToolbarItem item in FaceToolItems)
            {
                if (toolbar.Toggle(ref y, item.icon, item.label, item.tooltip, current == item.tool) && current != item.tool)
                {
                    SetFaceTool(item.tool);
                }
            }

            toolbar.Separator(ref y);
            // Highlight the mode the brushes paint in right now, so holding Shift shows the other one.
            bool brushAdds = BrushAddsFaces(Event.current);
            if (toolbar.Toggle(ref y, "Hide", "Hide Faces", "Painting and selecting hide faces (shown in red). Hold Shift while painting to unhide instead.", brushAdds))
            {
                paintAddMode = true;
                SceneView.RepaintAll();
            }
            if (toolbar.Toggle(ref y, "Unhide", "Unhide Faces", "Painting and selecting unhide faces. Hold Shift while painting to hide instead.", !brushAdds))
            {
                paintAddMode = false;
                SceneView.RepaintAll();
            }

            toolbar.Separator(ref y);
            bool restPose = RestPose;
            if (toolbar.Toggle(ref y, "Pose", "Pose: rest pose", "Show the character in its rest pose (A-pose or T-pose). Press again for the pose its Animator gives it in the scene. What is painted is kept.", restPose))
            {
                SetRestPose(!restPose);
            }

            toolbar.Separator(ref y);
            if (toolbar.Toggle(ref y, "MirrorX", "Mirror X", "Mirror paint strokes across the mesh's local X = 0 plane.", paintMirrorX))
            {
                paintMirrorX = !paintMirrorX;
            }
            if (toolbar.Toggle(ref y, "CullBackfaces", "Cull Backfaces", "Skip faces that point away from the camera when painting or rectangle selecting.", rubberBandCullBackfaces))
            {
                rubberBandCullBackfaces = !rubberBandCullBackfaces;
            }

            toolbar.Separator(ref y);
            if (toolbar.Button(ref y, "Frame", "Frame Slots", "Move the camera to frame the selectable slots."))
            {
                ResetCameraToSelectedSlots();
            }
            if (toolbar.Button(ref y, "SelectAll", "Hide All", "Hide every face on the selectable slots."))
            {
                RecordSelectionUndo("Select All Faces");
                SelectAllFaces();
            }
            if (toolbar.Button(ref y, "Clear", "Clear", "Unhide every face (clear the selection)."))
            {
                ClearFaceSelection();
            }

            toolbar.EndFrame();
        }

        private void ClearFaceSelection()
        {
            RecordSelectionUndo("Clear Face Selection");
            selectedSlotTriangles.Clear();
            if (selectedSlotTrianglesSerialized != null)
            {
                selectedSlotTrianglesSerialized.Clear();
            }
            selectionVersion++;
            MarkOverlayMeshDirty();
            SceneView.RepaintAll();
        }

        /// <summary>The panel's "Tool" row: the active tool's icon, name, operation and what it does.</summary>
        private void DrawCurrentFaceToolSummary()
        {
            FaceToolbarItem item = CurrentFaceToolItem;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Tool", "Choose tools from the floating toolbar beside this panel."), GUILayout.Width(70f));
                Vector2 oldIconSize = EditorGUIUtility.GetIconSize();
                EditorGUIUtility.SetIconSize(new Vector2(16f, 16f));
                Color oldContent = GUI.contentColor;
                GUI.contentColor = StageFloatingToolbar.IconTint;
                GUILayout.Label(new GUIContent(" " + item.label + (BrushAddsFaces(Event.current) ? "  (Hide)" : "  (Unhide)"), FaceToolbar.GetIcon(item.icon), item.tooltip), EditorStyles.boldLabel);
                GUI.contentColor = oldContent;
                EditorGUIUtility.SetIconSize(oldIconSize);
            }
            GUILayout.Label(item.tooltip, EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawPanel(Rect rect, string title, ref bool collapsed, string prefsKey, Action drawContent)
        {
            // Draw an explicit background: the skin's box texture is too transparent over the scene.
            StageFloatingToolbar.DrawPanelBackground(rect);

            Rect headerRect = new Rect(rect.x, rect.y, rect.width, LeftPanelHeaderHeight + 6f);
            Rect buttonRect = new Rect(headerRect.x + 4f, headerRect.y + 3f, 22f, 18f);
            string arrow = collapsed ? "\u25BC" : "\u25B2";
            if (GUI.Button(buttonRect, arrow, EditorStyles.miniButton))
            {
                collapsed = !collapsed;
                EditorPrefs.SetBool(prefsKey, collapsed);
            }

            // The stage's Close button sits at the top right of the Scene view.
            GUI.Label(new Rect(headerRect.x + 30f, headerRect.y + 4f, headerRect.width - 38f, headerRect.height), title, EditorStyles.boldLabel);

            if (collapsed)
            {
                return;
            }

            Rect contentRect = new Rect(rect.x + 6f, headerRect.yMax + 2f, rect.width - 12f, Mathf.Max(0f, rect.yMax - (headerRect.yMax + 6f)));
            bool began = false;
            try
            {
                GUILayout.BeginArea(contentRect);
                began = true;
                drawContent?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
            finally
            {
                if (began)
                {
                    GUILayout.EndArea();
                }
            }
        }

        private void DrawStageCloseButton(SceneView sceneView)
        {
            if (sceneView == null || closing)
            {
                return;
            }

            if (StageFloatingToolbar.DrawCloseButton(sceneView, "Close Face Editor"))
            {
                RequestClose();
                Event.current.Use();
            }
        }

        private void CaptureSavedSelectionSnapshot()
        {
            savedLODGenerationStrategy = lodGenerationStrategy;
            StoreCurrentLODDraft();
            var draft = lodSelectionDrafts[selectedLOD];
            draft.savedSelection.Clear();
            draft.savedSelection.UnionWith(draft.selection);
        }

        private void StoreCurrentLODDraft()
        {
            if (!lodSelectionDrafts.TryGetValue(selectedLOD, out var draft))
            {
                draft = new LODSelectionDraft();
                lodSelectionDrafts.Add(selectedLOD, draft);
            }
            draft.selection.Clear();
            draft.selection.UnionWith(selectedSlotTriangles);
            draft.loadWarnings.Clear();
            foreach (var warning in meshHideLoadWarnings) draft.loadWarnings.Add(warning.Key, warning.Value);
        }

        private void RestoreOrLoadLODDraft()
        {
            if (lodSelectionDrafts.TryGetValue(selectedLOD, out var draft))
            {
                meshHideLoadWarnings.Clear();
                foreach (var warning in draft.loadWarnings) meshHideLoadWarnings.Add(warning.Key, warning.Value);
                selectedSlotTriangles.Clear();
                selectedSlotTrianglesSerialized.Clear();
                foreach (var key in draft.selection) AddSelectedSlotTriangle(key);
                selectionVersion++;
                MarkOverlayMeshDirty();
                return;
            }

            LoadSelections();
            StoreCurrentLODDraft();
            lodSelectionDrafts[selectedLOD].savedSelection.UnionWith(selectedSlotTriangles);
        }

        private bool HasUnsavedSelectionChanges()
        {
            StoreCurrentLODDraft();
            foreach (var draft in lodSelectionDrafts.Values)
            {
                if (!draft.savedSelection.SetEquals(draft.selection)) return true;
            }
            return (CurrentHideAsset != null || CurrentHideCollection != null) && savedLODGenerationStrategy != lodGenerationStrategy;
        }

        private static bool HasSlotDraftChanges(LODSelectionDraft draft, string slotName)
        {
            foreach (var key in draft.selection)
            {
                if (key.slotName == slotName && !draft.savedSelection.Contains(key)) return true;
            }
            foreach (var key in draft.savedSelection)
            {
                if (key.slotName == slotName && !draft.selection.Contains(key)) return true;
            }
            return false;
        }

        private void CommitSavedSlotDrafts(string slotName)
        {
            foreach (var draft in lodSelectionDrafts.Values)
            {
                draft.savedSelection.RemoveWhere(key => key.slotName == slotName);
                foreach (var key in draft.selection)
                {
                    if (key.slotName == slotName) draft.savedSelection.Add(key);
                }
            }
        }

        private HashSet<string> GetDraftSlotNames()
        {
            var slots = new HashSet<string>(StringComparer.Ordinal);
            foreach (var draft in lodSelectionDrafts.Values)
            {
                foreach (var key in draft.selection) slots.Add(key.slotName);
                // Include slots whose only change is clearing their hidden faces.
                foreach (var key in draft.savedSelection)
                {
                    if (!draft.selection.Contains(key)) slots.Add(key.slotName);
                }
            }
            slots.Remove(null);
            slots.Remove(string.Empty);
            return slots;
        }

        private void RequestClose()
        {
            if (closing)
            {
                return;
            }

            if (HasUnsavedSelectionChanges())
            {
                int choice = EditorUtility.DisplayDialogComplex(
                    "Face Editor",
                    "There are unsaved face edits or generation settings. Save all edited LODs before closing?",
                    "Save",
                    "Discard",
                    "Cancel");

                if (choice == 2)
                {
                    return;
                }

                if (choice == 0)
                {
                    hasSaved = false;
                    SaveSelections();
                    if (!hasSaved)
                    {
                        return;
                    }
                }
            }

            StageUtility.GoBackToPreviousStage();
        }

        public void AdjustWindowRects()
        {
            if (openedSceneView == null)
            {
                return;
            }

            LoadCollapsePrefsIfNeeded();

            Rect usableRect = GetSceneViewUsableRect(openedSceneView);

            const float toolsMinExpanded = 180f;
            const float visibilityMinExpanded = 160f;
            const float meshHideMinExpanded = 160f;

            float width = Mathf.Clamp(FaceEditorToolsWindow.width, LeftPanelWidthMin, LeftPanelWidthMax);

            // Total available vertical space inside the usable SceneView rect for our stacked panels,
            // excluding the outer padding.
            // Unity's reported usable rect can be slightly optimistic when toolbars/insets are present,
            // so reserve a small buffer to reduce off-screen overlap.
            const float screenBufferPct = 0.08f;
            float availableStackHeight = Mathf.Max(0f, (usableRect.height * (1f - screenBufferPct)) - (LeftPanelPadding * 2f));

            // How much vertical padding between panels.
            const float betweenPanels = LeftPanelPadding;
            float separatorsHeight = betweenPanels * 2f;

            float collapsedToolsH = faceToolsPanelCollapsed ? CollapsedWindowHeight : 0f;
            float collapsedVisibilityH = visibilityPanelCollapsed ? CollapsedWindowHeight : 0f;
            float collapsedMeshHideH = meshHideAssetsPanelCollapsed ? CollapsedWindowHeight : 0f;
            float totalCollapsed = collapsedToolsH + collapsedVisibilityH + collapsedMeshHideH;

            float remainingForExpanded = Mathf.Max(0f, availableStackHeight - separatorsHeight - totalCollapsed);

            // The Slots list gets the most room; Face Tools is short now that its tools live
            // on the floating toolbar.
            const float toolsWeight = 0.9f;
            const float slotsWeight = 1.3f;
            const float meshHideWeight = 0.8f;
            float weightSum = (faceToolsPanelCollapsed ? 0f : toolsWeight) +
                              (visibilityPanelCollapsed ? 0f : slotsWeight) +
                              (meshHideAssetsPanelCollapsed ? 0f : meshHideWeight);
            float perWeight = weightSum > 0f ? (remainingForExpanded / weightSum) : 0f;

            float toolsExpandedHeight = faceToolsPanelCollapsed ? 0f : Mathf.Max(toolsMinExpanded, perWeight * toolsWeight);
            float visibilityExpandedHeight = visibilityPanelCollapsed ? 0f : Mathf.Max(visibilityMinExpanded, perWeight * slotsWeight);
            float meshHideExpandedHeight = meshHideAssetsPanelCollapsed ? 0f : Mathf.Max(meshHideMinExpanded, perWeight * meshHideWeight);

            // If mins caused us to exceed available space, scale down only expanded panels (respecting mins best-effort).
            float expandedSumWithMins = (faceToolsPanelCollapsed ? 0f : toolsExpandedHeight) +
                                       (visibilityPanelCollapsed ? 0f : visibilityExpandedHeight) +
                                       (meshHideAssetsPanelCollapsed ? 0f : meshHideExpandedHeight);
            float overflow = expandedSumWithMins - remainingForExpanded;
            if (overflow > 0.01f)
            {
                // Recompute with a uniform scale factor but don't go below mins.
                float scale = remainingForExpanded / Mathf.Max(1f, expandedSumWithMins);
                if (!faceToolsPanelCollapsed)
                {
                    toolsExpandedHeight = Mathf.Max(toolsMinExpanded, toolsExpandedHeight * scale);
                }
                if (!visibilityPanelCollapsed)
                {
                    visibilityExpandedHeight = Mathf.Max(visibilityMinExpanded, visibilityExpandedHeight * scale);
                }
                if (!meshHideAssetsPanelCollapsed)
                {
                    meshHideExpandedHeight = Mathf.Max(meshHideMinExpanded, meshHideExpandedHeight * scale);
                }
            }

            float toolsActualHeight = faceToolsPanelCollapsed ? CollapsedWindowHeight : toolsExpandedHeight;
            float visibilityActualHeight = visibilityPanelCollapsed ? CollapsedWindowHeight : visibilityExpandedHeight;
            float meshHideActualHeight = meshHideAssetsPanelCollapsed ? CollapsedWindowHeight : meshHideExpandedHeight;

            leftPanelRect = new Rect(usableRect.x + LeftPanelPadding, usableRect.y + LeftPanelPadding, width,
                toolsActualHeight + visibilityActualHeight + meshHideActualHeight + separatorsHeight);

            float y = leftPanelRect.y;
            FaceEditorToolsWindow = new Rect(leftPanelRect.x, y, width, toolsExpandedHeight);
            FaceEditorToolsCollapsedWindow = new Rect(leftPanelRect.x, y, width, CollapsedWindowHeight);
            y += toolsActualHeight + betweenPanels;

            VisibleWearablesWindow = new Rect(leftPanelRect.x, y, width, visibilityExpandedHeight);
            VisibleWearablesCollapsedWindow = new Rect(leftPanelRect.x, y, width, CollapsedWindowHeight);
            y += visibilityActualHeight + betweenPanels;

            MeshHideAssetsWindow = new Rect(leftPanelRect.x, y, width, meshHideExpandedHeight);
            MeshHideAssetsCollapsedWindow = new Rect(leftPanelRect.x, y, width, CollapsedWindowHeight);
        }

        private static Rect GetSceneViewUsableRect(SceneView view)
        {
            if (view == null)
            {
                return new Rect(0f, 0f, 0f, 0f);
            }

            // The camera area in GUI points, with the origin at its top-left (the origin Handles.BeginGUI uses).
            // `SceneView.position` is the whole window, wider and taller when toolbars are docked along its
            // edges, and `camera.pixelRect` is in pixels, not points, on a scaled display.
            Rect viewport = view.cameraViewport;
            if (viewport.width > 1f && viewport.height > 1f)
            {
                return new Rect(0f, 0f, viewport.width, viewport.height);
            }

            return new Rect(0f, 0f, view.position.width, view.position.height);
        }

        private void DoMeshHideAssetsWindow(int id)
        {
            using (var scroll = new GUILayout.ScrollViewScope(MeshHideAssetsScrollLocation))
            {
                MeshHideAssetsScrollLocation = scroll.scrollPosition;
                DrawRecalculateFromUVSection();
                DrawRaycastOcclusionSection();
            }
        }

        private bool raycastDebugFoldout;

        private void DrawRaycastOcclusionSection()
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Raycast Occlusion", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Hide the faces of the editable slots that the other shown slots cover.", EditorStyles.wordWrappedMiniLabel);

            LoadRaycastPrefsIfNeeded();

            raycastOcclusionOutward = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Outward Distance", "Raycast along vertex normal"), raycastOcclusionOutward));
            raycastOcclusionInward = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Inward Distance", "Raycast opposite vertex normal"), raycastOcclusionInward));

            raycastOcclusionAdd = EditorGUILayout.ToggleLeft("Add to existing hides (otherwise replace)", raycastOcclusionAdd);
            raycastOcclusionStrategy = (MeshHideAsset.TriangleHideStrategy)EditorGUILayout.EnumPopup(new GUIContent("Triangle Strategy"), raycastOcclusionStrategy);

            raycastDebugFoldout = EditorGUILayout.Foldout(raycastDebugFoldout, "Debug", true);
            if (raycastDebugFoldout)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    raycastDrawDebugRays = EditorGUILayout.ToggleLeft("Draw debug rays", raycastDrawDebugRays);
                    using (new EditorGUI.DisabledScope(!raycastDrawDebugRays))
                    {
                        raycastDebugRayCount = EditorGUILayout.IntSlider(new GUIContent("Debug Ray Count"), raycastDebugRayCount, 0, 65536);
                    }
                }
            }

            SaveRaycastPrefs();

            bool anySelected = false;
            if (slotSelectionEntries != null)
            {
                for (int i = 0; i < slotSelectionEntries.Count; i++)
                {
                    if (slotSelectionEntries[i] != null && slotSelectionEntries[i].isSelected)
                    {
                        anySelected = true;
                        break;
                    }
                }
            }

            EditorGUI.BeginDisabledGroup(!anySelected);
            if (GUILayout.Button(new GUIContent("Raycast Occlusion To MeshHideAssets", anySelected ? string.Empty : "Make at least one slot editable in the Slots panel.")))
            {
                RaycastOcclusionToMeshHideAssets();
            }
            EditorGUI.EndDisabledGroup();

            if (!string.IsNullOrEmpty(raycastOcclusionStatus))
            {
                EditorGUILayout.HelpBox(raycastOcclusionStatus, raycastOcclusionStatusType);
            }
        }

        private bool raycastPrefsLoaded;

        private void LoadRaycastPrefsIfNeeded()
        {
            if (raycastPrefsLoaded)
            {
                return;
            }
            raycastPrefsLoaded = true;

            raycastOcclusionOutward = EditorPrefs.GetFloat(RaycastPrefKeyPrefix + "Outward", RaycastDefaultOutward);
            raycastOcclusionInward = EditorPrefs.GetFloat(RaycastPrefKeyPrefix + "Inward", RaycastDefaultInward);
            raycastOcclusionAdd = EditorPrefs.GetBool(RaycastPrefKeyPrefix + "Add", false);
            raycastOcclusionStrategy = (MeshHideAsset.TriangleHideStrategy)EditorPrefs.GetInt(RaycastPrefKeyPrefix + "Strategy", (int)MeshHideAsset.TriangleHideStrategy.Conservative);
            raycastDrawDebugRays = EditorPrefs.GetBool(RaycastPrefKeyPrefix + "DebugRays", raycastDrawDebugRays);
            raycastDebugRayCount = Mathf.Clamp(EditorPrefs.GetInt(RaycastPrefKeyPrefix + "DebugRayCount", raycastDebugRayCount), 0, 65536);
        }

        private void SaveRaycastPrefs()
        {
            EditorPrefs.SetFloat(RaycastPrefKeyPrefix + "Outward", raycastOcclusionOutward);
            EditorPrefs.SetFloat(RaycastPrefKeyPrefix + "Inward", raycastOcclusionInward);
            EditorPrefs.SetBool(RaycastPrefKeyPrefix + "Add", raycastOcclusionAdd);
            EditorPrefs.SetInt(RaycastPrefKeyPrefix + "Strategy", (int)raycastOcclusionStrategy);
            EditorPrefs.SetBool(RaycastPrefKeyPrefix + "DebugRays", raycastDrawDebugRays);
            EditorPrefs.SetInt(RaycastPrefKeyPrefix + "DebugRayCount", raycastDebugRayCount);
        }

        private void RaycastOcclusionToMeshHideAssets()
        {
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null)
            {
                raycastOcclusionStatusType = MessageType.Warning;
                raycastOcclusionStatus = "Raycast skipped: character data is not available.";
                return;
            }

            if (FaceObject == null || BakedMesh == null || BakedMesh.vertexCount == 0)
            {
                raycastOcclusionStatusType = MessageType.Warning;
                raycastOcclusionStatus = "Raycast skipped: baked mesh is not available.";
                return;
            }

            if (raycastOcclusionOutward <= 0f && raycastOcclusionInward <= 0f)
            {
                raycastOcclusionStatusType = MessageType.Info;
                raycastOcclusionStatus = "Raycast skipped: both distances are 0.";
                return;
            }

            // Determine which slots we're processing: Visible + NOT in selection mode + selected in UI
            HashSet<string> selectedSlotNames = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < slotSelectionEntries.Count; i++)
            {
                var e = slotSelectionEntries[i];
                if (e == null || string.IsNullOrEmpty(e.slotName)) continue;
                if (e.isSelected)
                {
                    selectedSlotNames.Add(e.slotName);
                }
            }

            if (selectedSlotNames.Count == 0)
            {
                raycastOcclusionStatusType = MessageType.Info;
                raycastOcclusionStatus = "No selected slots to raycast.";
                return;
            }

            // Candidate slots: visible, selectable, not selected
            HashSet<string> visibleSlotNames = new HashSet<string>(StringComparer.Ordinal);
            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                if (s == null) continue;
                if (s.Suppressed) continue;
                visibleSlotNames.Add(s.slotName);
            }

            // We do NOT require MeshHideAssets here; raycast behaves like manual selection.
            // Results are applied to stage selections (`SelectedFaces`) and can be split into assets later.

            // Build CPU triangle cache for candidate geometry: visible AND not in selected slots.
            // IMPORTANT: this relies on correct slot ownership mapping (GetSlotNameForBakedVertex).
            List<(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 normal)> candidates = BuildCandidateTrianglesCPU(visibleSlotNames, selectedSlotNames);
            if (candidates.Count == 0)
            {
                raycastOcclusionStatusType = MessageType.Warning;
                raycastOcclusionStatus = "Raycast skipped: no visible non-selected geometry to test against.";
                EditorUtility.DisplayDialog("Raycast Occlusion", raycastOcclusionStatus, "OK");
                return;
            }

            int totalTrianglesMarked = 0;
            int totalVerticesTested = 0;
            int totalVertexHits = 0;
            int totalSlotsProcessed = 0;
            int totalTrianglesChecked = 0;
            int slotsWithNewTriangles = 0;

            // SlotName -> localSubmesh -> local triangle flags.
            Dictionary<string, Dictionary<int, BitArray>> slotHiddenFlags = new Dictionary<string, Dictionary<int, BitArray>>(StringComparer.Ordinal);

            raycastDebugRaysAdded = 0;
            if (raycastDrawDebugRays)
            {
                raycastDebugRays.Clear();
            }

            try
            {
                int skippedNotVisible = 0;
                int skippedMissingMesh = 0;
                foreach (string slotName in selectedSlotNames)
                {
                    if (!visibleSlotNames.Contains(slotName))
                    {
                        skippedNotVisible++;
                        continue;
                    }

                    SlotData slot = thisDCA.umaData.umaRecipe.GetSlot(slotName);
                    if (slot == null || slot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData))
                    {
                        skippedMissingMesh++;
                        continue;
                    }

                    bool[] occludedVerts = ComputeSlotVertexOcclusionCPU(slot, candidates, raycastOcclusionOutward, raycastOcclusionInward, ref totalVerticesTested, ref totalVertexHits);
                    if (occludedVerts == null)
                    {
                        continue;
                    }

                    int markedForSlot = 0;

                    int slotSubmeshCount = Mathf.Max(1, slot.asset.meshData.subMeshCount);
                    if (!slotHiddenFlags.TryGetValue(slotName, out var perSubmesh))
                    {
                        perSubmesh = new Dictionary<int, BitArray>();
                        slotHiddenFlags[slotName] = perSubmesh;
                    }

                    for (int localSubmesh = 0; localSubmesh < slotSubmeshCount; localSubmesh++)
                    {
                        int triCount = GetLocalTriangleCountForSlotSubmesh(slot, localSubmesh);
                        if (triCount <= 0)
                        {
                            continue;
                        }

                        if (!perSubmesh.TryGetValue(localSubmesh, out BitArray flags) || flags == null || flags.Count != triCount)
                        {
                            flags = new BitArray(triCount);
                            perSubmesh[localSubmesh] = flags;
                        }
                        else if (!raycastOcclusionAdd)
                        {
                            flags.SetAll(false);
                        }

                        int marked = ApplyTriangleOcclusionFromVertexOcclusion(slot, localSubmesh, occludedVerts, flags, raycastOcclusionStrategy);
                        if (marked > 0)
                        {
                            markedForSlot += marked;
                            totalTrianglesMarked += marked;
                        }

                        totalTrianglesChecked += triCount;
                    }

                    if (markedForSlot > 0)
                    {
                        slotsWithNewTriangles++;
                    }

                    totalSlotsProcessed++;
                }

                // Append skip info for debugging.
                if (skippedNotVisible > 0 || skippedMissingMesh > 0)
                {
                    raycastOcclusionStatusType = MessageType.Info;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            // Apply the hidden flags to stage selections (manual-selection equivalent).
            if (!raycastOcclusionAdd)
            {
                RecordSelectionUndo("Raycast Occlusion");
                // Replace selection for processed slots
                if (selectedSlotTrianglesSerialized != null && selectedSlotTrianglesSerialized.Count > 0)
                {
                    for (int i = selectedSlotTrianglesSerialized.Count - 1; i >= 0; i--)
                    {
                        var k = selectedSlotTrianglesSerialized[i];
                        if (!string.IsNullOrEmpty(k.slotName) && slotHiddenFlags.ContainsKey(k.slotName))
                        {
                            selectedSlotTrianglesSerialized.RemoveAt(i);
                        }
                    }
                }
                RebuildSelectedSlotTrianglesFromSerialized();
            }

            foreach (var pair in slotHiddenFlags)
            {
                string slotName = pair.Key;
                var perSubmesh = pair.Value;
                if (perSubmesh == null || perSubmesh.Count == 0)
                {
                    continue;
                }

                foreach (var smPair in perSubmesh)
                {
                    int localSubmesh = smPair.Key;
                    BitArray flags = smPair.Value;
                    if (flags == null)
                    {
                        continue;
                    }

                    int triCount = flags.Count;
                    for (int slotTri = 0; slotTri < triCount; slotTri++)
                    {
                        if (!flags[slotTri])
                        {
                            continue;
                        }

                        AddSelectedSlotTriangle(new SlotTriangleKey(slotName, localSubmesh, slotTri));
                    }
                }
            }

            selectionVersion++;
            MarkOverlayMeshDirty();

            raycastOcclusionStatusType = MessageType.Info;
            raycastOcclusionStatus = $"Raycast complete\nCandidate triangles: {candidates.Count}\nSlots processed: {totalSlotsProcessed}\nSlots with new triangles: {slotsWithNewTriangles}\nTriangles checked: {totalTrianglesChecked}\nVertices tested: {totalVerticesTested}\nVertex hits: {totalVertexHits}\nTriangles marked: {totalTrianglesMarked}";

            ShowCopyableDialog("Raycast Occlusion Complete", raycastOcclusionStatus);

            SceneView.RepaintAll();
        }

        private static void ShowCopyableDialog(string title, string text)
        {
            int choice = EditorUtility.DisplayDialogComplex(title, text, "Copy", "OK", string.Empty);
            if (choice == 0)
            {
                EditorGUIUtility.systemCopyBuffer = text ?? string.Empty;
            }
        }

        private void RunTestRaycastForSelectedVertex()
        {
            raycastTestStatusType = MessageType.Info;
            raycastTestStatus = null;

            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null)
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = "Test raycast skipped: character data is not available.";
                return;
            }
            if (FaceObject == null || BakedMesh == null)
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = "Test raycast skipped: baked mesh is not available.";
                return;
            }
            if (string.IsNullOrEmpty(raycastTestSourceSlot) || raycastTestSourceSlot == "All Slots")
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = "Pick a Source Slot first.";
                return;
            }
            if (string.IsNullOrEmpty(raycastTestOccluderSlot) || raycastTestOccluderSlot == "All Slots")
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = "Pick an Occluder Slot first.";
                return;
            }

            SlotData sourceSlot = thisDCA.umaData.umaRecipe.GetSlot(raycastTestSourceSlot);
            if (sourceSlot == null || sourceSlot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(sourceSlot.asset.meshData))
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = "Source slot not found or missing mesh data.";
                return;
            }

            int bakedIndex = GetBakedVertexIndexForSlotVertex(sourceSlot, raycastTestSlotVertexIndex);
            if (bakedIndex < 0 || bakedIndex >= BakedMesh.vertexCount)
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = $"Invalid baked vertex index for slot vertex {raycastTestSlotVertexIndex}.";
                return;
            }

            InvalidatePaintBrushCache();

            RefreshBakedMeshCaches();
            if (bakedVertices == null || bakedNormals == null)
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = "Test raycast skipped: baked mesh caches are not available.";
                return;
            }

            Vector3 originWorld = FaceObject.transform.TransformPoint(bakedVertices[bakedIndex]);
            Vector3 nWorld = Vector3.up;
            if (bakedIndex >= 0 && bakedIndex < bakedNormals.Length)
            {
                nWorld = FaceObject.transform.TransformDirection(bakedNormals[bakedIndex]).normalized;
            }
            if (nWorld.sqrMagnitude < 1e-8f)
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = "Vertex normal is invalid/zero.";
                return;
            }

            HashSet<string> visibleSlotNames = new HashSet<string>(StringComparer.Ordinal);
            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                if (s == null) continue;
                if (s.Suppressed) continue;
                visibleSlotNames.Add(s.slotName);
            }

            var selectedSlotNames = new HashSet<string>(StringComparer.Ordinal) { raycastTestSourceSlot };
            List<(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 normal)> candidates = BuildCandidateTrianglesCPU(visibleSlotNames, selectedSlotNames);
            if (candidates.Count == 0)
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = "No candidate triangles found. Slot ownership mapping may be failing.";
                return;
            }

            // Rebuild candidate list for ONLY the occluder slot.
            HashSet<string> selectedExceptOccluder = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in visibleSlotNames)
            {
                if (!string.Equals(s, raycastTestOccluderSlot, StringComparison.Ordinal))
                {
                    selectedExceptOccluder.Add(s);
                }
            }
            List<(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 normal)> occCandidates = BuildCandidateTrianglesCPU(visibleSlotNames, selectedExceptOccluder);
            if (occCandidates.Count == 0)
            {
                raycastTestStatusType = MessageType.Warning;
                raycastTestStatus = "No occluder triangles found for the chosen occluder slot (or it is suppressed).";
                return;
            }

            float outMax = Mathf.Max(0f, raycastOcclusionOutward);
            float inMax = Mathf.Max(0f, raycastOcclusionInward);

            bool hitOut = false;
            bool hitIn = false;
            if (outMax > 0f)
            {
                Vector3 dir = nWorld;
                Vector3 origin = originWorld + (dir * 0.0005f);
                hitOut = RaycastCPU(origin, dir, outMax, occCandidates);
            }
            if (inMax > 0f)
            {
                Vector3 dir = -nWorld;
                Vector3 origin = originWorld + (dir * 0.0005f);
                hitIn = RaycastCPU(origin, dir, inMax, occCandidates);
            }

            raycastTestStatusType = (hitOut || hitIn) ? MessageType.Info : MessageType.Warning;
            raycastTestStatus = $"Test vertex bakedIndex={bakedIndex}\nSource={raycastTestSourceSlot} Occluder={raycastTestOccluderSlot}\nCandidates(all)={candidates.Count} Candidates(occluder)={occCandidates.Count}\nHit outward={hitOut} Hit inward={hitIn}";
        }

        private bool IsSlotInSelectionMode(string slotName)
        {
            // Slot is "in selection mode" when it is currently part of the active selection set for manual editing.
            // Implementation: use slotSelectionEntries' isSelected as the selection mode flag.
            // The raycast feature requires slots NOT in selection mode.
            if (slotSelectionEntries == null)
            {
                return false;
            }
            for (int i = 0; i < slotSelectionEntries.Count; i++)
            {
                var e = slotSelectionEntries[i];
                if (e == null) continue;
                if (e.slotName == slotName)
                {
                    return e.isSelected;
                }
            }
            return false;
        }

        private List<(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 normal)> BuildCandidateTrianglesCPU(HashSet<string> visibleSlotNames, HashSet<string> selectedSlotNames)
        {
            var result = new List<(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 normal)>();

            RefreshBakedMeshCaches();
            var tris = bakedTriangles;
            var verts = bakedVertices;
            if (tris == null || verts == null)
            {
                return result;
            }
            int triangleCount = tris.Length / 3;

            // Build triangles only if they belong to a visible, non-selected slot.
            for (int t = 0; t < triangleCount; t++)
            {
                int i0 = tris[t * 3 + 0];
                int i1 = tris[t * 3 + 1];
                int i2 = tris[t * 3 + 2];

                string slotName = GetSlotNameForBakedVertex(i0);
                if (string.IsNullOrEmpty(slotName))
                {
                    continue;
                }
                if (!visibleSlotNames.Contains(slotName))
                {
                    continue;
                }
                if (selectedSlotNames.Contains(slotName))
                {
                    continue;
                }

                Vector3 v0 = FaceObject.transform.TransformPoint(verts[i0]);
                Vector3 v1 = FaceObject.transform.TransformPoint(verts[i1]);
                Vector3 v2 = FaceObject.transform.TransformPoint(verts[i2]);
                Vector3 faceNormal = Vector3.Cross(v1 - v0, v2 - v0);
                if (faceNormal.sqrMagnitude > 1e-24f)
                {
                    faceNormal = UMAPreciseNormalize.Normalize(faceNormal);
                }
                else
                {
                    faceNormal = Vector3.up;
                }

                result.Add((v0, v1, v2, faceNormal));
            }

            return result;
        }

        private bool[] ComputeSlotVertexOcclusionCPU(SlotData sourceSlot,
            List<(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 normal)> candidates,
            float outwardDistance,
            float inwardDistance,
            ref int totalVerticesTested,
            ref int totalVertexHits)
        {
            if (sourceSlot == null || sourceSlot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(sourceSlot.asset.meshData))
            {
                return null;
            }

            int sourceVertexCount = sourceSlot.asset.meshData.vertexCount;
            if (sourceVertexCount <= 0)
            {
                return null;
            }

            RefreshBakedMeshCaches();
            var verts = bakedVertices;
            var normals = bakedNormals;
            if (verts == null || normals == null)
            {
                return null;
            }
            bool[] occluded = new bool[sourceVertexCount];

            float outMax = outwardDistance > 0f ? outwardDistance : 0f;
            float inMax = inwardDistance > 0f ? inwardDistance : 0f;

            for (int slotVertexIndex = 0; slotVertexIndex < sourceVertexCount; slotVertexIndex++)
            {
                int bakedIndex = GetBakedVertexIndexForSlotVertex(sourceSlot, slotVertexIndex);
                if (bakedIndex < 0)
                {
                    continue;
                }
                if (bakedIndex < 0 || bakedIndex >= verts.Length)
                {
                    continue;
                }

                Vector3 originWorld = FaceObject.transform.TransformPoint(verts[bakedIndex]);
                Vector3 nWorld = Vector3.up;
                if (bakedIndex >= 0 && bakedIndex < normals.Length)
                {
                    nWorld = FaceObject.transform.TransformDirection(normals[bakedIndex]).normalized;
                }
                if (nWorld.sqrMagnitude < 1e-8f)
                {
                    continue;
                }

                bool hit = false;

                // Outward
                if (outMax > 0f)
                {
                    Vector3 dir = nWorld;
                    Vector3 origin = originWorld + (dir * Mathf.Max(RaycastOriginEpsilon, outMax * 0.001f));

                    if (raycastDrawDebugRays && raycastDebugRaysAdded < raycastDebugRayCount)
                    {
                        raycastDebugRays.Add(new DebugRay
                        {
                            origin = origin,
                            direction = dir,
                            distance = outMax,
                            color = Color.blue
                        });
                        raycastDebugRaysAdded++;
                    }

                    hit = RaycastCPU(origin, dir, outMax, candidates);
                }

                // Inward (only if not already hit)
                if (!hit && inMax > 0f)
                {
                    Vector3 dir = -nWorld;
                    Vector3 origin = originWorld + (dir * Mathf.Max(RaycastOriginEpsilon, inMax * 0.001f));

                    if (raycastDrawDebugRays && raycastDebugRaysAdded < raycastDebugRayCount)
                    {
                        raycastDebugRays.Add(new DebugRay
                        {
                            origin = origin,
                            direction = dir,
                            distance = inMax,
                            color = Color.green
                        });
                        raycastDebugRaysAdded++;
                    }

                    hit = RaycastCPU(origin, dir, inMax, candidates);
                }

                totalVerticesTested++;
                if (hit)
                {
                    totalVertexHits++;
                    occluded[slotVertexIndex] = true;
                }
            }

            return occluded;
        }

        private string GetSlotNameForBakedVertex(int bakedVertexIndex)
        {
            SlotData s = GetSlotForBakedVertexIndex(bakedVertexIndex);
            return s != null ? s.slotName : null;
        }

        private int GetBakedVertexIndexForSlotVertex(SlotData slot, int slotVertexIndex)
        {
            if (slot == null || slot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData))
            {
                return -1;
            }
            if (slot.Suppressed)
            {
                return -1;
            }

            int baked = slot.vertexOffset + slotVertexIndex;
            if (BakedMesh == null)
            {
                return -1;
            }
            if (baked < 0 || baked >= BakedMesh.vertexCount)
            {
                return -1;
            }
            return baked;
        }

        private SlotData GetSlotForBakedVertexIndex(int bakedVertexIndex)
        {
            if (bakedVertexSlotRanges.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < bakedVertexSlotRanges.Count; i++)
            {
                var r = bakedVertexSlotRanges[i];
                if (bakedVertexIndex >= r.start && bakedVertexIndex < r.endExclusive)
                {
                    return r.slot;
                }
            }

            return null;
        }

        private bool RaycastCPU(Vector3 origin, Vector3 direction, float maxDistance, List<(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 normal)> triangles)
        {
            if (triangles == null || triangles.Count == 0)
            {
                return false;
            }

            if (maxDistance <= 0f)
            {
                return false;
            }

            float bestT = maxDistance;
            bool hit = false;

            for (int i = 0; i < triangles.Count; i++)
            {
                var tri = triangles[i];
                if (RayTriangleIntersect(origin, direction, tri.v0, tri.v1, tri.v2, out float t))
                {
                    if (t > Mathf.Max(RaycastHitEpsilon, maxDistance * 0.0001f) && t < bestT)
                    {
                        // Apply face filter based on requested strategy? For occlusion, accept all.
                        bestT = t;
                        hit = true;
                    }
                }
            }

            return hit;
        }

        private static bool RayTriangleIntersect(Vector3 rayOrigin, Vector3 rayDir, Vector3 v0, Vector3 v1, Vector3 v2, out float t)
        {
            static bool IntersectOne(Vector3 ro, Vector3 rd, Vector3 a0, Vector3 a1, Vector3 a2, out float outT)
            {
                outT = 0f;
                const float EPSILON = 1e-8f;

                Vector3 edge1 = a1 - a0;
                Vector3 edge2 = a2 - a0;
                Vector3 h = Vector3.Cross(rd, edge2);
                float det = Vector3.Dot(edge1, h);

                if (det > -EPSILON && det < EPSILON)
                {
                    return false;
                }

                float invDet = 1.0f / det;
                Vector3 s = ro - a0;
                float u = invDet * Vector3.Dot(s, h);
                if (u < 0.0f || u > 1.0f)
                {
                    return false;
                }

                Vector3 q = Vector3.Cross(s, edge1);
                float v = invDet * Vector3.Dot(rd, q);
                if (v < 0.0f || u + v > 1.0f)
                {
                    return false;
                }

                outT = invDet * Vector3.Dot(edge2, q);
                return outT > EPSILON;
            }

            // Try the original winding, then the reversed winding (double-sided).
            if (IntersectOne(rayOrigin, rayDir, v0, v1, v2, out t))
            {
                return true;
            }

            return IntersectOne(rayOrigin, rayDir, v0, v2, v1, out t);
        }

        private int GetLocalTriangleCountForSlotSubmesh(SlotData slot, int localSubmesh)
        {
            if (slot == null || slot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData))
            {
                return 0;
            }
            if (localSubmesh < 0 || localSubmesh >= slot.asset.meshData.subMeshCount)
            {
                return 0;
            }

            var tris = SlotToMesh.GetTriangles(slot.asset.meshData, localSubmesh, selectedLOD);
            if (tris == null)
            {
                return 0;
            }
            return tris.Length / 3;
        }

        private int ApplyTriangleOcclusionFromVertexOcclusion(SlotData slot, int localSubmesh, bool[] occludedVerts, BitArray flags, MeshHideAsset.TriangleHideStrategy strategy)
        {
            if (slot == null || slot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData))
            {
                return 0;
            }
            if (occludedVerts == null || flags == null)
            {
                return 0;
            }

            var tris = SlotToMesh.GetTriangles(slot.asset.meshData, localSubmesh, selectedLOD);
            if (tris == null || tris.Length == 0)
            {
                return 0;
            }

            int triCount = Mathf.Min(flags.Count, tris.Length / 3);
            int marked = 0;
            for (int t = 0; t < triCount; t++)
            {
                int ti = t * 3;
                int v0i = tris[ti + 0];
                int v1i = tris[ti + 1];
                int v2i = tris[ti + 2];

                bool v0 = (v0i >= 0 && v0i < occludedVerts.Length) ? occludedVerts[v0i] : false;
                bool v1 = (v1i >= 0 && v1i < occludedVerts.Length) ? occludedVerts[v1i] : false;
                bool v2 = (v2i >= 0 && v2i < occludedVerts.Length) ? occludedVerts[v2i] : false;

                bool hide;
                if (strategy == MeshHideAsset.TriangleHideStrategy.Strict)
                {
                    hide = v0 && v1 && v2;
                }
                else if (strategy == MeshHideAsset.TriangleHideStrategy.Weighted)
                {
                    int c = 0;
                    if (v0) c++;
                    if (v1) c++;
                    if (v2) c++;
                    hide = c >= 2;
                }
                else
                {
                    hide = v0 || v1 || v2;
                }

                if (hide)
                {
                    if (!flags[t])
                    {
                        flags[t] = true;
                        marked++;
                    }
                    else
                    {
                        // already marked
                    }
                }
            }

            return marked;
        }

        private void DrawRecalculateFromUVSection()
        {
            MeshHideAssetCollection collection = CurrentHideCollection;
            MeshHideAsset single = CurrentHideAsset;

            if (single == null && collection == null)
            {
                return;
            }

            EditorGUILayout.LabelField("Recalculate From UV", EditorStyles.boldLabel);

            if (single != null)
            {
                DrawRecalculateButtonForMeshHideAsset(single);
                return;
            }

            var assets = collection.Assets;
            if (assets == null || assets.Count == 0)
            {
                EditorGUILayout.HelpBox("This MeshHideAssetCollection has no MeshHideAssets.", MessageType.Info);
                return;
            }

            for (int i = 0; i < assets.Count; i++)
            {
                var mha = assets[i];
                if (mha == null)
                {
                    continue;
                }
                DrawRecalculateButtonForMeshHideAsset(mha);
            }
        }

        private void DrawRecalculateButtonForMeshHideAsset(MeshHideAsset mha)
        {
            string slotName = (mha != null) ? mha.AssetSlotName : null;
            if (string.IsNullOrEmpty(slotName))
            {
                slotName = (mha != null) ? mha.name : "(unknown)";
            }

            using (new GUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(slotName, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("Recalculate From UV", GUILayout.Width(150)))
                {
                    RecalculateFromUV(mha);
                }
            }
            if (mha != null && meshHideLoadWarnings.TryGetValue(mha, out var warning))
                EditorGUILayout.HelpBox(warning, MessageType.Warning);
        }

        private void RecalculateFromUV(MeshHideAsset mha)
        {
            if (mha == null)
            {
                return;
            }

            var slot = ResolveHideSlot(mha);
            if (slot?.asset == null)
            {
                EditorUtility.DisplayDialog("Recalculate From UV", $"The slot '{mha.AssetSlotName}' is not present on this avatar.", "OK");
                return;
            }

            if (mha.HiddenVertexesByUV == null || mha.HiddenVertexesByUV.Length == 0)
            {
                EditorUtility.DisplayDialog("Recalculate From UV", "No UV mask is present on this MeshHideAsset.", "OK");
                return;
            }

            int choice = EditorUtility.DisplayDialogComplex(
                "Recalculate From UV",
                "Select a Hide Strategy:\n\nStrict: hide only if ALL 3 vertices are marked\nWeighted: hide if 2 or more vertices are marked\nConservative: hide if ANY vertex is marked",
                "Strict",
                "Weighted",
                "Conservative");

            MeshHideAsset.TriangleHideStrategy strategy;
            if (choice == 0)
            {
                strategy = MeshHideAsset.TriangleHideStrategy.Strict;
            }
            else if (choice == 1)
            {
                strategy = MeshHideAsset.TriangleHideStrategy.Weighted;
            }
            else
            {
                strategy = MeshHideAsset.TriangleHideStrategy.Conservative;
            }

            Undo.RecordObject(mha, "Recalculate MeshHideAsset From UV");
            var old = MeshHideAsset.HideStrategy;
            MeshHideAsset.HideStrategy = strategy;
            try
            {
                mha.RebuildFlagsFromEditorUVMask(slot.asset);
            }
            finally
            {
                MeshHideAsset.HideStrategy = old;
            }

            EditorUtility.SetDirty(mha);
            AssetDatabase.SaveAssetIfDirty(mha);

            // Reload stage selections from updated flags
            RebuildTriangleSlotOwnership();
            LoadSelections();
            MarkOverlayMeshDirty();
        }

        private void SetAllSlotSelections(bool selected)
        {
            if (slotSelectionEntries == null)
            {
                return;
            }

            for (int i = 0; i < slotSelectionEntries.Count; i++)
            {
                if (slotSelectionEntries[i] == null)
                {
                    continue;
                }

                slotSelectionEntries[i].isSelected = selected;
            }

            RebuildSelectedSlotNameCache();
            MarkOverlayMeshDirty();
        }

        private void SetSlotSelectionFromVisibility(bool selected)
        {
            if (slotSelectionEntries == null)
            {
                return;
            }

            for (int i = 0; i < slotSelectionEntries.Count; i++)
            {
                var e = slotSelectionEntries[i];
                if (e == null || string.IsNullOrEmpty(e.slotName))
                {
                    continue;
                }

                if (slotLookupByName.TryGetValue(e.slotName, out var slot) && slot != null)
                {
                    e.isSelected = selected && !slot.Suppressed;
                }
                else
                {
                    e.isSelected = false;
                }
            }

            RebuildSelectedSlotNameCache();
            MarkOverlayMeshDirty();
        }

        private string GetLastMeshHideAssetFolder()
        {
            string projectKey = Application.dataPath;
            string prefKey = MeshHideAssetFolderPrefKeyPrefix + projectKey;
            string folder = EditorPrefs.GetString(prefKey, "Assets");
            if (string.IsNullOrEmpty(folder))
            {
                folder = "Assets";
            }
            return folder;
        }

        private void SetLastMeshHideAssetFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }
            string projectKey = Application.dataPath;
            string prefKey = MeshHideAssetFolderPrefKeyPrefix + projectKey;
            EditorPrefs.SetString(prefKey, folder);
        }

        private int GetAvailableLODCount()
        {
            int count = 1;
            var slots = thisDCA != null && thisDCA.umaData != null ? thisDCA.umaData.umaRecipe?.slotDataList : null;
            if (slots != null)
            {
                foreach (var slot in slots)
                {
                    if (slot?.asset == null || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData)) continue;
                    foreach (var submesh in slot.asset.meshData.submeshes)
                    {
                        if (submesh != null) count = Mathf.Max(count, submesh.LODCount());
                    }
                }
            }
            return count;
        }

        private void DrawLODSelector()
        {
            int count = GetAvailableLODCount();
            using (new EditorGUI.DisabledScope(count <= 1))
            {
                int lod = EditorGUILayout.IntSlider(new GUIContent("LOD Level", "Choose the mesh LOD whose hidden faces you want to edit. Each level has its own mask."), selectedLOD, 0, count - 1);
                if (lod != selectedLOD)
                {
                    ChangeLOD(lod);
                }
            }

            if (count <= 1)
            {
                return;
            }

            var mode = (MeshHideAsset.TriangleHideStrategy)EditorGUILayout.EnumPopup(
                new GUIContent("Copy LOD Mode", "Generate directly from LOD 0. Strict requires all 3 vertices, Weighted requires 2, and Conservative requires 1. Click Recalculate LOD to preview the result."), lodGenerationStrategy);
            if (mode != lodGenerationStrategy)
            {
                RecordSelectionUndo("Change LOD Generation Mode");
                lodGenerationStrategy = mode;
            }
            using (new EditorGUI.DisabledScope(selectedLOD == 0 || (CurrentHideAsset == null && CurrentHideCollection == null)))
            {
                if (GUILayout.Button(new GUIContent("Recalculate LOD", "Replace this LOD's preview selection from LOD 0, including its unsaved edits, using Copy LOD Mode. Undo is available; save to keep the result.")))
                {
                    RecalculateLOD();
                }
            }
        }

        private void LoadLODGenerationStrategy()
        {
            if (CurrentHideAsset != null)
            {
                lodGenerationStrategy = CurrentHideAsset.LODGenerationStrategy;
            }
            else if (CurrentHideCollection?.Assets != null)
            {
                foreach (var asset in CurrentHideCollection.Assets)
                {
                    if (asset == null) continue;
                    lodGenerationStrategy = asset.LODGenerationStrategy;
                    break;
                }
            }
        }

        private void RecalculateLOD()
        {
            if (selectedLOD <= 0 || (CurrentHideAsset == null && CurrentHideCollection == null)) return;
            RecordSelectionUndo("Recalculate LOD");
            LoadSelectionsFromAssets(true);
            SceneView.RepaintAll();
        }

        private void ChangeLOD(int lod)
        {
            lod = Mathf.Clamp(lod, 0, GetAvailableLODCount() - 1);
            if (lod == selectedLOD || thisDCA == null || thisDCA.umaData == null) return;

            StoreCurrentLODDraft();
            // Selection undo records contain triangle indices for one topology only.
            Undo.ClearUndo(this);
            selectedLOD = lod;
            RebuildMesh(false);
            RestoreOrLoadLODDraft();
            SceneView.RepaintAll();
        }

        public void DoToolsWindow(int id)
        {
            using (var scroll = new GUILayout.ScrollViewScope(FaceEditorScrollLocation))
            {
                FaceEditorScrollLocation = scroll.scrollPosition;

                DrawLODSelector();

                if (centeredLabel == null)
                {
                    centeredLabel = new GUIStyle(GUI.skin.label)
                    {
                        fontStyle = FontStyle.Bold,
                        alignment = TextAnchor.MiddleCenter
                    };
                }
                GUILayout.Label("Hide Faces", centeredLabel);

                // Tools, hide/unhide, Mirror X, Cull Backfaces, Frame, Hide All and Clear
                // live on the floating toolbar beside this panel.
                DrawCurrentFaceToolSummary();
                DrawPaintBrushOptions();

                GUILayout.Space(6);
                GUILayout.Label($"Hidden Faces: {SelectedSlotTriangleCount}");
            }

            // Saving stays visible however far the panel is scrolled.
            if ((CurrentHideAsset != null || CurrentHideCollection != null) &&
                GUILayout.Button(new GUIContent("Save Mesh Hide Assets (All Edited LODs)", "Write the hidden faces into the MeshHideAssets this editor was opened with.")))
            {
                SaveSelectionsAfterGUI(false);
            }
            if (GUILayout.Button(new GUIContent("Create MeshHideAssets (Split by Slot)", "Create a new MeshHideAsset for each slot that has hidden faces.")))
            {
                SaveSelectionsAfterGUI(true);
            }
        }

        // Saving can open a file panel or a dialog. A modal window opened while the panel's layout
        // area is open resets the layout stack, and the panel's GUILayout.EndArea then throws
        // "Stack empty", so the save runs once this GUI pass is over.
        private void SaveSelectionsAfterGUI(bool saveAs)
        {
            EditorApplication.delayCall += () =>
            {
                if (closing || thisDCA == null)
                {
                    return;
                }
                SaveSelections(saveAs);
            };
        }

        private void DrawPaintBrushOptions()
        {
            if (!paintMode)
            {
                return;
            }

            // The brush shape is chosen on the floating toolbar.
            if (paintBrushMode != PaintBrushMode.Point)
            {
                paintBrushRadius = StageBrushSize.RadiusSlider(
                    new GUIContent("Radius (mm)", "Brush radius on the model, in millimeters. The brush looks larger on screen as you zoom in."),
                    paintBrushRadius);
            }

            if (paintBrushMode == PaintBrushMode.Loadable)
            {
                EditorGUI.BeginChangeCheck();
                Texture2D newBrushTexture = (Texture2D)EditorGUILayout.ObjectField(new GUIContent("Brush Texture", "Grayscale/alpha mask used by the loadable brush."), paintBrushTexture, typeof(Texture2D), false);
                if (EditorGUI.EndChangeCheck())
                {
                    paintBrushTexture = newBrushTexture;
                    InvalidatePaintBrushCache();
                }

                if (paintBrushTexture == null)
                {
                    EditorGUILayout.HelpBox("Assign a brush texture to use the loadable brush.", MessageType.Info);
                }
            }
        }

        private void ResetCameraToSelectedSlots()
        {
            SceneView view = openedSceneView;
            if (view == null)
            {
                view = SceneView.lastActiveSceneView;
            }
            if (view == null || FaceObject == null || BakedMesh == null)
            {
                return;
            }

            if (!FrameSelectedSlots(view, view.rotation))
            {
                FrameBounds(view, new Bounds(FaceObject.transform.position, Vector3.one), view.rotation);
            }
        }

        /// <summary>Points the Scene view at the editable slots from the given direction. False when no editable slot is on the mesh.</summary>
        private bool FrameSelectedSlots(SceneView view, Quaternion rotation)
        {
            if (view == null || FaceObject == null || BakedMesh == null || !TryGetSelectedSlotBoundsWorld(out Bounds bounds))
            {
                return false;
            }

            FrameBounds(view, bounds, rotation);
            return true;
        }

        private static void FrameBounds(SceneView view, Bounds bounds, Quaternion rotation)
        {
            float radius = Mathf.Max(0.01f, bounds.extents.magnitude);
            float distance = Mathf.Max(0.1f, radius * 1.5f);
            view.LookAtDirect(bounds.center, rotation, distance);
            view.Repaint();
        }

        private bool TryGetSelectedSlotBoundsWorld(out Bounds bounds)
        {
            bounds = default;
            if (FaceObject == null || BakedMesh == null || triangleSlotOwnership == null || triangleSlotOwnership.Count == 0)
            {
                return false;
            }

            RefreshBakedMeshCaches();
            Vector3[] vertices = bakedVertices;
            if (vertices == null)
            {
                return false;
            }
            Matrix4x4 matrix = FaceObject.transform.localToWorldMatrix;
            Dictionary<int, int[]> trianglesBySubmesh = new Dictionary<int, int[]>();

            bool hasAny = false;
            foreach (var pair in triangleSlotOwnership)
            {
                var owner = pair.Value;
                string slotName = owner.slot != null ? owner.slot.slotName : null;
                if (!IsSlotSelected(slotName))
                {
                    continue;
                }

                int sm = pair.Key.submeshIndex;
                if (!trianglesBySubmesh.TryGetValue(sm, out var tris))
                {
                    tris = BakedMesh.GetTriangles(sm);
                    trianglesBySubmesh.Add(sm, tris);
                }

                int ti = pair.Key.triangleIndex * 3;
                if (tris == null || ti + 2 >= tris.Length)
                {
                    continue;
                }

                Vector3 w0 = matrix.MultiplyPoint3x4(vertices[tris[ti]]);
                Vector3 w1 = matrix.MultiplyPoint3x4(vertices[tris[ti + 1]]);
                Vector3 w2 = matrix.MultiplyPoint3x4(vertices[tris[ti + 2]]);

                if (!hasAny)
                {
                    bounds = new Bounds(w0, Vector3.zero);
                    bounds.Encapsulate(w1);
                    bounds.Encapsulate(w2);
                    hasAny = true;
                }
                else
                {
                    bounds.Encapsulate(w0);
                    bounds.Encapsulate(w1);
                    bounds.Encapsulate(w2);
                }
            }

            return hasAny;
        }

        // ---------------------------------------------------------------
        // Slots panel: one row per slot with Show and Edit checkboxes, like the
        // Vertex Editor. Show displays the slot in the stage; Edit lets the tools
        // hide its faces. It replaces the separate Visibility and Selectable Slots
        // lists.
        // ---------------------------------------------------------------

        private bool showFaceSlotsWearables = true;
        private string slotsPanelNotice;
        private double slotsPanelNoticeUntil;
        private GUIStyle slotsRowLabel;
        private GUIStyle slotsRowLabelDimmed;
        private GUIStyle slotsSummaryStyle;
        private GUIStyle slotsNoticeStyle;
        private GUIStyle slotsActionLabel;

        private void EnsureSlotsPanelStyles()
        {
            if (slotsRowLabel != null)
            {
                return;
            }
            slotsRowLabel = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip };
            slotsRowLabelDimmed = new GUIStyle(slotsRowLabel);
            slotsRowLabelDimmed.normal.textColor = EditorGUIUtility.isProSkin
                ? new Color(0.55f, 0.55f, 0.55f)
                : new Color(0.45f, 0.45f, 0.45f);
            slotsSummaryStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            slotsNoticeStyle = new GUIStyle(slotsSummaryStyle) { fontStyle = FontStyle.Bold };
            slotsNoticeStyle.normal.textColor = EditorGUIUtility.isProSkin
                ? new Color(1f, 0.75f, 0.3f)
                : new Color(0.65f, 0.35f, 0f);
            // Same height and margins as the mini buttons beside it, so the text lines up.
            slotsActionLabel = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                fixedHeight = EditorStyles.miniButton.fixedHeight > 0f ? EditorStyles.miniButton.fixedHeight : EditorGUIUtility.singleLineHeight,
                margin = new RectOffset(EditorStyles.miniBoldLabel.margin.left, EditorStyles.miniBoldLabel.margin.right,
                    EditorStyles.miniButton.margin.top, EditorStyles.miniButton.margin.bottom),
                padding = new RectOffset(EditorStyles.miniBoldLabel.padding.left, EditorStyles.miniBoldLabel.padding.right, 0, 0),
            };
        }

        /// <summary>Shows a short message in the Slots panel header for a few seconds.</summary>
        private void ShowSlotsPanelNotice(string message)
        {
            slotsPanelNotice = message;
            slotsPanelNoticeUntil = EditorApplication.timeSinceStartup + 3.0;
            SceneView.RepaintAll();
        }

        private SlotSelectionEntry GetSlotSelectionEntry(string slotName)
        {
            if (slotSelectionEntries == null || string.IsNullOrEmpty(slotName))
            {
                return null;
            }
            for (int i = 0; i < slotSelectionEntries.Count; i++)
            {
                var entry = slotSelectionEntries[i];
                if (entry != null && string.Equals(entry.slotName, slotName, StringComparison.Ordinal))
                {
                    return entry;
                }
            }
            return null;
        }

        /// <summary>Changes which slots the tools may edit, then refreshes the overlay.</summary>
        private void SetSlotsEditable(Func<SlotData, bool, bool> editable)
        {
            if (slotSelectionEntries == null)
            {
                return;
            }
            bool changed = false;
            for (int i = 0; i < slotSelectionEntries.Count; i++)
            {
                var entry = slotSelectionEntries[i];
                if (entry == null || string.IsNullOrEmpty(entry.slotName) ||
                    !slotLookupByName.TryGetValue(entry.slotName, out var slot) || slot == null)
                {
                    continue;
                }
                bool wanted = editable(slot, entry.isSelected);
                if (wanted != entry.isSelected)
                {
                    entry.isSelected = wanted;
                    changed = true;
                }
            }
            if (changed)
            {
                RebuildSelectedSlotNameCache();
                MarkOverlayMeshDirty();
                SceneView.RepaintAll();
            }
        }

        private void DoSlotsWindow(int id)
        {
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null)
            {
                EditorGUILayout.HelpBox("No UMA data available.", MessageType.Warning);
                return;
            }

            EnsureSlotsPanelStyles();
            RefreshVisibleSlotListsIfNeeded();

            bool wasChanged = false;
            bool wasRecipeChanged = false;
            bool soloed = false;
            var wearables = thisDCA.GetVisibleWearables();
            SlotData[] slots = thisDCA.umaData.umaRecipe.slotDataList ?? Array.Empty<SlotData>();

            if (EnsureAtLeastOneVisibleSlot())
            {
                wasChanged = true;
            }

            int visibleSlotCount = GetVisibleSlotCount();
            int editingCount = 0;
            foreach (var slot in slots)
            {
                if (slot != null && !slot.Suppressed && IsSlotSelected(slot.slotName)) editingCount++;
            }

            // Header: a one-line summary, or a short-lived notice.
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                bool showNotice = !string.IsNullOrEmpty(slotsPanelNotice) && EditorApplication.timeSinceStartup < slotsPanelNoticeUntil;
                GUILayout.Label(showNotice ? slotsPanelNotice : "Editing " + editingCount + " of " + visibleSlotCount + " shown",
                    showNotice ? slotsNoticeStyle : slotsSummaryStyle);
            }

            // Quick actions stay above the list so they never scroll out of view.
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Edit", "Choose which slots the tools may hide faces on."), slotsActionLabel, GUILayout.Width(34));
                if (GUILayout.Button(new GUIContent("All", "Make every shown slot editable."), EditorStyles.miniButtonLeft))
                {
                    SetSlotsEditable((slot, current) => !slot.Suppressed);
                }
                if (GUILayout.Button(new GUIContent("None", "Lock every slot."), EditorStyles.miniButtonMid))
                {
                    SetSlotsEditable((slot, current) => false);
                }
                if (GUILayout.Button(new GUIContent("Invert", "Swap editable and locked slots among the shown slots."), EditorStyles.miniButtonRight))
                {
                    SetSlotsEditable((slot, current) => !slot.Suppressed && !current);
                }
            }

            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Show", "Choose which slots are displayed."), slotsActionLabel, GUILayout.Width(34));
                if (GUILayout.Button(new GUIContent("All", "Show every slot."), EditorStyles.miniButtonLeft))
                {
                    foreach (var slot in slots)
                    {
                        if (slot != null && slot.Suppressed)
                        {
                            slot.Suppressed = false;
                            wasChanged = true;
                        }
                    }
                }
                if (GUILayout.Button(new GUIContent("Editable Only", "Hide every slot that is not editable."), EditorStyles.miniButtonMid))
                {
                    if (editingCount == 0)
                    {
                        ShowSlotsPanelNotice("No slot is editable.");
                    }
                    else
                    {
                        foreach (var slot in slots)
                        {
                            if (slot != null && !slot.Suppressed && !IsSlotSelected(slot.slotName))
                            {
                                slot.Suppressed = true;
                                wasChanged = true;
                            }
                        }
                    }
                }
                if (GUILayout.Button(new GUIContent("Invert", "Swap shown and hidden slots and wearables."), EditorStyles.miniButtonRight))
                {
                    int totalSlots = 0;
                    foreach (var slot in slots)
                    {
                        if (slot != null) totalSlots++;
                    }
                    if (totalSlots > 0 && totalSlots == visibleSlotCount)
                    {
                        ShowSlotsPanelNotice("At least one slot must stay visible.");
                    }
                    else
                    {
                        if (wearables != null)
                        {
                            foreach (var wearable in wearables)
                            {
                                if (wearable == null) continue;
                                wearable.disabled = !wearable.disabled;
                                wasRecipeChanged = true;
                            }
                        }
                        foreach (var slot in slots)
                        {
                            if (slot == null) continue;
                            slot.Suppressed = !slot.Suppressed;
                            wasChanged = true;
                        }
                    }
                }
            }
            GUILayout.Space(2);

            using (var scroll = new GUILayout.ScrollViewScope(VisibleWearablesLocation))
            {
                VisibleWearablesLocation = scroll.scrollPosition;

                // Wearables (whole recipes) can be shown or hidden as a group.
                if (wearables != null && wearables.Length > 0)
                {
                    showFaceSlotsWearables = EditorGUILayout.Foldout(showFaceSlotsWearables, "Wearables (" + wearables.Length + ")", true);
                    if (showFaceSlotsWearables)
                    {
                        foreach (var wearable in wearables)
                        {
                            if (wearable == null) continue;
                            using (new GUILayout.HorizontalScope())
                            {
                                GUILayout.Space(8);
                                bool wasHidden = wearable.disabled;
                                wearable.disabled = !GUILayout.Toggle(!wearable.disabled, new GUIContent(string.Empty, "Show this wearable."), GUILayout.Width(18));
                                if (wasHidden != wearable.disabled)
                                {
                                    wasRecipeChanged = true;
                                }
                                GUILayout.Label(new GUIContent(wearable.name, wearable.name), wearable.disabled ? slotsRowLabelDimmed : slotsRowLabel, GUILayout.MinWidth(40));
                            }
                        }
                    }
                    GUILayout.Space(4);
                }

                // Column headings.
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent("Show", "Display the slot in the stage."), EditorStyles.miniBoldLabel, GUILayout.Width(34));
                    GUILayout.Label(new GUIContent("Edit", "Let the tools hide this slot's faces."), EditorStyles.miniBoldLabel, GUILayout.Width(30));
                    GUILayout.Label("Slot", EditorStyles.miniBoldLabel);
                }

                string soloRequest = null;
                foreach (var slot in slots)
                {
                    if (slot == null || string.IsNullOrEmpty(slot.slotName))
                    {
                        continue;
                    }

                    SlotSelectionEntry entry = GetSlotSelectionEntry(slot.slotName);
                    bool editable = !slot.Suppressed && entry != null && entry.isSelected;

                    using (new GUILayout.HorizontalScope())
                    {
                        // Show
                        GUILayout.Space(8);
                        bool desiredVisible = GUILayout.Toggle(!slot.Suppressed, new GUIContent(string.Empty, "Show this slot in the stage."), GUILayout.Width(26));
                        if (desiredVisible == slot.Suppressed)
                        {
                            if (desiredVisible)
                            {
                                slot.Suppressed = false;
                                visibleSlotCount++;
                                wasChanged = true;
                            }
                            else if (visibleSlotCount <= 1)
                            {
                                ShowSlotsPanelNotice("At least one slot must stay visible.");
                            }
                            else
                            {
                                slot.Suppressed = true;
                                visibleSlotCount--;
                                wasChanged = true;
                            }
                        }

                        // Edit
                        using (new EditorGUI.DisabledScope(slot.Suppressed || entry == null))
                        {
                            string editTip = slot.Suppressed ? "Hidden. Show it to edit it." : "Let the tools hide this slot's faces.";
                            bool requested = GUILayout.Toggle(editable, new GUIContent(string.Empty, editTip), GUILayout.Width(22));
                            if (requested != editable && entry != null && !slot.Suppressed)
                            {
                                entry.isSelected = requested;
                                RebuildSelectedSlotNameCache();
                                MarkOverlayMeshDirty();
                            }
                        }

                        // Name: clicking it toggles Edit, like the checkbox. The full name is in the tooltip.
                        string tooltip = slot.slotName +
                            (slot.Suppressed ? "\nHidden. Show it to edit it." : editable ? "\nEditable." : "\nLocked: the tools will not change it.") +
                            "\nClick to toggle Edit. Solo (S) makes it the only editable slot.";
                        if (GUILayout.Button(new GUIContent(slot.slotName, tooltip), editable ? slotsRowLabel : slotsRowLabelDimmed, GUILayout.MinWidth(40)) &&
                            !slot.Suppressed && entry != null)
                        {
                            entry.isSelected = !entry.isSelected;
                            RebuildSelectedSlotNameCache();
                            MarkOverlayMeshDirty();
                        }

                        // Solo: show it if needed and make it the only editable slot.
                        if (GUILayout.Button(new GUIContent("S", "Solo: make this the only editable slot (and show it)."), EditorStyles.miniButton, GUILayout.Width(22)))
                        {
                            soloRequest = slot.slotName;
                            if (slot.Suppressed)
                            {
                                slot.Suppressed = false;
                                visibleSlotCount++;
                                wasChanged = true;
                            }
                        }
                    }
                }

                if (soloRequest != null)
                {
                    SetSlotsEditable((slot, current) => string.Equals(slot.slotName, soloRequest, StringComparison.Ordinal));
                    soloed = true;
                }
            }

            if (wasRecipeChanged || wasChanged)
            {
                RebuildMesh(wasRecipeChanged, true);
            }
            if (soloed)
            {
                // Show the soloed slot, as Frame Slots does, after any rebuild above has put it on the mesh.
                ResetCameraToSelectedSlots();
            }
        }

        // The tool and its settings are kept between sessions (EditorPrefs, so for every project on this machine,
        // as the panels and the raycast settings are). The fields are plain private ones, which a script reload keeps.
        private const string ToolPrefKeyPrefix = "UMA.FaceEditorStage.Tool.";
        private bool toolPrefsLoaded;
        private FaceTool savedTool;
        private float savedBrushRadius;
        private Texture2D savedBrushTexture;
        private bool savedMirrorX;
        private bool savedCullBackfaces;
        private bool savedAddMode;
        private MeshHideAsset.TriangleHideStrategy savedLodStrategy;

        private void LoadToolPrefs()
        {
            int tool = EditorPrefs.GetInt(ToolPrefKeyPrefix + "Tool", (int)CurrentFaceTool);
            if (Enum.IsDefined(typeof(FaceTool), tool))
            {
                SetFaceTool((FaceTool)tool);
            }
            paintBrushRadius = Mathf.Clamp(
                EditorPrefs.GetFloat(ToolPrefKeyPrefix + "Radius", paintBrushRadius),
                StageBrushSize.MinRadiusMm / 1000f, StageBrushSize.MaxRadiusMm / 1000f);
            paintMirrorX = EditorPrefs.GetBool(ToolPrefKeyPrefix + "MirrorX", paintMirrorX);
            rubberBandCullBackfaces = EditorPrefs.GetBool(ToolPrefKeyPrefix + "CullBackfaces", rubberBandCullBackfaces);
            paintAddMode = EditorPrefs.GetBool(ToolPrefKeyPrefix + "HideFaces", paintAddMode);
            int lodStrategy = EditorPrefs.GetInt(ToolPrefKeyPrefix + "CopyLODMode", (int)lodGenerationStrategy);
            if (Enum.IsDefined(typeof(MeshHideAsset.TriangleHideStrategy), lodStrategy))
            {
                lodGenerationStrategy = (MeshHideAsset.TriangleHideStrategy)lodStrategy;
            }

            // The brush texture is kept by GUID, so it is found again after the file is moved or renamed.
            string textureGuid = EditorPrefs.GetString(ToolPrefKeyPrefix + "BrushTexture", string.Empty);
            if (!string.IsNullOrEmpty(textureGuid))
            {
                Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(textureGuid));
                if (texture != null)
                {
                    paintBrushTexture = texture;
                    InvalidatePaintBrushCache();
                }
            }

            RememberToolPrefs();
            toolPrefsLoaded = true;
        }

        private void RememberToolPrefs()
        {
            savedTool = CurrentFaceTool;
            savedBrushRadius = paintBrushRadius;
            savedBrushTexture = paintBrushTexture;
            savedMirrorX = paintMirrorX;
            savedCullBackfaces = rubberBandCullBackfaces;
            savedAddMode = paintAddMode;
            savedLodStrategy = lodGenerationStrategy;
        }

        /// <summary>Writes the tool and its settings when one of them has changed since they were last written.</summary>
        private void SaveToolPrefsIfChanged()
        {
            // A stage that was never opened (a test builds one by hand) has loaded nothing and writes nothing.
            if (!toolPrefsLoaded)
            {
                return;
            }
            if (savedTool == CurrentFaceTool && savedBrushRadius == paintBrushRadius && savedBrushTexture == paintBrushTexture &&
                savedMirrorX == paintMirrorX && savedCullBackfaces == rubberBandCullBackfaces &&
                savedAddMode == paintAddMode && savedLodStrategy == lodGenerationStrategy)
            {
                return;
            }

            EditorPrefs.SetInt(ToolPrefKeyPrefix + "Tool", (int)CurrentFaceTool);
            EditorPrefs.SetFloat(ToolPrefKeyPrefix + "Radius", paintBrushRadius);
            EditorPrefs.SetBool(ToolPrefKeyPrefix + "MirrorX", paintMirrorX);
            EditorPrefs.SetBool(ToolPrefKeyPrefix + "CullBackfaces", rubberBandCullBackfaces);
            EditorPrefs.SetBool(ToolPrefKeyPrefix + "HideFaces", paintAddMode);
            EditorPrefs.SetInt(ToolPrefKeyPrefix + "CopyLODMode", (int)lodGenerationStrategy);
            string texturePath = paintBrushTexture != null ? AssetDatabase.GetAssetPath(paintBrushTexture) : string.Empty;
            EditorPrefs.SetString(ToolPrefKeyPrefix + "BrushTexture",
                string.IsNullOrEmpty(texturePath) ? string.Empty : AssetDatabase.AssetPathToGUID(texturePath));
            RememberToolPrefs();
        }

        private void LoadCollapsePrefsIfNeeded()
        {
            if (collapsePrefsLoaded)
            {
                return;
            }
            collapsePrefsLoaded = true;

            visibilityPanelCollapsed = EditorPrefs.GetBool(PanelCollapsePrefKeyPrefix + "Visibility", false);
            meshHideAssetsPanelCollapsed = EditorPrefs.GetBool(PanelCollapsePrefKeyPrefix + "MeshHideAssets", false);
            faceToolsPanelCollapsed = EditorPrefs.GetBool(PanelCollapsePrefKeyPrefix + "FaceTools", false);
        }

        private int GetVisibleSlotCount()
        {
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return 0;
            }

            int visible = 0;
            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;
                if (!slot.Suppressed) visible++;
            }
            return visible;
        }

        private bool EnsureAtLeastOneVisibleSlot()
        {
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return false;
            }

            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            bool hasVisible = false;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;
                if (!slot.Suppressed)
                {
                    hasVisible = true;
                    break;
                }
            }

            if (hasVisible)
            {
                return false;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;
                slot.Suppressed = false;
                return true;
            }

            return false;
        }

        private void RefreshVisibleSlotListsIfNeeded()
        {
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                RefreshVisibleSlotLists();
                RefreshSlotSelectionEntries();
                return;
            }

            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            int sig = 17;
            int count = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot == null || string.IsNullOrEmpty(slot.slotName))
                {
                    continue;
                }

                // Build a compact signature of current slot list + suppression state.
                unchecked
                {
                    sig = (sig * 31) ^ slot.slotName.GetHashCode();
                    sig = (sig * 31) ^ (slot.Suppressed ? 1 : 0);
                }
                if (!slot.Suppressed)
                {
                    count++;
                }
            }

            if (sig == visibleSlotsSignature && count == visibleSlotsCount)
            {
                return;
            }

            visibleSlotsSignature = sig;
            visibleSlotsCount = count;

            RefreshVisibleSlotLists();
            RefreshSlotSelectionEntries();
        }

        private void RefreshVisibleSlotLists()
        {
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null)
            {
                selectFrom = new string[] { "All Slots" };
                visibleSelectFrom = new string[] { "All Slots" };
                selectionSlot = Mathf.Clamp(selectionSlot, 0, 0);
                return;
            }

            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            if (slots == null)
            {
                selectFrom = new string[] { "All Slots" };
                visibleSelectFrom = new string[] { "All Slots" };
                selectionSlot = Mathf.Clamp(selectionSlot, 0, 0);
                return;
            }

            List<string> all = new List<string>() { "All Slots" };
            List<string> visible = new List<string>() { "All Slots" };
            foreach (var slot in slots)
            {
                if (slot == null)
                {
                    continue;
                }
                all.Add(slot.slotName);
                if (!slot.Suppressed)
                {
                    visible.Add(slot.slotName);
                }
            }

            selectFrom = all.ToArray();
            visibleSelectFrom = visible.ToArray();

            selectionSlot = Mathf.Clamp(selectionSlot, 0, selectFrom.Length - 1);
            RefreshSlotSelectionEntries();
            RebuildTriangleSlotOwnership();
            PruneSelectionsForCurrentOwnership();
        }

        private void RefreshSlotSelectionEntries()
        {
            slotLookupByName.Clear();

            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                slotSelectionEntries.Clear();
                RebuildSelectedSlotNameCache();
                return;
            }

            Dictionary<string, bool> existing = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < slotSelectionEntries.Count; i++)
            {
                var e = slotSelectionEntries[i];
                if (e == null || string.IsNullOrEmpty(e.slotName))
                {
                    continue;
                }

                existing[e.slotName] = e.isSelected;
            }

            List<SlotSelectionEntry> rebuilt = new List<SlotSelectionEntry>();
            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot == null || string.IsNullOrEmpty(slot.slotName))
                {
                    continue;
                }

                if (!slotLookupByName.ContainsKey(slot.slotName))
                {
                    slotLookupByName.Add(slot.slotName, slot);

                    bool selected = false;
                    if (existing.TryGetValue(slot.slotName, out var existingSelected))
                    {
                        selected = existingSelected;
                    }

                    rebuilt.Add(new SlotSelectionEntry
                    {
                        slotName = slot.slotName,
                        isSelected = selected
                    });
                }
            }

            slotSelectionEntries = rebuilt;
            RebuildSelectedSlotNameCache();
        }

        private bool IsSlotSelected(string slotName)
        {
            return !string.IsNullOrEmpty(slotName) && selectedSlotNames.Contains(slotName);
        }

        private void RebuildSelectedSlotNameCache()
        {
            HashSet<string> rebuilt = new HashSet<string>(StringComparer.Ordinal);
            if (slotSelectionEntries != null)
            {
                for (int i = 0; i < slotSelectionEntries.Count; i++)
                {
                    var entry = slotSelectionEntries[i];
                    if (entry == null || string.IsNullOrEmpty(entry.slotName) || !entry.isSelected)
                    {
                        continue;
                    }

                    rebuilt.Add(entry.slotName);
                }
            }

            if (selectedSlotNames.SetEquals(rebuilt))
            {
                return;
            }

            selectedSlotNames.Clear();
            foreach (string slotName in rebuilt)
            {
                selectedSlotNames.Add(slotName);
            }

            slotSelectionVersion++;
            InvalidatePaintScreenTriangleCache();
        }

        private void RebuildTriangleSlotOwnership()
        {
            slotTriangleCacheBuilt = false;
            slotTriangleCache.Clear();
            InvalidatePaintScreenTriangleCache();
            triangleSlotOwnership.Clear();
            slotLocalToBaked.Clear();
            bakedVertexSlotRanges.Clear();

            var slots = thisDCA != null && thisDCA.umaData != null ? thisDCA.umaData.umaRecipe?.slotDataList : null;
            if (BakedMesh == null || slots == null) return;

            // A combined submesh can contain several slots. Match every triangle to its own slot,
            // then to the selected LOD's local triangle index, rather than sampling one owner per submesh.
            var trianglesBySlot = new Dictionary<SlotData, Dictionary<(int, int, int), SlotTriangleAddress>>();
            foreach (var slot in slots)
            {
                if (slot?.asset == null || slot.Suppressed || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData)) continue;
                var meshData = slot.asset.meshData;
                if (meshData.vertexCount <= 0) continue;
                bakedVertexSlotRanges.Add((slot.vertexOffset, slot.vertexOffset + meshData.vertexCount, slot));
                var lookup = new Dictionary<(int, int, int), SlotTriangleAddress>();
                for (int sm = 0; sm < meshData.subMeshCount; sm++)
                {
                    var triangles = SlotToMesh.GetTriangles(meshData, sm, selectedLOD);
                    for (int t = 0; t + 2 < triangles.Length; t += 3)
                    {
                        var key = GetTriangleVertexKey(triangles[t], triangles[t + 1], triangles[t + 2]);
                        if (!lookup.ContainsKey(key))
                        {
                            lookup.Add(key, new SlotTriangleAddress { slot = slot, slotSubmeshIndex = sm, slotTriangleIndex = t / 3 });
                        }
                    }
                }
                trianglesBySlot[slot] = lookup;
            }
            bakedVertexSlotRanges.Sort((a, b) => a.start.CompareTo(b.start));

            for (int sm = 0; sm < BakedMesh.subMeshCount; sm++)
            {
                var triangles = BakedMesh.GetTriangles(sm);
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    var slot = GetSlotForBakedVertexIndex(triangles[t]);
                    if (slot == null || !trianglesBySlot.TryGetValue(slot, out var lookup)) continue;
                    var key = GetTriangleVertexKey(triangles[t] - slot.vertexOffset, triangles[t + 1] - slot.vertexOffset, triangles[t + 2] - slot.vertexOffset);
                    if (!lookup.TryGetValue(key, out var address)) continue;
                    var bakedKey = new TriangleKey(sm, t / 3);
                    triangleSlotOwnership.Add(bakedKey, address);
                    var slotKey = new SlotTriangleKey(slot.slotName, address.slotSubmeshIndex, address.slotTriangleIndex);
                    if (!slotLocalToBaked.ContainsKey(slotKey)) slotLocalToBaked.Add(slotKey, bakedKey);
                }
            }
        }

        private static (int, int, int) GetTriangleVertexKey(int x, int y, int z)
        {
            if (x > y) (x, y) = (y, x);
            if (y > z) (y, z) = (z, y);
            if (x > y) (x, y) = (y, x);
            return (x, y, z);
        }

        private void PruneSelectionsForCurrentOwnership()
        {
            bool changed = false;

            if (selectedSlotTrianglesSerialized == null || selectedSlotTrianglesSerialized.Count == 0)
            {
                return;
            }

            // Remove invalid entries and de-dupe. Keep selections even if not currently visible/suppressed.
            var rebuilt = new List<SerializedSlotTriangleKey>(selectedSlotTrianglesSerialized.Count);
            var seen = new HashSet<SlotTriangleKey>();
            for (int i = 0; i < selectedSlotTrianglesSerialized.Count; i++)
            {
                var k = selectedSlotTrianglesSerialized[i];
                if (string.IsNullOrEmpty(k.slotName))
                {
                    changed = true;
                    continue;
                }

                var slotKey = new SlotTriangleKey(k.slotName, k.slotSubmeshIndex, k.slotTriangleIndex);
                if (!seen.Add(slotKey))
                {
                    changed = true;
                    continue;
                }

                rebuilt.Add(k);
            }

            if (changed)
            {
                selectedSlotTrianglesSerialized = rebuilt;
                RebuildSelectedSlotTrianglesFromSerialized();
            }

            if (changed)
            {
                selectionVersion++;
                MarkOverlayMeshDirty();
            }
        }

        private void SelectAllFaces()
        {
            EnsureSlotTriangleCacheBuilt();

            selectedSlotTriangles.Clear();
            if (selectedSlotTrianglesSerialized == null)
            {
                selectedSlotTrianglesSerialized = new List<SerializedSlotTriangleKey>();
            }
            else
            {
                selectedSlotTrianglesSerialized.Clear();
            }

            if (BakedMesh == null || FaceObject == null)
            {
                return;
            }

            for (int i = 0; i < slotTriangleCache.Count; i++)
            {
                var tri = slotTriangleCache[i];
                if (string.IsNullOrEmpty(tri.slotName))
                {
                    continue;
                }

                if (!IsSlotSelected(tri.slotName))
                {
                    continue;
                }

                if (!slotLookupByName.TryGetValue(tri.slotName, out var slot) || slot == null)
                {
                    continue;
                }

                if (slot.Suppressed)
                {
                    continue;
                }

                var slotKey = new SlotTriangleKey(tri.slotName, tri.slotSubmeshIndex, tri.slotTriangleIndex);
                if (!AddSelectedSlotTriangle(slotKey))
                {
                    continue;
                }
            }

            selectionVersion++;
            MarkOverlayMeshDirty();
        }

        private void RecordSelectionUndo(string action)
        {
            Undo.RegisterCompleteObjectUndo(this, action);
            EditorUtility.SetDirty(this);
        }

        private void HandleFacePick(Event evt, SceneView view)
        {
            if (evt == null)
            {
                return;
            }

            if (raycastTestMode && evt.type == EventType.MouseDown && evt.button == 0 && !evt.alt && GUIUtility.hotControl == 0)
            {
                TryPickTestRaycastVertex(evt.mousePosition);
                // Let normal selection continue too.
            }

            if (paintMode && (evt.keyCode == KeyCode.LeftShift || evt.keyCode == KeyCode.RightShift) &&
                (evt.type == EventType.KeyDown || evt.type == EventType.KeyUp))
            {
                // Redraw the brush in the other mode's colour as soon as Shift goes down or up.
                SceneView.RepaintAll();
            }

            if (evt.alt)
            {
                return;
            }

            if (isPointerDown && !isPaintDragging && (evt.type == EventType.Repaint || evt.type == EventType.Layout))
            {
                Handles.BeginGUI();
                Handles.DrawSolidRectangleWithOutline(currentDragRect, rubberBandColor, Color.black);
                Handles.EndGUI();
            }

            if (GUIUtility.hotControl != 0)
            {
                // interacting with UI
                return;
            }

            if (evt.button != 0 && evt.type != EventType.Repaint && evt.type != EventType.Layout)
            {
                return;
            }

            if (meshCollider == null)
            {
                return;
            }

            if (evt.type == EventType.MouseDown && evt.button == 0)
            {
                isPointerDown = true;
                dragStartMousePos = evt.mousePosition;
                currentDragRect = new Rect(dragStartMousePos, Vector2.zero);

                bool modifierPaint = !paintMode && (evt.shift || evt.control);
                isPaintDragging = paintMode || modifierPaint;

                if (isPaintDragging)
                {
                    bool add = paintMode ? BrushAddsFaces(evt) : evt.shift;
                    RecordSelectionUndo(add ? "Paint Add Faces" : "Paint Remove Faces");
                    ApplyPaintSelectionAtMouse(evt.mousePosition, add, paintMode, view);
                    evt.Use();
                }

                return;
            }

            if (!isPointerDown)
            {
                return;
            }

            if (evt.type == EventType.MouseDrag && evt.button == 0)
            {
                if (isPaintDragging)
                {
                    bool add = paintMode ? BrushAddsFaces(evt) : evt.shift;
                    ApplyPaintSelectionAtMouse(evt.mousePosition, add, paintMode, view);
                }
                else
                {
                    UpdateDragRect(evt.mousePosition);
                }

                evt.Use();
                SceneView.RepaintAll();
                return;
            }

            if (evt.type == EventType.MouseUp && evt.button == 0)
            {
                float dragDistance = (evt.mousePosition - dragStartMousePos).magnitude;
                bool wasPaint = isPaintDragging;
                isPointerDown = false;
                isPaintDragging = false;

                if (wasPaint)
                {
                    evt.Use();
                    return;
                }

                UpdateDragRect(evt.mousePosition);
                if (dragDistance <= ClickDragThreshold)
                {
                    RecordSelectionUndo(paintAddMode ? "Click Add Face" : "Click Remove Face");
                    ApplySelectionAtMouse(evt.mousePosition, paintAddMode);
                }
                else
                {
                    RecordSelectionUndo(paintAddMode ? "Rectangle Add Faces" : "Rectangle Remove Faces");
                    ApplyRectangleSelection(currentDragRect, paintAddMode);
                }

                evt.Use();
            }
        }

        private void TryPickTestRaycastVertex(Vector2 mousePosition)
        {
            if (meshCollider == null || FaceObject == null || BakedMesh == null)
            {
                return;
            }
            if (string.IsNullOrEmpty(raycastTestSourceSlot) || raycastTestSourceSlot == "All Slots")
            {
                return;
            }

            SlotData sourceSlot = thisDCA != null && thisDCA.umaData != null && thisDCA.umaData.umaRecipe != null ? thisDCA.umaData.umaRecipe.GetSlot(raycastTestSourceSlot) : null;
            if (sourceSlot == null || sourceSlot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(sourceSlot.asset.meshData))
            {
                return;
            }

            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
            if (!meshCollider.Raycast(ray, out RaycastHit hitInfo, 1000f))
            {
                return;
            }

            int globalTriangleIndex = hitInfo.triangleIndex;
            if (!TryMapGlobalTriangleIndexToSubmesh(globalTriangleIndex, out int submeshIndex, out int triangleIndexOnSubmesh))
            {
                return;
            }

            TriangleKey key = new TriangleKey(submeshIndex, triangleIndexOnSubmesh);
            if (!triangleSlotOwnership.TryGetValue(key, out var owner) || owner.slot == null)
            {
                return;
            }

            if (!string.Equals(owner.slot.slotName, raycastTestSourceSlot, StringComparison.Ordinal))
            {
                return;
            }

            int[] tris = BakedMesh.GetTriangles(submeshIndex);
            int ti = triangleIndexOnSubmesh * 3;
            if (tris == null || ti + 2 >= tris.Length)
            {
                return;
            }

            int v0 = tris[ti];
            int v1 = tris[ti + 1];
            int v2 = tris[ti + 2];

            RefreshBakedMeshCaches();
            Vector3[] verts = bakedVertices;
            if (verts == null)
            {
                return;
            }
            Vector3 hp = FaceObject.transform.InverseTransformPoint(hitInfo.point);
            float d0 = (verts[v0] - hp).sqrMagnitude;
            float d1 = (verts[v1] - hp).sqrMagnitude;
            float d2 = (verts[v2] - hp).sqrMagnitude;

            int chosen = v0;
            float best = d0;
            if (d1 < best)
            {
                best = d1;
                chosen = v1;
            }
            if (d2 < best)
            {
                chosen = v2;
            }

            raycastTestSlotVertexIndex = Mathf.Max(0, chosen - sourceSlot.vertexOffset);
            raycastTestStatusType = MessageType.Info;
            raycastTestStatus = $"Picked vertex on {raycastTestSourceSlot}: slotVertexIndex={raycastTestSlotVertexIndex} (bakedIndex={chosen})";
        }

        private void UpdateDragRect(Vector2 currentMousePos)
        {
            Vector2 size = currentMousePos - dragStartMousePos;
            Vector2 correctedPos = dragStartMousePos;

            if (size.x < 0)
            {
                size.x = Mathf.Abs(size.x);
                correctedPos.x = dragStartMousePos.x - size.x;
            }
            if (size.y < 0)
            {
                size.y = Mathf.Abs(size.y);
                correctedPos.y = dragStartMousePos.y - size.y;
            }

            currentDragRect = new Rect(correctedPos, size);
        }

        private void ApplyPaintSelectionAtMouse(Vector2 mousePosition, bool add, bool useBrush, SceneView view)
        {
            if (!useBrush || paintBrushMode == PaintBrushMode.Point)
            {
                ApplySelectionAtMouse(mousePosition, add);
                if (paintMirrorX)
                {
                    ApplySelectionAtMouse(mousePosition, add, true);
                }
                return;
            }

            ApplyBrushSelection(mousePosition, add, view);
        }

        private void ApplyBrushSelection(Vector2 mousePosition, bool add, SceneView view)
        {
            if (FaceObject == null || BakedMesh == null)
            {
                return;
            }

            if (paintBrushMode == PaintBrushMode.Loadable && !EnsurePaintBrushPixels())
            {
                return;
            }

            if (!EnsurePaintScreenTriangleCache(view))
            {
                return;
            }

            float brushRadius = GetPaintBrushRadiusPixels(view, mousePosition);
            Rect brushBounds = new Rect(mousePosition.x - brushRadius, mousePosition.y - brushRadius, brushRadius * 2f, brushRadius * 2f);
            List<SlotTriangleKey> matchingTriangles = GetBrushSelectionMatches(mousePosition, brushRadius, brushBounds);
            bool changed = false;

            if (add)
            {
                for (int i = 0; i < matchingTriangles.Count; i++)
                {
                    changed |= AddSelectedSlotTriangle(matchingTriangles[i]);
                }
            }
            else
            {
                // Remove from the set first, then from the serialized list in one pass.
                // Removing one key at a time searched the whole list for every face.
                brushRemovedTriangles.Clear();
                for (int i = 0; i < matchingTriangles.Count; i++)
                {
                    if (selectedSlotTriangles.Remove(matchingTriangles[i]))
                    {
                        brushRemovedTriangles.Add(matchingTriangles[i]);
                    }
                }
                if (brushRemovedTriangles.Count > 0)
                {
                    changed = true;
                    selectedSlotTrianglesSerialized?.RemoveAll(k =>
                        brushRemovedTriangles.Contains(new SlotTriangleKey(k.slotName, k.slotSubmeshIndex, k.slotTriangleIndex)));
                }
            }

            if (changed)
            {
                // Only the hidden faces changed: the overlay rebuilds them from selectionVersion
                // and keeps its wireframe.
                selectionVersion++;
                SceneView.RepaintAll();
            }
        }

        private readonly HashSet<SlotTriangleKey> brushRemovedTriangles = new HashSet<SlotTriangleKey>();

        private List<SlotTriangleKey> GetBrushSelectionMatches(Vector2 mousePosition, float brushRadius, Rect brushBounds)
        {
            paintBrushSelectionBuffer.Clear();

            PaintBrushMode brushMode = paintBrushMode;
            Color32[] brushPixels = cachedPaintBrushPixels;
            int brushWidth = cachedPaintBrushWidth;
            int brushHeight = cachedPaintBrushHeight;
            int triangleCount = paintScreenTriangleCache.Count;

            if (triangleCount >= ParallelBrushSelectionThreshold)
            {
                object sync = new object();
                System.Threading.Tasks.Parallel.For(
                    0,
                    triangleCount,
                    () => new List<SlotTriangleKey>(),
                    (triangleIndex, loopState, localMatches) =>
                    {
                        PaintScreenTriangle screenTriangle = paintScreenTriangleCache[triangleIndex];
                        if (screenTriangle.screenBounds.Overlaps(brushBounds) &&
                            BrushContainsTriangle(brushMode, mousePosition, brushRadius, brushBounds, screenTriangle, brushPixels, brushWidth, brushHeight))
                        {
                            localMatches.Add(screenTriangle.slotKey);
                        }

                        return localMatches;
                    },
                    localMatches =>
                    {
                        if (localMatches.Count == 0)
                        {
                            return;
                        }

                        lock (sync)
                        {
                            paintBrushSelectionBuffer.AddRange(localMatches);
                        }
                    });

                return paintBrushSelectionBuffer;
            }

            for (int i = 0; i < triangleCount; i++)
            {
                PaintScreenTriangle screenTriangle = paintScreenTriangleCache[i];
                if (!screenTriangle.screenBounds.Overlaps(brushBounds))
                {
                    continue;
                }

                if (BrushContainsTriangle(brushMode, mousePosition, brushRadius, brushBounds, screenTriangle, brushPixels, brushWidth, brushHeight))
                {
                    paintBrushSelectionBuffer.Add(screenTriangle.slotKey);
                }
            }

            return paintBrushSelectionBuffer;
        }

        private bool EnsurePaintScreenTriangleCache(SceneView sceneView)
        {
            Camera camera = sceneView != null ? sceneView.camera : (openedSceneView != null ? openedSceneView.camera : (SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null));
            if (IsPaintScreenTriangleCacheValid(sceneView, camera))
            {
                return paintScreenTriangleCache.Count > 0;
            }

            InvalidatePaintScreenTriangleCache();
            if (FaceObject == null || BakedMesh == null || camera == null)
            {
                return false;
            }

            EnsureSlotTriangleCacheBuilt();
            EnsureBakedMeshCaches();
            Vector3[] vertices = bakedVertices;
            if (vertices == null || vertices.Length == 0)
            {
                return false;
            }

            Transform faceTransform = FaceObject.transform;
            Transform cameraTransform = camera.transform;
            Matrix4x4 localToWorld = faceTransform.localToWorldMatrix;
            Vector3 cameraForward = cameraTransform.forward;

            for (int cacheIndex = 0; cacheIndex < slotTriangleCache.Count; cacheIndex++)
            {
                CachedSlotTriangle cachedTriangle = slotTriangleCache[cacheIndex];
                if (!IsSelectableCachedTriangle(cachedTriangle, out SlotData slot))
                {
                    continue;
                }

                int bakedIndex0 = slot.vertexOffset + cachedTriangle.v0Slot;
                int bakedIndex1 = slot.vertexOffset + cachedTriangle.v1Slot;
                int bakedIndex2 = slot.vertexOffset + cachedTriangle.v2Slot;
                if (bakedIndex0 < 0 || bakedIndex1 < 0 || bakedIndex2 < 0 || bakedIndex0 >= vertices.Length || bakedIndex1 >= vertices.Length || bakedIndex2 >= vertices.Length)
                {
                    continue;
                }

                var slotKey = new SlotTriangleKey(cachedTriangle.slotName, cachedTriangle.slotSubmeshIndex, cachedTriangle.slotTriangleIndex);
                Vector3 local0 = vertices[bakedIndex0];
                Vector3 local1 = vertices[bakedIndex1];
                Vector3 local2 = vertices[bakedIndex2];
                CachePaintScreenTriangle(slotKey, local0, local1, local2, localToWorld, cameraForward);
                if (paintMirrorX)
                {
                    // Project reflected geometry under the original brush. This mirrors its
                    // whole footprint (including texture masks) from any camera angle.
                    // Swap winding because reflection reverses the triangle's handedness.
                    CachePaintScreenTriangle(slotKey, MirrorX(local0), MirrorX(local2), MirrorX(local1), localToWorld, cameraForward);
                }
            }

            paintScreenTriangleCacheValid = true;
            paintScreenTriangleCacheMesh = BakedMesh;
            paintScreenTriangleCacheSlotSelectionVersion = slotSelectionVersion;
            paintScreenTriangleCacheTriangleCount = slotTriangleCache.Count;
            paintScreenTriangleCacheCullBackfaces = rubberBandCullBackfaces;
            paintScreenTriangleCacheMirrorX = paintMirrorX;
            paintScreenTriangleCacheCameraPosition = cameraTransform.position;
            paintScreenTriangleCacheCameraRotation = cameraTransform.rotation;
            paintScreenTriangleCacheCameraOrthographic = camera.orthographic;
            paintScreenTriangleCacheCameraSize = camera.orthographicSize;
            paintScreenTriangleCacheCameraFieldOfView = camera.fieldOfView;
            paintScreenTriangleCacheCameraPixelRect = camera.pixelRect;
            paintScreenTriangleCacheSceneSize = sceneView != null ? new Vector2(sceneView.position.width, sceneView.position.height) : Vector2.zero;
            paintScreenTriangleCacheFacePosition = faceTransform.position;
            paintScreenTriangleCacheFaceRotation = faceTransform.rotation;
            paintScreenTriangleCacheFaceScale = faceTransform.lossyScale;
            return paintScreenTriangleCache.Count > 0;
        }

        private void CachePaintScreenTriangle(SlotTriangleKey slotKey, Vector3 local0, Vector3 local1, Vector3 local2, Matrix4x4 localToWorld, Vector3 cameraForward)
        {
            Vector3 world0 = localToWorld.MultiplyPoint3x4(local0);
            Vector3 world1 = localToWorld.MultiplyPoint3x4(local1);
            Vector3 world2 = localToWorld.MultiplyPoint3x4(local2);
            if (rubberBandCullBackfaces && Vector3.Dot(Vector3.Cross(world1 - world0, world2 - world0), cameraForward) >= 0f)
            {
                return;
            }

            Vector2 screen0 = HandleUtility.WorldToGUIPoint(world0);
            Vector2 screen1 = HandleUtility.WorldToGUIPoint(world1);
            Vector2 screen2 = HandleUtility.WorldToGUIPoint(world2);
            paintScreenTriangleCache.Add(new PaintScreenTriangle
            {
                slotKey = slotKey,
                screen0 = screen0,
                screen1 = screen1,
                screen2 = screen2,
                screenCenter = (screen0 + screen1 + screen2) / 3f,
                screenBounds = GetTriangleScreenBounds(screen0, screen1, screen2)
            });
        }

        private static Vector3 MirrorX(Vector3 point)
        {
            return new Vector3(-point.x, point.y, point.z);
        }

        private bool IsPaintScreenTriangleCacheValid(SceneView sceneView, Camera camera)
        {
            if (!paintScreenTriangleCacheValid || camera == null || FaceObject == null)
            {
                return false;
            }

            Transform faceTransform = FaceObject.transform;
            Transform cameraTransform = camera.transform;
            Vector2 sceneSize = sceneView != null ? new Vector2(sceneView.position.width, sceneView.position.height) : Vector2.zero;

            return paintScreenTriangleCacheMesh == BakedMesh &&
                   paintScreenTriangleCacheSlotSelectionVersion == slotSelectionVersion &&
                   paintScreenTriangleCacheTriangleCount == slotTriangleCache.Count &&
                   paintScreenTriangleCacheCullBackfaces == rubberBandCullBackfaces &&
                   paintScreenTriangleCacheMirrorX == paintMirrorX &&
                   paintScreenTriangleCacheCameraPosition == cameraTransform.position &&
                   paintScreenTriangleCacheCameraRotation == cameraTransform.rotation &&
                   paintScreenTriangleCacheCameraOrthographic == camera.orthographic &&
                   Mathf.Approximately(paintScreenTriangleCacheCameraSize, camera.orthographicSize) &&
                   Mathf.Approximately(paintScreenTriangleCacheCameraFieldOfView, camera.fieldOfView) &&
                   SameRect(paintScreenTriangleCacheCameraPixelRect, camera.pixelRect) &&
                   paintScreenTriangleCacheSceneSize == sceneSize &&
                   paintScreenTriangleCacheFacePosition == faceTransform.position &&
                   paintScreenTriangleCacheFaceRotation == faceTransform.rotation &&
                   paintScreenTriangleCacheFaceScale == faceTransform.lossyScale;
        }

        private void InvalidatePaintScreenTriangleCache()
        {
            paintScreenTriangleCacheValid = false;
            paintScreenTriangleCacheMesh = null;
            paintScreenTriangleCacheSlotSelectionVersion = -1;
            paintScreenTriangleCacheTriangleCount = -1;
            paintScreenTriangleCache.Clear();
        }

        private static Rect GetTriangleScreenBounds(Vector2 screen0, Vector2 screen1, Vector2 screen2)
        {
            float minX = Mathf.Min(screen0.x, Mathf.Min(screen1.x, screen2.x));
            float minY = Mathf.Min(screen0.y, Mathf.Min(screen1.y, screen2.y));
            float maxX = Mathf.Max(screen0.x, Mathf.Max(screen1.x, screen2.x));
            float maxY = Mathf.Max(screen0.y, Mathf.Max(screen1.y, screen2.y));
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        private static bool SameRect(Rect left, Rect right)
        {
            return Mathf.Approximately(left.x, right.x) &&
                   Mathf.Approximately(left.y, right.y) &&
                   Mathf.Approximately(left.width, right.width) &&
                   Mathf.Approximately(left.height, right.height);
        }

        private bool IsSelectableCachedTriangle(CachedSlotTriangle cachedTriangle, out SlotData slot)
        {
            slot = null;
            if (string.IsNullOrEmpty(cachedTriangle.slotName))
            {
                return false;
            }

            if (!IsSlotSelected(cachedTriangle.slotName))
            {
                return false;
            }

            if (!slotLookupByName.TryGetValue(cachedTriangle.slotName, out slot) || slot == null || slot.Suppressed)
            {
                return false;
            }

            return true;
        }

        private static bool BrushContainsTriangle(PaintBrushMode brushMode, Vector2 brushCenter, float brushRadius, Rect brushBounds, PaintScreenTriangle screenTriangle, Color32[] brushPixels, int brushWidth, int brushHeight)
        {
            Vector2 screen0 = screenTriangle.screen0;
            Vector2 screen1 = screenTriangle.screen1;
            Vector2 screen2 = screenTriangle.screen2;

            if (BrushContainsPoint(brushMode, screen0, brushCenter, brushRadius, brushBounds, brushPixels, brushWidth, brushHeight) ||
                BrushContainsPoint(brushMode, screen1, brushCenter, brushRadius, brushBounds, brushPixels, brushWidth, brushHeight) ||
                BrushContainsPoint(brushMode, screen2, brushCenter, brushRadius, brushBounds, brushPixels, brushWidth, brushHeight) ||
                BrushContainsPoint(brushMode, screenTriangle.screenCenter, brushCenter, brushRadius, brushBounds, brushPixels, brushWidth, brushHeight))
            {
                return true;
            }

            if (PointInScreenTriangle(brushCenter, screen0, screen1, screen2) && BrushContainsPoint(brushMode, brushCenter, brushCenter, brushRadius, brushBounds, brushPixels, brushWidth, brushHeight))
            {
                return true;
            }

            if (brushMode == PaintBrushMode.Circle)
            {
                float radiusSquared = brushRadius * brushRadius;
                return DistancePointToSegmentSquared(brushCenter, screen0, screen1) <= radiusSquared ||
                       DistancePointToSegmentSquared(brushCenter, screen1, screen2) <= radiusSquared ||
                       DistancePointToSegmentSquared(brushCenter, screen2, screen0) <= radiusSquared;
            }

            if (brushMode == PaintBrushMode.Square)
            {
                return TriangleIntersectsRect(brushBounds, screen0, screen1, screen2);
            }

            return false;
        }

        private static bool BrushContainsPoint(PaintBrushMode brushMode, Vector2 screenPoint, Vector2 brushCenter, float brushRadius, Rect brushBounds, Color32[] brushPixels, int brushWidth, int brushHeight)
        {
            switch (brushMode)
            {
                case PaintBrushMode.Circle:
                    return (screenPoint - brushCenter).sqrMagnitude <= brushRadius * brushRadius;
                case PaintBrushMode.Square:
                    return brushBounds.Contains(screenPoint);
                case PaintBrushMode.Loadable:
                    if (!brushBounds.Contains(screenPoint))
                    {
                        return false;
                    }

                    float normalizedX = (screenPoint.x - brushBounds.xMin) / Mathf.Max(1f, brushBounds.width);
                    float normalizedY = (screenPoint.y - brushBounds.yMin) / Mathf.Max(1f, brushBounds.height);
                    return GetPaintBrushTextureMask(normalizedX, normalizedY, brushPixels, brushWidth, brushHeight) > PaintBrushMaskThreshold;
                default:
                    return false;
            }
        }

        private static bool PointInScreenTriangle(Vector2 point, Vector2 triangle0, Vector2 triangle1, Vector2 triangle2)
        {
            float denominator = ((triangle1.y - triangle2.y) * (triangle0.x - triangle2.x)) + ((triangle2.x - triangle1.x) * (triangle0.y - triangle2.y));
            if (Mathf.Abs(denominator) < 1e-5f)
            {
                return false;
            }

            float alpha = (((triangle1.y - triangle2.y) * (point.x - triangle2.x)) + ((triangle2.x - triangle1.x) * (point.y - triangle2.y))) / denominator;
            float beta = (((triangle2.y - triangle0.y) * (point.x - triangle2.x)) + ((triangle0.x - triangle2.x) * (point.y - triangle2.y))) / denominator;
            float gamma = 1f - alpha - beta;
            return alpha >= 0f && beta >= 0f && gamma >= 0f;
        }

        private static float DistancePointToSegmentSquared(Vector2 point, Vector2 segmentStart, Vector2 segmentEnd)
        {
            Vector2 segment = segmentEnd - segmentStart;
            float segmentLengthSquared = segment.sqrMagnitude;
            if (segmentLengthSquared <= Mathf.Epsilon)
            {
                return (point - segmentStart).sqrMagnitude;
            }

            float position = Mathf.Clamp01(Vector2.Dot(point - segmentStart, segment) / segmentLengthSquared);
            Vector2 closest = segmentStart + (segment * position);
            return (point - closest).sqrMagnitude;
        }

        private static bool TriangleIntersectsRect(Rect rect, Vector2 triangle0, Vector2 triangle1, Vector2 triangle2)
        {
            if (rect.Contains(triangle0) || rect.Contains(triangle1) || rect.Contains(triangle2))
            {
                return true;
            }

            Vector2 rectTopLeft = new Vector2(rect.xMin, rect.yMin);
            Vector2 rectTopRight = new Vector2(rect.xMax, rect.yMin);
            Vector2 rectBottomRight = new Vector2(rect.xMax, rect.yMax);
            Vector2 rectBottomLeft = new Vector2(rect.xMin, rect.yMax);
            if (PointInScreenTriangle(rectTopLeft, triangle0, triangle1, triangle2) ||
                PointInScreenTriangle(rectTopRight, triangle0, triangle1, triangle2) ||
                PointInScreenTriangle(rectBottomRight, triangle0, triangle1, triangle2) ||
                PointInScreenTriangle(rectBottomLeft, triangle0, triangle1, triangle2))
            {
                return true;
            }

            return SegmentsIntersect(triangle0, triangle1, rectTopLeft, rectTopRight) ||
                   SegmentsIntersect(triangle0, triangle1, rectTopRight, rectBottomRight) ||
                   SegmentsIntersect(triangle0, triangle1, rectBottomRight, rectBottomLeft) ||
                   SegmentsIntersect(triangle0, triangle1, rectBottomLeft, rectTopLeft) ||
                   SegmentsIntersect(triangle1, triangle2, rectTopLeft, rectTopRight) ||
                   SegmentsIntersect(triangle1, triangle2, rectTopRight, rectBottomRight) ||
                   SegmentsIntersect(triangle1, triangle2, rectBottomRight, rectBottomLeft) ||
                   SegmentsIntersect(triangle1, triangle2, rectBottomLeft, rectTopLeft) ||
                   SegmentsIntersect(triangle2, triangle0, rectTopLeft, rectTopRight) ||
                   SegmentsIntersect(triangle2, triangle0, rectTopRight, rectBottomRight) ||
                   SegmentsIntersect(triangle2, triangle0, rectBottomRight, rectBottomLeft) ||
                   SegmentsIntersect(triangle2, triangle0, rectBottomLeft, rectTopLeft);
        }

        private static bool SegmentsIntersect(Vector2 line0Start, Vector2 line0End, Vector2 line1Start, Vector2 line1End)
        {
            float direction0 = Cross(line0End - line0Start, line1Start - line0Start);
            float direction1 = Cross(line0End - line0Start, line1End - line0Start);
            float direction2 = Cross(line1End - line1Start, line0Start - line1Start);
            float direction3 = Cross(line1End - line1Start, line0End - line1Start);

            if (((direction0 > 0f && direction1 < 0f) || (direction0 < 0f && direction1 > 0f)) &&
                ((direction2 > 0f && direction3 < 0f) || (direction2 < 0f && direction3 > 0f)))
            {
                return true;
            }

            return Mathf.Approximately(direction0, 0f) && PointOnSegment(line1Start, line0Start, line0End) ||
                   Mathf.Approximately(direction1, 0f) && PointOnSegment(line1End, line0Start, line0End) ||
                   Mathf.Approximately(direction2, 0f) && PointOnSegment(line0Start, line1Start, line1End) ||
                   Mathf.Approximately(direction3, 0f) && PointOnSegment(line0End, line1Start, line1End);
        }

        private static float Cross(Vector2 left, Vector2 right)
        {
            return (left.x * right.y) - (left.y * right.x);
        }

        private static bool PointOnSegment(Vector2 point, Vector2 segmentStart, Vector2 segmentEnd)
        {
            return point.x >= Mathf.Min(segmentStart.x, segmentEnd.x) - 1e-5f &&
                   point.x <= Mathf.Max(segmentStart.x, segmentEnd.x) + 1e-5f &&
                   point.y >= Mathf.Min(segmentStart.y, segmentEnd.y) - 1e-5f &&
                   point.y <= Mathf.Max(segmentStart.y, segmentEnd.y) + 1e-5f;
        }

        private void ApplySelectionAtMouse(Vector2 mousePosition, bool add, bool mirrorX = false)
        {
            if (!TryPickSlotTriangleAtMouse(mousePosition, out var slotKey, mirrorX))
            {
                return;
            }

            SetSlotTriangleSelection(slotKey, add);
        }

        private bool TryPickSlotTriangleAtMouse(Vector2 mousePosition, out SlotTriangleKey slotKey, bool mirrorX = false)
        {
            slotKey = default;
            if (FaceObject == null || BakedMesh == null)
            {
                return false;
            }

            EnsureSlotTriangleCacheBuilt();

            var slots = thisDCA != null && thisDCA.umaData != null && thisDCA.umaData.umaRecipe != null ? thisDCA.umaData.umaRecipe.slotDataList : null;
            if (slots == null)
            {
                return false;
            }

            Ray worldRay = HandleUtility.GUIPointToWorldRay(mousePosition);
            Ray localRay = new Ray(FaceObject.transform.InverseTransformPoint(worldRay.origin), FaceObject.transform.InverseTransformVector(worldRay.direction));
            if (mirrorX)
            {
                localRay = new Ray(MirrorX(localRay.origin), MirrorX(localRay.direction));
            }
            EnsureBakedMeshCaches();
            Vector3[] bakedVertices = this.bakedVertices;
            if (bakedVertices == null)
            {
                return false;
            }

            float bestT = float.PositiveInfinity;
            SlotTriangleKey bestKey = default;

            for (int i = 0; i < slotTriangleCache.Count; i++)
            {
                var tri = slotTriangleCache[i];
                if (string.IsNullOrEmpty(tri.slotName))
                {
                    continue;
                }
                if (!IsSlotSelected(tri.slotName))
                {
                    continue;
                }
                if (!slotLookupByName.TryGetValue(tri.slotName, out var slot) || slot == null)
                {
                    continue;
                }
                if (slot.Suppressed)
                {
                    continue;
                }

                int v0b = slot.vertexOffset + tri.v0Slot;
                int v1b = slot.vertexOffset + tri.v1Slot;
                int v2b = slot.vertexOffset + tri.v2Slot;
                if (v0b < 0 || v1b < 0 || v2b < 0 || v0b >= bakedVertices.Length || v1b >= bakedVertices.Length || v2b >= bakedVertices.Length)
                {
                    continue;
                }

                Vector3 v0 = bakedVertices[v0b];
                Vector3 v1 = bakedVertices[v1b];
                Vector3 v2 = bakedVertices[v2b];

                if (RayIntersectsTriangle(localRay, v0, v1, v2, out float tHit))
                {
                    if (tHit >= 0f && tHit < bestT)
                    {
                        bestT = tHit;
                        bestKey = new SlotTriangleKey(tri.slotName, tri.slotSubmeshIndex, tri.slotTriangleIndex);
                    }
                }
            }

            if (float.IsFinite(bestT))
            {
                slotKey = bestKey;
                return true;
            }

            return false;
        }

        private static bool RayIntersectsTriangle(Ray ray, Vector3 v0, Vector3 v1, Vector3 v2, out float t)
        {
            t = 0f;

            // Moller-Trumbore
            Vector3 edge1 = v1 - v0;
            Vector3 edge2 = v2 - v0;
            Vector3 pvec = Vector3.Cross(ray.direction, edge2);
            float det = Vector3.Dot(edge1, pvec);
            if (det > -1e-8f && det < 1e-8f)
            {
                return false;
            }
            float invDet = 1f / det;
            Vector3 tvec = ray.origin - v0;
            float u = Vector3.Dot(tvec, pvec) * invDet;
            if (u < 0f || u > 1f)
            {
                return false;
            }
            Vector3 qvec = Vector3.Cross(tvec, edge1);
            float v = Vector3.Dot(ray.direction, qvec) * invDet;
            if (v < 0f || u + v > 1f)
            {
                return false;
            }
            t = Vector3.Dot(edge2, qvec) * invDet;
            return t >= 0f;
        }

        private bool SetSlotTriangleSelection(SlotTriangleKey slotKey, bool add)
        {
            if (string.IsNullOrEmpty(slotKey.slotName))
            {
                return false;
            }
            if (!IsSlotSelected(slotKey.slotName))
            {
                return false;
            }
            if (!slotLookupByName.TryGetValue(slotKey.slotName, out var slot) || slot == null || slot.Suppressed)
            {
                return false;
            }

            if (add)
            {
                if (!AddSelectedSlotTriangle(slotKey))
                {
                    return false;
                }

                // Only hidden faces changed; the overlay keeps its wireframe.
                selectionVersion++;
                return true;
            }

            if (!RemoveSelectedSlotTriangle(slotKey))
            {
                return false;
            }
            selectionVersion++;
            return true;
        }

        private void ApplyRectangleSelection(Rect selectionRect, bool add)
        {
            if (selectionRect.width <= 0f || selectionRect.height <= 0f || FaceObject == null || BakedMesh == null)
            {
                return;
            }

            EnsureSlotTriangleCacheBuilt();

            Matrix4x4 matrix = FaceObject.transform.localToWorldMatrix;
            Camera cam = openedSceneView != null ? openedSceneView.camera : (SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null);
            Vector3 camForward = cam != null ? cam.transform.forward : Vector3.forward;
            EnsureBakedMeshCaches();
            Vector3[] bakedVertices = this.bakedVertices;
            if (bakedVertices == null)
            {
                return;
            }

            for (int i = 0; i < slotTriangleCache.Count; i++)
            {
                var tri = slotTriangleCache[i];
                if (string.IsNullOrEmpty(tri.slotName))
                {
                    continue;
                }

                if (!IsSlotSelected(tri.slotName))
                {
                    continue;
                }

                if (!slotLookupByName.TryGetValue(tri.slotName, out var slot) || slot == null)
                {
                    continue;
                }

                if (slot.Suppressed)
                {
                    continue;
                }

                int v0b = slot.vertexOffset + tri.v0Slot;
                int v1b = slot.vertexOffset + tri.v1Slot;
                int v2b = slot.vertexOffset + tri.v2Slot;
                if (v0b < 0 || v1b < 0 || v2b < 0 || v0b >= bakedVertices.Length || v1b >= bakedVertices.Length || v2b >= bakedVertices.Length)
                {
                    continue;
                }

                Vector3 w0 = matrix.MultiplyPoint3x4(bakedVertices[v0b]);
                Vector3 w1 = matrix.MultiplyPoint3x4(bakedVertices[v1b]);
                Vector3 w2 = matrix.MultiplyPoint3x4(bakedVertices[v2b]);

                if (rubberBandCullBackfaces)
                {
                    Vector3 n = Vector3.Cross(w1 - w0, w2 - w0);
                    if (Vector3.Dot(n, camForward) >= 0f)
                    {
                        continue;
                    }
                }

                Vector2 p0 = HandleUtility.WorldToGUIPoint(w0);
                Vector2 p1 = HandleUtility.WorldToGUIPoint(w1);
                Vector2 p2 = HandleUtility.WorldToGUIPoint(w2);
                Vector2 center = (p0 + p1 + p2) / 3f;

                if (selectionRect.Contains(p0) || selectionRect.Contains(p1) || selectionRect.Contains(p2) || selectionRect.Contains(center))
                {
                    SetSlotTriangleSelection(new SlotTriangleKey(tri.slotName, tri.slotSubmeshIndex, tri.slotTriangleIndex), add);
                }
            }
        }

        private bool TryMapGlobalTriangleIndexToSubmesh(int globalTriangleIndex, out int submeshIndex, out int triangleIndexOnSubmesh)
        {
            submeshIndex = 0;
            triangleIndexOnSubmesh = 0;
            if (BakedMesh == null || globalTriangleIndex < 0)
            {
                return false;
            }

            int running = 0;
            for (int sm = 0; sm < BakedMesh.subMeshCount; sm++)
            {
                int triCount = BakedMesh.GetTriangles(sm).Length / 3;
                if (globalTriangleIndex >= running && globalTriangleIndex < running + triCount)
                {
                    submeshIndex = sm;
                    triangleIndexOnSubmesh = globalTriangleIndex - running;
                    return true;
                }
                running += triCount;
            }

            return false;
        }

        private void ToggleFaceSelection(int submeshIndex, int triangleIndex)
        {
            TriangleKey key = new TriangleKey(submeshIndex, triangleIndex);
            SetTriangleSelection(key, paintAddMode);
        }

        private bool SetTriangleSelection(TriangleKey key, bool add)
        {
            if (!triangleSlotOwnership.TryGetValue(key, out var owner))
            {
                return false;
            }

            string ownerSlotName = owner.slot != null ? owner.slot.slotName : null;
            if (!IsSlotSelected(ownerSlotName))
            {
                return false;
            }

            SlotTriangleKey slotKey = new SlotTriangleKey(ownerSlotName, owner.slotSubmeshIndex, owner.slotTriangleIndex);
            if (add)
            {
                if (!AddSelectedSlotTriangle(slotKey))
                {
                    return false;
                }

                // Only hidden faces changed; the overlay keeps its wireframe.
                selectionVersion++;
                return true;
            }

            if (!RemoveSelectedSlotTriangle(slotKey))
            {
                return false;
            }
            selectionVersion++;
            return true;
        }

        private void LoadSelections()
        {
            LoadSelectionsFromAssets(false);
        }

        private BitArray[] GetLODDraftFlags(MeshHideAsset mha, SlotData slot, bool recalculate)
        {
            lodSelectionDrafts.TryGetValue(0, out var baseDraft);
            bool baseChanged = baseDraft != null && HasSlotDraftChanges(baseDraft, slot.slotName);
            bool generate = recalculate || (selectedLOD > 0 && !mha.HasStoredLODMask(selectedLOD)
                && (baseChanged || mha.LODGenerationStrategy != lodGenerationStrategy));
            if (!generate) return mha.GetTriangleFlagsForLOD(selectedLOD, slot.asset);
            if (!baseChanged) return mha.CalculateLODMask(selectedLOD, lodGenerationStrategy, slot.asset);

            // Calculate against the base draft on a temporary copy; switching/recalculating never saves assets.
            var asset = slot.asset;
            if (asset == null) return null;
            var workingCopy = Instantiate(mha);
            try
            {
                workingCopy.SaveSelectionForLOD(BuildSelectionFlags(asset, 0, baseDraft.selection), 0);
                return workingCopy.CalculateLODMask(selectedLOD, lodGenerationStrategy, asset);
            }
            finally
            {
                DestroyImmediate(workingCopy);
            }
        }

        private void LoadSelectionsFromAssets(bool recalculate)
        {
            meshHideLoadWarnings.Clear();
            selectedSlotTriangles.Clear();
            if (selectedSlotTrianglesSerialized == null)
            {
                selectedSlotTrianglesSerialized = new List<SerializedSlotTriangleKey>();
            }
            else
            {
                selectedSlotTrianglesSerialized.Clear();
            }
            if (BakedMesh == null)
            {
                selectionVersion++;
                MarkOverlayMeshDirty();
                return;
            }

            var assetsToLoad = new List<MeshHideAsset>(1);
            if (CurrentHideAsset != null)
            {
                assetsToLoad.Add(CurrentHideAsset);
            }
            else if (CurrentHideCollection != null && CurrentHideCollection.Assets != null)
            {
                for (int i = 0; i < CurrentHideCollection.Assets.Count; i++)
                {
                    var a = CurrentHideCollection.Assets[i];
                    if (a != null)
                    {
                        assetsToLoad.Add(a);
                    }
                }
            }

            if (assetsToLoad.Count > 0 && thisDCA != null && thisDCA.umaData != null && thisDCA.umaData.umaRecipe != null && thisDCA.umaData.umaRecipe.slotDataList != null)
            {
                var slots = thisDCA.umaData.umaRecipe.slotDataList;
                for (int ai = 0; ai < assetsToLoad.Count; ai++)
                {
                    MeshHideAsset mha = assetsToLoad[ai];
                    if (mha == null)
                    {
                        continue;
                    }

                    string slotName = mha.AssetSlotName;
                    if (string.IsNullOrEmpty(slotName))
                    {
                        meshHideLoadWarnings[mha] = $"'{mha.name}' has no target slot. No faces were loaded.";
                        continue;
                    }

                    SlotData slot = mha.FindMatchingSlot(slots);

                    if (slot == null)
                    {
                        meshHideLoadWarnings[mha] = $"'{mha.name}' targets '{slotName}', which could not be matched to a slot on this avatar. No faces were loaded.";
                        continue;
                    }
                    if (!mha.IsCompatibleWithSlot(slot.asset, out var reason))
                    {
                        meshHideLoadWarnings[mha] = $"'{mha.name}' could not be loaded: {reason}. Use Recalculate From UV if the slot's topology has changed.";
                        continue;
                    }

                    if (!TryGetSlotSubmeshRange(slot, out int startSubmesh, out int submeshCount))
                    {
                        meshHideLoadWarnings[mha] = $"'{mha.name}' targets '{slot.slotName}', which is hidden or has no mesh in this preview.";
                        continue;
                    }

                    slotName = slot.slotName;
                    var lodFlags = GetLODDraftFlags(mha, slot, recalculate);
                    bool validLOD = lodFlags != null && lodFlags.Length == submeshCount;
                    for (int sm = 0; validLOD && sm < submeshCount; sm++)
                        validLOD = lodFlags[sm] != null && lodFlags[sm].Length == SlotToMesh.GetTriangles(slot.asset.meshData, sm, selectedLOD).Length / 3;
                    if (!validLOD)
                    {
                        meshHideLoadWarnings[mha] = $"'{mha.name}' has a mask that does not match LOD {selectedLOD}. Use Recalculate LOD to regenerate it from LOD 0.";
                        continue;
                    }
                    for (int localSm = 0; localSm < submeshCount; localSm++)
                    {
                        var flags = lodFlags != null && localSm < lodFlags.Length ? lodFlags[localSm] : null;
                        if (flags == null)
                        {
                            continue;
                        }
                        int triCount = flags.Count;
                        for (int t = 0; t < triCount; t++)
                        {
                            if (!flags[t])
                            {
                                continue;
                            }

                            AddSelectedSlotTriangle(new SlotTriangleKey(slotName, localSm, t));
                        }
                    }

                    // Ensure loaded slots are enabled for display/editing in this stage.
                    if (slotSelectionEntries != null)
                    {
                        for (int i = 0; i < slotSelectionEntries.Count; i++)
                        {
                            var e = slotSelectionEntries[i];
                            if (e != null && string.Equals(e.slotName, slotName, StringComparison.Ordinal))
                            {
                                e.isSelected = true;
                                break;
                            }
                        }
                    }
                }
            }

            // Ensure hash set matches serialized (AddSelected... already keeps them in sync; this is a safety net).
            RebuildSelectedSlotTrianglesFromSerialized();
            RebuildSelectedSlotNameCache();

            selectionVersion++;
            MarkOverlayMeshDirty();
        }

        private void SaveSelections(bool saveAs = false)
        {
            hasSaved = false;
            StoreCurrentLODDraft();
            var draftSlots = GetDraftSlotNames();
            if (!saveAs && (CurrentHideAsset != null || CurrentHideCollection != null))
            {
                var assets = CurrentHideAsset != null ? new List<MeshHideAsset> { CurrentHideAsset } : CurrentHideCollection.Assets;
                if (assets == null) return;
                var targetSlots = new HashSet<string>(StringComparer.Ordinal);
                foreach (var mha in assets)
                {
                    if (mha != null) targetSlots.Add(ResolveHideSlot(mha)?.slotName ?? mha.AssetSlotName);
                }
                foreach (var slotName in draftSlots)
                {
                    if (!targetSlots.Contains(slotName))
                    {
                        // Additional slots need new assets; keep the existing create/split workflow.
                        SaveSelections(true);
                        return;
                    }
                }
                foreach (var mha in assets)
                {
                    var slot = ResolveHideSlot(mha);
                    if (slot?.asset == null || slot.Suppressed || meshHideLoadWarnings.ContainsKey(mha)) continue;
                    WriteLODDraftsToAsset(mha, slot, false);
                    AssetDatabase.SaveAssetIfDirty(mha);
                    CommitSavedSlotDrafts(slot.slotName);
                    hasSaved = true;
                }
                if (hasSaved)
                {
                    CurrentHideCollection?.ClearCache();
                    savedLODGenerationStrategy = lodGenerationStrategy;
                    hasSaved = !HasUnsavedSelectionChanges();
                }
                return;
            }

            if (draftSlots.Count == 0)
            {
                EditorUtility.DisplayDialog("Mesh Hide Editor", "No selected triangles to save.", "OK");
                return;
            }

            string defaultFolder = GetLastMeshHideAssetFolder();
            string basePath = EditorUtility.SaveFilePanelInProject(
                "Save MeshHideAssets",
                "MeshHideAssets",
                "asset",
                "Choose a base name for the MeshHideAsset (single) or MeshHideAssetCollection (multiple)",
                defaultFolder);
            if (string.IsNullOrEmpty(basePath))
            {
                return;
            }

            string folderRelative = System.IO.Path.GetDirectoryName(basePath).Replace('\\', '/');
            if (string.IsNullOrEmpty(folderRelative))
            {
                folderRelative = "Assets";
            }
            SetLastMeshHideAssetFolder(folderRelative);

            string baseFileName = System.IO.Path.GetFileNameWithoutExtension(basePath);
            if (string.IsNullOrEmpty(baseFileName))
            {
                baseFileName = "MeshHideAssets";
            }

            bool createCollection = draftSlots.Count > 1;
            string collectionPath = folderRelative + "/" + baseFileName + ".asset";
            bool overwriteAll = false;
            if (createCollection)
            {
                UMA.MeshHideAssetCollection existingCollection = AssetDatabase.LoadAssetAtPath<UMA.MeshHideAssetCollection>(collectionPath);
                if (existingCollection != null)
                {
                    if (!EditorUtility.DisplayDialog("Mesh Hide Editor", $"Overwrite existing MeshHideAssetCollection?\n\n{collectionPath}\n\nThis will overwrite all generated MeshHideAssets in this save operation.", "Overwrite", "Cancel"))
                    {
                        return;
                    }

                    overwriteAll = true;
                }
            }

            UMA.MeshHideAssetCollection collection = null;
            if (createCollection)
            {
                collection = AssetDatabase.LoadAssetAtPath<UMA.MeshHideAssetCollection>(collectionPath);
                if (collection == null)
                {
                    collection = ScriptableObject.CreateInstance<UMA.MeshHideAssetCollection>();
                    AssetDatabase.CreateAsset(collection, collectionPath);
                }
            }
            else if (CurrentHideCollection != null)
            {
                // If the stage was opened on a collection but there is only one slot represented, still update the collection.
                collection = CurrentHideCollection;
            }

            var savedSlots = new List<string>();
            foreach (var slotName in draftSlots)
            {
                if (!slotLookupByName.TryGetValue(slotName, out var slot) || slot?.asset == null)
                {
                    continue;
                }

                string path;
                if (createCollection)
                {
                    string safeSlotName = slotName;
                    foreach (char c in System.IO.Path.GetInvalidFileNameChars())
                    {
                        safeSlotName = safeSlotName.Replace(c, '_');
                    }
                    path = folderRelative + "/" + baseFileName + "_" + safeSlotName + ".asset";
                }
                else
                {
                    path = folderRelative + "/" + baseFileName + ".asset";
                }

                MeshHideAsset existing = AssetDatabase.LoadAssetAtPath<MeshHideAsset>(path);
                if (!overwriteAll && existing != null)
                {
                    if (!EditorUtility.DisplayDialog("Mesh Hide Editor", $"Overwrite existing MeshHideAsset?\n\n{path}", "Overwrite", "Cancel"))
                    {
                        return;
                    }
                }

                MeshHideAsset mha = existing;
                if (mha == null)
                {
                    mha = ScriptableObject.CreateInstance<MeshHideAsset>();
                    AssetDatabase.CreateAsset(mha, path);
                }

                WriteLODDraftsToAsset(mha, slot, true);
                AssetDatabase.SaveAssetIfDirty(mha);
                savedSlots.Add(slotName);

                if (collection != null)
                {
                    collection.AddOrUpdate(mha);
                    EditorUtility.SetDirty(collection);
                }
                else
                {
                    CurrentHideAsset = mha;
                }
            }

            if (collection != null)
            {
                CurrentHideAsset = null;
                CurrentHideCollection = collection;
                AssetDatabase.SaveAssetIfDirty(collection);
            }

            AssetDatabase.Refresh();
            foreach (var slotName in savedSlots) CommitSavedSlotDrafts(slotName);
            savedLODGenerationStrategy = lodGenerationStrategy;
            hasSaved = savedSlots.Count > 0 && !HasUnsavedSelectionChanges();

            if (collection != null)
            {
                EditorUtility.DisplayDialog("Mesh Hide Editor", $"Saved MeshHideAssetCollection:\n\n{collectionPath}", "OK");
            }
        }

        private void WriteSelectionToAsset(MeshHideAsset mha, SlotData slot)
        {
            WriteLODSelectionToAsset(mha, slot, selectedLOD, selectedSlotTriangles);
        }

        private void WriteLODDraftsToAsset(MeshHideAsset mha, SlotData slot, bool includeUnchanged)
        {
            Undo.RecordObject(mha, "Save Mesh Hide LOD Drafts");
            mha.LODGenerationStrategy = lodGenerationStrategy;
            // Save LOD 0 first so masks for all other levels remain independent overrides.
            var levels = new List<int>(lodSelectionDrafts.Keys);
            levels.Sort();
            foreach (int lod in levels)
            {
                var draft = lodSelectionDrafts[lod];
                if (!includeUnchanged && !HasSlotDraftChanges(draft, slot.slotName)
                    && (lod != selectedLOD || slot.Suppressed)) continue;
                WriteLODSelectionToAsset(mha, slot, lod, draft.selection);
            }
            EditorUtility.SetDirty(mha);
        }

        private static BitArray[] BuildSelectionFlags(SlotDataAsset asset, int lod, IEnumerable<SlotTriangleKey> selection)
        {
            var flags = new BitArray[asset.meshData.subMeshCount];
            for (int sm = 0; sm < flags.Length; sm++)
            {
                flags[sm] = new BitArray(SlotToMesh.GetTriangles(asset.meshData, sm, lod).Length / 3);
            }
            foreach (var face in selection)
            {
                if (!string.Equals(face.slotName, asset.slotName, StringComparison.Ordinal)) continue;
                if (face.slotSubmeshIndex < 0 || face.slotSubmeshIndex >= flags.Length) continue;
                var submeshFlags = flags[face.slotSubmeshIndex];
                if (face.slotTriangleIndex >= 0 && face.slotTriangleIndex < submeshFlags.Length)
                {
                    submeshFlags[face.slotTriangleIndex] = true;
                }
            }
            return flags;
        }

        private void WriteLODSelectionToAsset(MeshHideAsset mha, SlotData slot, int lod, IEnumerable<SlotTriangleKey> selection)
        {
            Undo.RecordObject(mha, $"Save Mesh Hide LOD {lod}");
            mha.LODGenerationStrategy = lodGenerationStrategy;
            mha.asset = slot.asset;
            int submeshCount = slot.asset.meshData.subMeshCount;
            EnsureTriangleFlagsAllocated(mha, slot, submeshCount);
            mha.SaveSelectionForLOD(BuildSelectionFlags(slot.asset, lod, selection), lod);
            if (lod == 0) mha.UpdateEditorHashAndUVMaskFromFlags(slot.asset);
            EditorUtility.SetDirty(mha);
        }

        private static void EnsureTriangleFlagsAllocated(MeshHideAsset mha, SlotData slot, int submeshCount)
        {
            if (mha == null)
            {
                return;
            }

            int[] triCounts = new int[submeshCount];
            var asset = slot != null ? slot.asset : null;
            if (asset != null && !UMAMeshData.IsNullOrEmptyMeshData(asset.meshData))
            {
                for (int sm = 0; sm < submeshCount; sm++)
                {
                    int triLen = 0;
                    if (sm < asset.meshData.subMeshCount)
                    {
                        int[] tris = SlotToMesh.GetTriangles(asset.meshData, sm);
                        triLen = tris != null ? tris.Length : 0;
                    }
                    triCounts[sm] = triLen / 3;
                }
            }

            bool needsAlloc = mha.triangleFlags == null || mha.triangleFlags.Length != submeshCount;
            if (!needsAlloc)
            {
                for (int sm = 0; sm < submeshCount; sm++)
                {
                    int expected = triCounts[sm];
                    if (expected <= 0) continue;
                    if (mha.triangleFlags[sm] == null || mha.triangleFlags[sm].Count != expected)
                    {
                        needsAlloc = true;
                        break;
                    }
                }
            }

            if (!needsAlloc)
            {
                return;
            }

            var flags = new BitArray[submeshCount];
            for (int sm = 0; sm < submeshCount; sm++)
            {
                int count = Mathf.Max(0, triCounts[sm]);
                flags[sm] = new BitArray(count);
            }

            mha.SaveSelectionForLOD(flags, 0);
        }

        public void RebuildMesh(bool recipeChanged, bool buildCollisionMesh = true)
        {
            if (thisDCA == null || thisDCA.umaData == null)
            {
                return;
            }

            UMAGeneratorBuiltin gb = thisDCA.umaData.umaGenerator as UMAGeneratorBuiltin;
            thisDCA.umaData.currentLODLevel = closing ? originalLOD : selectedLOD;
            // The stage shows the LOD picked in it; UMASimpleLOD must not move the character off it.
            thisDCA.umaData.lodLevelHeld = !closing;
            if (gb != null)
            {
                gb.Clear();
                if (recipeChanged)
                {
                    var suppressed = SaveSuppressedSlots();
                    thisDCA.BuildCharacter(true, true);
                    RestoreSuppressedSlots(suppressed);
                }

                // Slots can be regenerated during generator runs; always dirty mesh/materials.
                thisDCA.umaData.Dirty(false, true, true);
                gb.GenerateSingleUMA(thisDCA.umaData, true, closing || !RestPose);
            }
            else
            {
                // Fallback: still attempt a rebuild if a different generator is in use.
                thisDCA.umaData.Dirty(false, true, true);
                thisDCA.BuildCharacter(true, true);
            }

            SkinnedMeshRenderer smr = thisDCA.gameObject.GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr == null)
            {
                return;
            }

            if (BakedMesh != null)
            {
                DestroyImmediate(BakedMesh);
            }

            BakedMesh = new Mesh();
            BakedMesh.name = "BakedMesh";
            smr.BakeMesh(BakedMesh, true);
            RefreshBakedMeshCaches();

            if (FaceObject != null)
            {
                var mf = FaceObject.GetComponent<MeshFilter>();
                if (mf != null)
                {
                    mf.sharedMesh = BakedMesh;
                }

                meshCollider = FaceObject.GetComponent<MeshCollider>();
                if (meshCollider != null)
                {
                    meshCollider.sharedMesh = null;
                    meshCollider.sharedMesh = BakedMesh;
                }
            }

            MarkOverlayMeshDirty();

            // Slot suppression can change mesh topology/submesh mapping. Ensure the ownership map and selections
            // are rebuilt against the current baked mesh so overlay lines don't reference stale triangles.
            RebuildTriangleSlotOwnership();
            PruneSelectionsForCurrentOwnership();
            selectionVersion++;
            MarkOverlayMeshDirty();

            RefreshVisibleSlotLists();
        }

        private List<string> SaveSuppressedSlots()
        {
            List<string> suppressed = new List<string>();
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return suppressed;
            }

            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot != null && slot.Suppressed)
                {
                    suppressed.Add(slot.slotName);
                }
            }
            return suppressed;
        }

        private void RestoreSuppressedSlots(List<string> suppressed)
        {
            if (suppressed == null || suppressed.Count == 0)
            {
                return;
            }
            if (thisDCA == null || thisDCA.umaData == null || thisDCA.umaData.umaRecipe == null || thisDCA.umaData.umaRecipe.slotDataList == null)
            {
                return;
            }

            var slots = thisDCA.umaData.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot != null && suppressed.Contains(slot.slotName))
                {
                    slot.Suppressed = true;
                }
            }
        }
    }
}
