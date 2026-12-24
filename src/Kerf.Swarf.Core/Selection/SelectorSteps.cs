using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Kerf.Geometry;
using KerfSelector = Kerf.Modeling.Selector;

namespace Kerf.Swarf.Core.Selection;

/// <summary>What a selector selects of a shape: its edges, or its faces; or, for what a node remembers of its own
/// (<see cref="Node.Taken"/>), the places its rule took.</summary>
public enum Selects
{
    Edges,
    Faces,

    /// <summary>Where a curve starts and which way it runs, or which of several meetings is taken: chosen by a node's rule,
    /// not by steps.</summary>
    Places,
}

/// <summary>A selection error: steps that can't be read, or a number past the solid's last edge or face.</summary>
public sealed class SelectorException(string message) : Exception(Values.InWords.Plain(message))
{
    private readonly string? _try;

    /// <summary>What to do about it, in Swarf's words (D17).</summary>
    public string? Try { get => Values.InWords.Plain(_try); init => _try = value; }

    /// <summary>The message and what to try as given, each length in them carried as a value (<see cref="Values.InWords"/>).</summary>
    public (string Message, string? Try) Carrying => (message, _try);

    /// <summary>Kerf's own words, where Kerf refused the steps: kept as the error's detail, never its message.</summary>
    public string? Detail { get; init; }

    /// <summary>The error's code (D17): a rule that can't be applied, unless the step says more (a made-by step's).</summary>
    public string Code { get; init; } = "swarf.bad-selector";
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
    public string Text => Write(Shown);

    /// <summary>An argument in a message: a plain number written in as its number (<c>Near(10, 0, 5)</c>), anything
    /// else as <c>…</c>.</summary>
    public static string Shown(Argument argument) =>
        argument is Literal { Value: NumberValue n } ? NumberValue.Format(n.Number) : "…";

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

    /// <summary>What an <c>of</c> step's faces are given as: a selector of faces (D5).</summary>
    public static Parameter FacesParameter { get; } = new("faces", "The faces whose edges a step takes", ValueKind.Faces);

    /// <summary>What a <c>near</c> step's point is given as: a vector from the origin, in millimetres.</summary>
    public static Parameter PointParameter { get; } = new("point", "The point a step goes nearest to", ValueKind.Vector);

    /// <summary>How many a <c>near</c> step keeps: a plain whole number, 1 or more.</summary>
    public static Parameter CountParameter { get; } = new("count", "How many a step keeps", ValueKind.Number) { Dimension = Dimension.None };

    /// <summary>What a <c>made-by</c> step's node is given as: a node whose result is a solid or a sketch, by reference.</summary>
    public static Parameter MakerParameter { get; } = new("node", "Made by", ValueKind.Part) { AlsoAccepts = [ValueKind.Sketch] };

    /// <summary>What a step's argument of a name is given as: what the evaluator, the check and the tools read it by.</summary>
    public static Parameter ParameterFor(string name) => name switch
    {
        "take" => TakeParameter,
        "faces" => FacesParameter,
        "point" => PointParameter,
        "count" => CountParameter,
        "node" => MakerParameter,
        _ => AxisParameter,
    };

    /// <summary>A plain whole number written in, for a step's count.</summary>
    public static Argument Plain(int n) => new Literal(new NumberValue(n, Dimension.None));

    /// <summary>Whether this step is one of Kerf's own (applied by Kerf's <see cref="KerfSelector"/>), not one Swarf
    /// applies over Kerf's topology.</summary>
    public virtual bool IsKerfs => true;

