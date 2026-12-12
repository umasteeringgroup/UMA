using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Bridges Unity APIs that changed after Unity 6.3, so UMA code calls one method on every supported version.
    /// Unity 6.7 deprecated Renderer.allowOcclusionWhenDynamic and direct AppDomain.GetAssemblies() calls;
    /// the replacement below is internal in Unity 6.3. For FindObjectsByType use UMAObjectUtility (UMAUtils.cs).
    /// </summary>
    public static class UMAUnityCompat
    {
        /// <summary>
        /// The assemblies loaded in the current domain. Unity 6.7 asks code to use CurrentAssemblies
        /// instead of AppDomain.GetAssemblies(), which can return assemblies that are already unloaded.
        /// </summary>
        public static IReadOnlyList<Assembly> GetLoadedAssemblies()
        {
#if UNITY_6000_7_OR_NEWER
            return UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies();
#else
            return System.AppDomain.CurrentDomain.GetAssemblies();
#endif
        }

        /// <summary>
        /// Renderer.allowOcclusionWhenDynamic is deprecated in Unity 6.7 (GPU occlusion culling replaces it)
        /// but still works; UMA keeps applying it until Unity removes it.
        /// </summary>
        public static bool GetAllowOcclusionWhenDynamic(Renderer renderer)
        {
#pragma warning disable CS0618 // deprecated in Unity 6.7, still functional
            return renderer.allowOcclusionWhenDynamic;
#pragma warning restore CS0618
        }

        /// <inheritdoc cref="GetAllowOcclusionWhenDynamic"/>
        public static void SetAllowOcclusionWhenDynamic(Renderer renderer, bool value)
        {
#pragma warning disable CS0618 // deprecated in Unity 6.7, still functional
            renderer.allowOcclusionWhenDynamic = value;
#pragma warning restore CS0618
        }
    }
}
