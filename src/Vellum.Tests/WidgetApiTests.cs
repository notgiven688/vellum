using System.Numerics;
using Vellum.Rendering;
using Xunit;
using static Vellum.Tests.UiTestSupport;

namespace Vellum.Tests;

public sealed class WidgetApiTests
{
    [Fact]
    public void EditorsAndMetersFillTheirScopeWhileButtonsFitTheirContent()
    {
        using var ui = CreateUi(new UiTestRenderer());
        ui.Frame(500, 1400, Vector2.Zero, default, frame =>
        {
            using var scope = frame.FixedWidth(260);
            float gain = 0.5f;
            int count = 0;
            string text = "";
            Color color = Color.Blue;
            Assert.Equal(260, frame.Slider("Gain", ref gain, 0, 1).W);
            Assert.Equal(260, frame.Slider("Count", ref count, 0, 10).W);
            Assert.Equal(260, frame.Drag("Gain", ref gain).W);
            Assert.Equal(260, frame.Drag("Count", ref count).W);
            Assert.Equal(260, frame.ComboBox(1, ["A", "B"], ref count).W);
            Assert.Equal(260, frame.TextField(2L, ref text).W);
            var area = frame.TextArea(3UL, ref text, height: 85);
            Assert.Equal(260, area.W);
            Assert.Equal(85, area.H);
            Assert.Equal(260, frame.ProgressBar(gain).W);
            Assert.Equal(260, frame.Histogram([gain]).W);
            Assert.Equal(260, frame.ColorPicker("Color", ref color).W);
            Assert.Equal(260, frame.ColorPickerPopup("Accent", ref color).W);
            Assert.Equal(110, frame.TextField("short", ref text, width: 110).W);

            using var row = frame.Row();
            var button = frame.Button("Go");
            Assert.True(button.W < 260);
            var field = frame.TextField("after", ref text);
            Assert.Equal(button.W + frame.Theme.Gap, field.X);
            Assert.Equal(260, field.X + field.W);
        });
    }

    [Fact]
    public void IdScopesShareIdentityAcrossHandleAndCallbackForms()
    {
        using var ui = CreateUi(new UiTestRenderer());
        UiId key = Guid.NewGuid();
        string text = "";
        ui.Frame(300, 180, Vector2.Zero, default, frame =>
        {
            using (frame.Id(key))
                frame.RequestFocus(UiWidgetKind.TextField, 42);
            frame.Id(7, other => Assert.False(other.TextField(42, ref text).Focused));
            frame.Id(key, item => Assert.True(item.TextField(42, ref text).Focused));
        });

        ui.Frame(300, 180, Vector2.Zero, Input(text: "abc"), frame =>
        {
            frame.Id(key, 42, (item, id) => item.TextField(id, ref text));
        });
        Assert.Equal("abc", text);
    }

    [Fact]
    public void TextAndNumericIdsDoNotAliasInOneScope()
    {
        using var ui = CreateUi(new UiTestRenderer());
        ui.RequestFocus(UiWidgetKind.Button, 65);
        ui.Frame(320, 240, Vector2.Zero, Input(keys: [UiKey.Enter]), frame =>
        {
            Assert.False(frame.Button("A").Activated);
            Assert.True(frame.Button("Numeric", id: 65).Activated);
            Assert.NotEqual(UiId.FromInt64(65), UiId.FromUInt64(65));
        });
    }

    [Fact]
    public void RequiredIdsRejectDefaultValues()
    {
        using var ui = CreateUi(new UiTestRenderer());
        ui.Frame(300, 180, Vector2.Zero, default, frame =>
        {
            string text = "";
            int index = 0;
            float width = 40;
            Assert.Throws<ArgumentException>(() => frame.TextField(default, ref text));
            Assert.Throws<ArgumentException>(() => frame.TextArea(default, ref text));
            Assert.Throws<ArgumentException>(() => frame.ComboBox(default, ["A"], ref index));
            Assert.Throws<ArgumentException>(() => frame.Splitter(default, ref width));
            Assert.Throws<ArgumentException>(() => frame.Id(default, _ => { }));
        });
    }

    [Theory]
    [InlineData(UiKey.Space)]
    [InlineData(UiKey.Enter)]
    public void CommandsDistinguishKeyboardFromPointer(UiKey key)
    {
        using var ui = CreateUi(new UiTestRenderer());
        Response response = default;
        void Frame(UiInputState input) => ui.Frame(240, 120, new Vector2(8, 8), input,
            frame => response = frame.Button("Save"));

        ui.RequestFocus(UiWidgetKind.Button, "Save");
        Frame(Input(keys: [key]));
        Assert.True(response.Activated && response.Submitted);
        Assert.False(response.Clicked || response.Changed);

        Frame(Input(mouseButtons: [UiMouseButton.Left]));
        Assert.True(response.Pressed);
        Assert.False(response.Activated);
        Frame(default);
        Assert.True(response.Activated && response.Clicked);
        Assert.False(response.Submitted || response.Changed);
    }

    [Fact]
    public void ActivationDoesNotImplyASelectionChange()
    {
        using var ui = CreateUi(new UiTestRenderer());
        ui.Frame(300, 400, Vector2.Zero, Input(keys: [UiKey.Space]), frame =>
        {
            frame.RequestFocus(UiWidgetKind.Selectable, "Selected");
            var row = frame.Selectable("Selected", selected: true);
            Assert.True(row.Activated && row.Submitted);
            Assert.False(row.Changed || row.Clicked);

            frame.RequestFocus(UiWidgetKind.MenuItem, 17);
            var menu = frame.MenuItem(17, item => item.Label("Save"));
            Assert.True(menu.Activated && menu.Submitted);
            Assert.False(menu.Changed || menu.Clicked);

            bool enabled = false;
            frame.RequestFocus(UiWidgetKind.Checkbox, "Enabled");
            var check = frame.Checkbox("Enabled", ref enabled);
            Assert.True(enabled && check.Submitted && check.Changed && check.Toggled);
            Assert.False(check.Clicked);
        });
    }

