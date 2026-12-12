using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using PackageManagerInfo = UnityEditor.PackageManager.PackageInfo;

namespace UMA.Editors.PackageSupport
{
    public enum UMAContentInstallationState
    {
        Missing,
        Unmanaged,
        Installed,
        Installing
    }

    public enum UMAContentConflictPolicy
    {
        Abort,
        AdoptIfUnmanaged,
        BackupAndReplace
    }

    [InitializeOnLoad]
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMAContentPackageInstaller
    {
        private const string PendingFileName = "pending.json";
        private const string InstalledFileName = "installed.json";
        private const string InstallAllSessionKey = "UMA.ContentInstaller.InstallAllPlugins";
        private const string InstallAllReportKey = "UMA.ContentInstaller.InstallAllPluginsReport";
        private static bool startingBatchPackage;

        [Serializable]
        private sealed class PluginInstallBatch
        {
            public UMAContentKind[] kinds;
            public int nextIndex;
            public bool awaitingInstallation;
            public bool confirmed;
            public bool reinstall;
            public string[] statuses;
            public string failure;
        }

        private enum PluginInstallBatchStep { Wait, Install, Complete, Failed }

        [Serializable]
        private sealed class PendingImport
        {
            public string contentId;
            public string archivePath;
            public string expectedPackageName;
            public string destinationRoot;
            public string backupRoot;
            public string archiveSha256;
            public string expectedContentVersion;
            public string expectedManifestSha256;
            public string startedUtc;
            public bool hadPreviousContent;
        }

        [Serializable]
        private sealed class InstalledRecord
        {
            public string contentId;
            public string contentVersion;
            public string archiveSha256;
            public string installedUtc;
        }

        private sealed class ChangeAnalysis
        {
            public readonly List<string> conflicts = new List<string>();
            public readonly List<string> reportLines = new List<string>();
            public bool canAdopt;
            public bool hasManagedConflicts;
        }

        // Native progress paints during synchronous disk work. Throttle updates so
        // checking thousands of files does not spend most of its time drawing UI.
        private sealed class InstallationProgress : IDisposable
        {
            private readonly string title;
            private double nextUpdate;
            public InstallationProgress(UMAContentKind kind)
            {
                title = "UMA — " + UMAContentCatalog.DisplayName(kind);
                Show("Preparing installation; checking local package files…");
            }
            public void Show(string message)
            {
                nextUpdate = 0;
                Report(message, 0f);
            }
            public void Report(string message, float fraction)
            {
                if (Application.isBatchMode || EditorApplication.timeSinceStartup < nextUpdate) return;
                nextUpdate = EditorApplication.timeSinceStartup + 0.1;
                EditorUtility.DisplayProgressBar(title, message, Mathf.Clamp01(fraction));
            }
            public void Clear()
            {
                if (!Application.isBatchMode) EditorUtility.ClearProgressBar();
                nextUpdate = 0;
            }
            public void Dispose() => Clear();
        }

        static UMAContentPackageInstaller()
        {
            AssetDatabase.importPackageCompleted += OnImportCompleted;
            AssetDatabase.importPackageCancelled += OnImportCancelled;
            AssetDatabase.importPackageFailed += OnImportFailed;
            // Not delayCall: Unity does not run it while the Editor is in the background, which
            // stalled Reinstall All after every domain reload until Unity was focused again.
            UMAEditorKeepTicking.RunWhenEditorReady(ResumePendingImport);
            if (IsInstallingAllPlugins)
                EditorApplication.update += UpdateAllPluginInstallation;
            if (!string.IsNullOrEmpty(SessionState.GetString(InstallAllReportKey, string.Empty)))
                EditorApplication.update += ShowInstallBatchReport;
        }

        [MenuItem("UMA/Content/Install UMA 3 Content...")]
        public static void InstallUma3FromFile() =>
            InstallFromFile(UMAContentKind.Uma3);

        public static void InstallUma2FromFile() =>
            InstallFromFile(UMAContentKind.Uma2);

        public static void InstallOverlayPainterFromFile() => InstallFromFile(UMAContentKind.OverlayPainter);

        public static void InstallOverlayPainterExamplesFromFile() => InstallFromFile(UMAContentKind.OverlayPainterExamples);

        public static void InstallOverlayPainterTestsFromFile() => InstallFromFile(UMAContentKind.OverlayPainterTests);

        public static void InstallHairCardsFromFile() => InstallFromFile(UMAContentKind.HairCards);

        public static void InstallHairCardExamplesFromFile() => InstallFromFile(UMAContentKind.HairCardsExamples);
        public static void InstallHairCardTestsFromFile() => InstallFromFile(UMAContentKind.HairCardsTests);
        public static void InstallDismembermentFromFile() => InstallFromFile(UMAContentKind.Dismemberment);
        public static void InstallDismembermentExamplesFromFile() => InstallFromFile(UMAContentKind.DismembermentExamples);
        public static void InstallDismembermentTestsFromFile() => InstallFromFile(UMAContentKind.DismembermentTests);
        public static void InstallClothesDesignerFromFile() => InstallFromFile(UMAContentKind.ClothesDesigner);
        public static void InstallClothesDesignerExamplesFromFile() => InstallFromFile(UMAContentKind.ClothesDesignerExamples);
        public static void InstallClothesDesignerTestsFromFile() => InstallFromFile(UMAContentKind.ClothesDesignerTests);

        public static bool IsInstallingAllPlugins =>
            !string.IsNullOrEmpty(SessionState.GetString(InstallAllSessionKey, string.Empty));

        /// <summary>True while an imported package is waiting to be verified, completed or rolled back.</summary>
        internal static bool HasPendingImport => File.Exists(PendingPath);

        public static void InstallAllPlugins() => StartPluginInstallBatch(false);

        public static void ReinstallAllPlugins() => StartPluginInstallBatch(true);

        private static void StartPluginInstallBatch(bool reinstall)
        {
            if (IsInstallingAllPlugins || UMAPluginPackageDownload.IsActive ||
                File.Exists(PendingPath) || File.Exists("Library/UMA/PluginRemoval/pending.json")) return;
            var batch = new PluginInstallBatch { kinds = UMAContentCatalog.PluginDisplayOrder.ToArray(), reinstall = reinstall };
            if (!EditorUtility.DisplayDialog(reinstall ? "Reinstall All Plugins?" : "Install All Plugins?",
                    (reinstall ? "Reinstall all plugins and their Examples and Tests packages?\n\n"
                        : "Install all missing or unverified plugins and their Examples and Tests packages?\n\n") +
                    string.Join("\n", batch.kinds.Select(UMAContentCatalog.DisplayName)) +
                    (reinstall ? "\n\nAlready installed packages will be processed again; missing packages will also be installed."
                        : "\n\nAlready installed packages will be skipped.") +
                    " Local packages are preferred; missing packages will be downloaded." +
                    "\nExisting matching content will be registered automatically. Content requiring replacement will be backed up " +
                    "under Library/UMA/ContentInstaller before importing. Extra files and separately installed companions are preserved." +
                    "\nPlugins installed at an earlier location (such as Assets/UMA2) will move under Assets/UMA with their GUIDs and edits preserved." +
                    "\n\nThis approval applies to the whole batch. A results dialog will list every package when it finishes or stops.",
                    reinstall ? "Reinstall All" : "Install All", "Cancel")) return;
            batch.confirmed = true;
            UMAPluginPackageDownload.DismissFailure();
            SaveInstallBatch(batch);
            EditorApplication.update -= UpdateAllPluginInstallation;
            EditorApplication.update += UpdateAllPluginInstallation;
        }

        private static void SaveInstallBatch(PluginInstallBatch batch)
        {
            EnsureInstallBatchStatuses(batch);
            SessionState.SetString(InstallAllSessionKey, JsonUtility.ToJson(batch));
        }

        private static void EnsureInstallBatchStatuses(PluginInstallBatch batch)
        {
            if (batch?.kinds == null) return;
            // JsonUtility restores a null array as an empty array. Statuses are derived
            // reporting data: repair their size without changing the installation queue.
            if (batch.statuses == null || batch.statuses.Length != batch.kinds.Length)
                Array.Resize(ref batch.statuses, batch.kinds.Length);
        }

        private static void StopInstallingAllPlugins()
        {
            SessionState.EraseString(InstallAllSessionKey);
            EditorApplication.update -= UpdateAllPluginInstallation;
        }

        private static PluginInstallBatch LoadInstallBatch()
        {
            string json = SessionState.GetString(InstallAllSessionKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonUtility.FromJson<PluginInstallBatch>(json); }
            catch { return null; }
        }

        private static bool HasBatchApproval(UMAContentKind kind)
            => IsApprovedBatchPackage(LoadInstallBatch(), kind);

        private static bool IsApprovedBatchPackage(PluginInstallBatch batch, UMAContentKind kind)
        {
            return batch?.kinds != null && batch.confirmed && batch.awaitingInstallation &&
                batch.nextIndex >= 0 && batch.nextIndex < batch.kinds.Length && batch.kinds[batch.nextIndex] == kind;
        }

        private static void InstallationError(UMAContentKind kind, string title, string error)
        {
            var batch = LoadInstallBatch();
            if (batch?.kinds != null && batch.awaitingInstallation && batch.nextIndex >= 0 && batch.nextIndex < batch.kinds.Length &&
                batch.kinds[batch.nextIndex] == kind)
            {
                batch.failure = error;
                SaveInstallBatch(batch);
            }
            else EditorUtility.DisplayDialog(title, error, "OK");
        }

        private static string FormatInstallBatchReport(PluginInstallBatch batch)
        {
            var report = new StringBuilder();
            report.AppendLine(batch.reinstall ? "Reinstall all plugins" : "Install all plugins").AppendLine();
            for (int i = 0; i < batch.kinds.Length; i++)
            {
                string status = batch.statuses != null && i < batch.statuses.Length ? batch.statuses[i] : null;
                if (string.IsNullOrEmpty(status)) status = "Not attempted";
                string name = UMAContentCatalog.Plugins.Contains(batch.kinds[i])
                    ? UMAContentCatalog.DisplayName(batch.kinds[i]) : "Unknown package (" + (int)batch.kinds[i] + ")";
                report.AppendLine(status + " — " + name);
            }
            if (!string.IsNullOrEmpty(batch.failure)) report.AppendLine().AppendLine(batch.failure);
            report.AppendLine().Append("Successfully installed packages have been kept.");
            return report.ToString();
        }

        private static void FinishInstallBatch(PluginInstallBatch batch, string error = null)
        {
            // Detach first: even a malformed queue or a reporting failure must not
            // throw repeatedly on every Editor update.
            StopInstallingAllPlugins();
            if (batch?.kinds == null)
            {
                if (!string.IsNullOrEmpty(error)) QueueInstallBatchReport(error);
                return;
            }
            if (!string.IsNullOrEmpty(error)) batch.failure = error;
            EnsureInstallBatchStatuses(batch);
            if (!string.IsNullOrEmpty(batch.failure) && batch.nextIndex >= 0 && batch.nextIndex < batch.kinds.Length)
                batch.statuses[batch.nextIndex] = "Failed / cancelled";
            string report = FormatInstallBatchReport(batch);
            try
            {
                string path = Path.GetFullPath("Library/UMA/ContentInstaller/LastPluginInstallReport.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, report);
            }
            catch (Exception exception) { Debug.LogWarning("[UMA] Could not save plugin installation report: " + exception.Message); }
            Debug.Log("[UMA] Plugin installation:\n" + report);
            QueueInstallBatchReport(report);
        }

        private static void QueueInstallBatchReport(string report)
        {
            // Script imports may reload the editor before the results dialog can be shown.
            SessionState.SetString(InstallAllReportKey, report);
            EditorApplication.update -= ShowInstallBatchReport;
            EditorApplication.update += ShowInstallBatchReport;
        }

        private static void ShowInstallBatchReport()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= ShowInstallBatchReport;
            string report = SessionState.GetString(InstallAllReportKey, string.Empty);
            SessionState.EraseString(InstallAllReportKey);
            if (!string.IsNullOrEmpty(report))
                EditorUtility.DisplayDialog("Plugin Installation — Results", report, "OK");
        }

        // Persist the awaiting flag before starting an import: importing scripts may reload this class.
        private static PluginInstallBatchStep AdvanceInstallBatch(PluginInstallBatch batch, bool busy,
            Func<UMAContentKind, UMAContentInstallationState> getState)
        {
            if (busy) return PluginInstallBatchStep.Wait;
            EnsureInstallBatchStatuses(batch);
            if (batch.awaitingInstallation)
            {
                if (!string.IsNullOrEmpty(batch.failure) || getState(batch.kinds[batch.nextIndex]) != UMAContentInstallationState.Installed)
                {
                    batch.statuses[batch.nextIndex] = "Failed / cancelled";
                    return PluginInstallBatchStep.Failed;
                }
                batch.statuses[batch.nextIndex] = "Installed";
                batch.awaitingInstallation = false;
                batch.nextIndex++;
            }
            while (!batch.reinstall && batch.nextIndex < batch.kinds.Length &&
                   getState(batch.kinds[batch.nextIndex]) == UMAContentInstallationState.Installed)
            {
                batch.statuses[batch.nextIndex] = "Already installed";
                batch.nextIndex++;
            }
            if (batch.nextIndex == batch.kinds.Length) return PluginInstallBatchStep.Complete;
            batch.awaitingInstallation = true;
            return PluginInstallBatchStep.Install;
        }

        private static void UpdateAllPluginInstallation()
        {
            try
            {
                string json = SessionState.GetString(InstallAllSessionKey, string.Empty);
                if (string.IsNullOrEmpty(json)) { StopInstallingAllPlugins(); return; }
                var batch = JsonUtility.FromJson<PluginInstallBatch>(json);
                if (batch?.kinds == null || batch.nextIndex < 0 || batch.nextIndex > batch.kinds.Length ||
                    (batch.awaitingInstallation && batch.nextIndex == batch.kinds.Length) ||
                    batch.kinds.Any(kind => !UMAContentCatalog.Plugins.Contains(kind)))
                    throw new InvalidDataException("The saved plugin installation queue is invalid.");
                if (batch.awaitingInstallation && UMAPluginPackageDownload.LastFailure?.Kind == batch.kinds[batch.nextIndex])
                { FinishInstallBatch(batch, UMAPluginPackageDownload.LastFailure.Message + "\n" + UMAPluginPackageDownload.LastFailure.DownloadPage); return; }
                bool busy = EditorApplication.isCompiling || EditorApplication.isUpdating ||
                            UMAPluginPackageDownload.IsActive || File.Exists(PendingPath) ||
                            File.Exists("Library/UMA/PluginRemoval/pending.json");
                PluginInstallBatchStep step = AdvanceInstallBatch(batch, busy, GetState);
                if (step == PluginInstallBatchStep.Wait) return;
                if (step == PluginInstallBatchStep.Complete || step == PluginInstallBatchStep.Failed)
                {
                    if (step == PluginInstallBatchStep.Failed)
                    {
                        string error = batch.failure;
                        FinishInstallBatch(batch, string.IsNullOrEmpty(error)
                            ? "The package was cancelled or could not be installed. Remaining packages were not attempted." : error);
                    }
                    else FinishInstallBatch(batch);
                    return;
                }
                SaveInstallBatch(batch);
                startingBatchPackage = true;
                try { InstallFromFile(batch.kinds[batch.nextIndex]); }
                finally { startingBatchPackage = false; }
            }
            catch (Exception exception)
            {
                FinishInstallBatch(LoadInstallBatch(), exception.Message);
                Debug.LogError("[UMA] Install all plugins stopped: " + exception.Message);
            }
        }

        public static UMAContentInstallationState GetState(UMAContentKind kind)
        {
            if (UMAPluginPackageDownload.ActiveKind == kind) return UMAContentInstallationState.Installing;
            PendingImport pending = LoadPending();
            if (pending != null && string.Equals(pending.contentId,
                    UMAContentCatalog.Id(kind), StringComparison.OrdinalIgnoreCase))
                return UMAContentInstallationState.Installing;
            if (File.Exists(PendingPath))
                return UMAContentInstallationState.Installing;
            if (!AssetDatabase.IsValidFolder(UMAContentCatalog.Root(kind)))
                return UMAContentInstallationState.Missing;
            if (UMAContentCatalog.IsPlugin(kind) && !File.Exists(UMAContentCatalog.ManifestPath(kind)) &&
                !Directory.EnumerateFiles(UMAContentCatalog.Root(kind), "*", SearchOption.AllDirectories)
                    .Select(p => p.Replace('\\', '/')).Any(p => UMAContentCatalog.OwnsPluginPath(kind, p) &&
                        !p.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) && !p.Split('/').Any(part => part.EndsWith("~", StringComparison.Ordinal))))
                return UMAContentInstallationState.Missing;
            if (!TryValidateInstalledRequiredPaths(kind,
                    out UMAContentManifest manifest, out _) ||
                !IsCoreVersionCompatible(manifest, out _) ||
                !AreContentDependenciesSatisfied(kind, manifest, out _))
                return UMAContentInstallationState.Unmanaged;
            return UMAContentInstallationState.Installed;
        }

