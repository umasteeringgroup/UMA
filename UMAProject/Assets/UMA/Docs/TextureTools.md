# Texture Tools

Texture Tools is the batch tool for many textures at once: it shows how UMA uses each texture, finds import settings that do not match that use, and changes import settings, sizes and file formats for the whole set. To edit the pixels of a texture, use [Texture Utilities](TextureUtilities.md) instead.

Open it by selecting textures in the Project window and right-clicking **UMA > Texture Tools**, or from **UMA > Textures > Texture Tools**. Textures and folders can also be dragged onto the window, or added with **Add Selection** (which includes textures inside selected folders).

## The texture list

Each row shows the texture's source size, texture type, sRGB or linear, maximum size, compression and file size, and on its third line the keywords it is used as. A red or yellow icon means a check found a problem; hover over it to read it. Click a row to show its details on the right; double-click to ping it in the Project window.

The tick box on each row decides which textures the tools change. **Every tool works on the ticked textures that the filters and search show** (the "targets"); the count is shown above the list. **All**, **None** and **Invert** change the ticks of the visible rows only. **Sort** orders the list by name, path, source size, file size or problems.

## Filter by overlay use

Texture Tools searches every `OverlayDataAsset` in the project for the listed textures. For each overlay that uses a texture, the position in the overlay's texture list is mapped to the channel at the same position in the overlay's UMA Material, and that channel's material property is the texture's **keyword** (for example `_BaseMap`, `_BumpMap` or `_MetallicGlossMap`). An overlay's alpha mask is listed as **Alpha Mask**. Textures that no overlay uses are listed as **(not used by any overlay)**.

A texture used by several overlays can have more than one keyword. That is allowed, and the texture is shown when any of its keywords is ticked in the filter. **Only** next to a keyword shows that keyword alone. **Rescan Overlays** searches again after overlays change. Only overlays that reference one of the listed textures are loaded.

## Filter by file type

The **File type** row above the list has a button for each kind of image file in the list (`.png`, `.tga`, `.psd` and so on) with the number of textures of that kind. Click a type to show only those textures; click it again, or **All**, to show every type. Ctrl+click or Shift+click a type to add it to, or take it out of, the types shown.

The **Size** row below it shows only textures whose source image is **Greater than** 512, 1024, 2048 or 4096 pixels on its longer side; **Any size** shows them all. For example, choose 2048 and use [Resize](#resize) to bring every larger texture down.

A texture is listed when it passes these filters, the overlay use filter and the search together. For example, to convert every TGA file to PNG: click **.tga**, open **Convert to PNG** and press **Convert**. After a conversion in place the list is empty and the row shows `.tga  0`, because no TGA file is left; click **All** to see the textures again.

**Replace with Selection** and **Clear** also clear this filter. The details panel follows the filters: when the focused texture is hidden, the first texture still listed is shown instead.

## Details panel

For the focused texture: a preview (with an alpha view), the imported size, format, mipmap count and memory use, the source size and whether the source image has alpha, all import settings including platform overrides, every overlay that uses it (keyword, overlay, texture slot and UMA Material, with **Ping**), and the results of the checks, each with a **Fix** button when it can be fixed by an import setting. **Edit Pixels** opens the texture in Texture Utilities.

Below it, a summary of the targets counts their import settings (for example "sRGB: on ×12, off ×3") and their problems.

## Import Settings

Changes only the settings whose box is ticked; every other setting on each texture stays as it is. Textures whose ticked settings already match are not reimported. Available settings: Texture Type and Shape, sRGB, Alpha Source, Alpha Is Transparency, Read/Write, mipmaps (on/off, filter, streaming), Wrap Mode, Filter Mode, Aniso Level and Non-Power of 2.

Max Size, Resize Algorithm, Compression, Crunch and (for a platform) Format go to the chosen **Platform**. **Default** changes the default settings; any other platform is written as an override, and **Remove the override** turns that platform's override off. **Copy from Focused Texture** fills every value from the texture in the details panel and ticks the common settings, so one texture's settings can be copied to the rest.

**Apply and Reimport** writes the settings and reimports the changed textures as one batch. Source images are never modified.

## UMA Material Check

Compares each target's import settings with what its UMA Material channels expect, using the same channel layout as the UMA Material inspector:

- **Texture Type**: a channel that holds a normal map needs Normal map; any other channel must not be a Normal map, because Unity repacks normal-map channels.
- **sRGB**: color (albedo, emission) needs sRGB on. Data such as metallic, smoothness, occlusion, masks and detail maps needs sRGB off; with it on, the RGB values are read too low. This is the usual cause of "metallic does little and things look too shiny" after moving Standard-shader maps to URP. Alpha is never sRGB-converted.
- **Alpha Source**: a channel that keeps data in alpha (such as smoothness), or an alpha mask, needs alpha from the image. An overlay without an alpha mask blends with its first texture's alpha, so that alpha is kept too.
- **Alpha Is Transparency**: turned off where alpha holds data, because it changes RGB wherever alpha is near zero.
- **UMA Material**: a channel whose **Channel Type** is Normal Map but whose material property holds color or data (`_MetallicGlossMap`, `_MaskMap`, `_BaseMap`, `_OcclusionMap` and so on). The atlas merges such a channel as a normal map, which moves the texture's alpha into red (so a metallic map's metallic becomes its smoothness). Set the channel's type to **Texture** in the UMA Material; the texture's import settings are judged by the property, not by the wrong channel type.
- Warnings that cannot be fixed by a setting: the source image has no alpha channel where alpha holds data, or the texture is used both as a normal map and as color, or as both color and linear data.

