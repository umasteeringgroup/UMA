# Weight Touchup

Weight Touchup lets you fix how a piece of a character bends, by painting on the character itself. Use it when clothing pinches or stretches at a joint, when a seam opens as a limb moves, or when weights that were copied from another mesh need a little work in one place.

You do not need to be a rigger to use it. This page starts with what weights are, walks through one complete fix with pictures, and ends with a reference for every control.

## Weights in One Minute

A character's mesh is moved by bones. Every vertex of the mesh has a short list of bones it follows, and a **weight** for each one that says how strongly. A vertex with weight 1 on the thigh bone moves exactly with the thigh. A vertex with 0.5 on the thigh and 0.5 on the hip goes halfway between the two.

A joint bends well when the weights change gradually across it. Most problems are one of these:

| What you see | What is usually wrong |
|---|---|
| A sharp crease or a pinch at a joint | The weights change too suddenly from one bone to the next. |
| Part of a garment stays behind, or pokes through | Those vertices follow the wrong bone, or follow the right one too weakly. |
| A hole opens between two pieces | The vertices on each side of the seam have different weights. |
| A stray spike when a limb moves | A few vertices have a little weight on a bone far away. |

Weight Touchup shows weights as colours, so you can see them. You pick one bone, and the mesh is coloured by how strongly each part follows that bone: **red** follows it fully, **yellow** and **green** partly, **blue** not at all.

Two things to know before you start:

- A vertex's weights always add up to 1. When you paint more of one bone, the other bones on that vertex give some up. The tool does this for you.
- The tool changes the **slot** itself, the mesh asset that the garment or body part is made of. Every character that wears that slot gets the fix. Work under source control, so a saved slot can be brought back.

## What You Need

- A scene with a built `DynamicCharacterAvatar` that wears the piece you want to fix.
- Nothing else. The character does not have to be posed first; the tool has its own Pose mode.

## Walkthrough: Fix Shorts That Crease When the Leg Lifts

This walkthrough fixes a pair of shorts on the standard male character. The shorts fold sharply at the back of the leg when the thigh lifts. Any garment and any joint work the same way.

### Step 1: Open Touchup Weights

1. Select the character in the Hierarchy.
2. In the Dynamic Character Avatar inspector, find the **Editing tools** section, just below **Character & race**.
3. Click **Touchup Weights**.

The Scene view now shows the character alone, with the **Weight Touchup** panel on the left. A second window, **Touchup Weights**, opens beside it with the lists and the numbers.

