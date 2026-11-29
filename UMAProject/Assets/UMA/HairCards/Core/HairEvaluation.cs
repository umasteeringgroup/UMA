using System;
using System.Collections.Generic;
using UnityEngine;

namespace UMA.HairCards
{
    [Serializable]
    public struct HairCurvePoint
    {
        public Vector3 position;
        public float width;
        public float roll;
        public float widthBaseline;
        public float profileScale;
        public float stiffness;
        public float freeze;
        // Optional outward ribbon frame. Zero weight preserves the original transported frame.
        public Vector3 facingNormal;
        public float facingWeight;

        public HairCurvePoint(Vector3 position, float width, float roll, float widthBaseline = -1f, float profileScale = 1f, float stiffness = 0f, float freeze = 0f)
        {
            this.position = position;
            this.width = width;
            this.roll = roll;
            this.widthBaseline = widthBaseline;
            this.profileScale = profileScale;
            this.stiffness = stiffness;
            this.freeze = freeze;
            facingNormal = Vector3.zero;
            facingWeight = 0f;
        }
    }

    public sealed class HairEvaluatedCurve
    {
        public string curveId;
        public string parentGuideId;
        public string groupId;
        public HairSurfaceAnchor rootAnchor;
        public string generationStageId;
        public string clumpId;
        public int clumpSeed;
        public float hairlineDistance;
        public float maskValue = 1f;
        public bool isChild;
        public int seed;
        internal int childOrdinal;
        public Color groupColor;
        public Vector3 rootNormal = Vector3.up;
        public float rootEmbedDepth;
        // The owning group's layer list, shared by reference; the mesh build picks one per card.
        public List<HairCardLayer> cardLayers;
        public bool preventCardPenetration;
        public float cardSurfaceClearance;
        internal float gatherClearance = -1;
        internal bool gatherFrameContinuity;
        public HairCardProfileAsset profile;
        public HairAtlasProfileAsset atlas;
        public HairAtlasRegionSelectionMode atlasRegionSelection;
        public string[] atlasRegionIds = Array.Empty<string>();
        public int samplesPerCardOverride;
        public int tubeSidesOverride;
        public HairRibbonReductionSettings ribbonReduction;
        // Card edits (HairCardEdits): a pinned atlas UV set, a fixed card layer for an added card,
        // the key of the edit applied to this card, and the hide flag. Defaults change nothing.
        internal string pinnedRegionId;
        internal int layerOverride = -1;
        internal string appliedEditKey;
        internal bool cardHidden;
        internal float editLift; // meters, added to the card layer's lift by the mesh builder
        /// <summary>Key of the card edit applied to this card in this evaluation, or null.</summary>
        public string AppliedCardEditKey => appliedEditKey;
        public readonly List<HairCurvePoint> points;
        public HairEvaluatedCurve() : this(0) { }
        public HairEvaluatedCurve(int pointCapacity) => points = new List<HairCurvePoint>(Mathf.Max(0, pointCapacity));

        public float Length => HairCurveUtility.CalculateLength(points);

        public HairEvaluatedCurve Clone(string newCurveId = null)
        {
            HairEvaluatedCurve clone = new HairEvaluatedCurve(points.Count);
            CopyTo(clone, newCurveId);
            return clone;
        }