        public static string GetInstalledVersion(UMAContentKind kind)
        {
            return UMAContentPackageArchiveValidator.TryReadInstalledManifest(
                kind, out UMAContentManifest manifest, out _)
                ? (string.IsNullOrEmpty(manifest.umaVersion) ? manifest.contentVersion : manifest.umaVersion)
                : string.Empty;
        }

        public static void InstallFromFile(UMAContentKind kind)
        {
            if (UMAPluginPackageDownload.IsActive || (IsInstallingAllPlugins && !startingBatchPackage)) return;
            UMAPluginPackageDownload.DismissFailure();
            InstallInteractive(kind, null, true);
        }

        public static void LocatePackage(UMAContentKind kind)
        {
            if (UMAPluginPackageDownload.IsActive || IsInstallingAllPlugins) return;
            UMAPluginPackageDownload.DismissFailure();
            string path = EditorUtility.OpenFilePanel("Locate " + UMAContentCatalog.DisplayName(kind) + " Package",
                UMAPluginPackageFiles.DefaultDirectory, "unitypackage");
            if (!string.IsNullOrEmpty(path)) InstallInteractive(kind, path, false);
        }

        private static void InstallInteractive(UMAContentKind kind, string archivePath, bool discover)
        {
            using var progress = new InstallationProgress(kind);
            try { InstallInteractive(kind, archivePath, discover, progress); }
            catch (Exception exception)
            {
                if (!IsInstallingAllPlugins) throw;
                InstallationError(kind, "Plugin installation failed", exception.Message);
            }
        }

