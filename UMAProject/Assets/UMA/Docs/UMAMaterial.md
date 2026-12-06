# UMA Materials

A `UMAMaterial` connects UMA content to a Unity material and shader. It tells UMA whether textures are composited, how texture channels map to shader properties, and which generated texture settings to use.

Slots and overlays that are intended to work together must use compatible UMA Materials.

## UMA Material and Unity Material

These are different assets:

- The Unity material contains the shader and its default properties.
- The `UMAMaterial` wraps that material with UMA generation rules.

Create one with:

`Assets > Create > UMA > Core > Material`

Assign the ordinary Unity material to `Default Material`. HDRP content can also provide the HDRP material fields shown by the inspector.

Use the **Inspect** button beside an assigned material to open its Inspector. Unassigned fields have disabled Inspect buttons.

## Material Types

### Atlas

UMA composites compatible slots and overlays into texture atlases. Each material channel produces its own atlas texture.

Use Atlas when:

- Several body or clothing slots should share generated textures.
- Overlay layering and colorization are required.
- Reducing material and draw-call count is important.

Atlas generation costs temporary render texture memory and GPU work. Atlas resolution and fitting behavior are controlled by the generator. See [UMA Generator Setup](UMAGeneratorSetup.md) for Best Fit Square, Multiple Heuristics, and the separate runtime/editor resolutions.

### No Atlas

The inspector calls this `No Atlas`. UMA still composites overlay layers and colors, but generates one texture per channel instead of packing several slot regions into an atlas.

Use it when:

- The content needs overlay compositing but not atlas packing.
- A slot should retain a full texture layout.
- Atlas UV packing is undesirable.

### Use Existing Material

UMA uses the assigned material directly. There are no UMA texture channels, layer compositing, or generated texture colorization.

Use it for:

- Materials already authored as complete Unity materials
- Specialized shader workflows
- Content that should not create per-character textures

Changing the shared source material affects every renderer that uses it unless the project creates a separate material instance.

### Use Existing Textures

UMA creates a material and assigns overlay textures directly to the matching properties. It does not composite overlay layers. Overlay color channel zero can tint the result.

Use it when:

- Texture generation should be skipped.
- Each slot already has final textures.
- Layered overlays are not required.

### Second Pass

Atlas, No Atlas and Use Existing Textures materials can name a **Second Pass** (and an **HDRP Second Pass**, used in HDRP when set). UMA draws the same triangles twice, first with the Default Material and then with the second pass, for example a cutout pass followed by a blended pass for hair or brows. Both passes get the same textures: the generated atlas or No Atlas textures, or the overlay's own textures for Use Existing Textures. A channel's texture reaches the second pass only when its shader has the same texture property name. Atlas packs compatible slots into one texture set and one pair of materials. No Atlas makes one texture set and pair for each distinct overlay list.

Use Existing Material has no second pass. Switching a material to it clears both second-pass fields; switching between the other three types keeps them.

## Hair materials and Configure UMA

**UMA > Welcome to UMA > Configure UMA** lists skin and hair materials separately. Maximum Speed switches selected compatible skin materials to Atlas and keeps only an existing opaque Alpha Clip pass for selected compatible hair materials. It backs up the default and HDRP material references, including both second-pass fields, on the UMAMaterial before changing assignments. Repeated Speed setup preserves the first backup.

Maximum Fidelity switches compatible skin materials to No Atlas, restores the backed-up hair assignments, and clears the backup. Hair configurations without a compatible Alpha Clip pass are preserved and reported. These operations change UMAMaterial references; they do not rewrite the source Unity material, shader, or texture assets. See [Configure UMA](UMAGeneratorSetup.md) for automatic editor rebuilds and the full preset behavior.

## Generated Texture Settings

Atlas and No Atlas materials expose:

- `Generate Mip Maps`
- `Mip Map Bias`
- `Aniso Level`
- `Texture Filter Mode`
- `Mask with Current Color`
- `Mask Multiplier`

