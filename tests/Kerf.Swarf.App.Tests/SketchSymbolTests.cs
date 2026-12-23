using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.State;
using Xunit;
using Kerf.Geometry;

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
        Part pin = new Cylinder(6, 10), quarter = new Cylinder(10, 5, sweepAngle: Angle.FromDegrees(90));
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
        var rim = Enumerable.Range(0, cylinder.Edges().Count).First(i => cylinder.Edges()[i].GeometryKind == GeometryKind.Circle);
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

    /// <summary>The tools' names, keys and hints in the bar (the app's own text), for every tool and every step of it, the
    /// polygon's and the fillet's words included, are in the typeface the browser has (the hint's − is U+2212).</summary>
    [AvaloniaFact]
    public void Every_tools_name_key_and_hint_is_in_the_apps_typeface()
    {
        var inter = new Typeface(new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter")).GlyphTypeface;
        foreach (var (tool, label) in Views.ModelView.SketchTools)
        {
            var keys = KeyTable.Defaults.Shown(SwarfKeys.Tool(tool));
            Shown(inter, $"{label} ({keys})", "A tool's button");
            foreach (var round in new[] { false, true })
            {
                for (var clicks = 0; clicks < 3; clicks++)
                {
                    var m = new SketchMode(Core.Graphs.NodeId.New(), tool, [.. Enumerable.Repeat(new SketchClick(new Kerf.Geometry.Point2D(0, 0), null), clicks)], [], false)
                    {
                        Circumscribed = round, Chosen = clicks == 2 ? ["a", "b"] : [],
                    };
                    Shown(inter, m.Hint, "A tool's hint");
                    Shown(inter, SketchCommands.SizeLabel(m) ?? "", "A size's label");
                }
            }
        }

        Shown(inter, new SketchLost("Trim", ["Length: a = 40 mm", "Coincident: a.end and b.start"], Core.Graphs.Graph.Empty).Text, "What a tool took away");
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

    /// <summary>
    /// The symbols the viewer draws as lines (⊥, ∥) have ink where they go, in a label alone and beside a word, as the view's
    /// notes, toolbar and preview draw them; pictures of them in each theme's colours land in the test output's screenshots
    /// folder, to be looked at.
    /// </summary>
    [AvaloniaFact]
    public void The_symbols_drawn_as_lines_have_ink_and_are_pictured()
    {
        string[] labels = ["⊥", "∥", "⊥ Perpendicular", "∥ Parallel", "H", "T"];
        const int width = 120, height = 22;
        var (rgba, w, h) = Kerf.Swarf.Viewer.Drawing.AvaloniaLabels.Draw(labels, width, height, 11 * 2, left: true);
        int Ink(int cell, int from, int to)
        {
            var ink = 0;
            for (var y = 0; y < h; y++)
            {
                for (var x = cell * width + from; x < cell * width + to; x++)
                {
                    ink += rgba[(y * w + x) * 4 + 3] > 128 ? 1 : 0;
                }
            }

            return ink;
        }

        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        foreach (var (theme, back, fore) in new[] { ("light", (255, 255, 255), (30, 30, 30)), ("dark", (32, 32, 34), (235, 235, 235)) })
        {
            using var bitmap = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(w, h), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Rgba8888, Avalonia.Platform.AlphaFormat.Opaque);
            using (var buffer = bitmap.Lock())
            {
                var pixels = new byte[w * h * 4];
                for (var i = 0; i < w * h; i++)
                {
                    var a = rgba[i * 4 + 3] / 255.0;
                    pixels[i * 4] = (byte)(back.Item1 + (fore.Item1 - back.Item1) * a);
                    pixels[i * 4 + 1] = (byte)(back.Item2 + (fore.Item2 - back.Item2) * a);
                    pixels[i * 4 + 2] = (byte)(back.Item3 + (fore.Item3 - back.Item3) * a);
                    pixels[i * 4 + 3] = 255;
                }

                System.Runtime.InteropServices.Marshal.Copy(pixels, 0, buffer.Address, pixels.Length);
            }

            bitmap.Save(Path.Combine(folder, $"sketch-symbols-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }

        // The symbol alone, and at the start of its label: ink in its first em, as much as a capital letter has, give or take.
        var capital = Ink(4, 0, 18);
        foreach (var cell in new[] { 0, 1, 2, 3 })
        {
            var ink = Ink(cell, 0, 18);
            Assert.True(ink > capital / 4, $"\"{labels[cell]}\" has {ink} pixels of ink where its symbol goes (H has {capital}).");
        }
    }
}
