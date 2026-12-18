# Content Doctor

The Content Doctor makes wardrobe recipes for a folder of slots and overlays that came without any. Older content packs often ship only the slots and overlays: before an avatar can wear them, every piece needs a wardrobe recipe with its slot, its overlays, a wardrobe slot and its compatible races. The Content Doctor plans all of them at once, lets you rearrange the result, and writes nothing until you press **Process**.

It also works on a folder that has its wardrobe recipes already: those are shown instead of new ones, so you can change them and save them again. In both cases it can give the slots a new UMA Material, add the UMA 3 race to recipes made for a UMA 2 race, take the retired `...DCS` races off them, and make and add the mesh hides that hide the UMA 3 body under the clothes, which is what bringing UMA 2 content to UMA 3 needs. See [Bringing UMA 2 content to UMA 3](#bringing-uma-2-content-to-uma-3) for the steps.

Open it with **UMA > Content Creation > Content Doctor**, or right-click a folder in the Project window and choose **UMA > Build Recipes For Slots In Folder**.

## Quick start

1. Drop the content folder anywhere on the window (or pick it in **Folder**). Subfolders are searched too.
2. Look through the list. Every slot has a recipe; a slot shown in yellow has no overlay yet.
3. Give those slots an overlay with their **Choose overlay...** button, or merge them into the recipe they belong to.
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
| Wardrobe slot | A word in the slot's name: `Top`, `Shirt`, `Dress` give Chest; `Gloves` gives Hands; `Lowerbody`, `Pants`, `Skirt` give Legs; `Shoe`, `Boots` give Feet; `Cap`, `Hat`, `Helmet` give Helmet; `Belt` gives Waist; `Shawl` gives Shoulders; `Cape`, `Cloak`, `Backpack` give Cape; `Sword`, `Knife`, `Staff`, `Mace`, `Bow` and things held in the hand (`Lute`, `Flagon`, `Tray`) give Weapon; `Shield` gives Shield; `Scabbard`, `Sheath`, `Bag`, `Pouch`, `Amulet`, `Necklace`, `Collar`, `Book` give Accessory. `Upper` and `Lower` as the last word give Chest and Legs, and `Upper Lower` gives Chest. The last such word decides (`Armor Boots` is Feet, `Armor Sword` is Weapon). A name that says `Accessory` and names no piece gives Accessory (`Belt Accessory` stays Waist). With no such word it is `None`. Only a wardrobe slot the recipe's races have is chosen. |
| Compatible races | A leading `F` or `M`, or a word such as `Female` or `Male`, in the slot's name or in the names of the folders it is in. Content for a female body gets `HumanFemale` and the UMA 3 race that replaces it (`Human Female 3.0`); content for a male body gets `HumanMale` and `Human Male 3.0`. With no hint the list is empty, which means any race. |

### How overlays are matched

Names are compared word by word. Capital letters, underscores, spaces and digits separate words, a plural `s` is ignored, and words that only say what kind of asset it is (`Slot`, `Overlay`, `Texture`, `Diffuse`...) are left out. So `F_Poor 1Glove` fits the slot `F_Poor 1 Gloves`, and `Cape F_Poor 2 Overlay` fits `F_Poor 2 cape`.

A word that every slot shares counts for little, and a word only one slot has counts most. An overlay named for something no slot has, such as `Hair_F_Poor 2 Overlay` in a folder without a hair slot, is therefore not put on a slot just because it shares the pack's prefix. It is listed under **Not used**, the list to the right of the recipes.

- An overlay goes to the slot it fits best. When two slots fit equally, it goes on both.
- When two or more overlays fit one slot, all of them are added. An overlay with `Color`, `Colour`, `Accent` or `Tint` in its name goes on last, as it is normally the tintable layer drawn over the base.
- A slot that nothing fits gets no overlay. Its row is yellow and its button reads **Choose overlay...**.

The match is a starting point. Check the list before processing.

## A folder that already has recipes

When the folder has wardrobe recipes, they are the list. Each one is shown as it is saved: its name, wardrobe slot, compatible races, slots and overlays. No names are matched and nothing is guessed. The status line says how many recipes were found.

- The slots and overlays of a recipe are looked up in the folder first and then in the Global Library, so a recipe can use a slot or overlay that is kept somewhere else.
- A pack in the folder that has no wardrobe recipe at all (a subfolder with slots and overlays that no saved recipe draws from) gets one recipe planned per slot, next to the saved recipes of the other packs. The status line says how many were planned.
- A slot of the folder that is in none of the recipes is listed under **Not used**, to the right of the recipes. **New recipe** on its row makes a recipe for it, with the overlays that fit its name. **Recipes for all** above that list does that for all of them at once.
- A recipe you do not change is not written by **Process**. It is reported as unchanged.
- When you change the name, wardrobe slot or races of a recipe, only that is written. Its slots stay exactly as saved.
- When you change its slots or overlays, the recipe is read, changed and saved again, as the recipe editor does. The slots and overlays that stay keep what the recipe has for them: colours, shared colours, tags and overlay transforms. The recipe's DNA, hides, mesh hide assets and thumbnails are kept too. A slot or overlay you add is written new, untinted.
- A recipe keeps its file. A recipe you rename has its file renamed in place; it is not moved to **Save recipes to**. Only new recipes are written there.
- **Test** shows a copy of the saved recipe with your changes, so the colours it is saved with show on the avatar.
- A recipe marked **wildcard slots only** has no slots of its own: it adds overlays to slots of other recipes (body hair, for example). Wildcard slots have no slot asset, so they are not shown. They are kept as saved, also when you add a slot to that recipe, and their overlays do not get a new UMA Material.
- A recipe that names a slot or overlay that is neither in the folder nor in the Global Library has a yellow **!** that lists what was not found. As long as you do not change its slots here, the saved recipe keeps them.

To start over with one new recipe per slot instead, scan a folder that has the slots and overlays but not the recipes.

## The list

The left side is a tree: sets, the recipes in each set, the slots in each recipe, and the overlays on each slot from the bottom of the stack to the top.

| Row | Controls |
|---|---|
| Set | A folder of the scanned folder with the recipes that belong to it (see [Sets](#sets)). Shows how many recipes it has and how many of them are on the test avatars. **Test all** takes off what was tested before and puts every recipe of the set on the test avatars; **Remove all** (shown while some are on) takes them off again. |
| Recipe | Shows the wardrobe slot and the races, with a race **Process** will add after a plus (`HumanFemale, +Human Female 3.0`) and a race it will take off after a minus (`−HumanFemaleDCS`). **Test** puts it on the test avatars; the button then reads **Remove** and takes it off again. The cross removes the recipe from the list. A yellow **!** means something is missing, or that the race that replaces the recipe's UMA 2 race cannot wear or convert it; hover it to read what. |
| Slot | Shows the slot's UMA Material, or `old → new` when **Process** will change it. **+ overlay** opens the **Add Overlays** dialog (below) to put overlays from the folder on top. The cross takes the slot out of its recipe. |
| Add Overlays | The dialog behind **+ overlay** (**Choose overlay...** on a slot with none), on a slot's row and in its box on **Recipe Detail**. On the left is every overlay of the folder with a checkbox, and a filter above the list: type one or more words and only the overlays whose name has all of them are shown. The filter is remembered: the dialog opens with the one it was last left with, until the Editor is closed (clear it with the cross in the field). Tick as many as you like; they stay ticked when the filter hides them. An overlay the slot has already is marked **on the slot**. Click a row to see that overlay on the right, in the same **Shaded overlay** preview as its Inspector: on a cube, drag to turn it, scroll to zoom, with **Reset**, **X +90** and **Y +90**. **Slot outline**, above the preview, draws the outlines of the slot's UV islands in green over the overlay, on every face of the cube: the overlay that was painted for the slot has its picture inside the outlines, and one made for another slot has them lying across unrelated parts of it. Untick it to see the overlay alone. An overlay with no UMA Material yet shows its first texture instead, without the outlines. **Add** puts the ticked overlays on top of the slot's overlays, in the order they were ticked (the number beside each); double-click an overlay to add it at once (with any that are ticked) and close the dialog. The same dialog replaces an overlay: on **Recipe Detail**, click the name of one of a slot's overlays. It then has no checkboxes and starts on the overlay that is replaced (or on the first of the list, when the remembered filter hides that one); select another and press **Replace**, or double-click it, and it takes that place in the slot's order. While the recipe is on the test avatars (**Test**), adding, replacing, reordering or removing an overlay builds them again, so the change shows at once. Nothing is written before **Process**. |
| Overlay | **base** marks the bottom overlay. An overlay above it shows how much of the slot it draws on (**covers 68%**, or **covers nothing** in yellow). The colour square picks a test colour for it (see [Test colours](#test-colours)). The cross takes the overlay off the slot. |
| Not used | The list to the right of the recipes: the slots and overlays from the folder that are in no recipe, under a **Slots** and an **Overlays** heading. It is always in view, so a slot or overlay can be dragged from it straight onto a recipe, and one dragged onto it leaves its recipe. Drag the bar between the two lists to make it wider or narrower. **New recipe** on a slot there makes a recipe for it. **Recipes for all** above it makes one for every slot there. Right-click selected slots for **One new recipe with the selected slots**. The list of recipes scrolls to the new recipe. |
| Copy overlays from… | On the **Recipe Detail** tab, in the box of each slot. It lists the slots of the other recipes that have an overlay this slot does not have, by set and recipe (a recipe with several slots has an entry for each), with how many it adds. Choosing one adds those overlays on top of this slot's, in the order they have there. The overlays the slot has stay as they are and where they are. Like every edit of the list, nothing is written before **Process**. |
| Inspect | Right-click a slot or an overlay, in the list of recipes or in **Not used**, and choose **Inspect**: its asset opens in an Inspector window of its own. With several selected, each gets a window. The selection of the Editor does not change. |
| Races | Each recipe row names its compatible races in short: the first letter of each word and the version number, so `HumanMale` is `HM`, `HumanMale2` is `HM2`, `Human Male 3.0` is `HM3` and `HumanMaleDCS` is `HMDCS`. Two races that would get the same letters take more of their first word (`SpF3`, `SyF3`). A `+` marks a race **Process** adds and a `−` one it takes off. Past four races the row says how many more there are. Hold the pointer over the races for the full names; click them to tick the races the recipe is for. |

The list and what is selected in it are on two tabs, **Recipes** and **Recipe Detail**, so each has the whole width of the window. Select a recipe (or one of its slots or overlays) on **Recipes**, then go to **Recipe Detail**, or double-click the row, to edit it: **Name**, **Wardrobe slot**, **Compatible races**, **Suppresses**, **Hides**, **UMA Material**, and for each slot its overlays, with a button on each overlay's name to exchange it (the **Add Overlays** dialog, above), arrows to change the order and **Split off** to move the slot to a recipe of its own. Select several recipes to set the wardrobe slot, the races or the UMA Material of all of them at once.

The list follows its folder: when the folder is moved or renamed in the project, the **Folder** field, the set folders of the list and **Save recipes to** (when it was inside the folder) change with it, and your changes to the list are kept. The status line says where the folder is now.

**Collapse all**, above the list, closes every folder and recipe row at once. Right-click the list for **Merge selected recipes**, **Move slot to a new recipe**, **Test on avatars**, **Remove from avatars** and **Remove**. The Delete key removes the selected rows. With several recipes or a set selected, the two avatar entries read **Test all on avatars** and **Remove all from avatars** and act on all of them in one build. **Expand all below** opens every row under the selected rows, all the way down, and **Collapse all below** closes them and leaves the selected row itself open; with nothing selected they act on the whole list. Changes to the list stay until you press **Rescan**: closing the window and opening it again shows the list as you left it, with the slots and overlays you removed or moved. **Rescan** reads the folder again and drops them. Dropping or choosing a folder scans too, the same folder included. What a saved recipe suppresses and hides, and its Mesh Hide Assets, are not among those changes: they are saved on the recipe when you set them. The list remembers which folders and recipes you collapsed: it opens the same way after a rescan, a script reload, or closing the window.

### Sets

Content packs keep each set of clothes in a folder of its own, with the slots and overlays sorted into folders under it:

```
UMA Dark Elf armor/Female/Slots/F_Dark elf Boots/...
UMA Dark Elf armor/Male/Slot/M_Dark Elf armor Boot/...
UMA Dark Elf armor/Male/Overlay/...
```

The list follows those folders. A recipe goes by the folder its slots are in, up to the first folder that is named after a kind of asset (**Slot**, **Slots**, **Overlay**, **Overlays**, **Textures**, **Materials**, **Meshes**, **Models**, **FBX**, **Generated**, **Recipes**, also with a number, as in **Overlays 1**). So the pack above is shown as:

```
UMA Dark Elf armor          16 recipes
    Female                   8 recipes
    Male                     8 recipes
```

- **Test all** on **UMA Dark Elf armor** dresses the female and the male test avatars at once: each recipe goes on the avatars whose race can wear it. **Test all** on **Male** tests the male pieces only.
- Only the slots count, not the overlays: packs often share one overlay folder between the male and the female pieces, and an overlay matched by name can come from another set.
- A recipe with slots in two folders (a merged recipe, say) goes to the folder they share.
- A recipe whose slots are all outside the scanned folder (a saved recipe for slots of another pack) goes by the folder of its own asset.
- A folder with a single recipe is not shown as a set; the recipe is listed in the set above it. A folder that holds nothing but one other folder shares a row with it (**female / Modular**).
- When every recipe would be in the same place, there are no sets and the list is flat.
- Sets are only a view of the list. They are not saved, **Process** does not use them, and a recipe changes set by itself when its slots change.

Select a set to see it on the **Recipe Detail** tab, with **Test all on avatars**, **Remove all from avatars** and **Select its recipes**, which selects the recipes of the set so their wardrobe slot, races or UMA Material can be set together. Recipes that have no wardrobe slot yet are named there: they cannot be tested until one is chosen.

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
| A slot | The strip under the list, the empty space under the rows, between two recipes, or a set | A new recipe for it. Several slots dragged together share one new recipe. It is listed in the set its slots belong to. |
| A slot | **Not used** | The slot leaves its recipe. |
| An overlay | A slot | The overlay moves to that slot, on top. Dropped between two overlays, it goes to that position. |
| An overlay | Another overlay | It moves to that overlay's slot, right above it. |
| An overlay | A recipe with one slot | It moves to that slot. |
| An overlay | **Not used** | The overlay comes off its slot. |
| A recipe | Another recipe | The two are merged into the one dropped on. |

Recipes, slots and overlays are dragged one kind at a time. A recipe left without slots disappears from the list. To put the same overlay on a second slot without taking it off the first, use that slot's **+ overlay** button.

## UMA Material

A slot has no UMA Material of its own. It takes the one of its first overlay, and all overlays on a slot must have the same. So to give a slot a new UMA Material, the Content Doctor sets it on the overlay assets of that slot.

- **UMA Material** at the top of the window is for every recipe in the list. Leave it empty to keep the materials as they are.
- **UMA Material** on the **Recipe Detail** tab is for the selected recipe (or recipes) only. It goes before the one at the top, so you can give the hair another material than the clothes.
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

## Hides

A recipe can hide parts of the character while it is worn: single slots, by name, or every slot that has a tag. Select one recipe to see its **Hides** box on the **Recipe Detail** tab.

- **Race** chooses one of the recipe's races. The two dropdowns under it offer what is in that race's base recipe.
- **Hide slot** adds one of the base recipe's slots to what the recipe hides. **Hide tag** adds one of the tags on those slots: every slot with that tag is hidden. Both list everything the base recipe has; a slot or tag the recipe hides already is marked **(hidden already)**.
- A recipe can have as many hides as you like. Each is listed under the dropdowns as **Slot** or **Tag**, with a **×** to take it off.
- What is hidden is not tied to the race you picked from: a hidden slot or tag is hidden on every race that has it. Pick another race to add its slots too.
- A recipe that is saved already is saved at once with the change, so a **Rescan** does not lose it. A new recipe, one Process has not written yet, keeps the lists with the window's list until **Process** writes it. A recipe on the test avatars is shown again with the change.
- A slot marked **added by Process** is a body slot Process adds for a race it adds to the recipe (see [Races only their own body can wear](#races-only-their-own-body-can-wear)). Its **×** keeps it off, and it then reads **removed: not added**, with **Restore**.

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
- These are the same hides a UMA 2 recipe gets when it is added to the Global Library. The Content Doctor also gives them to recipes that were in the library before.

New recipes hide nothing, because the scan cannot know what a piece covers. Set the hides in the [Wardrobe Recipe Editor](WardrobeRecipeEditor.md) and press **Process** again.

### A mesh hide of the recipe's own

The Mesh Hide Assets that **Process** adds are shared: every recipe that hides `MaleTorso` gets the same one, so changing it changes them all. To fit a hide to one piece, select its recipe. The **Mesh hides** box on the **Recipe Detail** tab, under the buttons, lists the recipe's Mesh Hide Assets: what the slot is (**Body**, **Arms**), the race it acts on in short (**HM3**; hover it for the full name; greyed when it acts on none of the recipe's races), the asset's name, how many triangles it hides, and **shared** for one other recipes use too or **added by Process** for one the recipe gets when you process.

- **Clone**, on a shared hide, saves a copy in the recipe's folder, puts the copy on the recipe in place of the shared one, saves the recipe and opens the copy in the Mesh Hide Editor. A recipe that has a hide of its own for a body slot no longer gets the shared hide for that slot, from **Process** or from the Global Library.
- **Edit**, on a hide that is the recipe's own, opens it in the Mesh Hide Editor.
- **Convert to** makes hides for other races from this one: see [Converting a hide to another race](#converting-a-hide-to-another-race).
- A click on the row shows the asset in the Project window.
- **Ignore** leaves the hide out of the recipe on the test avatars, so the body it hides shows again; untick it to include the hide again. The avatars are built again each time it changes, when the recipe is on them. It is for testing only, to see what one hide does: the recipe asset is not changed, **Process** writes the recipe with all its hides, and nothing is ignored when the window opens. A hide shared by several recipes is ignored only on the recipe where it is ticked.
- **×** takes the hide off the recipe and saves the recipe. The Mesh Hide Asset file is not deleted. When it was a shared hide, or a shared hide would take its place, the body slot is noted on the recipe, so **Process** and the Global Library do not add the shared hide again; the box then shows that slot as **removed**, with **Restore** to put the shared hide back.
- **Add new** adds a hide of the recipe's own and opens it. **From what the recipe covers on** an avatar works out which triangles of that avatar's body the recipe's slots cover and makes one hide for each body slot with something to hide, then opens the one that hides the most. **Empty, for** lists every race the recipe is for (after Process), and under each race every slot of its body; picking one makes a hide that hides nothing yet, for you to paint. Nothing is left out of that list: a slot the recipe already has a hide of its own for is marked **has one: opens it**. **Completely hidden, for** has the same list, and makes a hide that hides every triangle of the slot you pick; it is put on the recipe without being opened. Use it in place of a **Hides** entry when the slot should go on one race only: a recipe that **Hides** `FemaleLegs` also loses the legs of a cross-compatible race such as `HumanFemale2` (the race maps `FemaleLegs` to its own leg slot), while a Mesh Hide Asset acts on the slot it names and nothing else. A slot the recipe already has a hide of its own for is marked **has one: hides all of it**, and that hide is changed, unless it is locked. A hide for a race with no test avatar is made and put on the recipe, and can be edited once a test avatar of that race is added.
- **Find mesh hides by recipe** looks through the whole project for Mesh Hide Assets that were made for this recipe and are not on it, and lists them: choose one, or **Add all**, to put them back on the recipe, which is saved. A hide is found when it has the recipe noted on it (**Made For Recipes** in its Inspector; Content Doctor and the automatic generator note the recipe on every hide they make, clone or convert for it), or, for a hide made before that, when its file is named after the recipe (`ChainmailPantsF_Legs`). Use it when a recipe has lost its hides, for instance after it was replaced by another copy.
- **Copy from…** lists the recipes of the list that have a Mesh Hide Asset this recipe does not have, by set (`Cleric / Female / ClericShirtF  (+3)`; the number is how many it adds). Choosing one puts that recipe's Mesh Hide Assets on this one as well and saves this recipe, the same as the drop below.
- **Drop recipe here to copy mesh hides**, at the foot of the box, takes a wardrobe recipe dragged from the Project window (several at once work too) and puts that recipe's Mesh Hide Assets on this one as well, then saves this recipe. For a recipe of the list, the hides **Process** would add to it are copied too. No new files are made: the hides are then shared with the recipe they came from, so use **Clone** to change one for this recipe only. A hide this recipe has already is skipped, and a body slot shown as **removed** is no longer kept off when a copied hide is for it. The recipe must be saved first (press **Process**).

#### Converting a hide to another race

A hide acts on one slot, so a recipe worn by several races needs one for each body. **Convert to** makes the others from one that is done. It matches two bodies in one of two ways.

- **By texture coordinates**, between bodies that share a UV layout, whatever their meshes: a triangle of the other body is hidden when it lies where the hidden triangles of the source lie in the texture. HumanMale, HumanMale2, HumanFemale and HumanFemale2 share one layout, and the male and female UMA 3 bodies share another.
- **By position**, between a UMA 3 race and the UMA 2 races it replaces, in either direction; the list marks these `matched by position`. The older body is brought to the newer race's skeleton with that race's **Legacy Rig** and **Legacy Rig Profile**, as its clothes are when the newer race wears them, so the two bodies stand in one pose. A triangle is then hidden when the nearest skin of the source body is hidden. Bone weights guard the match: a point only takes skin that is moved by the same bone, or by one up to three steps above or below it in the skeleton, so a finger does not take its neighbour. Skin further than 10 cm away is not taken. This needs the newer race to have a Legacy Rig the older body was built for: Human Male 3.0 matches HumanMale and HumanMale2, not HumanFemale.

A match by position is a starting point, not a finished hide. The two bodies differ in shape by a centimetre or two and are cut differently, so the edge of the hidden patch moves by about a triangle. Look at the result with **Edit** on an avatar that wears the recipe.

The dialog lists every race in the Global Library whose body can be matched in one of these ways, the recipe's own races first and ticked, each with what it would get (`Hands 1,796 of 3,340 triangles`). A race the hide acts on already is not listed, and a race the recipe is not for is marked. **Strategy** decides the triangles at the edge of the hidden patch, where the two meshes are cut differently. The three corners of each triangle are looked up (in the texture, three points just inside the corners):

- **Strict** hides a triangle when all three land on hidden triangles of the source. It hides the least.
- **Weighted** hides it when two are.
- **Conservative** hides it when one is. It hides the most.

The numbers in the list follow the strategy. Two bodies with the same triangles (the UMA 3 pair) get the same hide with all three.

**Convert** saves the new hides in the recipe's folder, adds them to the recipe and saves the recipe. All the slots of the other body's skin are tried, because the cut between them differs from race to race: a hide for the hands of one race can give a hide for the hands and a small one for the torso of another. A slot that would get less than a hundredth of the source's hidden area gets none. A hide of the recipe's own for the same slot is replaced, unless its **Locked** box is ticked. The status line says what was made for each race.

The recipe's own hides are saved in the recipe's folder and named after the recipe and what the slot is: `FighterShirtM_Arms`, `FighterShirtM_Body`. The second part is the slot's **Slot Group**, or its first tag when it has no group, or the slot's name when it has neither; when two slots of a recipe would get the same name, the second one has the slot's name added.

A hide is edited on a test avatar that can wear the recipe and whose body has the hide's slot; the avatar wears the tested recipes while you edit. The Mesh Hide Editor shows the character in its rest pose (the A-pose); the **Pose** button on its toolbar switches to the pose the avatar's Animator gives it in the scene and back, keeping what is painted. Save in the Mesh Hide Editor and leave it to come back: the avatar is then built again with the tested recipes and the hide as you saved it. The buttons need a saved recipe (press **Process** first for a new one), a test avatar that can wear it, and Edit mode; the box says which is missing. A body slot that a tested recipe hides whole (the **Hides** box, by slot or by tag) is not on the avatar at all, so a Mesh Hide Asset for that slot cannot be edited while it is hidden: **Edit** then names the recipe and what it hides. Take the slot or tag out of the **Hides** box first.

### Making the mesh hides

A UMA 2 race that did not come with UMA has no Mesh Hide Assets until they are made. Open **UMA 2 races and the races that replace them**: each pair shows how many mesh hides the project has for it, with a button.

- **Create mesh hides** is on a pair that reads **no mesh hides yet**. It works out which part of the new race's body each body slot of the UMA 2 race covers and saves one Mesh Hide Asset for each, in `MeshHides/<UMA 2 race>` inside the scanned folder. Choose a folder first.
- **Update mesh hides** is on a pair that has them. It works them out again where they are, for example after the body of either race changed. A hide whose **Locked** box is ticked is left as it is; changes made by hand to the others are lost.
- Both ask before they write. Each hide is saved on its own, and no recipe is changed: **Process** then adds the hides to the recipes that hide those slots, and the rows show **+2 mesh hides** at once.
- What was created and updated is listed in the Console, with a warning for a UMA 2 slot that no triangle of the new body lies nearest to.
- A pair reads **10 mesh hides, shared with Human Male 3.0** when its new race is built from the same body slots as the new race of an earlier pair for that UMA 2 race. A hide is named after the UMA 2 race and the body slot it hides, so the two races use the same assets. They are worked out again on the first pair only.
- **Update mesh hides** is off when the hides of a pair are in more than one folder, or were moved out of a `MeshHides/<UMA 2 race>` folder.
- The hides are made for all body slots of both races (eyes, mouth, lashes, brows and hair are left out), with three passes of the filter that removes stray triangles along the seams. For other settings use **UMA > Tools > Slot Tools > Convert Legacy Content** (see [Slot Rig Conversion](SlotRigConversion.md)); the hides it writes to the same folder are found here.

## Suppressed underwear

A recipe can suppress wardrobe slots: while it is worn, the recipes in those slots are taken off.

To set this for many recipes at once, press **Add suppresses** above the list. Its dialog has rules, each saying which wardrobe slots the recipes of one wardrobe slot suppress; it starts with `Chest` suppresses `Underwear` and `TopUnderlayer`, and `Legs` suppresses `Underwear` and `BottomUnderlayer`. Choose the wardrobe slot of a rule in its dropdown, click the list beside it to tick what it suppresses, and use **Add rule**, the cross on a row or **Defaults** to change the set of rules; each row shows how many recipes it would change. **Apply** adds the suppressed slots to every recipe of the list in those wardrobe slots (or to the selected recipes, with **Selected recipes only**). Nothing is taken off a recipe, and a slot you took off a recipe and kept off is left off. The rules are remembered.

To set what one recipe suppresses, select the recipe (or several) and press **Suppresses** on the **Recipe Detail** tab: tick the wardrobe slots in the menu, or choose **Nothing (clear the list)**. The menu offers the wardrobe slots of the recipe's races. With one recipe selected, a **Suppresses** box under the button lists the slots it suppresses, each with a **×** to take it off the list; a slot marked **added by Process** is a UMA 3 underlayer that comes with Underwear, and its **×** keeps it off this recipe: it then reads **removed: not added**, with **Restore**, and that is saved on the recipe so the Global Library does not add it either. A recipe that is saved already is saved at once with the choice, so a **Rescan** does not lose it; for a new recipe the choice is kept with the list, and **Process** writes it. UMA 2 races wear underwear in the **Underwear** wardrobe slot; UMA 3 races have no such slot and wear it in **TopUnderlayer** and **BottomUnderlayer**. So a recipe that suppresses **Underwear** also suppresses **TopUnderlayer** and **BottomUnderlayer** here, unless it suppresses one of the two already (a top that takes off the top underlayer only keeps the bottom one on):

- The recipe's row shows **suppresses +TopUnderlayer, +BottomUnderlayer**, and the right side says why.
- **Test** wears it with them, so the underwear comes off the UMA 3 test avatars too, and the status line says so.
- **Process** adds them to the recipe's suppressed wardrobe slots. That counts as a change, so such a recipe is written. What it suppressed before stays, and a slot it suppresses already is not added again.

This is always done; there is no option for it. The Global Library does the same for a UMA 2 wardrobe recipe when it is added to the library, imported or worn in the editor, so a recipe that was imported before it reached the Content Doctor may suppress them already; then it shows no change for them.

## The UMA 3 race

A recipe made for a UMA 2 race is only worn by the UMA 3 race when it lists that race too. With **Add the UMA 3 race** on (it is on by default), **Process** adds it: a recipe for `HumanMale` gets `Human Male 3.0`, and a recipe for `HumanFemale` gets `Human Female 3.0`.

- Which race replaces which is read from the races in the Global Library: a UMA 3 race whose legacy rig names a UMA 2 race replaces that race. You can add pairs of your own: see [Race pairs](#race-pairs).
- A recipe row shows the race it will get after a plus: `HumanFemale, +Human Female 3.0`. Select the recipe to read the same on the **Recipe Detail** tab. The status line after a scan says how many recipes get one.
- To keep a race off one recipe, select the recipe. The **Races** box under **Compatible races** lists the races it has, then each race it will get, marked **added by Process**. Every race has a **×**. On a race to be added it keeps the race off, now and later: the choice is saved on the recipe, so the Global Library does not add the race either, and no mesh hides are added for it. On a race the recipe has it takes the race off (written by **Process**, like a change under **Compatible races**), and keeps it off when **Process** would otherwise add it again. A race kept off reads **removed: not added**, with **Restore** to let it be added again. Choosing the race yourself under **Compatible races** also ends it.
- A recipe that lists the UMA 3 race already is left as it is. The only race ever taken off is a retired one: see [Retired races](#retired-races).
- A recipe that puts a slot on the UMA 2 head (`F_High poly head`, `M_High poly Head`), also through a wildcard slot of that name as some hair recipes do, is left without the UMA 3 race. On a UMA 3 character it would add a second, UMA 2 head. The right side says so when you select it.
- Adding the race counts as a change, so such a recipe is written. Only its races are written; its slots stay exactly as saved.
- **Test** shows the recipe with the race, so a UMA 3 test avatar wears it before you process.
- The mesh hides go by the races the recipe has after this, so a recipe gets its UMA 3 race and its mesh hides in one **Process**.
- This is what the Global Library does for a UMA 2 recipe that is added to it. The Content Doctor also does it for recipes that were in the library before.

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
- The Global Library uses the same rule on a UMA 2 recipe when it is added to the library, imported or worn in the editor, whatever this option says. A recipe imported since then has lost the name already; older ones keep it until one of those happens or **Process** runs.
- Taking a race off counts as a change, so such a recipe is written. Only its races are written.

### Races only their own body can wear

Some content was made for a race whose body only its own avatars have. The UMA Human 2 pack's races are named `HumanMale2` and `HumanFemale2`, and recipes made for them (in the RPG Starter, the Wolf armour, the Peasant cape and the Wanderer backpacks) list only that name. The athletic Human 2 races in `UMA2/Human20` have those names, so their avatars wear such a recipe; the UMA 2 and UMA 3 avatars do not, and the rules above do nothing for it, as it lists no UMA 2 race. Content for a race this project does not have at all is in the same place: no avatar can wear it.

The Content Doctor looks at a recipe whose races are each one of these:

- **missing** from the Global Library, or
- a race with a **body of its own** on the rig of a UMA 2 race: it is cross-compatible with that race and its base recipe has none of that race's body slots (`HumanFemale2` wears `F_Base 2.0_Athletic_Feet`, not `FemaleFeet`). A race that wears the UMA 2 body, such as an elf made from it with DNA, is not one, and content for it is left alone.

It measures the recipe's slots against the rigs of the UMA 2 races that a UMA 3 race replaces (the rig each replacing race's **Legacy Rig** was baked from). When every slot was built on one of them, **Process** adds that UMA 2 race, and the UMA 3 race that replaces it: `HumanFemale2` becomes `HumanFemale2, +HumanFemale, +Human Female 3.0`. The UMA 2 avatar wears it, the Human 2 avatar still wears it (and so does any race cross-compatible with the UMA 2 race), and on the UMA 3 race its slots are converted when the character is built.

- A slot was built on a rig when at least 80% of its bones match that rig (see [Slot Rig Conversion](SlotRigConversion.md)). When a slot fits no rig, or the slots fit more than one, nothing is added.
- The recipe's own races stay.
- A recipe that lists no race is for any race and is left alone, and so is one that lists a UMA 2 race already or any other race the library has.
- This is always done; it does not depend on **Add the UMA 3 race** (which still decides whether the UMA 3 race is added too).
- The recipe's hides name the Human 2 pack's body slots (`F_Base2_Feet`), which neither the UMA 2 race nor the athletic race has. Each one is matched by its last word to the body slot that ends with the same word, first on the UMA 2 race, then on each race of the recipe with a body of its own, and those slots are added to the hides: `F_Base2_Feet` adds `FemaleFeet` and `F_Base 2.0_Athletic_Feet`, `HumanMale2_Feet` adds `MaleFeet` and `M_Athletic_Feet`. A word that ends no body slot, or more than one, adds nothing. The recipe's own hides stay. The mesh hides for the UMA 3 race then go by the added UMA 2 names.
- The row shows the races after a plus and the added hides (`hides +FemaleFeet, +F_Base 2.0_Athletic_Feet`); select the recipe to read why on the **Recipe Detail** tab. **Test** shows the recipe with them, so it is worn on the UMA 2, Human 2 and UMA 3 avatars before you process.
- The athletic races' own recipes (in `UMA2/Human20`) are built on the UMA 2 rigs too, so a scan of that folder offers the same for them. Process only the ones you want on the other bodies.
- Once processed, the recipe lists a UMA 2 race, so this is not done again.

### Warnings about the replacing race

A recipe can get its UMA 3 race and still not work on it. Two things are checked for every race that replaces one of the recipe's races, and shown with a yellow **!** on the row and in a box on the **Recipe Detail** tab:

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

Each avatar is listed with its race. Click its name to show it in the Hierarchy and frame it in the Scene view (the selection is not changed); the cross next to it takes it off the list and gives it its own wardrobe back. An avatar that is switched off is not added, as it cannot be built.

An avatar whose race fits UMA 2 clothes through a Legacy Rig (the UMA 3 races) has two more buttons:

- **Rig** opens the race's Legacy Rig Profile in the Rig Profile Editor (see `SlotRigConversion.md`) with the avatar as its **Character**: the editor's preview wears the UMA 2 clothes that are being tested on the avatar, and it follows them: test or remove a piece here and the preview is dressed again within a second. The button is not shown when the race has no profile.
- **↻** builds that avatar again with the tested recipes, its UMA 2 clothes converted afresh. A character keeps the conversion it was built with, so press it after changing the profile to see the change on the avatar.

Press **Test** on a recipe row (or **Test on avatars** on the **Recipe Detail** tab). The recipe is built in memory as **Process** will write it and worn by every test avatar whose race can wear it, on top of that avatar's own default wardrobe. Nothing is saved, and the avatars' settings are not changed.

- The status line says which avatars wear the recipe and which do not, with the reason: another race, no such wardrobe slot on the race, or no UMA generator in the scene.
- Recipes you tested before stay on, so you can dress the avatars piece by piece. On one avatar, a recipe in the same wardrobe slot replaces the earlier one. A male and a female piece for the same wardrobe slot can be tested together: each avatar wears the one for its race.
- While a recipe is on an avatar its **Test** button reads **Remove**. Pressing it takes that recipe off and rebuilds the avatars with the others still on. A recipe that was replaced on every avatar that could wear it is off too, and its button reads **Test** again.
- An avatar you add while recipes are being tested gets them at once.
- After changing a tested recipe, press **Update test** on the **Recipe Detail** tab to rebuild the avatars with it as it is now.
- A tested recipe that you remove from the list, or merge into another, comes off the avatars.
- **Test all** on a set row first takes off every recipe that was tested before, then puts every recipe of the set on the avatars and builds them once (see [Sets](#sets)), so the avatars wear that set and nothing else. **Test all on avatars** on the **Recipe Detail** tab and in the right-click menu does the same. To add to what is on, use the **Test** button of a single recipe. A saved recipe is put on after the recipes that are only planned (made for a slot that had no recipe), so it is not replaced by one of those. Where two recipes of the set have the same wardrobe slot on an avatar, the one further down the list has it. **Remove all** on the set row takes the set's recipes off again and leaves other tested recipes on.
- **Remove all** above the list takes every tested recipe off at once, as **Restore avatars** next to the avatars does. Closing the window does the same. The list itself is not changed.
- A tested recipe is shown with its new UMA Material when one is set. For that, the overlays of the tested recipes carry the new material in memory while they are on an avatar. The overlay assets are not saved with it, and they get their own material back when the recipe comes off, on **Restore avatars** and when the window closes. Changing either **UMA Material** field rebuilds the avatars.
- After **Test all**, the status line only says what went wrong: how many recipes were left out because they have no wardrobe slot yet or because no test avatar can wear them, and an avatar that could not be built. When all went well it stays empty. **View test notes**, beside the status line, opens a list with a row for each recipe of the set: the recipe, its result, its wardrobe slot and a note. The results are **Worn** (with the avatars it is on), **Not shown** (with the recipe that has its wardrobe slot) and **Not tested** (with the reason); the problems are at the top, and **Hide worn** leaves the worn recipes out. The line above the rows says how many recipes are on which avatars, and which wardrobe slots are suppressed with Underwear. The button is there until **Remove all** above the list takes the recipes off again.
- With one test avatar, the status line says in full why a recipe cannot be tested: it has no wardrobe slot yet, the avatar's race has no such wardrobe slot, or the avatar's race is not one of the recipe's compatible races.
- If one avatar cannot be built (an error from one of its own components, for example), the status line names it and the error is in the Console. The other avatars are still built.
- A character can only be built from slots and overlays that are in the Global Library. If some are not, the window asks before it adds them.
- The test avatars belong to the scene, so the list is not kept when the window is closed. An avatar that is deleted, or whose scene is closed, drops off the list.

### Test colours

Many older overlays are grey and meant to be tinted, so an untinted test looks colourless. Each overlay has a small colour square, on its row in the list and next to it on the **Recipe Detail** tab. Click it and pick one of fourteen earthy tones: seven greens (Pine, Forest, Fern, Moss, Olive, Sage, Lichen) and seven browns (Dark Brown, Umber, Chestnut, Rust, Saddle, Tan, Sand). **No colour** clears it.

- Every overlay in the stack can have a colour. The top overlay (normally the second one, the `Color` overlay) is merged onto the bottom one by its alpha channel: where it is opaque the piece has the top overlay's colour, and where it is transparent the bottom overlay shows, with its own colour if you gave it one.
- The colour tints that overlay on that slot when the recipe is tested. If the recipe is on the avatar already, the avatar is rebuilt at once.
- Test colours are for looking only. **Process** does not write them: the saved recipes keep their overlays untinted, ready for the colours you set in the recipe editor.
- How much of a piece takes the colour is up to the overlay's alpha. In many older packs the alpha of the `Color` overlay marks the cloth that is meant to be tinted: all of a belt, the blouse but not the knitted vest of a top, only the stitching of a shoe. Each overlay above the base says on its row how much of the slot it covers.
- **covers nothing** means the overlay is transparent over the whole slot (measured at the slot's own UVs), so the bottom overlay shows through everywhere and a colour on the top one has nothing to colour. The window says so when you pick one. A colour on the bottom overlay still shows.
- A test colour moves with its overlay when you drag it to another slot.

> Note: wearing a UMA 2 slot for the first time lets UMA update that slot asset's cached data, which marks the slot as changed. It is saved with your next project save. This happens whenever such a slot is built into a character, not only here.

## Process

**Process** writes one `UMAWardrobeRecipe` asset per new recipe in the list to the **Save recipes to** folder (by default a `Recipes` folder inside the content folder; it is created when needed). Recipes that were read from the folder are updated where they are.

**Process all below** writes only the recipes under the selected row: every recipe of a selected set (with the sets inside it), or the selected recipes themselves. Use it to work through a large folder one set at a time: fix a set, process it, go on to the next. It asks the same questions as Process, about those recipes only. The other recipes are left exactly as they are, with what you changed on them still waiting, and the Cleanup dialog is not shown (Cleanup looks at the whole folder, so it comes with a Process of the whole list).

- If recipes are not complete (no wardrobe slot, a slot without an overlay, overlays with different UMA Materials on one slot, an overlay that does not fit the new UMA Material), you are asked whether to create all of them anyway, skip those, or cancel. A recipe with the wardrobe slot `None` can be created, but an avatar will not wear it until you choose one.
- When a UMA Material is set, you are shown the overlay assets that get it and asked to confirm. A recipe that is skipped keeps the material it has. See [UMA Material](#uma-material).
- A new recipe whose file already exists is updated in place after you confirm: its slots, overlays, wardrobe slot, races and display name are replaced, and everything else on it (hides, mesh hide assets, thumbnails) is kept. Its GUID does not change, so references to it stay valid.
- A recipe that was read from the folder is written only when you changed it, and only as far as you changed it. See [A folder that already has recipes](#a-folder-that-already-has-recipes).
- With **Add the UMA 3 race** on, a recipe for a UMA 2 race gets the UMA 3 race that replaces it. That counts as a change, so such a recipe is written. See [The UMA 3 race](#the-uma-3-race).
- With **Remove retired races** on, a recipe that lists a UMA 2 race and its retired `...DCS` name loses the retired name. See [Retired races](#retired-races).
- A recipe that only races missing from the Global Library, or races with a body of their own, can wear gets the UMA 2 race its slots were built for, and the matching body slots in its hides. See [Races only their own body can wear](#races-only-their-own-body-can-wear).
- With **Mesh hides for hidden slots** on, a recipe that hides UMA 2 body slots gets the Mesh Hide Assets made for them. That counts as a change, so such a recipe is written. See [Mesh hides for hidden slots](#mesh-hides-for-hidden-slots).
- A recipe that suppresses **Underwear** and neither underlayer also gets **TopUnderlayer** and **BottomUnderlayer** suppressed, and is written. A recipe that suppresses one of the two already (a top with **TopUnderlayer**, as **Add suppresses** sets it) is left as it is. See [Suppressed underwear](#suppressed-underwear).
- With **Add to Global Library** on, the recipes are added to the Global Library, together with any of their slots and overlays that are not in it yet. Only those items are written to the library. A UMA 2 recipe that is new to the library is brought to the UMA 3 races there. That adds the UMA 3 race and the mesh hides to it and takes the retired race off even when the options above are off (and suppresses the underlayers, as above); the list then shows that race too.
- Each recipe and each overlay is saved on its own. Other unsaved assets in the project are not written.

The status line then says how many recipes were created, updated and left unchanged, on how many overlays the UMA Material was set, how many recipes got the race their slots were built for, how many got the UMA 3 race, how many lost a retired race, how many mesh hides were added, and on how many recipes the underlayers were suppressed.

The window stays open after processing. Change something and press **Process** again to update the same assets; a recipe you renamed in between has its asset renamed. **Cancel** (**Close** after processing) closes the window.

### The processed recipes

When Process is done, the **Processed Recipes** window lists every recipe it handled, with whether it was created, updated or left unchanged, its wardrobe slot and its folder. Use it to go through them one by one:

- **Ping** shows the recipe in the Project window and selects it.
- **Edit** selects the recipe in the Content Doctor, scrolls to it and puts it on the test avatars that can wear it, so the **Recipe Detail** tab is ready for its overlays and mesh hides.
- The tick marks a recipe as done. **Hide done** leaves only the ones still to do, and the text field shows only the recipes with that text in their name or folder.

Processing again fills the list anew; recipes you ticked stay ticked. **Processed recipes**, next to **Process**, brings the list back after you closed it, with its ticks.

## Cleanup

Older content packs carry files that UMA does not need. With **Cleanup unnecessary files** on (it is on by default), **Process** looks for them in the folder and its subfolders and shows them in the **Cleanup** dialog:

- **Skinned prefabs** next to a slot: a prefab that holds only a SkinnedMeshRenderer and its bones, which old Slot Builders saved beside each slot (usually named `<slot>_Skinned`).
- **Mesh copies** next to a slot: a mesh saved as its own `.asset` file (often `..._Mod`), the mesh of that prefab.
- **Saved characters in Generated folders**: whole-character recipes in a subfolder named `Generated` that holds nothing else.

A slot does not use any of them: its mesh is stored in the slot itself. A folder named `Generated` that holds anything besides character recipes, such as a wardrobe recipe or a texture, is left out, and so are UMA's own `Generated` folders outside the scanned folder.

Each file has a checkbox, ticked by default. Before the dialog opens, every other asset in the project is checked for references to these files (a progress bar shows it; **Cancel** skips the cleanup). A file that a scene, prefab or other asset still uses is listed but not ticked, with what uses it next to it, and so is a recipe that is in the Global Library. A mesh copy whose skinned prefab stays, stays too. Click a file's name to show it in the Project window. **Select all** and **Select none** tick or untick the whole list.

**Delete selected files** moves the ticked files to the trash (the Recycle Bin on Windows), and then each `Generated` folder that is left empty. The deleted files leave the list, and the Console lists each of them. **Close** closes the dialog without deleting anything else.

Content folders are often not under version control, so the trash is the only way to get a deleted file back.

## What the window remembers

The window keeps its settings between sessions, for each project:

- **Add to Global Library**, **Add the UMA 3 race**, **Remove retired races**, **Mesh hides for hidden slots** and **Cleanup unnecessary files**.
- The race pairs you added. A pair with only one race chosen is not kept.
- The **UMA Material** at the top.
- The **Folder**, and the **Save recipes to** folder you chose for it. Opening the window from the menu scans that folder again. Opening it from a folder's right-click menu scans the folder you clicked.
- Which of the two tabs, **Recipes** or **Recipe Detail**, is shown.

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
- The Content Doctor does not change slot assets, and on an overlay asset it changes only the UMA Material. An overlay without textures, or with fewer textures than its UMA Material has channels, has to be repaired first (see [Examine Overlays](ExamineOverlays.md)).
- When a folder has recipes, the scan shows those only. It does not also plan recipes for the slots they leave out; use **Recipes for all** above the **Not used** list for that.
- Changing the slots of a saved recipe reads it through the Global Library. A slot or overlay of that recipe that is not in the library is written new, without the colours the recipe had for it.
- The mesh hides made here are a starting point, as any generated hide is. Check them on a test avatar, repair one in the mesh hide editor and tick its **Locked** box to keep it through an update.
- Only the retired name `<race>DCS` is taken off a recipe. To take off other races, select the recipes and edit **Compatible races**.
