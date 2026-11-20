using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using KerfSelector = Kerf.Modeling.Selector;

namespace Kerf.Swarf.Core.Selection;

/// <summary>What a selector selects of a shape: its edges, or its faces.</summary>
public enum Selects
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
/// library's text. What a step is given that a maker might drive (an axis, which group to take) is an argument,
/// written as arguments are anywhere, so it can be a number node's value or a loop's pass and survives a rename; what
/// is one of a fixed few (a geometry type, a measure) is a key, as a choice is (D15).
/// <para>
/// Everything that follows references through a graph reaches a step's arguments through <see cref="Arguments"/> and
/// changes them through <see cref="With"/>, so a reference written in a step is found, renamed, copied and deleted as
/// one written straight into an input is.
/// </para>
/// </summary>
public abstract record SelectorStep
{
    /// <summary>The step as the assistants' tools and the C# export write it, without its dot:
    /// <c>ParallelTo(Axis.Z)</c>. Kerf's spelling, which is the export's (D20). An argument that isn't written in (a
    /// group's place taken from a node) is written by <paramref name="argument"/>.</summary>
    public abstract string Write(Func<Argument, string> argument);

    /// <summary>The step's text where every argument is written in; one that isn't shows as <c>…</c>: for a message,
    /// never read back.</summary>
    public string Text => Write(_ => "…");

    /// <summary>The arguments the step holds, each by its name in the file (<c>to</c>, <c>along</c>, <c>take</c>).</summary>
    public virtual IReadOnlyList<KeyValuePair<string, Argument>> Arguments => [];

    /// <summary>The step with each of its arguments put through a function: the same object if none changes.</summary>
    public virtual SelectorStep With(Func<Argument, Argument> map) => this;

    /// <summary>
    /// The name of the argument, if the step has one, that names a node for what that node <i>made</i>, not for its
    /// result (D5's made-by step, F14). A step added to the graph takes its base's place in every plain reference
    /// below it (D2, rule 3) but never in this one: the step still means the same maker. No step has one yet; the
    /// rule is here so that the one traversal that must tell them apart (<c>Nested.With</c>, taking a place) does.
    /// </summary>
    public virtual string? Maker => null;

    /// <summary>A standard axis, written in, for a step: <c>{"axis": "Z"}</c>.</summary>
    public static Argument Axis(string key) =>
        new Literal(AxisValue.Named(key) ?? throw new SelectorException($"\"{key}\" isn't an axis (X, Y or Z)."));

    /// <summary>The key of the standard axis a step's argument is (X, Y or Z), or null if it is anything else.</summary>
    public static string? AxisKey(Argument? argument) => argument is Literal { Value: AxisValue { Key: { } key } } ? key : null;

    /// <summary>A group's place, written in: 0 is the first, −1 the last. <c>{"number": -1}</c>.</summary>
    public static Argument Place(int place) => new Literal(new NumberValue(place, Dimension.None));

    /// <summary>The place a group step's argument is where it is written in as a whole number; null if it is anything
    /// else (a reference, an expression, a loop's pass), which is known only when the selector is worked out.</summary>
    public static int? PlaceOf(Argument? argument) =>
        argument is Literal { Value: NumberValue { Dimension: Dimension.None, Number: var n } } && n == Math.Floor(n) && Math.Abs(n) <= int.MaxValue ? (int)n : null;

    /// <summary>What a group's place is given as, for the messages of what can't be one: a plain whole number.</summary>
    public static Parameter TakeParameter { get; } = new("take", "A group's place", ValueKind.Number) { Dimension = Dimension.None };

    /// <summary>What a step's axis is given as.</summary>
    public static Parameter AxisParameter { get; } = new("axis", "A step's axis", ValueKind.Axis);

    // Arguments are compared by what they say (Literals.Same): an expression read twice from the same text is two
    // calls, and they are the same place. So a selector written again as it reads is the selector it was.
    private protected static bool Same(Argument? a, Argument? b) => Literals.Same(a, b);

    private protected static int Hash(Argument? argument) => argument switch
    {
        null => 0,
        Call call => call.Operation.GetHashCode(StringComparison.Ordinal),
        _ => argument.GetHashCode(),
    };

    private protected static string AxisText(Argument argument, Func<Argument, string> write) => AxisKey(argument) is { } key ? $"Axis.{key}" : write(argument);