        private static void InstallInteractive(UMAContentKind kind, string archivePath, bool discover,
            InstallationProgress progress)
        {
            if (UMAPluginPackageDownload.IsActive || LoadPending() != null || File.Exists(PendingPath) || File.Exists("Library/UMA/PluginRemoval/pending.json"))
            {
                progress.Clear();
                InstallationError(kind, "UMA Content Installation",
                    "Another UMA content installation is still in progress, or its " +
                    "transaction record is unreadable. The saved transaction under " +
                    "Library/UMA/ContentInstaller was left untouched for recovery.");
                return;
            }
            UMAContentPackageArchiveInfo archive = null;
            if (discover && UMAContentCatalog.IsPlugin(kind))
            {
                archivePath = UMAPluginPackageFiles.FindPackage(kind, out archive, progress.Report);
                if (string.IsNullOrEmpty(archivePath))
                {
                    progress.Clear();
                    UMAPluginPackageDownload.Start(kind, (downloadedKind, path) => InstallInteractive(downloadedKind, path, false));
                    return;
                }
            }
            if (string.IsNullOrEmpty(archivePath))
            {
                progress.Clear();
                archivePath = EditorUtility.OpenFilePanel(
                    "Locate " + UMAContentCatalog.DisplayName(kind) + " Package",
                    UMAPluginPackageFiles.DefaultDirectory, "unitypackage");
            }
            if (string.IsNullOrEmpty(archivePath))
                return;

            progress.Show("Validating " + Path.GetFileName(archivePath));
            string error;
            // Discovery already validated the selected archive in this same call.
            if (archive == null && !UMAContentPackageArchiveValidator.TryValidate(archivePath, kind,
                    out archive, out error, progress.Report))
            {
                progress.Clear();
                InstallationError(kind, "Invalid UMA Content Package", archivePath + "\n" + error);
                return;
            }
            if (!IsCoreVersionCompatible(archive.Manifest, out error))
            {
                progress.Clear();
                InstallationError(kind, "Incompatible UMA Content Package", archivePath + "\n" + error);
                return;
            }
            progress.Show("Checking installed dependencies");
            if (!AreContentDependenciesSatisfied(kind, archive.Manifest, out error))
            {
                progress.Clear();
                InstallationError(kind, "UMA Content Dependency Required", archivePath + "\n" + error);
                return;
            }
            if (UMAContentCatalog.IsPlugin(kind)) UMAPluginPackageFiles.Remember(kind, archivePath);
            progress.Clear();
            bool batchApproved = HasBatchApproval(kind);
            if (!MoveLegacyTreeIfNeeded(kind, !batchApproved, out var moveError))
            {
                if (batchApproved) InstallationError(kind, UMAContentCatalog.DisplayName(kind) + " Move Failed", moveError);
                return;
            }

            progress.Show("Comparing installed files; checking for local changes");
            ChangeAnalysis analysis = AnalyzeLocalChanges(kind, archive.Manifest,
                archive.Archive, progress.Report);
            progress.Clear();
            if (analysis.canAdopt)
            {
                if (!batchApproved && !EditorUtility.DisplayDialog("Adopt Existing UMA Content?",
                        "Every archive-owned path in the existing " +
                        UMAContentCatalog.DisplayName(kind) +
                        " tree has the expected GUID and file hash. UMA can adopt it " +
                        "without replacing content. Any additional project files remain " +
                        "untouched and will be reported on future updates.",
                        "Adopt", "Cancel"))
                    return;
                if (analysis.conflicts.Count > 0)
                    WriteChangeReport(kind, archive.Manifest, analysis);
                progress.Show("Registering existing content and rebuilding the UMA asset library");
                AdoptExisting(kind, archive);
                return;
            }

            string action = AssetDatabase.IsValidFolder(UMAContentCatalog.Root(kind))
                ? "replace the existing content"
                : "install project-owned content";
            bool removeExtraFiles = false;
            bool replacementConfirmed = batchApproved;
            if (analysis.conflicts.Count > 0)
            {
                string reportPath = WriteChangeReport(kind, archive.Manifest, analysis);
                if (!batchApproved)
                {
                    var choice = UMAContentConflictDialog.Show(
                        analysis.conflicts.Count +
                        " locally changed, added, or deleted path(s) were found. " +
                        "The default is to cancel and leave the project unchanged. " +
                        "Every affected path is listed in the report below.\n\n" +
                        "Target folder: " + UMAContentCatalog.Root(kind) +
                        "\n\nReplacement retains the current tree under " +
                        "Library/UMA/ContentInstaller before importing.",
                        reportPath);
                    if (choice == UMAContentConflictDialog.Choice.Cancel)
                        return;
                    removeExtraFiles = choice == UMAContentConflictDialog.Choice.ReplaceEverything;
                    replacementConfirmed = true;
                }
            }
            if (!replacementConfirmed && !EditorUtility.DisplayDialog(
                    "Install " + UMAContentCatalog.DisplayName(kind) + "?",
                    "This will " + action + " at " +
                    UMAContentCatalog.Root(kind) + ".",
                    analysis.conflicts.Count == 0 ? "Install" : "Continue",
                    "Cancel"))
                return;

            progress.Show("Preparing backup before importing the package");
            if (!BeginImport(kind, archivePath, archive, out error, progress.Report, removeExtraFiles) && IsInstallingAllPlugins)
                InstallationError(kind, "Plugin installation failed", archivePath + "\n" + error);
        }

        public static bool InstallFromFileForAutomation(UMAContentKind kind,
            string archivePath, UMAContentConflictPolicy conflictPolicy,
            out string error)
        {
            error = string.Empty;
            if (IsInstallingAllPlugins || UMAPluginPackageDownload.IsActive || LoadPending() != null || File.Exists(PendingPath) || File.Exists("Library/UMA/PluginRemoval/pending.json"))
            {
                error = "Another UMA content installation is still in progress, or " +
                        "its saved transaction record is unreadable. No files were changed.";
                return false;
            }
            if (!UMAContentPackageArchiveValidator.TryValidate(archivePath, kind,
                    out UMAContentPackageArchiveInfo archive, out error) ||
                !IsCoreVersionCompatible(archive.Manifest, out error) ||
                !AreContentDependenciesSatisfied(kind, archive.Manifest, out error))
                return false;
            string legacyRoot = UMAContentCatalog.LegacyRoot(kind);
            if (legacyRoot != null && AssetDatabase.IsValidFolder(legacyRoot) &&
                !AssetDatabase.IsValidFolder(UMAContentCatalog.Root(kind)) &&
                conflictPolicy != UMAContentConflictPolicy.BackupAndReplace)
            {
                error = "Content at the earlier location " + legacyRoot + " requires an explicit " +
                        "BackupAndReplace migration policy. No files were changed.";
                return false;
            }
            if (!MoveLegacyTreeIfNeeded(kind, false, out error))
                return false;

            ChangeAnalysis analysis = AnalyzeLocalChanges(kind, archive.Manifest,
                archive.Archive);
            if (analysis.canAdopt &&
                conflictPolicy == UMAContentConflictPolicy.AdoptIfUnmanaged)
            {
                if (analysis.conflicts.Count > 0)
                    WriteChangeReport(kind, archive.Manifest, analysis);
                AdoptExisting(kind, archive);
                return true;
            }
            if (analysis.canAdopt &&
                conflictPolicy == UMAContentConflictPolicy.Abort)
            {
                string reportPath = WriteChangeReport(kind, archive.Manifest, analysis);
                error = "Matching unmanaged content was found. No files were changed. " +
                        "Use AdoptIfUnmanaged to record archive ownership. Report: " +
                        reportPath;
                return false;
            }
            if (analysis.conflicts.Count > 0 &&
                conflictPolicy != UMAContentConflictPolicy.BackupAndReplace)
            {
                string reportPath = WriteChangeReport(kind, archive.Manifest, analysis);
                error = analysis.conflicts.Count +
                        " local content conflict(s) were detected. No files were changed. " +
                        "Report: " + reportPath;
                return false;
            }
            return BeginImport(kind, archivePath, archive, out error);
        }

        /// <summary>
        /// Moves a copy installed at the package's earlier location (<see cref="UMAContentCatalog.LegacyRoot"/>, for
        /// example Assets/UMA2) to its current root before the installed files are compared, so the existing tree can
        /// be adopted or updated in place. GUIDs and local edits move with it.
        /// </summary>
        private static bool MoveLegacyTreeIfNeeded(UMAContentKind kind, bool interactive,
            out string error)
        {
            error = string.Empty;
            string legacyRoot = UMAContentCatalog.LegacyRoot(kind);
            string targetRoot = UMAContentCatalog.Root(kind);
            string name = UMAContentCatalog.DisplayName(kind);
            if (string.IsNullOrEmpty(legacyRoot) || !AssetDatabase.IsValidFolder(legacyRoot))
                return true;
            if (AssetDatabase.IsValidFolder(targetRoot))
            {
                error = "Both " + legacyRoot + " and " + targetRoot +
                        " exist. Consolidate them before installing " + name + "; " +
                        "UMA will not guess which tree owns your edits.";
                if (interactive)
                    EditorUtility.DisplayDialog("Two " + name + " Trees Found", error, "OK");
                return false;
            }
            if (interactive && !EditorUtility.DisplayDialog("Move " + name + "?",
                    "UMA found " + name + " at its earlier location " + legacyRoot +
                    ". It must move to " + targetRoot +
                    " before it can be adopted or updated. All assets and .meta " +
                    "files will move together, preserving GUIDs and local edits.",
                    "Move Content", "Cancel"))
                return false;

            string moveError = AssetDatabase.MoveAsset(legacyRoot, targetRoot);
            if (!string.IsNullOrEmpty(moveError))
            {
                error = moveError;
                if (interactive)
                    EditorUtility.DisplayDialog(name + " Move Failed", error, "OK");
                return false;
            }
            Debug.Log("[UMA] Moved " + name + " from " + legacyRoot + " to " + targetRoot + " before installing.");
            AssetDatabase.Refresh();
            return true;
        }

