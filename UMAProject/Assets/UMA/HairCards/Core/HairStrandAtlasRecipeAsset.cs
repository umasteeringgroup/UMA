using UnityEngine;

namespace UMA.HairCards
{
    /// <summary>The saved settings of a baked strand atlas, so it can be changed and baked again.</summary>
    [CreateAssetMenu(menuName = "UMA/Hair Cards/Strand Atlas Recipe", fileName = "HairStrandAtlasRecipe")]
    public sealed class HairStrandAtlasRecipeAsset : ScriptableObject
    {
        public HairStrandStyle style = HairStrandStyle.Straight;
        public HairStrandAtlasSettings settings = new HairStrandAtlasSettings();
        [Tooltip("The atlas profile the last bake wrote. Baking again updates it in place.")]
        public HairAtlasProfileAsset output;

        private void OnValidate() { settings ??= new HairStrandAtlasSettings(); settings.EnsureIntegrity(); }
    }
}
