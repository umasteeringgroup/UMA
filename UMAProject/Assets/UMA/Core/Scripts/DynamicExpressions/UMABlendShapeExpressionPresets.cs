using System;
using System.Collections.Generic;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Samples that can be loaded into <see cref="UMABlendShapeDynamicExpressions"/>.
    /// Loading a sample copies it into the component, where it can be edited.
    /// </summary>
    public enum UMABlendShapeExpressionPreset
    {
        /// <summary>The 52 ARKit face shapes plus the 15 Oculus visemes.</summary>
        VRKit = 0,
        /// <summary>The 53 "UMA Player ..." shapes of the old UMABlendShapeExpressions.</summary>
        Legacy = 1,
        /// <summary>SALSA LipSync visemes, emotes and blinks.</summary>
        Salsa = 2,
        /// <summary>An empty list: every blendshape is defined by the user.</summary>
        Custom = 3
    }

    /// <summary>
    /// One expression played by an emulated blendshape. The blendshape weight
    /// (0 to 100) is mapped onto the expression value from <see cref="min"/> to
    /// <see cref="max"/>.
    /// </summary>
    [Serializable]
    public sealed class UMABlendShapeExpressionDriver
    {
        [Tooltip("Expression id on the DynamicExpressionPlayer (case-insensitive), for example jawOpen_Close or viseme_aa.")]
        public string expression;

        [Range(0f, 1f)]
        [Tooltip("Expression value at blendshape weight 0. Use the expression's neutral value (0.5 for two-sided channels, 0 for visemes).")]
        public float min = 0.5f;

        [Range(0f, 1f)]
        [Tooltip("Expression value at blendshape weight 100.")]
        public float max = 1f;

        public UMABlendShapeExpressionDriver() { }

        public UMABlendShapeExpressionDriver(string expression, float min,
            float max)
        {
            this.expression = expression;
            this.min = min;
            this.max = max;
        }

        public UMABlendShapeExpressionDriver Clone() =>
            new UMABlendShapeExpressionDriver(expression, min, max);
    }

    /// <summary>
    /// A blendshape added to the avatar's mesh (with no vertex movement) whose
    /// weight plays one or more expressions.
    /// </summary>
    [Serializable]
    public sealed class UMAEmulatedBlendShape
    {
        [Tooltip("Name of the blendshape added to the mesh. Other tools find and drive it by this name.")]
        public string blendShapeName;

        public List<UMABlendShapeExpressionDriver> expressions =
            new List<UMABlendShapeExpressionDriver>();

        public UMAEmulatedBlendShape() { }

        public UMAEmulatedBlendShape(string blendShapeName,
            params UMABlendShapeExpressionDriver[] drivers)
        {
            this.blendShapeName = blendShapeName;
            if (drivers != null) expressions.AddRange(drivers);
        }

        public UMAEmulatedBlendShape Clone()
        {
            UMAEmulatedBlendShape copy = new UMAEmulatedBlendShape
            {
                blendShapeName = blendShapeName
            };
            if (expressions != null)
                for (int i = 0; i < expressions.Count; i++)
                    if (expressions[i] != null)
                        copy.expressions.Add(expressions[i].Clone());
            return copy;
        }
    }

    /// <summary>
    /// Built-in samples for <see cref="UMABlendShapeDynamicExpressions"/>.
    /// Expression ids are those of the UMA 3 expression group. Every call
    /// returns a new list, so an edited copy never changes the sample.
    /// </summary>
    public static class UMABlendShapeExpressionPresets
    {
        public const string LegacyPrefix = "UMA Player ";
        public const string SalsaPrefix = "SALSA_";

        /// <summary>The 52 ARKit face blendshape names, in Apple's order.</summary>
        public static readonly string[] ARKitNames =
        {
            "eyeBlinkLeft", "eyeLookDownLeft", "eyeLookInLeft",
            "eyeLookOutLeft", "eyeLookUpLeft", "eyeSquintLeft", "eyeWideLeft",
            "eyeBlinkRight", "eyeLookDownRight", "eyeLookInRight",
            "eyeLookOutRight", "eyeLookUpRight", "eyeSquintRight",
            "eyeWideRight",
            "jawForward", "jawLeft", "jawRight", "jawOpen",
            "mouthClose", "mouthFunnel", "mouthPucker", "mouthLeft",
            "mouthRight", "mouthSmileLeft", "mouthSmileRight",
            "mouthFrownLeft", "mouthFrownRight", "mouthDimpleLeft",
            "mouthDimpleRight", "mouthStretchLeft", "mouthStretchRight",
            "mouthRollLower", "mouthRollUpper", "mouthShrugLower",
            "mouthShrugUpper", "mouthPressLeft", "mouthPressRight",
            "mouthLowerDownLeft", "mouthLowerDownRight", "mouthUpperUpLeft",
            "mouthUpperUpRight",
            "browDownLeft", "browDownRight", "browInnerUp", "browOuterUpLeft",
            "browOuterUpRight",
            "cheekPuff", "cheekSquintLeft", "cheekSquintRight",
            "noseSneerLeft", "noseSneerRight",
            "tongueOut"
        };

        /// <summary>The 15 Oculus (OVR LipSync) viseme names.</summary>
        public static readonly string[] VisemeNames =
        {
            "viseme_sil", "viseme_PP", "viseme_FF", "viseme_TH", "viseme_DD",
            "viseme_kk", "viseme_CH", "viseme_SS", "viseme_nn", "viseme_RR",
            "viseme_aa", "viseme_E", "viseme_I", "viseme_O", "viseme_U"
        };

        public static readonly UMABlendShapeExpressionPreset[] All =
        {
            UMABlendShapeExpressionPreset.VRKit,
            UMABlendShapeExpressionPreset.Legacy,
            UMABlendShapeExpressionPreset.Salsa,
            UMABlendShapeExpressionPreset.Custom
        };

        public static List<UMAEmulatedBlendShape> Create(
            UMABlendShapeExpressionPreset preset)
        {
            switch (preset)
            {
                case UMABlendShapeExpressionPreset.VRKit: return CreateVRKit();
                case UMABlendShapeExpressionPreset.Legacy: return CreateLegacy();
                case UMABlendShapeExpressionPreset.Salsa: return CreateSalsa();
                default: return new List<UMAEmulatedBlendShape>();
            }
        }

        public static string GetDisplayName(UMABlendShapeExpressionPreset preset)
        {
            switch (preset)
            {
                case UMABlendShapeExpressionPreset.VRKit: return "VRKit (ARKit 52 + visemes)";
                case UMABlendShapeExpressionPreset.Legacy: return "Legacy (UMABlendShapeExpressions)";
                case UMABlendShapeExpressionPreset.Salsa: return "SALSA LipSync";
                default: return "Custom";
            }
        }

        public static string GetDescription(UMABlendShapeExpressionPreset preset)
        {
            switch (preset)
            {
                case UMABlendShapeExpressionPreset.VRKit:
                    return "The standard face-tracking set: the 52 ARKit blendshapes " +
                        "(eyeBlinkLeft, jawOpen, mouthSmileLeft, ...) and the 15 " +
                        "Oculus visemes (viseme_sil ... viseme_U). Use with face " +
                        "tracking, VR avatar and lip-sync tools.";
                case UMABlendShapeExpressionPreset.Legacy:
                    return "Exactly the 53 \"UMA Player ...\" blendshapes and " +
                        "mappings of the old UMABlendShapeExpressions component, " +
                        "for setups made with it.";
                case UMABlendShapeExpressionPreset.Salsa:
                    return "SALSA LipSync Suite: the 7 OneClick visemes (w, t, f, " +
                        "th, ow, ee, oo), the 8 EmoteR emotes and eyelid blinks, " +
                        "named SALSA_<name>. Pick them in SALSA, EmoteR and Eyes " +
                        "as blendshape controllers.";
                default:
                    return "Starts empty. Add each blendshape and the expressions " +
                        "it plays.";
            }
        }

        // Two-sided channel, neutral 0.5: weight 100 moves toward 1.
        private static UMABlendShapeExpressionDriver Up(string id,
            float amount = 1f) =>
            new UMABlendShapeExpressionDriver(id, 0.5f, 0.5f + 0.5f * amount);

        // Two-sided channel, neutral 0.5: weight 100 moves toward 0.
        private static UMABlendShapeExpressionDriver Down(string id,
            float amount = 1f) =>
            new UMABlendShapeExpressionDriver(id, 0.5f, 0.5f - 0.5f * amount);

        // One-sided channel, neutral 0 (visemes).
        private static UMABlendShapeExpressionDriver On(string id,
            float amount = 1f) =>
            new UMABlendShapeExpressionDriver(id, 0f, amount);

        private static UMAEmulatedBlendShape S(string name,
            params UMABlendShapeExpressionDriver[] drivers) =>
            new UMAEmulatedBlendShape(name, drivers);

        private static List<UMAEmulatedBlendShape> CreateVRKit()
        {
            List<UMAEmulatedBlendShape> list = new List<UMAEmulatedBlendShape>(67);
            string[] sides = { "Left", "Right" };
            string[] lower = { "left", "right" };

            for (int s = 0; s < 2; s++)
            {
                string side = sides[s];
                string ch = lower[s];
                list.Add(S("eyeBlink" + side, Down(ch + "EyeOpen_Close")));
                list.Add(S("eyeLookDown" + side, Down(ch + "EyeUp_Down")));
                list.Add(S("eyeLookIn" + side, Up(ch + "EyeIn_Out")));
                list.Add(S("eyeLookOut" + side, Down(ch + "EyeIn_Out")));
                list.Add(S("eyeLookUp" + side, Up(ch + "EyeUp_Down")));
                list.Add(S("eyeSquint" + side,
                    Down(ch + "CheekPuff_Squint", 0.6f),
                    Down(ch + "EyeOpen_Close", 0.25f)));
                list.Add(S("eyeWide" + side, Up(ch + "EyeOpen_Close")));
            }

            list.Add(S("jawForward", Up("jawForward_Back")));
            list.Add(S("jawLeft", Up("jawLeft_Right")));
            list.Add(S("jawRight", Down("jawLeft_Right")));
            list.Add(S("jawOpen", Up("jawOpen_Close")));

            list.Add(S("mouthClose", Down("jawOpen_Close", 0.5f)));
            list.Add(S("mouthFunnel", Down("mouthNarrow_Pucker", 0.7f),
                Up("jawOpen_Close", 0.2f)));
            list.Add(S("mouthPucker", Up("mouthNarrow_Pucker")));
            list.Add(S("mouthLeft", Up("mouthLeft_Right")));
            list.Add(S("mouthRight", Down("mouthLeft_Right")));
            list.Add(S("mouthSmileLeft", Up("leftMouthSmile_Frown")));
            list.Add(S("mouthSmileRight", Up("rightMouthSmile_Frown")));
            list.Add(S("mouthFrownLeft", Down("leftMouthSmile_Frown")));
            list.Add(S("mouthFrownRight", Down("rightMouthSmile_Frown")));
            list.Add(S("mouthDimpleLeft", Up("leftMouthSmile_Frown", 0.3f)));
            list.Add(S("mouthDimpleRight", Up("rightMouthSmile_Frown", 0.3f)));
            list.Add(S("mouthStretchLeft", Down("leftMouthSmile_Frown", 0.3f),
                Down("leftLowerLipUp_Down", 0.3f)));
            list.Add(S("mouthStretchRight", Down("rightMouthSmile_Frown", 0.3f),
                Down("rightLowerLipUp_Down", 0.3f)));
            list.Add(S("mouthRollLower", Up("leftLowerLipUp_Down", 0.5f),
                Up("rightLowerLipUp_Down", 0.5f)));
            list.Add(S("mouthRollUpper", Down("leftUpperLipUp_Down", 0.5f),
                Down("rightUpperLipUp_Down", 0.5f)));
            list.Add(S("mouthShrugLower", Up("leftLowerLipUp_Down"),
                Up("rightLowerLipUp_Down")));
            list.Add(S("mouthShrugUpper", Up("leftUpperLipUp_Down", 0.5f),
                Up("rightUpperLipUp_Down", 0.5f)));
            list.Add(S("mouthPressLeft", Up("leftLowerLipUp_Down", 0.3f),
                Down("leftUpperLipUp_Down", 0.3f)));
            list.Add(S("mouthPressRight", Up("rightLowerLipUp_Down", 0.3f),
                Down("rightUpperLipUp_Down", 0.3f)));
            list.Add(S("mouthLowerDownLeft", Down("leftLowerLipUp_Down")));
            list.Add(S("mouthLowerDownRight", Down("rightLowerLipUp_Down")));
            list.Add(S("mouthUpperUpLeft", Up("leftUpperLipUp_Down")));
            list.Add(S("mouthUpperUpRight", Up("rightUpperLipUp_Down")));

            list.Add(S("browDownLeft", Down("leftBrowUp_Down")));
            list.Add(S("browDownRight", Down("rightBrowUp_Down")));
            list.Add(S("browInnerUp", Up("midBrowUp_Down")));
            list.Add(S("browOuterUpLeft", Up("leftBrowUp_Down")));
            list.Add(S("browOuterUpRight", Up("rightBrowUp_Down")));

            list.Add(S("cheekPuff", Up("leftCheekPuff_Squint"),
                Up("rightCheekPuff_Squint")));
            list.Add(S("cheekSquintLeft", Down("leftCheekPuff_Squint")));
            list.Add(S("cheekSquintRight", Down("rightCheekPuff_Squint")));

            list.Add(S("noseSneerLeft", Up("noseSneer", 0.5f)));
            list.Add(S("noseSneerRight", Up("noseSneer", 0.5f)));

            list.Add(S("tongueOut", Up("tongueOut")));

            for (int i = 0; i < VisemeNames.Length; i++)
                list.Add(S(VisemeNames[i], On(VisemeNames[i])));
            return list;
        }

        /// <summary>
        /// The old component's shapes and mappings. It wrote signed legacy values
        /// (-1 to 1, stored as value * 0.5 + 0.5), e.g. jawLeft_Right =
        /// (Jaw Left - Jaw Right) / 100, so each shape moves its channel from
        /// neutral toward 1 or 0.
        /// </summary>
        private static List<UMAEmulatedBlendShape> CreateLegacy()
        {
            const string p = LegacyPrefix;
            return new List<UMAEmulatedBlendShape>(53)
            {
                S(p + "Eyes Left", Down("leftEyeIn_Out"), Up("rightEyeIn_Out")),
                S(p + "Eyes Right", Up("leftEyeIn_Out"), Down("rightEyeIn_Out")),
                S(p + "Eyes Up", Up("leftEyeUp_Down"), Up("rightEyeUp_Down")),
                S(p + "Eyes Down", Down("leftEyeUp_Down"), Down("rightEyeUp_Down")),
                S(p + "Left Eyelid", Down("leftEyeOpen_Close")),
                S(p + "Right Eyelid", Down("rightEyeOpen_Close")),

                S(p + "Neck Left", Up("neckLeft_Right")),
                S(p + "Neck Right", Down("neckLeft_Right")),
                S(p + "Neck Up", Up("neckUp_Down")),
                S(p + "Neck Down", Down("neckUp_Down")),
                S(p + "Neck Tilt Left", Up("neckTiltLeft_Right")),
                S(p + "Neck Tilt Right", Down("neckTiltLeft_Right")),

                S(p + "Head Left", Up("headLeft_Right")),
                S(p + "Head Right", Down("headLeft_Right")),
                S(p + "Head Up", Up("headUp_Down")),
                S(p + "Head Down", Down("headUp_Down")),
                S(p + "Head Tilt Left", Up("headTiltLeft_Right")),
                S(p + "Head Tilt Right", Down("headTiltLeft_Right")),

                S(p + "Smile Left", Up("leftMouthSmile_Frown")),
                S(p + "Smile Right", Up("rightMouthSmile_Frown")),
                S(p + "Frown Left", Down("leftMouthSmile_Frown")),
                S(p + "Frown Right", Down("rightMouthSmile_Frown")),

                S(p + "Jaw Open", Up("jawOpen_Close")),
                S(p + "Jaw Forward", Up("jawForward_Back")),
                S(p + "Jaw Left", Up("jawLeft_Right")),
                S(p + "Jaw Right", Down("jawLeft_Right")),

                S(p + "Mouth Up", Up("mouthUp_Down")),
                S(p + "Mouth Down", Down("mouthUp_Down")),
                S(p + "Mouth Left", Up("mouthLeft_Right")),
                S(p + "Mouth Right", Down("mouthLeft_Right")),
                S(p + "Mouth Narrow", Down("mouthNarrow_Pucker")),
                S(p + "Mouth Pucker", Up("mouthNarrow_Pucker")),
                S(p + "Tongue Up", Up("tongueUp_Down")),

                S(p + "Left Lower Lip Up", Up("leftLowerLipUp_Down")),
                S(p + "Left Lower Lip Down", Down("leftLowerLipUp_Down")),
                S(p + "Right Lower Lip Up", Up("rightLowerLipUp_Down")),
                S(p + "Right Lower Lip Down", Down("rightLowerLipUp_Down")),

                S(p + "Left Upper Lip Up", Up("leftUpperLipUp_Down")),
                S(p + "Left Upper Lip Down", Down("leftUpperLipUp_Down")),
                S(p + "Right Upper Lip Up", Up("rightUpperLipUp_Down")),
                S(p + "Right Upper Lip Down", Down("rightUpperLipUp_Down")),

                S(p + "Left Cheek Out", Up("leftCheekPuff_Squint")),
                S(p + "Left Cheek Squint", Down("leftCheekPuff_Squint")),
                S(p + "Right Cheek Out", Up("rightCheekPuff_Squint")),
                S(p + "Right Cheek Squint", Down("rightCheekPuff_Squint")),

                S(p + "Nose Sneer", Up("noseSneer")),
                S(p + "Brows In", Up("browsIn")),

                S(p + "Right Brow Up", Up("rightBrowUp_Down")),
                S(p + "Right Brow Down", Down("rightBrowUp_Down")),
                S(p + "Left Brow Up", Up("leftBrowUp_Down")),
                S(p + "Left Brow Down", Down("leftBrowUp_Down")),
                S(p + "Mid Brow Up", Up("midBrowUp_Down")),
                S(p + "Mid Brow Down", Down("midBrowUp_Down")),
            };
        }

        private static List<UMAEmulatedBlendShape> CreateSalsa()
        {
            const string p = SalsaPrefix;
            return new List<UMAEmulatedBlendShape>(17)
            {
                // SALSA visemes, smallest to largest mouth shape.
                S(p + "w", On("viseme_PP")),
                S(p + "t", On("viseme_DD")),
                S(p + "f", On("viseme_FF")),
                S(p + "th", On("viseme_TH")),
                S(p + "ow", On("viseme_O")),
                S(p + "ee", On("viseme_E")),
                S(p + "oo", On("viseme_U")),

                // EmoteR emotes.
                S(p + "exasper", Up("midBrowUp_Down", 0.6f), Up("browsIn", 0.4f),
                    Down("leftMouthSmile_Frown", 0.3f),
                    Down("rightMouthSmile_Frown", 0.3f)),
                S(p + "soften", Up("leftMouthSmile_Frown", 0.3f),
                    Up("rightMouthSmile_Frown", 0.3f),
                    Down("leftEyeOpen_Close", 0.2f),
                    Down("rightEyeOpen_Close", 0.2f)),
                S(p + "browsUp", Up("leftBrowUp_Down"), Up("rightBrowUp_Down"),
                    Up("midBrowUp_Down")),
                S(p + "browUp", Up("leftBrowUp_Down")),
                S(p + "squint", Down("leftCheekPuff_Squint"),
                    Down("rightCheekPuff_Squint"),
                    Down("leftEyeOpen_Close", 0.3f),
                    Down("rightEyeOpen_Close", 0.3f)),
                S(p + "focus", Up("browsIn"), Down("leftBrowUp_Down", 0.3f),
                    Down("rightBrowUp_Down", 0.3f)),
                S(p + "flare", Up("noseSneer", 0.6f)),
                S(p + "scrunch", Up("noseSneer"), Up("leftUpperLipUp_Down", 0.4f),
                    Up("rightUpperLipUp_Down", 0.4f),
                    Down("leftCheekPuff_Squint", 0.4f),
                    Down("rightCheekPuff_Squint", 0.4f)),

                // Eyes module eyelids.
                S(p + "blinkLeft", Down("leftEyeOpen_Close")),
                S(p + "blinkRight", Down("rightEyeOpen_Close")),
            };
        }

        /// <summary>Every expression id used by any sample, sorted.</summary>
        public static List<string> GetAllExpressionIds()
        {
            SortedSet<string> ids =
                new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int p = 0; p < All.Length; p++)
            {
                List<UMAEmulatedBlendShape> shapes = Create(All[p]);
                for (int i = 0; i < shapes.Count; i++)
                    for (int d = 0; d < shapes[i].expressions.Count; d++)
                        if (!string.IsNullOrWhiteSpace(
                            shapes[i].expressions[d].expression))
                            ids.Add(shapes[i].expressions[d].expression);
            }
            return new List<string>(ids);
        }
    }
}
