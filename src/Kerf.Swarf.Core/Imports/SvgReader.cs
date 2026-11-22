using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using static System.FormattableString;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// SVG's curves as a drawing (Kerf 0.9.0 reads no SVG): paths (every command, Béziers and elliptical arcs kept as such),
/// rectangles (rounded too), circles, ellipses, lines, polylines and polygons, through nested groups and every transform,
/// at true size: the root's width and height in their units over its view box (CSS's 96 pixels an inch where no unit is
/// given), Y turned to run up, as Swarf's own SVG export writes it, so what Swarf wrote reads back where it was.
/// <para>
/// Someone else's data: the XML is read with its DTD ignored (never processed, so no entity is expanded and no external
/// one fetched) and no resolver, nothing it names is followed (an image's or a <c>use</c>'s link), and its size, its
/// elements and their nesting are bounded, with a refusal past them.
/// </para>
/// </summary>
public static class SvgReader
{
    /// <summary>The most elements read.</summary>
    public const int MaxElements = 500_000;

    /// <summary>The deepest nesting of elements: a real drawing's is tens (Inkscape's layers and groups), so past this it
    /// is refused, found by a first pass that reads the XML as a stream and builds nothing, so it costs no more than the
    /// file's length and can be stopped.</summary>
    public const int MaxDepth = 64;

    /// <summary>The most characters in a file.</summary>
    public const long MaxCharacters = 128L * 1024 * 1024;

    private static readonly string[] Drawn = ["path", "rect", "circle", "ellipse", "line", "polyline", "polygon"];