    /// <summary>Whether the step is only for a selector of edges (the edges round faces, a chain of them).</summary>
    public virtual bool EdgesOnly => false;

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
public sealed record TypeStep(GeometryKind Is) : SelectorStep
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

/// <summary>Which edges round a face an <see cref="OfStep"/> takes: all of them, the outer boundary, or the holes'.</summary>
public enum EdgeLoop
{
    All,
    Outer,
    Holes,
}

/// <summary>
/// The edges round some faces (D5): all of them, the outer boundary only, or the holes' only.
/// <c>{"step": "of", "faces": {…a selector of faces…}, "loop": "outer"}</c>; in the text <c>.OuterEdgesOf(faces(…))</c>,
/// <c>.EdgesOf(…)</c> or <c>.HoleEdgesOf(…)</c>. "The top edges but not the hole's rim" is the top face's outer loop.
/// The faces are a selector of their own, an argument like any other (so it is renamed, copied and checked as one), of
/// the same solid as the edges; the edges kept are those so far that are round them. Applied by Swarf, over Kerf's
/// faces and wires.
/// </summary>
public sealed record OfStep(Argument Faces, EdgeLoop Loop) : SelectorStep
{
    public override string Write(Func<Argument, string> argument) => $"{Name(Loop)}({argument(Faces)})";

    /// <summary>The text's name for each loop.</summary>
    public static string Name(EdgeLoop loop) => loop switch
    {
        EdgeLoop.Outer => "OuterEdgesOf",
        EdgeLoop.Holes => "HoleEdgesOf",
        _ => "EdgesOf",
    };

    /// <summary>The file's key for each loop.</summary>
    public static string Key(EdgeLoop loop) => loop.ToString().ToLowerInvariant();

    /// <summary>The loop a key names, or null.</summary>
    public static EdgeLoop? LoopOf(string key) => Enum.GetValues<EdgeLoop>().Cast<EdgeLoop?>().FirstOrDefault(l => Key(l!.Value) == key);

    public override bool IsKerfs => false;

    public override bool EdgesOnly => true;

    public override IReadOnlyList<KeyValuePair<string, Argument>> Arguments => [new("faces", Faces)];

    public override SelectorStep With(Func<Argument, Argument> map) => map(Faces) is var faces && ReferenceEquals(faces, Faces) ? this : this with { Faces = faces };

    // The faces are compared whole, as any selector is, what they remember included: a fill of them is a change to the
    // graph, which must reach it (an immutable dictionary keeps an equal value as it was).
    public bool Equals(OfStep? other) => other is not null && Loop == other.Loop && Same(Faces, other.Faces);

    public override int GetHashCode() => HashCode.Combine(Loop, Faces is Selector f ? f.Steps?.GetHashCode() ?? 0 : Hash(Faces));
}

/// <summary>
/// Each edge carried on along the edges that meet it smoothly (D5): a fillet's edges and the edges tangent to them, a
/// rounded outline whole from one of its edges. <c>{"step": "chain"}</c>; <c>.Chain()</c>. Applied by Swarf: two edges
/// meet smoothly where they share an end and their directions there are one line, within a hundred-thousandth of a
/// radian (Kerf 0.9.0 has no test of its own for this).
/// </summary>
public sealed record ChainStep : SelectorStep
{
    public override string Write(Func<Argument, string> argument) => "Chain()";

    public override bool IsKerfs => false;

    public override bool EdgesOnly => true;
}

/// <summary>
/// The one nearest a point, or the nearest few (D5): <c>{"step": "near", "point": {…a vector…}, "count": {"number": 1}}</c>;
/// <c>.Near(10, 0, 5)</c>, <c>.Near(10, 0, 5, 2)</c>. Distance is Kerf's, from the point to the nearest place on each.
/// Two at the same distance where only one of them is kept is the selector's error, never a coin toss.
/// </summary>
public sealed record NearStep(Argument Point, Argument Count) : SelectorStep
{
    public override string Write(Func<Argument, string> argument)
    {
        var point = Point is Call { Operation: Literals.VectorOperation } v && v.Arguments.TryGetValue("x", out var x) && v.Arguments.TryGetValue("y", out var y) &&
                    v.Arguments.TryGetValue("z", out var z)
            ? $"{argument(x)}, {argument(y)}, {argument(z)}"
            : argument(Point);
        return PlaceOf(Count) == 1 ? $"Near({point})" : $"Near({point}, {(PlaceOf(Count) is { } n ? n.ToString(CultureInfo.InvariantCulture) : argument(Count))})";
    }

    public override bool IsKerfs => false;

    public override IReadOnlyList<KeyValuePair<string, Argument>> Arguments => [new("point", Point), new("count", Count)];

