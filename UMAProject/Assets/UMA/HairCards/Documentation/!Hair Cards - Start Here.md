# Hair Cards - Start Here

This page is the short route from a bare head to textured, game-ready hair. Each section is a task list. The longer reference pages are linked at the end.

Button names are in **bold** exactly as they appear on screen.

## 1. Build a hairstyle in one step

You need a groom with painted growth. Everything else is made for you.

1. Select a head or body mesh, or a generated UMA character, and choose **UMA > Hair Cards > Open Hair Card Stage**.
2. In the **Groom Outliner**, click the **Growth** step. Pick **Paint Growth** in the Scene toolbar and paint where hair should grow. Press **M** to paint both sides at once.
3. Select **Generate Hair** in the outliner. The **New hairstyle** box is at the top of **Hair Properties**.
4. Choose a **Style**: Straight, Wavy or Curly.
5. Set **Length (cm)**. Under 12 cm builds a short cut with shorter, narrower cards.
6. Click **Build Hairstyle...** and confirm.

![Three hairstyles from the New hairstyle box](Images/NewHairstyle.png)

*From the left: Straight at 32 cm, Wavy at 20 cm, Straight at 7 cm. Each is one click.*

What it does:

| Step | Result |
|---|---|
| Guides | About 100 guides are scattered over the painted growth and draped over the head at the chosen length. Front hair is tucked round the sides so the face stays clear. |
| Cards | The **Layered Cards** preset is applied in the chosen style: a few hundred wide cards in layers. |
| Textures | A group with no atlas gets the matching strand library (Straight, Wavy or Curly). An existing atlas is kept. |

Everything it makes is ordinary groom data. Comb the guides, change the layers, or swap the textures afterwards.

> Note: **Replace existing guides** is off by default. With it off, your guides are kept and only the cards are rebuilt, so **Length (cm)** has no effect.

## 2. Layered cards

Game hair is usually a few hundred wide cards in layers, not thousands of thin strips. **Layered Cards...** under **Generate Hair > Presets** sets that up. It opens a menu with **Straight**, **Wavy** and **Curly**.

![Layered Cards in three styles](Images/LayeredStyles.png)

*The same 437 cards as Straight, Wavy and Curly.*

| Style | What changes | Triangles in the picture |
|---|---|---|
| Straight | Flat cards with straight strand strips | about 17,000 |
| Wavy | A **Waves** modifier on the clumps and a smaller one on the cards | about 18,500 |
| Curly | A **Curls** modifier on the clumps, a wave on the cards, narrower cards | about 37,000 |

The waves are ordinary modifiers. Select one under **Generate Hair** and change its **Amount** to make the waves larger or smaller.

> Tip: Layered Cards suits hair that lies on the head or hangs. For an afro, where the hair stands straight out from the scalp, use **Curly Volume...** instead.

### Card layers

Select **Hair Cards > Geometry & Vertex Colors** and scroll to **Card layers**. Each layer is a share of the group's cards with its own look:

| Control | What it does |
|---|---|
| **Share** | How many of the group's cards use this layer |
| **Width x** | Multiplies the card width |
| **Lift (mm)** | Moves the cards outward from the head. Roots stay on the scalp. |
| **Strip tag** | Uses only UV sets with this tag: `dense`, `medium` or `wispy` |

The usual set is a wide, dense **Base** on the scalp, thinner **Break-up** cards above it, and narrow **Flyaway** cards on top. **Use ... defaults** fills in the set for the group's role.

**Volume normal blend**, in the same section, bends the card normals toward the head shape. At about 0.85 the highlights run across the whole head and the cards stop reading as separate strips.

## 3. Strand textures

The strand library has three atlases: Straight, Wavy and Curly. Each has six strips.

![The Straight and Curly strand strips](Images/StrandStrips.png)

*Dense base, Medium, Wispy, Flyaway, and the two short strips, for Straight (left) and Curly (right).*

To put library strands on a group that already has an atlas:

1. Select the group's **Materials & UVs** item in the outliner.
2. Under **Strand textures**, click **Bake Straight...**, **Bake Wavy...** or **Bake Curly...**.
3. Confirm. Five textures and a recipe are written next to the groom, and the group uses the new strips.

To change the strands:

1. Click **Edit strand recipe**. The recipe opens in the Inspector with a live preview.
2. Change a strip: **Strand Count**, **Clumping**, **Frizz**, **Wave Amplitude**, **Tip Coverage** and so on.
3. Click **Bake Atlas**. The atlas and its UV sets are updated in place.