    /// <summary>A group's place as the text writes it: <c>.First()</c>, <c>.Last()</c>, <c>[2]</c>, <c>[^2]</c>; and
    /// one that isn't written in, in square brackets as arguments are written anywhere: <c>[pass(@holes)]</c>.</summary>
    private protected static string Taken(Argument take, Func<Argument, string> write)
    {
        if (PlaceOf(take) is not { } place)
        {
            return $"[{write(take)}]";
        }

        return place switch
        {
            0 => ".First()",
            -1 => ".Last()",
            < 0 => $"[^{(-place).ToString(CultureInfo.InvariantCulture)}]",
            _ => $"[{place.ToString(CultureInfo.InvariantCulture)}]",
        };
    }
}

/// <summary>Those of one geometry type: straight edges, flat faces. <c>{"step": "type", "is": "line"}</c>. The type is
/// a key, one of a fixed few, as a choice is.</summary>
public sealed record TypeStep(GeomType Is) : SelectorStep
{
    public override string Write(Func<Argument, string> argument) => $"Where(GeomType.{Is})";
}

/// <summary>Those parallel to an axis. <c>{"step": "parallel", "to": {"axis": "Z"}}</c>.</summary>
public sealed record ParallelStep(Argument To) : SelectorStep
{
    public override string Write(Func<Argument, string> argument) => $"ParallelTo({AxisText(To, argument)})";

    public override IReadOnlyList<KeyValuePair<string, Argument>> Arguments => [new("to", To)];

    public override SelectorStep With(Func<Argument, Argument> map) => map(To) is var to && ReferenceEquals(to, To) ? this : new ParallelStep(to);

    public bool Equals(ParallelStep? other) => other is not null && Same(To, other.To);

    public override int GetHashCode() => Hash(To);
}

/// <summary>
/// One group of those grouped along an axis, or by a measure (length, area, radius): <c>{"step": "group", "along":
/// {"axis": "Z"}, "take": {"number": -1}}</c> or <c>{"step": "group", "by": "length", "take": {"number": 0}}</c>. The
/// group taken is an argument, a plain whole number: from 0, or from the end when negative (−1 is the last). Being an
/// argument it can be a loop's pass, so a loop can work on the first group, then the second (D5). The measure is a key.
/// </summary>
public sealed record GroupStep : SelectorStep
{
    private GroupStep(Argument? along, ShapeKey? by, Argument take) => (Along, By, Take) = (along, by, take);

    /// <summary>The axis they are grouped along; null when grouped by a measure.</summary>
    public Argument? Along { get; }

    /// <summary>The measure they are grouped by; null when grouped along an axis.</summary>
    public ShapeKey? By { get; }

    /// <summary>Which group: a plain whole number, from 0, or from the end when negative.</summary>
    public Argument Take { get; }

    /// <summary>Which group, where that is written in (<see cref="SelectorStep.PlaceOf"/>); null where it is taken
    /// from elsewhere.</summary>
    public int? Index => PlaceOf(Take);

    public static GroupStep AlongAxis(Argument axis, Argument take) => new(axis, null, take);

    public static GroupStep AlongAxis(Argument axis, int take) => new(axis, null, Place(take));

    public static GroupStep ByMeasure(ShapeKey measure, Argument take) => new(null, measure, take);

    public static GroupStep ByMeasure(ShapeKey measure, int take) => new(null, measure, Place(take));

    public override string Write(Func<Argument, string> argument) =>
        (Along is { } axis ? $"GroupBy({AxisText(axis, argument)})" : $"GroupBy(ShapeKey.{By})") + Taken(Take, argument);

    public override IReadOnlyList<KeyValuePair<string, Argument>> Arguments =>
        Along is { } along ? [new("along", along), new("take", Take)] : [new("take", Take)];

    public override SelectorStep With(Func<Argument, Argument> map)
    {
        var along = Along is null ? null : map(Along);
        var take = map(Take);
        return ReferenceEquals(along, Along) && ReferenceEquals(take, Take) ? this : new GroupStep(along, By, take);
    }

    public bool Equals(GroupStep? other) => other is not null && By == other.By && Same(Along, other.Along) && Same(Take, other.Take);

    public override int GetHashCode() => HashCode.Combine(By, Hash(Along), Hash(Take));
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

    /// <summary>Every argument the steps hold, in order (see <see cref="SelectorStep.Arguments"/>).</summary>
    public IEnumerable<Argument> Arguments => Steps.SelectMany(step => step.Arguments).Select(a => a.Value);