![The Weight Touchup panel in the Scene view, with the shorts coloured by one bone's weight](Images/WeightTouchup/TouchupOverview.png)

In the picture the shorts are the slot being worked on. They are red where they follow the chosen bone (the right thigh) fully, blue where they do not follow it, and the narrow band of other colours is where the thigh hands over to the hips. The green ring is the brush.

### Step 2: Choose the Slot and the Bone

1. In the **Touchup Weights** window, choose the piece to fix in the **Slot** list. Only that slot can be changed, so you cannot damage the body by accident while working on the shorts.
2. Choose **Paint** in the bar at the top of the panel.
3. Choose the bone in the **Bone** dropdown. The bones the slot already follows are listed first.

If you do not know the bone's name, hold **Ctrl+Shift** and click the mesh where the problem is. The tool picks the bone that part follows most.

A slot that is blue all over means the chosen bone has no weight on it. Choose another bone.

### Step 3: Bend the Joint

A weight problem only shows when the joint bends, so bend it.

1. Choose **Pose** in the bar at the top of the panel. The skeleton is drawn over the character.
2. Click the bone to turn, here the right upper leg. It turns orange and rotation rings appear at its joint.
3. Drag a ring, or use the **Turn X**, **Turn Y** and **Turn Z** sliders.

![Pose mode with the right upper leg lifted by 60 degrees](Images/WeightTouchup/TouchupPose.png)

The pose is only there to help you judge the weights. It is not saved, and the character gets its own pose back when you close the tool.

### Step 4: Look at the Weights in the Pose

Choose **Paint** again. The pose stays. Make sure **Weight Colors** is ticked in the **Display** section.

![The lifted leg with weight colours on, and the brush on the shorts](Images/WeightTouchup/TouchupWeightColors.png)

Now look at where the colours change. A wide, soft band from red to blue bends gently. A narrow band, or red touching blue directly, makes a crease. Here the band at the back of the leg is narrow, and that is where the shorts fold.

Untick **Weight Colors** at any time to see the garment with its own material. Switch between the two views often: the colours show you the cause, the material shows you the result.

### Step 5: Smooth the Blend

For a crease, smoothing is almost always the right first tool.

1. Choose **Smooth** in the row of operations.
2. Set **Radius (mm)** so the brush is a little wider than the band you want to soften. **[** and **]** make the brush smaller and larger.
3. Drag along the band. The mesh moves as you paint, because the tool skins the character again with the new weights.
4. Release the mouse button and drag again to smooth more. One stroke never does more than **Strength**, however long you scrub.

![Smoothing the band at the back of the leg; the bottom of the panel shows the changes that are not saved](Images/WeightTouchup/TouchupSmooth.png)

The picture below shows the same place before and after three Smooth strokes. The band from red to blue is wider and its edge is softer.

![The weight band before (left) and after (right) smoothing](Images/WeightTouchup/TouchupBeforeAfter.png)

You do not have to choose Smooth to smooth. Hold **Shift** while dragging with any other operation and that stroke smooths.

### Step 6: Give More or Less to the Bone

When part of the garment follows the wrong bone, smoothing is not enough. Paint the bone on or off instead.

- **Add** makes the part under the brush follow the chosen bone more. Use it when cloth stays behind as the limb moves.
- **Remove** makes it follow the bone less. Use it when cloth is dragged along by a limb it should not follow.
- Hold **Ctrl** while dragging to do the opposite for one stroke, without changing the operation. The brush turns red.

Add and Remove start with a low **Strength** (0.1) on purpose. Several light strokes are easier to control than one strong one. Finish with a Smooth stroke over the edge of what you painted.

Every stroke is one Undo step. **Ctrl+Z** takes back the last one.

### Step 7: Check Other Angles

A blend that is good at one angle can be wrong at another.

1. Choose **Pose**, click the same bone, and turn it the other way, and to the side.
2. Choose **Paint** and correct what you see.
3. When you are done with the pose, click **Reset Pose**.

### Step 8: Exact Weights for a Few Vertices

Sometimes a handful of vertices need exactly the same weights, for example a row along a hem, or one stray vertex. Use **Select** for that.

1. Choose **Select** in the bar at the top of the panel.
2. Drag the circle over the vertices. Hold **Shift** to add more, **Ctrl** to take some away. Selected vertices are marked with red dots.
3. In the **Touchup Weights** window, the **Weights of the Selected Vertices** panel shows the weights of the first vertex you selected. Move the sliders, take a bone off with its minus button, or add the bone chosen in the **Bones** list with the **Add** button.
4. The character shows the result at once. Click **Apply to N Vertices** to keep it, or **Discard** to drop it.

![Select mode with a patch of vertices selected on the shorts](Images/WeightTouchup/TouchupSelect.png)

![The Touchup Weights window: the Bones list with one bone locked, and the weights of the selected vertices](Images/WeightTouchup/TouchupWeightsWindow.png)

Every selected vertex gets the same set of weights. To soften a selected patch instead, use **Smooth Vertex Weights** in the panel's **Smooth the Selection** section.

The lock in front of a bone in the **Bones** list protects that bone's weights from the brushes. Lock a bone when its weights are right and you are working on the bone next to it.

### Step 9: Do the Other Side

For a symmetric garment, tick **Mirror Left/Right** in the **Brush** section before you paint. Each stroke then also paints the other side, with the bone of the same name on that side: a stroke for the right thigh on the right leg paints the left thigh on the left leg. A second, dimmer ring shows where.

### Step 10: Save

The bottom of the panel always shows how many vertices have changes that are not saved.

- Click **Save** to write the weights to the slot. Until then nothing has been changed on disk.
- Click **Revert** to throw the changes away and go back to the slot as it was last saved.

Then click **Close Vertex Editor** at the top of the Scene view. If you forgot to save, the tool asks.

After saving, look at the character in motion: play the animation the problem showed in, and check a standing pose as well.

## Tips for Good Results

- Bend first, then paint. Do not judge weights on a character standing straight.
- Smooth before anything else. Most creases need nothing more.
- Use light strokes and look after each one. Undo is one stroke at a time.
- Keep the brush a little wider than the area you are fixing.
- Lock the bones that are already right before working on the ones beside them.
- Leave **Auto-mask Connected** on. It protects the vertices where the slot meets another slot, so the seam between them stays closed.
- Check the joint bent both ways, and from more than one side, before you save.
- When a whole garment is weighted badly, do not paint it by hand. Use **Copy Weights from the Body...** first, then touch up what is left.

The rest of this page describes every control.

## Where the Controls Are

Touchup Weights has two parts.

The **Weight Touchup** panel in the Scene view is where you work with the mouse. From top to bottom it has:

- The mode bar: **Select**, **Paint** and **Pose**.
- The **Slot** being weighted.
- The settings of the mode, in sections you can fold away: **Brush** and **Masks** for Paint, **Brush** and **Smooth the Selection** for Select, the bone controls for Pose.
- **Display**: Weight Colors, Show Bones, Handle Size, Live Update.
- **Frame Slot**, which moves the Scene camera to show the whole slot, and **Weights Window**, which shows the Touchup Weights window again when it was closed or is behind another window.
- At the bottom, always in the same place: a line that says what just happened (or what the mode does), how many vertices have changes that are not saved, and **Save** and **Revert**.

The **Touchup Weights** window has the things that need room: the **Slot** list, the **Bones** list with its locks, the selected vertices' weights as numbers, **Copy Weights from the Body...**, and **Save Weights**, **Revert** and **Close Touchup Weights**. **How this works**, at the top, opens a short summary of the steps; it stays closed once you close it.

You can paint with the window closed. The Scene view panel has everything Paint mode needs.

## Choose a Slot and Bone

The **Touchup Weights** window lists the character's visible slots with editable mesh data. Choose one **Slot** before selecting or painting vertices. Only that slot is changed. The list is greyed out while the slot has changes that are not saved, or numbers that are not applied: save or revert first.

The **Bones** list chooses the bone that Paint mode paints and that numeric editing adds.

- The bones the slot has weight on come first, in bold. The other bones of the character follow under **No weight on this slot**. Painting one of those with **Replace** or **Add** binds it to the slot.
- **Weighted Only** lists just the bones the slot has weight on, and the bone being painted. The setting is remembered.
- **Search** filters the list by name.
- The lock in front of each bone locks it (see **Locked Bones** below). **Unlock All** unlocks every bone.
- While vertices are selected, each bone the first selected vertex is weighted to shows that weight beside its name.

In Paint mode the **Bone** dropdown in the Scene view panel chooses from the same list, and **Ctrl+Shift+click** in the Scene view picks the bone under the pointer: the bone with the most weight on the vertex you click, or a drawn bone when **Show Bones** is on.

With **Weight Colors** on, the slot is coloured by the selected bone's weight: blue for none, through green and yellow, to red for full weight. The bar above the Bones list, and under **Weight Colors** in the panel, shows the scale.

## Vertices at the Same Position

A mesh splits one point of its surface into several vertices wherever UVs, normals, or materials change. Those copies sit at the same position and carry the same weights. If only one of them were painted, the surface would tear open along the split as soon as a bone moved.

Touchup Weights therefore treats the vertices of the slot that are at the same position (within 0.1 mm) and have the same weights as a single vertex:

- Selecting one of them selects all of them.
- Painting or smoothing one gives all of them the same result, also the copies that face away from the camera or are hidden.
- Smoothing uses the connected vertices of every copy, so a seam smooths across both of its sides.

Vertices at the same position with different weights are left separate. They were weighted apart on purpose, as on two layers of cloth that lie on each other.

## Paint Mode

Choose **Paint** in the mode bar, choose the **Bone**, choose an operation, and drag over the slot.

| Operation | Result | Brush colour |
|---|---|---|
| **Replace** | Moves the bone's weight towards **Weight**. The other bones share what is left. | Blue |
| **Add** | Raises the bone's weight. The other bones give it up. | Green |
| **Remove** | Lowers the bone's weight. The other bones take it over. A vertex that has no other bone keeps its weight. | Red |
| **Smooth** | Moves weights towards the average of the connected vertices. **Selected Bone Only** smooths just the bone being painted; off, all bones are smoothed together. | Yellow |
| **Smear** | Drags the bone's weight along the stroke. | Violet |

The line under the operations says what the chosen one does.

### Brush settings

- **Weight** (Replace only) is the weight Replace paints towards. 1 gives the vertex wholly to the bone; 0 takes the bone off it.
- **Strength** is how much one stroke does at the middle of the brush. Each operation remembers its own Strength: Replace starts at 1, Add and Remove at 0.1, Smooth and Smear at 0.5.
- **Radius (mm)** is the size of the brush on the surface, in millimetres. It does not change when you zoom.
- **Falloff** is how the brush weakens from its middle to its edge: **Smooth**, **Linear**, **Sharp**, or **Constant** (full strength over the whole brush).

One stroke never does more than Strength, however long you scrub over the same place. With Add at 0.1, a stroke raises the weight by 0.1 at the middle of the brush and less towards the edge, and going over the same vertices again within the stroke adds nothing. Release the mouse button and stroke again to add more. Each stroke is one Undo step.

### Keys

| Key | What it does |
|---|---|
| **Ctrl** + drag | Inverts the operation for this stroke: Add removes, Remove adds, and Replace paints towards 0 (erases the bone). The brush turns red. |
| **Shift** + drag | Smooths for this stroke, whatever operation is chosen. |
| **Ctrl+Shift** + click | Picks the bone under the pointer as the bone to paint. |
| **[** and **]** | Make the brush smaller and larger. In Select mode they change the selection circle. |

Ctrl and Shift are read when the stroke starts. Letting go of them in the middle of a stroke does not change it.

The brush is drawn on the surface in the colour of what it will do. A small ring at the pointer means the pointer is not on the slot being weighted. **Alt** leaves the mouse to the Scene view camera, as everywhere in Unity.

### Mirror Left/Right

With **Mirror Left/Right** on, each stroke also paints the other side of the slot, with the bone of the same name on the other side: painting `LeftUpLeg` on the left thigh paints `RightUpLeg` on the right thigh. A bone with no left or right in its name (the spine, the head) is painted on both sides as itself. A dimmer ring shows where the other side is painted.

- The other side is found in the slot's own mesh, so it works in any pose. The line under the toggle names the bone on the other side and says how many of the slot's vertices have a vertex on the other side. A vertex without one is painted on its own side only.
- Bone names are matched by `Left`/`Right`, by `_L`/`_R`, `.L`/`.R`, ` L`/` R` at the end, and by `L_`/`R_` at the start.
- Smear is not mirrored.

### Constant Application

With **Smooth** selected, **Constant Application** keeps smoothing while the mouse button is held, also when the pointer does not move. The brush is applied again every **Every (ms)** milliseconds (100 by default), so the weights under it keep evening out, as with Constant Application on the sculpt brushes. Without it, one stroke smooths each vertex once. The whole press is one stroke and one Undo step, and the setting is remembered. The other paint operations are not affected.

### Masks

- **Selected Vertices Only** paints only the vertices selected in Select mode. When it is on and nothing is selected, the panel says so and the brush paints nothing.
- **Auto-mask Connected** protects the vertices that sit on a vertex of another visible slot, so a correction does not open the seam between two slots. The panel says how many vertices are protected.
- **Affect Hidden** also paints vertices hidden behind the surface you see. **Affect Backfacing** also paints vertices that face away from the camera. Both are off for a brush that only paints what you see.

### Locked Bones

A locked bone keeps its weight on every vertex. Painting or smoothing other bones then shares out only what the unlocked bones have. Lock a bone when its weights are right and you are working on its neighbours: lock the spine while blending a thigh into the hip, for example.

- Lock and unlock a bone with the lock in front of it in the **Bones** list, or with **Lock** beside the **Bone** dropdown in the Scene view panel.
- A locked bone cannot be painted. The panel tells you to unlock it.
- The **Masks** section says how many bones are locked and has **Unlock All**.
- Locks hold for the brushes and for **Smooth Vertex Weights**. Numbers typed in the Touchup Weights window and **Copy Weights from the Body** are not held back by locks.
- Locks are not saved. They are gone when Touchup Weights closes.

Every painted result is normalized: a vertex's weights always add up to 1.

## Select Mode

Choose **Select** to pick vertices, to edit their weights as numbers, to smooth them, or to use them as a paint mask.

- Drag the circle over the slot to replace the selection.
- Hold **Shift** while dragging to add vertices.
- Hold **Ctrl** while dragging to remove vertices.
- Click on empty space, or use **Clear Selection**, to select nothing.
- **Radius (pixels)** is the size of the circle on screen. **[** and **]** change it.
- **Select Obscured** also selects vertices hidden behind the visible surface. With it on, **Select Backfacing** also selects vertices that face away from the camera.

### Edit weights as numbers

The **Weights of the Selected Vertices** panel of the Touchup Weights window shows the weights of the first selected vertex, the **Reference Vertex**.

1. Change the sliders, take a bone off with its minus button, or add the bone chosen in the Bones list with **Add '\<bone\>'**. The character shows the result at once, on every selected vertex, as a preview.
2. **Total** shows what the weights add up to. **Normalize** scales them to 1; Apply does that as well.
3. Click **Apply to N Vertices** to keep the numbers, or **Discard** to drop them.

Every selected vertex gets the same set of weights. Applied numbers join the painted changes: they are one Undo step, **Revert** drops them, and they are written to the slot by **Save Weights**. They are not written to the slot by Apply.

While numbers are being previewed, the brush does not paint; apply or discard them first. Selecting other vertices drops numbers that were not applied, and the window says so.

Use this when a group of vertices should share exact weights. Select only one vertex when making an isolated correction.

### Smooth a selection

In the **Smooth the Selection** section, set **Amount (%)** and click **Smooth Vertex Weights** to move each selected vertex's weights towards the average of its connected vertices. **Auto-mask Connected** leaves vertices that sit on another slot's vertex as they are. Locked bones keep their weight. The result is an unsaved change like a brush stroke.

## Copy Weights from the Body

**Copy Weights from the Body** gives the slot new weights from the character's other slots in one step. Use it when clothing came from another rig, or when its weights were never good, before you touch up the details by hand. Click **Copy Weights from the Body...** under the Bones and Weights panels; it opens a window of its own, which closes with Touchup Weights. Make the window taller to see more slots: the **Copy From** list takes all the room the settings above it and the button below it do not use. The button is greyed out while numbers are waiting to be applied.

1. Choose the **Method**. **Robust Inpaint** suits most clothes; hover over a method to see when to use it. The methods are explained in [Copying Bone Weights to Clothes](WeightTransfer.md). **Auto** tries three methods in seven test poses and keeps the best. Simulated Fit needs the cloth simulation, so it is only in the Clothes Designer.
2. Under **Copy From**, untick any slot that should not give weights. For example, untick other clothes to copy from the body alone. **All** and **None** tick or untick the whole list. Every slot is ticked to start with; a slot you untick stays unticked the next time, on any character that has a slot of that name.
3. With **Selected Vertices Only**, only the selected vertices get new weights. The others keep theirs, and the copied weights are filled in to meet them, so there is no step at the edge of the selection.
4. Set **Match Distance**, **Match Angle**, **Max Bones** and **Mirror Left/Right** if needed.
5. Click **Copy Weights**.

The new weights are unsaved changes like painted ones. They show on the character at once, the whole copy is one Undo step, and **Revert** puts the slot's own weights back. Nothing is written to the slot until **Save Weights**. The copy is made in the character's own pose; bones you turned in Pose mode are put back for it and turned again afterwards. Under the button, the window then shows how each tried method scored in the test poses, and what the vertices got (copied, filled in, from the field), including any vertices that were deep inside the body. Touchup Weights shows the same summary beside its button.

The window remembers its method and settings, the unticked slots, and its size and place.

## Pose Mode and the Skeleton

Weights can only be judged in a pose that bends the joint in question. **Pose** turns the bones of the character you are editing, without leaving Touchup Weights.

1. Choose **Pose** in the mode bar. The skeleton is drawn over the character.
2. Click a bone in the Scene view. It turns orange, and rotation rings appear at its joint.
3. Drag a ring, or use the **Turn X**, **Turn Y**, and **Turn Z** sliders. They show how far the bone is turned from the character's own pose, about the bone's own axes.
4. Switch to **Select** or **Paint** and work on the weights. The pose stays.

- **Mirror Left/Right** turns the bone of the same name on the other side by the mirrored amount, for example both thighs at once. It is off unless you turn it on; the setting is remembered.
- **Pose Weight Bone** chooses the bone selected in the Touchup Weights window as the bone to turn. **Weight This Bone** does the opposite: it makes the bone you are turning the one that Paint mode works on.
- **Reset Bone** gives the chosen bone its own rotation back. **Reset Pose** does that for every turned bone, and is also offered in the other modes while a pose is active.

**Show Bones**, in the **Display** section, draws the skeleton in Select and Paint modes as well. The bone being weighted is cyan, the bone Pose mode turns is orange, and other turned bones are lighter orange. **Slot Bones Only** limits the drawing to the bones the current slot is weighted to and the bones above them; turn it off to see and pose every bone of the character.

The mesh is skinned again each time a bone turns, with the weights you are editing, so painted and previewed weights show their effect in the pose immediately.

The pose is a working aid only. It is not saved and it is not part of Undo. The character gets its own pose back when Touchup Weights closes or scripts reload. A rebuild of the character while Touchup Weights is open keeps the pose.

The same Pose tool is in the Vertex Editor, for sculpting and vertex painting on a bent character. See [Pose the Character](MeshModifiers.md#pose-the-character).

## Display

- **Weight Colors** colours the slot being weighted by the selected bone's weight, as Blender does: red is full weight, through yellow and green, to blue for none. It is on by default and the setting is remembered. Turn it off to see the slot with its own material while judging a deformation. A slot that is blue all over means the selected bone has no weight on it; choose another bone.
- **Show Bones** and **Slot Bones Only** draw the skeleton (see Pose above).
- **Handle Size** changes the size of the red dots on the selected vertices, not the edited area.
- **Live Update** works out the changed vertices' positions again every editor frame, so the mesh follows the brush during a stroke, and follows the bones when something else moves them. Without it, positions update when a stroke ends. It is slower on large slots.
- **Frame Slot** frames the active slot again.

Orbit or zoom with the normal Scene view navigation controls.

## Save or Revert

Painted strokes, smoothing, copied weights and applied numbers are all kept as unsaved changes. The bottom of the Scene view panel shows how many vertices have them (**N vertices not saved**, or **Everything is saved**), and the **Save Weights** button of the window shows the same count.

- **Save** in the panel and **Save Weights** in the window write the changes to the source `SlotDataAsset` and save the asset. They are greyed out when there is nothing to save, and while numbers are waiting to be applied.
- **Revert** puts back the weights as they were last saved, and drops numbers that were not applied. Undo brings reverted changes back.
- **Undo** steps back through strokes, smoothing, copies and applied numbers one at a time.

Closing Touchup Weights with unsaved changes asks whether to **Save** (or **Apply and Save**, when numbers were not applied yet), **Discard**, or **Cancel**. It asks the same when the Touchup Weights window was closed earlier.

After saving:

1. Rebuild the avatar if another view does not refresh automatically.
2. Test the corrected pose and neighbouring animation frames.
3. Test a neutral pose and the opposite extreme of the joint.
4. Check adjacent slots for gaps.
5. Test representative DNA extremes and LODs.

## Remembered Between Sessions

Touchup Weights opens at the size and place it had when it was last closed (when it was floating rather than docked), with the bone **Search** text you last used. When the character has the slot you last worked on, that slot is chosen again, and so is the bone you last weighted on it. Otherwise the first slot and its main bone are chosen.

The brush is remembered too: **Weight**, the **Strength** of each operation, **Radius**, **Falloff**, **Mirror Left/Right**, the masks, which sections of the panel are folded away, **Weighted Only**, and whether **How this works** is open. Locked bones and the pose are not remembered.

## Troubleshooting

### Touchup Weights cannot open

Build the selected `DynamicCharacterAvatar` first. Confirm that it has a generated skinned mesh and at least one visible slot with weighted mesh data.

### The wrong mesh is being edited

Check the **Slot** field in both the window and Scene view tool panel. Only the active slot accepts selections and brush strokes.

### The brush paints nothing

Read the line at the bottom of the Scene view panel; it says why. The usual causes:

- The bone is locked. Unlock it.
- **Selected Vertices Only** is on and nothing is selected.
- Numbers are being previewed in the Touchup Weights window. Apply or discard them.
- The pointer is not on the slot being weighted (the brush is a small ring at the pointer).
- **Auto-mask Connected** protects the vertices under the brush, at the edge where the slot meets another slot.
- Every other bone on the vertices is locked, so there is nothing to share out.

### Add or Remove seems weak

One stroke does at most **Strength**. Raise Strength, or release the mouse button and stroke again.

### Painting changes vertices behind the surface

Turn off **Affect Hidden** and **Affect Backfacing** in the **Masks** section.

### Mirror paints nothing on the other side

The line under **Mirror Left/Right** says how many vertices have a vertex on the other side. A slot that is not symmetric (a one-sided pauldron, an asymmetric hairstyle) has few or none, and is painted on one side only.

### A seam opens after painting

Undo or revert the stroke if it is not saved. Turn on **Auto-mask Connected**, use a smaller brush, and compare the border weights on both slots.

### Every selected vertex receives identical weights

This is expected for numeric editing. The first selected vertex supplies the values and Apply gives that complete set to all selected vertices. Use Paint mode or select one vertex at a time when weights should vary.

### The change affects other characters

Weight Touchup saves to the shared source `SlotDataAsset`. This is intentional. Duplicate the slot and update the relevant recipes first when the correction should apply only to a content variant.

See also [Copying Bone Weights to Clothes](WeightTransfer.md), [Content Creation](ContentCreation.md) and [SlotDataAsset](SlotDataAsset.md).
