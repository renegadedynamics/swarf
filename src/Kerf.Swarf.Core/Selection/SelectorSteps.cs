using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using KerfSelector = Kerf.Modeling.Selector;

namespace Kerf.Swarf.Core.Selection;

/// <summary>What a selector selects of a shape.</summary>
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
/// One step of a selector's rule (C14; D5 of docs/format-4.md): Swarf's own, stored as data, never as another
/// library's text. An axis a step takes is an argument, written as arguments are anywhere, so the file's form need not
/// change when a step may refer to an axis node; for now it is one of the standard axes, written in.
/// </summary>
public abstract record SelectorStep
{
    /// <summary>The step as the assistants' tools and the C# export write it, without its dot:
    /// <c>ParallelTo(Axis.Z)</c>. Kerf's spelling, which is the export's (D20).</summary>
    public abstract string Text { get; }

    /// <summary>A standard axis, written in, for a step: <c>{"axis": "Z"}</c>.</summary>
    public static Argument Axis(string key) =>
        new Literal(AxisValue.Named(key) ?? throw new SelectorException($"\"{key}\" isn't an axis (X, Y or Z)."));

    /// <summary>The key of the standard axis a step's argument is (X, Y or Z), or null if it is anything else.</summary>
    public static string? AxisKey(Argument? argument) => argument is Literal { Value: AxisValue { Key: { } key } } ? key : null;

    private protected static string AxisText(Argument argument) => AxisKey(argument) is { } key ? $"Axis.{key}" : "an axis Swarf can't write";

    /// <summary>A group's place as the text writes it: <c>.First()</c>, <c>.Last()</c>, <c>[2]</c>, <c>[^2]</c>.</summary>
    private protected static string Taken(int take) => take switch
    {
        0 => ".First()",
        -1 => ".Last()",
        < 0 => $"[^{(-take).ToString(CultureInfo.InvariantCulture)}]",
        _ => $"[{take.ToString(CultureInfo.InvariantCulture)}]",
    };
}

/// <summary>Those of one geometry type: straight edges, flat faces. <c>{"step": "type", "is": "line"}</c>.</summary>
public sealed record TypeStep(GeomType Is) : SelectorStep
{
    public override string Text => $"Where(GeomType.{Is})";
}

/// <summary>Those parallel to an axis. <c>{"step": "parallel", "to": {"axis": "Z"}}</c>.</summary>
public sealed record ParallelStep(Argument To) : SelectorStep
{
    public override string Text => $"ParallelTo({AxisText(To)})";
}

/// <summary>
/// One group of those grouped along an axis, or by a measure (length, area, radius): <c>{"step": "group", "along":
/// {"axis": "Z"}, "take": -1}</c> or <c>{"step": "group", "by": "length", "take": 0}</c>. The group taken counts from
/// 0, or from the end when negative: −1 is the last.
/// </summary>
public sealed record GroupStep : SelectorStep
{
    private GroupStep(Argument? along, ShapeKey? by, int take) => (Along, By, Take) = (along, by, take);

    /// <summary>The axis they are grouped along; null when grouped by a measure.</summary>
    public Argument? Along { get; }

    /// <summary>The measure they are grouped by; null when grouped along an axis.</summary>
    public ShapeKey? By { get; }

    /// <summary>Which group: from 0, or from the end when negative.</summary>
    public int Take { get; }

    public static GroupStep AlongAxis(Argument axis, int take) => new(axis, null, take);

    public static GroupStep ByMeasure(ShapeKey measure, int take) => new(null, measure, take);

    public override string Text => (Along is { } axis ? $"GroupBy({AxisText(axis)})" : $"GroupBy(ShapeKey.{By})") + Taken(Take);
}

/// <summary>The keys the file holds for a step's geometry type and measure (D5): lower case, as choices' keys are.</summary>
public static class SelectorKeys
{
    public static string Of(GeomType type) => type.ToString().ToLowerInvariant();

    public static string Of(ShapeKey measure) => measure.ToString().ToLowerInvariant();

    public static GeomType? Type(string key) => Enum.GetValues<GeomType>().Cast<GeomType?>().FirstOrDefault(t => Of(t!.Value) == key);