    public override SelectorStep With(Func<Argument, Argument> map)
    {
        var (point, count) = (map(Point), map(Count));
        return ReferenceEquals(point, Point) && ReferenceEquals(count, Count) ? this : new NearStep(point, count);
    }

    public bool Equals(NearStep? other) => other is not null && Same(Point, other.Point) && Same(Count, other.Count);

    public override int GetHashCode() => HashCode.Combine(Hash(Point), Hash(Count));
}

/// <summary>
/// Those the named node's operation made (D5; F14): <c>{"step": "made-by", "node": {"node": "…"}}</c>; <c>.MadeBy(@cut1)</c>.
/// Of the edges or faces so far it keeps those Kerf's record of that operation says it brought in or created
/// (<c>Select.Last</c>): what was new, and what came from what the operation brought (a tool, a copy, a feature joined
/// on), untouched or rebuilt; not what was there before it (the target's faces, kept or trimmed). So the rim and the
/// wall a cut made, the faces a fillet made, the walls and top of a boss extruded onto a plate. Such a rule doesn't
/// depend on where anything is, so it survives a change of size or place that would break a rule of position.
/// <para>
/// For now the node must be the selector's own shape (D5: "made by, for now, only of the selector's own shape"): Kerf's
/// record is of one operation, and nothing in Kerf 0.9.0 follows an edge or a face through the steps after it. Any other
/// node, an operation that records nothing (a shell, a split, a sweep or a thickening of its own, an offset of a sketch),
/// one that gives back what it was given (a move, a fillet with no edges chosen), and one that made nothing of the kind
/// selected are each the selector's error, saying so: never an empty or a guessed selection.
/// </para>
/// <para>
/// The node is the step's argument by reference, so it is renamed, copied and checked as any reference is; it is never
/// handed on (<see cref="SelectorStep.Maker"/>): a step taking its place, or its deletion, leaves the step naming what
/// it named, or naming nothing, which is loud, and never quietly another maker.
/// </para>
/// </summary>
public sealed record MadeByStep(Argument Node) : SelectorStep
{
    public override string Write(Func<Argument, string> argument) => $"MadeBy({argument(Node)})";

    public override bool IsKerfs => false;

    public override string? Maker => "node";

    /// <summary>The maker's name, for messages only, where the evaluator gave the step its node's value: never part of
    /// what the step is.</summary>
    public string? Name { get; init; }

    public override IReadOnlyList<KeyValuePair<string, Argument>> Arguments => [new("node", Node)];

    public override SelectorStep With(Func<Argument, Argument> map) => map(Node) is var node && ReferenceEquals(node, Node) ? this : this with { Node = node };

    // The name too: a selection cached for one maker is never said in another's name.
    public bool Equals(MadeByStep? other) => other is not null && Same(Node, other.Node) && Name == other.Name;

    public override int GetHashCode() => Hash(Node);
}

/// <summary>The keys the file holds for a step's geometry type and measure (D5): lower case, as choices' keys are.</summary>
public static class SelectorKeys
{
    public static string Of(GeometryKind type) => Expectation.Key(type);

    public static string Of(ShapeKey measure) => measure.ToString().ToLowerInvariant();

    public static GeometryKind? Type(string key) => Enum.GetValues<GeometryKind>().Cast<GeometryKind?>().FirstOrDefault(t => Of(t!.Value) == key);

    public static ShapeKey? Measure(string key) => Enum.GetValues<ShapeKey>().Cast<ShapeKey?>().FirstOrDefault(m => Of(m!.Value) == key);

