using System;
using System.Collections.Generic;
using UnityEngine;

namespace UMA.HairCards
{
    /// <summary>
    /// A non-destructive change to ONE generated card. The card is found by <see cref="cardKey"/>,
    /// the generated card's <see cref="HairEvaluatedCurve.curveId"/>: "&lt;population id&gt;:&lt;root number&gt;"
    /// for generated populations, "&lt;guide id&gt;:child:&lt;n&gt;" / "&lt;guide id&gt;:guide" for guide children,
    /// "&lt;population id&gt;:&lt;helper id&gt;:&lt;n&gt;" for forms and "extra:&lt;id&gt;" for added cards.
    /// The key is deterministic while generation is unchanged. A generated root number is only an
    /// index into the scattered roots, so the card root at edit time is stored as well: a key whose
    /// card moved further than <see cref="HairCardEdits.MatchTolerance"/> is not trusted, and an
    /// unmatched edit is re-attached to the nearest unclaimed card root of the same population
    /// within that distance. Anything else leaves the edit orphaned: kept, not applied, reported.
    /// </summary>
    [Serializable]
    public sealed class HairCardEdit
    {
        public const int ShapeHandleCount = 3;

        [Tooltip("The generated card this edit belongs to.")]
        public string cardKey;
        [Tooltip("The card root (source-mesh space) when the edit was made. Used to check and re-find the card after generation changes.")]
        public Vector3 rootPosition;
        public bool rootRecorded;
        [Tooltip("Remove this card from the hair.")]
        public bool hidden;
        [Tooltip("Multiplies the card's width.")]
        public float widthScale = 1f;
        [Tooltip("Extra roll around the card's length, in degrees. Fades in over the first quarter so the root stays on the scalp.")]
        public float twist;
        [Tooltip("Moves the card outward from the head, in meters, like a card layer's lift. Fades in over the first quarter so the root stays on the scalp.")]
        public float lift;
        [Tooltip("Atlas UV set used by this card. Empty picks one automatically.")]
        public string stripRegionId;
        [Tooltip("Shape offsets at one third, two thirds and the tip of the card, in source-mesh space. The root never moves.")]
        public Vector3[] shapeOffsets = new Vector3[ShapeHandleCount];

        /// <summary>Position of shape handle <paramref name="index"/> along the card (0..1).</summary>
        public static float HandleT(int index) => (index + 1f) / ShapeHandleCount;

        public bool HasShape
        {
            get
            {
                if (shapeOffsets == null) return false;
                for (int i = 0; i < shapeOffsets.Length; i++) if (shapeOffsets[i].sqrMagnitude > 0f) return true;
                return false;
            }
        }

        /// <summary>True when the edit changes nothing (it can then be removed).</summary>
        public bool IsEmpty => !hidden && widthScale == 1f && twist == 0f && lift == 0f &&
            string.IsNullOrEmpty(stripRegionId) && !HasShape;

        public void EnsureIntegrity()
        {
            if (shapeOffsets == null || shapeOffsets.Length != ShapeHandleCount)
            {
                var resized = new Vector3[ShapeHandleCount];
                if (shapeOffsets != null) Array.Copy(shapeOffsets, resized, Mathf.Min(shapeOffsets.Length, ShapeHandleCount));
                shapeOffsets = resized;
            }
            for (int i = 0; i < shapeOffsets.Length; i++)
                if (!float.IsFinite(shapeOffsets[i].sqrMagnitude)) shapeOffsets[i] = Vector3.zero;
            widthScale = float.IsFinite(widthScale) ? Mathf.Clamp(widthScale, 0.05f, 4f) : 1f;
            twist = float.IsFinite(twist) ? Mathf.Clamp(twist, -180f, 180f) : 0f;
            lift = float.IsFinite(lift) ? Mathf.Clamp(lift, -0.01f, 0.03f) : 0f;
            if (!float.IsFinite(rootPosition.sqrMagnitude)) { rootPosition = Vector3.zero; rootRecorded = false; }
        }
    }

    /// <summary>A fully authored card that is not generated (Duplicate, Fill Between). It is
    /// appended to its group's finished cards, so profile, atlas, layers, clearance, LODs and the
    /// bake treat it like any other card. Points are in source-mesh space; point 0 is the root.</summary>
    [Serializable]
    public sealed class HairExtraCard
    {
        public const string KeyPrefix = "extra:";

