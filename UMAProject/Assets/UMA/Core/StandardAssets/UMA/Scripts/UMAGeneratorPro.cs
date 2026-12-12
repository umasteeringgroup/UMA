using UnityEngine;
using System.Collections.Generic;
using System;
using UnityEngine.Rendering;
using static UMA.UMAData;

namespace UMA
{
    /// <summary>
    /// Utility class for generating texture atlases
    /// </summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public class UMAGeneratorPro
	{
		private struct PackSize
		{
			public int Width;
			public int Height;
			public bool success;
			public int xMax;
			public int yMax;
		}


		private struct SizeInt
        {
			public int Width;
			public int Height;
        }

		private class GeneratedMaterialLookupKey : IEquatable<GeneratedMaterialLookupKey>
		{
			public List<OverlayData> overlayList;
			public UMARendererAsset rendererAsset;
			//public string slotname;

            public override int GetHashCode()
            {
				if (overlayList != null)
                {
                    return overlayList.GetHashCode();
                }

                return base.GetHashCode();
            }

            public bool Equals(GeneratedMaterialLookupKey other)
			{
				/*Debug.Log("comparing to slot: " + slotname);
				if (rendererAsset != null)
                {
					if (rendererAsset != other.rendererAsset)
                    {
						Debug.Log("Renderer assets do not match");
						return false;
                    }
                }
				if (overlayList != null)
                {
					if (overlayList != other.overlayList)
                    {
						Debug.Log("Overlay lists do not match");
						return false;
                    }
                } 
				return true; */
				return (overlayList == other.overlayList && rendererAsset == other.rendererAsset);
			}
		}

		TextureProcessPRO textureProcesser;

		MaxRectsBinPack packTexture;

		UMAGeneratorBase umaGenerator;
		UMAData umaData;
		bool updateMaterialList;
		int scaleFactor;
		MaterialDefinitionComparer comparer = new MaterialDefinitionComparer();
		List<UMAData.GeneratedMaterial> generatedMaterials;
		List<UMARendererAsset> uniqueRenderers = new List<UMARendererAsset>();
		List<UMAData.GeneratedMaterial> atlassedMaterials = new List<UMAData.GeneratedMaterial>(20);
		Dictionary<GeneratedMaterialLookupKey, UMAData.GeneratedMaterial> generatedMaterialLookup;


		private UMAData.GeneratedMaterial FindOrCreateGeneratedMaterial(UMAMaterial umaMaterial, UMARendererAsset renderer = null)
		{
            long creationStart = System.Diagnostics.Stopwatch.GetTimestamp();
			if (umaMaterial.materialType == UMAMaterial.MaterialType.Atlas)
			{
                for (int i = 0; i < atlassedMaterials.Count; i++)
				{
                    GeneratedMaterial atlassedMaterial = atlassedMaterials[i];
                    if (atlassedMaterial.umaMaterial == umaMaterial && atlassedMaterial.rendererAsset == renderer)
					{
						return atlassedMaterial;
					}
					else
					{
						if (atlassedMaterial.umaMaterial.Equals(umaMaterial) && atlassedMaterial.rendererAsset == renderer)
						{
							return atlassedMaterial;
						}
					}
				}
			}

			var res = new UMAData.GeneratedMaterial();
			res.rendererAsset = renderer;
			res.umaMaterial = umaMaterial;
			if (res.umaMaterial.materialType == UMAMaterial.MaterialType.UseExistingMaterial)
			{
				res.material = umaMaterial.material;
				res.material.SetOverrideTag("Keep", "Keep");
			}
			else
			{
				res.material = UnityEngine.Object.Instantiate(umaMaterial.material) as Material;
#if UNITY_EDITOR
				OverlayData od = null;
				if (res.materialFragments != null && res.materialFragments.Count > 0)
				{
                    od = res.materialFragments[0].overlayData[0];
                }
				if (od != null)
				{
					res.material.name = umaMaterial.material.name + "_Gena_" + od.overlayName;
				}
				else
				{
                    res.material.name = umaMaterial.material.name + "_Genb_" + UnityEngine.Random.Range(1, 1000000000);
                }

#else
				res.material.name = umaMaterial.material.name + "_Gen_" + UnityEngine.Random.Range(1,1000000000);
#endif
#if UNITY_WEBGL
			res.material.shader = Shader.Find(res.material.shader.name);
#endif
                // Instantiate already copies the shader, keywords and all properties.
                // Reapplying them repeats native material setup for every crowd member.
			}
			atlassedMaterials.Add(res);
			generatedMaterials.Add(res);
            Ticks_MaterialCreation += System.Diagnostics.Stopwatch.GetTimestamp() - creationStart;

			return res;
		}

		protected bool IsUVCoordinates(Rect r)
		{
			if (r.width == 0.0f || r.height == 0.0f)
            {
                return false;
            }

            if (r.width <= 1.0f && r.height <= 1.0f)
            {
                return true;
            }

            return false;
		}

		protected Rect ScaleToBase(Rect r, Texture BaseTexture)
		{
			if (!BaseTexture)
            {
                return r;
            }

            float w = BaseTexture.width;
			float h = BaseTexture.height;

			return new Rect(r.x * w, r.y * h, r.width * w, r.height * h);
		}

		private readonly List<UMAGeneratedResourceCache.Lease<UMACachedAtlas>> retainedAtlases =
			new List<UMAGeneratedResourceCache.Lease<UMACachedAtlas>>();

		private void RetainPreviousAtlases()
		{
			ReleaseRetainedAtlases();
			var materials = umaData.generatedMaterials.materials;
			if (materials == null)
			{
				return;
			}
			for (int i = 0; i < materials.Count; i++)
			{
				var bindings = materials[i]?.cachedAtlasBindings;
				if (bindings == null)
				{
					continue;
				}
				for (int c = 0; c < bindings.Length; c++)
				{
					if (bindings[c] != null && bindings[c].Atlas != null)
					{
						retainedAtlases.Add(bindings[c].RetainAtlas());
					}
				}
			}
		}

		// Previous private atlas texture arrays, per material/renderer, in build order.
		private readonly Dictionary<(UMAMaterial, UMARendererAsset), Queue<Texture[]>> previousPrivateAtlases =
			new Dictionary<(UMAMaterial, UMARendererAsset), Queue<Texture[]>>();

		/// <summary>
		/// Moves the previous build's private atlas textures out of its generated
		/// materials so CleanTextures does not destroy them. A multi-step build that
		/// rebuilds both textures and mesh preserves the visible materials instead
		/// (they stay on screen until the new mesh commits), so it starts from an
		/// empty set and nothing is handed over: textures still on screen cannot be
		/// redrawn in place. Cache-bound and
		/// cache-managed textures, and render textures with a pending readback,
		/// stay where they are and are cleaned up as before.
		/// </summary>
		private void DetachPreviousPrivateAtlases()
		{
			ReleasePreviousPrivateAtlases();
			var materials = umaData.generatedMaterials.materials;
			if (materials == null)
			{
				return;
			}
			for (int i = 0; i < materials.Count; i++)
			{
				var gm = materials[i];
				var list = gm?.resultingAtlasList;
				if (list == null || gm.umaMaterial == null)
				{
					continue;
				}
				Texture[] detached = null;
				for (int c = 0; c < list.Length; c++)
				{
					Texture texture = list[c];
					if (texture == null ||
						(gm.cachedAtlasBindings != null && c < gm.cachedAtlasBindings.Length && gm.cachedAtlasBindings[c] != null) ||
						UMAGeneratedResourceCache.IsManagedResource(texture) ||
						(texture is RenderTexture rt && !RenderTexToCPU.SafeToFree(rt)))
					{
						continue;
					}
					if (detached == null)
					{
						detached = new Texture[list.Length];
					}
					detached[c] = texture;
					UMAResourceLeaseOwner.DetachPrivateTexture(umaData, texture);
					list[c] = null;
				}
				if (detached == null)
				{
					continue;
				}
				var key = (gm.umaMaterial, gm.rendererAsset);
				if (!previousPrivateAtlases.TryGetValue(key, out var queue))
				{
					queue = new Queue<Texture[]>();
					previousPrivateAtlases.Add(key, queue);
				}
				queue.Enqueue(detached);
			}
		}

		/// <summary>
		/// Gives each new generated material the previous textures of the
		/// matching material, as its previous results. TextureProcessPRO reuses
		/// the ones whose size and format still match and releases the rest.
		/// </summary>
		private void AssignPreviousPrivateAtlases()
		{
			if (previousPrivateAtlases.Count == 0)
			{
				return;
			}
			for (int i = 0; i < generatedMaterials.Count; i++)
			{
				var gm = generatedMaterials[i];
				if (gm == null || gm.umaMaterial == null || gm.resultingAtlasList != null)
				{
					continue;
				}
				if (previousPrivateAtlases.TryGetValue((gm.umaMaterial, gm.rendererAsset), out var queue) && queue.Count > 0)
				{
					gm.resultingAtlasList = queue.Dequeue();
				}
			}
		}

		private void ReleasePreviousPrivateAtlases()
		{
			foreach (var queue in previousPrivateAtlases.Values)
			{
				while (queue.Count > 0)
				{
					Texture[] textures = queue.Dequeue();
					for (int c = 0; c < textures.Length; c++)
					{
						try
						{
							TextureProcessPRO.ReleaseGeneratedTexture(textures[c]);
						}
						catch (Exception exception)
						{
							Debug.LogException(exception);
						}
					}
				}
			}
			previousPrivateAtlases.Clear();
		}

		private void ReleaseRetainedAtlases()
		{
			for (int i = 0; i < retainedAtlases.Count; i++)
			{
				try
				{
					retainedAtlases[i].Dispose();
				}
				catch (Exception exception)
				{
					Debug.LogException(exception);
				}
			}
			retainedAtlases.Clear();
		}

		protected void Start()
		{
			if (generatedMaterialLookup == null)
			{
				generatedMaterialLookup = new Dictionary<GeneratedMaterialLookupKey, UMAData.GeneratedMaterial>(20);
			}
			else
			{
				generatedMaterialLookup.Clear();
			}
			//backUpTexture = umaData.backUpTextures();
			// CleanTextures releases this avatar's atlas leases. When this avatar
			// is the only owner, that destroys the cached atlases before the new
			// build looks them up, so an unchanged atlas would be re-rendered into
			// a fresh allocation. Hold them until texture processing completes.
			RetainPreviousAtlases();
			// Private (uncached) atlas textures are handed to the matching new
			// generated material instead, so compatible allocations are reused.
			DetachPreviousPrivateAtlases();
			umaData.CleanTextures();
			generatedMaterials = new List<UMAData.GeneratedMaterial>(20);
            // Expose partial ownership immediately so interrupted preparation can release leases.
            umaData.generatedMaterials.materials = generatedMaterials;
			atlassedMaterials.Clear();
			uniqueRenderers.Clear();
			umaData.umaRecipe.BlendshapeSlots.Clear();

			SlotData[] slots = umaData.umaRecipe.slotDataList;

			for (int i = 0; i < slots.Length; i++)
			{
				SlotData slot = slots[i];

				if (slot == null)
                {
                    continue;
                }

				if (slot.Suppressed)
				{
					continue;
				}

				// Placeholder slots are wildcard carriers with no asset/mesh; skip them in generation.
				if (slot.isPlaceholderSlot)
				{
					continue;
				}

				if (slot.isBlendShapeSource)
				{
					// Blendshape Source Slots are not combined. Instead, their blendshapes
					// are added to the mesh at generation time.
					if (!umaData.umaRecipe.BlendshapeSlots.ContainsKey(slot.blendShapeTargetSlot))
					{
						umaData.umaRecipe.BlendshapeSlots.Add(slot.blendShapeTargetSlot, new List<UMAMeshData>());
					}
					umaData.umaRecipe.BlendshapeSlots[slot.blendShapeTargetSlot].Add(slot.asset.meshData);
					continue;
				}

				//Keep a running list of unique RendererHashes from our slots
				//Null rendererAsset gets added, which is good, it is the default renderer.
#if UMA_ADDRESSABLES
				bool found = false;
				foreach (var renderer in uniqueRenderers)
				{
					if (renderer == null && slot.rendererAsset == null)
                    {
						found = true;
						break;
                    }
					if (renderer != null && slot.rendererAsset != null && renderer.name == slot.rendererAsset.name)
                    {
						slot.rendererAsset = renderer;
						found = true;
						break;
                    }
				}
				if (!found)
					uniqueRenderers.Add(slot.rendererAsset);
#else
				if (!uniqueRenderers.Contains(slot.rendererAsset))
                {
                    uniqueRenderers.Add(slot.rendererAsset);
                }
#endif
                // Let's only add the default overlay if the slot has meshData and NO overlays
                // This should be able to be removed if default overlay/textures are ever added to uma materials...
                if ((!UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData)) && (slot.OverlayCount == 0))
				{
                    if (umaGenerator.defaultOverlaydata != null)
                    {
                        slot.AddOverlay(umaGenerator.defaultOverlaydata);
                    }
                }

                OverlayData overlay0 = slot.GetOverlay(0);
				if ((slot.material != null) && (overlay0 != null))
				{
					GeneratedMaterialLookupKey lookupKey = new GeneratedMaterialLookupKey
					{
						overlayList = slot.GetOverlayList(),
						rendererAsset = slot.rendererAsset
					};

					UMAData.GeneratedMaterial generatedMaterial;
					if (!generatedMaterialLookup.TryGetValue(lookupKey, out generatedMaterial))
					{
						generatedMaterial = FindOrCreateGeneratedMaterial(slot.material, slot.rendererAsset);
						generatedMaterialLookup.Add(lookupKey, generatedMaterial);
					}

					int validOverlayCount = 0;
					for (int j = 0; j < slot.OverlayCount; j++)
					{
						var overlay = slot.GetOverlay(j);
						// The first overlay is the base and is always required. Suppression
						// applies only to additional overlays.
						if (overlay != null && (j == 0 || !overlay.Supressed))
						{
							validOverlayCount++;
#if (UNITY_STANDALONE || UNITY_IOS || UNITY_ANDROID || UNITY_PS4 || UNITY_XBOXONE) && !UNITY_2017_3_OR_NEWER //supported platforms for procedural materials
							if (overlay.isProcedural)
								overlay.GenerateProceduralTextures();
#endif
						}
					}
					UMAData.MaterialFragment tempMaterialDefinition = new UMAData.MaterialFragment();
					tempMaterialDefinition.baseOverlay = new UMAData.textureData();

					tempMaterialDefinition.umaMaterial = slot.material;
					if (overlay0.isEmpty)
					{
						tempMaterialDefinition.isNoTextures = true;
					}
					else
					{
						var baseOverride = (umaData.GetTextureOverrides(overlay0.overlayName));

						if (baseOverride != null)
                        {
							tempMaterialDefinition.baseOverlay.textureList = (Texture[])overlay0.textureArray.Clone();
							var keys = baseOverride.Keys;
							foreach (var k in keys)
                            {
								if (k < tempMaterialDefinition.baseOverlay.textureList.Length)
								{
									if (baseOverride[k])
                                    {
									tempMaterialDefinition.baseOverlay.textureList[k] = baseOverride[k];
								}
							}
						}
						}
						else
                        {
							tempMaterialDefinition.baseOverlay.textureList = overlay0.textureArray;
						}
						tempMaterialDefinition.baseOverlay.alphaTexture = overlay0.alphaMask;
						tempMaterialDefinition.baseOverlay.overlayType = overlay0.overlayType;
						// On a material colored by shader parameters, a color that sets one does not tint the texture too.
						Color[] baseMask = overlay0.GetMergeChannelMask(slot.material);
						tempMaterialDefinition.baseColor = baseMask != null && baseMask.Length > 0 ? baseMask[0] : Color.white;
						tempMaterialDefinition.size = overlay0.pixelCount;

						tempMaterialDefinition.AdditionalOverlays = new UMAData.textureData[validOverlayCount - 1];
						tempMaterialDefinition.overlayColors = new Color32[validOverlayCount - 1];
						tempMaterialDefinition.rects = new Rect[validOverlayCount - 1];
						tempMaterialDefinition.overlayData = new OverlayData[validOverlayCount];
						tempMaterialDefinition.channelMask = new Color[validOverlayCount][];
						tempMaterialDefinition.channelAdditiveMask = new Color[validOverlayCount][];
						tempMaterialDefinition.overlayData[0] = slot.GetOverlay(0);
						tempMaterialDefinition.channelMask[0] = slot.GetOverlay(0).GetMergeChannelMask(slot.material);
						tempMaterialDefinition.channelAdditiveMask[0] = slot.GetOverlay(0).colorData.channelAdditiveMask;
					}
					tempMaterialDefinition.overrides = new List<Dictionary<int, Texture>>();
					if (tempMaterialDefinition.overlayData != null && tempMaterialDefinition.overlayData.Length > 0)
					{
						tempMaterialDefinition.overrides.Add(umaData.GetTextureOverrides(tempMaterialDefinition.overlayData[0].overlayName));
					}
					tempMaterialDefinition.slotData = slot;

					int overlayID = 0;
					for (int j = 1; j < slot.OverlayCount; j++)
					{
						OverlayData overlay = slot.GetOverlay(j);
						if (overlay == null || overlay.Supressed)
                        {
                            continue;
                        }
						tempMaterialDefinition.overrides.Add(umaData.GetTextureOverrides(overlay.overlayName));

                        if (IsUVCoordinates(overlay.rect))
						{
							tempMaterialDefinition.rects[overlayID] = ScaleToBase(overlay.rect, overlay0.textureArray[0]);
							
						}
						else
						{
							tempMaterialDefinition.rects[overlayID] = overlay.rect; // JRRM: Convert here into base overlay coordinates?
						}
						tempMaterialDefinition.AdditionalOverlays[overlayID] = new UMAData.textureData();
						tempMaterialDefinition.AdditionalOverlays[overlayID].textureList = overlay.textureArray;
						tempMaterialDefinition.AdditionalOverlays[overlayID].alphaTexture = overlay.alphaMask;
						tempMaterialDefinition.AdditionalOverlays[overlayID].overlayType = overlay.overlayType;
						Color[] overlayMask = overlay.GetMergeChannelMask(slot.material);
						tempMaterialDefinition.overlayColors[overlayID] = overlayMask != null && overlayMask.Length > 0 ? overlayMask[0] : Color.white;
						// This hurts my head. Some of the data is in overlay# -1, And some on Overlay#
						overlayID++;
						tempMaterialDefinition.overlayData[overlayID] = overlay;
						tempMaterialDefinition.channelMask[overlayID] = overlayMask;
						tempMaterialDefinition.channelAdditiveMask[overlayID] = overlay.colorData.channelAdditiveMask;
					}

					tempMaterialDefinition.overlayList = lookupKey.overlayList;
					tempMaterialDefinition.isRectShared = false;
					for (int j = 0; j < generatedMaterial.materialFragments.Count; j++)
					{
						if (tempMaterialDefinition.overlayList == generatedMaterial.materialFragments[j].overlayList)
						{
							tempMaterialDefinition.isRectShared = true;
							tempMaterialDefinition.rectFragment = generatedMaterial.materialFragments[j];
							break;
						}
					}
					generatedMaterial.materialFragments.Add(tempMaterialDefinition);
				}
			}

			for (int i=0;i<generatedMaterials.Count;i++)
            {
                UMAData.GeneratedMaterial ugm = generatedMaterials[i];
#if UNITY_EDITOR
				if (ugm.materialFragments != null && ugm.materialFragments.Count > 0 && ugm.materialFragments[0].overlayData != null && ugm.materialFragments[0].overlayData.Length > 0)
                {
					if (ugm.materialFragments[0].umaMaterial.materialType != UMAMaterial.MaterialType.UseExistingMaterial &&
						ugm.materialFragments[0].umaMaterial.materialType != UMAMaterial.MaterialType.UseExistingTextures)
					{
						ugm.material.name = ugm.material.name + "_" + ugm.materialFragments[0].overlayData[0].overlayName;
					}
                }
#endif
                ApplyMaterialParameters(ugm, umaData, ugm.material);
            }
            packTexture = new MaxRectsBinPack(umaGenerator.atlasResolution, umaGenerator.atlasResolution, false);
		}


