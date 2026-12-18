using System;
using UnityEngine;
using System.Collections.Generic;
using System.Buffers;

namespace UMA
{
    /// <summary>
    /// Base class for UMA character generators.
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public abstract class UMAGeneratorBase : MonoBehaviour
    {
        [NonSerialized] public long atlasPreparationTicks;
        [NonSerialized] public long atlasLookupTicks;
        [NonSerialized] public long atlasGenerationTicks;
        [NonSerialized] public long atlasEarlyHits;
        public enum FitMethod { DecreaseResolution, BestFitSquare, MultipleHeuristics };

        public bool fitAtlas;
        [Tooltip("Crop shared atlas regions to the union of their slots' prepared UV bounds. Source assets remain unchanged. Unsupported sampling falls back to full textures.")]
        public bool enableSourceUVCropping;
        [Min(4), Tooltip("Source texels retained around UV bounds for filtering. Increase for distant/mipmapped content. Minimum 4.")]
        public int sourceUVCropPadding = 8;
        [NonSerialized] public GeneratorTextureQuality qualityTextures;
        [HideInInspector]
        public TextureMerge textureMerge;
        [Header("Convert Render Texture should not be used on mobile devices")]
        [Tooltip("Convert this to a normal texture. This should be OFF for mobile devices or devices that have unified memory")]
#if UNITY_ANDROID || UNITY_IOS
		public bool convertRenderTexture = false;
#else
        public bool convertRenderTexture = true;
#endif
        [Tooltip("Use Async RT conversion to avoid GPU stalls")]
        public bool useAsyncConversion = true;
        [Tooltip("Regenerate Mipmaps on conversion to avoid copying mips from GPU")]
        public bool asyncMipRegen = true;
        [Tooltip("Keep a CPU copy of converted textures so scripts can call GetPixels or EncodeToPNG on them. Off frees that copy (the size of the texture again, in system memory) once the texture is on the GPU. UMA's own save and export tools do not need it.")]
        public bool keepConvertedTexturesReadable = false;
        [Tooltip("Experimental. Compress generated Atlas and No Atlas textures on the GPU (BC3 on desktop, ETC2 on mobile), a quarter of the memory of the uncompressed texture. Takes the place of Convert Render Texture and of runtime CPU compression. Ignored on devices without compute shaders, such as WebGL. With Keep Converted Textures Readable the compressed data also stays on the CPU: GetPixels works on it, EncodeToPNG does not.")]
        public bool forceGPUTextureCompression = false;
        [Tooltip("Render generated Atlas and No Atlas textures smaller than full size, before conversion and GPU compression. Sizes are rounded down to whole 4x4 blocks and never go below 256 texels; smaller textures are left alone.")]
        public bool downsampleRenderTextures = false;
        [Range(MinimumDownsamplePercent, 100)]
        [Tooltip("Width and height of a downsampled texture, as a percentage of its full size. Used when Downsample Render Textures is on.")]
        public int downsampleRenderTexturePercent = 75;

        /// <summary>Smallest Downsample Render Texture Percent.</summary>
        public const int MinimumDownsamplePercent = 50;

        /// <summary>
        /// Downsampling never takes a width or height below this. Below 256 texels the memory saved is
        /// small (a 256x256 RGBA32 texture is 256 KB, 64 KB as BC3/ETC2), while every overlay in an atlas
        /// loses detail. It is a multiple of 4, so clamped sizes stay whole 4x4 compression blocks.
        /// </summary>
        public const int MinimumDownsampleDimension = 256;

        /// <summary>
        /// Applies Downsample Render Textures to a generated texture size. Does nothing when the
        /// setting is off.
        /// </summary>
        public void DownsampleRenderTextureSize(ref int width, ref int height)
        {
            if (!downsampleRenderTextures) return;
            width = DownsampleDimension(width, downsampleRenderTexturePercent);
            height = DownsampleDimension(height, downsampleRenderTexturePercent);
        }

        /// <summary>
        /// One downsampled dimension: <paramref name="size"/> scaled by <paramref name="percent"/>
        /// (clamped to 50..100), rounded down to a multiple of 4 for block compression, and never
        /// below <see cref="MinimumDownsampleDimension"/>. A size at or below the minimum, or 100%,
        /// is returned unchanged.
        /// </summary>
        public static int DownsampleDimension(int size, int percent)
        {
            percent = Mathf.Clamp(percent, MinimumDownsamplePercent, 100);
            if (percent >= 100 || size <= MinimumDownsampleDimension) return size;
            int scaled = (int)((long)size * percent / 100) & ~3;
            return Mathf.Clamp(scaled, MinimumDownsampleDimension, size);
        }

        [Tooltip("Create Mipmaps for the generated texture. Checking this is a good idea.")]
        public bool convertMipMaps;
        [Tooltip("Initial size of the texture atlas (square)")]
        public int atlasResolution;
        [Tooltip("In Editor Initial size of the texture atlas (square)")]
        public int editorAtlasResolution = 1024;

        [Tooltip("How the textures are fit in the atlas if they are too large to fit normally")]
        public FitMethod AtlasOverflowFitMethod = FitMethod.DecreaseResolution;

        [Tooltip("The percentage to shrink the textures if using DecreaseResolution fit method")]
        [Range(0.1f, 0.9f)]
        public float FitPercentageDecrease = 0.5f;

        [Tooltip("When true, the rescaled textures will use a higher mipmap when being downsampled. This will result in a more detailed texture.")]
        public bool SharperFitTextures = true;

        [Tooltip("The default overlay to display if a slot has meshData and no overlays assigned")]
        public OverlayDataAsset defaultOverlayAsset;

        public string ignoreTag
        {
            get { return UMASettings.GetIgnoreTag(); }
        }

        [Tooltip("UMA will keep items with this tag when rebuilding the skeleton. Any new bone created during the build process will be replaced with the previous copy, keeping components and references intact.")]
        public string keepTag = "UMAKeepChain";

        // Preserve explicit legacy generator overrides; the default follows project settings.
        public string EffectiveKeepTag => keepTag == "UMAKeepChain" ? UMASettings.GetKeepTag() : keepTag;

        [Tooltip("Default Renderer Asset to use for the generated SkinnedMeshRenderer")]
        public UMARendererAsset defaultRendererAsset;

        public bool MultiThreadTextureConversion = true;
        public int MaxQueuedConversionsPerFrame = 8;

        [Tooltip("Use 32 bit buffers for the generated meshes. This is required for meshes with more than 65535 vertices,boneweights, or trianges. Will use more memory.")]
        public bool Use32BitBuffers = true;

        [Tooltip("Always regenerate the renderers when updating the UMA. This is needed if you attach objects to the renderer.")]
        public bool alwaysRegenerateRenderers = false;

        [NonSerialized]
        public bool FreezeTime;

        // Partial edit-time builds need to rebuild the Avatar without immediately
        // sampling its Animator. Sampling here can overwrite the freshly applied DNA
        // skeleton with a retargeted animation pose.
        protected bool evaluateAnimatorPoseAfterAvatarUpdate = true;

        [Tooltip("Active objects tagged UMAIgnore under a character's bones (a weapon in the hand) are always kept when the skeleton is rebuilt. " +
            "On: also keeps inactive ones and UMAKeepChain chains, by walking the bones when the skeleton is rebuilt (a race change, a new rig). " +
            "Off: to hide a mounted item, keep its tagged object active and disable its child objects or its renderer instead.")]
        public bool SaveAndRestoreIgnoredItems;

        [Tooltip("After a successful rig build, remove unused non-T-pose bones. Keeps current slot/renderer dependencies and UMAIgnore subtrees. External skeletons are never pruned. Off preserves legacy behavior.")]
        public bool CleanupUnusedBones;
        [Tooltip("Measure optional bone cleanup CPU time. Disable to avoid timestamp sampling.")]
        public bool MeasureBoneCleanup;
        [NonSerialized] public int BoneCleanupRuns;
        [NonSerialized] public int BoneCleanupRemoved;
        [NonSerialized] public double BoneCleanupTotalMilliseconds;
        [NonSerialized] public double BoneCleanupLastMilliseconds;

        internal void RecordBoneCleanup(int removed, double milliseconds)
        {
            BoneCleanupRuns++;
            BoneCleanupRemoved += removed;
            BoneCleanupLastMilliseconds = milliseconds;
            BoneCleanupTotalMilliseconds += milliseconds;
        }

        protected OverlayData _defaultOverlayData;
        public OverlayData defaultOverlaydata
        {
            get { return _defaultOverlayData; }
        }

        /// <summary>
        /// Updates the default overlay asset and its runtime OverlayData instance.
        /// </summary>
        public void SetDefaultOverlayAsset(OverlayDataAsset overlayAsset)
        {
            defaultOverlayAsset = overlayAsset;
            _defaultOverlayData = overlayAsset != null ? new OverlayData(overlayAsset) : null;
        }

#if UNITY_EDITOR
#if UMA_ADDRESSABLES
        [Tooltip("If Addressables are enabled, skip the recipe lookup and just load the items. This should be for testing only.")]
        public bool skipAddressableRecipeLookupInEditor;
#endif
#endif

        public static HashSet<UMAObjectId> CreatedAvatars = new HashSet<UMAObjectId>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void StaticInitializeOnLoad()
        {
            CreatedAvatars = new HashSet<UMAObjectId>();
            newBones = new List<SkeletonBone>();
        }

        /// <summary>
        /// returns true if the UMAData is in the update queue.
        /// Note that this will return false if the UMA is currently being processed!
        /// </summary>
        /// <param name="umaToCheck"></param>
        /// <returns></returns>
        public abstract bool updatePending(UMAData umaToCheck);

        /// <summary>
        /// Returns true if the UMA is at pos 0 in the DirtyList -
        /// this means it's the UMA that is currently being processed
        /// </summary>
        /// <param name="umaToCheck"></param>
        /// <returns></returns>
        public abstract bool updateProcessing(UMAData umaToCheck);

        /// <summary>
        /// removes the UMAData if it exists in the update queue.
        /// Use this if you need to delete the UMA after scheduling an update for it.
        /// </summary>
        /// <param name="umaToRemove"></param>
        public abstract void removeUMA(UMAData umaToRemove);

        /// <summary>
        /// Removes UMAData from the update queue and notifies the generator
        /// when the UMAData is being destroyed. Generators without staged
        /// work retain the standard removal behavior.
        /// </summary>
        /// <param name="umaToRemove">UMA data to remove.</param>
        /// <param name="isBeingDestroyed">
        /// True when removal is part of UMAData destruction.
        /// </param>
        public virtual void removeUMA(
            UMAData umaToRemove,
            bool isBeingDestroyed)
        {
            removeUMA(umaToRemove);
        }

        /// <summary>
        /// Adds the dirty UMA to the update queue.
        /// </summary>
        /// <param name="umaToAdd">UMA data to add.</param>
        public abstract void addDirtyUMA(UMAData umaToAdd);
        /// <summary>
        /// Is the dirty queue empty?.
        /// </summary>
        /// <returns><c>true</c> if dirty queue is empty; otherwise, <c>false</c>.</returns>
        public abstract bool IsIdle();

        /// <summary>
        /// Dirty queue size.
        /// </summary>
        /// <returns>The number of items in the dirty queue.</returns>
        public abstract int QueueSize();

        /// <summary>
        /// Call this method to force the generator to work right now.
        /// </summary>
        public abstract void Work();

        /// <summary>
        /// Try to finds the static generator in the scene.
        /// </summary>
        /// <returns>The instance.</returns>
        public static UMAGeneratorBase FindInstance()
        {
            var generatorGO = GameObject.Find("UMAGenerator");
            if (generatorGO == null)
            {
                return null;
            }

            return generatorGO.GetComponent<UMAGeneratorBase>();
        }

        /// <summary>
        /// Utility class to store data about active animator.
        /// </summary>
        public class AnimatorState
        {
            public bool wasCopied = false;
            public bool FreezeTime;
            private bool wasInitialized;

            // Pooled arrays and counts
            private int[] stateHashes = null;
            private float[] stateTimes = null;
            private int stateLayerCount = 0;

            private AnimatorControllerParameter[] parameters = null;
            private int parametersCount = 0;

            private Dictionary<int, float> layerWeights = new Dictionary<int, float>();

            private void ReleaseBuffers()
            {
                if (stateHashes != null)
                {
                    ArrayPool<int>.Shared.Return(stateHashes, clearArray: false);
                    stateHashes = null;
                    stateLayerCount = 0;
                }
                if (stateTimes != null)
                {
                    ArrayPool<float>.Shared.Return(stateTimes, clearArray: false);
                    stateTimes = null;
                }
                if (parameters != null)
                {
                    ArrayPool<AnimatorControllerParameter>.Shared.Return(parameters, clearArray: false);
                    parameters = null;
                    parametersCount = 0;
                }
            }

            public void SaveAnimatorState(Animator animator, UMAData umaData)
            {
                // ensure any previous rented buffers are returned
                ReleaseBuffers();
                layerWeights.Clear();

                if (animator == null)
                {
                    wasCopied = false;
                    return;
                }
                umaData.FireAnimatorStateSavedEvent();

                if (animator.runtimeAnimatorController == null)
                {
                    wasCopied = false;
                    return;
                }

                int layerCount = 0;
                if (animator.isInitialized)
                {
                    layerCount = animator.layerCount;
                }

                // Rent arrays sized to layerCount (if any)
                if (layerCount > 0)
                {
                    stateHashes = ArrayPool<int>.Shared.Rent(layerCount);
                    stateTimes = ArrayPool<float>.Shared.Rent(layerCount);
                    stateLayerCount = layerCount;
                }
                else
                {
                    stateHashes = null;
                    stateTimes = null;
                    stateLayerCount = 0;
                }

                if (animator.isInitialized)
                {
                    parametersCount = animator.parameterCount;
                    if (parametersCount > 0)
                    {
                        // Copy parameter references into rented array so we can write default values
                        parameters = ArrayPool<AnimatorControllerParameter>.Shared.Rent(parametersCount);
                        var srcParams = animator.parameters;
                        Array.Copy(srcParams, parameters, parametersCount);

                        for (int i = 0; i < parametersCount; i++)
                        {
                            AnimatorControllerParameter param = parameters[i];
                            switch (param.type)
                            {
                                case AnimatorControllerParameterType.Bool:
                                    param.defaultBool = animator.GetBool(param.nameHash);
                                    break;
                                case AnimatorControllerParameterType.Float:
                                    param.defaultFloat = animator.GetFloat(param.nameHash);
                                    break;
                                case AnimatorControllerParameterType.Int:
                                    param.defaultInt = animator.GetInteger(param.nameHash);
                                    break;
                            }
                        }
                    }
                }
                else
                {
                    parameters = null;
                    parametersCount = 0;
                }

                for (int i = 0; i < layerCount; i++)
                {
                    var state = animator.GetCurrentAnimatorStateInfo(i);
                    stateHashes[i] = state.fullPathHash;
#if UNITY_EDITOR
                    float time = state.normalizedTime;
                    if (!FreezeTime)
                    {
                        time += Time.deltaTime / state.length;

                    }
#else
					float time = state.normalizedTime + Time.deltaTime / state.length;
#endif
                    stateTimes[i] = Mathf.Max(0, time);
                    layerWeights.Add(i, animator.GetLayerWeight(i));
                }

                wasCopied = true;
            }

            public void RestoreAnimatorState(Animator animator, UMAData umaData, bool evaluatePose = true)
            {
                if (wasCopied == false)
                {
                    ReleaseBuffers();
                    return;
                }

                if (animator == null)
                {
                    ReleaseBuffers();
                    return;
                }

                if (animator.isActiveAndEnabled == false)
                {
                    ReleaseBuffers();
                    return;
                }

                if (animator.layerCount == stateLayerCount && stateLayerCount > 0)
                {
                    for (int i = 0; i < stateLayerCount; i++)
                    {
                        if (animator.GetLayerName(i).ToLower().Contains("sync") == false)
                        {
                            animator.Play(stateHashes[i], i, stateTimes[i]);
                            if (layerWeights != null && layerWeights.TryGetValue(i, out float lw))
                            {
                                animator.SetLayerWeight(i, lw);
                            }
                        }
                    }
                }
                if (parameters != null && parametersCount > 0)
                {
                    for (int i = 0; i < parametersCount; i++)
                    {
                        AnimatorControllerParameter param = parameters[i];
                        if (!animator.IsParameterControlledByCurve(param.nameHash))
                        {
                            switch (param.type)
                            {
                                case AnimatorControllerParameterType.Bool:
                                    animator.SetBool(param.nameHash, param.defaultBool);
                                    break;
                                case AnimatorControllerParameterType.Float:
                                    animator.SetFloat(param.nameHash, param.defaultFloat);
                                    break;
                                case AnimatorControllerParameterType.Int:
                                    animator.SetInteger(param.nameHash, param.defaultInt);
                                    break;
                            }
                        }
                    }
                }

                if (!animator.gameObject.activeInHierarchy)
                {
                    ReleaseBuffers();
                    return;
                }

                umaData.FireAnimatorStateRestoredEvent();
                if (animator.isInitialized && evaluatePose)
                {
#if UNITY_EDITOR
                    if (FreezeTime || animator.enabled == false)
                    {
                        animator.Update(0);
                    }
                    else
                    {
                        animator.Update(Time.deltaTime);
                    }

#else
					if (animator.enabled == true)
						animator.Update(Time.deltaTime);
					else
						animator.Update(0);
#endif 
                }

                // release rented arrays
                ReleaseBuffers();
            }
        }

        /// <summary>
        /// Update the avatar of a UMA character.
        /// </summary>
        /// <param name="umaData">UMA data.</param>
        public virtual void UpdateAvatar(UMAData umaData)
        {
            if (umaData)
            {
                if (umaData.rawAvatar)
                {
                    return;
                }

                if (umaData.animationController != null || umaData.disableAnimation != true)
                {
                    var umaTransform = umaData.transform;
                    var oldParent = umaTransform.parent;
                    var originalRot = umaTransform.localRotation;
                    var originalPos = umaTransform.localPosition;
                    var originalScale = umaTransform.localScale;
                    var animator = umaData.animator;

                    // The humanoid Avatar is built from the character's own transform as well as its bones:
                    // a scaled character would get a scaled humanScale and float or sink once rebuilt.
                    umaTransform.SetParent(null, false);
                    umaTransform.localRotation = Quaternion.identity;
                    umaTransform.localPosition = Vector3.zero;
                    umaTransform.localScale = Vector3.one;
                    if (animator == null)
                    {
                        animator = umaData.gameObject.GetComponent<Animator>();
                        if (animator == null)
                        {
                            animator = umaData.gameObject.AddComponent<Animator>();
                        }
                        SetAvatar(umaData, animator, !evaluateAnimatorPoseAfterAvatarUpdate);
                        animator.runtimeAnimatorController = umaData.animationController;
                        umaData.animator = animator;
                        umaData.AnimatorBindingsDirty = false;

                        umaTransform.SetParent(oldParent, false);
                        umaTransform.localRotation = originalRot;
                        umaTransform.localPosition = originalPos;
                        umaTransform.localScale = originalScale;
                    }
                    else
                    {
                        AnimatorState snapshot = new AnimatorState();
#if UNITY_EDITOR
                        snapshot.FreezeTime = FreezeTime;
#endif
                        snapshot.SaveAnimatorState(animator, umaData);
                        var previousAvatar = animator.avatar;
                        if (!umaData.KeepAvatar || animator.avatar == null)
                        {
                            // A humanoid Avatar built from exactly this skeleton state is kept, and only its
                            // pose step is run again; see UMAAvatarReuse.
                            if (!UMAAvatarReuse.TryReuse(umaData, animator, !evaluateAnimatorPoseAfterAvatarUpdate))
                            {
                                UMAUtils.DestroyAvatar(animator.avatar);
                                SetAvatar(umaData, animator, !evaluateAnimatorPoseAfterAvatarUpdate);
                            }
                        }

                        // Assigning a new Avatar refreshes Unity's bindings. When
                        // retaining it, renderer replacement still needs a rebind.
                        // Do this while the DNA pose is live, before restoring or
                        // evaluating animation (including write-defaults curves).
                        if (umaData.ForceRebindAnimator ||
                            (umaData.AnimatorBindingsDirty && ReferenceEquals(previousAvatar, animator.avatar)))
                        {
                            animator.Rebind();
                        }
                        umaData.AnimatorBindingsDirty = false;

                        umaTransform.SetParent(oldParent, false);
                        umaTransform.localRotation = originalRot;
                        umaTransform.localPosition = originalPos;
                        umaTransform.localScale = originalScale;

                        if (animator.runtimeAnimatorController != null)
                        {
                            snapshot.RestoreAnimatorState(animator, umaData, evaluateAnimatorPoseAfterAvatarUpdate);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Creates a new avatar for a UMA character.
        /// </summary>
        /// <param name="umaData">UMA data.</param>
        /// <param name="animator">Animator.</param>
        public static void SetAvatar(UMAData umaData, Animator animator, bool preserveDnaHipsTransform = false)
        {
            var umaTPose = umaData.GetTPose();

            switch (umaData.umaRecipe.raceData.umaTarget)
            {
                case RaceData.UMATarget.Humanoid:
                    umaTPose.DeSerialize();
                    // Notes what the Avatar is built from, so a later rig update that starts from the same
                    // state can keep it.
                    UMAAvatarReuse.Record reuse = UMAAvatarReuse.Begin(umaData, animator, preserveDnaHipsTransform);
                    var avatar = CreateAvatar(umaData, umaTPose, preserveDnaHipsTransform, out HumanDescription description);
                    if (avatar != null)
                    {
                        animator.avatar = avatar;
                        UMAAvatarReuse.Complete(umaData, reuse, avatar, description);
                    }
                    break;
                case RaceData.UMATarget.Generic:
                    animator.avatar = CreateGenericAvatar(umaData);
                    break;
            }
        }
#if UNITY_EDITOR
        public static void DebugLogHumanAvatar(GameObject root, HumanDescription description)
        {
            if (Debug.isDebugBuild)
            {
                Debug.Log("***", root);
            }

            Dictionary<String, String> bones = new Dictionary<String, String>();
            for (int i = 0; i < description.skeleton.Length; i++)
            {
                SkeletonBone sb = description.skeleton[i];
                if (Debug.isDebugBuild)
                {
                    Debug.Log(sb.name);
                }

                bones[sb.name] = sb.name;
            }
            if (Debug.isDebugBuild)
            {
                Debug.Log("----");
            }

            for (int i = 0; i < description.human.Length; i++)
            {
                HumanBone hb = description.human[i];
                string boneName;
                if (bones.TryGetValue(hb.boneName, out boneName))
                {
                    if (Debug.isDebugBuild)
                    {
                        Debug.Log(hb.humanName + " -> " + boneName);
                    }
                }
                else
                {
                    if (Debug.isDebugBuild)
                    {
                        Debug.LogWarning(hb.humanName + " !-> " + hb.boneName);
                    }
                }
            }
            if (Debug.isDebugBuild)
            {
                Debug.Log("++++");
            }
        }
#endif

        /// <summary>
        /// Creates a human (biped) avatar for a UMA character.
        /// </summary>
        /// <returns>The human avatar.</returns>
        /// <param name="umaData">UMA data.</param>
        /// <param name="umaTPose">UMA TPose.</param>
        public static Avatar CreateAvatar(UMAData umaData, UmaTPose umaTPose, bool preserveDnaHipsTransform = false)
        {
            return CreateAvatar(umaData, umaTPose, preserveDnaHipsTransform, out _);
        }

        private static Avatar CreateAvatar(UMAData umaData, UmaTPose umaTPose, bool preserveDnaHipsTransform, out HumanDescription description)
        {
            //Debug.Log("Avatar: Creating humanoid avatar for " + umaData.name);
            umaTPose.DeSerialize();
            description = CreateHumanDescription(umaData, umaTPose);
            //DebugLogHumanAvatar(umaData.gameObject, description);
            try
            {
                Avatar res = AvatarBuilder.BuildHumanAvatar(umaData.gameObject, description);
                CreatedAvatars.Add(res.GetUmaObjectId());
                res.name = umaData.name;
                ApplyExtractedHumanPose(umaData, umaTPose, res, preserveDnaHipsTransform);
                return res;
            }
            catch (Exception ex)
            {
                Debug.LogError("Error creating avatar: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Applies the T-pose asset's stored human pose through a humanoid Avatar, as the last step of building
        /// that Avatar. Also run on its own when a rig update keeps its Avatar (see UMAAvatarReuse), so the bones
        /// end up exactly where a rebuild would leave them.
        /// </summary>
        internal static void ApplyExtractedHumanPose(UMAData umaData, UmaTPose umaTPose, Avatar avatar, bool preserveDnaHipsTransform)
        {
            if (!umaTPose.HasExtractedHumanPose())
            {
                return;
            }

            // SetHumanPose retargets its normalized bodyPosition against the
            // newly proportioned Avatar. During a partial edit-time DNA build
            // that can move Hips even when the active DNA touches only child
            // bones. Preserve the already-correct post-DNA Hips transform while
            // still restoring the serialized muscle pose.
            Transform hips = null;
            Vector3 hipsPosition = default;
            Quaternion hipsRotation = default;
            Vector3 hipsScale = default;
            if (preserveDnaHipsTransform && umaData.skeleton != null)
            {
                string hipsBoneName = umaTPose.BoneNameFromHumanName("Hips");
                if (string.IsNullOrEmpty(hipsBoneName))
                {
                    hipsBoneName = "Hips";
                }
                hips = umaData.skeleton.GetBoneTransform(hipsBoneName);
                if (hips != null)
                {
                    hipsPosition = hips.position;
                    hipsRotation = hips.rotation;
                    hipsScale = hips.localScale;
                }
            }

            HumanPose pose = umaTPose.GetHumanPose();
            var handler = new HumanPoseHandler(avatar, umaData.transform);
            try
            {
                handler.SetHumanPose(ref pose);
            }
            finally
            {
                handler.Dispose();
                if (hips != null)
                {
                    hips.SetPositionAndRotation(hipsPosition, hipsRotation);
                    hips.localScale = hipsScale;
                }
            }
        }

        /// <summary>
        /// Creates a generic avatar for a UMA character.
        /// </summary>
        /// <returns>The generic avatar.</returns>
        /// <param name="umaData">UMA data.</param>
        public static Avatar CreateGenericAvatar(UMAData umaData)
        {
            Avatar res = AvatarBuilder.BuildGenericAvatar(umaData.gameObject, umaData.umaRecipe.GetRace().genericRootMotionTransformName);
            res.name = umaData.name;
            CreatedAvatars.Add(res.GetUmaObjectId());
            return res;
        }

        /// <summary>
        /// Creates a Mecanim human description for a UMA character.
        /// </summary>
        /// <returns>The human description.</returns>
        /// <param name="umaData">UMA data.</param>
        /// <param name="umaTPose">UMA TPose.</param>
        public static HumanDescription CreateHumanDescription(UMAData umaData, UmaTPose umaTPose)
        {
            var res = new HumanDescription();
            res.armStretch = umaTPose.armStretch == 0.0f ? 0.05f : umaTPose.armStretch; // this is for compatiblity with the existing tpose. 
            res.legStretch = umaTPose.legStretch == 0.0f ? 0.05f : umaTPose.legStretch;
            res.feetSpacing = umaTPose.feetSpacing;
            res.lowerArmTwist = umaTPose.lowerArmTwist == 0.0f ? 0.5f : umaTPose.lowerArmTwist;
            res.lowerLegTwist = umaTPose.lowerLegTwist == 0.0f ? 0.5f : umaTPose.lowerLegTwist;
            res.upperArmTwist = umaTPose.upperArmTwist == 0.0f ? 0.5f : umaTPose.upperArmTwist;
            res.upperLegTwist = umaTPose.upperLegTwist == 0.0f ? 0.5f : umaTPose.upperLegTwist;
            res.skeleton = umaTPose.boneInfo;
            if (umaTPose.mapJaw)
            {
                //Debug.Log("Avatar: mapping jaw bone in human description because mapJaw is true. This is to allow Mecanim to open the jaw if a jaw bone is mapped and the animation does not animate the jaw.");
                res.human = umaTPose.humanInfo;
            }
            else
            {
                //Debug.Log("Avatar: removing jaw bone mapping from human description because mapJaw is false. This is to prevent Mecanim from opening the jaw if a jaw bone is mapped and the animation does not animate the jaw.");
                // Remove the jaw bone mapping if mapJaw is false. This is because Mecanim will open the jaw if a jaw bone is mapped, and the animation does not animate the jaw.
                List<HumanBone> humanBones = new List<HumanBone>(umaTPose.humanInfo);
                humanBones.RemoveAll(hb => hb.humanName.ToLower().Contains("jaw"));
                res.human = humanBones.ToArray();
            }

            SkeletonModifier(umaData, ref res.skeleton, res.human);
            return res;
        }

#pragma warning disable 618
        private void ModifySkeletonBone(ref SkeletonBone bone, Transform trans)
        {
            bone.position = trans.localPosition;
            bone.rotation = trans.localRotation;
            bone.scale = trans.localScale;
        }

        private static List<SkeletonBone> newBones = new List<SkeletonBone>();

        private static void SkeletonModifier(UMAData umaData, ref SkeletonBone[] bones, HumanBone[] human)
        {
            int missingBoneCount = 0;
            newBones.Clear();


            while (missingBoneCount < bones.Length)
            {
                int boneHash = UMAUtils.StringToHash(bones[missingBoneCount].name);
                if (umaData.skeleton.HasBone(boneHash))
                {
                    break;
                }
                missingBoneCount++;
            }

            /*while (!umaData.skeleton.HasBone(UMAUtils.StringToHash(bones[missingBoneCount].name)))
			{
				missingBoneCount++;
			}*/
            if (missingBoneCount > 0)
            {
                // force the two root transforms, reuse old bones entries to ensure any humanoid identifiers stay intact
                var realRootBone = umaData.transform;
                var newBone = missingBoneCount >= 2   ? bones[missingBoneCount - 2] : new SkeletonBone();
                newBone.position = realRootBone.localPosition;
                newBone.rotation = realRootBone.localRotation;
                newBone.scale = realRootBone.localScale;
                //				Debug.Log(newBone.name + "<-"+realRootBone.name);
                newBone.name = realRootBone.name;
                newBones.Add(newBone);

                var rootBoneTransform = umaData.umaRoot.transform;
                newBone = bones[missingBoneCount - 1];
                newBone.position = rootBoneTransform.localPosition;
                newBone.rotation = rootBoneTransform.localRotation;
                newBone.scale = rootBoneTransform.localScale;
                //				Debug.Log(newBone.name + "<-" + rootBoneTransform.name);
                newBone.name = rootBoneTransform.name;
                newBones.Add(newBone);
            }

            for (var i = missingBoneCount; i < bones.Length; i++)
            {
                var skeletonbone = bones[i];
                int boneHash = UMAUtils.StringToHash(skeletonbone.name);
                GameObject boneGO = umaData.skeleton.GetBoneGameObject(boneHash);
                if (boneGO != null)
                {
                    skeletonbone.position = boneGO.transform.localPosition;
                    skeletonbone.scale = boneGO.transform.localScale;
                    skeletonbone.rotation = umaData.skeleton.GetTPoseCorrectedRotation(boneHash, skeletonbone.rotation);
                    newBones.Add(skeletonbone);
                }
            }
            bones = newBones.ToArray();
        }
#pragma warning restore 618
    }
}
