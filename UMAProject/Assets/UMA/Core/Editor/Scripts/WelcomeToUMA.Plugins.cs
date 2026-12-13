using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA.Editors.PackageSupport;
using UnityEditor;
using UnityEngine;

namespace UMA
{
    public partial class WelcomeToUMA
    {
        private const int PluginsPage = 11;
        private Vector2 navigationScroll;
        private readonly List<PluginCard> pluginCards = new();
        private Vector2 pluginsScroll;
        private double nextPluginStatusRefresh;
        private bool pluginStatusDirty = true;
        private bool pluginStatusWasBusy;
        private bool navigationPackageStatusDirty = true;
        private SrpSupport navigationInstalledSrp;
        private bool navigationSrpUpdateAvailable;
        private GUIStyle pluginTitleStyle;
        private GUIStyle pluginRowStyle;
        private bool pluginActionQueued;
        private bool canRemoveAllPlugins;
        private string removeAllPluginsReason;
        // Results of the last Validate, kept until a package is installed or removed.
        private readonly Dictionary<UMAContentKind, UMAPluginValidationResult> pluginValidation = new();
        private string pluginValidationSummary;
        private bool pluginValidationDiffers;
        private string pluginValidationReport;

        private sealed class PluginCard
        {
            public UMAContentKind kind;
            public UMAContentInstallationState state;
            public string version;
            public bool canRemove;
            public string removalReason;
        }

        private void ShowPluginsPage()
        {
            ClearLog();
            currentButton = PluginsPage;
            pluginsScroll = Vector2.zero;
            ClearPluginValidation();
            InvalidatePluginStatus();
        }

        private void OnInspectorUpdate()
        {
            if (EditorApplication.timeSinceStartup < nextPluginStatusRefresh)
                return;
            nextPluginStatusRefresh = EditorApplication.timeSinceStartup + .25;
            bool busy = IsPluginOperationBusy();
            if (!busy && navigationPackageStatusDirty)
            {
                navigationInstalledSrp = GetInstalledSrpSupport();
                navigationSrpUpdateAvailable = IsInstalledSrpUpdateAvailable();
                navigationPackageStatusDirty = false;
                Repaint();
            }
            if (currentButton != PluginsPage) return;
            if (busy != pluginStatusWasBusy)
            {
                pluginStatusWasBusy = busy;
                pluginStatusDirty = true;
                Repaint();
            }
            // Manifest validation and recursive ownership checks are disk work, not
            // an idle UI poll. Refresh only after changes, once imports have settled.
            if (!busy && pluginStatusDirty)
            {
                RefreshPluginStatus();
                Repaint();
            }
            else if (UMAPluginPackageDownload.IsActive) Repaint();
        }

        private bool IsPluginOperationBusy() => pluginActionQueued ||
            UMAContentPackageInstaller.IsInstallingAllPlugins || UMAPluginPackageDownload.IsActive ||
            EditorApplication.isCompiling || EditorApplication.isUpdating ||
            File.Exists("Library/UMA/ContentInstaller/pending.json") ||
            File.Exists("Library/UMA/PluginRemoval/pending.json");

        private void InvalidatePluginStatus()
        {
            pluginStatusDirty = true;
            navigationPackageStatusDirty = true;
            nextPluginStatusRefresh = EditorApplication.timeSinceStartup + .25;
        }

        private void RefreshPluginStatus()
        {
            pluginCards.Clear();
            foreach (UMAContentKind kind in UMAContentCatalog.PluginDisplayOrder)
            {
                string reason;
                bool canRemove = UMAContentCatalog.ParentPlugin(kind).HasValue
                    ? UMAPluginPackageRemoval.CanRemove(kind, out _, out reason)
                    : UMAPluginPackageRemoval.CanRemoveAll(kind, out reason);
                pluginCards.Add(new PluginCard
                {
                    kind = kind,
                    state = UMAContentPackageInstaller.GetState(kind),
                    version = UMAContentPackageInstaller.GetInstalledVersion(kind),
                    canRemove = canRemove,
                    removalReason = reason
                });
            }
            canRemoveAllPlugins = UMAPluginPackageRemoval.CanRemoveAll(out removeAllPluginsReason);
            pluginStatusDirty = false;
        }

