using System;
using System.Collections.Generic;
using UMA.CharacterSystem;

namespace UMA.ClothesDesigner.Editor
{
    /// <summary>
    /// Clothes from the wardrobe put on the designer's body, so new clothes are made over them (a jacket over a
    /// shirt). They are worn as any character wears them: through the avatar's wardrobe, built by the generator.
    /// </summary>
    /// <remarks>
    /// What they are part of: the body the cloth collides with and is laid round, and (with Size over Them) the
    /// chest, waist and hips the sizes follow. What they are not part of: the body's height, the weights a bake
    /// copies (those come from the body alone, see <see cref="BodyReference.WeightDonor"/>), and the baked slot,
    /// recipe or mesh hide. The list is kept on the fit (<see cref="ClothesFit.wornUnder"/>), never on the pattern.
    /// Only the designer's own temporary character is dressed: a character from the scene is never changed.
    /// </remarks>
    public static class WornClothes
    {
        /// <summary>
        /// Whether a race can wear a wardrobe recipe, by the rule <see cref="DynamicCharacterAvatar.SetSlot(UMATextRecipe)"/>
        /// uses: no compatible races means any race; otherwise the race or one it is cross-compatible with. A recipe
        /// for the wardrobe slot "None" is never worn.
        /// </summary>
        public static bool IsCompatible(UMAWardrobeRecipe recipe, RaceData race)
        {
            if (recipe == null || race == null) return false;
            if (string.IsNullOrEmpty(recipe.wardrobeSlot) || recipe.wardrobeSlot == "None") return false;
            if (recipe.compatibleRaces == null || recipe.compatibleRaces.Count == 0) return true;
            return recipe.compatibleRaces.Contains(race.raceName) || race.IsCrossCompatibleWith(recipe.compatibleRaces);
        }

