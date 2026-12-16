# Text and Fonts

Vellum includes a small built-in text stack so the core library can render labels, text fields, and simple custom text without depending on platform text APIs.

This text stack is intentionally limited. It is good enough for immediate-mode UI labels and editable text in many developer tools, demos, and internal applications. It is not a full shaping engine.

## Supported

Vellum currently supports:

- loading TrueType fonts from bytes or files with `TrueTypeFont`;
- embedded Open Sans Regular (`UiFonts.DefaultSans`) and Bold (`UiFonts.DefaultSansBold`);
- an embedded Google Material Symbols Outlined font via `UiFonts.MaterialSymbols` and `MaterialSymbols.Font`;
- generated Material Symbols glyph string constants such as `MaterialSymbols.Home`;
- merged font stacks via `Ui.FontStack`, `UiFont.Merge(...)`, and `UiFont.Source(...)`;
- first-match codepoint fallback across merged font sources;
- Unicode text enumeration by scalar value;
- glyph lookup through TrueType `cmap` format 4 and 12 tables;
- simple and composite glyph outlines;
- horizontal metrics and basic kerning;
- grayscale glyph rasterization;
- optional LCD/subpixel glyph rasterization;
- glyph atlas generation and reuse inside `Ui`;
- single-line labels;
- word-wrapped labels;
- clipped and ellipsized labels;
- text fields;
- multiline text areas;
- caret movement, selection, clipboard operations, and common editing keys.

## Editing text

Text fields and text areas use .NET text element boundaries for mouse placement, arrow keys, selection, and deletion. For example, Backspace removes a letter and its combining accent together. Rendering still looks up glyphs by codepoint, so a sequence can act as one editing unit even when the font draws several glyphs.

The mouse wheel scrolls a text area independently of the caret, including in read-only mode. Moving the caret, dragging a selection, or editing the text brings the caret back into view.

## Deliberately Not Supported

Vellum does not currently implement:

- bidirectional text layout;
- OpenType shaping;
- ligatures;
- contextual substitutions;
- OpenType icon ligature name resolution;
- automatic platform font fallback;
- cross-font kerning in merged font stacks;
- emoji color fonts;
- vertical text;
- platform IME composition;
- locale-specific line breaking;
- full Unicode grapheme behavior for every script.

For scripts that require shaping or bidi handling, text may display as individual codepoint glyphs rather than the typographically correct visual form.

## Choosing a weight

With both `ui.Font` and `ui.FontStack` unset, Vellum uses Open Sans Regular. Each bundled face loads on first use. A heading increases the text size and keeps the current weight. To make a heading bold, select the bold face while drawing it.

```csharp
var previous = ui.Font;
ui.Font = UiFonts.DefaultSansBold;
ui.Heading("Inspector");
ui.Font = previous;
```

When using icons, create one stack per weight outside the frame loop. Both stacks can share the same icon source.

```csharp
var icons = UiFont.Source(MaterialSymbols.Font, offsetY: 4f);
var regular = UiFont.Merge(UiFont.Source(UiFonts.DefaultSans), icons);
var bold = UiFont.Merge(UiFont.Source(UiFonts.DefaultSansBold), icons);
```

Switch stacks inside the frame to change the weight while keeping the icons.

```csharp
ui.FontStack = bold;
ui.Heading($"{MaterialSymbols.Home} Home");
ui.FontStack = regular;
ui.Label("Welcome");
```

## Font API Boundary

Most applications should set either a single font or a merged font stack on `Ui`:

```csharp
ui.Font = TrueTypeFont.FromFile("Inter-Regular.ttf");
```

```csharp
ui.FontStack = UiFont.Merge(
    UiFont.Source(UiFonts.DefaultSans),
    UiFont.Source(MaterialSymbols.Font, offsetY: 4f));
```

`Ui.FontStack` takes precedence over `Ui.Font` when both are set. Use the generated Material Symbols constants when drawing icon glyphs:

```csharp
root.Button($"{MaterialSymbols.Home} Home");
```

`TrueTypeFont`, `UiFont`, `UiFontSource`, `UiFonts`, `MaterialSymbols`, `GlyphMetrics`, `ScaledGlyphMetrics`, and `FontVMetrics` are public as advanced font API. They are useful when an application wants to inspect metrics, rasterize glyphs directly, tune fallback font placement, or build custom diagnostics.

Font table parsing, outline loading, rasterization internals, and glyph atlas construction are internal implementation details.

## Atlas reuse and resizing

Each `Ui` caches glyphs by font stack, logical text size, raster scale, and LCD mode. Reuse a font stack across frames. Vellum keeps a CPU bitmap for each active atlas so it can add glyphs without rasterizing earlier ones again. Missing characters share the font's fallback image.

Automatic DPI handling rounds the scale used to choose an atlas to the nearest 1/64. This absorbs small fluctuations from integer framebuffer dimensions during a resize. The reported `TextRasterScale`, layout, and input coordinates retain their original precision. For exact control, set `AutoTextRasterScale = false` and choose a `TextRasterScale` of at least 1.

Vellum keeps all atlases used this frame and evicts the least recently used idle atlases when the cache exceeds 16. It also releases atlases unused for more than 120 frames, including their cached text layouts. Disposing the `Ui` releases the remaining textures.

## Redistributing Vellum

The bundled Open Sans 1.10 fonts, Material Symbols Outlined and generated icon constants use the Apache License 2.0. Vellum's library code uses the MIT License. The NuGet package includes the [license texts](https://github.com/notgiven688/vellum/blob/main/src/Vellum/_package/LICENSE.txt) and [third-party notices](https://github.com/notgiven688/vellum/blob/main/src/Vellum/_package/THIRD-PARTY-NOTICES.txt). Keep both files with your distribution. Standard project and package references copy them to `licenses/VellumUI/`. If you package the DLL manually, copy the files from the same release.

## Backend Expectations

Backends do not shape text. By the time a backend receives a `RenderList`, text is already represented as textured quads.

Backends only need to:

- upload RGBA8 glyph atlas textures from `IRenderer.CreateTexture`;
- render normal text with source-over alpha blending;
- render LCD text with the documented LCD blend path, or disable LCD text.

See the [Backend Implementation](backends.md) guide for the render-side contract.
