using System;
using UMA.HairCards.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace UMA.HairCards.Editor
{
    /// <summary>Lighting setups for judging hair in the Look Preview.</summary>
    internal enum HairLookLighting
    {
        Studio,
        OutdoorSun,
        Backlit,
        Overcast,
        NightPointLight
    }

    /// <summary>One light of a look preset. Angles are relative to the viewer: yaw 0 lights the
    /// side facing the camera, yaw 180 lights the far side (a rim/back light).</summary>
    internal struct HairLookLight
    {
        internal LightType type;
        internal float pitch, yaw;
        internal Color color;
        internal float intensity;
        internal bool shadows;
        /// <summary>Point lights: distance from the hair centre in hair-radius units.</summary>
        internal float distance;
    }

    internal sealed class HairLookPreset
    {
        internal string label;
        internal HairLookLight[] lights;
        internal Color ambientSky, ambientEquator, ambientGround, background;

        internal static readonly string[] Labels = { "Studio", "Outdoor sun", "Backlit", "Overcast", "Night / point light" };

        internal static HairLookPreset Get(HairLookLighting lighting)
        {
            switch (lighting)
            {
                case HairLookLighting.OutdoorSun:
                    return new HairLookPreset
                    {
                        label = Labels[1],
                        lights = new[]
                        {
                            Directional(58f, -35f, new Color(1f, 0.95f, 0.86f), 1.75f, true),
                            Directional(15f, 150f, new Color(0.6f, 0.72f, 1f), 0.2f, false)
                        },
                        ambientSky = new Color(0.36f, 0.45f, 0.6f), ambientEquator = new Color(0.27f, 0.3f, 0.34f),
                        ambientGround = new Color(0.16f, 0.14f, 0.12f), background = new Color(0.5f, 0.64f, 0.82f)
                    };
                case HairLookLighting.Backlit:
                    return new HairLookPreset
                    {
                        label = Labels[2],
                        lights = new[]
                        {
                            Directional(30f, 165f, new Color(1f, 0.96f, 0.9f), 2.6f, true),
                            Directional(15f, -155f, new Color(0.9f, 0.93f, 1f), 1.4f, false),
                            Directional(5f, 15f, new Color(0.7f, 0.78f, 0.95f), 0.15f, false)
                        },
                        ambientSky = new Color(0.12f, 0.13f, 0.16f), ambientEquator = new Color(0.09f, 0.1f, 0.12f),
                        ambientGround = new Color(0.05f, 0.05f, 0.06f), background = new Color(0.09f, 0.1f, 0.12f)
                    };
                case HairLookLighting.Overcast:
                    return new HairLookPreset
                    {
                        label = Labels[3],
                        lights = new[] { Directional(65f, 10f, new Color(0.92f, 0.95f, 1f), 0.6f, false) },
                        ambientSky = new Color(0.7f, 0.73f, 0.78f), ambientEquator = new Color(0.56f, 0.58f, 0.61f),
                        ambientGround = new Color(0.33f, 0.33f, 0.33f), background = new Color(0.66f, 0.68f, 0.71f)
                    };
                case HairLookLighting.NightPointLight:
                    return new HairLookPreset
                    {
                        label = Labels[4],
                        lights = new[]
                        {
                            new HairLookLight { type = LightType.Point, pitch = 35f, yaw = -50f, color = new Color(1f, 0.7f, 0.42f),
                                intensity = 0.9f, shadows = true, distance = 2.4f },
                            Directional(20f, 170f, new Color(0.5f, 0.6f, 1f), 0.18f, false)
                        },
                        ambientSky = new Color(0.04f, 0.05f, 0.09f), ambientEquator = new Color(0.03f, 0.035f, 0.06f),
                        ambientGround = new Color(0.02f, 0.02f, 0.03f), background = new Color(0.025f, 0.03f, 0.055f)
                    };
                default:
                    return new HairLookPreset
                    {
                        label = Labels[0],
                        lights = new[]
                        {
                            Directional(35f, -40f, new Color(1f, 0.97f, 0.92f), 1.25f, true),
                            Directional(8f, 55f, new Color(0.82f, 0.88f, 1f), 0.35f, false),
                            Directional(25f, 160f, Color.white, 1.0f, false)
                        },
                        ambientSky = new Color(0.3f, 0.31f, 0.34f), ambientEquator = new Color(0.24f, 0.24f, 0.26f),
                        ambientGround = new Color(0.14f, 0.13f, 0.13f), background = new Color(0.3f, 0.31f, 0.34f)
                    };
            }
        }

        private static HairLookLight Directional(float pitch, float yaw, Color color, float intensity, bool shadows) =>
            new HairLookLight { type = LightType.Directional, pitch = pitch, yaw = yaw, color = color, intensity = intensity, shadows = shadows };
    }

    /// <summary>
    /// Renders a groom's generated hair cards on its source mesh in an isolated preview scene, under
    /// a chosen lighting preset. Works without a window. Owns everything it creates; call Dispose.
    /// Previewing never writes to the groom or its resources.
    /// </summary>
    internal sealed class HairLookPreview : IDisposable
    {
        internal const string ObjectPrefix = "Hair Look Preview";
        private const float FieldOfView = 24f;
        private const int MaxLights = 4;

        private Scene scene;
        private Camera camera;
        private readonly Light[] lights = new Light[MaxLights];
        private GameObject headObject, hairObject;
        private MeshFilter headFilter, hairFilter;
        private MeshRenderer headRenderer, hairRenderer;
        private Material skinMaterial;
        private RenderTexture target;
        private HairGroomRuntimeAPI.GeneratedHair generated;

        private HairGroomAsset builtGroom;
        private int geometryStamp, materialStamp;
        private double lastBuildTime = double.NegativeInfinity;
        private bool needsWarmup = true;
        private HairLookLighting lastLighting = (HairLookLighting)(-1);

        /// <summary>Seconds that must pass between two rebuilds caused by groom edits (0 = always rebuild at once).</summary>
        internal double MinRebuildSeconds { get; set; }
        /// <summary>True while a groom edit has been seen but the rebuild is waiting for <see cref="MinRebuildSeconds"/>.</summary>
        internal bool RebuildPending { get; private set; }
        internal int CardCount => generated?.Build?.cardCount ?? 0;
        internal int VertexCount => generated?.Build?.vertexCount ?? 0;
        internal int TriangleCount => generated?.Build?.triangleCount ?? 0;
        internal Bounds HairBounds { get; private set; }
        internal bool HasHair => generated?.Mesh != null;
        internal string Status { get; private set; } = string.Empty;
        internal int BuildCount { get; private set; }
        internal RenderTexture Target => target;
        internal bool IsDisposed { get; private set; }
        /// <summary>True when the source character faces -Z (detected from the nose); UMA characters face +Z.</summary>
        internal bool FacesBackward { get; private set; }

        /// <summary>
        /// Guesses whether the head faces -Z. Along the centre line, the middle of the skull is found
        /// from the head's front and back near the top of the hair; lower down, the nose and chin stick
        /// out much further in front of that middle than the back of the neck does behind it.
        /// </summary>
        internal static bool DetectFacesBackward(Mesh source, Bounds hair)
        {
            if (source == null || !source.isReadable || hair.size == Vector3.zero) return false;
            Vector3[] vertices = source.vertices;
            Vector3 c = hair.center;
            float halfWidth = Mathf.Max(0.005f, hair.extents.x * 0.25f);
            float reach = hair.extents.magnitude * 1.5f;
            if (!ExtentZ(vertices, c, halfWidth, reach, c.y - hair.size.y * 0.1f, c.y + hair.size.y * 0.25f, out float skullMin, out float skullMax))
                return false;
            if (!ExtentZ(vertices, c, halfWidth, reach, hair.min.y - hair.size.y * 0.35f, hair.min.y + hair.size.y * 0.15f, out float faceMin, out float faceMax))
                return false;
            float middle = (skullMin + skullMax) * 0.5f;
            return middle - faceMin > (faceMax - middle) * 1.15f;
        }

        private static bool ExtentZ(Vector3[] vertices, Vector3 c, float halfWidth, float reach, float yMin, float yMax,
            out float min, out float max)
        {
            min = float.PositiveInfinity;
            max = float.NegativeInfinity;
            int count = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = vertices[i];
                if (Mathf.Abs(v.x - c.x) > halfWidth || v.y < yMin || v.y > yMax || Mathf.Abs(v.z - c.z) > reach) continue;
                min = Mathf.Min(min, v.z);
                max = Mathf.Max(max, v.z);
                count++;
            }
            return count >= 4;
        }

        /// <summary>Change stamp of what the generated cards depend on: the groom and its card profiles and atlases.</summary>
        internal static int GeometryStamp(HairGroomAsset groom)
        {
            if (groom == null) return 0;
            unchecked
            {
                int stamp = 17 * 31 + EditorUtility.GetDirtyCount(groom);
                if (groom.Groups != null)
                    foreach (HairGroup group in groom.Groups)
                    {
                        stamp = stamp * 31 + (group?.profile != null ? EditorUtility.GetDirtyCount(group.profile) : 0);
                        stamp = stamp * 31 + (group?.atlas != null ? EditorUtility.GetDirtyCount(group.atlas) : 0);
                    }
                return stamp;
            }
        }

        /// <summary>Change stamp of the hair materials (copied onto the preview, so re-applied when edited).</summary>
        internal static int MaterialStamp(HairGroomAsset groom)
        {
            if (groom?.Groups == null) return 0;
            unchecked
            {
                int stamp = 23;
                foreach (HairGroup group in groom.Groups)
                {
                    stamp = stamp * 31 + (group?.atlas?.material != null ? EditorUtility.GetDirtyCount(group.atlas.material) : 0);
                    stamp = stamp * 31 + (group?.atlas?.secondPassMaterial != null ? EditorUtility.GetDirtyCount(group.atlas.secondPassMaterial) : 0);
                }
                return stamp;
            }
        }

        /// <summary>True when the next Render would show something different for this groom.</summary>
        internal bool NeedsRefresh(HairGroomAsset groom) =>
            groom != builtGroom || RebuildPending || (groom != null && (GeometryStamp(groom) != geometryStamp || MaterialStamp(groom) != materialStamp));

        /// <summary>Forces the next Render to regenerate the hair cards.</summary>
        internal void Invalidate() { builtGroom = null; }

        /// <summary>
        /// Renders the groom. <paramref name="yaw"/> 0 is the front view, 90 the character's left side;
        /// <paramref name="zoom"/> 1 frames the hair, smaller is closer. <paramref name="lightYaw"/>
        /// turns the light rig around the head. Returns the preview's own RenderTexture (do not destroy it).
        /// </summary>
        internal RenderTexture Render(HairGroomAsset groom, HairLookLighting lighting, float yaw, float pitch,
            float zoom, int width, int height, float lightYaw = 0f)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(HairLookPreview));
            width = Mathf.Clamp(width, 8, 4096);
            height = Mathf.Clamp(height, 8, 4096);
            EnsureScene();
            EnsureTarget(width, height);
            UpdateHair(groom);
            if (lighting != lastLighting) { lastLighting = lighting; needsWarmup = true; }

            HairLookPreset preset = HairLookPreset.Get(lighting);
            Bounds frame = HasHair ? HairBounds : headRenderer.bounds;
            if (frame.size == Vector3.zero) frame = new Bounds(Vector3.zero, Vector3.one * 0.3f);
            float radius = Mathf.Max(0.01f, frame.extents.magnitude);
            float distance = radius / Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f * Mathf.Clamp(zoom, 0.1f, 10f);
            float aspect = (float)width / height;
            if (aspect < 1f) distance /= Mathf.Max(0.35f, aspect);

            // Yaw 0 looks at the character's face, so the camera sits on the face side looking back.
            float cameraYaw = (FacesBackward ? 0f : 180f) + yaw;
            Quaternion rotation = Quaternion.Euler(Mathf.Clamp(pitch, -89f, 89f), cameraYaw, 0f);
            camera.transform.SetPositionAndRotation(frame.center - rotation * Vector3.forward * distance, rotation);
            camera.nearClipPlane = Mathf.Max(0.001f, distance * 0.02f);
            camera.farClipPlane = distance * 20f + radius * 4f;
            camera.fieldOfView = FieldOfView;
            camera.aspect = aspect;
            camera.backgroundColor = preset.background;
            ConfigureLights(preset, frame.center, radius, cameraYaw + lightYaw);

            bool async = ShaderUtil.allowAsyncCompilation;
            Unsupported.SetOverrideLightingSettings(scene);
            try
            {
                ApplyAmbient(preset);
                camera.targetTexture = target;
                if (needsWarmup)
                {
                    // The first render of a new setup uses a stale shadow map; render it twice.
                    ShaderUtil.allowAsyncCompilation = false;
                    camera.Render();
                    needsWarmup = false;
                }
                camera.Render();
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                Unsupported.RestoreOverrideLightingSettings();
            }
            return target;
        }

        /// <summary>Copies the last render into a new readable texture (the caller destroys it).</summary>
        internal Texture2D ReadBack()
        {
            if (target == null) return null;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false)
            { name = ObjectPrefix + " Capture", hideFlags = HideFlags.HideAndDontSave };
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            return texture;
        }

        private void EnsureScene()
        {
            if (scene.IsValid() && camera != null) return;
            ReleaseScene();
            scene = EditorSceneManager.NewPreviewScene();
            needsWarmup = true;
            camera = Create("Camera").AddComponent<Camera>();
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.allowHDR = false;
            camera.allowMSAA = true;
            for (int i = 0; i < MaxLights; i++)
            {
                lights[i] = Create("Light " + i).AddComponent<Light>();
                lights[i].enabled = false;
            }
            headObject = Create("Head");
            headFilter = headObject.AddComponent<MeshFilter>();
            headRenderer = headObject.AddComponent<MeshRenderer>();
            hairObject = Create("Hair");
            hairFilter = hairObject.AddComponent<MeshFilter>();
            hairRenderer = hairObject.AddComponent<MeshRenderer>();
            if (skinMaterial == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                skinMaterial = new Material(lit) { name = ObjectPrefix + " Skin", hideFlags = HideFlags.HideAndDontSave };
                Color skin = new Color(0.78f, 0.6f, 0.5f);
                skinMaterial.SetColor("_BaseColor", skin);
                skinMaterial.SetColor("_Color", skin);
                skinMaterial.SetFloat("_Smoothness", 0.28f);
                skinMaterial.SetFloat("_Glossiness", 0.28f);
            }
        }

        private GameObject Create(string name)
        {
            var go = new GameObject(ObjectPrefix + " " + name) { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }

        private void EnsureTarget(int width, int height)
        {
            if (target != null && target.width == width && target.height == height) return;
            ReleaseTarget();
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            { name = ObjectPrefix + " Target", antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave };
            target.Create();
            needsWarmup = true;
        }

        private void UpdateHair(HairGroomAsset groom)
        {
            Mesh source = groom != null ? groom.SourceMesh : null;
            if (headFilter.sharedMesh != source)
            {
                headFilter.sharedMesh = source;
                int count = source != null ? Mathf.Max(1, source.subMeshCount) : 1;
                var skins = new Material[count];
                for (int i = 0; i < count; i++) skins[i] = skinMaterial;
                headRenderer.sharedMaterials = skins;
                needsWarmup = true;
            }
            if (groom == null)
            {
                ClearHair();
                builtGroom = null;
                Status = "No groom.";
                return;
            }

            int geometry = GeometryStamp(groom);
            int materials = MaterialStamp(groom);
            bool rebuild = groom != builtGroom || geometry != geometryStamp || !HasHair && builtGroom == null;
            if (rebuild && groom == builtGroom && MinRebuildSeconds > 0d &&
                EditorApplication.timeSinceStartup - lastBuildTime < MinRebuildSeconds)
            {
                RebuildPending = true;
                rebuild = false;
            }
            if (rebuild)
            {
                RebuildPending = false;
                bool newGroom = groom != builtGroom;
                if (newGroom) needsWarmup = true;
                builtGroom = groom;
                geometryStamp = geometry;
                materialStamp = materials;
                lastBuildTime = EditorApplication.timeSinceStartup;
                ClearHair();
                try
                {
                    generated = HairGroomRuntimeAPI.Generate(groom);
                    if (generated.Mesh != null) generated.Mesh.hideFlags = HideFlags.HideAndDontSave;
                    HairGroomRuntimeAPI.ApplyTo(generated, hairFilter, hairRenderer, null);
                    HairBounds = generated.Mesh != null ? generated.Mesh.bounds : default;
                    if (newGroom) FacesBackward = DetectFacesBackward(groom.SourceMesh, HairBounds);
                    BuildCount++;
                    Status = generated.Mesh != null && CardCount > 0 ? string.Empty : "The groom generates no cards yet.";
                }
                catch (Exception exception)
                {
                    ClearHair();
                    Status = "Could not generate the hair: " + exception.Message;
                }
            }
            else if (materials != materialStamp && generated != null)
            {
                materialStamp = materials;
                HairGroomRuntimeAPI.ApplyTo(generated, hairFilter, hairRenderer, null);
            }
        }

        private void ConfigureLights(HairLookPreset preset, Vector3 center, float radius, float rigYaw)
        {
            for (int i = 0; i < MaxLights; i++)
            {
                Light light = lights[i];
                if (i >= preset.lights.Length) { light.enabled = false; continue; }
                HairLookLight spec = preset.lights[i];
                light.enabled = true;
                light.type = spec.type;
                light.color = spec.color;
                light.intensity = spec.intensity;
                light.shadows = spec.shadows ? LightShadows.Soft : LightShadows.None;
                light.shadowStrength = 0.85f;
                light.shadowBias = 0.02f;
                light.shadowNormalBias = 0.2f;
                light.renderMode = LightRenderMode.ForcePixel;
                // The light shines in the direction it faces; yaw 0 faces the same way as the camera.
                Quaternion rotation = Quaternion.Euler(spec.pitch, rigYaw + spec.yaw, 0f);
                if (spec.type == LightType.Point)
                {
                    light.range = radius * spec.distance * 4f;
                    light.transform.SetPositionAndRotation(center - rotation * Vector3.forward * radius * spec.distance, rotation);
                }
                else light.transform.SetPositionAndRotation(center - rotation * Vector3.forward * radius * 4f, rotation);
            }
        }

        private static void ApplyAmbient(HairLookPreset preset)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = preset.ambientSky;
            RenderSettings.ambientEquatorColor = preset.ambientEquator;
            RenderSettings.ambientGroundColor = preset.ambientGround;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = false;
            // URP reads the probe, not the colours: build a sky/ground gradient into it.
            var probe = new SphericalHarmonicsL2();
            Color sky = preset.ambientSky.linear, equator = preset.ambientEquator.linear, ground = preset.ambientGround.linear;
            probe.AddAmbientLight(equator);
            Color up = (sky - ground) * 0.5f;
            probe.AddDirectionalLight(Vector3.up, new Color(Mathf.Max(0f, up.r), Mathf.Max(0f, up.g), Mathf.Max(0f, up.b)), 1f);
            probe.AddDirectionalLight(Vector3.down, new Color(Mathf.Max(0f, -up.r), Mathf.Max(0f, -up.g), Mathf.Max(0f, -up.b)), 1f);
            RenderSettings.ambientProbe = probe;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = null;
        }

        private void ClearHair()
        {
            if (hairFilter != null) hairFilter.sharedMesh = null;
            if (hairRenderer != null) hairRenderer.sharedMaterials = Array.Empty<Material>();
            generated?.Dispose();
            generated = null;
            HairBounds = default;
        }

        private void ReleaseTarget()
        {
            if (target == null) return;
            if (camera != null && camera.targetTexture == target) camera.targetTexture = null;
            if (RenderTexture.active == target) RenderTexture.active = null;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            target = null;
        }

        private void ReleaseScene()
        {
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            scene = default;
            camera = null;
            Array.Clear(lights, 0, lights.Length);
            headObject = hairObject = null;
            headFilter = hairFilter = null;
            headRenderer = hairRenderer = null;
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            ClearHair();
            ReleaseTarget();
            ReleaseScene();
            if (skinMaterial != null) UnityEngine.Object.DestroyImmediate(skinMaterial);
            skinMaterial = null;
            builtGroom = null;
        }
    }
}