        [SerializeField] private string id;
        public Vector3 rootNormal = Vector3.up;
        // Copied from the card it was made from, so posed previews and the root map lookups match.
        public HairSurfaceAnchor rootAnchor;
        public string parentGuideId;
        public string generationStageId;
        public string clumpId;
        public int clumpSeed;
        public float hairlineDistance;
        public float maskValue = 1f;
        [Tooltip("Atlas UV set for this card. Empty picks one automatically.")]
        public string stripRegionId;
        [Tooltip("Card layer index in the group's layer list. -1 picks one automatically.")]
        public int layerIndex = -1;
        [Tooltip("Outward lift in meters, added to the card layer's lift.")]
        public float lift;
        public float gatherClearance = -1f;
        public bool gatherFrameContinuity;
        public bool ribbonReductionEnabled;
        public float ribbonShapeError, ribbonFacingError;
        public int ribbonMaximumSamples;
        public List<HairCurvePoint> points = new List<HairCurvePoint>();

        [NonSerialized] private string cachedKey;
        [NonSerialized] private string cachedKeyId;

        public string Id => id;
        public string Key
        {
            get
            {
                if (cachedKey == null || !ReferenceEquals(cachedKeyId, id)) { cachedKeyId = id; cachedKey = KeyPrefix + id; }
                return cachedKey;
            }
        }
        public Vector3 RootPosition => points != null && points.Count > 0 ? points[0].position : Vector3.zero;

        /// <summary>Stable per-card seed (strand IDs, LOD thinning), from the stable id.</summary>
        public int Seed
        {
            get
            {
                unchecked
                {
                    uint hash = 2166136261u;
                    string value = id ?? string.Empty;
                    for (int i = 0; i < value.Length; i++) { hash ^= value[i]; hash *= 16777619u; }
                    return (int)hash;
                }
            }
        }

        public void EnsureIntegrity()
        {
            HairStableId.Ensure(ref id);
            points ??= new List<HairCurvePoint>();
            rootNormal = float.IsFinite(rootNormal.sqrMagnitude) && rootNormal.sqrMagnitude > 1e-12f ? rootNormal.normalized : Vector3.up;
            layerIndex = Mathf.Max(-1, layerIndex);
        }
    }

    /// <summary>
    /// Applies <see cref="HairGroup.cardEdits"/> and <see cref="HairGroup.extraCards"/> to a group's
    /// finished cards. Called once per group by the evaluator, after generation and before any mesh
    /// is built, so preview, runtime generation and the bake get identical cards. A group without
    /// edits or extra cards returns immediately and its cards are untouched.
    /// </summary>
    public static class HairCardEdits
    {
        /// <summary>A stored root must be this close (meters) to the card's root for the key to be
        /// trusted, and an orphaned edit re-attaches only to a card root this close.</summary>
        public const float MatchTolerance = 0.002f;

        internal static void Apply(HairGroup group, HairEvaluationResult result, int firstCurve, HairLodSettings lod,
            HairEvaluationOptions options, HairEvaluationWorkspace workspace)
        {
            if (group == null || result == null) return;
            bool hasEdits = group.cardEdits != null && group.cardEdits.Count > 0;
            bool hasExtras = group.extraCards != null && group.extraCards.Count > 0;
            if (!hasEdits && !hasExtras) return;
            if (InspectsPopulationOf(group, options)) return; // a population preview shows raw generation
            List<HairEvaluatedCurve> curves = result.curves;
            firstCurve = Mathf.Clamp(firstCurve, 0, curves.Count);
            if (hasExtras && (options == null || options.includeChildren || options.includeGuideCards))
                AppendExtraCards(group, result, lod, options);
            if (hasEdits) ApplyEdits(group, result, firstCurve, workspace);
        }

        private static bool InspectsPopulationOf(HairGroup group, HairEvaluationOptions options)
        {
            string id = options?.previewGenerationStageId;
            if (string.IsNullOrEmpty(id) || group.generation == null || !group.generation.enabled) return false;
            if (group.generation.clumps != null)
                foreach (HairGenerationStage stage in group.generation.clumps) if (stage?.Id == id) return true;
            return false;
        }

