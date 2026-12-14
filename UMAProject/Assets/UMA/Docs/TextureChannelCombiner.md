# Texture Channel Combiner

A texture has four channels: red, green, blue and alpha. Each one is a greyscale picture of its own. The Texture Channel Combiner lets you choose what goes into each of the four, from up to four different textures, and saves the result as one new texture.

![Four greyscale maps packed into one texture](Images/TextureChannelCombiner/channel-packing.png)

Use it to:

- pack separate greyscale maps (metallic, occlusion, detail mask, smoothness) into one mask texture;
- give a colour texture the alpha of another texture;
- turn a roughness map into a smoothness map, or flip any other channel;
- fill a channel with one flat value;
- make a greyscale version of a colour texture.

Nothing you load is changed. The tool only reads your textures and writes a new file when you save.

## Quick start

1. Open **UMA > Textures > Texture Channel Combiner...**.
2. Drag a texture onto the box of each row you need: **R**, **G**, **B**, **A**.
3. On each row, click which part of that texture to use. For a greyscale map, leave it on **R**.
4. Look at the result on the right. Click **Red**, **Green**, **Blue** or **Alpha** to check one channel at a time.
5. Pick the **Output Texture Size** and the **Format**, then press **SAVE AS...**.

## The window

![The Texture Channel Combiner window with numbered parts](Images/TextureChannelCombiner/combiner-window.png)

| No. | Part | What it does |
| --- | --- | --- |
| 1 | **Input Texture** | The texture each row reads from. Drag one in, or click **Select**. |
| 2 | **Channel Source** | Which part of the input texture the row uses. |
| 3 | Preview buttons | Choose what the preview shows. |
| 4 | **Output Texture** preview | The texture that will be saved. |
| 5 | **Output Texture Size** | The size of the saved texture. |
| 6 | **Format**, **SAVE AS...**, **RESET** | Save the result, or start again. |

## Rows: one for each channel of the result

There are four rows. Row **R** makes the red channel of the saved texture, row **G** the green, row **B** the blue and row **A** the alpha.

A row you do not touch stays white, which means "fully on" for that channel. So if you only need three maps, leave the fourth row alone.

The same texture can be used on more than one row. The input textures do not have to be the same size as each other or as the output; each is stretched to fit.

### Channel Source

The buttons on a row choose what is read from its input texture.

![What each Channel Source reads from one texture](Images/TextureChannelCombiner/channel-sources.png)

| Button | What the row gets |
| --- | --- |
| **R**, **G**, **B** | The red, green or blue channel of the input. For a greyscale map all three are the same, so **R** is fine. |
| **A** | The alpha (transparency) of the input. |
| **Luma** | How bright the colour looks to the eye. Green counts most and blue least. Use it for a natural greyscale of a colour picture. |
| **Average** | Red, green and blue added up and divided by three. |
| **Value** | One flat value for the whole channel, set with the slider that appears: 0 is black, 1 is white. The input texture is ignored. |

**Invert** turns the row's result upside down: white becomes black and black becomes white. It is there for every source except **Value**; for a flat value, move the slider instead.

## Common jobs

### Pack a mask map

Many shaders want several greyscale maps in one texture. The usual layout for an HDRP mask map, for example, is metallic in red, occlusion in green, detail mask in blue and smoothness in alpha.

1. Put the metallic map on row **R**, the occlusion map on row **G**, the detail mask on row **B** and the smoothness map on row **A**.
2. Leave every row's source on **R**.
3. Check each one with the **Red**, **Green**, **Blue** and **Alpha** preview buttons.
4. Save.

The packed texture looks strange in colour, as in the picture at the top of this page. That is expected: it is four separate pictures stored in one file, not a colour image.

### Turn roughness into smoothness

Unity materials use smoothness, and many texture sets come with roughness, which is the opposite.

1. Put the roughness map on the row where the smoothness should go (row **A** for the layout above).
2. Tick **Invert** on that row.

### Give a texture the alpha of another texture

1. Put the colour texture on rows **R**, **G** and **B**, with the sources **R**, **G** and **B** in that order.
2. Put the texture that holds the shape on row **A**. Choose **A** if the shape is in its alpha, or **R** if it is a black and white picture.
3. Click **RGBA** to see the cut-out over the checkerboard. If the wrong part is see-through, tick **Invert** on row **A**.

### Fill a channel with a flat value

Choose **Value** on the row and set the slider. A row set to **Value** 0 is black (off); the untouched white row is the same as 1.

### Make a greyscale texture

Put the colour texture on rows **R**, **G** and **B** and choose **Luma** on all three.

## Checking the result

The buttons above the preview only change what you see. The saved file always holds all four channels.

![The six preview buttons on the same packed texture](Images/TextureChannelCombiner/preview-modes.png)

| Button | Shows |
| --- | --- |
| **RGB** | The colour channels with the alpha ignored. |
| **RGBA** | The colour with the alpha applied, over a white and light grey checkerboard. Where you see the checkerboard, the texture is see-through. |
| **Red**, **Green**, **Blue**, **Alpha** | One channel by itself, in greyscale. This is the best way to check a packed mask. |

**RGB** and **RGBA** differ only when the alpha is not all white:

![The same texture in the RGB and RGBA views](Images/TextureChannelCombiner/rgb-and-rgba.png)

## Output Texture Size

Choose a square size from 64 to 8192 in the dropdown, or choose **Custom** and type a width and a height (1 to 16384 each).

The preview keeps the shape of the size you choose. A square texture fills the preview area; a wide or tall one is fitted inside it and centred.

![A square output and a wide output in the preview](Images/TextureChannelCombiner/preview-aspect.png)

## Saving

1. Choose the **Format**: **PNG** or **TGA**. Both keep the alpha channel. Your choice is remembered, also after Unity is restarted.
2. Press **SAVE AS...**, then choose a name and a folder inside the project.

> Tip: Unity imports a new texture as a colour picture. For a mask map or any other data map, select the saved texture in the Project window and untick **sRGB (Color Texture)** in the Inspector, then press **Apply**. [Texture Tools](TextureTools.md) can find and fix this for many textures at once.

**RESET** clears every row back to white with the **R** source, and clears the sliders and **Invert** ticks. The size and the format stay as they are.

## If something looks wrong

| What you see | What to do |
| --- | --- |
| The preview is all white. | No textures are loaded yet. Drag one onto a row. |
| The colours look strange. | Normal for a packed mask. Check each channel with **Red**, **Green**, **Blue** and **Alpha**. |
| **RGBA** shows only checkerboard. | The alpha is black everywhere. Check row **A**: its texture, its source, and whether **Invert** is ticked. |
| **RGB** and **RGBA** look the same. | The alpha is white everywhere, so nothing is see-through. |
| A channel is the wrong way round. | Tick **Invert** on that row. |
| The preview has empty bands beside or above it. | The output size is not square. The preview shows its true shape. |

## Related tools

- [Texture Utilities](TextureUtilities.md): colour adjustment, alpha repair, touchup, splitting a texture and normal-map editing.
- [Texture Tools](TextureTools.md): import settings, resizing and PNG conversion for many textures at once.
