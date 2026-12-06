#if UMA_ADDRESSABLES
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using AsyncOp = UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle<System.Collections.Generic.IList<UnityEngine.Object>>;
#endif

#if UNITY_EDITOR
#if UMA_ADDRESSABLES
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UMA;
using UnityEngine.Profiling;
using System.Collections.Generic;
using UnityEditor;
using UMA.CharacterSystem;
using UnityEngine;
using System;
using System.Text;
#endif
#endif


namespace UMA
{
    public class UMAAddressablesSupport
    {
        public const string SharedGroupName = "UMA_SharedItems";
        public string umaBaseName = "UMA_Base";

        /// <summary>
        /// Address prefix of the entries the group generator adds for assets that several UMA
        /// entries share (see UMASettings.addrShareDependencies). They have no labels and are
        /// loaded by Addressables only as dependencies, so the Global Library must keep treating
        /// them as ordinary (non-addressable) items.
        /// </summary>
        public const string SharedDependencyAddressPrefix = AssetItem.AddressableFolder + "SharedDependency/";

        public static bool IsSharedDependencyEntry(AddressableAssetEntry entry)
        {
            return entry != null && entry.address != null &&
                   entry.address.StartsWith(SharedDependencyAddressPrefix, StringComparison.Ordinal);
        }

#if UMA_ADDRESSABLES
        Dictionary<UMAObjectId, List<UMATextRecipe>> SlotTracker = new Dictionary<UMAObjectId, List<UMATextRecipe>>();
        Dictionary<UMAObjectId, List<UMATextRecipe>> OverlayTracker = new Dictionary<UMAObjectId, List<UMATextRecipe>>();
        Dictionary<UMAObjectId, List<UMATextRecipe>> TextureTracker = new Dictionary<UMAObjectId, List<UMATextRecipe>>();
        Dictionary<UMAObjectId, AddressableAssetGroup> GroupTracker = new Dictionary<UMAObjectId, AddressableAssetGroup>();
        Dictionary<UMAObjectId, string> AddressLookup = new Dictionary<UMAObjectId, string>();

        private AddressableAssetSettings _AddressableSettings;
        private static readonly UMAAddressablesSupport addressablesSupport = new UMAAddressablesSupport();

