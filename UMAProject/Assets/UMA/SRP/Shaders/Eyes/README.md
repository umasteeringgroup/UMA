# UMA Eye Iris — URP

`UMA/URP/Eye Iris` (`UMA3EyeIris.shader`) colours the iris of a UMA 3 eye with more than one colour, the way real irises are coloured: a colour around the pupil, a ring (collarette), a ring at the outer edge (limbal ring), and borders that follow the radial fibres. The colour of the sclera and the pupil is not changed. The shader also shades the eye where the socket and the upper lid keep light off it (see [Eye socket shading](#eye-socket-shading)). For Unity 6.3 / URP 17.3 and newer.

The UMA 3 eye overlays (`UMA30_Eyes_Fem_Eyes` and `UMA30_Eyes_Iris`) use this shader through the UMA Material `UMA3_EyeIris`, so every UMA 3 race has it. An `Eyes` color with no iris parameters looks as it did before.

## Choosing an iris

An iris is two independent choices, both stored as shader parameters on the character's `Eyes` shared color:

- **Pattern** (`_IrisPattern`): where the colours go.
- **Colour set**: the `Eyes` color itself (the body of the iris) plus `_IrisInnerColor`, `_IrisRingColor` and `_IrisLimbalColor`.

Any pattern works with any colour set. A pattern that has no place for one of the colours leaves that colour out.

The quickest way is to pick one of the example entries in `Assets/UMA/SRP/Colors/EyesColors.asset`: **Hazel Gold-Green**, **Amber Halo**, **Grey-Green Collarette** and **Blue Gold Starburst**. Each sets a colour set and a pattern. To change only the pattern, change `_IrisPattern` in the color's parameters on the avatar (or in the table) and rebuild; to change only the colours, edit the color and the three colour parameters.

### Patterns

| `_IrisPattern` | Name | What it does |
| --- | --- | --- |
| 0 | Custom | Uses the pattern sliders of the material (see [Custom pattern](#custom-pattern)). |
| 1 | Plain | The `Eyes` color with the outer ring only. |
| 2 | Hazel | The inner colour around the pupil, fading out in a broad, ragged band. |
| 3 | Central | A small, fairly even disc of the inner colour around the pupil (central heterochromia). |
| 4 | Collarette | A thin, broken ring of the ring colour around the pupil. No inner colour. |
| 5 | Starburst | The inner colour runs outward in long spikes along the fibres. |
| 6 | Halo | The inner colour at the pupil, a ring around it and a wide outer ring. |
| 7 | Rings | The inner colour out to a clear ring halfway across the iris. |

### Colour set

| Parameter | Type | Meaning |
| --- | --- | --- |
| the `Eyes` color (and its additive color) | Color | The body of the iris. This is the whole iris when no other colour is set. |
| `_IrisInnerColor` | Color | The colour around the pupil. |
| `_IrisRingColor` | Color | The colour of the collarette ring. |
| `_IrisLimbalColor` | Color | The colour of the ring at the outer edge of the iris. |

The **alpha** of each of the three colours is how much of it is used: 0 leaves it out, 1 uses it fully. All three default to alpha 0, which is why an `Eyes` color without parameters is a plain, single-colour iris.

The colours multiply the iris texture, so its fibres stay visible. The texture is dark, which makes strong, fairly light colours the ones that read well; use the color's additive value to lift the whole iris.

### Adding the parameters to a color

In a Shared Color Table (or on a color of the avatar), open the color's shader parameters and add:

- a **Float** named `_IrisPattern` (a pattern number from the table above);
- a **Color** for each of `_IrisInnerColor`, `_IrisRingColor` and `_IrisLimbalColor` that you want to use, with alpha above 0.

A parameter that is not added keeps the material's value, so leaving a colour out is the same as alpha 0.

## Custom pattern

With `_IrisPattern` at 0 the pattern comes from these properties of the `UMA3_EyeIris` material. They can also be added to a color as Float parameters. Positions run from 0 at the pupil edge to 1 at the outer edge of the iris.

| Property | Meaning |
| --- | --- |
| `_IrisBlendPosition` | How far out the inner colour reaches. |
| `_IrisBlendSoftness` | Width of the change from the inner colour to the `Eyes` color. |
| `_IrisStreaks` | How far the colour borders follow the radial fibres. 0 gives circles. |
| `_IrisRingPosition` | Where the collarette ring sits. |
| `_IrisRingWidth` | Width of the collarette ring. |
| `_IrisRingIrregularity` | 0 is an even ring; 1 wanders, varies in width and breaks up. |
| `_IrisLimbalWidth` | Width of the outer ring. |
| `_IrisLimbalSoftness` | 0 is a hard inner edge; 1 fades over the whole width. |

Two properties apply to every pattern: `_IrisSeed` gives a different arrangement of the streaks and ring breaks, and `_IrisFibreInfluence` sets how much the borders follow the bright fibres of the iris texture.

## Eye socket shading

A real eye sits in its socket under a lid and lashes, so the eye white is darker than the skin around it, most of all in the corners and under the upper lid. The eye mesh has nothing that casts that shadow, and an evenly lit eye white comes out brighter than the face, which makes a character stare. The shader darkens the eye itself to stand in for it. These properties of the `UMA3_EyeIris` material set how much; they can also be added to a color as Float parameters. Distances are in iris radii from the centre of the iris (1 is the edge of the iris).

| Property | Default | Meaning |
| --- | --- | --- |
| `_EyeSocketShade` | 0.8 | How dark the eye gets toward the corners. 0 turns it off. |
| `_EyeSocketShadeStart` | 0.8 | Where that darkening starts. |
| `_EyeSocketShadeEnd` | 1.7 | Where it reaches full strength. |
| `_EyeLidShade` | 0.5 | How dark the top of the eye gets, under the upper lid. 0 turns it off. |
| `_EyeLowerLidShade` | 0.35 | How dark the bottom of the eye gets, against the lower lid. 0 turns it off. With the top shaded and the bottom not, the eye white shows as a bright crescent along the lower lid. |

Set `_EyeSocketShade`, `_EyeLidShade` and `_EyeLowerLidShade` to 0 for an eye lit as it was before this was added. The shade darkens the lit result (colour and highlight), not the albedo: the **Albedo** view and baked lighting are unchanged. It is fixed to the eyeball, so it turns with the eye rather than staying under the lid; for the small angles of a normal gaze that does not show.

## How it works

`UMA3_EyeIris` is a UMA Material in **Use Existing Textures** mode, so the eyes are not put on a texture atlas: the mesh keeps the eye slot's own UVs, where the iris is a circle around the centre of the texture. The shader lays the iris overlay over the eye base itself, as UMA's atlas does: `base × (1 − iris alpha) + (iris × colour + additive) × iris alpha`. UMA fills in the inputs from the recipe:

| Property | Set from |
| --- | --- |
| `_BaseMap`, `_BumpMap` | The first overlay of the eye slot (eye base and normal map). |
| `_BaseMap1` | The second overlay (the iris): RGB is the fibre detail, alpha is the iris area. |
| `_Tint0_0`, `_Add0_0` | The first overlay's color (`Sclera`). |
| `_Tint1_0`, `_Add1_0` | The second overlay's color (`Eyes`). |
| `_UV_Offset1` | The second overlay's rectangle on the slot. |
| `_OverlayCount` | The number of overlays. With one overlay the shader draws the eye base only. |

The iris area is the alpha of the iris texture. Nothing is coloured outside it, which is what keeps the colour of the sclera and pupil untouched.

`_IrisRadii` describes the iris texture: X is the pupil radius, Y the iris radius and Z, W the centre, in the iris texture's UV. The default fits `Fem_Eyes_Iris`. Change it on the material when you use an iris texture with a different layout.

**View** (`_EyeDebug`) on the material shows the albedo, the iris area, or the three colour zones (red inner, green ring, blue outer ring).

## Notes

- Because the eyes are no longer on the atlas they shared with the inner mouth, a UMA 3 character has one more material.
- Both eyes use the same UVs, so both get the same arrangement of streaks.
- The shader is one-sided and opaque, has shadow, depth, depth-normals, meta and motion-vector passes, and is compatible with the SRP Batcher.
- **HDRP:** the shader is URP only. Under HDRP the `UMA3_EyeIris` UMA Material falls back to the standard lit material, which draws the eye base texture without the `Eyes` color. An HDRP version of the shader is still to be written.
