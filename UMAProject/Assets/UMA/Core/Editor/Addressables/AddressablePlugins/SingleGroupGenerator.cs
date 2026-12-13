#if UMA_ADDRESSABLES
//#define UMA_VES
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UMA.CharacterSystem;
using UnityEditor;
using BuildContent = UnityEditor.Build.Content;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;


namespace UMA
{
    public class SingleGroupGenerator : IUMAAddressablePlugin
    {
        public bool ClearMaterials = false; // should be set when generating during the build process, so the materials are cleared in the bundles
        public UMAAssetIndexer Index;
        AddressableAssetGroup retainedSharedGroup; //VES added: Keep an existing group's GUID even when this run finds no entries.
        List<UMAPackedRecipeBase> Recipes;
        Dictionary<AssetItem, List<string>> AddressableItems = new Dictionary<AssetItem, List<string>>();
        Dictionary<string, List<string>> RecipeExtraLabels = new Dictionary<string, List<string>>();
        // Assets this generator changes (stripped materials, overlays, UMA materials). Complete() saves
        // exactly these; UMAAssetIndexer.ForceSave saves only the Global Library.
        readonly HashSet<UnityEngine.Object> changedAssets = new HashSet<UnityEngine.Object>();

        const string SharedGroupName = "UMA_SharedItems";

        void MarkChanged(UnityEngine.Object asset)
        {
            if (asset == null) return;
            EditorUtility.SetDirty(asset);
            changedAssets.Add(asset);
        }

        public void DebugLog(string message)
        {
            // File.AppendAllText("D:\\DebugGenerator.txt", message + Environment.NewLine);
        }

