# Clothes Designer: Fit Existing Slot

Fit Existing Slot moves clothing you already have onto a different body shape, keeping everything else about it: its vertex order, UVs, bone weights and blendshapes are not changed.

To turn modelled clothes into a pattern you can simulate and recut instead, use **From Clothes**: [Tutorial 5: Working from Existing Clothes](Clothes%20Designer%20-%20Tutorial%205%20-%20Working%20from%20Existing%20Clothes.md) covers both and says when to use which. All guides are listed in [Start Here](!Clothes%20Designer%20-%20Start%20Here.md).

## Steps

1. Select the clothing's slot or wardrobe recipe and choose **Editors > Plugins > Clothes Designer**. The clothing is put on a default body of a race that wears it.
2. Press **Bind to Body**. Every vertex remembers the body triangle under it, its place on it and its distance from it. Vertices more than 15 cm from the body keep their place.
3. Change the body in the Vertex Editor window under **Body Shape (DNA)**. The clothing follows straight away (drawn in blue over the body); **Refit to Current Body** does it again on request. A short relaxation removes kinks and keeps the clothing out of the body.
4. Save:
   - **Save as New Slot**: a copy of the slot, beside the original, with the refitted shape. Use it as clothing for that body shape.
   - **Save as Blendshape**: a copy of the slot with the refit as a blendshape named *Refit*, to dial in together with the matching DNA.
   - **Save and Sculpt**: after one question, saves as **Save as New Slot** does, then closes Fit Existing Slot and opens the Vertex Editor's **Sculpt** on a character of the race wearing the new slot (drawn with the overlay the clothing had), to touch it up by hand. Only the new slot can be edited. A slot baked by the Clothes Designer keeps its trims (zippers, stitching) for the Overlay Painter; the new slot gets them too, so **Publish and Paint** in Sculpt brings them along.

The original slot asset is never changed.

## Good to know

- Bind on the body the clothing was made for. Binding checks that the slot's mesh matches how it is worn, and says so if it does not (for example clothing converted from another rig).
- The refit follows the body's surface. Very loose parts, like a long skirt or a cape, keep their distance from the body rather than draping; use the pattern workflow for those (**From Clothes**, or a new pattern).
- Normals follow the change of shape, so authored normals keep their character.