        //****************************************************
        //* Set parameters based on shader parameter mapping
        //****************************************************
        public static void ApplyMaterialParameters(GeneratedMaterial ugm, UMAData umaData, Material material)
        {
            long parameterStart = System.Diagnostics.Stopwatch.GetTimestamp();
            if (UMAResourceReuse.TryApplyScalarMaterialParameters(umaData, ugm, material))
            {
                Ticks_MaterialParameters += System.Diagnostics.Stopwatch.GetTimestamp() - parameterStart;
                return;
            }
            for (int j = 0; j < ugm.materialFragments.Count; j++)
            {
                UMAData.MaterialFragment matfrag = ugm.materialFragments[j];

                bool isCompositor = material.HasProperty("_OverlayCount");

                if (matfrag.overlayData != null && matfrag.overlayData.Length > 0)
                {
                    for (int oi = 0; oi < matfrag.overlayData.Length; oi++)
                    {
                        OverlayData od = matfrag.overlayData[oi];
                        if (od == null)
                        {
                            continue;
                        }

                        if (od.colorData.HasProperties)
                        {
                            for (int i = 0; i < od.colorData.PropertyBlock.shaderProperties.Count; i++)
                            {
                                UMAProperty s = od.colorData.PropertyBlock.shaderProperties[i];
                                if (isCompositor)
                                {
									// First, try to apply as a non-composited property
                                    s.Apply(material, -1);
									// Then, try to apply as an indexed composited property
                                    s.Apply(material, oi);
                                }
                                else
                                {
                                    s.Apply(material, -1);
                                }
                            }
                        }
                    }
                }
            }

            if (ugm.umaMaterial.shaderParms != null)
            {

                // Set Shader properties from shared colors
                for (int j = 0; j < ugm.umaMaterial.shaderParms.Length; j++)
                {
                    UMAMaterial.ShaderParms parm = ugm.umaMaterial.shaderParms[j];
                    if (material.HasProperty(parm.ParameterName))
                    {
						if (umaData.umaRecipe != null)
						{
							if (umaData.umaRecipe.sharedColors != null)
							{
								for (int i = 0; i < umaData.umaRecipe.sharedColors.Length; i++)
								{
									OverlayColorData ocd = umaData.umaRecipe.sharedColors[i];
									if (ocd.name == parm.ColorName)
									{
										material.SetColor(parm.ParameterName, ocd.color);
										break;
									}
								}
							}
                        }
						else
						{
#if UNITY_EDITOR
							Debug.LogWarning("UMAData.UMARecipe is null");
#endif
						}
                    }
                }

            }
            Ticks_MaterialParameters += System.Diagnostics.Stopwatch.GetTimestamp() - parameterStart;
        }

