using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static UMA.Editors.PackageSupport.UMAContentCatalog;

namespace UMA.Editors.PackageSupport
{
    public static partial class UMAContentPackageInstaller
    {
        private const string MigrationRoot = "Library/UMA/ContentInstaller/Layout";
        private const string MigrationJournal = MigrationRoot + "/pending.json";

        private static IEnumerable<UMAContentKind> Family(UMAContentKind kind)
        {
            var parent = ParentPlugin(kind) ?? kind;
            yield return parent;
            foreach (var child in Companions(parent)) yield return child;
        }

        internal static bool CanManagePlugin(UMAContentKind kind, out string error)
        {
            error = string.Empty;
            if (!IsPlugin(kind)) return true;
            foreach (var member in Family(kind))
            foreach (var root in LegacyRoots(member).Append(Root(member)))
            {
                if (!IsWorkingTree(root)) continue;
                error = "Git manages " + root + ". Update or remove this checkout with Git before using the UMA installer.";
                return false;
            }
            return true;
        }

        internal static bool IsWorkingTree(string root) =>
            File.Exists(root + "/.git") || Directory.Exists(root + "/.git");

        // The previous parent shipped a mask, even in projects without Examples.
        internal static bool MaskWithoutExamples(UMAContentKind kind)
        {
            if (kind != UMAContentKind.OverlayPainterExamples || File.Exists(ManifestPath(kind))) return false;
            var root = Root(kind);
            return Directory.Exists(root) && (OldMask(root) || Directory.Exists(root + "/SlotMask")) &&
                !Directory.EnumerateFileSystemEntries(root).Select(Path.GetFileName)
                    .Any(name => name != "SlotMask" && name != "SlotMask.meta" &&
                        name != "SlotMaskExample.asset" && name != "SlotMaskExample.asset.meta" &&
                        name != "README.md" && name != "README.md.meta");
        }

        private static bool HasGuid(string path, string guid) =>
            File.Exists(path + ".meta") && File.ReadLines(path + ".meta").Any(line => line.Trim() == "guid: " + guid);

        private static bool OldMask(string root) =>
            !File.Exists(root + "/" + ManifestFileName) &&
            (HasGuid(root, "5a2d20da9100c7645ad030ecdf21fdae") ||
             HasGuid(root + "/SlotMaskExample.asset", "56de2b79077dee2448925764f9945981"));

        // A layout change is a transaction of its own. Once the import journal exists, its
        // backup is the migrated tree. Before that point cancellation restores the old layout.
        [Serializable]
        private sealed class LayoutMigration : IDisposable
        {
            public UMAContentKind kind;
            public string[] roots;
            public string backupId;
            private bool pending;
            private string Backup => MigrationRoot + "/" + backupId;
            private string Snapshot(int index) => Backup + "/original/" + index;

            public bool TryStart(UMAContentKind requested, bool interactive, bool approved, out string error)
            {
                kind = requested;
                error = "";
                if (!IsPlugin(kind)) return true;
                try
                {
                    if (!CanManagePlugin(kind, out error)) throw new IOException(error);
                    if (File.Exists(MigrationJournal)) throw new IOException("Resolve the pending layout migration in " + MigrationRoot);
                    var moves = new List<(UMAContentKind owner, string source)>();
                    bool mask = false;
                    foreach (var member in Family(kind))
                    {
                        var target = Root(member);
                        if (member == UMAContentKind.OverlayPainterExamples && OldMask(target))
                            mask = true;
                        foreach (string old in LegacyRoots(member).Where(Directory.Exists))
                        {
                            if (old.StartsWith("Assets/UMAProjectData/", StringComparison.Ordinal))
                            {
                                if (!File.Exists(old + "/" + ManifestFileName) && kind != member) continue;
                                CheckProjectData(member, old);
                            }
                            moves.Add((member, old));
                        }
                    }
                    if (!mask && moves.Count == 0) return true;
                    var paths = moves.SelectMany(m => new[] { m.source, Root(m.owner) }).ToList();
                    if (mask) paths.Add(Root(UMAContentKind.OverlayPainterExamples));
                    roots = paths.Distinct().Where(p => !paths.Any(other =>
                        p.StartsWith(other + "/", StringComparison.Ordinal))).ToArray();
                    string summary = string.Join("\n", moves.Select(m => m.source + " → " + Root(m.owner)));
                    if (mask) summary += "\nMove the old Overlay Painter mask into Samples/SlotMask.";
                    if (!approved) throw new IOException("Use BackupAndReplace to migrate the earlier location:\n" + summary);
                    if (interactive && !EditorUtility.DisplayDialog("Move installed UMA content?",
                        summary + "\nUMA will back up the current folders and preserve local edits.", "Move Content", "Cancel"))
                        return false;

                    // A previous backup can still have open file handles after recovery.
                    // Each transaction uses a fresh location. Only the journal is shared.
                    backupId = Guid.NewGuid().ToString("N");
                    CheckPaths();
                    Directory.CreateDirectory(Backup);
                    for (int i = 0; i < roots.Length; ++i)
                    {
                        if (Directory.Exists(roots[i])) CopyDirectory(roots[i], Snapshot(i));
                        if (File.Exists(roots[i] + ".meta"))
                        {
                            Directory.CreateDirectory(Backup + "/original");
                            File.Copy(roots[i] + ".meta", Snapshot(i) + ".meta");
                        }
                    }
                    File.WriteAllText(Backup + "/snapshot.json", JsonUtility.ToJson(this));
                    File.Copy(Backup + "/snapshot.json", Backup + "/pending.tmp");
                    File.Move(Backup + "/pending.tmp", MigrationJournal);
                    pending = true;
                    ChangeAssetFiles(() =>
                    {
                        if (mask) MoveFolder(Root(UMAContentKind.OverlayPainterExamples), Backup + "/mask");
                        foreach (var move in moves) Relocate(move.owner, move.source);
                        if (mask) MoveFolder(Backup + "/mask", Root(UMAContentKind.OverlayPainterExamples) + "/SlotMask");
                    });
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    try { Dispose(); }
                    catch (Exception rollback)
                    {
                        pending = false; // Keep the journal for recovery after the Editor restarts.
                        error += " Recovery needs the files in " + MigrationRoot + ". Restart Unity. " + rollback.Message;
                    }
                    if (interactive) EditorUtility.DisplayDialog("Cannot migrate UMA content", error, "OK");
                    return false;
                }
            }

