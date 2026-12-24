using System.Globalization;
using Kerf.Modeling;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// A unit a number can be typed in (D8 of docs/format-4.md, C10): millimetres, centimetres, metres, inches, feet, or
/// degrees. A number keeps the unit it was typed in, in the file and wherever it is shown, while its value is held in
/// millimetres or degrees, as Kerf works, so nothing that computes with it needs to know.
/// </summary>
public sealed record NumberUnit
{
    private NumberUnit(string key, Dimension dimension, double size, string name, string written)
    {
        (Key, Dimension, Size, Name, Written) = (key, dimension, size, name, written);
    }

    /// <summary>How the file and the assistants' text write it: <c>mm</c>, <c>in</c>, <c>deg</c>.</summary>
    public string Key { get; }

    public Dimension Dimension { get; }

    /// <summary>One of it in millimetres (or degrees).</summary>
    public double Size { get; }

    /// <summary>Its name, for messages and menus: "inches".</summary>
    public string Name { get; }

    /// <summary>What follows a number written in it: " mm", "°".</summary>
    public string Written { get; }

    public static NumberUnit Millimetre { get; } = new("mm", Dimension.Length, 1, "millimetres", " mm");
    public static NumberUnit Centimetre { get; } = new("cm", Dimension.Length, 10, "centimetres", " cm");
    public static NumberUnit Metre { get; } = new("m", Dimension.Length, 1000, "metres", " m");
    public static NumberUnit Inch { get; } = new("in", Dimension.Length, 25.4, "inches", " in");
    public static NumberUnit Foot { get; } = new("ft", Dimension.Length, 304.8, "feet", " ft");
    public static NumberUnit Degree { get; } = new("deg", Dimension.Angle, 1, "degrees", "°");

    public static IReadOnlyList<NumberUnit> All { get; } = [Millimetre, Centimetre, Metre, Inch, Foot, Degree];

    /// <summary>The units a document's lengths can be in (D8): what a bare number typed into a length means, and what
    /// lengths are shown in.</summary>
    public static IReadOnlyList<NumberUnit> DocumentLengths { get; } = [Millimetre, Inch];

    /// <summary>A unit by its key in the file (<c>mm</c>, <c>in</c>, <c>deg</c>), or null.</summary>
    public static NumberUnit? Find(string key) => All.FirstOrDefault(u => u.Key == key);

    /// <summary>A unit as it may be typed after a number, in any case: its key, or <c>°</c> for degrees; or null.</summary>
    public static NumberUnit? Typed(string text) =>
        text == "°" ? Degree : All.FirstOrDefault(u => string.Equals(u.Key, text, StringComparison.OrdinalIgnoreCase));

    /// <summary>The unit a value held in millimetres or degrees is in, unless it was typed otherwise; null for a plain number.</summary>
    public static NumberUnit? Natural(Dimension dimension) => dimension switch
    {
        Dimension.Length => Millimetre,
        Dimension.Angle => Degree,
        _ => null,
    };

    /// <summary>A number typed in this unit, in millimetres (or degrees).</summary>
    public double ToValue(double typed) => typed * Size;

    /// <summary>A value in millimetres (or degrees), in this unit.</summary>
    public double FromValue(double value) => value / Size;

    /// <summary>A number in this unit as Swarf shows it, with a point: <c>2.5 in</c>, <c>30°</c>.</summary>
    public string Show(double typed) => NumberValue.Format(typed) + Written;

    public override string ToString() => Key;
}

/// <summary>
/// What a mesh exported from a document is made to (D18 of docs/format-4.md): how far a facet may stand off the true
/// surface, and how far the facets' directions may turn from one to the next along a curve. Each keeps the unit it was
/// typed in (D8). Kept in the document, written out, from the moment it is made, so the same file exports the same mesh
/// whatever a later Swarf's defaults are, and an assistant's export is the maker's.
/// </summary>
public sealed record ExportSettings(Graphs.Literal Tolerance, Graphs.Literal Angle)
{
    /// <summary>
    /// 0.01 mm and 15°: a new document's (an old one keeps what it holds). A hundredth of a millimetre is finer than any
    /// printer shows or any slicer keeps: a resin printer's pixel is 0.02 to 0.05 mm across, an FDM printer's line 0.4 mm
    /// wide, and PrusaSlicer and Cura simplify what they slice to about 0.0125 and 0.025 mm. So no facet can show in a
    /// print, at about 1.3 to 1.4 times the triangles of 0.02 mm. The angle keeps a small hole round where the distance
    /// alone would make it a few flats: Kerf turns at most half the angle from one facet to the next, so 15° is 48 sides
    /// on any hole up to about Ø6 (measured: Ø1, Ø2 and Ø3 each 48; Ø20 100, from the distance). <see cref="Coarse"/> is
    /// for a large model.
    /// </summary>
    public static ExportSettings Default { get; } = new(Graphs.Literal.Number(0.01, NumberUnit.Millimetre), Graphs.Literal.Number(15, NumberUnit.Degree));

