using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace UMA
{

    public class IconCreator : MonoBehaviour
    {
        // RegionToCamera is a simple class that holds a region name and a camera reference.
        // This can be used to associate specific cameras with specific regions of the character for icon creation.
        [Serializable]
        public class CameraRegions 
        {
            public Camera camera;
            public List<string> regions = new List<string>();
            public CameraRegions(string regionName, Camera camera)
            {
                regions = new List<string> { regionName };
                this.camera = camera;
            }
        }

        public string rootFolder = string.Empty;

        [Tooltip("Optional project folder (for example Assets/MyContent/Recipes). When set, 'Render Now' and 'Generate All Icons' render only the wardrobe recipes in it. Leave empty to render every recipe the race can wear.")]
        public string recipeFolder = string.Empty;

        [Tooltip("When enabled, recipes in subfolders of the Recipe Folder are rendered too.")]
        public bool includeRecipeSubfolders = true;

        public DynamicCharacterAvatar avatar;

        [Tooltip("Races to make icons for. 'Render Now' and 'Generate All Icons' change the avatar to each race in turn, render it, then move on to the next. Empty: only the avatar's active race is rendered.")]
        public List<string> racesToRender = new List<string>();

        [Tooltip("In Play Mode, scale the avatar once per race so its bare body (feet to top of head) is Target Character Height tall. All races then fit the same camera framing.")]
        public bool normalizeCharacterHeight = true;

        [Tooltip("Height in metres the avatar's bare body is scaled to when Normalize Character Height is on.")]
        [Min(0.01f)]
        public float targetCharacterHeight = 2.0f;

        private string normalizedRaceName = null;
        private Mesh heightMeasureMesh = null;
        // Counts finished avatar builds, so a race change can wait for the build it started.
        private int avatarUpdateCount = 0;

        // A list of RegionToCamera instances, allowing the user to specify multiple region-camera pairs for icon creation.
        public List<CameraRegions> regionToCameraList = new List<CameraRegions>();

        // Setup.
        public Vector2 IconDimensions = new Vector2(128, 128);

        [Range(1, 4)]
        [Tooltip("Render camera thumbnails at a higher temporary resolution before downsampling. 2 is recommended.")]
        public int CaptureSupersampling = 2;

        [Tooltip("Resize texture-derived thumbnails to Icon Dimensions instead of preserving the source crop resolution.")]
        public bool ResizeTextureDerivedThumbnails = false;

        public float PreviewSize = 128.0f;
        public float scrollAreaHeight = 90.0f;
        public int currentCameraIndex = 0;
        private Vector2 previewScrollPosition = Vector2.zero;
        private int selectedRegionIndex = 0;
        private bool showRegionDropdown = false;
        private GUISkin skin = null;
        private Texture2D flatNormal = null;
        private Texture2D flatHover = null;
        private Texture2D flatActive = null;
        private string currentStatus = "";
        private bool isRendering = false;
        [Range(-1.0f, 1.0f)]
        public float brightness = 0.0f;
        [Range(-1.0f, 1.0f)]
        public float contrast = 0.0f;

        Texture2D MakeTex(Color c)
        {
            var tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, c);
            tex.Apply();
            return tex;
        }

        private void OnEnable()
        {

        }

        public void EnsureSkin()
        {
            if (skin == null)
            {
                skin = ScriptableObject.Instantiate(GUI.skin);

                flatNormal = MakeTex(new Color(0.25f, 0.25f, 0.25f)); // normal
                flatHover = MakeTex(new Color(0.30f, 0.30f, 0.30f)); // hover
                flatActive = MakeTex(new Color(0.20f, 0.20f, 0.20f)); // click

                skin.button.normal.background = flatNormal;
                skin.button.hover.background = flatHover;
                skin.button.active.background = flatActive;
                skin.button.focused.background = flatNormal; // optional

                skin.button.border = new RectOffset(0, 0, 0, 0);
                skin.button.padding = new RectOffset(8, 8, 4, 4);
            }
        }

        private void OnDisable()
        {
            if (skin != null)
            {
                DestroyImmediate(skin);
                skin = null;
            }
            if (flatNormal != null)
            {
                DestroyImmediate(flatNormal);
                flatNormal = null;
            }
            if (flatHover != null)
            {
                DestroyImmediate(flatHover);
                flatHover = null;
            }
            if (flatActive != null)
            {
                DestroyImmediate(flatActive);
                flatActive = null;
            }
            if (heightMeasureMesh != null)
            {
                DestroyImmediate(heightMeasureMesh);
                heightMeasureMesh = null;
            }
        }



        private void OnGUI()
        {
            EnsureSkin();
            var oldSkin = GUI.skin; 
            GUI.skin = skin;
            //GUILayout.BeginArea(new Rect(10f, 10f, Mathf.Max(100f, Screen.width - 20f), Mathf.Max(100f, Screen.height - 20f)), GUI.skin.box);

            DrawCameraRegionPreviews();
            //GUILayout.Space(10f);
            DrawRegionControls();

            //GUILayout.EndArea();
            GUI.skin = oldSkin;
        }

        private void DrawCameraRegionPreviews()
        {
            float previewWidth = Mathf.Max(64f, PreviewSize); ;
            float previewHeight = Mathf.Max(64f, PreviewSize);
            float scrollHeight = previewHeight + scrollAreaHeight;

            previewScrollPosition = GUILayout.BeginScrollView(previewScrollPosition, GUILayout.Height(scrollHeight));
            GUILayout.BeginHorizontal();

            if (regionToCameraList == null || regionToCameraList.Count == 0)
            {
                GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(previewWidth + 20f));
                GUILayout.Label("No camera regions configured.");
                GUILayout.EndVertical();
            }
            else
            {
                for (int i = 0; i < regionToCameraList.Count; i++)
                {
                    DrawCameraRegionPreview(regionToCameraList[i], i, previewWidth, previewHeight);
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
        }

        private void DrawCameraRegionPreview(CameraRegions cameraRegions, int index, float previewWidth, float previewHeight)
        {
            bool isValid = ValidateCameraRegion(cameraRegions, out string validationMessage);
            string heading = cameraRegions != null && cameraRegions.camera != null ? cameraRegions.camera.name : $"Camera {index + 1}";

            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(previewWidth + 20f));
            GUILayout.Label(heading);

            Rect previewRect = GUILayoutUtility.GetRect(previewWidth, previewHeight, GUILayout.Width(previewWidth), GUILayout.Height(previewHeight));
            if (isValid)
            {
                GUI.DrawTexture(previewRect, cameraRegions.camera.targetTexture, ScaleMode.ScaleToFit, false);
            }
            else
            {
                GUI.Box(previewRect, validationMessage);
            }

            if (!string.IsNullOrEmpty(validationMessage))
            {
                GUILayout.Label(validationMessage);
            }


            if (cameraRegions != null && cameraRegions.regions != null && cameraRegions.regions.Count > 0)
            {
                GUILayout.Label(GetCameraRegionLabel(cameraRegions));
            }
            else
            {
                GUILayout.Label("No regions assigned.");
            }

            GUILayout.EndVertical();
        }

        private string GetCameraRegionLabel(CameraRegions cameraRegions)
        {
            if (cameraRegions == null || cameraRegions.camera == null)
            {
                return "Unassigned Camera";
            }
            string regionNames = cameraRegions.regions != null && cameraRegions.regions.Count > 0
                ? string.Join(", ", cameraRegions.regions)
                : "No regions";
            if (regionNames.Length > 30)
            {
                regionNames = regionNames.Substring(0, 27) + "...";
            }
            return regionNames;
        }


        private void DrawRegionControls()
        {
            List<string> raceRegions = GetRaceRegionsFromAvatarRaceData();
            SyncSelectedRegion(raceRegions);

            GUILayout.Label("Icon Creation", GUI.skin.box);
            GUILayout.Label("Select the region to render, and click 'Render Now' to generate icons for the current wearable items in that region");
            GUILayout.Label("Click 'Generate All Icons' to render icons for all wearable items across all regions.");
            GUILayout.Label("When a Recipe Folder is set on the Icon Creator, both buttons render only the wearable recipes in that folder.");
            GUILayout.Label("When Races To Render lists races, both buttons change the avatar to each race in turn and render it, then change back.");
            GUILayout.Label("Icons will be saved to: " + GetIconRootDisplayPath() + "/<Region>/<Race>");
            GUILayout.Label("(The Icons folder inside the Recipe Folder when one is set, otherwise the Root Folder of the Icon Creator component)", GUILayout.ExpandWidth(false));
        
            GUILayout.BeginHorizontal();
            GUILayout.Label("Region to Render", GUILayout.Width(110f));

            bool hasRaceRegions = raceRegions != null && raceRegions.Count > 0;
            GUI.enabled = hasRaceRegions && !isRendering;

            string selectedRegionLabel = hasRaceRegions ? raceRegions[selectedRegionIndex] : "No regions available";
            if (GUILayout.Button(selectedRegionLabel, GUILayout.Width(220f)))
            {
                showRegionDropdown = !showRegionDropdown;
            }

            if (GUILayout.Button("Render Now", GUILayout.Width(100f)))
            {
                string region = hasRaceRegions ? raceRegions[selectedRegionIndex] : null;
                if (!string.IsNullOrEmpty(region))
                {
                    StartCoroutine(RenderRegion(region));
                }
            }

            if (GUILayout.Button("Generate All Icons", GUILayout.Width(140f)))
            {
                StartCoroutine(RenderAllRegions());
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();

            DrawRaceControls();
            DrawRecipeFolderControls();

            if (!hasRaceRegions)
            {
                GUILayout.Label("Assign an avatar with active race data to select a region.");
                showRegionDropdown = false;
                return;
            }

            if (showRegionDropdown)
            {
                GUILayout.BeginVertical(/*GUI.skin.box*/);
                for (int i = 0; i < raceRegions.Count; i++)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("", GUILayout.Width(110f));
                    if (GUILayout.Button(raceRegions[i], GUILayout.Width(220f)))
                    {
                        selectedRegionIndex = i;
                        showRegionDropdown = false;
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();
            }
        }

        private void DrawRaceControls()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Races", GUILayout.Width(110f));
            List<string> races = GetRacesToRender();
            string activeRace = avatar != null && avatar.activeRace != null ? avatar.activeRace.name : string.Empty;
            GUILayout.Label(races.Count == 0
                ? $"Active race only ('{activeRace}'). Add races to Races To Render on the Icon Creator to render several, one after another."
                : $"Each in turn: {string.Join(", ", races)}");
            GUILayout.EndHorizontal();
        }

        private void DrawRecipeFolderControls()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Recipe Folder", GUILayout.Width(110f));
#if UNITY_EDITOR
            string folderLabel;
            if (string.IsNullOrWhiteSpace(recipeFolder))
            {
                folderLabel = "Not set: every recipe the race can wear is rendered.";
            }
            else
            {
                string folderAssetPath = GetRecipeFolderAssetPath();
                folderLabel = string.IsNullOrEmpty(folderAssetPath)
                    ? $"'{recipeFolder}' is not a project folder: nothing will be rendered until it is fixed or cleared."
                    : $"Only recipes in {folderAssetPath}{(includeRecipeSubfolders ? " (and its subfolders)" : string.Empty)} are rendered.";
            }
            GUILayout.Label(folderLabel);
#else
            GUILayout.Label("Not used in a player build: every recipe the race can wear is rendered.");
#endif
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(currentStatus))
            {
                GUILayout.Label(currentStatus);
            }
        }


        private sealed class ThumbnailGenerationItem
        {
            public string OutputPath;
            public UMAWardrobeRecipe SourceRecipe;
            public UMAWardrobeRecipe RenderRecipe;
        }