        public static UMAAddressablesSupport Instance
        {
            get
            {
                return addressablesSupport;
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// Saves the Addressables settings, groups and group schemas that have unsaved changes, and nothing
        /// else. Generating groups changes these assets; UMAAssetIndexer.ForceSave saves only the Global
        /// Library, so the generators call this to write the groups.
        /// </summary>
        public static void SaveAddressablesSettings()
        {
            AddressableAssetSettings settings = AddressableUtility.AddressableSettings;
            if (settings == null)
            {
                return;
            }
            foreach (AddressableAssetGroup group in settings.groups)
            {
                if (group == null)
                {
                    continue;
                }
                foreach (AddressableAssetGroupSchema schema in group.Schemas)
                {
                    if (schema != null)
                    {
                        AssetDatabase.SaveAssetIfDirty(schema);
                    }
                }
                AssetDatabase.SaveAssetIfDirty(group);
            }
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        /// <summary>
        /// Removes the assent entry, if it exists
        /// </summary>
        /// <param name="ai"></param>
        private void ClearAddressableAssetEntry(AssetItem ai)
        {
            AddressableAssetEntry ae = AddressableUtility.GetAddressableAssetEntry(ai._Guid, out AddressableAssetGroup group);
            if (group != null)
            {
                group.RemoveAssetEntry(ae);
            }
        }

        public bool IsUMAGroup(string GroupName)
        {
            if (GroupName.StartsWith("UMA_")) return true;
            if (GroupName.StartsWith("UTR_")) return true;
            if (GroupName.StartsWith("UWR_")) return true;
            return false;
        }

        public void CleanupAddressables(bool OnlyEmpty = false, bool RemoveFlags = false)
        {
            CleanupAddressables(OnlyEmpty, RemoveFlags, null);
        }

        /// <summary>
        /// Deletes the UMA groups, except retainedGroup. A generator passes the group it rebuilds in
        /// place, so that group's asset and schema GUIDs do not change on every generation.
        /// </summary>
        internal void CleanupAddressables(bool OnlyEmpty, bool RemoveFlags, AddressableAssetGroup retainedGroup) //VES added
        {
            if (AddressableUtility.AddressableSettings == null)
            {
                EditorUtility.DisplayDialog("Warning", "Addressable Asset Settings not found", "OK");
                return;
            }
            List<AddressableAssetGroup> GroupsToDelete = new List<AddressableAssetGroup>();

            foreach (var group in AddressableUtility.AddressableSettings.groups)
            {
                if (group == null || group == retainedGroup) continue; //VES added

                if (IsUMAGroup(group.name))
                {
                    if (OnlyEmpty)
                    {
                        if (group.entries.Count > 0) continue;
                    }
                    GroupsToDelete.Add(group);
                }
            }

            float pos = 0.0f;
            float inc = 1.0f / GroupsToDelete.Count;

            foreach (AddressableAssetGroup group in GroupsToDelete)
            {
                int iPos = Mathf.CeilToInt(pos);

                EditorUtility.DisplayProgressBar("Cleanup", "Removing " + group.Name, iPos);
                AddressableUtility.AddressableSettings.RemoveGroup(group);
                pos += inc;
            }

            if (RemoveFlags)
            {
                UMAAssetIndexer.Instance.ClearAddressableFlags();
            }
            EditorUtility.ClearProgressBar();
        }

        private void GenerateLookups(List<AssetItem> wardrobe)
        {
            float pos = 0.0f;
            float inc = 1.0f / wardrobe.Count;

            // Get the slots, overlays, textures.
            // calculate the number of references for each of them.
            // Map the usage 
            foreach (AssetItem recipeItem in wardrobe)
            {
                UMATextRecipe uwr = recipeItem.Item as UMATextRecipe;
                int iPos = Mathf.CeilToInt(pos);
                EditorUtility.DisplayProgressBar("Generating", "Calculating Usage: " + uwr.name, iPos);

                // todo: cache this
                UMAData.UMARecipe ur = UMAAssetIndexer.Instance.GetRecipe(uwr);

                if (ur.slotDataList == null) continue;

                foreach (SlotData sd in ur.slotDataList)
                {
                    if (sd == null) continue;

                    AssetItem ai = UMAAssetIndexer.Instance.GetAssetItem<SlotDataAsset>(sd.slotName);

                    if (ai != null && ai.IsAlwaysLoaded == false)
                    {
                        // is this a utility slot? if so, we need to not delete it as an orphan. 
                        if (sd.asset.isUtilitySlot)
                        {
                            ai.IsAlwaysLoaded = true;
                        }
                    }

                    //if (!(ai != null && ai.IsAlwaysLoaded))
                    //{
                    //AddToTracker = false;
                    //}
                    //else
                    //{
                    UMAObjectId slotInstance = sd.asset.GetUmaObjectId();

                    if (!SlotTracker.ContainsKey(slotInstance))
                    {
                        ai.IsAddressable = true;
                        SlotTracker.Add(slotInstance, new List<UMATextRecipe>());
                    }
                    SlotTracker[slotInstance].Add(uwr);
                    if (!AddressLookup.ContainsKey(slotInstance))
                    {
                        AddressLookup.Add(slotInstance, "Slt-" + sd.slotName);
                    }
                    //}

                    List<OverlayData> odList = sd.GetOverlayList();

                    foreach (OverlayData od in odList)
                    {
                        if (od == null) continue;


                        /* = GetAssetItem<OverlayDataAsset>(od.overlayName);

                        if (ai != null && ai.IsAlwaysLoaded)
                        {
                            continue;
                        }*/

                        UMAObjectId OverlayInstance = od.asset.GetUmaObjectId();

                        if (!OverlayTracker.ContainsKey(OverlayInstance))
                        {
                            OverlayTracker.Add(OverlayInstance, new List<UMATextRecipe>());
                        }
                        OverlayTracker[OverlayInstance].Add(uwr);
                        if (!AddressLookup.ContainsKey(OverlayInstance))
                        {
                            ai.IsAddressable = true;
                            AddressLookup.Add(OverlayInstance, "Ovl-" + od.overlayName);
                        }
                        foreach (Texture tx in od.textureArray)
                        {
                            if (tx == null) continue;
                            UMAObjectId TextureID = tx.GetUmaObjectId();
                            if (!TextureTracker.ContainsKey(TextureID))
                            {
                                TextureTracker.Add(TextureID, new List<UMATextRecipe>());
                            }
                            TextureTracker[TextureID].Add(uwr);
                            if (!AddressLookup.ContainsKey(TextureID))
                            {
                                AddressLookup.Add(TextureID, "Tex-" + tx.name);
                            }
                        }
                    }
                }
                pos += inc;
            }
        }

        /*
        public void AssignLabel(AssetItem ai, string Label)
        {
            AddressableAssetEntry ae = AddressableUtility.GetAddressableAssetEntry(ai._Path);
            if (ae != null)
            {
                if (ae.labels.Contains(Label)) return;
                ae.SetLabel(Label, true, true, true);
            }
        } */

        public void AddItemToSharedGroup(string GUID, string Address, List<string> labels, AddressableAssetGroup sharedGroup)
        {
            AddressableAssetEntry ae = AddressableUtility.AddressableSettings.CreateOrMoveEntry(GUID, sharedGroup, false, false);
            ae.SetAddress(Address);
            ae.SetLabel(umaBaseName, true, true, true);
            foreach (string s in labels)
            {
                ae.SetLabel(s, true, true, true);
            }
        }

        private void AddAddressableAssets(Dictionary<UMAObjectId, List<UMATextRecipe>> tracker, AddressableAssetGroup sharedGroup)
        {
            float pos = 0.0f;
            float inc = 1.0f / tracker.Keys.Count;

            // Go through the each item, and add them to the groups (denoted by the list of recipes).
            // if an item is in 1 group, then it goes in that group.
            // if it's in more than 1 group, then it goes into the shared group.
            // if it's not in any group... not sure how we got there, but it does nothing.
            foreach (KeyValuePair<UMAObjectId, List<UMATextRecipe>> kp in tracker)
            {
                try
                {
                    int iPos = Mathf.CeilToInt(pos);
                    pos += inc;
                    bool found = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(kp.Key.ToEntityId(), out string GUID, out long localid);

                    if (found)
                    {
                        EditorUtility.DisplayProgressBar("Generating", "Adding Asset " + GUID, iPos);
                        AddressableAssetEntry ae = null;

                        switch (kp.Value.Count)
                        {
                            case 0:
                                Debug.LogWarning("Warning: No wardrobe found for item: " + kp.Key);
                                continue;
                            case 1:
                                ae = AddressableUtility.AddressableSettings.CreateOrMoveEntry(GUID, GroupTracker[kp.Value[0].GetUmaObjectId()], false, false);
                                break;
                            default:
                                ae = AddressableUtility.AddressableSettings.CreateOrMoveEntry(GUID, sharedGroup, false, false);
                                break;
                        }

                        // modify ae here as needed...
                        ae.SetAddress(AddressLookup[kp.Key]);
                        AssetReference ar = new AssetReference(ae.guid);
                        ae.SetLabel(umaBaseName, true, true, true);
                        // get the name here
                        foreach (UMATextRecipe uwr in kp.Value)
                        {
                            ae.SetLabel(UMAAssetIndexer.Instance.GetLabel(uwr), true, true, true);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                }
            }
        }

        private void GenerateCollectionLabels()
        {
            //**********************************************************************************************
            //* Add Wardrobe Collections
            //**********************************************************************************************
            Type theType = UMAAssetIndexer.Instance.GetIndexedType(typeof(UMAWardrobeCollection));
            var wardrobecollections = UMAAssetIndexer.Instance.GetAssetDictionary(theType).Values;

            foreach (AssetItem ai in wardrobecollections)
            {
                UMAWardrobeCollection uwc = ai.Item as UMAWardrobeCollection;
                string Label = uwc.name;

                HashSet<string> collectionRecipes = new HashSet<string>();

                foreach (var recipeName in uwc.arbitraryRecipes)
                {
                    AddCollectionRecipe(uwc, recipeName);
                }
                foreach (var ws in uwc.wardrobeCollection.sets)
                {
                    foreach (var wsettings in ws.wardrobeSet)
                    {
                        string recipeName = wsettings.recipe;
                        AddCollectionRecipe(uwc, recipeName);
                    }
                }
            }
        }

        private void AddCollectionRecipe(UMAWardrobeCollection uwc, string recipeName)
        {
            if (string.IsNullOrEmpty(recipeName))
                return;

            AssetItem recipeAsset = UMAAssetIndexer.Instance.GetAssetItem<UMAWardrobeRecipe>(recipeName);
            if (recipeAsset != null)
            {
                UMAWardrobeRecipe uwr = recipeAsset.Item as UMAWardrobeRecipe;
                if (uwr == null)
                {
                    Debug.Log("Null recipe in wardrobe collection...");
                    return;
                }
                List<AssetItem> items = UMAAssetIndexer.Instance.GetAssetItems(uwr, true);
                foreach (AssetItem recipeitem in items)
                {
                    if (recipeitem.Item is SlotDataAsset)
                    {
                        AddSlotFromCollection(recipeitem.Item as SlotDataAsset, uwc);
                    }
                    if (recipeitem.Item is OverlayDataAsset)
                    {
                        AddOverlayFromCollection(recipeitem.Item as OverlayDataAsset, uwc);
                    }
                }
            }
        }

        private void AddOverlayFromCollection(OverlayDataAsset overlayDataAsset, UMAWardrobeCollection uwc)
        {
            if (!OverlayTracker.ContainsKey(overlayDataAsset.GetUmaObjectId()))
            {
                OverlayTracker.Add(overlayDataAsset.GetUmaObjectId(), new List<UMATextRecipe>());
            }
            OverlayTracker[overlayDataAsset.GetUmaObjectId()].Add(uwc);
            foreach (Texture tex in overlayDataAsset.textureList)
            {
                if (!TextureTracker.ContainsKey(tex.GetUmaObjectId()))
                {
                    TextureTracker.Add(tex.GetUmaObjectId(), new List<UMATextRecipe>());
                }
                TextureTracker[tex.GetUmaObjectId()].Add(uwc);
            }
        }

        private void AddSlotFromCollection(SlotDataAsset slotDataAsset, UMAWardrobeCollection uwc)
        {
            if (!SlotTracker.ContainsKey(slotDataAsset.GetUmaObjectId()))
            {
                SlotTracker.Add(slotDataAsset.GetUmaObjectId(), new List<UMATextRecipe>());
            }
            SlotTracker[slotDataAsset.GetUmaObjectId()].Add(uwc);
        }

        /// <summary>
        /// Get all the UMATextRecipes/UMWardrobeRecipes
        /// </summary>
        /// <returns></returns>
        private List<AssetItem> GetAddressableRecipes()
        {

            List<AssetItem> theRecipes = new List<AssetItem>();
            Type theType;
            //**********************************************************************************************
            //* Add Wardrobe Recipes
            //**********************************************************************************************

            theType = UMAAssetIndexer.Instance.GetIndexedType(typeof(UMAWardrobeRecipe));
            var wardrobe = UMAAssetIndexer.Instance.GetAssetDictionary(theType).Values;

            foreach (AssetItem ai in wardrobe)
            {
                UMAWardrobeRecipe uwr = ai.Item as UMAWardrobeRecipe;
                if (uwr != null)
                {
                    if (uwr.resourcesOnly)
                    {
                        var items = UMAAssetIndexer.Instance.GetAssetItems(uwr);
                        foreach (AssetItem resourceItem in items)
                        {
                            resourceItem.IsResource = true;
                        }
                        continue;
                    }
                    theRecipes.Add(ai);
                }
            }

            theType = UMAAssetIndexer.Instance.GetIndexedType(typeof(UMATextRecipe));
            var trecipes = UMAAssetIndexer.Instance.GetAssetDictionary(theType).Values;

            foreach (AssetItem ai in trecipes)
            {
                UMATextRecipe utr = ai.Item as UMATextRecipe;
                if (utr != null)
                {
                    if (utr.resourcesOnly)
                    {
                        var items = UMAAssetIndexer.Instance.GetAssetItems(utr);
                        foreach (AssetItem resourceItem in items)
                        {
                            resourceItem.IsResource = true;
                        }
                        continue;
                    }
                    theRecipes.Add(ai);
                }
            }

            theType = UMAAssetIndexer.Instance.GetIndexedType(typeof(UMAWardrobeCollection));
            var wcrecipes = UMAAssetIndexer.Instance.GetAssetDictionary(theType).Values;

            foreach (AssetItem ai in wcrecipes)
            {
                UMATextRecipe utr = ai.Item as UMATextRecipe;
                if (utr != null)
                {
                    if (utr.resourcesOnly)
                    {
                        var items = UMAAssetIndexer.Instance.GetAssetItems(utr);
                        foreach (AssetItem resourceItem in items)
                        {
                            resourceItem.IsResource = true;
                        }
                        continue;
                    }
                    theRecipes.Add(ai);
                }
            }

            return theRecipes;
        }


        private void AddAssetItemToGroup(AddressableAssetGroup theGroup, AssetItem theItem, string Address, string Label)
        {
            bool found = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(theItem.Item, out string itemGUID, out long localID);
            if (found)
            {
                AddressableAssetEntry ae = AddressableUtility.AddressableSettings.CreateOrMoveEntry(itemGUID, theGroup, false, false);
                ae.SetAddress(Address);
                ae.labels.Add(Label);
            }
        }
        private void AddItemToGroup(AddressableAssetGroup theGroup, UnityEngine.Object theItem, string Address, string Label)
        {
            bool found = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(theItem, out string itemGUID, out long localID);
            if (found)
            {
                AddressableAssetEntry ae = AddressableUtility.AddressableSettings.CreateOrMoveEntry(itemGUID, theGroup, false, false);
                ae.SetAddress(Address);
                ae.labels.Add(Label);
            }
        }

        public bool AddRecipeGroup(UMATextRecipe recipe)
        {
            List<AssetItem> items = UMAAssetIndexer.Instance.GetAssetItems(recipe, true);

            List<AssetItem> UniqueItems = new List<AssetItem>();
            foreach (AssetItem ai in items)
            {
                if (ai.IsAddressable)
                {
                    AddressableAssetEntry ae = AddressableUtility.GetAddressableAssetEntry(ai._Guid);
                    if (ae != null && ae.parentGroup.Name == SharedGroupName)
                    {
                        continue;
                    }
                    UniqueItems.Add(ai);
                }
            }

            if (UniqueItems.Count == 0)
            {
                return false;
            }

            // create the group.
            // add the non-unique items to the group
            // Set the addressable stuff;
            AddressableAssetGroup theGroup = AddressableUtility.AddressableSettings.FindGroup(recipe.name);
            if (theGroup != null)
            {
                AddressableUtility.AddressableSettings.RemoveGroup(theGroup);
            }
            theGroup = AddressableUtility.AddressableSettings.CreateGroup(recipe.name, false, false, true, AddressableUtility.AddressableSettings.DefaultGroup.Schemas);
            theGroup.GetSchema<BundledAssetGroupSchema>().BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;

            foreach (AssetItem ai in UniqueItems)
            {
                ai.AddressableAddress = ""; // let the system assign it.
                ai.IsAddressable = true;
                ai.AddressableGroup = recipe.name;
                ai._SerializedItem = null;
                ai.AddressableLabels = recipe.AssignedLabel;

                AddAssetItemToGroup(theGroup, ai, recipe.name, recipe.AssignedLabel);
#if INCL_TEXTURES
                if (IsOverlayItem(ai))
                {
                    OverlayDataAsset od = ai.Item as OverlayDataAsset;
                    if (od == null) continue;

                    foreach (Texture tex in od.textureList)
                    {
                        if (tex == null) continue;
                        if (tex as Texture2D == null) continue;

                        string Address = "Texture2D-" + tex.name + "-" + tex.GetUmaObjectId();

                        bool found = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(tex, out string texGUID, out long texlocalID);
                        if (found)
                        {
                            AddItemToGroup(theGroup, tex, Address, recipe.AssignedLabel);
                        }
                    }
                }
#endif
            }
            return true;
        }

        private static bool IsOverlayItem(AssetItem ai)
        {
            return ai._Type == typeof(OverlayDataAsset);
        }

        /// <summary>
        /// UMA assets must have addressable labels that specify what recipe they load with. In addition,
        /// the materials need to be stripped from the items so we do not have duplicate shaders and duplicate
        /// template materials loaded into the bundles (and into memory).
        ///
        /// You should call this in your buildscript BEFORE calling BuildPlayerContent.
        /// 
        ///			AddressableAssetSettings.BuildPlayerContent(out var result);
        ///
        /// Then after building the player content, you should call AddressablesBuildPostStep() below.
        /// </summary>
        public void AddressablesBuildPreStep()
        {
            // Clear the index, rebuild the type arrays, and then query to project for the indexed types, and
            // add everything to the index. Do not add the text assets (only needed if loading characters from resources)
            Debug.Log("AddressablesBuildPreStep - Rebuilding asset index.");
            UMAAssetIndexer assetIndex = UMAAssetIndexer.Instance;
            try
            {
                assetIndex.PrepareBuild();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
            Debug.Log($"AddressablesBuildPreStep - Generating UMA addressable labels.");

            // Generate all UMA addressable labels by recipe. Every recipe gets a unique label, so when that
            // recipe needs to be loaded, all bundles that contain that item are demand loaded into memory.
            // they are unloaded when there is no active character using any of the assets.
            UMAAddressablesSupport.Instance.GenerateAddressables(new SingleGroupGenerator { ClearMaterials = true });

            // Make sure that the global library has a reference to every item that is not addressable.
            // This ensures that they item is included in resources. (Since the items are built dynamically,
            // they must be able to be loaded at runtime either through addressable bundles or resources).
            Debug.Log($"AddressablesBuildPreStep - Adding UMA resource references");
            assetIndex.AddReferences();
        }


        /// <summary>
        /// This will reset the materials on the assets by looking up the materials in the library.
        /// This needs to happen after the bundles are built.
        /// </summary>
        public void AddressablesBuildPostStep()
        {
            Debug.Log($"AddressablesBuildPostStep - Adding UMA resource references");
            try
            {
                UMAAssetIndexer.Instance.PostBuildMaterialFixup();
            }
            catch (Exception ex)
            {
                Debug.Log($"AddressablesBuildPostStep - Adding UMA resource references failed with exception {ex.Message}");
            }
        }

        public void GenerateAddressables(IUMAAddressablePlugin plugin, UMAAssetIndexer Index = null)
        {
			if(Index == null) {
				Index = UMAAssetIndexer.Instance;
			}
				bool OK = plugin.Prepare();
            if (!OK) return;

            foreach (Type t in UMAAssetIndexer.Instance.GetTypes())
            {
                ClearAddressableFlags(t);
            }
            if (AddressableUtility.AddressableSettings == null)
            {
                Debug.LogError("Addressable settings not found!");
                return;
            }
            AddressableAssetGroup sharedGroup = AddressableUtility.AddressableSettings.FindGroup(SharedGroupName);
            if (sharedGroup == null)
            {
                sharedGroup = AddressableUtility.AddressableSettings.CreateGroup(SharedGroupName, false, false, true, AddressableUtility.AddressableSettings.DefaultGroup.Schemas);
                sharedGroup.GetSchema<BundledAssetGroupSchema>().BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;
            }

            var items = GetAddressableRecipes();
            foreach (AssetItem ai in items)
            {
                plugin.ProcessRecipe(ai.Item as UMAPackedRecipeBase);
            }

            StringBuilder sb = new StringBuilder();

            List<AssetItem> SerializedItems = UMAAssetIndexer.Instance.SerializedItems;
            foreach (AssetItem ai in SerializedItems)
            {
                List<string> labels = plugin.ProcessItem(ai);
                if (labels != null && labels.Count > 0)
                {
                    bool found = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ai.Item, out string itemGUID, out long localID);
                    if (found)
                    {
                        ai.IsAddressable = true;
                        ai.AddressableAddress = ""; // let the system assign it if we are generating.
                        ai.AddressableGroup = sharedGroup.name;

                        AddItemToSharedGroup(itemGUID, ai.AddressableAddress, labels, sharedGroup);
#if INCL_TEXTURES
                        if (IsOverlayItem(ai))
                        {
                            OverlayDataAsset od = ai.Item as OverlayDataAsset;
                            if (od == null)
                            {
                                Debug.Log("Invalid overlay in recipe: " + ai._Name + ". Skipping.");
                                continue;
                            }
                            foreach (Texture tex in od.textureList)
                            {
                                if (tex == null) continue;
                                if (tex as Texture2D == null)
                                {
                                    Debug.Log("Texture is not Texture2D!!! " + tex.name);
                                    continue;
                                }
                                string Address = "Texture2D-" + tex.name + "-" + tex.GetUmaObjectId();

                                found = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(tex, out string texGUID, out long texlocalID);
                                if (found)
                                {
                                    AddItemToSharedGroup(texGUID, AssetItem.AddressableFolder + Address, labels, sharedGroup);
                                }
                            }
                        }
#endif
                        sb.Clear();
                        foreach (string s in labels)
                        {
                            // add the label to the item
                            sb.Append(s);
                            sb.Append(';');
                        }
                        ai.AddressableLabels = sb.ToString();
                    }
                }
            }

            plugin.Complete();
        }

        public void GenerateAddressables()
        {
            try
            {
                //**********************************************************************************************
                //*  Clear out the old data
                //**********************************************************************************************
                SlotTracker = new Dictionary<UMAObjectId, List<UMATextRecipe>>();
                OverlayTracker = new Dictionary<UMAObjectId, List<UMATextRecipe>>();
                TextureTracker = new Dictionary<UMAObjectId, List<UMATextRecipe>>();
                GroupTracker = new Dictionary<UMAObjectId, AddressableAssetGroup>();

                ClearAddressableFlags(typeof(SlotDataAsset));
                ClearAddressableFlags(typeof(OverlayDataAsset));

                // Create the shared group that has each item packed separately.
                AddressableAssetGroup sharedGroup = AddressableUtility.AddressableSettings.CreateGroup(SharedGroupName, false, false, true, AddressableUtility.AddressableSettings.DefaultGroup.Schemas);
                sharedGroup.GetSchema<BundledAssetGroupSchema>().BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;

                List<UMATextRecipe> theRecipes = new List<UMATextRecipe>();

                //**********************************************************************************************
                //*  Add Races
                //**********************************************************************************************

                System.Type theType = UMAAssetIndexer.Instance.GetIndexedType(typeof(RaceData));
                var races = UMAAssetIndexer.Instance.GetAssetDictionary(theType).Values;

                foreach (AssetItem ai in races)
                {
                    RaceData race = ai.Item as RaceData;
                    if (race == null)
                    {
                        Debug.Log("Invalid race found!");
                        continue;
                    }
                    if (race.baseRaceRecipe as UMATextRecipe == null)
                    {
                        Debug.Log("Invalid base race recipe on race: " + race.raceName);
                    }
                    theRecipes.Add(race.baseRaceRecipe as UMATextRecipe);
                    if (ai.IsAlwaysLoaded)
                    {
                        AssetItem recipe = UMAAssetIndexer.Instance.GetAssetItem<UMATextRecipe>(race.baseRaceRecipe.name);
                        recipe.IsAlwaysLoaded = true;

                        List<AssetItem> recipeItems = UMAAssetIndexer.Instance.GetAssetItems(race.baseRaceRecipe as UMAPackedRecipeBase, true);
                        foreach (AssetItem recipeitem in recipeItems)
                        {
                            recipeitem.IsAlwaysLoaded = true;
                        }
                    }
                }



                var theRecipeItems = GetAddressableRecipes();

                GenerateCollectionLabels();

                GenerateLookups(theRecipeItems);

                float pos = 0.0f;
                float inc = 1.0f / theRecipes.Count;

                const string tprefix = "UTR_";
                const string wprefix = "UWR_";

                // Create the Addressable groups
                foreach (AssetItem recipeItem in theRecipeItems)
                {
                    UMATextRecipe uwr = recipeItem.Item as UMATextRecipe;
                    int iPos = Mathf.CeilToInt(pos);
                    EditorUtility.DisplayProgressBar("Generating", "Creating Group: " + uwr.name, iPos);
                    Debug.Log("Generating group: " + uwr.name);
                    string groupName;
                    if (uwr is UMAWardrobeRecipe)
                    {
                        groupName = wprefix + uwr.name;
                    }
                    else
                    {
                        groupName = tprefix + uwr.name;
                    }
                    AddressableAssetGroup recipeGroup = AddressableUtility.AddressableSettings.CreateGroup(groupName, false, false, true, AddressableUtility.AddressableSettings.DefaultGroup.Schemas);
                    recipeGroup.GetSchema<BundledAssetGroupSchema>().BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;

                    if (GroupTracker.ContainsKey(uwr.GetUmaObjectId()))
                    {
                        Debug.Log("Group already exists????? " + uwr.name);
                        continue;
                    }
                    GroupTracker.Add(uwr.GetUmaObjectId(), recipeGroup);
                    pos += inc;
                }

                AddAddressableAssets(SlotTracker, sharedGroup);
                AddAddressableAssets(OverlayTracker, sharedGroup);
                AddAddressableAssets(TextureTracker, sharedGroup);

                AssignAddressableInformation();

                ReleaseReferences(UMAAssetIndexer.Instance.GetIndexedType(typeof(SlotDataAsset)));
                ReleaseReferences(UMAAssetIndexer.Instance.GetIndexedType(typeof(OverlayDataAsset)));

                CleanupAddressables(true);

            }
            finally
            {
                EditorUtility.ClearProgressBar();
                SaveAddressablesSettings();
                UMAAssetIndexer.Instance.ForceSave();
            }
        }

        public void AssignAddressableInformation(UMAAssetIndexer Index=null)
        {
			if(Index == null) {
				Index = UMAAssetIndexer.Instance;
			}
				List<AssetItem> SerializedItems = Index.SerializedItems;
            foreach (AssetItem ai in SerializedItems)
            {
                AddressableAssetEntry ae = AddressableUtility.GetAddressableAssetEntry(ai._Guid);
                if (ae != null && !IsSharedDependencyEntry(ae))
                {
                    ai.AddressableAddress = ae.address;
                    ai.IsAddressable = true;
                    ai.AddressableGroup = ae.parentGroup.Name;
                    ai._SerializedItem = null;

                    ai.AddressableLabels = "";
                    foreach (string s in ae.labels)
                    {
                        ai.AddressableLabels += s + ";";
                    }
                }
                else
                {
                    ai.AddressableAddress = "";
                    ai.AddressableGroup = "";
                    ai.IsAddressable = false;
                    ai.AddressableLabels = "";
                }
            }
        }


        public void CleanupOrphans(string message)
        {
            int slotsRemoved = CleanupOrphans(typeof(SlotDataAsset), false, message);
            int overlaysRemoved = CleanupOrphans(typeof(OverlayDataAsset), false, message);

            if (!string.IsNullOrEmpty(message))
            {
              Debug.LogWarning(message + "\nRemoved " + slotsRemoved + " orphaned slots and " + overlaysRemoved + " orphaned overlays.");
            }
            UMAAssetIndexer.Instance.ForceSave();
        }


        public int CleanupOrphans(Type type, bool forceSave = true,  string msg="")
        {
            int count = 0;

            var items = UMAAssetIndexer.Instance.GetAssetDictionary(type);
			Debug.Log("OC: Checking for orphaned items of type: " + type.ToString() + ", total items: " + items.Count);
			List<string> toRemove = new List<string>();
            foreach (KeyValuePair<string, AssetItem> pair in items)
            {
				AssetItem ai = pair.Value;
				if(ai != null) {
					if(ai.IsResource) {
						Debug.Log($"OC: Skipping resource item: {ai._Name} because it is marked as a resource.");
						continue;
					}
					if (ai.IsAddressable) {
						Debug.Log($"OC: Skipping addressable item: {ai._Name} because it is marked as addressable.");
						continue;
					}
					if (ai.IsAlwaysLoaded) {
						Debug.Log($"OC: Skipping always loaded item: {ai._Name} because it is marked as always loaded.");
						continue;
					}

					// if not addressable, not resource, and not always loaded, then it's an orphan.
					if(pair.Value.IsAddressable == false && pair.Value.IsResource == false && pair.Value.IsAlwaysLoaded == false) {
						toRemove.Add(pair.Key);
					}
				}
            }

			Debug.Log("OC: Found " + toRemove.Count + " orphaned items to remove.");

			long totalsize = 0;

            foreach (var key in toRemove)
            {
                if (items.ContainsKey(key))
                {
					var ai = items[key];
					var item = ai.CacheSerializedItem();
					if(item == null) { //VES added null check
						Debug.LogError("OC: Removing orphaned item: " + key + ", and item was null, please fix!"); //VES added
					} else {
						Debug.Log("OC: Removing orphaned item: " + key + ", " + item); //VES added
						totalsize += Profiler.GetRuntimeMemorySizeLong(item);
					}

					// Remove from the master serialized list too; otherwise a later dictionary rebuild
					// (e.g. `UpdateSerializedDictionaryItems`) will bring the entry back.
					if (ai != null)
					{
						UMAAssetIndexer.Instance.RemoveAsset(ai, false);
					}
					items.Remove(key);

                    Debug.Log("OC: Removed orphaned item: " + key); //VES changed Removing to Removed
                    count++;
				}
            }
			UMAAssetIndexer.Instance.RemoveAssetsComplete();

			if (forceSave)
            {
				UMAAssetIndexer.Instance.ForceSave();
			}
            if (!string.IsNullOrEmpty(msg))
            {
                Debug.Log(msg + "OC: Removed " + toRemove.Count + " orphaned items.");
                Debug.Log(msg + "OC: Total size: " + totalsize + " bytes.");
            }
            return toRemove.Count;
        }

        public List<AssetItem>  GetOrphans(Type type)
        {
            var items = UMAAssetIndexer.Instance.GetAssetDictionary(type);
            var returnval = new List<AssetItem>();

            foreach (KeyValuePair<string, AssetItem> pair in items)
            {
                if (pair.Value.IsAddressable == false && pair.Value.IsResource == false && pair.Value.IsAlwaysLoaded == false)
                {
                    returnval.Add(pair.Value);
                }
            }

            return returnval;
        }

        public void ReleaseReferences(Type type)
        {
            var items = UMAAssetIndexer.Instance.GetAssetDictionary(type).Values;
            foreach (AssetItem ai in items)
            {
                //if (ai.IsAlwaysLoaded)
                //{
                //ai.CacheSerializedItem();
                //}
                //else
                //{
                ai._SerializedItem = null;
                //}
            }
        }

        public void ClearAddressableFlags(Type type)
        {
            var items = UMAAssetIndexer.Instance.GetAssetDictionary(type).Values;
            foreach (AssetItem ai in items)
            {
                if (ai.IsAddressable)
                {
                    ClearAddressableAssetEntry(ai);
                }
                ai.IsAddressable = false;
                ai.AddressableAddress = "";
                ai.AddressableLabels = "";
                ai._SerializedItem = null;
            }
        }
#endif
#endif
                    }
}
