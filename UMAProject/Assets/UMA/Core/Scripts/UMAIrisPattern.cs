namespace UMA
{
    /// <summary>
    /// The iris patterns of the UMA/URP/Eye Iris shader (its _IrisPattern property; the patterns are
    /// defined in UMA3EyeInput.hlsl). The shader names this enum for its Pattern dropdown, because
    /// Unity's [Enum(name, value, ...)] form takes at most 7 choices.
    /// </summary>
    public enum UMAIrisPattern
    {
        Custom = 0,
        Plain = 1,
        Hazel = 2,
        Central = 3,
        Collarette = 4,
        Starburst = 5,
        Halo = 6,
        Rings = 7,
    }
}
