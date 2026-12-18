using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// The "Add Overlays" dialog of the Content Doctor: the overlays of the folder in a list with a filter and a
    /// checkbox each, and beside it the Inspector's own preview of the overlay that is selected, shaded on a
    /// cube. The outlines of the slot's UV islands are drawn over it, so the overlay that was painted for the
    /// slot is easy to tell. Add puts the ticked overlays on the slot, in the order they were ticked
    /// (<see cref="UMARecipeBuilderWindow.AddOverlays"/>); a double-click adds that overlay at once. Opened on
    /// one of the slot's overlays it replaces that overlay instead (<see cref="UMARecipeBuilderWindow.ReplaceOverlay"/>):
    /// there are no checkboxes then, and the overlay that is selected, or double-clicked, takes its place.
    /// </summary>
    internal sealed class UMARecipeBuilderAddOverlaysWindow : EditorWindow
    {
        private const string StylePath = "Assets/UMA/Core/Editor/Scripts/RecipeBuilder/UMARecipeBuilderWindow.uss";
        private const string WireframePrefsKey = "UMA.ContentDoctor.AddOverlaysWireframe";
        private const string FilterSessionKey = "UMA.ContentDoctor.AddOverlaysFilter";

        /// <summary>
        /// The filter the dialog was last left with: the next one opens with it. Kept until the Editor is closed
        /// (it outlives a script reload).
        /// </summary>
        internal static string RememberedFilter
        {
            get { return SessionState.GetString(FilterSessionKey, string.Empty); }
            set { SessionState.SetString(FilterSessionKey, value ?? string.Empty); }
        }

        // Not serialized: after a script reload the dialog has nothing to work on and closes.
        private UMARecipeBuilderWindow owner;
        private RecipeBuilderSlot slot;
        // The place among the slot's overlays of the one to replace, or -1 to add overlays.
        private int replaceIndex = -1;
        private string filter = string.Empty;
        private readonly List<OverlayDataAsset> shown = new List<OverlayDataAsset>();
        private readonly List<OverlayDataAsset> ticked = new List<OverlayDataAsset>();
        private OverlayDataAsset previewed;
        private Editor previewEditor;
        // The outlines of the slot's UV islands, as lines on the faces of the preview cube. Made when first drawn.
        private Mesh wireframe;
        private bool wireframeMade;
        private bool showWireframe = true;

        /// <summary>The outlines of the slot's UV islands for the preview cube, or null when the slot has no mesh (for tests).</summary>
        internal Mesh Wireframe
        {
            get
            {
                if (!wireframeMade)
                {
                    wireframeMade = true;
                    wireframe = MakeWireframe(slot != null ? slot.slot : null);
                }
                return wireframe;
            }
        }

        /// <summary>Whether the outlines of the slot's UV islands are drawn over the overlay.</summary>
        internal bool ShowWireframe => showWireframe;

        /// <summary>The outlines of the UV islands of a slot's mesh as lines on the preview cube. Null when it has no mesh or no UVs.</summary>
        internal static Mesh MakeWireframe(SlotDataAsset slotAsset)
        {
            UMAMeshData mesh = slotAsset != null ? slotAsset.meshData : null;
            if (mesh == null || mesh.uv == null || mesh.submeshes == null) return null;
            var triangles = new List<int[]>();
            foreach (SubMeshTriangles submesh in mesh.submeshes)
            {
                if (submesh != null) triangles.Add(submesh.getManagedTriangles(0));
            }
            return OverlayDataAssetInspector.CreateCubeUVOutline(mesh.uv, triangles);
        }

        internal void SetShowWireframe(bool show)
        {
            showWireframe = show;
            EditorPrefs.SetBool(WireframePrefsKey, show);
            if (previewArea != null) previewArea.MarkDirtyRepaint();
        }

        private void DropWireframe()
        {
            if (wireframe != null) DestroyImmediate(wireframe);
            wireframe = null;
            wireframeMade = false;
        }

        private ListView list;
        private Label countLabel;
        private Label previewName;
        private Button addButton;
        private IMGUIContainer previewArea;

        /// <summary>The overlays the list shows: those of the folder that pass the filter.</summary>
        internal IList<OverlayDataAsset> Shown => shown;
        /// <summary>The ticked overlays, in the order they were ticked.</summary>
        internal IList<OverlayDataAsset> Ticked => ticked;
        /// <summary>The overlay the preview shows.</summary>
        internal OverlayDataAsset Previewed => previewed;

        /// <summary>True when the dialog replaces one of the slot's overlays, false when it adds overlays.</summary>
        internal bool Replacing => replaceIndex >= 0;

        // The overlay that is replaced.
        private OverlayDataAsset Replaced => Replacing && slot != null && replaceIndex < slot.overlays.Count ? slot.overlays[replaceIndex] : null;

        internal static UMARecipeBuilderAddOverlaysWindow Open(UMARecipeBuilderWindow owner, RecipeBuilderSlot slot, int replaceAt = -1)
        {
            var window = CreateInstance<UMARecipeBuilderAddOverlaysWindow>();
            window.minSize = new Vector2(640f, 360f);
            window.Set(owner, slot, replaceAt);
            window.ShowUtility();
            return window;
        }

        internal void Set(UMARecipeBuilderWindow ownerWindow, RecipeBuilderSlot forSlot, int replaceAt = -1)
        {
            owner = ownerWindow;
            slot = forSlot;
            replaceIndex = forSlot != null && replaceAt >= 0 && replaceAt < forSlot.overlays.Count ? replaceAt : -1;
            DropWireframe();
            showWireframe = EditorPrefs.GetBool(WireframePrefsKey, true);
            filter = RememberedFilter;
            ticked.Clear();
            // Replacing starts on the overlay that is replaced, when the remembered filter lists it.
            previewed = Replaced;
            titleContent = new GUIContent(Replacing ? "Replace Overlay" : "Add Overlays");
            Rebuild();
        }

        /// <summary>
        /// True when a name passes a filter: every word of the filter is somewhere in the name, whatever the
        /// case. An empty filter passes every name.
        /// </summary>
        internal static bool Matches(string name, string filter)
        {
            if (string.IsNullOrWhiteSpace(filter)) return true;
            if (name == null) name = string.Empty;
            foreach (string word in filter.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            return true;
        }

        private bool OnSlot(OverlayDataAsset overlay)
        {
            return slot != null && slot.overlays.Contains(overlay);
        }

        public void CreateGUI()
        {
            titleContent = new GUIContent(Replacing ? "Replace Overlay" : "Add Overlays");
            VisualElement root = rootVisualElement;
            root.Clear();
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null) root.styleSheets.Add(style);
            root.AddToClassList("rb-cleanup");

            var description = new Label { name = "addOverlaysDescription" };
            description.AddToClassList("rb-description");
            root.Add(description);

            var columns = new TwoPaneSplitView(0, 300f, TwoPaneSplitViewOrientation.Horizontal) { name = "addOverlaysColumns", viewDataKey = "UMAContentDoctor.addOverlays" };
            columns.AddToClassList("rb-picker-columns");
            root.Add(columns);

            // The first column: the filter, then every overlay of the folder with a checkbox.
            var left = new VisualElement { name = "overlayColumn" };
            left.AddToClassList("rb-picker-list-column");
            columns.Add(left);
            var search = new ToolbarSearchField { name = "overlayFilter", value = filter };
            search.AddToClassList("rb-picker-filter");
            search.tooltip = "Shows the overlays whose name has every word typed here.";
            search.RegisterValueChangedCallback(e => SetFilter(e.newValue));
            left.Add(search);
            list = new ListView { name = "overlayList", fixedItemHeight = 20f, selectionType = SelectionType.Single, itemsSource = shown };
            list.AddToClassList("rb-cleanup-list");
            list.makeItem = MakeRow;
            list.bindItem = BindRow;
            list.selectionChanged += picked =>
            {
                foreach (object item in picked)
                {
                    SetPreviewed(item as OverlayDataAsset);
                    break;
                }
            };
            // A double-click (or Enter) on a row.
            list.itemsChosen += chosen =>
            {
                foreach (object item in chosen)
                {
                    Choose(item as OverlayDataAsset);
                    break;
                }
            };
            left.Add(list);
            countLabel = new Label { name = "overlayCount" };
            countLabel.AddToClassList("rb-detail-note");
            left.Add(countLabel);

            // The second column: the overlay that is selected, as its Inspector previews it.
            var right = new VisualElement { name = "previewColumn" };
            right.AddToClassList("rb-picker-preview-column");
            columns.Add(right);
            var previewHeader = new VisualElement();
            previewHeader.AddToClassList("rb-field-row");
            right.Add(previewHeader);
            previewName = new Label { name = "previewName" };
            previewName.AddToClassList("rb-slot-title");
            previewName.AddToClassList("rb-grow");
            previewHeader.Add(previewName);
            var wire = new Toggle("Slot outline") { name = "slotWireframe" };
            wire.SetValueWithoutNotify(showWireframe);
            wire.AddToClassList("rb-hide-ignore");
            wire.tooltip = "Draws the outlines of the slot's UV islands over the overlay, on every face of the cube. An overlay that was painted for this slot has its picture inside the outlines; " +
                           "one for another slot has them lying across it.";
            wire.RegisterValueChangedCallback(e => SetShowWireframe(e.newValue));
            previewHeader.Add(wire);
            previewArea = new IMGUIContainer(DrawPreview) { name = "overlayPreview" };
            previewArea.AddToClassList("rb-picker-preview");
            right.Add(previewArea);

            var buttons = new VisualElement();
            buttons.AddToClassList("rb-cleanup-buttons");
            addButton = new Button(() => Add()) { text = "Add", name = "addOverlays" };
            buttons.Add(addButton);
            buttons.Add(new Button(Close) { text = "Cancel" });
            root.Add(buttons);

            if (owner == null || slot == null)
            {
                // Opened by a layout restore or left over from a script reload.
                EditorApplication.delayCall += () => { if (this != null && owner == null) Close(); };
                return;
            }
            Rebuild();
        }

        private VisualElement MakeRow()
        {
            var row = new VisualElement { name = "overlayRow" };
            row.AddToClassList("rb-cleanup-row");
            var toggle = new Toggle { name = "tick" };
            toggle.AddToClassList("rb-cleanup-toggle");
            toggle.RegisterValueChangedCallback(e =>
            {
                var overlay = row.userData as OverlayDataAsset;
                if (overlay == null) return;
                SetTicked(overlay, e.newValue);
                // Ticking an overlay shows it too.
                int index = shown.IndexOf(overlay);
                if (index >= 0 && list.selectedIndex != index) list.SetSelection(index);
            });
            row.Add(toggle);
            var name = new Label { name = "name" };
            name.AddToClassList("rb-grow");
            name.AddToClassList("rb-picker-name");
            row.Add(name);
            var info = new Label { name = "info" };
            info.AddToClassList("rb-row-info");
            row.Add(info);
            return row;
        }

        private void BindRow(VisualElement row, int index)
        {
            OverlayDataAsset overlay = index >= 0 && index < shown.Count ? shown[index] : null;
            row.userData = overlay;
            var toggle = row.Q<Toggle>("tick");
            var name = row.Q<Label>("name");
            var info = row.Q<Label>("info");
            bool onSlot = OnSlot(overlay);
            toggle.SetValueWithoutNotify(onSlot || ticked.Contains(overlay));
            toggle.SetEnabled(!onSlot);
            // One overlay takes the place of another: nothing to tick.
            toggle.style.display = Replacing ? DisplayStyle.None : DisplayStyle.Flex;
            name.text = UMARecipeBuilderPlan.OverlayName(overlay);
            name.SetEnabled(!onSlot || !Replacing);
            int place = ticked.IndexOf(overlay);
            info.text = Replacing && overlay != null && overlay == Replaced ? "replaced" : onSlot ? "on the slot" : place >= 0 && ticked.Count > 1 ? (place + 1).ToString() : string.Empty;
            row.tooltip = (overlay != null ? AssetDatabase.GetAssetPath(overlay) : string.Empty) +
                          (Replacing && overlay != null && overlay == Replaced ? "\nThe overlay that is replaced."
                              : onSlot ? "\nThe slot has this overlay already."
                              : Replacing ? "\nClick to preview it; double-click to put it in the place of the overlay that is replaced."
                              : "\nClick to preview it; tick it to add it, or double-click to add it at once. Ticked overlays are added in the order they were ticked.");
        }

        /// <summary>
        /// Shows only the overlays whose name has every word of the filter. What is ticked stays ticked. The
        /// filter is remembered for the next time the dialog opens.
        /// </summary>
        internal void SetFilter(string value)
        {
            filter = value ?? string.Empty;
            RememberedFilter = filter;
            Rebuild();
        }

        /// <summary>Ticks an overlay or clears it. One the slot has already cannot be ticked.</summary>
        internal void SetTicked(OverlayDataAsset overlay, bool on)
        {
            if (overlay == null || OnSlot(overlay)) return;
            if (on && !ticked.Contains(overlay)) ticked.Add(overlay);
            else if (!on) ticked.Remove(overlay);
            RefreshState();
        }

        /// <summary>Shows an overlay in the preview.</summary>
        internal void SetPreviewed(OverlayDataAsset overlay)
        {
            previewed = overlay;
            if (previewName != null) previewName.text = overlay != null ? UMARecipeBuilderPlan.OverlayName(overlay) : "Select an overlay to preview it";
            if (previewArea != null) previewArea.MarkDirtyRepaint();
            RefreshButton();
        }

        /// <summary>
        /// What a double-click on an overlay does: adds it (with the ticked ones) or, when replacing, puts it in
        /// the place of the replaced overlay, and closes the dialog. An overlay the slot has does nothing.
        /// Returns how many overlays were added or replaced.
        /// </summary>
        internal int Choose(OverlayDataAsset overlay)
        {
            if (overlay == null || OnSlot(overlay)) return 0;
            if (Replacing) return ReplaceWith(overlay);
            SetTicked(overlay, true);
            return Add();
        }

        private int ReplaceWith(OverlayDataAsset overlay)
        {
            bool replaced = owner != null && slot != null && overlay != null && !OnSlot(overlay) && owner.ReplaceOverlay(slot, replaceIndex, overlay);
            CloseDialog();
            return replaced ? 1 : 0;
        }

        // The Add button, or Replace: on when there is something to add, or to replace with.
        private void RefreshButton()
        {
            if (addButton == null) return;
            if (Replacing)
            {
                addButton.text = "Replace";
                addButton.SetEnabled(previewed != null && !OnSlot(previewed));
                return;
            }
            addButton.text = ticked.Count > 1 ? "Add " + ticked.Count : "Add";
            addButton.SetEnabled(ticked.Count > 0);
        }

        private void Rebuild()
        {
            shown.Clear();
            if (owner != null && slot != null)
            {
                foreach (OverlayDataAsset overlay in owner.Plan.allOverlays)
                {
                    if (overlay != null && Matches(UMARecipeBuilderPlan.OverlayName(overlay), filter)) shown.Add(overlay);
                }
            }
            if (list == null) return;
            var description = rootVisualElement.Q<Label>("addOverlaysDescription");
            RecipeBuilderRecipe recipe = owner != null && slot != null ? owner.Plan.RecipeOf(slot) : null;
            OverlayDataAsset replaced = Replaced;
            description.text = replaced != null
                ? "Choose the overlay to put in the place of '" + UMARecipeBuilderPlan.OverlayName(replaced) + "' on " +
                  (slot.slot != null ? "'" + UMARecipeBuilderPlan.SlotName(slot.slot) + "'" : "the slot") + (recipe != null ? " of '" + recipe.name + "'" : string.Empty) +
                  ". Click a row to see the overlay on the right, then press Replace, or double-click the row. Nothing is written before Process."
                : "Tick the overlays to put on " + (slot != null && slot.slot != null ? "'" + UMARecipeBuilderPlan.SlotName(slot.slot) + "'" : "the slot") +
                               (recipe != null ? " of '" + recipe.name + "'" : string.Empty) +
                               ". They go on top of the overlays it has, in the order you tick them. Click a row to see the overlay on the right; double-click one to add it at once. Nothing is written before Process.";
            list.itemsSource = shown;
            list.RefreshItems();
            // The preview stays on its overlay while that is listed; otherwise the first of the list is shown.
            int at = previewed != null ? shown.IndexOf(previewed) : -1;
            if (at < 0 && shown.Count > 0) at = 0;
            if (at >= 0) list.SetSelectionWithoutNotify(new[] { at });
            else list.ClearSelection();
            SetPreviewed(at >= 0 ? shown[at] : null);
            RefreshState();
        }

        private void RefreshState()
        {
            if (list == null) return;
            list.RefreshItems();
            int all = owner != null ? owner.Plan.allOverlays.Count : 0;
            countLabel.text = (shown.Count == all ? all + (all == 1 ? " overlay" : " overlays") : shown.Count + " of " + all + " overlays") +
                              (ticked.Count > 0 ? ", " + ticked.Count + " ticked" : string.Empty);
            RefreshButton();
        }

        // The Inspector's preview of the overlay ("Shaded overlay": on a cube, drag to turn it, scroll to zoom),
        // with its Reset and turn buttons above it.
        private void DrawPreview()
        {
            if (previewed == null) return;
            if (previewEditor == null || previewEditor.target != previewed) Editor.CreateCachedEditor(previewed, null, ref previewEditor);
            if (previewEditor == null) return;
            var inspector = previewEditor as OverlayDataAssetInspector;
            if (inspector != null) inspector.previewLines = showWireframe ? Wireframe : null;
            UMAMaterial material = previewed.material;
            bool shaded = previewEditor.HasPreviewGUI() && material != null && material.material != null;
            if (shaded)
            {
                GUILayout.BeginHorizontal(EditorStyles.toolbar);
                GUILayout.Label(previewEditor.GetPreviewTitle(), EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                previewEditor.OnPreviewSettings();
                GUILayout.EndHorizontal();
            }
            else
            {
                // No UMA Material yet (Process gives it one): the first texture as it is.
                EditorGUILayout.HelpBox("This overlay has no UMA Material yet, so it cannot be shaded. " +
                                        (FirstTexture(previewed) != null ? "This is its first texture." : "It has no texture either."), MessageType.Info);
            }
            Rect view = GUILayoutUtility.GetRect(10f, 10000f, 10f, 10000f);
            EventType type = Event.current.type;
            if (type == EventType.Layout || view.width < 20f || view.height < 20f) return;
            if (!shaded)
            {
                Texture texture = FirstTexture(previewed);
                if (texture != null && type == EventType.Repaint) GUI.DrawTexture(view, texture, ScaleMode.ScaleToFit, true);
                return;
            }
            previewEditor.OnInteractivePreviewGUI(view, GUIStyle.none);
            // The Inspector repaints itself after a drag or a button; here the dialog has to.
            if (type != EventType.Repaint) previewArea.MarkDirtyRepaint();
        }

        private static Texture FirstTexture(OverlayDataAsset overlay)
        {
            return overlay != null && overlay.textureList != null && overlay.textureList.Length > 0 ? overlay.textureList[0] : null;
        }

        /// <summary>
        /// Puts the ticked overlays on the slot and closes the dialog; when replacing, puts the selected overlay
        /// in the place of the replaced one. Returns how many were added or replaced.
        /// </summary>
        internal int Add()
        {
            if (Replacing) return ReplaceWith(previewed);
            int added = owner != null && slot != null ? owner.AddOverlays(slot, new List<OverlayDataAsset>(ticked)) : 0;
            CloseDialog();
            return added;
        }

        // Closes the dialog. One that was never shown (made by a test) has no window to close.
        private void CloseDialog()
        {
            try { Close(); }
            catch (NullReferenceException) { }
        }

        private void OnDisable()
        {
            if (previewEditor != null) DestroyImmediate(previewEditor);
            previewEditor = null;
            DropWireframe();
        }
    }
}
