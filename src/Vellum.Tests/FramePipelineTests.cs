using System.Numerics;
using Vellum.Rendering;
using Vellum.SoftwareRendering;
using Xunit;
using static Vellum.Tests.UiTestSupport;

namespace Vellum.Tests;

public sealed class FramePipelineTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScrollbarTransitionsNeverReplayWindowContent(bool docked)
    {
        using var ui = CreateUi(new UiTestRenderer());
        var window = new WindowState(new Vector2(10, 10), new Vector2(250, 160));
        if (docked) ui.Docking = new DockingState();

        float Frame(int count)
        {
            int calls = 0;
            float width = 0;
            ui.Frame(640, 480, default, default, root =>
            {
                if (docked)
                {
                    root.DockSpace("dock", 250, 160);
                    root.DockWindow("dock", "test", DockPlacement.Center);
                }

                root.Window("Test", window, 250, body =>
                {
                    calls++;
                    width = body.AvailableWidth;
                    for (int i = 0; i < count; i++) body.Label("Item");
                }, resizable: true, id: "test");
            });
            Assert.Equal(1, calls);
            return width;
        }

        float full = Frame(1);
        Assert.Equal(full, Frame(50));
        float narrow = Frame(50);
        Assert.True(narrow < full);
        Assert.Equal(narrow, Frame(1));
        Assert.Equal(full, Frame(1));
    }

    [Fact]
    public void FractionalDpiWindowResizeReusesOneAtlas()
    {
        var renderer = new UiTestRenderer();
        using var ui = CreateUi(renderer);
        for (int w = 800; w < 864; w++)
        {
            var frame = new RenderFrameInfo(w, 600, (w * 5 + 2) / 4, 750);
            ui.Frame(frame, default, default, root => root.Label("Hello"));
            Assert.Equal(frame.MaxScale, ui.TextRasterScale);
        }
        Assert.Equal(1, renderer.CreateTextureCalls);
        Assert.Equal(0, renderer.DestroyTextureCalls);
    }

    [Fact]
    public void ManualScalesAreExactAndInactiveAtlasesAreReleased()
    {
        var renderer = new UiTestRenderer();
        using var ui = CreateUi(renderer);
        ui.AutoTextRasterScale = false;
        for (int i = 0; i < 20; i++)
        {
            ui.TextRasterScale = 1f + i / 1024f;
            ui.Frame(300, 180, default, default, frame => frame.Label("Same text"));
        }
        Assert.Equal(20, renderer.CreateTextureCalls);
        Assert.Equal(16, renderer.CreateTextureCalls - renderer.DestroyTextureCalls);

        for (int i = 0; i < 125; i++)
            ui.Frame(300, 180, default, default, frame => frame.Label("Same text"));
        Assert.Equal(1, renderer.CreateTextureCalls - renderer.DestroyTextureCalls);
        ui.TextRasterScale = 1f;
        ui.Frame(300, 180, default, default, frame => frame.Label("Same text"));
        Assert.Equal(21, renderer.CreateTextureCalls);
        Assert.All(renderer.LastRenderList!.Commands, command => Assert.Equal(21, command.TextureId));
    }

    [Fact]
    public void GrowingAtlasesUploadOncePerSizeAndResolveBatchesAcrossPanels()
    {
        var renderer = new UiTestRenderer();
        using var ui = CreateUi(renderer);
        string[] labels = "éß©ÜÖÄÅçñáàó".Select(c => c.ToString()).ToArray();
        void Draw(Ui root)
        {
            root.Label("Top");
            root.Panel(panel =>
            {
                foreach (string label in labels) panel.Label(label);
                panel.Label("Larger", size: 24f);
                panel.Label("Smaller");
            });
            root.Label("Bottom");
        }

        ui.Frame(360, 800, default, default, Draw);
        Assert.Equal(2, renderer.CreateTextureCalls);
        var first = renderer.LastRenderList!;
        Assert.Contains(first.Commands, command => command.TextureId == 1);
        Assert.Contains(first.Commands, command => command.TextureId == 2);
        Assert.All(first.Commands, command => Assert.InRange(command.TextureId, 0, 2));
        Assert.All(first.Vertices, vertex =>
        {
            Assert.InRange(vertex.Uv.X, 0, 1);
            Assert.InRange(vertex.Uv.Y, 0, 1);
        });

        ui.Frame(360, 800, default, default, Draw);
        Assert.Equal(2, renderer.CreateTextureCalls);
        Assert.Equal(first.Vertices, renderer.LastRenderList!.Vertices);
        Assert.Equal(first.Commands, renderer.LastRenderList.Commands);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GrowingAnAtlasKeepsCachedGlyphsAndEarlierCommandsIntact(bool lcd)
    {
        using var renderer = new SoftwareRenderer(300, 150);
        using var ui = new Ui(renderer) { Lcd = lcd, RootPadding = 0 };
        string extra = new(Enumerable.Range(0x100, 400).Select(i => (char)i).ToArray());
        void Draw(Ui frame)
        {
            frame.Label("Cached glyphs");
            frame.Label(extra);
            frame.Label("Cached glyphs");
        }
        for (int i = 0; i < 3; i++)
            ui.Frame(300, 150, default, default, frame => frame.Label("Cached glyphs"));
        byte[] before = renderer.Pixels[..(300 * 16 * 4)];
        ui.Frame(300, 150, default, default, Draw);
        Assert.Equal(before, renderer.Pixels[..before.Length]);
        byte[] expanded = renderer.Pixels.ToArray();
        ui.Frame(300, 150, default, default, Draw);
        Assert.Equal(expanded, renderer.Pixels);
    }
}
