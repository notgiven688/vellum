using System.Numerics;
using Vellum.Rendering;
using Xunit;
using static Vellum.Tests.UiTestSupport;

namespace Vellum.Tests;

public sealed class VirtualListTests
{
    [Fact]
    public void VirtualListDrawsOnlyVisibleRowsAndClampsAfterShrinking()
    {
        using var ui = CreateUi(new UiTestRenderer());
        ui.Theme.BorderWidth = 0;
        ui.Theme.ScrollWheelStep = 12;
        var rows = new List<int>();
        Response Frame(int count, float wheel = 0)
        {
            rows.Clear();
            Response result = default;
            ui.Frame(300, 200, new Vector2(10, 10), Input(wheel: new Vector2(0, wheel)), root =>
            {
                result = root.VirtualList("objects", count, 24, rows,
                    static (row, index, visible) => visible.Add(index), height: 48);
            });
            return result;
        }

        var list = Frame(10_000);
        Assert.Equal(300, list.W);
        Assert.Equal(48, list.H);
        Assert.Equal([0, 1], rows);
        Assert.True(Frame(10_000, -1).Changed);
        Assert.Equal([0, 1, 2], rows);
        Assert.True(Frame(10_000, -100_000).Changed);
        Assert.Equal([9998, 9999], rows);
        Assert.True(Frame(1).Changed);
        Assert.Equal([0], rows);
        Frame(0);
        Assert.Empty(rows);
    }

    [Fact]
    public void RowClipsAndIdentityFollowTheIndexWhileScrolling()
    {
        var renderer = new UiTestRenderer();
        using var ui = CreateUi(renderer);
        ui.Theme.BorderWidth = 0;
        ui.Theme.ScrollWheelStep = 16;
        int focused = -1;
        int clicked = -1;
        void Frame(UiInputState input)
        {
            focused = -1;
            ui.Frame(300, 200, new Vector2(4, 19), input, root =>
            {
                root.VirtualList("a", 100, 16, (row, i) =>
                {
                    var button = row.Button("Same");
                    if (button.Focused) focused = i;
                    if (button.Activated) clicked = i;
                }, height: 48);
                root.VirtualList("b", 100, 16, (row, i) => row.Button("Same"), height: 48);
            });
        }

        Frame(Input(mouseButtons: [UiMouseButton.Left]));
        Assert.Equal(1, focused);
        Frame(default);
        Assert.Equal(1, clicked);
        Frame(Input(wheel: new Vector2(0, -1)));
        Assert.Equal(1, focused);
        Frame(Input(wheel: new Vector2(0, -2)));
        Assert.Equal(-1, focused);
        Assert.Equal(0, ui.FocusedId);
    }

    [Fact]
    public void VirtualListRespectsOuterClippingDisabledStateAndLayout()
    {
        using var ui = CreateUi(new UiTestRenderer());
        ui.Theme.BorderWidth = 0;
        int calls = 0;
        ui.Frame(320, 240, default, default, root =>
        {
            root.Panel(250, 60, panel =>
            {
                var response = panel.VirtualList("list", 100, 30, (row, i) =>
                {
                    Assert.True(row.Button("Action").Disabled);
                    calls++;
                }, height: 500, width: 180, enabled: false);
                Assert.Equal(180, response.W);
            });
            Assert.InRange(calls, 1, 2);
            Assert.Equal(60 + root.Theme.Gap, root.Label("After").Y);
        });
    }

    [Fact]
    public void VirtualListRejectsInvalidSizesAndRestoresScopesOnExceptions()
    {
        using var ui = CreateUi(new UiTestRenderer());
        ui.Frame(320, 240, default, default, root =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => root.VirtualList("bad", -1, 20, (_, _) => { }));
            Assert.Throws<ArgumentOutOfRangeException>(() => root.VirtualList("bad", 10, 0, (_, _) => { }));
            Assert.Throws<ArgumentOutOfRangeException>(() => root.VirtualList("bad", 10, float.NaN, (_, _) => { }));
            Assert.Throws<ArgumentException>(() => root.VirtualList(default, 1, 20, (_, _) => { }));
            Assert.Throws<InvalidOperationException>(() => root.VirtualList("list", 10, 20,
                (_, _) => throw new InvalidOperationException(), enabled: false));
            var after = root.Button("After");
            Assert.False(after.Disabled);
            Assert.Equal(0, after.Y);
        });
    }
}