    /// <summary>
    /// The coarser choice offered for a large model: 0.05 mm, still under a quarter of an FDM printer's thinnest layer
    /// and an eighth of its line, and 30°, so a small hole is 24 sides (each flat 0.013 mm deep on a Ø3 hole, inside the
    /// tolerance). The angle loosens with the distance because on a model of small holes the angle alone sets the count:
    /// at 15° a plate of 256 Ø2 holes is 50,188 triangles at 0.05 mm as at 0.01 mm, and at 30° 25,612. About half the
    /// triangles of <see cref="Default"/> on both kinds of model (a Ø100 cylinder: 888 to 396). Facets may show on a resin
    /// print.
    /// </summary>
    public static ExportSettings Coarse { get; } = new(Graphs.Literal.Number(0.05, NumberUnit.Millimetre), Graphs.Literal.Number(30, NumberUnit.Degree));

    /// <summary>The tolerance in millimetres.</summary>
    public double Millimetres => ((NumberValue)Tolerance.Value).Number;

    /// <summary>The angle in degrees.</summary>
    public double Degrees => ((NumberValue)Angle.Value).Number;

    /// <summary>
    /// The finest tolerance taken: a thousandth of a millimetre, ten times finer than the default and than anything a
    /// printer or a slicer keeps. Finer meshes take minutes and millions of triangles for nothing (0.0001 mm took 172 s
    /// and a million triangles on a 20 mm ball).
    /// </summary>
    public const double Finest = 0.001;

    /// <summary>
    /// Why a tolerance or an angle can't be one a document is given, or null. The tolerance is a length from
    /// <see cref="Finest"/> to 10 mm; the angle more than 0° and at most 90°: anything else is no mesh a maker could want.
    /// For what an edit sets; a file is read by <see cref="Unreadable"/>, which holds less.
    /// </summary>
    public static string? Problem(string what, Graphs.Literal value) => (what, value.Value) switch
    {
        ("tolerance", NumberValue { Dimension: Dimension.Length, Number: var t }) => t is >= Finest and <= 10 && double.IsFinite(t) ? null
            : $"the tolerance must be from {InWords.Figure(Finest, "0.001", up: true)} mm to {InWords.Figure(10, "10", up: false)} mm; it is {InWords.Figure(t, NumberValue.Format(t), 4)} mm",
        ("tolerance", _) => "the tolerance is a length",
        ("angle", NumberValue { Dimension: Dimension.Angle, Number: var a }) => a is > 0 and <= 90 ? null
            : $"the angle must be more than 0° and at most 90°; it is {NumberValue.Format(a)}°",
        ("angle", _) => "the angle is an angle, in degrees",
        _ => $"there is no export setting \"{what}\"",
    };

    /// <summary>
    /// Why a file's tolerance or angle can't be read at all, or null: only what is no length or angle, or no size. A
    /// document is never refused for a tolerance finer than <see cref="Finest"/>, which an earlier draft could hold:
    /// it opens, its export refuses (<c>swarf.export-too-fine</c>), and its settings say it wants changing
    /// (<see cref="Unmet"/>).
    /// </summary>
    public static string? Unreadable(string what, Graphs.Literal value) => (what, value.Value) switch
    {
        ("tolerance", NumberValue { Dimension: Dimension.Length, Number: var t }) when t is > 0 and < Finest && double.IsFinite(t) => null,
        _ => Problem(what, value),
    };

    /// <summary>What a document's export settings want changing before it can export, or null: a tolerance finer than
    /// <see cref="Finest"/>, read from an earlier file.</summary>
    public string? Unmet => Millimetres < Finest
        ? $"The export tolerance is {InWords.Figure(Millimetres, NumberValue.Format(Millimetres), 4)} mm, finer than Swarf meshes to: exports are refused until it is {InWords.Figure(Finest, "0.001", up: true)} mm or more ({InWords.Figure(0.01, "0.01")} mm is finer than any printer shows)."
        : null;

    public bool Equals(ExportSettings? other) =>
        other is not null && Operations.Literals.Same(Tolerance, other.Tolerance) && Operations.Literals.Same(Angle, other.Angle);

    public override int GetHashCode() => HashCode.Combine(Millimetres, Degrees);
}

/// <summary>
/// A document's settings (D16, D18 of docs/format-4.md), in the file's <c>settings</c>: its length unit (D8), which is
/// what a bare number typed into a length means, at the moment it is typed, and what lengths are shown in; and what an
/// export needs (<see cref="ExportSettings"/>). Changing the unit changes no number already in the graph, so it never
/// changes the model; changing the export settings changes only what an export writes.
/// </summary>
public sealed record Settings(NumberUnit Length)
{
    public static Settings Default { get; } = new(NumberUnit.Millimetre);

    /// <summary>What an export of the document is made to (D18).</summary>
    public ExportSettings Export { get; init; } = ExportSettings.Default;

    /// <summary>Which way up the part is printed, and whether exports turn it so (draft 27).</summary>
    public PrintSettings Print { get; init; } = PrintSettings.AsDrawn;