**Include suggestions** also lists information, such as Read/Write being on (a second copy of the texture in memory) or a source larger than its Max Size. **Fix N Problem(s)** applies every fixable result to the targets and reimports them. **Show Only Problem Textures** unticks the rest.

## Resize

Lowers Max Size to the chosen size (32 to 16384) and reimports. **This only sizes down**: limits already at or below the size, and sources already that small, are left alone. The Default setting and every enabled platform override above the size are lowered together. Source images, GUIDs and all other settings are kept; Unity does the resizing when it imports. The list shows each texture that will be resized and its change before you apply it; the line above it counts the textures that are left as they are.

## Convert to PNG

Writes 8-bit RGBA PNG files from each image's own pixels at full resolution, without compression, sRGB or normal-map processing, so the PNG matches the source image rather than the compressed, size-limited import. PNG files and HDR images (`.exr`, `.hdr`) are skipped; images with more than 8 bits per channel are reduced to 8 bits. To convert one kind of file only, choose it in [File type](#filter-by-file-type) first. The list shows only the images that will be converted; the line above it counts the ones skipped.

- **Replace in place** renames the image to `.png` with Unity (so its `.meta` goes with it) and replaces its contents with the PNG; the original image file is gone afterwards. The texture keeps its GUID and import settings, so every overlay, material and recipe that uses it still does.
- **Create a PNG copy** writes `name.png` next to the original, copies the original's import settings to it, and can point the overlays that use the original at the copy. The copies are added to the list and ticked; the originals stay listed, unticked.

### Images that were already converted

An image with a PNG of the same name in the same folder (for example `Hair.psd` next to `Hair.png`) has already been converted, so both modes skip it with "already converted". The tab then shows **Use the PNGs…**. Press it to finish the switch:

1. Texture Tools checks every asset in the project for references to each original (this takes a few seconds).
2. A confirmation lists each original, its PNG and the overlays that use it, plus any original it will leave alone and why.
3. **Replace and Delete Originals** points those overlays at the PNG (texture slots and the alpha mask), saves only those overlays, and moves the original and its `.meta` to the system trash.

An original is left alone when:

- a material, prefab, scene or any other asset that is not an overlay uses it. Point those at the PNG yourself, then press **Use the PNGs…** again.
- its PNG imports differently and another asset already uses the PNG, so changing the PNG's settings could change that asset.

When the PNG imports differently and nothing else uses it, the PNG is given the original's import settings first, so the overlays look the same. HDR images (`.exr`, `.hdr`) are never treated as converted. After the switch the PNGs replace the originals in the list.

The PNG files written here are always 8-bit RGBA with fast compression, so they are larger than they need to be. Tick **Recompress the new PNGs with Oxipng** to run [Recompress PNG](#recompress-png) on them straight after converting. When Oxipng is not available, a warning is shown under the option, the confirmation says the PNGs will not be recompressed, and the Results panel records it.

## Recompress PNG

Makes PNG files smaller without changing a single pixel, using [Oxipng](https://github.com/shssoichiro/oxipng). Oxipng is a free command-line tool that is **not included with UMA**; install it with `winget install oxipng` (Windows), `brew install oxipng` (macOS) or `cargo install oxipng`, or download it from its releases page.

Texture Tools looks for Oxipng on the PATH and in the usual install folders (Cargo, WinGet, Scoop, Chocolatey, Homebrew). If it is not found, the tab shows a warning with **Download Oxipng**, **Locate…** (choose the executable yourself; the choice is kept in this computer's Editor preferences) and **Check Again**. **Search PATH** forgets a chosen executable. Pressing **Recompress** while Oxipng is not available shows the same warning instead of doing anything.

- **Level**: 0 (fastest) to 6, or max. Higher levels try more ways to encode each file; 4 is a good balance.
- **Zopfli**: a much slower compressor that usually saves only a few percent more. It can take minutes for a 4K texture.
- **Remove metadata that does not change the image**: Oxipng's `--strip safe`; text, time and similar chunks are removed and color-space chunks are kept.
- **Files at once**: how many Oxipng processes run at the same time, from 1 (the default) to 32. One process already uses every CPU thread, so more helps most with many small files. With more than one, each process gets its share of the threads (`-t`), and memory use goes up. Cancel stops the files in progress and leaves them unchanged.

Each ticked, visible PNG is written by Oxipng to a temporary file first. The texture is replaced only when that file is smaller **and** decodes to exactly the same pixels; otherwise the original is kept and the Results panel says why. Only the file's bytes change, so the GUID, import settings and every reference stay the same. Oxipng may store an opaque image without its alpha channel, or a grey image as grey; Unity imports those exactly as before. Transparent pixels keep their color, because UMA can keep data under zero alpha. Non-PNG files and read-only files are skipped; to recompress a TGA or PSD, convert it to PNG first.

Smaller PNG files make the project, repository and package download smaller. They do not change build size or memory use, because Unity re-encodes every texture when it imports it; use [Resize](#resize) and the compression settings for those.

## More

**Select in Project**, **Edit Pixels in Texture Utilities**, **Move Unused Textures** (see [Asset Consolidation and Repair](AssetConsolidationAndRepair.md)), **Copy CSV Report** or **Save CSV Report** (sizes, import settings, keywords, overlays and problems of every target), and **Tick Unused**, which ticks only the textures no overlay uses.

The **Results** panel records what each operation changed, skipped or failed (the last 2000 lines); **Copy** puts it on the clipboard. Each result is one line; hover over it to read all of it.