        private static void AppendExtraCards(HairGroup group, HairEvaluationResult result, HairLodSettings lod, HairEvaluationOptions options)
        {
            string[] regions = null;
            int samples = lod != null ? lod.ResolveSampleCount(group.profile) : group.profile != null ? group.profile.SamplesPerCard : 12;
            if (options != null && options.previewSampleCount > 1) samples = Mathf.Min(samples, options.previewSampleCount);
            float fraction = lod != null ? lod.cardFraction : 1f;
            foreach (HairExtraCard extra in group.extraCards)
            {
                if (extra?.points == null || extra.points.Count < 2 || string.IsNullOrEmpty(extra.Id)) continue;
                int seed = extra.Seed;
                if (fraction < 1f && (fraction <= 0f || new HairDeterministicRandom(seed ^ 0x167312).Next01() > fraction)) continue;
                regions ??= group.atlasRegionIds?.ToArray() ?? Array.Empty<string>();
                HairEvaluatedCurve curve = result.RentCurve(extra.points.Count);
                curve.curveId = extra.Key; curve.parentGuideId = extra.parentGuideId; curve.groupId = group.Id;
                curve.rootAnchor = extra.rootAnchor; curve.generationStageId = extra.generationStageId;
                curve.clumpId = string.IsNullOrEmpty(extra.clumpId) ? curve.curveId : extra.clumpId;
                curve.clumpSeed = extra.clumpSeed; curve.seed = seed; curve.isChild = true; curve.childOrdinal = -1;
                curve.hairlineDistance = extra.hairlineDistance; curve.maskValue = extra.maskValue;
                curve.groupColor = group.color; curve.rootNormal = extra.rootNormal; curve.rootEmbedDepth = group.rootEmbedDepth;
                curve.cardLayers = group.cardLayers; curve.profile = group.profile; curve.atlas = group.atlas;
                curve.atlasRegionSelection = group.atlasRegionSelection; curve.atlasRegionIds = regions;
                curve.samplesPerCardOverride = samples; curve.tubeSidesOverride = lod?.maximumTubeSides ?? 12;
                curve.ribbonReduction = new HairRibbonReductionSettings { enabled = extra.ribbonReductionEnabled,
                    shapeError = extra.ribbonShapeError, facingError = extra.ribbonFacingError, maximumSamples = extra.ribbonMaximumSamples };
                curve.gatherClearance = extra.gatherClearance; curve.gatherFrameContinuity = extra.gatherFrameContinuity;
                curve.pinnedRegionId = string.IsNullOrEmpty(extra.stripRegionId) ? null : extra.stripRegionId;
                curve.layerOverride = extra.layerIndex;
                curve.editLift = float.IsFinite(extra.lift) ? extra.lift : 0f;
                curve.points.AddRange(extra.points);
                result.curves.Add(curve);
                result.childCurveCount++;
                result.extraCardCount++;
            }
        }

        private static void ApplyEdits(HairGroup group, HairEvaluationResult result, int firstCurve, HairEvaluationWorkspace workspace)
        {
            List<HairEvaluatedCurve> curves = result.curves;
            Dictionary<string, int> lookup = workspace != null ? workspace.cardEditLookup : new Dictionary<string, int>(StringComparer.Ordinal);
            lookup.Clear();
            for (int i = firstCurve; i < curves.Count; i++)
            {
                string key = curves[i].curveId;
                if (!string.IsNullOrEmpty(key)) lookup.TryAdd(key, i);
            }
            List<HairCardEdit> unmatched = null;
            float square = MatchTolerance * MatchTolerance;
            // Exact keys first, so a re-attached edit can never take a card another edit names.
            foreach (HairCardEdit edit in group.cardEdits)
            {
                if (edit == null || string.IsNullOrEmpty(edit.cardKey)) continue;
                if (lookup.TryGetValue(edit.cardKey, out int index) && curves[index].appliedEditKey == null &&
                    (!edit.rootRecorded || (curves[index].points[0].position - edit.rootPosition).sqrMagnitude <= square))
                {
                    ApplyEdit(curves[index], edit);
                    result.appliedCardEditCount++;
                }
                else (unmatched ??= workspace != null ? workspace.unmatchedCardEdits : new List<HairCardEdit>()).Add(edit);
            }
            if (unmatched != null)
            {
                foreach (HairCardEdit edit in unmatched)
                {
                    int best = -1; float bestSquare = square;
                    if (edit.rootRecorded && !edit.cardKey.StartsWith(HairExtraCard.KeyPrefix, StringComparison.Ordinal))
                        for (int i = firstCurve; i < curves.Count; i++)
                        {
                            HairEvaluatedCurve candidate = curves[i];
                            if (candidate.appliedEditKey != null || candidate.points.Count == 0 || !SameSource(edit.cardKey, candidate.curveId)) continue;
                            float distance = (candidate.points[0].position - edit.rootPosition).sqrMagnitude;
                            if (distance <= bestSquare) { bestSquare = distance; best = i; }
                        }
                    if (best >= 0)
                    {
                        ApplyEdit(curves[best], edit);
                        result.appliedCardEditCount++; result.rematchedCardEditCount++;
                    }
                    else result.orphanedCardEdits.Add(edit);
                }
                unmatched.Clear();
            }
            // Remove hidden cards in one pass; the editor still sees them in hiddenCards.
            int write = firstCurve;
            for (int read = firstCurve; read < curves.Count; read++)
            {
                HairEvaluatedCurve curve = curves[read];
                if (curve.cardHidden)
                {
                    result.hiddenCards.Add(curve);
                    if (curve.isChild) result.childCurveCount--; else result.guideCurveCount--;
                    continue;
                }
                curves[write++] = curve;
            }
            if (write < curves.Count) curves.RemoveRange(write, curves.Count - write);
            lookup.Clear();
        }

