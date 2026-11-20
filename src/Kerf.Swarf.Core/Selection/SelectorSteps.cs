using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Selection;

/// <summary>What a selector selects from a solid.</summary>
public enum SelectorOf
{
    Edges,
    Faces,
}

/// <summary>A selection error: steps that can't be read, or a number past the solid's last edge or face.</summary>
public sealed class SelectorException(string message) : Exception(message)
{
    /// <summary>What to do about it, in Swarf's words (D17).</summary>
    public string? Try { get; init; }

    /// <summary>Kerf's own words, where Kerf refused the steps: kept as the error's detail, never its message.</summary>
    public string? Detail { get; init; }
}

/// <summary>
/// A selector's steps (C14), written as Kerf.Modeling writes them after <c>Edges()</c> or <c>Faces()</c>:
/// <c>.Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.Z).Last()</c>. The text is what the graph stores, what the
/// inspector edits and, with the shape in front, the C# that export writes (C9). Every step but one is Kerf's own
/// <see cref="Selector.Step"/>, applied by Kerf. The exception, the last resort the owner allowed (C14), is
/// <c>.Numbered(3, 7)</c>: edges or faces by their numbers in the solid, which always warns.
/// </summary>
public sealed class SelectorSteps : IEquatable<SelectorSteps>
{
    private SelectorSteps(IReadOnlyList<Selector.Step> steps, IReadOnlyList<int>? numbers) => (Steps, Numbers) = (steps, numbers);

    public static SelectorSteps All { get; } = new([], null);

    /// <summary>Kerf's steps, in order (none if <see cref="Numbers"/> is set).</summary>
    public IReadOnlyList<Selector.Step> Steps { get; }

    /// <summary>Edge or face numbers (Kerf's numbering of the solid's subshapes), or null for a real selector.</summary>
    public IReadOnlyList<int>? Numbers { get; }

    public bool IsNumbered => Numbers is not null;

    public static SelectorSteps Of(IEnumerable<Selector.Step> steps) => new([.. steps], null);

    public static SelectorSteps Numbered(IEnumerable<int> numbers)
    {
        var list = numbers.Distinct().Order().ToArray();
        return list.Length == 0 ? throw new ArgumentException("Numbered needs at least one number.", nameof(numbers)) : new([], list);
    }

    public SelectorSteps Then(Selector.Step step) => IsNumbered ? throw new InvalidOperationException("Numbered stands alone.") : new([.. Steps, step], null);

    // ----- Text

    public override string ToString() =>
        Numbers is { } n ? $".Numbered({string.Join(", ", n)})" : string.Concat(Steps.Select(s => "." + s));

