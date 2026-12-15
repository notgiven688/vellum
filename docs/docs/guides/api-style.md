# Writing a Vellum interface

Start with ordinary C# fields, a `Ui` instance that survives across frames, and a call to `Frame` in your host loop. Vellum reads the fields you pass by `ref` and writes changes back immediately. For an ordinary property, edit a local and assign it back when `Changed` is true.

## Labels and IDs

A widget's identity combines the current ID scope, the widget kind, and a local key. Use these two forms.

| What the widget draws | How to call it |
| --- | --- |
| A caption, such as a button, slider, or checkbox | `ui.Button("Save")` uses the caption as its key. Pass `id:` to override it. |
| A value without a caption, such as a text field or combo box | `ui.TextField("name", ref name)` uses the first argument as an ID. Draw a separate `Label` for the caption. |

```csharp
ui.Label("Display name");
ui.TextField("profile-name", ref name, placeholder: "Ada");
ui.Button($"Save {name}", id: "save");
```

`UiId` accepts `string`, `int`, `long`, `ulong`, and `Guid` implicitly. For a character span, use `UiId.FromString(span)`. Keep the key's type and value stable. A required ID rejects `default(UiId)`. Zero is a valid numeric key.

Use one scope per item so focus follows the item through sorting and filtering. A row changes layout only.

```csharp
foreach (var item in items)
{
    using (ui.Id(item.Id))
    using (ui.Row())
    {
        ui.Checkbox("Visible", ref item.Visible);
        ui.TextField("name", ref item.Name);
    }
}
```

To focus an editor, call `ui.RequestFocus(UiWidgetKind.TextField, "name")` inside the same ID scope before drawing it. The request applies when Vellum encounters the matching focusable widget. Call `ui.ClearFocus()` to clear it. Debug builds report duplicate registered widget IDs.

Custom menu rows also take an ID first. The callback draws the row. Handle the command through the response.

```csharp
if (menu.MenuItem("recent", row => row.Label(fileName), closeOnActivate: true).Activated)
    OpenRecent();
```

## Layout and sizing

Use `using` for `Row`, `Column`, `FixedWidth`, `MaxWidth`, `Disabled`, and `Id`. This keeps local control flow, `ref` parameters, and spans available inside the scope.

| Widgets | Width when omitted |
| --- | --- |
| `Button`, `Checkbox`, `RadioButton`, `Switch` | Caption and control size, including padding |
| `TextField`, `TextArea`, `ComboBox`, `Slider`, `Drag` | Remaining width in the current layout |
| `ProgressBar`, `Histogram`, `Panel`, `Table`, `VirtualList` | Remaining width in the current layout |
| `ColorPicker`, `ColorPickerPopup` | Remaining width, with a minimum of 140 or 64 logical pixels respectively |

`AvailableWidth` accounts for the next gap in a row. Put a filling editor last, or give it a width to leave room for other controls. `TextArea` defaults to a height of 120 logical pixels. Pass `height:` to change only the height.

```csharp
using (ui.Row())
{
    ui.Label("Mass", width: 90);
    ui.Drag("kg", ref mass, speed: 0.1f, min: 0f);
}
ui.TextArea("notes", ref notes, height: 180);
```

The type of the `ref` argument selects the `int` or `float` overload of `Slider` and `Drag`. A slider's step is relative to the lower bound. Integer sliders use a minimum step of one. Drag speed specifies units per logical pixel. Integer drags accumulate fractional movement while the pointer is held. A nonzero speed moves by at least one unit per arrow key press.

```csharp
float damping = 0.25f;
int iterations = 8;
ui.Slider("Damping", ref damping, 0f, 1f, step: 0.05f, format: "{0:P0}");
ui.Drag("Iterations", ref iterations, speed: 0.25f, min: 1, max: 64);
```

## Switch colors

Set switch colors on the theme to style `ui.Switch` independently of its label, checkboxes, and radio buttons. For example, these settings give an off switch a neutral gray thumb, track, and border.

```csharp
var theme = ThemePresets.Light();
theme.SwitchThumb = new Color(128, 128, 125);
theme.SwitchThumbHover = new Color(40, 40, 38);
theme.SwitchTrack = new Color(229, 229, 226);
theme.SwitchBorder = new Color(184, 184, 179);
ui.Theme = theme;
```

