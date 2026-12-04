namespace UMA
{
    /// <summary>
    /// Expression wrinkle zones of the "UMA/URP/Realistic Skin SSS Wrinkles" shader. The value is the zone id stored in
    /// the wrinkle control map (0 = no zone) and the number in the zone's weight property, <c>_WrinkleZone01</c> to
    /// <c>_WrinkleZone27</c>. Left and Right are the character's own sides. Ids 19 to 27 have no name: they are free
    /// for a head's own zones (cast the number to this enum).
    /// </summary>
    public enum UMAWrinkleZone
    {
        None = 0,
        ForeheadLeft = 1,
        ForeheadRight = 2,
        /// <summary>Vertical frown lines between the brows.</summary>
        Glabella = 3,
        /// <summary>Horizontal lines across the top of the nose when the brows come down.</summary>
        NoseRoot = 4,
        /// <summary>Lines on the sides of the nose in a sneer.</summary>
        BunnyLines = 5,
        /// <summary>Crow's feet at the outer corner of the eye and the folds under the lower lid.</summary>
        CrowsFeetLeft = 6,
        CrowsFeetRight = 7,
        NasolabialLeft = 8,
        NasolabialRight = 9,
        /// <summary>Lines from the corner of the mouth toward the chin.</summary>
        MouthCornerLeft = 10,
        MouthCornerRight = 11,
        /// <summary>Vertical lines above and below the lips in a pucker.</summary>
        LipLines = 12,
        /// <summary>Dimpling of the chin and the crease under the lower lip.</summary>
        Chin = 13,
        /// <summary>Bands under the jaw and down the neck when the neck tightens or the head tips back.</summary>
        NeckLeft = 14,
        NeckRight = 15,
        /// <summary>The fold of the upper eyelid, which deepens as the eye closes.</summary>
        EyelidLeft = 16,
        EyelidRight = 17,
        /// <summary>The fold under the chin when the jaw opens or the chin tucks in.</summary>
        UnderChin = 18,
    }

    /// <summary>Constants shared by the wrinkle shader, its baker and its driver.</summary>
    public static class UMAWrinkleZones
    {
        /// <summary>Number of usable zone ids, 1 to 27.</summary>
        public const int ZoneCount = 27;
        /// <summary>Distinct ids a control map can store, including 0 (the length of an array indexed by zone id).</summary>
        public const int IdLevels = ZoneCount + 1;
        /// <summary>Zone ids of the first control maps, 1 to 15. They keep the byte values they always had.</summary>
        public const int ClassicZoneCount = 15;
        /// <summary>Highest code an id channel stores: codes 0 to 30, 8.5 apart in a byte.</summary>
        public const int CodeLevels = 30;
        public const string WrinkleMapProperty = "_WrinkleMap";
        public const string ControlMapProperty = "_WrinkleControlMap";
        public const string ShaderName = "UMA/URP/Realistic Skin SSS Wrinkles";
        /// <summary>Overlay that carries the UMA 3 head's wrinkle maps (and, as its UMA Material, the wrinkle skin).</summary>
        public const string UMA3OverlayName = "UMA30_ExpressionWrinkles_UDIM1001";
        /// <summary>The UMA 3 head slot, UDIM tile 1001.</summary>
        public const string UMA3HeadSlotName = "UMA30_Body_UDIM1001";
        /// <summary>The expression-to-zone profile for the UMA 3 expression set.</summary>
        public const string UMA3ProfilePath = "Assets/UMA/UMA3/Races/Expressions/UMA 30 Wrinkle Profile.asset";

        /// <summary>Name of the material float that weights <paramref name="zone"/>, for example "_WrinkleZone03".</summary>
        public static string WeightProperty(UMAWrinkleZone zone)
        {
            int id = (int)zone;
            if (id < 1 || id > ZoneCount) throw new System.ArgumentOutOfRangeException(nameof(zone));
            return "_WrinkleZone" + id.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Code of <paramref name="id"/> in an id channel. Ids 1 to 15 have the even codes 2 to 30, which are the byte
        /// values id * 17 of the first control maps, so those maps read as before. Ids 16 to 27 have the odd codes
        /// 5 to 27 in between. Codes 1, 3 and 29 belong to no zone: 3 lies between the two forehead halves and 29
        /// between the two neck halves, pairs that may touch (see <see cref="DecodeId"/>).
        /// </summary>
        public static int CodeOf(int id)
        {
            if (id < 0 || id > ZoneCount) throw new System.ArgumentOutOfRangeException(nameof(id));
            return id <= ClassicZoneCount ? id * 2 : id * 2 - 27;
        }

        /// <summary>Byte stored in a control map id channel for <paramref name="id"/> (0..27): its code * 8.5.</summary>
        public static byte EncodeId(int id)
        {
            return (byte)((CodeOf(id) * 17 + 1) / 2);
        }

        /// <summary>
        /// Zone id read back from a filtered id channel value in 0..1, as the shader does: the code is
        /// round(value * 30). Code 3, a filtered value between the two forehead halves, reads as Forehead Left here
        /// and code 29, between the two neck halves, as Neck Left; the shader gives each the mean of its pair's
        /// weights. Code 1 is no zone.
        /// </summary>
        public static int DecodeId(float value)
        {
            int code = (int)System.Math.Round(value * CodeLevels, System.MidpointRounding.AwayFromZero);
            if (code < 0) code = 0; else if (code > CodeLevels) code = CodeLevels;
            if ((code & 1) == 0) return code / 2;
            if (code == 1) return 0;
            if (code == 3) return (int)UMAWrinkleZone.ForeheadLeft;
            if (code == 29) return (int)UMAWrinkleZone.NeckLeft;
            return (code + 27) / 2;
        }
    }
}
