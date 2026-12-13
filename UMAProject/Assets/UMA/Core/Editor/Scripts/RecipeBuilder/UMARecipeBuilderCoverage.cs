using System.Collections.Generic;
using UnityEngine;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>
    /// How much of a slot an overlay actually draws on. An overlay above the base is blended in by its
    /// alpha (its alpha mask, or the alpha of its first texture), so where that is zero the overlay, and
    /// any colour given to it, does not show. Older packs often pair each piece with a "Color" overlay
    /// whose alpha marks the tintable cloth; for a piece with nothing tintable that alpha is empty over the
    /// whole mesh. The measure samples the alpha at the UV of every vertex of the slot.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMARecipeBuilderCoverage
    {
        private const int Size = 256;

        /// <summary>Below this share of the vertices an overlay counts as drawing nothing on the slot.</summary>
        public const float Nothing = 0.005f;

        private struct Key : System.IEquatable<Key>
        {
            public SlotDataAsset slot;
            public OverlayDataAsset overlay;

            public bool Equals(Key other)
            {
                return ReferenceEquals(slot, other.slot) && ReferenceEquals(overlay, other.overlay);
            }

            public override bool Equals(object obj)
            {
                return obj is Key other && Equals(other);
            }

            public override int GetHashCode()
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(slot) * 397 ^ System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(overlay);
            }
        }

        private static readonly Dictionary<Key, float> cache = new Dictionary<Key, float>();

        /// <summary>Forgets every measurement (after the textures or meshes may have changed).</summary>
        public static void Clear()
        {
            cache.Clear();
        }

        /// <summary>
        /// The share (0 to 1) of the slot's vertices that lie where the overlay is at least half opaque, or
        /// -1 when it cannot be measured: no mesh UVs, no texture, or an overlay that only covers a rectangle
        /// of the slot's texture.
        /// </summary>
        public static float Measure(SlotDataAsset slot, OverlayDataAsset overlay)
        {
            if (slot == null || overlay == null) return -1f;
            var key = new Key { slot = slot, overlay = overlay };
            if (cache.TryGetValue(key, out float known)) return known;
            float measured = MeasureNow(slot, overlay);
            cache[key] = measured;
            return measured;
        }

        /// <summary>True when the overlay was measured and draws on none of the slot.</summary>
        public static bool DrawsNothing(SlotDataAsset slot, OverlayDataAsset overlay)
        {
            float coverage = Measure(slot, overlay);
            return coverage >= 0f && coverage < Nothing;
        }

        private static float MeasureNow(SlotDataAsset slot, OverlayDataAsset overlay)
        {
            if (overlay.rect.width > 0f || overlay.rect.height > 0f) return -1f;
            Texture mask = overlay.alphaMask;
            if (mask == null && overlay.textureList != null && overlay.textureList.Length > 0) mask = overlay.textureList[0];
            if (mask == null) return -1f;
            UMAMeshData mesh = slot.meshData;
            Vector2[] uv = mesh != null ? mesh.uv : null;
            if (uv == null || uv.Length == 0) return -1f;

            Color32[] pixels = ReadSmall(mask);
            if (pixels == null) return -1f;
            int covered = 0;
            for (int i = 0; i < uv.Length; i++)
            {
                float u = uv[i].x - Mathf.Floor(uv[i].x);
                float v = uv[i].y - Mathf.Floor(uv[i].y);
                int x = Mathf.Min(Size - 1, (int)(u * Size));
                int y = Mathf.Min(Size - 1, (int)(v * Size));
                if (pixels[y * Size + x].a >= 128) covered++;
            }
            return covered / (float)uv.Length;
        }

        // The texture at a small size, read through a render target so it need not be readable.
        private static Color32[] ReadSmall(Texture texture)
        {
            RenderTexture target = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;
            Texture2D small = null;
            try
            {
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                small = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
                small.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                small.Apply();
                return small.GetPixels32();
            }
            catch (System.Exception)
            {
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                if (small != null) Object.DestroyImmediate(small);
            }
        }
    }
}
