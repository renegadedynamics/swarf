// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever text follows a path or its font is a file, so the exported program gives, refuses
// and warns as the node does.
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of a Text along a path, and of one in a font from a file. Between the markers only Kerf, System and LINQ are
/// used, and every type is written as the exported file's usings find it.
/// <para>
/// Kerf's own text on a path starts at a fraction of the path as Kerf runs it, and puts letters past its end without a word. Here the
/// letters are Kerf's, laid out by Kerf, and each is put on the path by Swarf: where the path starts and which way it runs is
/// what a maker expects of it (round the outside of a circle, read from its top), and text that doesn't fit is refused.
/// </para>
/// <para>
/// Kerf's text takes a font file by its path alone, and a document may hold the file itself (always, in the browser), so a
/// file's fonts are read here from its bytes.
/// </para>
/// </summary>
public static class Lettering
{
    // <exported>
    /// <summary>The path isn't one run of curves.</summary>
    public const string NoPath = "swarf.text-path";

    /// <summary>The text is longer than the path it follows, or runs off an end of it.</summary>
    public const string TooLong = "swarf.text-past-path";

    /// <summary>Text of several lines on a path.</summary>
    public const string OneLine = "swarf.text-one-line";

    /// <summary>Letters that lie on one another where a path bends tightly.</summary>
    public const string Overlap = "swarf.text-letters-overlap";

    /// <summary>A font named that the file hasn't got.</summary>
    public const string NotInFile = "swarf.font-not-in-file";

    /// <summary>A file of several fonts, and none named.</summary>
    public const string Several = "swarf.font-several";

    /// <summary>A font whose letters are single lines, not shapes.</summary>
    public const string Strokes = "swarf.font-strokes";

    /// <summary>Text of a script read from right to left, which Kerf sets from left to right (Kerf #124).</summary>
    public const string RightToLeft = "swarf.text-right-to-left";

    /// <summary>What <see cref="RightToLeft"/> says, and what to try.</summary>
    public const string RightToLeftSaid = "This text has letters of a script read from right to left (Hebrew, Arabic and others). Every letter is set from left to right, in the order typed, and none is joined to the next.";

    /// <summary>What to do about it.</summary>
    public const string RightToLeftTry = "Check that it reads as you meant; if it doesn't, type it in the opposite order. For a script whose letters join, import a drawing of the words.";

    /// <summary>
    /// Whether a text has two letters or more, side by side, of a script read from right to left, by where Unicode puts them: one
    /// alone reads the same either way, its points and accents with it.
    /// </summary>
    public static bool ReadsLeftward(string text)
    {
        static bool Leftward(System.Text.Rune r) => r.Value is (>= 0x590 and <= 0x8FF) or (>= 0xFB1D and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFE) or (>= 0x10800 and <= 0x10FFF) or (>= 0x1E800 and <= 0x1EFFF);
        // A line's end, or a letter of another script, parts them; a space or a mark doesn't.
        var run = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (System.Text.Rune.IsLetter(rune))
            {
                run = Leftward(rune) ? run + 1 : 0;
                if (run > 1)
                {
                    return true;
                }
            }
            else if (rune.Value == '\n')
            {
                run = 0;
            }
        }