        /// <summary>Same population or guide: everything before the last ':' of the key.</summary>
        internal static bool SameSource(string a, string b)
        {
            if (a == null || b == null) return false;
            int ia = a.LastIndexOf(':'), ib = b.LastIndexOf(':');
            if (ia < 0 || ia != ib) return false;
            return string.CompareOrdinal(a, 0, b, 0, ia) == 0;
        }

        private static void ApplyEdit(HairEvaluatedCurve curve, HairCardEdit edit)
        {
            curve.appliedEditKey = edit.cardKey;
            if (edit.hidden) { curve.cardHidden = true; return; }
            if (!string.IsNullOrEmpty(edit.stripRegionId)) curve.pinnedRegionId = edit.stripRegionId;
            // Lift is applied to the finished card vertices, exactly like a card layer's lift.
            if (float.IsFinite(edit.lift)) curve.editLift += edit.lift;
            List<HairCurvePoint> points = curve.points;
            int count = points.Count;
            if (count < 2) return;
            bool shape = edit.HasShape;
            bool width = float.IsFinite(edit.widthScale) && edit.widthScale != 1f && edit.widthScale > 0f;
            bool twist = float.IsFinite(edit.twist) && edit.twist != 0f;
            if (!shape && !width && !twist) return;
            float total = 0f;
            for (int i = 1; i < count; i++) total += Vector3.Distance(points[i - 1].position, points[i].position);
            if (!(total > 1e-7f)) return;
            Vector3 a = Vector3.zero, b = Vector3.zero, c = Vector3.zero;
            if (shape) { a = edit.shapeOffsets[0]; b = edit.shapeOffsets[1]; c = edit.shapeOffsets[2]; }
            float distance = 0f;
            Vector3 previous = points[0].position;
            for (int i = 0; i < count; i++)
            {
                HairCurvePoint point = points[i];
                if (i > 0) { distance += Vector3.Distance(previous, point.position); previous = point.position; }
                float t = Mathf.Clamp01(distance / total);
                float ramp = Mathf.SmoothStep(0f, 1f, t / 0.25f);
                if (i > 0)
                {
                    if (shape) point.position += ShapeOffset(t, a, b, c);
                    if (twist) point.roll += edit.twist * ramp;
                }
                if (width)
                {
                    point.width *= edit.widthScale;
                    if (point.widthBaseline >= 0f) point.widthBaseline *= edit.widthScale;
                    point.profileScale *= edit.widthScale;
                }
                points[i] = point;
            }
        }

        /// <summary>Smooth offset along the card: zero (and flat) at the root, then through the
        /// three handle offsets at t = 1/3, 2/3 and 1 (cubic Hermite, Catmull-Rom tangents).</summary>
        public static Vector3 ShapeOffset(float t, Vector3 third, Vector3 twoThirds, Vector3 tip)
        {
            const float h = 1f / 3f;
            t = Mathf.Clamp01(t);
            Vector3 m1 = third / (2f * h), m2 = (tip - third) / (2f * h), m3 = (tip - twoThirds) / h;
            Vector3 p0, p1, t0, t1; float s;
            if (t < h) { s = t / h; p0 = Vector3.zero; p1 = third; t0 = Vector3.zero; t1 = m1; }
            else if (t < 2f * h) { s = (t - h) / h; p0 = third; p1 = twoThirds; t0 = m1; t1 = m2; }
            else { s = (t - 2f * h) / h; p0 = twoThirds; p1 = tip; t0 = m2; t1 = m3; }
            float s2 = s * s, s3 = s2 * s;
            return p0 * (2f * s3 - 3f * s2 + 1f) + t0 * (h * (s3 - 2f * s2 + s)) +
                   p1 * (-2f * s3 + 3f * s2) + t1 * (h * (s3 - s2));
        }

