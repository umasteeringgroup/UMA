# Using Overlays: An Artist's Guide

An overlay is a layer. If you have worked with layers in an image editor, you already know most of what this guide covers.

In UMA, a **slot** is a piece of mesh (a head, a torso, a shirt) and its **overlays** are the layers painted on that mesh's texture. A slot can have one overlay or many. When a character is built, UMA flattens each slot's layers into the character's final textures, so the game draws one finished set of textures however many layers went in.

![A base skin overlay, a decal overlay, and the texture UMA builds from them](Images/UsingOverlays/overlay-layers.png)

This guide shows you:

- when a detail should be its own layer, and when it should be painted into the base
- how to add, order and position layers in the recipe editor
- how to put a layer on a mesh that belongs to another recipe, using a placeholder slot
- the features each layer has: blend modes, colors, masks, tags and more

For the reference pages on the same subjects, see [OverlayDataAsset](OverlayDataAsset.md), [Wardrobe Recipe Editor](WardrobeRecipeEditor.md) and [Placeholder Slots](PlaceholderSlots.md).

## The idea in one minute

- **Every slot has its own list of overlays.** A layer on the head slot never reaches the torso slot.
- **The first overlay in the list is the base.** It covers the whole texture and supplies every texture the material needs (color, normal map, mask and so on).
- **Every overlay after it is drawn on top, in list order.** The last one in the list ends up on top.
- **A layer shows where it is opaque.** The transparency of its first texture (or of its **Alpha Mask**, if you set one) decides where the layer shows, and that same shape is used for all of its textures.
- **A layer only has to fill the textures it changes.** A freckle layer can carry a color texture and nothing else. The normal map and mask under it are left alone.
- **The overlay asset is the artwork. The recipe decides how it is used.** Each recipe keeps its own position, rotation, color, blend modes and tags for every overlay it uses, so one overlay asset can sit in different places and colors in different recipes.

> Note: there is one exception to the last point. Dropping a different texture on a layer's thumbnail in the recipe editor changes the overlay asset itself, and every recipe that uses it. Duplicate the overlay asset first if you want a variation.

## When to use a layer

### Make it a layer when...

