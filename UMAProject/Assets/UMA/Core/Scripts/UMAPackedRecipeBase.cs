#define UMA_UNPACK_OPTIMIZED

using UnityEngine;
using System.Collections.Generic;
using System;
using System.Runtime.CompilerServices;
using UMA.CharacterSystem;
namespace UMA
{
	/// <summary>
	/// Base class for serializing recipes as "packed" int/byte based data.
	/// </summary>
	#if UNITY_6000_7_OR_NEWER
	[global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
	#endif
	public abstract class UMAPackedRecipeBase : UMARecipeBase
	{
#if UMA_UNPACK_OPTIMIZED
		// Lightweight caches reused per unpack call
		static readonly Dictionary<string, SlotDataAsset> _slotAssetCache = new Dictionary<string, SlotDataAsset>(64);
		static readonly Dictionary<string, OverlayDataAsset> _overlayAssetCache = new Dictionary<string, OverlayDataAsset>(256);

		[RuntimeInitializeOnLoadMethod(
			RuntimeInitializeLoadType.SubsystemRegistration)]
		static void ResetUnpackCaches()
		{
			ClearUnpackCaches();
		}

		// Clears small caches (called each unpack to avoid stale growth)
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static void ClearUnpackCaches()
		{
			_slotAssetCache.Clear();
			_overlayAssetCache.Clear();
		}
#endif
		/// <summary>
		/// Load data into the specified UMA recipe.
		/// </summary>
		/// <param name="umaRecipe">UMA recipe.</param>
		/// <param name="context">Context.</param>
		public override void Load(UMA.UMAData.UMARecipe umaRecipe, bool loadSlots = true)
		{
            using var profile = UMACharacterBuildProfiler.LoadRecipe.Auto();
            var packedRecipe = PackedLoadForUnpack();
			UnpackRecipe(umaRecipe, packedRecipe, loadSlots);
		}

		public override void Load(UMAData.UMARecipe umaRecipe, RaceData raceData)
		{
            using var profile = UMACharacterBuildProfiler.LoadRecipe.Auto();
            var packed = PackedLoadForUnpack();
			UnpackRecipeWithRaceDefaults(umaRecipe, packed, raceData);
		}


		public static UMAData.UMARecipe UnpackRecipe(UMAPackRecipe umaPackRecipe)
		{
			UMAData.UMARecipe umaRecipe = new UMAData.UMARecipe();
			UnpackRecipe(umaRecipe, umaPackRecipe);
			return umaRecipe;
		}


		public static void UnpackRecipe(UMA.UMAData.UMARecipe umaRecipe, UMAPackRecipe umaPackRecipe, bool loadSlots = true, RaceData race = null)
		{
            using var profile = UMACharacterBuildProfiler.UnpackRecipe.Auto();
			umaRecipe.missingAssets = null;
			umaRecipe.unreadDna = null;
			switch (umaPackRecipe.version)
			{
				case 3:
					UnpackRecipeVersion3(umaRecipe, umaPackRecipe, loadSlots, race);
					break;

				case 2:
					UnpackRecipeVersion2(umaRecipe, umaPackRecipe);
					break;

				case 1:
				default:
					if (UnpackRecipeVersion1(umaRecipe, umaPackRecipe))
					{
						umaRecipe.MergeMatchingOverlays();
					}
					break;
			}
		}

		/// <summary>
		/// Save data from the specified UMA recipe.
		/// </summary>
		/// <param name="umaRecipe">UMA recipe.</param>
		/// <param name="context">Context.</param>
		public override void Save(UMA.UMAData.UMARecipe umaRecipe)
		{
			umaRecipe.MergeMatchingOverlays();
			var packedRecipe = PackRecipeV3(umaRecipe);
			PackedSave(packedRecipe);
		}

		/// <summary>
		/// Load serialized data into the packed recipe.
		/// </summary>
		/// <returns>The UMAPackRecipe.</returns>
		/// <param name="context">Context.</param>
        public abstract UMAPackRecipe PackedLoad();

        // The public PackedLoad contract returns editable data. Internal loading may use
        // privately retained serialized input, but must not share mutable unpacked state.
        protected virtual UMAPackRecipe PackedLoadForUnpack() => PackedLoad();

		/// <summary>
		/// Serialize the packed recipe.
		/// </summary>
		/// <param name="packedRecipe">Packed recipe.</param>
		/// <param name="context">Context.</param>
		public abstract void PackedSave(UMAPackRecipe packedRecipe);

		#region Packing Related

		[System.Serializable]
		public class packedSlotData
		{
			public string slotID;
			public int overlayScale = 1;
			public int copyOverlayIndex = -1;
			public packedOverlayData[] OverlayDataList;
		}

		[System.Serializable]
		public class packedOverlayData
		{
			public string overlayID;
			public int[] colorList;
			[System.NonSerialized]
			public int[][] channelMaskList;
			[System.NonSerialized]
			public int[][] channelAdditiveMaskList;

			public int[] rectList;
		}

		[System.Serializable]
		public class PackedSlotDataV2
		{
			public string id;
			public int scale = 1;
			public int copyIdx = -1;
			public PackedOverlayDataV2[] overlays;
		}

		[System.Serializable]
		public class PackedOverlayDataV2
		{
			public string id;
			public int colorIdx;
			public int[] rect;
		}

		[System.Serializable]
		public class PackedOverlayColorDataV2
		{
			public string name;
			public byte[] color;
			[System.NonSerialized]
			public byte[][] masks;
			[System.NonSerialized]
			public byte[][] addMasks;

			public PackedOverlayColorDataV2()
			{
				name = "";
				color = new byte[4];
			}

			public PackedOverlayColorDataV2(OverlayColorData colorData)
			{
				name = colorData.name;
				color = new byte[4];
				color[0] = (byte)Mathf.FloorToInt(colorData.color.r * 255f);
				color[1] = (byte)Mathf.FloorToInt(colorData.color.g * 255f);
				color[2] = (byte)Mathf.FloorToInt(colorData.color.b * 255f);
				color[3] = (byte)Mathf.FloorToInt(colorData.color.a * 255f);
				if (UMAPackRecipe.ArrayHasData(colorData.channelMask))
				{
					int channelCount = colorData.channelMask.Length;
					masks = new byte[channelCount][];
					addMasks = new byte[channelCount][];
					for (int channel = 0; channel < channelCount; channel++)
					{
						masks[channel] = new byte[4];
						addMasks[channel] = new byte[4];
						Color32 maskColor = colorData.channelMask[channel];
						masks[channel][0] = maskColor.r;
						masks[channel][1] = maskColor.g;
						masks[channel][2] = maskColor.b;
						masks[channel][3] = maskColor.a;
						Color32 additiveMaskColor = colorData.channelAdditiveMask[channel];
						addMasks[channel][0] = additiveMaskColor.r;
						addMasks[channel][1] = additiveMaskColor.g;
						addMasks[channel][2] = additiveMaskColor.b;
						addMasks[channel][3] = additiveMaskColor.a;
					}
				}
			}

			public void SetOverlayColorData(OverlayColorData overlayColorData)
			{
				overlayColorData.name = name;
				if (UMAPackRecipe.ArrayHasData(masks))
				{
					int channelCount = masks.Length;
					overlayColorData.channelMask = new Color[channelCount];
					overlayColorData.channelAdditiveMask = new Color[channelCount];
					for (int channel = 0; channel < channelCount; channel++)
					{
						overlayColorData.channelMask[channel].r = masks[channel][0] / 255f;
						overlayColorData.channelMask[channel].g = masks[channel][1] / 255f;
						overlayColorData.channelMask[channel].b = masks[channel][2] / 255f;
						overlayColorData.channelMask[channel].a = masks[channel][3] / 255f;
						overlayColorData.channelAdditiveMask[channel].r = addMasks[channel][0];
						overlayColorData.channelAdditiveMask[channel].g = addMasks[channel][1];
						overlayColorData.channelAdditiveMask[channel].b = addMasks[channel][2];
						overlayColorData.channelAdditiveMask[channel].a = addMasks[channel][3];
					}
				}
				else
				{
					overlayColorData.channelMask = new Color[1];
					overlayColorData.channelAdditiveMask = new Color[1];
					overlayColorData.channelMask[0] = new Color(color[0] / 255f, color[1] / 255f, color[2] / 255f, color[3] / 255f);
				}
			}
		}


		[System.Serializable]
		public class PackedSlotDataV3
		{
			public string id;
			public int scale = 1;
			public int copyIdx = -1;
			public PackedOverlayDataV3[] overlays;
			public string[] Tags; // Any recipe specific tags.
			public string[] Races;
			public string blendShapeTarget;
			public float overSmoosh;
			public float smooshDistance;
			public bool smooshInvertX;
			public bool smooshInvertY;
			public bool smooshInvertZ;
			public bool smooshInvertDist;
			public string smooshTargetTag;
			public string smooshableTag;
			public bool isSwapSlot;
			public string swapTag;
			public int uvOverride;
			public bool isDisabled;
			public int expandAlongNormal; // Fixed point expansion along normals. divided by 10,000,000
			public bool isPlaceholderSlot; // Placeholder wildcard slot with no backing asset

		}

		[System.Serializable]
		public class PackedOverlayDataV3
		{
			public string id;
			public int colorIdx;
			// public int[] rect;
			public float[] rect;
			public bool isTransformed;
			public Vector3 scale;
			public float rotation;
			public int[] blendModes;
			public string[] Tags; // Any recipe specific tags.
			public bool[] tiling;
			public int uvOverride;
			public Vector2 translate;
			public Color transparentMultiplier = Color.clear;
			public bool hasTransparentMultiplier;
		}

#if (UNITY_STANDALONE || UNITY_IOS || UNITY_ANDROID || UNITY_PS4 || UNITY_XBOXONE) && !UNITY_2017_3_OR_NEWER //supported platforms for procedural materials
		[System.Serializable]
		public class PackedOverlaySubstanceData
		{
			const float floatIntScale = 1024f;
			const float intFloatScale = 1f / floatIntScale;

			public string name;
			public int type;
			public int[] vals;
			public string text;

			public PackedOverlaySubstanceData(OverlayData.OverlayProceduralData proceduralData)
			{
				this.name = proceduralData.name;
				this.type = (int)proceduralData.type;
				switch (proceduralData.type)
				{
					case ProceduralPropertyType.Boolean:
						vals = new int[1];
						vals[0] = proceduralData.booleanValue ? 1 : 0;
						break;
					case ProceduralPropertyType.Color3:
						vals = new int[3];
						Color32 color3 = proceduralData.colorValue;
						vals[0] = color3.r;
						vals[1] = color3.g;
						vals[2] = color3.b;
						break;
					case ProceduralPropertyType.Color4:
						vals = new int[4];
						Color32 color4 = proceduralData.colorValue;
						vals[0] = color4.r;
						vals[1] = color4.g;
						vals[2] = color4.b;
						vals[3] = color4.a;
						break;
					case ProceduralPropertyType.Enum:
						vals = new int[1];
						vals[0] = proceduralData.enumValue;
						break;
					case ProceduralPropertyType.Float:
						vals = new int[1];
						vals[0] = Mathf.FloorToInt(proceduralData.floatValue * floatIntScale);
						break;
					case ProceduralPropertyType.Vector2:
						vals = new int[2];
						vals[0] = Mathf.FloorToInt(proceduralData.vectorValue.x * floatIntScale);
						vals[1] = Mathf.FloorToInt(proceduralData.vectorValue.y * floatIntScale);
						break;
					case ProceduralPropertyType.Vector3:
						vals = new int[3];
						vals[0] = Mathf.FloorToInt(proceduralData.vectorValue.x * floatIntScale);
						vals[1] = Mathf.FloorToInt(proceduralData.vectorValue.y * floatIntScale);
						vals[2] = Mathf.FloorToInt(proceduralData.vectorValue.z * floatIntScale);
						break;
					case ProceduralPropertyType.Vector4:
						vals = new int[4];
						vals[0] = Mathf.FloorToInt(proceduralData.vectorValue.x * floatIntScale);
						vals[1] = Mathf.FloorToInt(proceduralData.vectorValue.y * floatIntScale);
						vals[2] = Mathf.FloorToInt(proceduralData.vectorValue.z * floatIntScale);
						vals[3] = Mathf.FloorToInt(proceduralData.vectorValue.w * floatIntScale);
						break;
					case ProceduralPropertyType.Texture:
						if (Debug.isDebugBuild)
							Debug.LogWarning("Unsupported Texture property on OverlayProceduralData.");
						break;
					default:
						if (Debug.isDebugBuild)
							Debug.LogError("Unsupported type enum in OverlayProceduralData! " + proceduralData.type);
						break;
				}
			}

			public void SetOverlayProceduralData(OverlayData.OverlayProceduralData proceduralData)
			{
				proceduralData.name = this.name;
				switch (this.type)
				{
					case (int)ProceduralPropertyType.Boolean:
						proceduralData.type = ProceduralPropertyType.Boolean;
						proceduralData.booleanValue = this.vals[0] > 0;
						break;
					case (int)ProceduralPropertyType.Color3:
						proceduralData.type = ProceduralPropertyType.Color3;
						proceduralData.colorValue = new Color32((byte)this.vals[0], (byte)this.vals[1], (byte)this.vals[2], 255);
						break;
					case (int)ProceduralPropertyType.Color4:
						proceduralData.type = ProceduralPropertyType.Color4;
						proceduralData.colorValue = new Color32((byte)this.vals[0], (byte)this.vals[1], (byte)this.vals[2], (byte)this.vals[3]);
						break;
					case (int)ProceduralPropertyType.Enum:
						proceduralData.type = ProceduralPropertyType.Enum;
						proceduralData.enumValue = this.vals[0];
						break;
					case (int)ProceduralPropertyType.Float:
						proceduralData.type = ProceduralPropertyType.Float;
						proceduralData.floatValue = intFloatScale * this.vals[0];
						break;
					case (int)ProceduralPropertyType.Vector2:
						proceduralData.type = ProceduralPropertyType.Vector2;
						proceduralData.vectorValue.x = intFloatScale * this.vals[0];
						proceduralData.vectorValue.y = intFloatScale * this.vals[1];
						break;
					case (int)ProceduralPropertyType.Vector3:
						proceduralData.type = ProceduralPropertyType.Vector3;
						proceduralData.vectorValue.x = intFloatScale * this.vals[0];
						proceduralData.vectorValue.y = intFloatScale * this.vals[1];
						proceduralData.vectorValue.z = intFloatScale * this.vals[2];
						break;
					case (int)ProceduralPropertyType.Vector4:
						proceduralData.type = ProceduralPropertyType.Vector4;
						proceduralData.vectorValue.x = intFloatScale * this.vals[0];
						proceduralData.vectorValue.y = intFloatScale * this.vals[1];
						proceduralData.vectorValue.z = intFloatScale * this.vals[2];
						proceduralData.vectorValue.w = intFloatScale * this.vals[3];
						break;
					case (int)ProceduralPropertyType.Texture:
						proceduralData.type = ProceduralPropertyType.Texture;
						if (Debug.isDebugBuild)
							Debug.LogWarning("Unsupported Texture property in PackedOverlaySubstanceData.");
						break;
					default:
						if (Debug.isDebugBuild)
							Debug.LogError("Bad type enum in PackedOverlaySubstanceData! " + this.type);
						break;
				}
			}
		}
#endif

		[System.Serializable]
        public class PackedOverlayColorDataV3
        {
            [NonSerialized] private string[] parsedPropertyText;
            [NonSerialized] private UMAProperty[] parsedProperties;

            private UMAProperty UnpackProperty(int index)
            {
                if (parsedProperties == null || parsedProperties.Length != ShaderParms.Length)
                {
                    parsedProperties = new UMAProperty[ShaderParms.Length];
                    parsedPropertyText = new string[ShaderParms.Length];
                }
                if (parsedProperties[index] == null || !ReferenceEquals(parsedPropertyText[index], ShaderParms[index]))
                {
                    parsedProperties[index] = UMAProperty.FromString(ShaderParms[index]);
                    parsedPropertyText[index] = ShaderParms[index];
                }
                // Every avatar receives independent editable shader parameters.
                var property = parsedProperties[index];
                if (property is UMAFloatProperty || property is UMAIntProperty || property is UMAColorProperty ||
                    property is UMAVectorProperty || property is UMAOverlayTransformProperty)
                    return property.Clone();
                // Runtime-only array/buffer property types may have uninitialized values
                // that their Clone implementations cannot copy. Keep their original path.
                return UMAProperty.FromString(ShaderParms[index]);
            }
			public string name;
			// Put everything in one array
			public short[] colors;
			public string[] ShaderParms;
			public bool alwaysUpdate;
			public bool alwaysUpdateParms;
			public bool isBaseColor;
			public int displayColor;
			// Whether the swatch shows displayColor rather than the first channel's color (editor setting).
			public bool showDisplayColor;
			public PackedOverlayColorDataV3()
			{
				name = "";
				colors = new short[0];
				ShaderParms = new string[0];
#if UNITY_EDITOR
				alwaysUpdate = false;
				isBaseColor = false;
#endif
			}

			/// <summary>
			/// The swatch color a color is packed with: channel 0 for a color with channels (as before); a color
			/// with no channels has no channel 0 (its color reads as white), so its own display color is stored,
			/// as it is when the swatch was chosen apart from the first channel's color (Show Display Color).
			/// </summary>
			internal static int PackedSwatch(OverlayColorData colorData)
			{
				bool ownSwatch = !UMAPackRecipe.ArrayHasData(colorData.channelMask);
#if UNITY_EDITOR
				ownSwatch |= colorData.showDisplayColor;
#endif
				Color32 color32 = ownSwatch ? (Color32)colorData.displayColor : (Color32)colorData.color;
				return color32.r | (color32.g << 8) | (color32.b << 16) | (color32.a << 24);
			}

			/// <summary>
			/// Whether two colors pack to the same swatch and swatch setting. OverlayColorData equality leaves
			/// these out, so two local colors that differ only there were packed as one entry, and the second
			/// overlay came back with the first one's swatch.
			/// </summary>
			internal static bool SamePackedSwatch(OverlayColorData a, OverlayColorData b)
			{
#if UNITY_EDITOR
				if (a.showDisplayColor != b.showDisplayColor)
				{
					return false;
				}
#endif
				return PackedSwatch(a) == PackedSwatch(b);
			}

			public PackedOverlayColorDataV3(OverlayColorData colorData)
			{
				name = colorData.name;
				if (UMAPackRecipe.ArrayHasData(colorData.channelMask))
				{
					int channelCount = colorData.channelMask.Length;
					colors = new short[channelCount * 8];
					int colorIndex = 0;
					for (int channel = 0; channel < channelCount; channel++)
					{
						Color maskColor = colorData.channelMask[channel];
						colors[colorIndex++] = (short)Mathf.FloorToInt(maskColor.r * 255f);
						colors[colorIndex++] = (short)Mathf.FloorToInt(maskColor.g * 255f);
						colors[colorIndex++] = (short)Mathf.FloorToInt(maskColor.b * 255f);
						colors[colorIndex++] = (short)Mathf.FloorToInt(maskColor.a * 255f);
						Color additiveMaskColor = colorData.channelAdditiveMask[channel];
						colors[colorIndex++] = (short)Mathf.FloorToInt(additiveMaskColor.r * 255f);
						colors[colorIndex++] = (short)Mathf.FloorToInt(additiveMaskColor.g * 255f);
						colors[colorIndex++] = (short)Mathf.FloorToInt(additiveMaskColor.b * 255f);
						colors[colorIndex++] = (short)Mathf.FloorToInt(additiveMaskColor.a * 255f);
					}
				}
#if UNITY_EDITOR
				showDisplayColor = colorData.showDisplayColor;
#endif
				displayColor = PackedSwatch(colorData);
				if (colorData.HasPropertyBlock)
				{
					alwaysUpdate = colorData.PropertyBlock.alwaysUpdate;
					alwaysUpdateParms = colorData.PropertyBlock.alwaysUpdateParms;
				}
#if UNITY_EDITOR
				isBaseColor = colorData.isBaseColor;
#endif
				if (colorData.HasProperties)
				{
					ShaderParms = new string[colorData.PropertyBlock.shaderProperties.Count];
					for (int i = 0; i < colorData.PropertyBlock.shaderProperties.Count; i++)
					{
						UMAProperty up = colorData.PropertyBlock.shaderProperties[i];
						if (up != null)
						{
							ShaderParms[i] = up.ToString();
						}
					}
				}
			}

			public void SetOverlayColorData(OverlayColorData overlayColorData)
			{
				overlayColorData.name = name;
				// Restored for every color. These (and the shader settings below) used to be restored only
				// for a color with channels, so a shader-parameter-only color (Add Shared Color Parms makes
				// one with no channels) lost its parameters on reload.
				overlayColorData.displayColor = new Color32((byte)(displayColor & 0xFF), (byte)((displayColor >> 8) & 0xFF), (byte)((displayColor >> 16) & 0xFF), (byte)((displayColor >> 24) & 0xFF));
#if UNITY_EDITOR
				overlayColorData.isBaseColor = isBaseColor;
				overlayColorData.showDisplayColor = showDisplayColor;
#endif
				if (UMAPackRecipe.ArrayHasData(colors))
				{
					int channelCount = colors.Length / 8;
					overlayColorData.channelMask = new Color[channelCount];
					overlayColorData.channelAdditiveMask = new Color[channelCount];
					int colorIndex = 0;
					for (int channel = 0; channel < channelCount; channel++)
					{
						overlayColorData.channelMask[channel].r = colors[colorIndex++] / 255f;
						overlayColorData.channelMask[channel].g = colors[colorIndex++] / 255f;
						overlayColorData.channelMask[channel].b = colors[colorIndex++] / 255f;
						overlayColorData.channelMask[channel].a = colors[colorIndex++] / 255f;
						overlayColorData.channelAdditiveMask[channel].r = colors[colorIndex++] / 255f;
						overlayColorData.channelAdditiveMask[channel].g = colors[colorIndex++] / 255f;
						overlayColorData.channelAdditiveMask[channel].b = colors[colorIndex++] / 255f;
						overlayColorData.channelAdditiveMask[channel].a = colors[colorIndex++] / 255f;
					}
				}
				else
				{
					// A color saved with no channels comes back with none, as it was made.
					overlayColorData.channelMask = new Color[0];
					overlayColorData.channelAdditiveMask = new Color[0];
				}

				// The packer writes the update flags whenever the color had a property block, with or
				// without parameters, so a block is restored when either is present.
				overlayColorData.PropertyBlock = null;
				bool hasParms = ShaderParms != null && ShaderParms.Length > 0;
				if (hasParms || alwaysUpdate || alwaysUpdateParms)
				{
					overlayColorData.PropertyBlock = new UMAMaterialPropertyBlock();
					overlayColorData.PropertyBlock.alwaysUpdate = alwaysUpdate;
					overlayColorData.PropertyBlock.alwaysUpdateParms = alwaysUpdateParms;
					if (hasParms)
					{
						for (int i = 0; i < ShaderParms.Length; i++)
						{
                            overlayColorData.PropertyBlock.shaderProperties.Add(UnpackProperty(i));
						}
					}
				}
			}
		}

		[System.Serializable]
		public class UMAPackedDna
		{
			public string dnaType;
			//DynamicUmaDna:: needs type hash
			public int dnaTypeHash;
			public string packedDna;
            [NonSerialized] private string parsedText;
            [NonSerialized] private DNAInstance[] parsedValues;

            internal UMADnaBase Unpack(RaceData race)
            {
                if (dnaType != nameof(UMADnaInstance))
                    return UMADna.LoadInstance(UMADna.GetType(dnaType), packedDna, race);
                // Cache only value-only serialized DNA. Never hold race/group assets or
                // initialized dictionaries in a shared recipe, and never share live values.
                if (!ReferenceEquals(parsedText, packedDna) || parsedValues == null)
                {
                    var loaded = UMADnaInstance.LoadInstance(packedDna);
                    var values = loaded.DNAInstances.dnaInstances;
                    bool valuesOnly = values != null;
                    if (values != null)
                        foreach (var value in values)
                            if (value != null && !ReferenceEquals(value.parentGroup, null)) { valuesOnly = false; break; }
                    parsedValues = valuesOnly ? values.ToArray() : null;
                    parsedText = packedDna;
                    if (!valuesOnly)
                    {
                        if (race != null) loaded.DNAInstances.Initialize(race.DNACollection);
                        return loaded;
                    }
                }
                var collection = new DNAInstanceCollection();
                collection.dnaInstances.Capacity = parsedValues.Length;
                foreach (var value in parsedValues) collection.dnaInstances.Add(value?.Clone());
                if (race != null) collection.Initialize(race.DNACollection);
                return new UMADnaInstance(collection);
            }
		}

		[System.Serializable]
        public class UMAPackRecipe
        {
            internal UMAPackRecipe CopyHeaderForUnpack() => (UMAPackRecipe)MemberwiseClone();
			public int version = 1;
			public packedSlotData[] packedSlotDataList;
			public PackedSlotDataV2[] slotsV2;
			public PackedSlotDataV3[] slotsV3;
			public PackedOverlayColorDataV2[] colors;
			public PackedOverlayColorDataV3[] fColors;
			public int sharedColorCount;
			public string race;
			[System.NonSerialized]
			public Dictionary<Type, UMADna> umaDna = new Dictionary<Type, UMADna>();
			public List<UMAPackedDna> packedDna = new List<UMAPackedDna>();
			public int uvOverride = 0;
			public bool isWardrobe = false;

			public static bool ArrayHasData(Array array)
			{
				return array != null && array.Length > 0;
			}

			public static bool SlotIsValid(SlotData slotData)
			{
				if (slotData == null) return false;
				if (slotData.isPlaceholderSlot) return !string.IsNullOrEmpty(slotData.placeholderSlotName);
				return slotData.asset != null && !string.IsNullOrEmpty(slotData.asset.slotName);
			}

			public static bool SlotIsValid(packedSlotData packedSlotData)
			{
				return packedSlotData != null && !string.IsNullOrEmpty(packedSlotData.slotID);
			}

			public static bool SlotIsValid(PackedSlotDataV2 packedSlot)
			{
				return packedSlot != null && !string.IsNullOrEmpty(packedSlot.id);
			}

			public static bool SlotIsValid(PackedSlotDataV3 packedSlot)
			{
				return packedSlot != null && !string.IsNullOrEmpty(packedSlot.id);
			}

			public static bool MaterialIsValid(UMAMaterial material)
			{
				return material != null && !string.IsNullOrEmpty(material.name);
			}

			public static bool RaceIsValid(RaceData raceData)
			{
				return raceData != null && !string.IsNullOrEmpty(raceData.raceName);
			}
		}

		public static List<UMAPackedDna> GetPackedDNA(UMAData.UMARecipe umaRecipe)
		{
			List<UMAPackedDna> PackedDNAlist = new List<UMAPackedDna>();

			UMADnaBase[] array = umaRecipe.GetAllDna();
			for (int i = 0; i < array.Length; i++)
			{
				UMADnaBase dna = array[i];
				UMAPackedDna packedDna = new UMAPackedDna();
				//DynamicUMADna:: needs the typeHash as this is randomly generated by the DynamicDnaConverter
				packedDna.dnaTypeHash = dna.DNATypeHash;
				packedDna.dnaType = dna.GetType().Name;
				packedDna.packedDna = UMA.UMADna.SaveInstance(dna);
				PackedDNAlist.Add(packedDna);
			}
			// DNA the load could not read goes back unchanged (unless DNA of that type was added since).
			if (umaRecipe.unreadDna != null)
			{
				for (int i = 0; i < umaRecipe.unreadDna.Count; i++)
				{
					UMAPackedDna unread = umaRecipe.unreadDna[i];
					if (unread != null && !PackedDNAlist.Exists(p => p.dnaType == unread.dnaType && p.dnaTypeHash == unread.dnaTypeHash))
					{
						PackedDNAlist.Add(unread);
					}
				}
			}
			return PackedDNAlist;
		}


		public static UMAPackRecipe PackRecipeV3(UMA.UMAData.UMARecipe umaRecipe)
		{
			UMAPackRecipe umaPackRecipe = new UMAPackRecipe();
			umaPackRecipe.version = 3;

			// A new recipe that has never had a slot has no slot list yet: pack it as empty.
			int slotCount = umaRecipe.slotDataList != null ? umaRecipe.slotDataList.Length : 0;
			umaPackRecipe.slotsV3 = new PackedSlotDataV3[slotCount];
			if (UMAPackRecipe.RaceIsValid(umaRecipe.raceData))
			{
				umaPackRecipe.race = umaRecipe.raceData.raceName;
			}

			umaPackRecipe.packedDna = GetPackedDNA(umaRecipe);

			umaPackRecipe.sharedColorCount = 0;
			if (UMAPackRecipe.ArrayHasData(umaRecipe.sharedColors))
			{
				umaPackRecipe.sharedColorCount = umaRecipe.sharedColors.Length;
			}

			List<OverlayColorData> colorEntries = new List<OverlayColorData>(umaPackRecipe.sharedColorCount);
			List<PackedOverlayColorDataV3> packedColorEntries = new List<PackedOverlayColorDataV3>(umaPackRecipe.sharedColorCount);
			for (int i = 0; i < umaPackRecipe.sharedColorCount; i++)
			{
				colorEntries.Add(umaRecipe.sharedColors[i]);
				packedColorEntries.Add(new PackedOverlayColorDataV3(umaRecipe.sharedColors[i]));
			}

			for (int i = 0; i < slotCount; i++)
			{
				if (UMAPackRecipe.SlotIsValid(umaRecipe.slotDataList[i]) && !umaRecipe.slotDataList[i].dontSerialize)
				{
				    var sAsset = umaRecipe.slotDataList[i].asset;
					PackedSlotDataV3 tempPackedSlotData = new PackedSlotDataV3();
					umaPackRecipe.slotsV3[i] = tempPackedSlotData;

					tempPackedSlotData.isPlaceholderSlot = umaRecipe.slotDataList[i].isPlaceholderSlot;
					if (umaRecipe.slotDataList[i].isPlaceholderSlot)
					{
						tempPackedSlotData.id = umaRecipe.slotDataList[i].placeholderSlotName;
					}
					else
					{
						tempPackedSlotData.id = umaRecipe.slotDataList[i].asset.slotName;
					}
					// Rounded: the scale is stored as a percentage and read back as percent * 0.01, so 53% is
					// 0.52999997 in memory; truncating saved it as 52%.
					tempPackedSlotData.scale = Mathf.RoundToInt(umaRecipe.slotDataList[i].overlayScale * 100);
					tempPackedSlotData.Tags = umaRecipe.slotDataList[i].tags.Clone() as string[];
					tempPackedSlotData.Races = umaRecipe.slotDataList[i].Races;
					tempPackedSlotData.blendShapeTarget = umaRecipe.slotDataList[i].blendShapeTargetSlot;
					tempPackedSlotData.overSmoosh = umaRecipe.slotDataList[i].overSmoosh;
					tempPackedSlotData.smooshDistance = umaRecipe.slotDataList[i].smooshDistance;
					tempPackedSlotData.smooshInvertDist = umaRecipe.slotDataList[i].smooshInvertDist;
					tempPackedSlotData.smooshInvertX = umaRecipe.slotDataList[i].smooshInvertX;
					tempPackedSlotData.smooshInvertY = umaRecipe.slotDataList[i].smooshInvertY;
					tempPackedSlotData.smooshInvertZ = umaRecipe.slotDataList[i].smooshInvertZ;
					tempPackedSlotData.smooshableTag = umaRecipe.slotDataList[i].smooshableTag;
					tempPackedSlotData.smooshTargetTag = umaRecipe.slotDataList[i].smooshTargetTag;
					tempPackedSlotData.swapTag = umaRecipe.slotDataList[i].swapTag;
					tempPackedSlotData.isSwapSlot = umaRecipe.slotDataList[i].isSwapSlot;
					tempPackedSlotData.uvOverride = umaRecipe.slotDataList[i].UVSet;
					tempPackedSlotData.isDisabled = umaRecipe.slotDataList[i].isDisabled;
					tempPackedSlotData.expandAlongNormal = umaRecipe.slotDataList[i].expandAlongNormal;

					//Debug.Log("Packing slot " + sAsset.slotName + ". isDisabled: " + umaRecipe.slotDataList[i].isDisabled );


					bool copiedOverlays = false;
					for (int i2 = 0; i2 < i; i2++)
					{
						if (UMAPackRecipe.SlotIsValid(umaRecipe.slotDataList[i2]) && UMAPackRecipe.SlotIsValid(umaPackRecipe.slotsV3[i2]))
						{
							if (umaRecipe.slotDataList[i].GetOverlayList() == umaRecipe.slotDataList[i2].GetOverlayList())
							{
								tempPackedSlotData.copyIdx = i2;
								copiedOverlays = true;
								break;
							}
						}
					}
					if (copiedOverlays)
					{
						continue;
					}

					tempPackedSlotData.overlays = new PackedOverlayDataV3[umaRecipe.slotDataList[i].OverlayCount];

					for (int overlayIdx = 0; overlayIdx < tempPackedSlotData.overlays.Length; overlayIdx++)
					{
						PackedOverlayDataV3 tempPackedOverlay = new PackedOverlayDataV3();

						OverlayData overlayData = umaRecipe.slotDataList[i].GetOverlay(overlayIdx);
						tempPackedOverlay.id = overlayData.overlayName;
						/*
												tempPackedOverlay.rect = new int[4];
												tempPackedOverlay.rect[0] = Mathf.FloorToInt(overlayData.rect.x);
												tempPackedOverlay.rect[1] = Mathf.FloorToInt(overlayData.rect.y);
												tempPackedOverlay.rect[2] = Mathf.FloorToInt(overlayData.rect.width);
												tempPackedOverlay.rect[3] = Mathf.FloorToInt(overlayData.rect.height);
						*/
						tempPackedOverlay.rect = new float[4];
						tempPackedOverlay.rect[0] = overlayData.rect.x;
						tempPackedOverlay.rect[1] = overlayData.rect.y;
						tempPackedOverlay.rect[2] = overlayData.rect.width;
						tempPackedOverlay.rect[3] = overlayData.rect.height;
						tempPackedOverlay.isTransformed = overlayData.instanceTransformed;
						tempPackedOverlay.tiling = new bool[overlayData.ChannelCount];
						for (int t = 0; t < overlayData.ChannelCount; t++)
						{
							tempPackedOverlay.tiling[t] = overlayData.IsTextureTiled(t);
						}

						tempPackedOverlay.scale = overlayData.Scale;
						tempPackedOverlay.rotation = overlayData.Rotation;
						tempPackedOverlay.translate = new Vector2(overlayData.Translate.x, overlayData.Translate.y);
						tempPackedOverlay.transparentMultiplier = overlayData.TransparentMultiplier;
						tempPackedOverlay.hasTransparentMultiplier = true;
						tempPackedOverlay.blendModes = new int[overlayData.GetOverlayBlendsLength()];
						tempPackedOverlay.Tags = overlayData.tags.Clone() as string[];
						tempPackedOverlay.uvOverride = overlayData.UVSet;

						for (int b = 0; b < overlayData.GetOverlayBlendsLength(); b++)
						{
							tempPackedOverlay.blendModes[b] = (int)overlayData.GetOverlayBlend(b);
						}

#if (UNITY_STANDALONE || UNITY_IOS || UNITY_ANDROID || UNITY_PS4 || UNITY_XBOXONE) && !UNITY_2017_3_OR_NEWER //supported platforms for procedural materials
						if (overlayData.isProcedural && (overlayData.proceduralData != null))
						{
							tempPackedOverlay.data = new PackedOverlaySubstanceData[overlayData.proceduralData.Length];
							for (int dataIdx = 0; dataIdx < overlayData.proceduralData.Length; dataIdx++)
							{
								tempPackedOverlay.data[dataIdx] = new PackedOverlaySubstanceData(overlayData.proceduralData[dataIdx]);
							}
						}
#endif

						OverlayColorData colorData = overlayData.colorData;
						// The color the overlay is linked to, first: matching by name and value linked it to the
						// first entry that looked the same (another shared color with the same name and values).
						int colorIndex = colorEntries.FindIndex(entry => ReferenceEquals(entry, colorData));
						// Otherwise a named copy of a shared color links to that shared color by name and value (as
						// before), and a local color matches only another local color, never a shared one.
						bool namedShared = colorData.IsASharedColor;
						int firstEntry = namedShared ? 0 : umaPackRecipe.sharedColorCount;
						int lastEntry = colorEntries.Count;
						for (int i1 = firstEntry; colorIndex < 0 && i1 < lastEntry && i1 < colorEntries.Count; i1++)
						{
							OverlayColorData cData = colorEntries[i1];
							// Shader properties count too: OverlayColorData equality leaves them out, and two
							// local colors that differ only in shader tint must not be packed as one entry.
							if (cData.name != null && cData.name.Equals(colorData.name) && cData.Equals(colorData) &&
								OverlayColorData.SameShaderProperties(cData, colorData) &&
								PackedOverlayColorDataV3.SamePackedSwatch(cData, colorData))
							{
								colorIndex = i1;
							}
						}

						if (colorIndex < 0)
						{
							PackedOverlayColorDataV3 newColorEntry = new PackedOverlayColorDataV3(colorData);
							packedColorEntries.Add(newColorEntry);
							colorIndex = colorEntries.Count;
							colorEntries.Add(colorData);

						}

						tempPackedOverlay.colorIdx = colorIndex;

						tempPackedSlotData.overlays[overlayIdx] = tempPackedOverlay;
					}
				}
			}

			umaPackRecipe.fColors = packedColorEntries.ToArray();
			return umaPackRecipe;
		}

		private static void ApplyPackedTransparentMultiplier(
			OverlayData overlayData,
			PackedOverlayDataV3 packedOverlay)
		{
			if (overlayData == null || packedOverlay == null)
			{
				return;
			}

			overlayData.TransparentMultiplier =
				packedOverlay.hasTransparentMultiplier
					? packedOverlay.transparentMultiplier
					: Color.clear;
		}

		public static bool UnpackRecipeVersion1(UMA.UMAData.UMARecipe umaRecipe, UMAPackRecipe umaPackRecipe)
		{
			var context = UMAAssetIndexer.Instance;
			if (!UMAPackRecipe.ArrayHasData(umaPackRecipe.packedSlotDataList))
			{
				return false;
			}

			umaRecipe.slotDataList = new SlotData[umaPackRecipe.packedSlotDataList.Length];

			umaRecipe.SetRace(context.GetRace(umaPackRecipe.race));
			umaRecipe.ClearDna();
			UnpackDnaInto(umaRecipe, umaPackRecipe.packedDna, context.GetRace(umaPackRecipe.race));

			Dictionary<int, SlotData> v1StandIns = null;
			for (int i = 0; i < umaPackRecipe.packedSlotDataList.Length; i++)
			{
				if (UMAPackRecipe.SlotIsValid(umaPackRecipe.packedSlotDataList[i]))
				{
					var tempSlotData = context.InstantiateSlot(umaPackRecipe.packedSlotDataList[i].slotID);
					if (tempSlotData == null)
					{
						NoteMissingAsset(umaRecipe, $"Slot '{umaPackRecipe.packedSlotDataList[i].slotID}'");
						continue;
					}
					tempSlotData.overlayScale = umaPackRecipe.packedSlotDataList[i].overlayScale * 0.01f;
					umaRecipe.slotDataList[i] = tempSlotData;

					// As in later versions: when the slot whose overlays this one shares is missing, the
					// overlays stored with that slot are loaded here, and later slots sharing them share this list.
					int overlaySlot = i;
					int v1CopyIdx = umaPackRecipe.packedSlotDataList[i].copyOverlayIndex;
					SlotData v1CopySource = null;
					if (v1CopyIdx != -1)
					{
						v1CopySource = SharedOverlaySource(umaRecipe, v1CopyIdx, v1StandIns);
						if (v1CopySource == null && v1CopyIdx >= 0 && v1CopyIdx < umaPackRecipe.packedSlotDataList.Length &&
							umaPackRecipe.packedSlotDataList[v1CopyIdx] != null && umaPackRecipe.packedSlotDataList[v1CopyIdx].OverlayDataList != null)
						{
							overlaySlot = v1CopyIdx;
							if (v1StandIns == null) v1StandIns = new Dictionary<int, SlotData>();
							v1StandIns[v1CopyIdx] = tempSlotData;
						}
					}
					if (v1CopyIdx == -1 || overlaySlot != i)
					{

						for (int overlay = 0; overlay < umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList.Length; overlay++)
						{
							Color tempColor;
							Rect tempRect;
							OverlayData v1Overlay = TryInstantiateOverlay(context, umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].overlayID);
							if (v1Overlay == null)
							{
								NoteMissingAsset(umaRecipe, $"Overlay '{umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].overlayID}' (on slot '{umaPackRecipe.packedSlotDataList[i].slotID}')");
								continue;
							}

							if (UMAPackRecipe.ArrayHasData(umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].colorList))
							{
								tempColor = new Color(umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].colorList[0] / 255.0f, umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].colorList[1] / 255.0f, umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].colorList[2] / 255.0f, umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].colorList[3] / 255.0f);
							}
							else
							{
								tempColor = new Color(1.0f, 1.0f, 1.0f, 1.0f);
							}

							if (UMAPackRecipe.ArrayHasData(umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].rectList))
							{
								Rect originalRect = v1Overlay.rect;
								tempRect = new Rect(umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].rectList[0], umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].rectList[1], umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].rectList[2], umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].rectList[3]);

								Vector2 aspectRatio = new Vector2(tempRect.width / originalRect.width, tempRect.height / originalRect.height);

								tempRect = new Rect(tempRect.x / aspectRatio.x, tempRect.y / aspectRatio.y, tempRect.width / aspectRatio.x, tempRect.height / aspectRatio.y);

							}
							else
							{
								tempRect = new Rect(0, 0, 0, 0);
							}

							tempSlotData.AddOverlay(v1Overlay);
							tempSlotData.GetOverlay(tempSlotData.OverlayCount - 1).colorData.color = tempColor;
							tempSlotData.GetOverlay(tempSlotData.OverlayCount - 1).rect = tempRect;

							if (UMAPackRecipe.ArrayHasData(umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].channelMaskList))
							{
								for (int channelAdjust = 0; channelAdjust < umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].channelMaskList.Length; channelAdjust++)
								{
									packedOverlayData tempData = umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay];
									tempSlotData.GetOverlay(tempSlotData.OverlayCount - 1).SetColor(channelAdjust, new Color32((byte)tempData.channelMaskList[channelAdjust][0],
										(byte)tempData.channelMaskList[channelAdjust][1],
										(byte)tempData.channelMaskList[channelAdjust][2],
										(byte)tempData.channelMaskList[channelAdjust][3]));
								}
							}

							if (UMAPackRecipe.ArrayHasData(umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].channelAdditiveMaskList))
							{
								for (int channelAdjust = 0; channelAdjust < umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay].channelAdditiveMaskList.Length; channelAdjust++)
								{
									packedOverlayData tempData = umaPackRecipe.packedSlotDataList[overlaySlot].OverlayDataList[overlay];
									tempSlotData.GetOverlay(tempSlotData.OverlayCount - 1).SetAdditive(channelAdjust, new Color32((byte)tempData.channelAdditiveMaskList[channelAdjust][0],
										(byte)tempData.channelAdditiveMaskList[channelAdjust][1],
										(byte)tempData.channelAdditiveMaskList[channelAdjust][2],
										(byte)tempData.channelAdditiveMaskList[channelAdjust][3]));
								}
							}

						}
					}
					else if (v1CopySource != null)
					{
						tempSlotData.SetOverlayList(v1CopySource.GetOverlayList());
					}
				}
			}
			return true;
		}

		/// <summary>
		/// Adds the recipe's packed DNA to the recipe. An entry whose type cannot be read is kept in
		/// unreadDna, so a save writes it back instead of dropping it.
		/// </summary>
		static void UnpackDnaInto(UMA.UMAData.UMARecipe umaRecipe, List<UMAPackedDna> DNA, RaceData race)
		{
			if (DNA == null)
			{
				return;
			}
			for (int i = 0; i < DNA.Count; i++)
			{
				UMAPackedDna packedDna = DNA[i];
				if (packedDna == null || packedDna.dnaType == "uma3")
				{
					continue;
				}
				UMADnaBase dna = null;
				try
				{
					dna = packedDna.Unpack(race);
				}
				catch (Exception e)
				{
					if (Debug.isDebugBuild)
					{
						Debug.LogWarning("UMA: could not read DNA '" + packedDna.dnaType + "' in a recipe; it is kept as it was. " + e.Message);
					}
				}
				if (dna != null)
				{
					umaRecipe.AddDna(dna);
				}
				else
				{
					if (umaRecipe.unreadDna == null)
					{
						umaRecipe.unreadDna = new List<UMAPackedDna>();
					}
					umaRecipe.unreadDna.Add(packedDna);
				}
			}
		}

		public static List<UMADnaBase> UnPackDNA(List<UMAPackedRecipeBase.UMAPackedDna> DNA)
		{
            using var profile = UMACharacterBuildProfiler.UnpackDNA.Auto();

			List<UMADnaBase> UnpackedDNA = new List<UMADnaBase>();

			for (int i = 0; i < DNA.Count; i++)
			{
				UMAPackedDna packedDna = DNA[i];
				if (packedDna.dnaType == "uma3")
				{
					continue;
				}
                UnpackedDNA.Add(packedDna.Unpack(null));
			}
			return UnpackedDNA;
		}

        public static List<UMADnaBase> UnPackDNA(List<UMAPackedRecipeBase.UMAPackedDna> DNA, RaceData race)
        {
            using var profile = UMACharacterBuildProfiler.UnpackDNA.Auto();

            List<UMADnaBase> UnpackedDNA = new List<UMADnaBase>();

            for (int i = 0; i < DNA.Count; i++)
            {
                UMAPackedDna packedDna = DNA[i];
                if (packedDna.dnaType == "uma3")
                {
                    continue;
                }
                UnpackedDNA.Add(packedDna.Unpack(race));
            }
            return UnpackedDNA;
        }

        public static UMAData.UMARecipe UnpackRecipeVersion2(UMAPackRecipe umaPackRecipe)
		{
			UMAData.UMARecipe umaRecipe = new UMAData.UMARecipe();
			UnpackRecipeVersion2(umaRecipe, umaPackRecipe);
			return umaRecipe;
		}

		public static void UnpackRecipeVersion2(UMA.UMAData.UMARecipe umaRecipe, UMAPackRecipe umaPackRecipe)
		{
			var context = UMAAssetIndexer.Instance;
			umaRecipe.slotDataList = new SlotData[umaPackRecipe.slotsV2.Length];
			if (!(umaPackRecipe.isWardrobe))
			{
				if (!String.IsNullOrWhiteSpace(umaPackRecipe.race))
				{
					umaRecipe.SetRace(context.GetRace(umaPackRecipe.race));
				}
			}
			umaRecipe.ClearDna();
			UnpackDnaInto(umaRecipe, umaPackRecipe.packedDna, null);

			OverlayColorData[] colorData;
			if (UMAPackRecipe.ArrayHasData(umaPackRecipe.fColors))
			{
				colorData = new OverlayColorData[umaPackRecipe.fColors.Length];
				for (int i = 0; i < colorData.Length; i++)
				{
					colorData[i] = new OverlayColorData();
					umaPackRecipe.fColors[i].SetOverlayColorData(colorData[i]);
				}
			}
			else if (UMAPackRecipe.ArrayHasData(umaPackRecipe.colors))
			{
				colorData = new OverlayColorData[umaPackRecipe.colors.Length];
				for (int i = 0; i < colorData.Length; i++)
				{
					colorData[i] = new OverlayColorData();
					umaPackRecipe.colors[i].SetOverlayColorData(colorData[i]);
				}
			}
			else
			{
				colorData = new OverlayColorData[0];
			}

			umaRecipe.sharedColors = new OverlayColorData[umaPackRecipe.sharedColorCount];
			for (int i = 0; i < umaRecipe.sharedColors.Length; i++)
			{
				umaRecipe.sharedColors[i] = colorData[i];
			}

			// As in version 3: a missing slot's shared overlays are loaded by the first slot sharing them.
			Dictionary<int, SlotData> sharedOverlayStandIns = null;
			for (int i = 0; i < umaPackRecipe.slotsV2.Length; i++)
			{
				PackedSlotDataV2 packedSlot = umaPackRecipe.slotsV2[i];
				if (UMAPackRecipe.SlotIsValid(packedSlot))
				{
					var tempSlotData = context.InstantiateSlot(packedSlot.id);
					if (tempSlotData == null)
					{
						NoteMissingAsset(umaRecipe, $"Slot '{packedSlot.id}'");
						continue;
					}
					tempSlotData.overlayScale = packedSlot.scale * 0.01f;
					umaRecipe.slotDataList[i] = tempSlotData;

					PackedOverlayDataV2[] v2Overlays = packedSlot.overlays;
					if (packedSlot.copyIdx != -1)
					{
						SlotData copySource = SharedOverlaySource(umaRecipe, packedSlot.copyIdx, sharedOverlayStandIns);
						if (copySource != null)
						{
							tempSlotData.SetOverlayList(copySource.GetOverlayList());
							v2Overlays = null;
						}
						else if (packedSlot.copyIdx >= 0 && packedSlot.copyIdx < umaPackRecipe.slotsV2.Length && umaPackRecipe.slotsV2[packedSlot.copyIdx] != null)
						{
							// The slot it copies from is missing: load the overlays stored with that slot.
							v2Overlays = umaPackRecipe.slotsV2[packedSlot.copyIdx].overlays;
							if (sharedOverlayStandIns == null) sharedOverlayStandIns = new Dictionary<int, SlotData>();
							sharedOverlayStandIns[packedSlot.copyIdx] = tempSlotData;
						}
						else
						{
							v2Overlays = null;
						}
					}
					if (v2Overlays != null)
					{
						for (int i2 = 0; i2 < v2Overlays.Length; i2++)
						{
							PackedOverlayDataV2 packedOverlay = v2Overlays[i2];
							OverlayData overlayData = TryInstantiateOverlay(context, packedOverlay.id);
							if (overlayData == null)
							{
								NoteMissingAsset(umaRecipe, $"Overlay '{packedOverlay.id}' (on slot '{packedSlot.id}')");
								continue;
							}
							overlayData.rect = new Rect(packedOverlay.rect[0],
								packedOverlay.rect[1],
								packedOverlay.rect[2],
								packedOverlay.rect[3]);
							if (packedOverlay.colorIdx < umaPackRecipe.sharedColorCount)
							{
								overlayData.colorData = umaRecipe.sharedColors[packedOverlay.colorIdx];
							}
							else
							{
								overlayData.colorData = colorData[packedOverlay.colorIdx].Clone();
								overlayData.colorData.name = OverlayColorData.UNSHARED;
							}
							// Not for a shared color with no channels (shader parameters only), as in version 3:
							// expanding it changed the shared color itself.
							if (UMAPackRecipe.MaterialIsValid(overlayData.asset.material) &&
								!(packedOverlay.colorIdx < umaPackRecipe.sharedColorCount && overlayData.colorData != null && overlayData.colorData.channelCount == 0))
							{
								overlayData.EnsureChannels(overlayData.asset.material.channels.Length);
							}

							tempSlotData.AddOverlay(overlayData);
						}
					}
				}
			}
		}

		public static UMAData.UMARecipe UnpackRecipeWithRaceDefaults(UMAData.UMARecipe umaRecipe, UMAPackRecipe umaPackRecipe, RaceData race)
		{
			UnpackRecipe(umaRecipe, umaPackRecipe, true, race);

			if (race.PrebakedBlendshapes != null && race.PrebakedBlendshapes.Count > 0)
			{
                using var profile = UMACharacterBuildProfiler.BakeRaceSlots.Auto();
				SlotDataAsset.BakeSlotParams options = new SlotDataAsset.BakeSlotParams();
				options.burnOptions = race.PrebakedBlendshapes;
				options.ShapesToInclude = race.UnbakedShapesToInclude;
				options.addToIndexer = true;
				options.smoothingAngleDegrees = -1.0f; // use imported smoothing
				options.forceRebuildRaceSlots = race.forceRebuildRaceSlots;
				if (race.UnbakedShapesToInclude != null && race.UnbakedShapesToInclude.Count > 0)
				{
					options.copyUnbakedBlendshapes = true;
				}

				for (int i = 0; i < umaRecipe.slotDataList.Length; i++)
				{
					if (umaRecipe.slotDataList[i] != null)
					{
						SlotData slot = umaRecipe.slotDataList[i];
						SlotDataAsset original = slot.asset;
						options.newSlotName = original.slotName + "_baked_" + race.raceName;
						slot.asset = original.BakeNewSlotData(options);
                        if (Application.isPlaying && options.forceRebuildRaceSlots && slot.asset != original)
                            UMARuntimeBakedSlotCleanup.Register(slot);
					}
				}

			}
			return umaRecipe;
		}

		/// <summary>
		/// Records a slot or overlay the load left out, so editors can refuse to save the partial recipe.
		/// </summary>
		static void NoteMissingAsset(UMA.UMAData.UMARecipe umaRecipe, string description)
		{
			if (umaRecipe.missingAssets == null)
			{
				umaRecipe.missingAssets = new List<string>();
			}
			umaRecipe.missingAssets.Add(description);
		}

		/// <summary>
		/// The library throws for an overlay it does not have (it returns null for a missing slot). The
		/// loader treats both the same way: it records the missing asset and keeps loading the rest of
		/// the recipe. Stopping at the first missing overlay dropped every slot and overlay after it,
		/// and an editor that saved that copy removed them from the asset.
		/// </summary>
		/// <summary>
		/// The loaded slot whose overlay list a copyIdx slot shares: the slot at copyIdx, or the slot that
		/// stood in for it when it did not load. Null when neither exists yet.
		/// </summary>
		static SlotData SharedOverlaySource(UMA.UMAData.UMARecipe umaRecipe, int copyIdx, Dictionary<int, SlotData> standIns)
		{
			if (copyIdx < 0 || umaRecipe.slotDataList == null || copyIdx >= umaRecipe.slotDataList.Length)
			{
				return null;
			}
			SlotData source = umaRecipe.slotDataList[copyIdx];
			if (source == null && standIns != null)
			{
				standIns.TryGetValue(copyIdx, out source);
			}
			return source;
		}

		/// <summary>
		/// The slot at copyIdx did not load: this slot loads the overlays stored with it, and later slots
		/// sharing them share this slot's list.
		/// </summary>
		static PackedOverlayDataV3[] StandInForSharedOverlays(PackedSlotDataV3[] packedSlots, int copyIdx, SlotData standIn, ref Dictionary<int, SlotData> standIns)
		{
			if (copyIdx < 0 || copyIdx >= packedSlots.Length || packedSlots[copyIdx] == null)
			{
				return null;
			}
			if (standIns == null)
			{
				standIns = new Dictionary<int, SlotData>();
			}
			standIns[copyIdx] = standIn;
			return packedSlots[copyIdx].overlays;
		}

		static OverlayData TryInstantiateOverlay(UMAAssetIndexer context, string overlayId)
		{
			try
			{
				return context.InstantiateOverlay(overlayId);
			}
			catch (UMAResourceNotFoundException)
			{
				return null;
			}
		}

		/// <summary>
		/// Restores everything the packer writes for one overlay: transparent multiplier, rect, transform,
		/// UV set, color, blend modes, tags, channels and tiling. Ordinary and placeholder slots both use it,
		/// so a reload followed by a save keeps every value.
		/// </summary>
		public static void ApplyPackedOverlay(OverlayData overlayData, PackedOverlayDataV3 po, int sharedCount,
			OverlayColorData[] sharedColorsRef, OverlayColorData[] allColorsRef)
		{
			ApplyPackedTransparentMultiplier(overlayData, po);

			// Rect & transform
			if (po.rect != null && po.rect.Length == 4)
			{
				overlayData.rect = new Rect(po.rect[0], po.rect[1], po.rect[2], po.rect[3]);
			}
			overlayData.instanceTransformed = po.isTransformed;
			overlayData.Scale = po.scale;
			overlayData.Rotation = po.rotation;
			overlayData.Translate = po.translate;
			// The overlay's own UV set. (It used to take the slot's, which is a different setting.)
			overlayData.UVSet = po.uvOverride;

			// Color
			int cIdx = po.colorIdx;
			if (cIdx >= 0 && cIdx < sharedCount)
			{
				overlayData.colorData = sharedColorsRef[cIdx];
			}
			else if (cIdx >= 0 && cIdx < allColorsRef.Length)
			{
				// Unshared duplicate
				var dup = allColorsRef[cIdx].Clone();
				dup.name = OverlayColorData.UNSHARED;
				overlayData.colorData = dup;
			}

			// Blend modes
			if (po.blendModes != null && po.blendModes.Length > 0)
			{
				overlayData.SetOverlayBlendsLength(po.blendModes.Length);
				for (int b = 0; b < po.blendModes.Length; b++)
					overlayData.SetOverlayBlend(b, (OverlayDataAsset.OverlayBlend)po.blendModes[b]);
			}

			// Tags
			overlayData.tags = po.Tags != null ? (string[])po.Tags.Clone() : Array.Empty<string>();

			// Channels ensure only if counts differ. Not for a shared color with no channels: that is a
			// shader-parameter-only color (linked to an empty overlay). Expanding it to the material's
			// channel count changed the shared color itself, and it dropped out of the property picker.
			var mat = overlayData.asset != null ? overlayData.asset.material : null;
			bool propertyOnlySharedColor = cIdx >= 0 && cIdx < sharedCount && overlayData.colorData != null &&
				overlayData.colorData.channelCount == 0;
			if (mat != null && !propertyOnlySharedColor)
			{
				int needed = mat.channels.Length;
				if (overlayData.ChannelCount != needed)
					overlayData.EnsureChannels(needed);
			}

			// Tiling flags
			if (po.tiling != null)
			{
				for (int ch = 0; ch < po.tiling.Length && ch < overlayData.ChannelCount; ch++)
					overlayData.SetTextureTiling(ch, po.tiling[ch]);
			}
		}