        public class MaterialDefinitionComparer : IComparer<UMAData.MaterialFragment>
		{
			public int Compare(UMAData.MaterialFragment x, UMAData.MaterialFragment y)
			{
				return y.size - x.size;
			}
		}

        public static long Ticks_MaterialPreparation, Ticks_AtlasPacking, Ticks_MaterialCreation, Ticks_MaterialParameters;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPreparationTimings() => Ticks_MaterialPreparation = Ticks_AtlasPacking = Ticks_MaterialCreation = Ticks_MaterialParameters = 0;

        public void ProcessTexture(UMAGeneratorBase _umaGenerator, UMAData _umaData, bool updateMaterialList, int InitialScaleFactor)
		{
            using var diagnosticTiming = new UMAGenerationDiagnostics.TextureScope(
                (_umaGenerator as UMAGeneratorBuiltin)?.GenerationTimings);
			umaGenerator = _umaGenerator;
			umaData = _umaData;
			this.updateMaterialList = updateMaterialList;
			scaleFactor = InitialScaleFactor;
			textureProcesser = new TextureProcessPRO();

			long atlasPreparationStart = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                Start();
                AssignPreviousPrivateAtlases();
                Ticks_MaterialPreparation += System.Diagnostics.Stopwatch.GetTimestamp() - atlasPreparationStart;
                long packingStart = System.Diagnostics.Stopwatch.GetTimestamp();

                umaData.generatedMaterials.rendererAssets = uniqueRenderers;
                umaData.generatedMaterials.materials = generatedMaterials;

                GenerateAtlasData();
                OptimizeAtlas();
                Ticks_AtlasPacking += System.Diagnostics.Stopwatch.GetTimestamp() - packingStart;
                _umaGenerator.atlasPreparationTicks += System.Diagnostics.Stopwatch.GetTimestamp() - atlasPreparationStart;

                textureProcesser.ProcessTexture(_umaData,_umaGenerator);
            }
            finally
            {
                // Atlases that the new build did not reacquire are destroyed here.
                ReleaseRetainedAtlases();
                // Handed-over textures that no new material claimed.
                ReleasePreviousPrivateAtlases();
            }

