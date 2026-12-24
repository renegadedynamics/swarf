// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a graph is
// exported as (C9), where the program has a bill of materials. It uses only Kerf and System, with names written in full where the
// exported file has no using for them.
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// A bill of materials (C33): the parts of an assembly counted by kind, and the CSV it is written as. One rule says what one kind is
/// (<see cref="Count"/>): parts of one shape (the same result, not a like one), called the same, in the same colour. How a part is turned or where it
/// is makes no difference; a mirrored shape is another shape.
/// </summary>
public static class Bills
{
    // <exported>
    /// <summary>Parts that are off, so aren't counted.</summary>
    public const string LeftOut = "swarf.bom-left-out";

    /// <summary>Kinds that look alike and are counted apart.</summary>
    public const string Alike = "swarf.bom-alike";

    /// <summary>A volume or a size that isn't known, left empty.</summary>
    public const string Unknown = "swarf.bom-unknown";

    /// <summary>Nothing to count.</summary>
    public const string Nothing = "swarf.bom-empty";

    /// <summary>One shape twice in one place, counted as two.</summary>
    public const string Twice = "swarf.bom-twice";

    /// <summary>A part to be counted: what it is called, what its shape is called (null for one with no name), which of the assembly's different shapes it is,
    /// its colour, <c>#rrggbb</c>, and the shape as it was drawn.</summary>
    public sealed record Item(string Part, string? Shape, int Kind, string Colour, ModelShape Drawn)
    {
        /// <summary>For a program's part that places an assembly, which of the whole's shapes each in that is, in order, and its colour there.</summary>
        public (int Kind, string Colour)[] Inside { get; init; } = [];
    }

    /// <summary>What one shape measures as it was drawn, in millimetres; null for what isn't known.</summary>
    public sealed record Measure(double? Volume, bool Confirmed, (double X, double Y, double Z)? Size);

    /// <summary>One kind of part.</summary>
    public sealed record Row(string Name, System.Collections.Generic.IReadOnlyList<string> Parts, Measure Measured, string Colour, int Kind);

    /// <summary>The kinds, in the order each first comes in the assembly.</summary>
    public static System.Collections.Generic.IReadOnlyList<Row> Count(System.Collections.Generic.IEnumerable<Item> items, Func<ModelShape, Measure> measure) =>
        [.. items.GroupBy(i => (i.Kind, i.Shape, i.Colour)).Select(g => new Row(g.Key.Shape ?? g.First().Part, [.. g.Select(i => i.Part)], measure(g.First().Drawn), g.Key.Colour, g.Key.Kind))];

