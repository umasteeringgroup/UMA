using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    /// <summary>
    /// Shows the groom's generated cards on its source mesh with the real hair materials, under
    /// fixed lighting presets in its own preview scene (independent of the Scene view lighting).
    /// </summary>
    public sealed class HairLookPreviewWindow : EditorWindow
    {
        internal enum View { Front, ThreeQuarter, Side, Back }

        [SerializeField] private HairLookLighting lighting = HairLookLighting.Studio;
        [SerializeField] private float yaw = 30f;
        [SerializeField] private float pitch = 6f;
        [SerializeField] private float zoom = 1f;
        [SerializeField] private float lightYaw;
        [SerializeField] private bool turntable;
        [SerializeField] private bool rotateLights;
        [SerializeField] private float turntableSpeed = 30f;
        [SerializeField] private HairGroomAsset lastGroom;

        private HairLookPreview preview;
        private bool visible;
        private double lastTick;
        private double nextChangeCheck;

        internal HairLookLighting Lighting { get => lighting; set => lighting = value; }
        internal float Yaw => yaw;
        internal float Pitch => pitch;
        internal float Zoom => zoom;
        internal float LightYaw => lightYaw;
        internal bool Turntable { get => turntable; set => turntable = value; }
        internal bool RotateLights { get => rotateLights; set => rotateLights = value; }
        internal float TurntableSpeed { get => turntableSpeed; set => turntableSpeed = Mathf.Clamp(value, 5f, 180f); }
        internal HairLookPreview Preview => preview ??= new HairLookPreview { MinRebuildSeconds = 0.25d };

        [MenuItem("UMA/Hair Cards/Hair Look Preview", priority = 214)]
        public static void Open()
        {
            var window = GetWindow<HairLookPreviewWindow>();
            window.Show();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Hair Look Preview");
            minSize = new Vector2(320f, 360f);
            EditorApplication.update += Tick;
            Undo.undoRedoPerformed += Repaint;
            lastTick = EditorApplication.timeSinceStartup;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            Undo.undoRedoPerformed -= Repaint;
            preview?.Dispose();
            preview = null;
        }

        private void OnBecameVisible() { visible = true; lastTick = EditorApplication.timeSinceStartup; }
        private void OnBecameInvisible() => visible = false;
        private void OnSelectionChange() => Repaint();

        /// <summary>The groom open in the Hair Card Stage, else the selected groom, else the last one shown.</summary>
        internal HairGroomAsset ResolveGroom()
        {
            HairGroomAsset groom = HairCardStage.ActiveStage?.Groom;
            if (groom == null) groom = Selection.activeObject as HairGroomAsset;
            if (groom != null) lastGroom = groom;
            return lastGroom;
        }

        internal void SetView(View view)
        {
            yaw = view switch { View.Front => 0f, View.ThreeQuarter => 35f, View.Side => 90f, _ => 180f };
            pitch = 6f;
            Repaint();
        }

        internal void FrameHair()
        {
            zoom = 1f;
            Repaint();
        }

        /// <summary>Advances the turntable by <paramref name="seconds"/>.</summary>
        internal void AdvanceTurntable(float seconds)
        {
            if (!turntable) return;
            float step = turntableSpeed * seconds;
            if (rotateLights) lightYaw = Mathf.Repeat(lightYaw + step, 360f);
            else yaw = Mathf.Repeat(yaw + step, 360f);
        }

        internal RenderTexture RenderPreview(int width, int height) =>
            Preview.Render(ResolveGroom(), lighting, yaw, pitch, zoom, width, height, lightYaw);

        private void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            float delta = (float)(now - lastTick);
            lastTick = now;
            if (!visible) return;
            if (turntable)
            {
                AdvanceTurntable(Mathf.Min(delta, 0.1f));
                Repaint();
                return;
            }
            if (now < nextChangeCheck) return;
            nextChangeCheck = now + 0.15d;
            if (preview == null || preview.NeedsRefresh(ResolveGroom())) Repaint();
        }

        private void OnGUI()
        {
            HairGroomAsset groom = ResolveGroom();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                lighting = (HairLookLighting)EditorGUILayout.Popup((int)lighting, HairLookPreset.Labels,
                    EditorStyles.toolbarPopup, GUILayout.Width(130f));
                if (GUILayout.Button(new GUIContent("Frame Hair", "Centre the view on the hair and reset the zoom."),
                    EditorStyles.toolbarButton)) FrameHair();
                GUILayout.FlexibleSpace();
                turntable = GUILayout.Toggle(turntable, new GUIContent("Turntable",
                    "Keep turning the view around the head. Only runs while this window is visible."), EditorStyles.toolbarButton);
                rotateLights = GUILayout.Toggle(rotateLights, new GUIContent("Rotate lights",
                    "The turntable turns the lights around the head instead of the view."), EditorStyles.toolbarButton);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Front", EditorStyles.miniButtonLeft)) SetView(View.Front);
                if (GUILayout.Button("Three-quarter", EditorStyles.miniButtonMid)) SetView(View.ThreeQuarter);
                if (GUILayout.Button("Side", EditorStyles.miniButtonMid)) SetView(View.Side);
                if (GUILayout.Button("Back", EditorStyles.miniButtonRight)) SetView(View.Back);
            }
            using (new EditorGUI.DisabledScope(!turntable))
                turntableSpeed = EditorGUILayout.Slider(new GUIContent("Turntable speed",
                    "Degrees per second."), turntableSpeed, 5f, 180f);

            if (groom == null)
            {
                EditorGUILayout.HelpBox("Open a groom in the Hair Card Stage, or select a Hair Groom asset, to preview it here.", MessageType.Info);
                return;
            }

            Rect rect = GUILayoutUtility.GetRect(10f, 10000f, 10f, 10000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            HandleInput(rect);
            if (Event.current.type == EventType.Repaint && rect.width > 8f && rect.height > 8f)
            {
                float scale = EditorGUIUtility.pixelsPerPoint;
                RenderTexture texture = RenderPreview(Mathf.RoundToInt(rect.width * scale), Mathf.RoundToInt(rect.height * scale));
                GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, false);
            }

            HairLookPreview p = Preview;
            EditorGUILayout.LabelField($"{groom.name}:  {p.CardCount:N0} cards,  {p.VertexCount:N0} vertices,  {p.TriangleCount:N0} triangles",
                EditorStyles.miniLabel);
            EditorGUILayout.LabelField(string.IsNullOrEmpty(p.Status)
                ? "Drag to orbit, scroll to zoom. Shows the baked hair (all enabled guides and passes), not stage-only isolation."
                : p.Status, EditorStyles.wordWrappedMiniLabel);
        }

        private void HandleInput(Rect rect)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive, rect);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when rect.Contains(e.mousePosition) && e.button == 0:
                    GUIUtility.hotControl = id;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    yaw = Mathf.Repeat(yaw - e.delta.x * 0.4f, 360f);
                    pitch = Mathf.Clamp(pitch + e.delta.y * 0.4f, -80f, 80f);
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
                case EventType.ScrollWheel when rect.Contains(e.mousePosition):
                    zoom = Mathf.Clamp(zoom * (1f + e.delta.y * 0.04f), 0.2f, 4f);
                    e.Use();
                    Repaint();
                    break;
            }
        }
    }
}