A bake writes albedo with alpha, a normal map, ambient occlusion, a root and strand ID map, and a flow map. The hair material's **Strand maps** group sets how strongly the last two are used.

## 4. Mirror while you groom

Press **M**, or click **Mirror X** in the Scene toolbar, to mirror the active tool.

| Tool | Mirrors |
|---|---|
| Paint Growth, Cut | Yes, as before |
| Comb, Grab, Smooth, Length, Width, Clump, Part, Freeze, Erase | Yes |
| Place Guide, Draw Guide | No |

A dimmed second ring shows where the mirrored brush lands. One **Undo** restores both sides.

## 5. Simple and Advanced mode

The stage opens in **Simple** mode. It shows the tools and settings needed to get from painted growth to baked hair. Switch with **Simple | Advanced** in the Scene toolbar.

| | Simple | Advanced |
|---|---|---|
| Scene tools | Select, Paint Growth, Comb, Grab, Smooth, Length, Cut, Erase, Cards | All tools |
| Modifiers you can add | Length, Gravity, Wave, Curl, Noise, Clump, Smooth, Lift, Ringlets | All modifiers |
| Helpers, constraints, Grid Panel, Braid and Bun groups | Hidden unless the groom has them | Shown |
| Fine-tuning sections | Hidden unless in use | Shown |

Nothing that a groom already uses is hidden. A grey **More in Advanced mode** label marks where something was left out.

## 6. Fix or add single cards

The **Cards** tool edits one card at a time without touching the guides. Edits sit on top of generation, so they can be reset.

1. Go to the **Cards** step and pick the **Cards** tool in the Scene toolbar.
2. Click a card. It is outlined, and three handles appear at one third, two thirds and the tip.
3. Drag a handle to reshape the card. The root stays on the scalp.
4. Use the **Edit Cards** panel in Hair Properties for the rest:

| Control | What it does |
|---|---|
| **Hide card** | Removes the card from the hair. **Show hidden cards** draws hidden cards as faint lines so you can select and restore them. |
| **Width x**, **Twist**, **Lift (mm)** | Change this card only |
| **UV strip** | Pins one UV set to this card. **Automatic** returns it to the normal choice. |
| **Reset shape**, **Reset this card** | Undo the handle drags, or every edit on the card |
| **Duplicate** | Adds a copy 4 mm to the side and selects it |
| **Fill between** | With two cards selected (Shift-click the second), adds 1 to 8 cards between them |
| **Delete card** | Removes a card you added |

Press **Esc** to clear the selection.

> Note: An edit belongs to one generated card. Changing the card count, seed, spacing or painted density renumbers the cards. An edit then looks for a card whose root is within 2 mm of its old one; if there is none, the edit is kept but not applied and is counted as orphaned. **Remove orphaned edits** deletes those. Applying a preset orphans the group's edits.

## 7. Check the look under different lights

Choose **UMA > Hair Cards > Hair Look Preview**, or click **Look** in **Hair Preview & Settings**.

![The five lighting presets](Images/LookPresets.png)

*Studio, Outdoor sun, Backlit, Overcast and Night.*

1. Pick a lighting preset in the toolbar.
2. Drag to orbit and scroll to zoom. **Front**, **Three-quarter**, **Side** and **Back** jump to a view.
3. Turn on **Turntable** to rotate the head. **Rotate lights** turns the lights round the head.

The window shows the groom that is open in the stage and updates when the groom changes. It shows card, vertex and triangle counts under the picture.

> Note: The preview uses a plain skin material, so scalp shading is not shown. Gaps between cards look more obvious here than on a finished character.

## Where to go next

| Page | Use it for |
|---|---|
| [Quick Start](Hair%20Cards%20-%20Quick%20Start.md) | The full outliner workflow and every window |
| [README](README.md) | Reference: authoring model, growth painting, flow splines, bake outputs, shortcuts |
| [Swept Clumps guide](SweptClumpsGuide.md) | Thin swept strands, the hair material, scalp shading |
| [Curly Volume guide](CurlyVolumeGuide.md) | Ringlets and afros |
| [Short Hair Part guide](ShortHairPartGuide.md) | Short cuts with a part |
| [Braided Bun guide](BraidedBunGuide.md) | Buns and braids |
