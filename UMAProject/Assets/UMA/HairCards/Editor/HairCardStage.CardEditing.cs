using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    /// <summary>One selected card: its group and its evaluated key (<see cref="HairEvaluatedCurve.curveId"/>).</summary>
    internal readonly struct HairCardSelection
    {
        internal readonly string GroupId;
        internal readonly string Key;
        internal HairCardSelection(string groupId, string key) { GroupId = groupId; Key = key; }
    }

    /// <summary>The Cards tool: pick single cards in the Scene view, reshape them with three handles,
    /// and edit them in Hair Properties. All changes go through <see cref="HairCardEditCommands"/>.</summary>
    public sealed partial class HairCardStage
    {
        private const float HiddenPickPixels = 10f;
        private readonly List<HairCardSelection> cardSelection = new List<HairCardSelection>(2);
        private readonly int[] cardSelectionIndex = { -1, -1 };
        private bool showHiddenCards;
        internal int fillBetweenCount = 1;
        private Vector3[] cardLineBuffer = new Vector3[32];
        private readonly int[] cardHandleIds = new int[HairCardEdit.ShapeHandleCount];
        private int cardDragHandle = -1;
        private Vector3 cardDragStartPosition, cardDragStartOffset;
        private int cardDragUndoGroup = -1;

        internal IReadOnlyList<HairCardSelection> SelectedCards => cardSelection;

        /// <summary>Draw cards removed with Hide card as faint lines, so they can be picked and shown again.</summary>
        internal bool ShowHiddenCards
        {
            get => showHiddenCards;
            set { if (showHiddenCards == value) return; showHiddenCards = value; RepaintAll(); }
        }

        internal void SelectCard(string groupId, string key, bool add)
        {
            if (string.IsNullOrEmpty(key)) return;
            var entry = new HairCardSelection(groupId, key);
            int existing = cardSelection.FindIndex(item => item.Key == key && item.GroupId == groupId);
            if (add && existing >= 0) { cardSelection.RemoveAt(existing); ResetCardSelectionCache(); RepaintAll(); return; }
            if (!add) cardSelection.Clear();
            else if (cardSelection.Count >= 2) cardSelection.RemoveAt(1);
            cardSelection.Add(entry);
            ResetCardSelectionCache();
            if (!string.IsNullOrEmpty(groupId) && groupId != activeGroupId) SetActiveGroup(groupId);
            actionStatus = cardSelection.Count == 2 ? "Two cards selected. Use Fill between in Hair Properties." :
                $"Card selected: {groom?.FindGroup(groupId)?.name}. Drag its handles, or edit it in Hair Properties.";
            RepaintAll();
        }

        internal void ClearCardSelection()
        {
            EndCardDrag(false);
            if (cardSelection.Count == 0) return;
            cardSelection.Clear();
            ResetCardSelectionCache();
            RepaintAll();
        }

        private void ResetCardSelectionCache() { cardSelectionIndex[0] = cardSelectionIndex[1] = -1; }

        /// <summary>The evaluated (unposed, source-space) card for a selection, from the preview result.
        /// Hidden cards come from <see cref="HairEvaluationResult.hiddenCards"/>. Cached by index; no allocation.</summary>
        internal HairEvaluatedCurve FindSelectedCard(int slot, out bool hidden)
        {
            hidden = false;
            if (slot < 0 || slot >= cardSelection.Count || evaluation == null) return null;
            HairCardSelection entry = cardSelection[slot];
            int cached = cardSelectionIndex[slot];
            int visibleCount = evaluation.curves.Count;
            HairEvaluatedCurve curve = cached >= 0 && cached < visibleCount ? evaluation.curves[cached] :
                cached >= visibleCount && cached - visibleCount < evaluation.hiddenCards.Count ? evaluation.hiddenCards[cached - visibleCount] : null;
            if (curve != null && curve.curveId == entry.Key && curve.groupId == entry.GroupId)
            { hidden = cached >= visibleCount; return curve; }
            for (int i = 0; i < evaluation.curves.Count; i++)
            {
                curve = evaluation.curves[i];
                if (curve.curveId == entry.Key && curve.groupId == entry.GroupId) { cardSelectionIndex[slot] = i; return curve; }
            }
            for (int i = 0; i < evaluation.hiddenCards.Count; i++)
            {
                curve = evaluation.hiddenCards[i];
                if (curve.curveId == entry.Key && curve.groupId == entry.GroupId)
                { cardSelectionIndex[slot] = visibleCount + i; hidden = true; return curve; }
            }
            cardSelectionIndex[slot] = -1;
            return null;
        }

        private Matrix4x4 CardDisplayMatrix(HairEvaluatedCurve curve) =>
            authoringPose?.IsActive == true ? SourceToStageMatrix * authoringPose.MatrixForCurve(groom, curve) : SourceToStageMatrix;

        private int FillCardLine(HairEvaluatedCurve curve)
        {
            int count = curve.points.Count;
            if (cardLineBuffer.Length < count) cardLineBuffer = new Vector3[Mathf.NextPowerOfTwo(count)];
            for (int i = 0; i < count; i++) cardLineBuffer[i] = curve.points[i].position;
            return count;
        }

        private Vector3 CardHandlePosition(int count, int handle)
        {
            // Index parameter: generated points are evenly spaced along the unedited card, so this
            // is where the edit's control sits on the edited card.
            float control = HairCardEdit.HandleT(handle) * (count - 1f);
            int left = Mathf.Min(Mathf.FloorToInt(control), count - 1), right = Mathf.Min(left + 1, count - 1);
            return Vector3.LerpUnclamped(cardLineBuffer[left], cardLineBuffer[right], control - left);
        }

        /// <summary>Scene drawing for the Cards tool: hidden cards, the selection and the shape handles.</summary>
        private void DrawCardEditOverlays()
        {
            if (sceneTool != HairSceneTool.EditCards || groom == null) return;
            for (int i = 0; i < cardHandleIds.Length; i++) cardHandleIds[i] = GUIUtility.GetControlID(FocusType.Passive);
            if (evaluation == null) return;
            Matrix4x4 previous = Handles.matrix;
            try
            {
                if (showHiddenCards && Event.current.type == EventType.Repaint)
                {
                    Handles.color = new Color(1f, 0.35f, 0.35f, 0.45f);
                    foreach (HairEvaluatedCurve hidden in evaluation.hiddenCards)
                    {
                        if (hidden.points.Count < 2) continue;
                        Handles.matrix = CardDisplayMatrix(hidden);
                        Handles.DrawAAPolyLine(2f, FillCardLine(hidden), cardLineBuffer);
                    }
                }
                for (int slot = 0; slot < cardSelection.Count; slot++)
                {
                    HairEvaluatedCurve curve = FindSelectedCard(slot, out bool hidden);
                    if (curve == null || curve.points.Count < 2) continue;
                    Handles.matrix = CardDisplayMatrix(curve);
                    int count = FillCardLine(curve);
                    if (Event.current.type == EventType.Repaint)
                    {
                        Handles.color = hidden ? new Color(1f, 0.4f, 0.4f, 1f) : slot == 0 ? new Color(1f, 0.85f, 0.1f, 1f) : new Color(0.3f, 0.9f, 1f, 1f);
                        Handles.DrawAAPolyLine(5f, count, cardLineBuffer);
                        Handles.DrawWireDisc(cardLineBuffer[0], curve.rootNormal, HandleUtility.GetHandleSize(cardLineBuffer[0]) * 0.05f);
                    }
                    HairGroup group = groom.FindGroup(curve.groupId);
                    if (slot == 0 && cardSelection.Count == 1 && !hidden && HairCardEditCommands.CanEdit(groom, group))
                        DrawCardShapeHandles(group, curve, count);
                }
            }
            finally { Handles.matrix = previous; }
            if (cardDragHandle >= 0 && GUIUtility.hotControl != cardHandleIds[cardDragHandle]) EndCardDrag(true);
        }

        private void DrawCardShapeHandles(HairGroup group, HairEvaluatedCurve curve, int count)
        {
            HairCardEdit edit = HairCardEdits.FindEdit(group, HairCardEdits.EditKey(curve));
            for (int handle = 0; handle < HairCardEdit.ShapeHandleCount; handle++)
            {
                Vector3 position = CardHandlePosition(count, handle);
                float size = HandleUtility.GetHandleSize(position) * 0.07f;
                Handles.color = handle == HairCardEdit.ShapeHandleCount - 1 ? new Color(1f, 0.6f, 0.1f, 1f) : new Color(1f, 0.9f, 0.2f, 1f);
                int id = cardHandleIds[handle];
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.FreeMoveHandle(id, position, size, Vector3.zero, Handles.SphereHandleCap);
                if (GUIUtility.hotControl == id && cardDragHandle != handle)
                {
                    EndCardDrag(true);
                    cardDragHandle = handle;
                    cardDragStartPosition = position;
                    cardDragStartOffset = edit?.shapeOffsets != null && handle < edit.shapeOffsets.Length ? edit.shapeOffsets[handle] : Vector3.zero;
                    Undo.IncrementCurrentGroup();
                    Undo.SetCurrentGroupName("Reshape Hair Card");
                    cardDragUndoGroup = Undo.GetCurrentGroup();
                }
                if (!EditorGUI.EndChangeCheck() || cardDragHandle != handle) continue;
                // Handles.matrix is source-to-pose: the delta is already in unposed source space.
                Vector3 offset = cardDragStartOffset + (moved - cardDragStartPosition);
                HairCardEditCommands.SetShapeOffset(groom, group, curve, handle, offset, false);
                actionStatus = "Reshaping card. Release to finish; Undo restores the whole drag.";
            }
        }

        private void EndCardDrag(bool commit)
        {
            if (cardDragHandle < 0) return;
            cardDragHandle = -1;
            if (cardDragUndoGroup >= 0) Undo.CollapseUndoOperations(cardDragUndoGroup);
            cardDragUndoGroup = -1;
            if (commit && groom != null) HairGroomCommands.Commit(groom, HairCardEditCommands.Change);
        }

        /// <summary>Scene input for the Cards tool. Returns true when the event belongs to it.</summary>
        private bool HandleCardEditInput(Event current)
        {
            if (sceneTool != HairSceneTool.EditCards) return false;
            if (current.type == EventType.KeyDown && (current.keyCode == KeyCode.Delete || current.keyCode == KeyCode.Backspace) &&
                cardSelection.Count == 1 && !EditorGUIUtility.editingTextField)
            {
                HairEvaluatedCurve curve = FindSelectedCard(0, out bool hidden);
                HairGroup group = groom?.FindGroup(cardSelection[0].GroupId);
                if (curve != null && HairCardEdits.FindExtraCard(group, curve.curveId) != null)
                { if (HairCardEditCommands.DeleteExtraCard(groom, group, curve.curveId)) ClearCardSelection(); }
                else if (curve != null && !hidden) HairCardEditCommands.SetHidden(groom, group, curve, true);
                current.Use();
                return true;
            }
            if (current.type != EventType.MouseDown || current.button != 0) return true;
            if (!IsCardPreviewMode(EffectivePreviewMode))
            {
                actionStatus = "Card editing picks cards in the Cards preview. Choose Cards as the preview mode.";
                current.Use(); RepaintAll(); return true;
            }
            Ray ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);
            if (TryPickEditableCard(ray, current.mousePosition, out string groupId, out string key)) SelectCard(groupId, key, current.shift);
            else if (!current.shift) { ClearCardSelection(); actionStatus = "No card under the cursor. Selection cleared."; }
            current.Use();
            return true;
        }

        private bool TryPickEditableCard(Ray ray, Vector2 mouse, out string groupId, out string key)
        {
            groupId = key = null;
            if (meshBuild?.mesh != null && meshBuild.cards.Count > 0)
            {
                cardRaycaster ??= new HairMeshRaycaster(meshBuild.mesh);
                Ray posed = WorldToPosedRay(ray);
                if (cardRaycaster.Raycast(posed, out HairMeshRaycastHit hit) &&
                    !(surfaceRaycaster != null && surfaceRaycaster.Raycast(posed, out HairMeshRaycastHit surface) && surface.Distance < hit.Distance - 0.0005f))
                {
                    HairCardSpan span = CardAtTriangle(hit.TriangleIndex);
                    if (span?.curve != null) { groupId = span.curve.groupId; key = span.curve.curveId; return true; }
                }
            }
            if (!showHiddenCards || evaluation == null) return false;
            float best = HiddenPickPixels;
            foreach (HairEvaluatedCurve hidden in evaluation.hiddenCards)
            {
                int count = FillCardLine(hidden);
                Matrix4x4 matrix = CardDisplayMatrix(hidden);
                Vector2 previous = HandleUtility.WorldToGUIPoint(matrix.MultiplyPoint3x4(cardLineBuffer[0]));
                for (int i = 1; i < count; i++)
                {
                    Vector2 next = HandleUtility.WorldToGUIPoint(matrix.MultiplyPoint3x4(cardLineBuffer[i]));
                    float distance = HandleUtility.DistancePointToLineSegment(mouse, previous, next);
                    if (distance < best) { best = distance; groupId = hidden.groupId; key = hidden.curveId; }
                    previous = next;
                }
            }
            return key != null;
        }
    }

    /// <summary>The Cards tool's section at the top of Hair Properties.</summary>
    internal static class HairCardEditPanel
    {
        private const string IdentityTooltip =
            "Generated cards are found by their population and root number (or guide and child number). " +
            "Changing generation (count, seed, spacing, painted density, a preset) can renumber the roots. " +
            "The edit also stores the card root: when the numbered card has moved more than 2 mm, the edit re-attaches " +
            "to the nearest card of the same population within 2 mm, otherwise it is orphaned (kept, not applied).";
        private const string OrphanTooltip =
            "Edits whose card is not in the current preview. Draft quality, LOD levels above 0 or isolated guides can hide cards, " +
            "so Remove orphaned edits checks the full groom first and only removes edits that are orphaned there too.";

        internal static void Draw(HairCardStage stage)
        {
            HairGroomAsset groom = stage?.Groom;
            if (groom == null) return;
            EditorGUILayout.LabelField("Edit Cards", EditorStyles.boldLabel);
            IReadOnlyList<HairCardSelection> selection = stage.SelectedCards;
            if (stage.PreviewMode != HairPreviewMode.Cards && stage.PreviewMode != HairPreviewMode.CardGroups && stage.PreviewMode != HairPreviewMode.Wireframe)
                EditorGUILayout.HelpBox("Cards are picked in a card preview. Choose Cards as the preview mode.", MessageType.Info);
            if (selection.Count == 0)
                EditorGUILayout.HelpBox("Click a card in the Scene view to select it. Shift-click a second card to fill between two cards. Esc clears.", MessageType.None);
            else if (selection.Count == 1) DrawSingle(stage, groom);
            else DrawPair(stage, groom);
            EditorGUILayout.Space(4f);
            DrawFooter(stage, groom);
            EditorGUILayout.Space(8f);
        }

        private static void DrawSingle(HairCardStage stage, HairGroomAsset groom)
        {
            HairEvaluatedCurve curve = stage.FindSelectedCard(0, out bool hidden);
            HairGroup group = groom.FindGroup(stage.SelectedCards[0].GroupId);
            if (curve == null || group == null)
            { EditorGUILayout.HelpBox("The selected card is not in the current preview. It may be rebuilding, or generation no longer makes it.", MessageType.Warning); return; }
            HairExtraCard extra = HairCardEdits.FindExtraCard(group, curve.curveId);
            HairCardEdit edit = HairCardEdits.FindEdit(group, HairCardEdits.EditKey(curve));
            EditorGUILayout.LabelField(new GUIContent((extra != null ? "Added card" : "Generated card") + " in " + group.name +
                (hidden ? " (hidden)" : string.Empty), IdentityTooltip), EditorStyles.miniBoldLabel);
            if (group.locked) EditorGUILayout.HelpBox("This group is locked. Unlock it to edit its cards.", MessageType.Info);
            using (new EditorGUI.DisabledScope(!HairCardEditCommands.CanEdit(groom, group)))
            {
                if (extra == null)
                {
                    bool hide = EditorGUILayout.Toggle(new GUIContent("Hide card", "Remove this card from the hair. Turn on Show hidden cards to pick it again."), hidden);
                    if (hide != hidden) HairCardEditCommands.SetHidden(groom, group, curve, hide);
                }
                using (new EditorGUI.DisabledScope(hidden))
                {
                    float width = edit?.widthScale ?? 1f;
                    float nextWidth = EditorGUILayout.Slider(new GUIContent("Width ×", "Multiplies this card's width."), width, 0.05f, 4f);
                    if (!Mathf.Approximately(nextWidth, width)) HairCardEditCommands.SetWidthScale(groom, group, curve, nextWidth);
                    float twist = edit?.twist ?? 0f;
                    float nextTwist = EditorGUILayout.Slider(new GUIContent("Twist", "Extra roll around the card's length, in degrees. Fades in over the first quarter so the root stays on the scalp."), twist, -180f, 180f);
                    if (!Mathf.Approximately(nextTwist, twist)) HairCardEditCommands.SetTwist(groom, group, curve, nextTwist);
                    float lift = (edit?.lift ?? 0f) * 1000f;
                    float nextLift = EditorGUILayout.Slider(new GUIContent("Lift (mm)", "Moves the card outward from the head, like a card layer's lift. Fades in over the first quarter so the root stays on the scalp."), lift, -10f, 30f);
                    if (!Mathf.Approximately(nextLift, lift)) HairCardEditCommands.SetLift(groom, group, curve, nextLift / 1000f);
                    DrawStripPopup(groom, group, curve, extra, edit);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(new GUIContent("Shape", "Drag the three handles in the Scene view (one third, two thirds and the tip). The root stays on the scalp."),
                            new GUIContent(edit != null && edit.HasShape ? "Reshaped" : "Drag the handles in the Scene view"));
                        using (new EditorGUI.DisabledScope(edit == null || !edit.HasShape))
                            if (GUILayout.Button("Reset shape", EditorStyles.miniButton, GUILayout.Width(80f))) HairCardEditCommands.ResetShape(groom, group, curve);
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(edit == null))
                        if (GUILayout.Button(new GUIContent("Reset this card", "Remove every change made to this card."))) HairCardEditCommands.ResetCard(groom, group, curve);
                    if (GUILayout.Button(new GUIContent("Duplicate", "Add a copy of this card a few millimeters to the side, with its root on the scalp.")))
                    {
                        HairExtraCard copy = HairCardEditCommands.Duplicate(groom, group, curve);
                        if (copy != null) stage.SelectCard(group.Id, copy.Key, false);
                        GUIUtility.ExitGUI();
                    }
                    if (extra != null && GUILayout.Button(new GUIContent("Delete card", "Remove this added card.")))
                    {
                        if (HairCardEditCommands.DeleteExtraCard(groom, group, curve.curveId)) stage.ClearCardSelection();
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }

        private static void DrawStripPopup(HairGroomAsset groom, HairGroup group, HairEvaluatedCurve curve, HairExtraCard extra, HairCardEdit edit)
        {
            HairAtlasProfileAsset atlas = group.atlas;
            if (atlas?.regions == null || atlas.regions.Count == 0) return;
            string current = extra != null ? (string.IsNullOrEmpty(edit?.stripRegionId) ? extra.stripRegionId : edit.stripRegionId) : edit?.stripRegionId;
            var names = new GUIContent[atlas.regions.Count + 1];
            names[0] = new GUIContent("Automatic");
            int selected = 0;
            for (int i = 0; i < atlas.regions.Count; i++)
            {
                HairAtlasRegion region = atlas.regions[i];
                names[i + 1] = new GUIContent($"{i + 1}. {region?.name ?? "Missing"}");
                if (region != null && !string.IsNullOrEmpty(current) && region.Id == current) selected = i + 1;
            }
            int next = EditorGUILayout.Popup(new GUIContent("UV strip", "Atlas UV set used by this card. Automatic picks one like the other cards."), selected, names);
            if (next != selected) HairCardEditCommands.SetStrip(groom, group, curve, next == 0 ? null : atlas.regions[next - 1]?.Id);
        }

        private static void DrawPair(HairCardStage stage, HairGroomAsset groom)
        {
            HairEvaluatedCurve a = stage.FindSelectedCard(0, out _), b = stage.FindSelectedCard(1, out _);
            HairGroup group = groom.FindGroup(stage.SelectedCards[0].GroupId);
            EditorGUILayout.LabelField("Two cards selected", EditorStyles.miniBoldLabel);
            if (a == null || b == null) { EditorGUILayout.HelpBox("A selected card is not in the current preview.", MessageType.Warning); return; }
            if (stage.SelectedCards[0].GroupId != stage.SelectedCards[1].GroupId)
            { EditorGUILayout.HelpBox("Fill between needs two cards of the same group.", MessageType.Info); return; }
            using (new EditorGUI.DisabledScope(!HairCardEditCommands.CanEdit(groom, group)))
            using (new EditorGUILayout.HorizontalScope())
            {
                stage.fillBetweenCount = EditorGUILayout.IntSlider(new GUIContent("Cards", "How many cards to add between the two."), stage.fillBetweenCount, 1, 8);
                if (GUILayout.Button(new GUIContent("Fill between", "Add cards whose roots, shapes and widths blend between the two selected cards. Roots are moved to the closest point on the scalp."), GUILayout.Width(90f)))
                {
                    HairCardEditCommands.FillBetween(groom, group, a, b, stage.fillBetweenCount);
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static void DrawFooter(HairCardStage stage, HairGroomAsset groom)
        {
            HairGroup group = stage.SelectedCards.Count > 0 ? groom.FindGroup(stage.SelectedCards[0].GroupId) ?? stage.ActiveGroup : stage.ActiveGroup;
            if (group == null) return;
            int orphans = HairCardEdits.CountOrphans(stage.Evaluation, group);
            int edited = Mathf.Max(0, group.cardEdits.Count - orphans);
            EditorGUILayout.LabelField(new GUIContent($"{group.name}: {edited} edited cards, {group.extraCards.Count} added cards, {orphans} orphaned edits", OrphanTooltip),
                EditorStyles.wordWrappedMiniLabel);
            stage.ShowHiddenCards = EditorGUILayout.ToggleLeft(new GUIContent("Show hidden cards", "Draw hidden cards as faint red lines so they can be selected and shown again."), stage.ShowHiddenCards);
            using (new EditorGUI.DisabledScope(!HairCardEditCommands.CanEdit(groom, group)))
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(group.cardEdits.Count == 0))
                    if (GUILayout.Button(new GUIContent("Remove orphaned edits", OrphanTooltip)))
                    {
                        int removed = HairCardEditCommands.RemoveOrphanedEdits(groom, group);
                        EditorUtility.DisplayDialog("Remove Orphaned Edits", removed == 0 ? "No orphaned edits in the full groom." : $"Removed {removed} orphaned edits. Undo restores them.", "OK");
                        GUIUtility.ExitGUI();
                    }
                using (new EditorGUI.DisabledScope(group.cardEdits.Count == 0 && group.extraCards.Count == 0))
                    if (GUILayout.Button(new GUIContent("Clear all card edits…", "Remove every card edit and added card in this group.")) &&
                        EditorUtility.DisplayDialog("Clear Card Edits", $"Remove all {group.cardEdits.Count} card edits and {group.extraCards.Count} added cards in '{group.name}'? Undo restores them.", "Clear", "Cancel"))
                    {
                        HairCardEditCommands.ClearAll(groom, group);
                        stage.ClearCardSelection();
                        GUIUtility.ExitGUI();
                    }
            }
        }
    }
}