Mipmaps improve downsampling stability and usually belong on character textures. They increase texture memory. Test the result on the final platform and shader.

`Mask with Current Color` fills transparent surroundings with a related color before compositing. This can reduce dark or bright fringes around alpha-blended hair and similar assets.

## Texture Channels

Each channel describes one generated or assigned texture.

Important fields include:

- `Channel Type`
- `Texture Format`
- `Material Property Name`
- `Convert RenderTexture`
- `Texture Compression`
- `Down Sample`
- `Use Existing Texture For Channel`
- `NonShader Texture`
- `Channel Layout` (editor only; used by Overlay Painter and other texture tools)
- `Overlay Painter Physical Output / Import` (editor only)

The channel order is also the order used by every assigned `OverlayDataAsset`.

### Overlay Painter channel layout

Each material channel has editor-only RGBA metadata describing what the shader reads from the physical texture. Overlay Painter uses this layout to expose logical authoring channels, unpack channel-packed textures for painting, and repack them for material preview and export. This metadata is excluded from player builds.

The default `Automatic` mode recognizes the common Unity and UMA conventions, including:

| Texture/property | R | G | B | A |
|---|---|---|---|---|
| Base color (`_BaseMap`, `_MainTex`, albedo/diffuse) | Albedo | Albedo | Albedo | Opacity, plus Smoothness when the material selects base-alpha smoothness |
| Normal/bump | Normal | Normal | Normal | Unused |
| HDRP/UMA mask map (`_MaskMap`) | Metallic | Ambient Occlusion | Detail Mask | Smoothness |
| HDRP detail map (`_DetailMap`) | Detail Albedo | Detail Normal Y | Detail Smoothness | Detail Normal X |
| Metallic/gloss (`_MetallicGlossMap`) | Metallic | Unused | Unused | Smoothness |
| Specular/gloss (`_SpecGlossMap`, `_SpecularMap`) | Specular | Specular | Specular | Smoothness |
| Standalone occlusion (`_OcclusionMap`) | Unused | Ambient Occlusion | Unused | Unused |
| Roughness | Roughness | Unused | Unused | Unused |
| Emission/emissive | Emission | Emission | Emission | Unused |

`Smoothness` is converted to Overlay Painter's logical `Roughness` channel when unpacked, then inverted again when repacked. Components that the painter does not currently expose, such as opacity, specular, detail mask, height, or thickness, are still documented by the layout and preserved from the source physical texture.

A component can have more than one meaning. For example, a base texture's alpha can drive both opacity and smoothness. The inspector therefore presents each RGBA value as a flags field.

Choose `Custom` when a shader uses a project-specific convention. `Customize Detected Layout` copies the current automatic result into editable fields. `Detect Again` replaces those custom fields from the current shader convention, while `Use Automatic` returns to live inference. Changing these values affects editor authoring/packing only; it does not change how the shader itself samples the texture.

Always verify custom Shader Graphs and hand-written shaders against their source. Property names are useful defaults, but the shader's actual component sampling is authoritative.

### Overlay Painter physical output and import

Each material channel also has an editor-only output contract. `Automatic` derives the encoded file type, importer type, color space, alpha handling, normal convention, mipmaps, compression, filtering, anisotropy, and maximum texture size from the effective RGBA layout and the `UMAMaterial`. `Custom` exposes those values plus optional Unity TextureImporter platform overrides for project-specific shaders and delivery requirements. Existing `UMAMaterial` assets remain in Automatic mode until explicitly customized.

Overlay Painter compiles the selected `UMAMaterial`, active URP/HDRP material, shader properties, channel layouts, sources, texture formats, and GPU packing support into one capability descriptor. The same descriptor creates logical paint channels, controls preview packing, and configures physical export files and importers. Unsupported pipelines, missing or non-texture shader properties, ambiguous component meanings, and unsafe color/import combinations are reported before painting; warnings identify preserved but currently non-editable meanings.