    private static readonly Regex Token = new(
        @"\G\s*\.\s*(?:" +
        @"Where\(\s*GeomType\.(?<type>\w+)\s*\)" +
        @"|ParallelTo\(\s*Axis\.(?<parallel>[XYZ])\s*\)" +
        @"|GroupBy\(\s*(?:Axis\.(?<axis>[XYZ])|ShapeKey\.(?<key>\w+))\s*\)\s*(?:\.\s*(?<end>First|Last)\(\s*\)|\[\s*(?<hat>\^)?\s*(?<index>\d+)\s*\])" +
        @"|Numbered\(\s*(?<numbers>\d+(?:\s*,\s*\d+)*)\s*\)" +
        @")",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    /// <summary>Reads steps as <see cref="ToString"/> writes them; what it can't read is an error saying where.</summary>
    public static SelectorSteps Parse(string? text)
    {
        text ??= "";
        var steps = new List<Selector.Step>();
        int[]? numbers = null;
        var at = 0;
        while (at < text.Length && text[at..].Trim().Length > 0)
        {
            var m = Token.Match(text, at);
            if (!m.Success)
            {
                throw new SelectorException($"Can't read the selector from \"{text[at..].Trim()}\".");
            }

            if (numbers is not null)
            {
                throw new SelectorException("Numbered(…) must be the selector's only step.");
            }

            if (m.Groups["type"].Success)
            {
                steps.Add(new Selector.OfGeomType(Enum<GeomType>(m.Groups["type"].Value, "geometry type")));
            }
            else if (m.Groups["parallel"].Success)
            {
                steps.Add(new Selector.ParallelTo(Axis(m.Groups["parallel"].Value)));
            }
            else if (m.Groups["numbers"].Success)
            {
                if (steps.Count > 0)
                {
                    throw new SelectorException("Numbered(…) must be the selector's only step.");
                }

                numbers = [.. m.Groups["numbers"].Value.Split(',').Select(s => int.Parse(s.Trim(), CultureInfo.InvariantCulture))];
            }
            else
            {
                var index = m.Groups["end"].Success
                    ? (m.Groups["end"].Value == "First" ? 0 : -1)
                    : int.Parse(m.Groups["index"].Value, CultureInfo.InvariantCulture) is var i && m.Groups["hat"].Success ? -i : i;
                if (m.Groups["hat"].Success && index == 0)
                {
                    throw new SelectorException("[^0] is past the last group; the last is [^1] or Last().");
                }

                steps.Add(m.Groups["axis"].Success
                    ? new Selector.GroupByAxis(Axis(m.Groups["axis"].Value), index)
                    : new Selector.GroupByKey(Enum<ShapeKey>(m.Groups["key"].Value, "measure"), index));
            }

            at = m.Index + m.Length;
        }

        return numbers is not null ? Numbered(numbers) : Of(steps);
    }

    private static T Enum<T>(string name, string what) where T : struct, Enum =>
        System.Enum.TryParse<T>(name, ignoreCase: false, out var v) && System.Enum.IsDefined(v)
            ? v
            : throw new SelectorException($"\"{name}\" isn't a {what} Kerf knows ({string.Join(", ", System.Enum.GetNames<T>())}).");

    public static Kerf.Modeling.Axis Axis(string name) => name switch
    {
        "X" => Kerf.Modeling.Axis.X,
        "Y" => Kerf.Modeling.Axis.Y,
        "Z" => Kerf.Modeling.Axis.Z,
        _ => throw new SelectorException($"\"{name}\" isn't an axis (X, Y or Z)."),
    };

    // ----- Applying

    /// <summary>What these steps select from a solid, in Kerf's numbering; a number past the end is an error.</summary>
    public ShapeList<Edge> Edges(ModelShape part) => Apply(part, SelectorOf.Edges, part.Edges()).OfType<Edge>();

    public ShapeList<Face> Faces(ModelShape part) => Apply(part, SelectorOf.Faces, part.Faces()).OfType<Face>();

    private ShapeList<Shape> Apply<T>(ModelShape part, SelectorOf of, ShapeList<T> all) where T : IShape
    {
        if (Numbers is { } numbers)
        {
            var past = numbers.FirstOrDefault(n => n >= all.Count, -1);
            if (past >= 0)
            {
                throw new SelectorException($"There is no {(of == SelectorOf.Edges ? "edge" : "face")} {past}: the {(part is Sketch ? "sketch" : "solid")} has {all.Count}, numbered from 0.");
            }

            return new ShapeList<Shape>(numbers.Select(n => all[n].AsShape()));
        }

        var type = of == SelectorOf.Edges ? ShapeType.Edge : ShapeType.Face;
        try
        {
            return new Selector(type, Steps).Apply(part.AsShape());
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException or NotImplementedException)
        {
            // Kerf can't apply a step to these shapes, such as grouping straight edges by radius: an error naming the
            // step, found by applying the steps one more at a time (Swarf's own knowledge, not Kerf's sentence), with
            // Kerf's words as the detail.
            var at = Steps.Count - 1;
            for (var n = 1; n < Steps.Count; n++)
            {
                if (!Applies(part, type, Steps.Take(n)))
                {
                    at = n - 1;
                    break;
                }
            }

            var step = Steps[at];
            var what = of.ToString().ToLowerInvariant();
            throw new SelectorException($"The step .{step} can't be applied to the {(part is Sketch ? "sketch" : "solid")}'s {what}" +
                                        (at > 0 ? $" left by the steps before it." : "."))
            {
                Detail = e.Message,
                Try = step is Selector.GroupByKey { Key: ShapeKey.Radius }
                    ? $"Only round {what} have a radius: put .Where(GeomType.{(of == SelectorOf.Edges ? "Circle" : "Cylinder")}) before it."
                    : $"Choose steps that suit these {what}, such as .Where(GeomType.{(of == SelectorOf.Edges ? "Line" : "Plane")}) first.",
            };
        }
    }

    // A probe: its selection is thrown away, so anything Kerf warns in it isn't the node's (KerfWarnings.Probe).
    private static bool Applies(ModelShape part, ShapeType type, IEnumerable<Selector.Step> steps) => KerfWarnings.Probe(() =>
    {
        try
        {
            new Selector(type, [.. steps]).Apply(part.AsShape());
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException or NotImplementedException)
        {
            return false;
        }
    });

    // ----- C#

    /// <summary>The selection as C#, after the shape's expression (C9): Kerf's own text, or for numbers, LINQ over
    /// the solid's edges or faces.</summary>
    public string CSharp(string shape, SelectorOf of)
    {
        var s = new StringBuilder($"{shape}.{of}()");
        if (Numbers is { } n)
        {
            s.Append($".Where((_, i) => i is {string.Join(" or ", n)}).ToShapeList()");
        }
        else
        {
            foreach (var step in Steps)
            {
                s.Append('.').Append(step);
            }
        }

        return s.ToString();
    }

    public bool Equals(SelectorSteps? other) =>
        other is not null && Steps.SequenceEqual(other.Steps) && (Numbers ?? []).SequenceEqual(other.Numbers ?? []) && IsNumbered == other.IsNumbered;

    public override bool Equals(object? obj) => obj is SelectorSteps s && Equals(s);

    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
}