        private void DrawPluginsPage()
        {
            pluginTitleStyle ??= new GUIStyle(EditorStyles.boldLabel)
            {
                wordWrap = false,
                clipping = TextClipping.Clip
            };
            pluginRowStyle ??= new GUIStyle(EditorStyles.label) { wordWrap = false, clipping = TextClipping.Clip };

            bool busy = IsPluginOperationBusy() || pluginCards.Count == 0;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Plugins", EditorStyles.largeLabel, GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(busy || !pluginCards.Exists(CanValidate)))
                    if (GUILayout.Button(new GUIContent("Validate all", "Check that the files of every installed plugin and its Examples and Tests packages match their packages. Nothing is changed."), GUILayout.ExpandWidth(false)))
                        QueuePluginValidation(null);
                using (new EditorGUI.DisabledScope(busy || !pluginCards.Exists(card => card.state != UMAContentInstallationState.Installed)))
                    if (GUILayout.Button(new GUIContent("Install all plugins", "Install all missing or unverified plugins, including their Examples and Tests packages."), GUILayout.ExpandWidth(false)))
                        QueueAllPluginActions(false);
                using (new EditorGUI.DisabledScope(busy))
                    if (GUILayout.Button(new GUIContent("Reinstall all plugins", "Reinstall every plugin and its Examples and Tests packages, including packages already installed."), GUILayout.ExpandWidth(false)))
                        QueuePluginAction(UMAContentPackageInstaller.ReinstallAllPlugins);
                using (new EditorGUI.DisabledScope(busy || !canRemoveAllPlugins))
                    if (GUILayout.Button(new GUIContent("Remove all plugins", canRemoveAllPlugins
                            ? "Remove all installed plugins and their Examples and Tests packages."
                            : removeAllPluginsReason), GUILayout.ExpandWidth(false)))
                        QueueAllPluginActions(true);
            }
            GUILayout.Label("Packages are located locally first, then downloaded from the matching UMA GitHub release if needed. Use ? for details.",
                EditorStyles.wordWrappedLabel);
            GUILayout.Space(8);

            if (busy)
                EditorGUILayout.HelpBox(UMAPluginPackageDownload.IsActive ? "Downloading the plugin package. You can cancel in the progress dialog."
                    : "Waiting for the current package operation or Unity import to finish.", MessageType.Info);

            var failure = UMAPluginPackageDownload.LastFailure;
            if (failure != null)
            {
                EditorGUILayout.HelpBox(UMAContentCatalog.DisplayName(failure.Kind) + ": " + failure.Message +
                    "\nDownload manually from: " + failure.DownloadPage +
                    (failure.Location == null ? "" : "\nPackage: " + failure.Location.FileName), MessageType.Warning);
                using (new EditorGUI.DisabledScope(busy))
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Retry")) QueuePluginAction(failure.Kind, false);
                    if (GUILayout.Button("Open Download Page")) Application.OpenURL(failure.DownloadPage);
                    if (GUILayout.Button("Locate Local Package")) QueuePluginAction(failure.Kind, false, true);
                    if (GUILayout.Button("Dismiss")) UMAPluginPackageDownload.DismissFailure();
                }
            }

