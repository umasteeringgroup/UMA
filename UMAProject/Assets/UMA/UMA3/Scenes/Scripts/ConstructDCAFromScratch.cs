using System.Collections.Generic;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;

namespace UMA
{
    public class ConstructDCAFromScratch : MonoBehaviour
    {
        /// <summary>
        /// Note: It is generally recommended to create predefined prefabs, with the default wardrobe setup
        /// as needed, which you can then just instantiate. This really is doing things "the hard way". 
        /// </summary>
        public string raceName = "HumanFemale";
        public RuntimeAnimatorController raceController;
        public List<UMAWardrobeRecipe> wardrobeItems;
        public OverlayColorData hairColor = new OverlayColorData() { color = Color.red };
        public OverlayColorData eyeColor = new OverlayColorData() { color = Color.lightGreen };
        public bool LoadFromAvatarDef;
        [TextArea(3, 12)]
        public string AvatarDef;

        // Start is called before the first frame update
        void Start()
        {
            GameObject go = new GameObject();
            go.transform.localRotation = Quaternion.Euler(0.0f, 180.0f, 0.0f);
            var DCA = go.AddComponent<DynamicCharacterAvatar>();

            if (LoadFromAvatarDef)
            {
                Debug.Log("Loading from Avatar Definition: " + AvatarDef);
                DCA.raceAnimationControllers.defaultAnimationController = raceController;
                DCA.LoadAvatarDefinition(AvatarDef);
                Debug.Log("Avatar Definition Loaded");
            }
            else
            {

                // Set the race
                DCA.RacePreset = raceName;
                DCA.raceAnimationControllers.defaultAnimationController = raceController;

                // Set any predefined DNA.
                DCA.predefinedDNA = new UMA.UMAPredefinedDNA();
                DCA.predefinedDNA.AddDNA("headSize", 0.9f);

                // Setup any wardrobe items you want to preload.
                foreach (UMAWardrobeRecipe recipe in wardrobeItems)
                {
                    if (recipe == null)
                    {
                        Debug.LogWarning("ConstructDCAFromScratch: a wardrobe item is missing and was skipped.", this);
                        continue;
                    }
                    DCA.preloadWardrobeRecipes.recipes.Add(new DynamicCharacterAvatar.WardrobeRecipeListItem(recipe));
                }

                // Setup any predefined colors
                // This version of "SetColor" only sets the albedo on the first texture 
                // channel.
                // If you need full control over color channels, use DCA.SetRawColor("Hair",overlayColorData);
                DCA.SetRawColor("Hair", hairColor);
                DCA.SetRawColor("Eyes", eyeColor);
            }

            DCA.CharacterCreated = new UMADataEvent();
            DCA.CharacterCreated.AddListener(UMACreated);
            // Set any predefined wardrobe items.
            go.transform.position = new Vector3(0f, 0.5f, 0f);
            go.SetActive(true);
        }

        public void UMACreated(UMAData u)
        {
            Debug.Log("UMA Successfully Created!");
        }
    }
}