        internal static bool IsCoreVersionCompatible(UMAContentManifest manifest,
            out string error)
        {
            error = string.Empty;
            if (manifest.requiredPluginApiVersion < 0 || manifest.requiredPluginApiVersion > UMAPluginApi.Version)
            {
                error = "This package requires UMA plugin API " + manifest.requiredPluginApiVersion +
                    "; the installed API is " + UMAPluginApi.Version + ".";
                return false;
            }
            string installedVersion = GetInstalledCoreVersion();
            if (string.IsNullOrEmpty(installedVersion))
            {
                error = "This archive requires a known UMA Core version, but the " +
                        "installed version could not be read.";
                return false;
            }

            if (manifest.formatVersion == 1)
            {
                if (string.Equals(installedVersion, manifest.requiredCoreVersion,
                        StringComparison.OrdinalIgnoreCase))
                    return true;
                error = "This legacy archive requires UMA Core " +
                        manifest.requiredCoreVersion + ", but the project has " +
                        installedVersion + ".";
                return false;
            }

            if (!TryParseSemanticVersion(installedVersion, out Version installed) ||
                !TryParseSemanticVersion(manifest.minimumCoreVersion, out Version minimum) ||
                !TryParseSemanticVersion(manifest.maximumCoreVersionExclusive,
                    out Version maximum))
            {
                error = "The installed Core version or archive compatibility range is invalid.";
                return false;
            }
            if (installed.CompareTo(minimum) >= 0 && installed.CompareTo(maximum) < 0)
                return true;
            error = "This archive supports UMA Core " + manifest.minimumCoreVersion +
                    " up to (but not including) " +
                    manifest.maximumCoreVersionExclusive + ", but the project has " +
                    installedVersion + ".";
            return false;
        }

        private static string GetInstalledCoreVersion()
        {
            string installedVersion = string.Empty;
            PackageManagerInfo package = PackageManagerInfo.FindForAssembly(
                typeof(UMAPathUtility).Assembly);
            if (package != null)
                installedVersion = package.version;
            if (string.IsNullOrEmpty(installedVersion))
            {
                string manifestPath = UMAPathUtility.ResolveAbsolutePath(
                    UMAPathUtility.ResolveInstallAssetPath("package.json"));
                if (File.Exists(manifestPath))
                {
                    string json = File.ReadAllText(manifestPath);
                    var match = System.Text.RegularExpressions.Regex.Match(json,
                        "\\\"version\\\"\\s*:\\s*\\\"(?<value>[^\\\"]+)\\\"");
                    if (match.Success)
                        installedVersion = match.Groups["value"].Value;
                }
            }
            return installedVersion;
        }

        private static bool TryParseSemanticVersion(string value, out Version version)
        {
            version = null;
            var match = System.Text.RegularExpressions.Regex.Match(value ?? string.Empty,
                @"^(?<major>\d+)\.(?<minor>\d+)\.(?<patch>\d+)(?:[-+].*)?$");
            return match.Success && Version.TryParse(
                match.Groups["major"].Value + "." + match.Groups["minor"].Value +
                "." + match.Groups["patch"].Value, out version);
        }

        private static bool AreContentDependenciesSatisfied(UMAContentKind kind,
            UMAContentManifest incoming, out string error)
        {
            error = string.Empty;
            if (UMAContentCatalog.IsPlugin(kind))
            {
                if (incoming.requiredPluginApiVersion != UMAPluginApi.Version)
                {
                    error = "The plugin manifest must declare the supported UMA plugin API version.";
                    return false;
                }
                foreach (string dependency in UMAContentCatalog.Dependencies(kind))
                {
                    if (dependency == "core") continue;
                    if (dependency == "test-framework")
                    {
                        if (PackageManagerInfo.GetAllRegisteredPackages().Any(p => p.name == "com.unity.test-framework")) continue;
                        error = "Install Unity Test Framework before " + UMAContentCatalog.DisplayName(kind) + ".";
                        return false;
                    }
                    if (dependency == "srp")
                    { if (!TryGetInstalledSrpSupport(out _, out error)) return false; continue; }
                    var required = Enum.GetValues(typeof(UMAContentKind)).Cast<UMAContentKind>()
                        .Where(candidate => UMAContentCatalog.Id(candidate) == dependency).ToArray();
                    if (required.Length != 1) { error = "Unknown package dependency: " + dependency; return false; }
                    if (!TryValidateInstalledRequiredPaths(required[0], out var installed, out error) ||
                        !IsCoreVersionCompatible(installed, out error)) return false;
                }
                return true;
            }
            if (kind == UMAContentKind.Uma3)
            {
                if (TryGetInstalledSrpSupport(out _, out error))
                    return true;
                error = "Install exactly one valid UMA URP or UMA HDRP support package " +
                        "before installing UMA 3 Content. " + error;
                return false;
            }

            if (!TryValidateInstalledRequiredPaths(UMAContentKind.Uma3,
                    out UMAContentManifest uma3, out error))
            {
                error = "Install and validate UMA 3 Content before installing UMA 2 " +
                        "Legacy Content. " + error;
                return false;
            }
            if (!IsCoreVersionCompatible(uma3, out error))
            {
                error = "The installed UMA 3 Content is not compatible with the " +
                        "current Core version. " + error;
                return false;
            }
            if (!TryGetInstalledSrpSupport(out _, out error))
            {
                error = "The installed UMA 3 Content dependency is incomplete because " +
                        "no single valid UMA render-pipeline support package is selected. " +
                        error;
                return false;
            }
            if (!string.Equals(uma3.contentVersion, incoming.contentVersion,
                    StringComparison.OrdinalIgnoreCase))
            {
                error = "UMA 2 Legacy Content " + incoming.contentVersion +
                        " requires the matching UMA 3 Content version, but " +
                        uma3.contentVersion + " is installed.";
                return false;
            }
            return true;
        }

        public static bool TryGetInstalledSrpSupport(out string pipeline,
            out string error)
        {
            bool urp = UMASrpPackageArchiveValidator.TryValidateInstalledSupport(
                "URP", out _);
            bool hdrp = UMASrpPackageArchiveValidator.TryValidateInstalledSupport(
                "HDRP", out _);
            pipeline = urp == hdrp ? string.Empty : urp ? "URP" : "HDRP";
            if (!string.IsNullOrEmpty(pipeline))
            {
                error = string.Empty;
                return true;
            }
            error = urp && hdrp
                ? "Both pipeline manifests are present; select one pipeline."
                : "No valid installed pipeline manifest was found at Assets/UMA/SRP.";
            return false;
        }

        public static bool TryValidateInstalledRequiredPaths(UMAContentKind kind,
            out UMAContentManifest manifest, out string error)
        {
            if (!UMAContentPackageArchiveValidator.TryReadInstalledManifest(kind,
                    out manifest, out error))
                return false;
            foreach (string required in manifest.requiredPaths ?? Array.Empty<string>())
            {
                string absolute = UMAPathUtility.ResolveAbsolutePath(required);
                if (!File.Exists(absolute) && !Directory.Exists(absolute))
                {
                    error = "Installed content is missing required path " + required + ".";
                    manifest = null;
                    return false;
                }
            }
            return true;
        }

