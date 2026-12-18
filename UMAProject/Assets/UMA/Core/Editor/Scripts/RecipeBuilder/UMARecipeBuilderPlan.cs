using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

namespace UMA.Editors.RecipeBuilder
{
    /// <summary>A colour to tint one overlay with when its recipe is tested on an avatar.</summary>
    [Serializable]
    public sealed class RecipeBuilderTestColor
    {
        public OverlayDataAsset overlay;
        public Color color = Color.white;
    }

    /// <summary>
    /// Earthy greens and browns for trying a recipe on an avatar. Many older overlays are grey and meant
    /// to be tinted; these show what they look like with a colour, without setting one in the recipe.
    /// </summary>
    public static class RecipeBuilderTestPalette
    {
        public static readonly string[] Names =
        {
            "Pine", "Forest", "Fern", "Moss", "Olive", "Sage", "Lichen",
            "Dark Brown", "Umber", "Chestnut", "Rust", "Saddle", "Tan", "Sand"
        };

        public static readonly Color32[] Colors =
        {
            new Color32(32, 64, 48, 255), new Color32(40, 78, 44, 255), new Color32(79, 121, 66, 255), new Color32(96, 112, 54, 255),
            new Color32(107, 110, 44, 255), new Color32(138, 154, 118, 255), new Color32(168, 174, 133, 255),
            new Color32(64, 42, 28, 255), new Color32(84, 62, 44, 255), new Color32(106, 62, 38, 255), new Color32(140, 72, 42, 255),
            new Color32(139, 94, 52, 255), new Color32(176, 140, 98, 255), new Color32(196, 172, 128, 255)
        };

        /// <summary>The first colours are greens, the rest browns.</summary>
        public const int GreenCount = 7;

        /// <summary>The palette name of a colour, or null when it is not a palette colour.</summary>
        public static string NameOf(Color color)
        {
            Color32 c = color;
            for (int i = 0; i < Colors.Length; i++)
            {
                if (Colors[i].r == c.r && Colors[i].g == c.g && Colors[i].b == c.b) return Names[i];
            }
            return null;
        }
    }

    /// <summary>One slot of a planned recipe, with the overlays that go on it, bottom first.</summary>
    [Serializable]
    public sealed class RecipeBuilderSlot
    {
        public int id;
        public SlotDataAsset slot;
        public List<OverlayDataAsset> overlays = new List<OverlayDataAsset>();

        /// <summary>Colours for testing only. They are worn on the test avatar and never written to the recipe asset.</summary>
        public List<RecipeBuilderTestColor> testColors = new List<RecipeBuilderTestColor>();

        public bool TryGetTestColor(OverlayDataAsset overlay, out Color color)
        {
            foreach (RecipeBuilderTestColor entry in testColors)
            {
                if (entry.overlay == overlay)
                {
                    color = entry.color;
                    return true;
                }
            }
            color = Color.white;
            return false;
        }

        public void SetTestColor(OverlayDataAsset overlay, Color color)
        {
            if (overlay == null) return;
            foreach (RecipeBuilderTestColor entry in testColors)
            {
                if (entry.overlay == overlay)
                {
                    entry.color = color;
                    return;
                }
            }
            testColors.Add(new RecipeBuilderTestColor { overlay = overlay, color = color });
        }

        public void ClearTestColor(OverlayDataAsset overlay)
        {
            testColors.RemoveAll(entry => entry.overlay == overlay);
        }
    }

    /// <summary>One wardrobe recipe the Content Doctor will create, or one it read from the folder and will update.</summary>
    [Serializable]
    public sealed class RecipeBuilderRecipe
    {
        public int id;
        public string name;
        public string wardrobeSlot = "None";
        public List<string> races = new List<string>();
        public List<RecipeBuilderSlot> slots = new List<RecipeBuilderSlot>();

        /// <summary>
        /// Races Process is not to add to this recipe (<see cref="UMARecipeBuilderPlan.RacesToAdd"/>): removed from
        /// the list of races to add on purpose. Kept on the saved recipe as <see cref="UMATextRecipe.declinedRaces"/>.
        /// </summary>
        public List<string> declinedRaces = new List<string>();

        /// <summary>
        /// The wardrobe slots this recipe suppresses, once that was changed here (<see cref="ownSuppresses"/>).
        /// Until then the saved recipe's own list counts. Read it with <see cref="UMARecipeBuilderPlan.Suppresses"/>.
        /// </summary>
        public List<string> suppresses = new List<string>();

        /// <summary>True when <see cref="suppresses"/> was set here and Process is to write it to the recipe.</summary>
        public bool ownSuppresses;

        /// <summary>
        /// The slots this recipe hides (by slot name), once that was changed here (<see cref="ownHides"/>). Until
        /// then the saved recipe's own list counts. Read it with <see cref="UMARecipeBuilderPlan.Hides"/>.
        /// </summary>
        public List<string> hides = new List<string>();

        /// <summary>True when <see cref="hides"/> was set here and Process is to write it to the recipe.</summary>
        public bool ownHides;

        /// <summary>
        /// The tags this recipe hides (every slot with the tag is hidden), once that was changed here
        /// (<see cref="ownHideTags"/>). Read it with <see cref="UMARecipeBuilderPlan.HideTags"/>.
        /// </summary>
        public List<string> hideTags = new List<string>();

        /// <summary>True when <see cref="hideTags"/> was set here and Process is to write it to the recipe.</summary>
        public bool ownHideTags;

        /// <summary>
        /// Slots Process is not to add to this recipe's hides (<see cref="UMARecipeBuilderPlan.HidesToAdd"/>):
        /// removed on purpose. Kept on the saved recipe as <see cref="UMATextRecipe.declinedHides"/>.
        /// </summary>
        public List<string> declinedHides = new List<string>();

        /// <summary>
        /// Wardrobe slots Process is not to add to what this recipe suppresses
        /// (<see cref="UMARecipeBuilderPlan.SuppressionsToAdd"/>): removed on purpose. Kept on the saved recipe as
        /// <see cref="UMATextRecipe.declinedSuppressSlots"/>.
        /// </summary>
        public List<string> declinedSuppresses = new List<string>();

        /// <summary>
        /// The UMA Material for this recipe's slots, when it is to differ from the plan's
        /// (<see cref="UMARecipeBuilderPlan.material"/>). See <see cref="UMARecipeBuilderPlan.MaterialFor"/>.
        /// </summary>
        public UMAMaterial material;

        /// <summary>
        /// The asset this entry was read from (a recipe that was already in the folder) or written to (set by
        /// Process). Process updates that asset.
        /// </summary>
        public UMAWardrobeRecipe asset;

        /// <summary>
        /// The slots and overlays <see cref="asset"/> holds, as <see cref="UMARecipeBuilderPlan.Content"/> writes
        /// them. While the entry still has the same, Process leaves the slots of the asset as they are.
        /// </summary>
        public string savedContent;

        /// <summary>The name <see cref="asset"/> had when it was read or last written.</summary>
        public string savedName;

        /// <summary>Slots and overlays <see cref="asset"/> names that are neither in the folder nor in the Global Library.</summary>
        public List<string> notFound = new List<string>();

        /// <summary>Wildcard slots of <see cref="asset"/>. They have no slot asset, are not shown, and are kept as saved.</summary>
        public int wildcardSlots;
    }

    /// <summary>Where the Content Doctor gets race names and their wardrobe slots. The window uses the Global Library.</summary>
    public interface IRecipeBuilderRaces
    {
        /// <summary>The compatible races for content made for that body. Empty when unknown.</summary>
        List<string> RacesFor(RecipeBuilderGender gender);

        /// <summary>The wardrobe slots of those races, "None" first.</summary>
        List<string> WardrobeSlotsFor(IList<string> raceNames);

        /// <summary>Every race that can be chosen.</summary>
        List<string> AllRaceNames();

        /// <summary>The UMA 3 race that replaces a UMA 2 race (the race whose Legacy Rig converts its slots), or null when there is none.</summary>
        string ReplacementFor(string raceName);

        /// <summary>The UMA 2 races that have such a replacement, by name.</summary>
        List<string> LegacyRaces();

        /// <summary>The race of that name, or null when it is not known.</summary>
        RaceData Find(string raceName);
    }

    /// <summary>
    /// A UMA 2 race and a race that replaces it, set by hand in the Content Doctor. It adds to the pairs read
    /// from the races' Legacy Rigs (<see cref="IRecipeBuilderRaces.ReplacementFor"/>), for a race that has none.
    /// </summary>
    [Serializable]
    public sealed class RecipeBuilderRacePair
    {
        public string legacyRace = string.Empty;
        public string newRace = string.Empty;

        /// <summary>True when both races are named and they are not the same.</summary>
        public bool IsComplete
        {
            get { return !string.IsNullOrEmpty(legacyRace) && !string.IsNullOrEmpty(newRace) && legacyRace != newRace; }
        }
    }

    /// <summary>
    /// Races from the Global Library. Content made for a female or male body gets the UMA 2 race it was
    /// built for (HumanFemale, HumanMale) and the UMA 3 race that replaces it: the one
    /// <see cref="UMALegacyRecipeLibraryHook.GetRaceMap(List{string})"/> gives, whose Legacy Rig converts those slots.
    /// </summary>
    public sealed class UMARecipeBuilderLibraryRaces : IRecipeBuilderRaces
    {
        public const string LegacyFemale = "HumanFemale";
        public const string LegacyMale = "HumanMale";

        /// <summary>Used when none of a recipe's races is in the library.</summary>
        public static readonly string[] StandardWardrobeSlots =
        {
            "None", "Face", "Hair", "Complexion", "Eyebrows", "Beard", "Ears", "Helmet", "Shoulders", "Chest", "Arms", "Hands", "Waist", "Cape", "Legs", "Feet", "Accessory", "Weapon", "Shield"
        };

        private Dictionary<string, RaceData> races;
        private Dictionary<string, RaceData> legacyMap;

        private void Load()
        {
            if (races != null) return;
            races = new Dictionary<string, RaceData>(StringComparer.Ordinal);
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer != null)
            {
                foreach (AssetItem item in indexer.GetAssetDictionary(typeof(RaceData)).Values)
                {
                    if (item == null || string.IsNullOrEmpty(item._Guid)) continue;
                    // Loaded through the AssetDatabase so the library's cached references are not changed.
                    string path = AssetDatabase.GUIDToAssetPath(item._Guid);
                    RaceData race = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<RaceData>(path);
                    if (race != null && !races.ContainsKey(race.raceName)) races.Add(race.raceName, race);
                }
            }
            legacyMap = UMALegacyRecipeLibraryHook.GetRaceMap(races.Values);
        }

        public List<string> RacesFor(RecipeBuilderGender gender)
        {
            var result = new List<string>();
            if (gender == RecipeBuilderGender.Unknown) return result;
            Load();
            string legacy = gender == RecipeBuilderGender.Female ? LegacyFemale : LegacyMale;
            result.Add(legacy);
            if (legacyMap.TryGetValue(legacy, out RaceData replacement) && replacement != null && !result.Contains(replacement.raceName))
            {
                result.Add(replacement.raceName);
            }
            return result;
        }

        public List<string> WardrobeSlotsFor(IList<string> raceNames)
        {
            Load();
            var result = new List<string> { "None" };
            if (raceNames != null)
            {
                foreach (string raceName in raceNames)
                {
                    if (string.IsNullOrEmpty(raceName) || !races.TryGetValue(raceName, out RaceData race) || race.wardrobeSlots == null) continue;
                    foreach (string wardrobeSlot in race.wardrobeSlots)
                    {
                        if (!string.IsNullOrEmpty(wardrobeSlot) && !result.Contains(wardrobeSlot)) result.Add(wardrobeSlot);
                    }
                }
            }
            if (result.Count == 1) result = new List<string>(StandardWardrobeSlots);
            return result;
        }

