using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    /// <summary>
    /// Undoable changes to single cards (<see cref="HairGroup.cardEdits"/>, <see cref="HairGroup.extraCards"/>).
    /// Every method records the groom and commits; none needs a stage window, so tests call them directly.
    /// Cards are named by their evaluated curve, whose key and root are taken from that curve.
    /// </summary>
    internal static class HairCardEditCommands
    {
        internal const HairPreviewChange Change = HairPreviewChange.Evaluation | HairPreviewChange.Geometry;
        internal const float DuplicateOffset = 0.004f;

        internal static bool CanEdit(HairGroomAsset groom, HairGroup group) =>
            groom != null && group != null && !group.locked && groom.Groups.Contains(group);

        /// <summary>Find or create the edit for <paramref name="curve"/>, change it and commit. An edit
        /// that was re-attached by root moves to the card's current key. An edit left empty is removed.</summary>
        internal static HairCardEdit Edit(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve, string undoName,
            Action<HairCardEdit> change, bool commit = true)
        {
            if (!CanEdit(groom, group) || curve == null || string.IsNullOrEmpty(curve.curveId) || curve.points.Count == 0 || change == null) return null;
            Undo.RecordObject(groom, undoName);
            HairCardEdit edit = HairCardEdits.FindEdit(group, HairCardEdits.EditKey(curve));
            if (edit != null && edit.cardKey != curve.curveId)
            {
                // A stale edit for the card's own key would now be ambiguous; the applied one wins.
                HairCardEdit stale = HairCardEdits.FindEdit(group, curve.curveId);
                if (stale != null) group.cardEdits.Remove(stale);
            }
            if (edit == null) { edit = new HairCardEdit(); group.cardEdits.Add(edit); }
            edit.cardKey = curve.curveId;
            edit.rootPosition = curve.points[0].position;
            edit.rootRecorded = true;
            change(edit);
            edit.EnsureIntegrity();
            if (edit.IsEmpty) group.cardEdits.Remove(edit);
            if (commit) HairGroomCommands.Commit(groom, Change);
            else { EditorUtility.SetDirty(groom); HairCardStage.ActiveStage?.QueuePreviewChange(Change, true); }
            return edit;
        }

        internal static HairCardEdit SetHidden(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve, bool hidden) =>
            Edit(groom, group, curve, hidden ? "Hide Hair Card" : "Show Hair Card", edit => edit.hidden = hidden);

        internal static HairCardEdit SetWidthScale(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve, float scale) =>
            Edit(groom, group, curve, "Hair Card Width", edit => edit.widthScale = scale);

        internal static HairCardEdit SetTwist(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve, float degrees) =>
            Edit(groom, group, curve, "Hair Card Twist", edit => edit.twist = degrees);

        internal static HairCardEdit SetLift(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve, float meters) =>
            Edit(groom, group, curve, "Hair Card Lift", edit => edit.lift = meters);

        /// <summary>Pin a UV set; null or empty returns the card to automatic. An added card keeps its pin on itself.</summary>
        internal static void SetStrip(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve, string regionId)
        {
            HairExtraCard extra = HairCardEdits.FindExtraCard(group, curve?.curveId);
            if (extra != null)
            {
                if (!CanEdit(groom, group)) return;
                Undo.RecordObject(groom, "Hair Card UV Set");
                extra.stripRegionId = string.IsNullOrEmpty(regionId) ? null : regionId;
                HairCardEdit edit = HairCardEdits.FindEdit(group, HairCardEdits.EditKey(curve));
                if (edit != null) { edit.stripRegionId = null; if (edit.IsEmpty) group.cardEdits.Remove(edit); }
                HairGroomCommands.Commit(groom, Change);
                return;
            }
            Edit(groom, group, curve, "Hair Card UV Set", edit => edit.stripRegionId = string.IsNullOrEmpty(regionId) ? null : regionId);
        }

        internal static HairCardEdit SetShapeOffset(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve, int handle,
            Vector3 offset, bool commit = true)
        {
            if (handle < 0 || handle >= HairCardEdit.ShapeHandleCount || !float.IsFinite(offset.sqrMagnitude)) return null;
            return Edit(groom, group, curve, "Reshape Hair Card", edit =>
            {
                edit.EnsureIntegrity();
                edit.shapeOffsets[handle] = offset;
            }, commit);
        }

        internal static void ResetShape(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve) =>
            Edit(groom, group, curve, "Reset Hair Card Shape", edit => edit.shapeOffsets = new Vector3[HairCardEdit.ShapeHandleCount]);

        /// <summary>Remove every edit of this card (an added card keeps existing; use Delete for that).</summary>
        internal static bool ResetCard(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve)
        {
            if (!CanEdit(groom, group) || curve == null) return false;
            HairCardEdit edit = HairCardEdits.FindEdit(group, HairCardEdits.EditKey(curve));
            HairCardEdit own = HairCardEdits.FindEdit(group, curve.curveId);
            if (edit == null && own == null) return false;
            Undo.RecordObject(groom, "Reset Hair Card");
            if (edit != null) group.cardEdits.Remove(edit);
            if (own != null) group.cardEdits.Remove(own);
            HairGroomCommands.Commit(groom, Change);
            return true;
        }

        /// <summary>Add a copy of the card's final shape a few millimetres to the side, root put back on the scalp.</summary>
        internal static HairExtraCard Duplicate(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve)
        {
            if (!CanEdit(groom, group) || curve == null || curve.points.Count < 2) return null;
            Vector3 tangent = HairCurveUtility.CalculateTangent(curve.points, 0);
            Vector3 side = Vector3.Cross(tangent, curve.rootNormal);
            if (side.sqrMagnitude < 1e-10f) side = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.right);
            HairExtraCard card = HairCardEdits.CreateExtraCard(curve, side.normalized * DuplicateOffset);
            if (card == null) return null;
            ProjectRoot(groom, card, null);
            Undo.RecordObject(groom, "Duplicate Hair Card");
            group.extraCards.Add(card);
            HairGroomCommands.Commit(groom, Change);
            return card;
        }

        /// <summary>Add <paramref name="count"/> cards evenly between the final shapes of two cards.</summary>
        internal static List<HairExtraCard> FillBetween(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve a,
            HairEvaluatedCurve b, int count)
        {
            var added = new List<HairExtraCard>();
            if (!CanEdit(groom, group) || a == null || b == null || ReferenceEquals(a, b)) return added;
            count = Mathf.Clamp(count, 1, 8);
            HairMeshRaycaster surface = null;
            for (int i = 1; i <= count; i++)
            {
                HairExtraCard card = HairCardEdits.CreateBetween(a, b, i / (count + 1f));
                if (card == null) continue;
                surface = ProjectRoot(groom, card, surface);
                added.Add(card);
            }
            if (added.Count == 0) return added;
            Undo.RecordObject(groom, "Fill Between Hair Cards");
            group.extraCards.AddRange(added);
            HairGroomCommands.Commit(groom, Change);
            return added;
        }

        private static HairMeshRaycaster ProjectRoot(HairGroomAsset groom, HairExtraCard card, HairMeshRaycaster surface)
        {
            Mesh mesh = groom.SourceMesh;
            if (mesh == null || !mesh.isReadable) return surface;
            surface ??= new HairMeshRaycaster(mesh);
            HairCardEdits.ProjectRootToSurface(card, mesh, surface, groom.SourceMeshId);
            return surface;
        }

        internal static bool DeleteExtraCard(HairGroomAsset groom, HairGroup group, string key)
        {
            HairExtraCard card = HairCardEdits.FindExtraCard(group, key);
            if (!CanEdit(groom, group) || card == null) return false;
            Undo.RecordObject(groom, "Delete Hair Card");
            group.extraCards.Remove(card);
            group.cardEdits.RemoveAll(edit => edit != null && edit.cardKey == key);
            HairGroomCommands.Commit(groom, Change);
            return true;
        }

        /// <summary>Full LOD 0 evaluation (no preview limits), as the bake sees it. Orphans are only
        /// decided from this, never from a draft or isolated preview.</summary>
        internal static HairEvaluationResult EvaluateFinal(HairGroomAsset groom) =>
            groom == null ? null : HairGroomEvaluator.Evaluate(groom, new HairEvaluationOptions
            {
                lodLevel = 0, includeChildren = true, includeGuideCards = true, includeHiddenGroups = true,
                applyConstraints = true, applyModifiers = true, applySculptLayers = true
            });

        /// <summary>Remove the edits whose card no longer exists. <paramref name="group"/> null means every group.</summary>
        internal static int RemoveOrphanedEdits(HairGroomAsset groom, HairGroup group = null)
        {
            if (groom == null) return 0;
            HairEvaluationResult final = EvaluateFinal(groom);
            var orphans = new HashSet<HairCardEdit>(final.orphanedCardEdits);
            if (orphans.Count == 0) return 0;
            int removed = 0;
            Undo.RecordObject(groom, "Remove Orphaned Hair Card Edits");
            foreach (HairGroup candidate in groom.Groups)
            {
                if (candidate == null || candidate.locked || (group != null && candidate != group)) continue;
                removed += candidate.cardEdits.RemoveAll(orphans.Contains);
            }
            if (removed > 0) HairGroomCommands.Commit(groom, Change);
            return removed;
        }

        /// <summary>Remove every card edit and added card. <paramref name="group"/> null means every group.</summary>
        internal static int ClearAll(HairGroomAsset groom, HairGroup group = null)
        {
            if (groom == null) return 0;
            int count = 0;
            foreach (HairGroup candidate in groom.Groups)
                if (candidate != null && !candidate.locked && (group == null || candidate == group))
                    count += candidate.cardEdits.Count + candidate.extraCards.Count;
            if (count == 0) return 0;
            Undo.RecordObject(groom, "Clear Hair Card Edits");
            foreach (HairGroup candidate in groom.Groups)
                if (candidate != null && !candidate.locked && (group == null || candidate == group))
                { candidate.cardEdits.Clear(); candidate.extraCards.Clear(); }
            HairGroomCommands.Commit(groom, Change);
            return count;
        }

        /// <summary>The card with this key in a full evaluation, for commands that store a final shape.</summary>
        internal static HairEvaluatedCurve FindCard(HairEvaluationResult result, string groupId, string key, out bool hidden)
        {
            hidden = false;
            if (result == null || string.IsNullOrEmpty(key)) return null;
            foreach (HairEvaluatedCurve curve in result.curves)
                if (curve.curveId == key && curve.groupId == groupId) return curve;
            foreach (HairEvaluatedCurve curve in result.hiddenCards)
                if (curve.curveId == key && curve.groupId == groupId) { hidden = true; return curve; }
            return null;
        }
    }
}