#if UNITY_EDITOR
        private sealed class ThumbnailReferenceSnapshot
        {
            public WardrobeRecipeThumb Thumbnail;
            public string AssetPath;
        }

        // Owns the temporary reference changes required to release Unity's handles on thumbnails.
        // Dispose restores those references and managed atlases even when rendering is interrupted.
        private sealed class ThumbnailGenerationSession : IDisposable
        {
            private readonly List<ThumbnailGenerationItem> items;
            private readonly List<ThumbnailReferenceSnapshot> references;
            private readonly List<string> atlasAssetPaths;
            private bool recipesChanged;

            public ThumbnailGenerationSession(
                List<ThumbnailGenerationItem> items,
                List<ThumbnailReferenceSnapshot> references,
                List<string> atlasAssetPaths)
            {
                this.items = items;
                this.references = references;
                this.atlasAssetPaths = atlasAssetPaths;
            }

            public void MarkRecipeChanged()
            {
                recipesChanged = true;
            }

            public void Dispose()
            {
                for (int i = 0; i < atlasAssetPaths.Count; i++)
                {
                    AssetDatabase.LoadAssetAtPath<UnityEngine.U2D.SpriteAtlas>(atlasAssetPaths[i]);
                }

                bool referencesRestored = true;
                for (int i = 0; i < references.Count; i++)
                {
                    ThumbnailReferenceSnapshot reference = references[i];
                    try
                    {
                        if (reference.Thumbnail != null)
                        {
                            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(reference.AssetPath);
                            reference.Thumbnail.thumb = sprite;
                            referencesRestored &= sprite != null;
                        }
                    }
                    catch (Exception exception)
                    {
                        referencesRestored = false;
                        Debug.LogException(exception);
                    }
                }

                for (int i = 0; i < items.Count; i++)
                {
                    UMAWardrobeRecipe renderRecipe = items[i].RenderRecipe;
                    if (renderRecipe == null || renderRecipe == items[i].SourceRecipe)
                    {
                        continue;
                    }

                    try
                    {
                        DestroyDetachedRecipe(renderRecipe);
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                    }
                }

                if (recipesChanged && referencesRestored)
                {
                    try
                    {
                        AssetDatabase.SaveAssets();
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                    }
                }
                else if (recipesChanged)
                {
                    Debug.LogError(
                        "IconCreator: Thumbnail references could not be restored. " +
                        "Recipe changes were not saved to protect the original assets.");
                }
            }
        }
#else
        private sealed class ThumbnailGenerationSession : IDisposable
        {
            public void Dispose()
            {
            }
        }