        /// <summary>
        /// The wardrobe recipes in the Global Library the race can wear (its own and its cross-compatible races'),
        /// each once, ordered by wardrobe slot and then by name. Loads the recipes: call it when asked, not per GUI event.
        /// </summary>
        public static List<UMAWardrobeRecipe> CompatibleRecipes(RaceData race)
        {
            var result = new List<UMAWardrobeRecipe>();
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null || race == null || string.IsNullOrEmpty(race.raceName)) return result;
            Dictionary<string, List<UMATextRecipe>> bySlot = indexer.GetRecipes(race.raceName);
            if (bySlot == null) return result;
            var seen = new HashSet<UMAWardrobeRecipe>();
            foreach (KeyValuePair<string, List<UMATextRecipe>> kv in bySlot)
            {
                if (kv.Value == null) continue;
                foreach (UMATextRecipe recipe in kv.Value)
                {
                    if (recipe is UMAWardrobeRecipe wardrobe && IsCompatible(wardrobe, race) && seen.Add(wardrobe)) result.Add(wardrobe);
                }
            }
            result.Sort((a, b) =>
            {
                int bySlotName = string.CompareOrdinal(a.wardrobeSlot, b.wardrobeSlot);
                return bySlotName != 0 ? bySlotName : string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        /// <summary>
        /// The list with <paramref name="recipe"/> worn too. A character wears one recipe in each wardrobe slot, so one
        /// already in the recipe's slot is taken off (as putting it on a character would). Missing entries are dropped.
        /// </summary>
        public static List<UMAWardrobeRecipe> WithAdded(IList<UMAWardrobeRecipe> current, UMAWardrobeRecipe recipe)
        {
            var result = new List<UMAWardrobeRecipe>();
            if (current != null)
            {
                foreach (UMAWardrobeRecipe r in current)
                {
                    if (r == null || r == recipe) continue;
                    if (recipe != null && r.wardrobeSlot == recipe.wardrobeSlot) continue;
                    result.Add(r);
                }
            }
            if (recipe != null) result.Add(recipe);
            return result;
        }

        /// <summary>The list without <paramref name="recipe"/> (and without missing entries).</summary>
        public static List<UMAWardrobeRecipe> WithRemoved(IList<UMAWardrobeRecipe> current, UMAWardrobeRecipe recipe)
        {
            var result = new List<UMAWardrobeRecipe>();
            if (current != null) foreach (UMAWardrobeRecipe r in current) if (r != null && r != recipe) result.Add(r);
            return result;
        }

        /// <summary>True when both lists hold the same recipes in the same order (missing ones count as missing).</summary>
        public static bool Same(IList<UMAWardrobeRecipe> a, IList<UMAWardrobeRecipe> b)
        {
            int ca = a != null ? a.Count : 0, cb = b != null ? b.Count : 0;
            if (ca != cb) return false;
            for (int i = 0; i < ca; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>
        /// Takes off what was put on before (<paramref name="wornWardrobeSlots"/>), puts the recipes on through the avatar's
        /// wardrobe and builds its recipe again (not the mesh: the caller generates the character). Returns the slots the
        /// recipes added to the character: the slots the body treats as worn clothes.
        /// </summary>
        /// <param name="wornWardrobeSlots">The wardrobe slots this put on last time; replaced by the ones put on now.</param>
        /// <param name="notes">Why a recipe was left off.</param>
        public static HashSet<string> Dress(DynamicCharacterAvatar avatar, IList<UMAWardrobeRecipe> recipes, List<string> wornWardrobeSlots, List<string> notes)
        {
            var worn = new HashSet<string>(StringComparer.Ordinal);
            if (avatar == null || avatar.umaData == null || wornWardrobeSlots == null) return worn;
            foreach (string slot in wornWardrobeSlots) avatar.ClearSlot(slot);
            wornWardrobeSlots.Clear();
            avatar.BuildCharacter(false, true);
            var before = SlotNames(avatar);
            RaceData race = avatar.activeRace != null ? (avatar.activeRace.data != null ? avatar.activeRace.data : avatar.activeRace.racedata) : null;
            if (recipes != null)
            {
                foreach (UMAWardrobeRecipe recipe in recipes)
                {
                    if (recipe == null) continue;
                    if (!IsCompatible(recipe, race) || !avatar.SetSlot(recipe))
                    {
                        notes?.Add("'" + recipe.name + "' was not put on: " + (race != null ? race.raceName : "this race") + " cannot wear it.");
                        continue;
                    }
                    if (!wornWardrobeSlots.Contains(recipe.wardrobeSlot)) wornWardrobeSlots.Add(recipe.wardrobeSlot);
                }
            }
            if (wornWardrobeSlots.Count == 0) return worn;
            avatar.BuildCharacter(false, true);
            foreach (string name in SlotNames(avatar)) if (!before.Contains(name)) worn.Add(name);
            return worn;
        }

        private static HashSet<string> SlotNames(DynamicCharacterAvatar avatar)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            SlotData[] slots = avatar.umaData != null && avatar.umaData.umaRecipe != null ? avatar.umaData.umaRecipe.slotDataList : null;
            if (slots != null) foreach (SlotData s in slots) if (s != null && !string.IsNullOrEmpty(s.slotName)) names.Add(s.slotName);
            return names;
        }

        /// <summary>
        /// A worn recipe in <paramref name="wardrobeSlot"/>, or null. A character wears one recipe in each wardrobe slot, so
        /// clothes published in the slot of something worn under them replace it rather than go over it.
        /// </summary>
        public static UMAWardrobeRecipe SharingWardrobeSlot(string wardrobeSlot, IEnumerable<UMAWardrobeRecipe> worn)
        {
            if (string.IsNullOrEmpty(wardrobeSlot) || worn == null) return null;
            foreach (UMAWardrobeRecipe recipe in worn)
            {
                if (recipe != null && string.Equals(recipe.wardrobeSlot, wardrobeSlot, StringComparison.Ordinal)) return recipe;
            }
            return null;
        }

        /// <summary>
        /// The slots with a mesh that the recipes put on a character, each with the overlay it is drawn with (its first),
        /// in recipe order, each slot name once: what Publish and Sculpt Under Layer puts on the Vertex Editor's character.
        /// </summary>
        public static void MeshSlots(IEnumerable<UMAWardrobeRecipe> recipes, List<SlotDataAsset> slots, List<OverlayDataAsset> overlays)
        {
            if (recipes == null) return;
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (SlotDataAsset s in slots) if (s != null) names.Add(s.slotName);
            foreach (UMAWardrobeRecipe recipe in recipes)
            {
                UMAData.UMARecipe unpacked = recipe != null ? recipe.GetCachedRecipe() : null;
                if (unpacked == null || unpacked.slotDataList == null) continue;
                foreach (SlotData slot in unpacked.slotDataList)
                {
                    if (slot == null || slot.asset == null || UMAMeshData.IsNullOrEmptyMeshData(slot.asset.meshData)) continue;
                    if (!names.Add(slot.asset.slotName)) continue;
                    OverlayData first = slot.GetOverlayList() != null && slot.GetOverlayList().Count > 0 ? slot.GetOverlay(0) : null;
                    slots.Add(slot.asset);
                    overlays.Add(first != null ? first.asset : null);
                }
            }
        }
    }
}
