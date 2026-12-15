using System.Numerics;
using Vellum.Rendering;
using Xunit;
using static Vellum.Tests.UiTestSupport;

namespace Vellum.Tests;

public sealed class UiSwitchTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SwitchDefaultsPreserveBothPresets(bool light)
    {
        var theme = light ? ThemePresets.Light() : ThemePresets.Dark();
        AssertSwitch(theme, false, theme.TextSecondary, theme.ToggleBg, theme.ToggleBorder);
        AssertSwitch(theme, false, theme.TextPrimary, theme.ToggleBgHover, theme.ToggleBorderHover, hover: true);
        AssertSwitch(theme, false, theme.TextPrimary, theme.ToggleBgPressed, theme.FocusBorder, press: true);
        AssertSwitch(theme, true, Color.White, theme.Accent.WithAlpha(120), theme.ToggleBorderActive);
        AssertSwitch(theme, true, Color.White, theme.Accent.WithAlpha(132), theme.ToggleBorderActive, hover: true);
        AssertSwitch(theme, true, Color.White.WithAlpha(245), theme.Accent.WithAlpha(112), theme.FocusBorder, press: true);
        AssertSwitch(theme, true, theme.TextSecondary.WithAlpha(140), theme.ToggleBg.WithAlpha(140),
            theme.ToggleBorder.WithAlpha(140), enabled: false);
    }

    [Fact]
    public void SwitchOverridesRespectAlphaAndKeepInteractionColors()
    {
        var thumb = new Color(120, 124, 126);
        var hover = new Color(50, 52, 54);
        var thumbOn = new Color(250, 254, 240, 218);
        var track = new Color(224, 225, 226, 98);
        var trackOn = new Color(245, 134, 30, 180);
        var border = new Color(170, 172, 174);
        var theme = new Theme
        {
            SwitchThumb = thumb,
            SwitchThumbHover = hover,
            SwitchThumbActive = thumbOn,
            SwitchTrack = track,
            SwitchTrackActive = trackOn,
            SwitchBorder = border
        };

        AssertSwitch(theme, false, thumb, track, border);
        AssertSwitch(theme, false, hover, theme.ToggleBgHover, theme.ToggleBorderHover, hover: true);
        AssertSwitch(theme, false, hover, theme.ToggleBgPressed, theme.FocusBorder, press: true);
        AssertSwitch(theme, true, thumbOn, trackOn, theme.ToggleBorderActive);
        AssertSwitch(theme, true, thumbOn, trackOn, theme.ToggleBorderActive, hover: true);
        AssertSwitch(theme, true, thumbOn, trackOn, theme.FocusBorder, press: true);
        AssertSwitch(theme, false, thumb.WithAlpha(140), track, border.WithAlpha(140), enabled: false);
    }

    [Fact]
    public void SwitchOverridesLeaveLabelsAndOtherTogglesAloneAndCanBeCleared()
    {
        var renderer = new UiTestRenderer();
        using var ui = CreateUi(renderer);
        var theme = ui.Theme;
        theme.SwitchThumb = Color.Red;
        theme.SwitchTrack = Color.Green;
        theme.SwitchBorder = Color.Blue;
        bool value = false;
        var outside = new Vector2(250, 120);
        void DrawSwitch() => ui.Frame(300, 150, outside, default, frame => frame.Switch("Sync", ref value));

        DrawSwitch();
        Assert.True(HasVertexColor(renderer.LastRenderList, theme.TextPrimary));
        ui.Frame(300, 150, outside, default, frame =>
        {
            frame.Checkbox("Visible", ref value);
            frame.RadioButton("Daily", selected: false);
        });
        Assert.True(HasVertexColor(renderer.LastRenderList, theme.ToggleBg));
        Assert.True(HasVertexColor(renderer.LastRenderList, theme.ToggleBorder));
        Assert.False(HasVertexColor(renderer.LastRenderList, Color.Red));
        Assert.False(HasVertexColor(renderer.LastRenderList, Color.Green));
        Assert.False(HasVertexColor(renderer.LastRenderList, Color.Blue));

        theme.SwitchThumb = Color.Transparent;
        DrawSwitch();
        Assert.False(HasVertexColor(renderer.LastRenderList, theme.TextSecondary));

        theme.SwitchThumb = theme.SwitchTrack = theme.SwitchBorder = null;
        theme.TextSecondary = new Color(81, 87, 90);
        theme.ToggleBg = new Color(230, 231, 235);
        theme.ToggleBorder = new Color(160, 162, 166);
        DrawSwitch();
        Assert.True(HasVertexColor(renderer.LastRenderList, theme.TextSecondary));
        Assert.True(HasVertexColor(renderer.LastRenderList, theme.ToggleBg));
        Assert.True(HasVertexColor(renderer.LastRenderList, theme.ToggleBorder));
    }

    private static void AssertSwitch(Theme theme, bool on, Color thumb, Color track, Color border,
        bool hover = false, bool press = false, bool enabled = true)
    {
        var renderer = new UiTestRenderer();
        using var ui = CreateUi(renderer);
        ui.Theme = theme;
        var mouse = hover || press ? new Vector2(4, 4) : new Vector2(100, 40);
        var input = press ? Input(mouseButtons: [UiMouseButton.Left]) : default;
        ui.Frame(120, 60, mouse, input, frame => frame.Switch("", ref on, enabled: enabled, id: "switch"));

        var colors = renderer.LastRenderList!.Vertices.Select(v => v.Color).Distinct().ToArray();
        Assert.Contains(thumb, colors);
        Assert.Contains(track, colors);
        Assert.Contains(border, colors);
    }
}
