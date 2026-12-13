# Quickstart

Vellum builds an interface every frame from values in your application. The NuGet package supplies the widgets and text renderer. Your host supplies the window, input, and an implementation of `Vellum.Rendering.IRenderer`.

## Run the demo

From the repository root with the .NET 10 SDK installed, run the OpenTK demo.

```bash
dotnet run --project src/Vellum.Demo
```

To use the core library in a .NET 8 or later project, install `VellumUI` or reference `src/Vellum/Vellum.csproj` to work against this checkout. See the [migration guide](guides/migration.md) if you are upgrading.

## Build a small inspector

The following class can go directly into a host project. Keep the instance across frames so the values persist. Pass a field or local variable to a `ref` parameter.

```csharp
using Vellum;

public sealed class BodyInspector
{
    private readonly string[] _materials = { "Wood", "Metal", "Rubber" };
    private string _name = "Crate";
    private bool _isStatic;
    private float _mass = 2f;
    private int _iterations = 8;
    private int _material;

    public void Draw(Ui ui)
    {
        using var width = ui.MaxWidth(360f, UiAlign.Center);
        ui.Heading("Rigid body");
        ui.Label("Name");
        ui.TextField("name", ref _name);
        ui.Checkbox("Static", ref _isStatic);

        using (ui.Disabled(_isStatic))
            ui.Slider("Mass", ref _mass, 0.1f, 50f, format: "{0:0.0} kg");

        ui.Drag("Iterations", ref _iterations, min: 1, max: 64);
        ui.Label("Material");
        ui.ComboBox("material", _materials, ref _material);

        using (ui.Row())
        {
            if (ui.Button("Reset").Activated)
            {
                _mass = 2f;
                _iterations = 8;
            }

            ui.Label($"Solver passes: {_iterations}");
        }
    }
}
```

`TextField` and `ComboBox` use the first argument for identity. Their captions come from the separate `Label` calls. The numeric editors display their labels and take their numeric type from the bound fields. Omitted editor widths fill the current layout.

## Connect the host

Create one `Ui` for your renderer and reuse it. The loop below assumes that `app` provides the window, logical mouse position, and input snapshot. Dispose `Ui` while the renderer is still alive.

```csharp
using var ui = new Ui(renderer) { Theme = ThemePresets.Dark() };
var inspector = new BodyInspector();

while (app.Running)
{
    UiInputState input = app.BuildUiInput();
    ui.Frame(app.Width, app.Height, app.MousePosition, input, inspector.Draw);

    if (!ui.WantsCaptureMouse) app.HandleScenePointer();
    if (!ui.WantsCaptureKeyboard) app.HandleSceneKeys();
}
```

Supply all held mouse buttons in `DownMouseButtons` and the keys pressed this frame in `PressedKeys`. Pass typed characters in `TextInput`. Keep input collections unchanged through `Frame`. Set `ui.Platform` to an `IUiPlatform` implementation for clipboard access and cursor changes.

For a HiDPI display, supply both logical and physical dimensions. Mouse positions and layout sizes stay in logical pixels.

```csharp
var frame = new Vellum.Rendering.RenderFrameInfo(
    logicalWidth, logicalHeight, framebufferWidth, framebufferHeight);

ui.Frame(frame, mouse, input, inspector.Draw);
```

## Reuse the inspector in a window

Keep the window state alongside the inspector. Use the same body in a floating window by passing its `Draw` method as the callback.

```csharp
var window = new WindowState(new System.Numerics.Vector2(40, 40));

// In the host loop
ui.Frame(width, height, mouse, input, root =>
{
    root.Window("Inspector", window, 360f, inspector.Draw);
});
```

See [API style](guides/api-style.md) for sizing, repeated rows, responses, and state-passing callbacks. The [backend guide](guides/backends.md) explains rendering, and [text and fonts](guides/text-and-fonts.md) covers custom fonts and icons.