The `UMAMaterial` inspector previews the effective R/G/B/A layout and output/import contract. The export window repeats that resolved physical-texture table with diagnostics so the packed result is visible before files are written. Built-in/Standard is not a certified Overlay Painter workflow; use the active URP or HDRP material selected by the `UMAMaterial`.

### Channel types

- `Texture`: ordinary texture data.
- `NormalMap`: normal-map compositing with the correct neutral background.
- `MaterialColor`: material color rather than a generated texture.
- `TintedTexture`: direct texture assignment with overlay tinting.
- `DiffuseTexture`: diffuse/base-color texture processing.
- `DetailNormalMap`: detail normal processing.

Choose the type that matches both the source data and the shader's expectations.

### Material Property Name

Enter the exact shader property, such as `_BaseMap`, `_BumpMap`, or another project property. The inspector warns when the property is not present on the assigned shader.

Property names are case-sensitive.

### Down Sample

Downsampling reduces the generated resolution for a channel. This is useful when a mask or secondary map does not need the same detail as albedo or normals.

Test it at the intended camera distance. Small masks can tolerate more reduction than high-frequency normal maps.

### Convert RenderTexture

This converts the generated render texture into a `Texture2D`, allowing compression and CPU-side texture use. Conversion adds generation time and allocation cost.

Leave it off unless the channel needs conversion or compression.

### Use Existing Texture For Channel

For supported channel types on Atlas or No Atlas materials, this bypasses compositing and assigns an overlay texture directly.

UMA skips:

- Render texture allocation
- Overlay compositing
- Post-processing
- Downsampling
- Compression for that channel

Later overlay textures overwrite earlier textures assigned to the same material property.

This is useful for an independent channel that should remain untouched, but it changes the layering model. Do not enable it on a channel that needs several overlays blended together.

### NonShader Texture

A non-shader texture participates in UMA texture generation but is not assigned to a shader property. It can support UV lookup or project-specific runtime data.

Leave the material property name empty for a non-shader channel.

## Overlay Compatibility

An overlay using a UMA Material should have:

- The same number of texture entries as the material channels, unless it is intentionally an additional partial overlay.
- Textures in the same channel order.
- Correct import types, especially for normal maps.
- Blend modes appropriate for each channel.

The `OverlayDataAsset` inspector labels each entry with the UMA Material property name and warns about count mismatches.

## Slot Grouping

During generation, compatible slots that use the same UMA Material and renderer configuration can be grouped. Accidentally assigning a duplicate UMA Material asset with different settings can split renderers or atlases.

Reuse a deliberate material definition for content that should combine.

## Shared Colors and Shader Properties

Shared colors can tint overlay channels and can also carry material property-block values. The UMA Material's shader parameter and keyword authoring tools support those workflows.

Use shared material properties when a value should change per avatar without generating a new texture, such as:

- Skin shader parameters
- Wetness
- Emission strength
- Detail intensity

See [WardrobeRecipeEditor.md](WardrobeRecipeEditor.md) for shared-color authoring.

### A color with both a multiplier and shader parameters

A shared color always applies everything it carries: its **multiplier** and **additive** colors tint the overlay's texture while the textures are combined, and its **shader parameters** are set on the generated material. Nobody chooses between them. A skin color can tint the skin texture and set the skin shader's scattering values at once.

One case needs care: a shader that takes the color itself from a parameter, such as the hair shader's `_BaseColor`. If such a color also had a multiplier, the hair would be colored twice, once in the texture and once by the shader. Hair colors therefore used to leave the multiplier white, and that left everything else that follows the `Hair` color untinted: brows, beard stubble and hair that are painted into the skin texture, where the hair shader's parameters mean nothing.

**Parameters Replace Color Multiplier**, a checkbox at the top of the UMA Material, solves this. Turn it on for a material whose shader is colored by a parameter. It then works like this:

| The overlay's material | The color sets a color parameter the shader has | The color has only a multiplier |
| --- | --- | --- |
| Checkbox off (the default) | The multiplier tints the texture and the parameters are set | The multiplier tints the texture |
| Checkbox on | The parameters are set; the first channel's color multiplier is skipped | The multiplier tints the texture, so an older color still works |