    public static ShapeKey? Measure(string key) => Enum.GetValues<ShapeKey>().Cast<ShapeKey?>().FirstOrDefault(m => Of(m!.Value) == key);

    public static string Types => string.Join(", ", Enum.GetValues<GeomType>().Select(Of));

    public static string Measures => string.Join(", ", Enum.GetValues<ShapeKey>().Select(Of));
}

/// <summary>
/// A selector's rule (C14; D5 of docs/format-4.md): its steps, in order, as data. Four kinds of step there are: by
/// geometry type, parallel to an axis, one group along an axis or by a measure, and, as the last resort the owner
/// allowed (C14), edges or faces by their numbers in the solid, which stands alone and always warns. No steps selects
/// them all. The first three are applied by Kerf's own <see cref="KerfSelector"/> and exported as Kerf's text (C9).
/// <para>
/// The text form, <c>.Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.Z).Last()</c>, is what the assistants' tools
/// read and write and what the export writes after the shape; the graph and the file never hold it.
/// </para>
/// </summary>
public sealed class SelectorSteps : IEquatable<SelectorSteps>
{
    private SelectorSteps(IReadOnlyList<SelectorStep> steps, IReadOnlyList<int>? numbers) => (Steps, Numbers) = (steps, numbers);

    /// <summary>No steps: every edge, or every face.</summary>
    public static SelectorSteps All { get; } = new([], null);

    /// <summary>The steps, in order (none if <see cref="Numbers"/> is set).</summary>
    public IReadOnlyList<SelectorStep> Steps { get; }

    /// <summary>Edge or face numbers (Kerf's numbering of the solid's subshapes), or null for a real rule.</summary>
    public IReadOnlyList<int>? Numbers { get; }

    public bool IsNumbered => Numbers is not null;

    public static SelectorSteps Of(IEnumerable<SelectorStep> steps) => new([.. steps], null);

    /// <summary>Kerf's own steps as Swarf's, or null if one is along an axis that isn't X, Y or Z (which Swarf doesn't
    /// yet write): what Kerf suggests for a pick.</summary>
    public static SelectorSteps? From(IEnumerable<KerfSelector.Step> steps)
    {
        var list = new List<SelectorStep>();
        foreach (var step in steps)
        {
            SelectorStep? own = step switch
            {
                KerfSelector.OfGeomType t => new TypeStep(t.GeomType),
                KerfSelector.ParallelTo p when KeyOf(p.Axis) is { } key => new ParallelStep(SelectorStep.Axis(key)),
                KerfSelector.GroupByAxis g when KeyOf(g.Axis) is { } key => GroupStep.AlongAxis(SelectorStep.Axis(key), g.Index),
                KerfSelector.GroupByKey k => GroupStep.ByMeasure(k.Key, k.Index),
                _ => null,
            };
            if (own is null)
            {
                return null;
            }

            list.Add(own);
        }

        return new(list, null);
    }

    private static string? KeyOf(Axis axis) => AxisValue.Standard.FirstOrDefault(s => s.Axis.Equals(axis)).Key;

    public static SelectorSteps Numbered(IEnumerable<int> numbers)
    {
        var list = numbers.Distinct().Order().ToArray();
        return list.Length == 0 ? throw new ArgumentException("Numbered needs at least one number.", nameof(numbers)) : new([], list);
    }

    public SelectorSteps Then(SelectorStep step) => IsNumbered ? throw new InvalidOperationException("Numbered stands alone.") : new([.. Steps, step], null);

    // ----- Text: what the tools read and write, and the export writes

    public override string ToString() =>
        Numbers is { } n ? $".Numbered({string.Join(", ", n)})" : string.Concat(Steps.Select(s => "." + s.Text));

