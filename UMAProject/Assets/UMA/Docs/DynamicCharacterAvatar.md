# DynamicCharacterAvatar

`DynamicCharacterAvatar` (DCA) is the main artist-facing component for building and changing an UMA character at runtime. It selects a race, equips wardrobe recipes, applies DNA and colors, and asks the active UMA Generator to produce the final skinned character.

Use a DCA when a character needs to be customized, saved, loaded, or rebuilt while the game is running. For a fixed background character that never changes, a prebuilt or baked character may be more appropriate.

For converting a generated avatar into a non-UMA prefab or creating slots from scene meshes, see [Prefab and Scene-Building Tools](PrefabAndSceneBuildingTools.md).

## Before You Start

Make sure the project has:

- A generator prefab assigned in **Edit > Project Settings > UMA > Generator**.
- The race, wardrobe recipes, slots, overlays, and animator resources available in the **Global Library**.
- A valid `RaceData` with a base race recipe.

Create an avatar from **GameObject > UMA > Create New Dynamic Character Avatar**, or add `DynamicCharacterAvatar` to an empty GameObject.

## Inspector Layout

The Inspector has two views, chosen at its top. **Standard View** shows the everyday settings. **Advanced View** shows every setting, in foldable panels grouped by job:

| Panel | Contents |
| --- | --- |
| **Character & race** | Active race, User Information, and what happens when the race changes. |
| **Editing tools** | Vertex Editor, Face Editor, Touchup Weights, Create Slot From Scene Mesh, and a drop area for editing existing Mesh Modifiers and Mesh Hide Assets. Also in Standard View. |
| **Wardrobe** | Default wardrobe recipes, Additional Utility Recipes, and what the built character is wearing now. |
| **Colors** | The avatar's shared colors. |
| **Body shape & DNA** | Live or predefined DNA, and how blendshapes are loaded. |
| **Animation** | Race animation controllers and animator options. |
| **Generation** | Editor Time Generation, rebuild buttons, presets, and avatar definition files. |
| **Build behaviour** | Build Character Enabled, Always Rebuild Skeleton. |
| **Performance & sharing** | Generator inheritance, mesh and atlas sharing, NPC builds, atlas resolution. |
| **Rendering** | Renderer asset, slot materials, hiding, mesh readability and Mark Dynamic. |
| **Bounds** | Bounds offset and adjustment, and the current renderer bounds. |
| **Addressables** | Delay Unload and Bundle Check, when Addressables are installed. |
| **Events** | The character's events. |
| **Diagnostics** | Loop Build, cache diagnostics, manual Mesh Modifiers, the generated UMA Data, and the placeholder model. |
| **Legacy Load/Save** | Loading and saving recipes the UMA 2 way. |

The first five panels start open and the rest folded. Each panel remembers whether it is open, and its **Help** toggle describes all its settings. These are editor preferences; they are not saved with the avatar.

## First Character Workflow

1. Select the DCA GameObject.
2. Choose a **Race**.
3. Assign an animator controller or animator profile if the character should animate.
4. Add wardrobe recipes to the appropriate wardrobe slots.
5. Adjust DNA and shared colors as needed.
6. Leave **Build Character Enabled** on for normal use.
7. Enter Play mode and wait for the character update event before accessing generated renderers or materials.

The DCA resolves the selected content through the Global Library, assembles an `UMARecipe`, and queues it with the generator. Generation may complete over multiple frames, especially when using an incremental mesh combiner.

## Race

The race determines the base recipe, skeleton, available DNA, wardrobe regions, compatible wardrobe, and default character setup.

Changing race is more than changing a body mesh. The DCA may need to:

- Replace the base slots and overlays.
- Re-evaluate wardrobe compatibility.
- Reapply compatible DNA and colors.
- Select race-specific animation or expression data.
- Rebuild the complete character.

Test race changes with all important wardrobe combinations. Cross-compatible recipes still depend on well-matched meshes, overlays, and wardrobe region mappings.

See [RaceData](RaceData.md) for race authoring and compatibility setup.

## Wardrobe and Wearables

Wardrobe recipes are the normal way to dress a DCA. Each recipe targets a wardrobe slot such as `Chest`, `Legs`, or `Hair`, as defined by the race.

Artist workflow:

1. Confirm the wardrobe recipe supports the selected race or a compatible race.
2. Assign it to its intended wardrobe slot.
3. Check whether it suppresses or replaces another wardrobe region.
4. Build the avatar and inspect seams, clipping, overlay alignment, and animation.
5. Test important DNA extremes, not only the default body.

At runtime, use the wearable APIs rather than editing the generated recipe by hand:

- `SetWearableItem(...)` replaces the wearable in a wardrobe slot.
- `AppendWearableItem(...)` adds a wearable without replacing an existing entry when the recipe supports that workflow.
- `SetSlot(...)` can set recipe content by name.
- Clear or remove wardrobe through the DCA wardrobe APIs, then rebuild.

Wardrobe collections can apply coordinated groups of recipes. They are useful for complete outfits, but individual recipes still need correct race compatibility and wardrobe-region behavior.

In Standard View, the **Default wardrobe** section lists one card per wardrobe region. **Show regions** chooses **All** regions or **Assigned only** (remembered per project). Click a card to choose a recipe for that region; its **Inspect** button opens the equipped recipe without opening the picker.

## DNA

DNA controls proportions, facial features, poses, and other race-defined effects. The visible controls come from the active race and its DNA configuration.

For art review:

- Test the minimum, default, and maximum useful range of important DNA values.
- Watch joints, shoulders, hips, hands, face deformation, and clothing intersections.
- Verify custom wardrobe follows the same skeleton and deformation expectations as the race.
- Check blendshapes and mesh modifiers if the race uses them.

When changing several DNA values from code, defer the build until all values are set. This avoids generating the same character repeatedly.

Each DNA slider row in the Inspector has two small buttons: the magnifier (**Inspect DNA**) opens the DNA asset behind the slider, and the history icon resets that value to its default. DNA labels use the DNA's display name, falling back to its name.

See [New DNA System](NewDNASystem.md) and [DNA Creation Guide](DNACreationGuide.md).

## Shared Colors

Shared colors let multiple overlays use the same color value. They are commonly used for skin, hair, eyes, and coordinated clothing tints.

Prefer shared colors when several overlays should change together. This keeps recipes smaller, makes customization more predictable, and avoids authoring duplicate color controls.

The shared color name must match what the content expects. If a color control appears to do nothing, verify:

- The overlay and material support tinting.
- The shared color name is correct.
- The target color or channel is enabled in the material.
- The avatar was rebuilt after the change.

### Live color updates

The **Table** button on a color row opens the Shared Color Table that row takes its palette from, in its own Inspector. Tick **Live color updates** in the avatar's **Colors** section to see a table color on the character while you edit it: the color you change in the table is put on that row's color, and the character is rebuilt.

- The table is connected to the row whose **Table** button opened it, on that avatar. Other rows and other avatars are not changed. Pressing **Table** on another row that uses the same table moves the connection to that row.
- The avatar's color is replaced by the table color, as when you pick it from the row's dropdown, and the avatar keeps it. The change is recorded for Undo together with the table edit.
- Editing another color in the table shows that color instead. Renaming a color, ticking it, or adding, removing and reordering colors changes nothing on the avatar.
- While a table is connected, its Inspector shows the same check box with the color and avatar it updates, for example **Live color updates: Hair on MyAvatar**.
- The option is off by default and is remembered in the Editor's preferences. In Edit mode the avatar needs **Editor Time Generation** on to show the change; in Play mode its colors are updated with `UpdateColors`.

### Copying colors to a Shared Color Table

In the avatar Inspector's **Edit Shared Color** dialog, **Copy** stores all channel multipliers and additive colors, material-parameter names and values, and property-block settings. It does not copy the color's name.

Select a Shared Color Table asset and use:

- **Paste Values...** to choose an existing color and replace its settings while keeping its name.
- **Paste as New** to append a color with the copied settings. Give the new entry the name your content expects.

For named sets, switch the Shared Color Table Inspector to **Advanced View**. Check the desired colors and choose **Copy All Checked**, then open the destination table and choose **Paste/Update**. This bulk operation includes names: exact, case-sensitive matches receive the copied settings, and missing names create new entries. It is separate from the avatar dialog's name-free single-color clipboard. Paste operations support Undo, and color checkboxes can be selected or cleared in either table view.

## Animator and Expressions

The generated character can use an animator controller and the race's expression setup.

Confirm that:

- The race target matches the animation setup: Humanoid or Generic.
- The race T-pose is valid.
- The animator controller is appropriate for the race.
- The expression set is assigned when facial expression animation is required.
- Any dynamically animated bones are declared by the slot or animation system that needs them.

Changing an animator does not normally require texture regeneration. Race, skeleton, or mesh changes may require a complete rebuild.

## Build Character Enabled

**Build Character Enabled** controls whether the DCA is allowed to initiate character generation.

Leave it enabled for normal scene use. Turn it off temporarily when a setup script needs to make several changes before the first build:

