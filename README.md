# VellumUI

[![Tests](https://github.com/notgiven688/vellum/actions/workflows/tests.yml/badge.svg)](https://github.com/notgiven688/vellum/actions/workflows/tests.yml)
[![NuGet](https://img.shields.io/nuget/v/VellumUI.svg?label=NuGet&color=yellow)](https://www.nuget.org/packages/VellumUI/)

`Vellum` is a backend-neutral immediate-mode GUI library for C#.

🌐 [Interactive Web Demo](https://notgiven688.github.io/vellum/) ·
📚 [Documentation](https://notgiven688.github.io/vellum/docs/) ·
📦 [NuGet Package](https://www.nuget.org/packages/VellumUI/)

<img src="media/screenshot_dark.png" alt="Vellum demo screenshot" width="720">

<img src="media/screenshot_light.png" alt="Vellum demo screenshot" width="720">

## Motivation

The C# ecosystem does not really have a first-class immediate-mode GUI library. Dear ImGui is excellent, but from C# it usually means a C wrapper plus a .NET binding. Vellum exists for cases where a small C# UI layer is enough.

The original goal was rendering a UI window inside the [Jitter Physics](https://github.com/notgiven688/jitterphysics2) demo without pulling in a native GUI stack.

Immediate-mode GUI libraries are shallow by nature: apart from font rendering, most of the work is direct layout, input state, and draw command generation. That makes Vellum a useful experiment in how far AI can take a focused library like this. Most of the repository was written by ChatGPT/Codex, so treat it as experimental software and review it accordingly.

## Quick Example

The host supplies an `IRenderer`, logical mouse coordinates, and one `UiInputState` per frame. Keep `Ui` and the values you edit alive across frames. The host loop below assumes `app` provides the window and input.

```csharp
using Vellum;

using var ui = new Ui(renderer) { Theme = ThemePresets.Dark() };
string name = "Crate";
float mass = 2f;
int iterations = 8;

while (app.Running)
{
    UiInputState input = app.BuildUiInput();
    ui.Frame(app.Width, app.Height, app.MousePosition, input, root =>
    {
        using var width = root.MaxWidth(360f, UiAlign.Center);
        root.Heading("Rigid body");
        root.Label("Name");
        root.TextField("name", ref name);
        root.Slider("Mass", ref mass, 0.1f, 50f, format: "{0:0.0} kg");
        root.Drag("Iterations", ref iterations, min: 1, max: 64);

        if (root.Button("Reset").Activated)
        {
            mass = 2f;
            iterations = 8;
        }
    });
}
```

Editors use the remaining width by default. `Activated` accepts a pointer click or keyboard submission. Check `Changed` to react to a new value. After each frame, use `ui.WantsCaptureMouse` and `ui.WantsCaptureKeyboard` to decide which input to pass on to the rest of the application.

See the [quickstart](docs/docs/quickstart.md) for a reusable inspector and the [migration guide](docs/docs/guides/migration.md) for breaking changes to input, IDs, numeric controls, command handling, and custom renderers.

## What Is Here

- the core UI library
- the default OpenTK desktop demo
- the Raylib browser demo
- the generated documentation and widget gallery
- the built-in TrueType parser/rasterizer used by the text system

The NuGet package contains the core UI library. The demos and gallery generator live in this repository.

The current library already includes:

- labels, panels, buttons, checkboxes, switches, and radio buttons
- selectables, combo boxes, sliders, drag controls, color pickers, histograms, progress bars, and spinners
- text fields and multiline text areas
- menu bars, cascading menus, shortcut gutters, popups, and modal popups
- vertical and both-axis scroll areas, plus virtual lists for large fixed-height collections
- compact tables
- tabs, tree views, movable windows, dock spaces, tooltips, and a custom canvas/painter path

The basic functionality is there. The remaining work is mostly polish, hardening, broader backend coverage, and deeper edge-case testing.

The core library also ships two built-in theme presets: `ThemePresets.Dark()` and `ThemePresets.Light()`.

## Large Lists

`VirtualList` calls your drawing code only for rows that intersect the viewport. The row height includes the space between items. Keep the selection in your application.

```csharp
ui.VirtualList("objects", names.Length, 36f, (row, index) =>
{
    if (row.Selectable(names[index], selectedIndex == index).Activated)
        selectedIndex = index;
}, height: 320f);
```

See [API style](docs/docs/guides/api-style.md) for row identity, clipping, and the explicit-state overload.

## Windows And Docking

Windows keep persistent position, size, collapse, and close state in `WindowState`. Docking is opt-in through `DockingState`; once assigned to `Ui.Docking`, declared windows can be dragged into a `DockSpace`.

```csharp
var docking = new DockingState();
var inspector = new WindowState(new System.Numerics.Vector2(40f, 40f), new System.Numerics.Vector2(320f, 220f));

ui.Docking = docking;

ui.Frame(width, height, mouse, input, root =>
{
    root.DockSpace("main-dock", root.AvailableWidth, 360f);

    root.Window("Inspector", inspector, 320f, body =>
    {
        body.Label("Selected entity");
    }, resizable: true);
});
```

## Writing a backend

Implement the five methods of `Vellum.Rendering.IRenderer`. The renderer receives read-only spans of vertices, 32-bit indices, and ordered draw commands. The [OpenTK demo](src/Vellum.Demo/OpenTkRenderer.cs) uploads Vellum’s 20-byte vertices directly. See the [backend guide](docs/docs/guides/backends.md) for buffer lifetimes, clipping, and blending.

## Fonts

Vellum uses **Open Sans Regular** (`UiFonts.DefaultSans`) when both `ui.Font` and `ui.FontStack` are unset. Open Sans Bold is available as `UiFonts.DefaultSansBold`. Both weights are embedded and loaded on first use.

```csharp
ui.Font = UiFonts.DefaultSansBold;
ui.Heading("Inspector");
ui.Font = null; // Return to Open Sans Regular.
```

For a custom typeface or fixed-width columns, load your own TrueType font.

```csharp
ui.Font = TrueTypeFont.FromFile("MyFont.ttf");
```

For fallback or icon fonts, set `ui.FontStack`. It takes precedence over `ui.Font`. Earlier sources win when multiple fonts contain the same codepoint. Vellum ships Google Material Symbols Outlined as both `UiFonts.MaterialSymbols` and `MaterialSymbols.Font`, with generated glyph string constants such as `MaterialSymbols.Home`.

```csharp
ui.FontStack = UiFont.Merge(
    UiFont.Source(UiFonts.DefaultSans),
    UiFont.Source(MaterialSymbols.Font, offsetY: 4f));

root.Button($"{MaterialSymbols.Home} Home");
```

Backends running on HiDPI displays should pass `RenderFrameInfo` with both logical and framebuffer sizes. By default, `ui.AutoTextRasterScale` updates `ui.TextRasterScale` from that frame scale so text atlases are rasterized at the correct density.

The text stack is deliberately small: it supports basic TrueType glyph lookup, merged codepoint fallback, rasterization, wrapping, clipping, ellipsis, text fields, and text areas, but it is not a full shaping engine. Material Symbols ligature names are not shaped; use the constants/codepoints. See [Text and Fonts](docs/docs/guides/text-and-fonts.md) for the exact supported and unsupported cases.

## Licenses

Vellum's library code uses the MIT License. The bundled Open Sans 1.10 fonts, Material Symbols Outlined and generated icon constants use the Apache License 2.0. Keep the [license texts](src/Vellum/_package/LICENSE.txt) and [third-party notices](src/Vellum/_package/THIRD-PARTY-NOTICES.txt) with redistributed builds. The NuGet package includes both files and copies them into `licenses/VellumUI/` in standard build and publish outputs.

## Build

The library targets .NET 8. Use the .NET 10 SDK for the solution, tests, and demos. The solution includes the OpenTK and Raylib desktop hosts, the software renderer, and the gallery generator.

```bash
dotnet build src/vellum.slnx -c Release
dotnet test src/vellum.slnx -c Release --no-build
```

Run the headless performance benchmarks:

```bash
dotnet run -c Release --project src/Vellum.Benchmarks -- --filter '*'
```

For a quick benchmark scene smoke test:

```bash
dotnet run -c Release --project src/Vellum.Benchmarks -- --smoke
```

Run the default OpenTK demo:

```bash
dotnet run --project src/Vellum.Demo/Vellum.Demo.csproj
```

The browser project builds separately with the WebAssembly tools workload. From the repository root, build a release bundle with the following commands.

```bash
dotnet workload restore other/Vellum.Web/Vellum.Web.csproj
dotnet publish other/Vellum.Web -c Release
```

To update the gallery, run `dotnet run --project other/Vellum.WidgetGallery -c Release`. With DocFX installed, `./docs/run` builds the API reference and serves the documentation locally.

## Acknowledgements

`Vellum` draws direct inspiration from a few projects that helped define the shape of this space:

- Dear ImGui, for the practical immediate-mode GUI model and the overall sense of scope.
- egui, for showing what a compact immediate-mode GUI library can look like in a higher-level language.
- `stb_truetype.h`, for the font parsing and rasterization model that informed the built-in text stack.
