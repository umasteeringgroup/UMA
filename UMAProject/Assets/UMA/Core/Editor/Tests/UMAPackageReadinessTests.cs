using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Compilation;
using UnityEngine;
using UMA.CharacterSystem;
using UMA.Editors.PackageSupport;

namespace UMA.Editors.Tests
{
    [TestFixture]
    [Category("UMA")]
    [Category("Package Readiness")]
    public sealed class UMAPackageReadinessTests
    {
        [Serializable]
        private sealed class AssemblyDefinitionData
        {
            public string name;
            public string[] references;
            public string[] defineConstraints;
            public VersionDefineData[] versionDefines;
        }

        [Serializable]
        private sealed class VersionDefineData
        {
            public string name;
            public string expression;
            public string define;
        }

        [Test]
        public void InstallationRootResolvesCoreAssets()
        {
            string root = UMAPathUtility.InstallAssetRoot;
            Assert.That(root.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                        root.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase), Is.True, root);
            Assert.That(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                UMAPathUtility.ResolveInstallAssetPath("Core/UMA_Core.asmdef")), Is.Not.Null);
            UMASettings settings =
                AssetDatabase.LoadAssetAtPath<UMASettings>(
                    UMAPathUtility.ResolveInstallAssetPath(
                        "InternalDataStore/InGame/Resources/UMASettings.asset"));
            GameObject generatorPrefab =
                AssetDatabase.LoadAssetAtPath<GameObject>(
                    UMAPathUtility.ResolveInstallAssetPath(
                        "Core/Defaults/UMA_GLIB.prefab"));
            Assert.That(settings, Is.Not.Null);
            Assert.That(generatorPrefab, Is.Not.Null);
            Assert.That(settings.generatorPrefab, Is.EqualTo(generatorPrefab));
            UMAGenerator generator = generatorPrefab.GetComponent<UMAGenerator>();
            Assert.That(generator, Is.Not.Null);
            Assert.That(generator.meshCombiner, Is.Not.Null);
            Assert.That(generator.textureMerge, Is.Not.Null);
            Assert.That(generator.defaultRendererAsset, Is.Not.Null);
#if false // URP/HDRP installer-package checks are disabled for the next UMA version.
            string urpInstallerPath = UMAPathUtility.ResolveInstallAssetPath(
                "SRP/UMAURP.unitypackage");
            string hdrpInstallerPath = UMAPathUtility.ResolveInstallAssetPath(
                "SRP/UMAHDRP.unitypackage");
            Assert.That(File.Exists(UMAPathUtility.ResolveAbsolutePath(
                urpInstallerPath)), Is.True, urpInstallerPath);
            Assert.That(File.Exists(UMAPathUtility.ResolveAbsolutePath(
                hdrpInstallerPath)), Is.True, hdrpInstallerPath);
#endif
            string whatsNewPath = UMAPathUtility.ResolveInstallAssetPath(
                "Docs/!WhatsNewInUMA3.md");
            Assert.That(AssetDatabase.LoadAssetAtPath<TextAsset>(whatsNewPath),
                Is.Not.Null, whatsNewPath);