    /// <summary>Whether every argument is written in, so the rule can be applied as it stands; one that isn't is given
    /// its value where the selector is worked out, in its own place in the graph (the evaluator).</summary>
    public bool IsWrittenIn => Arguments.All(a => a is Literal);

    /// <summary>The steps with each argument put through a function (see <see cref="SelectorStep.With"/>): the same
    /// object if none changes. With <paramref name="takingPlace"/>, an argument that names a node for what it made
    /// (<see cref="SelectorStep.Maker"/>) is left as it is.</summary>
    public SelectorSteps With(Func<Argument, Argument> map, bool takingPlace = false)
    {
        if (IsNumbered || Steps.Count == 0)
        {
            return this;
        }

        var steps = Steps.Select(step => step.With(takingPlace && step.Maker is { } maker
            ? argument => step.Arguments.Any(a => a.Key == maker && ReferenceEquals(a.Value, argument)) ? argument : map(argument)
            : map)).ToArray();
        return steps.Zip(Steps).All(pair => ReferenceEquals(pair.First, pair.Second)) ? this : new(steps, null);
    }

    /// <summary>The steps as the tools' text, every argument written in; one that isn't shows as <c>…</c>
    /// (<see cref="SelectorStep.Text"/>). The tools write through <see cref="Write"/>.</summary>
    public override string ToString() => Write(_ => "…");

    /// <summary>The steps as the tools' text writes them: <c>.GroupBy(Axis.Z).Last()</c>. An argument that isn't
    /// written in is written by <paramref name="argument"/>, as the tools write an argument anywhere.</summary>
    public string Write(Func<Argument, string> argument) =>
        Numbers is { } n ? $".Numbered({string.Join(", ", n)})" : string.Concat(Steps.Select(s => "." + s.Write(argument)));

