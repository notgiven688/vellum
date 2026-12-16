# Migrating to the revised API

Rebuild your application against the updated library. Several method signatures changed even where the same source still compiles. If you implement `IRenderer`, also update your [backend](#6-update-custom-renderers).

## 1. Check command handlers first

**This change can compile silently.** `Clicked` now means a completed primary pointer click. Switch buttons, menu commands, and other actions that should work from the keyboard to `Activated`. Keep `Clicked` only for pointer-specific behavior.

```csharp
if (ui.Button("Apply").Activated)
    Apply();
```

`Submitted` reports keyboard submission. Use `Changed` on editors. Menu commands no longer set `Changed`, and activating an already selected row leaves it false. Opening a combo box reports `Opened`. Only a different index sets `Changed`. Input normalization, such as clamping a slider or filtering text, also counts if it changes the bound value.

## 2. Use one input snapshot

`Frame` and `BeginFrame` take `UiInputState` in place of the old `bool mouseDown` or `bool mouseDown, UiInputState input` pair. When your snapshot already contains all held buttons, remove the extra Boolean. Use `default` for an idle frame.

```csharp
// Allocate this set once, outside the host loop.
var held = new HashSet<UiMouseButton>();

// Update it before each frame.
held.Clear();
if (leftDown) held.Add(UiMouseButton.Left);
var input = new UiInputState(downMouseButtons: held);
ui.Frame(width, height, mouse, input, Draw);
```

Keep the set unchanged until the frame completes. Both the width/height and `RenderFrameInfo` forms support ordinary callbacks and explicit state with a `static` callback.

## 3. Rename numeric editors

| Previous API | Current API |
| --- | --- |
| `SliderInt("Steps", ref steps, 1, 16, 200)` | `Slider("Steps", ref steps, 1, 16, width: 200)` |
| `DragFloat("Gain", ref gain)` | `Drag("Gain", ref gain)` |
| `DragInt("Count", ref count)` | `Drag("Count", ref count)` |
| `UiWidgetKind.SliderInt` | `UiWidgetKind.Slider` |
| `UiWidgetKind.DragFloat`, `UiWidgetKind.DragInt` | `UiWidgetKind.Drag` |

Each numeric family shares a widget kind. Give an integer and floating-point editor with the same caption different IDs if they appear in the same scope. Integer editors preserve the full `Int32` range. Their composite format receives an integer.

## 4. Separate captions from IDs

`TextField`, `TextArea` and `ComboBox` now take a required `UiId id` first. Existing positional strings still work. Rename `label:` to `id:`. If a call supplied both a label and an ID override, move the override to the first argument and drop the old label. Add a visible caption separately if desired.

| Previous call | Current call |
| --- | --- |
| `ui.TextField("Name", ref name, 240, id: "user")` | `ui.TextField("user", ref name, width: 240)` |
| `ui.TextArea("Notes", ref notes, ui.AvailableWidth, 160)` | `ui.TextArea("Notes", ref notes, height: 160)` |
| `ui.ComboBox("Mode", modes, ref index, ui.AvailableWidth)` | `ui.ComboBox("Mode", modes, ref index)` |
| `ui.MenuItem(draw, id: "swatch")` | `ui.MenuItem("swatch", draw)` |
| `ui.MenuItem(state, draw, id: "swatch")` | `ui.MenuItem("swatch", state, draw)` |
| `ui.Id(span)` | `ui.Id(UiId.FromString(span))` |

Ordinary labeled menu items still use `ui.MenuItem("Save")`. `Id` scopes and `Splitter` use `UiId` too. Rename named scope arguments `name:` or `value:` to `id:`. Use the same key type for rendering and focus requests. For example, `42L` and `42UL` are distinct. Internal numeric widget hashes can change across versions.

## 5. Check row widths

Dragging controls now fill the remaining width by default. In a row with following controls, pass `width:` or wrap the editor in `FixedWidth`. Omit redundant `ui.AvailableWidth` arguments on filling controls. Use named arguments for later parameters so a height or step cannot accidentally bind to width.

See [API style](api-style.md) for sizing, selection, and callback timing.

## 6. Update custom renderers

`IRenderer` still has five methods. Change the signature of `CreateTexture` and update how you read the render list.

| Previous API | Current API |
| --- | --- |
| `CreateTexture(byte[] rgba, int width, int height)` | `CreateTexture(ReadOnlySpan<byte> rgba, int width, int height)` |
| `renderList.Vertices.Count` | `renderList.Vertices.Length` |
| `renderList.Indices.Count` | `renderList.Indices.Length` |
| `renderList.Commands.Count == 0` | `renderList.Commands.IsEmpty` |

Existing `byte[]` arguments convert to spans automatically. Upload or copy the pixels before `CreateTexture` returns and return a positive handle. The reference backends reject empty dimensions and invalid RGBA8 lengths.

Vellum now creates and clears `RenderList` internally. Its three buffers are read-only spans. Upload them during `Render`. To record a frame for later analysis, copy the buffers there, for example `var commands = renderList.Commands.ToArray();`. A saved reference to the original list would track subsequent frames.

The [backend guide](backends.md) covers the 20-byte vertex layout, fractional DPI clipping with `frame.GetFramebufferClip`, and LCD text blending.

## 7. Check frame timing

Floating and docked windows now run each visible body once. A scrollbar transition adjusts the available content width on the following frame. Menu measurement can still invoke menu content more than once.

New glyphs are uploaded just before `Render`. A renderer can receive `DestroyTexture` after a frame when an atlas leaves the cache, even if the application keeps the same `Ui` instance. See [atlas reuse](text-and-fonts.md#atlas-reuse-and-resizing).

Existing scroll areas keep their behavior. For large collections of equal-height rows, [virtual lists](api-style.md#large-lists) let you skip offscreen work.

## 8. Check text widths

The default typeface is now Open Sans Regular. Its proportional spacing can change line breaks and control widths. Check narrow labels and text aligned with spaces. Use table columns for alignment or load your own monospaced font for fixed-width text. For bold headings and icon fallback, see [Choosing a weight](text-and-fonts.md#choosing-a-weight).