1. Disable character building.
2. Set race, wardrobe, DNA, and colors.
3. Re-enable character building.
4. Request one build.

This prevents redundant work and reduces frame spikes when spawning or configuring many avatars.

## Editor Time Generation and Prefabs

With **Editor Time Generation** on, the avatar is built in the Editor, so the scene shows the finished character without entering Play mode. The build adds a `Root` object (the skeleton) and one or more `UMARenderer` objects under the avatar.

By default those objects are saved like any others. A prefab made from a built avatar then contains the whole skeleton and renderer, and because Unity does not allow objects that belong to a prefab to be destroyed on an instance, UMA unpacks such an instance the first time it rebuilds (**Unpack Prefab On Build**).

**Don't Save Generated Objects** (Generation panel, under Editor Time Generation) changes that. It only affects the Editor; a build of the game is the same either way.

- The `Root`, the generated renderers and the generated Animator avatar are marked so that Unity does not write them. They stay in the scene and work as before.
- A prefab saved from the avatar holds the avatar and its settings only. In a test with Human Female 3.0 the prefab was 34 KB instead of 275 KB (2 transforms instead of 160).
- An instance of that prefab builds and rebuilds without being unpacked. The generated objects are not listed as overrides, and **Apply Overrides** does not add them to the prefab.
- A scene save writes none of the generated objects, and the character stays visible while it saves. **Clean and regenerate on save** (UMA Settings) leaves these avatars alone, because there is nothing to clean.
- The generated objects are discarded when the scene closes and built again when it is opened.

The option is off by default and can be changed at any time; the objects that exist are re-marked at once.

A prefab instance is unpacked only when the prefab asset itself contains a `Root` or a renderer, with the option on or off. A prefab saved while the avatar was not built, or with this option on, is never unpacked.

A prefab that already holds a skeleton keeps it: objects owned by the prefab asset are not marked, and its instances still unpack. To clean such a prefab, turn the option on for an unpacked instance in a scene and save it as the prefab again.

Objects that you add under `Root` yourself, such as a weapon parented to a hand bone, are inside the unsaved skeleton and are not saved either. Keep those outside `Root` and attach them by script, or leave the option off for that avatar.

## Build and Update Lifecycle

A DCA build is queued work, not an immediate mesh assignment. The broad flow is:

1. The DCA resolves race and recipe content.
2. Slots, overlays, DNA, and modifiers are assembled.
3. Textures are generated or reused.
4. Mesh data is combined.
5. The completed renderers, materials, skeleton, and animator state replace the previous generated result.

With the incremental combiner, the current mesh remains visible and animated while a replacement mesh is being prepared. Code should not assume a rebuild is complete in the same frame that requested it.

Use the avatar completion/update events for operations that need the finished renderers, materials, or bones.

## Events

The DCA and its `UMAData` expose events for key stages of character generation. Exact event choices depend on whether a system needs recipe data, texture completion, or the final renderer.

Practical rule:

- Use the character-created event for first-time initialization that only needs a generated character.
- Use the character-updated/completed event when accessing final renderers, meshes, materials, or bones after any rebuild.
- Expect update events to run more than once during the life of a customizable character.

Unsubscribe external listeners when their owning object is disabled or destroyed.

## Save and Load

For current DCA save data, use `AvatarDefinition`.

Useful APIs include:

```csharp
AvatarDefinition definition = avatar.GetAvatarDefinition(false);
string json = avatar.GetAvatarDefinitionString(false);

avatar.LoadAvatarDefinition(definition);
avatar.LoadAvatarDefinition(json);
```

The definition can contain the race, wardrobe, DNA, colors, and other avatar state. Decide which sections your game needs before saving.

After loading:

- Required content must be present in the Global Library or available through Addressables.
- Recipe and asset names must remain stable.
- Wait for the finished update event before using generated renderers.

`GetCurrentRecipe()` and the old recipe-string loading workflow are legacy APIs. Do not use them for new save systems.

## Runtime Changes

Group related changes before rebuilding:

1. Disable automatic building or suppress intermediate updates.
2. Change race, wardrobe, DNA, and colors.
3. Mark only the necessary parts dirty.
4. Request one final update.

Use `ForceUpdate(...)` or the appropriate update API when you know whether the change affects textures, mesh, skeleton, or shape. Requesting a full rebuild for a color-only change wastes work; requesting too little can leave stale output.

## Addressables

A DCA can request content through UMA's Addressables workflow when the project is configured for it.

For reliable builds:

- Give assets stable UMA names.
- Keep race and recipe labels consistent.
- Confirm the required assets are addressable or otherwise included in the player.
- Test from a player build, not only the editor.
- Handle the time between requesting content and receiving a completed character.