| You want | Why a layer is the right tool |
| --- | --- |
| A detail that only some characters have: a tattoo, a scar, makeup, dirt, a logo | It can be switched on and off per character, and reused on any skin. The face choices in `UMA3/Textures/AlternateFaces` are each a layer over the base head. |
| A part that needs its own color | Each layer can follow a different color, so the player can change one without the other. The iris `UMA30_Eyes_Iris` follows the **Eyes** color, and the eyeball under it follows **Sclera**. |
| Lots of variety from few textures | 5 skins and 6 tattoos are 11 textures as layers, and 30 textures if each combination is painted. |
| A detail that fades in and out | DNA can fade a layer, or slide and scale it. Muscle definition works this way: `UMA30_FemaleMuscle_UDIM1002` sits over the torso skin and is faded by the **Fitness** DNA. |
| A small mark on a large surface | A small texture can be placed on part of the surface (see [Position a layer](#position-a-layer)). That uses less memory than a full-size texture that is mostly empty. |
| The same garment with different prints, trims or wear | One base fabric, plus a layer per variation. |

### Paint it into the base when...

- every character that uses the slot has the detail, and it never changes
- nothing needs to be recolored or switched off separately

Fewer layers mean fewer textures to load and less work each time a character is built.

### Use something else when...

| You want | Use |
| --- | --- |
| A change of shape or silhouette | A slot (a mesh). An overlay only changes the surface. |
| Skin hidden under clothing | A [Mesh Hide Asset](MeshHideAssets.md). |
| Marks placed while the game runs, such as wounds or bullet holes | [Decals](Decals.md). |
| The same art on a mesh with a different UV layout | A second overlay, painted for that layout. UMA does not move artwork to fit another layout. |

### What a layer costs

Layers cost time when the character is **built**, not while it is on screen. Each layer is drawn once per texture into the character's final textures, and the layer's own textures must be loaded for the build. After that the character is drawn from the finished textures.

So a few layers per slot is normal. The things worth watching are full-size layers that are mostly empty (crop them and place them instead) and long stacks on characters that are rebuilt often.

## Prepare the artwork

1. **Paint on the slot's UV layout.** Use the slot's own texture as the template so the artwork lines up with the mesh.
2. **Leave the background transparent.** The layer shows where the first texture is opaque. Soft edges blend better than hard ones.
3. **Keep some empty space around the artwork.** Paint that runs to the very edge of the texture can leave a visible line when the texture is scaled down.
4. **Paint in white or grey if the layer will be tinted.** The layer's color multiplies the artwork, so white artwork takes the color exactly and colored artwork is shifted by it.
5. **Make only the textures the layer needs.** A flat tattoo needs a color texture. A scar usually wants a color texture and a normal map.
6. **Create the overlay.** Choose **Assets > Create > UMA > Core > Overlay Asset**, give it the same **UMA Material** as the slot it will go on, and assign the textures in that material's order. See [OverlayDataAsset](OverlayDataAsset.md) for every field.

New overlays are added to the Global Library by themselves. If the recipe editor says an overlay is not indexed, click **Add to Global Index**.

> Tip: [Texture Tools](TextureTools.md) finds textures whose import settings do not suit how UMA uses them, such as a normal map that is not imported as one.

## Stack layers in the recipe editor

Layers are stacked in a recipe. Use the race's **base recipe** for layers every character of that race has, and a **wardrobe recipe** for layers that are put on and taken off.

1. Select the recipe in the Project window. In the Inspector, stay on the **Slots** tab.
2. Click the bar of the slot you want to paint on. It opens to show the slot's settings, then its overlays.
3. Find **Add Overlay**. Click **Select indexed asset...** and pick the overlay by name, or drag the overlay asset from the Project window onto **drop here**.
4. The new overlay is added at the end of the list, which puts it on top of the stack.
5. Use the **up** and **down** arrow buttons on an overlay's bar to change the order. Keep the base overlay first.
6. If **Automatic Updates** is off, click **Save Recipe**.

![A slot opened in the recipe editor, showing two stacked overlays](Images/UsingOverlays/recipe-overlay-stack.png)

The picture shows the head slot of the Human Male 3.0 base recipe. `UMA30_Body_UDIM1001` is the base, and `UMA30_MaleBody_UDIM1001` is stacked on it. Both follow the **Skin** color.

> Tip: **Last Overlay** and **Previous Overlay**, under **Add Overlay**, remember the two overlays you added most recently. Click **Add** beside one to put the same overlay on another slot.

### What is on each overlay

| Control | What it does |
| --- | --- |
| The bar | Shows the overlay's name and its UMA Material. Click it to fold the overlay away. |
| **Inspect**, **Mat**, **UMat** | Open the overlay asset, its Unity material, or its UMA Material. |
| Up and down arrows | Move the layer earlier or later in the stack. |
| **x** | Removes the layer from this slot. The overlay asset is not deleted. |
| **Position Overlay...** | Opens the Overlay Positioner. See [Position a layer](#position-a-layer). |
| **Transparent Multiplier** | Fills the layer's transparent pixels with a color to stop dark edges. See [Other features](#other-features). |
| **Use Shared Color** | Ticked: the layer follows one of the recipe's named colors. Unticked: the layer has its own colors. See [Color](#color). |
| **Add Tag**, **Tags** | Labels that let another recipe remove this layer. See [Other features](#other-features). |
| **Textures** | One thumbnail per texture in the material. Click **Select** or drop a texture on a thumbnail to change it (this changes the overlay asset). |
| The menu under each thumbnail | The blend mode for that texture. See [Blend modes](#blend-modes). |

### A good order

Think of the stack from the inside out:

1. The base (skin, or the fabric of a garment).
2. Things that are part of the surface: complexion, freckles, scars, muscle definition.
3. Things applied to the surface: tattoos, makeup, prints, trims.
4. Things that land on top of everything: dirt, blood, sweat, wear.

Check the order on a built character. Select a Dynamic Character Avatar in the scene that uses the recipe and click **Regenerate Avatar** if it does not update by itself.

## Position a layer

A layer does not have to cover the whole texture. Each layer after the base has a **rect**, the rectangle of the slot's texture it is drawn into, so a small tattoo texture can be placed on one shoulder. A layer can also be turned, scaled and nudged.

The base overlay always fills the whole texture. Positioning applies to the layers above it.

1. In the recipe editor, open the overlay and click **Position Overlay...**. The **Overlay Positioner** opens.
2. Check what is shown under your layer. **Base Overlay Source** chooses the picture you position against. **Slot Overlay** uses another overlay from the same slot, normally the base.
3. **Drag inside the rectangle** to move the layer. **Drag a corner** to resize it.
4. To turn the layer, drag the round **Rotate** handle above the rectangle. To scale the artwork inside its rectangle, drag the square **Scale** handle beside it. Either one switches **Transform** on.
5. Click **Update Recipe** to keep the position for this recipe.

![The Overlay Positioner with a decal placed on the forehead](Images/UsingOverlays/overlay-positioner.png)

| Control | What it does |
| --- | --- |
| **Rect X**, **Rect Y** | Where the rectangle starts, from 0 to 1 across the texture. X is measured from the left and Y from the bottom. |
| **Rect W**, **Rect H** | The rectangle's size, from 0 to 1. With all four at 0 the layer fills the whole texture. |
| **Transform** | Switches rotation, scale and translation on for this layer. |
| **Rotation** | Turns the layer around its center, in degrees. |
| **Scale X**, **Scale Y** | Scales the layer around its center. 1 is its own size. |
| **Translation** | Slides the layer, as a percentage of the base texture's size. |
| **Update Recipe** | Saves the position into this recipe only. |
| **Update Overlay** | Saves the rectangle into the overlay asset as well, so it becomes the starting position wherever the overlay is added next. |
| **Close** | Keeps what you changed and closes the window. |
| **Cancel** | Puts back the position the window opened with. |

> Note: an older overlay may store its rectangle in pixels of the base texture. When the positioner has a base
> overlay to measure against, it converts such a rectangle to the 0 to 1 form straight away and says so in a
> note. The layer stays where it was, and **Cancel** puts the pixel values back. A rectangle that does not lie
> inside the base is left in pixels.

> Note: a turned, scaled or moved layer can be drawn past the edge of the slot's texture. On a character whose slots share one large texture, that paints onto a neighboring slot. Keep transformed layers well inside the texture.

> Tip: DNA can drive the same transform, to slide or scale a tattoo or makeup layer with a slider. See `DNAEffect_OverlayUVTransform` in [New DNA System](NewDNASystem.md).

## Put a layer on a mesh from another recipe: placeholder slots

A tattoo, a scar or a makeup style is a wardrobe item with no mesh of its own. It has to land on the body mesh, which belongs to the race's base recipe. A **placeholder slot** does this. It is a slot with no mesh that carries overlays and, when the character is built, adds them to every slot that has a matching **tag**.

![A wardrobe recipe with a placeholder slot that carries one overlay](Images/UsingOverlays/recipe-placeholder-slot.png)

The picture shows `Freckled_Light_U_Wardrobe` from UMA's content. Its placeholder has the match tag `Face`. The head slot of the UMA 3 human races is tagged `Head` and `Face`, so the freckled face is added to that slot's stack when the item is worn.

The UMA 3 base recipes (human, half-orc, anime elf and sprite) tag every body slot, so a wearable layer can reach any of them:

| Slot | Tags |
| --- | --- |
| `UMA30_Body_UDIM1001` (face) | `Head`, `Face` |
| `UMA30_Body_UDIM1003` (rest of the head) | `Head` |
| `UMA30_Body_UDIM1002` | `Torso` |
| `UMA30_Body_UDIM1004` | `Legs` |
| `UMA30_Body_UDIM1005` | `Hands` |

A placeholder's layers are added to **every** slot that has one of its tags. Match a face layer by `Face`, not `Head`, or it is also drawn on the rest of the head. A race of your own may tag only some slots: check its base recipe.

To make one:

1. Choose **Assets > Create > UMA > Wardrobe > Recipe** and select the new recipe.
2. Under **Race Settings**, add the races that can wear it. Under **Wardrobe Settings**, choose a **Wardrobe Slot** such as `Tattoo`, `Scar`, `Complexion` or `Face`.
3. On the **Slots** tab, click **Add Placeholder Slot** and open the new **(Placeholder Wildcard)** row.
4. Give it a **Placeholder Name** of its own.
5. Open **Matching Criteria**. Under **Match Tags**, choose a tag and click **Add**, or click **+** and type one. The tag must be on the slot you want to paint.
6. Use the row's **Add Overlay** to add your layers, in the order you want them drawn.

The layers a placeholder brings are added **after** the slot's own layers, so they land on top of the skin. If two wardrobe items paint the same area, do not rely on which one ends up on top. Put layers that overlap into one recipe, where you set the order.

> Note: a recipe keeps its own copy of each slot's tags. If a layer does not appear, open the recipe that supplies the mesh (usually the race's base recipe), open that slot's **Matching Criteria** and check the tag is there, spelled the same way. A slot with no tags cannot be matched.

### Position a layer that is on a placeholder

A placeholder has no base overlay of its own, so the Overlay Positioner needs to be told what to show underneath. Set **Base Overlay Source** to one of these:

| Choice | Shows |
| --- | --- |
| **Race Recipe Overlay** | An overlay from the base recipe of one of the wardrobe recipe's compatible races. Pick the skin of the slot you are painting. |
| **Scene Avatar Race Overlay** | An overlay from the base recipe of the first character in the open scene. |
| **Asset Picker** | Any overlay asset you choose. |

Then position the layer as described in [Position a layer](#position-a-layer).

### Turn an existing recipe into a wearable layer

If a recipe already has the art on a real slot, open that slot and click **Convert slot to placeholder**. The overlays, tags and name are kept and the mesh is dropped. Use **Save As** first if you want to keep the original.

[Placeholder Slots](PlaceholderSlots.md) walks through a complete tattoo recipe, including how tags match and how to test the result.

## Blend modes

A blend mode decides how a layer's pixels are mixed with what is under them. Each texture of a layer has its own mode, in the menu under its thumbnail, so a layer can use **Multiply** for its color and **Normal** for its normal map.

![The same decal over skin in each of the eleven blend modes](Images/UsingOverlays/overlay-blend-modes.png)

The picture shows one test decal (a two-color star and a black-to-white strip) over the same skin in every mode. The modes work like the layer modes of the same names in image editors.

| Mode | What it does | Good for |
| --- | --- | --- |
| **Normal** | Paints the layer over what is under it. | Most layers. |
| **Multiply** | Darkens. White in the layer changes nothing. | Tattoo ink, shadows, stains and grime that should keep the skin's own detail. |
| **Overlay** | Raises contrast: light areas under the layer get lighter, dark areas darker. | Adding texture or color variation. |
| **Screen** | Lightens. Black in the layer changes nothing. | Highlights, powder, pale face paint. |
| **Darken** | Keeps whichever is darker, the layer or what is under it. | Marks that should only ever darken. |
| **Lighten** | Keeps whichever is lighter. | Marks that should only ever lighten. |
| **ColorDodge** | Brightens strongly, toward white. | Glints and hot highlights. Use sparingly. |
| **ColorBurn** | Darkens strongly and saturates. | Deep, burnt-looking marks. Use sparingly. |
| **SoftLight** | A gentle version of Overlay. | Subtle tinting and makeup. |
| **HardLight** | Like Overlay, but decided by the layer's own brightness. | Bold prints that still pick up some of the surface. |
| **Subtract** | Takes the layer's color away from what is under it. | Special effects. |

Things to know:

- Blend modes are available when the UMA Material's type is **Atlas** or **No Atlas**.
- The base overlay has nothing under it, so its blend modes do nothing.
- The layer's transparency still applies. A blend mode only changes the pixels where the layer shows.
- A mode other than **Normal** takes a little more work when the character is built.
- Judge the result on a built character, in your scene's lighting. Skin tone changes what a mode does: **Multiply** ink that reads well on pale skin can almost vanish on dark skin.

## Color

Every layer has a **Color multiplier** that tints it, and a **Color additive** that brightens it. White multiplier and black additive leave the artwork as painted.

You can set the color in two ways:

- **Use Shared Color** ticked. The layer follows one of the recipe's named colors, listed under **Shared Colors & Properties** at the top of the **Slots** tab. Every layer that follows the same name changes together, and the game can change the color by name. Use this for anything a player should be able to recolor: skin, hair, eyes, lipstick, a tattoo's ink, a shirt's dye.
- **Use Shared Color** unticked. The layer has its own colors, saved in this recipe. Use this for fixed details.

Stacking is how one mesh gets more than one player-controlled color. Paint each recolorable part as its own white or grey layer, and give each layer its own shared color. The eyes work this way: one layer for the eyeball, one for the iris.

A layer on skin often follows the **Skin** color so that it shifts with the character's skin tone. A tattoo that should keep its own colors on every skin tone should not.

A shared color can also carry shader parameters, and it always applies both: the multiplier tints your layer and the parameters go to the material. This matters for hair. The hair shader takes its color from a parameter, while brows, stubble and hair painted into the skin can only be tinted by the multiplier. Give all of them the **Hair** color and each is colored the way it can be: you do not choose a mode on the layer. If a layer that follows a color stays untinted, or comes out much too dark, see [A color with both a multiplier and shader parameters](UMAMaterial.md#a-color-with-both-a-multiplier-and-shader-parameters).

See [Shared Colors And Properties](WardrobeRecipeEditor.md#shared-colors-and-properties) for the color fields.

## Other features

| Feature | What it gives you | Where |
| --- | --- | --- |
| **Alpha Mask** | A separate texture that sets where the layer shows, in place of the first texture's own transparency. Use it when the color texture has no transparency, or when several overlays share one shape. | The overlay asset. See [Alpha Mask](OverlayDataAsset.md#alpha-mask). |
| **Transparent Multiplier** | Fills the layer's fully transparent pixels with a color close to the surface, which stops dark or colored fringes around soft edges when the texture is scaled down. | Each overlay in the recipe editor. See [Transparent Multiplier](OverlayDataAsset.md#transparent-multiplier). |
| **Tags** | A wardrobe recipe's **Tags to Hide** removes layers that carry a listed tag while it is worn. Tag makeup `makeup`, and a full-face mask can remove it. | Each overlay in the recipe editor. See [Tags To Hide](WardrobeRecipeEditor.md#tags-to-hide). |
| DNA-driven layers | DNA can fade a layer through its color, or move, scale and turn it. The muscle layers on UMA 3 bodies are faded this way. | [New DNA System](NewDNASystem.md): `DNAEffect_SharedColorChannel` and `DNAEffect_OverlayUVTransform`. |
| **Cutout** overlay type | A layer that cuts a hole in what is under it. | The overlay asset. See [Overlay Type](OverlayDataAsset.md#overlay-type). |
| **Tile** and **UV Set for this overlay** | For materials of the type **Use Existing Textures**, where textures are used as they are and not merged. They replace the blend mode menus on those materials. | Each overlay in the recipe editor. |
| Decals | Marks placed on a built character while the game runs. | [Decals](Decals.md). |
| Painting on the model | The optional Overlay Painter plugin paints overlay textures directly on the character. | **Welcome to UMA > Plugins**. |

## Check your work

1. Build a character that uses the recipe and look at it in the scene, not only in the texture thumbnails.
2. Look from the distance the game will use. Fine detail that reads well up close can disappear or shimmer at a distance.
3. Try the lightest and darkest skin tones your game allows, and any other shared color the layer follows.
4. Put clothing over it. Check that layers on covered skin do not show through gaps, and that anything meant to remove the layer does.
5. For a wearable layer, test every race the recipe lists.

## If something looks wrong

| What you see | What to check |
| --- | --- |
| The layer does not show at all | Is it in the right slot's list? Is it below a layer that covers it? Does its first texture have transparency where it should be opaque? Is its color multiplier black or its alpha 0? |
| The layer covers everything under it | Its first texture has no transparency. Paint on a transparent background, or give the overlay an **Alpha Mask**. |
| A red message says the material does not match the slot | The overlay's UMA Material differs from the slot's. If the button is offered, click **Copy Slot Material to Overlay**. If the two materials have a different number of textures, give the overlay the slot's material in the overlay asset and assign its textures again. |
| The layer is in the wrong place | Open **Position Overlay...** and check the rect. Check the artwork was painted on this slot's UV layout. |
| The layer appears on another part of the body | A transformed layer has been drawn past the edge of the slot's texture. Move it back inside, or switch **Transform** off. |
| Dark or colored fringe around the layer | Set **Transparent Multiplier** to a color close to the surface, and leave more empty space around the artwork. |
| The layer is the wrong color | Check **Use Shared Color** and which color it follows. A layer that follows **Skin** is tinted by the skin tone. |
| A blend mode has no effect | The layer is the base, or the UMA Material's type is not **Atlas** or **No Atlas**. |
| A wearable layer does nothing when worn | Check the placeholder's **Match Tags** against the tags of the slot in the recipe that supplies the mesh, and the wardrobe recipe's races. See [Placeholder Slots](PlaceholderSlots.md). |
| A change to one recipe changed another | You changed a texture on a thumbnail, which changes the overlay asset. Duplicate the overlay asset for a variation. |

## Examples to open in UMA's content

| Open | To see |
| --- | --- |
| `UMA3/Races/BaseRecipes/BaseRaceRecipe_HumanMale30 SSS`, slot `UMA30_Body_UDIM1001` | Two skin layers stacked on the head, both following **Skin**. |
| `UMA3/Races/BaseRecipes/BaseRaceRecipe_HumanFemale30 SSS`, slot `UMA30_Eyes` | An iris layer placed with a rect over the eyeball, each with its own shared color. |
| `UMA3/Races/BaseRecipes/BaseRaceRecipe_HumanFemale30 SSS`, slot `UMA30_Body_UDIM1002` | A muscle layer over the torso skin, faded by the **Fitness** DNA. |
| `UMA3/Textures/AlternateFaces/Freckled_Light_U_Wardrobe` | A wearable layer on a placeholder slot, matched by the tag `Face`. Its overlay fills only the color texture. |

## Related guides

- [OverlayDataAsset](OverlayDataAsset.md) - every field of the overlay asset.
- [Wardrobe Recipe Editor](WardrobeRecipeEditor.md) - every control of the recipe editor.
- [Placeholder Slots](PlaceholderSlots.md) - a full walkthrough of a wearable tattoo.
- [UMA Materials](UMAMaterial.md) - how a material's texture list and type are set up.
- [Decals](Decals.md) - marks placed while the game runs.
- [Content Creation](ContentCreation.md) - making slots, UV layouts and textures.

This guide was checked against UMA 3.1.6 with Unity 6000.3.26f1. The layer and blend mode pictures were made with UMA's own texture merging on the Human Female 3.0 head skin. The star is a test decal drawn for this guide and is not part of UMA's content.
