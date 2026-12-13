using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor
{
    /// <summary>
    /// How the Pattern Canvas window is laid out: two toolbar rows (the modes, Frame All and Save always in view; under
    /// them only what the mode uses, the rest folded into a menu when the window is narrow), the canvas, a side panel
    /// whose width is dragged and which can be hidden, in three tabs (Selection, Sizes, Pattern), and a strip along
    /// the bottom with the action hints and the pattern's checks.
    /// </summary>
    public sealed partial class PatternCanvasWindow
    {
        private const float RowHeight = 21f;
        private const float TopHeight = RowHeight * 2f;
        private const float StripHeight = 20f;
        private const float SplitterWidth = 5f;
        private const float MinSideWidth = 220f;
        private const float MinCanvasWidth = 200f;
        private const float DefaultSideWidth = 290f;
        private const string SideWidthKey = "UMA.ClothesDesigner.Canvas.SideWidth";
        private const string PanelHiddenKey = "UMA.ClothesDesigner.Canvas.PanelHidden";

        // Read once: the canvas's rectangle is asked for with every point drawn.
        private static bool layoutPrefsRead;
        private static float storedSideWidth = DefaultSideWidth;
        private static bool panelHidden;

        private static void ReadLayoutPrefs()
        {
            if (layoutPrefsRead) return;
            layoutPrefsRead = true;
            storedSideWidth = EditorPrefs.GetFloat(SideWidthKey, DefaultSideWidth);
            panelHidden = EditorPrefs.GetBool(PanelHiddenKey, false);
        }

        /// <summary>The side panel is hidden: the canvas takes the window's whole width.</summary>
        private static bool PanelHidden
        {
            get { ReadLayoutPrefs(); return panelHidden; }
            set { ReadLayoutPrefs(); panelHidden = value; EditorPrefs.SetBool(PanelHiddenKey, value); }
        }

        /// <summary>The side panel's width: what was dragged, kept so that the canvas keeps some room; 0 when hidden.</summary>
        private float SideWidth
        {
            get
            {
                if (PanelHidden) return 0f;
                float most = Mathf.Max(MinSideWidth, position.width - MinCanvasWidth - SplitterWidth);
                return Mathf.Clamp(storedSideWidth, MinSideWidth, most);
            }
        }

        private Rect CanvasRect
        {
            get
            {
                float side = SideWidth;
                float width = position.width - side - (side > 0f ? SplitterWidth : 0f);
                return new Rect(0f, TopHeight, Mathf.Max(100f, width), Mathf.Max(50f, position.height - TopHeight - StripHeight));
            }
        }

        private void DrawCanvasGUI()
        {
            Rect canvas = CanvasRect;
            EditorGUI.DrawRect(canvas, new Color(0.17f, 0.17f, 0.19f));
            // The canvas first, then the toolbar, the side panel and the strip over it: pieces panned or dragged past the
            // canvas's edge are not clipped, and drawn after them they showed through the side panel's controls.
            DrawCanvasContent(canvas);
            EditorGUI.DrawRect(new Rect(0f, 0f, position.width, canvas.y), WindowBackground);
            DrawToolbar();
            bool panel = !PanelHidden;
            Rect side = new Rect(canvas.xMax + SplitterWidth, canvas.y, Mathf.Max(0f, position.width - canvas.xMax - SplitterWidth), canvas.height);
            if (panel) EditorGUI.DrawRect(new Rect(canvas.xMax, canvas.y, position.width - canvas.xMax, canvas.height), WindowBackground);
            DrawSplitter(canvas);
            // A click on the canvas may have selected something else: a half-typed field of the last selection is dropped.
            EndTypingOnSelectionChange();
            if (panel) DrawSidePanel(side);
            DrawStatusLine(canvas);
            DrawBottomStrip();
        }

        // ---- Splitter ------------------------------------------------------------------------

        private static readonly int SplitterHash = "UMA.ClothesDesigner.Canvas.Splitter".GetHashCode();

        /// <summary>The bar between the canvas and the side panel: dragged, it sets the panel's width (kept for next time).</summary>
        private void DrawSplitter(Rect canvas)
        {
            int id = GUIUtility.GetControlID(SplitterHash, FocusType.Passive);
            if (PanelHidden) return;
            Rect bar = new Rect(canvas.xMax, canvas.y, SplitterWidth, canvas.height);
            Event e = Event.current;
            bool held = GUIUtility.hotControl == id;
            if (e.type == EventType.Repaint)
            {
                float shade = EditorGUIUtility.isProSkin ? 0.13f : 0.6f;
                EditorGUI.DrawRect(bar, held ? new Color(0.24f, 0.49f, 0.9f) : new Color(shade, shade, shade));
            }
            EditorGUIUtility.AddCursorRect(bar, MouseCursor.ResizeHorizontal);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && bar.Contains(e.mousePosition)) { GUIUtility.hotControl = id; e.Use(); }
                    break;
                case EventType.MouseDrag:
                    if (held)
                    {
                        float most = Mathf.Max(MinSideWidth, position.width - MinCanvasWidth - SplitterWidth);
                        storedSideWidth = Mathf.Clamp(position.width - e.mousePosition.x - SplitterWidth * 0.5f, MinSideWidth, most);
                        e.Use(); Repaint();
                    }
                    break;
                case EventType.MouseUp:
                    if (held)
                    {
                        GUIUtility.hotControl = 0;
                        EditorPrefs.SetFloat(SideWidthKey, storedSideWidth);
                        e.Use(); Repaint();
                    }
                    break;
            }
        }

        // ---- Toolbar -------------------------------------------------------------------------

        /// <summary>One thing in the toolbar's second row: a button, a toggle, or a menu of them.</summary>
        private sealed class ToolItem
        {
            public GUIContent content;
            public bool enabled = true;
            public bool toggle, on;
            public bool gapBefore;
            public Action click;
            public List<ToolItem> menu;
        }

        private static ToolItem Button(string text, string tip, Action click, bool enabled = true) =>
            new ToolItem { content = new GUIContent(text, tip), click = click, enabled = enabled };

        private static ToolItem Toggle(string text, string tip, bool on, Action click) =>
            new ToolItem { content = new GUIContent(text, tip), toggle = true, on = on, click = click };

        private static ToolItem Menu(string text, string tip, List<ToolItem> items) =>
            new ToolItem { content = new GUIContent(text, tip), menu = items };

        private bool HasPiece => selectedPiece >= 0 && selectedPiece < Pattern.pieces.Count;
        private bool HasEdge => HasPiece && selectedEdge >= 0 && selectedEdge < Pattern.pieces[selectedPiece].edges.Count;

        private void DrawToolbar()
        {
            // The first row: what is wanted in every mode. It fits the window's least width, so Save is never cut off.
            GUILayout.BeginArea(new Rect(0f, 0f, position.width, RowHeight));
            GUILayout.BeginHorizontal(EditorStyles.toolbar);
            var newMode = (CanvasMode)GUILayout.Toolbar((int)mode, new[] { "Edit", "Sew", "Draw", "UVs" }, EditorStyles.toolbarButton, GUILayout.Width(220f));
            // The status belonged to the mode left (a movement hint from Edit says nothing in Sew).
            // What was chosen to sew goes with the mode too: a line chosen first and kept without its line index made the
            // next edge click in Sew mode look up edge -1.
            if (newMode != mode) { mode = newMode; CancelDrawing(); ClearSewChoice(); status = null; }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(new GUIContent("Frame All", "Fit every piece in the canvas."), EditorStyles.toolbarButton)) FrameAll();
            bool shown = GUILayout.Toggle(!PanelHidden, new GUIContent("Panel", "Show or hide the side panel. Drag the bar between it and the canvas to set its width."), EditorStyles.toolbarButton);
            if (shown == PanelHidden) { PanelHidden = !shown; Repaint(); }
            if (GUILayout.Button(new GUIContent("Save" + (session.PatternDirty ? " *" : ""), "Save the pattern."), EditorStyles.toolbarButton)) session.SavePattern(false);
            if (EditorGUILayout.DropdownButton(new GUIContent("", "Save As"), FocusType.Passive, EditorStyles.toolbarDropDown, GUILayout.Width(18f)))
            {
                var menu = new GenericMenu();
                menu.AddItem(new GUIContent("Save Pattern"), false, () => { if (session != null && !session.IsDisposed) session.SavePattern(false); });
                menu.AddItem(new GUIContent("Save Pattern As..."), false, () => { if (session != null && !session.IsDisposed) session.SavePattern(true); });
                menu.ShowAsContext();
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            // The second row: only what this mode uses.
            Rect row = new Rect(0f, RowHeight, position.width, RowHeight);
            if (Event.current.type == EventType.Repaint) EditorStyles.toolbar.Draw(row, false, false, false, false);
            DrawToolRow(row, ToolItemsForMode());
        }

        private const string TurnTip = " A piece is laid on the body with its top as drawn towards the top of its body part (on an arm, the shoulder), so a sleeve drawn on its side is turned until its armhole end is up. The cloth, its seams and its place in the texture stay the same. A linked mirror follows its original: turn that.";

        /// <summary>The piece commands: the toolbar's Piece menu, and the menu a right-click on a piece opens.</summary>
        private List<ToolItem> PieceMenuItems()
        {
            bool piece = HasPiece;
            bool turnable = piece && !Pattern.pieces[selectedPiece].mirrorLinked;
            return new List<ToolItem>
            {
                Button("Mirror", "A mirrored copy of the selected piece, beside it, linked: it follows every change to the original (unlink it in the side panel to edit it on its own).", MirrorSelectedPiece, piece),
                Button("Turn Left", "Turns the selected piece a quarter turn counter-clockwise." + TurnTip, () => TurnSelectedPiece(1), turnable),
                Button("Turn Right", "Turns the selected piece a quarter turn clockwise." + TurnTip, () => TurnSelectedPiece(-1), turnable),
                Button("Duplicate Piece", "A copy of the selected piece, beside it.", DuplicateSelectedPiece, piece),
                Button("Delete Piece", "Removes the selected piece and what is sewn to it.", DeleteSelectedPiece, piece),
            };
        }

        private List<ToolItem> AddMenuItems()
        {
            return new List<ToolItem>
            {
                Button("Dart on the Selected Edge", "A dart opening on the selected edge: a V sewn shut to its point (bust, waist, shoulder, French or elbow dart). Select an edge first.", AddEdgeDartToSelection, HasEdge),
                Button("Diamond Dart", "A double-pointed (fish-eye) dart inside the selected piece, for shaping the waist of a longer bodice or dress. With Mirror X on, a mirrored pair, one each side of the middle.", AddDiamondDartToSelection, HasPiece),
                Button("Pleat on the Selected Edge", "A pleat folded at the selected edge: knife, box or inverted. Select an edge first.", AddPleatToSelection, HasEdge),
            };
        }

        private static readonly string[] moveAxisNames = { "Free", "Horizontal", "Vertical" };

        private void AddMoveItems(List<ToolItem> items, bool withMirror)
        {
            var axes = new List<ToolItem>();
            for (int i = 0; i < moveAxisNames.Length; i++)
            {
                var axis = (CanvasMoveAxis)i;
                axes.Add(new ToolItem { content = new GUIContent(moveAxisNames[i]), toggle = true, on = MoveAxis == axis, click = () => MoveAxis = axis });
            }
            ToolItem move = Menu("Move: " + moveAxisNames[(int)MoveAxis], "Free: moves go any way; hold Ctrl (Cmd on a Mac) while dragging, or drawing, to keep to the way you moved further from the last point. Horizontal: across only; drawn points stay level with the last one. Vertical: up and down only; drawn points stay upright from the last one.", axes);
            move.gapBefore = true;
            items.Add(move);
            items.Add(Toggle("Snap", "While moving, a moving point lines up with points nearby (corners, edge middles, line and dart points), across and in height, with a guide. While drawing, a click lands on a point nearby on the piece, or lines up with points elsewhere. Shift rounds to whole centimetres instead.", SnapOn, () => SnapOn = !SnapOn));
            if (withMirror) items.Add(Toggle("Mirror X", "Within a piece, moving a point, an edge, a curve, a line, a dart or a pleat moves its mirror image across the piece's middle (the dotted line) too. A point or an edge on the middle stays on it (up and down only); a dart or a line on the middle is held there but can be dragged off. Add > Diamond Dart adds a mirrored pair, side-panel changes to a dart reach its twin, and Duplicate places the copy mirrored.", MirrorX, () => MirrorX = !MirrorX));
        }

        private List<ToolItem> ToolItemsForMode()
        {
            var items = new List<ToolItem>();
            if (mode == CanvasMode.Edit)
            {
                items.Add(Button("Add Piece", "A new rectangular piece to shape.", AddPiece));
                items.Add(Menu("Piece", "Mirror, turn, duplicate or delete the selected piece. A right-click on a piece opens the same menu.", PieceMenuItems()));
                items.Add(Menu("Add", "A dart or a pleat on the selected piece.", AddMenuItems()));
                bool copyable = HasPiece || (selectedPart >= 0 && selectedPart < Pattern.parts.Count) || (selectedTack >= 0 && selectedTack < Pattern.tacks.Count);
                items.Add(Button("Duplicate", "Copies what is selected: a dart, a pleat, a line, a tack, a button or a part, beside it (with Mirror X, mirrored across the piece's middle); with only a piece selected, the piece. Ctrl+D (Cmd+D).", DuplicateSelection, copyable));
                AddMoveItems(items, true);
            }
            else if (mode == CanvasMode.Draw)
            {
                var tools = new List<ToolItem>();
                for (int i = 0; i < drawToolNames.Length; i++)
                {
                    var tool = (DrawTool)i;
                    tools.Add(new ToolItem { content = new GUIContent(drawToolNames[i]), toggle = true, on = drawTool == tool, click = () => { if (drawTool != tool) { drawTool = tool; CancelDrawing(); } } });
                }
                items.Add(Menu("Tool: " + drawToolNames[(int)drawTool], "What a click on a piece draws.", tools));
                if (drawTool == DrawTool.Tack) items.Add(Toggle("Button", "The tack is a button: the bake adds a button on the first piece.", newTackIsButton, () => newTackIsButton = !newTackIsButton));
                if (drawTool == DrawTool.Cut)
                {
                    items.Add(Toggle("Sew Back", "Sew the two halves back together along the cut (Cut & Sew).", cutAndSew, () => cutAndSew = !cutAndSew));
                    items.Add(Toggle("Path", "The knife follows the points you click (a princess seam, a curved yoke) instead of cutting straight across: double-click or Enter cuts, Backspace takes the last point back. An end inside the piece runs on to the outline.", KnifePath, () => { KnifePath = !KnifePath; CancelDrawing(); }));
                    if (KnifePath) items.Add(Toggle("Smooth", "The cut curves through the clicked points; off, it runs straight from one to the next.", KnifeSmooth, () => KnifeSmooth = !KnifeSmooth));
                }
                AddMoveItems(items, false);
            }
            return items;
        }

        private static readonly GUIContent MoreContent = new GUIContent("»", "What did not fit in the toolbar.");

        /// <summary>
        /// The second row: the items left to right, as many as fit; the rest go into a menu at the row's end, so nothing
        /// is out of reach in a narrow window.
        /// </summary>
        private void DrawToolRow(Rect row, List<ToolItem> items)
        {
            if (items.Count == 0)
            {
                string note = mode == CanvasMode.Sew ? "Sew: click an edge, then the edge it is sewn to. A sewn edge's seam is in the side panel."
                    : "UVs: where each piece lies in the clothes' texture.";
                GUI.Label(new Rect(row.x + 6f, row.y + 1f, row.width - 12f, row.height - 2f), note, EditorStyles.miniLabel);
                return;
            }
            var widths = new float[items.Count];
            float total = 0f;
            for (int i = 0; i < items.Count; i++)
            {
                GUIStyle style = items[i].menu != null ? EditorStyles.toolbarDropDown : EditorStyles.toolbarButton;
                widths[i] = Mathf.Ceil(style.CalcSize(items[i].content).x) + (items[i].gapBefore ? 8f : 0f);
                total += widths[i];
            }
            int shown = items.Count;
            if (total > row.width)
            {
                float more = Mathf.Ceil(EditorStyles.toolbarDropDown.CalcSize(MoreContent).x);
                float used = 0f;
                shown = 0;
                while (shown < items.Count && used + widths[shown] + more <= row.width) { used += widths[shown]; shown++; }
            }
            float x = row.x;
            for (int i = 0; i < shown; i++)
            {
                ToolItem item = items[i];
                float gap = item.gapBefore ? 8f : 0f;
                var rect = new Rect(x + gap, row.y, widths[i] - gap, row.height);
                x += widths[i];
                using (new EditorGUI.DisabledScope(!item.enabled))
                {
                    if (item.menu != null)
                    {
                        if (EditorGUI.DropdownButton(rect, item.content, FocusType.Passive, EditorStyles.toolbarDropDown)) ShowToolMenu(rect, item.menu);
                    }
                    else if (item.toggle)
                    {
                        if (GUI.Toggle(rect, item.on, item.content, EditorStyles.toolbarButton) != item.on) { item.click(); Repaint(); }
                    }
                    else if (GUI.Button(rect, item.content, EditorStyles.toolbarButton)) item.click();
                }
            }
            if (shown < items.Count)
            {
                var rect = new Rect(x, row.y, Mathf.Min(row.xMax - x, 28f), row.height);
                if (EditorGUI.DropdownButton(rect, MoreContent, FocusType.Passive, EditorStyles.toolbarDropDown)) ShowToolMenu(rect, items.GetRange(shown, items.Count - shown));
            }
        }

        private void ShowToolMenu(Rect under, List<ToolItem> items)
        {
            var menu = new GenericMenu();
            foreach (ToolItem item in items) AddToMenu(menu, "", item);
            menu.DropDown(under);
        }

        /// <summary>A menu's own separator is "/": a name with one in it ("Tack / Button") would open a submenu.</summary>
        private static string MenuText(string text)
        {
            return text.Replace(" / ", " or ").Replace("/", " or ");
        }

        private void AddToMenu(GenericMenu menu, string prefix, ToolItem item)
        {
            if (item.menu != null)
            {
                // "Move: Free" and "Tool: Seam Line" name what is chosen now; as a submenu they are just Move and Tool.
                string name = item.content.text;
                int colon = name.IndexOf(':');
                if (colon > 0) name = name.Substring(0, colon);
                foreach (ToolItem sub in item.menu) AddToMenu(menu, prefix + MenuText(name) + "/", sub);
                return;
            }
            var content = new GUIContent(prefix + MenuText(item.content.text));
            bool ticked = item.toggle && item.on;
            if (!item.enabled) { menu.AddDisabledItem(content, ticked); return; }
            Action click = item.click;
            // A menu's choice is made after the GUI event that opened it: the pattern may have been closed since.
            menu.AddItem(content, ticked, () =>
            {
                ReleaseClosedSession();
                if (session == null || Pattern == null) return;
                click();
                Repaint();
            });
        }

        /// <summary>A right-click in Edit mode: the piece under the pointer is selected and its menu opens.</summary>
        private void HandleContextMenu(Rect canvas)
        {
            Event e = Event.current;
            if (e.type != EventType.ContextClick || mode != CanvasMode.Edit || dragging || !canvas.Contains(e.mousePosition)) return;
            int under = PieceInside(e.mousePosition);
            var menu = new GenericMenu();
            if (under >= 0)
            {
                if (under != selectedPiece)
                {
                    selectedPiece = under; selectedPart = -1; selectedTack = -1; selectedLine = -1; lineHandle = -1;
                    selectedDart = -1; selectedPleat = -1; dartHandle = -1; selectedPoint = -1; selectedEdge = -1; selectedHandle = -1;
                }
                foreach (ToolItem item in PieceMenuItems()) AddToMenu(menu, "", item);
                menu.AddSeparator("");
                foreach (ToolItem item in AddMenuItems()) AddToMenu(menu, "Add/", item);
            }
            else
            {
                AddToMenu(menu, "", Button("Add Piece", null, AddPiece));
                AddToMenu(menu, "", Button("Frame All", null, FrameAll));
            }
            menu.ShowAsContext();
            e.Use();
            Repaint();
        }

        // ---- Toolbar commands ----------------------------------------------------------------

        private void AddPiece()
        {
            Record("Add Piece");
            Rect at = new Rect(-20f, 0f, 40f, 40f);
            if (Pattern.pieces.Count > 0)
            {
                Rect last = Pattern.pieces[Pattern.pieces.Count - 1].Bounds();
                at.x = last.xMax + 10f;
            }
            Pattern.pieces.Add(PatternEditing.NewRectanglePiece("Piece " + (Pattern.pieces.Count + 1), at));
            selectedPiece = Pattern.pieces.Count - 1; selectedPoint = -1; selectedEdge = -1;
            CommitIfChanged();
        }

        private void MirrorSelectedPiece()
        {
            if (!HasPiece) return;
            Record("Mirror Piece");
            PatternPiece src = Pattern.pieces[selectedPiece];
            PatternPiece copy = PatternEditing.MirrorCopy(src, src.name + " Mirrored");
            copy.mirrorLinked = true;
            float shift = src.Bounds().width + 10f;
            foreach (PatternPoint p in copy.points) p.position.x += shift;
            Pattern.pieces.Add(copy);
            selectedPiece = Pattern.pieces.Count - 1;
            CommitIfChanged();
        }

        private void TurnSelectedPiece(int quarters)
        {
            if (!HasPiece || Pattern.pieces[selectedPiece].mirrorLinked) return;
            Record("Turn Piece");
            ClothesFit fit = session != null ? session.FitData : null;
            if (fit != null && (fit.pins.Count > 0 || fit.paint.Count > 0)) Undo.RecordObject(fit, "Turn Piece");
            selectedPoint = -1; selectedEdge = -1; selectedHandle = -1;
            if (PatternEditing.TurnPiece(Pattern, Pattern.pieces[selectedPiece], quarters, fit))
            {
                CommitIfChanged();
                status = "'" + Pattern.pieces[selectedPiece].name + "' turned a quarter turn. Its top as drawn goes towards the top of its body part.";
            }
        }

        /// <summary>The piece itself, whatever on it is selected (Duplicate copies a selected dart or line instead).</summary>
        private void DuplicateSelectedPiece()
        {
            if (!HasPiece) return;
            selectedPart = -1; selectedTack = -1; selectedLine = -1; lineHandle = -1; selectedDart = -1; selectedPleat = -1; dartHandle = -1;
            // Mirror X mirrors what is on a piece, not the piece.
            Record("Duplicate Piece");
            PatternPiece piece = Pattern.pieces[selectedPiece];
            Pattern.pieces.Add(PatternEditing.Duplicate(piece, piece.name + " Copy", new Vector2(piece.Bounds().width + 10f, 0f)));
            selectedPiece = Pattern.pieces.Count - 1;
            selectedPoint = -1; selectedEdge = -1; selectedHandle = -1;
            status = "Piece duplicated.";
            CommitIfChanged();
        }

        private void DeleteSelectedPiece()
        {
            if (!HasPiece) return;
            Record("Delete Piece");
            PatternEditing.DeletePiece(Pattern, Pattern.pieces[selectedPiece]);
            selectedPiece = -1; selectedPoint = -1; selectedEdge = -1; selectedDart = -1; selectedPleat = -1;
            CommitIfChanged();
        }

        private void AddEdgeDartToSelection()
        {
            if (!HasEdge) return;
            Record("Add Dart");
            PatternPiece piece = Pattern.pieces[selectedPiece];
            PatternEditing.AddEdgeDart(piece, selectedEdge, 0.5f);
            SelectDart(piece.darts.Count - 1);
            status = "Drag the dart's point to shape it, or drag the dart along its edge.";
            CommitIfChanged();
        }

        private void AddDiamondDartToSelection()
        {
            if (!HasPiece) return;
            Record("Add Diamond Dart");
            PatternPiece piece = Pattern.pieces[selectedPiece];
            // With Mirror X, waist darts come in pairs: one each side, halfway to the side seam.
            PatternDart[] pair = MirrorX ? PatternEditing.AddDoubleDartPair(piece, piece.Bounds().center.x) : null;
            if (pair != null)
            {
                SelectDart(piece.darts.Count - 2);
                status = "Two diamond darts added, mirrored across the middle (Mirror X is on): drag either and its twin follows. Set the width in the side panel.";
            }
            else
            {
                PatternEditing.AddDoubleDart(piece);
                SelectDart(piece.darts.Count - 1);
                status = "Drag either point, or the dart itself. Set its width in the side panel.";
            }
            CommitIfChanged();
        }

        private void AddPleatToSelection()
        {
            if (!HasEdge) return;
            Record("Add Pleat");
            PatternPiece piece = Pattern.pieces[selectedPiece];
            PatternEditing.AddPleat(piece, selectedEdge, 0.5f);
            SelectPleat(piece.pleats.Count - 1);
            status = "Drag the pleat along its edge; set its type and depth in the side panel.";
            CommitIfChanged();
        }

        // ---- Side panel ----------------------------------------------------------------------

        private enum SideTab { Selection, Sizes, Pattern }
        private SideTab sideTab;
        // A tab chosen during an event is shown from the next layout on: the controls of one GUI event stay the same.
        private int pendingTab = -1;
        private string panelSelectionKey;
        private Vector2 sizesScroll, patternScroll;
        // The sizes opened to edit (by id); the others are one line each.
        private readonly HashSet<string> openSizes = new HashSet<string>();

        private void DrawSidePanel(Rect area)
        {
            if (Event.current.type == EventType.Layout)
            {
                if (pendingTab >= 0) { sideTab = (SideTab)pendingTab; pendingTab = -1; }
                // Something else selected, in the canvas or the Scene view: its fields are what is wanted.
                string key = SelectionKey();
                bool something = HasPiece || (selectedTack >= 0 && selectedTack < Pattern.tacks.Count) || (selectedPart >= 0 && selectedPart < Pattern.parts.Count);
                if (key != panelSelectionKey)
                {
                    if (panelSelectionKey != null && something) sideTab = SideTab.Selection;
                    panelSelectionKey = key;
                }
                if (scrollToEdgePanel) sideTab = SideTab.Selection;
            }
            GUILayout.BeginArea(area, EditorStyles.helpBox);
            int count = Pattern.dimensions.Count;
            int picked = GUILayout.Toolbar((int)sideTab, new[] { "Selection", count > 0 ? "Sizes (" + count + ")" : "Sizes", "Pattern" });
            if (picked != (int)sideTab) { pendingTab = picked; Repaint(); }
            GUILayout.Space(2f);
            // The labels take their share of the panel's own width (by default it is the window's that sets them), and
            // the tabs scroll up and down only.
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Clamp(area.width * 0.5f, 100f, 200f);
            EditorGUI.BeginChangeCheck();
            if (sideTab == SideTab.Selection)
            {
                sideScroll = GUILayout.BeginScrollView(sideScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
                DrawSelectionTab();
                GUILayout.EndScrollView();
            }
            else if (sideTab == SideTab.Sizes)
            {
                sizesScroll = GUILayout.BeginScrollView(sizesScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
                DrawDimensionEditor();
                GUILayout.EndScrollView();
            }
            else
            {
                patternScroll = GUILayout.BeginScrollView(patternScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
                string newName = EditorGUILayout.DelayedTextField("Name", Pattern.name);
                if (newName != Pattern.name) { Record("Rename Pattern"); Pattern.name = newName; }
                EditorGUILayout.LabelField("Pieces", Pattern.pieces.Count + ", " + Pattern.seams.Count + (Pattern.seams.Count == 1 ? " seam" : " seams"));
                GUILayout.Space(4f);
                DrawScaleFields();
                GUILayout.Space(6f);
                DrawReferenceFields();
                GUILayout.EndScrollView();
            }
            bool changed = EditorGUI.EndChangeCheck();
            EditorGUIUtility.labelWidth = oldLabelWidth;
            if (changed) CommitIfChanged();
            GUILayout.EndArea();
        }

        private void DrawSelectionTab()
        {
            GUILayout.Label("Pieces", EditorStyles.boldLabel);
            for (int p = 0; p < Pattern.pieces.Count; p++)
            {
                bool on = GUILayout.Toggle(p == selectedPiece, Pattern.pieces[p].name, EditorStyles.radioButton);
                if (on && p != selectedPiece) { selectedPiece = p; selectedPoint = -1; selectedEdge = -1; selectedDart = -1; selectedPleat = -1; }
            }
            bool tack = selectedTack >= 0 && selectedTack < Pattern.tacks.Count, part = selectedPart >= 0 && selectedPart < Pattern.parts.Count;
            if (tack) DrawTackInspector(Pattern.tacks[selectedTack]);
            if (part) DrawPartInspector(Pattern.parts[selectedPart]);
            if (HasPiece)
            {
                PatternPiece piece = Pattern.pieces[selectedPiece];
                if (selectedLine >= 0 && selectedLine < piece.lines.Count) DrawLineInspector(piece, piece.lines[selectedLine]);
                DrawPieceInspector(piece);
                DrawDartsAndPleatsInspector(piece);
                DrawTrimsInspector(piece);
            }
            else if (!tack && !part)
            {
                GUILayout.Space(6f);
                GUILayout.Label("Nothing is selected. Click a piece, in the canvas or in the list above, to see its fabric, its edges and its seams here.", EditorStyles.wordWrappedMiniLabel);
            }
        }

        /// <summary>
        /// The pattern's sizes, each its name and under it a line of what it sizes, what it follows and what that comes
        /// to on this body; the name opens the size's fields.
        /// </summary>
        private void DrawDimensionEditor()
        {
            GUILayout.Label("A size follows a body measurement plus an allowance, or a fixed length." + (Mathf.Approximately(session.PatternScale, 1f) ? "" : " Allowances and lengths are as drawn: on this body they are cut at " + BodyScale.Percent(session.PatternScale) + "."), EditorStyles.wordWrappedMiniLabel);
            for (int i = 0; i < Pattern.dimensions.Count; i++)
            {
                PatternDimension d = Pattern.dimensions[i];
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                bool open = openSizes.Contains(d.id);
                bool nowOpen = EditorGUILayout.Foldout(open, new GUIContent(string.IsNullOrEmpty(d.name) ? "(no name)" : d.name, "Click to " + (open ? "fold away" : "edit") + " this size."), true);
                if (nowOpen != open) { if (nowOpen) openSizes.Add(d.id); else openSizes.Remove(d.id); }
                if (GUILayout.Button(new GUIContent("x", "Remove this size."), GUILayout.Width(20f))) { Record("Remove Size"); Pattern.dimensions.RemoveAt(i); EditorGUILayout.EndHorizontal(); EditorGUILayout.EndVertical(); break; }
                EditorGUILayout.EndHorizontal();
                if (nowOpen) DrawSizeFields(d);
                else GUILayout.Label(SizeSummary(d), EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button("Add Size"))
            {
                Record("Add Size");
                var added = new PatternDimension { id = ClothesPattern.NewId(), name = "Size " + (Pattern.dimensions.Count + 1), kind = DimensionKind.Width, measurement = BodyMeasurement.Chest, allowanceCm = 8f, shareCount = 2 };
                Pattern.dimensions.Add(added);
                openSizes.Add(added.id);
            }
        }

        /// <summary>A size in a line: "Width: Chest +12 cm = 54.1 cm on this body".</summary>
        private string SizeSummary(PatternDimension d)
        {
            string text = (d.kind == DimensionKind.Width ? "Width: " : "Length: ");
            if (d.measurement == BodyMeasurement.None) text += d.fixedCm.ToString("0.#") + " cm fixed";
            else text += ObjectNames.NicifyVariableName(d.measurement.ToString()) + (d.allowanceCm < 0f ? " −" : " +") + Mathf.Abs(d.allowanceCm).ToString("0.#") + " cm";
            foreach (EvaluatedDimension e in session.Fit.Dimensions)
            {
                if (e.dimension.id == d.id) { text += " = " + e.targetCm.ToString("0.0") + " cm on this body"; break; }
            }
            return text;
        }

        private void DrawSizeFields(PatternDimension d)
        {
            string name = EditorGUILayout.DelayedTextField("Name", d.name);
            if (name != d.name) { Record("Rename Size"); d.name = name; }
            var kind = (DimensionKind)EditorGUILayout.EnumPopup("Sizes", d.kind);
            var measurement = (BodyMeasurement)EditorGUILayout.EnumPopup("Follows", d.measurement);
            float allowance = EditorGUILayout.DelayedFloatField(measurement == BodyMeasurement.None ? "Length (cm)" : "Allowance (cm)", measurement == BodyMeasurement.None ? d.fixedCm : d.allowanceCm);
            int share = kind == DimensionKind.Width ? EditorGUILayout.IntField(new GUIContent("Shared by", "How many pieces go round the body at this line (2 for a front and a back)."), d.shareCount) : d.shareCount;
            float line = kind == DimensionKind.Width ? EditorGUILayout.DelayedFloatField(new GUIContent("At height (cm)", "Where on the pieces the width is measured."), d.lineY) : d.lineY;
            if (kind != d.kind || measurement != d.measurement || share != d.shareCount || !Mathf.Approximately(line, d.lineY)
                || !Mathf.Approximately(allowance, measurement == BodyMeasurement.None ? d.fixedCm : d.allowanceCm))
            {
                Record("Edit Size");
                d.kind = kind; d.measurement = measurement; d.shareCount = Mathf.Max(1, share); d.lineY = line;
                if (measurement == BodyMeasurement.None) d.fixedCm = allowance; else d.allowanceCm = allowance;
            }
            DrawSizePieces(d);
            foreach (EvaluatedDimension e in session.Fit.Dimensions)
            {
                if (e.dimension.id == d.id) EditorGUILayout.LabelField("On this body", e.targetCm.ToString("0.0") + " cm (drawn " + e.drawnCm.ToString("0.0") + ")", EditorStyles.miniLabel);
            }
        }

        /// <summary>The pieces a size sizes: one field that opens a list to tick (a row each took most of the panel).</summary>
        private void DrawSizePieces(PatternDimension d)
        {
            int n = Pattern.pieces.Count;
            var label = new GUIContent("Pieces", "The pieces this size sizes.");
            if (n == 0) return;
            if (n > 31)
            {
                // Too many for one field's list.
                foreach (PatternPiece piece in Pattern.pieces)
                {
                    bool on = d.pieceIds.Contains(piece.id);
                    bool now = EditorGUILayout.ToggleLeft(piece.name, on);
                    if (now != on) { Record("Size Pieces"); if (now) d.pieceIds.Add(piece.id); else d.pieceIds.Remove(piece.id); }
                }
                return;
            }
            var names = new string[n];
            int mask = 0;
            for (int p = 0; p < n; p++)
            {
                // Two pieces of one name would be one entry in the list.
                names[p] = MenuText(Pattern.pieces[p].name);
                for (int q = 0; q < p; q++) if (names[q] == names[p]) { names[p] += " (" + (p + 1) + ")"; break; }
                if (d.pieceIds.Contains(Pattern.pieces[p].id)) mask |= 1 << p;
            }
            int picked = EditorGUILayout.MaskField(label, mask, names);
            if (picked == mask) return;
            Record("Size Pieces");
            for (int p = 0; p < n; p++)
            {
                bool now = (picked & (1 << p)) != 0;
                string id = Pattern.pieces[p].id;
                if (now && !d.pieceIds.Contains(id)) d.pieceIds.Add(id);
                else if (!now) d.pieceIds.Remove(id);
            }
        }

        // ---- Bottom strip --------------------------------------------------------------------

        private static GUIContent warnIcon;

        /// <summary>
        /// Along the window's bottom: what the mouse and the keys do now, and at the right the pattern's checks, in view
        /// whatever the side panel shows. A click on the checks lists them.
        /// </summary>
        private void DrawBottomStrip()
        {
            var strip = new Rect(0f, position.height - StripHeight, position.width, StripHeight);
            EditorGUI.DrawRect(strip, WindowBackground);
            float edge = EditorGUIUtility.isProSkin ? 0.13f : 0.6f;
            EditorGUI.DrawRect(new Rect(strip.x, strip.y, strip.width, 1f), new Color(edge, edge, edge));
            List<string> problems = Checks();
            float right = strip.xMax - 6f;
            if (problems.Count == 0)
            {
                var ready = new GUIContent("Ready to simulate", "The pattern's checks found nothing: every edge is sewn or an opening, and the seams' sides match.");
                float w = EditorStyles.miniLabel.CalcSize(ready).x;
                right -= w;
                GUI.Label(new Rect(right, strip.y + 2f, w, strip.height - 3f), ready, EditorStyles.miniLabel);
            }
            else
            {
                if (warnIcon == null) warnIcon = EditorGUIUtility.IconContent("console.warnicon.sml");
                var content = new GUIContent(" " + problems.Count + (problems.Count == 1 ? " check" : " checks"), warnIcon != null ? warnIcon.image : null, "What the pattern's checks found. Click to list them.");
                float w = Mathf.Ceil(EditorStyles.miniButton.CalcSize(content).x) + 4f;
                right -= w;
                var button = new Rect(right, strip.y + 2f, w, strip.height - 3f);
                if (GUI.Button(button, content, EditorStyles.miniButton)) PopupWindow.Show(button, new ChecksPopup(problems));
            }
            float width = right - 16f;
            string actions = width > 60f ? ActionHintLine(width) : null;
            if (!string.IsNullOrEmpty(actions)) GUI.Label(new Rect(8f, strip.y + 2f, width, strip.height - 3f), actions, EditorStyles.miniLabel);
        }

        /// <summary>The pattern's checks, listed above the strip.</summary>
        private sealed class ChecksPopup : PopupWindowContent
        {
            private const float Width = 380f;
            private readonly List<string> problems;
            private Vector2 scroll;

            public ChecksPopup(List<string> problems) { this.problems = new List<string>(problems); }

            public override Vector2 GetWindowSize()
            {
                float height = 30f;
                foreach (string problem in problems) height += Mathf.Max(40f, EditorStyles.helpBox.CalcHeight(new GUIContent(problem), Width - 60f) + 8f) + 3f;
                return new Vector2(Width, Mathf.Min(420f, height));
            }

            public override void OnGUI(Rect rect)
            {
                GUILayout.Label("Checks", EditorStyles.boldLabel);
                scroll = GUILayout.BeginScrollView(scroll);
                foreach (string problem in problems) EditorGUILayout.HelpBox(problem, MessageType.Warning);
                GUILayout.EndScrollView();
            }
        }
    }
}