        // ---- Helpers for the editor and scripts ---------------------------------------------------

        /// <summary>The edit key to use for this evaluated card: the edit actually applied to it
        /// (which can differ after a re-attach), otherwise the card's own key.</summary>
        public static string EditKey(HairEvaluatedCurve curve) => curve == null ? null : curve.appliedEditKey ?? curve.curveId;

        public static bool IsExtraKey(string key) => key != null && key.StartsWith(HairExtraCard.KeyPrefix, StringComparison.Ordinal);

        public static HairCardEdit FindEdit(HairGroup group, string key)
        {
            if (group?.cardEdits == null || string.IsNullOrEmpty(key)) return null;
            foreach (HairCardEdit edit in group.cardEdits) if (edit != null && edit.cardKey == key) return edit;
            return null;
        }

        public static HairExtraCard FindExtraCard(HairGroup group, string key)
        {
            if (group?.extraCards == null || !IsExtraKey(key)) return null;
            foreach (HairExtraCard card in group.extraCards) if (card != null && card.Key == key) return card;
            return null;
        }

        /// <summary>Orphaned edits of <paramref name="group"/> in this evaluation (no allocation).</summary>
        public static int CountOrphans(HairEvaluationResult result, HairGroup group)
        {
            if (result == null || group?.cardEdits == null) return 0;
            int count = 0;
            foreach (HairCardEdit orphan in result.orphanedCardEdits)
                foreach (HairCardEdit edit in group.cardEdits)
                    if (ReferenceEquals(edit, orphan)) { count++; break; }
            return count;
        }

        /// <summary>The atlas UV set the mesh builder picks for this card.</summary>
        public static string ResolveRegionId(HairEvaluatedCurve curve)
        {
            if (curve == null) return null;
            return HairCardMeshGenerator.SelectRegion(curve, HairCardMeshGenerator.PickLayer(curve), new List<string>())?.Id;
        }

        /// <summary>Index of the card layer the mesh builder picks for this card, or -1 without layers.</summary>
        public static int ResolveLayerIndex(HairEvaluatedCurve curve)
        {
            HairCardLayer layer = curve != null ? HairCardMeshGenerator.PickLayer(curve) : null;
            return layer != null && curve.cardLayers != null ? curve.cardLayers.IndexOf(layer) : -1;
        }

        /// <summary>A new extra card with the final shape of <paramref name="source"/>, moved by
        /// <paramref name="offset"/>. Its layer and UV set are fixed to the source card's, so it looks the same.</summary>
        public static HairExtraCard CreateExtraCard(HairEvaluatedCurve source, Vector3 offset)
        {
            if (source == null || source.points.Count < 2) return null;
            var card = new HairExtraCard();
            CopyCardSettings(source, card);
            card.layerIndex = ResolveLayerIndex(source);
            card.stripRegionId = ResolveRegionId(source);
            foreach (HairCurvePoint point in source.points)
            {
                HairCurvePoint moved = point; moved.position += offset;
                card.points.Add(moved);
            }
            card.EnsureIntegrity();
            return card;
        }

