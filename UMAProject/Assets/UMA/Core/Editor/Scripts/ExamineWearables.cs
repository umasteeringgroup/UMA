using UnityEngine;
using UnityEditor;
using UMA.CharacterSystem;
using System.Collections.Generic;
using System.IO;
using UMA.Examples;
using UMA.PoseTools;
using static UMA.UMAData;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace UMA.Editors
{
#if UNITY_6000_7_OR_NEWER
[global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
internal class ExamineWearables : EditorWindow
	{
		private readonly List<UMAWardrobeRecipe> _recipes = new List<UMAWardrobeRecipe>();
		private bool[] _recipeSelected = new bool[0];
		private Vector2 _recipesScroll;
		private readonly Dictionary<UMAWardrobeRecipe, RecipeSlotInspectionCache> _recipeSlotInspectionCache =
			new Dictionary<UMAWardrobeRecipe, RecipeSlotInspectionCache>();

		private readonly List<string> _slots = new List<string>();
		private int _selectedSlotIndex = -1;
		private Vector2 _slotsScroll;
		private readonly List<string> _wardrobeRegions = new List<string>();
		private string[] _wardrobeRegionOptions = { "All Regions" };
		private int _selectedWardrobeRegionIndex;
		private readonly List<string> _hideSlots = new List<string>();
		private string[] _hideSlotOptions = new string[0];
		private string[] _suppressRegionOptions = new string[0];
		private int _selectedHideSlotIndex;
		private int _selectedSuppressRegionIndex;
		private enum HideOrSuppressTarget
		{
			HideSlot = 0,
			SuppressRegion = 1
		}
		private HideOrSuppressTarget _hideOrSuppressTarget;
		private enum WardrobeSlotFilter
		{
			All = 0,
			Assigned = 1,
			Unassigned = 2
		}

		private UMAMaterial _targetMaterial;
		private string _matchText = "";
      private UMA.OverlayDataAsset _overlayToAdd;
        private bool _utilitiesExpanded = false;
		private bool _validateAssetsExpanded = false;
		private string _validationFolder = "Assets";
		private readonly List<AssetValidationIssue> _assetValidationIssues = new List<AssetValidationIssue>();
        private int _lastValidatedRecipeCount;
		private int _lastValidatedRecipesOkCount;
		private bool _useSharedColorForAddedOverlay;
		private string _sharedColorName = "NewSharedColor";
		private int _sharedColorChannelCount = 3;
      private WardrobeSlotFilter _wardrobeSlotFilter = WardrobeSlotFilter.All;
		private enum MatchMode
		{
			Contains = 0,
			StartsWith = 1,
			EndsWith = 2,
		}
		private MatchMode _matchMode = MatchMode.Contains;
		private sealed class RecipeSlotInspectionCache
		{
			public string RecipeString;
			public RecipeSlotInspection Inspection;
		}

		private sealed class RecipeSlotInspection
		{
			public int SlotCount;
			public readonly List<string> MissingSlotIds = new List<string>();
			public string Error;
		}

		private static GUIContent _inspectContent;
		private static GUIContent InspectContent
		{
			get
			{
				if (_inspectContent == null)
				{
					var icon = EditorGUIUtility.FindTexture("ViewToolOrbit");
					_inspectContent = new GUIContent("", icon, "Inspect");
				}
				return _inspectContent;
			}
		}

		public static void Open(List<UMAWardrobeRecipe> recipes)
		{
			var window = GetWindow<ExamineWearables>(false, "Examine Wearables", true);
			window.minSize = new Vector2(700f, 420f);
			window._recipes.Clear();
			window._recipeSlotInspectionCache.Clear();
			if (recipes != null)
			{
				window._recipes.AddRange(recipes);
			}
			window._recipeSelected = new bool[window._recipes.Count];
			window.RebuildSlots();
			window.Show();
			window.Focus();
		}

        private void OnSelectionChange()
		{
			// Intentionally no-op: we only refresh the window contents when the user presses Refresh.
		}

		private void RebuildSlots()
		{
			string selectedWardrobeRegion = GetSelectedWardrobeRegion();
			string selectedHideSlot = GetSelectedHideSlot();
			string selectedSuppressRegion = GetSelectedSuppressRegion();
			_wardrobeRegions.Clear();
			var wardrobeRegionSet = new HashSet<string>(System.StringComparer.Ordinal);
			for (int recipeIndex = 0; recipeIndex < _recipes.Count; recipeIndex++)
			{
				UMAWardrobeRecipe recipe = _recipes[recipeIndex];
				if (WardrobeSlotAssigned(recipe)) wardrobeRegionSet.Add(recipe.wardrobeSlot);
			}
			_wardrobeRegions.AddRange(wardrobeRegionSet);
			_wardrobeRegions.Sort(System.StringComparer.OrdinalIgnoreCase);
			_wardrobeRegionOptions = new string[_wardrobeRegions.Count + 1];
			_wardrobeRegionOptions[0] = "All Regions";
			for (int regionIndex = 0; regionIndex < _wardrobeRegions.Count; regionIndex++)
				_wardrobeRegionOptions[regionIndex + 1] = _wardrobeRegions[regionIndex];
			_selectedWardrobeRegionIndex = 0;
			if (!string.IsNullOrEmpty(selectedWardrobeRegion))
			{
				int restoredIndex = _wardrobeRegions.FindIndex(region =>
					string.Equals(region, selectedWardrobeRegion, System.StringComparison.Ordinal));
				if (restoredIndex >= 0) _selectedWardrobeRegionIndex = restoredIndex + 1;
			}

			_slots.Clear();
			var slotSet = new HashSet<string>();
			_hideSlots.Clear();
			_hideSlotOptions = new string[0];
			_suppressRegionOptions = new string[0];
			_selectedHideSlotIndex = 0;
			_selectedSuppressRegionIndex = 0;
			var hideSlotSet = new HashSet<string>(System.StringComparer.Ordinal);
			var processedRaceNames = new HashSet<string>(System.StringComparer.Ordinal);

			var idx = UMAAssetIndexer.Instance;
			if (idx == null)
			{
				_selectedSlotIndex = -1;
				return;
			}

			for (int i = 0; i < _recipes.Count; i++)
			{
				var recipe = _recipes[i];
				if (recipe == null || recipe.compatibleRaces == null)
				{
					continue;
				}

				for (int r = 0; r < recipe.compatibleRaces.Count; r++)
				{
					string raceName = recipe.compatibleRaces[r];
					if (string.IsNullOrEmpty(raceName))
					{
						continue;
					}
					if (!processedRaceNames.Add(raceName)) continue;

					RaceData race = null;
					try
					{
						race = idx.GetAsset<RaceData>(raceName);
					}
					catch
					{
						race = null;
					}

					if (race == null)
					{
						continue;
					}

					AddBaseRaceSlots(race, hideSlotSet);
					if (race.wardrobeSlots == null) continue;

					for (int s = 0; s < race.wardrobeSlots.Count; s++)
					{
						string slot = race.wardrobeSlots[s];
						if (!string.IsNullOrEmpty(slot))
						{
							slotSet.Add(slot);
						}
					}
				}
			}

			_slots.AddRange(slotSet);
			_slots.Sort(System.StringComparer.OrdinalIgnoreCase);
			_hideSlots.AddRange(hideSlotSet);
			_hideSlots.Sort(System.StringComparer.OrdinalIgnoreCase);
			_hideSlotOptions = _hideSlots.ToArray();
			_suppressRegionOptions = _slots.ToArray();
			_selectedHideSlotIndex = RestoreSelectionIndex(_hideSlots, selectedHideSlot);
			_selectedSuppressRegionIndex = RestoreSelectionIndex(_slots, selectedSuppressRegion);
			if (_selectedSlotIndex >= _slots.Count)
			{
				_selectedSlotIndex = -1;
			}
		}

		private static void AddBaseRaceSlots(RaceData race, HashSet<string> destination)
		{
			if (race?.baseRaceRecipe == null || destination == null) return;
			try
			{
				UMAData.UMARecipe baseRecipe = race.baseRaceRecipe.GetCachedRecipe();
				SlotData[] slots = baseRecipe?.GetAllSlots();
				for (int slotIndex = 0; slots != null && slotIndex < slots.Length; slotIndex++)
				{
					SlotData slot = slots[slotIndex];
					if (slot == null) continue;
					string slotName = slot.isPlaceholderSlot
						? slot.placeholderSlotName
						: slot.asset != null && !string.IsNullOrEmpty(slot.asset.slotName)
							? slot.asset.slotName
							: slot.slotName;
					if (!string.IsNullOrEmpty(slotName)) destination.Add(slotName);
				}
			}
			catch
			{
				// A missing or invalid base recipe should not prevent the remaining races from being examined.
			}
		}

		private static int RestoreSelectionIndex(List<string> options, string selectedValue)
		{
			if (options == null || options.Count == 0 || string.IsNullOrEmpty(selectedValue)) return 0;
			int index = options.FindIndex(option =>
				string.Equals(option, selectedValue, System.StringComparison.Ordinal));
			return index >= 0 ? index : 0;
		}

		private void OnGUI()
		{
			EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
			GUILayout.Label("Examine Wearables", EditorStyles.boldLabel);
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(70)))
			{
				_recipeSlotInspectionCache.Clear();
				RebuildSlots();
			}
			EditorGUILayout.EndHorizontal();

			if (_recipes.Count == 0)
			{
				EditorGUILayout.HelpBox("Select one or more UMAWardrobeRecipe assets in the Project window.", MessageType.Info);
				EditorGUILayout.Space(8);
				if (GUILayout.Button("Close", GUILayout.Height(26)))
				{
					Close();
				}
				return;
			}

			EditorGUILayout.Space(6);
			DrawUtilitiesPanel();
          DrawValidateAssetsPanel();
			EditorGUILayout.BeginHorizontal();
			DrawRecipesColumn();
			GUILayout.Space(10);
			DrawSlotsColumn();
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.Space(10);
			EditorGUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
         using (new EditorGUI.DisabledScope(!HasAnyVisibleRecipeChecked() || _selectedSlotIndex < 0 || _selectedSlotIndex >= _slots.Count))
			{
				if (GUILayout.Button("Assign", GUILayout.Width(120), GUILayout.Height(28)))
				{
					AssignSelectedSlot();
				}
			}
			if (GUILayout.Button("Close", GUILayout.Width(120), GUILayout.Height(28)))
			{
				Close();
			}
			EditorGUILayout.EndHorizontal();
		}

		private void DrawUtilitiesPanel()
		{
			EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            _utilitiesExpanded = EditorGUILayout.Foldout(_utilitiesExpanded, "Utilities", true);
			if (!_utilitiesExpanded)
			{
				EditorGUILayout.EndVertical();
				EditorGUILayout.Space(6);
				return;
			}

			DrawHideOrSuppressUpdater();
			EditorGUILayout.Space(8);

			EditorGUILayout.LabelField("Set UMAMaterial on slots and overlays based on overlay texture[0] name matching.", EditorStyles.wordWrappedLabel);
                EditorGUILayout.BeginHorizontal();
			_targetMaterial = (UMAMaterial)EditorGUILayout.ObjectField("UMAMaterial", _targetMaterial, typeof(UMAMaterial), false);
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.BeginHorizontal();
			_matchMode = (MatchMode)EditorGUILayout.EnumPopup("Match Mode", _matchMode);
			_matchText = EditorGUILayout.TextField("Texture[0] Match Text", _matchText);
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			using (new EditorGUI.DisabledScope(_targetMaterial == null || string.IsNullOrEmpty(_matchText) || !HasAnyVisibleRecipeChecked()))
			{
				if (GUILayout.Button("Process", GUILayout.Width(140), GUILayout.Height(24)))
				{
					ProcessMaterialUpdates();
				}
			}
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.Space(8);
			EditorGUILayout.LabelField("Add Overlay To First Slot", EditorStyles.boldLabel);
			_overlayToAdd = (UMA.OverlayDataAsset)EditorGUILayout.ObjectField("OverlayDataAsset", _overlayToAdd, typeof(UMA.OverlayDataAsset), false);
			_useSharedColorForAddedOverlay = EditorGUILayout.ToggleLeft("Use Shared Color", _useSharedColorForAddedOverlay);
			using (new EditorGUI.DisabledScope(!_useSharedColorForAddedOverlay))
			{
				_sharedColorName = EditorGUILayout.TextField("Shared Color Name", _sharedColorName);
				_sharedColorChannelCount = EditorGUILayout.IntField("Shared Color Channels", _sharedColorChannelCount);
			}

			EditorGUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			using (new EditorGUI.DisabledScope(_overlayToAdd == null || !HasAnyVisibleRecipeChecked() || (_useSharedColorForAddedOverlay && (string.IsNullOrEmpty(_sharedColorName) || _sharedColorChannelCount < 1))))
			{
				if (GUILayout.Button("Add overlay to first slot", GUILayout.Width(200), GUILayout.Height(24)))
				{
					AddOverlayToFirstSlot();
				}
			}
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.EndVertical();
			EditorGUILayout.Space(6);
		}

		private void DrawHideOrSuppressUpdater()
		{
			EditorGUILayout.LabelField("Update Hides or Suppresses on Selected Items", EditorStyles.boldLabel);
			EditorGUILayout.HelpBox(
				"Adds a base slot to Hides or a wardrobe region to suppressWardrobeSlots on the selected visible recipes. Existing entries are preserved.",
				MessageType.Info);
			_hideOrSuppressTarget = (HideOrSuppressTarget)EditorGUILayout.EnumPopup("Update",
				_hideOrSuppressTarget);

			bool hasOptions;
			if (_hideOrSuppressTarget == HideOrSuppressTarget.HideSlot)
			{
				hasOptions = _hideSlotOptions.Length > 0;
				using (new EditorGUI.DisabledScope(!hasOptions))
					_selectedHideSlotIndex = EditorGUILayout.Popup("Base Slot", _selectedHideSlotIndex,
						_hideSlotOptions);
				if (!hasOptions)
					EditorGUILayout.HelpBox("No base slots were found on the selected recipes' compatible races.",
						MessageType.Info);
			}
			else
			{
				hasOptions = _suppressRegionOptions.Length > 0;
				using (new EditorGUI.DisabledScope(!hasOptions))
					_selectedSuppressRegionIndex = EditorGUILayout.Popup("Wardrobe Region",
						_selectedSuppressRegionIndex, _suppressRegionOptions);
				if (!hasOptions)
					EditorGUILayout.HelpBox("No wardrobe regions were found on the selected recipes' compatible races.",
						MessageType.Info);
			}

			EditorGUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			using (new EditorGUI.DisabledScope(!hasOptions || !HasAnyVisibleRecipeChecked()))
			{
				if (GUILayout.Button("Add to Selected Recipes", GUILayout.Width(190), GUILayout.Height(24)))
					UpdateHidesOrSuppresses();
			}
			EditorGUILayout.EndHorizontal();
		}

		private void UpdateHidesOrSuppresses()
		{
			bool hidesSlot = _hideOrSuppressTarget == HideOrSuppressTarget.HideSlot;
			string value = hidesSlot ? GetSelectedHideSlot() : GetSelectedSuppressRegion();
			if (string.IsNullOrEmpty(value))
			{
				EditorUtility.DisplayDialog("Update Hides or Suppresses",
					hidesSlot ? "Select a base slot to hide." : "Select a wardrobe region to suppress.", "OK");
				return;
			}

			int updated = 0;
			int alreadyPresent = 0;
			for (int recipeIndex = 0; recipeIndex < _recipes.Count; recipeIndex++)
			{
				if (recipeIndex >= _recipeSelected.Length || !_recipeSelected[recipeIndex]) continue;
				UMAWardrobeRecipe recipe = _recipes[recipeIndex];
				if (!IsRecipeVisible(recipe)) continue;
				List<string> values = hidesSlot ? recipe.Hides : recipe.suppressWardrobeSlots;
				if (values != null && values.Contains(value))
				{
					alreadyPresent++;
					continue;
				}

				Undo.RecordObject(recipe, hidesSlot ? "Add Hidden Base Slot" : "Add Suppressed Wardrobe Region");
				if (values == null)
				{
					values = new List<string>();
					if (hidesSlot) recipe.Hides = values;
					else recipe.suppressWardrobeSlots = values;
				}
				values.Add(value);
				EditorUtility.SetDirty(recipe);
				updated++;
			}

			if (updated > 0) AssetDatabase.SaveAssets();
			EditorUtility.DisplayDialog("Update Hides or Suppresses",
				$"Added '{value}' to {updated} recipe(s).\nAlready present: {alreadyPresent}.\nExisting entries were preserved.",
				"OK");
		}

		private void DrawValidateAssetsPanel()
		{
			EditorGUILayout.BeginVertical(EditorStyles.helpBox);
			_validateAssetsExpanded = EditorGUILayout.Foldout(_validateAssetsExpanded, "Validate Assets", true);
			if (!_validateAssetsExpanded)
			{
				EditorGUILayout.EndVertical();
				EditorGUILayout.Space(6);
				return;
			}

			EditorGUILayout.HelpBox("Use this validation to ensure that all assets assigned to the recipe - slots, prefabs, overlays, textures, MeshHideAssets, MeshModifiers, are under the folder specified.", MessageType.Info);
			EditorGUILayout.BeginHorizontal();
			_validationFolder = EditorGUILayout.TextField("Folder", _validationFolder);
			if (GUILayout.Button("Browse", GUILayout.Width(80)))
			{
				BrowseValidationFolder();
			}
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_validationFolder)))
			{
				if (GUILayout.Button("Validate Assets", GUILayout.Width(160), GUILayout.Height(24)))
				{
					ValidateAssetsAgainstFolder();
				}
			}
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.EndVertical();
			EditorGUILayout.Space(6);
		}

		private void AddOverlayToFirstSlot()
		{
			if (_overlayToAdd == null)
			{
				EditorUtility.DisplayDialog("Add Overlay", "Select an OverlayDataAsset.", "OK");
				return;
			}

			if (_useSharedColorForAddedOverlay)
			{
				if (string.IsNullOrEmpty(_sharedColorName))
				{
					EditorUtility.DisplayDialog("Add Overlay", "Enter a Shared Color Name.", "OK");
					return;
				}
				if (_sharedColorChannelCount < 1)
				{
					EditorUtility.DisplayDialog("Add Overlay", "Shared Color Channels must be at least 1.", "OK");
					return;
				}
			}

			int updated = 0;
			int skippedNoSlot = 0;
			for (int i = 0; i < _recipes.Count; i++)
			{
				if (i >= _recipeSelected.Length || !_recipeSelected[i] || !IsRecipeVisible(_recipes[i]))
				{
					continue;
				}

				var recipe = _recipes[i];
				if (recipe == null)
				{
					continue;
				}

				var umaRecipe = new UMA.UMAData.UMARecipe();
				recipe.Load(umaRecipe, true);
				var firstSlot = umaRecipe.GetFirstSlot();
				if (firstSlot == null)
				{
					skippedNoSlot++;
					continue;
				}

				Undo.RecordObject(recipe, "Add overlay to first slot");
				var overlayData = new UMA.OverlayData(_overlayToAdd);
				if (_useSharedColorForAddedOverlay)
				{
					var sharedColor = GetOrCreateSharedColor(umaRecipe, _sharedColorName, _sharedColorChannelCount);
					overlayData.colorData = sharedColor;
				}
				firstSlot.AddOverlay(overlayData);
				recipe.Save(umaRecipe);
				EditorUtility.SetDirty(recipe);
				updated++;
			}

			if (updated > 0)
			{
				AssetDatabase.SaveAssets();
				AssetDatabase.Refresh();
			}

			EditorUtility.DisplayDialog("Add Overlay", "Updated recipe(s): " + updated + "\nSkipped (no slot): " + skippedNoSlot, "OK");
		}

		private static UMA.OverlayColorData GetOrCreateSharedColor(UMA.UMAData.UMARecipe umaRecipe, string sharedColorName, int channels)
		{
			if (umaRecipe.sharedColors == null)
			{
				umaRecipe.sharedColors = new UMA.OverlayColorData[0];
			}

			for (int i = 0; i < umaRecipe.sharedColors.Length; i++)
			{
				var existing = umaRecipe.sharedColors[i];
				if (existing != null && string.Equals(existing.name, sharedColorName, System.StringComparison.Ordinal))
				{
					return existing;
				}
			}

			int insertIndex = umaRecipe.sharedColors.Length;
			System.Array.Resize(ref umaRecipe.sharedColors, insertIndex + 1);
			var created = new UMA.OverlayColorData(channels);
			created.name = sharedColorName;
			umaRecipe.sharedColors[insertIndex] = created;
			return created;
		}

		private bool DoesOverlayMatch(UMA.OverlayDataAsset overlayAsset)
		{
			if (overlayAsset == null)
			{
				return false;
			}
			var texList = overlayAsset.textureList;
			if (texList == null || texList.Length == 0 || texList[0] == null)
			{
				return false;
			}
			string texName = texList[0].name;
			if (string.IsNullOrEmpty(texName))
			{
				return false;
			}
			if (string.IsNullOrEmpty(_matchText))
			{
				return false;
			}

			if (_matchMode == MatchMode.StartsWith)
			{
				return texName.StartsWith(_matchText, System.StringComparison.OrdinalIgnoreCase);
			}
			if (_matchMode == MatchMode.EndsWith)
			{
				return texName.EndsWith(_matchText, System.StringComparison.OrdinalIgnoreCase);
			}
			return texName.IndexOf(_matchText, System.StringComparison.OrdinalIgnoreCase) >= 0;
		}

		private void ProcessMaterialUpdates()
		{
			if (_targetMaterial == null)
			{
				EditorUtility.DisplayDialog("Process", "Select an UMAMaterial.", "OK");
				return;
			}
			if (string.IsNullOrEmpty(_matchText))
			{
				EditorUtility.DisplayDialog("Process", "Enter text to match against overlay texture[0].name.", "OK");
				return;
			}

			var changedOverlays = new HashSet<UMA.OverlayDataAsset>();
           int changedRecipes = 0;
			int processedRecipes = 0;
			int matchedOverlays = 0;

			try
			{
				for (int i = 0; i < _recipes.Count; i++)
				{
					if (i >= _recipeSelected.Length || !_recipeSelected[i] || !IsRecipeVisible(_recipes[i]))
					{
						continue;
					}
					var recipe = _recipes[i];
					if (recipe == null)
					{
						continue;
					}
					processedRecipes++;
					EditorUtility.DisplayProgressBar("Process", "Scanning recipes...", Mathf.Clamp01((float)processedRecipes / Mathf.Max(1, CountCheckedRecipes())));

					var umaRecipe = new UMA.UMAData.UMARecipe();
					recipe.Load(umaRecipe, true);
                 bool recipeChanged = false;
					if (umaRecipe.slotDataList == null)
					{
						continue;
					}

					for (int s = 0; s < umaRecipe.slotDataList.Length; s++)
					{
						var slot = umaRecipe.slotDataList[s];
						if (slot == null)
						{
							continue;
						}
						var slotAsset = slot.asset;
						if (slotAsset == null)
						{
							continue;
						}

						bool anyOverlayMatchedOnSlot = false;
						for (int o = 0; o < slot.OverlayCount; o++)
						{
							var overlay = slot.GetOverlay(o);
							if (overlay == null)
							{
								continue;
							}
							var overlayAsset = overlay.asset;
							if (overlayAsset == null)
							{
								continue;
							}
							if (!DoesOverlayMatch(overlayAsset))
							{
								continue;
							}
							matchedOverlays++;

							if (overlayAsset.material != _targetMaterial)
							{
								Undo.RecordObject(overlayAsset, "Update Overlay UMAMaterial");
								overlayAsset.material = _targetMaterial;
								overlayAsset.materialName = _targetMaterial != null ? _targetMaterial.name : "";
								changedOverlays.Add(overlayAsset);
							}

							anyOverlayMatchedOnSlot = true;
						}

                       if (anyOverlayMatchedOnSlot && slot.altMaterial != _targetMaterial)
						{
							slot.altMaterial = _targetMaterial;
							recipeChanged = true;
						}
					}

					if (recipeChanged)
					{
						Undo.RecordObject(recipe, "Update Slot UMAMaterial");
						recipe.Save(umaRecipe);
						EditorUtility.SetDirty(recipe);
						changedRecipes++;
					}
				}
			}
			finally
			{
				EditorUtility.ClearProgressBar();
			}

			foreach (var overlayAsset in changedOverlays)
			{
				if (overlayAsset != null)
				{
					EditorUtility.SetDirty(overlayAsset);
				}
			}
         if (changedOverlays.Count > 0 || changedRecipes > 0)
			{
				AssetDatabase.SaveAssets();
				AssetDatabase.Refresh();
			}

           EditorUtility.DisplayDialog("Process", "Matched overlays: " + matchedOverlays + "\nUpdated overlays: " + changedOverlays.Count + "\nUpdated slot overrides: " + changedRecipes, "OK");
		}

		private int CountCheckedRecipes()
		{
			int count = 0;
			for (int i = 0; i < _recipeSelected.Length && i < _recipes.Count; i++)
			{
				if (_recipeSelected[i] && IsRecipeVisible(_recipes[i]))
				{
					count++;
				}
			}
			return count;
		}

			private bool WardrobeSlotAssigned(UMAWardrobeRecipe recipe)
			{
				if (recipe == null || string.IsNullOrEmpty(recipe.wardrobeSlot))
				{
					return false;
				}
				if (recipe.wardrobeSlot.ToLower() == "none")
				{
					return false;
				}
				return true;
            }

		private void BrowseValidationFolder()
		{
			string initialPath = Application.dataPath;
			string normalizedFolder = NormalizeValidationFolder(_validationFolder);
			if (!string.IsNullOrEmpty(normalizedFolder) && normalizedFolder.StartsWith("Assets", System.StringComparison.OrdinalIgnoreCase))
			{
				initialPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, normalizedFolder);
			}

			string selectedFolder = EditorUtility.OpenFolderPanel("Select Validation Folder", initialPath, string.Empty);
			if (string.IsNullOrEmpty(selectedFolder))
			{
				return;
			}

			string projectAssetsPath = Application.dataPath.Replace('\\', '/');
			string normalizedSelectedFolder = selectedFolder.Replace('\\', '/');
			if (!normalizedSelectedFolder.StartsWith(projectAssetsPath, System.StringComparison.OrdinalIgnoreCase))
			{
				EditorUtility.DisplayDialog("Validate Assets", "Please choose a folder under Assets.", "OK");
				return;
			}

			_validationFolder = "Assets" + normalizedSelectedFolder.Substring(projectAssetsPath.Length);
		}

		private void ValidateAssetsAgainstFolder()
		{
			string folder = NormalizeValidationFolder(_validationFolder);
			if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets", System.StringComparison.OrdinalIgnoreCase))
			{
				EditorUtility.DisplayDialog("Validate Assets", "Enter a folder under Assets.", "OK");
				return;
			}

			_assetValidationIssues.Clear();
            _lastValidatedRecipeCount = 0;
			_lastValidatedRecipesOkCount = 0;
			for (int i = 0; i < _recipes.Count; i++)
			{
              UMAWardrobeRecipe recipe = _recipes[i];
				if (recipe == null)
				{
					continue;
				}

				_lastValidatedRecipeCount++;
				int issuesBefore = _assetValidationIssues.Count;
				ValidateRecipeAssets(recipe, folder, _assetValidationIssues);
				if (_assetValidationIssues.Count == issuesBefore)
				{
					_lastValidatedRecipesOkCount++;
				}
			}

			if (_assetValidationIssues.Count == 0)
			{
              EditorUtility.DisplayDialog("Validate Assets", "All Assets are under the folder specified\n\nRecipes inspected: " + _lastValidatedRecipeCount + "\nRecipes OK: " + _lastValidatedRecipesOkCount, "OK");
				return;
			}

          AssetValidationResultsWindow.Open(_assetValidationIssues, _lastValidatedRecipeCount, _lastValidatedRecipesOkCount);
		}

		private void ValidateRecipeAssets(UMAWardrobeRecipe recipe, string folder, List<AssetValidationIssue> issues)
		{
			if (recipe == null)
			{
				return;
			}

			for (int i = 0; i < recipe.MeshHideAssets.Count; i++)
			{
				AddAssetIssue(recipe, recipe.MeshHideAssets[i], "MeshHideAsset", folder, issues);
			}

			for (int i = 0; i < recipe.MeshModifiers.Count; i++)
			{
				AddAssetIssue(recipe, recipe.MeshModifiers[i], "MeshModifier", folder, issues);
			}

			var umaRecipe = new UMA.UMAData.UMARecipe();
			try
			{
				recipe.Load(umaRecipe, true);
			}
			catch
			{
				return;
			}

			if (umaRecipe.slotDataList == null)
			{
				return;
			}

			for (int s = 0; s < umaRecipe.slotDataList.Length; s++)
			{
				SlotData slot = umaRecipe.slotDataList[s];
				if (slot == null)
				{
					continue;
				}

				SlotDataAsset slotAsset = slot.asset;
				AddAssetIssue(recipe, slotAsset, "Slot", folder, issues);
				if (slotAsset != null)
				{
                  AddAssetIssue(recipe, slotAsset.SlotObject, "Prefab", folder, issues);
				}

				for (int o = 0; o < slot.OverlayCount; o++)
				{
					OverlayData overlay = slot.GetOverlay(o);
					if (overlay == null)
					{
						continue;
					}

					OverlayDataAsset overlayAsset = overlay.asset;
					AddAssetIssue(recipe, overlayAsset, "Overlay", folder, issues);
					if (overlayAsset == null || overlayAsset.textureList == null)
					{
						continue;
					}

					for (int t = 0; t < overlayAsset.textureList.Length; t++)
					{
						AddAssetIssue(recipe, overlayAsset.textureList[t], "Texture", folder, issues);
					}
				}
			}
		}

		private static void AddAssetIssue(UMAWardrobeRecipe recipe, Object asset, string assetType, string folder, List<AssetValidationIssue> issues)
		{
			if (asset == null)
			{
				return;
			}

			string assetPath = AssetDatabase.GetAssetPath(asset);
			if (string.IsNullOrEmpty(assetPath) || IsPathUnderFolder(assetPath, folder))
			{
				return;
			}

			issues.Add(new AssetValidationIssue
			{
               Recipe = recipe,
				RecipeName = recipe != null ? recipe.name : string.Empty,
				Asset = asset,
				AssetType = assetType,
				Location = assetPath
			});
		}

		private static bool IsPathUnderFolder(string assetPath, string folder)
		{
			string normalizedFolder = NormalizeValidationFolder(folder);
			string normalizedAssetPath = NormalizeValidationFolder(assetPath);
			if (string.IsNullOrEmpty(normalizedFolder) || string.IsNullOrEmpty(normalizedAssetPath))
			{
				return false;
			}

			if (string.Equals(normalizedAssetPath, normalizedFolder, System.StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}

			return normalizedAssetPath.StartsWith(normalizedFolder + "/", System.StringComparison.OrdinalIgnoreCase);
		}

		private static string NormalizeValidationFolder(string folder)
		{
			if (string.IsNullOrEmpty(folder))
			{
				return string.Empty;
			}

			string normalized = folder.Replace('\\', '/').Trim();
			while (normalized.EndsWith("/", System.StringComparison.Ordinal) && normalized.Length > 1)
			{
				normalized = normalized.Substring(0, normalized.Length - 1);
			}
			return normalized;
		}

      internal class AssetValidationIssue
		{
           public UMAWardrobeRecipe Recipe;
			public string RecipeName;
			public Object Asset;
			public string AssetType;
			public string Location;
		}

            private void DrawRecipesColumn()
			{
				EditorGUILayout.BeginVertical(GUILayout.Width(position.width * 0.62f));
				EditorGUILayout.LabelField("Wardrobe Recipes", EditorStyles.boldLabel);
				EditorGUILayout.BeginHorizontal();
			EditorGUILayout.LabelField("Assignment", GUILayout.Width(110));
			WardrobeSlotFilter nextSlotFilter = (WardrobeSlotFilter)EditorGUILayout.EnumPopup(
				_wardrobeSlotFilter, GUILayout.Width(120));
			if (nextSlotFilter != _wardrobeSlotFilter)
			{
				_wardrobeSlotFilter = nextSlotFilter;
				if (_wardrobeSlotFilter == WardrobeSlotFilter.Unassigned)
					_selectedWardrobeRegionIndex = 0;
			}
			GUILayout.FlexibleSpace();
			EditorGUILayout.EndHorizontal();
			EditorGUILayout.BeginHorizontal();
			EditorGUILayout.LabelField("Wardrobe Region", GUILayout.Width(110));
			int nextRegionIndex = EditorGUILayout.Popup(_selectedWardrobeRegionIndex,
				_wardrobeRegionOptions, GUILayout.MinWidth(140));
			if (nextRegionIndex != _selectedWardrobeRegionIndex)
			{
				_selectedWardrobeRegionIndex = nextRegionIndex;
				if (_selectedWardrobeRegionIndex > 0 &&
					_wardrobeSlotFilter == WardrobeSlotFilter.Unassigned)
					_wardrobeSlotFilter = WardrobeSlotFilter.All;
			}
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.BeginHorizontal();
				if (GUILayout.Button("All Visible", GUILayout.Width(80)))
				{
					for (int i = 0; i < _recipeSelected.Length && i < _recipes.Count; i++)
						if (IsRecipeVisible(_recipes[i])) _recipeSelected[i] = true;
				}
				if (GUILayout.Button("None Visible", GUILayout.Width(90)))
				{
					for (int i = 0; i < _recipeSelected.Length && i < _recipes.Count; i++)
						if (IsRecipeVisible(_recipes[i])) _recipeSelected[i] = false;
				}
				GUILayout.FlexibleSpace();
				EditorGUILayout.EndHorizontal();

				EditorGUILayout.Space(4);
				_recipesScroll = EditorGUILayout.BeginScrollView(_recipesScroll, GUILayout.ExpandHeight(true));
				EditorGUILayout.BeginVertical();
				for (int i = 0; i < _recipes.Count; i++)
				{
					var recipe = _recipes[i];
					if (recipe == null) continue;

                 if (!IsRecipeVisible(recipe))
					{
						continue;
					}

					EditorGUILayout.BeginHorizontal();
					_recipeSelected[i] = EditorGUILayout.Toggle(_recipeSelected[i], GUILayout.Width(18));
					if (GUILayout.Button(InspectContent, EditorStyles.miniButton, GUILayout.Width(22), GUILayout.Height(18)))
					{
						UMA.InspectorUtlity.InspectTarget(recipe);
					}
					EditorGUILayout.ObjectField(recipe, typeof(UMAWardrobeRecipe), false);
					string slot = string.IsNullOrEmpty(recipe.wardrobeSlot) ? "<Unassigned>" : recipe.wardrobeSlot;
					GUILayout.Label(slot, GUILayout.Width(160));
					RecipeSlotInspection slotInspection = GetRecipeSlotInspection(recipe);
					GUILayout.Label(BuildRecipeSlotStatus(slotInspection), EditorStyles.miniLabel, GUILayout.Width(160));
                    if (GUILayout.Button("Repair Slots", GUILayout.Width(100), GUILayout.Height(18)))
					{
						WearablePackedSlotRepairWindow.Open(recipe);
					}
					EditorGUILayout.EndHorizontal();
				}
				EditorGUILayout.EndVertical();
				EditorGUILayout.EndScrollView();
				EditorGUILayout.EndVertical();
			}

		private RecipeSlotInspection GetRecipeSlotInspection(UMAWardrobeRecipe recipe)
		{
			if (recipe == null)
			{
				return new RecipeSlotInspection { Error = "Recipe is missing." };
			}

			RecipeSlotInspectionCache cached;
			if (_recipeSlotInspectionCache.TryGetValue(recipe, out cached) &&
				cached != null && ReferenceEquals(cached.RecipeString, recipe.recipeString))
			{
				return cached.Inspection;
			}

			RecipeSlotInspection inspection = InspectPackedRecipeSlots(recipe);
			_recipeSlotInspectionCache[recipe] = new RecipeSlotInspectionCache
			{
				RecipeString = recipe.recipeString,
				Inspection = inspection
			};
			return inspection;
		}

		private static RecipeSlotInspection InspectPackedRecipeSlots(UMAWardrobeRecipe recipe)
		{
			var inspection = new RecipeSlotInspection();
			try
			{
				UMAPackedRecipeBase.UMAPackRecipe packedRecipe = recipe.PackedLoad();
				if (packedRecipe == null)
				{
					inspection.Error = "Packed recipe is missing.";
					return inspection;
				}

				switch (packedRecipe.version)
				{
					case 3:
						InspectVersion3Slots(packedRecipe.slotsV3, inspection);
						break;
					case 2:
						InspectVersion2Slots(packedRecipe.slotsV2, inspection);
						break;
					default:
						InspectVersion1Slots(packedRecipe.packedSlotDataList, inspection);
						break;
				}
			}
			catch (System.Exception exception)
			{
				inspection.Error = exception.GetType().Name + ": " + exception.Message;
			}
			return inspection;
		}

		private static void InspectVersion3Slots(UMAPackedRecipeBase.PackedSlotDataV3[] slots,
			RecipeSlotInspection inspection)
		{
			for (int i = 0; slots != null && i < slots.Length; i++)
			{
				UMAPackedRecipeBase.PackedSlotDataV3 slot = slots[i];
				if (!UMAPackedRecipeBase.UMAPackRecipe.SlotIsValid(slot)) continue;
				inspection.SlotCount++;
				if (!slot.isPlaceholderSlot && !PackedSlotExists(slot.id))
					AddMissingSlot(inspection, slot.id);
			}
		}

		private static void InspectVersion2Slots(UMAPackedRecipeBase.PackedSlotDataV2[] slots,
			RecipeSlotInspection inspection)
		{
			for (int i = 0; slots != null && i < slots.Length; i++)
			{
				UMAPackedRecipeBase.PackedSlotDataV2 slot = slots[i];
				if (!UMAPackedRecipeBase.UMAPackRecipe.SlotIsValid(slot)) continue;
				inspection.SlotCount++;
				if (!PackedSlotExists(slot.id)) AddMissingSlot(inspection, slot.id);
			}
		}

		private static void InspectVersion1Slots(UMAPackedRecipeBase.packedSlotData[] slots,
			RecipeSlotInspection inspection)
		{
			for (int i = 0; slots != null && i < slots.Length; i++)
			{
				UMAPackedRecipeBase.packedSlotData slot = slots[i];
				if (!UMAPackedRecipeBase.UMAPackRecipe.SlotIsValid(slot)) continue;
				inspection.SlotCount++;
				if (!PackedSlotExists(slot.slotID)) AddMissingSlot(inspection, slot.slotID);
			}
		}

		private static bool PackedSlotExists(string slotId)
		{
			UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
			return indexer != null && indexer.HasAsset<SlotDataAsset>(slotId);
		}

		private static void AddMissingSlot(RecipeSlotInspection inspection, string slotId)
		{
			if (!inspection.MissingSlotIds.Contains(slotId)) inspection.MissingSlotIds.Add(slotId);
		}

		private static GUIContent BuildRecipeSlotStatus(RecipeSlotInspection inspection)
		{
			if (inspection == null || !string.IsNullOrEmpty(inspection.Error))
			{
				string error = inspection != null ? inspection.Error : "Inspection failed.";
				return new GUIContent("Warning - invalid recipe", error);
			}
			if (inspection.SlotCount == 0)
			{
				return new GUIContent("Warning - no slots", "The packed recipe has no valid slot entries.");
			}
			if (inspection.MissingSlotIds.Count == 0)
			{
				return new GUIContent("Slots look OK", inspection.SlotCount + " packed slot(s) resolve in the UMA index.");
			}

			string firstMissing = inspection.MissingSlotIds[0];
			string label = inspection.MissingSlotIds.Count == 1
				? "Missing: " + firstMissing
				: "Missing: " + firstMissing + " (+" + (inspection.MissingSlotIds.Count - 1) + ")";
			string tooltip = "Missing SlotDataAsset IDs:\n" + string.Join("\n", inspection.MissingSlotIds.ToArray()) +
				"\n\nOpen Repair Slots to remove or replace stale packed entries.";
			return new GUIContent(label, tooltip);
		}

		private void DrawSlotsColumn()
		{
			EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
			EditorGUILayout.LabelField("Wardrobe Slots (union of slots across compatible races)", EditorStyles.boldLabel);
			if (_slots.Count == 0)
			{
				EditorGUILayout.HelpBox("No wardrobe slots found from compatible races on the selected recipes.", MessageType.Warning);
				EditorGUILayout.EndVertical();
				return;
			}

			_slotsScroll = EditorGUILayout.BeginScrollView(_slotsScroll, GUILayout.ExpandHeight(true));
			for (int i = 0; i < _slots.Count; i++)
			{
				bool isSelected = (_selectedSlotIndex == i);
				bool newSelected = EditorGUILayout.ToggleLeft(_slots[i], isSelected);
				if (newSelected != isSelected)
				{
					_selectedSlotIndex = newSelected ? i : -1;
				}
			}
			EditorGUILayout.EndScrollView();
			EditorGUILayout.EndVertical();
		}

		private bool HasAnyVisibleRecipeChecked()
		{
			for (int i = 0; i < _recipes.Count; i++)
			{
				if (i < _recipeSelected.Length && _recipeSelected[i] && IsRecipeVisible(_recipes[i]))
				{
					return true;
				}
			}
			return false;
		}

		private bool IsRecipeVisible(UMAWardrobeRecipe recipe)
		{
			if (recipe == null)
			{
				return false;
			}

			string selectedWardrobeRegion = GetSelectedWardrobeRegion();
			if (!string.IsNullOrEmpty(selectedWardrobeRegion) &&
				!string.Equals(recipe.wardrobeSlot, selectedWardrobeRegion,
					System.StringComparison.Ordinal)) return false;

			bool isAssigned = WardrobeSlotAssigned(recipe);
			if (_wardrobeSlotFilter == WardrobeSlotFilter.Assigned)
			{
				return isAssigned;
			}

			if (_wardrobeSlotFilter == WardrobeSlotFilter.Unassigned)
			{
				return !isAssigned;
			}

			return true;
		}

		private string GetSelectedWardrobeRegion()
		{
			return _selectedWardrobeRegionIndex > 0 &&
			       _selectedWardrobeRegionIndex <= _wardrobeRegions.Count
				? _wardrobeRegions[_selectedWardrobeRegionIndex - 1]
				: null;
		}

		private string GetSelectedHideSlot()
		{
			return _selectedHideSlotIndex >= 0 && _selectedHideSlotIndex < _hideSlots.Count
				? _hideSlots[_selectedHideSlotIndex]
				: null;
		}

		private string GetSelectedSuppressRegion()
		{
			return _selectedSuppressRegionIndex >= 0 &&
			       _selectedSuppressRegionIndex < _slots.Count
				? _slots[_selectedSuppressRegionIndex]
				: null;
		}

		private void AssignSelectedSlot()
		{
			if (_selectedSlotIndex < 0 || _selectedSlotIndex >= _slots.Count)
			{
				EditorUtility.DisplayDialog("Assign", "Select exactly one wardrobe slot.", "OK");
				return;
			}

			string slot = _slots[_selectedSlotIndex];
			if (string.IsNullOrEmpty(slot))
			{
				EditorUtility.DisplayDialog("Assign", "Selected wardrobe slot is empty.", "OK");
				return;
			}

			int updated = 0;
			for (int i = 0; i < _recipes.Count; i++)
			{
				if (i >= _recipeSelected.Length || !_recipeSelected[i] || !IsRecipeVisible(_recipes[i]))
				{
					continue;
				}
				
				var recipe = _recipes[i];
				if (recipe == null)
				{
					continue;
				}

				if (recipe.wardrobeSlot == slot)
				{
					continue;
				}

				Undo.RecordObject(recipe, "Assign wardrobe slot");
				recipe.wardrobeSlot = slot;
				EditorUtility.SetDirty(recipe);
				updated++;
			}

			if (updated > 0)
			{
				AssetDatabase.SaveAssets();
			}

			EditorUtility.DisplayDialog("Assign", "Updated " + updated + " recipe(s).", "OK");
		}

		internal class WearablePackedSlotRepairWindow : EditorWindow
		{
          private UMATextRecipe _recipe;
			private UMAPackedRecipeBase.UMAPackRecipe _packedRecipe;
			private Vector2 _scroll;

           public static void Open(UMATextRecipe recipe)
			{
				if (recipe == null)
				{
					return;
				}

				var window = CreateInstance<WearablePackedSlotRepairWindow>();
				window.titleContent = new GUIContent("Repair Slots");
				window.minSize = new Vector2(760f, 320f);
				window.Initialize(recipe);
				window.ShowUtility();
				window.Focus();
			}

           private void Initialize(UMATextRecipe recipe)
			{
				_recipe = recipe;
				_packedRecipe = recipe.PackedLoad();
				if (_packedRecipe == null)
				{
					_packedRecipe = new UMAPackedRecipeBase.UMAPackRecipe();
				}
			}

			private void OnGUI()
			{
				if (_recipe == null)
				{
					EditorGUILayout.HelpBox("Recipe is missing.", MessageType.Warning);
					return;
				}

				EditorGUILayout.LabelField("Recipe", _recipe.name);
				EditorGUILayout.Space(4);

				var packedSlots = _packedRecipe != null ? _packedRecipe.slotsV3 : null;
				if (packedSlots == null || packedSlots.Length == 0)
				{
					EditorGUILayout.HelpBox("No PackedSlotDataV3 entries found on this recipe.", MessageType.Info);
					EditorGUILayout.BeginHorizontal();
					GUILayout.FlexibleSpace();
					if (GUILayout.Button("Close", GUILayout.Width(120), GUILayout.Height(24)))
					{
						Close();
					}
					EditorGUILayout.EndHorizontal();
					return;
				}

				EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
				GUILayout.Label("#", EditorStyles.boldLabel, GUILayout.Width(26));
				GUILayout.Label("ID", EditorStyles.boldLabel, GUILayout.Width(220));
				GUILayout.Label("Disabled", EditorStyles.boldLabel, GUILayout.Width(60));
				GUILayout.Label("Placeholder", EditorStyles.boldLabel, GUILayout.Width(80));
				GUILayout.Label("Status", EditorStyles.boldLabel, GUILayout.Width(70));
				GUILayout.Label("Repair", EditorStyles.boldLabel, GUILayout.Width(80));
				EditorGUILayout.EndHorizontal();

				_scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
				for (int i = 0; i < packedSlots.Length; i++)
				{
					var packedSlot = packedSlots[i];
					EditorGUILayout.BeginHorizontal();
					GUILayout.Label(i.ToString(), GUILayout.Width(26));

					if (packedSlot == null)
					{
						GUILayout.Label("<empty>", GUILayout.Width(220));
						using (new EditorGUI.DisabledScope(true))
						{
							EditorGUILayout.Toggle(false, GUILayout.Width(60));
							EditorGUILayout.Toggle(false, GUILayout.Width(80));
							GUILayout.Label("<empty>", GUILayout.Width(70));
							GUILayout.Button("Repair", GUILayout.Width(80));
						}
						EditorGUILayout.EndHorizontal();
						continue;
					}

					packedSlot.id = EditorGUILayout.TextField(packedSlot.id ?? string.Empty, GUILayout.Width(220));
					packedSlot.isDisabled = EditorGUILayout.Toggle(packedSlot.isDisabled, GUILayout.Width(60));
					packedSlot.isPlaceholderSlot = EditorGUILayout.Toggle(packedSlot.isPlaceholderSlot, GUILayout.Width(80));

					bool slotExists = PackedSlotExists(packedSlot.id);
					string status = slotExists ? "<OK>" : "<missing>";
					GUILayout.Label(status, GUILayout.Width(70));

					using (new EditorGUI.DisabledScope(slotExists || string.IsNullOrEmpty(packedSlot.id)))
					{
						if (GUILayout.Button("Repair", GUILayout.Width(80)))
						{
							RepairPackedSlot(packedSlot);
						}
					}

					EditorGUILayout.EndHorizontal();
				}
				EditorGUILayout.EndScrollView();

				EditorGUILayout.Space(8);
				EditorGUILayout.BeginHorizontal();
				GUILayout.FlexibleSpace();
				if (GUILayout.Button("Save", GUILayout.Width(120), GUILayout.Height(24)))
				{
					SavePackedRecipe();
					Close();
				}
				if (GUILayout.Button("Close", GUILayout.Width(120), GUILayout.Height(24)))
				{
					Close();
				}
				EditorGUILayout.EndHorizontal();
			}

			private bool PackedSlotExists(string slotId)
			{
				if (string.IsNullOrEmpty(slotId))
				{
					return false;
				}

				var indexer = UMAAssetIndexer.Instance;
				if (indexer == null)
				{
					return false;
				}

				try
				{
					return indexer.HasAsset<SlotDataAsset>(slotId);
				}
				catch
				{
					return false;
				}
			}

			private void RepairPackedSlot(UMAPackedRecipeBase.PackedSlotDataV3 packedSlot)
			{
				if (packedSlot == null || string.IsNullOrEmpty(packedSlot.id))
				{
					return;
				}

				var indexer = UMAAssetIndexer.Instance;
				if (indexer == null)
				{
					EditorUtility.DisplayDialog("Repair Slots", "UMAAssetIndexer is not available.", "OK");
					return;
				}

               List<string> similar = indexer.FindSimilar<SlotDataAsset>(packedSlot.id, "_slot");
				if (similar == null || similar.Count == 0)
				{
					EditorUtility.DisplayDialog("Repair Slots", "No similar SlotDataAsset names were found for '" + packedSlot.id + "'.", "OK");
					return;
				}

				if (similar.Count == 1)
				{
					packedSlot.id = similar[0];
					SavePackedRecipe();
					return;
				}

				SimilarSlotSelectionWindow.Open(packedSlot.id, similar, selectedId =>
				{
					if (string.IsNullOrEmpty(selectedId))
					{
						return;
					}

					packedSlot.id = selectedId;
					SavePackedRecipe();
					Repaint();
				});
			}

			private void SavePackedRecipe()
			{
				if (_recipe == null || _packedRecipe == null)
				{
					return;
				}

				Undo.RecordObject(_recipe, "Repair packed recipe slots");
				_recipe.PackedSave(_packedRecipe);
				EditorUtility.SetDirty(_recipe);
				AssetDatabase.SaveAssets();
				AssetDatabase.Refresh();
			}
		}

		internal class SimilarSlotSelectionWindow : EditorWindow
		{
			private string _missingId;
			private List<string> _options = new List<string>();
			private Vector2 _scroll;
			private System.Action<string> _onSelected;

			public static void Open(string missingId, List<string> options, System.Action<string> onSelected)
			{
				var window = CreateInstance<SimilarSlotSelectionWindow>();
				window.titleContent = new GUIContent("Select Slot");
				window.minSize = new Vector2(420f, 280f);
				window._missingId = missingId;
				window._options = options != null ? new List<string>(options) : new List<string>();
				window._onSelected = onSelected;
				window.ShowUtility();
				window.Focus();
			}

			private void OnGUI()
			{
				EditorGUILayout.LabelField("Missing Slot ID", _missingId ?? string.Empty);
				EditorGUILayout.Space(4);
				EditorGUILayout.LabelField("Select replacement slot", EditorStyles.boldLabel);
				_scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
				for (int i = 0; i < _options.Count; i++)
				{
					string option = _options[i];
					if (GUILayout.Button(option, GUILayout.Height(22)))
					{
						_onSelected?.Invoke(option);
						Close();
					}
				}
				EditorGUILayout.EndScrollView();

				EditorGUILayout.Space(8);
				EditorGUILayout.BeginHorizontal();
				GUILayout.FlexibleSpace();
				if (GUILayout.Button("Cancel", GUILayout.Width(120), GUILayout.Height(24)))
				{
					Close();
				}
				EditorGUILayout.EndHorizontal();
			}
		}

		internal class AssetValidationResultsWindow : EditorWindow
		{
			private readonly List<AssetValidationIssue> _issues = new List<AssetValidationIssue>();
			private Vector2 _scroll;
			private Object _pendingInspectTarget;
			private int _validatedRecipeCount;
			private int _validatedRecipesOkCount;

          internal static void Open(List<AssetValidationIssue> issues, int validatedRecipeCount, int validatedRecipesOkCount)
			{
				var window = CreateInstance<AssetValidationResultsWindow>();
				window.titleContent = new GUIContent("Asset Validation");
				window.minSize = new Vector2(760f, 360f);
				window._issues.Clear();
				if (issues != null)
				{
					window._issues.AddRange(issues);
				}
               window._validatedRecipeCount = validatedRecipeCount;
				window._validatedRecipesOkCount = validatedRecipesOkCount;
				window.ShowUtility();
				window.Focus();
			}

			private void OnGUI()
			{
				EditorGUILayout.HelpBox("Some assets are outside the specified folder.", MessageType.Warning);
               EditorGUILayout.LabelField("Recipes inspected", _validatedRecipeCount.ToString());
				EditorGUILayout.LabelField("Recipes OK", _validatedRecipesOkCount.ToString());
				EditorGUILayout.Space(4);
				_scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
				for (int i = 0; i < _issues.Count; i++)
				{
					AssetValidationIssue issue = _issues[i];
					if (issue == null)
					{
						continue;
					}

					EditorGUILayout.BeginVertical(EditorStyles.helpBox);
					EditorGUILayout.LabelField("Recipe", issue.RecipeName ?? string.Empty);
					EditorGUILayout.LabelField("Asset", issue.Asset != null ? issue.Asset.name : "<missing>");
					EditorGUILayout.LabelField("Type", issue.AssetType ?? string.Empty);
					EditorGUILayout.LabelField("Location", issue.Location ?? string.Empty, EditorStyles.wordWrappedLabel);
					EditorGUILayout.BeginHorizontal();
                        using (new EditorGUI.DisabledScope(issue.Recipe == null))
						{
							if (GUILayout.Button("Inspect Recipe", GUILayout.Width(120), GUILayout.Height(22)))
							{
								QueueInspect(issue.Recipe);
							}
						}
						using (new EditorGUI.DisabledScope(issue.Asset == null))
						{
                         if (GUILayout.Button("Inspect", GUILayout.Width(100), GUILayout.Height(22)))
							{
								QueueInspect(issue.Asset);
							}
							if (GUILayout.Button("Fix It", GUILayout.Width(100), GUILayout.Height(22)))
							{
								EditorGUIUtility.PingObject(issue.Asset);
							}
						}
                        GUILayout.FlexibleSpace();
					EditorGUILayout.EndHorizontal();
					EditorGUILayout.EndVertical();
				}
				EditorGUILayout.EndScrollView();

				EditorGUILayout.Space(8);
				EditorGUILayout.BeginHorizontal();
					GUILayout.FlexibleSpace();
					if (GUILayout.Button("Close", GUILayout.Width(120), GUILayout.Height(24)))
					{
						Close();
					}
				EditorGUILayout.EndHorizontal();
			}

			private void QueueInspect(Object target)
			{
				if (target == null)
				{
					return;
				}

				_pendingInspectTarget = target;
				EditorApplication.delayCall -= DelayedInspect;
				EditorApplication.delayCall += DelayedInspect;
			}

			private void DelayedInspect()
			{
				EditorApplication.delayCall -= DelayedInspect;
				if (_pendingInspectTarget == null)
				{
					return;
				}

				Object target = _pendingInspectTarget;
				_pendingInspectTarget = null;
				UMA.InspectorUtlity.InspectTarget(target);
			}
		}
	}
}