    /// <summary>Reads steps as <see cref="ToString"/> writes them, for the assistants' tools (and tests): what it can't
    /// read is an error saying where. Read by hand, a step at a time; the graph and the file hold steps as data.</summary>
    public static SelectorSteps Parse(string? text)
    {
        var reader = new TextReader(text ?? "");
        var steps = new List<SelectorStep>();
        int[]? numbers = null;
        while (!reader.AtEnd)
        {
            var start = reader.At;
            SelectorStep? step;
            int[]? numbered;
            try
            {
                (step, numbered) = reader.Step();
            }
            catch (FormatException)
            {
                throw new SelectorException($"Can't read the selector from \"{reader.From(start)}\".");
            }

            if (numbers is not null || numbered is not null && steps.Count > 0)
            {
                throw new SelectorException("Numbered(…) must be the selector's only step.");
            }

            numbers = numbered;
            if (step is not null)
            {
                steps.Add(step);
            }
        }

        return numbers is not null ? Numbered(numbers) : Of(steps);
    }

    /// <summary>The text's reader: a place in it, and one step read from there. A <see cref="FormatException"/> means
    /// the text isn't a step's; a <see cref="SelectorException"/>, a step that names something that doesn't exist.</summary>
    private sealed class TextReader(string text)
    {
        public int At { get; private set; }

        public bool AtEnd
        {
            get
            {
                Space();
                return At >= text.Length;
            }
        }

        public string From(int start) => text[start..].Trim();

        public (SelectorStep? Step, int[]? Numbers) Step()
        {
            Expect(".");
            switch (Word())
            {
                case "Where":
                    Expect("(");
                    Expect("GeomType");
                    Expect(".");
                    var type = Named<GeomType>(Word(), "geometry type");
                    Expect(")");
                    return (new TypeStep(type), null);
                case "ParallelTo":
                    Expect("(");
                    var parallel = Axis();
                    Expect(")");
                    return (new ParallelStep(parallel), null);
                case "GroupBy":
                    Expect("(");
                    Argument? along = null;
                    ShapeKey? by = null;
                    if (Peek("ShapeKey"))
                    {
                        Expect("ShapeKey");
                        Expect(".");
                        by = Named<ShapeKey>(Word(), "measure");
                    }
                    else
                    {
                        along = Axis();
                    }

                    Expect(")");
                    var take = Take();
                    return (along is not null ? GroupStep.AlongAxis(along, take) : GroupStep.ByMeasure(by!.Value, take), null);
                case "Numbered":
                    Expect("(");
                    var numbers = new List<int> { Number() };
                    while (Peek(","))
                    {
                        Expect(",");
                        numbers.Add(Number());
                    }

                    Expect(")");
                    return (null, [.. numbers]);
                default:
                    throw new FormatException();
            }
        }

        // Which group: .First(), .Last(), [2] or [^2].
        private int Take()
        {
            if (Peek("["))
            {
                Expect("[");
                var fromEnd = Peek("^");
                if (fromEnd)
                {
                    Expect("^");
                }

                var index = Number();
                Expect("]");
                if (fromEnd && index == 0)
                {
                    throw new SelectorException("[^0] is past the last group; the last is [^1] or Last().");
                }

                return fromEnd ? -index : index;
            }

            Expect(".");
            var end = Word();
            Expect("(");
            Expect(")");
            return end switch
            {
                "First" => 0,
                "Last" => -1,
                _ => throw new FormatException(),
            };
        }

        private Argument Axis()
        {
            Expect("Axis");
            Expect(".");
            var key = Word();
            return key is "X" or "Y" or "Z" ? SelectorStep.Axis(key) : throw new FormatException();
        }

        private void Space()
        {
            while (At < text.Length && char.IsWhiteSpace(text[At]))
            {
                At++;
            }
        }

        private bool Peek(string token)
        {
            Space();
            return string.CompareOrdinal(text, At, token, 0, token.Length) == 0;
        }

        private void Expect(string token)
        {
            if (!Peek(token))
            {
                throw new FormatException();
            }

            At += token.Length;
        }

        private string Word()
        {
            Space();
            var start = At;
            while (At < text.Length && (char.IsLetterOrDigit(text[At]) || text[At] == '_'))
            {
                At++;
            }

            return At > start ? text[start..At] : throw new FormatException();
        }