#if UMA_UNPACK_OPTIMIZED
		public static void UnpackRecipeVersion3(UMA.UMAData.UMARecipe umaRecipe, UMAPackRecipe umaPackRecipe, bool loadSlots = true, RaceData race = null)
		{
			var context = UMAAssetIndexer.Instance;
			var packedSlots = umaPackRecipe.slotsV3;
			int slotCount = packedSlots.Length;
			umaRecipe.slotDataList = new SlotData[slotCount];


			// Race
			if (race == null && !umaPackRecipe.isWardrobe && !string.IsNullOrEmpty(umaPackRecipe.race) && umaRecipe.raceData == null)
			{
				race = context.GetRace(umaPackRecipe.race);
				if (race != null) umaRecipe.SetRace(race);
			}

			// DNA
			umaRecipe.ClearDna();
			UnpackDnaInto(umaRecipe, umaPackRecipe.packedDna, race);

			// Colors
			var allColors = UnpackColors(umaPackRecipe);
			int sharedCount = umaPackRecipe.sharedColorCount;
			umaRecipe.sharedColors = new OverlayColorData[sharedCount];
			for (int i = 0; i < sharedCount; i++)
				umaRecipe.sharedColors[i] = allColors[i];

			if (!loadSlots)
				return;

			ClearUnpackCaches();

			// Local refs for speed
			var sharedColorsRef = umaRecipe.sharedColors;
			var allColorsRef = allColors;
			// A slot that shares another slot's overlays (copyIdx) normally takes that slot's list. When that
			// slot did not load (missing asset), its overlays are still stored with it: the first slot sharing
			// them loads them, and later ones share that slot's list. Before, they all loaded with no overlays,
			// and saving then removed the overlays from the recipe.
			Dictionary<int, SlotData> sharedOverlayStandIns = null;

			for (int i = 0; i < slotCount; i++)
			{
				var packedSlot = packedSlots[i];
				if (!UMAPackRecipe.SlotIsValid(packedSlot))
					continue;

				SlotData slotData;

				// Placeholder slots have no backing asset; reconstruct directly.
				if (packedSlot.isPlaceholderSlot)
				{
					slotData = SlotData.CreatePlaceholder(
						packedSlot.id,
						packedSlot.Tags != null ? (string[])packedSlot.Tags.Clone() : new string[0],
                        packedSlot.Races != null ? (string[])packedSlot.Races.Clone() : Array.Empty<string>());
					slotData.overlayScale = packedSlot.scale * 0.01f;
					slotData.blendShapeTargetSlot = packedSlot.blendShapeTarget;
					slotData.overSmoosh = packedSlot.overSmoosh;
					slotData.smooshDistance = packedSlot.smooshDistance;
					slotData.smooshInvertDist = packedSlot.smooshInvertDist;
					slotData.smooshInvertX = packedSlot.smooshInvertX;
					slotData.smooshInvertY = packedSlot.smooshInvertY;
					slotData.smooshInvertZ = packedSlot.smooshInvertZ;
					slotData.smooshableTag = packedSlot.smooshableTag;
					slotData.smooshTargetTag = packedSlot.smooshTargetTag;
					slotData.isSwapSlot = packedSlot.isSwapSlot;
					slotData.swapTag = packedSlot.swapTag;
					slotData.UVSet = packedSlot.uvOverride;
					slotData.isDisabled = packedSlot.isDisabled;
					slotData.expandAlongNormal = packedSlot.expandAlongNormal;
					umaRecipe.slotDataList[i] = slotData;

					// Unpack overlays for the placeholder slot (it carries overlays for wildcard matching)
					var phOverlays = packedSlot.overlays;
					if (packedSlot.copyIdx != -1)
					{
						var src = SharedOverlaySource(umaRecipe, packedSlot.copyIdx, sharedOverlayStandIns);
						if (src != null)
						{
							slotData.SetOverlayList(src.GetOverlayList());
							continue;
						}
						phOverlays = StandInForSharedOverlays(packedSlots, packedSlot.copyIdx, slotData, ref sharedOverlayStandIns);
					}

					if (phOverlays == null || phOverlays.Length == 0)
						continue;

					var phOverlayList = slotData.GetOverlayList();
					phOverlayList.Capacity = phOverlayList.Count + phOverlays.Length;

					for (int oi = 0; oi < phOverlays.Length; oi++)
					{
						var po = phOverlays[oi];
						if (po == null || string.IsNullOrEmpty(po.id)) continue;

						OverlayDataAsset oAsset;
						OverlayData overlayData;
						if (!_overlayAssetCache.TryGetValue(po.id, out oAsset))
						{
							oAsset = TryInstantiateOverlay(context, po.id)?.asset;
							if (oAsset == null)
							{
								NoteMissingAsset(umaRecipe, $"Overlay '{po.id}' (on placeholder slot '{packedSlot.id}')");
								continue;
							}
							_overlayAssetCache.Add(po.id, oAsset);
						}
						overlayData = new OverlayData(oAsset);
						// Same as ordinary overlays: keep the transform, UV set, blend modes and tiling too.
						ApplyPackedOverlay(overlayData, po, sharedCount, sharedColorsRef, allColorsRef);
						phOverlayList.Add(overlayData);
					}
					continue;
				}

				// Slot asset lookup (cache)
				SlotDataAsset sAsset;
				if (!_slotAssetCache.TryGetValue(packedSlot.id, out sAsset))
				{
					sAsset = context.InstantiateSlot(packedSlot.id)?.asset; // InstantiateSlot returns SlotData; we only want asset reference
																			// If InstantiateSlot failed, skip
					if (sAsset == null)
					{
#if UNITY_EDITOR
						if (Debug.isDebugBuild)
							Debug.LogWarning($"Slot '{packedSlot.id}' not found. Skipping.");
#endif
						NoteMissingAsset(umaRecipe, $"Slot '{packedSlot.id}'");
						continue;
					}
					_slotAssetCache.Add(packedSlot.id, sAsset);
				}

				// Create SlotData directly from asset (cheaper than context.InstantiateSlot again)
				slotData = new SlotData(sAsset)
				{
					overlayScale = packedSlot.scale * 0.01f,
					blendShapeTargetSlot = packedSlot.blendShapeTarget,
					overSmoosh = packedSlot.overSmoosh,
					smooshDistance = packedSlot.smooshDistance,
					smooshInvertDist = packedSlot.smooshInvertDist,
					smooshInvertX = packedSlot.smooshInvertX,
					smooshInvertY = packedSlot.smooshInvertY,
					smooshInvertZ = packedSlot.smooshInvertZ,
					smooshableTag = packedSlot.smooshableTag,
					smooshTargetTag = packedSlot.smooshTargetTag,
					isSwapSlot = packedSlot.isSwapSlot,
					swapTag = packedSlot.swapTag,
					UVSet = packedSlot.uvOverride,
					isDisabled = packedSlot.isDisabled,
					expandAlongNormal = packedSlot.expandAlongNormal,
					tags = packedSlot.Tags != null ? (string[])packedSlot.Tags.Clone() : new string[0],
                    Races = packedSlot.Races != null ? (string[])packedSlot.Races.Clone() : Array.Empty<string>()
				};

				//Debug.Log("Unpacking slot " + sAsset.slotName + ". isDisabled: " + slotData.isDisabled + " expandAlongNormal: " + slotData.expandAlongNormal);

				umaRecipe.slotDataList[i] = slotData;

				var packedOverlays = packedSlot.overlays;
				if (packedSlot.copyIdx != -1)
				{
					// Reuse overlay list reference
					var src = SharedOverlaySource(umaRecipe, packedSlot.copyIdx, sharedOverlayStandIns);
					if (src != null)
					{
						slotData.SetOverlayList(src.GetOverlayList());
						continue;
					}
					packedOverlays = StandInForSharedOverlays(packedSlots, packedSlot.copyIdx, slotData, ref sharedOverlayStandIns);
				}

				if (packedOverlays == null || packedOverlays.Length == 0)
					continue;

				// Pre-size overlay list
				var overlayList = slotData.GetOverlayList();
				overlayList.Capacity = overlayList.Count + packedOverlays.Length;

				for (int oi = 0; oi < packedOverlays.Length; oi++)
				{
					var po = packedOverlays[oi];
					if (po == null || string.IsNullOrEmpty(po.id)) continue;

					// Should we cache this?
					// Seems like this might mess up addressables unloading?
					// No, this is fine as the cache is only for this specific unpack.

					// Overlay asset lookup
					OverlayDataAsset oAsset;
					OverlayData overlayData;
					if (!_overlayAssetCache.TryGetValue(po.id, out oAsset))
					{
						// Fallback to full instantiate (creates OverlayData) then cache asset for next time
						//Debug.Log("Cache miss for overlay '" + po.id + "'. Instantiating to get asset reference.");
                        overlayData = TryInstantiateOverlay(context, po.id);
						if (overlayData == null)
						{
#if UNITY_EDITOR
							if (Debug.isDebugBuild)
								Debug.LogWarning($"Overlay '{po.id}' not found. Skipping.");
#endif
							NoteMissingAsset(umaRecipe, $"Overlay '{po.id}' (on slot '{packedSlot.id}')");
							continue;
						}
						oAsset = overlayData.asset;
						_overlayAssetCache.Add(po.id, oAsset);
					}
					else
					{
						// Fast construct new OverlayData from asset
						overlayData = new OverlayData(oAsset);
					}
					ApplyPackedOverlay(overlayData, po, sharedCount, sharedColorsRef, allColorsRef);

					// Add
					overlayList.Add(overlayData);
				}
			}
		}
