using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UMA.ClothesDesigner.Editor
{
    /// <summary>
    /// The Pattern Canvas's two hint lines: the action hints in the strip along the window's bottom, and the status line
    /// over the canvas's bottom edge. The action line lists what the mouse and the keys
    /// do now: it is worked out from the mode, the tool and what is selected each time it is drawn, so it cannot go out of
    /// date. The status line holds movement hints and what the last action did. Every hint names something the
    /// canvas's input handling does (HandleCanvasInput, HandleDrawInput, HandleSewClick, HandleEditingKeys) or, for
    /// curves, a side-panel field; when one of those changes, change its hint here.
    /// </summary>
    public sealed partial class PatternCanvasWindow
    {
        private const string HintSeparator = "  |  ";
        private const string NudgeHint = "Arrow keys: nudge 1 mm (Shift: 1 cm)";
        private const string ZoomHint = "Scroll: zoom";
        private const string PanHint = "Middle-drag or Alt+drag: pan";
        private const string StraightHint = "Straight again: untick Curved in the side panel";

        private readonly List<string> hintParts = new List<string>();
        private string hintKey, hintText;

        /// <summary>Ctrl, or Cmd on a Mac: the key <see cref="EditorGUI.actionKey"/> reads.</summary>
        private static string ActionKeyName => Application.platform == RuntimePlatform.OSXEditor ? "Cmd" : "Ctrl";

        /// <summary>The status line, along the bottom of the canvas (the action hints are in the strip under it).</summary>
        private void DrawStatusLine(Rect canvas)
        {
            float width = canvas.width - 16f;
            // A refusal (an edge that cannot be sewn) stands out from the hints.
            if (!string.IsNullOrEmpty(status)) GUI.Label(new Rect(canvas.x + 8f, canvas.yMax - 22f, width, 20f), status, status == problemStatus ? ProblemStyle : EditorStyles.whiteMiniLabel);
        }

        private static GUIStyle problemStyle;

        private static GUIStyle ProblemStyle
        {
            get
            {
                if (problemStyle == null)
                {
                    problemStyle = new GUIStyle(EditorStyles.whiteMiniLabel) { fontStyle = FontStyle.Bold };
                    problemStyle.normal.textColor = new Color(1f, 0.78f, 0.25f);
                }
                return problemStyle;
            }
        }

        /// <summary>
        /// The action hints as one line no wider than <paramref name="width"/>: the hints are in order of use, and those
        /// at the end are left out when the canvas is too narrow for them all. Null when there are none (the UVs tab).
        /// </summary>
        private string ActionHintLine(float width)
        {
            hintParts.Clear();
            CollectActionHints(hintParts);
            if (hintParts.Count == 0) return null;
            string all = string.Join(HintSeparator, hintParts);
            string key = all + "|" + width;
            if (key == hintKey) return hintText;
            GUIStyle style = EditorStyles.whiteMiniLabel;
            string text = all;
            for (int count = hintParts.Count - 1; count >= 1 && style.CalcSize(new GUIContent(text)).x > width; count--)
                text = string.Join(HintSeparator, hintParts.GetRange(0, count));
            hintKey = key;
            hintText = text;
            return text;
        }

        /// <summary>What the mouse and the keys do in this mode, with this tool and this selection, most used first.</summary>
        private void CollectActionHints(List<string> hints)
        {
            if (Pattern == null) return;
            if (mode == CanvasMode.Edit) CollectEditHints(hints);
            else if (mode == CanvasMode.Sew) CollectSewHints(hints);
            else if (mode == CanvasMode.Draw) CollectDrawHints(hints);
        }

        /// <summary>Edit mode: during a drag its keys; otherwise what can be done with the selection (in the order a move picks what it moves).</summary>
        private void CollectEditHints(List<string> hints)
        {
            string ctrl = ActionKeyName;
            PatternPiece piece = selectedPiece >= 0 && selectedPiece < Pattern.pieces.Count ? Pattern.pieces[selectedPiece] : null;
            if (dragging)
            {
                bool pointMoves = selectedPoint >= 0 || (selectedLine >= 0 && lineHandle >= 0);
                if (pointMoves) hints.Add("Shift: round to whole centimetres");
                if (!dragOnAxis && MoveAxis == CanvasMoveAxis.Free) hints.Add(ctrl + ": across only, or up and down only");
                hints.Add("Esc: cancel the move");
                if (SnapOn) hints.Add("Snap (toolbar) lines it up with points nearby");
                return;
            }
            if (selectedPart >= 0 && selectedPart < Pattern.parts.Count)
            {
                hints.Add("Drag: move the part");
                hints.Add(NudgeHint);
                hints.Add(ctrl + "+D: duplicate it");
                hints.Add("Delete: remove it");
            }
            else if (selectedTack >= 0 && selectedTack < Pattern.tacks.Count)
            {
                hints.Add("Drag an end: move it");
                hints.Add(NudgeHint);
                hints.Add(ctrl + "+D: duplicate it");
                hints.Add("Delete: remove the " + (Pattern.tacks[selectedTack].button ? "button" : "tack"));
            }
            else if (piece == null)
            {
                hints.Add("Click a piece, an edge or a point: select it");
                hints.Add("Double-click an edge: add a point");
                hints.Add("Drag: move (Shift+drag: the whole piece)");
                hints.Add("Right-click a piece: its menu");
                hints.Add(ZoomHint);
                hints.Add(PanHint);
                hints.Add(ctrl + "+Z: undo");
            }
            else if (selectedLine >= 0 && selectedLine < piece.lines.Count)
            {
                hints.Add("Drag a point: move it (Shift while dragging: whole cm)");
                hints.Add("Drag the line: move all of it");
                hints.Add(NudgeHint);
                hints.Add(ctrl + "+D: duplicate it");
                hints.Add("Delete: remove the line");
            }
            else if (selectedDart >= 0 && selectedDart < piece.darts.Count)
            {
                if (piece.darts[selectedDart].kind == DartKind.Double)
                {
                    hints.Add("Drag a point: move that end");
                    hints.Add("Drag the dart: move all of it");
                }
                else
                {
                    hints.Add("Drag its point: shape the dart");
                    hints.Add("Drag the dart: slide it along its edge");
                }
                hints.Add(NudgeHint);
                hints.Add(ctrl + "+D: duplicate it");
                hints.Add("Delete: remove the dart");
            }
            else if (selectedPleat >= 0 && selectedPleat < piece.pleats.Count)
            {
                hints.Add("Drag a fold line: slide the pleat along its edge");
                hints.Add(NudgeHint);
                hints.Add(ctrl + "+D: duplicate it");
                hints.Add("Delete: remove the pleat");
            }
            else if (selectedEdge >= 0 && selectedEdge < piece.edges.Count && selectedHandle >= 0)
            {
                hints.Add("Drag a blue handle: shape the curve");
                hints.Add("Arrow keys: nudge the handle 1 mm (Shift: 1 cm)");
                hints.Add("Double-click the edge: add a point");
                hints.Add(StraightHint);
            }
            else if (selectedEdge >= 0 && selectedEdge < piece.edges.Count && selectedPoint < 0)
            {
                hints.Add("Double-click the edge: add a point");
                if (piece.edges[selectedEdge].curved)
                {
                    hints.Add("Drag a blue handle: shape the curve");
                    hints.Add(NudgeHint);
                    hints.Add(StraightHint);
                }
                else
                {
                    hints.Add("Curve it: tick Curved in the side panel, then drag its two handles");
                    hints.Add(NudgeHint);
                }
                hints.Add("Shift+drag: move the whole piece");
            }
            else if (selectedPoint >= 0 && selectedPoint < piece.points.Count)
            {
                hints.Add("Drag: move the point (Shift while dragging: whole cm)");
                hints.Add(NudgeHint);
                hints.Add("Delete: remove the point");
                hints.Add("To curve: click an edge beside it, tick Curved in the side panel");
            }
            else
            {
                hints.Add("Click an edge or a point: select it");
                hints.Add("Double-click an edge: add a point");
                hints.Add("Shift+drag: move the piece from anywhere on it");
                hints.Add("Right-click: mirror, turn, duplicate or delete it");
                hints.Add(NudgeHint);
                hints.Add(ctrl + "+D: duplicate the piece");
                hints.Add(ZoomHint);
                hints.Add(PanHint);
            }
        }

        /// <summary>Sew mode: what the next click does, from what has been chosen so far.</summary>
        private void CollectSewHints(List<string> hints)
        {
            if (sewFromPiece < 0)
            {
                hints.Add("Click a free (white) edge, then the edge to sew it to");
                hints.Add("Click a sewn edge: Unsew and Reverse are in the side panel");
                hints.Add("Or a line inside a piece, then the edge to sew onto it");
                hints.Add(ZoomHint);
                hints.Add(PanHint);
            }
            else if (sewFromEdge < 0)
            {
                hints.Add("Click the edge of another piece: it is sewn onto this line");
                hints.Add("Click empty canvas: cancel");
            }
            else if (sewTargets.Count == 0)
            {
                hints.Add("Click the edge to sew it to");
                hints.Add("Shift-click several edges, then Enter: share it out between them");
                hints.Add("Click a line inside a piece: sew it onto the line");
                hints.Add("Click it again or empty canvas: cancel");
            }
            else
            {
                hints.Add("Shift-click: add another edge");
                hints.Add("Enter: sew the first edge to them, in the order clicked");
                hints.Add("Click empty canvas: cancel");
                hints.Add("A click without Shift sews to that edge alone");
            }
        }

        /// <summary>Draw mode: what a click does with this tool, and the keys while a line or a cut is being drawn.</summary>
        private void CollectDrawHints(List<string> hints)
        {
            string ctrl = ActionKeyName;
            bool free = MoveAxis == CanvasMoveAxis.Free;
            if (drawTool == DrawTool.Part)
            {
                hints.Add("Click on a piece: add a part there");
            }
            else if (drawTool == DrawTool.Tack)
            {
                if (tackFromPiece < 0) hints.Add(newTackIsButton ? "Click on a piece: where the button is sewn on" : "Click on a piece: the tack's first point");
                else
                {
                    hints.Add(newTackIsButton ? "Click the point it buttons through, on the same piece or another" : "Click the point it is held to, on the same piece or another");
                    hints.Add("Esc: cancel");
                }
            }
            else if (drawTool == DrawTool.Cut && !KnifePath)
            {
                if (drawPoints.Count == 0) hints.Add("Click on a piece: where the cut starts");
                else
                {
                    hints.Add("Click where the cut ends: it runs straight across the whole piece");
                    if (free) hints.Add(ctrl + ": level or upright from the first point");
                    hints.Add("Esc: cancel");
                }
            }
            else
            {
                bool cut = drawTool == DrawTool.Cut;
                string what = cut ? "cut" : drawTool == DrawTool.Hole ? "hole" : drawTool == DrawTool.Fold ? "fold line" : "seam line";
                if (drawPoints.Count == 0) hints.Add("Click on a piece: the first point of the " + what);
                else
                {
                    hints.Add("Click: next point");
                    hints.Add(cut ? "Double-click or Enter: cut" : drawTool == DrawTool.Hole ? "Double-click or Enter: finish (3 points or more)" : "Double-click or Enter: finish");
                    hints.Add("Backspace: take the last point back");
                    hints.Add("Esc: cancel");
                    if (free) hints.Add(ctrl + ": level or upright from the last point");
                }
            }
            hints.Add("Shift: whole centimetres");
            if (drawPoints.Count > 0 || tackFromPiece >= 0) return;
            // What the tools made stays selected: Delete (or Backspace) takes it away again.
            if (selectedPart >= 0 && selectedPart < Pattern.parts.Count) hints.Add("Delete: remove the selected part");
            else if (selectedTack >= 0 && selectedTack < Pattern.tacks.Count) hints.Add("Delete: remove the selected " + (Pattern.tacks[selectedTack].button ? "button" : "tack"));
            else if (selectedPiece >= 0 && selectedPiece < Pattern.pieces.Count && selectedLine >= 0 && selectedLine < Pattern.pieces[selectedPiece].lines.Count)
                hints.Add("Delete: remove the selected line");
            hints.Add(ZoomHint);
            hints.Add(PanHint);
        }
    }
}