            string[] shippedResourcePaths =
            {
                "InternalDataStore/InGame/Resources/AssetIndexer.asset",
                "InternalDataStore/InGame/Resources/UmaBanner.png",
                "InternalDataStore/Editor/Resources/UMAWelcomeScenes.asset",
                "InternalDataStore/InGame/Resources/Shader/Combiner.compute",
                "InternalDataStore/InGame/Resources/Shader/NormalShader.compute",
                "InternalDataStore/InGame/Resources/Shader/DQSkin.compute",
                "InternalDataStore/InGame/Resources/PlaceholderAssets/bonemesh.fbx"
            };
            for (int i = 0; i < shippedResourcePaths.Length; i++)
            {
                string path = UMAPathUtility.ResolveInstallAssetPath(
                    shippedResourcePaths[i]);
                Assert.That(AssetDatabase.LoadMainAssetAtPath(path),
                    Is.Not.Null, path);
            }
        }

        [Test]
        public void EditableContentAlwaysResolvesBelowAssets()
        {
            Assert.That(UMAPathUtility.ResolveUma3ContentPath("Races/Test.asset"),
                Is.EqualTo("Assets/UMA/UMA3/Races/Test.asset"));
            Assert.That(UMAPathUtility.ResolveUma2ContentPath("Races/Test.asset"),
                Is.EqualTo("Assets/UMA/UMA2/Races/Test.asset"));
            Assert.That(UMAPathUtility.ResolveLegacyInstallAssetPath(
                    "Assets/UMA/UMA2/Races/Test.asset"),
                Is.EqualTo("Assets/UMA/UMA2/Races/Test.asset"));
            Assert.That(UMAPathUtility.ResolveLegacyInstallAssetPath(
                    "Assets/UMA2/Races/Test.asset"),
                Is.EqualTo("Assets/UMA/UMA2/Races/Test.asset"));
            Assert.That(UMAPathUtility.IsProjectOwnedUmaAssetPath(
                "Assets/UMA/UMA3/Wearables/Icons"), Is.True);
            Assert.That(UMAPathUtility.IsProjectOwnedUmaAssetPath(
                "Assets/UMA/UMA2/Races"), Is.True);
            Assert.That(UMAPathUtility.IsProjectOwnedUmaAssetPath(
                "Assets/UMA/SRP/ShaderGraphs"), Is.True);
            Assert.That(UMAPathUtility.IsProjectOwnedUmaAssetPath(
                "Assets/UMA/Core"), Is.False);
            Assert.That(UMAPathUtility.IsWritableProjectAssetPath(
                UMAPathUtility.Uma3ContentRoot), Is.True);
            Assert.That(UMAPathUtility.IsWritableProjectAssetPath(
                UMAPathUtility.Uma2ContentRoot), Is.True);
        }

        [Test]
        public void ShippedDefaultAssetIndexerLoads()
        {
            UMAAssetIndexer indexer =
                UMAPathUtility.LoadInstallAsset<UMAAssetIndexer>(
                    "InternalDataStore/InGame/Resources/AssetIndexer.asset");
            Assert.That(indexer, Is.Not.Null,
                "The shipped native-format AssetIndexer must remain a valid " +
                "Unity asset; it must never be edited as text.");
        }

        [Test]
        public void InternalLodPrefabKeepsGeneratedMeshReadable()
        {
            string prefabPath = UMAPathUtility.ResolveUma3ContentPath(
                "Getting Started/UMADynamicCharacterAvatar-LOD.prefab");
            GameObject prefab =
                AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null, prefabPath);

            UMA.Examples.UMASimpleLOD lod =
                prefab.GetComponent<UMA.Examples.UMASimpleLOD>();
            UMAData data = prefab.GetComponent<UMAData>();
            Assert.That(lod, Is.Not.Null, prefabPath);
            Assert.That(data, Is.Not.Null, prefabPath);
            Assert.That(lod.useInternalMeshLOD, Is.True,
                "The LOD sample must exercise internal mesh LOD.");
            Assert.That(data.markNotReadable, Is.False,
                "Internal mesh LOD rewrites index buffers at runtime and " +
                "therefore requires a readable generated mesh.");
        }

        [Test]
        public void InstalledUma3SampleScenesUseOnlyUmaOwnedAssets()
        {
            string installRoot = NormalizeAssetPath(
                UMAPathUtility.InstallAssetRoot);
            string srpRoot = NormalizeAssetPath(
                UMAPathUtility.ResolveSrpAssetPath());
            string sceneRoot = srpRoot + "/Samples/Scenes";
            if (!AssetDatabase.IsValidFolder(sceneRoot))
                return;
            string[] sceneGuids = AssetDatabase.FindAssets(
                "t:Scene", new[] { sceneRoot });
            Assert.That(sceneGuids, Is.Not.Empty, sceneRoot);

            var failures = new List<string>();
            for (int sceneIndex = 0; sceneIndex < sceneGuids.Length;
                 sceneIndex++)
            {
                string scenePath = NormalizeAssetPath(
                    AssetDatabase.GUIDToAssetPath(sceneGuids[sceneIndex]));
                string[] dependencies = AssetDatabase.GetDependencies(
                    scenePath, true);
                for (int dependencyIndex = 0;
                     dependencyIndex < dependencies.Length;
                     dependencyIndex++)
                {
                    string dependency = NormalizeAssetPath(
                        dependencies[dependencyIndex]);
                    bool usesUma2 = IsPathInside(dependency,
                        UMAPathUtility.Uma2ContentRoot);
                    if (usesUma2 || (dependency.StartsWith("Assets/",
                            StringComparison.OrdinalIgnoreCase) &&
                        !IsPathInside(dependency, installRoot) &&
                        !IsPathInside(dependency, srpRoot) &&
                        !IsPathInside(dependency,
                            UMAPathUtility.Uma3ContentRoot)))
                    {
                        failures.Add(scenePath + " -> " + dependency);
                    }
                }
            }

            Assert.That(failures, Is.Empty,
                "UMA 3 sample scenes must not depend on assets outside core UMA " +
                "and the selected SRP installation:\n" + string.Join("\n", failures));
        }

        [Test]
        public void EveryUmaScriptBelongsToAnExplicitAssembly()
        {
            string[] roots = ContentAndInstallRoots();
            string[] asmdefGuids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset",
                roots);
            var assemblyDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < asmdefGuids.Length; i++)
            {
                string asmdefPath = AssetDatabase.GUIDToAssetPath(asmdefGuids[i]);
                assemblyDirectories.Add(NormalizeAssetPath(Path.GetDirectoryName(asmdefPath)));
            }

            string[] scriptGuids = AssetDatabase.FindAssets("t:MonoScript",
                roots);
            var failures = new List<string>();
            for (int i = 0; i < scriptGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(scriptGuids[i]);
                string assembly = CompilationPipeline.GetAssemblyNameFromScriptPath(path);
                bool belongsToDisabledOptionalAssembly = string.IsNullOrEmpty(assembly) &&
                    HasAssemblyDefinitionAncestor(path, assemblyDirectories);
                if ((!belongsToDisabledOptionalAssembly && string.IsNullOrEmpty(assembly)) ||
                    (!string.IsNullOrEmpty(assembly) &&
                     assembly.StartsWith("Assembly-CSharp", StringComparison.Ordinal)))
                    failures.Add(path + " -> " + (assembly ?? "(none)"));
            }
            Assert.That(failures, Is.Empty,
                "UPM scripts must not rely on predefined project assemblies:\n" +
                string.Join("\n", failures));
        }

        [Test]
        public void AssemblyDefinitionsHaveUniqueNamesAndFolders()
        {
            string[] asmdefGuids = AssetDatabase.FindAssets(
                "t:AssemblyDefinitionAsset",
                ContentAndInstallRoots());
            var pathsByName = new Dictionary<string, List<string>>(
                StringComparer.OrdinalIgnoreCase);
            var pathsByDirectory = new Dictionary<string, List<string>>(
                StringComparer.OrdinalIgnoreCase);
            var failures = new List<string>();

            for (int i = 0; i < asmdefGuids.Length; i++)
            {
                string path = NormalizeAssetPath(
                    AssetDatabase.GUIDToAssetPath(asmdefGuids[i]));
                AssemblyDefinitionData definition =
                    UnityEngine.JsonUtility.FromJson<AssemblyDefinitionData>(
                        File.ReadAllText(
                            UMAPathUtility.ResolveAbsolutePath(path)));
                string name = definition?.name;
                if (string.IsNullOrWhiteSpace(name))
                {
                    failures.Add(path + " -> missing assembly name");
                    continue;
                }

                AddPath(pathsByName, name, path);
                AddPath(pathsByDirectory,
                    NormalizeAssetPath(Path.GetDirectoryName(path)), path);
            }

            AddDuplicateFailures(pathsByName,
                "duplicate assembly name", failures);
            AddDuplicateFailures(pathsByDirectory,
                "multiple assembly definitions in one folder", failures);

            Assert.That(failures, Is.Empty,
                "UMA package assembly definitions must have unique names " +
                "and folders:\n" + string.Join("\n", failures));
        }

        [Test]
        public void PackageMetadataGuidsAreUnique()
        {
            string installRoot = UMAPathUtility.ResolveAbsolutePath(
                UMAPathUtility.InstallAssetRoot);
            var pathsByGuid = new Dictionary<string, List<string>>(
                StringComparer.OrdinalIgnoreCase);
            var failures = new List<string>();

            foreach (string metaPath in Directory.EnumerateFiles(
                         installRoot, "*.meta", SearchOption.AllDirectories))
            {
                string guid = ReadMetaGuid(metaPath);
                string displayPath = NormalizeAssetPath(metaPath)
                    .Substring(NormalizeAssetPath(installRoot).Length)
                    .TrimStart('/');
                if (string.IsNullOrWhiteSpace(guid))
                {
                    failures.Add(displayPath + " -> missing GUID");
                    continue;
                }

                AddPath(pathsByGuid, guid, displayPath);
            }

            AddDuplicateFailures(pathsByGuid, "duplicate asset GUID",
                failures);
            Assert.That(failures, Is.Empty,
                "UMA package metadata must contain unique GUIDs:\n" +
                string.Join("\n", failures));
        }

        private static string ReadMetaGuid(string metaPath)
        {
            foreach (string line in File.ReadLines(metaPath))
            {
                if (!line.StartsWith("guid:",
                        StringComparison.OrdinalIgnoreCase))
                    continue;
                return line.Substring("guid:".Length).Trim();
            }
            return null;
        }

        private static void AddPath(
            Dictionary<string, List<string>> pathsByKey,
            string key,
            string path)
        {
            if (!pathsByKey.TryGetValue(key, out List<string> paths))
            {
                paths = new List<string>();
                pathsByKey.Add(key, paths);
            }
            paths.Add(path);
        }

        private static void AddDuplicateFailures(
            Dictionary<string, List<string>> pathsByKey,
            string description,
            List<string> failures)
        {
            foreach (KeyValuePair<string, List<string>> item in pathsByKey)
            {
                if (item.Value.Count > 1)
                {
                    failures.Add(description + " '" + item.Key + "': " +
                        string.Join(", ", item.Value));
                }
            }
        }

        private static bool HasAssemblyDefinitionAncestor(
            string assetPath,
            HashSet<string> assemblyDirectories)
        {
            string directory = NormalizeAssetPath(Path.GetDirectoryName(assetPath));
            string installRoot = NormalizeAssetPath(UMAPathUtility.InstallAssetRoot);
            while (!string.IsNullOrEmpty(directory) &&
                   directory.StartsWith(installRoot, StringComparison.OrdinalIgnoreCase))
            {
                if (assemblyDirectories.Contains(directory))
                    return true;

                string parent = NormalizeAssetPath(Path.GetDirectoryName(directory));
                if (string.Equals(parent, directory, StringComparison.OrdinalIgnoreCase))
                    break;
                directory = parent;
            }
            return false;
        }

        private static string NormalizeAssetPath(string path)
        {
            return (path ?? string.Empty).Replace('\\', '/').TrimEnd('/');
        }

        private static string[] ContentAndInstallRoots()
        {
            var roots = new List<string> { UMAPathUtility.InstallAssetRoot };
            if (AssetDatabase.IsValidFolder(UMAPathUtility.Uma3ContentRoot) &&
                !roots.Exists(root => IsPathInside(
                    UMAPathUtility.Uma3ContentRoot, root)))
                roots.Add(UMAPathUtility.Uma3ContentRoot);
            if (AssetDatabase.IsValidFolder(UMAPathUtility.Uma2ContentRoot) &&
                !roots.Exists(root => IsPathInside(
                    UMAPathUtility.Uma2ContentRoot, root)))
                roots.Add(UMAPathUtility.Uma2ContentRoot);
            return roots.ToArray();
        }

        private static bool IsPathInside(string path, string root)
        {
            path = NormalizeAssetPath(path);
            root = NormalizeAssetPath(root);
            return string.Equals(path, root,
                       StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith(root + "/",
                       StringComparison.OrdinalIgnoreCase);
        }

        [Test]
        public void UmaAssembliesDoNotReferenceConsumerAssemblyCSharp()
        {
            string[] asmdefGuids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset",
                new[] { UMAPathUtility.InstallAssetRoot });
            var failures = new List<string>();
            for (int i = 0; i < asmdefGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(asmdefGuids[i]);
                string json = File.ReadAllText(UMAPathUtility.ResolveAbsolutePath(path));
                if (json.IndexOf("\"Assembly-CSharp\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    failures.Add(path);
            }
            Assert.That(failures, Is.Empty,
                "Package assemblies cannot depend on a consumer project's Assembly-CSharp:\n" +
                string.Join("\n", failures));
        }

        private static string ReadJsonString(string json, string propertyName)
        {
            Match match = Regex.Match(json,
                "\\\"" + Regex.Escape(propertyName) +
                "\\\"\\s*:\\s*\\\"(?<value>[^\\\"]*)\\\"");
            Assert.That(match.Success, Is.True,
                "Missing JSON string property: " + propertyName);
            return match.Groups["value"].Value;
        }

        [Test]
        public void OptionalPackageReferencesAreConfinedToConstrainedAssemblies()
        {
            string[] asmdefGuids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset",
                new[] { UMAPathUtility.InstallAssetRoot });
            var failures = new List<string>();
            for (int i = 0; i < asmdefGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(asmdefGuids[i]);
                AssemblyDefinitionData definition = UnityEngine.JsonUtility.FromJson<AssemblyDefinitionData>(
                    File.ReadAllText(UMAPathUtility.ResolveAbsolutePath(path)));
                string[] references = definition?.references ?? Array.Empty<string>();
                string[] constraints = definition?.defineConstraints ?? Array.Empty<string>();
                for (int referenceIndex = 0; referenceIndex < references.Length; referenceIndex++)
                {
                    string reference = references[referenceIndex] ?? string.Empty;
                    if (reference.IndexOf("Addressable", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        reference.IndexOf("ResourceManager", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (Array.IndexOf(constraints, "UMA_ADDRESSABLES") < 0)
                            failures.Add(path + " -> " + reference + " lacks UMA_ADDRESSABLES");
                    }
                    if (reference.IndexOf("Formats.Fbx", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        Array.IndexOf(constraints, "UMA_FBX_EXPORT") < 0)
                        failures.Add(path + " -> " + reference + " lacks UMA_FBX_EXPORT");
                    if (reference.IndexOf("Unity.2D.Sprite.Editor", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        bool constrained = Array.IndexOf(constraints, "UMA_2D_SPRITE") >= 0;
                        bool packageDetected = definition.versionDefines != null &&
                            Array.Exists(definition.versionDefines, item =>
                                item != null &&
                                string.Equals(item.name, "com.unity.2d.sprite",
                                    StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(item.define, "UMA_2D_SPRITE",
                                    StringComparison.Ordinal));
                        if (!constrained || !packageDetected)
                            failures.Add(path + " -> " + reference +
                                " must be isolated by a com.unity.2d.sprite version define");
                    }
                    if (reference.IndexOf("HighDefinition", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        bool constrained = Array.IndexOf(constraints, "UMA_HDRP") >= 0;
                        bool packageDetected = definition.versionDefines != null &&
                            Array.Exists(definition.versionDefines, item =>
                                item != null &&
                                string.Equals(item.name, "com.unity.render-pipelines.high-definition",
                                    StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(item.define, "UMA_HDRP",
                                    StringComparison.Ordinal));
                        if (!constrained || !packageDetected)
                            failures.Add(path + " -> " + reference +
                                " must be isolated by a com.unity.render-pipelines.high-definition version define");
                    }
                    if (reference.IndexOf("TestRunner", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        bool constrained = Array.IndexOf(constraints, "UMA_TEST_FRAMEWORK") >= 0;
                        bool packageDetected = definition.versionDefines != null &&
                            Array.Exists(definition.versionDefines, item =>
                                item != null &&
                                string.Equals(item.name, "com.unity.test-framework",
                                    StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(item.define, "UMA_TEST_FRAMEWORK",
                                    StringComparison.Ordinal));
                        if (!constrained || !packageDetected)
                            failures.Add(path + " -> " + reference +
                                " must be isolated by a com.unity.test-framework version define");
                    }
                }
            }

            Assert.That(failures, Is.Empty,
                "Optional package references leaked into an unconditional assembly:\n" +
                string.Join("\n", failures));
        }

        [Test]
        public void PackageManifestDoesNotInstallOptionalIntegrations()
        {
            string manifestPath = UMAPathUtility.ResolveInstallAssetPath("package.json");
            string json = File.ReadAllText(UMAPathUtility.ResolveAbsolutePath(manifestPath));
            Assert.That(json, Does.Not.Contain("com.unity.addressables"));
            Assert.That(json, Does.Not.Contain("com.unity.formats.fbx"));
            Assert.That(json, Does.Not.Contain("com.unity.2d.sprite"));
            Assert.That(json, Does.Not.Contain(
                "com.unity.render-pipelines.high-definition"));
            Assert.That(json, Does.Not.Contain(
                "com.unity.render-pipelines.universal"));
            Assert.That(json, Does.Not.Contain("com.unity.test-framework"));
        }

        [Test]
        public void PackageManifestContainsDirectCompileDependencies()
        {
            string manifestPath = UMAPathUtility.ResolveInstallAssetPath("package.json");
            string json = File.ReadAllText(UMAPathUtility.ResolveAbsolutePath(manifestPath));
            string[] requiredPackages =
            {
                "com.unity.burst",
                "com.unity.collections",
                "com.unity.inputsystem",
                "com.unity.jobs",
                "com.unity.mathematics",
                "com.unity.timeline",
                "com.unity.ugui",
                "com.unity.modules.animation",
                "com.unity.modules.assetbundle",
                "com.unity.modules.audio",
                "com.unity.modules.cloth",
                "com.unity.modules.director",
                "com.unity.modules.imageconversion",
                "com.unity.modules.imgui",
                "com.unity.modules.jsonserialize",
                "com.unity.modules.physics",
                "com.unity.modules.ui",
                "com.unity.modules.uielements",
                "com.unity.modules.unitywebrequest"
            };

            for (int i = 0; i < requiredPackages.Length; i++)
                Assert.That(json, Does.Contain("\"" + requiredPackages[i] + "\""),
                    requiredPackages[i]);
        }

        private static void AssertOptionalNamespaceBoundary(
            string source,
            string path,
            string namespaceName,
            string requiredPathFragment,
            List<string> failures,
            string alternatePathFragment = null)
        {
            if (source.IndexOf(namespaceName, StringComparison.Ordinal) < 0)
                return;
            if (path.IndexOf(requiredPathFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                return;
            if (!string.IsNullOrEmpty(alternatePathFragment) &&
                path.IndexOf(alternatePathFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                return;
            failures.Add(path + " -> " + namespaceName);
        }
    }
}