        /// <summary>Copy a snapshot into caller-owned storage without allocating another curve.</summary>
        public void CopyTo(HairEvaluatedCurve target, string newCurveId = null)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (ReferenceEquals(this, target)) throw new ArgumentException("Copy destination must be a different curve.", nameof(target));
            target.curveId = newCurveId ?? curveId; target.parentGuideId = parentGuideId; target.groupId = groupId;
            target.isChild = isChild; target.seed = seed; target.groupColor = groupColor;
            target.rootAnchor = rootAnchor; target.generationStageId = generationStageId;
            target.clumpId = clumpId; target.clumpSeed = clumpSeed;
            target.hairlineDistance = hairlineDistance; target.maskValue = maskValue;
            target.childOrdinal = childOrdinal;
            target.rootNormal = rootNormal; target.rootEmbedDepth = rootEmbedDepth; target.cardLayers = cardLayers;
            target.preventCardPenetration = preventCardPenetration; target.cardSurfaceClearance = cardSurfaceClearance;
            target.gatherClearance = gatherClearance;
            target.gatherFrameContinuity = gatherFrameContinuity;
            target.profile = profile; target.atlas = atlas; target.atlasRegionSelection = atlasRegionSelection;
            int regionCount = atlasRegionIds?.Length ?? 0;
            if (target.atlasRegionIds == null || target.atlasRegionIds.Length != regionCount ||
                (regionCount > 0 && ReferenceEquals(target.atlasRegionIds, atlasRegionIds)))
                target.atlasRegionIds = regionCount == 0 ? Array.Empty<string>() : new string[regionCount];
            if (regionCount > 0) Array.Copy(atlasRegionIds, target.atlasRegionIds, regionCount);
            target.samplesPerCardOverride = samplesPerCardOverride; target.tubeSidesOverride = tubeSidesOverride;
            target.ribbonReduction = ribbonReduction;
            target.pinnedRegionId = pinnedRegionId; target.layerOverride = layerOverride;
            target.appliedEditKey = appliedEditKey; target.cardHidden = cardHidden; target.editLift = editLift;
            target.points.Clear(); target.points.AddRange(points);
        }
    }

    /// <summary>
    /// Caller-owned reusable evaluation scratch. Results never alias these buffers. Use one per
    /// stage/caller (not concurrently), and Clear when closing or releasing a large groom.
    /// Source mesh channels are read once per evaluation so in-place edits cannot leave stale data.
    /// </summary>
    public sealed class HairEvaluationWorkspace
    {
        internal readonly HairGroomEvaluator.SourceMeshReadCache sourceMesh = new HairGroomEvaluator.SourceMeshReadCache();
        internal readonly HairGroomEvaluator.SourceMeshReadCache gravitySurface = new HairGroomEvaluator.SourceMeshReadCache();
        internal HairEvaluationOptions options;
        internal readonly HairChildGenerator.GenerationWorkspace children = new HairChildGenerator.GenerationWorkspace();
        internal readonly HairSplineFlowWorkspace splineFlow = new HairSplineFlowWorkspace();
        internal readonly HairPopulationWorkspace populations = new HairPopulationWorkspace();
        internal readonly HairFormWorkspace forms = new HairFormWorkspace();
        internal readonly HairBunWorkspace buns = new HairBunWorkspace();
        internal readonly HairGatherWorkspace gather = new HairGatherWorkspace();
        internal HairEvaluationResult currentResult;
        internal readonly HairRingletWorkspace ringlets = new HairRingletWorkspace();
        internal readonly HairStrandDeformation strandDeformation = new HairStrandDeformation();
        internal readonly Dictionary<HairModifierSettings, HairModifierSettings> maskedModifiers = new Dictionary<HairModifierSettings, HairModifierSettings>();
        internal HairGroup currentGroup;
        internal readonly List<HairEvaluatedCurve> groupGuides = new List<HairEvaluatedCurve>();
        internal readonly List<HairGuide> groupSourceGuides = new List<HairGuide>();
        internal readonly HairClumpField clumps = new HairClumpField();
        internal readonly HairModifierSettings[] singleModifier = new HairModifierSettings[1];
        internal readonly List<HairCurvePoint> resampled = new List<HairCurvePoint>();
        internal float[] cumulative = Array.Empty<float>();
        internal HairCurvePoint[] smoothing = Array.Empty<HairCurvePoint>();
        internal readonly List<Vector3> modifierOriginal = new List<Vector3>();
        internal readonly List<Vector3> modifierTarget = new List<Vector3>();
        internal readonly List<HairGuidePoint> modifierControls = new List<HairGuidePoint>();
        internal readonly List<HairCurvePoint> helperCurve = new List<HairCurvePoint>();
        internal readonly Dictionary<string, int> cardEditLookup = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly List<HairCardEdit> unmatchedCardEdits = new List<HairCardEdit>();
        internal bool inUse;

        /// <summary>The painted-surface field this workspace keeps for a group. Callers that shade
        /// or sample the same source mesh reuse it instead of rebuilding the distance graph.</summary>
        public HairSurfaceFields SurfaceFields(HairGroup group) => populations.Fields(group);

        /// <summary>Interactive previews: build texture-resolution surface fields on a worker
        /// thread. Evaluations use the per-vertex field until <see cref="CompleteDeferredSurfaceFields"/>
        /// installs the detailed one. Leave off for bakes, validation and tests.</summary>
        public bool DeferSurfaceTextureFields
        {
            get => populations.DeferTextureFields;
            set => populations.DeferTextureFields = value;
        }

        /// <summary>Main thread only. True when a deferred field was installed and the caller
        /// should evaluate again.</summary>
        public bool CompleteDeferredSurfaceFields() => populations.CompleteDeferredFields();

        public bool HasDeferredSurfaceFields => populations.HasDeferredFields;

        public void Clear()
        {
            if (inUse) throw new InvalidOperationException("Cannot clear an active hair evaluation workspace.");
            sourceMesh.Clear(); gravitySurface.Clear(); children.Clear(); splineFlow.Clear(); groupGuides.Clear(); groupGuides.Capacity = 0;
            populations.Clear(); forms.Clear(); ringlets.Clear(); strandDeformation.Clear(); clumps.Clear(); maskedModifiers.Clear(); currentGroup = null; options = null;
            gather.Clear(); buns.Clear(); currentResult = null;
            groupSourceGuides.Clear(); groupSourceGuides.Capacity = 0; singleModifier[0] = null;
            resampled.Clear(); resampled.Capacity = 0; cumulative = Array.Empty<float>(); smoothing = Array.Empty<HairCurvePoint>();
            modifierOriginal.Clear(); modifierOriginal.Capacity = 0; modifierTarget.Clear(); modifierTarget.Capacity = 0;
            modifierControls.Clear(); modifierControls.Capacity = 0; helperCurve.Clear(); helperCurve.Capacity = 0;
            cardEditLookup.Clear(); cardEditLookup.TrimExcess(); unmatchedCardEdits.Clear(); unmatchedCardEdits.Capacity = 0;
        }
    }

    public sealed class HairEvaluationOptions
    {
        // Output curves and authored paths/helpers stay source-local. Gravity converts forces
        // through this context; Lift converts normals by inverse transpose and displacements
        // back by inverse. Other source-local modifiers do not acquire an accidental world axis.
        // A posed editor supplies the same per-root matrix used to display its guides/cards.
        public Matrix4x4 sourceToWorld = Matrix4x4.identity;
        public Func<string, Matrix4x4> guideToSourcePose;
        public Func<HairSurfaceAnchor, Matrix4x4> anchorToSourcePose;
        internal Matrix4x4 PoseFor(HairEvaluatedCurve curve) => !string.IsNullOrEmpty(curve.generationStageId) && curve.rootAnchor.IsValid && anchorToSourcePose != null
            ? anchorToSourcePose(curve.rootAnchor) : guideToSourcePose?.Invoke(curve.parentGuideId) ?? Matrix4x4.identity;
        public Mesh gravityCollisionMesh;
        public Vector3? worldGravity;
        public int lodLevel;
        public bool includeGuideCards = true;
        public bool includeChildren = true;
        public bool applySculptLayers = true;
        public bool applyModifiers = true;
        public bool applyConstraints = true;
        public bool evaluateSurfaceAnchors = true;
        public bool includeHiddenGroups = true;
        public int interactiveSampleLimit;
        public int previewSampleCount;
        public ISet<string> includedGuideIds;
        public string soloLayerId;
        // Editor evaluation boundary only. Never serialize this into a groom or a bake.
        // Evaluate preceding operations and this layer's sculpt, but not its modifiers or
        // anything later in this group. Other groups remain fully evaluated.
        public string editGroupId;
        public string editLayerId;
        // Session-only inspection. Empty means final hair, otherwise show this population.
        public string previewGenerationStageId;
        public string previewModifierId;

        internal string EditLayerFor(HairGroup group) => group != null && group.Id == editGroupId &&
            !string.IsNullOrEmpty(editLayerId) && group.sculptLayers.Exists(layer => layer?.Id == editLayerId)
                ? editLayerId : null;
    }

    public sealed class HairEvaluationResult
    {
        private List<HairEvaluatedCurve> reusableCurves;
        private int nextCurve;

        internal void BeginUpdate()
        {
            reusableCurves ??= new List<HairEvaluatedCurve>();
            nextCurve = 0;
            curves.Clear(); evaluatedGuides.Clear(); generatedGuides.Clear(); populations.Clear(); warnings.Clear();
            guideCurveCount = childCurveCount = rejectedCurveCount = revision = 0;
            hiddenCards.Clear(); orphanedCardEdits.Clear();
            appliedCardEditCount = rematchedCardEditCount = extraCardCount = 0;
            cardCollisionMesh = null;
        }

        internal HairEvaluatedCurve RentCurve(int pointCapacity)
        {
            if (reusableCurves == null) return new HairEvaluatedCurve(pointCapacity);
            if (nextCurve == reusableCurves.Count) reusableCurves.Add(new HairEvaluatedCurve(pointCapacity));
            HairEvaluatedCurve curve = reusableCurves[nextCurve++];
            curve.points.Clear();
            curve.gatherClearance = -1;
            curve.gatherFrameContinuity = false;
            curve.cardLayers = null;
            curve.pinnedRegionId = null; curve.layerOverride = -1; curve.appliedEditKey = null; curve.cardHidden = false; curve.editLift = 0f;
            return curve;
        }

        internal void EndUpdate()
        {
            // Release removed guides/cards instead of pinning the largest groom forever.
            if (reusableCurves != null && nextCurve < reusableCurves.Count)
                reusableCurves.RemoveRange(nextCurve, reusableCurves.Count - nextCurve);
        }
        public readonly List<HairEvaluatedCurve> evaluatedGuides = new List<HairEvaluatedCurve>();
        public readonly List<HairEvaluatedCurve> generatedGuides = new List<HairEvaluatedCurve>();
        public readonly List<HairPopulationInfo> populations = new List<HairPopulationInfo>();
        public readonly List<HairEvaluatedCurve> curves = new List<HairEvaluatedCurve>();
        public readonly List<string> warnings = new List<string>();
        public int guideCurveCount;
        public int childCurveCount;
        public int rejectedCurveCount;
        public int revision;
        // Card edits (HairCardEdits): cards removed by "Hide card" (not meshed, kept for the editor),
        // edits whose card was not found this evaluation, and counters.
        public readonly List<HairEvaluatedCurve> hiddenCards = new List<HairEvaluatedCurve>();
        public readonly List<HairCardEdit> orphanedCardEdits = new List<HairCardEdit>();
        public int appliedCardEditCount;
        public int rematchedCardEditCount;
        public int extraCardCount;
        // Source-local geometry, in the same coordinate system as the evaluated curves.
        public Mesh cardCollisionMesh;

        public int CardCount => curves.Count;
    }

    public sealed class HairCardSpan
    {
        public HairEvaluatedCurve curve;
        public string uvSetId;
        public int vertexStart;
        public int vertexCount;
        public int submesh;
        public int triangleStart;
        public int triangleCount;
        public bool samplingLimited;
    }

    public sealed class HairCardMeshBuildResult : IDisposable
    {
        public Mesh mesh;
        public readonly List<Material> materials = new List<Material>();
        // One atlas per submesh: profiles can share a shader material but override its textures.
        public readonly List<HairAtlasProfileAsset> atlases = new List<HairAtlasProfileAsset>();
        // Parallel to materials/atlases. Primary submeshes stay first to preserve editing spans.
        public readonly List<bool> secondPasses = new List<bool>();
        public readonly List<string> materialNames = new List<string>();
        public int cardCount;
        public int vertexCount;
        public int triangleCount;
        public int degenerateTriangleCount;
        public int frameFlipCount;
        public int samplingLimitedCardCount;
        public readonly List<HairCardSpan> cards = new List<HairCardSpan>();
        public readonly List<Vector2> localUvs = new List<Vector2>();

        public bool MaterialPassLayoutMatches()
        {
            int expected = 0, actual = 0;
            for (int i = 0; i < atlases.Count; i++)
            {
                if (i < secondPasses.Count && secondPasses[i]) { actual++; continue; }
                if (atlases[i] != null && atlases[i].secondPassMaterial != null) expected++;
            }
            return expected == actual && AllSecondPassesAssigned();
        }

        private bool AllSecondPassesAssigned()
        {
            for (int i = 0; i < secondPasses.Count; i++)
                if (secondPasses[i] && (atlases[i] == null || atlases[i].secondPassMaterial == null)) return false;
            return true;
        }

        public void Dispose()
        {
            if (mesh == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
            else UnityEngine.Object.DestroyImmediate(mesh);
            mesh = null;
        }
    }

    internal struct HairDeterministicRandom
    {
        private uint state;

        public HairDeterministicRandom(int seed)
        {
            state = (uint)seed;
            if (state == 0) state = 0x9e3779b9u;
        }

        public uint NextUInt()
        {
            uint value = state;
            value ^= value << 13;
            value ^= value >> 17;
            value ^= value << 5;
            state = value;
            return value;
        }

        public float Next01()
        {
            return (NextUInt() & 0x00ffffffu) / 16777215f;
        }

        public float NextSigned()
        {
            return Next01() * 2f - 1f;
        }

        public Vector2 NextInUnitDisk()
        {
            float radius = Mathf.Sqrt(Next01());
            float angle = Next01() * Mathf.PI * 2f;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
    }
}
