#define UMA_INTERNALLOD_DIAGNOSTICS

using UnityEngine;
using UMA.CharacterSystem;
using UMA.PoseTools;
using System;
using System.Collections.Generic;
using System.Collections; // added for BitArray
namespace UMA.Examples
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class UMASimpleLOD : MonoBehaviour
    {
#if UNITY_EDITOR && UMA_INTERNALLOD_DIAGNOSTICS
        private static int _lastLoggedFrame = -1;
#endif
        [Tooltip("The distance to step to another LOD")]
        [Range(0.01f, 100f)]
        public float lodDistance = 5.0f;

        [Tooltip("The LOD distance is cumulatively multiplied by this each level ie - 5 distance and multiplier 2 would give 5/10/20/40/80")]
        [Range(1.5f, 4.0f)]
        public float distanceMultiplier = 2.0f;

        [Tooltip("Look for LOD slots in the library.")]
        public bool swapSlots;

        [Tooltip("This value is subtracted from the slot LOD counter.")] 
        public int lodOffset;

        [Tooltip("This is the max LOD to search for if the current LOD can't be found.")]
        public int maxLOD = 5;

        [Tooltip("The maximum scale reduction (8 means the texture can be reduced in half 8 times)")]
        public int maxReduction = 8;

        [Tooltip("Allow the system to drop slots based on the SlotDataAsset MaxLOD")]
        public bool useSlotDropping;

        [Tooltip("Allow the system to drop slots based on the SlotDataAsset MaxLOD")]
        public bool useTextureResize;

        [Tooltip("Disable the automated processing of LOD changes. This is useful if you want to control when the LOD changes happen, such as in a custom update loop or event system.")]
        public bool disableAutomatedProcessing;

        [Header("Runtime LOD Tuning")]
        [Tooltip("LOD zone at which embedded bone animators are disabled. For example, 2 enables them at LOD 0 and 1, then disables them at LOD 2 and above. -1 leaves their state unmanaged.")]
        [Min(-1)]
        public int disableBoneAnimatorsAtLOD = -1;

        [Tooltip("LOD zone at which the legacy UMA Expression Player is disabled. -1 leaves its state unmanaged.")]
        [Min(-1)]
        public int disableUMAExpressionPlayerAtLOD = -1;

        [Tooltip("LOD zone at which the Dynamic Expression Player is disabled. -1 leaves its state unmanaged.")]
        [Min(-1)]
        public int disableDynamicExpressionPlayerAtLOD = -1;

        [Tooltip("LOD zone at which the UMA Hair Control components on this character (or below it) are disabled. The hair stops swaying, and the hair shader's volume shading goes back to the renderer bounds. -1 leaves them unmanaged.")]
        [Min(-1)]
        public int disableHairControlAtLOD = -1;

        [Tooltip("LOD zone at which UMA's per-frame property blocks come off this character's renderers, which gives them back to the SRP Batcher: Expression Wrinkles pause (the face shows no wrinkles, its material stays, nothing is rebuilt) and Hair Control is disabled, as with Disable Hair Control at LOD. Property blocks written by anything else are left alone. -1 leaves them unmanaged.")]
        [Min(-1)]
        public int clearPropertyBlocksAtLOD = -1;

        [Tooltip("LOD zone at which materials with a second pass (hair, for example) draw their first pass only. The second pass's submesh is emptied, so it costs no draw; coming closer puts it back. -1 leaves it unmanaged.")]
        [Min(-1)]
        public int dropSecondPassAtLOD = -1;

        [Tooltip("LOD zone at which this character's renderers stop casting shadows. Coming closer puts back the mode each renderer had. Renderers set to Shadows Only are left alone. -1 leaves shadow casting unmanaged.")]
        [Min(-1)]
        public int disableShadowsAtLOD = -1;

        [Tooltip("Components that implement ILODTuning. Each receives OnLODChanged when the distance-zone level changes, whether or not a matching slot or internal mesh LOD exists.")]
        public MonoBehaviour[] lodTunings = Array.Empty<MonoBehaviour>();

        [Header("Buffer / Hysteresis")]
        [Tooltip("If true, BufferPercent is used (as a fraction of the LOD threshold). If false, BufferZone is used in world units.")]
        public bool UsePercentageBuffer = true;

        [Tooltip("Percentage buffer (0..1) used around LOD thresholds to avoid thrashing. Only used when 'Use Percentage Buffer' is true.")]
        [Range(0f, 0.5f)]
        public float BufferPercent = 0.1f;

        [Tooltip("Absolute distance buffer in world units to avoid thrashing near thresholds. Used when 'Use Percentage Buffer' is false.")]
        public float BufferZone = 0.5f;

        public int CurrentLOD { get { return _currentLOD - lodOffset; } }

#if UNITY_EDITOR
        [Header("Editor")]
        [Tooltip("Editor-only override for Current LOD. When enabled, the inspector can force a specific LOD level at edit time.")]
        public bool editorOverrideLOD;

        [Tooltip("Editor-only forced LOD level (0..maxLOD-1) used when 'Editor Override LOD' is enabled.")]
        public int editorForcedLOD;
#endif

        private int _currentLOD = -1;
        private float lastDist = 0.0f;
        private float NextTime = 0.0f;

        [Tooltip("How much time must pass before this is checked again. Default = 0.5 seconds")]
        public float MinCheck = 0.5f;

        [Tooltip("Random Variance in time (added to MinCheck) so that everything doesn't trigger at the same time. Default = 0.25 seconds")]
        public float CheckRange = 0.25f;

        [Tooltip("When useInternalMeshLOD is true, then slots that have been built with LOD will swap LOD levels based on the zone. This is much faster than the previous version that required a mesh rebuild.")]
        public bool useInternalMeshLOD = true;

        /// <summary>
        /// Records what LOD was actually set per slot during UpdateInternalLOD calls.
        /// Read by the editor inspector to show ground-truth LOD status.
        /// </summary>
        [System.Serializable]
        public struct SlotLodEntry
        {
            public string slotName;
            public int globalDesiredLOD;
            public int slotLodCount;
            public int actualChosenLod;
            public bool wasSuppressed;
            public bool wasDroppedByMaxLod;
            public bool hadAnyLOD;
            public int count;       // number of times this slot has been updated
            public double totalMS;  // accumulated milliseconds across updates
        }

        /// <summary>
        /// Per-slot LOD status accumulated across UpdateInternalLOD calls.
        /// Keyed by slot name. Entries are updated in-place; never cleared.
        /// </summary>
        [System.NonSerialized]
        public Dictionary<string, SlotLodEntry> SlotLodStatuses = new Dictionary<string, SlotLodEntry>();

        /// <summary>
        /// Total milliseconds spent in UpdateInternalLOD across all calls.
        /// </summary>
        public double TotalLodUpdateMS { get; private set; }

        private DynamicCharacterAvatar _avatar;
        private UMAData _umaData;

        private bool initialized = false;
        private bool _initialFallbackApplied = false;
        private int _lastTuningLOD = -1;
        private bool _refreshManagedComponents;

        public void SetSwapSlots(bool swapSlots, int lodOffset)
        {
            Debug.Log("SetSwapSlots called with swapSlots=" + swapSlots + " lodOffset=" + lodOffset);
            this.lodOffset = lodOffset;
            this.swapSlots = swapSlots;
            bool changedSlots = ProcessRecipe(_currentLOD);
            if (changedSlots)
            {
                if (_avatar != null)
                {
                    _avatar.ForceUpdate(false, false, false);
                    return;
                }

                _umaData.Dirty(true, true, true);
            }
        }

        public void Awake()
        {
            _currentLOD = -1;
            _lastTuningLOD = -1;
            _refreshManagedComponents = false;
        }

        public void Reset()
        {
            _currentLOD = -1;
            _lastTuningLOD = -1;
            _refreshManagedComponents = false;
            NextTime = Time.time;
        }

        public void OnEnable()
        {
            // Fast Enter Play Mode can reuse this component and its UnityEvent
            // instances. Remove any prior runtime subscriptions before the
            // per-session references and LOD state are initialized again.
            if (_avatar != null)
            {
                _avatar.CharacterBegun.RemoveListener(CharacterBegun);
                _avatar.CharacterUpdated.RemoveListener(CharacterUpdated);
            }
            if (_umaData != null)
            {
                _umaData.CharacterCreated.RemoveListener(CharacterCreated);
                _umaData.CharacterUpdated.RemoveListener(CharacterUpdated);
            }

            Reset();
            initialized = false;
            _initialFallbackApplied = false;
            _avatar = GetComponent<DynamicCharacterAvatar>();
            _umaData = GetComponent<UMAData>();
            if (_avatar != null)
            {
                _avatar.CharacterBegun.RemoveListener(CharacterBegun);
                _avatar.CharacterUpdated.RemoveListener(CharacterUpdated);
                _avatar.CharacterBegun.AddListener(CharacterBegun);
                _avatar.CharacterUpdated.AddListener(CharacterUpdated);
            }
            else
            {
                if (_umaData != null)
                {
                    _umaData.CharacterCreated.RemoveListener(CharacterCreated);
                    _umaData.CharacterUpdated.RemoveListener(CharacterUpdated);
                    _umaData.CharacterCreated.AddListener(CharacterCreated);
                    _umaData.CharacterUpdated.AddListener(CharacterUpdated);
                }
            }

            _refreshManagedComponents = _lastTuningLOD >= 0;
        }

        public void OnDisable()
        {
            if (_avatar != null)
            {
                _avatar.CharacterBegun.RemoveListener(CharacterBegun);
                _avatar.CharacterUpdated.RemoveListener(CharacterUpdated);
            }

            if (_umaData != null)
            {
                _umaData.CharacterCreated.RemoveListener(CharacterCreated);
                _umaData.CharacterUpdated.RemoveListener(CharacterUpdated);
            }
        }

        private bool TryLateInitialize()
        {
            if (initialized)
            {
                return true;
            }

            if (_avatar == null)
            {
                _avatar = GetComponent<DynamicCharacterAvatar>();
            }

            if (_umaData == null)
            {
                _umaData = GetComponent<UMAData>();
            }

            if (_umaData != null && _umaData.umaRecipe != null)
            {
                initialized = true;
                if (_currentLOD < 0)
                {
                    DoLODCheck(_umaData);
                }
                return true;
            }

            return false;
        }

        public void CharacterCreated(UMAData umaData)
        {
            _umaData = umaData;
            initialized = true;
            DoLODCheck(umaData);
        }

        public void CharacterBegun(UMAData umaData)
        {
            _umaData = umaData;
            initialized = true;
            DoLODCheck(umaData);
        }

        private void CharacterUpdated(UMAData umaData)
        {
            _umaData = umaData;
            _refreshManagedComponents = _lastTuningLOD >= 0;
        }

        private void DoLODCheck(UMAData umaData)
        {
            //Debug.Log("Performing LOD check for " + gameObject.name);
            if (PerformLodCheck())
            {
                _initialFallbackApplied = false;
                return;
            }

            // If a check fails due to transient readiness issues (camera/renderer/update pending),
            // avoid repeatedly forcing LOD0 and slot swaps. Apply a single startup fallback only.
            if (_currentLOD < 0 && !_initialFallbackApplied)
            {
                _currentLOD = 0;
                _initialFallbackApplied = true;
                ApplyLODZoneChange(0);
                if (umaData != null)
                {
                    umaData.atlasResolutionScale = 1.0f;
                    ProcessRecipe(_currentLOD);
                }
            }
        }

        /// <summary>
        /// Manually check the LOD level without hysteresis gating. Call from CharacterBegun or when UMAData is ready.
        /// </summary>
        public void DoManualLODCheck(int lodLevel)
        {
            Debug.Log("Manually processing LOD level " + lodLevel + " for " + gameObject.name);
            if (_umaData == null)
            {
                _umaData = gameObject.GetComponent<UMAData>();
            }
            if (_umaData == null)
            {
                Debug.Log("UMAData not found!");
                return;
            }
            int highestLOD = Mathf.Max(0, maxLOD - 1);
            lodLevel = Mathf.Clamp(lodLevel, 0, highestLOD);
            _currentLOD = lodLevel + lodOffset;
            ApplyLODZoneChange(lodLevel);
            ProcessRecipe(_currentLOD);
        }

#if UNITY_EDITOR
        public int GetEditorDesiredLODLevel()
        {
            if (!editorOverrideLOD)
            {
                return -1;
            }

            int max = maxLOD;
            if (max < 1)
            {
                max = 1;
            }
            return Mathf.Clamp(editorForcedLOD, 0, max - 1);
        }
#endif

        public void Update()
        {
            if (!initialized && !TryLateInitialize())
            {
                return;
            }

            if (disableAutomatedProcessing)
            {
                return;
            }

            if (Time.time > NextTime)
            {
                DoLODCheck(_umaData);
                NextTime = Time.time + MinCheck;
                if (CheckRange > 0.0f)
                {
                    NextTime += UnityEngine.Random.Range(0.0f, CheckRange);
                }
            }
        }

        public void LateUpdate()
        {
            if (!_refreshManagedComponents || _lastTuningLOD < 0)
            {
                return;
            }

            _refreshManagedComponents = false;
            ApplyManagedRuntimeFeatures(_lastTuningLOD);
        }

        public bool PerformLodCheck()
        {
            //Debug.Log("PerformLodCheck called for " + gameObject.name);
            if (_umaData == null)
            {
                _umaData = gameObject.GetComponent<UMAData>();
            }

            if (_umaData == null)
            {
                return false;
            }

            if (_umaData.umaRecipe == null)
            {
                return false;
            }

            // CharacterBegun can run after recipe replacement but before the new
            // combined mesh/slot offsets have been published. Never edit that old mesh.
            if (_umaData.dirty) return false;

            if (lodDistance <= 0f)
            {
                return false;
            }

            if (Camera.main == null)
            {
                return false;
            }
            if (_umaData.GetRenderer(0) == null)
            {
                                return false;
            }

            if (_avatar == null)
            {
                _avatar = gameObject.GetComponent<DynamicCharacterAvatar>();
            }
            if (_avatar != null && _avatar.UpdatePending())
            {
                return false;
            }

            Transform _cameraTransform = Camera.main.transform;

            if (_cameraTransform == null)
            {
                Debug.Log("Camera transform is null in UMASimpleLOD");
                return false;
            }

            float cameraDistance = (transform.position - _cameraTransform.position).magnitude;

            // Compute naive level from distance, then apply hysteresis to avoid thrashing.
            int naiveLevel = LevelFromDistance(cameraDistance);
            int effectiveLevel = ApplyBufferHysteresis(_currentLOD, naiveLevel, cameraDistance);

            // Compute atlas scale from the effective level
            float atlasResolutionScale = 1f;
            for (int i = 0; i < effectiveLevel; i++)
            {
                atlasResolutionScale *= 0.5f;
            }
            float maxReductionf = (maxReduction <= 0) ? 1f : (1.0f / maxReduction);
            if (atlasResolutionScale < maxReductionf)
            {
                atlasResolutionScale = maxReductionf;
            }

            bool updatedTextures = false;
            bool updatedSlots = false;

            if (useTextureResize && (_umaData.atlasResolutionScale != atlasResolutionScale))
            {
                updatedTextures = true;
                _umaData.atlasResolutionScale = atlasResolutionScale;
            }

            if (useSlotDropping || swapSlots)
            {
                updatedSlots = ProcessRecipe(effectiveLevel);
                if (useInternalMeshLOD && updatedSlots)
                {
                    Debug.LogWarning("Warning! UMASimpleLOD: useInternalMeshLOD is true, but slots were swapped. This may cause internal LOD to be out of sync with the actual slot data.");
                }
            }

            if (_currentLOD != effectiveLevel)
            {
                lastDist = cameraDistance;
                _currentLOD = effectiveLevel;
                ApplyLODZoneChange(effectiveLevel);

                // Only update internal mesh LOD when the LOD level actually changes
                if (useInternalMeshLOD)
                {
                    UpdateInternalLOD();
                }
            }

            if (updatedTextures || updatedSlots)
            {
                Debug.Log($"[UMASimpleLOD] LOD {effectiveLevel} applied for {gameObject.name}: " +
                    $"atlasScale={_umaData.atlasResolutionScale}, updatedTextures={updatedTextures}, updatedSlots={updatedSlots}");
                if (_avatar != null)
                {
                    Debug.Log($"[UMASimpleLOD] Forcing _avatar update for {gameObject.name} due to LOD change. updatedTextures={updatedTextures}, updatedSlots={updatedSlots}");
                    _avatar.ForceUpdate(updatedSlots, updatedTextures, updatedSlots);
                    return true;
                }
                else
                {
                    Debug.Log($"[UMASimpleLOD] Forcing UMAData update for {gameObject.name} due to LOD change. updatedTextures={updatedTextures}, updatedSlots={updatedSlots}");
                    _umaData.Dirty(updatedSlots, updatedTextures, updatedSlots);
                }
            }

            return true;
        }

        private void ApplyLODZoneChange(int lodLevel)
        {
            if (_lastTuningLOD == lodLevel)
            {
                return;
            }

            _lastTuningLOD = lodLevel;
            ApplyManagedRuntimeFeatures(lodLevel);
            NotifyLODTunings(lodLevel);
        }

        private void ApplyManagedRuntimeFeatures(int lodLevel)
        {
            if (disableBoneAnimatorsAtLOD >= 0 && _umaData != null)
            {
                _umaData.SetBoneAnimatorsEnabled(
                    lodLevel < disableBoneAnimatorsAtLOD);
            }

            if (disableUMAExpressionPlayerAtLOD >= 0)
            {
                bool enabled =
                    lodLevel < disableUMAExpressionPlayerAtLOD;
                UMAExpressionPlayer[] players =
                    GetComponents<UMAExpressionPlayer>();
                for (int i = 0; i < players.Length; i++)
                {
                    players[i].enabled = enabled;
                }
            }

            if (disableDynamicExpressionPlayerAtLOD >= 0)
            {
                bool enabled =
                    lodLevel < disableDynamicExpressionPlayerAtLOD;
                DynamicExpressionPlayer[] players =
                    GetComponents<DynamicExpressionPlayer>();
                for (int i = 0; i < players.Length; i++)
                {
                    players[i].enabled = enabled;
                }
            }

            // Clear Property Blocks covers Hair Control too; the lower of the two levels wins.
            int hairLevel = LowestManagedLevel(disableHairControlAtLOD, clearPropertyBlocksAtLOD);
            if (hairLevel >= 0)
            {
                // A Hair Control can sit on the character or on any object above its hair renderers. Disabling it
                // takes its property blocks off the hair, which gives those renderers back to the SRP Batcher;
                // enabling it again starts the sway at rest.
                bool enabled = lodLevel < hairLevel;
                UMAHairControl[] controls =
                    GetComponentsInChildren<UMAHairControl>(true);
                for (int i = 0; i < controls.Length; i++)
                {
                    controls[i].enabled = enabled;
                }
            }

            if (clearPropertyBlocksAtLOD >= 0)
            {
                // Paused, not disabled: disabling Expression Wrinkles takes its overlay off the recipe, and enabling
                // it again rebuilds the character.
                bool paused = lodLevel >= clearPropertyBlocksAtLOD;
                UMAExpressionWrinkles[] wrinkles = GetComponents<UMAExpressionWrinkles>();
                for (int i = 0; i < wrinkles.Length; i++)
                {
                    wrinkles[i].PausedByLOD = paused;
                }
            }

            if (dropSecondPassAtLOD >= 0)
            {
                SetSecondPassDrawn(lodLevel < dropSecondPassAtLOD);
            }

            if (disableShadowsAtLOD >= 0)
            {
                SetShadowsCast(lodLevel < disableShadowsAtLOD);
            }
        }

        // The character's UMAData: the one the build events gave, else the one on this object (a zone can be
        // applied before the first build event, and Edit mode never runs OnEnable for this component).
        private UMAData CharacterData()
        {
            if (_umaData == null)
            {
                _umaData = GetComponent<UMAData>();
            }
            return _umaData;
        }

        private static int LowestManagedLevel(int a, int b)
        {
            if (a < 0) return b;
            if (b < 0) return a;
            return Mathf.Min(a, b);
        }

        // True when the zone this component last applied drops the second passes.
        private bool SecondPassDropped => dropSecondPassAtLOD >= 0 && _lastTuningLOD >= dropSecondPassAtLOD;

        // The mode each renderer had before this component switched its shadows off. A build puts the renderer
        // asset's mode back, and the refresh after it switches them off again and records that mode.
        private readonly Dictionary<SkinnedMeshRenderer, UnityEngine.Rendering.ShadowCastingMode> _shadowModes =
            new Dictionary<SkinnedMeshRenderer, UnityEngine.Rendering.ShadowCastingMode>();

        private void SetShadowsCast(bool cast)
        {
            UMAData data = CharacterData();
            SkinnedMeshRenderer[] renderers = data != null ? data.GetRenderers() : null;
            if (!cast)
            {
                if (renderers == null) return;
                for (int i = 0; i < renderers.Length; i++)
                {
                    SkinnedMeshRenderer renderer = renderers[i];
                    if (renderer == null) continue;
                    var mode = renderer.shadowCastingMode;
                    // Off already, or Shadows Only: Off would show a renderer that only casts shadows.
                    if (mode == UnityEngine.Rendering.ShadowCastingMode.Off ||
                        mode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                        continue;
                    _shadowModes[renderer] = mode;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                return;
            }

            foreach (var pair in _shadowModes)
            {
                // A renderer someone else has changed since is left as it is.
                if (pair.Key != null && pair.Key.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off)
                    pair.Key.shadowCastingMode = pair.Value;
            }
            _shadowModes.Clear();
        }

        /// <summary>
        /// Empties or refills the submeshes of the generated second-pass materials. A second pass always draws
        /// the triangles of its first pass (see CopySecondPassSubmeshIndices), so putting it back copies the first
        /// pass's range. Only submesh ranges change; the index buffer is left as it is.
        /// </summary>
        private void SetSecondPassDrawn(bool drawn)
        {
            UMAData data = CharacterData();
            SkinnedMeshRenderer[] renderers = data != null ? data.GetRenderers() : null;
            if (renderers == null) return;
            var pairs = new List<Vector2Int>();
            for (int r = 0; r < renderers.Length; r++)
            {
                SkinnedMeshRenderer renderer = renderers[r];
                if (renderer == null || renderer.sharedMesh == null) continue;
                GetSecondPassSubmeshes(r, pairs);
                Mesh mesh = null;
                for (int p = 0; p < pairs.Count; p++)
                {
                    int first = pairs[p].x, second = pairs[p].y;
                    Mesh current = mesh != null ? mesh : renderer.sharedMesh;
                    if (second >= current.subMeshCount) continue;
                    var secondDescriptor = current.GetSubMesh(second);
                    UnityEngine.Rendering.SubMeshDescriptor wanted;
                    if (drawn)
                    {
                        var firstDescriptor = current.GetSubMesh(first);
                        if (secondDescriptor.indexCount != 0 || firstDescriptor.indexCount == 0) continue;
                        wanted = firstDescriptor;
                    }
                    else
                    {
                        if (secondDescriptor.indexCount == 0) continue;
                        wanted = new UnityEngine.Rendering.SubMeshDescriptor(secondDescriptor.indexStart, 0, secondDescriptor.topology);
                    }
                    if (mesh == null) mesh = UMAResourceLeaseOwner.MakeMeshUnique(renderer);
                    if (mesh == null) break;
                    mesh.SetSubMesh(second, wanted,
                        UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds |
                        UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices);
                }
            }
        }

        private void NotifyLODTunings(int lodLevel)
        {
            if (lodTunings == null)
            {
                return;
            }

            for (int i = 0; i < lodTunings.Length; i++)
            {
                MonoBehaviour behaviour = lodTunings[i];
                if (behaviour == null)
                {
                    continue;
                }

                ILODTuning tuning = behaviour as ILODTuning;
                if (tuning == null)
                {
                    Debug.LogWarning(
                        $"[UMASimpleLOD] '{behaviour.GetType().Name}' on " +
                        $"'{behaviour.gameObject.name}' does not implement " +
                        "ILODTuning.",
                        behaviour);
                    continue;
                }

                try
                {
                    tuning.OnLODChanged(lodLevel);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, behaviour);
                }
            }
        }

        /// <summary>
        /// Called by the generator when a build has finished. A rebuild can leave the renderer meshes on
        /// another level than this component's (the managed and bone baking combiners always build LOD 0),
        /// so the level is put back by rewriting the index buffers. Nothing is marked dirty and no build
        /// is requested, and it does nothing when the meshes already hold the wanted level, so finishing
        /// a build can never start another one.
        /// </summary>
        public static void ReapplyAfterBuild(UMAData umaData)
        {
            if (umaData == null || umaData.lodLevelHeld || umaData.builtMeshLOD < 0 || umaData.umaRecipe == null)
            {
                return;
            }
            if (!umaData.TryGetComponent<UMASimpleLOD>(out var lod) || !lod.enabled || !lod.useInternalMeshLOD)
            {
                return;
            }

            int level = lod.WantedInternalLOD();
            if (level < 0 || level == umaData.builtMeshLOD)
            {
                return;
            }

            lod._umaData = umaData;
            lod._currentLOD = level + lod.lodOffset;
            lod.ApplyInternalLOD(true);
        }

        /// <summary>
        /// Called by a mesh combiner before it builds. Sets the internal LOD the build must use when this
        /// component can say what it is, so a level left on UMAData by something that no longer applies
        /// is not built: with Use Internal Mesh LOD off the level is always 0, and outside Play mode it is
        /// the editor override, or 0 with the override off. In Play mode with internal LOD on the level
        /// UMAData holds is this component's own, and it is left alone.
        /// </summary>
        public static void PrepareBuildLOD(UMAData umaData)
        {
            if (umaData == null || umaData.lodLevelHeld || !umaData.TryGetComponent<UMASimpleLOD>(out var lod) || !lod.enabled)
            {
                return;
            }

            if (!lod.useInternalMeshLOD)
            {
                umaData.currentLODLevel = 0;
                return;
            }
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                umaData.currentLODLevel = lod.WantedInternalLOD();
            }
#endif
        }

        // The level this component last chose; -1 when it has not chosen one. Outside Play mode nothing
        // measures the camera distance, so it is the editor override, or LOD 0 with the override off.
        // (A level left on UMAData by an earlier preview would otherwise keep a combiner that builds
        // the current LOD on that level.)
        private int WantedInternalLOD()
        {
            int highest = Mathf.Max(0, maxLOD - 1);
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                return editorOverrideLOD ? Mathf.Clamp(editorForcedLOD, 0, highest) : 0;
            }
#endif
            return _currentLOD < 0 ? -1 : Mathf.Clamp(_currentLOD - lodOffset, 0, highest);
        }

        public void UpdateInternalLOD()
        {
            ApplyInternalLOD(false);
        }

        private void ApplyInternalLOD(bool afterBuild)
        {
           // Debug.Log("Updating Internal LOD");
            var sw = System.Diagnostics.Stopwatch.StartNew();

            if (_umaData == null || _umaData.umaRecipe == null || _umaData.GetRenderers() == null)
            {
                return;
            }
            if (_umaData.dirty) return;

            // Determine the new LOD level (account for lodOffset like slot LOD switching)
            int desiredLOD = _currentLOD - lodOffset;
            if (desiredLOD < 0) desiredLOD = 0;
            if (desiredLOD >= maxLOD) desiredLOD = maxLOD - 1;

            // Early out if nothing to do
            // NOTE: We cannot early-out solely based on UMAData.currentLODLevel, because the renderer meshes
            // may have been modified by other edit-time operations and need indices rebuilt even when the
            // desired level matches UMAData.

            var slots = _umaData.umaRecipe.slotDataList;
            if (slots == null || slots.Length == 0)
            {
                return;
            }

            // First pass: check for any LOD slots AND populate per-slot tracking dictionary
            bool anyHasLOD = false;
            for (int i = 0; i < slots.Length; i++)
            {
                var sd = slots[i];
                // The combiner reads the donor's blendshapes but never assigns it a range in the renderer.
                if (sd == null || sd.isBlendShapeSource) continue;

                string key = sd.slotName;
                if (string.IsNullOrEmpty(key)) continue;

                // Get or create the entry for this slot
                SlotLodEntry entry;
                if (!SlotLodStatuses.TryGetValue(key, out entry))
                {
                    entry = new SlotLodEntry { slotName = key };
                }

                entry.globalDesiredLOD = desiredLOD;
                entry.slotLodCount = 0;
                entry.actualChosenLod = 0;
                entry.wasSuppressed = sd.Suppressed;
                entry.wasDroppedByMaxLod = false;
                entry.hadAnyLOD = false;
                entry.count++;

                if (sd.asset != null && !UMAMeshData.IsNullOrEmptyMeshData(sd.asset.meshData))
                {
                    int sm = sd.asset.subMeshIndex;
                    if (sm >= 0 && sm < sd.asset.meshData.subMeshCount)
                    {
                        var smt = sd.asset.meshData.submeshes[sm];
                        if (smt != null)
                        {
                            int lodCount = smt.LODCount();
                            entry.slotLodCount = lodCount;
                            if (lodCount > 1)
                            {
                                anyHasLOD = true;
                                entry.hadAnyLOD = true;

                                int slotDesired = desiredLOD;
                                if (slotDesired < 0) slotDesired = 0;
                                if (slotDesired >= lodCount) slotDesired = lodCount - 1;

                                int chosenLod = lodCount - 1;
                                for (int l = slotDesired; l < lodCount; l++)
                                {
                                    if (smt.HasLODLevel(l) && smt.GetTriangleCount(l) > 0)
                                    {
                                        chosenLod = l;
                                        break;
                                    }
                                }
                                entry.actualChosenLod = chosenLod;
                            }
                        }
                    }
                }

                // Check MaxLod dropping (matches the renderer loop condition)
                if (!entry.wasSuppressed && sd.MaxLod > -1 && desiredLOD > sd.MaxLod)
                {
                    entry.wasDroppedByMaxLod = true;
                }

                SlotLodStatuses[key] = entry;
            }

            if (!anyHasLOD)
            {
                // After a build this is the normal case for a character without internal LODs; say nothing.
                if (!afterBuild) Debug.Log("[UMASimpleLOD] No slots with multiple LODs found; skipping internal LOD update.");
                // Nothing with multiple LODs — just keep UMAData in sync and exit
                _umaData.currentLODLevel = desiredLOD;
                _umaData.builtMeshLOD = desiredLOD;
                return;
            }

            // Update UMAData LOD and refresh mesh hide masks for this LOD
            _umaData.currentLODLevel = desiredLOD;
            _umaData.umaRecipe.UpdateMeshHideMasks(desiredLOD);

#if UNITY_EDITOR && UMA_INTERNALLOD_DIAGNOSTICS
            // Avoid spamming: log at most once per editor frame.
            if (_lastLoggedFrame != Time.frameCount)
            {
                _lastLoggedFrame = Time.frameCount;
            }
#endif

            // Build per-renderer, per-submesh new index buffers
            var renderers = _umaData.GetRenderers();
            if (renderers == null || renderers.Length == 0) return;

            // Accumulate indices by renderer->submesh
            for (int r = 0; r < renderers.Length; r++)
            {
                var smr = renderers[r];
                if (smr == null || smr.sharedMesh == null) continue;

                int subMeshCount = smr.sharedMesh.subMeshCount;
                if (subMeshCount <= 0) continue;

                // Prepare containers for new indices
                var submeshIndices = new List<int>[subMeshCount];
                for (int i = 0; i < subMeshCount; i++) submeshIndices[i] = new List<int>(1024);

                // Scan all slots that contribute to this renderer
                for (int i = 0; i < slots.Length; i++)
                {
                    var sd = slots[i];
                    if (sd == null || sd.isBlendShapeSource || sd.asset == null || UMAMeshData.IsNullOrEmptyMeshData(sd.asset.meshData)) continue;
                    if (sd.skinnedMeshRenderer != r) continue; // only this renderer
                    if (sd.Suppressed) continue; // dropped by LOD rules

                    // If the slot has a MaxLod set and the current LOD exceeds it, skip this slot entirely
                    // (contribute no triangles, effectively hiding it at higher LOD levels)
                    if (sd.MaxLod > -1 && desiredLOD > sd.MaxLod) continue;

                    int sourceSub = sd.asset.subMeshIndex;
                    if (sourceSub < 0 || sourceSub >= sd.asset.meshData.subMeshCount) continue;

                    var smt = sd.asset.meshData.submeshes[sourceSub];
                    if (smt == null) continue;

                    // Retrieve triangles for desired LOD (managed path)
                    int[] localTris = null;

                    int slotLodCount = 0;
                    try
                    {
                        slotLodCount = smt.LODCount();
                    }
                    catch
                    {
                        slotLodCount = 0;
                    }

                    // Slots without internal LOD ranges must always render their base triangles.
                    // (They are not expected to have per-LOD triangle buffers.)
                    if (slotLodCount <= 0)
                    {
                        localTris = smt.GetBaseTriangles();
                    }
                    else
                    {
                        int slotDesired = desiredLOD;
                        if (slotDesired < 0)
                        {
                            slotDesired = 0;
                        }
                        if (slotDesired >= slotLodCount)
                        {
                            slotDesired = slotLodCount - 1;
                        }

                        // If the requested LOD for this slot has no triangles, migrate to next valid higher LOD.
                        int chosenLod = slotLodCount - 1;
                        for (int l = slotDesired; l < slotLodCount; l++)
                        {
                            if (!smt.HasLODLevel(l))
                            {
                                continue;
                            }
                            if (smt.GetTriangleCount(l) > 0)
                            {
                                chosenLod = l;
                                break;
                            }
                        }

                        if (chosenLod <= 0)
                        {
                            localTris = smt.GetBaseTriangles();
                        }
                        else
                        {
                            localTris = smt.getManagedTriangles(chosenLod);
                        }
                    }
                    if (localTris == null || localTris.Length == 0) continue;

                    // Always work on a copy since we will apply vertex offsets and may filter
                    var localTrisCopy = new int[localTris.Length];
                    Array.Copy(localTris, localTrisCopy, localTris.Length);
                    localTris = localTrisCopy;

                    // Apply mesh hide if present (mask is per-submesh BitArray[]; true bits mean remove)
                    BitArray[] masks = sd.meshHideMask;
                    BitArray mask = null;
                    if (masks != null && masks.Length > 0)
                    {
                        if (sourceSub >= 0 && sourceSub < masks.Length)
                        {
                            mask = masks[sourceSub];
                        }
                        else if (masks.Length == 1)
                        {
                            // Some assets may provide a single mask for all submeshes
                            mask = masks[0];
                        }
                    }
                    if (mask != null && mask.Length > 0)
                    {
#if UNITY_EDITOR && UMA_INTERNALLOD_DIAGNOSTICS
                        int beforeLen = localTris.Length;
#endif
                        if (mask.Length == localTris.Length)
                        {
                            // per-index mask: true means hide index
                            var filtered = new List<int>(localTris.Length);
                            for (int k = 0; k < localTris.Length; k += 3)
                            {
                                if (mask[k] || mask[k + 1] || mask[k + 2])
                                {
                                    continue;
                                }
                                filtered.Add(localTris[k]);
                                filtered.Add(localTris[k + 1]);
                                filtered.Add(localTris[k + 2]);
                            }
                            localTris = filtered.Count > 0 ? filtered.ToArray() : Array.Empty<int>();
                        }
                        else if (mask.Length == (localTris.Length / 3))
                        {
                            // per-triangle mask: true means remove triangle
                            var filtered = new List<int>(localTris.Length);
                            for (int t = 0, k = 0; t < mask.Length; t++, k += 3)
                            {
                                if (mask[t]) continue;
                                filtered.Add(localTris[k]);
                                filtered.Add(localTris[k + 1]);
                                filtered.Add(localTris[k + 2]);
                            }
                            localTris = filtered.Count > 0 ? filtered.ToArray() : Array.Empty<int>();
                        }

                        int afterLen = localTris.Length;
                    }

                    if (localTris.Length == 0) continue;

                    // Remap by vertex offset into combined mesh
                    int vOffset = sd.vertexOffset;
                    for (int k = 0; k < localTris.Length; k++)
                    {
                        localTris[k] += vOffset;
                    }

                    // Target combined submesh that this slot contributes to
                    int targetSubmesh = sd.submeshIndex;
                    if (targetSubmesh < 0 || targetSubmesh >= subMeshCount) continue;

                    submeshIndices[targetSubmesh].AddRange(localTris);
                }

                CopySecondPassSubmeshIndices(r, submeshIndices);

                // Push new indices back to the Mesh. Only indices change; vertices, bones stay intact.
                var mesh = UMAResourceLeaseOwner.MakeMeshUnique(smr);
                // Generated second-pass submeshes may share index ranges. Clear the
                // old descriptors before resizing individual ranges for this LOD.
                mesh.subMeshCount = 0;
                mesh.subMeshCount = subMeshCount;
                for (int sm = 0; sm < subMeshCount; sm++)
                {
                    //Debug.Log("Updating renderer " + r + " submesh " + sm + " with " + submeshIndices[sm].Count + " indices for LOD " + desiredLOD);    
                    var arr = submeshIndices[sm].Count > 0 ? submeshIndices[sm].ToArray() : Array.Empty<int>();
                    // SetIndices updates only the given submesh
                    mesh.SetIndices(arr, MeshTopology.Triangles, sm, false);
                }
                // Not changing bounds; leave as-is for performance. If needed: mesh.RecalculateBounds();
            }
            _umaData.builtMeshLOD = desiredLOD;

            sw.Stop();
            double elapsedMS = sw.Elapsed.TotalMilliseconds;
            TotalLodUpdateMS += elapsedMS;

            // Add the elapsed time to every slot that was part of this update.
            // Snapshot keys first — dict[key]=value bumps the version counter in Unity's runtime.
            var keys = new List<string>(SlotLodStatuses.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                var entry = SlotLodStatuses[keys[i]];
                entry.totalMS += elapsedMS;
                SlotLodStatuses[keys[i]] = entry;
            }

#if UNITY_EDITOR
            // Force the inspector to repaint so the LOD status grid updates promptly.
            // Not after a build: every edit-time rebuild would leave the scene with unsaved changes.
            if (!afterBuild) UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        private void CopySecondPassSubmeshIndices(int rendererIndex, List<int>[] submeshIndices)
        {
            if (submeshIndices == null)
                return;

            var pairs = new List<Vector2Int>();
            GetSecondPassSubmeshes(rendererIndex, pairs);
            bool dropped = SecondPassDropped;
            for (int p = 0; p < pairs.Count; p++)
            {
                int firstPassIndex = pairs[p].x, secondPassIndex = pairs[p].y;
                if (firstPassIndex >= submeshIndices.Length || secondPassIndex >= submeshIndices.Length)
                    continue;

                submeshIndices[secondPassIndex].Clear();
                // Drop Second Pass at LOD: the pass stays empty until the character comes closer.
                if (!dropped)
                    submeshIndices[secondPassIndex].AddRange(submeshIndices[firstPassIndex]);
            }
        }

        /// <summary>
        /// Lists (first pass, second pass) submesh pairs of one renderer, in the order the combiner lays out the
        /// generated materials: each material takes one submesh, and the next one too when it has a second pass.
        /// </summary>
        private void GetSecondPassSubmeshes(int rendererIndex, List<Vector2Int> pairs)
        {
            pairs.Clear();
            UMAData data = CharacterData();
            if (data == null || data.generatedMaterials == null || data.generatedMaterials.materials == null)
                return;

            var rendererAsset = data.GetRendererAsset(rendererIndex);
            var materials = data.generatedMaterials.materials;
            int finalSubmeshIndex = 0;

            for (int i = 0; i < materials.Count; i++)
            {
                var generatedMaterial = materials[i];
                if (generatedMaterial == null || generatedMaterial.rendererAsset != rendererAsset)
                    continue;

                int firstPassIndex = finalSubmeshIndex++;
                if (generatedMaterial.umaMaterial == null || generatedMaterial.umaMaterial.secondPass == null)
                    continue;

                pairs.Add(new Vector2Int(firstPassIndex, finalSubmeshIndex++));
            }
        }


        // ---------- Hysteresis helpers ----------

        // Compute the distance threshold (upper bound) for a given LOD level:
        // Level 0 threshold S0 = lodDistance
        // Level 1 threshold S1 = lodDistance * distanceMultiplier
        // ...
        private float ThresholdForLevel(int level)
        {
            if (lodDistance <= 0f) return float.PositiveInfinity;
            if (level <= 0) return lodDistance;
            return lodDistance * Mathf.Pow(distanceMultiplier, level);
        }

        // Convert distance to naive LOD level (without hysteresis)
        private int LevelFromDistance(float cameraDistance)
        {
            if (lodDistance <= 0f) return 0;

            int level = 0;
            float step = lodDistance;
            while (cameraDistance > step && level < (maxLOD - 1))
            {
                step *= distanceMultiplier;
                level++;
            }
            return level;
        }

        // Apply BufferZone/BufferPercent hysteresis around the current LOD boundaries
        private int ApplyBufferHysteresis(int currentLevel, int targetLevel, float cameraDistance)
        {
            //Debug.Log("Applying hysteresis: currentLevel=" + currentLevel + " targetLevel=" + targetLevel + " cameraDistance=" + cameraDistance);
            if (currentLevel < 0) return targetLevel; // first time, adopt target
            if (targetLevel == currentLevel) return currentLevel;

            // Gate distances for switching
            float upThreshold = ThresholdForLevel(currentLevel); // boundary to go up from current
            float downThreshold = (currentLevel > 0) ? ThresholdForLevel(currentLevel - 1) : 0f; // boundary to go down into previous

            if (UsePercentageBuffer)
            {
                float pct = Mathf.Clamp01(BufferPercent);
                float upGate = upThreshold * (1f + pct);
                float downGate = Mathf.Max(0f, downThreshold * (1f - pct));

                if (targetLevel > currentLevel)
                {
                    // Moving farther: only switch if beyond current upper threshold + % buffer
                    return (cameraDistance > upGate) ? targetLevel : currentLevel;
                }
                else
                {
                    // Moving closer: only switch if below lower threshold - % buffer
                    return (cameraDistance < downGate) ? targetLevel : currentLevel;
                }
            }
            else
            {
                float abs = Mathf.Max(0f, BufferZone);
                float upGate = upThreshold + abs;
                float downGate = Mathf.Max(0f, downThreshold - abs);

                if (targetLevel > currentLevel)
                {
                    // Moving farther: only switch if beyond current upper threshold + absolute buffer
                    return (cameraDistance > upGate) ? targetLevel : currentLevel;
                }
                else
                {
                    // Moving closer: only switch if below lower threshold - absolute buffer
                    return (cameraDistance < downGate) ? targetLevel : currentLevel;
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void StaticInitializeOnLoad()
        {
            // SubsystemRegistration also runs when domain reload is disabled.
            LODSFound = new Dictionary<string, string[]>();
#if UNITY_EDITOR && UMA_INTERNALLOD_DIAGNOSTICS
            _lastLoggedFrame = -1;
#endif
        }

        // Should this be in the library?
        // Key:   string slotName.  This is the base slot name.
        // Value: Array of strings, one for each possible LOD level.
        private static Dictionary<string, string[]> LODSFound = new Dictionary<string, string[]>();  // SlotName,  LODNames - one for each level.

        /// <summary>
        /// Get the slot name for the current LOD level. If there is one.
        /// Calculate and cache the slot names for each LOD level.
        /// </summary>
        private string GetNextLODName(string currentSlotName, string baseSlotName, int lodLevel)
        {
            if (lodLevel < 0)
            {
                lodLevel = 0;
            }

            if (lodLevel >= maxLOD)
            {
                lodLevel = maxLOD - 1;
            }

            // See if we have already looked for LOD's for this slot.
            if (LODSFound.ContainsKey(baseSlotName))
            {
                if (LODSFound[baseSlotName] != null)
                {
                    // If there *are* lods for this slot, then return the slot name
                    // for the specific LOD level.
                    return LODSFound[baseSlotName][lodLevel];
                }
                else
                {
                    // if there are NO lods for this slot, just return the current slot name.
                    return currentSlotName;
                }
            }

            // get all the Lods. Fill out the lodlevels.
            string[] SlotLods = new string[maxLOD];
            string lastSlot = currentSlotName;
            int foundLODS = 0;

            for (int i = 0; i < maxLOD; i++)
            {
                SlotLods[i] = string.Empty;
                string possibleSlot = string.Concat(baseSlotName, "_LOD", i.ToString());
                if (UMAAssetIndexer.Instance.HasSlot(possibleSlot))
                {
                    SlotLods[i] = possibleSlot;
                    foundLODS++;
                    lastSlot = possibleSlot;
                }
                else
                {
                    if (i == 0 && UMAAssetIndexer.Instance.HasSlot(baseSlotName))
                    {
                        SlotLods[i] = baseSlotName;
                        foundLODS++;
                        lastSlot = baseSlotName;
                    }
                }
                if (SlotLods[i] == String.Empty)
                {
                    SlotLods[i] = lastSlot;
                }
            }

            if (foundLODS > 0)
            {
                // save the generated LOD list
                LODSFound.Add(baseSlotName, SlotLods);
                return SlotLods[lodLevel];
            }
            else
            {
                // No lod's for this slot.
                LODSFound.Add(baseSlotName, null);
                return currentSlotName;
            }
        }

        private bool ProcessRecipe(int currentLevel)
        {
            //Debug.Log("Processing recipe for LOD level " + currentLevel);
            bool changedSlots = false;

            if (_umaData.umaRecipe.slotDataList == null)
            {
                return false;
            }

            for (int i = 0; i < _umaData.umaRecipe.slotDataList.Length; i++)
            {
                var slot = _umaData.umaRecipe.slotDataList[i];
                if (slot != null && !slot.isBlendShapeSource)
                {
                    if (useSlotDropping)
                    {
                        // mark the slots as dirty if one is over the limit.
                        if (slot.MaxLod > -1 && currentLevel > slot.MaxLod)
                        {
                            // Only trigger this the first time, so we only force a rebuild
                            // once (or possibly later if slots change...)
                            if (!slot.Suppressed)
                            {
                                // no need to look for LOD's if this is suppressed.
                                changedSlots = true;
                                slot.Suppressed = true;
                                continue;
                            }
                        }
                        else
                        {
                            if (slot.Suppressed)
                            {
                                changedSlots = true;
                                slot.Suppressed = false;
                            }
                        }
                    }

                    var slotName = slot.slotName;
                    var lodIndex = slotName.IndexOf("_LOD");
                    string baseSlotName = slotName;
                    if (lodIndex >= 0)
                    {
                        slotName = slotName.Substring(0, lodIndex);
                        baseSlotName = slotName;
                    }

                    string newSlot = GetNextLODName(slot.slotName, baseSlotName, currentLevel - lodOffset);
                    // if there is a new LOD slot, then switch to that, and schedule for regeneration
                    if (newSlot != null && newSlot != string.Empty && newSlot != slot.slotName)
                    {
                        SlotData replacementSlot = UMAAssetIndexer.Instance.InstantiateSlot(newSlot);
                        if (replacementSlot != null)
                        {
                            replacementSlot.SetOverlayList(slot.GetOverlayList());
                            _umaData.umaRecipe.slotDataList[i] = replacementSlot;
                            changedSlots = true;
                        }
                    }
                }
            }
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(_umaData);
#endif
            return changedSlots;
        }
    }
}