#endif

        private IEnumerator RenderRegion(string region)
        {
            if (string.IsNullOrEmpty(region))
            {
                currentStatus = "No region selected for rendering.";
                return EmptyRoutine();
            }
            return RenderForEachRace(() => new List<string> { region }, $"region '{region}'");
        }

        private IEnumerator RenderAllRegions()
        {
            return RenderForEachRace(
                () =>
                {
                    Dictionary<string, List<UMATextRecipe>> availableRecipes = avatar != null ? avatar.AvailableRecipes : null;
                    return availableRecipes != null ? new List<string>(availableRecipes.Keys) : new List<string>();
                },
                "all regions");
        }

        private static IEnumerator EmptyRoutine()
        {
            yield break;
        }

        private sealed class RenderRunResult
        {
            public int RecipeCount;
            public string Message = string.Empty;
        }

        private sealed class RaceChangeResult
        {
            public bool Succeeded;
            public string Message = string.Empty;
        }

        /// <summary>
        /// Runs a render for the active race, or, when Races To Render lists races, for each of them in turn: change
        /// the avatar to the race, wait for it to build (and be scaled to the target height), render, then move on.
        /// The avatar is put back on its original race at the end.
        /// </summary>
        private IEnumerator RenderForEachRace(Func<List<string>> getRegions, string scopeLabel)
        {
            if (isRendering || avatar == null)
            {
                yield break;
            }
            if (!CheckRecipeFolderUsable())
            {
                yield break;
            }

            isRendering = true;
            try
            {
                List<string> races = GetRacesToRender();
                if (races.Count == 0)
                {
                    var single = new RenderRunResult();
                    IEnumerator run = RenderRegionsForActiveRace(getRegions(), single);
                    while (run.MoveNext())
                    {
                        yield return run.Current;
                    }
                    currentStatus = single.Message;
                    yield break;
                }

                string originalRace = avatar.activeRace != null ? avatar.activeRace.name : string.Empty;
                int totalRecipes = 0;
                var rendered = new List<string>();
                var notRendered = new List<string>();
                for (int i = 0; i < races.Count; i++)
                {
                    string race = races[i];
                    currentStatus = $"Race {i + 1}/{races.Count}: changing to '{race}'...";
                    var change = new RaceChangeResult();
                    IEnumerator changing = ChangeRaceAndWait(race, change);
                    while (changing.MoveNext())
                    {
                        yield return changing.Current;
                    }
                    if (!change.Succeeded)
                    {
                        notRendered.Add($"{race}: {change.Message}");
                        Debug.LogWarning($"IconCreator: race '{race}' skipped: {change.Message}");
                        continue;
                    }

                    var result = new RenderRunResult();
                    IEnumerator run = RenderRegionsForActiveRace(getRegions(), result);
                    while (run.MoveNext())
                    {
                        if (!string.IsNullOrEmpty(currentStatus) && !currentStatus.StartsWith("Race "))
                        {
                            currentStatus = $"Race {i + 1}/{races.Count} '{race}': {currentStatus}";
                        }
                        yield return run.Current;
                    }
                    if (result.RecipeCount > 0)
                    {
                        totalRecipes += result.RecipeCount;
                        rendered.Add($"{race} ({result.RecipeCount})");
                    }
                    else
                    {
                        notRendered.Add($"{race}: {result.Message}");
                    }
                }

                if (!string.IsNullOrEmpty(originalRace) && avatar.activeRace != null && avatar.activeRace.name != originalRace)
                {
                    currentStatus = $"Changing back to '{originalRace}'...";
                    IEnumerator restoring = ChangeRaceAndWait(originalRace, new RaceChangeResult());
                    while (restoring.MoveNext())
                    {
                        yield return restoring.Current;
                    }
                }

                string summary = $"Finished {scopeLabel} for {rendered.Count} of {races.Count} race(s): {totalRecipes} recipe(s)" +
                    (rendered.Count > 0 ? " - " + string.Join(", ", rendered) : string.Empty) + ".";
                if (notRendered.Count > 0)
                {
                    summary += $" Nothing rendered for {notRendered.Count} race(s), see Console.";
                    Debug.LogWarning("IconCreator: nothing rendered for:\n- " + string.Join("\n- ", notRendered));
                }
                currentStatus = summary;
                Debug.Log("IconCreator: " + summary);
            }
            finally
            {
                isRendering = false;
            }
        }

        /// <summary>The valid races of Races To Render, in order and without repeats. Empty: use the active race.</summary>
        private List<string> GetRacesToRender()
        {
            var races = new List<string>();
            if (racesToRender == null)
            {
                return races;
            }
            var seen = new HashSet<string>();
            for (int i = 0; i < racesToRender.Count; i++)
            {
                string race = racesToRender[i];
                if (!string.IsNullOrWhiteSpace(race) && seen.Add(race))
                {
                    races.Add(race);
                }
            }
            return races;
        }

        /// <summary>Changes the avatar to a race and waits until it is built (and scaled) as that race.</summary>
        private IEnumerator ChangeRaceAndWait(string raceName, RaceChangeResult result)
        {
            const float timeoutSeconds = 120f;
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (avatar.UpdatePending())
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    result.Message = "the avatar was still building after " + timeoutSeconds + " s";
                    yield break;
                }
                yield return null;
            }

            if (avatar.activeRace != null && avatar.activeRace.name == raceName && avatar.activeRace.data != null)
            {
                result.Succeeded = true;
                yield break;
            }
            if (UMAAssetIndexer.Instance == null || UMAAssetIndexer.Instance.GetRace(raceName) == null)
            {
                result.Message = "no race with that name is in the library";
                yield break;
            }

            int updatesBefore = avatarUpdateCount;
            if (!avatar.ChangeRace(raceName, DynamicCharacterAvatar.ChangeRaceOptions.useDefaults, true))
            {
                result.Message = "the avatar refused the race change (a build was still pending)";
                yield break;
            }
            while (avatarUpdateCount == updatesBefore || avatar.UpdatePending())
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    result.Message = "the avatar did not finish building as this race within " + timeoutSeconds + " s";
                    yield break;
                }
                yield return null;
            }
            if (avatar.activeRace == null || avatar.activeRace.name != raceName)
            {
                result.Message = "the avatar did not change to this race";
                yield break;
            }

            // One more frame so the cameras see the character at its new size.
            yield return null;
            result.Succeeded = true;
        }

        // Renders every recipe of the given regions that the active race can wear. When a Recipe Folder is set,
        // only the recipes in that folder are rendered, whichever button started the run.
        private IEnumerator RenderRegionsForActiveRace(List<string> regions, RenderRunResult result)
        {
            if (regions == null || regions.Count == 0)
            {
                result.Message = "the race has no regions with recipes";
                yield break;
            }
            if (!TryGetRecipeFolderFilter(regions, out Predicate<UMAWardrobeRecipe> recipeFilter, out string folderNote))
            {
                result.Message = currentStatus;
                yield break;
            }

            ThumbnailGenerationSession session = null;
            try
            {
                Dictionary<string, List<ThumbnailGenerationItem>> preparedRecipes =
                    PrepareThumbnailGeneration(regions, out session, recipeFilter);
                int recipeCount = 0;
                foreach (List<ThumbnailGenerationItem> items in preparedRecipes.Values)
                {
                    recipeCount += items.Count;
                }
#if UNITY_EDITOR
                yield return Resources.UnloadUnusedAssets();
                AssetDatabase.ReleaseCachedFileHandles();
#endif
                for (int i = 0; i < regions.Count; i++)
                {
                    string region = regions[i];
                    if (preparedRecipes.TryGetValue(region, out List<ThumbnailGenerationItem> regionRecipes) &&
                        regionRecipes.Count > 0)
                    {
                        IEnumerator renderer = RenderPreparedRegion(
                            region,
                            regionRecipes,
                            session);
                        while (renderer.MoveNext())
                        {
                            yield return renderer.Current;
                        }
                    }
                }

                string scope = regions.Count == 1 ? $"region '{regions[0]}'" : $"{regions.Count} regions";
                string raceName = avatar.activeRace != null ? avatar.activeRace.name : string.Empty;
                result.RecipeCount = recipeCount;
                result.Message = recipeCount > 0
                    ? $"Finished rendering {recipeCount} recipe(s) in {scope} for '{raceName}'{folderNote}."
                    : $"No recipe in {scope} is available to '{raceName}'.";
            }
            finally
            {
                session?.Dispose();
            }
        }

        /// <summary>
        /// When a Recipe Folder is set, checks it is a project folder holding wardrobe recipes; otherwise sets the
        /// status and returns false, so a bad folder renders nothing (for any race) rather than everything.
        /// </summary>
        private bool CheckRecipeFolderUsable()
        {
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(recipeFolder))
            {
                return true;
            }
            string folderAssetPath = GetRecipeFolderAssetPath();
            if (string.IsNullOrEmpty(folderAssetPath))
            {
                currentStatus = $"Recipe Folder '{recipeFolder}' is not a folder in this project. Nothing was rendered: fix or clear the Recipe Folder.";
                Debug.LogWarning("IconCreator: " + currentStatus);
                return false;
            }
            if (FindWardrobeRecipePathsInFolder(folderAssetPath, includeRecipeSubfolders).Count == 0)
            {
                currentStatus = $"No wardrobe recipes found in {folderAssetPath}. Nothing was rendered.";
                Debug.LogWarning("IconCreator: " + currentStatus);
                return false;
            }