    [Fact]
    public void FocusedComboBoxIgnoresKeysBehindAModal()
    {
        using var ui = CreateUi(new UiTestRenderer());
        int selected = 0;
        Response combo = default;
        void Draw(Ui frame)
        {
            combo = frame.ComboBox("mode", ["A", "B"], ref selected);
            frame.ModalPopup("confirm", 160, 100, body => body.Label("Continue?"));
        }

        ui.RequestFocus(UiWidgetKind.ComboBox, "mode");
        ui.Frame(320, 240, Vector2.Zero, default, Draw);
        Assert.True(combo.Focused);
        ui.OpenPopup("confirm");
        ui.Frame(320, 240, Vector2.Zero, Input(keys: [UiKey.Enter]), Draw);
        Assert.True(ui.IsPopupOpen("confirm"));
        Assert.False(combo.Focused || combo.Activated || combo.Opened);
    }

    [Theory]
    [InlineData(UiWidgetKind.Menu)]
    [InlineData(UiWidgetKind.ColorPickerPopup)]
    public void KeyboardCanDismissThePopupItsAnchorOpened(UiWidgetKind kind)
    {
        using var ui = CreateUi(new UiTestRenderer());
        Response anchor = default;
        Color color = Color.Blue;
        void Frame(UiInputState input) => ui.Frame(400, 480, new Vector2(390, 470), input, frame =>
        {
            anchor = kind == UiWidgetKind.Menu
                ? frame.Menu("Edit", content => content.MenuItem("Undo"))
                : frame.ColorPickerPopup("Edit", ref color, openOnHover: false);
        });

        ui.RequestFocus(kind, "Edit");
        Frame(Input(keys: [UiKey.Enter]));
        Assert.True(anchor.Opened && anchor.Submitted);
        Frame(Input(keys: [UiKey.Escape]));
        Assert.True(anchor.Closed && anchor.Cancelled);
        Assert.False(anchor.Activated || anchor.Changed);
        Frame(default);
        Assert.True(anchor.Focused);
        Assert.False(anchor.OpenChanged || anchor.Cancelled);
    }

    [Fact]
    public void ComboBoxReportsOpeningCommitAndCancelSeparately()
    {
        using var ui = CreateUi(new UiTestRenderer());
        Response response = default;
        int selected = 0;
        void Frame(UiKey key) => ui.Frame(300, 240, Vector2.Zero, Input(keys: [key]),
            frame => response = frame.ComboBox(42, ["A", "B"], ref selected));

        ui.RequestFocus(UiWidgetKind.ComboBox, 42);
        Frame(UiKey.Enter);
        Assert.True(response.Opened && response.Activated);
        Assert.False(response.Clicked || response.Changed);
        Frame(UiKey.Down);
        Assert.False(response.OpenChanged || response.Changed);
        Frame(UiKey.Enter);
        Assert.True(response.Closed && response.Changed && response.Submitted);
        Assert.Equal(1, selected);

        Frame(UiKey.Space);
        Frame(UiKey.Up);
        Frame(UiKey.Escape);
        Assert.True(response.Closed && response.Cancelled);
        Assert.False(response.Changed || response.Activated);
        Assert.Equal(1, selected);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    [InlineData(16777217)]
    public void IntegerEditorsPreserveExactValuesAndFormatAsIntegers(int initial)
    {
        using var ui = CreateUi(new UiTestRenderer());
        int slider = initial;
        int drag = initial;
        void Frame(UiInputState input) => ui.Frame(340, 140, Vector2.Zero, input, frame =>
        {
            frame.Slider("N", ref slider, int.MinValue, int.MaxValue, format: "{0:D}");
            frame.Drag("N", ref drag, speed: 0.1f, format: "{0:D}");
        });

        Frame(default);
        Assert.Equal(initial, slider);
        Assert.Equal(initial, drag);

        var key = initial == int.MaxValue ? UiKey.Left : UiKey.Right;
        int expected = initial == int.MaxValue ? initial - 1 : initial + 1;
        ui.RequestFocus(UiWidgetKind.Slider, "N");
        Frame(Input(keys: [key]));
        Assert.Equal(expected, slider);
        Assert.Equal(initial, drag);
        ui.RequestFocus(UiWidgetKind.Drag, "N");
        Frame(Input(keys: [key]));
        Assert.Equal(expected, drag);
    }

    [Fact]
    public void FractionalIntegerDragOnlyReportsCommittedChanges()
    {
        using var ui = CreateUi(new UiTestRenderer());
        int value = 0;
        Response result = default;
        void Frame(int x, UiInputState input = default) =>
            ui.Frame(300, 120, new Vector2(x, 10), input,
                frame => result = frame.Drag("Value", ref value, speed: 0.25f));

        var pressed = Input(mouseButtons: [UiMouseButton.Left]);
        Frame(2);
        Frame(30, pressed);
        Assert.False(result.Changed);
        Frame(31, pressed);
        Assert.False(result.Changed);
        Frame(33, pressed);
        Assert.True(result.Changed);
        Assert.Equal(1, value);
        Frame(33);
        Assert.False(result.Changed);
    }
}
