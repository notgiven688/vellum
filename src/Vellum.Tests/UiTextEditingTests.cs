using System.Numerics;
using Xunit;
using static Vellum.Tests.UiTestSupport;

namespace Vellum.Tests;

public sealed class UiTextEditingTests
{
    [Fact]
    public void UnchangedTextAreaDoesNotAllocateAfterWarmup()
    {
        using var ui = new Ui(new NoopRenderer()) { Lcd = false };
        string text = "one\ntwo\nthree\nfour\nfive\nsix\nseven\neight\nnine\nten";
        Action<Ui> draw = frame => frame.TextArea("Notes", ref text, 200, 200);
        for (int i = 0; i < 20; i++)
            ui.Frame(320, 240, Vector2.Zero, default, draw);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
            ui.Frame(320, 240, Vector2.Zero, default, draw);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void TextAreaNavigationCountsClustersAndEmptyLinesAcrossEdits()
    {
        using var ui = CreateUi(new UiTestRenderer());
        string text = "e\u0301\r\n\r\n👩‍💻\n";
        ui.RequestFocus(UiWidgetKind.TextArea, "Notes");
        void Frame(UiInputState input) => ui.Frame(200, 100, Vector2.Zero, input,
            frame => frame.TextArea("Notes", ref text, 180, 80));

        Frame(Input(ctrl: true, keys: [UiKey.End]));
        Frame(Input(text: "last"));
        Frame(Input(keys: [UiKey.Up]));
        Frame(Input(keys: [UiKey.Home]));
        Frame(Input(keys: [UiKey.Delete]));
        Assert.Equal("e\u0301\n\n\nlast", text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextAreaKeepsWheelPositionUntilCaretNavigation(bool readOnly)
    {
        var renderer = new UiTestRenderer();
        using var ui = CreateUi(renderer);
        string text = "Top\n\n\n\n\n\n\n\n";
        void Frame(UiInputState input = default) =>
            ui.Frame(200, 120, new Vector2(30, 20), input,
                frame => frame.TextArea("Notes", ref text, 160, 60, readOnly: readOnly));

        ui.RequestFocus(UiWidgetKind.TextArea, "Notes");
        Frame();
        Assert.True(HasVertexColor(renderer.LastRenderList, ui.Theme.TextPrimary));
        Frame(Input(wheel: new Vector2(0, -3)));
        Assert.False(HasVertexColor(renderer.LastRenderList, ui.Theme.TextPrimary));
        Frame();
        Assert.False(HasVertexColor(renderer.LastRenderList, ui.Theme.TextPrimary));
        Frame(Input(keys: [UiKey.Right]));
        Assert.True(HasVertexColor(renderer.LastRenderList, ui.Theme.TextPrimary));
    }

    [Theory]
    [InlineData(UiWidgetKind.TextField)]
    [InlineData(UiWidgetKind.TextArea)]
    public void EndCaretFitsInsideTheTextClip(UiWidgetKind kind)
    {
        var renderer = new UiTestRenderer();
        using var ui = CreateUi(renderer);
        string text = "A long line that needs to scroll";
        const float width = 90;
        ui.RequestFocus(kind, "Value");
        ui.Frame(200, 120, Vector2.Zero, Input(keys: [UiKey.End]), frame =>
        {
            if (kind == UiWidgetKind.TextField)
                frame.TextField("Value", ref text, width);
            else
                frame.TextArea("Value", ref text, width, 60);
        });

        var caret = VerticesWithColor(renderer.LastRenderList, ui.Theme.TextFieldCaret);
        Assert.NotEmpty(caret);
        float right = width - ui.Theme.BorderWidth - ui.Theme.TextFieldPadding.Right;
        Assert.InRange(caret.Max(vertex => vertex.Pos.X), right - 0.001f, right + 0.001f);
    }

    [Fact]
    public void TextFieldFiltersConsecutiveLeadingControlsOnPaste()
    {
        var platform = new UiTestPlatform { ClipboardText = "\r\n\tHello\nWorld" };
        using var ui = CreateUi(new UiTestRenderer(), platform);
        string text = "";
        ui.RequestFocus(UiWidgetKind.TextField, "Name");
        ui.Frame(200, 100, Vector2.Zero, Input(ctrl: true, keys: [UiKey.V]),
            frame => frame.TextField("Name", ref text, 180));

        Assert.Equal("HelloWorld", text);
    }

    [Theory]
    [InlineData("e\u0301")]
    [InlineData("👩‍💻")]
    [InlineData("🇩🇪")]
    public void BackspaceRemovesOneWholeTextElement(string element)
    {
        using var ui = CreateUi(new UiTestRenderer());
        string text = "A" + element + "B";
        ui.RequestFocus(UiWidgetKind.TextField, "Name");
        foreach (var key in new[] { UiKey.End, UiKey.Left, UiKey.Backspace })
            ui.Frame(200, 100, Vector2.Zero, Input(keys: [key]),
                frame => frame.TextField("Name", ref text, 180));

        Assert.Equal("AB", text);
    }

    [Fact]
    public void InsertingCombiningMarkKeepsCaretBeforeNextLetter()
    {
        using var ui = CreateUi(new UiTestRenderer());
        string text = "ab";
        ui.RequestFocus(UiWidgetKind.TextArea, "Notes");
        void Frame(UiInputState input) => ui.Frame(200, 100, Vector2.Zero, input,
            frame => frame.TextArea("Notes", ref text, 180, 80));

        Frame(Input(keys: [UiKey.Right]));
        Frame(Input(text: "\u0301"));
        Frame(Input(text: "x"));
        Assert.Equal("a\u0301xb", text);
    }
}