    /// <summary>Reads steps as <see cref="Write"/> writes them, for the assistants' tools (and tests): what it can't
    /// read is an error saying where. Read by hand, a step at a time; the graph and the file hold steps as data.</summary>
    /// <param name="text">The steps.</param>
    /// <param name="argument">Reads a group's place that isn't a number written in (<c>[pass(@holes)]</c>), as the
    /// caller reads an argument anywhere; null where there is nothing to read one against, which refuses it.</param>
    public static SelectorSteps Parse(string? text, Func<string, Argument>? argument = null)
    {
        var reader = new TextReader(text ?? "", argument);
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
    private sealed class TextReader(string text, Func<string, Argument>? argument)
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

        // Which group: .First(), .Last(), [2] or [^2]; or, in the brackets, anything a number can be given as.
        private Argument Take()
        {
            if (Peek("["))
            {
                Expect("[");
                var inside = At;
                var fromEnd = Peek("^");
                if (fromEnd)
                {
                    Expect("^");
                }

                if (TryNumber() is { } index && Peek("]"))
                {
                    Expect("]");
                    if (fromEnd && index == 0)
                    {
                        throw new SelectorException("[^0] is past the last group; the last is [^1] or Last().");
                    }

                    return SelectorStep.Place(fromEnd ? -index : index);
                }

                // Not a number written in: the text up to the bracket that closes this one, read as an argument.
                At = inside;
                var depth = 0;
                while (At < text.Length && (depth > 0 || text[At] != ']'))
                {
                    depth += text[At] is '[' or '(' ? 1 : text[At] is ']' or ')' ? -1 : 0;
                    At++;
                }

                var written = text[inside..At].Trim();
                Expect("]");
                if (written.Length == 0)
                {
                    throw new FormatException();
                }

                return argument is null
                    ? throw new SelectorException($"A group's place is a whole number here ([2], [^1], First() or Last()), not \"{written}\".")
                    : argument(written);
            }

            Expect(".");
            var end = Word();
            Expect("(");
            Expect(")");
            return end switch
            {
                "First" => SelectorStep.Place(0),
                "Last" => SelectorStep.Place(-1),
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

        private int Number() => TryNumber() ?? throw new FormatException();

        // A whole number written in digits, or null (and nothing read) if there isn't one here.
        private int? TryNumber()
        {
            Space();
            var start = At;
            while (At < text.Length && char.IsAsciiDigit(text[At]))
            {
                At++;
            }

            if (At > start && int.TryParse(text[start..At], NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            {
                return n;
            }

            At = start;
            return null;
        }

        private static T Named<T>(string name, string what) where T : struct, Enum =>
            Enum.TryParse<T>(name, ignoreCase: false, out var v) && Enum.IsDefined(v) && !char.IsAsciiDigit(name[0])
                ? v
                : throw new SelectorException($"\"{name}\" isn't a {what} Kerf knows ({string.Join(", ", Enum.GetNames<T>())}).");
    }

    // ----- Applying

    /// <summary>What these steps select of a solid or a sketch, in Kerf's numbering; a number past the end is an error.</summary>
    public ShapeList<Edge> Edges(ModelShape part) => Apply(part, Selects.Edges, part.Edges()).OfType<Edge>();

    public ShapeList<Face> Faces(ModelShape part) => Apply(part, Selects.Faces, part.Faces()).OfType<Face>();

    /// <summary>The steps as Kerf's own, which Kerf applies. Every argument must be written in by now (the evaluator
    /// gives each its value first). An axis that isn't X, Y or Z is refused: no edit makes one yet, and it is never
    /// read as some other axis. A group's place that isn't a plain whole number is refused, saying what it is.</summary>
    private static KerfSelector.Step[] Kerf(IEnumerable<SelectorStep> steps) => [.. steps.Select(step => step switch
    {
        TypeStep t => (KerfSelector.Step)new KerfSelector.OfGeomType(t.Is),
        ParallelStep p => new KerfSelector.ParallelTo(AxisOf(p.To, p)),
        GroupStep { Along: { } along } g => new KerfSelector.GroupByAxis(AxisOf(along, g), PlaceOf(g)),
        GroupStep g => new KerfSelector.GroupByKey(g.By!.Value, PlaceOf(g)),
        _ => throw new SelectorException($"Swarf can't apply the step .{step.Text}."),
    })];

    private static Axis AxisOf(Argument argument, SelectorStep step) =>
        argument is Literal { Value: AxisValue { Key: not null } axis }
            ? axis.Axis
            : throw new SelectorException($"The step .{step.Text} needs one of the axes X, Y or Z, written in: Swarf can't yet take a step's axis from a node.");

    private static int PlaceOf(GroupStep step) => step.Index ?? throw new SelectorException(step.Take switch
    {
        Literal { Value: NumberValue { Dimension: Dimension.None } n } =>
            $"The step .{step.Text} takes a group by its place, a whole number (0 is the first, -1 the last), not {NumberValue.Format(n.Number)}.",
        Literal { Value: NumberValue n } =>
            $"The step .{step.Text} takes a group by its place, a plain whole number (0 is the first, -1 the last), not {Parameter.Describe(n.Dimension)}.",
        Literal { Value: var other } =>
            $"The step .{step.Text} takes a group by its place, a plain whole number (0 is the first, -1 the last), not {Parameter.Describe(other.Kind)}.",
        _ => $"The step .{step.Text} takes a group by a place that isn't worked out here.",
    });

    private ShapeList<Shape> Apply<T>(ModelShape part, Selects of, ShapeList<T> all) where T : IShape
    {
        if (Numbers is { } numbers)
        {
            var past = numbers.FirstOrDefault(n => n >= all.Count, -1);
            if (past >= 0)
            {
                throw new SelectorException($"There is no {(of == Selects.Edges ? "edge" : "face")} {past}: the {(part is Sketch ? "sketch" : "solid")} has {all.Count}, numbered from 0.");
            }

            return new ShapeList<Shape>(numbers.Select(n => all[n].AsShape()));
        }

        var type = of == Selects.Edges ? ShapeType.Edge : ShapeType.Face;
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
                    ? $"Only round {what} have a radius: put .Where(GeomType.{(of == Selects.Edges ? "Circle" : "Cylinder")}) before it."
                    : $"Choose steps that suit these {what}, such as .Where(GeomType.{(of == Selects.Edges ? "Line" : "Plane")}) first.",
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
    /// the solid's edges or faces. An argument that isn't written in is written by <paramref name="argument"/>, as
    /// the export writes an argument anywhere.</summary>
    public string CSharp(string shape, Selects of, Func<Argument, string> argument)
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
                s.Append('.').Append(step.Write(argument));
            }
        }

        return s.ToString();
    }

    public bool Equals(SelectorSteps? other) =>
        other is not null && Steps.SequenceEqual(other.Steps) && (Numbers ?? []).SequenceEqual(other.Numbers ?? []) && IsNumbered == other.IsNumbered;

    public override bool Equals(object? obj) => obj is SelectorSteps s && Equals(s);

    // By the steps' kinds and what is written in: two rules that differ only in an argument taken from elsewhere hash
    // alike and are told apart by Equals.
    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
}