            if (!string.IsNullOrEmpty(pluginValidationSummary))
            {
                EditorGUILayout.HelpBox(pluginValidationSummary, pluginValidationDiffers ? MessageType.Warning : MessageType.Info);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(pluginValidationReport) || !File.Exists(pluginValidationReport)))
                        if (GUILayout.Button(new GUIContent("Open Report", "Open the full list of differences."), GUILayout.ExpandWidth(false)))
                            EditorUtility.OpenWithDefaultApp(pluginValidationReport);
                    if (GUILayout.Button("Dismiss", GUILayout.ExpandWidth(false))) pluginValidationSummary = null;
                    GUILayout.FlexibleSpace();
                }
            }

            pluginsScroll = EditorGUILayout.BeginScrollView(pluginsScroll);
            float availableWidth = Mathf.Max(520, ContentRect.width - 48);
            // The status also carries the version and the validation result, so it gets the larger share.
            float nameWidth = (availableWidth - 280) * .45f;
            float statusWidth = (availableWidth - 280) * .55f;
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("Plugin", EditorStyles.boldLabel, GUILayout.Width(nameWidth));
            GUILayout.Label("Install status", EditorStyles.boldLabel, GUILayout.Width(statusWidth));
            GUILayout.Label("Actions", EditorStyles.boldLabel);
            EditorGUILayout.EndHorizontal();
            foreach (PluginCard card in pluginCards)
                DrawPluginRow(card, nameWidth, statusWidth, busy);
            EditorGUILayout.EndScrollView();
        }

        private void DrawPluginRow(PluginCard card, float nameWidth, float statusWidth, bool busy)
        {
            float height = EditorGUIUtility.singleLineHeight + 6;
            Rect row = GUILayoutUtility.GetRect(0, height, GUILayout.ExpandWidth(true));
            GUI.Box(row, GUIContent.none, EditorStyles.helpBox);
            bool companion = UMAContentCatalog.ParentPlugin(card.kind).HasValue;
            float indent = companion ? 20 : 0;
            Rect nameRect = new Rect(row.x + 5 + indent, row.y + 3, nameWidth - indent, height - 6);
            string name = companion ? (UMAContentCatalog.IsTests(card.kind) ? "Tests" : "Examples") : UMAContentCatalog.DisplayName(card.kind);
            GUI.Label(nameRect, new GUIContent(name, UMAContentCatalog.DisplayName(card.kind)), companion ? pluginRowStyle : pluginTitleStyle);
            string status = card.state switch
            {
                UMAContentInstallationState.Missing => "Not installed",
                UMAContentInstallationState.Installed => "Installed",
                UMAContentInstallationState.Installing => "Installing...",
                _ => "Present - needs verification"
            };
            if (UMAPluginPackageDownload.ActiveKind == card.kind) status = "Downloading...";
            if (!string.IsNullOrEmpty(card.version)) status += " · " + card.version;
            string detail = card.state == UMAContentInstallationState.Unmanaged
                ? "Files are present, but the manifest, version, or dependencies could not be verified. Reinstall to repair or adopt them."
                : status;
            string legacyRoot = UMAContentCatalog.LegacyRoots(card.kind).FirstOrDefault(AssetDatabase.IsValidFolder);
            if (card.state == UMAContentInstallationState.Missing && legacyRoot != null)
            {
                status = "At its old location";
                detail = "Found at " + legacyRoot + ". Install moves it to " + UMAContentCatalog.Root(card.kind) +
                         ", keeping its GUIDs and local edits.";
            }
            if (pluginValidation.TryGetValue(card.kind, out UMAPluginValidationResult validation))
            {
                status += !validation.Checked ? " · not validated" : validation.Matches ? " · matches" : " · " + validation.DifferingCount + " differ";
                detail += "\nValidation: " + validation.Summary;
            }
            if (!card.canRemove) detail += "\n" + card.removalReason;
            Rect cell = new Rect(row.x + nameWidth + 9, row.y + 3, statusWidth, height - 6);
            GUI.Label(cell, new GUIContent(status, detail), pluginRowStyle);
            cell.x += statusWidth + 4; cell.width = 24;
            if (GUI.Button(cell, new GUIContent("?", "About this package")))
            {
                EditorUtility.DisplayDialog(UMAContentCatalog.DisplayName(card.kind),
                    UMAContentCatalog.Description(card.kind) + "\n\nRequires: " +
                    string.Join(", ", UMAContentCatalog.Dependencies(card.kind)) +
                    "\n\nInstall location: " + UMAContentCatalog.Root(card.kind), "OK");
            }
            using (new EditorGUI.DisabledScope(busy || !CanValidate(card)))
            {
                cell.x += cell.width + 4; cell.width = 64;
                if (GUI.Button(cell, new GUIContent("Validate", "Check that the installed files match the package. Nothing is changed.")))
                    QueuePluginValidation(card.kind);
            }
            using (new EditorGUI.DisabledScope(busy))
            {
                string label = card.state == UMAContentInstallationState.Missing ? "Install" : "Reinstall";
                cell.x += cell.width + 4; cell.width = 76;
                if (GUI.Button(cell, new GUIContent(label, "Use a compatible local package, or download it from this UMA version's GitHub release.")))
                    QueuePluginAction(card.kind, false);
            }
            using (new EditorGUI.DisabledScope(busy || !card.canRemove))
            {
                cell.x += cell.width + 4; cell.width = 80;
                if (GUI.Button(cell, new GUIContent(companion ? "Remove" : "Remove All", card.canRemove
                    ? (companion ? "Remove unchanged package files; preserve modified files and user data."
                        : "Remove installed Examples and Tests first, then this plugin; preserve modified files and user data.")
                    : card.removalReason)))
                    QueuePluginAction(card.kind, true);
            }
        }

        private void QueuePluginAction(UMAContentKind kind, bool remove, bool locate = false)
        {
            QueuePluginAction(() =>
            {
                if (remove)
                {
                    if (UMAContentCatalog.ParentPlugin(kind).HasValue) UMAPluginPackageRemoval.RemoveInteractive(kind);
                    else UMAPluginPackageRemoval.RemoveAllInteractive(kind);
                }
                else if (locate) UMAContentPackageInstaller.LocatePackage(kind);
                else UMAContentPackageInstaller.InstallFromFile(kind);
            });
        }

        private void QueueAllPluginActions(bool remove)
        {
            QueuePluginAction(() =>
            {
                if (remove) UMAPluginPackageRemoval.RemoveAllInteractive();
                else UMAContentPackageInstaller.InstallAllPlugins();
            });
        }

        private static bool CanValidate(PluginCard card) =>
            card.state == UMAContentInstallationState.Installed || card.state == UMAContentInstallationState.Unmanaged;

        private void ClearPluginValidation()
        {
            pluginValidation.Clear();
            pluginValidationSummary = null;
            pluginValidationReport = null;
        }

        private void QueuePluginValidation(UMAContentKind? only) => QueuePluginAction(() => ValidatePlugins(only), true);

        /// <summary>Compares the installed files of one plugin package, or of all of them, with their packages. Read-only.</summary>
        private void ValidatePlugins(UMAContentKind? only)
        {
            var kinds = pluginCards.Where(card => CanValidate(card) && (only == null || card.kind == only)).Select(card => card.kind).ToList();
            var results = new List<UMAPluginValidationResult>();
            bool cancelled = false;
            try
            {
                for (int i = 0; i < kinds.Count && !cancelled; i++)
                {
                    int index = i;
                    var result = UMAPluginPackageValidation.Validate(kinds[i], (path, fraction) =>
                        EditorUtility.DisplayCancelableProgressBar("Validate " + UMAContentCatalog.DisplayName(kinds[index]),
                            path, (index + fraction) / kinds.Count));
                    cancelled = result.Cancelled;
                    if (cancelled) break;
                    pluginValidation[result.Kind] = result;
                    results.Add(result);
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            ReportPluginValidation(results, cancelled);
        }

        private void ReportPluginValidation(List<UMAPluginValidationResult> results, bool cancelled)
        {
            var different = results.Where(result => !result.Matches).ToList();
            pluginValidationDiffers = different.Count > 0 || cancelled;
            pluginValidationReport = null;
            if (results.Count == 0)
            {
                pluginValidationSummary = cancelled ? "Validation cancelled." : null;
                return;
            }
            var summary = new System.Text.StringBuilder();
            if (cancelled) summary.Append("Validation cancelled; the packages checked before that are listed. ");
            if (different.Count == 0)
                summary.Append(results.Count == 1
                    ? UMAContentCatalog.DisplayName(results[0].Kind) + ": " + results[0].Summary + "."
                    : "All " + results.Count + " installed plugin packages match.");
            else
            {
                summary.Append(results.Count == 1 ? "This plugin package differs from what was installed:"
                    : different.Count + " of " + results.Count + " installed plugin packages differ from what was installed:");
                foreach (var result in different.Take(8))
                    summary.Append("\n" + UMAContentCatalog.DisplayName(result.Kind) + ": " + result.Summary + ".");
                if (different.Count > 8) summary.Append("\n...and " + (different.Count - 8) + " more.");
                summary.Append("\nReinstall a plugin to restore its package files. A modified .meta can be Unity's own upgrade of the import settings.");
            }
            pluginValidationSummary = summary.ToString();
            try { pluginValidationReport = UMAPluginPackageValidation.WriteReport(results); }
            catch (IOException exception) { Debug.LogWarning("[UMA Plugins] Could not write the validation report: " + exception.Message); }
            catch (UnauthorizedAccessException exception) { Debug.LogWarning("[UMA Plugins] Could not write the validation report: " + exception.Message); }

            // The Console cuts long messages, so it gets the start of the list and the report file gets all of it.
            string[] lines = UMAPluginPackageValidation.BuildReport(results).TrimEnd('\n').Split('\n');
            string log = "[UMA Plugins] Validation: " + string.Join("\n", lines.Take(60)) +
                (lines.Length > 60 ? "\n...and " + (lines.Length - 60) + " more lines." : "") +
                (pluginValidationReport == null ? "" : "\nFull report: " + pluginValidationReport);
            if (different.Count > 0) Debug.LogWarning(log); else Debug.Log(log);
        }

        private void QueuePluginAction(Action action, bool keepValidation = false)
        {
            // An install or removal changes the files the results describe.
            if (!keepValidation) ClearPluginValidation();
            // Imports and removals can reload assemblies. Run outside the active GUI layout.
            pluginActionQueued = true;
            EditorApplication.delayCall += () =>
            {
                try
                {
                    action();
                }
                finally
                {
                    if (this != null)
                    {
                        pluginActionQueued = false;
                        InvalidatePluginStatus();
                        Repaint();
                    }
                }
            };
        }
    }
}