            private static void CheckProjectData(UMAContentKind member, string source)
            {
                string path = source + "/" + ManifestFileName;
                string reason = "Cannot verify package ownership at " + source + ". Move personal files outside this folder and restore the original manifest before retrying.";
                if (!HasGuid(path, ManifestGuid(member))) throw new IOException(reason);
                var manifest = JsonUtility.FromJson<UMAContentManifest>(File.ReadAllText(path));
                if (manifest?.installRoot != source || manifest.contentId != Id(member)) throw new IOException(reason);
                var owned = new HashSet<string>(manifest.ownedPaths ?? Array.Empty<string>(), StringComparer.Ordinal);
                var guids = manifest.assets.ToDictionary(a => a.path, a => a.guid);
                if (!RebaseInstalled(member, manifest, source)) throw new IOException(reason);
                ThrowIfTreeContainsReparsePoint(source, "Legacy examples");
                foreach (var entry in Directory.EnumerateFileSystemEntries(source, "*", SearchOption.AllDirectories))
                {
                    var relative = entry.Replace('\\', '/');
                    if (relative.EndsWith(".meta", StringComparison.Ordinal)) relative = relative.Substring(0, relative.Length - 5);
                    if (!owned.Contains(relative) || (relative != path &&
                        (!guids.TryGetValue(relative, out var guid) || !HasGuid(relative, guid))))
                        throw new IOException(reason + " Unverified path: " + relative);
                }
            }

            private static bool RebaseInstalled(UMAContentKind owner, UMAContentManifest manifest, string source)
            {
                if (manifest == null || manifest.installRoot != source || manifest.contentId != Id(owner) ||
                    manifest.assets == null || manifest.ownedPaths == null || manifest.requiredPaths == null ||
                    manifest.assets.Any(a => a == null) ||
                    manifest.ownedPaths.Concat(manifest.requiredPaths).Concat(manifest.assets.Select(a => a.path))
                        .Any(p => p == null || !p.StartsWith(source + "/", StringComparison.Ordinal))) return false;
                string Map(string path) => RelocatedPath(owner, source, path);
                manifest.installRoot = Root(owner);
                manifest.ownedPaths = manifest.ownedPaths.Select(Map).ToArray();
                manifest.requiredPaths = manifest.requiredPaths.Select(Map).ToArray();
                foreach (var asset in manifest.assets) asset.path = Map(asset.path);
                return UMAContentPackageArchiveValidator.TryValidateManifestStructure(manifest, owner, out _);
            }

            private void Relocate(UMAContentKind owner, string source)
            {
                string target = Root(owner);
                if (owner == UMAContentKind.OverlayPainterExamples && Directory.Exists(source + "/Samples"))
                    MoveFolder(source + "/Samples", source + "/Documents");
                string file = source + "/" + ManifestFileName;
                if (File.Exists(file))
                {
                    UMAContentManifest installed = null;
                    try { installed = JsonUtility.FromJson<UMAContentManifest>(File.ReadAllText(file)); }
                    catch (ArgumentException) { /* Stale manifests stay unmanaged for comparison. */ }
                    if (RebaseInstalled(owner, installed, source))
                        File.WriteAllText(file, JsonUtility.ToJson(installed, true));
                }
                if (Directory.Exists(target))
                {
                    if (!Identical(owner, source, target))
                        throw new IOException("Both " + source + " and " + target +
                            " exist with different contents or GUIDs. Back up and reconcile both folders before retrying.");
                    // Preserve the redundant copy outside Assets. Never import competing GUIDs.
                    MoveFolder(source, Backup + "/duplicate-" + Guid.NewGuid().ToString("N"));
                    return;
                }
                MoveFolder(source, target);
            }

