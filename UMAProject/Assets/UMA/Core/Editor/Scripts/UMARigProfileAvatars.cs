using System.Collections.Generic;
using UMA.CharacterSystem;
using UnityEngine;

namespace UMA.Editors
{
    /// <summary>
    /// What editor tools need to know about a scene avatar and its race's Legacy Rig Profile: whether the
    /// race has one, which of the clothes the avatar wears were built for the legacy rig, and how to build
    /// the avatar again so those clothes are converted with the profile as it is now.
    /// </summary>
    public static class UMARigProfileAvatars
    {
        /// <summary>The avatar's race, or null when it has none or the race is not in the Global Library.</summary>
        public static RaceData RaceOf(DynamicCharacterAvatar avatar)
        {
            if (avatar == null || avatar.activeRace == null || string.IsNullOrEmpty(avatar.activeRace.name))
            {
                return null;
            }
            if (avatar.activeRace.racedata == null)
            {
                avatar.activeRace.SetRaceData();
            }
            return avatar.activeRace.racedata;
        }

        /// <summary>
        /// The Legacy Rig Profile the avatar's race converts legacy slots with: its own, or the one it uses
        /// through a race it is cross-compatible with. Null when the race has no Legacy Rig or no profile.
        /// </summary>
        public static UMASlotRigConversionProfile ProfileOf(DynamicCharacterAvatar avatar, out RaceData race)
        {
            race = RaceOf(avatar);
            if (race == null)
            {
                return null;
            }
            UMASlotRigConversionProfile profile;
            return race.GetLegacyRig(out profile) != null ? profile : null;
        }

        /// <summary>True when the avatar's race names a Legacy Rig, so legacy slots are converted when it is built.</summary>
        public static bool ConvertsLegacySlots(DynamicCharacterAvatar avatar)
        {
            RaceData race = RaceOf(avatar);
            return race != null && race.GetLegacyRig(out _) != null;
        }

        /// <summary>
        /// The recipes the avatar wears now that hold a slot built for its race's legacy rig, in wardrobe
        /// order. On a race whose own rig is the same as its legacy rig, that is a slot the profile can
        /// reshape (<see cref="UMALegacySlotConverter.IsSameRigLegacySlot"/>). A recipe that is only being tried on (an object that is not an asset) counts too.
        /// </summary>
        public static List<UMATextRecipe> LegacyRecipes(DynamicCharacterAvatar avatar)
        {
            var found = new List<UMATextRecipe>();
            RaceData race = RaceOf(avatar);
            if (race == null || avatar.WardrobeRecipes == null)
            {
                return found;
            }
            UMARigRestPoseAsset legacyRigAsset = race.GetLegacyRig(out _);
            if (legacyRigAsset == null || !UMARigRestPose.TryFromRace(race, out UMARigRestPose target, out _))
            {
                return found;
            }
            UMARigRestPose legacyRig = legacyRigAsset.GetRestPose();
            foreach (UMATextRecipe recipe in avatar.WardrobeRecipes.Values)
            {
                if (recipe == null || found.Contains(recipe))
                {
                    continue;
                }
                UMAData.UMARecipe cached = recipe.GetCachedRecipe(true);
                if (cached == null || cached.slotDataList == null)
                {
                    continue;
                }
                foreach (SlotData slot in cached.slotDataList)
                {
                    if (slot != null && slot.asset != null &&
                        (UMALegacySlotConverter.IsBuiltForLegacyRig(slot.asset.meshData, legacyRig, target) ||
                         UMALegacySlotConverter.IsSameRigLegacySlot(slot.asset.meshData, legacyRig, target)))
                    {
                        found.Add(recipe);
                        break;
                    }
                }
            }
            return found;
        }

        /// <summary>
        /// Builds the avatar again as it is dressed now, with its legacy slots converted afresh. Converted
        /// slots are kept for reuse, so a character built before the profile was edited keeps the old
        /// conversion until this is done. Returns false when the avatar cannot be built here (no race, or in
        /// Edit mode no UMA generator in the scene).
        /// </summary>
        public static bool Rebuild(DynamicCharacterAvatar avatar)
        {
            if (avatar == null || RaceOf(avatar) == null)
            {
                return false;
            }
            UMALegacySlotConverter.ClearCache();
            if (Application.isPlaying)
            {
                avatar.BuildCharacter(true);
                return true;
            }
            if (avatar.umaGenerator == null)
            {
                return false;
            }
            // BuildNow starts from the default wardrobe and wears these on top, so what is only being
            // tried on stays on.
            var worn = new List<UMATextRecipe>();
            if (avatar.WardrobeRecipes != null)
            {
                foreach (UMATextRecipe recipe in avatar.WardrobeRecipes.Values)
                {
                    if (recipe != null && !worn.Contains(recipe))
                    {
                        worn.Add(recipe);
                    }
                }
            }
            avatar.BuildNow(worn);
            return true;
        }
    }
}