`SwitchThumbActive` and `SwitchTrackActive` set the thumb and track colors when the switch is on. All six overrides default to `null`. Assign `null` to any one of them to follow the current theme again.

The off track and border use the shared toggle colors while hovered or pressed. The on border uses `ToggleBorderActive`. Focus takes precedence with `FocusBorder`. Disabled switches use the off colors with reduced opacity.

## Large lists

Use `VirtualList` when you know the height of each row in advance. It calls your code for fully and partially visible rows, including when another container clips the list. The total scroll distance comes from `count * rowHeight`. The viewport defaults to 200 logical pixels high.

```csharp
ui.VirtualList("objects", names.Length, rowHeight: 36f, (row, index) =>
{
    if (row.Selectable(names[index], selectedIndex == index).Activated)
        selectedIndex = index;
}, height: 320f);
```

Each row starts a fresh vertical layout. Its bounds clip both drawing and pointer input. Allow space for the tallest control and any desired gap in `rowHeight`. Use `ScrollArea` for variable-height content or when you need every item's callback to run.

The list scopes IDs by list key and zero-based index. Repeated captions work across rows. State follows the index when the data is reordered, and keyboard focus clears when a focused row leaves the viewport. Keep selection and edits in your own model. For reorderable editors that need focus to follow the object, use a regular scroll area with stable per-object IDs.

To pass a collection without capturing it, use the state overload.

```csharp
ui.VirtualList("log", lines.Length, 24f, lines, static (row, index, entries) =>
{
    row.Label(entries[index], maxWidth: row.AvailableWidth, overflow: TextOverflowMode.Ellipsis);
});
```

The list's `Changed` flag reports scrolling. Use the individual row widgets' responses for selection and edits.

## Choosing a response

| Member | Use it for |
| --- | --- |
| `Activated` | Running a command once on a completed click or keyboard submission |
| `Pressed`, `Clicked` | Distinguishing a held pointer from a completed primary click |
| `Submitted` | Keyboard submission, such as Enter or Space on a button, Enter in a field, or Ctrl/Command+Enter in a text area |
| `Cancelled` | Escape cancelling an edit or dismissing a popup while its combo box, menu, or color picker anchor has focus |
| `Changed` | Value changes, including clamping, a request to select a different row, or state changes such as scrolling |
| `Toggled` | Boolean or expandable state changes |
| `Opened`, `Closed`, `OpenChanged` | Transitions on expandable controls and popup anchors |
| `Hovered`, `Focused` | Pointer hover or keyboard focus |
| `X`, `Y`, `W`, `H` | Bounds in logical pixels |

A button or menu command can activate without changing a value. A combo box can open and move its highlight without changing the selection. Use `Changed` for the committed index. A selection made inside a deferred popup reaches the anchor on its next invocation. Cancelling an edit can set both `Cancelled` and `Changed` when the original text is restored.

```csharp
var save = ui.Button("Save");
ui.Tooltip(save, "Write the current document");
if (save.Activated)
    Save();

if (ui.ComboBox("theme", themes, ref themeIndex).Changed)
    ApplyTheme(themeIndex);
```

## Callbacks and timing

Use the simple callback for a container. A panel runs its body immediately. Windows and popups queue their bodies for later in the frame. A tab bar invokes the selected body after it has seen the headers. Menus can measure content before drawing it, so put side effects behind response checks.

A visible floating or docked window runs its body once per frame. Collapsed windows and inactive dock tabs skip their bodies. Scrollbar visibility uses the current content height. The space reserved for the scrollbar adjusts on the next frame, so the callback can observe a width change then.

```csharp
ui.Panel(320f, panel =>
{
    panel.Heading("Settings");
    panel.Checkbox("Show grid", ref showGrid);
});
```

Where profiling shows closure allocations, pass explicit state before a `static` lambda. This is also available on `Frame` and `Id`.

```csharp
ui.Window("Inspector", inspectorWindow, 320f, selected, static (body, item) =>
{
    body.Label(item.Name);
    body.Checkbox("Visible", ref item.Visible);
});
```

A queued callback can box value-type state. Pass an existing reference type to avoid that cost. For host input and rendering, see the [backend guide](backends.md).