    /// <summary>A drawing of an SVG file's curves, or why it can't be read (<see cref="ImportException"/>).</summary>
    public static DrawingData Read(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default, ImportCounts? counts = null)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            MaxCharactersInDocument = MaxCharacters,
            MaxCharactersFromEntities = 1024,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = true,
        };
        XDocument document;
        try
        {
            // First, how deep and how many, as a stream: nothing is built, so a hostile nesting is refused in a moment.
            using (var scan = XmlReader.Create(new MemoryStream(bytes.ToArray(), writable: false), settings))
            {
                var elements = 0;
                while (scan.Read())
                {
                    if (scan.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }

                    if (counts is not null)
                    {
                        counts.Elements++;
                    }

                    if ((++elements & 0xFFF) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    if (scan.Depth > MaxDepth)
                    {
                        throw new ImportException("swarf.import-too-large", $"The SVG's elements are nested more than {MaxDepth} deep, more than Swarf imports (a drawing's are a few deep).", null);
                    }

                    if (elements > MaxElements)
                    {
                        throw new ImportException("swarf.import-too-large", $"The SVG has more than {MaxElements.ToString("N0", CultureInfo.InvariantCulture)} elements, more than Swarf imports.", null);
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(bytes.ToArray(), writable: false);
            using var reader = XmlReader.Create(stream, settings);
            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException e)
        {
            throw new ImportException("swarf.import-svg-unreadable", $"The file isn't SVG Swarf can read: its XML is broken at line {e.LineNumber}, or uses entities, which Swarf never expands.",
                                      "Save it again from the program that made it, as plain SVG.");
        }

        var root = document.Root;
        if (root is null || root.Name.LocalName != "svg")
        {
            throw new ImportException("swarf.import-svg-unreadable", "The file isn't SVG: its first element isn't <svg>.", null);
        }

        var drawing = new DrawingData();
        var css = Css.Of(root, drawing);
        var (top, unit) = Viewport(root, drawing);
        drawing.Unit = unit;
        // SVG's Y runs down; Swarf's up: Y negated last, as Swarf's own export negates it.
        var flip = new Matrix(1, 0, 0, -1, 0, 0);
        Walk(root, flip.Then(top), drawing, css, new Paint("black", false), 0, cancellationToken, isRoot: true);

        return drawing;
    }

    // The root's user units in millimetres: its width and height over its view box (preserveAspectRatio's default,
    // xMidYMid meet, or none), or CSS's 96 pixels an inch where it gives no size.
    private static (Matrix Matrix, string Unit) Viewport(XElement root, DrawingData drawing)
    {
        var (width, wUnit) = Length(root.Attribute("width")?.Value);
        var (height, hUnit) = Length(root.Attribute("height")?.Value);
        // A size in em, ex or percent needs a font or a page Swarf hasn't: said, and read as no size.
        if (new[] { root.Attribute("width")?.Value, root.Attribute("height")?.Value }.Any(Relative))
        {
            drawing.Notes.Add(new Values.Notice("swarf.import-svg-size-relative",
                "The drawing's width or height is in em, ex or percent, which Swarf can't turn into millimetres, so its units are read as pixels at 96 an inch.")
            {
                Try = "Check its size in the view; if it is wrong, Scale it, or save the drawing again with its size in mm.",
            });
            (width, wUnit, height, hUnit) = (null, null, null, null);
        }
        var box = Numbers(root.Attribute("viewBox")?.Value);
        var px = 25.4 / 96;
        if (box.Count == 4 && box[2] > 0 && box[3] > 0)
        {
            // Without a size, the view box's units are pixels.
            var w = width is { } ww ? Millimetres(ww, wUnit) : box[2] * px;
            var h = height is { } hh ? Millimetres(hh, hUnit) : box[3] * px;
            var (sx, sy) = (w / box[2], h / box[3]);
            var aspect = root.Attribute("preserveAspectRatio")?.Value?.Trim() ?? "xMidYMid meet";
            if (!aspect.StartsWith("none", StringComparison.Ordinal))
            {
                var s = aspect.Contains("slice", StringComparison.Ordinal) ? Math.Max(sx, sy) : Math.Min(sx, sy);
                (sx, sy) = (s, s);
            }

            // Scaled, never moved: the drawing's own coordinates are kept (its origin stays its origin), not where it falls
            // on the page, so what Swarf's export wrote of a sketch reads back where the sketch was.
            const double tx = 0, ty = 0;
            var said = width is null && height is null ? "pixels at 96 an inch (the SVG gives no size)" : UnitWords(wUnit ?? hUnit);
            return (new Matrix(sx, 0, 0, sy, tx, ty), said);
        }

        // No view box: user units are pixels, and the size only clips.
        return (new Matrix(px, 0, 0, px, 0, 0), "pixels at 96 an inch (the SVG has no view box)");
    }

    private static string UnitWords(string? unit) => unit switch
    {
        "mm" => "millimetres",
        "cm" => "centimetres",
        "in" => "inches",
        "pt" => "points (72 an inch)",
        "pc" => "picas",
        "q" => "quarter-millimetres",
        _ => "pixels at 96 an inch",
    };

    /// <summary>What a shape is painted with, inherited from its groups: its fill (<c>none</c> for none) and fill rule.</summary>
    private sealed record Paint(string Fill, bool EvenOdd)
    {
        /// <summary>The stroke, inherited: "none" where none is drawn.</summary>
        public string Stroke { get; init; } = "none";

        /// <summary>Whether the fill is drawn at all (fill-opacity above nothing).</summary>
        public bool FillShown { get; init; } = true;
    }

    // A length in em, ex or a percentage.
    private static bool Relative(string? text) =>
        text?.Trim() is { Length: > 0 } t && (t.EndsWith('%') || t.EndsWith("em", StringComparison.OrdinalIgnoreCase) || t.EndsWith("ex", StringComparison.OrdinalIgnoreCase));

    private static void Walk(XElement element, Matrix parent, DrawingData drawing, Css css, Paint inherited, int depth, CancellationToken cancellationToken, bool isRoot = false)
    {
        if (depth > MaxDepth)
        {
            throw new ImportException("swarf.import-too-large", $"The SVG's groups are nested more than {MaxDepth} deep, more than Swarf imports.", null);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var name = element.Name.LocalName;
        if (Style(element, css, "display") == "none" || Style(element, css, "visibility") is "hidden" or "collapse" ||
            Style(element, css, "opacity") is { } opacity && Zero(opacity))
        {
            if (element.DescendantsAndSelf().Any(e => Drawn.Contains(e.Name.LocalName)))
            {
                drawing.Leave("hidden shapes");
            }

            return;
        }

        Matrix matrix;
        try
        {
            matrix = parent.Then(Transform(element.Attribute("transform")?.Value));
        }
        catch (FormatException)
        {
            drawing.Leave("shapes with a transform Swarf can't read");
            return;
        }

        if (element.Attribute("clip-path") is not null || element.Attribute("mask") is not null)
        {
            drawing.Leave("clips and masks (the shapes are imported whole)");
        }

        // A stroke wider than a tenth of a millimetre is drawn as an area, which isn't imported (a hairline, a laser's cut
        // line, is the curve itself, as Swarf's own export writes it).
        if (Style(element, css, "stroke-width") is { } stroke && Length(stroke) is ({ } width, var unit) &&
            Millimetres(width, unit) / (25.4 / 96) * Math.Sqrt(Math.Abs((matrix.A * matrix.D) - (matrix.B * matrix.C))) > 0.1)
        {
            drawing.Notes.RemoveAll(n => n.Code == "swarf.import-svg-stroke-width");
            drawing.Notes.Add(new Values.Notice("swarf.import-svg-stroke-width",
                "The drawing's strokes have widths, which aren't imported: each path comes in as the line along its middle."));
        }

        var paint = new Paint(Style(element, css, "fill") is { } fill && fill != "inherit" ? fill : inherited.Fill,
                              Style(element, css, "fill-rule") is { } rule && rule != "inherit" ? rule == "evenodd" : inherited.EvenOdd)
        {
            Stroke = Style(element, css, "stroke") is { } stroked && stroked != "inherit" ? stroked : inherited.Stroke,
            FillShown = Style(element, css, "fill-opacity") is { } fillOpacity && fillOpacity != "inherit" ? !Zero(fillOpacity) : inherited.FillShown,
        };
        var before = drawing.Paths.Count;
        try
        {
            Shape(element, name, matrix, drawing, css, paint, depth, cancellationToken, isRoot);
        }
        catch (UnitException)
        {
            drawing.Paths.RemoveRange(before, drawing.Paths.Count - before);
            drawing.Leave("shapes measured in em, ex or percent (not read)");
            return;
        }

        // The shape's paths, marked with what it paints (C28): an element is one shape, its subpaths its own.
        if (name is "path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon")
        {
            var shape = css.Shapes++;
            var fills = paint.Fill != "none" && paint.Fill != "transparent";
            var filled = name != "line" && fills && paint.FillShown;
            var isStroked = paint.Stroke != "none" && paint.Stroke != "transparent";
            if (fills && !paint.FillShown)
            {
                drawing.Notes.RemoveAll(n => n.Code == "swarf.import-svg-fill-transparent");
                css.Transparent++;
                drawing.Notes.Add(new Values.Notice("swarf.import-svg-fill-transparent",
                    Invariant($"{css.Transparent} shape{(css.Transparent == 1 ? " has" : "s have")} a fill that isn't drawn (fill-opacity 0), so {(css.Transparent == 1 ? "it paints" : "they paint")} no area: an outline where stroked, else left out.")));
            }

            if (!filled && !isStroked && name != "line")
            {
                // Neither filled nor stroked: it paints nothing at all.
                drawing.Paths.RemoveRange(before, drawing.Paths.Count - before);
                drawing.Leave("shapes that paint nothing (no fill and no stroke, or nothing drawn)");
                return;
            }

            for (var i = before; i < drawing.Paths.Count; i++)
            {
                drawing.Paths[i] = drawing.Paths[i] with { Shape = shape, Filled = filled, EvenOdd = paint.EvenOdd };
            }
        }
    }

    private static void Shape(XElement element, string name, Matrix matrix, DrawingData drawing, Css css, Paint paint, int depth, CancellationToken cancellationToken, bool isRoot)
    {
        switch (name)
        {
            case "svg" when isRoot:
            case "g":
            case "a":
            case "switch":
                foreach (var child in element.Elements())
                {
                    Walk(child, matrix, drawing, css, paint, depth + 1, cancellationToken);
                }

                return;
            case "svg":
            {
                // A nested viewport: placed at its x and y; its own view box scaling isn't read, and that is said.
                var at = Matrix.Translate(Number(element, "x"), Number(element, "y"));
                if (element.Attribute("viewBox") is not null)
                {
                    drawing.Leave("nested SVG view boxes (their shapes imported unscaled)");
                }

                foreach (var child in element.Elements())
                {
                    Walk(child, matrix.Then(at), drawing, css, paint, depth + 1, cancellationToken);
                }

                return;
            }

            case "path":
                SvgPath.Read(element.Attribute("d")?.Value ?? "", matrix, drawing);
                return;
            case "rect":
                Rect(element, matrix, drawing);
                return;
            case "circle":
            {
                var r = Number(element, "r");
                if (r > 0)
                {
                    Ellipse(Number(element, "cx"), Number(element, "cy"), r, r, matrix, drawing);
                }

                return;
            }

            case "ellipse":
            {
                var (rx, ry) = (Number(element, "rx"), Number(element, "ry"));
                if (rx > 0 && ry > 0)
                {
                    Ellipse(Number(element, "cx"), Number(element, "cy"), rx, ry, matrix, drawing);
                }

                return;
            }

            case "line":
                drawing.Paths.Add(new DrawnPath([new LinePiece(matrix.Apply(new P2(Number(element, "x1"), Number(element, "y1"))),
                                                               matrix.Apply(new P2(Number(element, "x2"), Number(element, "y2"))))], false));
                return;
            case "polyline":
            case "polygon":
            {
                var n = Numbers(element.Attribute("points")?.Value);
                var points = Enumerable.Range(0, n.Count / 2).Select(i => matrix.Apply(new P2(n[2 * i], n[(2 * i) + 1]))).ToList();
                if (points.Count >= 2)
                {
                    drawing.Paths.Add(new DrawnPath([.. points.Zip(points.Skip(1), (a, b) => (Piece)new LinePiece(a, b))], name == "polygon"));
                }

                return;
            }

            case "text":
                drawing.Leave("text (convert it to paths to import it)");
                return;
            case "image":
                drawing.Leave("images");
                return;
            case "use":
                drawing.Leave("copies of other shapes (use)");
                return;
            case "foreignObject":
                drawing.Leave("foreign objects");
                return;
            default:
                // defs, symbol, clipPath, mask, marker, pattern, style, title, desc, metadata, gradients, filters: not drawn.
                return;
        }
    }

    private static void Rect(XElement element, Matrix m, DrawingData drawing)
    {
        var (x, y, w, h) = (Number(element, "x"), Number(element, "y"), Number(element, "width"), Number(element, "height"));
        if (w <= 0 || h <= 0)
        {
            return;
        }

        double? rxGiven = element.Attribute("rx") is null ? null : Number(element, "rx");
        double? ryGiven = element.Attribute("ry") is null ? null : Number(element, "ry");
        var rx = Math.Min(rxGiven ?? ryGiven ?? 0, w / 2);
        var ry = Math.Min(ryGiven ?? rxGiven ?? 0, h / 2);
        if (rx <= 0 || ry <= 0)
        {
            var c = new[] { new P2(x, y), new P2(x + w, y), new P2(x + w, y + h), new P2(x, y + h) }.Select(m.Apply).ToList();
            drawing.Paths.Add(new DrawnPath([new LinePiece(c[0], c[1]), new LinePiece(c[1], c[2]), new LinePiece(c[2], c[3]), new LinePiece(c[3], c[0])], true));
            return;
        }

        // A rounded rectangle, as SVG 2 draws it: the same path as M x+rx,y H x+w-rx A rx ry 0 0 1 x+w,y+ry …
        var d = FormattableString.Invariant(
            $"M {x + rx} {y} H {x + w - rx} A {rx} {ry} 0 0 1 {x + w} {y + ry} V {y + h - ry} A {rx} {ry} 0 0 1 {x + w - rx} {y + h} H {x + rx} A {rx} {ry} 0 0 1 {x} {y + h - ry} V {y + ry} A {rx} {ry} 0 0 1 {x + rx} {y} Z");
        SvgPath.Read(d, m, drawing);
    }

    private static void Ellipse(double cx, double cy, double rx, double ry, Matrix m, DrawingData drawing)
    {
        if (SvgPath.Conic(new P2(cx, cy), rx, ry, 0, 0, 2 * Math.PI, m) is { } whole)
        {
            drawing.Paths.Add(new DrawnPath([whole], true));
        }
    }

    // A property as CSS decides it: the style attribute's above all; then, among the style sheets' rules that match the
    // element, the one of highest specificity (an id's above a class's above an element name's), the later of equal
    // specificity; then the element's own presentation attribute, below every rule.
    private static string? Style(XElement element, Css css, string property)
    {
        if (element.Attribute("style")?.Value is { } style && Declared(style, property) is { } inline)
        {
            return inline;
        }

        var id = element.Attribute("id")?.Value;
        var classes = (element.Attribute("class")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Css.Rule? best = null;
        foreach (var rule in css.Rules)
        {
            var matches = rule.Kind switch
            {
                '#' => rule.Key == id,
                '.' => classes.Contains(rule.Key, StringComparer.Ordinal),
                _ => rule.Key == element.Name.LocalName,
            };
            if (matches && rule.Properties.ContainsKey(property) &&
                (best is null || rule.Specificity > best.Specificity || rule.Specificity == best.Specificity && rule.Order > best.Order))
            {
                best = rule;
            }
        }

        return best is not null ? best.Properties[property] : element.Attribute(property)?.Value?.Trim();
    }

    // Whether an opacity is nothing: 0, or 0%.
    private static bool Zero(string value) =>
        double.TryParse(value.Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n <= 0;

    private static string? Declared(string declarations, string property)
    {
        foreach (var declaration in declarations.Split(';'))
        {
            var colon = declaration.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && declaration[..colon].Trim() == property)
            {
                return declaration[(colon + 1)..].Replace("!important", "", StringComparison.Ordinal).Trim();
            }
        }

        return null;
    }

    /// <summary>
    /// A drawing's style sheets (its <c>&lt;style&gt;</c> elements), as far as they decide what is drawn: rules for an
    /// element's id (<c>#a</c>), a class (<c>.a</c>) or a kind of element (<c>rect</c>), each of several separated by
    /// commas. A rule of any other selector isn't read, and that is said, as what it hides or fills may differ.
    /// </summary>
    private sealed class Css
    {
        /// <summary>A rule of one simple selector: '#' an id, '.' a class, else an element's name; its specificity and place.</summary>
        public sealed record Rule(char Kind, string Key, int Specificity, int Order, Dictionary<string, string> Properties);

        public List<Rule> Rules { get; } = [];

        /// <summary>How many shapes have been met, each a number of its own.</summary>
        public int Shapes { get; set; }

        /// <summary>How many shapes had a fill not drawn.</summary>
        public int Transparent { get; set; }

        public static Css Of(XElement root, DrawingData drawing)
        {
            var css = new Css();
            var unread = 0;
            foreach (var sheet in root.Descendants().Where(e => e.Name.LocalName == "style"))
            {
                var text = System.Text.RegularExpressions.Regex.Replace(sheet.Value, @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline,
                                                                        TimeSpan.FromSeconds(2));
                foreach (var rule in text.Split('}'))
                {
                    var open = rule.IndexOf('{', StringComparison.Ordinal);
                    if (open < 0)
                    {
                        continue;
                    }

                    var declarations = rule[(open + 1)..];
                    foreach (var selector in rule[..open].Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
                    {
                        var (kind, key, specificity) = selector[0] switch
                        {
                            '#' => ('#', selector[1..], 100),
                            '.' => ('.', selector[1..], 10),
                            _ => (' ', selector, 1),
                        };
                        if (key.Length == 0 || key.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '-' or '_')))
                        {
                            unread++;
                            continue;
                        }

                        var props = new Dictionary<string, string>(StringComparer.Ordinal);
                        foreach (var property in new[] { "display", "visibility", "fill", "fill-rule", "fill-opacity", "opacity", "stroke", "stroke-width" })
                        {
                            if (Declared(declarations, property) is { } value)
                            {
                                props[property] = value;
                            }
                        }

                        css.Rules.Add(new Rule(kind, key, specificity, css.Rules.Count, props));
                    }
                }
            }

            if (unread > 0)
            {
                drawing.Notes.Add(new Values.Notice("swarf.import-svg-styles-unread",
                    $"{unread} style rule{(unread == 1 ? "" : "s")} of the drawing {(unread == 1 ? "has a selector" : "have selectors")} Swarf doesn't read (only #id, .class and an element's name): shapes {(unread == 1 ? "it" : "they")} hide{(unread == 1 ? "s" : "")} or fill{(unread == 1 ? "s" : "")} may come in otherwise than drawn.")
                {
                    Try = "Save the drawing again with its styles as attributes (Inkscape: Preferences, SVG output, style attributes), or check it in the view.",
                });
            }

            return css;
        }
    }

    // A length in em, ex or a percentage, which needs a font or a viewport Swarf doesn't keep: the shape isn't read.
    private sealed class UnitException : Exception;

    // A length attribute in user units (a unit given is turned into user units at 96 pixels an inch).
    private static double Number(XElement element, string attribute)
    {
        if (element.Attribute(attribute)?.Value is { } text && (text.TrimEnd().EndsWith('%') || text.TrimEnd().EndsWith("em", StringComparison.OrdinalIgnoreCase) || text.TrimEnd().EndsWith("ex", StringComparison.OrdinalIgnoreCase)))
        {
            throw new UnitException();
        }

        var (n, unit) = Length(element.Attribute(attribute)?.Value);
        return n is null ? 0 : unit switch
        {
            "mm" => n.Value * 96 / 25.4,
            "cm" => n.Value * 96 / 2.54,
            "in" => n.Value * 96,
            "pt" => n.Value * 96 / 72,
            "pc" => n.Value * 16,
            "q" => n.Value * 96 / 101.6,
            _ => n.Value,
        };
    }

    // A length and its unit (null for none, or pixels); a percentage reads as no length.
    private static (double? Number, string? Unit) Length(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        var t = text.Trim();
        var end = t.Length;
        while (end > 0 && char.IsLetter(t[end - 1]) || end > 0 && t[end - 1] == '%')
        {
            end--;
        }

        var unit = t[end..].ToLowerInvariant();
        if (unit == "%")
        {
            return (null, null);
        }

        return double.TryParse(t[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n)
            ? (n, unit is "" or "px" ? null : unit)
            : (null, null);
    }

    private static double Millimetres(double n, string? unit) => unit switch
    {
        "mm" => n,
        "cm" => n * 10,
        "in" => n * 25.4,
        "pt" => n * 25.4 / 72,
        "pc" => n * 25.4 / 6,
        "q" => n / 4,
        _ => n * 25.4 / 96,
    };

    private static List<double> Numbers(string? text) => SvgPath.Numbers(text ?? "");

    // A transform list: matrix, translate, scale, rotate (about a point too), skewX, skewY, applied left to right as
    // written (the first outermost).
    private static Matrix Transform(string? text)
    {
        var m = Matrix.Identity;
        if (string.IsNullOrWhiteSpace(text))
        {
            return m;
        }

        var at = 0;
        while (at < text.Length)
        {
            var open = text.IndexOf('(', at);
            if (open < 0)
            {
                if (text[at..].Trim(' ', ',', '\t', '\r', '\n').Length > 0)
                {
                    throw new FormatException();
                }

                break;
            }

            var close = text.IndexOf(')', open);
            if (close < 0)
            {
                throw new FormatException();
            }

            var kind = text[at..open].Trim(' ', ',', '\t', '\r', '\n');
            var n = SvgPath.Numbers(text[(open + 1)..close]);
            double Arg(int i, double fallback = 0) => i < n.Count ? n[i] : fallback;
            var step = kind switch
            {
                "matrix" when n.Count == 6 => new Matrix(n[0], n[1], n[2], n[3], n[4], n[5]),
                "translate" when n.Count is 1 or 2 => Matrix.Translate(n[0], Arg(1)),
                "scale" when n.Count is 1 or 2 => new Matrix(n[0], 0, 0, Arg(1, n[0]), 0, 0),
                "rotate" when n.Count == 1 => Matrix.Rotate(n[0]),
                "rotate" when n.Count == 3 => Matrix.Translate(n[1], n[2]).Then(Matrix.Rotate(n[0])).Then(Matrix.Translate(-n[1], -n[2])),
                "skewX" when n.Count == 1 => new Matrix(1, 0, Math.Tan(n[0] * Math.PI / 180), 1, 0, 0),
                "skewY" when n.Count == 1 => new Matrix(1, Math.Tan(n[0] * Math.PI / 180), 0, 1, 0, 0),
                _ => throw new FormatException(),
            };
            m = m.Then(step);
            at = close + 1;
        }

        return m;
    }
}

/// <summary>A 2D affine transform, as SVG writes one: x' = a·x + c·y + e, y' = b·x + d·y + f.</summary>
public readonly record struct Matrix(double A, double B, double C, double D, double E, double F)
{
    public static Matrix Identity { get; } = new(1, 0, 0, 1, 0, 0);

    public static Matrix Translate(double x, double y) => new(1, 0, 0, 1, x, y);

    public static Matrix Rotate(double degrees)
    {
        var r = degrees * Math.PI / 180;
        var (c, s) = (Math.Cos(r), Math.Sin(r));
        return new Matrix(c, s, -s, c, 0, 0);
    }

    /// <summary>This, then <paramref name="inner"/> inside it: a point is transformed by the inner first.</summary>
    public Matrix Then(Matrix inner) => new(
        (A * inner.A) + (C * inner.B), (B * inner.A) + (D * inner.B),
        (A * inner.C) + (C * inner.D), (B * inner.C) + (D * inner.D),
        (A * inner.E) + (C * inner.F) + E, (B * inner.E) + (D * inner.F) + F);

    public P2 Apply(P2 p) => new((A * p.X) + (C * p.Y) + E, (B * p.X) + (D * p.Y) + F);

    /// <summary>A direction transformed: no translation.</summary>
    public P2 Turn(P2 v) => new((A * v.X) + (C * v.Y), (B * v.X) + (D * v.Y));

    /// <summary>Whether it keeps turning the same way (no mirror).</summary>
    public bool KeepsHand => (A * D) - (B * C) > 0;
}
