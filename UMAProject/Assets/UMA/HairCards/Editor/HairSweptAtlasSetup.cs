using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UMA.HairCards.Editor
{
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    internal static class HairSweptAtlasSetup
    {
        internal const string DiffusePath = "Assets/UMA/SRP/Textures/Hair/HairAtlasDiffuse_New.png";
        // The two long strip rectangles used by the PointySwept example and UMA atlas.
        internal static readonly Rect[] Strips = { new Rect(.46608f,.03607f,.15093f,.94754f), new Rect(.63557f,.03959f,.14935f,.94601f) };
        internal static readonly Rect[] CurlyStrips = { Strips[0], Strips[1], new Rect(.7983f,.0292f,.1918f,.9569f) };
        internal static readonly Rect[] RegularStrips =
        {
            new Rect(.01294f, .13186f, .09351f, .18148f),
            new Rect(.10969f, .12830f, .07596f, .18246f),
            new Rect(.20425f, .12755f, .08492f, .18135f)
        };
        internal static void AddRegularStrips(HairAtlasProfileAsset atlas)
        {
            for (int i = 0; i < RegularStrips.Length; i++)
                if (!atlas.regions.Any(r => r.uvRect == RegularStrips[i])) atlas.CreateRegion("Short haircut strip " + (i + 1), RegularStrips[i]).flipV = true;
        }
        internal static void ConfigureNew(HairAtlasProfileAsset atlas, bool curly = false)
        {
            atlas.albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(DiffusePath);
            atlas.normal = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UMA/SRP/Textures/Hair/HairAtlasNormal_New.png");
            atlas.mask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UMA/SRP/Textures/Hair/HairAtlasAO_New.png");
            // Root gradient only (its G channel is flat). HairAtlas_Flow is a flat 32x32 placeholder, so no flow map.
            atlas.strandIdMap = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UMA/SRP/Textures/Hair/HairAtlasRootTipID_New2.png");
            atlas.regions.Clear();
            if (curly) AddCurlyStrips(atlas); else AddStrips(atlas);
            EditorUtility.SetDirty(atlas);
        }
        internal const string LibraryFolder = "Assets/UMA/SRP/Textures/Hair/Library";
        internal const string ShortTag = HairStrandLibrary.ShortTag;
        internal static string LibraryName(HairStrandStyle style) => "UMA Hair Strands " + style;
        internal static HairAtlasProfileAsset LibraryAtlas(HairStrandStyle style) =>
            AssetDatabase.LoadAssetAtPath<HairAtlasProfileAsset>(HairStrandAtlasWriter.AtlasPath(LibraryFolder + "/" + style, LibraryName(style)));
        /// <summary>Point a new atlas at the shipped strand library textures, with its own copy of the UV sets.</summary>
        internal static bool ConfigureFromLibrary(HairAtlasProfileAsset atlas, HairStrandStyle style)
        {
            HairAtlasProfileAsset library = LibraryAtlas(style);
            if (atlas == null || library == null || library.albedo == null || library.regions.Count == 0) return false;
            atlas.albedo = library.albedo; atlas.normal = library.normal; atlas.mask = library.mask;
            atlas.strandIdMap = library.strandIdMap; atlas.flowMap = library.flowMap;
            atlas.regions.Clear();
            foreach (HairAtlasRegion source in library.regions)
            {
                if (source == null) continue;
                HairAtlasRegion region = atlas.CreateRegion(source.name, source.uvRect, source.weight);
                region.tags = (string[])source.tags.Clone(); region.flipU = source.flipU; region.flipV = source.flipV;
            }
            EditorUtility.SetDirty(atlas);
            return true;
        }
        /// <summary>Ids of the UV sets meant for full-length cards (everything not tagged short).</summary>
        internal static System.Collections.Generic.List<string> LongRegionIds(HairAtlasProfileAsset atlas) =>
            atlas.regions.Where(r => r != null && System.Array.IndexOf(r.tags, ShortTag) < 0).Select(r => r.Id).ToList();
        internal static void AddCurlyStrips(HairAtlasProfileAsset atlas)
        {
            for (int i = 0; i < CurlyStrips.Length; i++)
                if (!atlas.regions.Any(r => r.uvRect == CurlyStrips[i])) atlas.CreateRegion("Curly long strip " + (i + 1), CurlyStrips[i]).flipV = true;
        }
        internal static void AddStrips(HairAtlasProfileAsset atlas)
        {
            for (int i = 0; i < Strips.Length; i++)
                if (!atlas.regions.Any(r => r.uvRect == Strips[i])) atlas.CreateRegion("Swept long strip " + (i+1), Strips[i]).flipV = true;
        }
        internal static void DrawTreeAction(HairCardStage stage, HairGroomNode node)
        {
            if (node.Kind != HairGroomNodeKind.Atlas || node.Group?.atlas == null) return;
            DrawStrandTextures(stage, node);
            using (new EditorGUI.DisabledScope(node.Locked))
            if (GUILayout.Button("Use UMA Short Hair Strips…") && EditorUtility.DisplayDialog("Select Short Hair Atlas Strips?",
                "Add and select the three short strips used by ShortHairPart? Existing UV sets, materials and textures are preserved. Use with HairAtlasDiffuse_New or a matching atlas layout.", "Use Short Strips", "Cancel"))
            {
                var atlas = node.Group.atlas; Undo.RecordObject(atlas, "Add Short Hair UV Strips"); Undo.RecordObject(stage.Groom, "Select Short Hair UV Strips");
                AddRegularStrips(atlas); node.Group.atlasRegionSelection = HairAtlasRegionSelectionMode.Selected;
                node.Group.atlasRegionIds = atlas.regions.Where(r => RegularStrips.Contains(r.uvRect)).Select(r => r.Id).ToList();
                EditorUtility.SetDirty(atlas); stage.TrackResourceEdit(atlas); HairGroomCommands.Commit(stage.Groom, HairPreviewChange.Geometry);
            }
            using (new EditorGUI.DisabledScope(node.Locked))
            if (GUILayout.Button("Use UMA Curly Strips…") && EditorUtility.DisplayDialog("Select Curly Atlas Strips?",
                "Add and select the three long strips used by CurlyVolume? Existing UV sets, materials and textures are preserved.", "Use Curly Strips", "Cancel"))
            {
                var atlas = node.Group.atlas; Undo.RecordObject(atlas, "Add Curly UV Strips"); Undo.RecordObject(stage.Groom, "Select Curly UV Strips");
                AddCurlyStrips(atlas); node.Group.atlasRegionSelection = HairAtlasRegionSelectionMode.Selected;
                node.Group.atlasRegionIds = atlas.regions.Where(r => CurlyStrips.Contains(r.uvRect)).Select(r => r.Id).ToList();
                EditorUtility.SetDirty(atlas); stage.TrackResourceEdit(atlas); HairGroomCommands.Commit(stage.Groom, HairPreviewChange.Geometry);
            }
            using (new EditorGUI.DisabledScope(node.Locked))
            if (GUILayout.Button("Use UMA Swept Strips…"))
            {
                if (!EditorUtility.DisplayDialog("Select Swept Atlas Strips?", "Add the two long UV strips used by the PointySwept example and select them for this group? Existing UV sets and textures are preserved. The layout is shared by HairAtlasDiffuse_New and its variants.", "Use Swept Strips", "Cancel")) return;
                var atlas = node.Group.atlas; Undo.RecordObject(atlas,"Add Swept UV Strips"); Undo.RecordObject(stage.Groom,"Select Swept UV Strips");
                AddStrips(atlas); node.Group.atlasRegionSelection=HairAtlasRegionSelectionMode.Selected;
                node.Group.atlasRegionIds=atlas.regions.Where(r=>Strips.Contains(r.uvRect)).Select(r=>r.Id).ToList();
                EditorUtility.SetDirty(atlas); stage.TrackResourceEdit(atlas); HairGroomCommands.Commit(stage.Groom,HairPreviewChange.Geometry);
            }
        }

        /// <summary>Recipe, atlas, textures and material from a library style. No stage needed.</summary>
        internal static HairAtlasProfileAsset BakeLibraryAtlas(HairStrandStyle style, string folder, string baseName) =>
            HairStrandAtlasWriter.BakeLibraryAtlas(style, folder, baseName);

        private static HairAtlasProfileAsset recipeLookupAtlas;
        private static HairStrandAtlasRecipeAsset recipeLookupResult;
        private static bool recipeLookupValid;

        [InitializeOnLoadMethod]
        private static void WatchRecipes() => EditorApplication.projectChanged += () => recipeLookupValid = false;

        /// <summary>The recipe whose output is this atlas, if any. Cached until the project changes.</summary>
        internal static HairStrandAtlasRecipeAsset FindRecipe(HairAtlasProfileAsset atlas)
        {
            if (atlas == null) return null;
            if (recipeLookupValid && recipeLookupAtlas == atlas && recipeLookupResult != null && recipeLookupResult.output == atlas) return recipeLookupResult;
            recipeLookupAtlas = atlas; recipeLookupResult = null; recipeLookupValid = true;
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(HairStrandAtlasRecipeAsset)))
            {
                var recipe = AssetDatabase.LoadAssetAtPath<HairStrandAtlasRecipeAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (recipe != null && recipe.output == atlas) { recipeLookupResult = recipe; break; }
            }
            return recipeLookupResult;
        }

        private static void DrawStrandTextures(HairCardStage stage, HairGroomNode node)
        {
            var atlas = node.Group.atlas;
            string groomPath = AssetDatabase.GetAssetPath(stage.Groom);
            EditorGUILayout.LabelField("Strand textures", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(node.Locked || string.IsNullOrEmpty(groomPath)))
            using (new EditorGUILayout.HorizontalScope())
                foreach (HairStrandStyle style in System.Enum.GetValues(typeof(HairStrandStyle)))
                    if (GUILayout.Button("Bake " + style + "…"))
                    {
                        BakeIntoGroup(stage, node.Group, style);
                        GUIUtility.ExitGUI();
                    }
            var recipe = FindRecipe(atlas);
            using (new EditorGUI.DisabledScope(recipe == null))
                if (GUILayout.Button("Edit strand recipe")) { Selection.activeObject = recipe; EditorGUIUtility.PingObject(recipe); }
        }

        private static void BakeIntoGroup(HairCardStage stage, HairGroup group, HairStrandStyle style)
        {
            var groom = stage.Groom; var atlas = group.atlas;
            string folder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(groom)).Replace('\\', '/');
            string recipeName = groom.name + " " + style + " Strands";
            HairStrandAtlasRecipeAsset recipe = null;
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(HairStrandAtlasRecipeAsset), new[] { folder }))
            {
                var candidate = AssetDatabase.LoadAssetAtPath<HairStrandAtlasRecipeAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (candidate != null && candidate.name == recipeName && (candidate.output == null || candidate.output == atlas)) { recipe = candidate; break; }
            }
            if (!EditorUtility.DisplayDialog("Bake " + style + " Strand Textures?",
                "Draw " + style.ToString().ToLowerInvariant() + " hair strands into new albedo, normal, AO, strand ID and flow textures next to the groom, and use them in '" + atlas.name + "'.\n\n" +
                "The atlas keeps its asset: its textures are replaced, and one UV set per baked strip is added or updated (matched by name). Other UV sets are kept but no longer selected, because they point at the old texture layout. This group then uses the baked long strips (short strips for a Short Hair group).\n\n" +
                (recipe != null ? "The existing recipe '" + recipeName + "' is reset to the library strips. " : "A recipe '" + recipeName + "' is saved so you can change the strips and bake again. ") +
                "The material is kept; its textures are rebound, and strand map strengths that are 0 are turned on so the new maps show.", "Bake", "Cancel")) return;

            Undo.RecordObject(groom, "Bake Strand Textures");
            if (recipe == null)
            {
                recipe = ScriptableObject.CreateInstance<HairStrandAtlasRecipeAsset>();
                recipe.name = recipeName;
                recipe.style = style;
                recipe.settings = HairStrandLibrary.Create(style) ?? new HairStrandAtlasSettings();
                recipe.output = atlas;
                HairGenerationEditor.SaveResourceNear(groom, recipe, folder);
            }
            else
            {
                Undo.RecordObject(recipe, "Reset Strand Recipe");
                recipe.style = style;
                recipe.settings = HairStrandLibrary.Create(style) ?? new HairStrandAtlasSettings();
                recipe.output = atlas;
                EditorUtility.SetDirty(recipe);
            }
            stage.TrackResourceEdit(recipe);
            bool hadMaterial = atlas.material != null;
            var result = HairStrandAtlasWriter.BakeRecipe(recipe);
            recipeLookupValid = false;
            if (result == null)
            {
                EditorUtility.DisplayDialog("Nothing Baked", "The strand baker returned no pixels. The atlas and its textures were not changed; the recipe was saved.", "OK");
                return;
            }
            if (hadMaterial)
            {
                foreach (var material in new[] { atlas.material, atlas.secondPassMaterial })
                {
                    if (material == null) continue;
                    Undo.RecordObject(material, "Enable Strand Maps");
                    HairStrandAtlasWriter.ApplyStrandDefaults(material, true);
                    stage.TrackResourceEdit(material);
                }
            }
            else if (atlas.material != null) stage.TrackResourceEdit(atlas.material);
            // The old UV sets point at the previous texture layout, and short strips would stretch on
            // long cards, so select only the baked strips of the right length.
            bool wantShort = group.role == HairGroupRole.ShortHair;
            var baked = new System.Collections.Generic.List<string>();
            foreach (HairStrandStrip strip in recipe.settings.strips)
            {
                HairAtlasRegion region = atlas.regions.Find(r => r != null && r.name == strip.name);
                if (region != null && (System.Array.IndexOf(region.tags, ShortTag) >= 0) == wantShort) baked.Add(region.Id);
            }
            if (baked.Count > 0) { group.atlasRegionSelection = HairAtlasRegionSelectionMode.Selected; group.atlasRegionIds = baked; }
            else group.atlasRegionSelection = HairAtlasRegionSelectionMode.All;
            EditorUtility.SetDirty(groom);
            stage.TrackResourceEdit(atlas);
            HairGroomCommands.Commit(groom, HairPreviewChange.Geometry);
            stage.QueuePreviewChange(HairPreviewChange.Materials);
        }
    }
}