#endif
            return true;
        }

        /// <summary>
        /// Builds the recipe filter for a run. Returns true with a null filter when no Recipe Folder is set (every
        /// recipe is rendered). With a Recipe Folder set, the filter keeps only the recipes in it; when the folder is
        /// not usable or holds nothing for these regions, returns false so nothing is rendered, never everything.
        /// </summary>
        private bool TryGetRecipeFolderFilter(
            List<string> regions,
            out Predicate<UMAWardrobeRecipe> recipeFilter,
            out string folderNote)
        {
            recipeFilter = null;
            folderNote = string.Empty;
#if UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(recipeFolder))
            {
                return true;
            }

            string folderAssetPath = GetRecipeFolderAssetPath();
            if (string.IsNullOrEmpty(folderAssetPath))
            {
                currentStatus = $"Recipe Folder '{recipeFolder}' is not a folder in this project. Nothing was rendered: fix or clear the Recipe Folder.";
                Debug.LogWarning("IconCreator: " + currentStatus);
                return false;
            }

            HashSet<string> folderRecipePaths = FindWardrobeRecipePathsInFolder(folderAssetPath, includeRecipeSubfolders);
            if (folderRecipePaths.Count == 0)
            {
                currentStatus = $"No wardrobe recipes found in {folderAssetPath}. Nothing was rendered.";
                Debug.LogWarning("IconCreator: " + currentStatus);
                return false;
            }

            // Recipes in the folder that the active race cannot wear are listed, so it is clear why they get no icon.
            string raceName = avatar.activeRace != null ? avatar.activeRace.name : string.Empty;
            var regionSet = new HashSet<string>(regions);
            var availablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int inRegions = 0;
            Dictionary<string, List<UMATextRecipe>> availableRecipes = avatar.AvailableRecipes;
            if (availableRecipes != null)
            {
                foreach (KeyValuePair<string, List<UMATextRecipe>> pair in availableRecipes)
                {
                    for (int i = 0; i < pair.Value.Count; i++)
                    {
                        UMAWardrobeRecipe recipe = pair.Value[i] as UMAWardrobeRecipe;
                        string recipePath = recipe != null ? AssetDatabase.GetAssetPath(recipe) : null;
                        if (string.IsNullOrEmpty(recipePath) || !folderRecipePaths.Contains(recipePath))
                        {
                            continue;
                        }
                        availablePaths.Add(recipePath);
                        if (regionSet.Contains(pair.Key))
                        {
                            inRegions++;
                        }
                    }
                }
            }

            var skipped = new List<string>();
            foreach (string recipePath in folderRecipePaths)
            {
                if (!availablePaths.Contains(recipePath))
                {
                    skipped.Add(Path.GetFileNameWithoutExtension(recipePath));
                }
            }
            if (skipped.Count > 0)
            {
                skipped.Sort(StringComparer.OrdinalIgnoreCase);
                Debug.LogWarning(
                    $"IconCreator: {skipped.Count} wardrobe recipe(s) in {folderAssetPath} are not available to race '{raceName}' " +
                    "(not indexed, or not compatible with the race) and get no icon:\n- " + string.Join("\n- ", skipped));
            }

            if (inRegions == 0)
            {
                currentStatus = regions.Count == 1
                    ? $"No recipe in {folderAssetPath} for region '{regions[0]}' is available to race '{raceName}'. Nothing was rendered."
                    : $"None of the {folderRecipePaths.Count} recipe(s) in {folderAssetPath} are available to race '{raceName}'. Nothing was rendered.";
                return false;
            }

            recipeFilter = recipe => recipe != null && folderRecipePaths.Contains(AssetDatabase.GetAssetPath(recipe));
            folderNote = $" from {folderAssetPath}" +
                (skipped.Count > 0 ? $" ({skipped.Count} in the folder not available to '{raceName}', see Console)" : string.Empty);
#endif
            return true;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Returns the Recipe Folder as a project-relative path (Assets/... or Packages/...),
        /// or null when it is empty or not an existing project folder.
        /// </summary>
        public string GetRecipeFolderAssetPath()
        {
            return ToProjectFolderAssetPath(recipeFolder);
        }

        public static string ToProjectFolderAssetPath(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                return null;
            }

            string normalizedFolder = folder.Replace('\\', '/').Trim().TrimEnd('/');
            string projectPath = Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');
            if (normalizedFolder.StartsWith(projectPath + "/", StringComparison.OrdinalIgnoreCase))
            {
                normalizedFolder = normalizedFolder.Substring(projectPath.Length + 1);
            }

            return AssetDatabase.IsValidFolder(normalizedFolder) ? normalizedFolder : null;
        }

        public static HashSet<string> FindWardrobeRecipePathsInFolder(string folderAssetPath, bool includeSubfolders)
        {
            var recipePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(folderAssetPath))
            {
                return recipePaths;
            }

            string[] guids = AssetDatabase.FindAssets("t:" + nameof(UMAWardrobeRecipe), new[] { folderAssetPath });
            for (int i = 0; i < guids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(assetPath))
                {
                    continue;
                }
                if (!includeSubfolders &&
                    !string.Equals(Path.GetDirectoryName(assetPath).Replace('\\', '/'), folderAssetPath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                recipePaths.Add(assetPath);
            }
            return recipePaths;
        }
#endif

        private Dictionary<string, List<ThumbnailGenerationItem>> PrepareThumbnailGeneration(
            List<string> regions,
            out ThumbnailGenerationSession session,
            Predicate<UMAWardrobeRecipe> recipeFilter = null)
        {
            session = null;
            var result = new Dictionary<string, List<ThumbnailGenerationItem>>();
            Dictionary<string, List<UMATextRecipe>> availableRecipes = avatar.AvailableRecipes;
            if (availableRecipes == null || avatar.activeRace.racedata == null)
            {
                return result;
            }

            string raceName = avatar.activeRace.racedata.raceName;
            var allItems = new List<ThumbnailGenerationItem>();
            for (int regionIndex = 0; regionIndex < regions.Count; regionIndex++)
            {
                string region = regions[regionIndex];
                var preparedRegion = new List<ThumbnailGenerationItem>();
                result.Add(region, preparedRegion);
                if (!availableRecipes.TryGetValue(region, out List<UMATextRecipe> regionRecipes))
                {
                    continue;
                }

                string outputFolder = GetOutputFolder(region, raceName);
                for (int recipeIndex = 0; recipeIndex < regionRecipes.Count; recipeIndex++)
                {
                    UMAWardrobeRecipe sourceRecipe = regionRecipes[recipeIndex] as UMAWardrobeRecipe;
                    if (sourceRecipe == null || (recipeFilter != null && !recipeFilter(sourceRecipe)))
                    {
                        continue;
                    }

                    var item = new ThumbnailGenerationItem
                    {
                        OutputPath = GetThumbnailOutputPath(sourceRecipe, raceName, outputFolder),
                        SourceRecipe = sourceRecipe,
                        RenderRecipe = sourceRecipe
                    };
#if UNITY_EDITOR
                    item.RenderRecipe = CreateDetachedRecipe(sourceRecipe);
#endif
                    preparedRegion.Add(item);
                    allItems.Add(item);
                }
            }

#if UNITY_EDITOR
            UMAWardrobeRecipe[] sourceRecipes = GetDistinctSourceRecipes(allItems);
            if (sourceRecipes.Length > 0)
            {
                Undo.RecordObjects(sourceRecipes, "Update Wardrobe Recipe Thumbnails");
            }
            var references = new List<ThumbnailReferenceSnapshot>();
            var atlasAssetPaths = new List<string>();
            session = new ThumbnailGenerationSession(allItems, references, atlasAssetPaths);
            ReleaseManagedThumbnailAtlases(atlasAssetPaths);
            ReleaseThumbnailReferences(availableRecipes, allItems, references);
#else
            session = new ThumbnailGenerationSession();
#endif
            return result;
        }