        public List<string> AllRaceNames()
        {
            Load();
            var names = new List<string>(races.Keys);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        public string ReplacementFor(string raceName)
        {
            if (string.IsNullOrEmpty(raceName)) return null;
            Load();
            return legacyMap.TryGetValue(raceName, out RaceData replacement) && replacement != null && replacement.raceName != raceName ? replacement.raceName : null;
        }

        public List<string> LegacyRaces()
        {
            Load();
            var names = new List<string>();
            foreach (KeyValuePair<string, RaceData> pair in legacyMap)
            {
                if (pair.Value != null && pair.Value.raceName != pair.Key) names.Add(pair.Key);
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        public RaceData Find(string raceName)
        {
            if (string.IsNullOrEmpty(raceName)) return null;
            Load();
            return races.TryGetValue(raceName, out RaceData race) ? race : null;
        }
    }

    /// <summary>
    /// Where the Content Doctor gets the Mesh Hide Assets that stand in for the UMA 2 body slots a recipe hides.
    /// The window uses the project's legacy hides.
    /// </summary>
    public interface IRecipeBuilderHides
    {
        /// <summary>
        /// The Mesh Hide Assets to add to a recipe that hides <paramref name="hiddenSlots"/>.
        /// </summary>
        /// <param name="raceNames">The recipe's compatible races.</param>
        /// <param name="hiddenSlots">The slots it hides by name (its Hides).</param>
        /// <param name="usesLegacyHead">The recipe puts a slot on the UMA 2 head.</param>
        /// <param name="present">The Mesh Hide Assets it has already; those are not returned.</param>
        /// <param name="withoutMeshHide">Gets the hidden slots for which there is no Mesh Hide Asset.</param>
        List<MeshHideAsset> HidesFor(IList<string> raceNames, IList<string> hiddenSlots, bool usesLegacyHead, IList<MeshHideAsset> present, List<string> withoutMeshHide);
    }

    /// <summary>
    /// The project's legacy mesh hides, by the rules of <see cref="UMALegacyRecipeLibraryHook"/>: a recipe for a
    /// UMA 2 race that a UMA 3 race replaces gets, for each body slot it hides, the Mesh Hide Assets named
    /// <c>Legacy{UMA 2 race}_{hidden slot}_{UMA 3 slot}</c>, wherever in the project they are. A recipe on the
    /// UMA 2 head that does not list the UMA 3 race gets none, as it is not worn there. Races are not changed.
    /// </summary>
    public sealed class UMARecipeBuilderProjectHides : IRecipeBuilderHides
    {
        private Dictionary<string, RaceData> raceMap;
        private List<string> hidePaths;

        /// <summary>
        /// Pairs of races set by hand, besides the ones read from the Legacy Rigs. The plan sets this to its own
        /// (<see cref="UMARecipeBuilderPlan.racePairs"/>).
        /// </summary>
        public IList<RecipeBuilderRacePair> ExtraPairs;

        /// <summary>Reads the races and the hides again at the next use.</summary>
        public void Refresh()
        {
            raceMap = null;
            hidePaths = null;
        }

        public List<MeshHideAsset> HidesFor(IList<string> raceNames, IList<string> hiddenSlots, bool usesLegacyHead, IList<MeshHideAsset> present, List<string> withoutMeshHide)
        {
            if (raceNames == null || raceNames.Count == 0 || hiddenSlots == null || hiddenSlots.Count == 0) return new List<MeshHideAsset>();
            if (raceMap == null) raceMap = UMALegacyRecipeLibraryHook.GetRaceMap();
            var legacy = new List<string>();
            var active = new List<string>();
            foreach (string race in raceNames)
            {
                if (string.IsNullOrEmpty(race) || legacy.Contains(race)) continue;
                // The races that replace it: the one whose Legacy Rig names it, and those paired with it by hand.
                var replacements = new List<string>();
                if (raceMap.TryGetValue(race, out RaceData replacement) && replacement != null) replacements.Add(replacement.raceName);
                if (ExtraPairs != null)
                {
                    foreach (RecipeBuilderRacePair pair in ExtraPairs)
                    {
                        if (pair != null && pair.IsComplete && pair.legacyRace == race && !replacements.Contains(pair.newRace)) replacements.Add(pair.newRace);
                    }
                }
                if (replacements.Count == 0) continue;
                legacy.Add(race);
                if (!usesLegacyHead || replacements.Exists(raceNames.Contains)) active.Add(race);
            }
            if (legacy.Count == 0) return new List<MeshHideAsset>();
            if (hidePaths == null) hidePaths = UMALegacyRecipeLibraryHook.FindMeshHidePaths();
            return UMALegacyRecipeLibraryHook.FindHides(legacy, active, hiddenSlots, present, withoutMeshHide, hidePaths);
        }
    }

    /// <summary>
    /// The UMA 2 bodies a recipe's slots are measured against, for a recipe whose races are missing from the Global
    /// Library or have a body of their own (see <see cref="UMARecipeBuilderPlan.LegacyRaceToAdd"/>). The window uses the Legacy Rigs
    /// of the library's races and the base recipes of the UMA 2 races.
    /// </summary>
    public interface IRecipeBuilderLegacyBodies
    {
        /// <summary>
        /// True when the slot was built on the rig of that UMA 2 race: at least
        /// <see cref="UMALegacySlotConverter.LegacyRigMatch"/> of its bones match it. False when they do not, when
        /// the slot has no bones, and when the rig is not known.
        /// </summary>
        bool BuiltFor(SlotDataAsset slot, string legacyRace);

        /// <summary>The slot names of a race's base recipe. Empty when the race or its base recipe is not known.</summary>
        List<string> BodySlots(string raceName);
    }

    /// <summary>
    /// UMA 2 rigs from the Legacy Rigs of the races that replace them (<see cref="RaceData.legacyRig"/>, baked from
    /// the UMA 2 race), and body slots from the races' base recipes, read without loading the slots.
    /// </summary>
    public sealed class UMARecipeBuilderLibraryBodies : IRecipeBuilderLegacyBodies
    {
        private readonly Func<IRecipeBuilderRaces> races;
        private readonly Dictionary<string, UMARigRestPose> rigs = new Dictionary<string, UMARigRestPose>(StringComparer.Ordinal);
        private readonly Dictionary<SlotDataAsset, Dictionary<string, bool>> fits = new Dictionary<SlotDataAsset, Dictionary<string, bool>>();

        public UMARecipeBuilderLibraryBodies(Func<IRecipeBuilderRaces> races)
        {
            this.races = races;
        }

        public bool BuiltFor(SlotDataAsset slot, string legacyRace)
        {
            if (slot == null || string.IsNullOrEmpty(legacyRace)) return false;
            if (!fits.TryGetValue(slot, out Dictionary<string, bool> byRace))
            {
                byRace = new Dictionary<string, bool>(StringComparer.Ordinal);
                fits[slot] = byRace;
            }
            if (byRace.TryGetValue(legacyRace, out bool fit)) return fit;

            UMARigRestPose rig = RigOf(legacyRace);
            fit = false;
            if (rig != null && !UMAMeshData.IsNullOrEmptyMeshData(slot.meshData))
            {
                float match = UMALegacySlotConverter.GetBoneMatch(slot.meshData, rig, out int compared);
                fit = compared > 0 && match >= UMALegacySlotConverter.LegacyRigMatch;
            }
            byRace[legacyRace] = fit;
            return fit;
        }

        public List<string> BodySlots(string raceName)
        {
            IRecipeBuilderRaces source = races != null ? races() : null;
            RaceData race = source != null ? source.Find(raceName) : null;
            return race != null ? UMALegacyRecipeLibraryHook.GetSlotNames(race.baseRaceRecipe as UMATextRecipe) : new List<string>();
        }

        // The rig of a UMA 2 race: the Legacy Rig of the race that replaces it, when that rig was baked from it.
        private UMARigRestPose RigOf(string legacyRace)
        {
            if (rigs.TryGetValue(legacyRace, out UMARigRestPose rig)) return rig;
            IRecipeBuilderRaces source = races != null ? races() : null;
            string replacement = source != null ? source.ReplacementFor(legacyRace) : null;
            RaceData race = string.IsNullOrEmpty(replacement) ? null : source.Find(replacement);
            if (race != null && race.legacyRig != null && race.legacyRig.sourceRaceName == legacyRace)
            {
                rig = race.legacyRig.GetRestPose();
                if (rig != null && rig.BoneCount == 0) rig = null;
            }
            rigs[legacyRace] = rig;
            return rig;
        }
    }

    /// <summary>What <see cref="UMARecipeBuilderPlan.Process"/> wrote.</summary>
    public sealed class RecipeBuilderResult
    {
        public readonly List<UMAWardrobeRecipe> Recipes = new List<UMAWardrobeRecipe>();
        public readonly List<string> Created = new List<string>();
        public readonly List<string> Updated = new List<string>();
        /// <summary>Recipes that were already as planned: their files were not written.</summary>
        public readonly List<string> Unchanged = new List<string>();
        public readonly List<string> Skipped = new List<string>();
        public readonly List<string> AddedToLibrary = new List<string>();
        /// <summary>The overlay assets that were given another UMA Material.</summary>
        public readonly List<string> MaterialsSet = new List<string>();
        /// <summary>How many Mesh Hide Assets were added to recipes, for the body slots they hide.</summary>
        public int MeshHidesAdded;
        /// <summary>The recipes that got them, each with its count.</summary>
        public readonly List<string> MeshHideRecipes = new List<string>();
        /// <summary>The recipes that got the UMA 3 race that replaces their UMA 2 race, each with the races added.</summary>
        public readonly List<string> RacesAdded = new List<string>();
        /// <summary>The recipes that lost a retired race (HumanMaleDCS), each with the races removed.</summary>
        public readonly List<string> RacesRemoved = new List<string>();
        /// <summary>The recipes that suppress Underwear and now also suppress the UMA 3 underlayers, each with the slots added.</summary>
        public readonly List<string> SuppressionsAdded = new List<string>();
        /// <summary>The recipes whose races were all missing and that got the UMA 2 race their slots were built for, each with that race.</summary>
        public readonly List<string> MissingRacesFixed = new List<string>();
        /// <summary>The recipes that got body slots of that race in their Hides, each with the slots added (and what they stand for).</summary>
        public readonly List<string> HidesAdded = new List<string>();

        /// <summary>The counts, in one line.</summary>
        public string Counts()
        {
            var sb = new StringBuilder();
            sb.Append(Created.Count).Append(" created, ").Append(Updated.Count).Append(" updated");
            if (Unchanged.Count > 0) sb.Append(", ").Append(Unchanged.Count).Append(" unchanged");
            if (Skipped.Count > 0) sb.Append(", ").Append(Skipped.Count).Append(" skipped");
            if (MaterialsSet.Count > 0) sb.Append("; UMA Material set on ").Append(MaterialsSet.Count).Append(MaterialsSet.Count == 1 ? " overlay" : " overlays");
            if (MissingRacesFixed.Count > 0) sb.Append("; race their slots were built for added to ").Append(MissingRacesFixed.Count).Append(MissingRacesFixed.Count == 1 ? " recipe" : " recipes");
            if (RacesAdded.Count > 0) sb.Append("; UMA 3 race added to ").Append(RacesAdded.Count).Append(RacesAdded.Count == 1 ? " recipe" : " recipes");
            if (RacesRemoved.Count > 0) sb.Append("; retired race removed from ").Append(RacesRemoved.Count).Append(RacesRemoved.Count == 1 ? " recipe" : " recipes");
            if (MeshHidesAdded > 0)
            {
                sb.Append("; ").Append(MeshHidesAdded).Append(MeshHidesAdded == 1 ? " mesh hide" : " mesh hides").Append(" added to ")
                  .Append(MeshHideRecipes.Count).Append(MeshHideRecipes.Count == 1 ? " recipe" : " recipes");
            }
            if (SuppressionsAdded.Count > 0) sb.Append("; underlayers suppressed on ").Append(SuppressionsAdded.Count).Append(SuppressionsAdded.Count == 1 ? " recipe" : " recipes");
            if (HidesAdded.Count > 0) sb.Append("; body slots hidden by part on ").Append(HidesAdded.Count).Append(HidesAdded.Count == 1 ? " recipe" : " recipes");
            if (AddedToLibrary.Count > 0) sb.Append("; ").Append(AddedToLibrary.Count).Append(" added to the Global Library");
            return sb.ToString();
        }

        public string Summary()
        {
            var sb = new StringBuilder(Counts());
            foreach (string path in Created) sb.Append("\n  + ").Append(path);
            foreach (string path in Updated) sb.Append("\n  ~ ").Append(path);
            foreach (string line in Skipped) sb.Append("\n  - ").Append(line);
            foreach (string path in MaterialsSet) sb.Append("\n  m ").Append(path);
            foreach (string line in MissingRacesFixed) sb.Append("\n  r ").Append(line);
            foreach (string line in RacesAdded) sb.Append("\n  r ").Append(line);
            foreach (string line in RacesRemoved) sb.Append("\n  r ").Append(line);
            foreach (string line in MeshHideRecipes) sb.Append("\n  h ").Append(line);
            foreach (string line in SuppressionsAdded) sb.Append("\n  s ").Append(line);
            foreach (string line in HidesAdded) sb.Append("\n  h ").Append(line);
            return sb.ToString();
        }
    }

    /// <summary>
    /// The Content Doctor's working list: the slots and overlays found in a folder and the wardrobe
    /// recipes to make from them. Nothing here writes to the project except <see cref="Process"/>.
    /// </summary>
    [Serializable]
    public sealed class UMARecipeBuilderPlan
    {
        public string folder = string.Empty;
        public string outputFolder = string.Empty;
        public bool addToGlobalLibrary = true;

        /// <summary>
        /// The UMA Material to put on the slots of every recipe, or null to leave their materials alone. A slot
        /// takes its material from its overlays, so <see cref="Process"/> sets it on the overlay assets. A
        /// recipe can have its own (<see cref="RecipeBuilderRecipe.material"/>).
        /// </summary>
        public UMAMaterial material;

        /// <summary>
        /// Give each recipe the Mesh Hide Assets for the UMA 2 body slots it hides by name (its Hides), so the
        /// same part of a UMA 3 body is hidden. See <see cref="MeshHidesToAdd"/>. The Hides stay as they are.
        /// </summary>
        public bool applyMeshHides = true;

        /// <summary>
        /// Give each recipe for a UMA 2 race the UMA 3 race that replaces it (HumanMale gets Human Male 3.0), so
        /// the UMA 3 race wears it. See <see cref="RacesToAdd"/>.
        /// </summary>
        public bool addUma3Race = true;

        /// <summary>
        /// Take the retired name of a UMA 2 race (HumanMaleDCS, HumanFemaleDCS) off each recipe that also lists
        /// that race. See <see cref="RacesToRemove"/>.
        /// </summary>
        public bool removeRetiredRaces = true;

        /// <summary>
        /// After Process, list the files of the folder that UMA does not need (see <see cref="UMARecipeBuilderCleanup"/>)
        /// in the Cleanup dialog. Nothing is deleted without the dialog.
        /// </summary>
        public bool cleanupFiles = true;

        /// <summary>
        /// UMA 2 races and the races that replace them, set by hand. They add to the pairs read from the races'
        /// Legacy Rigs, so a race without a Legacy Rig can be given the recipes of a UMA 2 race too. See
        /// <see cref="ReplacementsFor"/>.
        /// </summary>
        public List<RecipeBuilderRacePair> racePairs = new List<RecipeBuilderRacePair>();

        /// <summary>The ending of a UMA 2 race's retired name: HumanMaleDCS is the old name of HumanMale.</summary>
        public const string RetiredRaceSuffix = UMALegacyRecipeLibraryHook.RetiredRaceSuffix;

        /// <summary>How many of the recipes were read from the folder by the last scan. 0 when the scan planned them from the slots.</summary>
        public int recipesRead;

        public List<SlotDataAsset> allSlots = new List<SlotDataAsset>();
        public List<OverlayDataAsset> allOverlays = new List<OverlayDataAsset>();
        public List<RecipeBuilderRecipe> recipes = new List<RecipeBuilderRecipe>();
        [SerializeField] private int nextId = 1;

        [NonSerialized] private IRecipeBuilderRaces raceSource;

        /// <summary>Race names and wardrobe slots. The Global Library unless a test sets another.</summary>
        public IRecipeBuilderRaces Races
        {
            get { return raceSource ?? (raceSource = new UMARecipeBuilderLibraryRaces()); }
            set { raceSource = value; }
        }

        [NonSerialized] private IRecipeBuilderHides hideSource;

        /// <summary>The Mesh Hide Assets for hidden body slots. The project's legacy hides unless a test sets another.</summary>
        public IRecipeBuilderHides MeshHides
        {
            get
            {
                if (hideSource == null) hideSource = new UMARecipeBuilderProjectHides();
                // The project's hides go by the pairs set here as well.
                if (hideSource is UMARecipeBuilderProjectHides projectHides) projectHides.ExtraPairs = racePairs;
                return hideSource;
            }
            set { hideSource = value; }
        }

        [NonSerialized] private IRecipeBuilderLegacyBodies bodySource;

        /// <summary>
        /// The UMA 2 rigs and body slots for recipes no UMA 2 or UMA 3 race can wear yet (<see cref="LegacyRaceToAdd"/>).
        /// The Legacy Rigs and base recipes of <see cref="Races"/> unless a test sets another.
        /// </summary>
        public IRecipeBuilderLegacyBodies LegacyBodies
        {
            get { return bodySource ?? (bodySource = new UMARecipeBuilderLibraryBodies(() => Races)); }
            set { bodySource = value; }
        }

        /// <summary>Looks for the project's mesh hides again at the next use: call after hides were made or deleted.</summary>
        public void RefreshMeshHides()
        {
            if (hideSource is UMARecipeBuilderProjectHides projectHides) projectHides.Refresh();
        }

        public static string SlotName(SlotDataAsset slot)
        {
            return slot == null ? string.Empty : slot.slotName;
        }

        public static string OverlayName(OverlayDataAsset overlay)
        {
            return overlay == null ? string.Empty : overlay.overlayName;
        }

        // --- scanning ----------------------------------------------------------------------------------

        /// <summary>
        /// Finds the slots, overlays and wardrobe recipes in a project folder (with its subfolders). When the
        /// folder has wardrobe recipes, those are the list (<see cref="BuildFromRecipes"/>); otherwise one
        /// recipe is planned per slot (<see cref="Build"/>). New recipes are saved to a "Recipes" folder
        /// inside it unless that is changed.
        /// </summary>
        public void Scan(string projectFolder)
        {
            folder = (projectFolder ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            outputFolder = folder + "/Recipes";
            if (hideSource is UMARecipeBuilderProjectHides projectHides) projectHides.Refresh(); // hides may have been made since
            var slots = new List<SlotDataAsset>();
            var overlays = new List<OverlayDataAsset>();
            var saved = new List<UMAWardrobeRecipe>();
            if (AssetDatabase.IsValidFolder(folder))
            {
                foreach (string guid in AssetDatabase.FindAssets("t:SlotDataAsset", new[] { folder }))
                {
                    var slot = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(AssetDatabase.GUIDToAssetPath(guid));
                    if (slot != null && !slots.Contains(slot)) slots.Add(slot);
                }
                foreach (string guid in AssetDatabase.FindAssets("t:OverlayDataAsset", new[] { folder }))
                {
                    var overlay = AssetDatabase.LoadAssetAtPath<OverlayDataAsset>(AssetDatabase.GUIDToAssetPath(guid));
                    if (overlay != null && !overlays.Contains(overlay)) overlays.Add(overlay);
                }
                foreach (string guid in AssetDatabase.FindAssets("t:UMAWardrobeRecipe", new[] { folder }))
                {
                    var recipe = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(AssetDatabase.GUIDToAssetPath(guid));
                    if (recipe != null && !saved.Contains(recipe)) saved.Add(recipe);
                }
            }
            plannedForNewFolders = 0;
            if (saved.Count > 0)
            {
                BuildFromRecipes(slots, overlays, saved);
                plannedForNewFolders = PlanFoldersWithoutRecipes(saved);
            }
            else Build(slots, overlays);
        }

        /// <summary>How many recipes the last scan planned for content folders that had no wardrobe recipe yet (<see cref="PlanFoldersWithoutRecipes"/>).</summary>
        public int plannedForNewFolders;

        /// <summary>
        /// A scanned folder can hold several packs of which only some have wardrobe recipes. The slots of a pack
        /// without any would all be left unused; this plans a recipe for each of them instead, as a scan of that
        /// pack alone would. A pack is a folder under the scanned one with slots and overlays in it, none of
        /// whose slots is in a saved recipe and which holds no saved recipe. A single slot that is in no recipe,
        /// among others that are, stays unused: it may have been taken out on purpose.
        /// </summary>
        /// <returns>How many recipes were planned.</returns>
        public int PlanFoldersWithoutRecipes(IList<UMAWardrobeRecipe> saved)
        {
            if (string.IsNullOrEmpty(folder)) return 0;
            // Folders a saved recipe draws from, or is in.
            var busy = new List<string>();
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                foreach (RecipeBuilderSlot slot in recipe.slots) AddFolderOf(slot.slot, busy);
            }
            if (saved != null)
            {
                foreach (UMAWardrobeRecipe recipe in saved) AddFolderOf(recipe, busy);
            }
            var overlayFolders = new List<string>();
            foreach (OverlayDataAsset overlay in allOverlays) AddFolderOf(overlay, overlayFolders);

            var toPlan = new List<SlotDataAsset>();
            var packOf = new Dictionary<SlotDataAsset, string>();
            var packs = new List<string>();
            foreach (SlotDataAsset slot in UnusedSlots())
            {
                string path = slot != null ? AssetDatabase.GetAssetPath(slot) : null;
                if (string.IsNullOrEmpty(path)) continue;
                string pack = Path.GetDirectoryName(path).Replace('\\', '/');
                if (!pack.StartsWith(folder + "/", StringComparison.Ordinal) || IsOrHolds(pack, busy)) continue;
                // Up to the highest folder that no saved recipe has anything to do with.
                while (true)
                {
                    string parent = Path.GetDirectoryName(pack).Replace('\\', '/');
                    if (parent == folder || !parent.StartsWith(folder + "/", StringComparison.Ordinal) || IsOrHolds(parent, busy)) break;
                    pack = parent;
                }
                if (!IsOrHolds(pack, overlayFolders)) continue;
                toPlan.Add(slot);
                packOf[slot] = pack;
                if (!packs.Contains(pack)) packs.Add(pack);
            }
            // Each pack by itself, with its own overlays only: the same recipes a scan of that pack alone plans.
            int planned = 0;
            HashSet<string> usedNames = UsedNames();
            foreach (string pack in packs)
            {
                List<SlotDataAsset> packSlots = toPlan.FindAll(slot => packOf[slot] == pack);
                List<OverlayDataAsset> packOverlays = allOverlays.FindAll(overlay =>
                    overlay != null && AssetDatabase.GetAssetPath(overlay).StartsWith(pack + "/", StringComparison.Ordinal));
                List<List<OverlayDataAsset>> matches = MatchOverlays(packSlots, packOverlays);
                for (int i = 0; i < packSlots.Count; i++)
                {
                    RecipeBuilderRecipe recipe = NewRecipeFor(packSlots[i], usedNames);
                    recipe.slots[0].overlays.AddRange(matches[i]);
                    recipes.Add(recipe);
                    planned++;
                }
            }
            return planned;
        }

        private static void AddFolderOf(UnityEngine.Object asset, List<string> folders)
        {
            string path = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
            if (string.IsNullOrEmpty(path)) return;
            string dir = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!folders.Contains(dir)) folders.Add(dir);
        }

        // True when one of the folders is the given one or is somewhere under it.
        private static bool IsOrHolds(string folderPath, List<string> folders)
        {
            foreach (string other in folders)
            {
                if (other == folderPath || other.StartsWith(folderPath + "/", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>
        /// Makes the list from wardrobe recipes that already exist, instead of planning new ones: each keeps
        /// its name, wardrobe slot, races, slots and overlays, and Process updates its asset. A slot or
        /// overlay a recipe names is looked up among <paramref name="slots"/> and <paramref name="overlays"/>
        /// first, then in the Global Library. Slots that are in none of the recipes are left unused.
        /// </summary>
        public void BuildFromRecipes(IList<SlotDataAsset> slots, IList<OverlayDataAsset> overlays, IList<UMAWardrobeRecipe> saved)
        {
            SetAssets(slots, overlays);
            var slotsByName = new Dictionary<string, SlotDataAsset>(StringComparer.Ordinal);
            foreach (SlotDataAsset slot in allSlots)
            {
                if (slot != null && !slotsByName.ContainsKey(SlotName(slot))) slotsByName.Add(SlotName(slot), slot);
            }
            var overlaysByName = new Dictionary<string, OverlayDataAsset>(StringComparer.Ordinal);
            foreach (OverlayDataAsset overlay in allOverlays)
            {
                if (overlay != null && !overlaysByName.ContainsKey(OverlayName(overlay))) overlaysByName.Add(OverlayName(overlay), overlay);
            }

            var ordered = new List<UMAWardrobeRecipe>();
            foreach (UMAWardrobeRecipe recipe in saved)
            {
                if (recipe != null && !ordered.Contains(recipe)) ordered.Add(recipe);
            }
            ordered.Sort((a, b) => EditorUtility.NaturalCompare(a.name, b.name));
            foreach (UMAWardrobeRecipe recipe in ordered) recipes.Add(EntryFor(recipe, slotsByName, overlaysByName));
            recipesRead = recipes.Count;
        }

        private void SetAssets(IList<SlotDataAsset> slots, IList<OverlayDataAsset> overlays)
        {
            allSlots = new List<SlotDataAsset>(slots);
            allOverlays = new List<OverlayDataAsset>(overlays);
            allSlots.Sort((a, b) => EditorUtility.NaturalCompare(SlotName(a), SlotName(b)));
            allOverlays.Sort((a, b) => EditorUtility.NaturalCompare(OverlayName(a), OverlayName(b)));
            recipes = new List<RecipeBuilderRecipe>();
            recipesRead = 0;
        }

        // The list entry for a recipe that is already saved. Its name is kept as it is, also when another
        // recipe in another subfolder has the same: a changed name would rename the file.
        private RecipeBuilderRecipe EntryFor(UMAWardrobeRecipe saved, Dictionary<string, SlotDataAsset> slotsByName, Dictionary<string, OverlayDataAsset> overlaysByName)
        {
            var entry = new RecipeBuilderRecipe
            {
                id = nextId++,
                name = saved.name,
                wardrobeSlot = string.IsNullOrEmpty(saved.wardrobeSlot) ? "None" : saved.wardrobeSlot,
                asset = saved,
            };
            if (saved.compatibleRaces != null) entry.races.AddRange(saved.compatibleRaces);
            if (saved.declinedRaces != null) entry.declinedRaces.AddRange(saved.declinedRaces);
            if (saved.declinedSuppressSlots != null) entry.declinedSuppresses.AddRange(saved.declinedSuppressSlots);
            if (saved.declinedHides != null) entry.declinedHides.AddRange(saved.declinedHides);

            UMAPackedRecipeBase.PackedSlotDataV3[] packed = null;
            try
            {
                if (!string.IsNullOrEmpty(saved.recipeString))
                {
                    packed = UMAScanRepairUtility.GetRecipeSlotsForScan(JsonUtility.FromJson<UMAPackedRecipeBase.UMAPackRecipe>(saved.recipeString));
                }
            }
            catch (Exception)
            {
                entry.notFound.Add("its slots (the recipe's data could not be read)");
            }

            for (int i = 0; packed != null && i < packed.Length; i++)
            {
                UMAPackedRecipeBase.PackedSlotDataV3 packedSlot = packed[i];
                if (packedSlot == null) continue;
                if (packedSlot.isPlaceholderSlot)
                {
                    entry.wildcardSlots++;
                    continue;
                }
                if (string.IsNullOrEmpty(packedSlot.id)) continue;
                if (!slotsByName.TryGetValue(packedSlot.id, out SlotDataAsset slotAsset)) slotAsset = FromLibrary<SlotDataAsset>(packedSlot.id);
                if (slotAsset == null)
                {
                    entry.notFound.Add("slot '" + packedSlot.id + "'");
                    continue;
                }

                var slot = new RecipeBuilderSlot { id = nextId++, slot = slotAsset };
                // A slot can share the overlays of an earlier slot instead of listing its own.
                UMAPackedRecipeBase.PackedOverlayDataV3[] packedOverlays = packedSlot.overlays;
                int source = packedSlot.copyIdx;
                for (int hops = 0; source >= 0 && source < packed.Length && packed[source] != null && hops < packed.Length; hops++)
                {
                    packedOverlays = packed[source].overlays;
                    source = packed[source].copyIdx;
                }
                for (int o = 0; packedOverlays != null && o < packedOverlays.Length; o++)
                {
                    UMAPackedRecipeBase.PackedOverlayDataV3 packedOverlay = packedOverlays[o];
                    if (packedOverlay == null || string.IsNullOrEmpty(packedOverlay.id)) continue;
                    if (!overlaysByName.TryGetValue(packedOverlay.id, out OverlayDataAsset overlay)) overlay = FromLibrary<OverlayDataAsset>(packedOverlay.id);
                    if (overlay == null) entry.notFound.Add("overlay '" + packedOverlay.id + "' (on slot '" + packedSlot.id + "')");
                    else if (!slot.overlays.Contains(overlay)) slot.overlays.Add(overlay);
                }
                entry.slots.Add(slot);
            }

            entry.savedContent = Content(entry);
            entry.savedName = entry.name;
            return entry;
        }

        // An asset the Global Library has under that name. Loaded through the AssetDatabase, so the library's
        // cached references are not changed.
        private static T FromLibrary<T>(string name) where T : UnityEngine.Object
        {
            try
            {
                UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
                if (indexer == null || !indexer.HasAsset<T>(name)) return null;
                AssetItem item = indexer.GetAssetItem<T>(name);
                if (item == null || string.IsNullOrEmpty(item._Guid)) return null;
                string path = AssetDatabase.GUIDToAssetPath(item._Guid);
                return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// The slots of a recipe with their overlays, by name, in order. Two recipes with the same text hold
        /// the same slots and overlays. Colours, tags and the like are not part of it.
        /// </summary>
        public static string Content(RecipeBuilderRecipe recipe)
        {
            var sb = new StringBuilder();
            if (recipe == null) return sb.ToString();
            foreach (RecipeBuilderSlot slot in recipe.slots)
            {
                if (slot.slot == null) continue;
                sb.Append(SlotName(slot.slot));
                foreach (OverlayDataAsset overlay in slot.overlays)
                {
                    if (overlay != null) sb.Append('\t').Append(OverlayName(overlay));
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>Plans one recipe per slot, each with the overlays whose names fit it best.</summary>
        public void Build(IList<SlotDataAsset> slots, IList<OverlayDataAsset> overlays)
        {
            SetAssets(slots, overlays);

            List<List<OverlayDataAsset>> matches = MatchOverlays(allSlots, allOverlays);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < allSlots.Count; i++)
            {
                RecipeBuilderRecipe recipe = NewRecipeFor(allSlots[i], usedNames);
                recipe.slots[0].overlays.AddRange(matches[i]);
                recipes.Add(recipe);
            }
        }

        /// <summary>
        /// The overlays for each slot, by name (see <see cref="UMARecipeBuilderNames.Score"/>). An overlay goes
        /// to the slot it fits best, and to several when they tie. A slot left without one takes the overlay
        /// that fits it best, if any fits. On each slot the tintable overlays ("... Color") come last.
        /// </summary>
        public static List<List<OverlayDataAsset>> MatchOverlays(IList<SlotDataAsset> slots, IList<OverlayDataAsset> overlays)
        {
            var slotTokens = new List<List<string>>();
            foreach (SlotDataAsset slot in slots) slotTokens.Add(UMARecipeBuilderNames.Tokens(SlotName(slot)));
            var weights = new UMARecipeBuilderNames.WordWeights(slotTokens);

            var overlayTokens = new List<List<string>>();
            var accent = new List<bool>();
            foreach (OverlayDataAsset overlay in overlays)
            {
                overlayTokens.Add(UMARecipeBuilderNames.Tokens(OverlayName(overlay), out bool isAccent));
                accent.Add(isAccent);
            }

            var scores = new float[slots.Count, overlays.Count];
            for (int s = 0; s < slots.Count; s++)
            {
                for (int o = 0; o < overlays.Count; o++)
                {
                    scores[s, o] = UMARecipeBuilderNames.Score(slotTokens[s], overlayTokens[o], weights);
                }
            }

            var chosen = new List<List<int>>();
            for (int s = 0; s < slots.Count; s++) chosen.Add(new List<int>());

            for (int o = 0; o < overlays.Count; o++)
            {
                float best = 0f;
                for (int s = 0; s < slots.Count; s++) best = Mathf.Max(best, scores[s, o]);
                if (best < UMARecipeBuilderNames.MatchThreshold) continue;
                for (int s = 0; s < slots.Count; s++)
                {
                    if (scores[s, o] >= best - UMARecipeBuilderNames.TieMargin) chosen[s].Add(o);
                }
            }

            for (int s = 0; s < slots.Count; s++)
            {
                if (chosen[s].Count > 0) continue;
                int bestOverlay = -1;
                float best = UMARecipeBuilderNames.MatchThreshold;
                for (int o = 0; o < overlays.Count; o++)
                {
                    if (scores[s, o] >= best && (bestOverlay < 0 || scores[s, o] > best))
                    {
                        best = scores[s, o];
                        bestOverlay = o;
                    }
                }
                if (bestOverlay >= 0) chosen[s].Add(bestOverlay);
            }

            var result = new List<List<OverlayDataAsset>>();
            for (int s = 0; s < slots.Count; s++)
            {
                int slotIndex = s;
                List<int> list = chosen[s];
                // Plain overlays first, best fit lowest; tintable ones on top. List.Sort is not stable, so
                // the overlay's own position settles ties.
                list.Sort((a, b) =>
                {
                    if (accent[a] != accent[b]) return accent[a] ? 1 : -1;
                    int byScore = scores[slotIndex, b].CompareTo(scores[slotIndex, a]);
                    return byScore != 0 ? byScore : a.CompareTo(b);
                });
                var assets = new List<OverlayDataAsset>();
                foreach (int o in list) assets.Add(overlays[o]);
                result.Add(assets);
            }
            return result;
        }

        private RecipeBuilderRecipe NewRecipeFor(SlotDataAsset slot, HashSet<string> usedNames)
        {
            string slotName = SlotName(slot);
            var recipe = new RecipeBuilderRecipe
            {
                id = nextId++,
                name = UniqueName(UMARecipeBuilderNames.RecipeName(slotName), usedNames),
                races = Races.RacesFor(GuessGender(slot)),
            };
            recipe.wardrobeSlot = UMARecipeBuilderNames.GuessWardrobeSlot(slotName, Races.WardrobeSlotsFor(recipe.races));
            recipe.slots.Add(new RecipeBuilderSlot { id = nextId++, slot = slot });
            return recipe;
        }

        /// <summary>The body a slot was made for, from its name, or failing that from the folders it is in.</summary>
        public static RecipeBuilderGender GuessGender(SlotDataAsset slot)
        {
            RecipeBuilderGender gender = UMARecipeBuilderNames.GuessGender(SlotName(slot));
            if (gender != RecipeBuilderGender.Unknown || slot == null) return gender;
            string path = AssetDatabase.GetAssetPath(slot);
            if (string.IsNullOrEmpty(path)) return gender;
            string[] parts = path.Split('/');
            for (int i = parts.Length - 2; i >= 1 && gender == RecipeBuilderGender.Unknown; i--)
            {
                gender = UMARecipeBuilderNames.GuessGender(parts[i]);
            }
            return gender;
        }

        private static string UniqueName(string name, HashSet<string> usedNames)
        {
            string unique = name;
            for (int n = 2; !usedNames.Add(unique); n++) unique = name + " " + n;
            return unique;
        }

        private HashSet<string> UsedNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RecipeBuilderRecipe recipe in recipes) names.Add(recipe.name);
            return names;
        }

        // --- lookups -----------------------------------------------------------------------------------

        public RecipeBuilderRecipe FindRecipe(int id)
        {
            foreach (RecipeBuilderRecipe recipe in recipes) if (recipe.id == id) return recipe;
            return null;
        }

        public RecipeBuilderSlot FindSlot(int id)
        {
            foreach (RecipeBuilderRecipe recipe in recipes)
                foreach (RecipeBuilderSlot slot in recipe.slots)
                    if (slot.id == id) return slot;
            return null;
        }

        public RecipeBuilderRecipe RecipeOf(RecipeBuilderSlot slot)
        {
            foreach (RecipeBuilderRecipe recipe in recipes) if (recipe.slots.Contains(slot)) return recipe;
            return null;
        }

        /// <summary>The UMA Material a recipe's slots are to get: its own, else the plan's. Null leaves their materials alone.</summary>
        public UMAMaterial MaterialFor(RecipeBuilderRecipe recipe)
        {
            return recipe != null && recipe.material != null ? recipe.material : material;
        }

        /// <summary>
        /// The overlay assets that would get another UMA Material if every recipe were processed, each with
        /// that material. An overlay that is in two recipes with different materials gets the material of the
        /// recipe that comes first; <see cref="Issues"/> reports it on both.
        /// </summary>
        /// <param name="only">The recipes to look at (a Process of part of the list), or null for all of them.</param>
        public List<KeyValuePair<OverlayDataAsset, UMAMaterial>> MaterialChanges(ICollection<RecipeBuilderRecipe> only = null)
        {
            var changes = new List<KeyValuePair<OverlayDataAsset, UMAMaterial>>();
            var seen = new HashSet<OverlayDataAsset>();
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                if (only == null || only.Contains(recipe)) MaterialChanges(recipe, seen, changes);
            }
            return changes;
        }

        private void MaterialChanges(RecipeBuilderRecipe recipe, HashSet<OverlayDataAsset> seen, List<KeyValuePair<OverlayDataAsset, UMAMaterial>> changes)
        {
            UMAMaterial target = MaterialFor(recipe);
            if (target == null) return;
            foreach (RecipeBuilderSlot slot in recipe.slots)
            {
                foreach (OverlayDataAsset overlay in slot.overlays)
                {
                    if (overlay != null && seen.Add(overlay) && overlay.material != target)
                    {
                        changes.Add(new KeyValuePair<OverlayDataAsset, UMAMaterial>(overlay, target));
                    }
                }
            }
        }

        /// <summary>The UMA Material a slot has now: that of its first overlay.</summary>
        public static UMAMaterial CurrentMaterial(RecipeBuilderSlot slot)
        {
            return slot != null && slot.overlays.Count > 0 && slot.overlays[0] != null ? slot.overlays[0].material : null;
        }

        /// <summary>Slots from the folder that are in no recipe.</summary>
        public List<SlotDataAsset> UnusedSlots()
        {
            var unused = new List<SlotDataAsset>();
            foreach (SlotDataAsset slot in allSlots)
            {
                if (slot == null) continue;
                bool used = false;
                foreach (RecipeBuilderRecipe recipe in recipes)
                {
                    if (recipe.slots.Exists(s => s.slot == slot)) { used = true; break; }
                }
                if (!used) unused.Add(slot);
            }
            return unused;
        }

        /// <summary>Overlays from the folder that are on no slot.</summary>
        public List<OverlayDataAsset> UnusedOverlays()
        {
            var unused = new List<OverlayDataAsset>();
            foreach (OverlayDataAsset overlay in allOverlays)
            {
                if (overlay == null) continue;
                bool used = false;
                foreach (RecipeBuilderRecipe recipe in recipes)
                {
                    if (recipe.slots.Exists(s => s.overlays.Contains(overlay))) { used = true; break; }
                }
                if (!used) unused.Add(overlay);
            }
            return unused;
        }

        // --- editing -----------------------------------------------------------------------------------

        /// <summary>
        /// Merges recipes into one: <paramref name="into"/> when it is one of them, otherwise the first of
        /// them in list order. Its name is kept, the slots of the others are added after its own, and the
        /// races are combined. A wardrobe slot of "None" is taken from the first recipe that has one.
        /// </summary>
        /// <returns>The merged recipe, or null when fewer than two of the plan's recipes were given.</returns>
        public RecipeBuilderRecipe Merge(IEnumerable<RecipeBuilderRecipe> toMerge, RecipeBuilderRecipe into = null)
        {
            var ordered = new List<RecipeBuilderRecipe>();
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                foreach (RecipeBuilderRecipe candidate in toMerge)
                {
                    if (candidate == recipe && !ordered.Contains(recipe)) ordered.Add(recipe);
                }
            }
            if (ordered.Count < 2) return null;
            if (into != null && ordered.Remove(into)) ordered.Insert(0, into);

            RecipeBuilderRecipe target = ordered[0];
            for (int i = 1; i < ordered.Count; i++)
            {
                RecipeBuilderRecipe other = ordered[i];
                target.slots.AddRange(other.slots);
                foreach (string race in other.races) if (!target.races.Contains(race)) target.races.Add(race);
                if (IsNone(target.wardrobeSlot) && !IsNone(other.wardrobeSlot)) target.wardrobeSlot = other.wardrobeSlot;
                other.slots.Clear();
                recipes.Remove(other);
            }
            return target;
        }

        /// <summary>
        /// Moves a slot, with its overlays, to another recipe, or to a new recipe of its own when
        /// <paramref name="target"/> is null. A recipe left without slots is removed.
        /// </summary>
        /// <param name="index">Position among the target's slots; -1 adds it last.</param>
        /// <returns>The recipe the slot is in afterwards.</returns>
        public RecipeBuilderRecipe MoveSlot(RecipeBuilderSlot slot, RecipeBuilderRecipe target, int index = -1)
        {
            if (slot == null) return null;
            RecipeBuilderRecipe source = RecipeOf(slot);
            if (source == null) return null;

            if (target == null)
            {
                if (source.slots.Count == 1) return source; // already alone
                source.slots.Remove(slot);
                ForgetMissingOn(source, slot);
                target = NewRecipeFor(slot.slot, UsedNames());
                target.slots[0] = slot;
                recipes.Insert(recipes.IndexOf(source) + 1, target);
                return target;
            }

            if (source == target)
            {
                int from = source.slots.IndexOf(slot);
                if (index < 0) index = source.slots.Count;
                if (index > from) index--;
                source.slots.RemoveAt(from);
                source.slots.Insert(Mathf.Clamp(index, 0, source.slots.Count), slot);
                return source;
            }

            source.slots.Remove(slot);
            ForgetMissingOn(source, slot);
            if (index < 0 || index > target.slots.Count) index = target.slots.Count;
            target.slots.Insert(index, slot);
            if (source.slots.Count == 0) recipes.Remove(source);
            return target;
        }

        /// <summary>
        /// Adds a slot that is in no recipe (see <see cref="UnusedSlots"/>) to a recipe, or to a new recipe
        /// when <paramref name="target"/> is null. A new recipe's slot gets the overlays that fit its name.
        /// </summary>
        public RecipeBuilderSlot AddSlot(SlotDataAsset slotAsset, RecipeBuilderRecipe target, int index = -1)
        {
            if (slotAsset == null) return null;
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                RecipeBuilderSlot existing = recipe.slots.Find(s => s.slot == slotAsset);
                if (existing != null)
                {
                    MoveSlot(existing, target, index);
                    return existing;
                }
            }

            var entry = new RecipeBuilderSlot { id = nextId++, slot = slotAsset };
            int slotIndex = allSlots.IndexOf(slotAsset);
            if (slotIndex >= 0) entry.overlays.AddRange(MatchOverlays(allSlots, allOverlays)[slotIndex]);
            if (target == null)
            {
                target = NewRecipeFor(slotAsset, UsedNames());
                target.slots[0] = entry;
                recipes.Add(target);
            }
            else
            {
                if (index < 0 || index > target.slots.Count) index = target.slots.Count;
                target.slots.Insert(index, entry);
            }
            return entry;
        }

        /// <summary>Takes a slot out of its recipe; it stays available under the unused slots. An empty recipe is removed.</summary>
        public void RemoveSlot(RecipeBuilderSlot slot)
        {
            RecipeBuilderRecipe recipe = RecipeOf(slot);
            if (recipe == null) return;
            recipe.slots.Remove(slot);
            ForgetMissingOn(recipe, slot);
            if (recipe.slots.Count == 0) recipes.Remove(recipe);
        }

        // A slot that left a recipe takes the "overlay not found (on slot ...)" notes about it along: the recipe
        // no longer has the slot the missing overlay was on, so there is nothing left to warn about.
        private static void ForgetMissingOn(RecipeBuilderRecipe recipe, RecipeBuilderSlot slot)
        {
            if (recipe == null || slot == null || slot.slot == null || recipe.notFound.Count == 0) return;
            if (recipe.slots.Exists(other => other.slot == slot.slot)) return;
            string ending = "(on slot '" + slot.slot.slotName + "')";
            recipe.notFound.RemoveAll(note => note.EndsWith(ending, StringComparison.Ordinal));
        }

        /// <summary>Takes a recipe out of the plan. Its slots stay available under the unused slots.</summary>
        public void RemoveRecipe(RecipeBuilderRecipe recipe)
        {
            recipes.Remove(recipe);
        }

        /// <summary>Puts an overlay on a slot. An overlay already on the slot is moved to the new position.</summary>
        /// <param name="index">Position among the slot's overlays (0 is the bottom); -1 puts it on top.</param>
        public void AddOverlay(RecipeBuilderSlot slot, OverlayDataAsset overlay, int index = -1)
        {
            if (slot == null || overlay == null) return;
            int existing = slot.overlays.IndexOf(overlay);
            if (existing >= 0)
            {
                if (index < 0) index = slot.overlays.Count;
                if (index > existing) index--;
                slot.overlays.RemoveAt(existing);
            }
            if (index < 0 || index > slot.overlays.Count) index = slot.overlays.Count;
            slot.overlays.Insert(index, overlay);
        }

        public void RemoveOverlay(RecipeBuilderSlot slot, OverlayDataAsset overlay)
        {
            if (slot == null) return;
            slot.overlays.Remove(overlay);
            slot.ClearTestColor(overlay);
        }

        /// <summary>Moves an overlay from one slot to another, or within one slot. Its test colour goes with it.</summary>
        public void MoveOverlay(RecipeBuilderSlot from, OverlayDataAsset overlay, RecipeBuilderSlot to, int index = -1)
        {
            if (to == null || overlay == null) return;
            if (from != null && from != to)
            {
                from.overlays.Remove(overlay);
                if (from.TryGetTestColor(overlay, out Color color)) to.SetTestColor(overlay, color);
                from.ClearTestColor(overlay);
            }
            AddOverlay(to, overlay, index);
        }

        /// <summary>Renames a recipe. The name is trimmed, cleaned of characters a file cannot have, and kept unique.</summary>
        public void Rename(RecipeBuilderRecipe recipe, string name)
        {
            if (recipe == null) return;
            name = SafeFileName((name ?? string.Empty).Trim());
            if (name.Length == 0 || name == recipe.name) return;
            HashSet<string> used = UsedNames();
            used.Remove(recipe.name);
            recipe.name = UniqueName(name, used);
        }

        /// <summary>Turns a compatible race on or off for a recipe.</summary>
        public static void SetRace(RecipeBuilderRecipe recipe, string raceName, bool compatible)
        {
            if (recipe == null || string.IsNullOrEmpty(raceName)) return;
            bool has = recipe.races.Contains(raceName);
            if (compatible && !has) recipe.races.Add(raceName);
            if (!compatible && has) recipe.races.Remove(raceName);
            // Chosen by hand: it is wanted after all.
            if (compatible && recipe.declinedRaces != null) recipe.declinedRaces.Remove(raceName);
        }

        /// <summary>
        /// The slots a recipe hides, by slot name (while it is worn, those slots of the character are left out):
        /// the list set here (<see cref="SetHidden"/>), or else the saved recipe's own. A copy.
        /// </summary>
        public static List<string> Hides(RecipeBuilderRecipe recipe)
        {
            if (recipe == null) return new List<string>();
            if (recipe.ownHides) return new List<string>(recipe.hides ?? new List<string>());
            return recipe.asset != null && recipe.asset.Hides != null ? new List<string>(recipe.asset.Hides) : new List<string>();
        }

        /// <summary>The tags a recipe hides (every slot that has the tag is left out): the list set here (<see cref="SetHideTag"/>), or else the saved recipe's own. A copy.</summary>
        public static List<string> HideTags(RecipeBuilderRecipe recipe)
        {
            if (recipe == null) return new List<string>();
            if (recipe.ownHideTags) return new List<string>(recipe.hideTags ?? new List<string>());
            return recipe.asset != null && recipe.asset.HideTags != null ? new List<string>(recipe.asset.HideTags) : new List<string>();
        }

        /// <summary>
        /// True when a recipe has a saved asset: what it suppresses and hides is then written to that asset as
        /// soon as it is changed (<see cref="SaveOwnLists"/>), and not kept for Process.
        /// </summary>
        public static bool IsSaved(RecipeBuilderRecipe recipe)
        {
            return recipe != null && recipe.asset != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(recipe.asset));
        }

        /// <summary>
        /// Writes what was set here for a saved recipe (the slots and tags it hides, the wardrobe slots it
        /// suppresses, and the ones kept off it) to its asset and saves the asset, so the choice does not depend on
        /// the list: a rescan reads the folder afresh and would drop it. The lists then count as the recipe's own
        /// again. A recipe that is not saved yet keeps them with the list, for Process. Returns true when the
        /// asset was written.
        /// </summary>
        public static bool SaveOwnLists(RecipeBuilderRecipe recipe)
        {
            if (!IsSaved(recipe)) return false;
            UMAWardrobeRecipe asset = recipe.asset;
            bool changed = false;
            if (recipe.ownHides)
            {
                var hides = recipe.hides ?? new List<string>();
                if (!SameNames(asset.Hides ?? new List<string>(), hides))
                {
                    asset.Hides = new List<string>(hides);
                    changed = true;
                }
                recipe.ownHides = false;
                recipe.hides = new List<string>();
            }
            if (recipe.ownHideTags)
            {
                var tags = recipe.hideTags ?? new List<string>();
                if (!SameNames(asset.HideTags ?? new List<string>(), tags))
                {
                    asset.HideTags = new List<string>(tags);
                    changed = true;
                }
                recipe.ownHideTags = false;
                recipe.hideTags = new List<string>();
            }
            if (recipe.ownSuppresses)
            {
                var suppresses = recipe.suppresses ?? new List<string>();
                if (!SameNames(asset.suppressWardrobeSlots ?? new List<string>(), suppresses))
                {
                    asset.suppressWardrobeSlots = new List<string>(suppresses);
                    changed = true;
                }
                recipe.ownSuppresses = false;
                recipe.suppresses = new List<string>();
            }
            var declinedHides = recipe.declinedHides ?? new List<string>();
            if (!SameNames(asset.declinedHides ?? new List<string>(), declinedHides))
            {
                asset.declinedHides = new List<string>(declinedHides);
                changed = true;
            }
            var declinedSlots = recipe.declinedSuppresses ?? new List<string>();
            if (!SameNames(asset.declinedSuppressSlots ?? new List<string>(), declinedSlots))
            {
                asset.declinedSuppressSlots = new List<string>(declinedSlots);
                changed = true;
            }
            if (!changed) return false;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            return true;
        }

        /// <summary>
        /// Makes a recipe hide a slot, or not. A saved recipe is written at once (<see cref="SaveOwnLists"/>); for
        /// a new one it is kept with the list and Process writes it. Returns true when the list changed.
        /// </summary>
        public static bool SetHidden(RecipeBuilderRecipe recipe, string slotName, bool hidden)
        {
            if (recipe == null || string.IsNullOrEmpty(slotName)) return false;
            List<string> list = Hides(recipe);
            bool has = list.Contains(slotName);
            if (has == hidden) return false;
            if (hidden) list.Add(slotName);
            else list.RemoveAll(s => s == slotName);
            recipe.hides = list;
            recipe.ownHides = true;
            // Chosen by hand: it is wanted after all.
            if (hidden && recipe.declinedHides != null) recipe.declinedHides.Remove(slotName);
            SaveOwnLists(recipe);
            return true;
        }

        /// <summary>Makes a recipe hide every slot with a tag, or not. Saved like <see cref="SetHidden"/>. Returns true when the list changed.</summary>
        public static bool SetHideTag(RecipeBuilderRecipe recipe, string tag, bool hidden)
        {
            if (recipe == null || string.IsNullOrEmpty(tag)) return false;
            List<string> list = HideTags(recipe);
            bool has = list.Contains(tag);
            if (has == hidden) return false;
            if (hidden) list.Add(tag);
            else list.RemoveAll(s => s == tag);
            recipe.hideTags = list;
            recipe.ownHideTags = true;
            SaveOwnLists(recipe);
            return true;
        }

        /// <summary>
        /// Keeps a slot Process would add to a recipe's hides off it (<paramref name="declined"/>), or lets it be
        /// added again. A saved recipe gets the same list (<see cref="UMATextRecipe.declinedHides"/>) and is saved.
        /// Returns true when the list changed.
        /// </summary>
        public static bool SetDeclinedHide(RecipeBuilderRecipe recipe, string slotName, bool declined)
        {
            if (recipe == null || string.IsNullOrEmpty(slotName)) return false;
            if (recipe.declinedHides == null) recipe.declinedHides = new List<string>();
            bool has = recipe.declinedHides.Contains(slotName);
            if (has == declined) return false;
            if (declined) recipe.declinedHides.Add(slotName);
            else recipe.declinedHides.Remove(slotName);

            UMAWardrobeRecipe asset = recipe.asset;
            if (asset != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(asset)))
            {
                asset.declinedHides = new List<string>(recipe.declinedHides);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
            return true;
        }

        // The slots a recipe hides, for planning: the list set here for the entry's own asset (or without one), else the asset's.
        private static List<string> HiddenOn(RecipeBuilderRecipe entry, UMAWardrobeRecipe asset)
        {
            if (asset == null || (asset == entry.asset && entry.ownHides)) return Hides(entry);
            return asset.Hides != null ? new List<string>(asset.Hides) : new List<string>();
        }

        /// <summary>
        /// The wardrobe slots a recipe suppresses (while it is worn, the recipes in those slots are taken off): the
        /// list set here (<see cref="SetSuppressed"/>), or else the saved recipe's own. A copy.
        /// </summary>
        public static List<string> Suppresses(RecipeBuilderRecipe recipe)
        {
            if (recipe == null) return new List<string>();
            if (recipe.ownSuppresses) return new List<string>(recipe.suppresses ?? new List<string>());
            return recipe.asset != null && recipe.asset.suppressWardrobeSlots != null ? new List<string>(recipe.asset.suppressWardrobeSlots) : new List<string>();
        }

        /// <summary>
        /// Makes a recipe suppress a wardrobe slot, or not. A saved recipe is written at once
        /// (<see cref="SaveOwnLists"/>); for a new one it is kept with the list and Process writes it.
        /// Returns true when the list changed.
        /// </summary>
        public static bool SetSuppressed(RecipeBuilderRecipe recipe, string wardrobeSlot, bool suppressed)
        {
            if (recipe == null || IsNone(wardrobeSlot)) return false;
            List<string> list = Suppresses(recipe);
            bool has = list.Contains(wardrobeSlot);
            if (has == suppressed) return false;
            if (suppressed) list.Add(wardrobeSlot);
            else list.RemoveAll(s => s == wardrobeSlot);
            recipe.suppresses = list;
            recipe.ownSuppresses = true;
            // Chosen by hand: it is wanted after all.
            if (suppressed && recipe.declinedSuppresses != null) recipe.declinedSuppresses.Remove(wardrobeSlot);
            SaveOwnLists(recipe);
            return true;
        }

        /// <summary>
        /// Keeps a wardrobe slot Process would add to what a recipe suppresses off it (<paramref name="declined"/>),
        /// or lets it be added again. A saved recipe gets the same list
        /// (<see cref="UMATextRecipe.declinedSuppressSlots"/>) and is saved, so the Global Library does not add the
        /// slot either. Returns true when the list changed.
        /// </summary>
        public static bool SetDeclinedSuppress(RecipeBuilderRecipe recipe, string wardrobeSlot, bool declined)
        {
            if (recipe == null || string.IsNullOrEmpty(wardrobeSlot)) return false;
            if (recipe.declinedSuppresses == null) recipe.declinedSuppresses = new List<string>();
            bool has = recipe.declinedSuppresses.Contains(wardrobeSlot);
            if (has == declined) return false;
            if (declined) recipe.declinedSuppresses.Add(wardrobeSlot);
            else recipe.declinedSuppresses.Remove(wardrobeSlot);

            UMAWardrobeRecipe asset = recipe.asset;
            if (asset != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(asset)))
            {
                asset.declinedSuppressSlots = new List<string>(recipe.declinedSuppresses);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
            return true;
        }

        /// <summary>Makes a recipe suppress nothing. Saved like <see cref="SetSuppressed"/>. Returns true when the list changed.</summary>
        public static bool ClearSuppressed(RecipeBuilderRecipe recipe)
        {
            if (recipe == null || Suppresses(recipe).Count == 0) return false;
            recipe.suppresses = new List<string>();
            recipe.ownSuppresses = true;
            SaveOwnLists(recipe);
            return true;
        }

        /// <summary>
        /// Keeps a race Process would add off a recipe (<paramref name="declined"/>), or lets it be added again.
        /// A saved recipe gets the same list (<see cref="UMATextRecipe.declinedRaces"/>) and is saved, so the
        /// Global Library does not add the race either. Returns true when the list changed.
        /// </summary>
        public static bool SetDeclinedRace(RecipeBuilderRecipe recipe, string raceName, bool declined)
        {
            if (recipe == null || string.IsNullOrEmpty(raceName)) return false;
            if (recipe.declinedRaces == null) recipe.declinedRaces = new List<string>();
            bool has = recipe.declinedRaces.Contains(raceName);
            if (has == declined) return false;
            if (declined) recipe.declinedRaces.Add(raceName);
            else recipe.declinedRaces.Remove(raceName);

            UMAWardrobeRecipe asset = recipe.asset;
            if (asset != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(asset)))
            {
                asset.declinedRaces = new List<string>(recipe.declinedRaces);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
            return true;
        }

        private static bool IsDeclined(RecipeBuilderRecipe entry, string raceName)
        {
            return entry.declinedRaces != null && entry.declinedRaces.Contains(raceName);
        }

        public static bool IsNone(string wardrobeSlot)
        {
            return string.IsNullOrEmpty(wardrobeSlot) || wardrobeSlot == "None";
        }

        public static string SafeFileName(string name)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
            return name;
        }

        // --- checks ------------------------------------------------------------------------------------

        /// <summary>What is wrong or unusual about a planned recipe, one line each. Empty when it is ready.</summary>
        public List<string> Issues(RecipeBuilderRecipe recipe)
        {
            var issues = new List<string>();
            if (recipe == null) return issues;
            if (IsNone(recipe.wardrobeSlot)) issues.Add("No wardrobe slot: an avatar cannot wear it until one is chosen.");
            if (recipe.slots.Count == 0 && !OnlyWildcardSlots(recipe)) issues.Add("No slots.");
            if (recipe.notFound.Count > 0)
            {
                issues.Add("Not found in the folder or the Global Library: " + string.Join(", ", recipe.notFound) +
                           ". The saved recipe keeps them as long as its slots and overlays are not changed here.");
            }

            UMAMaterial target = MaterialFor(recipe);
            int channels = target != null && target.channels != null ? target.channels.Length : 0;
            var checkedOverlays = new HashSet<OverlayDataAsset>();
            foreach (RecipeBuilderSlot slot in recipe.slots)
            {
                if (slot.slot == null)
                {
                    issues.Add("A slot asset is missing.");
                    continue;
                }
                if (slot.overlays.Count == 0)
                {
                    issues.Add("Slot '" + SlotName(slot.slot) + "' has no overlay.");
                    continue;
                }

                if (target != null)
                {
                    // Every overlay of the slot gets the new material, so they cannot differ; what can go
                    // wrong is an overlay with too few or too many textures for it.
                    foreach (OverlayDataAsset overlay in slot.overlays)
                    {
                        if (overlay == null || !checkedOverlays.Add(overlay)) continue;
                        if (overlay.textureCount != channels)
                        {
                            issues.Add("Overlay '" + OverlayName(overlay) + "' has " + overlay.textureCount + (overlay.textureCount == 1 ? " texture" : " textures") +
                                       ", but UMA Material '" + target.name + "' has " + channels + (channels == 1 ? " channel" : " channels") +
                                       ". A character cannot be built with it until they match.");
                        }
                        RecipeBuilderRecipe other = OtherRecipeWith(overlay, recipe, target);
                        if (other != null)
                        {
                            UMAMaterial theirs = MaterialFor(other);
                            issues.Add("Overlay '" + OverlayName(overlay) + "' is also in '" + other.name + "', which " +
                                       (theirs != null ? "gets UMA Material '" + theirs.name + "'" : "keeps its UMA Material") +
                                       ". An overlay has one UMA Material, so both recipes get the same.");
                        }
                    }
                    continue;
                }

                UMAMaterial material = slot.overlays[0] != null ? slot.overlays[0].material : null;
                for (int i = 1; i < slot.overlays.Count; i++)
                {
                    OverlayDataAsset overlay = slot.overlays[i];
                    if (overlay != null && overlay.material != material)
                    {
                        issues.Add("Slot '" + SlotName(slot.slot) + "': overlay '" + OverlayName(overlay) + "' uses another UMA Material (" +
                                   (overlay.material != null ? overlay.material.name : "none") + ") than the first overlay (" +
                                   (material != null ? material.name : "none") + ").");
                    }
                }
            }
            return issues;
        }

        /// <summary>
        /// A saved recipe that has wildcard slots and no other: it adds overlays to slots of other recipes.
        /// Wildcard slots have no slot asset and are not shown, so the recipe has no slots in the list. It is
        /// complete as it is: Process keeps its slots and writes only what was changed here.
        /// </summary>
        public static bool OnlyWildcardSlots(RecipeBuilderRecipe recipe)
        {
            return recipe != null && recipe.asset != null && recipe.slots.Count == 0 && recipe.wildcardSlots > 0 && recipe.notFound.Count == 0;
        }

        // --- races only their own body can wear --------------------------------------------------------

        /// <summary>
        /// The UMA 2 race a recipe's slots were built for, when the recipe lists no race the UMA 2 and UMA 3 bodies can
        /// wear it on: each of its races is missing from the Global Library (content for a race this project does not
        /// have) or has a body of its own on that UMA 2 race's rig (<see cref="OwnBodyRaces"/>, such as HumanFemale2,
        /// the athletic UMA Human 2 race). It is the one UMA 2 race (<see cref="IRecipeBuilderRaces.LegacyRaces"/>)
        /// whose rig every slot of the recipe matches (<see cref="IRecipeBuilderLegacyBodies.BuiltFor"/>). Null when the
        /// recipe lists a UMA 2 race already, lists another race the library has, lists none (it is for any race), has
        /// no slot, and when no rig or more than one fits.
        /// </summary>
        public string LegacyRaceToAdd(RecipeBuilderRecipe entry)
        {
            if (entry == null) return null;
            List<string> legacyRaces = Races.LegacyRaces();
            bool named = false;
            var known = new List<string>();
            foreach (string race in entry.races)
            {
                if (string.IsNullOrEmpty(race)) continue;
                if (legacyRaces.Contains(race)) return null; // it has a UMA 2 race already
                named = true;
                RaceData data = Races.Find(race);
                if (data == null) continue;
                if (!data.GetCrossCompatibleRaces().Exists(legacyRaces.Contains)) return null; // its own race can wear UMA 2 or UMA 3 content
                known.Add(race);
            }
            if (!named) return null;

            var slots = new List<SlotDataAsset>();
            foreach (RecipeBuilderSlot slot in entry.slots)
            {
                if (slot.slot != null) slots.Add(slot.slot);
            }
            if (slots.Count == 0) return null;

            string builtFor = null;
            foreach (string legacy in legacyRaces)
            {
                if (string.IsNullOrEmpty(legacy) || !slots.TrueForAll(s => LegacyBodies.BuiltFor(s, legacy))) continue;
                if (builtFor != null) return null; // more than one rig fits: no guess
                builtFor = legacy;
            }
            if (builtFor == null || !known.TrueForAll(race => HasOwnBody(race, builtFor))) return null;
            return builtFor;
        }

        /// <summary>
        /// The races a recipe lists that have a body of their own on the rig of a UMA 2 race: races in the Global
        /// Library that are cross-compatible with it and whose base recipe has none of its body slots, such as
        /// HumanFemale2 and HumanMale2 (the athletic UMA Human 2 races). A race that wears the UMA 2 race's body, such as
        /// an elf made from it with DNA, is not one: content for it is left as it is.
        /// </summary>
        public List<string> OwnBodyRaces(RecipeBuilderRecipe entry, string legacyRace)
        {
            var races = new List<string>();
            if (entry == null || string.IsNullOrEmpty(legacyRace)) return races;
            foreach (string race in entry.races)
            {
                if (!string.IsNullOrEmpty(race) && !races.Contains(race) && HasOwnBody(race, legacyRace)) races.Add(race);
            }
            return races;
        }

        private bool HasOwnBody(string raceName, string legacyRace)
        {
            RaceData race = Races.Find(raceName);
            if (race == null || !race.GetCrossCompatibleRaces().Contains(legacyRace)) return false;
            List<string> body = LegacyBodies.BodySlots(raceName);
            List<string> legacyBody = LegacyBodies.BodySlots(legacyRace);
            return body.Count > 0 && !body.Exists(slot => ContainsName(legacyBody, slot));
        }

        /// <summary>
        /// The body slots Process adds to the Hides of a recipe that gets a race by <see cref="LegacyRaceToAdd"/>, for
        /// that UMA 2 race and then for each race of <see cref="OwnBodyRaces"/>. A slot it hides that is not a body slot
        /// of the race (<see cref="IRecipeBuilderLegacyBodies.BodySlots"/>) is matched by its last word
        /// (<c>F_Base2_Feet</c>: Feet) to the one body slot whose name ends with that word (<c>FemaleFeet</c>,
        /// <c>F_Base 2.0_Athletic_Feet</c>). A word that ends no body slot, or more than one, adds nothing. The recipe's
        /// own Hides stay. Each pair is the hidden slot and the body slot added for it.
        /// </summary>
        /// <param name="asset">The recipe to look at instead of the entry's own asset (a test copy).</param>
        /// <param name="withDeclined">Also the slots that were removed for the recipe (<see cref="RecipeBuilderRecipe.declinedHides"/>).</param>
        public List<KeyValuePair<string, string>> HidesToAdd(RecipeBuilderRecipe entry, UMAWardrobeRecipe asset = null, bool withDeclined = false)
        {
            var add = new List<KeyValuePair<string, string>>();
            if (entry == null) return add;
            if (asset == null) asset = entry.asset;
            List<string> hiddenNow = HiddenOn(entry, asset);
            if (hiddenNow.Count == 0) return add;
            string legacy = LegacyRaceToAdd(entry);
            if (legacy == null || IsDeclined(entry, legacy)) return add;
            var races = new List<string> { legacy };
            races.AddRange(OwnBodyRaces(entry, legacy));

            foreach (string race in races)
            {
                List<string> body = LegacyBodies.BodySlots(race);
                if (body == null || body.Count == 0) continue;
                foreach (string hidden in hiddenNow)
                {
                    if (string.IsNullOrEmpty(hidden) || ContainsName(body, hidden)) continue;
                    string part = LastWord(hidden);
                    if (part.Length < 3) continue;
                    string match = null;
                    int count = 0;
                    foreach (string slot in body)
                    {
                        if (string.IsNullOrEmpty(slot) || !slot.EndsWith(part, StringComparison.OrdinalIgnoreCase)) continue;
                        match = slot;
                        count++;
                    }
                    if (count != 1 || ContainsName(hiddenNow, match) || add.Exists(pair => pair.Value == match)) continue;
                    if (!withDeclined && entry.declinedHides != null && entry.declinedHides.Contains(match)) continue;
                    add.Add(new KeyValuePair<string, string>(hidden, match));
                }
            }
            return add;
        }

        /// <summary>Adds the body slots of <see cref="HidesToAdd"/> to a recipe's Hides. Returns the pairs added. Does not save.</summary>
        public List<KeyValuePair<string, string>> ApplyHides(RecipeBuilderRecipe entry, UMAWardrobeRecipe asset)
        {
            List<KeyValuePair<string, string>> add = HidesToAdd(entry, asset);
            if (add.Count == 0) return add;
            if (asset.Hides == null) asset.Hides = new List<string>();
            foreach (KeyValuePair<string, string> pair in add) asset.Hides.Add(pair.Value);
            return add;
        }

        /// <summary>"FemaleFeet (for F_Base2_Feet)", one per pair.</summary>
        public static string DescribeHides(IEnumerable<KeyValuePair<string, string>> pairs)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, string> pair in pairs) parts.Add(pair.Value + " (for " + pair.Key + ")");
            return string.Join(", ", parts);
        }

        private static bool ContainsName(IList<string> names, string name)
        {
            foreach (string n in names)
            {
                if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // The last word of a slot name: "F_Base2_Feet" -> "Feet", "F_High poly head" -> "head".
        private static string LastWord(string name)
        {
            string[] words = name.Split(new[] { '_', ' ', '-', '.' }, StringSplitOptions.RemoveEmptyEntries);
            return words.Length > 0 ? words[words.Length - 1] : string.Empty;
        }

        // --- UMA 3 race --------------------------------------------------------------------------------

        /// <summary>
        /// The races Process adds to a recipe. First, for a recipe whose races are missing from the Global Library
        /// or have a body of their own, the UMA 2 race its slots were built for (<see cref="LegacyRaceToAdd"/>); this is always
        /// done. Then, with <see cref="addUma3Race"/> on, for each UMA 2 race it is (or becomes) compatible with,
        /// the UMA 3 race that replaces it, when the recipe does not list that one yet. A recipe that puts a slot
        /// on the UMA 2 head gets no UMA 3 race: on a UMA 3 character it would add a second, UMA 2 head.
        /// A race that was removed from this list for the recipe (<see cref="RecipeBuilderRecipe.declinedRaces"/>)
        /// is left out, and so is a race that would only come from it.
        /// </summary>
        /// <param name="withDeclined">Also the races that were removed for the recipe: what the list would be without that.</param>
        public List<string> RacesToAdd(RecipeBuilderRecipe entry, bool withDeclined = false)
        {
            var add = new List<string>();
            if (entry == null || entry.races.Count == 0) return add;
            string builtFor = LegacyRaceToAdd(entry);
            if (builtFor != null && !withDeclined && IsDeclined(entry, builtFor)) builtFor = null;
            if (builtFor != null) add.Add(builtFor);
            if (!addUma3Race || UsesLegacyHead(entry)) return add;
            var from = new List<string>(entry.races);
            if (builtFor != null) from.Add(builtFor);
            foreach (string race in from)
            {
                foreach (string replacement in ReplacementsFor(race))
                {
                    if (!withDeclined && IsDeclined(entry, replacement)) continue;
                    if (!entry.races.Contains(replacement) && !add.Contains(replacement)) add.Add(replacement);
                }
            }
            return add;
        }

        /// <summary>The races that were removed from <see cref="RacesToAdd"/> for a recipe and would be added otherwise.</summary>
        public List<string> RacesDeclined(RecipeBuilderRecipe entry)
        {
            if (entry == null || entry.declinedRaces == null || entry.declinedRaces.Count == 0) return new List<string>();
            return RacesToAdd(entry, true).FindAll(entry.declinedRaces.Contains);
        }

        /// <summary>
        /// The races that replace a UMA 2 race: the UMA 3 race whose Legacy Rig converts its slots
        /// (<see cref="IRecipeBuilderRaces.ReplacementFor"/>), then the races paired with it by hand
        /// (<see cref="racePairs"/>). Empty for a race that nothing replaces.
        /// </summary>
        public List<string> ReplacementsFor(string raceName)
        {
            var replacements = new List<string>();
            if (string.IsNullOrEmpty(raceName)) return replacements;
            string fromRig = Races.ReplacementFor(raceName);
            if (!string.IsNullOrEmpty(fromRig)) replacements.Add(fromRig);
            foreach (RecipeBuilderRacePair pair in racePairs)
            {
                if (pair != null && pair.IsComplete && pair.legacyRace == raceName && !replacements.Contains(pair.newRace)) replacements.Add(pair.newRace);
            }
            return replacements;
        }

        /// <summary>
        /// The races Process takes off a recipe: the retired name of a UMA 2 race (the race's name with
        /// <see cref="RetiredRaceSuffix"/>, such as HumanMaleDCS), when the recipe lists that UMA 2 race too, a
        /// race replaces it (<see cref="ReplacementsFor"/>) and no race has the retired name any more. A recipe
        /// that lists only the retired name keeps it: without it the recipe would be for any race. Empty when
        /// <see cref="removeRetiredRaces"/> is off.
        /// </summary>
        public List<string> RacesToRemove(RecipeBuilderRecipe entry)
        {
            if (!removeRetiredRaces || entry == null) return new List<string>();
            return UMALegacyRecipeLibraryHook.RetiredRacesToRemove(entry.races, legacy => ReplacementsFor(legacy).Count > 0, race => Races.Find(race) != null);
        }

        /// <summary>The races a recipe has after Process: those in the list without <see cref="RacesToRemove"/>, and <see cref="RacesToAdd"/>.</summary>
        public List<string> RacesAfterProcess(RecipeBuilderRecipe entry)
        {
            var races = new List<string>();
            if (entry == null) return races;
            List<string> retired = RacesToRemove(entry);
            foreach (string race in entry.races)
            {
                if (!retired.Contains(race)) races.Add(race);
            }
            races.AddRange(RacesToAdd(entry));
            return races;
        }

        /// <summary>
        /// What stands in the way of a recipe on the race that replaces its UMA 2 race, one line each. These do
        /// not make the recipe incomplete: Process writes it all the same.
        /// <list type="bullet">
        /// <item>The replacing race has no wardrobe slot of the recipe's name (UMA 2's Cape, for example), so the
        /// recipe is not worn there.</item>
        /// <item>The replacing race has no Legacy Rig baked from the UMA 2 race, so the recipe's UMA 2 slots are
        /// not converted to its rig when a character is built.</item>
        /// </list>
        /// Only races the recipe has after Process are looked at, and only races that are known
        /// (<see cref="IRecipeBuilderRaces.Find"/>).
        /// </summary>
        public List<string> Warnings(RecipeBuilderRecipe entry)
        {
            var warnings = new List<string>();
            if (entry == null || entry.races.Count == 0) return warnings;
            List<string> after = RacesAfterProcess(entry);
            var seen = new List<string>();
            foreach (string legacy in after)
            {
                foreach (string replacement in ReplacementsFor(legacy))
                {
                    if (!after.Contains(replacement)) continue;
                    RaceData race = Races.Find(replacement);
                    if (race == null) continue;

                    if (!seen.Contains(replacement))
                    {
                        seen.Add(replacement);
                        if (!IsNone(entry.wardrobeSlot) && race.wardrobeSlots != null && race.wardrobeSlots.Count > 0 && !race.wardrobeSlots.Contains(entry.wardrobeSlot))
                        {
                            warnings.Add("Wardrobe slot '" + entry.wardrobeSlot + "' is not one of " + replacement + "'s wardrobe slots, so the recipe cannot be worn there.");
                        }
                    }

                    if (!ConvertsSlotsOf(race, legacy))
                    {
                        warnings.Add(replacement + " has no Legacy Rig baked from " + legacy + ", so this recipe's UMA 2 slots are not converted to its rig when a character is built.");
                    }
                }
            }
            return warnings;
        }

        /// <summary>
        /// True when a race converts the slots of a UMA 2 race while a character is built: its Legacy Rig, or
        /// when it has none that of a race it is cross-compatible with, was baked from that UMA 2 race.
        /// </summary>
        /// <remarks>
        /// Read from the races' fields and not with <see cref="RaceData.GetLegacyRig(out UMASlotRigConversionProfile)"/>:
        /// asking a race from before the cross-compatibility settings for its cross-compatible races converts
        /// that race and saves the project, which a check must not do.
        /// </remarks>
        public bool ConvertsSlotsOf(RaceData race, string legacyRace)
        {
            if (race == null || string.IsNullOrEmpty(legacyRace)) return false;
            if (race.legacyRig != null) return race.legacyRig.sourceRaceName == legacyRace;
            if (IsFromBeforeCrossCompatibility(race)) return false;
            foreach (string name in race.GetCrossCompatibleRaces())
            {
                RaceData other = Races.Find(name);
                if (other != null && other != race && other.legacyRig != null && other.legacyRig.sourceRaceName == legacyRace) return true;
            }
            return false;
        }

        private static bool IsFromBeforeCrossCompatibility(RaceData race)
        {
#pragma warning disable 618
            return race.backwardsCompatibleWith != null && race.backwardsCompatibleWith.Count > 0;
#pragma warning restore 618
        }

        /// <summary>True when the recipe puts a slot on the UMA 2 head, so it is not worn on a UMA 3 body.</summary>
        public static bool IsOnLegacyHead(RecipeBuilderRecipe entry)
        {
            return entry != null && UsesLegacyHead(entry);
        }

        // --- mesh hides --------------------------------------------------------------------------------

        /// <summary>
        /// The Mesh Hide Assets Process adds to a recipe: those made for the UMA 2 body slots the recipe hides
        /// by name, which hide the same part of the UMA 3 body. They go by the recipe's saved Hides and the
        /// races it has after Process (<see cref="RacesAfterProcess"/>). Empty when <see cref="applyMeshHides"/> is off, for a recipe that hides nothing,
        /// and when it has them already.
        /// </summary>
        /// <param name="asset">The recipe to look at instead of the entry's own asset (a test copy, or a file found under its name).</param>
        /// <param name="withoutMeshHide">Gets the hidden slots for which there is no Mesh Hide Asset.</param>
        public List<MeshHideAsset> MeshHidesToAdd(RecipeBuilderRecipe entry, UMAWardrobeRecipe asset = null, List<string> withoutMeshHide = null)
        {
            if (entry != null && asset == null) asset = entry.asset;
            if (!applyMeshHides || entry == null || asset == null) return new List<MeshHideAsset>();
            // With the body slots Process adds to its Hides for a race that was missing.
            List<string> hidden = HiddenOn(entry, asset);
            if (hidden.Count == 0) return new List<MeshHideAsset>();
            foreach (KeyValuePair<string, string> pair in HidesToAdd(entry, asset))
            {
                if (!hidden.Contains(pair.Value)) hidden.Add(pair.Value);
            }
            List<MeshHideAsset> found = MeshHides.HidesFor(RacesAfterProcess(entry), hidden, UsesLegacyHead(entry), asset.MeshHideAssets, withoutMeshHide) ?? new List<MeshHideAsset>();
            // Not the ones that were removed from the recipe on purpose (a test copy goes by the saved recipe's list).
            UMALegacyRecipeLibraryHook.RemoveDeclined(found, asset.declinedMeshHideSlots);
            if (entry.asset != null && entry.asset != asset) UMALegacyRecipeLibraryHook.RemoveDeclined(found, entry.asset.declinedMeshHideSlots);
            return found;
        }

        /// <summary>Adds <see cref="MeshHidesToAdd"/> to a recipe. Returns how many were added. Does not save.</summary>
        public int ApplyMeshHides(RecipeBuilderRecipe entry, UMAWardrobeRecipe asset)
        {
            List<MeshHideAsset> hides = MeshHidesToAdd(entry, asset);
            if (hides.Count == 0) return 0;
            if (asset.MeshHideAssets == null) asset.MeshHideAssets = new List<MeshHideAsset>();
            asset.MeshHideAssets.AddRange(hides);
            return hides.Count;
        }

        // --- suppressed wardrobe slots ------------------------------------------------------------------

        /// <summary>The UMA 2 wardrobe slot for underwear.</summary>
        public const string UnderwearSlot = UMALegacyRecipeLibraryHook.UnderwearSlot;

        /// <summary>The wardrobe slots UMA 3 races wear underwear in, in place of <see cref="UnderwearSlot"/>.</summary>
        public static readonly string[] UnderlayerSlots = UMALegacyRecipeLibraryHook.UnderlayerSlots;

        /// <summary>
        /// The wardrobe slots Process adds to a recipe's suppressed slots: a recipe that suppresses the UMA 2
        /// <see cref="UnderwearSlot"/> also suppresses <see cref="UnderlayerSlots"/>, so it takes the underwear off a
        /// UMA 3 race too. Empty for a recipe that does not suppress Underwear, and when it suppresses both already.
        /// The same rule as the Global Library hook (<see cref="UMALegacyRecipeLibraryHook.UnderlayersToSuppress"/>).
        /// </summary>
        /// <param name="asset">The recipe to look at instead of the entry's own asset (a test copy, or a file found under its name).</param>
        /// <param name="withDeclined">Also the slots that were removed for the recipe (<see cref="RecipeBuilderRecipe.declinedSuppresses"/>): what the list would be without that.</param>
        public List<string> SuppressionsToAdd(RecipeBuilderRecipe entry, UMAWardrobeRecipe asset = null, bool withDeclined = false)
        {
            if (entry == null) return new List<string>();
            if (asset == null) asset = entry.asset;
            // Without a recipe to look at: what the entry will suppress, which is the list set here when there is one.
            List<string> add = asset == null || (asset == entry.asset && entry.ownSuppresses)
                ? UMALegacyRecipeLibraryHook.UnderlayersToSuppress(Suppresses(entry))
                : UMALegacyRecipeLibraryHook.UnderlayersToSuppress(asset.suppressWardrobeSlots);
            if (!withDeclined && entry.declinedSuppresses != null && entry.declinedSuppresses.Count > 0) add.RemoveAll(entry.declinedSuppresses.Contains);
            return add;
        }

        /// <summary>The wardrobe slots that were removed from <see cref="SuppressionsToAdd"/> for a recipe and would be added otherwise.</summary>
        public List<string> SuppressionsDeclined(RecipeBuilderRecipe entry)
        {
            if (entry == null || entry.declinedSuppresses == null || entry.declinedSuppresses.Count == 0) return new List<string>();
            return SuppressionsToAdd(entry, null, true).FindAll(entry.declinedSuppresses.Contains);
        }

        /// <summary>Adds <see cref="SuppressionsToAdd"/> to a recipe's suppressed slots. Returns what was added. Does not save.</summary>
        public List<string> ApplySuppressions(RecipeBuilderRecipe entry, UMAWardrobeRecipe asset)
        {
            List<string> add = SuppressionsToAdd(entry, asset);
            if (add.Count > 0) asset.suppressWardrobeSlots.AddRange(add);
            return add;
        }

        // A recipe on the UMA 2 head is not worn on a UMA 3 body unless it lists that race.
        private static bool UsesLegacyHead(RecipeBuilderRecipe entry)
        {
            foreach (RecipeBuilderSlot slot in entry.slots)
            {
                foreach (string head in UMALegacyRecipeLibraryHook.LegacyHeadSlots)
                {
                    if (slot.slot != null && string.Equals(SlotName(slot.slot), head, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            // Slots that were not found, and wildcard slots (a hair recipe's overlay for the UMA 2 head), are
            // not in the list; the saved recipe still names them.
            return (entry.notFound.Count > 0 || entry.wildcardSlots > 0) && entry.asset != null && UMALegacyRecipeLibraryHook.UsesLegacyHeadSlot(entry.asset);
        }

        // Another recipe that has the overlay and is to get another UMA Material (or none).
        private RecipeBuilderRecipe OtherRecipeWith(OverlayDataAsset overlay, RecipeBuilderRecipe recipe, UMAMaterial target)
        {
            foreach (RecipeBuilderRecipe other in recipes)
            {
                UMAMaterial theirs = MaterialFor(other);
                if (other == recipe || theirs == target) continue;
                if (theirs == null && overlay.material == target) continue; // it keeps what it has, which is the same
                if (other.slots.Exists(s => s.overlays.Contains(overlay))) return other;
            }
            return null;
        }

        /// <summary>The project path a recipe will be written to.</summary>
        public string AssetPath(RecipeBuilderRecipe recipe)
        {
            if (recipe.asset != null)
            {
                string current = AssetDatabase.GetAssetPath(recipe.asset);
                if (!string.IsNullOrEmpty(current))
                {
                    return Path.GetDirectoryName(current).Replace('\\', '/') + "/" + SafeFileName(recipe.name) + ".asset";
                }
            }
            return outputFolder.Replace('\\', '/').TrimEnd('/') + "/" + SafeFileName(recipe.name) + ".asset";
        }

        /// <summary>Planned recipes whose file already holds a wardrobe recipe: Process updates those in place.</summary>
        public List<RecipeBuilderRecipe> RecipesThatExist()
        {
            var existing = new List<RecipeBuilderRecipe>();
            foreach (RecipeBuilderRecipe recipe in recipes)
            {
                if (recipe.asset != null || AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(AssetPath(recipe)) != null) existing.Add(recipe);
            }
            return existing;
        }

        // --- writing -----------------------------------------------------------------------------------

        /// <summary>
        /// Fills a wardrobe recipe from a planned one: its slots with their overlays, wardrobe slot, compatible
        /// races and display name. Other settings of an existing recipe (hides, mesh hide assets,
        /// thumbnails...) are kept.
        /// <para>With no <paramref name="into"/>, a new recipe object is made (not an asset): a copy of the
        /// entry's own asset when it has one, so a test shows the recipe with the colours it is saved with.</para>
        /// <para>The entry's own asset (<see cref="RecipeBuilderRecipe.asset"/>), or a copy of it, keeps its
        /// slots as they are while the entry has the same slots and overlays as when it was read or last
        /// written. When they differ, the slots and overlays that stay keep what the recipe holds for them
        /// (colours, tags, transforms); the recipe is read through the Global Library for that, as the recipe
        /// editor does. Any other recipe gets its slots written new.</para>
        /// </summary>
        /// <param name="useTestColors">Tint the overlays with their test colours. Only for a recipe shown on a test avatar: Process never does.</param>
        public static UMAWardrobeRecipe BuildRecipe(RecipeBuilderRecipe entry, UMAWardrobeRecipe into = null, bool useTestColors = false)
        {
            bool own = entry.asset != null && (into == null || into == entry.asset);
            UMAWardrobeRecipe asset = into;
            if (asset == null)
            {
                asset = own ? UnityEngine.Object.Instantiate(entry.asset) : ScriptableObject.CreateInstance<UMAWardrobeRecipe>();
                asset.name = entry.name;
            }
            Fill(entry, asset, own, useTestColors);
            return asset;
        }

        // Brings a wardrobe recipe in line with a planned one. Returns true when it changed anything.
        // own: the recipe is the entry's own asset or a copy of it (see BuildRecipe).
        private static bool Fill(RecipeBuilderRecipe entry, UMAWardrobeRecipe asset, bool own, bool useTestColors)
        {
            bool changed = false;
            if (asset.recipeType != "Wardrobe")
            {
                asset.recipeType = "Wardrobe";
                changed = true;
            }
            string wardrobeSlot = string.IsNullOrEmpty(entry.wardrobeSlot) ? "None" : entry.wardrobeSlot;
            if (asset.wardrobeSlot != wardrobeSlot)
            {
                asset.wardrobeSlot = wardrobeSlot;
                changed = true;
            }
            if (!SameNames(asset.compatibleRaces, entry.races))
            {
                asset.compatibleRaces = new List<string>(entry.races);
                changed = true;
            }
            // The suppressed wardrobe slots, when they were set here.
            if (entry.ownSuppresses && !SameNames(asset.suppressWardrobeSlots ?? new List<string>(), entry.suppresses ?? new List<string>()))
            {
                asset.suppressWardrobeSlots = new List<string>(entry.suppresses ?? new List<string>());
                changed = true;
            }
            // The hidden slots and tags, when they were set here, and the hides kept off it.
            if (entry.ownHides && !SameNames(asset.Hides ?? new List<string>(), entry.hides ?? new List<string>()))
            {
                asset.Hides = new List<string>(entry.hides ?? new List<string>());
                changed = true;
            }
            if (entry.ownHideTags && !SameNames(asset.HideTags ?? new List<string>(), entry.hideTags ?? new List<string>()))
            {
                asset.HideTags = new List<string>(entry.hideTags ?? new List<string>());
                changed = true;
            }
            var declinedHides = entry.declinedHides ?? new List<string>();
            if (!SameNames(asset.declinedHides ?? new List<string>(), declinedHides))
            {
                asset.declinedHides = new List<string>(declinedHides);
                changed = true;
            }
            // The suppressed slots kept off it go with the recipe too.
            var declinedSlots = entry.declinedSuppresses ?? new List<string>();
            if (!SameNames(asset.declinedSuppressSlots ?? new List<string>(), declinedSlots))
            {
                asset.declinedSuppressSlots = new List<string>(declinedSlots);
                changed = true;
            }
            // The races kept off it go with the recipe, so the Global Library does not add them either.
            var declined = entry.declinedRaces ?? new List<string>();
            if (!SameNames(asset.declinedRaces ?? new List<string>(), declined))
            {
                asset.declinedRaces = new List<string>(declined);
                changed = true;
            }

            // The display name follows the recipe's name. A recipe's own asset keeps the one it has, unless
            // the recipe was renamed here and the display name was still the one made from the old name.
            string display = DisplayValue(entry.name);
            bool keepDisplay = own && (entry.name == entry.savedName ||
                                       (!string.IsNullOrEmpty(asset.DisplayValue) && asset.DisplayValue != DisplayValue(entry.savedName)));
            if (!keepDisplay && asset.DisplayValue != display)
            {
                asset.DisplayValue = display;
                changed = true;
            }

            bool hasSlots = !string.IsNullOrEmpty(asset.recipeString);
            bool tinted = useTestColors && entry.slots.Exists(s => s.testColors.Count > 0);
            if (!own || !hasSlots || tinted || Content(entry) != entry.savedContent)
            {
                WriteSlots(entry, asset, own && hasSlots, useTestColors);
                changed = true;
            }
            return changed;
        }

        private static bool SameNames(List<string> a, List<string> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        // Writes the entry's slots and overlays into the recipe. keep: start from what the recipe holds, so
        // the slots and overlays that stay keep their colours, tags and transforms, and its shared colours,
        // DNA and wildcard slots stay too. That reads the recipe through the Global Library; a slot or overlay
        // the library does not have is written new.
        private static void WriteSlots(RecipeBuilderRecipe entry, UMAWardrobeRecipe asset, bool keep, bool useTestColors)
        {
            var recipe = new UMAData.UMARecipe();
            var saved = new List<SlotData>();
            if (keep)
            {
                try
                {
                    asset.Load(recipe, true);
                    if (recipe.slotDataList != null)
                    {
                        foreach (SlotData slotData in recipe.slotDataList)
                        {
                            if (slotData != null) saved.Add(slotData);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[UMA] Content Doctor: '" + asset.name + "' could not be read (" + ex.Message + "). Its slots are written new.", asset);
                    recipe = new UMAData.UMARecipe();
                    saved.Clear();
                    keep = false;
                }
            }
            if (!keep) recipe.ClearDna();

            var slots = new List<SlotData>();
            foreach (RecipeBuilderSlot slot in entry.slots)
            {
                if (slot.slot == null) continue;
                string slotName = SlotName(slot.slot);
                var had = new List<OverlayData>();
                SlotData slotData;
                int at = saved.FindIndex(s => !s.isPlaceholderSlot && s.asset != null && s.asset.slotName == slotName);
                if (at >= 0)
                {
                    slotData = saved[at];
                    saved.RemoveAt(at);
                    had.AddRange(slotData.GetOverlayList());
                }
                else
                {
                    slotData = new SlotData(slot.slot);
                }

                // A list of its own: a slot that shared its overlays with another must not change that one's.
                // Saving shares equal lists again.
                var overlays = new List<OverlayData>();
                foreach (OverlayDataAsset overlay in slot.overlays)
                {
                    if (overlay == null) continue;
                    string overlayName = OverlayName(overlay);
                    OverlayData overlayData;
                    int found = had.FindIndex(o => o != null && o.asset != null && o.asset.overlayName == overlayName);
                    bool tint = useTestColors && slot.TryGetTestColor(overlay, out _);
                    if (found >= 0)
                    {
                        // Tinted for a test: a copy, as the overlay can be on another slot of the recipe too.
                        overlayData = tint ? had[found].Duplicate() : had[found];
                        had.RemoveAt(found);
                    }
                    else
                    {
                        overlayData = new OverlayData(overlay);
                        // A color channel for each texture, as the recipe editor shows them.
                        if (overlayData.colorData != null && overlayData.colorData.channelCount > 0 && overlayData.colorData.channelCount < overlay.textureCount)
                        {
                            overlayData.colorData.EnsureChannels(overlay.textureCount);
                        }
                    }
                    if (tint && overlayData.colorData != null && slot.TryGetTestColor(overlay, out Color color))
                    {
                        // A colour of its own: the one it had may be a shared colour of the recipe.
                        overlayData.colorData = overlayData.colorData.Clone();
                        overlayData.colorData.name = OverlayColorData.UNSHARED;
                        overlayData.colorData.color = color;
                    }
                    overlays.Add(overlayData);
                }
                slotData.SetOverlayList(overlays);
                slots.Add(slotData);
            }
            foreach (SlotData left in saved)
            {
                if (left.isPlaceholderSlot) slots.Add(left);
            }

            recipe.SetSlots(slots.ToArray());
            asset.Save(recipe);
        }

        private static string DisplayValue(string recipeName)
        {
            const string suffix = "_Recipe";
            string display = recipeName ?? string.Empty;
            if (display.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && display.Length > suffix.Length)
            {
                display = display.Substring(0, display.Length - suffix.Length);
            }
            return display.Replace('_', ' ').Trim();
        }

        /// <summary>
        /// Writes the list. A recipe that was read from the folder, or written by an earlier run, is updated
        /// where it is, and only when something changed (see <see cref="BuildRecipe"/>); a new one is created
        /// in <see cref="outputFolder"/>, or, when that file already holds a wardrobe recipe, replaces its
        /// slots. References to an updated recipe stay valid. The overlays of each recipe get its UMA Material
        /// (<see cref="MaterialFor"/>), when one is set. Each asset is saved on its own; the project's other
        /// unsaved assets are not written. With <see cref="addToGlobalLibrary"/>, the recipes and any of their
        /// slots and overlays that are missing from the Global Library are added to it.
        /// </summary>
        /// <param name="skipIncomplete">Leave out recipes that have <see cref="Issues"/>.</param>
        /// <param name="only">
        /// The recipes to write (the ones under a set, for example), or null for the whole list. The others are
        /// left exactly as they are: not written, not renamed, not added to the Global Library, and what was
        /// changed on them in the list is still waiting for their own Process.
        /// </param>
        public RecipeBuilderResult Process(bool skipIncomplete = false, ICollection<RecipeBuilderRecipe> only = null)
        {
            var result = new RecipeBuilderResult();
            if (recipes.Count == 0) return result;
            var materialSeen = new HashSet<OverlayDataAsset>();
            var materialChanges = new List<KeyValuePair<OverlayDataAsset, UMAMaterial>>();

            foreach (RecipeBuilderRecipe entry in recipes)
            {
                if (only != null && !only.Contains(entry)) continue;
                if ((entry.slots.Count == 0 || entry.slots.TrueForAll(s => s.slot == null)) && !OnlyWildcardSlots(entry))
                {
                    result.Skipped.Add(entry.name + ": no slots");
                    continue;
                }
                if (skipIncomplete)
                {
                    List<string> issues = Issues(entry);
                    if (issues.Count > 0)
                    {
                        result.Skipped.Add(entry.name + ": " + issues[0]);
                        continue;
                    }
                }

                // Read before the race is added: once the recipe lists the UMA 2 race, nothing more is added.
                string builtFor = LegacyRaceToAdd(entry);
                List<KeyValuePair<string, string>> newHides = HidesToAdd(entry);

                // The UMA 3 race goes into the list and the retired race out of it, so the list is what is written.
                List<string> newRaces = RacesToAdd(entry);
                List<string> retiredRaces = RacesToRemove(entry);
                if (newRaces.Count > 0)
                {
                    entry.races.AddRange(newRaces);
                    if (builtFor != null && newRaces.Contains(builtFor)) result.MissingRacesFixed.Add(entry.name + ": +" + builtFor);
                    List<string> uma3 = newRaces.FindAll(r => r != builtFor);
                    if (uma3.Count > 0) result.RacesAdded.Add(entry.name + ": +" + string.Join(", +", uma3));
                }
                if (retiredRaces.Count > 0)
                {
                    entry.races.RemoveAll(retiredRaces.Contains);
                    result.RacesRemoved.Add(entry.name + ": -" + string.Join(", -", retiredRaces));
                }

                string path = AssetPath(entry);
                UMAWardrobeRecipe asset = entry.asset;
                bool renamed = false;
                if (asset != null)
                {
                    string current = AssetDatabase.GetAssetPath(asset);
                    if (!string.IsNullOrEmpty(current) && current != path)
                    {
                        string error = AssetDatabase.RenameAsset(current, Path.GetFileNameWithoutExtension(path));
                        if (!string.IsNullOrEmpty(error))
                        {
                            result.Skipped.Add(entry.name + ": " + error);
                            continue;
                        }
                        renamed = true;
                    }
                }
                else
                {
                    asset = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(path);
                    if (asset == null && AssetDatabase.LoadMainAssetAtPath(path) != null)
                    {
                        path = AssetDatabase.GenerateUniqueAssetPath(path); // another kind of asset has the name
                    }
                }

                // The overlays first: a slot takes its UMA Material from them.
                materialChanges.Clear();
                MaterialChanges(entry, materialSeen, materialChanges);
                foreach (KeyValuePair<OverlayDataAsset, UMAMaterial> change in materialChanges)
                {
                    SetMaterial(change.Key, change.Value);
                    string overlayPath = AssetDatabase.GetAssetPath(change.Key);
                    result.MaterialsSet.Add(string.IsNullOrEmpty(overlayPath) ? OverlayName(change.Key) : overlayPath);
                }

                if (asset != null)
                {
                    // Its own asset is written only when something changed; a file found under the name is replaced.
                    bool changed = Fill(entry, asset, asset == entry.asset, false);
                    if (newHides.Count > 0 && asset == entry.asset)
                    {
                        if (asset.Hides == null) asset.Hides = new List<string>();
                        foreach (KeyValuePair<string, string> pair in newHides)
                        {
                            if (!ContainsName(asset.Hides, pair.Value)) asset.Hides.Add(pair.Value);
                        }
                        changed = true;
                        result.HidesAdded.Add(path + ": +" + DescribeHides(newHides));
                    }
                    int hides = ApplyMeshHides(entry, asset);
                    if (hides > 0)
                    {
                        changed = true;
                        result.MeshHidesAdded += hides;
                        result.MeshHideRecipes.Add(path + ": +" + hides);
                    }
                    List<string> suppressed = ApplySuppressions(entry, asset);
                    if (suppressed.Count > 0)
                    {
                        changed = true;
                        result.SuppressionsAdded.Add(path + ": +" + string.Join(", +", suppressed));
                    }
                    if (changed)
                    {
                        EditorUtility.SetDirty(asset);
                        AssetDatabase.SaveAssetIfDirty(asset);
                    }
                    (changed || renamed ? result.Updated : result.Unchanged).Add(path);
                }
                else
                {
                    EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
                    asset = BuildRecipe(entry);
                    AssetDatabase.CreateAsset(asset, path);
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssetIfDirty(asset);
                    result.Created.Add(path);
                }
                entry.asset = asset;
                // Written: the recipe's own list counts again (with what Process added to it).
                entry.ownSuppresses = false;
                entry.suppresses = new List<string>();
                entry.ownHides = false;
                entry.hides = new List<string>();
                entry.ownHideTags = false;
                entry.hideTags = new List<string>();
                entry.savedContent = Content(entry);
                entry.savedName = entry.name;
                result.Recipes.Add(asset);
            }

            if (addToGlobalLibrary)
            {
                AddToGlobalLibrary(result);
                // A UMA 2 recipe that is new to the library is brought to the UMA 3 races there
                // (UMALegacyRecipeLibraryHook), which can add a race. The list follows, so the next Process
                // does not take it off again.
                foreach (RecipeBuilderRecipe entry in recipes)
                {
                    if (entry.asset != null && entry.asset.compatibleRaces != null && result.Recipes.Contains(entry.asset) &&
                        !SameNames(entry.asset.compatibleRaces, entry.races))
                    {
                        entry.races = new List<string>(entry.asset.compatibleRaces);
                    }
                }
            }
            return result;
        }

        // Gives an overlay asset another UMA Material and saves that asset alone.
        private static void SetMaterial(OverlayDataAsset overlay, UMAMaterial target)
        {
            overlay.material = target;
            overlay.materialName = target != null ? target.name : string.Empty;
            if (!EditorUtility.IsPersistent(overlay)) return; // not an asset (a test)
            EditorUtility.SetDirty(overlay);
            AssetDatabase.SaveAssetIfDirty(overlay);
        }

        private void AddToGlobalLibrary(RecipeBuilderResult result)
        {
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null) return;

            // The recipes find their slots and overlays in the library by name.
            var written = new HashSet<UMAWardrobeRecipe>(result.Recipes);
            var checkedAssets = new HashSet<UnityEngine.Object>();
            foreach (RecipeBuilderRecipe entry in recipes)
            {
                if (entry.asset == null || !written.Contains(entry.asset)) continue;
                foreach (RecipeBuilderSlot slot in entry.slots)
                {
                    if (slot.slot != null && checkedAssets.Add(slot.slot) && !indexer.HasAsset<SlotDataAsset>(SlotName(slot.slot)) &&
                        UMAGlobalLibraryAutoRegistration.AddAndSave(slot.slot))
                    {
                        result.AddedToLibrary.Add(AssetDatabase.GetAssetPath(slot.slot));
                    }
                    foreach (OverlayDataAsset overlay in slot.overlays)
                    {
                        if (overlay != null && checkedAssets.Add(overlay) && !indexer.HasAsset<OverlayDataAsset>(OverlayName(overlay)) &&
                            UMAGlobalLibraryAutoRegistration.AddAndSave(overlay))
                        {
                            result.AddedToLibrary.Add(AssetDatabase.GetAssetPath(overlay));
                        }
                    }
                }
            }
            foreach (UMAWardrobeRecipe added in UMAGlobalLibraryAutoRegistration.AddWardrobeRecipesAndSave(result.Recipes))
            {
                result.AddedToLibrary.Add(AssetDatabase.GetAssetPath(added));
            }
        }

        /// <summary>The slots and overlays of a recipe that the Global Library does not have. A recipe cannot be built without them.</summary>
        public static List<UnityEngine.Object> MissingFromLibrary(RecipeBuilderRecipe recipe)
        {
            var missing = new List<UnityEngine.Object>();
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null || recipe == null) return missing;
            foreach (RecipeBuilderSlot slot in recipe.slots)
            {
                if (slot.slot != null && !missing.Contains(slot.slot) && !indexer.HasAsset<SlotDataAsset>(SlotName(slot.slot))) missing.Add(slot.slot);
                foreach (OverlayDataAsset overlay in slot.overlays)
                {
                    if (overlay != null && !missing.Contains(overlay) && !indexer.HasAsset<OverlayDataAsset>(OverlayName(overlay))) missing.Add(overlay);
                }
            }
            return missing;
        }

        // AssetDatabase.CreateFolder also saves the project's other unsaved assets; making the directory
        // and importing it does not.
        internal static void EnsureFolder(string projectFolder)
        {
            projectFolder = projectFolder.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(projectFolder)) return;
            Directory.CreateDirectory(projectFolder);
            string parent = projectFolder;
            var toImport = new List<string>();
            while (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                toImport.Insert(0, parent);
                int cut = parent.LastIndexOf('/');
                parent = cut > 0 ? parent.Substring(0, cut) : string.Empty;
            }
            foreach (string path in toImport) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }
    }
}
