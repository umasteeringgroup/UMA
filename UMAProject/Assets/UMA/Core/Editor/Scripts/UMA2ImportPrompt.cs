using System;
using System.Collections.Generic;
using System.IO;
using UMA.CharacterSystem;
using UMA.Editors.PackageSupport;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// When a UMA 2 race or recipe is imported into a project that does not have the UMA2Compatibility plugin,
    /// asks once whether to install it and opens the Plugins page of Welcome to UMA. The plugin holds the UMA 2
    /// races, slots, overlays and DNA that such content is built on, so without it the import cannot be built.
    /// <para>An asset counts as UMA 2 content when it is a race named like a UMA 2 race or cross-compatible with
    /// one, or a recipe that is compatible with a UMA 2 race or was saved for one (<see cref="Uma2RaceOf"/>).</para>
    /// <para>Called by <see cref="ImportProcessor"/>. The question is asked after the import has finished, at most
    /// once per import, and not again in this Editor session after "Not Now".</para>
    /// </summary>
    [InitializeOnLoad]
    #if UNITY_6000_7_OR_NEWER
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    #endif
    public static class UMA2ImportPrompt
    {
        /// <summary>
        /// The races the UMA2Compatibility plugin installs. Core has to know them by name, because they are not
        /// in the project when the question matters. <c>UMA2ImportPromptTests</c> fails when the plugin gains a race
        /// that is not listed here.
        /// </summary>
        public static readonly string[] Uma2RaceNames =
        {
            "HumanMale", "HumanFemale", "HumanMaleHighPoly", "HumanFemaleHighPoly", "HumanBoy", "HumanGirl",
            "Elf Male", "Elf Female", "HumanMale2", "HumanFemale2"
        };

        const string PendingKey = "UMA.UMA2ImportPrompt.Pending";
        const string DeclinedKey = "UMA.UMA2ImportPrompt.Declined";
        const int MaxPending = 2000;
        const int MaxListed = 6;

        /// <summary>The prompt stays out of Unity Test Framework runs. Tests of this class set this to true.</summary>
        internal static bool AllowDuringTestRuns;
        /// <summary>True when the plugin is neither installed nor being installed. Replaced by tests.</summary>
        internal static Func<bool> IsPluginMissing = DefaultIsPluginMissing;
        /// <summary>Asks the question; true means "open the Plugins page". Replaced by tests.</summary>
        internal static Func<string, bool> Ask = DefaultAsk;
        /// <summary>Opens the Plugins page. Replaced by tests.</summary>
        internal static Action OpenPluginsPage = WelcomeToUMA.ShowPlugins;

        static UMA2ImportPrompt()
        {
            // A package that brings scripts reloads the domain between its import and the question.
            if (!string.IsNullOrEmpty(SessionState.GetString(PendingKey, string.Empty))) Schedule();
        }

        /// <summary>True after "Not Now": the question is not asked again in this Editor session.</summary>
        public static bool DeclinedThisSession
        {
            get => SessionState.GetBool(DeclinedKey, false);
            set => SessionState.SetBool(DeclinedKey, value);
        }

        // --- what counts as UMA 2 content -----------------------------------------------------------------

        /// <summary>True for a race the plugin installs, and for its old "DCS" name (HumanMaleDCS).</summary>
        public static bool IsUma2Race(string raceName)
        {
            if (string.IsNullOrEmpty(raceName)) return false;
            if (raceName.EndsWith("DCS", StringComparison.Ordinal)) raceName = raceName.Substring(0, raceName.Length - 3);
            return Array.IndexOf(Uma2RaceNames, raceName) >= 0;
        }

        /// <summary>
        /// The UMA 2 race that makes <paramref name="asset"/> UMA 2 content, or null when it is not: a race's own
        /// name or one it is cross-compatible with, a recipe's compatible race, or the race a recipe was saved for.
        /// </summary>
        public static string Uma2RaceOf(UnityEngine.Object asset)
        {
            if (asset is RaceData race)
            {
                if (IsUma2Race(race.raceName)) return race.raceName;
                // A race from before the cross-compatibility settings keeps the list in the old field. Asking
                // such a race for its cross-compatible races would convert it and save the project.
#pragma warning disable 618
                List<string> old = race.backwardsCompatibleWith;
#pragma warning restore 618
                foreach (string other in old != null && old.Count > 0 ? old : race.GetCrossCompatibleRaces())
                    if (IsUma2Race(other)) return other;
                return null;
            }
            if (asset is UMATextRecipe recipe)
            {
                if (recipe.compatibleRaces != null)
                    foreach (string compatible in recipe.compatibleRaces)
                        if (IsUma2Race(compatible)) return compatible;
                string saved = SavedRace(recipe);
                return IsUma2Race(saved) ? saved : null;
            }
            return null;
        }

        static string SavedRace(UMATextRecipe recipe)
        {
            if (string.IsNullOrWhiteSpace(recipe.recipeString)) return null;
            try { return JsonUtility.FromJson<RaceOnly>(recipe.recipeString)?.race; }
            catch (Exception) { return null; }
        }

        // Only the race is wanted; the slots and colours of a packed recipe are left unparsed.
        [Serializable]
        sealed class RaceOnly
        {
            public string race;
        }

        // --- import -----------------------------------------------------------------------------------

        /// <summary>Called by <see cref="ImportProcessor"/> from OnPostprocessAllAssets.</summary>
        public static void OnPostprocessAllAssets(string[] importedAssets, string[] movedAssets)
        {
            if (!CanRun()) return;
            var pending = LoadPending();
            int before = pending.Count;
            Queue(pending, importedAssets);
            Queue(pending, movedAssets);
            if (pending.Count == before) return;
            SessionState.SetString(PendingKey, string.Join("\n", pending));
            Schedule();
        }

        static void Queue(List<string> pending, string[] paths)
        {
            if (paths == null) return;
            foreach (string path in paths)
            {
                if (pending.Count >= MaxPending) return;
                if (IsCandidatePath(path) && !pending.Contains(path)) pending.Add(path);
            }
        }

        /// <summary>True for a race or recipe asset in the project. The asset is not loaded.</summary>
        internal static bool IsCandidatePath(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                return false;
            Type type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return type != null && (typeof(RaceData).IsAssignableFrom(type) || typeof(UMATextRecipe).IsAssignableFrom(type));
        }

        static List<string> LoadPending()
        {
            string stored = SessionState.GetString(PendingKey, string.Empty);
            return string.IsNullOrEmpty(stored) ? new List<string>() : new List<string>(stored.Split('\n'));
        }

        static void Schedule()
        {
            // The update loop, not delayCall: delayCall does not fire while Unity is in the background.
            EditorApplication.update -= OnUpdate;
            EditorApplication.update += OnUpdate;
        }

        static void OnUpdate()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= OnUpdate;
            List<string> pending = LoadPending();
            SessionState.EraseString(PendingKey);
            if (!CanRun()) return;

            var found = new List<UnityEngine.Object>();
            foreach (string path in pending)
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset != null && Uma2RaceOf(asset) != null) found.Add(asset);
            }
            Prompt(found);
        }

        /// <summary>True when the question may be asked now.</summary>
        public static bool CanRun()
        {
            if (DeclinedThisSession) return false;
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return false;
            if (BuildPipeline.isBuildingPlayer) return false;
            if (UMAGlobalLibraryAutoRegistration.SuppressBatchImport(AllowDuringTestRuns)) return false;
            if (!AllowDuringTestRuns && UMAGlobalLibraryAutoRegistration.IsTestRunActive()) return false;
            return IsPluginMissing();
        }

        static bool DefaultIsPluginMissing()
        {
            // Asked on every import, so only file tests: the installer's own state check reads the whole manifest.
            string root = UMAContentCatalog.Root(UMAContentKind.Uma2);
            if (UMAPathUtility.IsUma2ContentInstalled &&
                (File.Exists(UMAContentCatalog.ManifestPath(UMAContentKind.Uma2)) || File.Exists(root + "/UMA2.Content.asmdef")))
                return false;
            // Installed by an earlier release outside the UMA folder: the plugin is there, it only has to move.
            if (File.Exists(UMAPathUtility.LegacyUma2ContentRoot + "/UMA2.Content.asmdef"))
                return false;
            try
            {
                // An install of the plugin itself is on its way: its own races must not raise the question.
                return !UMAContentPackageInstaller.IsInstallingAllPlugins && !UMAPluginPackageDownload.IsActive &&
                       !File.Exists("Library/UMA/ContentInstaller/pending.json");
            }
            catch (Exception) { return true; }
        }

        // --- the question -----------------------------------------------------------------------------

        /// <summary>
        /// Asks whether to install the plugin for these UMA 2 assets and opens the Plugins page on yes.
        /// Returns true when the page was opened. Nothing is asked for an empty list.
        /// </summary>
        public static bool Prompt(IReadOnlyList<UnityEngine.Object> uma2Assets)
        {
            if (uma2Assets == null || uma2Assets.Count == 0 || DeclinedThisSession) return false;
            if (Ask(Describe(uma2Assets)))
            {
                OpenPluginsPage();
                return true;
            }
            DeclinedThisSession = true;
            Debug.Log("UMA: the imported UMA 2 content needs the UMA2Compatibility plugin. " +
                      "Install it from UMA > Welcome to UMA > Plugins when you want to use it.", uma2Assets[0]);
            return false;
        }

        /// <summary>The text of the question.</summary>
        public static string Describe(IReadOnlyList<UnityEngine.Object> uma2Assets)
        {
            var text = new System.Text.StringBuilder();
            text.Append(uma2Assets.Count == 1
                ? "The imported asset is UMA 2 content:"
                : uma2Assets.Count + " imported assets are UMA 2 content:");
            text.Append("\n");
            for (int i = 0; i < uma2Assets.Count && i < MaxListed; i++)
            {
                UnityEngine.Object asset = uma2Assets[i];
                text.Append("\n    ").Append(asset.name).Append(asset is RaceData ? " (race, " : " (recipe, ")
                    .Append(Uma2RaceOf(asset) ?? "UMA 2").Append(")");
            }
            if (uma2Assets.Count > MaxListed) text.Append("\n    ...and ").Append(uma2Assets.Count - MaxListed).Append(" more");
            text.Append("\n\nIt needs the UMA2Compatibility plugin, which is not installed. The plugin holds the UMA 2 ")
                .Append("races, slots, overlays and DNA; its Examples package adds the UMA 2 clothing and hair.")
                .Append("\n\nOpen the Plugins page to install it?");
            return text.ToString();
        }

        static bool DefaultAsk(string message) =>
            EditorUtility.DisplayDialog("UMA 2 content imported", message, "Open Plugins Page", "Not Now");
    }
}