    public static string Types => string.Join(", ", Enum.GetValues<GeometryKind>().Select(Of));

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
    public static SelectorSteps? From(IEnumerable<KerfSelector.Stage> steps)
    {
        var list = new List<SelectorStep>();
        foreach (var step in steps)
        {
            SelectorStep? own = step switch
            {
                KerfSelector.OfGeometryKind t => new TypeStep(t.GeometryKind),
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

    private static string? KeyOf(Axis3D axis) => AxisValue.Standard.FirstOrDefault(s => s.Axis.Equals(axis)).Key;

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

    /// <summary>
    /// The steps with each selector inside them (an <c>of</c> step's faces) worked out on a shape in hand: for picks,
    /// suggestions and counts, which are made on the solid in the view, where the faces are of that same solid. A
    /// selector inside whose steps aren't all written in is left as it is (only its own place in the graph can work it
    /// out). The graph's evaluation never uses this: it works each one out in its own place.
    /// </summary>
    /// <param name="shape">The shape in hand.</param>
    /// <param name="of">What the selector selects of, as the graph holds it: a made-by step that names it (or names
    /// <see cref="SelectorSearch.ThisShape"/>, a suggestion's) names the shape in hand. One that names anything else is
    /// left as it is, and can't be applied here.</param>
    public SelectorSteps On(ModelShape shape, Argument? of = null) => With(argument => argument switch
    {
        Selector { Selects: Selects.Faces, Steps: { } inner } when inner.On(shape, of) is { IsWrittenIn: true } written =>
            new Literal(new FacesValue(written.Faces(shape), shape)),
        NodeReference when Steps.OfType<MadeByStep>().Any(m => ReferenceEquals(m.Node, argument)) &&
                           (ReferenceEquals(argument, SelectorSearch.ThisShape) || of is not null && Operations.Literals.Same(argument, of)) =>
            new Literal(shape switch { Sketch sketch => new SketchValue(sketch), _ => new PartValue((Part)shape) }),
        // A point written in as three plain lengths (a suggestion's, the tools' text read with nothing to read it
        // against): its value, as the evaluator would give it.
        Call { Operation: Operations.Literals.VectorOperation } v when Operations.Literals.Value(v) is VectorValue point => new Literal(point),
        _ => argument,
    });

    /// <summary>The steps with each selector inside them that selects of <see cref="SelectorSearch.ThisShape"/> (a
    /// suggestion, made before it knew the node it would be written in) given the shape it is of, by reference.</summary>
    public SelectorSteps Bound(Argument of) => With(argument => argument switch
    {
        Selector inner when ReferenceEquals(inner.Of, SelectorSearch.ThisShape) => new Selector(inner.Selects, of, inner.Steps?.Bound(of), null),
        // A suggestion's made-by names the shape picked on, which is the selector's own (F14).
        _ when ReferenceEquals(argument, SelectorSearch.ThisShape) => of with { }, // its own object: never the shape's, which traversals tell apart by reference
        _ => argument,
    });

    /// <summary>The steps as the tools' text, every argument written in; one that isn't shows as <c>…</c>
    /// (<see cref="SelectorStep.Text"/>). The tools write through <see cref="Write"/>.</summary>
    public override string ToString() => Write(SelectorStep.Shown);

    /// <summary>The steps as the tools' text writes them: <c>.GroupBy(Axis.Z).Last()</c>. An argument that isn't
    /// written in is written by <paramref name="argument"/>, as the tools write an argument anywhere.</summary>
    public string Write(Func<Argument, string> argument) =>
        Numbers is { } n ? $".Numbered({string.Join(", ", n)})" : string.Concat(Steps.Select(s => "." + s.Write(argument)));

    /// <summary>Reads steps as <see cref="Write"/> writes them, for the assistants' tools (and tests): what it can't
    /// read is an error saying where. Read by hand, a step at a time; the graph and the file hold steps as data.</summary>
    /// <param name="text">The steps.</param>
    /// <param name="argument">Reads an argument a step is given that isn't a plain number written in (a group's place
    /// <c>[pass(@holes)]</c>, an axis <c>@axis1</c>, an <c>of</c> step's faces, a point that is an expression), with
    /// what it is given as, as the caller reads an argument anywhere; null where there is nothing to read one against,
    /// which refuses it (a point's plain numbers are then millimetres).</param>
    public static SelectorSteps Parse(string? text, Func<string, Parameter, Argument>? argument = null)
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
    private sealed class TextReader(string text, Func<string, Parameter, Argument>? argument)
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
            var word = Word();
            switch (word)
            {
                case "Where":
                    Expect("(");
                    Expect("GeomType");
                    Expect(".");
                    var type = Named<GeometryKind>(Word(), "geometry type");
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
                case "EdgesOf" or "OuterEdgesOf" or "HoleEdgesOf":
                {
                    var name = word;
                    var loop = name switch { "OuterEdgesOf" => EdgeLoop.Outer, "HoleEdgesOf" => EdgeLoop.Holes, _ => EdgeLoop.All };
                    var faces = Bracketed();
                    return (new OfStep(Given(faces, SelectorStep.FacesParameter, $"The step .{name}(…) takes a selector of faces, read from the node it is written in"), loop), null);
                }

                case "Chain":
                    Expect("(");
                    Expect(")");
                    return (new ChainStep(), null);
                case "Near":
                    return (Near(Bracketed()), null);
                case "MadeBy":
                {
                    var maker = Bracketed();
                    return (new MadeByStep(maker.Length == 0
                        ? throw new FormatException()
                        : Given(maker, SelectorStep.MakerParameter, "The step .MadeBy(…) names a node, read from the node it is written in")), null);
                }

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
                    : argument(written, SelectorStep.TakeParameter);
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

        // A standard axis written in, Axis.Z; or, up to the bracket that closes the step, an axis given as the caller
        // reads one anywhere: @axis1, a path, an axis moved through a point (D5, D10).
        private Argument Axis()
        {
            if (Peek("Axis"))
            {
                Expect("Axis");
                Expect(".");
                var key = Word();
                return key is "X" or "Y" or "Z" ? SelectorStep.Axis(key) : throw new FormatException();
            }

            var start = At;
            var depth = 0;
            while (At < text.Length && (depth > 0 || text[At] != ')'))
            {
                depth += text[At] is '[' or '(' ? 1 : text[At] is ']' or ')' ? -1 : 0;
                At++;
            }

            var written = text[start..At].Trim();
            return written.Length == 0
                ? throw new FormatException()
                : Given(written, SelectorStep.AxisParameter, "A step's axis is X, Y or Z here (Axis.Z)");
        }

        // What is inside a step's brackets, the brackets read: Near(10, 0, 5) is "10, 0, 5".
        private string Bracketed()
        {
            Expect("(");
            var start = At;
            var depth = 0;
            while (At < text.Length && (depth > 0 || text[At] != ')'))
            {
                depth += text[At] is '[' or '(' ? 1 : text[At] is ']' or ')' ? -1 : 0;
                At++;
            }

            var inside = text[start..At].Trim();
            Expect(")");
            return inside;
        }

        // An argument read as the caller reads one; with nothing to read it against, refused, saying what it could be.
        private Argument Given(string written, Parameter parameter, string refused) =>
            argument is null ? throw new SelectorException($"{refused}, not \"{written}\".") : argument(written, parameter);

        // Near's point and count: one argument (a point from elsewhere), two (that and a count), three (x, y and z) or
        // four (and a count). A count is a plain whole number, or what gives one.
        private NearStep Near(string inside)
        {
            var items = Items(inside);
            if (items.Count is < 1 or > 4 || items.Any(i => i.Length == 0))
            {
                throw new FormatException();
            }

            var (point, count) = items.Count switch
            {
                1 => (items[0], null),
                2 => (items[0], items[1]),
                3 => ($"({string.Join(", ", items)})", (string?)null),
                _ => ($"({string.Join(", ", items.Take(3))})", items[3]),
            };
            Argument at;
            if (argument is not null)
            {
                at = argument(point, SelectorStep.PointParameter);
            }
            else
            {
                // Read with nothing to read against (a test, a scene): three plain numbers, in millimetres.
                var numbers = items.Take(3).Select(i => double.TryParse(i, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x) ? (double?)x : null).ToList();
                at = items.Count >= 3 && numbers.All(n => n is not null)
                    ? Operations.Literals.Vector(Literal.Number(numbers[0]!.Value, NumberUnit.Millimetre), Literal.Number(numbers[1]!.Value, NumberUnit.Millimetre),
                        Literal.Number(numbers[2]!.Value, NumberUnit.Millimetre))
                    : throw new SelectorException($"The step .Near(…) takes a point as three numbers in millimetres here, not \"{inside}\".");
            }

            Argument many = count is null ? SelectorStep.Plain(1)
                : int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? SelectorStep.Plain(n)
                : Given(count, SelectorStep.CountParameter, "The step .Near(…) keeps a whole number of the nearest here");
            return new NearStep(at, many);
        }

        // Items split at the commas outside any brackets.
        private static List<string> Items(string inside)
        {
            var items = new List<string>();
            var depth = 0;
            var start = 0;
            for (var i = 0; i < inside.Length; i++)
            {
                depth += inside[i] is '[' or '(' ? 1 : inside[i] is ']' or ')' ? -1 : 0;
                if (inside[i] == ',' && depth == 0)
                {
                    items.Add(inside[start..i].Trim());
                    start = i + 1;
                }
            }

            items.Add(inside[start..].Trim());
            return items;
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
    private static KerfSelector.Stage[] Kerf(IEnumerable<SelectorStep> steps) => [.. steps.Select(Kerf)];

    private static KerfSelector.Stage Kerf(SelectorStep step) => step switch
    {
        TypeStep t => new KerfSelector.OfGeometryKind(t.Is),
        ParallelStep p => new KerfSelector.ParallelTo(AxisOf(p.To, p)),
        GroupStep { Along: { } along } g => new KerfSelector.GroupByAxis(AxisOf(along, g), PlaceOf(g)),
        GroupStep g => new KerfSelector.GroupByKey(g.By!.Value, PlaceOf(g)),
        _ => throw new SelectorException($"Swarf can't apply the step .{step.Text}."),
    };

    // A step's axis, by now worked out: a standard one written in, or one taken from a node (D5, D10), which the
    // evaluator has given its value here. Anything else is refused, and never read as some other axis.
    private static Axis3D AxisOf(Argument argument, SelectorStep step) =>
        argument is Literal { Value: AxisValue axis }
            ? axis.Axis
            : throw new SelectorException($"The step .{step.Text} needs an axis: X, Y or Z, or one from a node, and this isn't one.");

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

        var type = of == Selects.Edges ? ShapeKind.Edge : ShapeKind.Face;
        if (!Steps.All(step => step.IsKerfs))
        {
            return Swarfs(part, of, all.AsShapes());
        }

        var kerf = Kerf(Steps);
        // Kerf gives a selector it can't apply as a failed result (Kerf 0.10.0's one way to fail); a thrown exception is
        // still caught, so a step Kerf measures by throwing is refused in the same words.
        global::Kerf.Result<ShapeList<Shape>> applied;
        try
        {
            applied = Values.KerfSeam.Planted("selector", new KerfSelector(type, kerf).Apply(part.Shape));
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: false))
        {
            // Kerf's alone, whatever type Kerf throws it as (KerfFaults.Threw): a bug in Kerf is no step that can't be
            // applied, and a fault in Swarf's own code, or one whose fault can't be told, isn't caught, so goes on to the
            // safety net, never said as a step.
            if (KerfFaults.Threw(e) == KerfThrew.Bug)
            {
                throw KerfBug(KerfFaults.Of(e, "the selector's steps").Diagnostics);
            }

            throw NotApplied(part, of, type, kerf, (e as ModelingException)?.Error, e.Message);
        }

        if (KerfFaults.Holds(applied.Diagnostics))
        {
            throw KerfBug(applied.Diagnostics);
        }

        return applied.TryGetValue(out var selected) ? selected : throw NotApplied(part, of, type, kerf, applied.Error, applied.Error?.Message);
    }

    // A fault in Kerf met applying the steps (KerfFaults): no step is said to be unsuited, and the search for which step
    // fails ends, as a fault is never a step that doesn't apply. Still a SelectorException, so everything that catches one
    // (State, the app, the assistants) says it as it says any refusal of a selector; Kerf's words are the detail.
    private static SelectorException KerfBug(IReadOnlyList<global::Kerf.Diagnostic> diagnostics) =>
        new("Kerf couldn't apply the selector's steps: it met a fault of its own, a bug in Kerf, not a problem with the steps or the shape.")
        {
            Code = KerfFaults.Fault,
            Try = Values.Explain.Report,
            Detail = string.Join(" ", diagnostics.Where(d => d.IsError).Select(d => d.Message)),
        };

    // Kerf can't apply a step to these shapes, such as grouping straight edges by radius: an error naming the step, which
    // Kerf gives as a number (modeling.selector-not-applicable's step, from Kerf 0.10.0: request 14), never read from its
    // sentence, with Kerf's words as the detail. Where Kerf doesn't say, it is found by applying the steps one more at a time.
    private SelectorException NotApplied(ModelShape part, Selects of, ShapeKind type, IReadOnlyList<KerfSelector.Stage> kerf, global::Kerf.Diagnostic? said, string? detail)
    {
        var at = Steps.Count - 1;
        if (said is not null && said.Code == ModelingDiagnostics.SelectorNotApplicable &&
            said.TryGetValue(global::Kerf.DiagnosticValue.Step, out var step) && step >= 0 && step < Steps.Count && step == Math.Floor(step))
        {
            at = (int)step;
        }
        else
        {
            for (var n = 1; n < Steps.Count; n++)
            {
                if (!Applies(part, type, kerf.Take(n)))
                {
                    at = n - 1;
                    break;
                }
            }
        }

        var failed = Steps[at];
        var what = of.ToString().ToLowerInvariant();
        return new SelectorException($"The step .{failed.Text} can't be applied to the {(part is Sketch ? "sketch" : "solid")}'s {what}" +
                                     (at > 0 ? $" left by the steps before it." : "."))
        {
            Detail = detail,
            Try = failed is GroupStep { By: ShapeKey.Radius }
                ? $"Only round {what} have a radius: put .Where(GeomType.{(of == Selects.Edges ? "Circle" : "Cylinder")}) before it."
                : $"Choose steps that suit these {what}, such as .Where(GeomType.{(of == Selects.Edges ? "Line" : "Plane")}) first.",
        };
    }

    /// <summary>
    /// The steps applied one at a time, where one is Swarf's own (D5: the edges round faces, a chain, the nearest): each
    /// of Kerf's on the list so far by Kerf's own list methods (which are what Kerf's selector applies), each of Swarf's
    /// over Kerf's topology. A step that can't be applied is an error naming it.
    /// </summary>
    private ShapeList<Shape> Swarfs(ModelShape part, Selects of, ShapeList<Shape> all)
    {
        var what = of == Selects.Edges ? "edges" : "faces";
        var current = all;
        for (var i = 0; i < Steps.Count; i++)
        {
            var step = Steps[i];
            if (step.EdgesOnly && of != Selects.Edges)
            {
                throw new SelectorException($"The step .{step.Text} selects edges, and this selector selects faces.")
                {
                    Try = "Use it in a selector of edges, or choose another step.",
                };
            }

            try
            {
                current = step switch
                {
                    OfStep o => SwarfSteps.EdgesRound(part, current, o),
                    ChainStep => SwarfSteps.Chained(part, current),
                    NearStep n => SwarfSteps.Nearest(current, n, what),
                    MadeByStep m => SwarfSteps.MadeBy(part, of, current, m),
                    TypeStep t => current.Where(t.Is),
                    ParallelStep p => current.ParallelTo(AxisOf(p.To, p)),
                    GroupStep { Along: { } along } g => Pick(current.GroupBy(AxisOf(along, g)), PlaceOf(g)),
                    GroupStep g => Pick(current.GroupBy(g.By!.Value), PlaceOf(g)),
                    _ => throw new SelectorException($"Swarf can't apply the step .{step.Text}."),
                };
            }
            catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or NotImplementedException, out var threw))
            {
                // A bug in Kerf is no step that can't be applied (C10): said as Kerf's, as where Kerf applies the steps.
                if (threw == KerfThrew.Bug)
                {
                    throw KerfBug(KerfFaults.Of(e, "the selector's steps").Diagnostics);
                }

                throw new SelectorException($"The step .{step.Text} can't be applied to the {(part is Sketch ? "sketch" : "solid")}'s {what}" +
                                            (i > 0 ? " left by the steps before it." : "."))
                {
                    Detail = e.Message,
                    Try = step is GroupStep { By: ShapeKey.Radius }
                        ? $"Only round {what} have a radius: put .Where(GeomType.{(of == Selects.Edges ? "Circle" : "Cylinder")}) before it."
                        : $"Choose steps that suit these {what}, such as .Where(GeomType.{(of == Selects.Edges ? "Line" : "Plane")}) first.",
                };
            }
        }

        return current;
    }

    // One group, counted as Kerf counts: from 0, or from the end when negative; one past the last is none.
    private static ShapeList<Shape> Pick<TKey>(ShapeGroups<Shape, TKey> groups, int index)
    {
        var at = index < 0 ? groups.Count + index : index;
        return at >= 0 && at < groups.Count ? groups[at] : [];
    }

    // A probe: its selection is thrown away, so anything Kerf warns in it isn't the node's (KerfWarnings.Probe).
    private static bool Applies(ModelShape part, ShapeKind type, IEnumerable<KerfSelector.Stage> steps) => KerfWarnings.Probe(() =>
    {
        try
        {
            var applied = Values.KerfSeam.Planted("selector", new KerfSelector(type, [.. steps]).Apply(part.Shape));
            // A fault in Kerf is never a step that doesn't apply: it ends the search for the one that doesn't.
            return KerfFaults.Holds(applied.Diagnostics) ? throw KerfBug(applied.Diagnostics) : applied.IsSuccess;
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: false))
        {
            // Kerf's alone (KerfFaults.Threw): a fault in Swarf's own code, or one whose fault can't be told, isn't caught,
            // so goes on to the safety net, never read as a step that doesn't apply.
            return KerfFaults.Threw(e) == KerfThrew.Bug ? throw KerfBug(KerfFaults.Of(e, "the selector's steps").Diagnostics) : false;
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
                // Swarf's own steps are helpers written into the exported class (SwarfSteps.ExportedCode), around
                // the selection so far; Kerf's are Kerf's own text after it.
                var so = s.ToString();
                switch (step)
                {
                    case OfStep o:
                        s.Clear().Append($"{OfStep.Name(o.Loop)}({so}, {argument(o.Faces)})");
                        break;
                    case ChainStep:
                        s.Clear().Append($"Chain({shape}, {so})");
                        break;
                    case NearStep near:
                        s.Clear().Append($"Near({so}, {argument(near.Point)}, {argument(near.Count)})");
                        break;
                    // What the operation made, read from Kerf's record by the same rule as the graph's (SwarfSteps.Made),
                    // of the very Part the code made, its node checked as the graph checks it (Maker); as the first step,
                    // that alone.
                    case MadeByStep made when so == $"{shape}.{of}()":
                        s.Clear().Append($"Made{of}({argument(made.Node)})");
                        break;
                    case MadeByStep made:
                        s.Clear().Append($"MadeBy({so}, Made{of}({argument(made.Node)}))");
                        break;
                    default:
                        s.Append('.').Append(KerfText(step.Write(argument)));
                        break;
                }
            }
        }

        return s.ToString();
    }

    // Swarf's text for a Kerf step, in Kerf 0.11.0's names: GeometryKind for GeomType, Axis3D's for Axis.X, Y and Z
    // (Kerf's units R1 and R2); Swarf's own text keeps the old words.
    private static string KerfText(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text.Replace("(GeomType.", "(GeometryKind.", StringComparison.Ordinal), @"\bAxis\.([XYZ])\b", "Axis3D.$1Axis");

    public bool Equals(SelectorSteps? other) =>
        other is not null && Steps.SequenceEqual(other.Steps) && (Numbers ?? []).SequenceEqual(other.Numbers ?? []) && IsNumbered == other.IsNumbered;

    public override bool Equals(object? obj) => obj is SelectorSteps s && Equals(s);

    // By the steps' kinds and what is written in: two rules that differ only in an argument taken from elsewhere hash
    // alike and are told apart by Equals.
    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
}
