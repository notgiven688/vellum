using System.Numerics;
using Vellum.Rendering;
using Vellum.SoftwareRendering;
using Xunit;

namespace Vellum.Tests;

public sealed class SoftwareRendererTests
{
    [Fact]
    public void FractionalClipPreservesBothPartiallyCoveredEdges()
    {
        using var renderer = new SoftwareRenderer(80, 80);
        var painter = new Painter();
        painter.PushClip(1, 1, 4, 4);
        painter.FillRect(0, 0, 10, 10, Color.Red);
        painter.PopClip();
        renderer.BeginFrame(new RenderFrameInfo(64, 64, 80, 80));
        renderer.Render(painter.RenderList);
        renderer.EndFrame();

        Assert.Equal(Color.Transparent, renderer.GetPixel(0, 0));
        Assert.Equal(Color.Red, renderer.GetPixel(1, 1));
        Assert.Equal(Color.Red, renderer.GetPixel(6, 6));
        Assert.Equal(Color.Transparent, renderer.GetPixel(7, 7));
    }

    [Fact]
    public void TranslucentLcdQuadAppliesTintAlphaOncePerPixel()
    {
        using var renderer = new SoftwareRenderer(8, 8, new Color(40, 40, 40));
        Span<byte> rgba = stackalloc byte[] { 255, 128, 64, 255 };
        int texture = renderer.CreateTexture(rgba, 1, 1);
        rgba.Clear();

        var painter = new Painter();
        painter.AddTexturedQuad(0, 0, 8, 8, texture, 0, 0, 1, 1, new Color(200, 120, 80, 128), lcd: true);
        renderer.BeginFrame(new RenderFrameInfo(8, 8));
        renderer.Render(painter.RenderList);
        renderer.EndFrame();

        var expected = new Color(120, 60, 45);
        Assert.Equal(expected, renderer.GetPixel(1, 3));
        Assert.Equal(expected, renderer.GetPixel(3, 3));
        Assert.Equal(expected, renderer.GetPixel(3, 1));
    }

    [Fact]
    public void AdjacentTrianglesCoverEachPixelCenterExactlyOnce()
    {
        using var renderer = new SoftwareRenderer(10, 10, Color.Black);
        var painter = new Painter();
        var tint = new Color(200, 200, 200, 128);
        painter.FillRect(0.5f, 0.5f, 4, 8, tint);
        painter.FillRect(4.5f, 0.5f, 4, 8, tint);
        renderer.BeginFrame(new RenderFrameInfo(10, 10));
        renderer.Render(painter.RenderList);
        renderer.EndFrame();

        for (int y = 0; y < 10; y++)
        for (int x = 0; x < 10; x++)
            Assert.Equal(x < 8 && y < 8 ? new Color(100, 100, 100) : Color.Black, renderer.GetPixel(x, y));
    }

    [Fact]
    public void TextureUploadsRequirePositiveDimensionsAndTightlyPackedRgba()
    {
        using var renderer = new SoftwareRenderer(1, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => renderer.CreateTexture([], 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => renderer.CreateTexture([], 1, -1));
        Assert.Throws<ArgumentException>(() => renderer.CreateTexture([1, 2, 3], 1, 1));
        Assert.Throws<ArgumentException>(() => renderer.CreateTexture([1, 2, 3, 4, 5], 1, 1));
    }

    [Fact]
    public void ExpandingAtlasDoesNotChangeEarlierTextInTheSameFrame()
    {
        using var renderer = new SoftwareRenderer(180, 90);
        using var ui = new Ui(renderer) { Lcd = false, RootPadding = 0 };
        Response first = default;
        ui.Frame(180, 90, Vector2.Zero, default, frame => first = frame.Label("Hello"));
        int byteCount = (int)first.H * renderer.Width * 4;
        byte[] expected = renderer.Pixels[..byteCount];
        Assert.Contains(expected, value => value != 0);

        ui.Frame(180, 90, Vector2.Zero, default, frame =>
        {
            frame.Label("Hello");
            frame.Label("Grüße");
            frame.Label("Café");
        });

        Assert.Equal(expected, renderer.Pixels[..byteCount]);
    }

    [Fact]
    public void SoftwareRendererRasterizesSolidTriangles()
    {
        using var renderer = new SoftwareRenderer(24, 24);
        var painter = new Painter();
        painter.FillTriangle(new Vector2(4, 4), new Vector2(20, 4), new Vector2(4, 20), Color.Red);

        renderer.BeginFrame(new RenderFrameInfo(24, 24));
        renderer.Render(painter.RenderList);
        renderer.EndFrame();

        Assert.Equal(Color.Red, renderer.GetPixel(7, 7));
        Assert.Equal(Color.Transparent, renderer.GetPixel(22, 22));
    }

    [Fact]
    public void SoftwareRendererSamplesTexturesAndAppliesClip()
    {
        using var renderer = new SoftwareRenderer(20, 20);
        int texture = renderer.CreateTexture(
        [
            255, 255, 255, 255,
            255, 255, 255, 255,
            255, 255, 255, 255,
            255, 255, 255, 255
        ], 2, 2);

        var painter = new Painter();
        painter.PushClip(4, 4, 8, 8);
        painter.AddTexturedQuad(2, 2, 16, 16, texture, 0, 0, 1, 1, Color.Blue);
        painter.PopClip();

        renderer.BeginFrame(new RenderFrameInfo(20, 20));
        renderer.Render(painter.RenderList);
        renderer.EndFrame();

        Assert.Equal(Color.Blue, renderer.GetPixel(6, 6));
        Assert.Equal(Color.Transparent, renderer.GetPixel(14, 6));
    }

    [Fact]
    public void SoftwareRendererRendersVellumWidgetsAndExportsPng()
    {
        using var renderer = new SoftwareRenderer(260, 120, new Color(30, 30, 30));
        var ui = new Ui(renderer)
        {
            Font = UiFonts.DefaultSans,
            DefaultFontSize = 18f,
            Lcd = false
        };

        bool isChecked = true;
        ui.Frame(260, 120, new Vector2(34, 30), default, frame =>
        {
            frame.Button("Save");
            frame.Checkbox("Enabled", ref isChecked);
        });

        Assert.Contains(renderer.Pixels.Chunk(4), px => px[3] != 0);
        Assert.Contains(renderer.Pixels.Chunk(4), px => px[0] != renderer.ClearColor.R || px[1] != renderer.ClearColor.G || px[2] != renderer.ClearColor.B);

        byte[] png = renderer.ToPngBytes();
        Assert.Equal([137, 80, 78, 71, 13, 10, 26, 10], png[..8]);
        Assert.True(ContainsSequence(png, "IHDR"));
        Assert.True(ContainsSequence(png, "IDAT"));
        Assert.True(ContainsSequence(png, "IEND"));
    }

    [Fact]
    public void SoftwareRendererResizesFromFrameInfo()
    {
        using var renderer = new SoftwareRenderer(1, 1);

        renderer.BeginFrame(new RenderFrameInfo(10, 8, 20, 16));

        Assert.Equal(20, renderer.Width);
        Assert.Equal(16, renderer.Height);
        Assert.Equal(20 * 16 * 4, renderer.Pixels.Length);
    }

    private static bool ContainsSequence(byte[] bytes, string text)
    {
        byte[] needle = System.Text.Encoding.ASCII.GetBytes(text);
        for (int i = 0; i <= bytes.Length - needle.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < needle.Length; j++)
            {
                if (bytes[i + j] == needle[j]) continue;
                match = false;
                break;
            }

            if (match) return true;
        }

        return false;
    }
}
