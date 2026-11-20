using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every symbol sketch mode draws is in the app's typeface (Inter, C16), which is the only one the browser has: a symbol
/// it hasn't got is drawn as an empty box there, so the constraint it stands for can't be told (◎, ∈, ⚓ and ⌀ were). The
/// viewer draws ⊥ and ∥ itself, as lines, so those may be in what it draws, never in the app's own text.
/// </summary>
public sealed class SketchSymbolTests
{
    // Text the viewer draws: each character in the app's typeface, or one of the symbols the viewer draws as lines.
    private static void Drawn(GlyphTypeface inter, string text, string where) => Drawn(inter, text, where, Kerf.Swarf.Viewer.Drawing.AvaloniaLabels.DrawnSymbols);

    // Text the app shows in its own controls (the palette, the measure panel): every character in the typeface.
    private static void Shown(GlyphTypeface inter, string text, string where) => Drawn(inter, text, where, new HashSet<char>());

    private static void Drawn(GlyphTypeface inter, string text, string where, IReadOnlySet<char> drawn)
    {
        var missing = text.Where(c => !char.IsWhiteSpace(c) && !drawn.Contains(c) && !inter.CharacterToGlyphMap.TryGetGlyph(c, out _)).ToList();
        Assert.True(missing.Count == 0, $"{where} \"{text}\" has {string.Join(" ", missing)}, which the app's typeface hasn't got.");
    }

    /// <summary>The measure tool's words (C25) are shown both in the view's pills and in the measure panel's text, so every
    /// character is the typeface's own: its diameters are Ø, as the sketch's are (⌀ was drawn as an empty box).</summary>
    [AvaloniaFact]
    public void The_measure_tools_words_are_in_the_apps_typeface()
    {
        var inter = new Typeface(new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter")).GlyphTypeface;
        Part pin = new Cylinder(6, 10), quarter = new Cylinder(10, 5, arcSize: 90);
        foreach (var (part, name) in new[] { (pin, "pin"), (quarter, "quarter") })
        {
            ModelShape shape = part;
            var edges = shape.Edges();
            for (var i = 0; i < edges.Count; i++)
            {
                var m = Measuring.Picks(part, [new Kerf.Swarf.Scene.ElementRef("x", Kerf.Swarf.Scene.ElementKind.Edge, i)], Kerf.Swarf.Core.Values.Settings.Default, name);
                Shown(inter, m.Title + m.Headline, "A measurement");
                foreach (var r in m.Readings)
                {
                    Shown(inter, r.Label + string.Concat(r.Figures.Select(f => f.Text)) + r.Note, "A measurement's reading");
                }

                if (m.Mark is { } mark)
                {
                    Drawn(inter, mark.Label, "A measurement's pill");
                }
            }
        }

        ModelShape cylinder = pin;
        var rim = Enumerable.Range(0, cylinder.Edges().Count).First(i => cylinder.Edges()[i].GeomType == GeomType.Circle);
        var headline = Measuring.Picks(pin, [new Kerf.Swarf.Scene.ElementRef("x", Kerf.Swarf.Scene.ElementKind.Edge, rim)], Kerf.Swarf.Core.Values.Settings.Default, "pin").Headline;
        Assert.Contains(Kerf.Swarf.State.SketchView.DiameterMark, headline, StringComparison.Ordinal);
    }

    /// <summary>The sketch's palette items, the app's own text, are in the typeface: the symbols the viewer draws as lines
    /// (⊥, ∥) are never in them.</summary>
    [AvaloniaFact]
    public void The_sketch_palettes_words_are_in_the_apps_typeface()
    {
        var inter = new Typeface(new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter")).GlyphTypeface;
        foreach (var r in SketchCommands.Relations)
        {
            Shown(inter, $"{r.Name} {r.Needs}", "A palette item");
        }
    }

    [AvaloniaFact]
    public void Every_constraints_symbol_and_label_is_in_the_apps_typeface()
    {
        var inter = new Typeface(new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter")).GlyphTypeface;
        foreach (var r in SketchCommands.Relations)
        {
            Drawn(inter, r.Label, "The toolbar's label");
        }

        foreach (var symbol in SketchView.Symbols.Values)
        {
            Drawn(inter, symbol, "The view's symbol");
        }

        foreach (var words in SketchCommands.InferenceWords)
        {
            Drawn(inter, words, "The preview's words");
        }

        Drawn(inter, SketchView.DiameterMark + "12", "A diameter's value");
    }
}
