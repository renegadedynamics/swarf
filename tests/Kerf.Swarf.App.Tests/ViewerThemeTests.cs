using System.Numerics;
using Avalonia.Styling;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The viewer's colours in each theme (C16): everything it draws is themed, and what must be read can be.</summary>
public sealed class ViewerThemeTests
{
    // WCAG's contrast ratio of two colours, from their relative luminance.
    private static double Contrast(Vector3 a, Vector3 b)
    {
        static double Channel(float c) => c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        static double Luminance(Vector3 v) => 0.2126 * Channel(v.X) + 0.7152 * Channel(v.Y) + 0.0722 * Channel(v.Z);
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    [Fact]
    public void The_dark_theme_leaves_none_of_the_light_themes_colours_behind()
    {
        var light = new ViewerColours();
        var dark = Tokens.ViewerColours(ThemeVariant.Dark);
        foreach (var p in typeof(ViewerColours).GetProperties().Where(p => p.PropertyType == typeof(Vector3)))
        {
            Assert.True(!Equals(p.GetValue(light), p.GetValue(dark)), $"{p.Name} is the light theme's colour in the dark theme");
        }
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void Text_can_be_read_and_lines_seen_on_what_theyre_drawn_on(string theme)
    {
        var c = Tokens.ViewerColours(theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        Assert.InRange(Contrast(c.CubeText, c.Button), 4.5, 21);    // a button's label in the toolbar or the list
        Assert.InRange(Contrast(c.CubeText, c.CubeFace), 4.5, 21);  // the view cube's labels
        Assert.InRange(Contrast(c.HoverText, c.Hover), 4.5, 21);    // a hovered button's label
        Assert.InRange(Contrast(c.Edge, c.Face), 3, 21);            // edges on faces
        Assert.InRange(Contrast(c.Hatch, c.Cap), 2, 21);            // a section's hatching on its caps
        Assert.InRange(Contrast(c.Pivot, c.Background), 3, 21);     // the orbit's pivot
        Assert.InRange(Contrast(c.Button, c.CubeFace), 1.05, 21);   // a button stands out from its panel
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void The_axes_are_red_green_and_blue_each_lettered_readably_and_told_apart_by_more_than_hue(string theme)
    {
        var c = Tokens.ViewerColours(theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        Assert.True(c.AxisX.X > c.AxisX.Y && c.AxisX.X > c.AxisX.Z, "X is red");
        Assert.True(c.AxisY.Y > c.AxisY.X && c.AxisY.Y > c.AxisY.Z, "Y is green");
        Assert.True(c.AxisZ.Z > c.AxisZ.X && c.AxisZ.Z > c.AxisZ.Y, "Z is blue");
        foreach (var axis in new[] { c.AxisX, c.AxisY, c.AxisZ })
        {
            Assert.InRange(Contrast(c.Background, axis), 4.5, 21); // its letter, in the background colour, on its pill
        }

        // Red and green differ in lightness too, for those who can't tell them apart by hue (and the letters say anyway).
        Assert.InRange(Contrast(c.AxisX, c.AxisY), 1.25, 21);
        Assert.InRange(Contrast(c.Warning, c.CubeFace), 3, 21);    // the bed's warning, on its pill
        Assert.InRange(Contrast(c.Grid, c.Background), 3, 21);     // the grid's colour, before it's made translucent
    }
}