#if UNITY_EDITOR
        private static UMAWardrobeRecipe[] GetDistinctSourceRecipes(List<ThumbnailGenerationItem> items)
        {
            var recipes = new List<UMAWardrobeRecipe>();
            var seen = new HashSet<UMAWardrobeRecipe>();
            for (int i = 0; i < items.Count; i++)
            {
                UMAWardrobeRecipe recipe = items[i].SourceRecipe;
                if (recipe != null && seen.Add(recipe))
                {
                    recipes.Add(recipe);
                }
            }
            return recipes.ToArray();
        }

        private void ReleaseThumbnailReferences(
            Dictionary<string, List<UMATextRecipe>> availableRecipes,
            List<ThumbnailGenerationItem> items,
            List<ThumbnailReferenceSnapshot> references)
        {
            // UnloadUnusedAssets cannot release a thumbnail while a loaded recipe still references it.
            // Only references to files being regenerated are cleared, and the session restores them by path.
            var outputAssetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
            {
                string assetPath = GetAssetRelativePath(items[i].OutputPath);
                if (!string.IsNullOrEmpty(assetPath))
                {
                    outputAssetPaths.Add(assetPath.Replace('\\', '/'));
                }
            }

            var visitedRecipes = new HashSet<UMAWardrobeRecipe>();
            foreach (KeyValuePair<string, List<UMATextRecipe>> pair in availableRecipes)
            {
                List<UMATextRecipe> recipes = pair.Value;
                for (int recipeIndex = 0; recipeIndex < recipes.Count; recipeIndex++)
                {
                    UMAWardrobeRecipe recipe = recipes[recipeIndex] as UMAWardrobeRecipe;
                    if (recipe == null || !visitedRecipes.Add(recipe) || recipe.wardrobeRecipeThumbs == null)
                    {
                        continue;
                    }

                    for (int thumbnailIndex = 0; thumbnailIndex < recipe.wardrobeRecipeThumbs.Count; thumbnailIndex++)
                    {
                        WardrobeRecipeThumb thumbnail = recipe.wardrobeRecipeThumbs[thumbnailIndex];
                        if (thumbnail == null || thumbnail.thumb == null)
                        {
                            continue;
                        }

                        string assetPath = AssetDatabase.GetAssetPath(thumbnail.thumb).Replace('\\', '/');
                        if (!outputAssetPaths.Contains(assetPath))
                        {
                            continue;
                        }

                        references.Add(new ThumbnailReferenceSnapshot
                        {
                            Thumbnail = thumbnail,
                            AssetPath = assetPath
                        });
                        thumbnail.thumb = null;
                    }
                }
            }

            foreach (string assetPath in outputAssetPaths)
            {
                UnloadThumbnailAsset(assetPath);
            }
            AssetDatabase.ReleaseCachedFileHandles();
        }

        private static UMAWardrobeRecipe CreateDetachedRecipe(UMAWardrobeRecipe sourceRecipe)
        {
            // Rendering uses a transient clone so the source recipe can release its thumbnail Sprite
            // without removing the wardrobe data needed to build the character.
            UMAWardrobeRecipe renderRecipe = Instantiate(sourceRecipe);
            try
            {
                renderRecipe.name = sourceRecipe.name;
                renderRecipe.hideFlags = HideFlags.HideAndDontSave;
                renderRecipe.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb>();
                return renderRecipe;
            }
            catch
            {
                DestroyDetachedRecipe(renderRecipe);
                throw;
            }
        }

        private static void DestroyDetachedRecipe(UMAWardrobeRecipe recipe)
        {
            UMAUtils.DestroySceneObject(recipe);
        }

        private static void UnloadThumbnailAsset(string assetPath)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite == null)
            {
                return;
            }

            Resources.UnloadAsset(sprite);
        }

        private void ReleaseManagedThumbnailAtlases(List<string> atlasAssetPaths)
        {
            // A loaded atlas can retain the source Sprite after recipe references are cleared. Unload only
            // atlases created under this Icon Creator root, then reload them when the session is disposed.
            string atlasFolder = GetManagedAtlasAssetFolder();
            UnityEngine.U2D.SpriteAtlas[] loadedAtlases =
                Resources.FindObjectsOfTypeAll<UnityEngine.U2D.SpriteAtlas>();
            for (int i = 0; i < loadedAtlases.Length; i++)
            {
                UnityEngine.U2D.SpriteAtlas atlas = loadedAtlases[i];
                string atlasPath = AssetDatabase.GetAssetPath(atlas).Replace('\\', '/');
                if (!atlasPath.StartsWith(atlasFolder + "/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                atlasAssetPaths.Add(atlasPath);
                Resources.UnloadAsset(atlas);
            }
        }

        private string GetManagedAtlasAssetFolder()
        {
            string normalizedRootFolder = NormalizeRootFolder(rootFolder).Replace('\\', '/').Trim('/');
            return string.IsNullOrEmpty(normalizedRootFolder)
                ? "Assets/SpriteAtlases"
                : "Assets/" + normalizedRootFolder + "/SpriteAtlases";
        }
#endif

        private IEnumerator RenderPreparedRegion(
            string region,
            List<ThumbnailGenerationItem> recipes,
            ThumbnailGenerationSession session)
        {
            var ugb = UMAAssetIndexer.Instance.Generator;
            currentStatus = $"Rendering region: {region}";
            for (int i = 0; i < recipes.Count; i++)
            {
                ThumbnailGenerationItem item = recipes[i];
                UMAWardrobeRecipe uwr = item.RenderRecipe;
                if (uwr.thumbnailFromTexture)
                {
                    string textureOutputPath = GenerateThumbnailFromRecipeTexture(
                        uwr,
                        item.OutputPath);
                    if (!string.IsNullOrEmpty(textureOutputPath))
                    {
#if UNITY_EDITOR
                        if (UpdateWardrobeRecipeThumb(item.SourceRecipe, textureOutputPath))
                        {
                            session.MarkRecipeChanged();
                        }
#endif
                        currentStatus = $"Generated texture thumbnail for recipe: {uwr.name}";
                    }
                    else
                    {
                        currentStatus = $"Failed to generate texture thumbnail for recipe: {uwr.name} (no texture found in recipe)";
                    }
                    continue;
                }

                currentStatus = $"Rendering recipe: {uwr.name} for region: {region}";
                avatar.ClearWearableItems(region);
                avatar.SetWearableItem(uwr);
                avatar.BuildCharacter();
                ugb.GenerateSingleUMA(avatar, true);
                yield return null;
                avatar.ClearWearableItems(region);

                CameraRegions cameraRegions = GetCameraRegionsForRegion(region);
                if (cameraRegions == null)
                {
                    currentStatus = $"No camera configured for region: {region}";
                    continue;
                }
                if (cameraRegions.camera == null)
                {
                    currentStatus = $"Camera is missing for region: {region}";
                    continue;
                }
                if (cameraRegions.camera.targetTexture == null)
                {
                    currentStatus = $"Camera target texture is missing for region: {region}";
                    continue;
                }
                if (!CaptureRenderTextureToPng(cameraRegions.camera, item.OutputPath))
                {
                    currentStatus = $"Failed to capture icon for recipe: {uwr.name}";
                    continue;
                }

#if UNITY_EDITOR
                if (UpdateWardrobeRecipeThumb(item.SourceRecipe, item.OutputPath))
                {
                    session.MarkRecipeChanged();
                }
#endif
            }
            currentStatus = $"Finished rendering region: {region}";
        }

        private string GenerateThumbnailFromRecipeTexture(UMAWardrobeRecipe uwr, string outputPath)
        {
            if (uwr == null)
            {
                return null;
            }

            // Unpack the recipe to access slot/overlay data
            UMAData.UMARecipe umaRecipe = uwr.GetCachedRecipe();
            if (umaRecipe == null || umaRecipe.slotDataList == null || umaRecipe.slotDataList.Length == 0)
            {
                Debug.LogWarning($"IconCreator: Recipe '{uwr.name}' has no slots.");
                return null;
            }

            SlotData firstSlot = umaRecipe.slotDataList[0];
            foreach (var slot in umaRecipe.slotDataList)
            {
                if (slot != null && slot.OverlayCount > 0)
                {
                    firstSlot = slot;
                    break;
                }
            }
            if (firstSlot == null || firstSlot.OverlayCount == 0)
            {
                Debug.LogWarning($"IconCreator: Recipe '{uwr.name}' first slot has no overlays.");
                return null;
            }

            OverlayData firstOverlay = firstSlot.GetOverlay(0);
            if (firstOverlay == null || firstOverlay.asset == null)
            {
                Debug.LogWarning($"IconCreator: Recipe '{uwr.name}' first overlay asset is null.");
                return null;
            }

            Texture[] textureList = firstOverlay.asset.textureList;
            if (textureList == null || textureList.Length == 0 || textureList[0] == null)
            {
                Debug.LogWarning($"IconCreator: Recipe '{uwr.name}' has no textures in first overlay.");
                return null;
            }

            Texture sourceTexture = textureList[0];
            Vector2Int iconDimensions = GetTextureThumbnailDimensions(sourceTexture, uwr.thumbnailRect);
            Texture2D outputTexture = GetReadableTexture2D(
                sourceTexture,
                uwr.thumbnailRect,
                iconDimensions.x,
                iconDimensions.y);
            if (outputTexture == null)
            {
                Debug.LogWarning($"IconCreator: Failed to get readable texture for recipe '{uwr.name}'.");
                return null;
            }

            try
            {
                Color[] outputPixels = outputTexture.GetPixels();
                for (int i = 0; i < outputPixels.Length; i++)
                {
                    float gray = outputPixels[i].grayscale;
                    gray = ApplyBrightnessContrast(gray, brightness, contrast);
                    outputPixels[i] = new Color(gray, gray, gray, outputPixels[i].a);
                }
                outputTexture.SetPixels(outputPixels);
                outputTexture.Apply();

                byte[] pngBytes = outputTexture.EncodeToPNG();
                WriteThumbnailFile(outputPath, pngBytes);

                return outputPath;
            }
            finally
            {
                DestroyTexture(outputTexture);
            }
        }

        private static Texture2D GetReadableTexture2D(Texture source, Rect sourceRect, int width, int height)
        {
            if (source == null || width < 1 || height < 1)
            {
                return null;
            }

            RectInt sourcePixelRect = GetSourcePixelRect(source, sourceRect);
            Vector2 scale = new Vector2(
                sourcePixelRect.width / (float)source.width,
                sourcePixelRect.height / (float)source.height);
            Vector2 offset = new Vector2(
                sourcePixelRect.x / (float)source.width,
                sourcePixelRect.y / (float)source.height);

            RenderTexture tmp = RenderTexture.GetTemporary(
                width, height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Texture2D result = null;
            try
            {
                Graphics.Blit(source, tmp, scale, offset);
                RenderTexture.active = tmp;

                result = new Texture2D(width, height, TextureFormat.RGBA32, false);
                result.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                result.Apply();
                return result;
            }
            catch
            {
                if (result != null)
                {
                    DestroyTexture(result);
                }
                throw;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(tmp);
            }
        }

        private Vector2Int GetTextureThumbnailDimensions(Texture source, Rect sourceRect)
        {
            if (ResizeTextureDerivedThumbnails)
            {
                return GetIconDimensions();
            }

            RectInt sourcePixelRect = GetSourcePixelRect(source, sourceRect);
            return new Vector2Int(sourcePixelRect.width, sourcePixelRect.height);
        }

        private static RectInt GetSourcePixelRect(Texture source, Rect sourceRect)
        {
            int sourceX = Mathf.Clamp(Mathf.RoundToInt(sourceRect.x * source.width), 0, source.width - 1);
            int sourceY = Mathf.Clamp(Mathf.RoundToInt(sourceRect.y * source.height), 0, source.height - 1);
            int sourceWidth = Mathf.Clamp(Mathf.RoundToInt(sourceRect.width * source.width), 1, source.width - sourceX);
            int sourceHeight = Mathf.Clamp(Mathf.RoundToInt(sourceRect.height * source.height), 1, source.height - sourceY);
            return new RectInt(sourceX, sourceY, sourceWidth, sourceHeight);
        }

        private static float ApplyBrightnessContrast(float gray, float brightnessValue, float contrastValue)
        {
            // Apply brightness (additive: -1 = black, 0 = no change, +1 = white)
            gray = Mathf.Clamp01(gray + brightnessValue);
            // Apply contrast (multiply around 0.5 midpoint: -1 = flat gray, 0 = no change, +1 = max contrast)
            gray = Mathf.Clamp01((gray - 0.5f) * (1f + contrastValue) + 0.5f);
            return gray;
        }

        private CameraRegions GetCameraRegionsForRegion(string region)
        {
            if (string.IsNullOrEmpty(region) || regionToCameraList == null)
            {
                return null;
            }

            for (int i = 0; i < regionToCameraList.Count; i++)
            {
                CameraRegions cameraRegions = regionToCameraList[i];
                if (cameraRegions == null || cameraRegions.regions == null)
                {
                    continue;
                }

                for (int i1 = 0; i1 < cameraRegions.regions.Count; i1++)
                {
                    if (cameraRegions.regions[i1] == region)
                    {
                        return cameraRegions;
                    }
                }
            }

            return null;
        }

        private string GetOutputFolder(string region, string race)
        {
            string outputFolder = Path.Combine(
                GetIconRootFolder(),
                SanitizePathSegment(region),
                SanitizePathSegment(race));

            Directory.CreateDirectory(outputFolder);
            return outputFolder;
        }

        /// <summary>The folder made under a Recipe Folder for its icons.</summary>
        public const string RecipeFolderIconsFolderName = "Icons";

        /// <summary>
        /// Absolute folder that region/race icon folders are written under: "Icons" inside the Recipe Folder when one
        /// is set inside Assets, otherwise the Root Folder.
        /// </summary>
        private string GetIconRootFolder()
        {
#if UNITY_EDITOR
            string recipeIconFolder = GetRecipeFolderIconAssetFolder();
            if (!string.IsNullOrEmpty(recipeIconFolder))
            {
                return Path.Combine(Application.dataPath, recipeIconFolder.Substring("Assets/".Length));
            }
#endif
            string baseFolder = GetOutputBaseFolder();
            string sanitizedRootFolder = NormalizeRootFolder(rootFolder);
            return string.IsNullOrEmpty(sanitizedRootFolder)
                ? baseFolder
                : Path.Combine(baseFolder, sanitizedRootFolder);
        }

        /// <summary>Where icons are written, for display: an Assets/... path in the Editor.</summary>
        public string GetIconRootDisplayPath()
        {
#if UNITY_EDITOR
            string recipeIconFolder = GetRecipeFolderIconAssetFolder();
            if (!string.IsNullOrEmpty(recipeIconFolder))
            {
                return recipeIconFolder;
            }
            string sanitizedRootFolder = NormalizeRootFolder(rootFolder).Replace('\\', '/').Trim('/');
            return string.IsNullOrEmpty(sanitizedRootFolder) ? "Assets" : "Assets/" + sanitizedRootFolder;
#else
            return GetIconRootFolder();
#endif
        }

#if UNITY_EDITOR
        /// <summary>
        /// "&lt;Recipe Folder&gt;/Icons" as an Assets/... path when a Recipe Folder inside Assets is set; null otherwise
        /// (no folder, not a project folder, or a package folder, which cannot be written to).
        /// </summary>
        public string GetRecipeFolderIconAssetFolder()
        {
            if (string.IsNullOrWhiteSpace(recipeFolder))
            {
                return null;
            }
            string folderAssetPath = GetRecipeFolderAssetPath();
            if (string.IsNullOrEmpty(folderAssetPath) ||
                !folderAssetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            return folderAssetPath + "/" + RecipeFolderIconsFolderName;
        }
#endif

        private string GetOutputBaseFolder()
        {
#if UNITY_EDITOR
            return Application.dataPath;
#else
            return Application.persistentDataPath;
#endif
        }

        private string NormalizeRootFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return string.Empty;
            }

            string normalizedFolder = folder.Replace('\\', '/').Trim();
            string normalizedAssetsPath = Application.dataPath.Replace('\\', '/');

#if UNITY_EDITOR
            if (UMAPathUtility.IsPackageInstallation &&
                !UMAPathUtility.IsProjectOwnedUmaAssetPath(normalizedFolder) &&
                (normalizedFolder.Equals(UMAPathUtility.LegacyInstallRoot, StringComparison.OrdinalIgnoreCase) ||
                 normalizedFolder.StartsWith(UMAPathUtility.LegacyInstallRoot + "/", StringComparison.OrdinalIgnoreCase)))
            {
                normalizedFolder = UMAPathUtility.ProjectDataRoot +
                    normalizedFolder.Substring(UMAPathUtility.LegacyInstallRoot.Length);
            }
#endif

            if (normalizedFolder.StartsWith(normalizedAssetsPath, StringComparison.OrdinalIgnoreCase))
            {
                normalizedFolder = normalizedFolder.Substring(normalizedAssetsPath.Length);
            }
            else if (normalizedFolder.Equals("Assets", StringComparison.OrdinalIgnoreCase))
            {
                normalizedFolder = string.Empty;
            }
            else if (normalizedFolder.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                normalizedFolder = normalizedFolder.Substring("Assets/".Length);
            }

            normalizedFolder = normalizedFolder.TrimStart('/', Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return normalizedFolder;
        }

        private string SanitizePathSegment(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "Unnamed";
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalidChars.Length; i++)
            {
                value = value.Replace(invalidChars[i], '_');
            }

            return value;
        }

        private Vector2Int GetIconDimensions()
        {
            return new Vector2Int(
                Mathf.Max(1, Mathf.RoundToInt(IconDimensions.x)),
                Mathf.Max(1, Mathf.RoundToInt(IconDimensions.y)));
        }

        private string GetThumbnailOutputPath(
            UMAWardrobeRecipe uwr,
            string raceName,
            string outputFolder)
        {
#if UNITY_EDITOR
            // Reuse an existing thumbnail in the configured output folder so its filename, .meta file,
            // and GUID remain stable. The GUID-based name is only for a thumbnail with no reusable file.
            string existingAssetPath = GetExistingThumbnailAssetPath(uwr, raceName);
            string existingAbsolutePath = GetAbsoluteAssetPath(existingAssetPath);
            if (IsFileInFolder(existingAbsolutePath, outputFolder))
            {
                return existingAbsolutePath;
            }
#endif
            return Path.Combine(outputFolder, GetNewThumbnailFileName(uwr));
        }

        private string GetNewThumbnailFileName(UMAWardrobeRecipe uwr)
        {
            string identifier = string.Empty;
#if UNITY_EDITOR
            string recipePath = AssetDatabase.GetAssetPath(uwr);
            string recipeGuid = AssetDatabase.AssetPathToGUID(recipePath);
            if (!string.IsNullOrEmpty(recipeGuid))
            {
                identifier = "_" + recipeGuid.Substring(0, 8);
            }
#endif
            return SanitizePathSegment(uwr.name + identifier) + ".png";
        }

#if UNITY_EDITOR
        private static string GetExistingThumbnailAssetPath(UMAWardrobeRecipe uwr, string raceName)
        {
            if (uwr == null || uwr.wardrobeRecipeThumbs == null)
            {
                return null;
            }

            for (int i = 0; i < uwr.wardrobeRecipeThumbs.Count; i++)
            {
                WardrobeRecipeThumb thumbnail = uwr.wardrobeRecipeThumbs[i];
                if (thumbnail == null || thumbnail.race != raceName)
                {
                    continue;
                }

                string spritePath = AssetDatabase.GetAssetPath(thumbnail.thumb);
                if (!string.IsNullOrEmpty(spritePath))
                {
                    return spritePath;
                }
                if (!string.IsNullOrEmpty(thumbnail.filename))
                {
                    return thumbnail.filename;
                }
            }
            return null;
        }

        private static string GetAbsoluteAssetPath(string assetPath)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
            {
                return null;
            }

            string normalizedPath = assetPath.Replace('\\', '/');
            if (!normalizedPath.Equals("Assets", StringComparison.OrdinalIgnoreCase) &&
                !normalizedPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string relativePath = normalizedPath.Length == "Assets".Length
                ? string.Empty
                : normalizedPath.Substring("Assets/".Length);
            return Path.GetFullPath(Path.Combine(Application.dataPath, relativePath));
        }

        private static bool IsFileInFolder(string filePath, string folderPath)
        {
            if (string.IsNullOrEmpty(filePath) || string.IsNullOrEmpty(folderPath) || !File.Exists(filePath))
            {
                return false;
            }

            string fileDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            string expectedDirectory = Path.GetFullPath(folderPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return fileDirectory != null &&
                fileDirectory.Equals(expectedDirectory, StringComparison.OrdinalIgnoreCase);
        }
#endif

        private bool CaptureRenderTextureToPng(Camera captureCamera, string outputPath)
        {
            if (captureCamera == null || captureCamera.targetTexture == null || string.IsNullOrEmpty(outputPath))
            {
                return false;
            }

            RenderTexture originalTarget = captureCamera.targetTexture;
            Vector2Int iconDimensions = GetIconDimensions();
            // Render above the requested icon size, then filter back to the final dimensions. The camera's
            // serialized target remains untouched, and the temporary allocation is capped by the GPU limit.
            int maxSupersampling = Mathf.Max(
                1,
                SystemInfo.maxTextureSize / Mathf.Max(iconDimensions.x, iconDimensions.y));
            int supersampling = Mathf.Min(GetCaptureSupersampling(), maxSupersampling);
            Vector2Int captureDimensions = new Vector2Int(
                iconDimensions.x * supersampling,
                iconDimensions.y * supersampling);
            RenderTexture captureTexture = GetTemporaryCameraCaptureTexture(
                captureDimensions.x,
                captureDimensions.y);
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture downsampledTexture = null;
            Texture2D capturedTexture = null;
            try
            {
                captureCamera.targetTexture = captureTexture;
                captureCamera.Render();

                RenderTexture readTexture = captureTexture;
                if (supersampling > 1)
                {
                    downsampledTexture = RenderTexture.GetTemporary(
                        iconDimensions.x,
                        iconDimensions.y,
                        0,
                        RenderTextureFormat.ARGB32,
                        RenderTextureReadWrite.sRGB);
                    downsampledTexture.filterMode = FilterMode.Bilinear;
                    Graphics.Blit(captureTexture, downsampledTexture);
                    readTexture = downsampledTexture;
                }
                RenderTexture.active = readTexture;

                capturedTexture = new Texture2D(
                    iconDimensions.x,
                    iconDimensions.y,
                    TextureFormat.RGBA32,
                    false);
                capturedTexture.ReadPixels(
                    new Rect(0f, 0f, iconDimensions.x, iconDimensions.y),
                    0,
                    0);
                capturedTexture.Apply();

                byte[] pngBytes = capturedTexture.EncodeToPNG();
                WriteThumbnailFile(outputPath, pngBytes);
            }
            finally
            {
                captureCamera.targetTexture = originalTarget;
                RenderTexture.active = previousActive;
                if (downsampledTexture != null)
                {
                    RenderTexture.ReleaseTemporary(downsampledTexture);
                }
                RenderTexture.ReleaseTemporary(captureTexture);
                if (capturedTexture != null)
                {
                    DestroyTexture(capturedTexture);
                }
            }

            return true;
        }

        private static RenderTexture GetTemporaryCameraCaptureTexture(int width, int height)
        {
            // Unity 6.3 render-graph camera outputs require a depth-stencil attachment. Do not inherit
            // a zero-depth legacy target here: the temporary texture is the camera output while Render
            // runs, even though the serialized target is restored immediately afterward.
            RenderTexture captureTexture = RenderTexture.GetTemporary(
                width,
                height,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB);
            captureTexture.filterMode = FilterMode.Bilinear;
            return captureTexture;
        }

        private static void WriteThumbnailFile(string outputPath, byte[] pngBytes)
        {
            const int maxWriteAttempts = 8;
            const int retryDelayMilliseconds = 25;
#if UNITY_EDITOR
            AssetDatabase.ReleaseCachedFileHandles();
#endif
            // Replace the PNG atomically while leaving its Unity .meta file in place. Unity or a file scanner
            // can briefly reopen imported assets on Windows, so sharing failures are retried with backoff.
            string temporaryPath = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                for (int attempt = 1; attempt <= maxWriteAttempts; attempt++)
                {
                    try
                    {
                        if (!File.Exists(temporaryPath))
                        {
                            File.WriteAllBytes(temporaryPath, pngBytes);
                        }
                        if (File.Exists(outputPath))
                        {
                            File.Replace(temporaryPath, outputPath, null);
                        }
                        else
                        {
                            File.Move(temporaryPath, outputPath);
                        }
                        return;
                    }
                    catch (IOException exception)
                    {
                        if (attempt == maxWriteAttempts)
                        {
                            throw new IOException(
                                "Unable to replace thumbnail '" + outputPath +
                                "' after " + maxWriteAttempts + " attempts.",
                                exception);
                        }
#if UNITY_EDITOR
                        AssetDatabase.ReleaseCachedFileHandles();
#endif
                        System.Threading.Thread.Sleep(retryDelayMilliseconds * attempt);
                    }
                }
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        private static void DestroyTexture(Texture2D texture)
        {
            UMAUtils.DestroySceneObject(texture);
        }

        private int GetCaptureSupersampling()
        {
            return Mathf.Clamp(CaptureSupersampling, 1, 4);
        }

#if UNITY_EDITOR
        private bool UpdateWardrobeRecipeThumb(UMAWardrobeRecipe uwr, string outputPath)
        {
            if (uwr == null || avatar == null || avatar.activeRace.data == null || string.IsNullOrEmpty(outputPath))
            {
                return false;
            }

            string relativePath = GetAssetRelativePath(outputPath);
            if (string.IsNullOrEmpty(relativePath))
            {
                return false;
            }

            AssetDatabase.ImportAsset(
                relativePath,
                ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            TextureImporter textureImporter = AssetImporter.GetAtPath(relativePath) as TextureImporter;
            if (textureImporter != null)
            {
                textureImporter.textureType = TextureImporterType.Sprite;
                textureImporter.spriteImportMode = SpriteImportMode.Single;
                textureImporter.mipmapEnabled = false;
                textureImporter.alphaIsTransparency = true;
                textureImporter.filterMode = FilterMode.Bilinear;
                textureImporter.textureCompression = TextureImporterCompression.Compressed;
                textureImporter.SaveAndReimport();
            }

            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(relativePath);
            if (sprite == null)
            {
                return false;
            }

            string raceName = avatar.activeRace.data.raceName;

            if (uwr.wardrobeRecipeThumbs == null)
            {
                uwr.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb>();
            }

            WardrobeRecipeThumb wardrobeRecipeThumb = null;
            for (int i = 0; i < uwr.wardrobeRecipeThumbs.Count; i++)
            {
                if (uwr.wardrobeRecipeThumbs[i] != null && uwr.wardrobeRecipeThumbs[i].race == raceName)
                {
                    wardrobeRecipeThumb = uwr.wardrobeRecipeThumbs[i];
                    break;
                }
            }

            if (wardrobeRecipeThumb == null)
            {
                wardrobeRecipeThumb = new WardrobeRecipeThumb();
                uwr.wardrobeRecipeThumbs.Add(wardrobeRecipeThumb);
            }

            wardrobeRecipeThumb.race = raceName;
            wardrobeRecipeThumb.filename = relativePath;
            wardrobeRecipeThumb.thumb = sprite;

            EditorUtility.SetDirty(uwr);
            return true;
        }

        private string GetAssetRelativePath(string absolutePath)
        {
            if (string.IsNullOrEmpty(absolutePath))
            {
                return null;
            }

            string normalizedDataPath = Application.dataPath.Replace('\\', '/');
            string normalizedAbsolutePath = absolutePath.Replace('\\', '/');
            if (!normalizedAbsolutePath.StartsWith(normalizedDataPath))
            {
                return null;
            }

            return "Assets" + normalizedAbsolutePath.Substring(normalizedDataPath.Length);
        }
#endif

        private void OnValidate()
        {
            Vector2Int iconDimensions = GetIconDimensions();
            IconDimensions = new Vector2(iconDimensions.x, iconDimensions.y);
            CaptureSupersampling = GetCaptureSupersampling();
        }

        private bool ValidateCameraRegion(CameraRegions cameraRegions, out string validationMessage)
        {
            validationMessage = string.Empty;

            if (cameraRegions == null)
            {
                validationMessage = "Camera region entry is null.";
                return false;
            }

            if (cameraRegions.camera == null)
            {
                validationMessage = "Camera is not assigned.";
                return false;
            }

            if (!cameraRegions.camera.gameObject.activeInHierarchy)
            {
                validationMessage = "Camera GameObject is inactive.";
                return false;
            }

            //RefreshCameraPreview(cameraRegions);
            return true;
        }

        private void RefreshCameraPreview(CameraRegions cameraRegions)
        {
            if (cameraRegions == null || cameraRegions.camera == null )
            {
                return;
            }

            if (Event.current == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            cameraRegions.camera.Render();
        }

        private List<string> GetRaceRegionsFromAvatarRaceData()
        {
            if (avatar == null)
            {
                return null;
            }

            if (avatar.activeRace.data == null)
            {
                return null;
            }

            if (avatar.activeRace.data.Regions == null)
            {
                return null;
            }

            return new List<string>(avatar.activeRace.data.Regions);
        }

        private void SyncSelectedRegion(List<string> raceRegions)
        {
            if (raceRegions == null || raceRegions.Count == 0)
            {
                selectedRegionIndex = 0;
                return;
            }

            selectedRegionIndex = Mathf.Clamp(selectedRegionIndex, 0, raceRegions.Count - 1);
        }


        void Start()
        {
            if (avatar != null && avatar.CharacterUpdated != null)
            {
                avatar.CharacterUpdated.AddListener(OnAvatarUpdated);
                // The avatar may already have finished its first build before this listener was added.
                SkinnedMeshRenderer[] renderers = avatar.umaData != null ? avatar.umaData.GetRenderers() : null;
                if (renderers != null && renderers.Length > 0 && renderers[0] != null &&
                    renderers[0].sharedMesh != null && !avatar.UpdatePending())
                {
                    OnAvatarUpdated(avatar.umaData);
                }
            }
        }

        private void OnDestroy()
        {
            if (avatar != null && avatar.CharacterUpdated != null)
            {
                avatar.CharacterUpdated.RemoveListener(OnAvatarUpdated);
            }
        }

        private void OnAvatarUpdated(UMAData umaData)
        {
            avatarUpdateCount++;
            if (!normalizeCharacterHeight || avatar == null || avatar.activeRace == null || avatar.activeRace.data == null)
            {
                return;
            }

            // Measured once per race: wardrobe changes while icons render must not change the scale.
            string raceName = avatar.activeRace.data.raceName;
            if (raceName == normalizedRaceName)
            {
                return;
            }

            if (!TryMeasureBodyHeight(umaData, out float height))
            {
                Debug.LogWarning($"IconCreator: could not measure the height of race '{raceName}'; the avatar is not scaled.");
                return;
            }

            float factor = Mathf.Max(0.01f, targetCharacterHeight) / height;
            avatar.transform.localScale *= factor;
            normalizedRaceName = raceName;
            Debug.Log($"IconCreator: race '{raceName}' measured {height:F3} m; avatar scaled by {factor:F4} to {targetCharacterHeight:F2} m " +
                $"(scale {avatar.transform.localScale.y:F4}).");
        }

        /// <summary>
        /// World-space height of the built character's bare body: the slots of the race's base recipe,
        /// so hair, hats and other wardrobe do not count. Falls back to every slot when no base-recipe slot is built.
        /// </summary>
        private bool TryMeasureBodyHeight(UMAData umaData, out float height)
        {
            height = 0f;
            if (umaData == null || umaData.umaRecipe == null || umaData.umaRecipe.slotDataList == null)
            {
                return false;
            }

            var baseSlotNames = new HashSet<string>();
            RaceData race = umaData.umaRecipe.raceData;
            if (race != null && race.baseRaceRecipe != null)
            {
                UMAData.UMARecipe baseRecipe = race.baseRaceRecipe.GetCachedRecipe();
                if (baseRecipe != null && baseRecipe.slotDataList != null)
                {
                    for (int i = 0; i < baseRecipe.slotDataList.Length; i++)
                    {
                        if (baseRecipe.slotDataList[i] != null)
                        {
                            baseSlotNames.Add(baseRecipe.slotDataList[i].slotName);
                        }
                    }
                }
            }

            // Measure standing, not mid-animation: the idle pose moves the feet below the floor and changes
            // with the frame. The animator's default values are the bound pose (rest pose with DNA applied);
            // the animator writes its own pose again on its next update.
            Animator animator = umaData.animator != null ? umaData.animator : avatar.GetComponent<Animator>();
            if (animator != null && animator.isActiveAndEnabled && animator.avatar != null)
            {
                animator.WriteDefaultValues();
            }

            if (MeasureSlotHeight(umaData, baseSlotNames, out height))
            {
                return true;
            }
            return MeasureSlotHeight(umaData, null, out height);
        }

        private bool MeasureSlotHeight(UMAData umaData, HashSet<string> slotNames, out float height)
        {
            height = 0f;
            SkinnedMeshRenderer[] renderers = umaData.GetRenderers();
            if (renderers == null || renderers.Length == 0)
            {
                return false;
            }
            UMARendererAsset[] rendererAssets = umaData.GetRendererAssets();

            if (heightMeasureMesh == null)
            {
                heightMeasureMesh = new Mesh { name = "IconCreator Height Measure", hideFlags = HideFlags.HideAndDontSave };
            }

            float minY = float.MaxValue;
            float maxY = float.MinValue;
            var vertices = new List<Vector3>();
            for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                SkinnedMeshRenderer renderer = renderers[rendererIndex];
                if (renderer == null || renderer.sharedMesh == null)
                {
                    continue;
                }

                // BakeMesh without useScale already carries the hierarchy's scale in its vertices, so only
                // position and rotation take them to world space (localToWorldMatrix would scale them twice).
                renderer.BakeMesh(heightMeasureMesh);
                heightMeasureMesh.GetVertices(vertices);
                Matrix4x4 toWorld = Matrix4x4.TRS(renderer.transform.position, renderer.transform.rotation, Vector3.one);

                SlotData[] slots = umaData.umaRecipe.slotDataList;
                for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
                {
                    SlotData slot = slots[slotIndex];
                    if (slot == null || slot.asset == null || slot.asset.meshData == null)
                    {
                        continue;
                    }
                    if (slotNames != null && !slotNames.Contains(GetUnbakedSlotName(slot.slotName)))
                    {
                        continue;
                    }
                    if (GetSlotRendererIndex(slot, rendererAssets) != rendererIndex)
                    {
                        continue;
                    }

                    int start = slot.vertexOffset;
                    int end = start + slot.asset.meshData.vertexCount;
                    if (start < 0 || end > vertices.Count)
                    {
                        continue;
                    }
                    for (int v = start; v < end; v++)
                    {
                        float y = toWorld.MultiplyPoint3x4(vertices[v]).y;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxY <= minY)
            {
                return false;
            }
            height = maxY - minY;
            return height > 0.01f;
        }

        // A race can build a base slot as a race-baked copy named "<slot>_baked_<race>".
        private static string GetUnbakedSlotName(string slotName)
        {
            if (string.IsNullOrEmpty(slotName))
            {
                return slotName;
            }
            int bakedIndex = slotName.IndexOf("_baked_", StringComparison.OrdinalIgnoreCase);
            return bakedIndex > 0 ? slotName.Substring(0, bakedIndex) : slotName;
        }

        private static int GetSlotRendererIndex(SlotData slot, UMARendererAsset[] rendererAssets)
        {
            if (rendererAssets != null)
            {
                for (int i = 0; i < rendererAssets.Length; i++)
                {
                    if (rendererAssets[i] == slot.rendererAsset)
                    {
                        return i;
                    }
                }
            }
            return slot.rendererAsset == null ? 0 : -1;
        }

        // Update is called once per frame
        void Update()
        {
        
        }
    }
}
