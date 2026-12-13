# What's New in UMA 3

## UMA 3.1f7 — changes since 3.1f6

Package version **3.1.7**, for **Unity 6.3 and newer**. This overview covers the update from the `v3.1.6` release (package version 3.1.6). The [3.1.7 changelog](../CHANGELOG.md#31f7-package-version-317) is the complete change list; the 3.1f6 overview and earlier additions remain below.

- **One hair color for hair, brows and stubble.** A shared color applies both its multiplier and its shader parameters. A material whose shader is colored by a parameter can now turn on **Parameters Replace Color Multiplier**, so a color that sets that parameter is not also multiplied into the texture. The `Hair` colors carry both: the hair shader uses the parameters, and brows, stubble and hair painted into the skin are tinted by the multiplier. The shipped hair materials and the four `HairColors` tables are set up this way, and **UMA > Tools > Colors** has commands to fill multipliers and to report overlays that are untinted or tinted twice. See [UMA Materials](UMAMaterial.md#a-color-with-both-a-multiplier-and-shader-parameters).
- **Faster builds for characters with many slots.** Outfits split into one wardrobe recipe per piece no longer slow the build down: each merged slot is now compared only with the overlays already on the character, instead of every slot being compared with every other slot again. In our tests, a 134-slot character spent over half a second merging overlays in 3.1.6; it now takes about 1.5 ms, with the same result. See [generation changes](../CHANGELOG.md#generation-animation-and-physics).
- **Content Doctor.** Older content packs that ship only slots and overlays get their wardrobe recipes in one go: drop the folder on **UMA > Content Creation > Content Doctor**, and every slot gets a recipe with the overlays that fit its name, a wardrobe slot and its races. Rearrange by drag and drop, merge recipes, try them on an avatar, then press **Process**. See [Content Doctor](ContentDoctor.md).
- **View Treemap.** **UMA > View Treemap** shows what takes up disk space under `Assets` as nested blocks colored by file kind. Double-click a folder to go into it; right-click a block to show it in the Project window, open it or copy its path. To start on a particular folder, right-click it in the Project window and choose **UMA > View Treemap**.
- **Texture Tools.** Filter the list by file type (only the `.tga` files, for example), and make PNG files smaller without loss on the new **Recompress PNG** tab (it uses Oxipng, a free tool installed separately). A metallic map on a UMA Material channel typed Normal Map is no longer reported as a normal map; the UMA Material Check warns about the channel instead. See [Texture Tools](TextureTools.md).
- **Using Overlays guide.** [Using Overlays: An Artist's Guide](UsingOverlays.md) covers when to stack overlays, how to order and position them in the recipe editor, placeholder slots, blend modes and colors.
- **Wearable overlays on more races.** The base recipes of Human Female 3.0 (and the elf and sylvan females that use it), HalfOrcFemale30, Anime Elf Female 3.0, SpriteFemale30 and SpriteMale30 tag their body slots `Head`, `Torso`, `Legs` and `Hands`, as Human Male 3.0 does, so placeholder-slot overlays matched by those tags now appear on them. `TeenFace_1` now goes on the face only.
- **Avatar prefabs stay prefabs.** An avatar placed from one of the shipped avatar prefabs is no longer unpacked when it is built in the Editor, and its built skeleton and meshes are not saved into the scene or prefab: the shipped prefabs no longer contain a built character and have **Don't Save Generated Objects** turned on. A prefab of your own is unpacked only if it was saved with a built character in it; turn on **Don't Save Generated Objects** (Generation panel) before saving it to prevent that.
- **Smaller packages.** 18 large textures shipped as uncompressed TGA are now PNG, about 147 MB less, with the same GUIDs.

## UMA 3.1f6 — changes since 3.1f5

Package version **3.1.6**, for **Unity 6.3 and newer**. This overview covers the update from the `V3.1.5` release (package version 3.1.5). The [3.1.6 changelog](../CHANGELOG.md#31f6-package-version-316) is the complete change list, fixes included; the 3.1f5 overview and earlier additions remain below.

### Highlights

- **Clothes Designer (new optional plugin).** Make clothes for any race from sewing patterns: draw and sew flat pieces, drape them on the body with a cloth simulation, and publish a ready-to-wear slot, overlay and wardrobe recipe. Install it from **Welcome to UMA > Plugins**. See [Clothes Designer](#clothes-designer) below.
- **Hair that moves.** Add **UMA > Hair Control** to a character and its hair sways with movement, head turns and wind. It runs in the hair shader, so it adds no bones and costs almost nothing. All UMA 3 hair is ready to sway. Start with [Hair Animation: An Artist's Guide](HairAnimation.md).
- **UMA 2 clothing on UMA 3 characters.** Slots built for the UMA 2 rig are converted to the UMA 3 rig automatically when a character is built. UMA 2 wardrobe recipes gain the matching UMA 3 race and mesh hides when you add them to the Global Library or wear them, and one that suppresses the **Underwear** wardrobe slot also suppresses **TopUnderlayer** and **BottomUnderlayer**, where UMA 3 races wear underwear. The retired race names `HumanMaleDCS` and `HumanFemaleDCS` are taken off them at the same time, when the library has no race of that name. See [Slot Rig Conversion](SlotRigConversion.md).
- **Expression wrinkles.** Forehead lines, frown lines, crow's feet and lip lines appear as a UMA 3 face moves and fade at rest. Turn them on for one avatar or for every avatar. See [Expression Wrinkle Maps](ExpressionWrinkleMaps.md).
- **Realistic Skin SSS.** An opt-in URP skin shader with subsurface scattering, red shadow edges and light through backlit ears. See the [skin shader README](../SRP/Shaders/Skin/README.md#realistic-skin-sss).
- **Muscle definition on every UMA 3 race.** The **Fitness** DNA now fades in muscle definition on male and female bodies.
- **Much better HDRP support.** The HDRP hair shader is reworked, and 15 materials that fell back to URP now have HDRP versions.

### Clothes Designer

Start with **UMA > Clothes Designer > Create Clothes on Race...**. The plugin's guides are in the Documentation Browser under **Clothes Designer**: a Start Here page, a Quick Start, six step-by-step tutorials and a troubleshooting guide.

- **Pattern Canvas:** draw pieces, sew seams, and add darts, pleats, fold lines, holes, pockets, buttons and elastic edges. It has snapping, mirroring, a knife tool and a reference image to trace.
- **Garment Generator:** pick a top, dress, kimono, trousers, skirt or jumpsuit from 39 presets. Sliders set length, ease, neckline, collar, sleeves, cuffs and pleats, and the pattern is drafted to the body as you go.
- **Sample browser:** over 30 sample patterns with pictures, including shirts, a hoodie, trousers, skirts, dresses, underwear, socks and medieval armor.
- **Fabrics:** presets for cotton, denim, leather, wool, silk, jersey, elastic, spandex, rib, fleece and mail, or set your own stretch, weight and friction.
- **Cloth tools in the Scene view:** grab, pin, roll, measure and resize pieces directly on the character, all with Undo.
- **Fit Brush:** paint where cloth should hug, smooth, puff, slim, stiffen or carry extra weight.
- **Draw on the body:** add darts and pleats on the character, draw a new piece's outline on it, or paint a body region and have it turned into pieces.
- **Layers and thickness:** belts, collars and waistbands sit over the cloth beneath them, and pieces can have real thickness.
- **Looks and trims:** give each piece its own fabric texture and color, and place zippers, stitching, piping and lace along edges.
- **Publishing options:** LOD slots, a normal map baked from the drape, inside facings, body-shape blendshapes driven by DNA, Unity Cloth motion, quad topology and an OBJ export.
- **Bone weights:** six weighting methods, including one that drapes the clothes in test poses and keeps the best result. See [Copying Bone Weights to Clothes](WeightTransfer.md).
- **From existing clothes:** convert a modeled wardrobe item into a pattern, or refit an existing slot to another body shape.
- **Hats and hoods:** **Holds Hair Down** squashes hair inside them.
- **Works with other tools:** **Publish and Sculpt** opens the result in the Vertex Editor, and **Publish and Open in Overlay Painter** opens it for texturing with the trims as editable paths.

### Character and mesh editing

- **Character inspector:** a new **Editing tools** section opens the Vertex Editor, Face Editor, Touchup Weights and Create Slot From Scene Mesh. Advanced View is reorganized into foldable panels, each with its own **Help**. See [Dynamic Character Avatar](DynamicCharacterAvatar.md).
- **Vertex Editor lighting:** the model is lit with studio lighting, with six scenarios (Studio, Sunny, Overcast, Sunset, Indoors, Night) plus rotation, brightness and shadows. See [Sculpting Mesh Modifiers](MeshModifierSculpting.md#lighting).
- **New sculpt brushes:** **UV Sculpt** slides the texture without moving vertices, **Beautify** straightens edge loops, **Heal** repairs pinched or stretched areas, and **Comb Normals** and **Smooth Normals** edit normals. See [Sculpting Mesh Modifiers](MeshModifierSculpting.md).
- **Sculpt options:** **Constant Application**, **Front Faces Only** and **Ignore Locked Slots**.
- **Blendshapes:** edit an existing blendshape in Sculpt and save the strokes back into it.
- **Vertex Paint:** the Paint brush now lays down the brush color, so white lightens. **Multiply** is an option, the **Noise** brush is reworked, and **Hair Root to Tip** makes the vertex colors hair sway needs. See [Mesh Modifiers](MeshModifiers.md).
- **One Save panel:** every way to save is in one place, with an explanation of each. Leaving with unsaved work asks how to save it. See [Save your work](MeshModifierSculpting.md#save-your-work).
- **Mesh Modifiers per recipe:** saving edits to a shirt and pants creates one modifier per recipe and offers to add each to its recipe.
- **Remembered settings:** the Vertex Editor reopens with your last workflow, brush and options.
- **Transfer Blend Shapes:** give clothing the blendshapes of a race's body so it follows body shapes, with a live preview. See [Blendshape Transfer](BlendshapeTransfer.md).
- **Touchup Weights:** **Pose Mode** turns bones while you paint, **Weight Colors** shows Blender-style colors, the skeleton can be drawn, and **Copy Weights from the Body** reweights a slot from the character's other slots. See [Weight Touchup](WeightTouchup.md).
- **Face Editor and Mesh Hides:** a floating icon toolbar, one shared **Slots** panel and brush sizes in millimeters. Hold **Shift** to switch between hide and unhide. The Mesh Hide Asset inspector shows a 3D preview and has an **Edit with first character in scene** button. See [Mesh Hide Assets](MeshHideAssets.md).
- **Rig Profile Editor:** tune how UMA 2 clothes fit a UMA 3 body against a live preview, with per-bone offsets, effectors that reshape cloth, and automatic mesh hides. **Convert Legacy Content** updates a whole folder of UMA 2 recipes. See [Slot Rig Conversion](SlotRigConversion.md).
- **Bone Pose Editor:** clickable Blender-style stick bones. See [Bone Pose Editor](BonePoseEditor.md).
- **Slot Builder:** **Strip Blendshape Prefix**, and a check that offers to fix models imported with **Optimize Game Objects** on. See [Content Creation](ContentCreation.md).
- **Scene Mesh Slot Builder:** a **Weighting** choice with the same methods as the Clothes Designer.
- **Model to Race:** filter fields on the blendshape and bone lists. See [Model to Race](ModelToRace.md).

### Recipes, colors and the Global Library

- **Automatic Global Library registration:** new slots, overlays and races are added when created or imported, and removed when deleted. Turn it off with **Auto-add to Global Library** in **Project Settings > UMA**. See [the Global Library guide](UMAAssetIndexer.md#automatic-registration).
- **Add a slot to selected recipes:** add a slot, with overlays and shared colors, to many recipes in one step. See [batch utilities](AssetMenuBatchUtilities.md#add-a-slot-to-selected-recipes).
- **Manage Color Parameters:** add or scale a shader parameter on every color of the selected Shared Color Tables. See [batch utilities](AssetMenuBatchUtilities.md#manage-color-parameters).
- **Texture Tools:** one window for batch import settings, resizing and PNG conversion. It also finds textures whose import settings do not match how UMA uses them and fixes them. See [Texture Tools](TextureTools.md).
- **Unsaved asset marker:** the Project window shows an orange dot on assets with unsaved changes.
- **Safer recipe editing:** a recipe with a missing slot or overlay is locked until you choose **Enable Editing**, so an unrelated edit no longer erases the missing parts. See [Wardrobe Recipe Editor](WardrobeRecipeEditor.md).
- **Wardrobe Recipe Graph (Unity 6.4+):** Undo and Redo, notes and layout saved with the recipe, and mouse-wheel zoom.
- **Two-pass material preview:** the UMAMaterial preview updates both passes, such as the UMA 3 hair. See [UMA Materials](UMAMaterial.md).
- **Placeholder slots:** a new guide shows how one overlay recipe can paint differently named meshes. See [Placeholder Slots](PlaceholderSlots.md).

### Runtime and performance

- **GPU texture compression (experimental):** generated textures are compressed on the GPU and use a quarter of the memory. Eight 2048 atlas channels went from 170.7 MiB to 43 MiB in a Windows player. It has not been run on Android or iOS hardware. See [UMA Generator Setup](UMAGeneratorSetup.md#force-gpu-texture-compression-experimental).
- **Less texture memory:** converted textures no longer keep a CPU copy, saving about 85 MiB for a character with a four-channel 2048 atlas. **Keep Converted Textures Readable** restores the copy for scripts that read pixels.
- **Faster builds:** **Recalculate Normals** is about five times faster and is skipped when nothing changed. Skeletons are cloned from a kept copy, and the humanoid Avatar is kept when DNA has not changed. See [Atlas and mesh reuse](AtlasAndMeshReuse.md).
- **Two-pass materials** now work with the **Atlas** and **No Atlas** material types.
- **Cloth** behaves the same with every mesh combiner. See [Renderer Assets and Cloth](RendererAssetsAndCloth.md).
- **Chain jiggle reworked:** ponytails, pigtails and tails gain colliders and look the same at any frame rate. Human Female 3.0 has chest motion without setup. See [Bone Animators](BoneAnimators.md).
- **DNA effects:** **Runtime Material Property** works on ordinary character DNA, and color effects update when DNA changes at play time.
- **LOD:** `UMASimpleLOD` can turn hair sway off for distant characters. See [UMASimpleLOD](UMASimpleLOD.md).

### Skin, hair and content

- **Even pore size:** skin detail is one size across the whole body on UMA 3 and UMA 2 characters, and is removed from nails, lips, palms and soles. See the [skin shader README](../SRP/Shaders/Skin/README.md#even-pore-size-across-texture-tiles).
- **Skin View:** a UMA Toolbar tool with 30 debug views for finding the cause of a skin shading problem. See the [skin shader README](../SRP/Shaders/Skin/README.md#debugging-skin-in-the-scene-view).
- **Three new adult faces:** MatureFace_1, 2 and 3, for characters in their thirties, forties and fifties.
- **Normal maps on eight face add-ons,** so wrinkles, scars and blemishes catch the light.
- **Hair colors retuned:** every hair color now sets its own highlight, and a color looks the same across the race tables.
- **Hair Volume Shading:** layered hair cards shade as one volume instead of separate flat cards.
- **HDRP hair:** matches Unity's own `HDRP/Hair` shader, with sway and Volume Shading.
- **HDRP sample lighting:** the sample environment now matches the URP one.

### Plugins, setup and documentation

- **Overlay Painter:** a reorganized workspace with icon buttons, a **View** menu, a **Paint Target** bar, an **Add Layer** menu, and **Layer** and **Brush** tabs. Groups can edit their paths together, and wrinkle maps can be edited in the painter.
- **Hair Card Editor:** the **Groom Outliner** replaces Hair Nodes, and Scene tools move to a floating toolbar.
- **Plugins page:** **Install all plugins** and **Remove all plugins** buttons. Installs keep running while Unity is in the background. See [UMA official plugins](UMAPlugins.md).
- **Configure UMA:** the speed and fidelity presets can turn expression wrinkles off or on.
- **Documentation:** a rewritten [Getting Started](!GettingStarted.md) guide, and new guides for hair animation, expression wrinkles, slot rig conversion, blendshape transfer, weight copying, Texture Tools and placeholder slots. The Documentation Browser can sort A to Z.

### Changes to know about when upgrading

- **`using UMA;` may be needed.** 42 UMA scripts moved into the `UMA` namespace, among them `DynamicExpressionPlayer`, `DNAEditor` and `UMATextureSaver`. Scenes and prefabs load unchanged.
- **`UMAAssetIndexer.ForceSave()` saves only the Global Library.** Scripts that relied on it to save other assets must now save those themselves.
- **Objects tagged UMAIgnore** are now always kept when the skeleton is rebuilt, if they are active.
- **ElfEars DNA** now runs from 0 (none) to 1 (full), with a default of 0. A character saved at the old default of 0.5 shows half elf ears.
- **Elf and Sylvan males** now use the male base recipe and body DNA. Saved characters lose their breast and high-heel values.
- **Bone Transform DNA effect** values are now offsets, not a target transform.
- **Hair Card Tests** now installs to `Assets/UMA/HairCardsTests`, beside the plugin.

## UMA 3.1f5 — changes since 3.1f3

Package version **3.1.5**, for **Unity 6.3 and newer**. This overview covers the update from the `v3.1f3` release (package version 3.1.3). The [3.1.5 changelog](../CHANGELOG.md#31f5-package-version-315) is the complete change list; earlier additions remain in their original sections below.

### Authoring and character customization

- **Recipe editing:** indexed slot/overlay lookup, shaded overlay previews, readable JSON inspection, wardrobe display-name cleanup, race color palettes, and improved DNA/wardrobe controls. **Convert slot to placeholder** is now near the top of the slot editor and works for shared-overlay slots. The [recipe and character changes](../CHANGELOG.md#recipe-and-character-editing-1) also cover logical asset-name fixes and shared-color copy/paste.
- **Mesh Hide LODs:** paint and retain drafts at each level, recalculate masks from LOD 0 with a chosen matching policy, and save all edited levels together. Read the [Mesh Hide workflow](MeshHideAssets.md).
- **Pose authoring:** named bone groups, direct race T-pose editing with a temporary preview, and a clear-pose-list action. Start with [Pose Tools](PoseTools.md), then follow the [Builder](BonePoseBuilder.md) or [Editor](BonePoseEditor.md) artist guide.
- **Mesh and texture repair:** compare/fix normals along slot boundaries, including race-baked slots; preserve imported skeleton roots; and batch-limit texture import sizes without changing source images. See [Normal Viewer Repair](NormalViewerRepair.md) and [Texture Utilities](TextureUtilities.md).

### Runtime, setup, and shipped content

- **Generation and animation:** faster atlas fitting, less repeated preparation and bone-remapping work, corrected renderer/Animator handoffs, balanced wardrobe DNA overrides, and transient-resource cleanup. The random-character sample adds interactive timing/combiner controls alongside expanded Profiler markers. See [generation changes](../CHANGELOG.md#generation-animation-and-physics-2).
- **Ragdoll rest:** settled ragdolls can freeze their simulation and be explicitly woken before another impact. The [physics README](../Core/StandardAssets/Extensions/UMAPhysics/README.md) documents tolerances and custom-force handling.
- **Setup and release tooling:** Configure UMA presets, Reinstall All Plugins, safer package discovery/recovery, pipeline-specific exports, reviewable scan repairs, and broader recipe validation. See [installation and validation changes](../CHANGELOG.md#installation-configuration-and-validation-2).
- **Skin and character content:** material-wide metallic control for URP Realistic Skin, Detailed, Teen and Mature Face recipes, and consolidated eyebrow assets. See [shading and content changes](../CHANGELOG.md#shading-content-and-documentation-2).

### Optional Overlay Painter

The matching plugin adds signed **VDM Relief** for Projection/Path Normal Control, inverted mask paste, grouped-UDIM material editing, and tile-update fixes. VDM changes shading, not mesh geometry. See [optional painter changes](../CHANGELOG.md#optional-overlay-painter-updates-1); install its separate Examples and Tests companions for sample content and validation.

## UMA 3.1f3 additions

- Reduced aging throughout the 36-material sprite library to very minor wear: removed broad pale denim patches and large corrosion/peeling areas, kept chips and marks tiny, and softened the matching height, roughness and AO changes. Existing sprite references are preserved.

- **Tileable PBR sprite library:** 108 original 1K materials in twelve ready-to-use Sprite Sets. The 72-material expansion adds rubber, plastics/coatings, knits, chainmail/scale armor, technical weaves/composites, decorative fabrics, wood/natural surfaces, and bone/horn/keratin. The first six new sets have no wear; the final two have only tiny, sparse micro marks. All sets include aligned Albedo, Normal, Roughness, Metallic and AO, separate height alternatives, and wrapped atlas borders. Open mail and sports mesh preserve transparent openings. Catalogs, Unity PBR previews and reproducible authoring sources are in Examples; asset validation is in Tests.

- **Makeup & Face Paint:** landmark-based lipstick, liner, eyeshadow, blush and face paint with adjustable placement, mirrored/one-sided coverage, masks, pigment variation and matte/satin/gloss finishes. Six editable cosmetic stacks retain the underlying skin normals.
- **Coating damage:** Print Aging and corrosion now support blistered paint, chipped enamel and peeling coated leather, with exposed substrate, independent roughness/metallic response, raised rims and recessed Normal Control. Six finished coating stacks combine foundations, damage and masked residue.
- Generator mesh-map baking skips undeclared expensive maps and upgrades cached maps on demand. Makeup no longer performs unnecessary AO, thickness or edge-distance work. Examples and regression tests remain separate companion packages.

- **Surface residue:** roughness-first fingerprints, wiped smudges, evaporation rings, salt crystals and peeled adhesive, with optional color and Normal Control relief.
- **Weld paths:** TIG, MIG, solder and brazed seams, with bead pitch, raised relief, heat discoloration, soot, spatter and metallic/roughness output.
- **Splashes, smears and drips:** blood, mud, paint and oil presets with irregular impacts, droplets, directional smears, world-plane runoff and wet-to-dry material transitions.
- **Lace and decorative openwork:** Floral, Gothic and Scalloped path/projection trim with genuine transparent openings, raised yarn, netting and scalloped borders. Editable presets and visual references are in the separate Overlay Painter Examples package.

- **Eyes — Iris & Sclera:** editable eye colors, fibers, pupils, limbal rings and veins, with UMA 3 shared-UV placement, custom paired UVs and iris-only Normal Control relief.
- **Wraps, Tape & Dressings:** native path and projection leather wraps, bandages, grip tape, gauze and adhesive dressings, with overlap, winding angle, wrinkles, edge lift, fraying, staining and residue.
- **Advanced embroidery:** satin/tatami fills, RGB region direction/color controls, contour borders, stitch length and layered thread colors. Existing legacy embroidery is preserved. Editable presets and eye projects are in the separate Overlay Painter Examples companion.

- New metal and coil zipper paths default Area Edge Fade to 0.001 to avoid the previous broad endpoint fade. Existing authored values are preserved.

- **Zipper styles:** seven editable presets; interlocking, rounded, bar, molded, chevron and coil teeth; adjustable tape width, weave and edge cords; straight, zigzag and chain stitch rows with independent thread relief and roughness. Available for paths and projections.

- **Suture variation:** per-stitch distance and angle randomness, both zero by default. Seeded variation keeps thread, punctures, puckering and material channels aligned.

- **Suture relief:** adjustable thread height, smooth end sinking, independent puncture depth/size/shading, and more visible raised/recessed skin puckering with height and radius controls. All relief writes to Normal Control.

- **Zipper hardware:** separate height, metallic and smoothness controls for teeth, stops, slider, pull and attachment tang. Stops and pull hardware have stronger default relief, with bounded heights that preserve bevels and fully shiny finishes.

- **Scar and Wound:** seeded wound color and Normal Control height noise, independent wound/rim roughness, and separate start/end suture offsets, including removed-stitch punctures.

- On Windows, the Overlay Painter getting-started dialog stays above the painter windows while you follow its steps, without taking keyboard focus. It releases its topmost status when you switch to another application.

- Overlay Painter now opens a short getting-started guide covering paint targets, reference visibility, layer types and masks. Choose **Close and do not show again** to hide it on future launches, or reopen it from **View > Show initial help dialog**.

- Fixed opening Overlay Painter after a script reload rebuilding only the base race and leaving the character undressed. Empty editor wardrobe caches are restored from saved defaults before generation; populated wardrobes and play-mode selections are preserved.

- Fixed disabled eyebrow generator color pickers, Master seed and other serialized controls. Color alpha and seed edits remain saved with each path.

- Fixed upside-down eyebrow growth on right-side world paths. Eyebrow coverage and material shading now use worker threads, and procedural path edits wait two seconds after the last edit before regenerating; explicit Update remains immediate.

- Character launches now offer **Build in Current Pose**, **Build in A-Pose**, or **Build in Default Pose** (DNA-adjusted base pose without animation). Current pose survives the rebuild; the scene character's pose and animation settings are restored after creating the painter preview.

- Fixed mirrored world-space ribbon paths missing posed or asymmetric surfaces. Mirrored eyebrows now attach to the selected shell while preserving hair direction and matching material-channel coverage.

- **Start from scratch:** switch off **Original Overlay (base)** in Overlay Painter to hide equipped artwork while keeping your new layers and source assets intact.

- **Reference target visibility:** show or hide other slots while painting just the selected target. Other slots start hidden; visibility choices are saved with the painter project.

- UV-authored paths now show their curve and all editable points in Scene view immediately on layer selection. Eyebrow shell examples support direct surface positioning, curve and width handles, and head/tail labels without first selecting a point in 2D.

- **Eyebrow path generator:** editable hair growth, shape and strand profiles, tapered curved hairs, clumping, fine/baby populations, mirrored variation, layered hair color, presets and diagnostics. Matching albedo, coverage, roughness, Normal Control and AO outputs follow the receiving material's channels.
- **Editable HDEyebrows shell projects** in the separate OverlayPainter Examples package, with groomed and bushy styles, real UMA face captures and performance reports. Focused regression coverage ships in the separate Tests package.
- Fixed path-generator scalar values being decoded as color, and improved saved-document matching between standalone slots and equipped meshes with reordered but equivalent UV layouts.

## UMA 3.1f2 - Changes since the last main merge

Changes since the September 27, 2026 merge into master (PR #579, merge c99e59475; develop baseline 10494b238), including updates through October 9, 2026. Supports **Unity 6.3 and newer**. UMA **3.1f2** uses package version **3.1.2**. Earlier cumulative changes since v3.05 remain below.

### Plugins, installation, and package builds

- Added the **UMA plugin API** for optional editor integrations, with plugin discovery, inspector actions, and documentation registration. Overlay Painter, Hair Card Editor, and Dismemberment are separate plugins; normal UMA character generation works without them installed.
- **Welcome > Plugins** manages the official plugins in compact rows with descriptions, installation status, and install/reinstall/remove actions. Each plugin's separate **Examples** and **Tests** companion packages appear directly underneath it, indented.
- Added **Install All** and **Remove All** workflows. Removing a parent removes its installed companions first. Installation and removal respect package dependencies and can resume after an interrupted Editor session.
- Improved detection and verification of installed content, including source checkouts. Cached status refreshes after changes instead of repeatedly validating packages during Editor repaint, fixing stalls that also affected Overlay Painter window movement and selection.
- **UMA > Build > Build Plugin Packages** builds installed plugins and companions using the version in UMASettings. UMA **3.1f2** produces package version **3.1.2**. Each archive gets a fresh manifest with current asset and importer hashes; the project's installed manifest remains the comparison baseline.
- Package builds continue after individual failures and finish with a **Built/Failed result for every package**. Cancelled batches list packages that were not built. File replacement retries brief locks, keeps the previous archive until the replacement succeeds, and preserves a completed new archive if publishing fails. Error dialogs include destination filenames and recovery paths.
- Installation searches local packages first, then the matching GitHub release at `V3.1f2`. Downloads show progress and support cancellation; failures offer retry, local file selection, and the release page.
- Install and reinstall show progress for archive validation, file comparison, backup preparation, and final verification. The selected archive is reused instead of unpacked twice during preparation.
- **Replace everything** offers either overwriting packaged files while preserving extras, or a clean replacement that removes extra files in the selected package folder. Both modes retain recovery backups and separately installed companions.
- Reinstall no longer reports conflicts for local files already identical to the rebuilt package, or for unowned empty folders. Other local changes remain visible in the change report.
- Removal offers **Continue** to preserve modified package-owned files, or **Continue - Remove All** to delete them too. Empty folders are removed from the deepest child upward, including parents that become empty. Unowned files and user projects, settings, recovery, and exports remain protected.
- **UMA2Compatibility** packages legacy UMA2 content without renaming **Human Male** or **Human Female** or changing their asset GUIDs. Wearables and utility-slot examples belong to its Examples companion; the parent includes the resources required to build base characters without Examples installed.
- Plugin documentation appears in separate **Documentation Browser** selections, with **UMA** selected by default. Installation registers plugin guides and removal unregisters them. Updated documentation links and clipped navigation labels to their buttons.

### Overlay Painter: materials and surface generators

- Added **Wetness & Sweat**, **Leather & Coated Fabric**, and **Print Aging**, with reusable clothing-finish material presets. Added PBR texture-set import and editable automatic seam paths from mesh/UV boundaries.
- Reworked quilt puffs into rounded cushions with fuller tops and rounded edges. **Atlas Scatter** assigns one selected atlas tile per quilt panel. Quilt inputs accept a texture or an **OverlayPainterSpriteSet**, with a tile-selection popup and coordinated material channels; sprite-set normals combine with puff relief.
- Improved cloth base/cross-thread color handling, fabric detail, and pattern-sprite controls. Added whole-fabric rotation, individual stripe angles with horizontal/vertical defaults, and triplanar mapping controls.
- Skin veins use branching curves instead of a grid. Fixed clipped bruises and improved pore and surface relief in Normal Control. Improved mesh-map coverage and seam handling, including mirrored-UV boundaries.
- **Stubble Maker** supports coverage across the unmasked area, world-directed growth, raised hairs, slightly recessed follicles, optional root redness, and raised pimples with lighter centers.
- Rust/corrosion, Edge Wear, Dirtify, Agify, and related weathering use underlying normal detail where appropriate for cavity and edge placement. Generator height detail combines with authored normals.
- **Edge Wear** now targets physical rims and convex creases with world-space width. The previous broad treatment remains available as **Overall Wear**. Fixed missed thin bevels and gaps along shallow sections of continuous convex edges without treating UV splits or flat triangulation as worn edges.
- Edge Wear has configurable fade amount, falloff curve, and breakup curve, with a **linear fade away from the edge** by default. Breakup respects that fade rather than cutting hard gaps into the worn rim.

### Overlay Painter: paths, projection, masks, and channels

- **+Path > Generators**, after Garments, contains Scar and Wound, Tattoo, Text and Lettering, stitching, seams and trim, zippers, and frayed tears. Scar authoring now follows an editable path; stitching and seam generators offer multiple construction styles.
- Tattoo designs have adjustable arms and shape controls, plus optional end taper/curl behavior. Text accepts a font and supports **Flip X / Flip Y**. Generated material channels, including metallic and roughness, follow the visible design and its transparency.
- Added a whole-path **Path Width** control while preserving each point's local width. Ribbon tiling accounts for texture/sprite aspect ratio and fits complete repeats, including Beginning/End tiles, with modest stretching instead of clipping the final tile.
- Ordinary paths hide garment-only controls. **Convert to Garment** preserves the existing path and sources. Improved path symmetry handling and the distinction between explicit symmetry copies and overlapping/mirrored UVs.
- Added editable projection workflows, stencils, reusable selections/regions, live layer references, and linked instances. References and linked masks update dependent layers while preserving editable sources and document recovery.
- Added **shared anatomical and garment-region masks** for knees, elbows, armpits, cuffs, collar, lips, shoulders, waist, and seat. Reusable bone-relative profiles provide side, size, offset, feather, and bone-override controls with Scene outlines. Knees and elbows default to an outward 120-degree sector away from the bend. Region placement applies across material channels and supports standalone slot alignment and mirrored UV ownership.
- Mask mode offers **Solo Mask**, an optional grayscale mask visualization on the 3D model while painting. Voronoi mask effects now have **Black Expansion** and **Contrast**, so cell darkness can change independently of cell size.
- Replaced the single Painted Mask creation option with **White Painted Mask** and **Black Painted Mask**. Both initialize the shared mask raster and replace old Painted Mask entries with one enabled **Multiply** effect at **opacity 1**, with Undo/Redo. Other mask effects are retained; zero-opacity effects are labeled clearly.
- Added per-layer, per-channel **Multiplier** and **Additive** colors for Texture/Sprite sources. Both affect **RGBA**, including alpha, across Paint, Fill, Path, and Projection workflows.
- Added **Blur (px)** for Texture/Sprite sources, defaulting to zero. It softens color and alpha edges, respects sprite atlas boundaries and normal vectors, and applies independently to the current layer/channel, including path end tiles.
- **Normal Control Height Strength** now reaches 64. Strength, inversion, and **Sample Radius** belong to the selected layer/channel. Changing them no longer alters underlying layers; source edits also no longer act on stale projection-layer references.
- Projection Normal Control textures/sprites retain their own alpha coverage, including inverted height. Transparent pixels preserve the underlying surface instead of raising a rectangular background. Metallic and roughness remain independent of Normal Control, and newly added channels start with useful opacity defaults.
- Fixed layer effects such as Stroke, Inner Glow, Procedural Stitch, and Bevel Edge on generated content and text. Improved channel coverage, normal combination, and consistency across layer composition, previews, and export.

### Overlay Painter: workspace and reliability

- **Overlay Painter Properties** is independently dockable and defaults beneath Layers. Save and restore one preferred workspace layout. The compact workspace uses its own Scene tab, with painter overlays confined to that tab.
- Properties now hide controls that do not apply to the selected layer type. **Layer Channels & Settings** is collapsible, with the new-channel label, selector, and Add Channel button together at the top. Newly added channels expand automatically.
- Layer Preview includes generation progress and **Regenerate all stale layers**. Path-generator previews show a sample while the Scene view shows placement and curvature.
- Improved Alt-mouse orbit after session recovery, toolbar visibility on startup/shutdown/recompile, target framing/isolation, and the **Shutdown Overlay Painter** workflow.
- Opening a saved document no longer silently substitutes an older recovery snapshot. Improved document rebinding when regenerated UMA material names change, preserving saved layers and masks.
- Added configurable periodic recovery timing. Fixed stale object-picker events and reduced queued command memory for owned-tile, multi-channel UDIM generators.

### Character generation and authoring

- Fixed legacy DNA accumulating bone scale on successive wardrobe rebuilds. The pre-DNA skeleton baseline is preserved; repeatedly toggling clothing or car parts no longer keeps increasing scales such as wheel size.
- MeshAPI/jobified rebuilds replace unreadable or shared output meshes with writable destinations, preserving other avatars' shared outputs and retiring the old mesh only after the replacement is bound. Newly created UMAData defaults to keeping generated meshes readable.
- Added **UMADnaOverrideSlot** for DNA values, weighted baked blendshapes, and bone poses. The **Recipe Prepared** slot event runs after recipe DNA restoration and before DNA-driven MeshModifier configuration. An editor and configured example provide character-derived choices, reorderable/collapsible lists, and a reference character retained during editing.
- Completed NPC builds fall back to ordinary generation when slots require the new Recipe Prepared callback, ensuring overrides are applied. Addressables slot-event processing also recognizes the event.
- Added **Assets > UMA > Remove invalid races from selected recipes**, immediately after Add Race(s). It checks installed RaceData, including unindexed assets, removes missing race entries and their thumbnails from selected wardrobe recipes, and supports Undo.
- Avatar preset saves update an existing preset and its icon rather than creating unwanted numbered duplicates. The shared-color editor stays open when focus moves to the Hierarchy or Project, allowing drag-and-drop assignments.
- Plugin actions in recipe/character inspectors synchronize pending edits before launching and refresh afterward, with conflict handling for externally changed recipes.
- Fixed repeated automatic reopening of the Welcome window and refreshed the Documentation Browser for plugin-specific guides.
- Added **Optimizing Blendshapes** guidance for artists and developers: selective blendshape loading, Additional Blendshape Slots, baking, MeshModifiers, and race creation. Expanded plugin, region-mask, path-generator, material-import, and DNA-override documentation.

See [UMA Plugins](UMAPlugins.md), [Anatomical Region Masks](../OverlayPainter/Documentation/AnatomicalRegionMasks.md), [Path Generators](../OverlayPainter/Documentation/PathGenerators.md), [Clothing Finishes and PBR Import](../OverlayPainter/Documentation/ClothingFinishesAndMaterialImport.md), [DNA Override Utility Slot](UMADnaOverrideSlot.md), and [Optimizing Blendshapes](OptimizingBlendshapes.MD). Plugin guides are available when the corresponding plugin is installed.

## Earlier cumulative changes since v3.05

Earlier editor improvements include positioned-Prefab conversion, **Assets > Find Usage in Material**, Icon Creator capture-depth fixes, and HDRP cut-preview visibility.

### NPC Build Mode, and texture and mesh pooling
- Texture Atlas and Mesh reuse / pooling. Added "Reuse Identical Meshes" and "Reuse Identical Atlases" to the DynamicCharacterAvatar. With these enabled, duplicate meshes or duplicate atlas textures will be reused and reference counted. In this mode it's automatic and happens during the Generation process. This is not quite as fast as BuildNPC, but is a general case solution where it reuses everything it can.
- Added an opt-in `DynamicCharacterAvatar.BuildNPC()` completed-appearance path. Explicit retained template handles share pending builds, then instantiate independent rigs/Animators and private recipe/DNA state while retaining shared meshes, materials and atlases. Ordinary `BuildCharacter()` and its general-purpose caches remain available. Building from a template is the fastest way to build something. 
- UMARandomAvatar can use completed NPC builds for its maximum-unique-character pool. Unsupported customization falls back to normal generation. Runtime monitoring and JSON export distinguish shortcut instances and instantiation work from generator/cache work.
- Internal mesh LOD now makes shared meshes private before changing indices, clears overlapping second-pass submesh ranges before replacement, and avoids editing an old mesh while a replacement recipe is being built.

See [Completed NPC builds](NPCBuilds.md) for opt-in setup, ownership and limitations.

### Random Crowd changes
- Added the maximum number of unique characters to generate. When generating more than the maximum unique characters, the definitions will be reused. Set to 0 to have no maximum - everything will be unique. 
- Further reduced repeated crowd work: material sharing uses reusable, typed exact-input signatures instead of reflection-heavy descriptions, and built-in scalar shader parameters skip absent properties and redundant writes while preserving the final result. Custom setters and array properties retain their ordered application path. Cache equality still verifies full input contents, not just hashes.
- Value-only UMA 3 DNA records reuse parsed data and create independent live DNA values for each character. Recipe text changes invalidate preparation automatically; serialized group references and other DNA formats retain their existing loading behavior.
- Reduced repeated crowd setup work: version-3 text recipes retain private parsed input, automatically refreshed when recipe text changes, while every avatar still receives independent slots, colors and DNA. Serialized shader parameters reuse parsed values and clone them for editing. Custom recipe formats and legacy versions retain their existing loading paths.
- Removed redundant material initialization, per-renderer construction logging, and a second full skeleton-validation traversal. Bone collisions are still detected during dictionary construction. Empty slot-atlas events no longer force shared materials to become private.
- Added optional **Spawn Budget (ms/frame)** to UMARandomAvatar, with inspector help and runtime spawning status. Zero retains synchronous behavior; positive budgets spread instantiation and recipe setup across frames, isolate the crowd random sequence, and cancel pending spawns on disable/destruction. The resource monitor waits for spawning to finish and exports the configured budget.
- Crowd resource monitoring now breaks down prefab instantiation, setup/randomization, recipe enqueue, build work by cache outcome, mesh lookup/binding, generator stages, and elapsed gaps by scheduling yield reason. Runtime diagnostics include frame intervals, completion latency, GC counts and effective generator settings. Save JSON exports the current capture and both OFF/ON comparisons in one review-ready file; Copy JSON and Show saved JSON are also available.

### Generator Quality Profiles

- Added reusable Generator Quality Profiles and platform/Unity-quality-name mappings, with per-setting inheritance and a runtime controller.
- UMAGeneratorOverride supports profiles as scene-specific overrides while retaining its legacy controls. Layered overrides restore the current underlying settings safely.
- Quality changes wait for active builds and GPU readbacks, with new-build-only, gradual and immediate rebuild policies. Optional character LOD, renderer, reuse and blendshape policies preserve explicit per-character choices.
- Generated texture resolution, mipmaps, filtering and optional runtime compression participate in reuse identity; source assets remain unchanged and old shared outputs keep their normal reference-counted lifetime.

See [Generator quality profiles](GeneratorQuality.md) for setup, precedence, runtime switching and compression caveats.

### Standard and Advanced Inspectors

- Avatar presets are now runtime ScriptableObject assets containing a selective AvatarDefinition, recipe references and a face icon. The DynamicCharacterAvatar Standard View includes preset creation, editing and application. The authoring popup selects individual DNA, colors (including shader parameters) and wardrobe recipes, and saves a PNG from a rectangle drawn around the face in Scene View. Applying a preset preserves omitted values; legacy preset JSON remains importable. See [Avatar presets](AvatarPresets.md).

- SlotDataAsset, OverlayDataAsset, RaceData, and DynamicCharacterAvatar now offer Standard View and Advanced View at the top of their inspectors.
- Wardrobe recipes also offer an artist-focused Standard View: compatible races, wardrobe regions, thumbnails, shared colors, hides/tags, suppression, mesh modifications, and slots/overlays. Slot enablement, tags, race filters, overlay ordering and color choices are available without exposing low-level material or UV controls. Inspect buttons open source assets; read-only base-map previews use texture 0 or an existing material's main texture. Advanced settings are preserved, and recipe edits support Undo/Redo.
- Standard View groups common UMA 3 controls into gray sections with rounded blue borders. Legacy DNA, expressions, names, low-level mesh data, and specialized diagnostics remain available in Advanced View.
- The selected view is remembered per inspector type, without changing assets or converting legacy content. Existing avatar race, wardrobe, color, and DNA editing workflows are retained.
- Extended the consistent grouped blue/gray presentation across the commonly used authoring and runtime component inspectors, with contextual per-section Help and Standard/Advanced views where useful. Advanced data remains editable without cluttering the common artist workflow.

### Optional Rig Cleanup and Chain Preservation

- Added opt-in **Cleanup Unused Bones** to the generator, generator overrides and quality profiles. Completed rig/mesh builds remove obsolete slot bones instead of allowing wardrobe changes to accumulate unused transforms. Disabled cleanup and texture-only updates skip the dependency scan.
- Retains the effective T-pose (including a character's override), current slot skeleton declarations, renderer bindings, registered animation dependencies and their connecting ancestors. External, caller-owned skeletons are not pruned. `UMAIgnore` preserves its entire subtree, reattaching it safely if its former mount disappears.
- Repaired `UMAKeepChain` restoration for missing replacement bones, changed child chains and bone-baking skeleton storage. Saved chain identity/components are retained, generated extensions are preserved, and renderer bone/root bindings are remapped before duplicate transforms are destroyed. Keep-chain tagging does not exempt otherwise unused bones from cleanup.
- Added optional cleanup timing and session counters for runs and removed bone entries. Bone-baking retains effective T-pose transforms when cleanup is enabled. The project Keep Tag setting is now available at runtime, while explicit legacy generator tag overrides remain supported.

See [Rig lifetime and bone cleanup](BoneLifecycle.md) for retention rules, custom dependencies and profiling.

### Optional Source-UV Atlas Cropping

- Added generator-controlled source-UV cropping with per-slot and per-overlay opt-outs. Shared atlas regions use the union of every participating slot's UV bounds, preserving shared overlays with different UV layouts.
- Source assets remain unchanged; generated UVs and overlay composition use padded crop regions, and mesh/texture reuse keys include the effective crop.
- Slot preparation now stores compact per-submesh UV bounds with automatic upgrade and stale-data fallback. Custom rendering shaders require an explicit safe-sampling opt-in on UMAMaterial.

See [Source-UV cropping](SourceUVCropping.md) for setup, compatibility fallbacks, and padding guidance.

### Guided Model-to-Race and Clothing Creation

- Added **UMA → Model to Race & Clothing…**, a four-step UI Toolkit workflow built on the existing UMA Slot Builder.
- Creates a new race, TPose, base recipe, slots, overlays, copied material wrappers, DNA groups, and an optional configured avatar prefab. Clothing-only imports target an existing race without replacing its body.
- Assigns individual material submeshes to Body, Clothing, or Skip. Groups clothing pieces into wardrobe recipes and assigns supported wardrobe regions.
- Generates editable local-axis bone-scale DNA and selected blendshape DNA. All blendshapes start selected; included shapes retain their frames and source weight ranges.
- Validates skinning, bone names and clothing rest poses. Imports use new output folders and roll back on failure; source models and materials remain unchanged.

See the [Model to UMA guide](ModelToRace.md) for setup, supported inputs, and follow-up material/mesh-hide authoring.

### Hair Card Authoring and Samples

- Added a non-destructive Hair Card authoring system with editable groom assets, a dedicated Hair Card Stage, dockable node/property/preview windows, guide sculpting, groups, modifiers, and shared helpers. Generated meshes remain rebuildable outputs rather than the authoring source.
- Added growth, density, and optional grooming maps, with both vertex-based and precise texture-backed authoring. Existing vertex painting can be converted to texture maps without changing the source mesh topology or UVs. Painted Scalp generators can create roots throughout the painted area, including newly extended hairlines.
- Added clump and child-guide generation, ringlets with adjustable curl spacing and geometric detail, strand-aligned 2D noise, and surface-bend controls for natural waves and front flips. Adaptive card sampling, cross-width spans, and segment limits provide explicit control over triangle cost.
- Added scalp-following Gather helpers for ponytails, pigtails, and buns, with surface offsets, outward-facing cards, gather spacing, and independent root/arrival bend curves. Bun helpers create wrapped volume and center tucks. Braids can follow separate editable splines, with freeform positioning, surface snapping, and endpoint attachments to scalp or helper surfaces.
- Added form/cage editing, atlas-region editing and weighted strip selection, root-to-tip vertex colors, scalp vertex-color shading, and final-card scalp-clearance controls. Existing grooms can be rebound to a race or generated character for skin-weight copying.
- Added LOD and triangle-budget controls, validation, and baking to meshes, slots, overlays, wardrobe recipes, and preview prefabs.
- Added PointySwept, Curly, ShortHairPart, and BraidedBun examples and variations, distributed in the separate Hair Card Examples companion package. ShortHairPart replaces the RegularHaircut example name and includes natural and front-flip variants, with a 20,000-triangle top-LOD goal. BraidedBun examples use gathered scalp hair, a fuller bun, a surrounding braid spline, and fine flyaways.
- Added lit URP hair shaders with Cutout, Alpha Blended, and Hybrid opaque-core/soft-fringe rendering. Root/tip colors, opacity, shine, roughness, and Matte/Natural/Glossy finish controls make shading adjustable without replacing the atlas.

Hair workflow fixes and usability improvements:

- Exposed the width-along-card curve and improved profile labels. Groom groups, helpers, and LOD entries display meaningful names instead of internal identifiers.
- Corrected root/tip tint alpha handling and separated density adjustment from user opacity. Hybrid rendering keeps faded regions out of the opaque core so the fringe can blend them. Preview material copies avoid changing shared source materials inadvertently.
- Improved card clearance around the scalp, including short hair behind the ears, and reduced unnecessary ringlet geometry through configurable sampling and simplification.
- Fixed texture-map previews disappearing after painting when temporary GPU references were lost, without discarding the saved painting or consuming an Undo step.
- Added an Exit Stage button and improved floating-toolbar layout around docked panels and narrow views. Improved sample importing, validation UI, saving, and recovery behavior.

See the [Hair Cards guide](../HairCards/Documentation/README.md), [ShortHairPart guide](../HairCards/Documentation/ShortHairPartGuide.md), and [BraidedBun guide](../HairCards/Documentation/BraidedBunGuide.md).

### Generated Resource Reuse and Crowd Profiling

- Added per-character **Cache and Reuse (NPCs)** options for generated meshes and atlases/matching materials. Both default to off, leaving existing build behavior unchanged until enabled. Matching characters share generated outputs while retaining their own skeletons, animation, pose, and live blendshape weights.
- Mesh matching accounts for source geometry, modifiers, masks, skinning, LODs, atlas UV layout, and baked/included blendshapes. Atlas channels are matched independently of surface material parameters, so different material instances can still share textures.
- Added sharing of matching in-progress incremental mesh builds and pending atlas readbacks. Reference-counted ownership, cancellation handling, and copy-on-write helpers protect shared resources when avatars rebuild, are destroyed, or need private edits. Unsupported/custom paths retain a private-build fallback.
- Reduced lookup overhead with cheap first-stage signature rejection, cached source fingerprints, and early atlas hits before drawing-material preparation. Hashes narrow the search; exact input comparisons still decide whether sharing is safe. Empty `AtlasUpdated` events no longer force a texture-sharing bypass; callbacks that may modify an atlas remain conservative.
- Added **Maximum Unique Characters** to `UMARandomAvatar`. The default of zero preserves unlimited random generation; a positive limit creates a pool of randomized appearances for subsequent characters to reuse.
- Added a runtime Resource Usage Monitor to **U3-Generating Random Characters**, with repeatable reuse OFF/ON runs, generation timings, cache hits and pending joins, bypass reasons, unique mesh/texture memory, and report/JSON export. Atlas preparation, lookup/binding, and generation are reported separately.
- Fixed duplicate serialization of reuse option fields and improved shared-output cleanup, renderer ownership, cloning, and reload handling.

Reuse avoids repeated generation and output allocations for matching inputs; it does not remove per-avatar animation, skinning, or draw calls. See [Generated Resource Reuse](GeneratedResourceReuse.md) for matching rules, lifecycle requirements, and measurement details.

### Automatic Slot Preparation and Blendshape Correctness

- Existing SlotDataAssets automatically prepare missing, outdated, or damaged metadata on first use, with no migration dialog or required manual upgrade. In edit mode, editable persistent slots are marked dirty so the next normal save stores the prepared format. Player and read-only/package assets can prepare in memory without writing source files.
- Added versioned source fingerprints, validated counts/bounds, blendshape channel flags, and sparse affected-vertex metadata. Saved preparation is verified and reused rather than repeatedly reconstructed, reducing repeated source-validation and blendshape-processing work.
- Fixed exact zero-delta detection and multi-frame blendshape baking, including normal-only, tangent-only, and previous-frame-only changes. Tiny nonzero deltas are preserved. Preparation/saving can remove exactly-zero optional normal/tangent arrays; dense frames avoid redundant full affected-vertex lists.
- Added invalidation across supported slot editing/building paths, editor changes, Undo/Redo, and imports, plus safe rebuilding/fallback for stale preparation. Custom runtime code editing source arrays directly must call `InvalidateBuildData()` after its edit batch.
- Added optional **UMA > Slot Preparation** maintenance commands and storage/performance benchmarks. Duplicate prepacked vertex streams and topology buffers were evaluated but are **not** stored in the production format; their extra storage was not justified by the measured stage costs.

Preparation metadata has a storage cost; savings from stripping empty channels depend on the slot. This is not a blanket reduction in every slot's size. See [Automatic Slot Preparation](SlotPreparation.md) for migration, invalidation, and benchmark details.

### Realistic URP Skin and Facial Visemes

- Added a separate, opt-in realistic URP skin shader using the existing UMA skin texture inputs, with optional shading-control textures. It combines two specular lobes, curvature-aware color diffusion, thin-area backlighting, adjustable pore detail, and highlight filtering. It approximates skin scattering without requiring HDRP screen-space subsurface scattering.
- Added Natural, Matte, and Dewy example skin materials/UMAMaterials and a **Create Realistic URP Copy** command that preserves existing texture assignments and material settings. Existing skin shaders and materials are not replaced automatically.
- Added all 15 Meta-style visemes as DNA BonePoses, with emphasized and mild versions, to **UMA 30 Expression Set_ExpressionGroup** and **UMA 30 Expression Set_ExpressionGroup_Mild**. Poses use the UMA 3 Mandible, lip, and tongue bones and were checked on the standard male and female avatars.
- Corrected vowel mouth opening and lip pursing, added the slightly open authored silence pose, and improved facial-bone classification so expression overrides address the appropriate jaw, lip, and tongue controls.
- Added adjustable natural head micro-movement while DynamicExpressionPlayer overrides the head: eased idle motion, speech-timed movement coordinated with visemes, and restrained expression-driven motion, without accumulating rotation offsets.

See [Realistic URP Skin](../SRP/Shaders/Skin/README.md) and [UMA 3 Visemes](UMA3Visemes.md).

### Editor Tools and Runtime Fixes

- Added an unused-asset scanner for UMAMaterials, Materials, and Shaders, with a selectable results grid and deletion workflow. Global Library registration alone does not count as usage; deleting a registered but otherwise unreferenced asset also removes its index entry.
- Improved texture/material usage inspection and item-grid presentation, and added a slot blendshape-name renaming utility with preview and validation.
- Reduced DynamicCharacterAvatar Inspector overhead by caching DNA/group metadata and avoiding repeated reconstruction on every GUI event. Stabilized Inspector layout during avatar changes, including `LoadAvatarDefinition` while the avatar is selected, to prevent mismatched layout-group errors.
- Improved Race Inspector save/refresh lifecycle handling so edits survive selection and Inspector changes reliably.
- Fixed legacy UMA 2 Dynamic DNA loading in UMA 3 to avoid invalid embedded object references and recurring `bDnaAsset` type-mismatch warnings.
- Fixed RandomCharacterWalker movement/animation synchronization, including slow-motion behavior and running animations continuing while a character is stationary.
- Fixed duplicate generators/renderers and related lifecycle issues when domain/scene reload is disabled. Improved ragdoll renderer bounds and the shooter sample's mouse-capture behavior.
- Added optional MagicaCloth2 Bone Spring support alongside Bone Cloth integration, and repaired affected shader-graph/import formatting.
- Improved bone-baking integration with the default mesh pipeline, preserved atlas UVs and animated poses during mesh-only rebuilds, and corrected child reparenting when baked parent transforms are removed.

### Regression Coverage

- Added and expanded tests for generated-resource equality and lifetimes, pending-build cancellation, automatic slot conversion/save/reload, sparse blendshapes, source invalidation, editor lifecycle/performance, legacy DNA serialization, walker behavior, and hair generation/painting/shading workflows. Slot packing benchmarks remain available for future platform-specific decisions.

## Earlier additions since UMA 3.04

### Overlay Painter
- UI overhaul, new Compact Mode
- New toolbars
- Stubble Maker generator
- Scar generator
- Normal control layer to modify normal maps with height maps. 
- Corrosion generator
- Various bug fixes
- Massive paint speedup
- Split brushes and brush settings into separate dockable windows
- New - Material Preset system - save layer stacks, with masks, blending, generators, effects. 
### Gore System
- New fluid system for bleeding
- Surface cuts, with adjustable fluid bleeding
- Amputations (bone level) - cut off arms/legs, hands, etc.
- Bleeding decals - bullet holes, etc.

## What's New Since the UMA 3.02 Release

UMA 3.04 is the cumulative release from UMA 3.02 forward. It includes everything previously prepared for the unreleased 3.03 together with the package, sample, reliability, and release-readiness work completed afterward; 3.03 is not a separate upgrade prerequisite.

### New Authoring and Animation Tools

- Added Overlay Painter, with synchronized 2D and 3D painting, brushes, paths, masks, layer groups, channel-aware compositing, normal generation from height data, and texture/overlay export.
- Expanded Overlay Painter with persistent production Generator and Filter layers, including cloth, organic and metal weathering, Quilt, Embroidery, Perforation, Atlas Scatter, multi-channel or mask-only Text with editable ribbon guides, and accelerated Kuwahara, quantization, and toon stylization.
- Improved Overlay Painter persistence, recovery, history, plugin transactions, export validation, normal controls, and optional 2D Sprite grid integration. Package installations keep writable documents, exports, and recovery data in the project rather than modifying the installed package.
- Added the Dynamic Expression Player, providing race-specific expression groups, layered input sources, procedural eye and blink support, runtime bone, blendshape, and material effects, plus legacy migration and diagnostics.
- Improved Icon Creator with deterministic thumbnail generation, supersampled camera captures, stable asset paths and GUIDs, safer overwrites, and optional Sprite Atlas V2 generation organized by race and wardrobe region.
- Added posed-character skinning-weight touchup, including brush-based vertex selection, weight visualization, normalization, preview, and saving changes to the source SlotDataAsset.
- Expanded Slot Builder and UDIM workflows with in-place slot updates, preserved metadata, improved seam and weld handling, UDIM inspection, and direct Overlay Painter access for slots and UDIM groups.
- Added the Pelvis Controller Animator and expanded secondary animation tooling and tests for pelvis, shoulder, torso, and leg correction.
- Added and documented new asset-discovery, consolidation, animation, pose, race, prefab and scene, texture, slot, overlay, and wearable utilities.

### Package Manager and Project Data

- Added full Unity Package Manager support for installing UMA from `Packages/com.umasteeringgroup.uma`, while retaining the traditional `Assets/UMA` source-development layout.
- Added `com.umasteeringgroup.uma2` as an optional legacy-content package. Its version tracks the base UMA package and its only package dependency is `com.umasteeringgroup.uma`.
- Added package-location-independent asset resolution so settings, the Generator Prefab, Global Library, shaders, documentation, Welcome scenes, defaults, and other installed resources load correctly from either `Assets` or `Packages`.
- Added cached UMA settings resolution. Project Settings, generation, the Welcome Window, and editor tools now share the correct active settings without repeatedly loading the asset during character generation.
- Added project-owned writable data under `Assets/UMAProjectData` for package installs, including settings overrides, the Global Library, generated assets, Overlay Painter documents and recovery data, tasks, captures, and test artifacts. Installed package content remains read-only and update-safe.
- Reorganized assembly definitions and corrected duplicate GUIDs introduced by moved bridge files. Addressables, FBX Exporter, 2D Sprite, and Test Framework integrations are isolated behind dependency-neutral bridges or constrained assemblies, preventing duplicate assemblies and missing-package compilation failures.
- Removed HDRP as a forced consumer dependency. The UPM package installs the URP/core shader dependencies it uses, while HDRP support remains optional instead of being pulled into URP projects.
- Added a Package Dependencies window for traditional `Assets/UMA` imports and clearer guidance for required and optional integrations.
- Prevented generated Input System wrappers and editor scripts from creating duplicate types or leaking into consumer `Assembly-CSharp` assemblies.
- Improved Global Library duplicate resolution so valid package assets win over stale, null, or legacy duplicates, including core assets such as the Capsule Collider slot.

### Welcome Window and Editor Reliability

- Updated the Welcome Window to display the active installed UMA version and settings, open sample scenes from either supported install location, and open this file in the Documentation Browser from **What's New**.
- Required package guidance now opens once per distinct setup state in an editor session. Closing the Welcome Window suppresses repeat prompts until the render-pipeline or content-installation state changes; **UMA > Welcome to UMA** always opens it manually.
- Restored **Recompile Shaders** with package-aware shader discovery and material repair.
- Reworked **Scan Scene** to check current UMA 3 setup problems such as settings and Generator Prefab validity, unresolved avatar races or starting recipes, disabled generation, missing generated meshes, and broken materials or shaders.
- Reworked **Scan Project** to validate the Global Library, races, slots, overlays, materials, text and wardrobe recipes, and wardrobe collections without rewriting content.
- Improved editor resilience during imports and domain reloads, including null-target handling in the Global Library inspector, balanced custom inspector layout scopes, and stable object/session identifiers.
- Disabled **Load File On Start** by default for newly configured Dynamic Character Avatars while retaining it for intentionally configured recipe-loading workflows.

### Runtime, Rendering, and Sample Content

- Improved WebGL and no-Burst support, added optional UMA Toolbar visibility, and expanded DNA cleanup, validation, and editor diagnostics.
- Corrected Dynamic Expression Player saccades so both eyes glance together instead of mirroring into crossed or splayed poses, and corrected runtime animation-curve test setup for non-Legacy clips.
- Improved texture and editor reliability, including transparent atlas prefill, overlay-level base-color multiplication, wardrobe-recipe cloning and conversion, project-item status display, and broader automated test coverage.
- Corrected transient physics and jiggle-prefab serialization and reserialized affected assets to prevent inconsistent Prefab Importer results.
- Updated UMA3 sample scenes and prefabs to use only UMA3 or shared Core assets. Legacy UMA2 references were removed, animations and controllers were repaired, and the samples now work when the optional UMA2 folder is not installed.
- Fixed Random Avatar setup so generated characters receive a valid Animator Controller before building, and kept generated LOD meshes readable when runtime LOD processing needs to rewrite indices.
- Added a root-motion Random Character Walker to the random-generation sample, with bounded wandering, pauses, speed-driven animation, character avoidance, crowd separation, and stall recovery. The Challenger locomotion controller now uses `Chal_Idle` and `Chal_Walk`.
- Refreshed sample materials, renderer assets, races, recipes, T-poses, DNA poses, physics definitions, and pipeline-specific content for reliable clean-project imports.

### Validation and Test Coverage

- Added Release Asset Validation with structured reports and guided repair actions for missing references, stale serialized GUIDs, misplaced dependencies, and non-applicable material properties.
- Added explicit boundary checks for UMA3 and optional UMA2 sample assets. Each sample set may reference only its own folder and permitted shared Core content, and all tests run when UMA2 is absent.
- Added package-readiness, assembly-dependency, GUID-location, settings and Generator Prefab, Global Library, scene-reference, race smoke, renderer, thumbnail, and repair-utility tests.
- Added clean-package checks that guard against duplicate assembly definitions, duplicate GUIDs, accidental package writes, forced optional integrations, legacy sample dependencies, and consumer-project type conflicts.
- Standardized the supported editor baseline on Unity 6.3 and newer.

## What's New Since the UMA 3.01 Release

- Added the Incremental Mesh Combiner, which spreads expensive mesh generation across frames while keeping the current character visible and animated until its replacement mesh is ready.
- Moved more mesh preparation, blendshape processing, source analysis, and mesh-modifier work off the main thread, with successful validation caching to reduce repeated work.
- Added detailed incremental-generation statistics, including per-step average and maximum times, budget overruns, runtime timing, and CSV export for crowd profiling.
- Improved generator reliability, including automatic scene-generator creation, safe cleanup when an avatar is destroyed during generation, and better toolbar and combiner-switching support.
- Completed the Unity Spring Joint Animator and expanded the bone-animation documentation and tests.
- Improved the crowd and character-creator samples, including restartable crowd profiling, timing resets, camera navigation fixes, and generator diagnostics.
- Reorganized shared Core and SRP assets so the optional `Assets/UMA/UMA3` sample and content folder can be removed without breaking retained UMA systems.
- Refreshed the documentation browser, artist-facing guides, shader assignments, materials, and release folder layout.

## Changes Since the Initial UMA 3.0 Release

- Added faster jobified and bone-baking mesh combiners, parallel processing, and generation optimizations.
- Introduced MeshModifier sculpting, multiple brush modes, AutoSculpt, clothing-wide sculpting, and blendshape export.
- Added the Clothing Conformer workflow for fitting garments to modified characters.
- Expanded decal authoring with RenderTexture decals, stamp editing, documentation, diagnostics, and guided scene instructions.
- Improved HDRP and Shader Graph support, including automated HDRP project setup and material repair.
- Added the UMA Toolbar, diagnostics, documentation browser, recipe graph editor, and streamlined menus.
- Fixed texture leaks, atlas and mesh-only builds, bindposes, DNA accumulation, LOD behavior, recipe saving, and skeleton stability.
- Updated compatibility for recent Unity 6 releases and refreshed sample content, hair, eyebrows, lighting, and scenes.

UMA 3 is the next major branch of UMA. It is currently represented by the repository's `develop` branch and has not yet been merged into the default branch. This document is written for users who want to know what they can do differently in UMA 3, what to try first, and what to watch for when moving content from UMA 2.

Scope of this document:
- The original branch comparison was made on May 27, 2026. The historical long-form notes below cover the follow-up work through July 16, while the cumulative release summary above continues through the current package baseline.
- `origin/master` is the repository's default branch in this checkout, so it is treated here as the current main-line baseline.
- The merge base used by Git was `1ab11b099730cfa78259aba6f875cdec230ca766`.
- The branch diff is very large and includes generated assets, imported assets, scene changes, and project cleanup. This document summarizes the user-facing code, tooling, workflow, documentation, content, and reliability changes.

## Updates Since the Original May 29 Snapshot

The following changes landed after the first version of this document and are included in the current UMA 3 branch through July 16, 2026.

### Bone Baking And Mesh Combiners

- Added the `UMADefaultBoneBakingMeshCombiner`, derived from the default combiner pipeline, with `UMABoneBakingMeshCombiner` retained as a compatibility component for existing scenes.
- Added shared retargeting, mesh-building, and improved-skeleton support for baking bone influence into generated meshes while preserving explicitly unbaked animated bones.
- Added parallel/jobified bone-baking skinning through `BoneBakingSkinningJobContext` and the retargeting path.
- Fixed accumulated bindposes, DNA accumulation, rig-only rebuild state, hips rotation preservation, and skeleton recovery when switching between baked and normal combiners.
- Fixed atlas UV preservation for mesh-only and rig-only builds, including bone-baking and jobified combiner paths.
- Added second-pass material support and improved jobified-combiner pass-two behavior.
- Added bone-baking skeleton tests covering default and compatibility combiners, rig-only UV behavior, bindposes, DNA effects, preserved bones, and jobified paths.
- Added an editor combiner switcher and exposed both bone-baking combiners in the combiner tests, editor UI, `NewUMAGUI`, documentation, and the UMA Toolbar.
- Expanded `NewUMAGUI` timing tests to cover all supported combiners and added a controlled option to load blendshapes normally or bake every available blendshape at value `0.5`.

### UMA Toolbar And Diagnostics

- Added a dockable Scene View overlay named **UMA Toolbar**.
- Moved Scene View camera save/restore actions into the toolbar.
- Added selected-UMA full, rig/DNA-only, mesh-only, and texture-only rebuild actions, plus a rebuild-all-editor-UMAs action.
- Added active-combiner selection, UMA focus targets, skeleton and bone-name display, automatic editor-generation pause, and a tools menu.
- Added selected-UMA diagnostics showing race, dirty flags, skeleton and generated-mesh counts, active combiner, generator timings, and rebuild timing.
- Added runtime-data inspection and expanded diagnostics access from UMA editor tools.

### Texture Lifetime, Atlas Reliability, And Resource Cleanup

- Added names and ownership metadata to UMA atlas `RenderTexture` instances so textures can be associated with a character, atlas, material, and channel.
- Added the **UMA Render Textures** diagnostics window, grouped by character, with refresh, auto-refresh, selection, orphan detection, and release/destroy actions.
- Improved cleanup of temporary, persistent, pending-readback, and replaced atlas textures to reduce leaks during repeated builds.
- Added safer texture saver and normalizer cleanup paths and improved RenderTexture-to-CPU cleanup accounting.
- Added support for forcing selected texture channels to use existing atlas textures to reduce VRAM use.
- Fixed material parameter initialization when existing textures are used, normal-map handling for already-swizzled data, and several SRP texture/material edge cases.
- Organized SRP-specific materials and shader assets and added HDRP diffuse ShaderGraph support alongside the existing URP workflows.

### DNA, Skeleton, And Pose Authoring

- Added and expanded bone-pose conversion, build, mixing, and editing workflows, including IK editing and improved pose diagnostics.
- Added bone animator samples and improved bone visualizer tooling.
- Fixed DNA accumulation in bone-baking builds and corrected several bone-scale, bone-transform, and DNA effect interactions.
- Fixed empty DNA lists becoming null during avatar-definition unmarshalling.
- Expanded the new DNA documentation and artist-facing DNA creation guide.

### Mesh Hiding, Vertex Editing, And Sculpting

- Added mesh-modifier sculpt mode with Add, Remove, Smooth, brush shape, radius, falloff, symmetry, and normal-update options.
- Added mesh-hide face selection and raycast-occlusion workflows, including better submesh and LOD validation.
- Updated ignore-tag handling across mesh-hide, overlay, generator, skeleton, and mounted-item paths.
- Corrected suppressed-overlay behavior so suppression is applied to the intended overlay data.
- Added prominent top-right Close buttons to the vertex and face editor stages with Save/Discard/Cancel prompts for unsaved selections and sculpt previews.
- Expanded the artist-facing `MeshHideAssets.md` guide from the MeshHideAssets manual and added separate documentation for mesh combiners and mesh-modifier sculpting.

### Clothing Conformer And Secondary Motion

- Added the Clothing Conformer runtime component, bind-data assets, mesh-conforming utilities, editor, sample bind assets, and editor tests.
- Added and corrected chain-jiggler and secondary-motion workflows, including new UMA chain-jiggle animation support and sample content.
- Updated clothing and sample character scenes to exercise conforming and secondary motion.

### Wardrobe, Recipe, And Editor Workflow Improvements

- Added a wardrobe recipe graph editor for Unity 6.4 and newer.
- Improved recipe auto-save behavior and corrected cases where recipe changes were not persisted.
- Improved static-load clearing so repeated editor and runtime loads do not retain stale generated state.
- Improved slot and recipe inspectors, race tooling, overlay inspection, shared-color editing, mesh information viewing, and slot normal normalization.
- Added asset-index cleanup utilities and consolidated asset cleanup into a guided dialog.
- Consolidated UMA menu items and expanded editor test, smoke-test, and tool entry points.
- Improved Simple LOD rebuild behavior and generated-mesh cleanup across combiners.

### Content, Materials, And Samples

- Added and refreshed UMA 3 race content, including Half-Orc updates, female-face fixes, baked T-poses, pose assets, hair and wardrobe content, and updated sample scenes.
- Added or refreshed sample scenes for bone animators, clothing conforming, mesh combiners, save/load, character creation, and runtime construction.
- Updated UMA 3 SRP materials, shader packages, hair and skin assets, and release-facing material defaults.

### New And Updated Documentation

Since the initial snapshot, the documentation set now also includes:

- `Docs/ContentCreation.md`
- `Docs/CreatingANewRace.md`
- `Docs/GettingStarted.md`
- `Docs/BoneAnimators.md`
- `Docs/ClothingConformer.md`
- `Docs/DNACreationGuide.md`
- `Docs/DynamicCharacterAvatar.md`
- `Docs/MeshCombiners.md`
- `Docs/MeshModifiers.md`
- `Docs/MeshModifierSculpting.md`
- `Docs/NewDNASystem.md`
- `Docs/OverlayDataAsset.md`
- `Docs/RaceData.md`
- `Docs/RandomAvatar.md`
- `Docs/RendererAssetsAndCloth.md`
- `Docs/SlotDataAsset.md`
- `Docs/UMAAssetIndexer.md`
- `Docs/UMAMaterial.md`
- `Docs/UMASimpleLOD.md`
- `Docs/DynamicCharacterBuildOptimizationPlan.md`

The README documentation map was expanded to link every current Markdown guide in `Assets/UMA/Docs`.

## At A Glance

UMA 3 is a broad modernization of UMA's content, authoring tools, runtime APIs, and sample scenes.

The biggest changes for most users are:
- A new UMA 3 content set under `Assets/UMA/UMA3`.
- A new set of UMA 3 sample scenes covering character creation, random characters, decals, save/load, DNA sliders, item equipping, Timeline, photobooth tooling, and runtime construction.
- A rewritten DNA path that can drive blendshapes, bone transforms, bone poses, mesh modifiers, overlay UVs, and shared colors through a unified set of DNA effects.
- Better wardrobe authoring, including overlay positioning in the recipe editor and placeholder/wildcard slots for overlay-only recipes.
- A cleaner wearable item API on `DynamicCharacterAvatar` for setting, appending, removing, clearing, and querying equipped items.
- New and improved mesh hide, mesh modifier, decal, texture utility, UDIM, and ShaderGraph workflows.
- Better runtime setup and validation, including generator creation/help in the Welcome window and a stronger recommendation to rebuild the UMA Library after importing an UMA update.

## Start Here

After importing or updating UMA 3:

1. Open the UMA Welcome window.
2. Rebuild the UMA Library so the asset index reflects the new folder layout and content.
3. Install UMA's URP or HDRP support, then open a sample scene in `Assets/UMA/SRP/Samples/Scenes`.
4. Try the Character Creator scene first if you want an end-user view of the new wardrobe, DNA, and color workflows.
5. Try the Decals scene if you are evaluating the new decal system.
6. Try the construction and save/load scenes if you are integrating UMA into runtime code.

Useful entry scenes include:
- `Assets/UMA/SRP/Samples/Scenes/U3-Character Creator.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-How to equip items.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-How to Use a Slider to control DNA.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-How to Load and Save a DCA to a string.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-Generating Random Characters.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-Decals.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-Integrating with Timeline.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-Tools-Photobooth.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-Ragdolls and Shooting Example.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-How to Construct a DCA from scratch.unity`
- `Assets/UMA/SRP/Samples/Scenes/U3-How to Construct and load a DCA from a prefab.unity`

## New UMA 3 Content Library

UMA 3 adds a new content tree at `Assets/UMA/UMA3`. This is the main place to look for the new UMA 3-era content and examples.

Important folders include:
- `Animation`: UMA 3 pose and idle animation assets.
- `Colors`: shared color tables for eyes, hair, lips, makeup, skin, and tattoos.
- `Decals`: decal sample assets, overlays, materials, and demo content.
- `DNA`: body, face, pose, and race DNA assets for the new DNA workflows.
- `Documentation`: archived source documentation retained for reference. Current guides are Markdown files in `Assets/UMA/Docs`.
- `Expressions`: expression-related content.
- `FBX`: imported model sources and supporting assets.
- `Getting Started`: starter prefab content.
- `MeshModifiers`: mesh modifier examples.
- `Physics`: physics and secondary motion content.
- `Races`: UMA 3 race assets.
- `RandomCharacters`: random-character setup assets.
- `Scenes`: UMA 3 sample scenes.
- `Settings`: UMA 3 settings assets.
- `Textures`: UMA 3 texture content.
- `Wearables`: the new UMA 3 wardrobe and wearable item library.

The `Wearables` folder contains a much larger wardrobe set than the old samples, including hair and beards, wardrobe items, hide assets, icons, medieval items, underlayers, sportswear, shirts, shoes, skirts, pants, and color-variant clothing.

## Better First-Run And Project Setup

The Welcome window now presents UMA 3 guidance and a dedicated What's New section. It directs users to rebuild the UMA Library after importing a new update and provides checks for common setup problems.

User impact:
- First-time setup is clearer.
- Missing or inactive generators are easier to detect and fix.
- The Welcome window can help add or activate an UMA Generator and set safer generator defaults.
- UMA 3 is moving toward less manual generator setup; the branch notes call out runtime generator creation as a major direction.

When updating from an earlier UMA 3 release, rebuild the library before testing scenes or judging missing content. Many systems rely on the asset index to locate recipes, races, overlays, slots, addressable metadata, and generated content.

## New DNA System

UMA 3 introduces a new DNA architecture alongside legacy DNA support. `RaceData` now includes a `useNewDNA` flag and a `DNACollection`, and the new runtime DNA code lives under `Assets/UMA/Core/Scripts/NewDNA`.

The new DNA system is built around DNA groups, DNA instances, curves, and effects. Effects can drive multiple kinds of changes:
- Blendshape effects.
- Bone pose effects.
- Bone rotation, scale, translation, and transform effects.
- Mesh modifier effects.
- Overlay UV transform effects.
- Shared color effects.
- Shared color channel and property effects.

User impact:
- Artists and technical artists can build more varied characters from one model and one race family.
- Runtime developers get a more flexible customization model than old fixed DNA converters.
- DNA can now participate in visual systems beyond only classic morph and bone changes.
- The new UMA 3 DNA assets under `Assets/UMA/UMA3/DNA` provide examples for body, face, pose, and race-driven setup.

Relevant files and folders:
- `Assets/UMA/Core/Scripts/NewDNA`
- `Assets/UMA/UMA3/DNA`
- `Docs/NewDNASystem.md`
- `Docs/DNACreationGuide.md`
- `Assets/UMA/Core/StandardAssets/UMA/Scripts/RaceData.cs`

## Race And Model Authoring Improvements

UMA 3 includes a new UMA model direction with blendshape and race-generation support. The goal is to allow more races and body variations to share one base model and a more consistent authoring pipeline.

User-facing improvements include:
- Race-based baked blendshape support.
- Race-level manual renderer bounds for cases where generated bounds are not stable enough.
- New race assets in the UMA 3 content folder.
- Cross-compatible race workflows continue to be important for wardrobe reuse.

Migration note: old `RaceData.backwardsCompatibleWith` is deprecated. Use Cross Compatible Races instead. The code still contains migration support for older assets, but new work should use the cross-compatibility settings exposed by RaceData and related inspectors.

## Wardrobe And Wearable Item Workflow

UMA 3 continues to center normal player-facing equipment around wardrobe recipes, but the authoring workflow is much stronger.

Major improvements include:
- Overlay positioning tools in the Wardrobe Recipe Editor.
- Alignment dialogs for moving and matching overlay rectangles.
- Placeholder slots that are not backed by a `SlotDataAsset`.
- Wildcard and placeholder slot matching by tags.
- Race restrictions for wildcard and placeholder behavior.
- Better matching criteria and slot inspection in the recipe editor.
- Cleaner shared color handling for skin, hair, fabric, makeup, tattoo, and dye channels.
- Better support for mesh hide assets, mesh hide collections, and mesh modifiers on wardrobe recipes.

Placeholder slots are especially important. They let a recipe carry overlays without adding a rendered mesh. At build time, UMA matches the placeholder's tags against real target slots and applies the overlays there. This is useful for tattoos, makeup, decals, scars, dirt layers, fabric details, and any overlay-only item that should attach to different body or clothing variants.

For details, see:
- `Docs/WardrobeRecipeEditor.md`
- `Docs/DynamicCharacterAvatar.md`
- `Docs/SlotDataAsset.md`
- `Docs/OverlayDataAsset.md`

## Wearable Item Runtime API

`DynamicCharacterAvatar` now has a clearer wearable item API for runtime inventory, character creator, and equipment screens.

Useful methods include:
- `SetWearableItem(UMAWardrobeRecipe)`: equip or replace the main wearable for its wardrobe slot.
- `AppendWearableItem(UMAWardrobeRecipe)`: stack an additive wearable on the same slot.
- `RemoveWearableItem(UMAWardrobeRecipe, bool removeAllMatching = false)`: remove one wearable or all matching instances.
- `ClearWearableItems(string region, bool clearWardrobeCollectionItems = true)`: clear a wardrobe region and optionally remove collection-provided items too.
- `GetAppendedWearableItems(string region)`: get additive wardrobe recipes stacked on a region.
- `GetAppendedItems(string region)`: get additive text recipes stacked on a region.

User impact:
- Character creator UI code can work with wearable items directly instead of manually juggling slot dictionaries.
- Additive items such as tattoos, makeup, decals, accessories, and layered detail recipes are easier to stack.
- Inventory systems can distinguish replacing a base item from appending a secondary item.

For a deeper runtime guide, see `Docs/DynamicCharacterAvatar.md`.

## Mesh Hide, Mesh Modifiers, And Vertex Editing

UMA 3 includes substantial work on mesh hiding and mesh modification workflows.

Mesh hide improvements include:
- `MeshHideAssetCollection` support.
- Compression-related updates.
- Better editor workflows for selecting and painting hidden geometry.
- Raycast occlusion tools in the face/editor stage for generating hide data from visible slot occlusion.
- Better validation around submeshes and LOD data.

Mesh modifier improvements include:
- New and updated mesh modifier editor paths.
- Mesh modifier examples under `Assets/UMA/UMA3/MeshModifiers`.
- Integration with the new DNA effect system through mesh modifier DNA effects.
- Artist and technical-artist workflows in `Docs/MeshModifiers.md` and `Docs/MeshModifierSculpting.md`.

User impact:
- Clothing can hide covered body triangles more reliably.
- Content creators have better tools for fixing clipping and deformation problems.
- DNA, wardrobe recipes, and mesh modifiers can work together more cleanly.

For details, see `Docs/MeshHideAssets.md`, `Docs/MeshModifiers.md`, and `Docs/MeshModifierSculpting.md`.

## Decal System Improvements

UMA 3 adds a much more complete decal workflow. The branch includes both slot-based decals and RenderTexture-based decal stamping.

Highlights include:
- `DecalSlotBuilder` for building decal slots from selected triangles.
- `DecalRenderTexture` for stamping overlay textures into UMA-generated render textures.
- `DecalRTStampAsset` and `DecalRTStampSlot` for saving and replaying RenderTexture decal stamps.
- Decal dilation shaders to reduce visible edges.
- Better handling for slot groups when replaying stamps or matching decal targets.
- A dedicated UMA 3 decal scene and decal sample assets.

User impact:
- You can build gameplay-facing tattoos, scars, wounds, marks, makeup, or painted details more directly.
- RenderTexture decals can be saved and restored instead of being purely temporary runtime state.
- The sample scene gives a practical place to test placement, scale, rotation, dilation, and target matching.

For details, see:
- `Docs/Decals.md`
- `Assets/UMA/Core/Decals`
- `Assets/UMA/SRP/Samples/Scenes/U3-Decals.unity`

## Textures, UDIMs, ShaderGraphs, And Materials

UMA 3 adds new texture and rendering workflows for modern Unity projects.

Highlights include:
- UDIM support in slot builder workflows.
- Texture2DArray generation and documentation.
- UMA 3 ShaderGraph assets for URP and HDRP skin, hair, and lit materials.
- Updated shader packages and UMA material assets.
- Multiple RenderTexture format support in the texture processing path.
- Updated shared color tables and color lookup workflows.

User impact:
- Artists can use larger, multi-tile texture layouts when needed.
- Technical artists can author modern ShaderGraph materials for UMA 3 content.
- Runtime builds can handle more texture format combinations.
- Shared colors are easier to standardize across skin, hair, eyes, makeup, tattoos, and wardrobe items.

Relevant files and docs:
- `Docs/Textures-UDIM-Arrays.md`
- `Assets/UMA/Core/ShaderGraphs`
- `Assets/SourceShaders`
- `Assets/UMA/UMA3/Colors`
- `Assets/UMA/Core/StandardAssets/UMA/Scripts/TextureProcessPro.cs`

## Performance And Runtime Generation

The UMA 3 branch includes many runtime and editor performance improvements. Most users will feel these as faster or more stable character builds, especially when working with many slots, overlays, blendshapes, or generated assets.

Highlights include:
- Job/Burst-aware mesh combining code paths.
- Parallel bone baking and improved jobified mesh-combiner pass-two processing.
- Array pooling in mesh-combining hot paths to reduce garbage collection pressure.
- A Mesh API combiner option in UMA settings.
- Texture merge capacity reuse and RenderTexture format handling.
- Clean rig-only and mesh-only rebuild behavior for atlas UVs, bindposes, DNA, and skeleton transforms.
- Runtime generator setup and validation improvements.
- Better behavior around renderer regeneration and renderer bounds.

User impact:
- Character generation should be more robust in complex scenes.
- Large wardrobe stacks and high-overlay characters are better supported.
- Runtime projects have more settings to tune generation and combiner behavior.

Because performance depends heavily on project content, platform, pipeline, and settings, test your own scenes before making release decisions.

## Addressables And Asset Indexing

Addressables support continues to be part of the UMA 3 workflow.

Highlights include:
- Recipe and dependency export to Addressables.
- Label and group generation through the `SingleGroupGenerator` editor plugin.
- Texture stripping and restoration metadata for overlays.
- Asset index entries that can track addressable flags, addresses, labels, and groups.
- Runtime preloading paths that can resume character builds after addressable assets are available.

User impact:
- Large UMA libraries can be streamed or split into downloadable groups.
- Overlay textures and recipe dependencies can be made addressable while still being discoverable by UMA.
- Rebuilding the UMA Library is more important after moving content or changing addressable settings.

For details, see:
- `Docs/Addressables.md`
- `Docs/UMAAssetIndexer.md`

## Sample UI And Runtime Examples

UMA 3 includes a new sample UI path under `Assets/UMA/UMA3/Scenes/Scripts`.

Examples include:
- `NewUMAGUI`: character creator style UI.
- `ConstructDCAFromScratch`: build a DCA through code.
- `ConstructDCAFromAPrefab`: construct and load from a prefab path.
- `SaveAndLoadSample`: save and load a DCA to a string.
- `SliderController`, `DNAEffector`, and `ColorEffector`: drive DNA and colors from UI.
- `ItemEffector`: equip and change items from UI.
- `SceneLoader`: move between sample scenes.
- `LODDisplay`, `StatDisplayer`, and `HUDFPS`: sample diagnostics.

User impact:
- New users have more complete examples to copy from.
- Runtime developers can see practical code paths for common character creator tasks.
- UI implementers can follow the sample selector interfaces for DNA, color, and item choices.

## Documentation Added Or Updated

Current UMA documentation is maintained as Markdown in `Assets/UMA/Docs`. The older PDF and UMA 2 documentation folders are archival sources rather than the active manuals.

Start with:
- `Docs/WhatsNewInUMA3.md`
- `Docs/GettingStarted.md`
- `Docs/ContentCreation.md`
- `Docs/CreatingANewRace.md`
- `Docs/DynamicCharacterAvatar.md`
- `Docs/WardrobeRecipeEditor.md`
- `Docs/SlotDataAsset.md`
- `Docs/OverlayDataAsset.md`
- `Docs/RaceData.md`
- `Docs/UMAMaterial.md`
- `Docs/DNACreationGuide.md`
- `Docs/NewDNASystem.md`
- `Docs/MeshCombiners.md`
- `Docs/MeshHideAssets.md`
- `Docs/MeshModifiers.md`
- `Docs/MeshModifierSculpting.md`
- `Docs/UMASimpleLOD.md`
- `Docs/RandomAvatar.md`
- `Docs/RendererAssetsAndCloth.md`
- `Docs/BoneAnimators.md`
- `Docs/ClothingConformer.md`
- `Docs/Decals.md`
- `Docs/Textures-UDIM-Arrays.md`
- `Docs/Addressables.md`
- `Docs/UMAAssetIndexer.md`
- `Docs/DynamicCharacterBuildOptimizationPlan.md`

## Migration Notes From UMA 2

UMA 3 is contains significant asset, API, and workflow changes. When upgrading a project, treat the upgrade as a migration, not a small patch.

Recommended migration checklist:

1. Back up your project before importing UMA 3.
2. Import or switch to UMA 3.
3. Rebuild the UMA Library.
4. Open the Welcome window and run its checks.
5. Test the UMA 3 sample scenes before migrating your own content.
6. Review custom races for new DNA settings, cross-compatible race settings, and renderer bounds.
7. Review custom wardrobe recipes for placeholder slots, matching criteria, shared colors, mesh hides, and overlay positioning.
8. Review custom code that referenced old library/context APIs.
9. Review custom DNA converters and decide whether to keep legacy DNA or migrate to the new DNA collection/effect system.
10. Recheck Addressables labels and groups if your project streams UMA content.
11. Reimport or update custom shaders and materials if you are moving to the UMA 3 ShaderGraph or SRP material workflows.

Compatibility notes:
- `UMAContext` is removed in UMA 3. The asset indexer contains emulation-style helper functions for older lookup patterns, but new code should use the current asset indexer and settings paths.
- `RaceData.backwardsCompatibleWith` is deprecated. Use Cross Compatible Races.
- Legacy DNA can still exist, but new UMA 3 races can opt into the new DNA system with `useNewDNA` and a `DNACollection`.
- UMA 2 and UMA 3 content are split more clearly. Check paths before assuming old sample locations still apply.
- Some branch changes are cleanup from beta process: removed temp/test content, moved examples, updated packages, and refreshed generated assets.

## What To Try First By Role

For character artists:
- Open `U3-Character Creator.unity`.
- Inspect shared color tables in `Assets/UMA/UMA3/Colors`.
- Open wardrobe recipes under `Assets/UMA/UMA3/Wearables`.
- Try overlay positioning in the Wardrobe Recipe Editor.
- Review placeholder slots for overlay-only items.

For technical artists:
- Review `Assets/UMA/UMA3/DNA`, `Docs/DNACreationGuide.md`, and `Docs/NewDNASystem.md`.
- Try the DNA slider sample scene.
- Review ShaderGraphs in `Assets/UMA/Core/ShaderGraphs`.
- Review mesh modifiers and mesh hide workflows.
- Try the decal scene and compare slot decals with RenderTexture decals.

For runtime developers:
- Read `Docs/DynamicCharacterAvatar.md`.
- Try the DCA-from-scratch and prefab construction scenes.
- Try the save/load scene.
- Use the wearable item API instead of manually editing slot dictionaries.
- Review Addressables docs if your game streams characters or cosmetics.

For teams upgrading from UMA 2:
- Keep UMA 2 content backed up.
- Migrate one race and one wardrobe set at a time.
- Rebuild the library after each major content move.
- Test race changes, wardrobe changes, shared colors, DNA, mesh hides, and save/load before migrating the next content group.

## Bottom Line

UMA 3 is not just a content refresh. It updates how UMA characters are authored, customized, rendered, equipped, indexed, and demonstrated. The branch is especially important if you need better character creator workflows, more flexible DNA, modern render-pipeline materials, advanced decals, placeholder/wildcard wardrobe recipes, or a cleaner runtime API for wearable items.