        return false;
    }

    /// <summary>A text as it is, the warning of one read from right to left kept, for the exported program.</summary>
    public static string Read(string text)
    {
        if (ReadsLeftward(text))
        {
            Warned.Add(RightToLeft, RightToLeftSaid);
        }

        return text;
    }

    /// <summary>
    /// The one font of a file, or the one named of a collection's; and what to warn of: a collection read with none named, whose
    /// first is used.
    /// </summary>
    public static (global::Kerf.Fonts.Font Font, string? Warning) FromFile(byte[] file, string face)
    {
        System.Collections.Generic.IReadOnlyList<global::Kerf.Fonts.Font> fonts;
        using (var stream = new System.IO.MemoryStream(file))
        {
            fonts = Warned.Value(global::Kerf.Fonts.Font.ReadCollection(stream));
        }

        static string Named(global::Kerf.Fonts.Font f) => string.IsNullOrWhiteSpace(f.FullName) ? $"{f.FamilyName} {f.StyleName}".Trim() : f.FullName;
        string Those() => $"{string.Join(", ", fonts.Take(12).Select(Named))}{(fonts.Count > 12 ? $" and {fonts.Count - 12} more" : "")}";
        var wanted = face.Trim();
        if (wanted.Length > 0)
        {
            return (fonts.FirstOrDefault(f => string.Equals(Named(f), wanted, System.StringComparison.OrdinalIgnoreCase))
                ?? throw new Refused(NotInFile, $"The file has no font called {wanted}: it has {Those()}.", "Name one of those, or leave it empty for the first."), null);
        }

        return (fonts[0], fonts.Count == 1 ? null : $"The file holds {fonts.Count} fonts, and the first, {Named(fonts[0])}, is used. Name one under Which font: {Those()}.");
    }

    /// <summary>An installed font, or Kerf's own Liberation Sans, as Kerf's text finds it: one that isn't installed is
    /// replaced, with Kerf's warning, and an italic the family hasn't is its upright letters slanted.</summary>
    public static (global::Kerf.Fonts.Font Font, double Slant) Installed(string family, global::Kerf.Fonts.FontStyle style)
    {
        var font = string.Equals(family, global::Kerf.Fonts.FontLibrary.DefaultFamily, System.StringComparison.OrdinalIgnoreCase)
            ? global::Kerf.Fonts.FontLibrary.Default(style)
            : Warned.Value(global::Kerf.Fonts.FontLibrary.System.Find(family, style));
        static bool Leans(global::Kerf.Fonts.FontStyle s) => s is global::Kerf.Fonts.FontStyle.Italic or global::Kerf.Fonts.FontStyle.BoldItalic;
        return (font, Leans(style) && !Leans(font.Style) ? 10 : 0);
    }

    /// <summary>Text in a font, on XY about the origin, as Kerf's own text is laid out.</summary>
    public static Sketch Flat(global::Kerf.Fonts.Font font, double slant, string text, double size, global::Kerf.Fonts.TextAlign across, global::Kerf.Fonts.TextAlign down) =>
        new(Letters(font, slant, text, size, across, down).SelectMany(l => l).SelectMany(l => new Sketch(new[] { l }).Faces()).Select(f => (Shape)f));

    /// <summary>The same, of a font as <see cref="OfFile"/> gives it to the exported program.</summary>
    public static Sketch Flat((global::Kerf.Fonts.Font Font, double Slant) font, string text, double size, global::Kerf.Fonts.TextAlign across, global::Kerf.Fonts.TextAlign down) =>
        Flat(font.Font, font.Slant, text, size, across, down);

    // The letters, a blank one leaving none: each all its own parts (an i its dot, a % its two rings, a quotation mark both
    // its strokes) as Kerf gives them, one shape to a character, and with it any accent written after it as a character of
    // its own, which the font puts over it.
    private static System.Collections.Generic.List<System.Collections.Generic.List<Shape>> Letters(global::Kerf.Fonts.Font font, double slant, string text, double size,
        global::Kerf.Fonts.TextAlign across, global::Kerf.Fonts.TextAlign down)
    {
        if (font.FamilyName.StartsWith("olf ", System.StringComparison.OrdinalIgnoreCase) || font.FamilyName.Contains("SingleLine", System.StringComparison.OrdinalIgnoreCase))
        {
            throw new Refused(Strokes, $"{font.FamilyName} is an engraving font: its letters are single lines with no width, so they make no shapes.",
                "Choose a font whose letters are outlines.");
        }

        var made = Warned.Value(global::Kerf.Fonts.TextShapes.Make(font, text, size,
            new global::Kerf.Fonts.TextOptions { HorizontalAlignment = across, VerticalAlignment = down, Slant = Angle.FromDegrees(slant) }));
        var shapes = made.Children.ToList();
        var drawn = text.EnumerateRunes().Select(c => c.Value)
            .Where(c => font.Outline(font.GlyphIndex(c)) is var outline && outline.TryGetValue(out var glyph) && glyph.Contours.Count > 0).ToList();
        var letters = new System.Collections.Generic.List<System.Collections.Generic.List<Shape>>();
        for (var i = 0; i < shapes.Count; i++)
        {
            var accent = drawn.Count == shapes.Count && System.Globalization.CharUnicodeInfo.GetUnicodeCategory(drawn[i]) is
                System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark or System.Globalization.UnicodeCategory.EnclosingMark;
            if (accent && letters.Count > 0)
            {
                letters[^1].Add(shapes[i]);
            }
            else
            {
                letters.Add([shapes[i]]);
            }
        }

        return letters;
    }

    /// <summary>
    /// Text along a sketch's path, each letter turned to the path where its middle stands on it; and what to warn of. Along
    /// an open path it runs as the path was drawn, or, reversed, the other way. Round a closed one it runs clockwise from the
    /// top, its letters outside, or, reversed, anticlockwise from the bottom, inside: either reads from left to right.
    /// </summary>
    /// <param name="across">Where the text is along the path: from its start (or a closed path's top, unless it is a curve given a start), about its middle, or
    /// up to its end.</param>
    /// <param name="shift">How far on along the path, in millimetres.</param>
    public static (Sketch Sketch, string? Warning) Along(global::Kerf.Fonts.Font font, double slant, string text, double size, object path, Frame3D? frame,
        global::Kerf.Fonts.TextAlign across, global::Kerf.Fonts.TextAlign sits, double shift, bool reverse)
    {
        if (text.TrimEnd('\n', '\r').AsSpan().ContainsAny('\n', '\r'))
        {
            throw new Refused(OneLine, "Text along a path is one line, and this has several.", "Give each line a Text of its own, on a path of its own (Offset makes one beside another).");
        }

        if (frame is not { } plane)
        {
            throw new Refused(NoPath, "The path isn't known to lie on one plane, so which way up the letters go can't be told.",
                "Give it a sketch drawn on a plane, or a Curve from edges made from such a sketch.");
        }

        var run = RunOf(OnXY(path, Placement.FromFrame(plane).Inverted()), reverse);
        var letters = Letters(font, slant, text.TrimEnd('\n', '\r'), size, global::Kerf.Fonts.TextAlign.Left, sits);
        // A letter stands on the path by its own middle, its accents left out of it: they go where it goes.
        var boxes = letters.Select(l => Boxes.Of(l[0]).Box).ToList();
        var all = letters.SelectMany(l => l).Select(l => Boxes.Of(l).Box).ToList();
        var (from, to) = (all.Min(b => b.Minimum.X), all.Max(b => b.Maximum.X));
        var wide = to - from;
        // How far along the run the text's own start is.
        var start = shift + (run.Closed
            ? across switch { global::Kerf.Fonts.TextAlign.Left => 0, global::Kerf.Fonts.TextAlign.Right => -wide, _ => -wide / 2 }
            : across switch { global::Kerf.Fonts.TextAlign.Left => 0, global::Kerf.Fonts.TextAlign.Right => run.Length - wide, _ => (run.Length - wide) / 2 });
        if (wide > run.Length + Hair)
        {
            throw new Refused(TooLong, $"The text is {Figure(wide)} mm long and its path only {Figure(run.Length)} mm, so it doesn't fit.", "Make the text smaller or shorter, or the path longer.");
        }

        if (!run.Closed && (start < -Hair || start + wide > run.Length + Hair))
        {
            throw new Refused(TooLong, $"The text runs {Figure(start < 0 ? -start : start + wide - run.Length)} mm past the {(start < 0 ? "start" : "end")} of its path.",
                $"Shift it by {Figure(start < 0 ? -start : start + wide - run.Length)} mm less, or make the path longer.");
        }

        var middles = boxes.Select(b => (b.Minimum.X + b.Maximum.X) / 2).ToList();
        var (points, ways) = run.Sample([.. middles.Select(m => start + m - from)]);
        var placed = new System.Collections.Generic.List<Sketch>();
        for (var i = 0; i < letters.Count; i++)
        {
            var on = Frame3D.At(new Point3D(points[i].X, points[i].Y, 0), new Vector3D(ways[i].X, ways[i].Y, 0), new Vector3D(0, 0, 1));
            var onto = Placement.FromFrame(on) * Placement.At(new Point3D(-middles[i], 0, 0));
            placed.Add(new Sketch(letters[i].SelectMany(l => new Sketch(new[] { l }).Faces()).Select(f => (Shape)(onto * (Shape)f))));
        }

        var sketch = new Sketch(placed.SelectMany(l => l.Faces()).Select(f => (Shape)f));
        string? warning = null;
        if (Crossing(placed) is { } at)
        {
            warning = $"The path bends so tightly that letters lie on one another, near ({Figure(at.X)}, {Figure(at.Y)}) mm on its plane: they are joined there. Make the text smaller, or the bend wider.";
            sketch = placed.Skip(1).Aggregate(placed[0], (made, one) => Warned.Value(made.Add(one)));
        }

        return (Placement.FromFrame(plane) * sketch, warning);
    }

    /// <summary>A Text along a path as the exported program makes it: the node's, its warnings kept (<see cref="Warned"/>).</summary>
    public static Sketch OnPath((global::Kerf.Fonts.Font Font, double Slant) font, string text, double size, object path, Frame3D? frame,
        global::Kerf.Fonts.TextAlign across, global::Kerf.Fonts.TextAlign sits, double shift, bool reverse)
    {
        var (sketch, warning) = Along(font.Font, font.Slant, text, size, path, frame, across, sits, shift, reverse);
        if (warning is not null)
        {
            Warned.Add(Overlap, warning);
        }

        return sketch;
    }

    /// <summary>A file's font as the exported program reads it, its warning kept.</summary>
    public static (global::Kerf.Fonts.Font Font, double Slant) OfFile(byte[] file, string face)
    {
        var (font, warning) = FromFile(file, face);
        if (warning is not null)
        {
            Warned.Add(Several, warning);
        }

        return (font, 0);
    }

    // How far past a path's end, in millimetres, text may be by rounding alone.
    private const double Hair = 1e-6;

    // A sketch, or a curve, moved from its plane to XY; a curve given a start is still one.
    private static object OnXY(object path, Placement to)
    {
        if (path is Sketch sketch)
        {
            return to * sketch;
        }

        var curves = ((System.Collections.Generic.IEnumerable<Curve>)path).ToList();
        System.Collections.Generic.List<Edge> Moved(Curve curve) => [.. curve.Edges().Select(e => to * e)];
        return curves.Select(c => c is SpaceCurves.StartsHere here ? new SpaceCurves.StartsHere(Moved(c), here.PartWay) : new Curve(Moved(c))).ToList();
    }

    // The path as text runs along it, on XY.
    private static AlongAPath.Run RunOf(object path, bool reverse)
    {
        AlongAPath.Run run;
        try
        {
            run = AlongAPath.PathOf(path, path as Sketch ?? (IShape)((System.Collections.Generic.IEnumerable<Curve>)path).First(), reverse);
        }
        catch (Refused refused) when (refused.Code == "swarf.pattern-path")
        {
            throw new Refused(NoPath, refused./*<*/Carrying./*>*/Said, refused./*<*/Carrying./*>*/Try);
        }

        if (!run.Closed)
        {
            return run;
        }

        // Clockwise is outside, so a letter's top points out. The run is the wire's own way or against it, by which way round
        // the wire goes: twice the area it goes round, by the shoelace rule.
        const int n = 1024;
        var ps = new AlongAPath.Run(run.Path, 0, 1, true).Sample([.. Enumerable.Range(0, n).Select(k => run.Length * k / n)]).Points;
        var round = Enumerable.Range(0, n).Sum(k => (ps[k].X * ps[(k + 1) % n].Y) - (ps[(k + 1) % n].X * ps[k].Y));
        var way = round > 0 == reverse ? 1 : -1;

        // From where the maker said it starts: which way round is still by how the letters read.
        if (path is System.Collections.Generic.IEnumerable<Curve> given && given.First() is SpaceCurves.StartsHere)
        {
            return new AlongAPath.Run(run.Path, 0, way, true);
        }

        // From the top (or the bottom): where the upright line through the middle of the path crosses it highest (or lowest).
        var middle = (ps.Min(p => p.X) + ps.Max(p => p.X)) / 2;
        var (best, height) = (0.0, double.NegativeInfinity);
        for (var k = 0; k < n; k++)
        {
            var (a, b) = (ps[k], ps[(k + 1) % n]);
            if (a.X <= middle == b.X <= middle)
            {
                continue;
            }

            var (low, high) = (run.Length * k / n, run.Length * (k + 1) / n);
            var whole = new AlongAPath.Run(run.Path, 0, 1, true);
            for (var i = 0; i < 50; i++)
            {
                var half = (low + high) / 2;
                (low, high) = whole.PointAt(half).X <= middle == a.X <= middle ? (half, high) : (low, half);
            }

            var up = whole.PointAt(low).Y * (reverse ? -1 : 1);
            if (up > height)
            {
                (best, height) = (low, up);
            }
        }

        return new AlongAPath.Run(run.Path, best, way, true);
    }

    // Where two letters lie on one another, if any do: the pairs whose boxes meet, tried one by one.
    private static Point3D? Crossing(System.Collections.Generic.List<Sketch> letters)
    {
        var boxes = letters.Select(l => Boxes.Of((Shape)l.Shape).Box).ToList();
        for (var i = 0; i < letters.Count; i++)
        {
            for (var j = i + 1; j < letters.Count; j++)
            {
                var (a, b) = (boxes[i], boxes[j]);
                if (a.Minimum.X > b.Maximum.X || b.Minimum.X > a.Maximum.X || a.Minimum.Y > b.Maximum.Y || b.Minimum.Y > a.Maximum.Y)
                {
                    continue;
                }

                var common = Warned.Value(letters[i].Intersect(letters[j]));
                if (common.Faces().Sum(f => f.Area) > 1e-6)
                {
                    return Boxes.Of((Shape)common.Shape).Box.Center;
                }
            }
        }

        return null;
    }

    private static string Figure(double x) => /*<*/Values.InWords.Figure(x, /*>*/(System.Math.Round(x, 3) + 0.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/;
    // </exported>
}
