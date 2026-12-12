using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UMA.CharacterSystem;

namespace UMA.Editors
{
    [CustomPropertyDrawer(typeof(OverlayColorData),true)]
	#if UNITY_6000_7_OR_NEWER
	[global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
	#endif
	public class OverlayColorDataPropertyDrawer : PropertyDrawer
	{
        // The avatar Inspector owns the commit for its entire color list, not each row.
        private static int deferredApplyDepth;
        internal readonly struct DeferredApplyScope : IDisposable
        {
            internal DeferredApplyScope(bool defer) { deferredApplyDepth++; }
            public void Dispose() { deferredApplyDepth--; }
        }

        private static bool ViewFoldout(bool value, GUIContent label)
        {
            bool changed = GUI.changed;
            bool result = EditorGUILayout.Foldout(value, label, true);
            GUI.changed = changed; // Navigation is not a material edit.
            return result;
        }

        private static void ViewFoldout(SerializedProperty property, string label)
        {
            bool value = ViewFoldout(property.boolValue, new GUIContent(label));
            if (property.boolValue != value) property.boolValue = value;
        }

        private static void ViewProperty(SerializedProperty property)
        {
            bool changed = GUI.changed;
            EditorGUILayout.PropertyField(property);
            GUI.changed = changed;
        }

        private OverlayColorData ResolveColor(SerializedProperty property, DynamicCharacterAvatar avatar)
        {
            // Avoid path splitting, regex and reflection for every avatar color row.
            if (avatar != null && property.propertyPath.StartsWith("characterColors._colors.Array.data[", StringComparison.Ordinal))
            {
                int index = GetArrayIndex(property.propertyPath);
                var colors = avatar.characterColors?._colors;
                if (colors != null && index >= 0 && index < colors.Count) return colors[index];
            }
            return property.GetValue<OverlayColorData>();
        }
		private const string SharedColorTableFoldoutLabel = "select from Shared Color Table";
		private const double SharedColorTableCacheSeconds = 2.0;
		private static bool sharedColorTableFoldout = false;
		private static bool sharedColorTableCacheInitialized = false;
		private static double nextSharedColorTableRefreshTime = 0.0;
		private static SharedColorTable[] cachedSharedColorTables = new SharedColorTable[0];
		private static GUIContent[] cachedSharedColorTableOptions = new GUIContent[0];
		private static readonly Dictionary<string, SharedColorTable> selectedSharedColorTablesByProperty = new Dictionary<string, SharedColorTable>();
		private static GUIStyle opaqueBlackBoxStyle;
		// Left inset of an expanded color's details, measured from the header row so their foldout arrows sit under the
		// color's name rather than under the select check box. Updated on Repaint; used from the next layout pass.
		// One value per header kind (with and without the check box): a single shared value flipped whenever a window
		// with the other kind repainted, moving the details under the mouse and dropping a text field's focus.
		private static readonly float[] detailInset = { 14f, 48f };
		GUIContent Modulate = new GUIContent("Multiplier");
		GUIContent Additive = new GUIContent("Additive");
		GUIContent Channels = new GUIContent("Channel Count");
		readonly GUIContent MoveUpIcon = GetMoveButtonContent("ArrowNavigationUp", "\u25B2", "Move color up");
		readonly GUIContent MoveDownIcon = GetMoveButtonContent("ArrowNavigationDown", "\u25BC", "Move color down");

		private static GUIContent GetMoveButtonContent(string iconName, string fallbackText, string tooltip)
		{
			/*
			GUIContent iconContent = EditorGUIUtility.IconContent(iconName);
			if (iconContent != null && iconContent.image != null)
			{
				iconContent.tooltip = tooltip;
				return iconContent;
			} */

			return new GUIContent(fallbackText, tooltip);
		}

		private static GUIStyle GetOpaqueBlackBoxStyle()
		{
			if (opaqueBlackBoxStyle == null)
			{
				opaqueBlackBoxStyle = new GUIStyle(GUI.skin.box);
				Texture2D blackTexture = Texture2D.blackTexture;
				opaqueBlackBoxStyle.normal.background = blackTexture;
				opaqueBlackBoxStyle.hover.background = blackTexture;
				opaqueBlackBoxStyle.active.background = blackTexture;
				opaqueBlackBoxStyle.focused.background = blackTexture;
				opaqueBlackBoxStyle.onNormal.background = blackTexture;
				opaqueBlackBoxStyle.onHover.background = blackTexture;
				opaqueBlackBoxStyle.onActive.background = blackTexture;
				opaqueBlackBoxStyle.onFocused.background = blackTexture;
			}

			return opaqueBlackBoxStyle;
		}


		public static object GetDeepPropertyValue(object src, string propName)
		{
			if (propName.Contains('.'))
			{
				string[] Split = propName.Split('.');
				string RemainingProperty = propName.Substring(propName.IndexOf('.') + 1);
				return GetDeepPropertyValue(src.GetType().GetProperty(Split[0]).GetValue(src, null), RemainingProperty);
			}
			else
            {
                return src.GetType().GetProperty(propName).GetValue(src, null);
            }
        }

		public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
		{			
			var name = property.FindPropertyRelative("name");
			var mask = property.FindPropertyRelative("channelMask");
			var showSelected = property.FindPropertyRelative("showSelected");


            OverlayColorData ocd = null;
			DynamicCharacterAvatar dca = property.serializedObject.targetObject as DynamicCharacterAvatar;


			EditorGUI.BeginProperty(position, label, property);

			Rect headerRow = EditorGUILayout.BeginHorizontal();
			if (showSelected.boolValue == true)
			{
                var selected = property.FindPropertyRelative("isSelected");
				selected.boolValue = EditorGUILayout.Toggle(selected.boolValue, GUILayout.Width(20), GUILayout.ExpandWidth(false));
				EditorGUILayout.Space(10, false);
            }
			
		    label.text = name.stringValue;
            name.isExpanded = ViewFoldout(name.isExpanded, label);
            if (Event.current.type == EventType.Repaint)
                detailInset[showSelected.boolValue ? 1 : 0] = Mathf.Max(0f, GUILayoutUtility.GetLastRect().x - headerRow.x + EditorStyles.foldout.padding.left);

           if (!name.isExpanded)
            {
                int arrayIndex = GetArrayIndex(property.propertyPath);
				int arraySize = GetArraySize(property.propertyPath, property.serializedObject);
				bool showDisplayColor = property.FindPropertyRelative("showDisplayColor").boolValue;
				if (showDisplayColor)
				{
					SerializedProperty displayColorProp = property.FindPropertyRelative("displayColor");
					Color c = displayColorProp.colorValue;
					Color b = EditorGUILayout.ColorField(c, GUILayout.Width(200));
                    if (b != c)
                    {
                        displayColorProp.colorValue = b;
                    }
                }
				else
				{
					if (mask.arraySize > 0)
					{
						SerializedProperty colProp = mask.GetArrayElementAtIndex(0);

						Color c = colProp.colorValue;
						Color b = EditorGUILayout.ColorField(c, GUILayout.Width(200));
						if (b != c)
						{
							colProp.colorValue = b;
						}
					}
					else
					{
						EditorGUILayout.ColorField(Color.white, GUILayout.Width(120));
					}
				}
               if (dca != null) DrawAvatarTableButton(name.stringValue, dca);
               using (new EditorGUI.DisabledScope(arrayIndex <= 0))
				{
					if (GUILayout.Button(MoveUpIcon, EditorStyles.miniButton, GUILayout.Width(20), GUILayout.Height(18)))
					{
                        GUI.changed = true;
                        property.FindPropertyRelative("moveUpThis").boolValue = true;
					}
				}
				using (new EditorGUI.DisabledScope(arrayIndex < 0 || arrayIndex >= arraySize - 1))
				{
					if (GUILayout.Button(MoveDownIcon, EditorStyles.miniButton, GUILayout.Width(20), GUILayout.Height(18)))
					{
                        GUI.changed = true;
                        property.FindPropertyRelative("moveDownThis").boolValue = true;
					}
				}
                bool delete = GUILayout.Button("X", GUILayout.Width(20));
                if (delete)
                {
                    GUI.changed = true;
                    property.FindPropertyRelative("deleteThis").boolValue = true;
                }
            }
            else if (dca != null) DrawAvatarTableButton(name.stringValue, dca);

            EditorGUILayout.EndHorizontal();
			if (name.isExpanded)
			{
                var additive = property.FindPropertyRelative("channelAdditiveMask");
                var displayColor = property.FindPropertyRelative("displayColor");
                var colorFoldout = property.FindPropertyRelative("colorsExpanded");
                var propertiesFoldout = property.FindPropertyRelative("propertiesExpanded");
                ocd = ResolveColor(property, dca);
				EditorGUILayout.BeginHorizontal();
				GUILayout.Space(detailInset[showSelected.boolValue ? 1 : 0]);
				EditorGUILayout.BeginVertical(GetOpaqueBlackBoxStyle());
				bool appliedSharedColor = DrawSharedColorTableSelector(property, ocd, dca);
				if (appliedSharedColor)
				{
					ocd = property.GetValue<OverlayColorData>();
					name = property.FindPropertyRelative("name");
					mask = property.FindPropertyRelative("channelMask");
					additive = property.FindPropertyRelative("channelAdditiveMask");
					displayColor = property.FindPropertyRelative("displayColor");
					colorFoldout = property.FindPropertyRelative("colorsExpanded");
					propertiesFoldout = property.FindPropertyRelative("propertiesExpanded");
				}
                EditorGUILayout.LabelField("Overlay Color Data", EditorStyles.boldLabel);
                EditorGUILayout.PropertyField(property.FindPropertyRelative("name"));
                ViewProperty(property.FindPropertyRelative("isBaseColor"));
                ViewProperty(property.FindPropertyRelative("showDisplayColor"));
				
                var displayFoldout = property.FindPropertyRelative("showSelectFromFoldout");
                ViewFoldout(displayFoldout, "Display Color");
				if (displayFoldout.boolValue)
				{
					EditorGUILayout.HelpBox("This color is used for display purposes in user editors and does not affect the actual colors used in the character. It can be useful to set this to the approximate color that will be shown after combining onto the layers.", MessageType.Info);
                	EditorGUILayout.PropertyField(displayColor);
					using (new EditorGUI.DisabledScope(mask.arraySize == 0))
					{
						if (GUILayout.Button(new GUIContent("Use Display Color As Multiplier", "Sets the first channel's multiplier to the display color. For a color that also sets shader parameters: overlays that are colored by the multiplier (brows, stubble) then get the same color, and materials with Parameters Replace Color Multiplier on are not tinted twice.")))
						{
							SerializedProperty first = mask.GetArrayElementAtIndex(0);
							Color shown = displayColor.colorValue;
							first.colorValue = new Color(shown.r, shown.g, shown.b, first.colorValue.a);
						}
					}
				}
				if (ocd != null)
				{
					int ChannelCount = EditorGUILayout.IntSlider(Channels, ocd.channelCount, 0, 16);
					if (ChannelCount != ocd.channelCount)
					{
                        property.serializedObject.ApplyModifiedProperties();
                        Undo.RecordObject(property.serializedObject.targetObject, "Change Color Channels");
						ocd.SetChannels(ChannelCount);
                        property.serializedObject.Update();
						if (dca != null)
						{
							EditorUtility.SetDirty(dca);
						}
					}
				}

				SerializedProperty showAdvancedProperty = property.FindPropertyRelative("showAdvanced");
                ViewProperty(showAdvancedProperty);
				//showAdvanced = EditorGUILayout.Toggle("Show Extended Ranges", showAdvanced);

				GUILayout.Space(5);


				GUILayout.BeginHorizontal();
                GUILayout.Space(10);
                ViewFoldout(colorFoldout, "Colors");
				GUILayout.EndHorizontal();

                if (colorFoldout.boolValue)
				{
                    GUIHelper.BeginVerticalPadded(10, new Color(0.65f, 0.675f, 1f));
                    for (int i = 0; i < mask.arraySize; i++)
					{
						if (showAdvancedProperty.boolValue)
						{
							var channelMask = mask.GetArrayElementAtIndex(i);
							var channelColor = ToVector4(channelMask.colorValue);
							var newchannelColor = EditorGUILayout.Vector4Field("Multiplier (" + i + ")", channelColor);
							if (channelColor != newchannelColor)
							{
								channelMask.colorValue = ToColor(newchannelColor);
							}

							var AdditiveMask = additive.GetArrayElementAtIndex(i);
							var AdditiveColor = ToVector4(AdditiveMask.colorValue);
							var newAdditiveColor = EditorGUILayout.Vector4Field("Additive (" + i + ")", AdditiveColor);
							if (newAdditiveColor != AdditiveColor)
							{
								AdditiveMask.colorValue = ToColor(newAdditiveColor);
							}
						}
						else
						{
                            EditorGUILayout.BeginHorizontal();
                            EditorGUILayout.LabelField($"Tex {i}", EditorStyles.miniLabel,GUILayout.Width(50));
                            Modulate.text = "";
							EditorGUILayout.LabelField("Mult", EditorStyles.miniLabel, GUILayout.Width(40));
                            EditorGUILayout.PropertyField(mask.GetArrayElementAtIndex(i),Modulate,GUILayout.MinWidth(50));
							Additive.text = "";
							GUILayout.FlexibleSpace();
							EditorGUILayout.LabelField("Add", EditorStyles.miniLabel, GUILayout.Width(40));
                            EditorGUILayout.PropertyField(additive.GetArrayElementAtIndex(i), Additive, GUILayout.MinWidth(50));
							EditorGUILayout.EndHorizontal();
                        }
						//GUILayout.Space(5);
					}
					if (GUILayout.Button("Reset all colors to defaults"))
					{
                        GUI.changed = true;
						if (ocd != null)
						{
							for (int i = 0; i < mask.arraySize; i++)
							{
                                var channelMask = mask.GetArrayElementAtIndex(i);
                                channelMask.colorValue = new Color(1, 1, 1, 1);

                                var AdditiveMask = additive.GetArrayElementAtIndex(i);
								AdditiveMask.colorValue = new Color(0, 0, 0, 0);
                            }

                            if (dca != null)
							{
								EditorUtility.SetDirty(dca);
								AssetDatabase.SaveAssets();
							}
						}
                    }
                    GUIHelper.EndVerticalPadded(3);
                }

                GUILayout.BeginHorizontal();
                GUILayout.Space(10);
                ViewFoldout(propertiesFoldout, "Color Parameters");
				GUILayout.EndHorizontal();
				if (propertiesFoldout.boolValue)
				{
					if (ocd != null)
					{
						if (ocd.PropertyBlock != null)
						{
							if (UMAMaterialPropertyBlockDrawer.OnGUI(ocd.PropertyBlock))
							{
                                GUI.changed = true;
								if (dca != null)
								{
									EditorUtility.SetDirty(dca);
									AssetDatabase.SaveAssets();
								}
							}
						}
						else
						{
							if (GUILayout.Button("Add Properties Block"))
							{
                                GUI.changed = true;
								ocd.PropertyBlock = new UMAMaterialPropertyBlock();
								EditorUtility.SetDirty(dca);
								AssetDatabase.SaveAssets();
								//property.serializedObject.Update();
							}
						}
					}
				}
				EditorGUILayout.EndVertical();
				EditorGUILayout.EndHorizontal();
            }
			Rect separatorRect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none, GUILayout.ExpandWidth(true), GUILayout.Height(2));
			EditorGUI.DrawRect(separatorRect, Color.black);
            if (deferredApplyDepth == 0 && property.serializedObject.hasModifiedProperties)
                property.serializedObject.ApplyModifiedProperties();
            EditorGUI.EndProperty();
		}
		public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
		{
			return -2f;
		}

		private bool DrawSharedColorTableSelector(SerializedProperty property, OverlayColorData currentOverlayColorData, DynamicCharacterAvatar dca)
		{
            sharedColorTableFoldout = ViewFoldout(sharedColorTableFoldout, new GUIContent(SharedColorTableFoldoutLabel));
			if (!sharedColorTableFoldout)
			{
				return false;
			}

			EditorGUILayout.BeginVertical(EditorStyles.helpBox);
			RefreshSharedColorTableCacheIfNeeded(false);
			string sharedColorName = property.FindPropertyRelative("name")?.stringValue ??
				currentOverlayColorData?.name ?? string.Empty;
			GetVisibleSharedColorTables(sharedColorName, dca != null, dca?.activeRace?.data,
				out SharedColorTable[] visibleSharedColorTables,
				out GUIContent[] visibleSharedColorTableOptions);

			if (visibleSharedColorTables.Length == 0)
			{
				string message = cachedSharedColorTables.Length == 0
					? "No SharedColorTable assets were found in the project."
					: $"No SharedColorTable assets match shared color '{sharedColorName}', and no generic tables were found.";
				EditorGUILayout.HelpBox(message, MessageType.Info);
				EditorGUILayout.EndVertical();
				return false;
			}

			string propertyKey = GetPropertyStateKey(property);
			selectedSharedColorTablesByProperty.TryGetValue(propertyKey, out SharedColorTable selectedTable);
			int selectedTableIndex = GetSharedColorTableIndex(selectedTable, visibleSharedColorTables);
			if (selectedTableIndex < 0)
			{
				selectedTableIndex = 0;
				selectedSharedColorTablesByProperty[propertyKey] = visibleSharedColorTables[selectedTableIndex];
			}

			GUILayout.BeginHorizontal();
			bool viewChanged = GUI.changed;
			EditorGUI.BeginChangeCheck();
			int newSelectedTableIndex = EditorGUILayout.Popup(new GUIContent("Shared Color Table"),
				selectedTableIndex, visibleSharedColorTableOptions);
			if (EditorGUI.EndChangeCheck())
			{
				selectedTableIndex = newSelectedTableIndex;
				selectedSharedColorTablesByProperty[propertyKey] = visibleSharedColorTables[selectedTableIndex];
			}
            GUI.changed = viewChanged;
			if (GUILayout.Button("Inspect", EditorStyles.miniButton, GUILayout.Width(64)))
			{
				SharedColorTable tableToInspect = visibleSharedColorTables[selectedTableIndex];
				EditorApplication.delayCall += () => InspectorUtlity.InspectTarget(tableToInspect);
			}
			GUILayout.EndHorizontal();

			selectedTable = visibleSharedColorTables[selectedTableIndex];
			if (selectedTable == null || selectedTable.colors == null || selectedTable.colors.Length == 0)
			{
				EditorGUILayout.HelpBox("The selected SharedColorTable has no shared colors.", MessageType.Info);
				EditorGUILayout.EndVertical();
				return false;
			}

			bool appliedSharedColor = false;
			for (int colorIndex = 0; colorIndex < selectedTable.colors.Length; colorIndex++)
			{
				OverlayColorData sharedColor = selectedTable.colors[colorIndex];
				if (sharedColor == null)
				{
					continue;
				}

				EditorGUILayout.BeginHorizontal();
				using (new EditorGUI.DisabledScope(true))
				{
					EditorGUILayout.ColorField(GUIContent.none, sharedColor.displayColor, false, true, false, GUILayout.Width(72));
				}
				EditorGUILayout.LabelField(GetSharedColorName(sharedColor, colorIndex), GUILayout.MinWidth(120));

				using (new EditorGUI.DisabledScope(ReferenceEquals(currentOverlayColorData, sharedColor)))
				{
					if (GUILayout.Button("Select", EditorStyles.miniButton, GUILayout.Width(56)))
					{
						appliedSharedColor = ApplySharedColor(property, currentOverlayColorData, sharedColor, dca);
                        if (appliedSharedColor) GUI.changed = true;
						currentOverlayColorData = property.GetValue<OverlayColorData>();
					}
				}
				EditorGUILayout.EndHorizontal();
			}

			EditorGUILayout.EndVertical();
			return appliedSharedColor;
		}

		private bool ApplySharedColor(SerializedProperty property, OverlayColorData currentOverlayColorData, OverlayColorData sharedColor, DynamicCharacterAvatar dca)
		{
			if (sharedColor == null)
			{
				return false;
			}

			OverlayColorData targetOverlayColorData = currentOverlayColorData ?? property.GetValue<OverlayColorData>();
			if (ReferenceEquals(targetOverlayColorData, sharedColor))
			{
				return false;
			}

			UnityEngine.Object targetObject = property.serializedObject.targetObject;
			if (targetObject != null)
			{
				Undo.RecordObject(targetObject, "Select Shared Color");
			}

			if (targetOverlayColorData != null)
			{
				targetOverlayColorData.AssignFrom(sharedColor,false, false);
				targetOverlayColorData.showDisplayColor = sharedColor.showDisplayColor;
			}
			else if (!property.SetValue(sharedColor.Clone()))
			{
				return false;
			}

			if (targetObject != null)
			{
				EditorUtility.SetDirty(targetObject);
			}

			if (dca != null && dca != targetObject)
			{
				EditorUtility.SetDirty(dca);
			}

			property.serializedObject.Update();
			return true;
		}

        /// <summary>
        /// "Table" on an avatar's color row: opens the color table that row's palette comes from in its own locked
        /// Inspector, keeping the avatar selected, as the Standard view's Table button does. The row is connected to
        /// the table for Live color updates.
        /// </summary>
        private static void DrawAvatarTableButton(string sharedColorName, DynamicCharacterAvatar dca)
        {
            SharedColorTable table = FindAvatarColorTable(sharedColorName, dca.activeRace?.data);
            using (new EditorGUI.DisabledScope(table == null))
            {
                var content = new GUIContent("Table", table != null ? "Edit the shared color table " + table.name : "No shared color table matches this color");
                bool changed = GUI.changed;
                if (GUILayout.Button(content, GUILayout.Width(48)))
                {
                    SharedColorTable tableToEdit = table;
                    SharedColorLiveUpdate.instance.Connect(tableToEdit, dca, sharedColorName);
                    EditorApplication.delayCall += () => InspectorUtlity.InspectTarget(tableToEdit, true);
                }
                GUI.changed = changed; // Opening a window is not an edit of the avatar's colors.
            }
        }

        internal static SharedColorTable FindAvatarColorTable(string sharedColorName, RaceData race)
        {
            var raceTable = FindRaceColorTable(sharedColorName, race);
            return raceTable != null ? raceTable : FindStandardColorTable(sharedColorName);
        }

        internal static SharedColorTable FindRaceColorTable(string sharedColorName, RaceData race)
        {
            return race != null ? race.GetColorTable(sharedColorName) : null;
        }

        internal static SharedColorTable FindStandardColorTable(string sharedColorName)
        {
            RefreshSharedColorTableCacheIfNeeded(false);
            return FindStandardColorTable(sharedColorName, cachedSharedColorTables);
        }

        internal static SharedColorTable FindStandardColorTable(string sharedColorName, IEnumerable<SharedColorTable> tables)
        {
            SharedColorTable fallback = null;
            SharedColorTable additionalMatch = null;
            foreach (var table in tables)
            {
                if (table == null) continue;
                if (table.name == sharedColorName + "Colors") return table;
                if (additionalMatch == null && MatchesAdditionalSharedColor(table, sharedColorName)) additionalMatch = table;
                if (table.name == "DefaultColors" && fallback == null) fallback = table;
            }
            return additionalMatch != null ? additionalMatch : fallback;
        }

        private static bool MatchesAdditionalSharedColor(SharedColorTable table, string sharedColorName)
        {
            if (string.IsNullOrWhiteSpace(sharedColorName) || table.AlsoAppliesTo == null) return false;
            return Array.Exists(table.AlsoAppliesTo, name =>
                string.Equals(name, sharedColorName, StringComparison.Ordinal));
        }

		private static void RefreshSharedColorTableCacheIfNeeded(bool force)
		{
			if (!force && sharedColorTableCacheInitialized && EditorApplication.timeSinceStartup < nextSharedColorTableRefreshTime)
			{
				return;
			}

			string[] sharedColorTableGuids = AssetDatabase.FindAssets("t:SharedColorTable");
			List<SharedColorTable> sharedColorTables = new List<SharedColorTable>(sharedColorTableGuids.Length);
			for (int guidIndex = 0; guidIndex < sharedColorTableGuids.Length; guidIndex++)
			{
				string sharedColorTablePath = AssetDatabase.GUIDToAssetPath(sharedColorTableGuids[guidIndex]);
				SharedColorTable sharedColorTable = AssetDatabase.LoadAssetAtPath<SharedColorTable>(sharedColorTablePath);
				if (sharedColorTable != null)
				{
					sharedColorTables.Add(sharedColorTable);
				}
			}

			sharedColorTables.Sort(CompareSharedColorTables);
			cachedSharedColorTables = sharedColorTables.ToArray();
			cachedSharedColorTableOptions = new GUIContent[cachedSharedColorTables.Length];
			for (int tableIndex = 0; tableIndex < cachedSharedColorTables.Length; tableIndex++)
			{
				SharedColorTable sharedColorTable = cachedSharedColorTables[tableIndex];
				cachedSharedColorTableOptions[tableIndex] = new GUIContent(GetSharedColorTableMenuName(sharedColorTable), AssetDatabase.GetAssetPath(sharedColorTable));
			}

			sharedColorTableCacheInitialized = true;
			nextSharedColorTableRefreshTime = EditorApplication.timeSinceStartup + SharedColorTableCacheSeconds;
		}

		private static void GetVisibleSharedColorTables(string sharedColorName, bool filterBySharedColorName, RaceData race,
			out SharedColorTable[] visibleTables, out GUIContent[] visibleOptions)
		{
            var raceTable = FindRaceColorTable(sharedColorName, race);
            if (raceTable != null)
            {
                visibleTables = new[] { raceTable };
                visibleOptions = new[] { new GUIContent(GetSharedColorTableMenuName(raceTable), AssetDatabase.GetAssetPath(raceTable)) };
                return;
            }
			if (!filterBySharedColorName)
			{
				visibleTables = cachedSharedColorTables;
				visibleOptions = cachedSharedColorTableOptions;
				return;
			}

			var tables = new List<SharedColorTable>();
			var options = new List<GUIContent>();
			for (int tableIndex = 0; tableIndex < cachedSharedColorTables.Length; tableIndex++)
			{
				SharedColorTable table = cachedSharedColorTables[tableIndex];
				if (!IsSharedColorTableCompatible(table, sharedColorName)) continue;
				tables.Add(table);
				options.Add(cachedSharedColorTableOptions[tableIndex]);
			}
			visibleTables = tables.ToArray();
			visibleOptions = options.ToArray();
		}

		internal static bool IsSharedColorTableCompatible(SharedColorTable table, string sharedColorName)
		{
			if (table == null) return false;
			string tableSharedColorName = table.sharedColorName;
			if (string.IsNullOrWhiteSpace(tableSharedColorName)) return true;
			return string.Equals(tableSharedColorName, sharedColorName ?? string.Empty,
				StringComparison.Ordinal) || MatchesAdditionalSharedColor(table, sharedColorName);
		}

		private static int CompareSharedColorTables(SharedColorTable leftTable, SharedColorTable rightTable)
		{
			int nameComparison = string.Compare(GetSharedColorTableMenuName(leftTable), GetSharedColorTableMenuName(rightTable), StringComparison.OrdinalIgnoreCase);
			if (nameComparison != 0)
			{
				return nameComparison;
			}

			return string.Compare(AssetDatabase.GetAssetPath(leftTable), AssetDatabase.GetAssetPath(rightTable), StringComparison.OrdinalIgnoreCase);
		}

		private static int GetSharedColorTableIndex(SharedColorTable sharedColorTable,
			SharedColorTable[] sharedColorTables)
		{
			for (int tableIndex = 0; tableIndex < sharedColorTables.Length; tableIndex++)
			{
				if (sharedColorTables[tableIndex] == sharedColorTable)
				{
					return tableIndex;
				}
			}

			return -1;
		}

		private static string GetSharedColorTableMenuName(SharedColorTable sharedColorTable)
		{
			if (sharedColorTable == null)
			{
				return "Missing Shared Color Table";
			}

			string sharedColorName = !string.IsNullOrEmpty(sharedColorTable.sharedColorName) ? sharedColorTable.sharedColorName : sharedColorTable.name;
			if (string.IsNullOrEmpty(sharedColorName))
			{
				sharedColorName = "Unnamed Shared Color Table";
			}

			if (!string.IsNullOrEmpty(sharedColorTable.name) && !string.Equals(sharedColorName, sharedColorTable.name, StringComparison.Ordinal))
			{
				return sharedColorName + " (" + sharedColorTable.name + ")";
			}

			return sharedColorName;
		}

		private static string GetSharedColorName(OverlayColorData sharedColor, int colorIndex)
		{
			if (sharedColor == null || string.IsNullOrEmpty(sharedColor.name))
			{
				return "Color " + colorIndex;
			}

			return sharedColor.name;
		}

		private static string GetPropertyStateKey(SerializedProperty property)
		{
			UnityEngine.Object targetObject = property.serializedObject.targetObject;
			string entityID = targetObject != null ? targetObject.GetUmaObjectId().ToString() : "null";
			return entityID + ":" + property.propertyPath;
		}


		private Color ToColor(Vector4 colorVector)
		{
			return new Color(colorVector.x, colorVector.y, colorVector.z, colorVector.w);
		}

		private Vector4 ToVector4(Color color)
		{
			return new Vector4(color.r, color.g, color.b, color.a);
		}

		private int GetArrayIndex(string propertyPath)
		{
			int lastOpenBracket = propertyPath.LastIndexOf('[');
			int lastCloseBracket = propertyPath.LastIndexOf(']');
			if (lastOpenBracket < 0 || lastCloseBracket <= lastOpenBracket)
			{
				return -1;
			}

			string indexText = propertyPath.Substring(lastOpenBracket + 1, lastCloseBracket - lastOpenBracket - 1);
			return int.TryParse(indexText, out int index) ? index : -1;
		}

		private int GetArraySize(string propertyPath, SerializedObject serializedObject)
		{
			int arrayMarkerIndex = propertyPath.IndexOf(".Array.data[");
			if (arrayMarkerIndex < 0)
			{
				return 0;
			}

			string arrayPath = propertyPath.Substring(0, arrayMarkerIndex);
			SerializedProperty arrayProperty = serializedObject.FindProperty(arrayPath);
			return arrayProperty != null ? arrayProperty.arraySize : 0;
		}

    }
	public class PropertyDrawerUtility
	{
		public static OverlayColorData GetOverlayDataAsset(System.Reflection.FieldInfo fieldInfo, SerializedProperty property)
		{ 
			DynamicCharacterAvatar dca = property.serializedObject.targetObject as DynamicCharacterAvatar;
			return new OverlayColorData();

		}
	}
}