        private static ChangeAnalysis AnalyzeLocalChanges(UMAContentKind kind,
            UMAContentManifest incomingManifest, UMASrpPackageArchiveInfo incoming,
            Action<string, float> progress = null)
        {
            var analysis = new ChangeAnalysis();
            string root = UMAContentCatalog.Root(kind);
            if (!AssetDatabase.IsValidFolder(root))
                return analysis;

            bool hasInstalledManifest =
                UMAContentPackageArchiveValidator.TryReadInstalledManifest(kind,
                    out UMAContentManifest installed, out _);
            analysis = AnalyzeLocalFiles(root, UMAContentCatalog.ManifestPath(kind),
                incomingManifest, hasInstalledManifest ? installed : null, progress);

            bool guidsMatch = incoming.GuidByPath.All(pair =>
                string.Equals(pair.Key, UMAContentCatalog.ManifestPath(kind), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(AssetDatabase.AssetPathToGUID(pair.Key), pair.Value, StringComparison.OrdinalIgnoreCase));
            analysis.canAdopt = !hasInstalledManifest && !analysis.hasManagedConflicts && guidsMatch;
            return analysis;
        }

        private static ChangeAnalysis AnalyzeLocalFiles(string root, string manifestPath,
            UMAContentManifest incomingManifest, UMAContentManifest installed,
            Action<string, float> progress = null)
        {
            var analysis = new ChangeAnalysis();
            bool hasInstalledManifest = installed != null;
            UMAContentManifest baseline = hasInstalledManifest
                ? installed
                : incomingManifest;
            var baselineByPath = (baseline.assets ?? Array.Empty<UMAContentManifestAsset>())
                .ToDictionary(asset => asset.path, StringComparer.OrdinalIgnoreCase);
            var incomingByPath = (incomingManifest.assets ??
                    Array.Empty<UMAContentManifestAsset>())
                .ToDictionary(asset => asset.path, StringComparer.OrdinalIgnoreCase);
            var expectedDiskPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int checkedAssets = 0;
            foreach (UMAContentManifestAsset asset in baseline.assets ??
                     Array.Empty<UMAContentManifestAsset>())
            {
                progress?.Invoke("Comparing installed file: " + asset.path,
                    (float)checkedAssets++ / baseline.assets.Length);
                expectedDiskPaths.Add(asset.path);
                expectedDiskPaths.Add(asset.path + ".meta");
                // A local edit already captured by this build will not be lost on import.
                // Keep the installed baseline intact for detecting genuinely divergent edits.
                if (incomingByPath.TryGetValue(asset.path, out var matchingIncoming) &&
                    !ManifestAssetMatches(asset, matchingIncoming) && AssetMatchesDisk(matchingIncoming))
                {
                    analysis.reportLines.Add(asset.path + "\tidentical to incoming package\tupstream changed");
                    continue;
                }
                string absolute = UMAPathUtility.ResolveAbsolutePath(asset.path);
                string localStatus = "unchanged";
                if (asset.bytes == 0)
                {
                    if (!Directory.Exists(absolute))
                    {
                        localStatus = "locally deleted";
                        analysis.conflicts.Add(asset.path + " (deleted)");
                        analysis.hasManagedConflicts = true;
                    }
                }
                else if (!File.Exists(absolute))
                {
                    localStatus = "locally deleted";
                    analysis.conflicts.Add(asset.path + " (deleted)");
                    analysis.hasManagedConflicts = true;
                }
                else if (new FileInfo(absolute).Length != asset.bytes ||
                    !string.Equals(ComputeFileHash(absolute), asset.sha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    localStatus = "locally modified";
                    analysis.conflicts.Add(asset.path + " (modified)");
                    analysis.hasManagedConflicts = true;
                }

                string metaPath = absolute + ".meta";
                if (!File.Exists(metaPath) ||
                    new FileInfo(metaPath).Length != asset.metaBytes ||
                    !string.Equals(ComputeFileHash(metaPath), asset.metaSha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    localStatus = localStatus == "unchanged"
                        ? "locally modified importer"
                        : localStatus + "; locally modified importer";
                    analysis.conflicts.Add(asset.path + ".meta (modified or deleted)");
                    analysis.hasManagedConflicts = true;
                }

                string upstreamStatus = "not managed";
                if (hasInstalledManifest)
                {
                    if (!incomingByPath.TryGetValue(asset.path,
                            out UMAContentManifestAsset incomingAsset))
                        upstreamStatus = "upstream removed";
                    else
                        upstreamStatus = ManifestAssetMatches(asset, incomingAsset)
                            ? "upstream unchanged"
                            : "upstream changed";
                }
                analysis.reportLines.Add(asset.path + "\t" + localStatus + "\t" +
                                         upstreamStatus);
            }

            if (hasInstalledManifest)
                foreach (UMAContentManifestAsset asset in incomingManifest.assets ??
                         Array.Empty<UMAContentManifestAsset>())
                    if (!baselineByPath.ContainsKey(asset.path))
                    {
                        bool matches = AssetMatchesDisk(asset);
                        if (matches)
                        {
                            expectedDiskPaths.Add(asset.path);
                            expectedDiskPaths.Add(asset.path + ".meta");
                        }
                        analysis.reportLines.Add(asset.path + (matches
                            ? "\tidentical to incoming package\tupstream added"
                            : "\tlocally absent or different\tupstream added"));
                    }

            string absoluteRoot = UMAPathUtility.ResolveAbsolutePath(root);
            if (Directory.Exists(absoluteRoot))
            {
                var currentPaths = new List<string>();
                currentPaths.AddRange(Directory.GetDirectories(absoluteRoot, "*",
                    SearchOption.AllDirectories).Select(ToAssetPath));
                currentPaths.AddRange(Directory.GetFiles(absoluteRoot, "*",
                    SearchOption.AllDirectories).Select(ToAssetPath));
                foreach (string assetPath in currentPaths)
                {
                    if (string.Equals(assetPath,
                            manifestPath,
                            StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(assetPath,
                            manifestPath + ".meta",
                            StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!expectedDiskPaths.Contains(assetPath))
                    {
                        string folder = assetPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)
                            ? assetPath.Substring(0, assetPath.Length - 5) : assetPath;
                        if (!baselineByPath.ContainsKey(folder) && !incomingByPath.ContainsKey(folder) &&
                            IsEmptyFolderTree(UMAPathUtility.ResolveAbsolutePath(folder)))
                        {
                            analysis.reportLines.Add(assetPath + "\tempty folder retained\tnot packaged");
                            continue;
                        }
                        analysis.conflicts.Add(assetPath + " (added/untracked)");
                        analysis.reportLines.Add(assetPath +
                                                 "\tlocally added\tupstream unmanaged");
                    }
                }
            }

            analysis.conflicts.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = analysis.conflicts.Count - 1; i > 0; i--)
                if (string.Equals(analysis.conflicts[i], analysis.conflicts[i - 1],
                        StringComparison.OrdinalIgnoreCase))
                    analysis.conflicts.RemoveAt(i);
            analysis.reportLines.Sort(StringComparer.OrdinalIgnoreCase);
            return analysis;
        }

        private static bool AssetMatchesDisk(UMAContentManifestAsset asset)
        {
            string absolute = UMAPathUtility.ResolveAbsolutePath(asset.path);
            string meta = absolute + ".meta";
            return (asset.bytes == 0 ? Directory.Exists(absolute) :
                    File.Exists(absolute) && new FileInfo(absolute).Length == asset.bytes &&
                    string.Equals(ComputeFileHash(absolute), asset.sha256, StringComparison.OrdinalIgnoreCase)) &&
                File.Exists(meta) && new FileInfo(meta).Length == asset.metaBytes &&
                string.Equals(ComputeFileHash(meta), asset.metaSha256, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsEmptyFolderTree(string folder)
        {
            if (!Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                return false;
            foreach (string child in Directory.EnumerateFileSystemEntries(folder))
            {
                if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) return false;
                if (Directory.Exists(child))
                {
                    if (!IsEmptyFolderTree(child)) return false;
                }
                else if (!child.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ||
                         !Directory.Exists(child.Substring(0, child.Length - 5))) return false;
            }
            return true;
        }

        private static bool ManifestAssetMatches(UMAContentManifestAsset left,
            UMAContentManifestAsset right)
        {
            return left != null && right != null &&
                   string.Equals(left.guid, right.guid,
                       StringComparison.OrdinalIgnoreCase) &&
                   left.bytes == right.bytes && left.metaBytes == right.metaBytes &&
                   string.Equals(left.sha256, right.sha256,
                       StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(left.metaSha256, right.metaSha256,
                       StringComparison.OrdinalIgnoreCase);
        }

        private static string WriteChangeReport(UMAContentKind kind,
            UMAContentManifest incoming, ChangeAnalysis analysis)
        {
            string directory = Path.Combine(InstallerRoot, UMAContentCatalog.Id(kind));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "LastChangeReport.txt");
            var lines = new List<string>
            {
                "UMA content change report",
                "Content: " + UMAContentCatalog.DisplayName(kind),
                "Incoming version: " + incoming.contentVersion,
                "Generated UTC: " + DateTime.UtcNow.ToString("O"),
                "Conflicts: " + analysis.conflicts.Count,
                string.Empty,
                "CONFLICTS"
            };
            lines.AddRange(analysis.conflicts);
            lines.Add(string.Empty);
            lines.Add("PATH CLASSIFICATION (path, local state, upstream state)");
            lines.AddRange(analysis.reportLines);
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
            return path;
        }

        private static void AdoptExisting(UMAContentKind kind,
            UMAContentPackageArchiveInfo archive)
        {
            string manifestPath = UMAContentCatalog.ManifestPath(kind);
            string absolutePath = UMAPathUtility.ResolveAbsolutePath(manifestPath);
            string json = archive.Archive.TextByPath[manifestPath];
            Directory.CreateDirectory(Path.GetDirectoryName(absolutePath) ?? string.Empty);
            File.WriteAllText(absolutePath, json, new UTF8Encoding(false));
            File.WriteAllText(absolutePath + ".meta",
                "fileFormatVersion: 2\n" +
                "guid: " + archive.Archive.GuidByPath[manifestPath] + "\n" +
                "DefaultImporter:\n  externalObjects: {}\n  userData: \n" +
                "  assetBundleName: \n  assetBundleVariant: \n",
                new UTF8Encoding(false));
            AssetDatabase.Refresh();
            WriteInstalledRecord(kind, archive.Manifest, string.Empty);
            ClearLastError(kind);
            RebuildGlobalLibrary();
            Debug.Log("[UMA] Adopted existing " +
                UMAContentCatalog.DisplayName(kind) + " at " +
                UMAContentCatalog.Root(kind) + ".");
        }

        private static bool BeginImport(UMAContentKind kind, string archivePath,
            UMAContentPackageArchiveInfo archive, out string error, Action<string, float> progress = null,
            bool removeExtraFiles = false)
        {
            error = string.Empty;
            if (archive == null || !archive.Archive.AssetSha256ByPath.TryGetValue(
                    UMAContentCatalog.ManifestPath(kind),
                    out string expectedManifestHash))
            {
                error = "The validated content archive has no manifest hash.";
                return false;
            }
            string transactionRoot = TransactionRoot(kind);
            string backupRoot = Path.Combine(transactionRoot, "CurrentBackup");
            string archiveCopy = Path.Combine(transactionRoot,
                Path.GetFileName(archivePath));
            DeleteDirectory(transactionRoot);
            Directory.CreateDirectory(transactionRoot);
            ClearLastError(kind);
            try
            {
                MoveLegacyInstall(kind);
            }
            catch (Exception exception)
            {
                error = exception.Message;
                WriteLastError(kind, error);
                return false;
            }

            string destinationRoot = UMAPathUtility.ResolveAbsolutePath(
                UMAContentCatalog.Root(kind));
            bool hadPrevious = Directory.Exists(destinationRoot);
            try
            {
                ThrowIfReparsePoint(destinationRoot,
                    "UMA content destination");
                if (hadPrevious)
                {
                    if (!File.Exists(destinationRoot + ".meta"))
                        throw new InvalidDataException(
                            "The existing content root has no recoverable folder metadata: " +
                            destinationRoot + ".meta");
                    CopyDirectory(destinationRoot, backupRoot, progress);
                    File.Copy(destinationRoot + ".meta",
                        backupRoot + ".root.meta", true);
                }
                progress?.Invoke("Copying validated package into the installation transaction", 0f);
                File.Copy(archivePath, archiveCopy, true);
                progress?.Invoke("Verifying the installation copy", 0f);
                var pending = new PendingImport
                {
                    contentId = UMAContentCatalog.Id(kind),
                    archivePath = archiveCopy,
                    expectedPackageName = Path.GetFileNameWithoutExtension(archiveCopy),
                    destinationRoot = destinationRoot,
                    backupRoot = backupRoot,
                    archiveSha256 = ComputeFileHash(archiveCopy),
                    expectedContentVersion = archive.Manifest.contentVersion,
                    expectedManifestSha256 = expectedManifestHash,
                    startedUtc = DateTime.UtcNow.ToString("O"),
                    hadPreviousContent = hadPrevious
                };
                SavePending(pending);
                progress?.Invoke("Preparing destination and preserving companion packages", 0f);
                UMAContentPackageArchiveValidator.TryReadInstalledManifest(kind, out var previousManifest, out _);
                ChangeAssetFiles(() =>
                {
                    DeleteContentRoot(kind);
                    RestoreRootIdentity(pending);
                    if (hadPrevious)
                        RestoreUnownedPluginFiles(kind, previousManifest, archive.Manifest, backupRoot, destinationRoot, removeExtraFiles);
                });
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                // Hand off to Unity's own import progress UI.
                if (progress != null) EditorUtility.ClearProgressBar();
#if UNITY_6000_7_OR_NEWER
                UnityEditor.AssetPackage.Package.Import(archiveCopy, false);
#else
                AssetDatabase.ImportPackage(archiveCopy, false);
#endif
                SchedulePendingCompletion();
                return true;
            }
            catch (Exception exception)
            {
                if (progress != null) EditorUtility.ClearProgressBar();
                error = exception.Message;
                PendingImport pending = LoadPending();
                if (pending != null)
                    Rollback(pending, exception.Message, true);
                else
                {
                    WriteLastError(kind, exception.Message);
                    Debug.LogError("[UMA] Content installation failed: " +
                        exception.Message);
                }
                return false;
            }
        }

        /// <summary>
        /// Moves a package that an earlier release installed somewhere else to its current root, keeping its GUIDs,
        /// so the install that follows backs it up and replaces it in place.
        /// </summary>
        private static void MoveLegacyInstall(UMAContentKind kind)
        {
            string legacy = UMAContentCatalog.LegacyRoot(kind);
            if (string.IsNullOrEmpty(legacy) || !AssetDatabase.IsValidFolder(legacy))
                return;
            string root = UMAContentCatalog.Root(kind);
            string name = UMAContentCatalog.DisplayName(kind);
            if (AssetDatabase.IsValidFolder(root))
                throw new InvalidOperationException(name + " is installed in both " + legacy + " and " + root +
                    ". Delete the older copy in " + legacy + ", then install again.");
            string moveError = AssetDatabase.MoveAsset(legacy, root);
            if (!string.IsNullOrEmpty(moveError))
                throw new InvalidOperationException("Could not move " + name + " from " + legacy + " to " + root + ": " + moveError);
            Debug.Log("[UMA] Moved " + name + " from " + legacy + " to " + root + " before installing.");
        }

        private static void RestoreUnownedPluginFiles(UMAContentKind kind, UMAContentManifest previous,
            UMAContentManifest incoming, string backup, string destination, bool removeExtraFiles = false)
        {
            var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in (previous?.ownedPaths ?? Array.Empty<string>()).Concat(incoming.ownedPaths))
            {
                // Older parent releases bundled companions. Preserve them during the split migration.
                if (UMAContentCatalog.IsCompanionPath(kind, path)) continue;
                owned.Add(path);
                owned.Add(path + ".meta");
            }
            string root = UMAContentCatalog.Root(kind);
            bool KeepUnowned(string relative)
            {
                string path = root + "/" + relative.Replace('\\', '/');
                // A parent archive never owns the separately installed companion trees.
                return !owned.Contains(path) && (!removeExtraFiles || UMAContentCatalog.IsCompanionPath(kind, path));
            }
            foreach (string source in Directory.GetDirectories(backup, "*", SearchOption.AllDirectories))
            {
                string relative = source.Substring(backup.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (KeepUnowned(relative))
                    Directory.CreateDirectory(Path.Combine(destination, relative));
            }
            foreach (string source in Directory.GetFiles(backup, "*", SearchOption.AllDirectories))
            {
                string relative = source.Substring(backup.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!KeepUnowned(relative)) continue;
                string target = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(source, target, false);
            }
        }

        private static void OnImportCompleted(string packageName)
        {
            PendingImport pending = LoadPending();
            if (Matches(pending, packageName))
                SchedulePendingCompletion();
        }

        private static void OnImportCancelled(string packageName)
        {
            PendingImport pending = LoadPending();
            if (Matches(pending, packageName))
                Rollback(pending, "The content import was cancelled.", true);
        }

        private static void OnImportFailed(string packageName, string errorMessage)
        {
            PendingImport pending = LoadPending();
            if (Matches(pending, packageName))
                Rollback(pending, "The content import failed: " + errorMessage, true);
        }

        private static void ResumePendingImport()
        {
            if (LoadPending() != null)
                SchedulePendingCompletion();
        }

        private static void SchedulePendingCompletion()
        {
            EditorApplication.update -= CompletePendingImport;
            EditorApplication.update += CompletePendingImport;
        }

        private static void CompletePendingImport()
        {
            try { CompletePendingImportCore(); }
            catch (Exception exception)
            {
                EditorApplication.update -= CompletePendingImport;
                PendingImport pending = LoadPending();
                if (pending != null)
                    Rollback(pending, "Content installation could not be completed: " + exception.Message, true);
                else
                {
                    if (IsInstallingAllPlugins) FinishInstallBatch(LoadInstallBatch(), exception.Message);
                    Debug.LogError("[UMA] Content installation could not be completed: " + exception.Message);
                }
            }
        }

        private static void CompletePendingImportCore()
        {
            PendingImport pending = LoadPending();
            if (pending == null)
            {
                EditorApplication.update -= CompletePendingImport;
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            UMAContentKind kind = ParseKind(pending.contentId);
            using var progress = new InstallationProgress(kind);
            progress.Show("Verifying imported package and installed files");
            if (!UMAContentPackageArchiveValidator.TryReadInstalledManifest(kind,
                    out UMAContentManifest manifest, out string error) ||
                !ValidatePendingArchive(pending, out error) ||
                !ValidateExpectedManifest(kind, pending, manifest, out error) ||
                !ValidateInstalledFiles(manifest, out error, progress.Report,
                    DateTime.TryParse(pending.startedUtc, null,
                        System.Globalization.DateTimeStyles.RoundtripKind, out DateTime importStarted)
                        ? importStarted.ToUniversalTime() : (DateTime?)null) ||
                !ValidatePreservedRootIdentity(pending, out error))
            {
                if (DateTime.TryParse(pending.startedUtc, out DateTime started) &&
                    (DateTime.UtcNow - started.ToUniversalTime()).TotalMinutes < 5)
                    return;
                EditorApplication.update -= CompletePendingImport;
                progress.Clear();
                Rollback(pending, error, true);
                return;
            }

            EditorApplication.update -= CompletePendingImport;
            WriteInstalledRecord(kind, manifest, pending.archiveSha256);
            string documentation = manifest.installRoot + "/" + UMAPluginDocumentationRegistry.DescriptorFileName;
            if (File.Exists(documentation))
            {
                try { UMAPluginDocumentationRegistry.RegisterDescriptor(documentation); }
                catch (Exception exception) { Debug.LogWarning("[UMA Documentation] " + exception.Message); }
            }
            ClearLastError(kind);
            progress.Show("Finishing installation and updating the UMA asset library");
            PreservePreviousBackup(kind, pending);
            DeletePending();
            AssetDatabase.Refresh();
            RebuildGlobalLibrary();
            Debug.Log("[UMA] Installed " + UMAContentCatalog.DisplayName(kind) +
                " " + manifest.contentVersion + " at " + manifest.installRoot + ".");
        }

        private static bool ValidateExpectedManifest(UMAContentKind kind,
            PendingImport pending, UMAContentManifest manifest, out string error)
        {
            string manifestPath = UMAPathUtility.ResolveAbsolutePath(
                UMAContentCatalog.ManifestPath(kind));
            if (manifest == null ||
                !string.Equals(manifest.contentVersion,
                    pending.expectedContentVersion, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(pending.expectedManifestSha256) ||
                !File.Exists(manifestPath) ||
                !string.Equals(ComputeFileHash(manifestPath),
                    pending.expectedManifestSha256, StringComparison.OrdinalIgnoreCase))
            {
                error = "The installed content manifest does not match the selected archive.";
                return false;
            }
            error = string.Empty;
            return true;
        }

        private static bool ValidatePendingArchive(PendingImport pending,
            out string error)
        {
            if (pending == null || !File.Exists(pending.archivePath) ||
                !string.Equals(ComputeFileHash(pending.archivePath),
                    pending.archiveSha256, StringComparison.OrdinalIgnoreCase))
            {
                error = "The saved content archive no longer matches the selected file.";
                return false;
            }
            error = string.Empty;
            return true;
        }

        // Unity's package import can open an imported scene and save it again to upgrade its lighting
        // settings (Editor.log: "LightingSettings: switching bake backend ..."), so a scene's bytes may
        // legitimately differ from the archive. Such a scene is accepted only when Unity wrote it during
        // this import and its .meta (GUID and importer settings) still matches the archive exactly.
        internal static bool IsSceneUpgradedDuringImport(string assetPath, string absolute,
            DateTime? importStartedUtc)
        {
            if (!importStartedUtc.HasValue ||
                !string.Equals(Path.GetExtension(assetPath), ".unity", StringComparison.OrdinalIgnoreCase))
                return false;
            var info = new FileInfo(absolute);
            // Allow for file-system timestamp granularity.
            return info.Exists && info.Length > 0 &&
                   info.LastWriteTimeUtc >= importStartedUtc.Value.AddSeconds(-2);
        }

        private static bool ValidateInstalledFiles(UMAContentManifest manifest,
            out string error, Action<string, float> progress = null,
            DateTime? importStartedUtc = null)
        {
            foreach (string path in manifest.requiredPaths ?? Array.Empty<string>())
            {
                string absolute = UMAPathUtility.ResolveAbsolutePath(path);
                if (!File.Exists(absolute) && !Directory.Exists(absolute))
                {
                    error = "Installed content is missing required path " + path + ".";
                    return false;
                }
            }
            int checkedAssets = 0;
            foreach (UMAContentManifestAsset asset in manifest.assets ??
                     Array.Empty<UMAContentManifestAsset>())
            {
                progress?.Invoke("Verifying installed file: " + asset.path,
                    (float)checkedAssets++ / manifest.assets.Length);
                string absolute = UMAPathUtility.ResolveAbsolutePath(asset.path);
                if (asset.bytes == 0)
                {
                    if (!Directory.Exists(absolute))
                    {
                        error = "Installed content is missing folder " + asset.path;
                        return false;
                    }
                }
                else if ((!File.Exists(absolute) ||
                    new FileInfo(absolute).Length != asset.bytes ||
                    !string.Equals(ComputeFileHash(absolute), asset.sha256,
                        StringComparison.OrdinalIgnoreCase)) &&
                    !IsSceneUpgradedDuringImport(asset.path, absolute, importStartedUtc))
                {
                    error = "Installed content does not match the archive: " + asset.path;
                    return false;
                }
                string metaPath = absolute + ".meta";
                if (!File.Exists(metaPath) ||
                    new FileInfo(metaPath).Length != asset.metaBytes ||
                    !string.Equals(ComputeFileHash(metaPath), asset.metaSha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    error = "Installed importer settings do not match the archive: " +
                            asset.path + ".meta";
                    return false;
                }
            }
            error = string.Empty;
            return true;
        }

        private static void RestoreRootIdentity(PendingImport pending)
        {
            if (!pending.hadPreviousContent)
                return;
            string rootMeta = pending.backupRoot + ".root.meta";
            if (!File.Exists(rootMeta))
                throw new InvalidDataException(
                    "The existing content root has no recoverable folder metadata.");
            string destinationRoot = UMAPathUtility.ResolveAbsolutePath(
                UMAContentCatalog.Root(ParseKind(pending.contentId)));
            Directory.CreateDirectory(destinationRoot);
            File.Copy(rootMeta, destinationRoot + ".meta", true);
        }

        private static bool ValidatePreservedRootIdentity(PendingImport pending,
            out string error)
        {
            error = string.Empty;
            if (!pending.hadPreviousContent)
                return true;
            string backupMeta = pending.backupRoot + ".root.meta";
            string installedMeta = UMAPathUtility.ResolveAbsolutePath(
                UMAContentCatalog.Root(ParseKind(pending.contentId))) + ".meta";
            if (!File.Exists(backupMeta) || !File.Exists(installedMeta) ||
                !string.Equals(ComputeFileHash(backupMeta),
                    ComputeFileHash(installedMeta),
                    StringComparison.OrdinalIgnoreCase))
            {
                error = "The content-root folder GUID was not preserved during the update.";
                return false;
            }
            return true;
        }

        private static void Rollback(PendingImport pending, string reason,
            bool logError)
        {
            if (!TryValidatePending(pending, out string pendingError))
            {
                WritePendingValidationError(reason + " " + pendingError, logError);
                if (IsInstallingAllPlugins) FinishInstallBatch(LoadInstallBatch(), reason + " " + pendingError);
                return;
            }
            UMAContentKind kind = ParseKind(pending.contentId);
            string destinationRoot = UMAPathUtility.ResolveAbsolutePath(
                UMAContentCatalog.Root(kind));
            bool restored = false;
            try
            {
                if (pending.hadPreviousContent &&
                    (!Directory.Exists(pending.backupRoot) ||
                     !File.Exists(pending.backupRoot + ".root.meta")))
                    throw new InvalidDataException(
                        "The saved UMA content backup or its root metadata is missing.");
                ChangeAssetFiles(() =>
                {
                    if (pending.hadPreviousContent)
                    {
                        RestoreDirectorySnapshot(pending.backupRoot, destinationRoot);
                        CopyFileIfChanged(pending.backupRoot + ".root.meta", destinationRoot + ".meta");
                    }
                    else
                        DeleteContentRoot(kind);
                });
                restored = true;
            }
            catch (Exception exception)
            {
                reason += " Rollback also failed: " + exception.Message;
            }
            finally
            {
                try { WriteLastError(kind, reason); }
                catch { /* Preserve the original rollback result. */ }
                if (restored) DeletePending();
                AssetDatabase.Refresh();
            }
            if (logError) Debug.LogError("[UMA] " + reason);
            if (IsInstallingAllPlugins) FinishInstallBatch(LoadInstallBatch(), reason);
        }

        private static void DeleteContentRoot(UMAContentKind kind)
        {
            string assetRoot = UMAContentCatalog.Root(kind);
            string absolute = UMAPathUtility.ResolveAbsolutePath(assetRoot);
            string expected = Path.GetFullPath(Path.Combine(
                Directory.GetParent(Application.dataPath)?.FullName ?? string.Empty,
                assetRoot));
            if (!string.Equals(Path.GetFullPath(absolute), expected,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unsafe UMA content delete target: " + absolute);
            ThrowIfReparsePoint(absolute, "UMA content delete target");
            ThrowIfTreeContainsReparsePoint(absolute,
                "UMA content delete target");
            // The caller suspends imports and releases Unity's cached handles. Deleting
            // through AssetDatabase here can import/load the partially removed tree
            // before the replacement files and preserved companions have been restored.
            if (Directory.Exists(absolute))
                Directory.Delete(absolute, true);
            if (File.Exists(absolute + ".meta")) File.Delete(absolute + ".meta");
        }

        private static void ChangeAssetFiles(Action change)
        {
            AssetDatabase.DisallowAutoRefresh();
            try
            {
                AssetDatabase.StartAssetEditing();
                try
                {
                    // Loaded native assets may retain handles even after a normal refresh.
                    AssetDatabase.ReleaseCachedFileHandles();
                    change();
                }
                finally { AssetDatabase.StopAssetEditing(); }
            }
            finally { AssetDatabase.AllowAutoRefresh(); }
        }

        private static void RestoreDirectorySnapshot(string backup, string destination)
        {
            if (!Directory.Exists(backup))
                throw new DirectoryNotFoundException("UMA content backup is missing: " + backup);
            ThrowIfReparsePoint(backup, "UMA content backup");
            ThrowIfTreeContainsReparsePoint(backup, "UMA content backup");
            ThrowIfReparsePoint(destination, "UMA content restore target");
            ThrowIfTreeContainsReparsePoint(destination, "UMA content restore target");
            RestoreDirectorySnapshotCore(backup, destination);
        }

        private static void RestoreDirectorySnapshotCore(string backup, string destination)
        {
            if (File.Exists(destination)) File.Delete(destination);
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(backup))
            {
                string target = Path.Combine(destination, Path.GetFileName(file));
                if (Directory.Exists(target)) Directory.Delete(target, true);
                CopyFileIfChanged(file, target);
            }
            foreach (string directory in Directory.GetDirectories(backup))
                RestoreDirectorySnapshotCore(directory, Path.Combine(destination, Path.GetFileName(directory)));

            // Restore in place: a failed deletion can leave unchanged files open in
            // another process. They need neither deleting nor overwriting to roll back.
            foreach (string file in Directory.GetFiles(destination))
                if (!File.Exists(Path.Combine(backup, Path.GetFileName(file)))) File.Delete(file);
            foreach (string directory in Directory.GetDirectories(destination))
                if (!Directory.Exists(Path.Combine(backup, Path.GetFileName(directory)))) Directory.Delete(directory, true);
        }

        private static void CopyFileIfChanged(string source, string destination)
        {
            if (File.Exists(destination) &&
                new FileInfo(source).Length == new FileInfo(destination).Length &&
                string.Equals(ComputeFileHash(source), ComputeFileHash(destination), StringComparison.Ordinal))
                return;
            File.Copy(source, destination, true);
        }

        private static void RebuildGlobalLibrary()
        {
            try
            {
                UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
                if (indexer != null) indexer.RebuildLibrary();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[UMA] Content installed, but the Global Library " +
                    "could not be rebuilt automatically: " + exception.Message);
            }
        }

        private static bool Matches(PendingImport pending, string packageName)
        {
            return pending != null && string.Equals(
                Path.GetFileNameWithoutExtension((packageName ?? string.Empty)
                    .Replace('\\', '/')), pending.expectedPackageName,
                StringComparison.OrdinalIgnoreCase);
        }

        private static UMAContentKind ParseKind(string id)
        {
            foreach (UMAContentKind kind in Enum.GetValues(typeof(UMAContentKind)))
                if (string.Equals(id, UMAContentCatalog.Id(kind), StringComparison.OrdinalIgnoreCase)) return kind;
            throw new InvalidDataException("Unknown UMA content transaction identity: " + id);
        }

        private static string ProjectRoot =>
            Directory.GetParent(Application.dataPath)?.FullName ?? string.Empty;

        private static string InstallerRoot =>
            Path.Combine(ProjectRoot, "Library", "UMA", "ContentInstaller");

        private static string TransactionRoot(UMAContentKind kind) =>
            Path.Combine(InstallerRoot, UMAContentCatalog.Id(kind), "Transaction");

        private static string LastErrorPath(UMAContentKind kind) =>
            Path.Combine(InstallerRoot, UMAContentCatalog.Id(kind), "LastError.txt");

        private static void WriteLastError(UMAContentKind kind, string error)
        {
            string path = LastErrorPath(kind);
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? InstallerRoot);
            File.WriteAllText(path, error ?? "Unknown content installation error.",
                new UTF8Encoding(false));
        }

        private static void ClearLastError(UMAContentKind kind)
        {
            string path = LastErrorPath(kind);
            if (File.Exists(path)) File.Delete(path);
        }

        private static string PendingPath =>
            Path.Combine(InstallerRoot, PendingFileName);

        private static void SavePending(PendingImport pending)
        {
            Directory.CreateDirectory(InstallerRoot);
            if (!TryValidatePending(pending, out string error))
                throw new InvalidDataException(error);
            if (File.Exists(PendingPath))
                throw new IOException("A UMA content transaction record already exists.");
            string temporary = PendingPath + ".new-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, JsonUtility.ToJson(pending, true),
                    new UTF8Encoding(false));
                File.Move(temporary, PendingPath);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static PendingImport LoadPending()
        {
            try
            {
                if (!File.Exists(PendingPath)) return null;
                PendingImport pending = JsonUtility.FromJson<PendingImport>(
                    File.ReadAllText(PendingPath));
                return TryValidatePending(pending, out _) ? pending : null;
            }
            catch
            {
                return null;
            }
        }

        private static bool TryValidatePending(PendingImport pending,
            out string error)
        {
            error = string.Empty;
            if (pending == null || !Enum.GetValues(typeof(UMAContentKind)).Cast<UMAContentKind>()
                .Any(kind => string.Equals(pending.contentId, UMAContentCatalog.Id(kind), StringComparison.OrdinalIgnoreCase)))
            {
                error = "The UMA content transaction has an invalid identity.";
                return false;
            }

            UMAContentKind kind = ParseKind(pending.contentId);
            string expectedTransaction = TransactionRoot(kind);
            string expectedBackup = Path.Combine(expectedTransaction, "CurrentBackup");
            string expectedDestination = UMAPathUtility.ResolveAbsolutePath(
                UMAContentCatalog.Root(kind));
            string archivePath;
            try
            {
                archivePath = Path.GetFullPath(pending.archivePath ?? string.Empty);
            }
            catch (Exception)
            {
                error = "The UMA content transaction has an invalid archive path.";
                return false;
            }
            string archiveParent = Path.GetDirectoryName(archivePath) ?? string.Empty;
            string archiveName = Path.GetFileNameWithoutExtension(archivePath);
            if (!SameFullPath(pending.backupRoot, expectedBackup) ||
                !SameFullPath(pending.destinationRoot, expectedDestination) ||
                !SameFullPath(archiveParent, expectedTransaction) ||
                !string.Equals(Path.GetExtension(archivePath), ".unitypackage",
                    StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(archiveName, pending.expectedPackageName,
                    StringComparison.OrdinalIgnoreCase) ||
                !IsHex(pending.archiveSha256, 64) ||
                !IsHex(pending.expectedManifestSha256, 64) ||
                !TryParseSemanticVersion(pending.expectedContentVersion, out _) ||
                !DateTime.TryParse(pending.startedUtc, out _))
            {
                error = "The UMA content transaction contains unsafe or incomplete paths " +
                        "or integrity metadata. Its backup was preserved.";
                return false;
            }
            return true;
        }

        private static bool SameFullPath(string left, string right)
        {
            try
            {
                return string.Equals(Path.GetFullPath(left ?? string.Empty)
                        .TrimEnd(Path.DirectorySeparatorChar,
                            Path.AltDirectorySeparatorChar),
                    Path.GetFullPath(right ?? string.Empty)
                        .TrimEnd(Path.DirectorySeparatorChar,
                            Path.AltDirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsHex(string value, int length) =>
            !string.IsNullOrEmpty(value) && value.Length == length &&
            value.All(Uri.IsHexDigit);

        private static void WritePendingValidationError(string reason,
            bool logError)
        {
            string message = "UMA left an unreadable content transaction and its backup " +
                             "untouched. " + reason;
            if (logError) Debug.LogError("[UMA] " + message);
            else Debug.LogWarning("[UMA] " + message);
        }

        private static void DeletePending()
        {
            if (File.Exists(PendingPath)) File.Delete(PendingPath);
        }

        private static void WriteInstalledRecord(UMAContentKind kind,
            UMAContentManifest manifest, string archiveHash)
        {
            string root = Path.Combine(InstallerRoot, UMAContentCatalog.Id(kind));
            Directory.CreateDirectory(root);
            var record = new InstalledRecord
            {
                contentId = manifest.contentId,
                contentVersion = manifest.contentVersion,
                archiveSha256 = archiveHash,
                installedUtc = DateTime.UtcNow.ToString("O")
            };
            File.WriteAllText(Path.Combine(root, InstalledFileName),
                JsonUtility.ToJson(record, true), new UTF8Encoding(false));
        }

        private static void PreservePreviousBackup(UMAContentKind kind,
            PendingImport pending)
        {
            string root = Path.Combine(InstallerRoot, UMAContentCatalog.Id(kind));
            string previous = Path.Combine(root, "PreviousBackup");
            if (pending.hadPreviousContent)
                PreserveBackupPair(pending.backupRoot, previous);
            CleanupCompletedTransaction(kind);
        }

        private static void PreserveBackupPair(string backupRoot, string previous,
            Action<string, string> moveDirectory = null)
        {
            moveDirectory ??= Directory.Move;
            string previousRootMeta = previous + ".root.meta";
            {
                string currentRootMeta = backupRoot + ".root.meta";
                if (!Directory.Exists(backupRoot) ||
                    !File.Exists(currentRootMeta))
                    throw new InvalidDataException(
                        "The current content backup is incomplete; the transaction " +
                        "record was retained.");

                string suffix = ".retired-" + Guid.NewGuid().ToString("N");
                string retired = previous + suffix;
                string retiredRootMeta = previousRootMeta + suffix;
                bool retiredDirectory = false;
                bool retiredMeta = false;
                bool promotedDirectory = false;
                bool promotedMeta = false;
                try
                {
                    if (Directory.Exists(previous))
                    {
                        ThrowIfTreeContainsReparsePoint(previous,
                            "Previous UMA content backup");
                        try { moveDirectory(previous, retired); }
                        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                        {
                            // A Windows handle or directory permission can prevent rotating an
                            // older backup. Keep it intact and archive this complete pair beside it.
                            string retained = previous + ".preserved-" + Guid.NewGuid().ToString("N");
                            PreserveBackupPair(backupRoot, retained, moveDirectory);
                            Debug.Log("[UMA] Kept the older backup in place because it could not be moved. " +
                                "The new content backup and root metadata were saved at " + retained + ".");
                            return;
                        }
                        retiredDirectory = true;
                    }
                    if (File.Exists(previousRootMeta))
                    {
                        ThrowIfReparsePoint(previousRootMeta,
                            "Previous UMA content root metadata");
                        File.Move(previousRootMeta, retiredRootMeta);
                        retiredMeta = true;
                    }

                    moveDirectory(backupRoot, previous);
                    promotedDirectory = true;
                    File.Move(currentRootMeta, previousRootMeta);
                    promotedMeta = true;
                }
                catch
                {
                    if (promotedMeta && File.Exists(previousRootMeta) &&
                        !File.Exists(currentRootMeta))
                        File.Move(previousRootMeta, currentRootMeta);
                    if (promotedDirectory && Directory.Exists(previous) &&
                        !Directory.Exists(backupRoot))
                        moveDirectory(previous, backupRoot);
                    if (retiredMeta && File.Exists(retiredRootMeta) &&
                        !File.Exists(previousRootMeta))
                        File.Move(retiredRootMeta, previousRootMeta);
                    if (retiredDirectory && Directory.Exists(retired) &&
                        !Directory.Exists(previous))
                        moveDirectory(retired, previous);
                    throw;
                }

                try
                {
                    DeleteDirectory(retired);
                    if (File.Exists(retiredRootMeta)) File.Delete(retiredRootMeta);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[UMA] The new content backup was retained, but " +
                        "an older retired backup could not be removed: " +
                        exception.Message);
                }
            }
        }

        private static void CleanupCompletedTransaction(UMAContentKind kind)
        {
            string transaction = TransactionRoot(kind);
            try
            {
                if (Directory.Exists(transaction))
                {
                    ThrowIfTreeContainsReparsePoint(transaction,
                        "UMA content transaction cleanup");
                    foreach (string file in Directory.GetFiles(transaction))
                        File.Delete(file);
                    if (!Directory.EnumerateFileSystemEntries(transaction).Any())
                        Directory.Delete(transaction);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[UMA] Content installed and its backup was retained, " +
                    "but transaction cleanup was incomplete: " + exception.Message);
            }
        }

        private static void CopyDirectory(string source, string destination, Action<string, float> progress = null)
        {
            ThrowIfReparsePoint(source, "UMA content backup source");
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source))
            {
                progress?.Invoke("Backing up existing content: " + Path.GetFileName(file), 0f);
                ThrowIfReparsePoint(file, "UMA content backup source");
                File.Copy(file, Path.Combine(destination,
                    Path.GetFileName(file)), true);
            }
            foreach (string directory in Directory.GetDirectories(source))
                CopyDirectory(directory, Path.Combine(destination,
                    Path.GetFileName(directory)), progress);
        }

        private static void DeleteDirectory(string path)
        {
            if (!Directory.Exists(path)) return;
            ThrowIfTreeContainsReparsePoint(path,
                "UMA installer working directory");
            Directory.Delete(path, true);
        }

        private static void ThrowIfTreeContainsReparsePoint(string path,
            string description)
        {
            if (!Directory.Exists(path)) return;
            ThrowIfReparsePoint(path, description);
            foreach (string file in Directory.GetFiles(path))
                ThrowIfReparsePoint(file, description);
            foreach (string directory in Directory.GetDirectories(path))
            {
                ThrowIfReparsePoint(directory, description);
                ThrowIfTreeContainsReparsePoint(directory, description);
            }
        }

        private static void ThrowIfReparsePoint(string path, string description)
        {
            if ((File.Exists(path) || Directory.Exists(path)) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException(description +
                    " cannot be a symbolic link or junction: " + path);
        }

        private static string ComputeFileHash(string path)
        {
            using SHA256 sha = SHA256.Create();
            using FileStream stream = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(stream))
                .Replace("-", string.Empty).ToLowerInvariant();
        }

        private static string ToAssetPath(string absolutePath)
        {
            string normalizedRoot = ProjectRoot.Replace('\\', '/').TrimEnd('/');
            string normalized = Path.GetFullPath(absolutePath).Replace('\\', '/');
            return normalized.StartsWith(normalizedRoot + "/",
                    StringComparison.OrdinalIgnoreCase)
                ? normalized.Substring(normalizedRoot.Length + 1)
                : normalized;
        }
    }
}