    /// <summary>A number of a dimension as this document shows it: a length in its unit, an angle in degrees, a plain
    /// number as it is. With a point, always.</summary>
    public string Show(NumberValue n) => n.Dimension == Dimension.Length ? Length.Show(Length.FromValue(n.Number)) : n.Summary;

    /// <summary>A value as this document shows it: numbers and vectors in its length unit, anything else by its summary.</summary>
    public string Show(Value value) => value switch
    {
        NumberValue n => Show(n),
        PartValue p when Length != NumberUnit.Millimetre => $"solid, {Operations.Volumes.Showing(p.Part, volume => volume.Said(Volume(volume.Value)))}",
        PlaneValue plane => Operations.Planes.Describe(plane.Plane, Length),
        AxisValue axis => Operations.Planes.Describe(axis.Axis, Length),
        SketchValue k when Length != NumberUnit.Millimetre => k.Summary.Replace($"{NumberValue.Format(k.Sketch.Area)} mm²", Area(k.Sketch.Area), StringComparison.Ordinal),
        SurfaceValue s when Length != NumberUnit.Millimetre => s.Summary.Replace($"{NumberValue.Format(s.Area)} mm²", Area(s.Area), StringComparison.Ordinal),
        GroupValue { Shape: { } shape } g when Length != NumberUnit.Millimetre => Show(shape) + g.Summary[shape.Summary.Length..],
        PlacedValue { Shape: { } placed } p when Length != NumberUnit.Millimetre => p.Summary[..^placed.Summary.Length] + Show(placed),
        OffValue { Passed: { } passed } o when Length != NumberUnit.Millimetre => o.Summary[..^passed.Summary.Length] + Show(passed),
        VectorValue v when Length != NumberUnit.Millimetre =>
            $"({NumberValue.Format(Length.FromValue(v.X))}, {NumberValue.Format(Length.FromValue(v.Y))}, {NumberValue.Format(Length.FromValue(v.Z))}){Length.Written}",
        _ => InWords.In(value.Worded, Length),
    };

    /// <summary>A value's summary in this document's unit: in millimetres, the summary itself.</summary>
    public string Summary(Value value) => Length == NumberUnit.Millimetre ? value.Summary : Show(value);

    /// <summary>A length in millimetres as this document shows it, the unit after it: <c>1.5 in</c>.</summary>
    public string ShowLength(double millimetres) => Length.Show(Length.FromValue(millimetres));

    /// <summary>
    /// A measured length in millimetres in this document's unit, no finer than it is worth reading: to about a hundredth of a millimetre
    /// (0.01 mm, 0.001 in), or to two figures where that would leave fewer. Rounded in the unit it is said in, so that what is small in
    /// inches isn't said as nought: at its smallest, "less than 0.000001 in".
    /// </summary>
    public string ShowMeasured(double millimetres)
    {
        const int finest = 6;
        var x = Length.FromValue(millimetres);
        if (Math.Abs(millimetres) < 1e-7) // Kerf's own exactness: as good as none
        {
            return Length.Show(0);
        }

        var places = Math.Max(2 + (int)Math.Round(Math.Log10(Length.Size)), 1 - (int)Math.Floor(Math.Log10(Math.Abs(x))));
        places = Math.Clamp(places, 0, finest);
        var said = Math.Round(x, places).ToString("0.######", CultureInfo.InvariantCulture);
        return said is "0" or "-0" ? $"less than {Math.Pow(10, -finest).ToString("0.######", CultureInfo.InvariantCulture)}{Length.Written}" : said + Length.Written;
    }

    /// <summary>A length in millimetres as <see cref="ShowLength"/> shows it but cut down at its last place, never rounded up
    /// past itself: a limit said so that anything under the figure is under the limit (a fillet's largest radius, 4.0414518
    /// mm, is "4.0414 mm", where to its nearest it was "4.0415 mm", and 4.04149 doesn't fit).</summary>
    public string ShowLengthUnder(double millimetres) =>
        Length.Show(Operations.Checks.Rounded(Length.FromValue(millimetres), 4, up: false));

    /// <summary>An area in square millimetres, in this document's unit squared: <c>1.5 in²</c>.</summary>
    public string Area(double squareMillimetres) => $"{NumberValue.Format(squareMillimetres / (Length.Size * Length.Size))} {Length.Key}²";

    /// <summary>A volume in cubic millimetres, in this document's unit cubed: <c>1.5 in³</c>.</summary>
    public string Volume(double cubicMillimetres) => $"{NumberValue.Format(cubicMillimetres / (Length.Size * Length.Size * Length.Size))} {Length.Key}³";

    /// <summary>Three lengths in millimetres, as a size in this document's unit: <c>30 × 20 × 10 mm</c>.</summary>
    public string Size(double x, double y, double z) => $"{Number(x)} × {Number(y)} × {Number(z)}{Length.Written}";

    /// <summary>A length in millimetres in this document's unit, as a number alone, for a label beside its unit.</summary>
    public string Number(double millimetres) => NumberValue.Format(Length.FromValue(millimetres));
}