            atlasPreparationStart = System.Diagnostics.Stopwatch.GetTimestamp();
            UpdateUV();
            _umaGenerator.atlasPreparationTicks += System.Diagnostics.Stopwatch.GetTimestamp() - atlasPreparationStart;

			// Procedural textures were done here 
			if (updateMaterialList)
			{
                var atlasses = umaData.generatedMaterials.materials;

                // Reuse these lists to reduce allocations per renderer
                var newMats = new List<Material>();
                var mats = new List<Material>();

                for (int j = 0; j < umaData.RendererCount; j++)
                {
                    var renderer = umaData.GetRenderer(j);
                    var rAsset = umaData.GetRendererAsset(j);

                    mats.Clear();
                    renderer.GetSharedMaterials(mats);

                    newMats.Clear();

                    for (int i = 0; i < atlasses.Count; i++)
                    {
                        var gm = atlasses[i];
                        if (gm.rendererAsset != rAsset)
                            continue;

                        // Destination index in the new material list
                        int dstIndex = newMats.Count;

                        // Destroy existing material in the destination slot if not tagged "Keep"
                        if (dstIndex < mats.Count && mats[dstIndex] != null)
                        {
                            var keepTag = mats[dstIndex].GetTag("Keep", false);
                            if (string.IsNullOrEmpty(keepTag) && !UMAGeneratedResourceCache.IsManagedResource(mats[dstIndex]))
                            {
                                UMAUtils.DestroySceneObject(mats[dstIndex]);
                            }
                        }

                        // First pass material
                        Material firstPass = gm.material != null ? gm.material : gm.umaMaterial != null ? gm.umaMaterial.material : null;
                        if (firstPass == null)
                        {
                            continue;
                        }

                        newMats.Add(firstPass);

                        gm.skinnedMeshRenderer = renderer;
                        gm.materialIndex = dstIndex;

                        UMAGeneratorPro.ApplyMaterialParameters(gm, umaData, firstPass);
                        UMADefaultMeshCombiner.CopyMaterialTextures(firstPass, gm.material, gm.umaMaterial);
                        if (gm.material.HasProperty("_OverlayCount"))
                        {
                            UMADefaultMeshCombiner.SetCompositingParameters(firstPass, gm);
                        }

                        // Ensure submesh index is set to the first pass index
                        for (int k = 0; k < gm.materialFragments.Count; k++)
                        {
                            gm.materialFragments[k].slotData.submeshIndex = dstIndex;
                        }

                        // Optional second pass
                        if (gm.umaMaterial.secondPass != null)
                        {
Material secondPass = gm.secondPassMaterial;
                            if (secondPass == null || secondPass == firstPass || secondPass.shader != gm.umaMaterial.secondPass.shader)
                            {
                                // Replacing the second pass must not strand the previous private instance.
                                if (secondPass != null && secondPass != firstPass)
                                {
                                    if (gm.cachedSecondPass != null)
                                    {
                                        gm.cachedSecondPass.Dispose();
                                        gm.cachedSecondPass = null;
                                    }
                                    else if (!UMAGeneratedResourceCache.IsManagedResource(secondPass))
                                    {
                                        UMAUtils.DestroySceneObject(secondPass);
                                    }
                                }
                                secondPass = GameObject.Instantiate(gm.umaMaterial.secondPass);
                                gm.secondPassMaterial = secondPass;
                            }

                            UMAGeneratorPro.ApplyMaterialParameters(gm, umaData, secondPass);
                            UMADefaultMeshCombiner.CopyMaterialTextures(secondPass, gm.material, gm.umaMaterial);
                            if (gm.material.HasProperty("_OverlayCount"))
                            {
                                UMADefaultMeshCombiner.SetCompositingParameters(secondPass, gm);
                            }

                            newMats.Add(secondPass);
                        }
                    }

                    renderer.sharedMaterials = newMats.ToArray();
                }
                UMAResourceReuse.FinalizeSurfaces(umaData);
                /*
				List<Material> mats = new List<Material>(20);
				List<Material> newMats = new List<Material>(20);
                for (int j = 0; j < umaData.RendererCount; j++)
				{
					var renderer = umaData.GetRenderer(j);
					renderer.GetSharedMaterials(mats);
                    //var mats = renderer.sharedMaterials;
                    //var newMats = new Material[mats.Count];
					var atlasses = umaData.generatedMaterials.materials;	
					int materialIndex = 0;
					for (int i = 0; i < atlasses.Count; i++)
					{
						if (atlasses[i].rendererAsset == umaData.GetRendererAsset(j))
						{
							if (mats.Count > materialIndex) 
							{
                                if (mats[materialIndex] != null)
                                {
                                    var val = mats[materialIndex].GetTag("Keep", false);
                                    if (string.IsNullOrEmpty(val))
                                    {
                                        UMAUtils.DestroySceneObject(mats[materialIndex]);
                                    }
                                }
							}
							else
                            {
								newMats.Add(null);
								//List<Material> listMats = new List<Material>(newMats);
								//listMats.Add(null);
								//newMats = listMats.ToArray();
							}
							var atlassedMaterial = atlasses[i].material;
                            while (newMats.Count <= materialIndex)
                                newMats.Add(null);
                            newMats[materialIndex] = atlassedMaterial;

							atlasses[i].skinnedMeshRenderer = renderer;
							atlasses[i].materialIndex = materialIndex;
                            var cm = atlasses[i];
                            var firstPass = newMats[materialIndex];
                            UMAGeneratorPro.ApplyMaterialParameters(cm, umaData, firstPass);
                            UMADefaultMeshCombiner.CopyMaterialTextures(firstPass, cm.material, cm.umaMaterial);
                            if (cm.material.HasProperty("_OverlayCount"))
                            {
                                UMADefaultMeshCombiner.SetCompositingParameters(firstPass, cm);
                            }

                            for(int k=0; k< cm.materialFragments.Count; k++)
                            {
                                var matfrag = cm.materialFragments[k];
                                matfrag.slotData.submeshIndex = materialIndex;
                            }

                            if (atlasses[i].umaMaterial.secondPass != null) 
                            {
								Material secondPass = null;
                                if (cm.umaMaterial.materialType == UMAMaterial.MaterialType.UseExistingMaterial)
								{
                                    secondPass = cm.material;
                                }
								else
								{
									secondPass = GameObject.Instantiate(cm.umaMaterial.secondPass);
								}
                                cm.secondPassMaterial = secondPass;
                                // Apply shader property blocks to second pass material
                                UMAGeneratorPro.ApplyMaterialParameters(cm, umaData, secondPass);
                                // set textures based on overlay texture channels
                                UMADefaultMeshCombiner.CopyMaterialTextures(secondPass, cm.material, cm.umaMaterial);
                                // set compositing parameters if needed
                                if (cm.material.HasProperty("_OverlayCount"))
                                {
                                    UMADefaultMeshCombiner.SetCompositingParameters(secondPass, cm);
                                }
                                //secondPass.CopyPropertiesFromMaterial(newMats[materialIndex]);
                                materialIndex++;
                                newMats[materialIndex] = secondPass;
                                //materials.Add(secondPass);
                            }
							materialIndex++;
						}
					}
					renderer.sharedMaterials = newMats.ToArray();
				} */
			}
		}


		/// <summary>
		/// JRRM - this is where we calculate the atlas rectangles.
		/// </summary>
        private void GenerateAtlasData()
        {
            int atlasRes = umaGenerator.atlasResolution;
            Vector2 startScale = Vector2.one / scaleFactor;
            for (int i = 0; i < atlassedMaterials.Count; i++)
            {
                var generatedMaterial = atlassedMaterials[i];
                UMASourceUVCropping.Prepare(generatedMaterial, umaGenerator, umaData);
                if (generatedMaterial.umaMaterial.channels == null || generatedMaterial.umaMaterial.channels.Length == 0)
                    continue;

                var area = new SizeInt { Width = atlasRes, Height = atlasRes };
                generatedMaterial.materialFragments.Sort(comparer);
                generatedMaterial.resolutionScale = startScale;
                generatedMaterial.cropResolution = new Vector2(atlasRes, atlasRes);
                Vector2 scale = Vector2.one;
                bool scaled = false;
                switch (umaGenerator.AtlasOverflowFitMethod)
                {
                    case UMAGeneratorBase.FitMethod.MultipleHeuristics:
                        scaled = CalculateBestFit(area, atlasRes, ref scale, generatedMaterial);
                        break;
                    case UMAGeneratorBase.FitMethod.BestFitSquare:
                        scaled = CalculateBestFitSquare(area, atlasRes, ref scale, generatedMaterial);
                        break;
                    default:
                        while (!CalculateRects(generatedMaterial, area).success)
                            generatedMaterial.resolutionScale *= umaGenerator.FitPercentageDecrease;
                        break;
                }

                if (scaled)
                {
                    // No Atlas is one overlay stack filling its own texture. Scale both axes
                    // alike so a rectangular sheet keeps its texel proportions.
                    if (generatedMaterial.umaMaterial.materialType == UMAMaterial.MaterialType.NoAtlas)
                    {
                        float uniform = Mathf.Min(scale.x, scale.y);
                        scale = new Vector2(uniform, uniform);
                    }
                    generatedMaterial.resolutionScale = Vector2.Scale(scale, startScale);
                    UpdateAtlasRects(generatedMaterial, scale);
                }
                UpdateSharedRect(generatedMaterial);
            }
            preparedAtlasRectangles.Clear();
        }

        private struct AtlasRectangle
        {
            public UMAData.MaterialFragment Fragment;
            public int Width, Height;
        }

        // Scratch storage only: dimensions are rebuilt from current inputs for every fit.
        private readonly List<AtlasRectangle> preparedAtlasRectangles = new List<AtlasRectangle>();
        private readonly List<Rect> bestAtlasRectangles = new List<Rect>();
        private static readonly MaxRectsBinPack.FreeRectChoiceHeuristic[] AtlasHeuristics =
        {
            MaxRectsBinPack.FreeRectChoiceHeuristic.RectBestShortSideFit,
            MaxRectsBinPack.FreeRectChoiceHeuristic.RectBestLongSideFit,
            MaxRectsBinPack.FreeRectChoiceHeuristic.RectBestAreaFit
        };

        private void PrepareAtlasRectangles(UMAData.GeneratedMaterial material)
        {
            preparedAtlasRectangles.Clear();
            foreach (var fragment in material.materialFragments)
            {
                fragment.atlasRegion = Rect.zero;
                if (fragment.isRectShared || fragment.isNoTextures) continue;
                var textures = fragment.baseOverlay?.textureList;
                if (textures == null || textures.Length == 0 || textures[0] == null) continue;

                var texture = textures[0];
                int width = Mathf.FloorToInt(texture.width * material.resolutionScale.x *
                    fragment.slotData.overlayScale * fragment.sourceUVRect.width);
                int height = Mathf.FloorToInt(texture.height * material.resolutionScale.y *
                    fragment.slotData.overlayScale * fragment.sourceUVRect.height);
                if (width <= 0 || height <= 0) continue;
                preparedAtlasRectangles.Add(new AtlasRectangle { Fragment = fragment, Width = width, Height = height });
            }
        }

        private PackSize PackAtlasRectangles(SizeInt area, MaxRectsBinPack.FreeRectChoiceHeuristic heuristic)
        {
            packTexture.Init(area.Width, area.Height, false);
            PackSize pack = default;
            foreach (var rectangle in preparedAtlasRectangles)
            {
                Rect region = packTexture.Insert(rectangle.Width, rectangle.Height, heuristic);
                rectangle.Fragment.atlasRegion = region;
                pack.Width = rectangle.Width;
                pack.Height = rectangle.Height;
                pack.xMax = Math.Max(pack.xMax, (int)region.xMax);
                pack.yMax = Math.Max(pack.yMax, (int)region.yMax);
                if (region.height == 0)
                {
                    if (umaGenerator.fitAtlas) return pack;
                    if (Debug.isDebugBuild)
                        Debug.Log("Atlas fitting is disabled and the atlas is too small. Textures that do not fit are skipped. Enable atlas fitting or increase the atlas resolution.",
                            umaData != null ? umaData.gameObject : null);
                }
            }
            pack.success = true;
            return pack;
        }

        private PackSize CalculateRects(UMAData.GeneratedMaterial material, SizeInt area)
        {
            // Decrease Resolution changes the scale on each attempt.
            PrepareAtlasRectangles(material);
            return PackAtlasRectangles(area, MaxRectsBinPack.FreeRectChoiceHeuristic.RectBestLongSideFit);
        }

        // Keep the coordinates belonging to the winning bounds, including when a later attempt fails.
        private bool TryPackBest(SizeInt area, out PackSize bestPack, out PackSize longSideAttempt)
        {
            bestPack = longSideAttempt = default;
            bestAtlasRectangles.Clear();
            long bestArea = long.MaxValue;
            int bestMaxSpan = int.MaxValue;
            foreach (var heuristic in AtlasHeuristics)
            {
                var pack = PackAtlasRectangles(area, heuristic);
                if (heuristic == MaxRectsBinPack.FreeRectChoiceHeuristic.RectBestLongSideFit)
                    longSideAttempt = pack;
                if (!pack.success) continue;

                long usedArea = (long)Math.Max(1, pack.xMax) * Math.Max(1, pack.yMax);
                int maxSpan = Math.Max(pack.xMax, pack.yMax);
                if (usedArea < bestArea || (usedArea == bestArea && maxSpan < bestMaxSpan))
                {
                    bestArea = usedArea;
                    bestMaxSpan = maxSpan;
                    bestPack = pack;
                    bestAtlasRectangles.Clear();
                    foreach (var rectangle in preparedAtlasRectangles)
                        bestAtlasRectangles.Add(rectangle.Fragment.atlasRegion);
                }
            }
            if (!bestPack.success) return false;
            for (int i = 0; i < preparedAtlasRectangles.Count; i++)
                preparedAtlasRectangles[i].Fragment.atlasRegion = bestAtlasRectangles[i];
            return true;
        }

        private bool CalculateBestFit(SizeInt area, float atlasRes, ref Vector2 scale, UMAData.GeneratedMaterial material)
        {
            PrepareAtlasRectangles(material);
            if (preparedAtlasRectangles.Count == 0) return false;
            while (true)
            {
                if (TryPackBest(area, out var bestPack, out var longSideAttempt))
                    return GetAtlasScale(area, atlasRes, bestPack, ref scale);
                // Reuse the failed long-side attempt instead of packing it a fourth time.
                GrowAtlasArea(ref area, longSideAttempt);
            }
        }

        private bool CalculateBestFitSquare(SizeInt area, float atlasRes, ref Vector2 scale, UMAData.GeneratedMaterial material)
        {
            PrepareAtlasRectangles(material);
            if (preparedAtlasRectangles.Count == 0) return false;
            if (umaGenerator.fitAtlas && TryFitSimpleRectangles(atlasRes, ref scale, out bool scaled))
                return scaled;
            while (true)
            {
                var pack = PackAtlasRectangles(area, MaxRectsBinPack.FreeRectChoiceHeuristic.RectBestLongSideFit);
                if (pack.success) return GetAtlasScale(area, atlasRes, pack, ref scale);
                GrowAtlasArea(ref area, pack);
            }
        }

        private static bool GetAtlasScale(SizeInt area, float atlasRes, PackSize pack, ref Vector2 scale)
        {
            if (area.Width == atlasRes && area.Height == atlasRes) return false;
            scale = new Vector2(atlasRes / Math.Max(1, pack.xMax), atlasRes / Math.Max(1, pack.yMax));
            return true;
        }

        private static void GrowAtlasArea(ref SizeInt area, PackSize pack)
        {
            // Retain the existing growth order for mixed rectangles.
            checked
            {
                if (area.Width < area.Height)
                {
                    int projected = pack.xMax + pack.Width;
                    area.Width = projected > area.Width ? projected : area.Width + Math.Max(1, pack.Width);
                }
                else
                {
                    int projected = pack.yMax + pack.Height;
                    area.Height = projected > area.Height ? projected : area.Height + Math.Max(1, pack.Height);
                }
            }
        }

        private bool TryFitSimpleRectangles(float atlasRes, ref Vector2 scale, out bool scaled)
        {
            scaled = false;
            int count = preparedAtlasRectangles.Count;
            var first = preparedAtlasRectangles[0];
            bool identical = true;
            for (int i = 1; i < count; i++)
                if (preparedAtlasRectangles[i].Width != first.Width || preparedAtlasRectangles[i].Height != first.Height)
                { identical = false; break; }
            if (!identical && count != 2) return false;

            int bestColumns = 1;
            float bestMinScale = -1, bestPixelScale = -1;
            long bestArea = long.MaxValue, bestSpan = long.MaxValue;
            Vector2 bestScale = Vector2.one;
            for (int columns = 1; columns <= count; columns++)
            {
                long width, height;
                if (identical)
                {
                    width = (long)columns * first.Width;
                    height = (long)((count + columns - 1) / columns) * first.Height;
                }
                else
                {
                    var second = preparedAtlasRectangles[1];
                    width = columns == 1 ? Math.Max(first.Width, second.Width) : (long)first.Width + second.Width;
                    height = columns == 1 ? (long)first.Height + second.Height : Math.Max(first.Height, second.Height);
                }
                // Favor detail in the weaker axis, then total texels. Never upscale a source axis.
                Vector2 candidate = new Vector2(Mathf.Min(1, atlasRes / width), Mathf.Min(1, atlasRes / height));
                float minScale = Mathf.Min(candidate.x, candidate.y);
                float pixelScale = candidate.x * candidate.y;
                long usedArea = width * height, span = Math.Max(width, height);
                if (minScale > bestMinScale || minScale == bestMinScale &&
                    (pixelScale > bestPixelScale || pixelScale == bestPixelScale &&
                    (usedArea < bestArea || usedArea == bestArea && span < bestSpan)))
                {
                    bestColumns = columns;
                    bestMinScale = minScale;
                    bestPixelScale = pixelScale;
                    bestArea = usedArea;
                    bestSpan = span;
                    bestScale = candidate;
                }
            }
            for (int i = 0; i < count; i++)
            {
                var rectangle = preparedAtlasRectangles[i];
                rectangle.Fragment.atlasRegion = new Rect(
                    (long)(i % bestColumns) * first.Width, (long)(i / bestColumns) * first.Height,
                    rectangle.Width, rectangle.Height);
            }
            scale = bestScale;
            scaled = scale.x != 1 || scale.y != 1;
            return true;
        }

        private void UpdateAtlasRects(UMAData.GeneratedMaterial material, Vector2 scale)
        {
            int atlasRes = umaGenerator.atlasResolution;
            foreach (var fragment in material.materialFragments)
            {
                if (fragment.isRectShared) continue;
                Rect region = fragment.atlasRegion;
                // Round shared edges identically. Rounding position and size separately can
                // overlap neighbors or extend one pixel past the atlas due to float error.
                int xMin = Mathf.Clamp(Mathf.CeilToInt(region.xMin * scale.x), 0, atlasRes);
                int yMin = Mathf.Clamp(Mathf.CeilToInt(region.yMin * scale.y), 0, atlasRes);
                int xMax = Mathf.Clamp(Mathf.CeilToInt(region.xMax * scale.x), xMin, atlasRes);
                int yMax = Mathf.Clamp(Mathf.CeilToInt(region.yMax * scale.y), yMin, atlasRes);
                fragment.atlasRegion = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            }
        }

        private void UpdateSharedRect(UMAData.GeneratedMaterial material)
        {
            foreach (var fragment in material.materialFragments)
                if (fragment.isRectShared) fragment.atlasRegion = fragment.rectFragment.atlasRegion;
        }

		private bool OldCalculateRects(UMAData.GeneratedMaterial material)
		{
			Rect nullRect = new Rect(0, 0, 0, 0);
			packTexture.Init(umaGenerator.atlasResolution, umaGenerator.atlasResolution, false);

			for (int atlasElementIndex = 0; atlasElementIndex < material.materialFragments.Count; atlasElementIndex++)
			{
				var tempMaterialDef = material.materialFragments[atlasElementIndex];
				if (tempMaterialDef.isRectShared)
                {
                    continue;
                }

                if (tempMaterialDef.isNoTextures)
                {
                    continue;
                }

                int width = Mathf.FloorToInt(tempMaterialDef.baseOverlay.textureList[0].width * material.resolutionScale.x * tempMaterialDef.slotData.overlayScale * tempMaterialDef.sourceUVRect.width);
				int height = Mathf.FloorToInt(tempMaterialDef.baseOverlay.textureList[0].height * material.resolutionScale.y * tempMaterialDef.slotData.overlayScale * tempMaterialDef.sourceUVRect.height);
				
				// If either width or height are 0 we will end up with nullRect and potentially loop forever
				if (width == 0 || height == 0) 
				{
					tempMaterialDef.atlasRegion = nullRect;
					continue;
				}
				
				tempMaterialDef.atlasRegion = packTexture.Insert(width, height, MaxRectsBinPack.FreeRectChoiceHeuristic.RectBestLongSideFit);

				if (tempMaterialDef.atlasRegion == nullRect)
				{
					if (umaGenerator.fitAtlas)
					{
						//if (Debug.isDebugBuild) // JRRM : re-enable this
						//	Debug.LogWarning("Atlas resolution is too small, Textures will be reduced.", umaData.gameObject);
						return false;
					}
					else
					{
						if (Debug.isDebugBuild)
                        {
                            Debug.Log("Atlas fitting is disabled and the atlas is too small. Textures that do not fit are skipped. Enable atlas fitting or increase the atlas resolution.", umaData.gameObject);
                        }
                    }
				}
			}
			return true;
		}

		private void OptimizeAtlas()
		{
			for (int atlasIndex = 0; atlasIndex < atlassedMaterials.Count; atlasIndex++)
			{
				var material = atlassedMaterials[atlasIndex];
				if (material.umaMaterial.IsEmpty)
                {
					continue;
                }
				Vector2 usedArea = new Vector2(0, 0);
				for (int atlasElementIndex = 0; atlasElementIndex < material.materialFragments.Count; atlasElementIndex++)
				{
					if (material.materialFragments[atlasElementIndex].atlasRegion.xMax > usedArea.x)
					{
						usedArea.x = material.materialFragments[atlasElementIndex].atlasRegion.xMax;
					}

					if (material.materialFragments[atlasElementIndex].atlasRegion.yMax > usedArea.y)
					{
						usedArea.y = material.materialFragments[atlasElementIndex].atlasRegion.yMax;
					}
				}

				// Headless generation and generated materials without a usable
				// base texture can legitimately have no packed area. Preserve the
				// zero crop sentinel for TextureProcessPRO, but continue optimizing
				// the remaining materials. UpdateUV supplies a finite identity
				// fallback for these empty materials.
				if(Mathf.Approximately( usedArea.x, 0f ) || Mathf.Approximately( usedArea.y, 0f ))
				{
					material.cropResolution = Vector2.zero;
					continue;
				}

				// A No Atlas texture is the occupied area, which may be any size, rounded up to
				// whole 4x4 blocks so the texture can still be compressed.
				if (material.umaMaterial.materialType == UMAMaterial.MaterialType.NoAtlas)
				{
					material.cropResolution = new Vector2(AlignNoAtlasCrop(usedArea.x), AlignNoAtlasCrop(usedArea.y));
					continue;
				}

				Vector2 tempResolution = new Vector2(umaGenerator.atlasResolution, umaGenerator.atlasResolution);

				bool done = false;
				while (!done && Mathf.Abs(usedArea.x) > 0.0001)
				{
					if (tempResolution.x * 0.5f >= usedArea.x)
					{
						tempResolution = new Vector2(tempResolution.x * 0.5f, tempResolution.y);
					}
					else
					{
						done = true;
					}
				}

				done = false;
				while (!done && Mathf.Abs(usedArea.y) > 0.0001)
				{

					if (tempResolution.y * 0.5f >= usedArea.y)
					{
						tempResolution = new Vector2(tempResolution.x, tempResolution.y * 0.5f);
					}
					else
					{
						done = true;
					}
				}

				material.cropResolution = tempResolution;
			}
		}

		private int AlignNoAtlasCrop(float used)
		{
			int size = Mathf.CeilToInt(used);
			int aligned = (size + 3) & ~3;
			// Never grow past the generator's resolution to reach a block boundary.
			return aligned > umaGenerator.atlasResolution ? Mathf.Max(size, umaGenerator.atlasResolution) : aligned;
		}

		private void UpdateUV()
		{
			UMAData.GeneratedMaterials umaAtlasList = umaData.generatedMaterials;

			for (int atlasIndex = 0; atlasIndex < umaAtlasList.materials.Count; atlasIndex++)
			{
				var material = umaAtlasList.materials[atlasIndex];
				if (material == null)
				{
					throw new InvalidOperationException(
						$"Generated material {atlasIndex} is null while updating atlas UVs.");
				}
				if (material.umaMaterial == null)
				{
					throw new InvalidOperationException(
						$"Generated material {atlasIndex} has no UMAMaterial while updating atlas UVs. " +
						DescribeAtlasMaterial(material));
				}

				// JRRM: Test
				//if (material.umaMaterial.materialType != UMAMaterial.MaterialType.Atlas)
				if (!material.umaMaterial.IsGeneratedTextures)
				{
					if (material.materialFragments != null)
					{
						for (int i = 0; i < material.materialFragments.Count; i++)
						{
							MaterialFragment fragment = material.materialFragments[i];
							SlotData sd = fragment.slotData;
							//sd.skinnedMeshRenderer = 0;
							//sd.submeshIndex = 0;
							sd.UVArea.Set(0, 0, 1.0f, 1.0f);
						}
					}
					continue;
				}

				ValidateAtlasMaterialInputs(material, atlasIndex);
				if (!HasUsableAtlasArea(material))
				{
					ApplyEmptyAtlasFallback(material, umaGenerator.atlasResolution);
					if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
					{
						Debug.LogWarning(
							"UMA generated material has no usable atlas area. Texture generation was skipped " +
							"and identity UVs were retained so mesh generation can continue. This usually " +
							"means the base OverlayDataAsset has no texture, SlotData.overlayScale is zero, " +
							"or the slot uses an Atlas/NoAtlas UMAMaterial when it should use an existing " +
							"material. " + DescribeAtlasMaterial(material),
							umaData);
					}
					continue;
				}

				if (!IsPositiveFinite(material.cropResolution.x) ||
					!IsPositiveFinite(material.cropResolution.y))
				{
					throw new InvalidOperationException(
						$"Generated material {atlasIndex} has invalid cropResolution " +
						$"{material.cropResolution}; both components must be finite and greater than zero. " +
						DescribeAtlasMaterial(material));
				}

				Vector2 finalAtlasAspect = new Vector2(
					umaGenerator.atlasResolution / material.cropResolution.x,
					umaGenerator.atlasResolution / material.cropResolution.y);
				if (!IsFinite(finalAtlasAspect.x) || !IsFinite(finalAtlasAspect.y))
				{
					throw new InvalidOperationException(
						$"Generated material {atlasIndex} produced invalid atlas aspect " +
						$"{finalAtlasAspect} from atlasResolution={umaGenerator.atlasResolution} and " +
						$"cropResolution={material.cropResolution}. " + DescribeAtlasMaterial(material));
				}

				for (int atlasElementIndex = 0; atlasElementIndex < material.materialFragments.Count; atlasElementIndex++)
				{
                    var fragment = material.materialFragments[atlasElementIndex];
					if (fragment == null)
					{
						throw new InvalidOperationException(
							$"Generated material {atlasIndex} contains a null fragment at index " +
							$"{atlasElementIndex}. " + DescribeAtlasMaterial(material));
					}
					Rect tempRect = fragment.atlasRegion;
					tempRect.xMin = tempRect.xMin * finalAtlasAspect.x;
					tempRect.xMax = tempRect.xMax * finalAtlasAspect.x;
					tempRect.yMin = tempRect.yMin * finalAtlasAspect.y;
					tempRect.yMax = tempRect.yMax * finalAtlasAspect.y;
					if (!IsFinite(tempRect))
					{
						throw new InvalidOperationException(
							$"Slot '{GetSlotName(fragment.slotData)}' produced an invalid atlas region " +
							$"after crop scaling. sourceAtlasRegion={fragment.atlasRegion}, " +
							$"atlasAspect={finalAtlasAspect}. " + DescribeAtlasMaterial(material));
					}
					material.materialFragments[atlasElementIndex].atlasRegion = tempRect;

                    SlotData sd = fragment.slotData;
                    //sd.skinnedMeshRenderer = 0;
                    //sd.submeshIndex = 0;
                    //sd.vertexOffset = 0;
                    sd.UVArea.Set(0, 0, 1.0f, 1.0f);
                }
			}
		}

		private static void ValidateAtlasMaterialInputs(
			UMAData.GeneratedMaterial material, int materialIndex)
		{
			if (!IsFinite(material.resolutionScale.x) ||
				!IsFinite(material.resolutionScale.y) ||
				material.resolutionScale.x < 0f ||
				material.resolutionScale.y < 0f)
			{
				throw new InvalidOperationException(
					$"Generated material {materialIndex} has invalid resolutionScale " +
					$"{material.resolutionScale}; components must be finite and non-negative. " +
					DescribeAtlasMaterial(material));
			}

			if (material.materialFragments == null)
			{
				throw new InvalidOperationException(
					$"Generated material {materialIndex} has a null materialFragments list. " +
					DescribeAtlasMaterial(material));
			}

			for (int i = 0; i < material.materialFragments.Count; i++)
			{
				UMAData.MaterialFragment fragment = material.materialFragments[i];
				if (fragment == null)
				{
					throw new InvalidOperationException(
						$"Generated material {materialIndex} contains a null fragment at index {i}. " +
						DescribeAtlasMaterial(material));
				}
				if (!IsFinite(fragment.atlasRegion))
				{
					throw new InvalidOperationException(
						$"Slot '{GetSlotName(fragment.slotData)}' has a non-finite source atlasRegion " +
						$"{fragment.atlasRegion}. " + DescribeAtlasMaterial(material));
				}
				if (fragment.slotData != null &&
					(!IsFinite(fragment.slotData.overlayScale) ||
					 fragment.slotData.overlayScale < 0f))
				{
					throw new InvalidOperationException(
						$"Slot '{GetSlotName(fragment.slotData)}' has invalid overlayScale " +
						$"{fragment.slotData.overlayScale}; it must be finite and non-negative. " +
						DescribeAtlasMaterial(material));
				}
			}
		}

		private static bool HasUsableAtlasArea(UMAData.GeneratedMaterial material)
		{
			if (material.materialFragments == null)
			{
				return false;
			}
			for (int i = 0; i < material.materialFragments.Count; i++)
			{
				UMAData.MaterialFragment fragment = material.materialFragments[i];
				if (fragment != null && fragment.atlasRegion.width > Mathf.Epsilon &&
					fragment.atlasRegion.height > Mathf.Epsilon)
				{
					return true;
				}
			}
			return false;
		}

		private static void ApplyEmptyAtlasFallback(
			UMAData.GeneratedMaterial material, int atlasResolution)
		{
			float safeResolution = Mathf.Max(1, atlasResolution);
			material.cropResolution = new Vector2(safeResolution, safeResolution);
			material.resolutionScale = Vector2.one;
			for (int i = 0; i < material.materialFragments.Count; i++)
			{
				UMAData.MaterialFragment fragment = material.materialFragments[i];
				if (fragment == null)
				{
					continue;
				}
				fragment.atlasRegion = new Rect(0f, 0f, safeResolution, safeResolution);
				if (fragment.slotData != null)
				{
					fragment.slotData.UVArea.Set(0f, 0f, 1f, 1f);
				}
			}
		}

		private static string DescribeAtlasMaterial(
			UMAData.GeneratedMaterial material)
		{
			if (material == null)
			{
				return "generatedMaterial=<null>.";
			}

			var slots = new List<string>();
			if (material.materialFragments != null)
			{
				for (int i = 0; i < material.materialFragments.Count; i++)
				{
					SlotData slot = material.materialFragments[i]?.slotData;
					if (slot == null)
					{
						slots.Add("<null slot>");
					}
					else
					{
						slots.Add($"{GetSlotName(slot)}(asset='{slot.asset?.name ?? "<none>"}', " +
							$"overlayScale={slot.overlayScale})");
					}
				}
			}

			string umaMaterialName = material.umaMaterial != null
				? material.umaMaterial.name
				: "<null>";
			string materialType = material.umaMaterial != null
				? material.umaMaterial.materialType.ToString()
				: "<unknown>";
			return $"UMAMaterial='{umaMaterialName}', materialType={materialType}, " +
				$"UnityMaterial='{material.material?.name ?? "<null>"}', " +
				$"cropResolution={material.cropResolution}, resolutionScale={material.resolutionScale}, " +
				$"slots=[{string.Join(", ", slots)}].";
		}

		private static string GetSlotName(SlotData slot)
		{
			return string.IsNullOrEmpty(slot?.slotName)
				? slot?.asset?.name ?? "<unnamed slot>"
				: slot.slotName;
		}

		private static bool IsPositiveFinite(float value)
		{
			return IsFinite(value) && value > 0f;
		}

		private static bool IsFinite(float value)
		{
			return !float.IsNaN(value) && !float.IsInfinity(value);
		}

		private static bool IsFinite(Rect value)
		{
			return IsFinite(value.x) && IsFinite(value.y) &&
				IsFinite(value.width) && IsFinite(value.height);
		}
	}
}