        static void MakeAssetWritable(UnityEngine.Object asset) { //VES added: the build server syncs assets Perforce-read-only, so the strip's SetDirty + ForceSave/SaveAssets silently fails to persist (SBP then bundles the un-stripped on-disk asset).
            if (asset == null) return;
            string assetPath = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(assetPath)) return;
            string fullPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), assetPath); //VES changed: anchor to the project root (parent of Assets/) so clearing read-only is independent of the process working directory
            if (File.Exists(fullPath))
                File.SetAttributes(fullPath, File.GetAttributes(fullPath) & ~FileAttributes.ReadOnly);
        }

        public string Menu
        {
            get
            {
                return "Generate Single group (fast)";
            }
        }

        public void LogText(string text)
        {
#if SUPER_LOGGING
            string filePath = System.IO.Path.Combine(Application.dataPath, "Generatelog.txt");
            System.IO.File.AppendAllText(filePath, text+Environment.NewLine);
#endif
        }

        public void Complete()
        {
			if (Index == null)
			{
				Index = UMAAssetIndexer.Instance;
				return;
			}
            // if the preference is turned on, then force the build flag to clear materials
            bool stripUmaMaterials = UMAEditorUtilities.StripUMAMaterials();
            bool stripTextures = UMAEditorUtilities.StripTextures();
            bool stripUVAttachedShaders = UMAEditorUtilities.StripUVAttachedShaders();

            if (stripUmaMaterials)
                ClearMaterials = true;

            try
            {
                LogText("");
                LogText("****************************************************");
                LogText("Generating from recipes: " + DateTime.Now.ToString());
                LogText("****************************************************");
                LogText("");
                bool IncludeRecipes = UMASettings.AddrIncludeRecipes;
                bool IncludeOthers = UMASettings.AddrIncludeOther;
                string DefaultAddressableLabel = UMASettings.AddrDefaultLabel;

                RecipeExtraLabels = new Dictionary<string, List<string>>();
                
                var WardrobeCollections = Index.GetAllAssets<UMAWardrobeCollection>();
					foreach(var wc in WardrobeCollections) {
						if(wc == null)
							continue;
						string label = wc.AssignedLabel;
						List<string> recipes = wc.wardrobeCollection.GetAllRecipeNamesInCollection();
						foreach(string recipe in recipes) {
#if UMA_VES
							if(VesUmaLabelMaker.DO_NOT_INCLUDE_LABELS.Contains(label)) {   //VES added
								continue;
							}
#endif
							if(RecipeExtraLabels.ContainsKey(recipe) == false) {
								RecipeExtraLabels.Add(recipe, new List<string>());
							}
							RecipeExtraLabels[recipe].Add(label);
						}
					}
				

                float pos = 0.0f;
                float inc = 1.0f / Recipes.Count;
                foreach (UMAPackedRecipeBase uwr in Recipes)
                {
#if UMA_VES
                    if (VesUmaLabelMaker.DO_NOT_INCLUDE_LABELS.Contains(uwr.AssignedLabel))
                    { //VES added
                        continue;
                    }
#endif
                    List<string> ExtraLabels = new List<string>();

                    if (RecipeExtraLabels.ContainsKey(uwr.name))
                    {
                        ExtraLabels = RecipeExtraLabels[uwr.name];
                    }

                    LogText("");
                    LogText("Processing recipe: " + uwr.name + " Label: " + uwr.AssignedLabel);

                    EditorUtility.DisplayProgressBar("Generating", "processing recipe: " + uwr.name , pos);


                    IUMAIndexOptions options = uwr as IUMAIndexOptions;
                    if (options != null && options.LabelLocalFiles)
                    {
                        // Get the asset items for the recipe from the local directory, not the index
                        // if it doesn't exist in the local directory, then get it from the index
                        List<AssetItem> items = Index.GetAssetItems(uwr, false);
                        foreach (AssetItem ai in items)
                        {
                            // Local items do not get default labels.
                            // instead, they only get the label of the wardrobe recipe they are in.
                            string label = uwr.AssignedLabel;
                            // get the recipe path.
                            // search for the asset in the recipe path, including children.
                            // if it exists, then add the label to the asset.

                            string path = AssetDatabase.GetAssetPath(ai.Item);
                            string filename = System.IO.Path.GetFileName(path);
                            string basePath = System.IO.Path.GetDirectoryName(path);

                            Debug.Log("Looking for asset: " + filename + " in path: " + basePath);
                            AssetItem ai2 = GetLocalAssetItemIfExist(basePath, filename, ai._Type.Name, ai);

                            if (ai._SerializedItem.GetUmaObjectId() != ai2._SerializedItem.GetUmaObjectId())
                            {
                                AddressableItems[ai].Add(uwr.AssignedLabel);
                            }
                        }
                    }
                    else
                    {
                        // Get the asset items for the recipe from the index
                        List<AssetItem> items = Index.GetAssetItems(uwr, true);
                        foreach (AssetItem ai in items)
                        {
                            if (AddressableItems.ContainsKey(ai) == false)
                            {
                                AddressableItems.Add(ai, new List<string>());
                                AddressableItems[ai].Add(DefaultAddressableLabel);
                            }
                            AddressableItems[ai].Add(uwr.AssignedLabel);
                            AddressableItems[ai].AddRange(ExtraLabels);
                        }
                    }

                    if (IncludeRecipes)
                    {
                        AssetItem RecipeItem = Index.GetRecipeItem(uwr);
						if(RecipeItem == null) { //VES added
							Debug.LogError("UMA RecipeItem is null! " + uwr);
						}
                        if (AddressableItems.ContainsKey(RecipeItem) == false)
                        {
                            AddressableItems.Add(RecipeItem, new List<string>());
                            AddressableItems[RecipeItem].Add(DefaultAddressableLabel);
                        }
                        AddressableItems[RecipeItem].Add(uwr.AssignedLabel);
                        AddressableItems[RecipeItem].Add("UMA_Recipes");
                        AddressableItems[RecipeItem].AddRange(ExtraLabels);
                    }
                    pos += inc;
                }


                if (IncludeOthers)
                {
                    AddAssetItems(typeof(RaceData), DefaultAddressableLabel);
                    AddAssetItems(typeof(RuntimeAnimatorController), DefaultAddressableLabel);
                    AddAssetItems(typeof(TextAsset), DefaultAddressableLabel);
                    AddAssetItems(typeof(DynamicUMADnaAsset), DefaultAddressableLabel);
                }


                // Create the shared group that has each item packed separately.
                AddressableAssetGroup sharedGroup = AddressableUtility.AddressableSettings.FindGroup(SharedGroupName);
                if (sharedGroup == null)
                {
                    sharedGroup = AddressableUtility.AddressableSettings.CreateGroup(SharedGroupName, false, false, true,AddressableUtility.AddressableSettings.DefaultGroup.Schemas);
                    sharedGroup.GetSchema<BundledAssetGroupSchema>().BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;
                }

                pos = 0.0f;
                inc = 1.0f / AddressableItems.Count;

                // if we are stripping textures, then we need to ensure the index is indexing Texture type objects.
                if (stripTextures)
                {
                    Index.AddType(typeof(Texture2D));
                } 



                StringBuilder sb = new StringBuilder();
                foreach (AssetItem ai in AddressableItems.Keys)
                {
                    if (!LoadRequiredAsset(ai)) //VES changed
                    {
                        Debug.LogError($"Cannot load required UMA asset '{ai._Name}' as {ai._Type} at '{ai._Path}' (GUID '{ai._Guid}').");
                        continue;
                    }
                    ai.IsAddressable = true;
                    ai.AddressableAddress = ""; // let the system assign it if we are generating.
                    ai.AddressableGroup = sharedGroup.name;
                    EditorUtility.DisplayProgressBar("Generating", "Processing Asset: " + ai.Item.name, pos);

                    sb.Clear();
                    foreach (string s in AddressableItems[ai])
                    {
                        sb.Append(s);
                        sb.Append(';');
                    }
                    ai.AddressableLabels = sb.ToString();

                    bool found = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ai.Item, out string itemGUID, out long localID);

                    UMAAddressablesSupport.Instance.AddItemToSharedGroup(itemGUID, ai.AddressableAddress, AddressableItems[ai], sharedGroup);

                    if (ai._Type == typeof(SlotDataAsset) && ClearMaterials)
                    {
                        SlotDataAsset sda = ai.Item as SlotDataAsset;
                        if (sda == null)
                        {
                            Debug.Log("Invalid Slotdata in recipe: " + ai._Name + ". Skipping.");
                            continue;
                        }
                        //VES removed if (sda.SlotProcessed != null) {
                        if (stripUVAttachedShaders)
                        {
                            UnityEngine.Events.UnityEventBase[] launcherEvents = { sda.RecipePrepared, sda.CharacterBegun, sda.SlotAtlassed, sda.DNAApplied, sda.CharacterCompleted, sda.SlotProcessed, sda.SlotBeginProcessing }; //VES added
                            foreach (UnityEngine.Events.UnityEventBase evt in launcherEvents) //VES changed from var evt = sda.SlotProcessed: launchers are wired to multiple slot events (e.g. DNAApplied OnDnaAppliedBootstrapper), not only SlotProcessed
                            {
                                if (evt == null) continue; //VES added
                                int count = evt.GetPersistentEventCount();
                                for (int i = 0; i < count; i++)
                                {
                                    UnityEngine.Object target = evt.GetPersistentTarget(i);
                                    UMA.UMAUVAttachedItemLauncher UVitem = target as UMA.UMAUVAttachedItemLauncher;
                                    if (UVitem == null && target is GameObject) UVitem = (target as GameObject).GetComponent<UMA.UMAUVAttachedItemLauncher>(); //VES added: persistent target can be the GameObject rather than the component
                                    if (UVitem == null && target is Component) UVitem = (target as Component).GetComponent<UMA.UMAUVAttachedItemLauncher>(); //VES added
                                    if (UVitem == null) continue;
                                    GameObject prefab = UVitem.prefab;
                                    if (prefab == null) continue;
                                    UMATextureSaver saver = prefab.GetComponent<UMATextureSaver>();
                                    if (saver != null) {
                                        // has to be done before stripping the shader, so the saver can save the texture references while the original 
                                        // shaders are still on the materials. If we wait to do this after stripping, then the saver won't find any 
                                        // textures on the materials to save, and they will be lost when we swap in the error shader.
                                        saver.SaveTextureReferences(); //VES save texture references before stripping shaders, so they can be restored in the player
                                        MakeAssetWritable(saver); //VES added: the prefab is Perforce read-only on the build server
                                        MarkChanged(saver); //VES added: save the prefab so the texture references persist (Complete() only saves marked assets)
                                    }
                                    Debug.Log("Stripping UVAttachedItem shaders for slot " + sda.name);
                                    Renderer[] mrs = prefab.GetComponentsInChildren<Renderer>(true); //VES changed from prefab.GetComponentsInChildren<MeshRenderer>(): Renderer covers SkinnedMeshRenderer - skinned attachment prefabs (MS/IV/direct pressure) were never stripped and shipped URP Lit copies per bundle
                                    if (mrs == null) continue;
                                    if (mrs.Length == 0) continue;
                                    for (int j = 0; j < mrs.Length; j++)
                                    {
                                        Renderer mr = mrs[j]; //VES changed from MeshRenderer
                                        if (mr == null) continue;
                                        if (mr.sharedMaterial == null) continue;
                                        Material[] mats = mr.sharedMaterials;
                                        if (mats == null) continue; //VES added
                                        for (int k = 0; k < mats.Length; k++) {
                                            Material mat = mats[k];
											if(mat == null || mat.shader == null) //VES added || mat.shader == null
	                                            continue;
                                            if(mat.shader.name.Contains("Hidden/InternalErrorShader"))
	                                            continue;
                                            MakeAssetWritable(mat); //VES added: mat (e.g. GlovedHandMaterial.mat) is Perforce read-only on the build server; without this the swap below never persists and the bundle keeps the URP Lit copy
                                            mat.SetOverrideTag("OriginalShader", mat.shader.name);
                                            mat.shader = Shader.Find("Hidden/InternalErrorShader");
                                            MarkChanged(mat);
                                        }
                                    }
                                }
                            }
                        }
                    }
                    if (ai._Type == typeof(OverlayDataAsset))
                    {
                        OverlayDataAsset od = ai.Item as OverlayDataAsset;
                        if (od == null)
                        {
                            Debug.Log("Invalid overlay in recipe: " + ai._Name + ". Skipping.");
                            continue;
                        }
                        if (stripTextures)
                        {
                            MakeAssetWritable(od); //VES added: overlay asset is Perforce read-only on the build server, so the texture/material strip below can't persist without this
                            // Ensure textures get the same labels and are added to the index as addressable items before stripping
                            var overlayLabels = AddressableItems[ai];
                            for (int i = 0; i < od.textureList.Length; i++)
                            {
                                var tex = od.textureList[i];
                                if (od.textureNames == null || od.textureNames.Length != od.textureList.Length)
                                {
                                    od.textureNames = new string[od.textureList.Length];
                                }
                                if (tex != null)
                                {
                                    // 1) Add texture to UMA index (if not already)
                                    Index.AddIfIndexed(tex);
                                    var texAI = Index.GetAssetItemForObject(tex);

                                    // 2) Create or move the texture entry to the shared group with the same labels
                                    string texPath = AssetDatabase.GetAssetPath(tex);
                                    string address = AssetItem.AddressableFolder + "Texture2D-" + tex.name + "-" + texPath.GetHashCode();
                                    bool texFound = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(tex, out string texGUID, out long texLocalId);
                                    if (texFound)
                                    {
                                        UMAAddressablesSupport.Instance.AddItemToSharedGroup(texGUID, address, overlayLabels, sharedGroup);
                                    }

                                    // 3) Mark the texture AssetItem as addressable, with the same labels
                                    if (texAI != null)
                                    {
                                        texAI.IsAddressable = true;
                                        texAI.AddressableGroup = sharedGroup.name;
                                        texAI.AddressableAddress = address;
                                        // Build labels string
                                        sb.Clear();
                                        for (int li = 0; li < overlayLabels.Count; li++)
                                        {
                                            sb.Append(overlayLabels[li]);
                                            sb.Append(';');
                                        }
                                        texAI.AddressableLabels = sb.ToString();
                                    }

                                    // 4) Store texture name then strip reference
                                    od.textureNames[i] = tex.name;
                                    od.textureList[i] = null;
                                    MarkChanged(od);
                                }
                                else
                                {
                                    od.textureNames[i] = "";
                                }
                            }

                            // Also handle alphaMask if present
                            if (od.alphaMask != null)
                            {
                                var tex = od.alphaMask;
                                Index.AddIfIndexed(tex);
                                var texAI = Index.GetAssetItemForObject(tex);
                                string texPath = AssetDatabase.GetAssetPath(tex);
                                string address = AssetItem.AddressableFolder + "Texture2D-" + tex.name + "-" + texPath.GetHashCode();
                                bool texFound = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(tex, out string texGUID, out long texLocalId);
                                if (texFound)
                                {
                                    UMAAddressablesSupport.Instance.AddItemToSharedGroup(texGUID, address, AddressableItems[ai], sharedGroup);
                                }
                                if (texAI != null)
                                {
                                    texAI.IsAddressable = true;
                                    texAI.AddressableGroup = sharedGroup.name;
                                    texAI.AddressableAddress = address;
                                    sb.Clear();
                                    foreach (var lbl in AddressableItems[ai])
                                    {
                                        sb.Append(lbl);
                                        sb.Append(';');
                                    }
                                    texAI.AddressableLabels = sb.ToString();
                                }

                                // do not null alphaMask reference here; only stripping overlay.textureList[]
                            }
                        }
                        if (ClearMaterials)
                        {
                            if (od.material != null)
                            {
                                MakeAssetWritable(od); //VES added: overlay asset is Perforce read-only on the build server (idempotent with the strip-textures call above), so the strip can't persist without this
                                od.materialName = od.material.name;
                                od.material = null;
                                MarkChanged(od);
                            }
                        }
                        else if (od.material == null && !string.IsNullOrEmpty(od.materialName))
                        {
                            // Put back a material an earlier build-time generation stripped. Nothing else writes it
                            // back: at runtime the lookup by name only fills the reference in memory.
                            UMAMaterial restored = Index.GetAsset<UMAMaterial>(od.materialName);
                            if (restored != null)
                            {
                                MakeAssetWritable(od);
                                od.material = restored;
                                MarkChanged(od);
                            }
                            else
                            {
                                Debug.LogWarning("Overlay '" + od.overlayName + "' has no UMA Material and '" + od.materialName + "' is not in the Global Library.", od);
                            }
                        }
                        // Clear out the shaders on the UMAMaterial
                        if (ai.Item is UMAMaterial um)
                        {
                            if (um.material != null)
                            {
                                MakeAssetWritable(um); //VES added: both the UMAMaterial and its material are Perforce read-only on the build server
                                MakeAssetWritable(um.material); //VES added
                                um.ShaderName = um.material.shader.name;
                                um.MaterialName = um.material.name;
                                um.material.shader = null;
                                MarkChanged(um); //VES added: was missing, so this shader strip never persisted even when writable
                                MarkChanged(um.material); //VES added
                            }
                        }
#if INCL_TEXTURE2D
                        foreach (Texture tex in od.textureList)
                        {
                            if (tex == null) continue;
                            if (tex as Texture2D == null)
                            {
                                Debug.Log("Texture is not Texture2D!!! " + tex.name);
                                continue;
                            }
                            string path = AssetDatabase.GetAssetPath(tex);
                            string Address = "Texture2D-" + tex.name + "-" + path.GetHashCode();

                            found = AssetDatabase.TryGetGUIDAndLocalFileIdentifier(tex, out string texGUID, out long texlocalID);
                            if (found)
                            {
                                UMAAddressablesSupport.Instance.AddItemToSharedGroup(texGUID, AssetItem.AddressableFolder + Address, AddressableItems[ai], sharedGroup);
                            }
                        }
#endif

                    }
                    pos += inc;
                }

                if (UMASettings.AddrShareDependencies)
                {
                    AddSharedDependencies(sharedGroup);
                }

                UMAAddressablesSupport.Instance.AssignAddressableInformation();

                Type[] types = Index.GetTypes();

                foreach (Type t in types)
                {
                    UMAAddressablesSupport.Instance.ReleaseReferences(t);
                }

                UMAAddressablesSupport.Instance.CleanupAddressables(true, false, retainedSharedGroup); //VES changed
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                // Write the stripped assets and the Addressables groups (the Addressables build reads them
                // from disk), then the library. Nothing else in the project is saved.
                foreach (UnityEngine.Object asset in changedAssets)
                {
                    if (asset != null && EditorUtility.IsPersistent(asset))
                    {
                        AssetDatabase.SaveAssetIfDirty(asset);
                    }
                }
                changedAssets.Clear();
                UMAAddressablesSupport.SaveAddressablesSettings();
				Index.ForceSave();
            }
        }

        /// <summary>
        /// Adds the assets that two or more Addressables entries would each copy into their bundles
        /// to the shared group (packed separately, no labels). Without this, Addressables copies such
        /// an asset (a texture, a material, a shader) into every bundle that uses it. As an entry it is
        /// built once, in its own bundle, which Addressables loads only while a loaded bundle depends
        /// on it and releases with the last one.
        /// The walk uses the build's own object dependencies (shader fallbacks included), so what it
        /// finds is what the Addressables build would duplicate.
        /// </summary>
        void AddSharedDependencies(AddressableAssetGroup sharedGroup)
        {
            AddressableAssetSettings settings = sharedGroup.Settings;

            // The build reads assets from disk. Write what this run stripped now instead of at the end
            // (the finally block saves exactly these assets anyway), so the walk sees the stripped state.
            foreach (UnityEngine.Object asset in changedAssets)
            {
                if (asset != null && EditorUtility.IsPersistent(asset))
                {
                    AssetDatabase.SaveAssetIfDirty(asset);
                }
            }

            // Explicit entries are bundle roots: a bundle refers to another entry instead of copying it.
            var explicitGuids = new HashSet<string>(StringComparer.Ordinal);
            var roots = new List<string>();
            var umaRoots = new HashSet<string>(StringComparer.Ordinal);
            foreach (AddressableAssetGroup group in settings.groups)
            {
                if (group == null) continue;
                BundledAssetGroupSchema schema = group.GetSchema<BundledAssetGroupSchema>();
                if (schema == null || !schema.IncludeInBuild) continue;
                foreach (AddressableAssetEntry entry in group.entries)
                {
                    if (entry == null || entry.IsFolder || string.IsNullOrEmpty(entry.guid)) continue;
                    if (explicitGuids.Add(entry.guid)) roots.Add(entry.guid);
                    if (group == sharedGroup) umaRoots.Add(entry.guid);
                }
            }

            var walker = new BuildDependencyWalker(EditorUserBuildSettings.activeBuildTarget);
            var rejected = new HashSet<string>(StringComparer.Ordinal);
            var skipped = new SortedSet<string>(StringComparer.Ordinal);
            int added = 0;

            // Making an asset an entry changes what the bundles above it copy, so repeat until nothing
            // is copied twice. Each round adds only the topmost duplicates (a shared material, not also
            // the textures that only that material uses), which keeps the number of bundles down.
            for (int round = 0; round < 16; round++)
            {
                // Count, for each asset, the bundles that would copy it in.
                var useCount = new Dictionary<string, int>(StringComparer.Ordinal);
                // Only assets a UMA entry uses go into the UMA group; other groups' content is left alone.
                var usedByUma = new HashSet<string>(StringComparer.Ordinal);
                for (int r = 0; r < roots.Count; r++)
                {
                    if ((r & 31) == 0)
                        EditorUtility.DisplayProgressBar("Generating", "Finding shared dependencies", (float)r / roots.Count);
                    bool umaRoot = umaRoots.Contains(roots[r]);
                    foreach (string guid in walker.ImplicitAssets(roots[r], explicitGuids))
                    {
                        useCount.TryGetValue(guid, out int count);
                        useCount[guid] = count + 1;
                        if (umaRoot) usedByUma.Add(guid);
                    }
                }

                var candidates = new HashSet<string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, int> pair in useCount)
                {
                    if (pair.Value < 2 || !usedByUma.Contains(pair.Key) || rejected.Contains(pair.Key)) continue;
                    string path = AssetDatabase.GUIDToAssetPath(pair.Key);
                    string reason = string.IsNullOrEmpty(path) ? "" : SharedDependencySkipReason(path);
                    if (reason != null)
                    {
                        rejected.Add(pair.Key);
                        if (reason.Length > 0) skipped.Add(path + " (" + reason + ")");
                        continue;
                    }
                    candidates.Add(pair.Key);
                }
                if (candidates.Count == 0) break;

                // Topmost only: leave a candidate that another candidate's bundle contains to a later round.
                var nested = new HashSet<string>(StringComparer.Ordinal);
                foreach (string candidate in candidates)
                {
                    foreach (string guid in walker.ImplicitAssets(candidate, explicitGuids))
                    {
                        if (guid != candidate && candidates.Contains(guid)) nested.Add(guid);
                    }
                }
                if (nested.Count == candidates.Count) nested.Clear(); // they contain each other

                var toAdd = new List<string>();
                foreach (string candidate in candidates)
                {
                    if (!nested.Contains(candidate)) toAdd.Add(candidate);
                }
                toAdd.Sort(StringComparer.Ordinal);

                int addedThisRound = 0;
                foreach (string guid in toAdd)
                {
                    AddressableAssetEntry entry = settings.FindAssetEntry(guid) == null ? CreateSharedDependencyEntry(settings, sharedGroup, guid) : null;
                    if (entry == null)
                    {
                        rejected.Add(guid);
                        continue;
                    }
                    explicitGuids.Add(guid);
                    roots.Add(guid);
                    umaRoots.Add(guid);
                    added++;
                    addedThisRound++;
                }
                if (addedThisRound == 0) break;
            }

            string message = $"UMA Addressables: {added} assets used by more than one entry were added to {sharedGroup.Name} as shared dependencies.";
            if (skipped.Count > 0)
            {
                message += $" {skipped.Count} cannot be entries and are still copied into each bundle that uses them:\n  " + string.Join("\n  ", skipped);
            }
            bool projectAssetSkipped = false;
            foreach (string item in skipped)
            {
                if (item.StartsWith("Assets/", StringComparison.Ordinal)) projectAssetSkipped = true;
            }
            // Package assets (such as Shader Graph's own error shader) cannot be moved, so they only rate a note.
            if (projectAssetSkipped)
                Debug.LogWarning(message);
            else
                Debug.Log(message);
        }

        static AddressableAssetEntry CreateSharedDependencyEntry(AddressableAssetSettings settings, AddressableAssetGroup sharedGroup, string guid)
        {
            // A new entry starts with its file path as address, and Addressables logs an error for a
            // path with '[ ]' before SetAddress below replaces it with a bracket-free address.
            string path = AssetDatabase.GUIDToAssetPath(guid);
            bool bracketedPath = path.IndexOf('[') >= 0 && path.IndexOf(']') >= 0;
            bool logWasEnabled = Debug.unityLogger.logEnabled;
            AddressableAssetEntry entry;
            try
            {
                if (bracketedPath) Debug.unityLogger.logEnabled = false;
                entry = settings.CreateOrMoveEntry(guid, sharedGroup, false, false);
            }
            finally
            {
                Debug.unityLogger.logEnabled = logWasEnabled;
            }
            if (entry != null)
            {
                entry.SetAddress(UMAAddressablesSupport.SharedDependencyAddressPrefix + guid, false);
            }
            return entry;
        }

        /// <summary>
        /// Finds what an asset's bundle would copy in, from the build's own object dependencies:
        /// every asset its objects reach, stopping at explicit entries (other bundles, which are
        /// referenced and not copied). References are cached, so repeated walks are cheap.
        /// </summary>
        sealed class BuildDependencyWalker
        {
            readonly BuildTarget target;
            readonly Dictionary<BuildContent.ObjectIdentifier, BuildContent.ObjectIdentifier[]> references = new Dictionary<BuildContent.ObjectIdentifier, BuildContent.ObjectIdentifier[]>();
            readonly HashSet<BuildContent.ObjectIdentifier> seen = new HashSet<BuildContent.ObjectIdentifier>();
            readonly Stack<BuildContent.ObjectIdentifier> stack = new Stack<BuildContent.ObjectIdentifier>();

            public BuildDependencyWalker(BuildTarget target)
            {
                this.target = target;
            }

            public List<string> ImplicitAssets(string rootGuid, HashSet<string> explicitGuids)
            {
                var result = new List<string>();
                var found = new HashSet<string>(StringComparer.Ordinal);
                seen.Clear();
                stack.Clear();
                foreach (BuildContent.ObjectIdentifier start in ObjectsIn(rootGuid))
                {
                    if (seen.Add(start)) stack.Push(start);
                }
                while (stack.Count > 0)
                {
                    foreach (BuildContent.ObjectIdentifier dependency in ReferencesOf(stack.Pop()))
                    {
                        if (!seen.Add(dependency)) continue;
                        // Built-in resources and the like are not project assets.
                        if (dependency.fileType != BuildContent.FileType.MetaAssetType && dependency.fileType != BuildContent.FileType.SerializedAssetType) continue;
                        string guid = dependency.guid.ToString();
                        if (guid != rootGuid)
                        {
                            if (explicitGuids.Contains(guid)) continue;
                            if (found.Add(guid)) result.Add(guid);
                        }
                        stack.Push(dependency);
                    }
                }
                return result;
            }

            BuildContent.ObjectIdentifier[] ObjectsIn(string guid)
            {
                try
                {
                    return BuildContent.ContentBuildInterface.GetPlayerObjectIdentifiersInAsset(new GUID(guid), target) ?? Array.Empty<BuildContent.ObjectIdentifier>();
                }
                catch (Exception)
                {
                    return Array.Empty<BuildContent.ObjectIdentifier>();
                }
            }

            BuildContent.ObjectIdentifier[] ReferencesOf(BuildContent.ObjectIdentifier obj)
            {
                if (!references.TryGetValue(obj, out BuildContent.ObjectIdentifier[] result))
                {
                    try
                    {
                        result = BuildContent.ContentBuildInterface.GetPlayerDependenciesForObjects(new[] { obj }, target, null, BuildContent.DependencyType.ValidReferences)
                                 ?? Array.Empty<BuildContent.ObjectIdentifier>();
                    }
                    catch (Exception)
                    {
                        result = Array.Empty<BuildContent.ObjectIdentifier>();
                    }
                    references[obj] = result;
                }
                return result;
            }
        }

        /// <summary>
        /// Null if the asset can be a shared-dependency entry; otherwise why not
        /// (an empty string for assets that are never built into a bundle, such as scripts).
        /// </summary>
        static string SharedDependencySkipReason(string path)
        {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) && !path.StartsWith("Packages/", StringComparison.Ordinal))
                return ""; // built-in resources
            string extension = Path.GetExtension(path).ToLowerInvariant();
            switch (extension)
            {
                case ".cs": case ".dll": case ".asmdef": case ".asmref": case ".hlsl": case ".cginc": case ".shadersubgraph":
                case ".unity": case ".meta": case ".preset":
                    return "";
            }
            Type mainType = AssetDatabase.GetMainAssetTypeAtPath(path);
            if (mainType == null || mainType == typeof(MonoScript) || mainType == typeof(DefaultAsset) || mainType == typeof(SceneAsset))
                return "";
            string normalized = "/" + path;
            if (normalized.Contains("/Editor/")) return "in an Editor folder";
            if (normalized.Contains("/Resources/")) return "in a Resources folder";
            if (path.StartsWith("Assets/StreamingAssets/", StringComparison.Ordinal)) return "in StreamingAssets";
            return null;
        }

        //VES added: Refresh a valid UMA source that Unity still recognizes only as a DefaultAsset.
        static UnityEngine.Object LoadRequiredAsset(AssetItem item)
        {
            UnityEngine.Object asset = item.Item;
            if (asset != null || string.IsNullOrEmpty(item._Guid)) return asset;

            string path = AssetDatabase.GUIDToAssetPath(item._Guid);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) ||
                AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(DefaultAsset) || !File.Exists(path)) return null;

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            return item.Item;
        }

        AssetItem GetLocalAssetItemIfExist(string path, string name, string typename, AssetItem defaultItem)
        {
            // We need to use the EvilName of the asset item to get the correct asset item.
            string evilName = defaultItem.EvilName;

            var guids = AssetDatabase.FindAssets("t:" + typename, new string[] { path });
            foreach (string guid in guids)
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var o = AssetDatabase.LoadAssetAtPath(p, defaultItem._Type);
                if (o != null)
                {
                    var thisEvilName = AssetItem.GetEvilName(o);
                    if (thisEvilName == evilName)
                    {
                        Debug.Log("found local asset: " + p);
                        AssetItem localItem = new AssetItem(defaultItem._Type, o.name, p, o);
                        return localItem;
                    }
                }
            }
            return defaultItem;
        }

        //VES added: Recover the shared group's schema assets after an interrupted deletion.
        static void RestoreSharedGroupSchemas(AddressableAssetGroup group)
        {
            if (group.Schemas.RemoveAll(schema => schema == null) > 0)
                group.SetDirty(AddressableAssetSettings.ModificationEvent.GroupSchemaRemoved, group, true, true);

            foreach (AddressableAssetGroupSchema template in group.Settings.DefaultGroup.Schemas)
            {
                if (template == null || group.HasSchema(template.GetType())) continue;
                string path = $"{group.Settings.GroupSchemaFolder}/{group.Name}_{template.GetType().Name}.asset";
                bool existingFile = File.Exists(path);
                if (existingFile)
                {
#if UMA_VES
                    VesBuildCheckout.EnsureEditable(path); // VES checks the file out through its Perforce build helper
#else
                    AssetDatabase.MakeEditable(path);
#endif
                }
                AddressableAssetGroupSchema restored = group.AddSchema(template);
                if (restored == null)
                    throw new InvalidOperationException($"Failed to restore UMA addressable schema {path}");
                if (!existingFile && restored is BundledAssetGroupSchema bundledSchema)
                    bundledSchema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;
            }
            if (!group.HasSchema<BundledAssetGroupSchema>())
                throw new InvalidOperationException($"{group.Name} requires a BundledAssetGroupSchema in the shared group or default group.");
        }

        public bool Prepare()
        {
			if(Index == null) {
            Index = UMAAssetIndexer.Instance;
			}
            AddressableAssetSettings settings = AddressableUtility.AddressableSettings;
            if (settings == null)
            {
                Debug.LogError("Addressable settings not found!");
                return false;
            }
            retainedSharedGroup = settings.FindGroup(SharedGroupName);
            if (retainedSharedGroup != null)
            {
                RestoreSharedGroupSchemas(retainedSharedGroup);
                //VES added: Rebuild entries and labels in place to preserve the group's asset and schema GUIDs.
                foreach (AddressableAssetEntry entry in new List<AddressableAssetEntry>(retainedSharedGroup.entries))
                    retainedSharedGroup.RemoveAssetEntry(entry, false);
            }
            AddressableItems.Clear();
            UMAAddressablesSupport.Instance.CleanupAddressables(false, true, retainedSharedGroup);
            foreach (Type t in Index.GetTypes())
            {
                UMAAddressablesSupport.Instance.ClearAddressableFlags(t);
            }

            Recipes = new List<UMAPackedRecipeBase>();
            return true;
        }

        public List<string> ProcessItem(AssetItem ai)
        {
            // This generator does not process single items.
            return null;
        }

        /// <summary>
        /// Process the recipes. This generator simply accumulates the recipes for processing
        /// once all recipes are in the list.
        /// </summary>
        /// <param name="recipe"></param>
        public void ProcessRecipe(UMAPackedRecipeBase recipe)
        {
            if (recipe.resourcesOnly)
                return;
            Recipes.Add(recipe);
        }

        private void AddAssetItems(Type t, string DefaultLabel)
        {
            List<AssetItem> Items = Index.GetAssetItems(t);
            foreach (AssetItem item in Items)
            {
                if (AddressableItems.ContainsKey(item))
                {
                    Debug.LogWarning("Duplicate Addressable item found: " + item._Name + " of type " + item._Type.Name);
                    continue;
                }
                AddressableItems.Add(item, new List<string>());
                AddressableItems[item].Add(DefaultLabel);
            }
        }
    }
}
#endif
