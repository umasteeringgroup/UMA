using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.PackageSupport
{
    /// <summary>Builds manifest-validated plugins without importing temporary assets or bundling dependencies.</summary>
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMAPluginPackageBuilder
    {
        private static readonly byte[] Padding = new byte[512];

        [MenuItem("UMA/Build/Build Plugin Packages", priority = 100)]
        private static void BuildMenu()
        {
            try
            {
                // The menu build makes each built manifest the installed one, so the Plugins page shows the built version.
                var results = BuildAllWithResults(UMAPluginPackageFiles.DefaultDirectory, updateInstalledManifests: true);
                // UMA 3 Content is packaged by the release script, but its version here must not wait for that.
                string report = FormatBuildReport(results) + RefreshInstalledContentManifest(results);
                Debug.Log("[UMA Plugins]\n" + report);
                foreach (var failure in results.Where(r => r.Error != null)) Debug.LogException(failure.Error);
                if (EditorUtility.DisplayDialog("Plugin build results", report, "OK", "Open Package Folder")) return;
                if (Directory.Exists(UMAPluginPackageFiles.DefaultDirectory))
                    EditorUtility.RevealInFinder(UMAPluginPackageFiles.DefaultDirectory);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Plugin build failed", exception.Message, "OK");
            }
        }

        [MenuItem("UMA/Build/Build Plugin Packages", true)]
        private static bool CanBuild() => !EditorApplication.isCompiling && !EditorApplication.isUpdating &&
            !File.Exists("Library/UMA/ContentInstaller/pending.json") &&
            !File.Exists("Library/UMA/PluginRemoval/pending.json");

        [MenuItem("UMA/Build/Open plugin folder", priority = 101)]
        private static void OpenPluginFolder()
        {
            EditorUtility.RevealInFinder(UMAPluginPackageFiles.DefaultDirectory);
        }

        [MenuItem("UMA/Build/Open plugin folder", true)]
        private static bool CanOpenPluginFolder() => Directory.Exists(UMAPluginPackageFiles.DefaultDirectory);

        [MenuItem("UMA/Build/Update UMA 3 Content Manifest", priority = 102)]
        private static void UpdateContentManifestMenu()
        {
            try
            {
                string message = UpdateUma3ContentManifest();
                Debug.Log("[UMA Content] " + message);
                EditorUtility.DisplayDialog("UMA 3 Content manifest", message, "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("UMA 3 Content manifest was not updated", exception.Message, "OK");
            }
        }

        [MenuItem("UMA/Build/Update UMA 3 Content Manifest", true)]
        private static bool CanUpdateContentManifest() => CanBuild() && File.Exists(UMAContentCatalog.ManifestPath(UMAContentKind.Uma3));

        /// <summary>
        /// Rewrites the installed UMA 3 Content manifest from the files on disk (see
        /// <see cref="UpdateInstalledContentManifest"/>) and says what happened. Nothing else is written.
        /// </summary>
        internal static string UpdateUma3ContentManifest()
        {
            const UMAContentKind kind = UMAContentKind.Uma3;
            string path = UMAContentCatalog.ManifestPath(kind);
            try
            {
                EditorUtility.DisplayProgressBar("UMA 3 Content manifest", "Reading the files under " + UMAContentCatalog.Root(kind), 0.5f);
                bool changed = UpdateInstalledContentManifest(kind);
                if (changed) InstalledManifestsChanged?.Invoke();
                if (!UMAContentPackageArchiveValidator.TryReadInstalledManifest(kind, out var manifest, out string error))
                    throw new InvalidDataException(error);
                return (changed ? "The manifest was rewritten from the files on disk." : "The manifest already matched the files on disk.") +
                    "\n\n" + path + "\nVersion " + manifest.contentVersion + ", " + manifest.assets.Length + " files and folders.";
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        /// <summary>Batch entry for comparing the menu builder with the PowerShell archives.</summary>
        public static void BuildForValidation()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-umaBuildDirectory");
            if (!Application.isBatchMode || index < 0 || index + 1 >= args.Length)
                throw new ArgumentException("Specify -umaBuildDirectory under the project's tmp directory.");
            string output = Path.GetFullPath(args[index + 1]);
            if (!output.StartsWith(Path.GetFullPath("tmp") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Validation output must be under tmp.");
            var all = BuildAll(output);
            if (all.Length != UMAContentCatalog.Plugins.Count())
                throw new InvalidDataException("Expected the complete plugin catalog, built " + all.Length);
            Build(UMAContentKind.OverlayPainter, Path.Combine(output, "parent-only"));
            Debug.Log("[UMA Plugins] Validated " + all.Length + " archives and a parent-only build.");
        }

        public static string[] BuildAll(string destination)
        {
            var results = BuildAllWithResults(destination);
            // Preserve failure signaling for automated callers while still attempting the other packages.
            if (results.Any(r => r.Cancelled)) throw new OperationCanceledException(FormatBuildReport(results));
            if (results.Any(r => r.Error != null))
                throw new AggregateException(FormatBuildReport(results), results.Where(r => r.Error != null).Select(r => r.Error));
            return results.Select(r => r.Package).ToArray();
        }

        public sealed class PackageBuildResult
        {
            public UMAContentKind Kind { get; internal set; }
            public string Package { get; internal set; }
            public Exception Error { get; internal set; }
            public bool Cancelled { get; internal set; }
            /// <summary>Why the plugin's installed manifest could not be brought up to date with the built package; null otherwise.</summary>
            public string InstalledManifestError { get; internal set; }
        }

        /// <summary>Raised after a build has changed at least one plugin's installed manifest.</summary>
        public static event Action InstalledManifestsChanged;

        /// <summary>
        /// Builds every plugin whose sources are present. When <paramref name="updateInstalledManifests"/> is explicitly enabled,
        /// each built package's manifest also becomes that plugin's installed manifest, so the project reports the
        /// built version and removal sees the packaged files as unchanged.
        /// </summary>
        public static PackageBuildResult[] BuildAllWithResults(string destination, bool updateInstalledManifests = false)
        {
            if (!CanBuild()) throw new InvalidOperationException("Wait for the current import or package operation to finish.");
            var kinds = UMAContentCatalog.PluginDisplayOrder.Where(k => UMAContentCatalog.PluginRequiredPaths(k).Any(File.Exists)).ToArray();
            var manifestErrors = new Dictionary<UMAContentKind, string>();
            bool manifestsChanged = false;
            try
            {
                var results = BuildBatch(kinds, kind =>
                {
                    string package = Build(kind, destination, out string manifestJson);
                    if (!Application.isBatchMode) UMAPluginPackageFiles.Remember(kind, package);
                    if (updateInstalledManifests)
                    {
                        // The package is already published; a manifest that cannot be written is reported, not a failed build.
                        try { manifestsChanged |= UpdateInstalledManifest(kind, manifestJson); }
                        catch (Exception exception) { manifestErrors[kind] = exception.Message; }
                    }
                    return package;
                }, i => !Application.isBatchMode && EditorUtility.DisplayCancelableProgressBar("Build UMA plugins",
                    UMAContentCatalog.DisplayName(kinds[i]), (float)i / kinds.Length));
                foreach (var result in results)
                    if (manifestErrors.TryGetValue(result.Kind, out string error)) result.InstalledManifestError = error;
                return results;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (manifestsChanged) InstalledManifestsChanged?.Invoke();
            }
        }

        /// <summary>
        /// Makes the manifest of a package that was just built from this project the plugin's installed manifest.
        /// The build hashed the files that are on disk now, so the installed manifest describes them exactly.
        /// Returns false when the installed manifest was already identical.
        /// </summary>
        internal static bool UpdateInstalledManifest(UMAContentKind kind, string manifestJson)
        {
            string path = UMAContentCatalog.ManifestPath(kind);
            if (!WriteInstalledManifest(path, UMAContentCatalog.ManifestGuid(kind), manifestJson)) return false;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return true;
        }

        /// <summary>Writes the manifest and its .meta with the bytes the archive holds. Returns false when both already matched.</summary>
        internal static bool WriteInstalledManifest(string manifestPath, string manifestGuid, string manifestJson)
        {
            if (string.IsNullOrEmpty(manifestJson)) throw new ArgumentException("The built package has no manifest.");
            bool changed = WriteIfDifferent(manifestPath, manifestJson);
            return WriteIfDifferent(manifestPath + ".meta", ManifestMeta(manifestGuid)) || changed;
        }

        private static bool WriteIfDifferent(string path, string text)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            if (File.Exists(path))
            {
                if (File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return false;
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            }
            File.WriteAllBytes(path, bytes);
            return true;
        }

        private static string ManifestMeta(string guid) =>
            "fileFormatVersion: 2\nguid: " + guid + "\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";

        private static PackageBuildResult[] BuildBatch(UMAContentKind[] kinds, Func<UMAContentKind, string> build,
            Func<int, bool> cancel)
        {
            var results = new List<PackageBuildResult>();
            bool cancelled = false;
            for (int i = 0; i < kinds.Length; i++)
            {
                cancelled = cancelled || cancel(i);
                var result = new PackageBuildResult { Kind = kinds[i], Cancelled = cancelled };
                if (!cancelled)
                {
                    try { result.Package = build(kinds[i]); }
                    catch (OperationCanceledException) { result.Cancelled = cancelled = true; }
                    catch (Exception exception) { result.Error = exception; }
                }
                results.Add(result);
            }
            return results.ToArray();
        }

        private static string FormatBuildReport(PackageBuildResult[] results)
        {
            if (results.Length == 0) return "No installed plugin sources were found.";
            int failed = results.Count(r => r.Error != null);
            int cancelled = results.Count(r => r.Cancelled);
            var report = new StringBuilder($"Built: {results.Length - failed - cancelled}   Failed: {failed}");
            if (cancelled > 0) report.Append($"   Cancelled / not built: {cancelled}");
            report.AppendLine().AppendLine();
            foreach (var result in results)
            {
                string status = result.Cancelled ? "Not built (cancelled)" : result.Error != null ? "Failed" : "Built";
                report.AppendLine(status + " — " + UMAContentCatalog.DisplayName(result.Kind));
            }
            foreach (var result in results.Where(r => r.Error != null))
                report.AppendLine().AppendLine(UMAContentCatalog.DisplayName(result.Kind) + ":").AppendLine(result.Error.Message);
            foreach (var result in results.Where(r => r.InstalledManifestError != null))
                report.AppendLine().AppendLine(UMAContentCatalog.DisplayName(result.Kind) + ": built, but its installed manifest was not updated. Reinstall it before removing it.")
                    .AppendLine(result.InstalledManifestError);
            report.AppendLine().Append("Completed packages have been kept.");
            return report.ToString();
        }

        /// <summary>Builds one plugin archive. The project, including the plugin's installed manifest, is left untouched.</summary>
        public static string Build(UMAContentKind kind, string destination) => Build(kind, destination, out _);

        private static string Build(UMAContentKind kind, string destination, out string manifestJson)
        {
            manifestJson = null;
            if (!UMAContentCatalog.IsPlugin(kind)) throw new ArgumentException("Only plugins can be built here.");
            string output = Path.GetFullPath(destination);
            string assets = Path.GetFullPath(Application.dataPath).TrimEnd(Path.DirectorySeparatorChar);
            if (output.Equals(assets, StringComparison.OrdinalIgnoreCase) ||
                output.StartsWith(assets + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Build plugin archives outside Assets to avoid importing nested packages.");
            string manifestPath = UMAContentCatalog.ManifestPath(kind);
            var manifest = CreateManifest(kind, UMAContentCatalog.ManifestGuid(kind), UMAPluginApi.Version,
                UMAContentCatalog.PluginRequiredPaths(kind), out string version);
            var records = manifest.assets;
            string json = JsonUtility.ToJson(manifest, true) + "\n";
            Directory.CreateDirectory(output);
            string target = Path.Combine(output, UMAContentCatalog.PackageStem(kind) + "-" + version + ".unitypackage");
            string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool validated = false;
            try
            {
                using (var file = File.Create(temporary))
                using (var gzip = new GZipStream(file, System.IO.Compression.CompressionLevel.Optimal))
                {
                    foreach (var record in records)
                    {
                        if (File.Exists(record.path)) WriteFile(gzip, record.guid + "/asset", record.path);
                        WriteFile(gzip, record.guid + "/asset.meta", record.path + ".meta");
                        WriteText(gzip, record.guid + "/pathname", record.path);
                    }
                    string guid = UMAContentCatalog.ManifestGuid(kind);
                    WriteText(gzip, guid + "/asset", json);
                    WriteText(gzip, guid + "/asset.meta", ManifestMeta(guid));
                    WriteText(gzip, guid + "/pathname", manifestPath);
                    gzip.Write(Padding, 0, 512); gzip.Write(Padding, 0, 512);
                }
                if (!UMAContentPackageArchiveValidator.TryValidate(temporary, kind, out _, out string error))
                    throw new InvalidDataException(error);
                validated = true;
                PublishValidatedArchive(temporary, target);
                manifestJson = json;
                return target;
            }
            catch (Exception exception)
            {
                throw new IOException("Could not build plugin package:\n" + target + "\n\n" + exception.Message, exception);
            }
            finally
            {
                // A completed archive is useful for recovery if publishing failed. Do not discard it
                // or let cleanup of an incomplete archive hide the original build error.
                if (!validated) TryDeleteBuildFile(temporary);
            }
        }

        /// <summary>
        /// Rewrites the installed manifest of content this builder does not package (UMA 3 Content) from the files
        /// on disk, with the version in UMASettings. The release script still builds that archive; this keeps the
        /// project's own record, and the version the Welcome window shows, current without it.
        /// Returns false when the manifest already matched.
        /// </summary>
        internal static bool UpdateInstalledContentManifest(UMAContentKind kind)
        {
            if (UMAContentCatalog.IsPlugin(kind)) throw new ArgumentException("A plugin's manifest comes from its package build.");
            if (!UMAContentPackageArchiveValidator.TryReadInstalledManifest(kind, out var installed, out string error))
                throw new InvalidDataException(error);
            string path = UMAContentCatalog.ManifestPath(kind);
            var match = Regex.Match(File.ReadAllText(path + ".meta"), @"(?m)^guid:\s*([a-fA-F0-9]{32})\s*$");
            if (!match.Success) throw new InvalidDataException("Missing asset GUID: " + path + ".meta");
            // The catalog holds no required paths for content; the installed manifest's own list stays.
            var manifest = CreateManifest(kind, match.Groups[1].Value, installed.requiredPluginApiVersion,
                installed.requiredPaths, out _);
            // Compare contents, not bytes: the release script formats the same manifest differently.
            if (JsonUtility.ToJson(manifest) == JsonUtility.ToJson(installed)) return false;
            if (!WriteIfDifferent(path, JsonUtility.ToJson(manifest, true) + "\n")) return false;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return true;
        }

        private static string RefreshInstalledContentManifest(PackageBuildResult[] results)
        {
            const UMAContentKind kind = UMAContentKind.Uma3;
            if (results.Any(r => r.Cancelled) || !File.Exists(UMAContentCatalog.ManifestPath(kind))) return string.Empty;
            try
            {
                EditorUtility.DisplayProgressBar("Build UMA plugins", "Updating the UMA 3 Content manifest", 1f);
                if (UpdateInstalledContentManifest(kind)) InstalledManifestsChanged?.Invoke();
                return string.Empty;
            }
            catch (Exception exception)
            {
                return "\n\nUMA 3 Content: its installed manifest was not updated.\n" + exception.Message;
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        /// <summary>Describes the files under the content root as they are on disk now, at the UMASettings version.</summary>
        private static UMAContentManifest CreateManifest(UMAContentKind kind, string manifestGuid, int pluginApiVersion,
            string[] requiredPaths, out string version)
        {
            string root = UMAContentCatalog.Root(kind);
            string manifestPath = UMAContentCatalog.ManifestPath(kind);
            version = UMAPackageVersionUtility.SyncFromInstalledSettings(out string umaVersion);
            if (!Version.TryParse(version.Split('-', '+')[0], out var numeric)) throw new InvalidDataException("Invalid UMA package version.");
            string[] files = EnumerateFiles(root).Where(p => UMAContentCatalog.OwnsPluginPath(kind, p) && !p.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) &&
                p != manifestPath && !p.EndsWith(".user", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".suo", StringComparison.OrdinalIgnoreCase) && !p.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith("~", StringComparison.Ordinal) && !Path.GetFileName(p).StartsWith(".", StringComparison.Ordinal)).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            var paths = new HashSet<string>(files, StringComparer.Ordinal);
            foreach (string file in files)
            {
                string parent = Path.GetDirectoryName(file).Replace('\\', '/');
                while (parent != root)
                {
                    paths.Add(parent);
                    parent = Path.GetDirectoryName(parent).Replace('\\', '/');
                }
            }
            var records = paths.OrderBy(p => p, StringComparer.Ordinal).Select(CreateRecord).ToArray();
            if (records.Select(r => r.guid).Distinct(StringComparer.OrdinalIgnoreCase).Count() != records.Length ||
                records.Any(r => string.Equals(r.guid, manifestGuid, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Duplicate GUID in plugin source.");
            foreach (string required in requiredPaths)
                if (!paths.Contains(required)) throw new FileNotFoundException("Required plugin source is missing: " + required);
            var manifest = new UMAContentManifest
            {
                formatVersion = UMAContentCatalog.CurrentManifestFormatVersion,
                requiredPluginApiVersion = pluginApiVersion,
                contentId = UMAContentCatalog.Id(kind), contentVersion = version, umaVersion = umaVersion,
                requiredCoreVersion = version, minimumCoreVersion = version,
                maximumCoreVersionExclusive = numeric.Major + "." + (numeric.Minor + 1) + ".0",
                installRoot = root, dependencies = UMAContentCatalog.Dependencies(kind),
                requiredPaths = requiredPaths,
                ownedPaths = paths.Append(manifestPath).OrderBy(p => p, StringComparer.Ordinal).ToArray(), assets = records
            };
            if (!UMAContentPackageArchiveValidator.TryValidateManifestStructure(manifest, kind, out string error))
                throw new InvalidDataException(error);
            return manifest;
        }

        internal static void PublishValidatedArchive(string temporary, string target)
        {
            string previous = target + "." + Guid.NewGuid().ToString("N") + ".previous";
            bool movedPrevious = false;
            try
            {
                // Mono's File.Replace can fail with "Unable to remove the file to be replaced"
                // without identifying the file. Rename within this directory instead, keeping the
                // previous archive until the validated replacement is in place.
                if (File.Exists(target))
                {
                    RetryFileOperation(() => File.Move(target, previous));
                    movedPrevious = true;
                }
                RetryFileOperation(() => File.Move(temporary, target));
            }
            catch (Exception exception)
            {
                string recovery = "";
                if (movedPrevious)
                {
                    try
                    {
                        RetryFileOperation(() => File.Move(previous, target));
                        recovery = "\nThe previous package was restored.";
                    }
                    catch (Exception restoreException)
                    {
                        recovery = "\nThe previous package is preserved at:\n" + previous +
                            "\nIt could not be restored: " + restoreException.Message;
                    }
                }
                throw new IOException("Could not install the built archive at:\n" + target +
                    "\n\nThe validated new archive is preserved at:\n" + temporary + recovery +
                    "\n\nClose any application using the destination file and check the folder's write permissions." +
                    "\n" + exception.Message, exception);
            }
            if (movedPrevious) TryDeleteBuildFile(previous);
        }

        private static void RetryFileOperation(Action operation)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { operation(); return; }
                catch (IOException) when (attempt < 3) { }
                catch (UnauthorizedAccessException) when (attempt < 3) { }
                System.Threading.Thread.Sleep(100 * (attempt + 1));
            }
        }

        private static void TryDeleteBuildFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                RetryFileOperation(() =>
                {
                    // These are generated build files, which can inherit read-only from the old archive.
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                    File.Delete(path);
                });
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[UMA Plugins] Could not clean up build file:\n" + path + "\n" + exception.Message);
            }
        }

        private static IEnumerable<string> EnumerateFiles(string root)
        {
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Plugin builds do not follow symbolic links: " + root);
            foreach (string path in Directory.EnumerateFileSystemEntries(root).OrderBy(p => p, StringComparer.Ordinal))
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Plugin builds do not follow symbolic links: " + path);
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (Path.GetFileName(path).EndsWith("~", StringComparison.Ordinal) || Path.GetFileName(path).StartsWith(".", StringComparison.Ordinal)) continue;
                    foreach (string child in EnumerateFiles(path)) yield return child;
                }
                else yield return path.Replace('\\', '/');
            }
        }

        private static UMAContentManifestAsset CreateRecord(string path)
        {
            string meta = path + ".meta";
            if (!File.Exists(meta)) throw new FileNotFoundException("Import plugin source in Unity before building: " + meta);
            var match = Regex.Match(File.ReadAllText(meta), @"(?m)^guid:\s*([a-fA-F0-9]{32})\s*$");
            if (!match.Success) throw new InvalidDataException("Missing asset GUID: " + meta);
            bool file = File.Exists(path);
            return new UMAContentManifestAsset
            {
                path = path, guid = match.Groups[1].Value,
                bytes = file ? new FileInfo(path).Length : 0, sha256 = file ? Hash(path) : "",
                metaBytes = new FileInfo(meta).Length, metaSha256 = Hash(meta)
            };
        }

        private static string Hash(string path)
        {
            using var sha = SHA256.Create(); using var file = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
        }

        internal static void WriteText(Stream target, string name, string value)
        {
            using var source = new MemoryStream(Encoding.UTF8.GetBytes(value));
            WriteEntry(target, name, source);
        }

        internal static void WriteFile(Stream target, string name, string path)
        {
            using var source = File.OpenRead(path);
            WriteEntry(target, name, source);
        }

        // Unity packages use short GUID/record names, so basic USTAR needs no extended path records.
        private static void WriteEntry(Stream target, string name, Stream source)
        {
            byte[] header = new byte[512];
            Put(header, 0, name); Put(header, 100, "0000644\0"); Put(header, 108, "0000000\0");
            Put(header, 116, "0000000\0"); Put(header, 124, Convert.ToString(source.Length, 8).PadLeft(11, '0') + "\0");
            Put(header, 136, "07033241600\0"); Put(header, 148, "        "); header[156] = (byte)'0';
            Put(header, 257, "ustar\0"); Put(header, 263, "00");
            Put(header, 148, Convert.ToString(header.Sum(b => (int)b), 8).PadLeft(6, '0') + "\0 ");
            target.Write(header, 0, header.Length); source.CopyTo(target);
            int padding = (int)((512 - source.Length % 512) % 512);
            if (padding > 0) target.Write(Padding, 0, padding);
        }

        private static void Put(byte[] target, int offset, string value)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            Array.Copy(bytes, 0, target, offset, bytes.Length);
        }
    }
}
