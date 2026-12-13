using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UMA;
using UMA.CharacterSystem;
using UnityEngine.Rendering;
using UMA.Editors;
using UMA.Editors.PackageSupport;

[InitializeOnLoad]
public static class UMAPluginMigrationSmoke
{
    private const string Active = "UMA.PluginMigrationSmoke.Active";
    private const string Root = "Assets/UMA/OverlayPainter";
    private const string Data = "Assets/UMAProjectData/OverlayPainter/PluginMigrationSmoke.asset";
    private const string Settings = "Assets/UMAProjectData/OverlayPainter/Settings.asset";
    private static string Phase => Argument("-umaPluginPhase");
    private static UMAContentKind Kind => Phase == "InstallTests" ? UMAContentKind.OverlayPainterTests : UMAContentKind.OverlayPainter;
    private static string Argument(string key)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, key);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
    }
    static UMAPluginMigrationSmoke()
    {
        if (SessionState.GetBool(Active + ".Recovering", false)) EditorApplication.update += ResumeWhenIdle;
        else if (SessionState.GetBool(Active, false)) EditorApplication.update += Tick;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCallbacks()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update -= ResumeWhenIdle;
    }

    public static void Run()
    {
        try
        {
            if (AssetDatabase.IsValidFolder("Assets/RelocatedOverlayPainter") && !AssetDatabase.IsValidFolder(Root))
            {
                string restore = AssetDatabase.MoveAsset("Assets/RelocatedOverlayPainter", Root);
                Require(string.IsNullOrEmpty(restore), restore);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            Require(Application.unityVersion == Argument("-umaExpectedUnity"), "Unexpected Unity version.");
            var settings = AssetDatabase.LoadAssetAtPath<UMASettings>(UMAPathUtility.ResolveInstallAssetPath("InternalDataStore/InGame/Resources/UMASettings.asset"));
            Require(settings != null && settings.UMAVersion == Argument("-umaExpectedUma"), "Actual UMASettings version does not match the source checkout.");
            Require(UMAPluginApi.Version == 1, "Wrong plugin API version.");
            if (Phase == "InstallAll" || Phase == "ReinstallAll")
            {
                foreach (var entry in UMAContentCatalog.Plugins)
                    Require(File.Exists(Path.Combine(UMAPluginPackageFiles.DefaultDirectory, Path.GetFileName(Archive(entry)))),
                        "Missing local archive " + entry);
                SessionState.SetBool(Active, true);
                StartTestBatch(Phase == "ReinstallAll");
                Require(UMAContentPackageInstaller.IsInstallingAllPlugins, "Batch did not start.");
                EditorApplication.update -= Tick;
                EditorApplication.update += Tick;
                return;
            }
            if (Phase == "VerifyRemoved")
            {
                SessionState.SetBool(Active, true);
                EditorApplication.update -= Tick;
                EditorApplication.update += Tick;
                return;
            }
            if (Phase == "Player") { BuildPlayer(); Pass(); return; }
            if (Phase == "Workflows") { CheckWorkflows(); Pass(); return; }
            if (Phase == "Catalog" || Phase == "Prerequisites" || Phase == "Parents" ||
                Phase == "Matrix" || Phase == "Upgrade" || Phase == "CleanReplace" || Phase == "MaskUpgrade" || Phase == "RemoveTests" || Phase == "RemoveAll")
            {
                // An interrupted run can leave an import pending on startup.
                // Let the installer finish recovery before reading previous states.
                SessionState.SetBool(Active + ".Recovering", true);
                EditorApplication.update -= ResumeWhenIdle;
                EditorApplication.update += ResumeWhenIdle;
                return;
            }
            if (Phase == "Absent" || Phase == "Removed")
            {
                Require(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name.StartsWith("UMA.TexturePaint", StringComparison.Ordinal)), "Painter assemblies remain loaded.");
                Require(!File.Exists(Root + "/Editor/UMA.TexturePaint.Editor.asmdef"), "Painter source remains installed.");
                var slot = ScriptableObject.CreateInstance<SlotDataAsset>();
                var editor = Editor.CreateEditor(slot);
                Require(editor != null, "Core slot inspector cannot be created.");
                UnityEngine.Object.DestroyImmediate(editor); UnityEngine.Object.DestroyImmediate(slot);
                Require(typeof(UMAData.UMARecipe).GetField("texturePaintStageState").FieldType == typeof(string), "Opaque recipe state was removed.");
                if (Phase == "Removed")
                {
                    Require(File.Exists(Data) && File.Exists(Settings), "Removal deleted authored data or settings.");
                    Require(File.ReadAllText(Root + "/UserNotes.txt") == "keep my notes", "Removal deleted an unowned file.");
                    Require(File.ReadAllText(Root + "/README.md").Contains("LOCAL MODIFICATION"), "Removal deleted a modified owned file.");
                }
                Pass(); return;
            }
            if (Phase == "Installed" || Phase == "Reinstalled")
            {
                ValidateInstalled();
                if (Phase == "Installed")
                {
                    var type = Type.GetType("UMA.TexturePaint.TexturePaintDocument, UMA.TexturePaint.Runtime", true);
                    UMAPathUtility.EnsureAssetFolder("Assets/UMAProjectData/OverlayPainter");
                    if (!File.Exists(Data))
                    {
                        var document = ScriptableObject.CreateInstance(type);
                        AssetDatabase.CreateAsset(document, Data);
                    }
                    var settingsType = Type.GetType("UMA.TexturePaint.Editor.TexturePaintProjectSettings, UMA.TexturePaint.Editor", true);
                    settingsType.GetProperty("TexturePaintCompactView").GetValue(null);
                    File.WriteAllText("Library/plugin-data-guids.txt", AssetDatabase.AssetPathToGUID(Data) + "\n" + AssetDatabase.AssetPathToGUID(Settings));
                    File.WriteAllText(Root + "/UserNotes.txt", "keep my notes");
                    File.AppendAllText(Root + "/README.md", "\nLOCAL MODIFICATION\n");
                    AssetDatabase.Refresh();
                    CheckRelocation();
                }
                else
                {
                    string expected = File.ReadAllText("Library/plugin-data-guids.txt");
                    Require(expected == AssetDatabase.AssetPathToGUID(Data) + "\n" + AssetDatabase.AssetPathToGUID(Settings), "Reinstall changed user-data GUIDs.");
                    Require(AssetDatabase.LoadMainAssetAtPath(Data) != null, "Authored document did not recover after reinstall.");
                }
                Pass(); return;
            }
            if (Phase == "Remove")
            {
                ValidateInstalled();
                Require(File.ReadAllText(Root + "/UserNotes.txt") == "keep my notes", "Update deleted unowned files.");
                Require(!File.ReadAllText(Root + "/README.md").Contains("LOCAL MODIFICATION"), "Update did not replace the owned file.");
                File.AppendAllText(Root + "/README.md", "\nLOCAL MODIFICATION\n");
                AssetDatabase.ImportAsset(Root + "/README.md");
                Require(UMAPluginPackageRemoval.TryRemove(UMAContentKind.OverlayPainter, out string error), error);
                Pass(); return;
            }
            SessionState.SetBool(Active, true);
            SessionState.SetFloat(Active + ".Started", (float)EditorApplication.timeSinceStartup);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            var policy = Phase == "Install" ? UMAContentConflictPolicy.Abort : UMAContentConflictPolicy.BackupAndReplace;
            Require(UMAContentPackageInstaller.InstallFromFileForAutomation(Kind,
                Argument("-umaPluginArchive"), policy, out string importError), importError);
        }
        catch (Exception exception) { Fail(exception); }
    }
    private static void StartTestBatch(bool reinstall)
    {
        // The batch editor declines the modal confirmation. Seed only its approved
        // queue in the disposable validation project, then run the actual installer.
        Require(Application.isBatchMode && File.Exists("Assets/Editor/UMAPluginMigrationSmoke.cs") &&
            !UMAContentPackageInstaller.IsInstallingAllPlugins && !UMAPluginPackageDownload.IsActive &&
            !File.Exists("Library/UMA/ContentInstaller/pending.json") &&
            !File.Exists("Library/UMA/ContentInstaller/Layout/pending.json") &&
            !File.Exists("Library/UMA/PluginRemoval/pending.json"), "Validation project is not idle.");
        var installer = typeof(UMAContentPackageInstaller);
        var type = installer.GetNestedType("PluginInstallBatch", BindingFlags.NonPublic);
        var batch = Activator.CreateInstance(type, true);
        type.GetField("kinds").SetValue(batch, UMAContentCatalog.PluginDisplayOrder.ToArray());
        type.GetField("confirmed").SetValue(batch, true);
        type.GetField("reinstall").SetValue(batch, reinstall);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        installer.GetMethod("SaveInstallBatch", flags).Invoke(null, new[] { batch });
        var tick = (EditorApplication.CallbackFunction)Delegate.CreateDelegate(typeof(EditorApplication.CallbackFunction),
            installer.GetMethod("UpdateAllPluginInstallation", flags));
        EditorApplication.update -= tick;
        EditorApplication.update += tick;
    }

    private static void Tick()
    {
        try
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (Phase == "VerifyRemoved")
            {
                if (File.Exists("Library/UMA/PluginRemoval/pending.json"))
                {
                    if (EditorApplication.timeSinceStartup > 240) throw new TimeoutException("Removal did not recover");
                    return;
                }
                foreach (var entry in UMAContentCatalog.Plugins)
                    Require(!File.Exists(UMAContentCatalog.ManifestPath(entry)), "Still installed after recovery " + entry);
                Pass();
                return;
            }
            if (Phase == "InstallAll" || Phase == "ReinstallAll")
            {
                if (UMAContentPackageInstaller.IsInstallingAllPlugins) return;
                string report = File.ReadAllText("Library/UMA/ContentInstaller/LastPluginInstallReport.txt");
                File.WriteAllText("Library/" + Phase + "-report.txt", report);
                Require(!report.Contains("Failed / cancelled"), report);
                foreach (var entry in UMAContentCatalog.Plugins)
                    Require(UMAContentPackageInstaller.GetState(entry) == UMAContentInstallationState.Installed, "Missing " + entry);
                Pass();
                return;
            }
            if (Phase == "Matrix" || Phase == "Upgrade" || Phase == "CleanReplace" || Phase == "MaskUpgrade" || Phase == "Parents" || Phase == "RemoveTests")
            {
                if (File.Exists("Library/UMA/ContentInstaller/Layout/pending.json"))
                {
                    if (EditorApplication.timeSinceStartup > 180) throw new TimeoutException("Layout recovery is still pending.");
                    return;
                }
                AdvanceMatrix();
                return;
            }
            if (UMAContentPackageInstaller.GetState(Kind) == UMAContentInstallationState.Installed)
            { ValidateInstalled(); Pass(); }
            else if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Active + ".Started", 0) > 180)
                throw new TimeoutException("Plugin import did not complete.");
        }
        catch (Exception exception) { Fail(exception); }
    }
    private static void CheckWorkflows()
    {
        Require(SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null, "A graphics device is required");
        Require(UMAContentPackageInstaller.TryGetInstalledSrpSupport(out var pipeline, out var reason), reason);
        ConfigurePipeline(pipeline);
        Debug.Log("UMA support " + pipeline + ", GPU " + SystemInfo.graphicsDeviceName);
        foreach (var kind in UMAContentCatalog.Plugins.Where(k => !UMAContentCatalog.IsTests(k)))
        {
            Require(UMAContentPackageInstaller.GetState(kind) == UMAContentInstallationState.Installed, "Missing " + kind);
            foreach (string path in UMAContentCatalog.PluginRequiredPaths(kind))
                Require(AssetDatabase.LoadMainAssetAtPath(path) != null, "Cannot load " + path);
            string descriptor = UMAContentCatalog.Root(kind) + "/UMAPluginDocumentation.json";
            if (File.Exists(descriptor))
                Require(UMAPluginDocumentationRegistry.Registrations.Any(r => r.descriptorGuid == AssetDatabase.AssetPathToGUID(descriptor)
                    && AssetDatabase.IsValidFolder(r.DocumentationPath)), "Documentation registration missing for " + kind);
        }
        // Ask Unity for actual asset dependencies, including native (non-YAML) objects.
        var optional = UMAContentCatalog.Plugins.Where(k => UMAContentCatalog.ParentPlugin(k).HasValue).ToArray();
        foreach (var parent in UMAContentCatalog.Plugins.Where(k => !UMAContentCatalog.ParentPlugin(k).HasValue))
        {
            var inputs = AssetDatabase.FindAssets("", new[] { UMAContentCatalog.Root(parent) })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !AssetDatabase.IsValidFolder(p) && UMAContentCatalog.OwnsPluginPath(parent, p))
                .ToArray();
            Require(inputs.Length > 0, "No assets found for " + parent);
            foreach (string dependency in AssetDatabase.GetDependencies(inputs, true))
                Require(!optional.Any(child => UMAContentCatalog.OwnsPluginPath(child, dependency)),
                    parent + " depends on optional asset " + dependency);
            Debug.Log("PASS dependencies " + parent + " assets " + inputs.Length);
        }
        string mask = UMAContentCatalog.Root(UMAContentKind.OverlayPainterExamples) + "/SlotMask/SlotMaskExample.asset";
        Require(AssetDatabase.LoadMainAssetAtPath(mask) != null, "Cannot load " + mask);
        // A shader can load as an asset even when one of its passes failed to compile.
        foreach (string shaderName in new[] { "RibbonProjection", "GarmentPreview" })
        {
            string path = UMAContentCatalog.Root(UMAContentKind.OverlayPainter) + "/Shaders/" + shaderName + ".shader";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            Require(shader != null && shader.isSupported, "Unsupported painter shader " + path);
            var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                Require(material.passCount > 0, "No shader passes " + path);
                for (int pass = 0; pass < material.passCount; pass++)
                    ShaderUtil.CompilePass(material, pass, true);
                Require(!ShaderUtil.ShaderHasError(shader), "Painter shader failed to compile " + path);
                Debug.Log("PASS shader " + shaderName + " passes " + material.passCount);
            }
            finally { UnityEngine.Object.DestroyImmediate(material); }
        }
        string demo = AssetDatabase.FindAssets("t:Scene", new[] { UMAContentCatalog.Root(UMAContentKind.DismembermentExamples) })
            .Select(AssetDatabase.GUIDToAssetPath).Single(p => p.EndsWith("/U3-GoreExample.unity", StringComparison.Ordinal));
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(demo, UnityEditor.SceneManagement.OpenSceneMode.Additive);
        try
        {
            foreach (var root in scene.GetRootGameObjects())
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject) == 0, "Missing script on " + transform.name);
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }

        foreach (var group in new[] { "Assets/UMA/UMA2/Races", "Assets/UMA/UMA2/Human20", "Assets/UMA/UMA3/Races" })
        {
            var races = AssetDatabase.FindAssets("t:RaceData", new[] { group }).Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<RaceData>).Where(r => r != null && r.raceName.StartsWith("Human", StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r.raceName).ToArray();
            Require(races.Length != 0, "No human races in " + group);
            bool dressed = false;
            foreach (var race in races)
            {
                var report = UMARaceSmokeTestRunner.Run(race);
                Require(!report.HasErrors, report.ToLogString());
                Debug.Log("PASS avatar " + race.raceName);
                if (!dressed) dressed = ChangeWardrobe(race, group.Contains("/UMA3/") ?
                    "Assets/UMA/UMA3/Wearables" : "Assets/UMA/UMA2/Samples/Wearables");
            }
            Require(dressed, "No compatible clothing found for " + group);
        }
    }

    private static void ConfigurePipeline(string pipeline)
    {
        Require(Application.isBatchMode && File.Exists("Assets/Editor/UMAPluginMigrationSmoke.cs"), "Disposable consumer only");
        var asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/UMAValidation/PC_RPAsset.asset");
        if (pipeline == "HDRP")
        {
            const string path = "Assets/UMAValidation/HDRP.asset";
            asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(path);
            if (asset == null)
            {
                UMAPathUtility.EnsureAssetFolder("Assets/UMAValidation");
                var type = TypeCache.GetTypesDerivedFrom<RenderPipelineAsset>().Single(t => t.Name == "HDRenderPipelineAsset");
                asset = (RenderPipelineAsset)ScriptableObject.CreateInstance(type);
                AssetDatabase.CreateAsset(asset, path);
            }
        }
        Require(asset != null, "Missing pipeline asset for " + pipeline);
        GraphicsSettings.defaultRenderPipeline = asset;
        QualitySettings.renderPipeline = asset;
        Require(GraphicsSettings.currentRenderPipeline == asset, "Cannot select " + pipeline);
    }

    private static bool ChangeWardrobe(RaceData race, string root)
    {
        var go = new GameObject("UMA validation avatar") { hideFlags = HideFlags.HideAndDontSave };
        var avatar = go.AddComponent<DynamicCharacterAvatar>();
        try
        {
            avatar.editorTimeGeneration = true;
            avatar.activeRace.name = race.raceName;
            avatar.activeRace.data = race;
            foreach (string id in AssetDatabase.FindAssets("t:UMATextRecipe", new[] { root }))
            {
                var recipe = AssetDatabase.LoadAssetAtPath<UMATextRecipe>(AssetDatabase.GUIDToAssetPath(id));
                if (recipe == null || (recipe.wardrobeSlot != "Chest" && recipe.wardrobeSlot != "Legs" &&
                    recipe.wardrobeSlot != "Feet") || !avatar.SetSlot(recipe)) continue;
                avatar.GenerateNow();
                Require(avatar.WardrobeRecipes.Values.Contains(recipe) &&
                    go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.sharedMesh != null),
                    "Wardrobe generation failed for " + race.raceName + " with " + recipe.name);
                avatar.ClearSlot(recipe.wardrobeSlot);
                avatar.GenerateNow();
                Require(!avatar.WardrobeRecipes.Values.Contains(recipe), "Could not remove " + recipe.name);
                Debug.Log("PASS wardrobe " + race.raceName + " with " + recipe.name);
                return true;
            }
            return false;
        }
        finally
        {
            avatar.CleanupGeneratedData();
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    private static void BuildPlayer()
    {
        Require(Application.isBatchMode && File.Exists("Assets/Editor/UMAPluginMigrationSmoke.cs"), "Disposable consumer only");
        string scene = "Assets/UMAValidation-" + Guid.NewGuid().ToString("N") + ".unity";
        var empty = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
            UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects, UnityEditor.SceneManagement.NewSceneMode.Single);
        Require(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(empty, scene), "Cannot save test scene");
        var result = BuildPipeline.BuildPlayer(new[] { scene }, "Player/UMAValidation.exe",
            BuildTarget.StandaloneWindows64, BuildOptions.None);
        Require(result.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded,
            "Player build failed with " + result.summary.totalErrors + " errors");
        // CompilationPipeline also enumerates eligible test assemblies when the
        // package is testable. Check the files actually emitted by the build.
        var playerFiles = result.GetFiles().Select(f => Path.GetFileName(f.path)).ToArray();
        Require(playerFiles.Length != 0, "Missing player build report");
        foreach (string file in playerFiles)
            Require(!file.StartsWith("UMA", StringComparison.OrdinalIgnoreCase) ||
                !file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                file.IndexOf("Tests", StringComparison.OrdinalIgnoreCase) < 0, "Player contains " + file);
        Debug.Log("PASS player: " + playerFiles.Length + " output files");
    }

    private static string Archive(UMAContentKind kind) => Path.Combine(Argument("-umaPackages"),
        UMAContentCatalog.PackageStem(kind) + "-" + Argument("-umaPackageVersion") + ".unitypackage");

    private static void ResumeWhenIdle()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
            File.Exists("Library/UMA/ContentInstaller/pending.json") ||
            File.Exists("Library/UMA/ContentInstaller/Layout/pending.json") ||
            File.Exists("Library/UMA/PluginRemoval/pending.json")) return;
        EditorApplication.update -= ResumeWhenIdle;
        SessionState.SetBool(Active + ".Recovering", false);
        try { RunCatalogPhase(); }
        catch (Exception ex) { Fail(ex); }
    }

    private static void RunCatalogPhase()
    {
        var kinds = UMAContentCatalog.PluginDisplayOrder.ToArray();
        Require(kinds.Length == 15, "Expected five parents and ten companions.");
        if (Phase == "RemoveAll")
        {
            Require(UMAPluginPackageRemoval.TryRemoveAll(out string reason, true), reason);
            foreach (var kind in kinds) Require(!File.Exists(UMAContentCatalog.ManifestPath(kind)), "Still installed: " + kind);
            Pass();
            return;
        }
        if (Phase == "Catalog" || Phase == "Prerequisites")
        {
            var guids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kind in kinds)
            {
                Require(File.Exists(Archive(kind)), "Missing archive " + Archive(kind));
                Require(UMAContentPackageArchiveValidator.TryValidate(Archive(kind), kind, out var info, out var error), error);
                var manifest = info.Manifest;
                Require(manifest.requiredPaths.SequenceEqual(UMAContentCatalog.PluginRequiredPaths(kind)), "Required paths differ: " + kind);
                Require(manifest.dependencies.SequenceEqual(UMAContentCatalog.Dependencies(kind)), "Dependencies differ: " + kind);
                Require(manifest.assets.All(a => guids.Add(a.guid)), "Duplicate ownership in " + kind);
                if (Phase == "Prerequisites" && (UMAContentCatalog.ParentPlugin(kind).HasValue || kind == UMAContentKind.Uma2))
                {
                    Require(!UMAContentPackageInstaller.InstallFromFileForAutomation(kind, Archive(kind),
                        UMAContentConflictPolicy.Abort, out var reason) && !string.IsNullOrWhiteSpace(reason),
                        "Unexpected install without dependencies: " + kind);
                    Debug.Log("Expected prerequisite rejection " + kind + ": " + reason);
                }
            }
            Pass();
            return;
        }
        if (!UMAContentPackageInstaller.TryGetInstalledSrpSupport(out _, out var srpError))
        {
            UMASrpPackageArchiveValidator.TryValidateInstalledSupport("URP", out string urp);
            UMASrpPackageArchiveValidator.TryValidateInstalledSupport("HDRP", out string hdrp);
            throw new InvalidOperationException(srpError + " " + urp + " " + hdrp);
        }
        Require(UMAContentPackageInstaller.GetState(UMAContentKind.Uma3) == UMAContentInstallationState.Installed,
            "Install matching UMA3 content in the disposable consumer before running the matrix.");
        int first = 0;
        string resume = Argument("-umaFirstUpgradeParent");
        if ((Phase == "Upgrade" || Phase == "Matrix") && resume.Length != 0)
        {
            var parents = kinds.Where(k => !UMAContentCatalog.ParentPlugin(k).HasValue).ToArray();
            first = Array.FindIndex(parents, k => UMAContentCatalog.Id(k) == resume);
            Require(first >= 0, "Unknown parent " + resume);
            foreach (var earlier in parents.Take(first))
                Require(UMAContentPackageInstaller.GetState(earlier) == UMAContentInstallationState.Installed &&
                    File.Exists("Library/UMA/ContentInstaller/" + UMAContentCatalog.Id(earlier) + "/installed.json"),
                    "Cannot resume before completing " + earlier);
            if (Phase == "Matrix")
            {
                foreach (var child in parents.Take(first).SelectMany(UMAContentCatalog.Companions))
                    Require(UMAContentPackageInstaller.GetState(child) == UMAContentInstallationState.Installed,
                        "Cannot resume before completing " + child);
                int step = 0;
                var start = Argument("-umaFirstMatrixStep");
                if (start.Length != 0)
                    Require(int.TryParse(start, out step) && step >= 0 && step < MatrixSteps, "Invalid resume step " + start);
                if (step > 0)
                    Require(UMAContentPackageInstaller.GetState(parents[first]) == UMAContentInstallationState.Installed,
                        "Cannot resume before installing " + parents[first]);
                first = first * MatrixSteps + step;
            }
            Debug.Log("Resuming " + Phase + " at " + resume);
        }
        SessionState.SetInt(Active + ".Step", first);
        SessionState.SetBool(Active + ".Waiting", false);
        SessionState.SetBool(Active, true);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    private const int MatrixSteps = 7;

    private static string TreeHash(UMAContentKind child)
    {
        string root = UMAContentCatalog.Root(child);
        using var sha = System.Security.Cryptography.SHA256.Create();
        var entries = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Append(root + ".meta").OrderBy(p => p, StringComparer.Ordinal).Select(path =>
            {
                using var stream = File.OpenRead(path);
                return path + " " + Convert.ToBase64String(sha.ComputeHash(stream));
            });
        string index = string.Join("\n", entries);
        return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(index)));
    }

    private static void StartCleanReplace(UMAContentKind kind, UMAContentKind[] children, string marker)
    {
        Require(UMAContentPackageInstaller.GetState(kind) == UMAContentInstallationState.Installed,
            "Install this family first: " + kind);
        foreach (var child in children)
        {
            Require(UMAContentPackageInstaller.GetState(child) == UMAContentInstallationState.Installed,
                "Missing companion before clean replacement: " + child);
            SessionState.SetString(Active + ".Hash." + child, TreeHash(child));
        }
        Require(UMAContentPackageArchiveValidator.TryValidate(Archive(kind), kind, out var archive, out var error), error);
        Require(!File.Exists(marker), "Unexpected clean-replace marker " + marker);
        File.WriteAllText(marker, "Remove only this unowned parent file.");
        AssetDatabase.ImportAsset(marker, ImportAssetOptions.ForceSynchronousImport);
        // Exercise the same clean-replacement branch as the checkbox in the conflict dialog.
        // The public non-interactive installer always preserves extras.
        var start = typeof(UMAContentPackageInstaller).GetMethod("BeginImport", BindingFlags.NonPublic | BindingFlags.Static);
        object[] args = { kind, Archive(kind), archive, null, null, true };
        Require((bool)start.Invoke(null, args), args[3] as string);
    }

    private static void AdvanceMatrix()
    {
        if (File.Exists("Library/UMA/ContentInstaller/pending.json") || File.Exists("Library/UMA/PluginRemoval/pending.json")) return;
        var parents = UMAContentCatalog.Plugins.Where(k => !UMAContentCatalog.ParentPlugin(k).HasValue).ToArray();
        if (Phase == "MaskUpgrade") parents = new[] { UMAContentKind.OverlayPainter };
        int index = SessionState.GetInt(Active + ".Step", 0);
        // Leave the complete family installed for workflow checks and RemoveAll.
        int count = Phase == "Matrix" ? MatrixSteps : 1;
        if (index >= count * parents.Length) { Pass(); return; }
        var parent = parents[index / count];
        var children = UMAContentCatalog.Companions(parent).ToArray();
        var examples = children.Single(k => !UMAContentCatalog.IsTests(k));
        var tests = children.Single(UMAContentCatalog.IsTests);
        int step = index % count;
        var kind = step switch { 1 or 2 or 4 => examples, 3 => tests, _ => parent };
        if (Phase == "RemoveTests") kind = tests;
        if (Phase == "MaskUpgrade") kind = examples;
        string marker = UMAContentCatalog.Root(parent) + "/UMAValidationCleanReplace.txt";
        bool remove = step == 2 || Phase == "RemoveTests";
        if (!SessionState.GetBool(Active + ".Waiting", false))
        {
            SessionState.SetBool(Active + ".Waiting", true);
            SessionState.SetFloat(Active + ".Started", (float)EditorApplication.timeSinceStartup);
            if (Phase == "Upgrade")
                foreach (var child in children)
                    SessionState.SetBool(Active + "." + child, UMAContentCatalog.LegacyRoots(child)
                        .Append(UMAContentCatalog.Root(child)).Any(r => File.Exists(r + "/" + UMAContentCatalog.ManifestFileName)));
            if (Phase == "MaskUpgrade")
            {
                string oldMask = UMAContentCatalog.Root(examples) + "/SlotMask/SlotMaskExample.asset";
                Require(AssetDatabase.AssetPathToGUID(oldMask) == "56de2b79077dee2448925764f9945981" &&
                    UMAContentPackageInstaller.GetState(examples) == UMAContentInstallationState.Missing,
                    "Start with an upgraded parent containing just the old slot mask.");
            }
            if (Phase == "CleanReplace") StartCleanReplace(parent, children, marker);
            else if (remove)
                Require(UMAPluginPackageRemoval.TryRemove(kind, out string removalError, true), removalError);
            else
                Require(UMAContentPackageInstaller.InstallFromFileForAutomation(kind, Archive(kind),
                    UMAContentConflictPolicy.BackupAndReplace, out var error), error);
            return;
        }
        if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Active + ".Started", 0) < 2) return;
        bool Installed(UMAContentKind k) => UMAContentPackageInstaller.GetState(k) == UMAContentInstallationState.Installed;
        Require(Installed(parent), "Parent failed: " + parent);
        Require(UMAContentPackageInstaller.GetInstalledVersion(parent) == Argument("-umaExpectedUma"), "Wrong release: " + parent);
        foreach (var child in children)
        {
            bool expected = Phase == "CleanReplace" ? true :
                Phase == "RemoveTests" || Phase == "MaskUpgrade" ? child == examples : Phase == "Upgrade" ? SessionState.GetBool(Active + "." + child, false) :
                (child == examples ? step == 1 || step >= 4 : step >= 3);
            Require(Installed(child) == expected, "Unexpected companion state: " + child + " at step " + step);
            Require(!UMAContentCatalog.LegacyRoots(child).Any(r => File.Exists(r + "/" + UMAContentCatalog.ManifestFileName)),
                "Old manifest remains: " + child);
        }
        if (Phase == "CleanReplace")
        {
            Require(!File.Exists(marker) && !File.Exists(marker + ".meta"), "Extra file survived clean replacement " + marker);
            foreach (var child in children)
                Require(TreeHash(child) == SessionState.GetString(Active + ".Hash." + child, ""),
                    "Clean replacement changed companion content " + child);
        }
        if (step >= 4 || Phase == "CleanReplace") Require(!UMAPluginPackageRemoval.CanRemove(parent, out _, out _), "Parent must be protected");
        Debug.Log("PASS " + Phase + " " + parent + " step " + step);
        SessionState.SetInt(Active + ".Step", index + 1);
        SessionState.SetBool(Active + ".Waiting", false);
    }

    private static void ValidateInstalled()
    {
        Require(UMAContentPackageInstaller.GetState(UMAContentKind.OverlayPainter) == UMAContentInstallationState.Installed, "Plugin is not installed.");
        Require(AssetDatabase.LoadAssetAtPath<ComputeShader>(Root + "/Shaders/StrokeRasterize.compute") != null, "Packaged compute shader is missing.");
        Require(Type.GetType("UMA.TexturePaint.Editor.TexturePaintStageWindow, UMA.TexturePaint.Editor") != null, "Painter editor did not compile.");
        var registry = typeof(UMAPluginGUI).Assembly.GetType("UMA.Editors.UMAPluginRegistry", true);
        var actions = (Array)registry.GetProperty("Actions", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        int painter = 0;
        foreach (object action in actions)
        {
            var method = (MethodInfo)action.GetType().GetField("Method", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(action);
            if (method.DeclaringType.FullName == "UMA.TexturePaint.Editor.TexturePaintPluginActions") painter++;
        }
        Require(painter == 2, "Painter launcher discovery failed.");
    }
    private static void CheckRelocation()
    {
        const string moved = "Assets/RelocatedOverlayPainter";
        EditorApplication.LockReloadAssemblies();
        try
        {
            string error = AssetDatabase.MoveAsset(Root, moved); Require(string.IsNullOrEmpty(error), error);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var type = Type.GetType("UMA.TexturePaint.Editor.TexturePaintAssets, UMA.TexturePaint.Editor", true);
            Require((string)type.GetProperty("Root").GetValue(null) == moved, "Resources did not follow the installation anchor.");
        }
        finally
        {
            if (Directory.Exists(moved))
            {
                string error = AssetDatabase.MoveAsset(moved, Root);
                if (!string.IsNullOrEmpty(error)) Debug.LogError(error);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EditorApplication.UnlockReloadAssemblies();
        }
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Pass()
    {
        SessionState.SetBool(Active, false); EditorApplication.update -= Tick;
        File.WriteAllText("Library/plugin-" + Phase + ".txt", "PASS " + Phase + "; Unity " + Application.unityVersion + "; " + UMASettings.GetSettings().UMAVersion);
        EditorApplication.Exit(0);
    }
    private static void Fail(Exception exception)
    {
        SessionState.SetBool(Active, false); EditorApplication.update -= Tick;
        Debug.LogException(exception); File.WriteAllText("Library/plugin-" + Phase + ".txt", exception.ToString());
        EditorApplication.Exit(1);
    }
}