    /// <summary>What is said of a bill, a code and words each: what isn't counted, what isn't known, and kinds that look alike and are counted apart, as a mirrored
    /// part and a second drawing of one part are.</summary>
    public static System.Collections.Generic.IReadOnlyList<(string Code, string Said)> Say(System.Collections.Generic.IReadOnlyList<Row> rows, System.Collections.Generic.IReadOnlyList<string> off,
        System.Collections.Generic.IReadOnlyList<string> twice)
    {
        var said = new System.Collections.Generic.List<(string Code, string Said)>();
        if (rows.Count == 0)
        {
            said.Add((Nothing, "The assembly has no parts to count, so the bill is empty."));
        }

        if (off.Count > 0)
        {
            said.Add((LeftOut, $"Not counted, as {(off.Count == 1 ? "it is" : "they are")} suppressed: {Some(off)}."));
        }

        if (twice.Count > 0)
        {
            said.Add((Twice, $"{Some(twice)} are one shape in one place, and each is counted. If one is a slip, delete it."));
        }

        foreach (var row in rows)
        {
            var lacking = (row.Measured.Volume is null, row.Measured.Size is null) switch
            {
                (true, true) => "volume and size aren't", (true, false) => "volume isn't", (false, true) => "size isn't", _ => null,
            };
            if (lacking is not null)
            {
                said.Add((Unknown, $"{row.Name}'s {lacking} known, so {(lacking.Contains("aren't", StringComparison.Ordinal) ? "they are" : "it is")} left empty."));
            }
            else if (!row.Measured.Confirmed)
            {
                said.Add((Unknown, $"{row.Name}'s volume isn't confirmed by Kerf, so it may be out."));
            }
        }

        // But rows of one shape that differ in colour, which the bill shows. One shape drawn or named twice is counted apart by its name, and is said.
        foreach (var alike in rows.Where(r => r.Measured is { Volume: not null, Size: not null }).GroupBy(Look).Where(g => g.Select(r => r.Kind).Distinct().Count() > 1 || g.Select(r => r.Colour).Distinct().Count() < g.Count()))
        {
            var names = alike.Select(r => r.Name).Distinct().ToList();
            said.Add((Alike, $"{Some(names.Count > 1 ? names : [.. alike.Select(r => r.Name)])} have the same volume and size, and are counted apart, as each is drawn or named on its own. " +
                             "If they are one part (and not mirror images of each other), have each part place the same shape."));
        }

        return said;
    }

    // What a shape looks like to a tape measure: its volume and its three sizes whichever way up, to six figures.
    private static string Look(Row row)
    {
        var (x, y, z) = row.Measured.Size!.Value;
        return string.Join(" ", new[] { x, y, z }.Order().Prepend(row.Measured.Volume!.Value).Select(v => v.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static string Some(System.Collections.Generic.IReadOnlyList<string> names) =>
        names.Count > 6 ? $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more"
        : names.Count > 1 ? $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}" : string.Concat(names);

    /// <summary>The heading of a bill's CSV, its figures in <paramref name="unit"/> ("mm").</summary>
    public static string Heading(string unit) => $"Part,Count,Volume each ({unit}³),Size X ({unit}),Size Y ({unit}),Size Z ({unit}),Colour,Used as";

    /// <summary>
    /// The bill as CSV (RFC 4180), its figures in a unit of <paramref name="size"/> millimetres named in the heading: the same text on every computer, whatever
    /// its language. A name that a spreadsheet would read as a formula has an apostrophe put before it, so it is shown and never run.
    /// </summary>
    public static string Csv(System.Collections.Generic.IEnumerable<Row> rows, string unit, double size)
    {
        var text = new System.Text.StringBuilder(Heading(unit)).Append("\r\n");
        foreach (var row in rows)
        {
            string Figure(double? mm, double by) => mm is { } x ? Number(x / by) : "";
            var (volume, box) = (row.Measured.Volume, row.Measured.Size);
            text.AppendJoin(',', Cell(row.Name), row.Parts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), Figure(volume, size * size * size),
                    Figure(box?.X, size), Figure(box?.Y, size), Figure(box?.Z, size), row.Colour, Cell(string.Join("; ", row.Parts))).Append("\r\n");
        }

        return text.ToString();
    }

    /// <summary>A figure to seven places that count, never with an exponent, which some spreadsheets read as text.</summary>
    public static string Number(double x)
    {
        if (x == 0)
        {
            return "0";
        }

        var places = Math.Clamp(6 - (int)Math.Floor(Math.Log10(Math.Abs(x))), 0, 15);
        return Math.Round(x, places).ToString("0.###############", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Cell(string text)
    {
        // What a spreadsheet takes for the start of a formula, the full-width forms with them; a tab or a line break before one is passed over by some.
        var safe = text.TrimStart() is [var first, ..] && "=+-@＝＋－＠".Contains(first) || text is ['\t' or '\r' or '\n', ..] ? "'" + text : text;
        return safe.AsSpan().IndexOfAny(",\"\r\n") >= 0 || safe != safe.Trim() ? $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : safe;
    }

    // What each assembly the program made was made of, for a bill of it wherever it goes from there; dropped with the assembly.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Assembly, Made> Kept = new();

    private sealed record Made(Item[] Items, string[] Off, Func<ModelShape, Measure> Measure);

    /// <summary>Keeps what an assembly was made of, all of it solids, and the parts that are off, for a bill of it.</summary>
    public static void Keep(Assembly assembly, Item[] items, params string[] off) => Kept.AddOrUpdate(assembly, new Made(Every(items), off, OfSolid));

    // An assembly placed as a part is the shapes it was made of, as kept with it, each called by the way to it.
    private static Item[] Every(Item[] items) =>
        [.. items.SelectMany((item, k) => item.Drawn is not Assembly whole || !Kept.TryGetValue(whole, out var made) ? [item]
            : made.Items.Select((i, n) => i with
            {
                Part = $"{item.Part}.{i.Part}", Kind = n < item.Inside.Length ? item.Inside[n].Kind : 1000 * (k + 1) + i.Kind, Colour = n < item.Inside.Length ? item.Inside[n].Colour : i.Colour,
            }))];

    /// <summary>As <see cref="Keep"/>, of an assembly with a mesh in it.</summary>
    public static void KeepWithMeshes(Assembly assembly, Item[] items, params string[] off) => Kept.AddOrUpdate(assembly, new Made(Every(items), off, OfEither));

    /// <summary>The bill of an assembly as a program makes it: its CSV, with what the node warns of kept in <c>Warned.Said</c>.</summary>
    public static string Of(Assembly assembly, string unit, double size)
    {
        var made = Kept.TryGetValue(assembly, out var kept) ? kept : new Made([], [], OfSolid);
        var placed = assembly.Children.OfType<ModelShape>().SelectMany(p => Clashes.Every(p, "")).Select(p => p.Shape).ToList();
        var twice = made.Items.Where((i, a) => made.Items.Where((o, b) => a != b && Clashes.InOnePlace(placed[a], placed[b], i.Kind == o.Kind)).Any()).Select(i => i.Part).ToList();
        var rows = Count(made.Items, made.Measure);
        foreach (var (code, said) in Say(rows, made.Off, twice))
        {
            Warned.Add(code, said);
        }

        return Csv(rows, unit, size);
    }

    private static Measure OfSolid(ModelShape drawn) =>
        new(drawn.Volume, true, Boxes.Of(drawn).TryGet(out var box) ? (box.Maximum.X - box.Minimum.X, box.Maximum.Y - box.Minimum.Y, box.Maximum.Z - box.Minimum.Z) : null);

    // A mesh by its triangles; one that isn't closed has no volume.
    private static Measure OfEither(ModelShape drawn)
    {
        if (drawn.Shape.Solids().Count > 0)
        {
            return OfSolid(drawn);
        }

        var mesh = Clashes.Triangles(drawn);
        var size = mesh.Max - mesh.Min;
        return new(mesh.Closed ? mesh.Volume : null, true, (size.X, size.Y, size.Z));
    }
    // </exported>
}