So one `Hair` color can carry both a real multiplier and the hair shader's parameters. The hair shader uses the parameters, and brows or stubble painted into the skin use the multiplier.

Details:

- Only the first channel's color is skipped. Its alpha, the additive colors and the other channels' multipliers still apply.
- "A color parameter the shader has" is checked by name against the material's shader, so a parameter the shader does not have never switches the multiplier off.
- The checkbox is on for the hair materials UMA ships (`UMA3Hair`, `UMA3Hair_SinglePass`, `UMAMaterial_UMA_URP_HAIR`, `UMA2_Hair`, `UMA2Hair`, `UMA2Hair_UET`, `UMA_Mesh_Hair_DoubleSided`) and for the materials that brows, lashes and some beards are built with (`Eyebrows Transparent`, `UMAMaterial_UMA_SRP_CutoutDiffuse`, `UMAMaterial_UMA_SRP_DiffuseAlpha`, `UMA_Diffuse_Normal_Metallic`), all of which receive the hair color through `_BaseColor`.
- The four `HairColors` tables carry a multiplier that matches each color's display color.

To set up your own content:

1. On a hair material of your own whose shader is colored by a parameter, turn on **Parameters Replace Color Multiplier**.
2. Give each hair color a multiplier. In a Shared Color Table, **Utilities > Fill White Multipliers From Display Color** does every color at once. On one color, open **Display Color** and click **Use Display Color As Multiplier**. Then adjust the multiplier if brows should be darker or lighter than the hair.
3. Run **UMA > Tools > Colors > Report Color Tint Problems**. It lists overlays that a table's colors leave untinted (white multiplier, and a shader without the color's parameters) and overlays that are tinted twice (a multiplier and a parameter on a material with the checkbox off).

Characters already in a scene keep their own copy of each color. The fill command also updates the avatars of the open scenes; rebuild them to see the change, and pick the hair color again on characters saved elsewhere.

## Render Pipeline Materials

Import the appropriate UMA shader package for Built-in, URP, or HDRP. Verify that:

- The Unity material uses a valid shader for the active pipeline.
- The UMA Material references the correct pipeline material.
- Every channel property exists on that shader.
- Default textures and keywords are appropriate.

Pink output indicates a shader or render-pipeline problem, not an overlay compositing problem.

## Performance Guidance

- Atlas: best batching potential, highest generation work.
- No Atlas: retains compositing without atlas packing.
- Use Existing Textures: avoids compositing but may use more materials or renderers.
- Use Existing Material: lowest UMA texture work, least per-avatar texture customization.
- Downsample secondary channels when quality permits.
- Avoid converting render textures unless required.
- Use direct existing channels only when the channel does not need layered composition.
- Keep material variants intentional so compatible slots combine.

See [UMAGeneratorSetup.md](UMAGeneratorSetup.md).

## Troubleshooting

### A texture channel stays on the template material

Check the exact material property name, channel count, overlay texture entry, and material type. Confirm that the channel is not an unsupported direct-existing configuration.

### The normal map looks flat or incorrect

Use a `NormalMap` or `DetailNormalMap` channel as appropriate and import the source as a Unity normal map.

### Mipmaps are black or disappear at distance

Verify generator conversion settings, UMA Material mipmap generation, render texture conversion, and the shader's sampling path.

### Several overlays do not blend

`Use Existing Textures` and direct-existing channels do not provide the same compositing behavior as generated channels.

### Similar slots produce separate renderers

Compare UMA Material assets, Unity material references, renderer assets, and material settings. They must be compatible to combine.

## Related Guides

- [OverlayDataAsset.md](OverlayDataAsset.md)
- [SlotDataAsset.md](SlotDataAsset.md)
- [ContentCreation.md](ContentCreation.md)
- [UMAGeneratorSetup.md](UMAGeneratorSetup.md)