        private int Number()
        {
            Space();
            var start = At;
            while (At < text.Length && char.IsAsciiDigit(text[At]))
            {
                At++;
            }

            return At > start && int.TryParse(text[start..At], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new FormatException();
        }

        private static T Named<T>(string name, string what) where T : struct, Enum =>
            Enum.TryParse<T>(name, ignoreCase: false, out var v) && Enum.IsDefined(v) && !char.IsAsciiDigit(name[0])
                ? v
                : throw new SelectorException($"\"{name}\" isn't a {what} Kerf knows ({string.Join(", ", Enum.GetNames<T>())}).");
    }

    // ----- Applying

    /// <summary>What these steps select of a solid or a sketch, in Kerf's numbering; a number past the end is an error.</summary>
    public ShapeList<Edge> Edges(ModelShape part) => Apply(part, SelectorOf.Edges, part.Edges()).OfType<Edge>();

    public ShapeList<Face> Faces(ModelShape part) => Apply(part, SelectorOf.Faces, part.Faces()).OfType<Face>();

    /// <summary>The steps as Kerf's own, which Kerf applies. An axis that isn't written in as X, Y or Z is refused:
    /// no edit makes one yet, and it is never read as some other axis.</summary>
    private static KerfSelector.Step[] Kerf(IEnumerable<SelectorStep> steps) => [.. steps.Select(step => step switch
    {
        TypeStep t => (KerfSelector.Step)new KerfSelector.OfGeomType(t.Is),
        ParallelStep p => new KerfSelector.ParallelTo(AxisOf(p.To, p)),
        GroupStep { Along: { } along } g => new KerfSelector.GroupByAxis(AxisOf(along, g), g.Take),
        GroupStep g => new KerfSelector.GroupByKey(g.By!.Value, g.Take),
        _ => throw new SelectorException($"Swarf can't apply the step .{step.Text}."),
    })];

    private static Axis AxisOf(Argument argument, SelectorStep step) =>
        argument is Literal { Value: AxisValue { Key: not null } axis }
            ? axis.Axis
            : throw new SelectorException($"The step .{step.Text} needs one of the axes X, Y or Z, written in.");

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
        var kerf = Kerf(Steps);
        try
        {
            return new KerfSelector(type, kerf).Apply(part.AsShape());
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException or NotImplementedException)
        {
            // Kerf can't apply a step to these shapes, such as grouping straight edges by radius: an error naming the
            // step, found by applying the steps one more at a time (Swarf's own knowledge, not Kerf's sentence), with
            // Kerf's words as the detail.
            var at = Steps.Count - 1;
            for (var n = 1; n < Steps.Count; n++)
            {
                if (!Applies(part, type, kerf.Take(n)))
                {
                    at = n - 1;
                    break;
                }
            }

            var step = Steps[at];
            var what = of.ToString().ToLowerInvariant();
            throw new SelectorException($"The step .{step.Text} can't be applied to the {(part is Sketch ? "sketch" : "solid")}'s {what}" +
                                        (at > 0 ? $" left by the steps before it." : "."))
            {
                Detail = e.Message,
                Try = step is GroupStep { By: ShapeKey.Radius }
                    ? $"Only round {what} have a radius: put .Where(GeomType.{(of == SelectorOf.Edges ? "Circle" : "Cylinder")}) before it."
                    : $"Choose steps that suit these {what}, such as .Where(GeomType.{(of == SelectorOf.Edges ? "Line" : "Plane")}) first.",
            };
        }
    }

    // A probe: its selection is thrown away, so anything Kerf warns in it isn't the node's (KerfWarnings.Probe).
    private static bool Applies(ModelShape part, ShapeType type, IEnumerable<KerfSelector.Step> steps) => KerfWarnings.Probe(() =>
    {
        try
        {
            new KerfSelector(type, [.. steps]).Apply(part.AsShape());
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
                s.Append('.').Append(step.Text);
            }
        }

        return s.ToString();
    }

    public bool Equals(SelectorSteps? other) =>
        other is not null && Steps.SequenceEqual(other.Steps) && (Numbers ?? []).SequenceEqual(other.Numbers ?? []) && IsNumbered == other.IsNumbered;

    public override bool Equals(object? obj) => obj is SelectorSteps s && Equals(s);

    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
}