        /// <summary>A new extra card between the final shapes of <paramref name="a"/> and
        /// <paramref name="b"/> (fraction 0 = a, 1 = b). Roots, points and widths are interpolated
        /// by arc length; the layer follows <paramref name="a"/> and the UV set is automatic.</summary>
        public static HairExtraCard CreateBetween(HairEvaluatedCurve a, HairEvaluatedCurve b, float fraction)
        {
            if (a == null || b == null || a.points.Count < 2 || b.points.Count < 2) return null;
            fraction = Mathf.Clamp01(fraction);
            int count = Mathf.Clamp(Mathf.Max(a.points.Count, b.points.Count), 2, 256);
            List<HairCurvePoint> sa = HairCurveUtility.Resample(a.points, count), sb = HairCurveUtility.Resample(b.points, count);
            var card = new HairExtraCard();
            CopyCardSettings(fraction <= 0.5f ? a : b, card);
            card.layerIndex = ResolveLayerIndex(a);
            Vector3 normal = Vector3.Slerp(a.rootNormal.normalized, b.rootNormal.normalized, fraction);
            card.rootNormal = normal.sqrMagnitude > 1e-12f ? normal.normalized : a.rootNormal;
            card.hairlineDistance = Mathf.Lerp(a.hairlineDistance, b.hairlineDistance, fraction);
            card.maskValue = Mathf.Lerp(a.maskValue, b.maskValue, fraction);
            card.lift = Mathf.Lerp(a.editLift, b.editLift, fraction);
            card.stripRegionId = null;
            for (int i = 0; i < count; i++)
            {
                HairCurvePoint pa = sa[i], pb = sb[i];
                var point = new HairCurvePoint(Vector3.Lerp(pa.position, pb.position, fraction),
                    Mathf.Lerp(pa.width, pb.width, fraction), Mathf.LerpAngle(pa.roll, pb.roll, fraction),
                    pa.widthBaseline >= 0f && pb.widthBaseline >= 0f ? Mathf.Lerp(pa.widthBaseline, pb.widthBaseline, fraction) : -1f,
                    Mathf.Lerp(pa.profileScale, pb.profileScale, fraction), Mathf.Lerp(pa.stiffness, pb.stiffness, fraction),
                    Mathf.Lerp(pa.freeze, pb.freeze, fraction));
                float facingWeight = Mathf.Lerp(pa.facingWeight, pb.facingWeight, fraction);
                if (facingWeight > 0f)
                {
                    Vector3 facing = Vector3.Lerp(pa.facingNormal * pa.facingWeight, pb.facingNormal * pb.facingWeight, fraction);
                    point.facingNormal = facing.sqrMagnitude > 1e-12f ? facing.normalized : Vector3.zero;
                    point.facingWeight = point.facingNormal.sqrMagnitude > 0f ? facingWeight : 0f;
                }
                card.points.Add(point);
            }
            card.EnsureIntegrity();
            return card;
        }

        /// <summary>Moves the whole card so its root sits on the closest point of the surface and
        /// takes that point's normal and surface anchor. Returns false (card unchanged) when there is
        /// no surface or the closest point is further than <paramref name="maximumDistance"/>.</summary>
        public static bool ProjectRootToSurface(HairExtraCard card, Mesh sourceMesh, HairMeshRaycaster surface,
            string sourceMeshId, float maximumDistance = 0.02f)
        {
            if (card?.points == null || card.points.Count == 0 || surface == null || sourceMesh == null) return false;
            Vector3 root = card.points[0].position;
            if (!surface.ClosestPoint(root, out HairMeshRaycastHit hit, maximumDistance)) return false;
            Vector3 delta = hit.Point - root;
            for (int i = 0; i < card.points.Count; i++)
            {
                HairCurvePoint point = card.points[i]; point.position += delta; card.points[i] = point;
            }
            card.rootNormal = hit.Normal.sqrMagnitude > 1e-12f ? hit.Normal.normalized : card.rootNormal;
            int triangle = hit.TriangleIndex;
            for (int submesh = 0; submesh < sourceMesh.subMeshCount; submesh++)
            {
                int triangles = (int)(sourceMesh.GetIndexCount(submesh) / 3);
                if (triangle < triangles)
                {
                    card.rootAnchor = HairSurfaceAnchor.Create(sourceMeshId, submesh, triangle, hit.Barycentric, 0f, hit.Point, card.rootNormal);
                    break;
                }
                triangle -= triangles;
            }
            return true;
        }

        private static void CopyCardSettings(HairEvaluatedCurve source, HairExtraCard card)
        {
            card.rootNormal = source.rootNormal;
            card.rootAnchor = source.rootAnchor;
            card.parentGuideId = source.parentGuideId;
            card.generationStageId = source.generationStageId;
            card.clumpId = source.clumpId;
            card.clumpSeed = source.clumpSeed;
            card.hairlineDistance = source.hairlineDistance;
            card.maskValue = source.maskValue;
            card.lift = source.editLift;
            card.gatherClearance = source.gatherClearance;
            card.gatherFrameContinuity = source.gatherFrameContinuity;
            card.ribbonReductionEnabled = source.ribbonReduction.enabled;
            card.ribbonShapeError = source.ribbonReduction.shapeError;
            card.ribbonFacingError = source.ribbonReduction.facingError;
            card.ribbonMaximumSamples = source.ribbonReduction.maximumSamples;
        }
    }
}
