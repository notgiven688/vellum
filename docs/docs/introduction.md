# Vellum

Vellum is an immediate-mode GUI library for C#. Your application stores values and describes the interface each frame. Vellum handles layout, interaction, and text rendering. A host backend sends the resulting geometry to a graphics API.

```csharp
ui.Frame(width, height, mouse, input, root =>
{
    root.Label("Name");
    root.TextField("name", ref name);

    if (root.Button("Save").Activated)
        Save(name);
});
```

Here `name` belongs to your application. The text editor uses the stable key `"name"` to find its caret, selection, and keyboard focus on the next frame. `Activated` handles a click or keyboard submission.

## Where to start

- [Quickstart](quickstart.md) builds a small physics inspector and connects it to a host.
- [Widget gallery](widget-gallery.md) shows the dark and light presets.
- [API style](guides/api-style.md) explains widget identity, sizing, response flags, and scoped layouts.
- [Migration guide](guides/migration.md) covers breaking changes for existing applications.
- [Text and fonts](guides/text-and-fonts.md) covers font loading, embedded icons, and text editing.
- [Backend guide](guides/backends.md) describes the renderer contract and HiDPI behavior.
- [API boundaries](guides/api-boundaries.md) separates the application, renderer, and advanced font APIs.

The **API** tab contains the generated reference for public types and methods.