            private static bool Identical(UMAContentKind owner, string source, string target)
            {
                string[] Entries(string root) => Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories)
                    .Select(path => path.Substring(root.Length)).OrderBy(p => p, StringComparer.Ordinal).ToArray();
                var entries = Entries(source);
                if (!entries.SequenceEqual(Entries(target))) return false;
                foreach (string suffix in entries.Append(".meta"))
                {
                    if (Directory.Exists(source + suffix) && Directory.Exists(target + suffix)) continue;
                    if (!File.Exists(source + suffix) || !File.Exists(target + suffix)) return false;
                    if (ComputeFileHash(source + suffix) == ComputeFileHash(target + suffix)) continue;
                    // The same managed baseline may be formatted by different JSON writers.
                    if (suffix.Replace('\\', '/') != "/" + ManifestFileName) return false;
                    var left = JsonUtility.FromJson<UMAContentManifest>(File.ReadAllText(source + suffix));
                    var right = JsonUtility.FromJson<UMAContentManifest>(File.ReadAllText(target + suffix));
                    if (!UMAContentPackageArchiveValidator.TryValidateManifestStructure(left, owner, out _) ||
                        !UMAContentPackageArchiveValidator.TryValidateManifestStructure(right, owner, out _) ||
                        JsonUtility.ToJson(left) != JsonUtility.ToJson(right)) return false;
                }
                return true;
            }

            private static void MoveFolder(string source, string target)
            {
                if (File.Exists(target + ".meta") || Directory.Exists(target) || File.Exists(target))
                    throw new IOException("Cannot move " + source + " over " + target + ". Resolve the conflicting paths and retry.");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                try { Directory.Move(source, target); }
                catch (IOException) when (Directory.Exists(source) && !Directory.Exists(target))
                {
                    // Windows can deny a directory rename when a descendant is open in
                    // Unity. With auto-refresh suspended, copy first and keep the original
                    // snapshot until every child and the root metadata have transferred.
                    CopyDirectory(source, target);
                    Directory.Delete(source, true);
                }
                if (File.Exists(source + ".meta")) File.Move(source + ".meta", target + ".meta");
            }

            private void CheckPaths()
            {
                if (!Guid.TryParseExact(backupId, "N", out _) || !IsPlugin(kind) || roots == null || roots.Length == 0 || roots.Distinct().Count() != roots.Length)
                    throw new InvalidDataException("Invalid layout migration record.");
                if (!CanManagePlugin(kind, out var error)) throw new IOException(error);
                var allowed = new HashSet<string>(Family(kind).SelectMany(member => LegacyRoots(member).Append(Root(member))));
                foreach (string path in roots)
                {
                    if (!allowed.Contains(path)) throw new InvalidDataException("Unexpected migration path: " + path);
                    for (string dir = path; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                        ThrowIfReparsePoint(dir, "Plugin location");
                    ThrowIfTreeContainsReparsePoint(path, "Plugin location");
                    ThrowIfReparsePoint(path + ".meta", "Plugin metadata");
                }
                ThrowIfReparsePoint(MigrationRoot, "Migration journal");
                ThrowIfTreeContainsReparsePoint(Backup, "Migration backup");
            }

            public void Commit()
            {
                if (!pending) return;
                File.Delete(MigrationJournal);
                pending = false;
            }

            public void Dispose()
            {
                if (!pending) return;
                CheckPaths();
                if (File.ReadAllText(Backup + "/snapshot.json") != JsonUtility.ToJson(this))
                    throw new InvalidDataException("Layout backup does not match the saved locations.");
                string saved = Backup + "/interrupted-" + Guid.NewGuid().ToString("N");
                Directory.CreateDirectory(saved);
                ChangeAssetFiles(() =>
                {
                    for (int i = 0; i < roots.Length; ++i)
                    {
                        string root = roots[i];
                        // Retain changes made after interruption, but do not rename a
                        // locked source folder again during rollback.
                        if (Directory.Exists(root)) CopyDirectory(root, saved + "/" + i);
                        if (File.Exists(root + ".meta")) File.Copy(root + ".meta", saved + "/" + i + ".meta");
                        if (Directory.Exists(Snapshot(i))) RestoreDirectorySnapshot(Snapshot(i), root);
                        else if (Directory.Exists(root)) Directory.Delete(root, true);
                        if (File.Exists(Snapshot(i) + ".meta")) CopyFileIfChanged(Snapshot(i) + ".meta", root + ".meta");
                        else if (File.Exists(root + ".meta")) File.Delete(root + ".meta");
                    }
                });
                Commit();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            public static void Recover()
            {
                var migration = JsonUtility.FromJson<LayoutMigration>(File.ReadAllText(MigrationJournal));
                migration.pending = true;
                if (File.Exists(PendingPath)) migration.Commit();
                else migration.Dispose();
            }
        }

        private static void RecoverLayoutMigration()
        {
            if (!File.Exists(MigrationJournal)) return;
            try { LayoutMigration.Recover(); }
            catch (Exception ex) { Debug.LogError("UMA layout recovery failed. Preserve " + MigrationRoot + ". " + ex.Message); }
        }
    }
}