#else
        // (Original implementation remains here)
        public static void UnpackRecipeVersion3(UMA.UMAData.UMARecipe umaRecipe, UMAPackRecipe umaPackRecipe, bool loadSlots = true)
        {
			var context = UMAAssetIndexer.Instance;
            umaRecipe.slotDataList = new SlotData[umaPackRecipe.slotsV3.Length];

			if (!(umaPackRecipe.isWardrobe))
			{
				if (!string.IsNullOrEmpty(umaPackRecipe.race))
				{
					if (umaRecipe.raceData == null)
					{
						var race = context.GetRace(umaPackRecipe.race);
						if (race != null)
						{
							umaRecipe.SetRace(race);
						}
					}
				}
			}
 
			umaRecipe.ClearDna();
			UnpackDnaInto(umaRecipe, umaPackRecipe.packedDna, null);

            OverlayColorData[] colorData = UnpackColors(umaPackRecipe);

            umaRecipe.sharedColors = new OverlayColorData[umaPackRecipe.sharedColorCount];
            for (int i = 0; i < umaRecipe.sharedColors.Length; i++)
            {
                umaRecipe.sharedColors[i] = colorData[i];
            }

			if (loadSlots)
			{
				for (int i = 0; i < umaPackRecipe.slotsV3.Length; i++)
				{
					PackedSlotDataV3 packedSlot = umaPackRecipe.slotsV3[i];
					if (UMAPackRecipe.SlotIsValid(packedSlot))
					{
						// Placeholder slots have no backing asset.
						if (packedSlot.isPlaceholderSlot)
						{
							var tempSlotData = SlotData.CreatePlaceholder(
								packedSlot.id,
								packedSlot.Tags != null ? (string[])packedSlot.Tags.Clone() : new string[0],
								packedSlot.Races);
							tempSlotData.overlayScale = packedSlot.scale * 0.01f;
							tempSlotData.blendShapeTargetSlot = packedSlot.blendShapeTarget;
							tempSlotData.overSmoosh = packedSlot.overSmoosh;
							tempSlotData.smooshDistance = packedSlot.smooshDistance;
							tempSlotData.smooshInvertDist = packedSlot.smooshInvertDist;
							tempSlotData.smooshInvertX = packedSlot.smooshInvertX;
							tempSlotData.smooshInvertY = packedSlot.smooshInvertY;
							tempSlotData.smooshInvertZ = packedSlot.smooshInvertZ;
							tempSlotData.smooshableTag = packedSlot.smooshableTag;
							tempSlotData.smooshTargetTag = packedSlot.smooshTargetTag;
							tempSlotData.isSwapSlot = packedSlot.isSwapSlot;
							tempSlotData.swapTag = packedSlot.swapTag;
							tempSlotData.UVSet = packedSlot.uvOverride;
							tempSlotData.isDisabled = packedSlot.isDisabled;
							tempSlotData.expandAlongNormal = packedSlot.expandAlongNormal;
							umaRecipe.slotDataList[i] = tempSlotData;

							if (packedSlot.copyIdx == -1 && packedSlot.overlays != null)
							{
								for (int i2 = 0; i2 < packedSlot.overlays.Length; i2++)
								{
									PackedOverlayDataV3 packedOverlay = packedSlot.overlays[i2];
									OverlayData overlayData = context.InstantiateOverlay(packedOverlay.id);
									if (overlayData == null) continue;
									ApplyPackedTransparentMultiplier(overlayData, packedOverlay);

									overlayData.rect = new Rect(
										packedOverlay.rect[0],
										packedOverlay.rect[1],
										packedOverlay.rect[2],
										packedOverlay.rect[3]);
									if (packedOverlay.Tags != null)
										overlayData.tags = packedOverlay.Tags.Clone() as string[];
									else
										overlayData.tags = new string[0];

									if (packedOverlay.colorIdx < umaPackRecipe.sharedColorCount)
										overlayData.colorData = umaRecipe.sharedColors[packedOverlay.colorIdx];
									else
									{
										overlayData.colorData = colorData[packedOverlay.colorIdx].Duplicate();
										overlayData.colorData.name = OverlayColorData.UNSHARED;
									}

									tempSlotData.AddOverlay(overlayData);
								}
							}
							else if (packedSlot.copyIdx != -1)
							{
								tempSlotData.SetOverlayList(umaRecipe.slotDataList[packedSlot.copyIdx].GetOverlayList());
							}
							continue;
						}

						var tempSlotData2 = context.InstantiateSlot(packedSlot.id);
						if (tempSlotData2 == null)
						{
#if UNITY_EDITOR
                            if (Debug.isDebugBuild)
							{
								var assetItem = context.GetAssetItem<SlotDataAsset>(packedSlot.id);
								if (assetItem == null)
								{
									Debug.LogWarning($"Slot {packedSlot.id} AssetItem not found in index. Skipping.");
                                }
								else
                                {
                                    Debug.LogWarning($"Slot {packedSlot.id} AssetItem found, but slot not instantiated.");
                                }
							}
#endif
							continue;
							}
							if (packedSlot.Tags != null)
							{
								tempSlotData2.tags = packedSlot.Tags.Clone() as string[];
							}
							else
							{
								tempSlotData2.tags = new string[0];
							}
							if (packedSlot.Races != null)
							{
								tempSlotData2.Races = packedSlot.Races;
							}
							tempSlotData2.blendShapeTargetSlot = packedSlot.blendShapeTarget;
							tempSlotData2.overlayScale = packedSlot.scale * 0.01f;
							tempSlotData2.overSmoosh = packedSlot.overSmoosh;
							tempSlotData2.smooshDistance = packedSlot.smooshDistance;
							tempSlotData2.smooshInvertDist = packedSlot.smooshInvertDist;
							tempSlotData2.smooshInvertX = packedSlot.smooshInvertX;
							tempSlotData2.smooshInvertY = packedSlot.smooshInvertY;
							tempSlotData2.smooshInvertZ = packedSlot.smooshInvertZ;
							tempSlotData2.smooshableTag = packedSlot.smooshableTag;
							tempSlotData2.smooshTargetTag = packedSlot.smooshTargetTag;
							tempSlotData2.isSwapSlot = packedSlot.isSwapSlot;
							tempSlotData2.swapTag = packedSlot.swapTag;
							tempSlotData2.UVSet = packedSlot.uvOverride;
							tempSlotData2.isDisabled = packedSlot.isDisabled;
							tempSlotData2.expandAlongNormal = packedSlot.expandAlongNormal;


							umaRecipe.slotDataList[i] = tempSlotData2;

							if (packedSlot.copyIdx == -1)
						{
							for (int i2 = 0; i2 < packedSlot.overlays.Length; i2++)
							{
								PackedOverlayDataV3 packedOverlay = packedSlot.overlays[i2];

								OverlayData overlayData = context.InstantiateOverlay(packedOverlay.id);
								ApplyPackedTransparentMultiplier(overlayData, packedOverlay);

								overlayData.rect = new Rect(
									packedOverlay.rect[0],
									packedOverlay.rect[1],
									packedOverlay.rect[2],
									packedOverlay.rect[3]);

								overlayData.instanceTransformed = packedOverlay.isTransformed;
								overlayData.Scale = new Vector2(packedOverlay.scale.x, packedOverlay.scale.y);
								overlayData.Rotation = packedOverlay.rotation;
								overlayData.Translate = new Vector2(packedOverlay.translate.x, packedOverlay.translate.y);
								overlayData.UVSet = packedOverlay.uvOverride;

								if (packedOverlay.colorIdx < umaPackRecipe.sharedColorCount)
								{
									overlayData.colorData = umaRecipe.sharedColors[packedOverlay.colorIdx];
								}
								else
								{
									overlayData.colorData = colorData[packedOverlay.colorIdx].Duplicate();
									overlayData.colorData.name = OverlayColorData.UNSHARED;
								}

								if (packedOverlay.blendModes != null)
								{
									overlayData.SetOverlayBlendsLength(packedOverlay.blendModes.Length);
									for (int blendModeIdx = 0; blendModeIdx < packedOverlay.blendModes.Length; blendModeIdx++)
									{
										overlayData.SetOverlayBlend(blendModeIdx, (OverlayDataAsset.OverlayBlend)packedOverlay.blendModes[blendModeIdx]);
									}
								}

								if (packedOverlay.Tags != null)
								{
									overlayData.tags = packedOverlay.Tags.Clone() as string[];
								}
								else
								{
									overlayData.tags = new string[0];
								}

								if (UMAPackRecipe.MaterialIsValid(overlayData.asset.material) &&
									!(packedOverlay.colorIdx < umaPackRecipe.sharedColorCount && overlayData.colorData != null && overlayData.colorData.channelCount == 0))
								{
									overlayData.EnsureChannels(overlayData.asset.material.channels.Length);
								}

								tempSlotData2.AddOverlay(overlayData);
							}
						}
						else
						{
							tempSlotData2.SetOverlayList(umaRecipe.slotDataList[packedSlot.copyIdx].GetOverlayList());
						}
					}
				}
			}
        }
#endif

		public static OverlayColorData[] UnpackColors(UMAPackRecipe umaPackRecipe)
		{
            using var profile = UMACharacterBuildProfiler.UnpackColors.Auto();
			OverlayColorData[] colorData;
			if (UMAPackRecipe.ArrayHasData(umaPackRecipe.fColors))
			{
				colorData = new OverlayColorData[umaPackRecipe.fColors.Length];
				for (int i = 0; i < colorData.Length; i++)
				{
					colorData[i] = new OverlayColorData();
					umaPackRecipe.fColors[i].SetOverlayColorData(colorData[i]);
				}
			}
			else if (UMAPackRecipe.ArrayHasData(umaPackRecipe.colors))
			{
				colorData = new OverlayColorData[umaPackRecipe.colors.Length];
				for (int i = 0; i < colorData.Length; i++)
				{
					colorData[i] = new OverlayColorData();
					umaPackRecipe.colors[i].SetOverlayColorData(colorData[i]);
				}
			}
			else
			{
				colorData = new OverlayColorData[0];
			}

			return colorData;
		}

		#endregion
	}
}