See [UMA Asset Indexer and Global Library](UMAAssetIndexer.md).

## Performance Guidance

For matching NPC appearances, enable sharing in the **Performance & sharing** panel of **Advanced View**. Meshes and atlas channels are matched independently; different material parameters can keep separate material instances while still sharing textures. Options default to off. See [Generated Resource Reuse](GeneratedResourceReuse.md) for setup, lifetime rules, safe per-character edits and diagnostics.

- Stagger large crowds instead of asking every avatar to build in one frame.
- Configure the generator and mesh combiner for the target platform.
- Avoid oversized atlases and unnecessary overlay channels.
- Reuse wardrobe recipes, overlays, materials, and cached data where appropriate.
- Batch customization changes into one build.
- Use incremental generation when consistent frame time matters.
- Profile in a player build; editor timings for jobs and native data can be misleading.

See [UMA Generator Setup](UMAGeneratorSetup.md) for generator configuration and platform guidance.

## Destruction and Cleanup

Destroying a DCA during generation must cancel or abandon its pending work and release both pending and current generated resources owned by that avatar. Do not keep references to generated meshes, materials, or temporary textures after the avatar is destroyed.

Systems that spawn and despawn avatars rapidly should:

- Destroy or pool the complete avatar GameObject.
- Remove external event subscriptions.
- Avoid modifying a DCA after destruction has started.
- Let UMA own and clean up generated resources unless your code explicitly created them.

## Troubleshooting

### Frame rate drops while the DCA Inspector is visible

The Inspector caches wardrobe menus and DNA grouping instead of rebuilding them on each GUI event. Color rows commit together, and opening color foldouts or changing the color filter does not regenerate the character. The nested **UMA Data** editor is created only when expanded.

Avatar-definition loads, Undo/Redo, project changes, and marked object edits refresh the Inspector at the next safe Layout event. Unmarked runtime writes to serialized avatar fields are polled at most four times per second while drawing; race/wardrobe discovery has a one-second fallback and DNA asset metadata a half-second fallback. Live DNA slider values are read directly, not throttled. Existing `LoadAvatarDefinition` Layout/Repaint safety checks remain in place.

To investigate remaining overhead, target **Editor** in Unity's CPU Profiler and look for `UMA.DCAInspector.Draw`, `UMA.DCAInspector.RefreshSerializedState`, and `UMA.DCAInspector.RefreshWardrobeMenu`. Compare the same running character with the Inspector visible and hidden, then collapse Character Colors, Live DNA, and Default Wardrobe Recipes individually. Drawing large expanded lists still has a cost; Inspector timing is not player-build rendering performance.

Editor regression tests in `AvatarDefinitionInspectorTests` cover idle refreshes, cache invalidation, missing races, color navigation, and definition loads between Layout/Repaint (including Play mode and independent Inspectors).

### The avatar does not generate in Play mode

- Confirm a generator prefab is assigned in **UMA Settings**.
- Confirm **Build Character Enabled** is checked.
- Verify the selected race and its base recipe are in the Global Library.
- Check the Console for missing slots, overlays, recipes, or animator resources.

### The avatar only works when a generator is manually in the scene

Confirm the generator prefab in UMA Settings is a valid prefab with the required generator and mesh-combiner components. UMA should create a scene generator from this setting when one is needed.

### The avatar disappears during a rebuild

Use a current incremental combiner and generator implementation. The existing generated mesh should remain active until the replacement is ready. Also check custom code that disables renderers at build start.

### Wardrobe does not appear

- Verify the wardrobe recipe supports the active race.
- Check wardrobe slot and wardrobe region names.
- Confirm its slots and overlays are indexed.
- Check whether another recipe suppresses the same region.

### Changes appear in assets but not on the character

The Global Library or an existing overlay instance may still hold cached data. Reimport or refresh the edited asset through the appropriate UMA editor workflow, then rebuild the avatar.

### DNA controls are missing

Check the active race's new or legacy DNA setup, DNA collection, and base recipe. A DCA only exposes DNA supported by the current race.

### Generated materials or renderers are null

The build may still be running. Move that work to the character-updated/completed event.

## Related Guides

- [Getting Started](!GettingStarted.md)
- [RaceData](RaceData.md)
- [SlotDataAsset](SlotDataAsset.md)
- [OverlayDataAsset](OverlayDataAsset.md)
- [UMA Asset Indexer and Global Library](UMAAssetIndexer.md)
- [UMA Generator Setup](UMAGeneratorSetup.md)
- [Content Creation](ContentCreation.md)
