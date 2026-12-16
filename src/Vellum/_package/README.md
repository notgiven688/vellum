# Vellum

Immediate-mode GUI library for C# with a small renderer API and built-in text rendering.

Install:

```bash
dotnet add package VellumUI
```

The package contains the core UI library. The [OpenTK demo](https://github.com/notgiven688/vellum/tree/main/src/Vellum.Demo) shows how a host collects input and implements `Vellum.Rendering.IRenderer`.

## Basic usage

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

See the [quickstart](https://notgiven688.github.io/vellum/docs/docs/quickstart.html) and [migration guide](https://notgiven688.github.io/vellum/docs/docs/guides/migration.html).

The current widget set includes labels, panels, buttons, checkboxes, switches, radio buttons, selectables, combo boxes, sliders, drag controls, color pickers, text fields, text areas, progress bars, histograms, spinners, scroll areas, virtual lists, tables, tabs, tree views, menu bars, cascading menus, popups, tooltips, movable windows, dock spaces, and custom canvas drawing.

Windows keep their persistent state in `WindowState`. Docking is opt-in through `DockingState`:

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

Open Sans Regular (`UiFonts.DefaultSans`) is the default. Use `ui.Font = UiFonts.DefaultSansBold` for the bundled bold weight or load a custom font with `TrueTypeFont.FromFile(...)`. A `ui.FontStack` built with `UiFont.Merge(...)` takes precedence over `ui.Font`. For icons, add `UiFont.Source(MaterialSymbols.Font, offsetY: 4f)` after the text font. See [Text and Fonts](https://notgiven688.github.io/vellum/docs/docs/guides/text-and-fonts.html).

Implement `IRenderer` to connect Vellum to your graphics backend. Consume the read-only geometry spans during `Render` and upload or copy texture pixels during `CreateTexture`. See the [backend guide](https://notgiven688.github.io/vellum/docs/docs/guides/backends.html) for the vertex layout, clipping, and blending.

## Licenses

The library code uses the MIT License. The embedded Open Sans 1.10 fonts, Material Symbols Outlined and generated icon constants use the Apache License 2.0. Keep `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt` with redistributed builds. Both files ship in the package and are copied into `licenses/VellumUI/` in standard build and publish outputs.
