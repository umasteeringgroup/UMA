# Recipe Builder

The Recipe Builder makes wardrobe recipes for a folder of slots and overlays that came without any. Older content packs often ship only the slots and overlays: before an avatar can wear them, every piece needs a wardrobe recipe with its slot, its overlays, a wardrobe slot and its compatible races. The Recipe Builder plans all of them at once, lets you rearrange the result, and writes nothing until you press **Process**.

It also works on a folder that has its wardrobe recipes already: those are shown instead of new ones, so you can change them and save them again. In both cases it can give the slots a new UMA Material, add the UMA 3 race to recipes made for a UMA 2 race, take the retired `...DCS` races off them, and make and add the mesh hides that hide the UMA 3 body under the clothes, which is what bringing UMA 2 content to UMA 3 needs. See [Bringing UMA 2 content to UMA 3](#bringing-uma-2-content-to-uma-3) for the steps.

Open it with **UMA > Content Creation > Wardrobe > Recipe Builder**, or right-click a folder in the Project window and choose **UMA > Build Recipes For Slots In Folder**.

## Quick start

1. Drop the content folder anywhere on the window (or pick it in **Folder**). Subfolders are searched too.
2. Look through the list. Every slot has a recipe; a slot shown in yellow has no overlay yet.
3. Give those slots an overlay from their **Choose overlay...** dropdown, or merge them into the recipe they belong to.
4. To give the slots another UMA Material, drop it on **UMA Material**. See [UMA Material](#uma-material).
5. Add one or more **Test avatars** (pick one, press **Find in scene**, or drop a GameObject that has them as children) and press **Test** on a recipe to see it on every avatar whose race can wear it. Click an overlay's colour square to try an earthy green or brown on it.
6. Press **Process**.

## Bringing UMA 2 content to UMA 3

For a folder of UMA 2 content, with or without wardrobe recipes, the window does the whole move:

1. Drop the folder on the window. If it has no recipes, they are planned; if it has, they are shown.
2. Open **UMA 2 races and the races that replace them** and check that every UMA 2 race of the content has a race that replaces it. Add a pair for a race of your own. See [Race pairs](#race-pairs).
3. If a pair reads **no mesh hides yet**, press **Create mesh hides** on it. See [Making the mesh hides](#making-the-mesh-hides).
4. Leave **Add the UMA 3 race**, **Remove retired races** and **Mesh hides for hidden slots** on.
5. Look at the recipes with a yellow **!**. See [Warnings about the replacing race](#warnings-about-the-replacing-race).
6. Add a UMA 3 test avatar, press **Test** on a few recipes, then press **Process**.

## What the scan does

If the folder (or one of its subfolders) has wardrobe recipes, the scan shows those and plans nothing new. See [A folder that already has recipes](#a-folder-that-already-has-recipes).

Otherwise the scan plans one recipe for each slot in the folder.

| Setting | Where it comes from |
|---|---|
| Name | The slot's name without a trailing `Slot`, plus `_Recipe`. `F_Poor 1 Top_Slot` gives `F_Poor 1 Top_Recipe`. |
| Overlays | The overlays whose names fit the slot's name best. See below. |
| Wardrobe slot | A word in the slot's name: `Top`, `Shirt`, `Dress` give Chest; `Gloves` gives Hands; `Lowerbody`, `Pants`, `Skirt` give Legs; `Shoe`, `Boots` give Feet; `Cap`, `Hat`, `Helmet` give Helmet; `Belt` gives Waist; `Shawl` gives Shoulders; `Cape`, `Cloak` give Cape. The last such word decides (`Armor Boots` is Feet). With no such word it is `None`. |
| Compatible races | A leading `F` or `M`, or a word such as `Female` or `Male`, in the slot's name or in the names of the folders it is in. Content for a female body gets `HumanFemale` and the UMA 3 race that replaces it (`Human Female 3.0`); content for a male body gets `HumanMale` and `Human Male 3.0`. With no hint the list is empty, which means any race. |

### How overlays are matched

Names are compared word by word. Capital letters, underscores, spaces and digits separate words, a plural `s` is ignored, and words that only say what kind of asset it is (`Slot`, `Overlay`, `Texture`, `Diffuse`...) are left out. So `F_Poor 1Glove` fits the slot `F_Poor 1 Gloves`, and `Cape F_Poor 2 Overlay` fits `F_Poor 2 cape`.

A word that every slot shares counts for little, and a word only one slot has counts most. An overlay named for something no slot has, such as `Hair_F_Poor 2 Overlay` in a folder without a hair slot, is therefore not put on a slot just because it shares the pack's prefix. It is listed under **Not used**.

- An overlay goes to the slot it fits best. When two slots fit equally, it goes on both.
- When two or more overlays fit one slot, all of them are added. An overlay with `Color`, `Colour`, `Accent` or `Tint` in its name goes on last, as it is normally the tintable layer drawn over the base.
- A slot that nothing fits gets no overlay. Its row is yellow and its dropdown reads **Choose overlay...**.

The match is a starting point. Check the list before processing.

## A folder that already has recipes

When the folder has wardrobe recipes, they are the list. Each one is shown as it is saved: its name, wardrobe slot, compatible races, slots and overlays. No names are matched and nothing is guessed. The status line says how many recipes were found.

- The slots and overlays of a recipe are looked up in the folder first and then in the Global Library, so a recipe can use a slot or overlay that is kept somewhere else.
- A slot of the folder that is in none of the recipes is listed under **Not used**. **New recipe** on its row makes a recipe for it, with the overlays that fit its name. **Recipes for unused slots** above the list does that for all of them at once.
- A recipe you do not change is not written by **Process**. It is reported as unchanged.
- When you change the name, wardrobe slot or races of a recipe, only that is written. Its slots stay exactly as saved.
- When you change its slots or overlays, the recipe is read, changed and saved again, as the recipe editor does. The slots and overlays that stay keep what the recipe has for them: colours, shared colours, tags and overlay transforms. The recipe's DNA, hides, mesh hide assets and thumbnails are kept too. A slot or overlay you add is written new, untinted.
- A recipe keeps its file. A recipe you rename has its file renamed in place; it is not moved to **Save recipes to**. Only new recipes are written there.
- **Test** shows a copy of the saved recipe with your changes, so the colours it is saved with show on the avatar.
- A recipe marked **wildcard slots only** has no slots of its own: it adds overlays to slots of other recipes (body hair, for example). Wildcard slots have no slot asset, so they are not shown. They are kept as saved, also when you add a slot to that recipe, and their overlays do not get a new UMA Material.
- A recipe that names a slot or overlay that is neither in the folder nor in the Global Library has a yellow **!** that lists what was not found. As long as you do not change its slots here, the saved recipe keeps them.

To start over with one new recipe per slot instead, scan a folder that has the slots and overlays but not the recipes.

## The list

The left side is a tree: recipes, the slots in each recipe, and the overlays on each slot from the bottom of the stack to the top.

| Row | Controls |
|---|---|
| Recipe | Shows the wardrobe slot and the races, with a race **Process** will add after a plus (`HumanFemale, +Human Female 3.0`) and a race it will take off after a minus (`−HumanFemaleDCS`). **Test** puts it on the test avatars; the button then reads **Remove** and takes it off again. The cross removes the recipe from the list. A yellow **!** means something is missing, or that the race that replaces the recipe's UMA 2 race cannot wear or convert it; hover it to read what. |
| Slot | Shows the slot's UMA Material, or `old → new` when **Process** will change it. **+ overlay** adds an overlay from the folder on top. The cross takes the slot out of its recipe. |
| Overlay | **base** marks the bottom overlay. An overlay above it shows how much of the slot it draws on (**covers 68%**, or **covers nothing** in yellow). The colour square picks a test colour for it (see [Test colours](#test-colours)). The cross takes the overlay off the slot. |
| Not used | Slots and overlays from the folder that are in no recipe. **New recipe** on a slot there makes a recipe for it. **Recipes for unused slots** above the list makes one for every slot there. |

Select a recipe (or one of its slots or overlays) to edit it on the right: **Name**, **Wardrobe slot**, **Compatible races**, **UMA Material**, and for each slot its overlays, with a dropdown to exchange an overlay, arrows to change the order and **Split off** to move the slot to a recipe of its own. Select several recipes to set the wardrobe slot, the races or the UMA Material of all of them at once.

Right-click the list for **Merge selected recipes**, **Move slot to a new recipe**, **Test on avatars** and **Remove**. The Delete key removes the selected rows.

### Merging recipes

Some pieces are made of several slots, for example a dress with a separate neck and shin piece. Select their recipes (Ctrl-click or Shift-click) and press **Merge selected**, or drag one recipe onto another.

- The recipe that comes first in the list keeps its name. When you drag, the recipe you drop on keeps its name.
- The slots of the other recipes are added after its own, with their overlays.
- The compatible races are combined.
- A wardrobe slot of `None` is replaced by the wardrobe slot of the other recipe.

### Drag and drop

| Drag | Drop on | Result |
|---|---|---|
| A slot | A recipe, or one of its slots or overlays | The slot moves to that recipe with its overlays. Dropped between two slots, it goes to that position. |
| A slot | The strip under the list, the empty space under the rows, or between two recipes | A new recipe for it. Several slots dragged together share one new recipe. |
| A slot | **Not used** | The slot leaves its recipe. |
| An overlay | A slot | The overlay moves to that slot, on top. Dropped between two overlays, it goes to that position. |
| An overlay | Another overlay | It moves to that overlay's slot, right above it. |
| An overlay | A recipe with one slot | It moves to that slot. |
| An overlay | **Not used** | The overlay comes off its slot. |
| A recipe | Another recipe | The two are merged into the one dropped on. |

Recipes, slots and overlays are dragged one kind at a time. A recipe left without slots disappears from the list. To put the same overlay on a second slot without taking it off the first, use that slot's **+ overlay** dropdown.

## UMA Material

A slot has no UMA Material of its own. It takes the one of its first overlay, and all overlays on a slot must have the same. So to give a slot a new UMA Material, the Recipe Builder sets it on the overlay assets of that slot.

- **UMA Material** at the top of the window is for every recipe in the list. Leave it empty to keep the materials as they are.
- **UMA Material** on the right is for the selected recipe (or recipes) only. It goes before the one at the top, so you can give the hair another material than the clothes.
- Each slot row shows what it has now and, after an arrow, what it gets. Nothing is changed until **Process**.
- **Process** first lists the overlay assets that get another UMA Material and asks you to confirm. It also says how many of them are outside the folder. Each overlay asset is saved on its own.
- An overlay asset has one UMA Material. Every recipe that uses the overlay gets the new one, also recipes that are not in the list.
- Recipes do not store a UMA Material, so setting it does not rewrite a recipe.

A yellow **!** on a recipe tells you when the new material does not fit:

| Message | What to do |
|---|---|
| The overlay has another number of textures than the UMA Material has channels. | A character cannot be built with it until they match. Choose a UMA Material with that many channels, or give the overlay the missing textures (see [Examine Overlays](ExamineOverlays.md)). |
| The overlay is also in another recipe that gets another UMA Material, or keeps its own. | Both get the same, as it is one overlay asset. When both recipes have a UMA Material set, the one that comes first in the list decides; a recipe without one gets the material of the other. Give both recipes the same UMA Material, or give one of them an overlay of its own. |

The UMA Material itself is not added to the Global Library; it does not need to be, as the overlays reference it.

## Mesh hides for hidden slots

A UMA 2 wardrobe recipe hides the body under the clothes by naming UMA 2 body slots in its **Hides** list (`MaleTorso`, `FemaleFeet`...). The UMA 3 body is made of other slots, so those hides do nothing there. Mesh Hide Assets that hide the same part of the UMA 3 body stand in for them: one set per UMA 2 race, named `Legacy<UMA 2 race>_<hidden slot>_<UMA 3 slot>`. The set for HumanMale and HumanFemale is in `Assets/UMA/UMA2/Races/MeshHides`.

With **Mesh hides for hidden slots** on (it is on by default), **Process** adds those Mesh Hide Assets to every recipe that hides such a slot.

- It goes by the recipe's saved **Hides** and by the races the recipe has after Process (see [The UMA 3 race](#the-uma-3-race)). A recipe for HumanFemale that hides `FemaleLegs` gets `LegacyHumanFemale_FemaleLegs_UMA30_Body_UDIM1002` and `..._UDIM1004`.
- The hides are found by name anywhere in the project, so they do not have to be in the content folder.
- The recipe's **Hides** stay as they are, so it still hides the UMA 2 body on the UMA 2 races. A mesh hide only acts on a race whose body has the slot it was made for.
- A recipe row shows **+2 mesh hides** when Process will add them. Select the recipe to see which, and which hidden slots have none (eyebrows and other slots that are not part of the body, or slots of another race).
- A hide the recipe has already is not added again, and no Mesh Hide Asset is ever taken off.
- A recipe that puts a slot on the UMA 2 head (`F_High poly head`, `M_High poly Head`) and does not list the UMA 3 race gets none, as it is not worn on a UMA 3 body.
- **Test** shows the recipe with the mesh hides, so on a UMA 3 test avatar the body under the piece is hidden as it will be after Process.
- These are the same hides a UMA 2 recipe gets when it is added to the Global Library. The Recipe Builder also gives them to recipes that were in the library before.

New recipes hide nothing, because the scan cannot know what a piece covers. Set the hides in the [Wardrobe Recipe Editor](WardrobeRecipeEditor.md) and press **Process** again.

### Making the mesh hides

A UMA 2 race that did not come with UMA has no Mesh Hide Assets until they are made. Open **UMA 2 races and the races that replace them**: each pair shows how many mesh hides the project has for it, with a button.

- **Create mesh hides** is on a pair that reads **no mesh hides yet**. It works out which part of the new race's body each body slot of the UMA 2 race covers and saves one Mesh Hide Asset for each, in `MeshHides/<UMA 2 race>` inside the scanned folder. Choose a folder first.
- **Update mesh hides** is on a pair that has them. It works them out again where they are, for example after the body of either race changed. A hide whose **Locked** box is ticked is left as it is; changes made by hand to the others are lost.
- Both ask before they write. Each hide is saved on its own, and no recipe is changed: **Process** then adds the hides to the recipes that hide those slots, and the rows show **+2 mesh hides** at once.
- What was created and updated is listed in the Console, with a warning for a UMA 2 slot that no triangle of the new body lies nearest to.
- A pair reads **10 mesh hides, shared with Human Male 3.0** when its new race is built from the same body slots as the new race of an earlier pair for that UMA 2 race. A hide is named after the UMA 2 race and the body slot it hides, so the two races use the same assets. They are worked out again on the first pair only.
- **Update mesh hides** is off when the hides of a pair are in more than one folder, or were moved out of a `MeshHides/<UMA 2 race>` folder.
- The hides are made for all body slots of both races (eyes, mouth, lashes, brows and hair are left out), with three passes of the filter that removes stray triangles along the seams. For other settings use **UMA > Tools > Slot Tools > Convert Legacy Content** (see [Slot Rig Conversion](SlotRigConversion.md)); the hides it writes to the same folder are found here.

## The UMA 3 race

A recipe made for a UMA 2 race is only worn by the UMA 3 race when it lists that race too. With **Add the UMA 3 race** on (it is on by default), **Process** adds it: a recipe for `HumanMale` gets `Human Male 3.0`, and a recipe for `HumanFemale` gets `Human Female 3.0`.

- Which race replaces which is read from the races in the Global Library: a UMA 3 race whose legacy rig names a UMA 2 race replaces that race. You can add pairs of your own: see [Race pairs](#race-pairs).
- A recipe row shows the race it will get after a plus: `HumanFemale, +Human Female 3.0`. Select the recipe to read the same on the right. The status line after a scan says how many recipes get one.
- A recipe that lists the UMA 3 race already is left as it is. The only race ever taken off is a retired one: see [Retired races](#retired-races).
- A recipe that puts a slot on the UMA 2 head (`F_High poly head`, `M_High poly Head`), also through a wildcard slot of that name as some hair recipes do, is left without the UMA 3 race. On a UMA 3 character it would add a second, UMA 2 head. The right side says so when you select it.
- Adding the race counts as a change, so such a recipe is written. Only its races are written; its slots stay exactly as saved.
- **Test** shows the recipe with the race, so a UMA 3 test avatar wears it before you process.
- The mesh hides go by the races the recipe has after this, so a recipe gets its UMA 3 race and its mesh hides in one **Process**.
- This is what the Global Library does for a UMA 2 recipe that is added to it. The Recipe Builder also does it for recipes that were in the library before.

Turn the option off to leave the races as they are in the list.

### Race pairs

**UMA 2 races and the races that replace them** lists the pairs the window goes by. Click it to open the list.

- The pairs at the top are read from the Legacy Rigs of the races in the Global Library (`HumanMale → Human Male 3.0`, `HumanFemale → Human Female 3.0`). They cannot be changed here.
- **Add pair** adds a row with two dropdowns: the UMA 2 race the recipes were made for, and the race that gets those recipes too. Use it for a race of your own that has no Legacy Rig yet, or to give the recipes of one UMA 2 race to a second race. The cross removes the pair; recipes keep the races they have.
- A pair counts as soon as both races are chosen. The rows, the tested recipes and the status line follow at once.
- A UMA 2 race can have several races that replace it. Its recipes get all of them.
- Each pair shows its mesh hides and the button that makes them. See [Making the mesh hides](#making-the-mesh-hides).
- A pair only says which recipes a race gets. The UMA 2 slots of those recipes are converted to the new race's rig only when that race has a Legacy Rig baked from the UMA 2 race (see [Slot Rig Conversion](SlotRigConversion.md)). Until it has, the recipes of the pair carry a warning.

### Retired races

Older UMA 2 recipes often list a second race named after the first with `DCS` at the end (`HumanMaleDCS`, `HumanFemaleDCS`). Those races are gone. With **Remove retired races** on (it is on by default), **Process** takes such a name off a recipe.

- It is only taken off a recipe that also lists the race itself (`HumanMale, HumanMaleDCS`), and only when a race replaces that UMA 2 race. A recipe that lists only `HumanMaleDCS` keeps it: with no race left, the recipe would be for any race.
- While a race of that name is in the Global Library, no recipe loses it.
- The row shows the race after a minus (`HumanMale, HumanMaleDCS, +Human Male 3.0, −HumanMaleDCS`). The status line after a scan says how many recipes lose one.
- Taking a race off counts as a change, so such a recipe is written. Only its races are written.

### Warnings about the replacing race

A recipe can get its UMA 3 race and still not work on it. Two things are checked for every race that replaces one of the recipe's races, and shown with a yellow **!** on the row and in a box on the right:

| Message | What to do |
|---|---|
| Wardrobe slot '...' is not one of the race's wardrobe slots, so the recipe cannot be worn there. | Choose a wardrobe slot the new race has, or add this one to the race. Select several recipes to change them together. |
| The race has no Legacy Rig baked from the UMA 2 race, so the recipe's UMA 2 slots are not converted to its rig when a character is built. | Bake a rig rest pose from the UMA 2 race and set it as the new race's **Legacy Rig** (see [Slot Rig Conversion](SlotRigConversion.md)). This only shows for a pair you added yourself. |

These are warnings only. They do not make a recipe incomplete, and **Process** writes it without asking. The status line after a scan says how many recipes have one.

## Testing on avatars

Recipes are tried on Dynamic Character Avatars from the open scene. Add as many as you like, one for each race you want to check, in any of these ways:

- Pick one in the **Test avatars** field. It is added to the list under the field, and the field is empty again for the next one.
- Press **Find in scene**. One avatar in the scene is added at once; with several, a menu offers all of them (**All 6 avatars**) or each one by name and race.
- Drop a GameObject from the Hierarchy on the **Test avatars** row. Every avatar on it and on its children is added, so a parent object with the avatars you test with adds them all in one drop.

Each avatar is listed with its race. Click its name to show it in the Hierarchy; the cross next to it takes it off the list and gives it its own wardrobe back. An avatar that is switched off is not added, as it cannot be built.

Press **Test** on a recipe row (or **Test on avatars** on the right). The recipe is built in memory as **Process** will write it and worn by every test avatar whose race can wear it, on top of that avatar's own default wardrobe. Nothing is saved, and the avatars' settings are not changed.

- The status line says which avatars wear the recipe and which do not, with the reason: another race, no such wardrobe slot on the race, or no UMA generator in the scene.
- Recipes you tested before stay on, so you can dress the avatars piece by piece. On one avatar, a recipe in the same wardrobe slot replaces the earlier one. A male and a female piece for the same wardrobe slot can be tested together: each avatar wears the one for its race.
- While a recipe is on an avatar its **Test** button reads **Remove**. Pressing it takes that recipe off and rebuilds the avatars with the others still on. A recipe that was replaced on every avatar that could wear it is off too, and its button reads **Test** again.
- An avatar you add while recipes are being tested gets them at once.
- After changing a tested recipe, press **Update test** on the right to rebuild the avatars with it as it is now.
- A tested recipe that you remove from the list, or merge into another, comes off the avatars.
- **Restore avatars** takes all tested recipes off at once. Closing the window does the same.
- A tested recipe is shown with its new UMA Material when one is set. For that, the overlays of the tested recipes carry the new material in memory while they are on an avatar. The overlay assets are not saved with it, and they get their own material back when the recipe comes off, on **Restore avatars** and when the window closes. Changing either **UMA Material** field rebuilds the avatars.
- With one test avatar, the status line says in full why a recipe cannot be tested: it has no wardrobe slot yet, the avatar's race has no such wardrobe slot, or the avatar's race is not one of the recipe's compatible races.
- If one avatar cannot be built (an error from one of its own components, for example), the status line names it and the error is in the Console. The other avatars are still built.
- A character can only be built from slots and overlays that are in the Global Library. If some are not, the window asks before it adds them.
- The test avatars belong to the scene, so the list is not kept when the window is closed. An avatar that is deleted, or whose scene is closed, drops off the list.

### Test colours

Many older overlays are grey and meant to be tinted, so an untinted test looks colourless. Each overlay has a small colour square, on its row in the list and next to it on the right. Click it and pick one of fourteen earthy tones: seven greens (Pine, Forest, Fern, Moss, Olive, Sage, Lichen) and seven browns (Dark Brown, Umber, Chestnut, Rust, Saddle, Tan, Sand). **No colour** clears it.

- Every overlay in the stack can have a colour. The top overlay (normally the second one, the `Color` overlay) is merged onto the bottom one by its alpha channel: where it is opaque the piece has the top overlay's colour, and where it is transparent the bottom overlay shows, with its own colour if you gave it one.
- The colour tints that overlay on that slot when the recipe is tested. If the recipe is on the avatar already, the avatar is rebuilt at once.
- Test colours are for looking only. **Process** does not write them: the saved recipes keep their overlays untinted, ready for the colours you set in the recipe editor.
- How much of a piece takes the colour is up to the overlay's alpha. In many older packs the alpha of the `Color` overlay marks the cloth that is meant to be tinted: all of a belt, the blouse but not the knitted vest of a top, only the stitching of a shoe. Each overlay above the base says on its row how much of the slot it covers.
- **covers nothing** means the overlay is transparent over the whole slot (measured at the slot's own UVs), so the bottom overlay shows through everywhere and a colour on the top one has nothing to colour. The window says so when you pick one. A colour on the bottom overlay still shows.
- A test colour moves with its overlay when you drag it to another slot.

> Note: wearing a UMA 2 slot for the first time lets UMA update that slot asset's cached data, which marks the slot as changed. It is saved with your next project save. This happens whenever such a slot is built into a character, not only here.

## Process

**Process** writes one `UMAWardrobeRecipe` asset per new recipe in the list to the **Save recipes to** folder (by default a `Recipes` folder inside the content folder; it is created when needed). Recipes that were read from the folder are updated where they are.

- If recipes are not complete (no wardrobe slot, a slot without an overlay, overlays with different UMA Materials on one slot, an overlay that does not fit the new UMA Material), you are asked whether to create all of them anyway, skip those, or cancel. A recipe with the wardrobe slot `None` can be created, but an avatar will not wear it until you choose one.
- When a UMA Material is set, you are shown the overlay assets that get it and asked to confirm. A recipe that is skipped keeps the material it has. See [UMA Material](#uma-material).
- A new recipe whose file already exists is updated in place after you confirm: its slots, overlays, wardrobe slot, races and display name are replaced, and everything else on it (hides, mesh hide assets, thumbnails) is kept. Its GUID does not change, so references to it stay valid.
- A recipe that was read from the folder is written only when you changed it, and only as far as you changed it. See [A folder that already has recipes](#a-folder-that-already-has-recipes).
- With **Add the UMA 3 race** on, a recipe for a UMA 2 race gets the UMA 3 race that replaces it. That counts as a change, so such a recipe is written. See [The UMA 3 race](#the-uma-3-race).
- With **Remove retired races** on, a recipe that lists a UMA 2 race and its retired `...DCS` name loses the retired name. See [Retired races](#retired-races).
- With **Mesh hides for hidden slots** on, a recipe that hides UMA 2 body slots gets the Mesh Hide Assets made for them. That counts as a change, so such a recipe is written. See [Mesh hides for hidden slots](#mesh-hides-for-hidden-slots).
- With **Add to Global Library** on, the recipes are added to the Global Library, together with any of their slots and overlays that are not in it yet. Only those items are written to the library. A UMA 2 recipe that is new to the library is brought to the UMA 3 races there. That adds the UMA 3 race and the mesh hides to it even when the two options above are off; the list then shows that race too.
- Each recipe and each overlay is saved on its own. Other unsaved assets in the project are not written.

The status line then says how many recipes were created, updated and left unchanged, on how many overlays the UMA Material was set, how many recipes got the UMA 3 race, how many lost a retired race, and how many mesh hides were added.

The window stays open after processing. Change something and press **Process** again to update the same assets; a recipe you renamed in between has its asset renamed. **Cancel** (**Close** after processing) closes the window.

## What the window remembers

The window keeps its settings between sessions, for each project:

- **Add to Global Library**, **Add the UMA 3 race**, **Remove retired races** and **Mesh hides for hidden slots**.
- The race pairs you added. A pair with only one race chosen is not kept.
- The **UMA Material** at the top.
- The **Folder**, and the **Save recipes to** folder you chose for it. Opening the window from the menu scans that folder again. Opening it from a folder's right-click menu scans the folder you clicked.
- Where the divider between the list and the right side is.

They are stored in the Editor's preferences on your computer, so nothing is written to the project and nothing ends up in version control. A UMA Material or folder that no longer exists is left out.

Not remembered: the test avatars, which belong to a scene, and the list itself. Changes you made to the list and did not process are gone when the window closes; the folder is scanned afresh.

## After processing

- Each overlay is written with a colour channel for each of its textures, so the recipe editor shows a multiplier and an additive colour for every texture.
- The recipes are ordinary wardrobe recipes. Open one to add what the scan cannot know: which body slots it hides, mesh hide assets, suppressed wardrobe slots, shared colours for the tintable overlay, and a thumbnail. See the [Wardrobe Recipe Editor](WardrobeRecipeEditor.md).
- UMA 2 slots are converted to the UMA 3 rig when a UMA 3 character is built, so the recipes work on `Human Female 3.0` and `Human Male 3.0` as written, once they list that race (see [The UMA 3 race](#the-uma-3-race)). To hide the body under the clothes on those races, set the recipe's hides and press **Process** again: see [Mesh hides for hidden slots](#mesh-hides-for-hidden-slots).
- [Examine Wearables](ExamineWearables.md) checks and edits many recipes at once.

## Limits

- Matching goes by names only. Slots and overlays that share no words are not matched; assign those by hand.
- A slot's wardrobe slot and race are guesses from its name. Check them, in particular for packs whose names use other words or another language.
- The Recipe Builder does not change slot assets, and on an overlay asset it changes only the UMA Material. An overlay without textures, or with fewer textures than its UMA Material has channels, has to be repaired first (see [Examine Overlays](ExamineOverlays.md)).
- When a folder has recipes, the scan shows those only. It does not also plan recipes for the slots they leave out; use **Recipes for unused slots** for that.
- Changing the slots of a saved recipe reads it through the Global Library. A slot or overlay of that recipe that is not in the library is written new, without the colours the recipe had for it.
- The mesh hides made here are a starting point, as any generated hide is. Check them on a test avatar, repair one in the mesh hide editor and tick its **Locked** box to keep it through an update.
- Only the retired name `<race>DCS` is taken off a recipe. To take off other races, select the recipes and edit **Compatible races**.
