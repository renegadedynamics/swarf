using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// One of an operation's inputs (C11): its name, type and, for numbers, unit, default and range. The inspector, the
/// file and checking all read it; none keeps a list of its own.
/// </summary>
public sealed record Parameter(string Name, string DisplayName, ValueKind Kind)
{
    /// <summary>For a number: what it measures; null accepts any.</summary>
    public Dimension? Dimension { get; init; }

    /// <summary>The value a new node starts with; null if the user must give one.</summary>
    public Value? Default { get; init; }

    /// <summary>For a number: the smallest allowed; with <see cref="MinimumExclusive"/>, it must be more.</summary>
    public double? Minimum { get; init; }

    public bool MinimumExclusive { get; init; }

    public double? Maximum { get; init; }

    /// <summary>Whether this is the operation's lead: the input a new node fills from the node before it (C7, C11;
    /// D1 of docs/format-4.md). At most one per operation. Said once, by the operation's <see cref="Chain"/>, which sets
    /// this on its parameters: nothing else sets it.</summary>
    public bool Lead { get; init; }

    /// <summary>
    /// Whether the operation's work reads this input's warnings and passes them on as its own: a Text's plane, whose
    /// warnings (a face's selection that changed) are the text's too (<see cref="BuiltIn.OnPlane"/>). Every other input
    /// is given to the operation without its warnings, which the evaluator says after the cache (C12), so no work reads
    /// what its cache key doesn't hold, and a warning changed elsewhere works nothing out again.
    /// </summary>
    public bool PassesWarnings { get; init; }

    /// <summary>What the operation does to this input, for a message about a node that is handed another: "round", so
    /// that "fillet1 will round plate instead" (D2 of docs/format-4.md). Null where no one word says it, and the
    /// message names the input: "cut1's tool will be plate instead".</summary>
    public string? Verb { get; init; }

    /// <summary>Whether this yes-or-no is worked out (an if's condition, a Yes or no node's value), so the inspector
    /// gives it an expression's box, rather than a setting's tick box (docs/expressions.md, part 2).</summary>
    public bool Condition { get; init; }

    /// <summary>Whether an error may be given, rather than the node not running (C8: "is error" tests one).</summary>
    public bool AcceptsErrors { get; init; }

    /// <summary>Whether it may be left out with no default to stand in: the operation then does without it (a flow
    /// node's From, D3 of docs/format-4.md), and nothing says it is missing.</summary>
    public bool Optional { get; init; }

    /// <summary>Whether, left out, it is driven (worked out by a sketch's solve, as a line pattern's spacing is, C20; or by
    /// Kerf, as a loft's weight is): the inspector's box for it, emptied, takes it out.</summary>
    public bool EmptyIsDriven { get; init; }

    /// <summary>For one that is <see cref="Optional"/>: what leaving it out means, in words that stand where a default is
    /// shown (the guide's reference): "not given: millimetres, warned". Null where nothing more is said.</summary>
    public string? NotGiven { get; init; }

    /// <summary>Whether it takes several things by reference, in order (<see cref="Graphs.ArgumentList"/>): a sketch's pattern's
    /// or offset's geometry (C20). Only such a parameter, or one with <see cref="Item"/>, may be given a list.</summary>
    public bool TakesSeveral { get; init; }

    /// <summary>For a list whose items may be written in one by one (<see cref="Graphs.ArgumentList"/>): what each is, a
    /// polyline's Points being points. Each is a value written in or taken from elsewhere, as a parameter of that kind is,
    /// and the whole may be taken from elsewhere too (a loop's list). Null for any other parameter.</summary>
    public Parameter? Item { get; init; }

    /// <summary>One item of such a list, named by its place as a maker counts: "Points, item 3".</summary>
    public Parameter ItemAt(int index) => Item! with { DisplayName = $"{DisplayName}, item {index + 1}," };

    /// <summary>For a choice: its options, in the order shown. Each has a stable key, which the file and the code
    /// use, and a name, which the maker reads (D15 of docs/format-4.md, C11): so a label can be reworded without
    /// breaking a file.</summary>
    public IReadOnlyList<ChoiceOption>? Choices { get; init; }

    /// <summary>
    /// For a choice whose options are the rows of a table of the document's (a Hole's Size: the screw sizes, D18 of
    /// docs/format-4.md): that kind of table. Its <see cref="Choices"/> are then only the options that aren't rows
    /// (<c>custom</c>); a key that is neither is checked when the node runs, against the document's own table, and a row
    /// it hasn't got is the node's error, naming it.
    /// </summary>
    public Graphs.TableKind? Table { get; init; }

    /// <summary>For a choice: the option with this key, or null.</summary>
    public ChoiceOption? Option(string? key) => Choices?.FirstOrDefault(o => o.Key == key);

    /// <summary>For a choice: the option a maker or an assistant means by this text, its key or its name, in any case;
    /// or null if it's neither.</summary>
    public ChoiceOption? OptionNamed(string text) =>
        Choices?.FirstOrDefault(o => string.Equals(o.Key, text, StringComparison.OrdinalIgnoreCase)) ??
        Choices?.FirstOrDefault(o => string.Equals(o.Name, text, StringComparison.OrdinalIgnoreCase));

    /// <summary>A value as the maker reads it here: a choice by its option's name, anything else by its summary.</summary>
    public string Shown(Value value) => value is ChoiceValue c && Option(c.Choice) is { } o ? o.Name : value.Summary;

    /// <summary>The names of the options, for messages: "XY, XZ or YZ".</summary>
    public string ChoiceNames(IEnumerable<string>? keys = null, string last = "or")
    {
        var names = (keys is null ? Choices?.Select(o => o.Name) : keys.Select(k => Option(k)?.Name ?? k))?.ToList() ?? [];
        return names.Count <= 1 ? string.Concat(names) : $"{string.Join(", ", names.Take(names.Count - 1))} {last} {names[^1]}";
    }

    public string Documentation { get; init; } = "";

    /// <summary>Whether it's used only for some of a choice's options: an extrusion's target only when it joins, cuts or
    /// intersects. Otherwise it isn't needed, shown, evaluated or exported.</summary>
    public UsedWhen? OnlyWhen { get; init; }

    /// <summary>For edges or faces: the rules offered first for a new node's selector, which starts with none chosen (D7
    /// of docs/format-4.md): a draft's sides, which a draft tilts (the top can't be drafted about a plane it's parallel
    /// to). Offered, never chosen for the maker.</summary>
    public IReadOnlyList<Selection.SelectorSteps>? Suggestions { get; init; }

    /// <summary>
    /// For edges or faces that are the operation's base (a fillet's edges: the result carries on the shape they are
    /// of): what the node says while its selector has no rule yet (D7 of docs/format-4.md), after "No edges chosen
    /// yet:". The node then gives the shape unchanged, with that warning, so what follows still has its shape. Required
    /// of such a parameter: the registry checks.
    /// </summary>
    public string? NothingChosen { get; init; }

    /// <summary>
    /// For edges or faces: what the maker picks them for, in words that follow "Click the edges" when the view goes
    /// straight to picking for a new node (D7 of docs/format-4.md): "to round", "to leave open". Null where the
    /// <see cref="Verb"/> says it ("to round" from "round"), or nothing does, and the view says what the input is for.
    /// </summary>
    public string? Picking { get; init; }

    /// <summary>
    /// For a solid: a new node fills it with the solid its sketch came from, through a sketch placed on a face, as C22
    /// fills a target (a hole node's solid, from its points' sketch). Never a guess: if the sketch doesn't lead back to a
    /// solid, it's left for the maker.
    /// </summary>
    public bool FilledFromSketch { get; init; }

    /// <summary>
    /// For a plane: a new node moves its default plane along its normal to the middle of the solid its lead gives, where
    /// that solid is known, so it starts through the part (a split's plane). Left as the default, a standard plane through
    /// the origin is the bottom face of every primitive standing on the bed, and cuts nothing.
    /// </summary>
    public bool StartsThroughMiddle { get; init; }

    /// <summary>
    /// For a plane: whether faces that aren't one flat face are taken too, as the faces themselves (a Split cuts along
    /// them, D10). One flat face still stands for its whole plane, as anywhere a plane goes, so a file that gives one means
    /// what it always did.
    /// </summary>
    public bool TakesFaces { get; init; }

    /// <summary>
    /// For an axis of an operation that takes a sketch (a Revolve's): the name of that sketch's parameter, whose own axes
    /// this may be given (<see cref="SketchFrame.Vertical"/>, <see cref="SketchFrame.Horizontal"/>; <c>{"sketch": "y"}</c>
    /// in the file, D10 of docs/format-4.md): its plane's Y or X through its origin, worked out when the node runs from the
    /// sketch it is given, so they follow the sketch onto another plane. Null: they are refused here, by the check, the
    /// reader and the tools, never resolved to something else.
    /// </summary>
    public string? SketchAxesOf { get; init; }

    /// <summary>
    /// What a node that leaves this out is given where that is one of the sketch's own axes rather than a value (a
    /// Revolve's Axis: the sketch's vertical), in place of <see cref="Default"/>, which is then null. Only with
    /// <see cref="SketchAxesOf"/>: the registry checks.
    /// </summary>
    public SketchFrame? DefaultFrame { get; init; }

    /// <summary>What a node that leaves this out is given, as an argument: its <see cref="DefaultFrame"/>, else its
    /// <see cref="Default"/> written in; null where it must be given.</summary>
    public Argument? DefaultArgument => DefaultFrame is { } frame ? frame : Default is { } value ? new Literal(value) : null;

    /// <summary>Whether a node may leave this out: it has a default, as a value or as one of the sketch's own axes.</summary>
    public bool HasDefault => Default is not null || DefaultFrame is not null;

    /// <summary>
    /// For a sketch that is a profile, beside a lead that takes a sketch too (a sweep's Sketch, beside its Path): a new
    /// node after a sketch of faces with no open curves takes that sketch here, not as its lead, which is left for the
    /// maker, since a closed shape is a profile and never a path. One of open curves is still the lead's.
    /// </summary>
    public bool TakesClosedSketch { get; init; }

    /// <summary>
    /// Whether it is an option most nodes never change (an Extrude's Taper), kept out of the way so the simple case stays
    /// simple: a new node leaves it out, so it means its default; the inspector shows it under More options while it holds
    /// its default, and in its place once it doesn't; and a node's text says it only when it isn't the default. It must
    /// have a default, or be one that may be left out (<see cref="Optional"/>: a Sweep's Rail): the registry checks.
    /// </summary>
    public bool Tucked { get; init; }

    /// <summary>Whether an argument means this parameter's default: left out, or written in as it (a number of the same size
    /// and kind, whatever its unit; the same choice).</summary>
    public bool IsDefault(Argument? argument) => argument switch
    {
        null => HasDefault || Optional,
        Literal { Value: NumberValue n } => Default is NumberValue d && n.Number == d.Number && n.Dimension == d.Dimension,
        Literal { Value: ChoiceValue c } => Default is ChoiceValue d && c.Choice == d.Choice,
        Literal { Value: var v } => Equals(v, Default),
        _ => false,
    };

    /// <summary>
    /// For edges: the name of the input that is a curve these say a corner of (a Curve from edges' Start, of its Edges). A new
    /// selector here is of the shape that input's is of, and while choosing in the view the corner itself can be clicked, which
    /// picks an edge that ends there.
    /// </summary>
    public string? CornerOf { get; init; }

    /// <summary>
    /// For edges or faces: only a solid's will do (the face an Extrude goes up to, the face a Chamfer's first length lies
    /// on), so a selector written here is of the nearest solid above, never of a sketch.
    /// </summary>
    public bool OfSolid { get; init; }

    /// <summary>
    /// For edges or faces: they are of a part of the assembly the node is in (<c>faces(@lid: …)</c>), and worked out on the part's
    /// shape as it is drawn. The part says which of several of one shape is meant, and a step later given to its Shape is followed.
    /// Everywhere else edges and faces of a part are refused, as what was made from them would be made on a copy.
    /// </summary>
    public bool OfPart { get; init; }

    /// <summary>For edges or faces: the operation needs the shape they are of as well, a solid or a sketch, so the export
    /// gives it (<see cref="ExportInputs.Of"/>): a Thicken judges a corner by the faces beside those picked.</summary>
    public bool WithShape { get; init; }

    /// <summary>
    /// For edges or faces: the name of another selection parameter whose shape this one's may not be made from (Place
    /// against's Against, apart from its Face): a part placed against a part made from itself would be two parts each
    /// placed on the other. The evaluator refuses it, naming both, before the node runs; a selection of the same shape is
    /// the operation's own to refuse.
    /// </summary>
    public string? Apart { get; init; }

    /// <summary>
    /// For a number (or a vector) a maker may drag in the view: where its handles are, worked out from the node's inputs
    /// (<see cref="GripsOf"/>), so the view draws an arrow along a length, across an edge for a radius, or a ring
    /// about an axis for an angle, and writes what is dragged as typing it would. Null: no handle. Said here, once, by
    /// what the parameter measures and from where; the view keeps no list of operations of its own.
    /// </summary>
    public Func<GripInputs, IReadOnlyList<Grip>>? Grips { get; init; }

    /// <summary>What to do when nothing is given for it and it has no default: the next step, in the words on screen, which
    /// the node's "needs" error says (after "Sweep needs Path."). Null: choose it in the inspector.</summary>
    public string? WhenMissing { get; init; }

    /// <summary>Other kinds it takes as well as <see cref="Kind"/>: a selector's shape, a solid or a sketch (C20).</summary>
    public IReadOnlyList<ValueKind> AlsoAccepts { get; init; } = [];

    /// <summary>
    /// For a solid: whether a mesh given here is taken as the solid it bounds (C28, the owner's ruling of 4 December 2026),
    /// made by Kerf where it is given, as a face given for a plane is its frame (D10); a list given here has each mesh in it
    /// taken so. Set where a mesh can be cut, joined or copied as a solid: a Boolean's target and tool, a Result's target, a
    /// pattern's or a mirror's shape, a Hole's target. Elsewhere a mesh is refused, with Mesh to solid as the step.
    /// </summary>
    public bool MeshAsSolid { get; init; }

    /// <summary>Whether a value of a kind can be given for it: its own kinds, or one converted to its kind where it is
    /// given (D10 of docs/format-4.md: a face where a plane goes, an edge or a face where an axis goes).</summary>
    public bool Accepts(ValueKind kind) =>
        Kind == ValueKind.Any ? kind != ValueKind.Error : kind == Kind || AlsoAccepts.Contains(kind) || Planes.Converts(kind, Kind) || MeshAsSolid && kind == ValueKind.Mesh;

    /// <summary>
    /// For a list: whether its items are only kept in order or counted, whatever they are (a Push's list, a Count's), so a
    /// surface may be among them. Any other list is worked on item by item, and one holding a surface is refused by name.
    /// </summary>
    public bool KeepsItems { get; init; }

    /// <summary>Whether a surface may be given for it, on its own or among a list's items: only where it says so, never by
    /// default, so an operation written later refuses one until it is made to work with it.</summary>
    public bool TakesSurface => Kind is ValueKind.Any or ValueKind.Surface || AlsoAccepts.Contains(ValueKind.Surface) || KeepsItems;

    /// <summary>Whether a list goes in it as a list, with whatever is in it.</summary>
    public bool TakesLists => Kind is ValueKind.Any or ValueKind.List || AlsoAccepts.Contains(ValueKind.List) || KeepsItems;

    /// <summary>The error of a surface given to an input that doesn't take one.</summary>
    public const string SurfaceNotTaken = "swarf.surface-not-taken";

    /// <summary>What to do with a surface that an input refuses.</summary>
    public const string InsteadOfSurface = "Thicken the surface to make a solid of it, and use that; or Split a solid along it.";

    /// <summary>The refusal of a value that is a surface or holds one, given to an input that doesn't take one, naming where it
    /// came from (<paramref name="source"/>, empty where that isn't known); null where there is nothing to refuse.</summary>
    public ErrorValue? RefusesSurface(Value value, string source)
    {
        if (TakesSurface && !TakesLists && value is ListValue list && list.Items.ToList().FindIndex(SurfaceValue.Holds) is >= 0 and var at)
        {
            return new ErrorValue(SurfaceNotTaken, $"{DisplayName} takes one surface, not a list: item {at + 1} of {(source == "" ? "the list" : source)} is {(list.Items[at] is ListValue ? "a list with a surface in it" : "a surface")}.") { Try = Surfaces.OneOnly };
        }

        if (TakesSurface || !SurfaceValue.Holds(value))
        {
            return null;
        }

        var what = value is ListValue ? (source == "" ? "a list with a surface in it" : $"{source}, a list with a surface in it")
            : source == "" ? "a surface" : $"{source}, a surface";
        return new ErrorValue(SurfaceNotTaken, $"{DisplayName} can't take {what}: a surface has no thickness and encloses nothing.") { Try = InsteadOfSurface };
    }

    /// <summary>For an input of any kind: whether an assembly given for it means nothing all the same (a Switch's Value), so it is
    /// refused there as it is by an input of shapes.</summary>
    public bool RefusesAssemblies { get; init; }

    /// <summary>Whether an assembly may be given for it, on its own or in a list or a group: only where it asks for one (a
    /// Bill of materials), takes any value, to keep it, count it or pass it on, or says it does (a Part's Shape). Never by default, so an operation written later refuses one until it is made to work with it.</summary>
    public bool TakesAssembly => Kind == ValueKind.Assembly || (Kind == ValueKind.Any || KeepsItems || AlsoAccepts.Contains(ValueKind.Assembly)) && !RefusesAssemblies;

    /// <summary>Whether one placed part may be given for it: only where what is asked is whether it failed (Is error).</summary>
    public bool TakesPlaced => Kind == ValueKind.Any && AcceptsErrors && Name != Flow.From;

    /// <summary>The errors of an assembly, and of one of its placed parts, given to an input that doesn't take one.</summary>
    public const string AssemblyNotTaken = "swarf.assembly-not-taken", PlacedNotTaken = "swarf.placed-not-taken", FrameNotTaken = "swarf.frame-not-taken", JointNotTaken = "swarf.joint-not-taken";

    /// <summary>What to do with a joint's frame that an input refuses.</summary>
    public const string InsteadOfFrame = "Use a plane, a point or an axis made on the shape the part places.";

    /// <summary>What to do with a joint that an input refuses.</summary>
    public const string InsteadOfJoint = "Use the number its value is taken from, or a frame on one of its parts.";

    /// <summary>What to do with an assembly that an input refuses.</summary>
    public const string InsteadOfAssembly = "Use the shape one of its parts places, or do this to the shapes before the assembly.";

    /// <summary>
    /// The refusal of a value that is an assembly or a placed part, or holds one, given to an input that doesn't take one, naming
    /// where it came from (<paramref name="source"/>, empty where that isn't known); null where there is nothing to refuse.
    /// </summary>
    public ErrorValue? RefusesAssembly(Value value, string source)
    {
        string Said(string what) => value switch
        {
            ListValue => $"a list with {what} in it",
            GroupValue => $"a group with {what} in it",
            _ => what,
        };

        if (value is JointFrameValue && Kind == ValueKind.JointFrame)
        {
            return null;
        }

        if (!TakesPlaced && value is JointValue)
        {
            return new ErrorValue(JointNotTaken, NoJoint(source == "" ? "a joint" : $"{source}, a joint")) { Try = InsteadOfJoint };
        }

        if (!TakesPlaced && value is JointFrameValue)
        {
            return new ErrorValue(FrameNotTaken, NoFrame(source == "" ? "a joint's frame" : $"{source}, a joint's frame")) { Try = InsteadOfFrame };
        }

        if (!TakesPlaced && AssemblyValue.HoldsPlaced(value))
        {
            return new ErrorValue(PlacedNotTaken, NoPlaced($"{(source == "" ? "" : $"{source}, ")}{Said("a part of an assembly")}"))
            {
                Try = InsteadOfPlaced(value),
            };
        }

        return TakesAssembly || !AssemblyValue.Holds(value) ? null
            : new ErrorValue(AssemblyNotTaken, NoAssembly($"{(source == "" ? "" : $"{source}, ")}{Said("an assembly")}"))
            {
                Try = Instead?.Invoke(ValueKind.Assembly) ?? InsteadOfAssembly,
            };
    }

    /// <summary>The words that refuse an assembly, and a placed part, for this input, whatever holds it: the graph's and the exported code's.</summary>
    internal string NoAssembly(string given) => $"{DisplayName} can't take {given}: an assembly is several parts, each in its place, not one solid.";

    internal string NoPlaced(string given) => $"{DisplayName} can't take {given}: a part is a shape in its place there, and goes only in its assembly.";

    internal string NoFrame(string given) => $"{DisplayName} can't take {given}: it is a place on a part, wherever the part is put, and goes only in that part's assembly.";

    internal string NoJoint(string given) => $"{DisplayName} can't take {given}: it says where one part goes against another, and goes only in their assembly.";

    private static string InsteadOfPlaced(Value value) => value is PlacedValue { From: { } from } ? $"Use the shape it places, {from}." : "Use the shape it places.";

    /// <summary>What to do instead with a kind of value this input can't take, where the input knows better than the general words
    /// (a Part's Shape given a list: a part for each item); null where it doesn't.</summary>
    public Func<ValueKind, string?>? Instead { get; init; }

    /// <summary>What it takes, in words, for a message: "a solid or a sketch", "a plane, or one flat face".</summary>
    public string Wanted => Kind switch
    {
        ValueKind.Plane => TakesFaces ? AlsoAccepts.Contains(ValueKind.Surface) ? "a plane, a surface or faces" : "a plane, or faces" : "a plane, or one flat face",
        ValueKind.Axis => "an axis, one straight edge, or one face (round, for its axis, or flat, for its normal)",
        _ => string.Join(" or ", AlsoAccepts.Prepend(Kind).Select(Describe)) + (MeshAsSolid ? " (or a mesh, taken as its solid)" : ""),
    };

    /// <summary>Why a value doesn't suit this parameter, or null if it does.</summary>
    public string? Check(Value value)
    {
        if (AcceptsErrors && value is ErrorValue)
        {
            return null;
        }

        if (Kind == ValueKind.Any)
        {
            return value is ErrorValue ? $"{DisplayName} can't be an error." : null;
        }

        if (value.Kind != Kind && !AlsoAccepts.Contains(value.Kind) && !(MeshAsSolid && value.Kind == ValueKind.Mesh) && !(TakesFaces && value.Kind == ValueKind.Faces))
        {
            return $"{DisplayName} needs {Wanted}, not {Describe(value.Kind)}.";
        }

        switch (value)
        {
            case NumberValue n:
                if (Dimension is { } d && n.Dimension != d)
                {
                    return $"{DisplayName} needs {Describe(d)}, not {Describe(n.Dimension)}.";
                }

                // The least, the most and a finite number: by the rule the exported code runs too (Checked).
                if (Checks.Problem(n.Number, DisplayName, Unit(n.Dimension), Minimum, MinimumExclusive, Maximum) is { } problem)
                {
                    return problem;
                }

                break;
            case ChoiceValue c when Choices is not null && Option(c.Choice) is null && Table is null:
                return $"{DisplayName} must be {ChoiceNames()}; it is \"{c.Choice}\".";
        }

        return null;
    }

    /// <summary>How a number of a dimension is shown after its figure, as <see cref="NumberValue.Summary"/> shows it.</summary>
    public static string Unit(Values.Dimension dimension) => dimension switch
    {
        Values.Dimension.Length => " mm",
        Values.Dimension.Angle => "°",
        _ => "",
    };

    public static string Describe(ValueKind kind) => kind switch
    {
        ValueKind.Part => "a solid",
        ValueKind.Vector => "a vector",
        ValueKind.Sketch => "a sketch",
        ValueKind.Curve => "a curve",
        ValueKind.Edges => "edges",
        ValueKind.Faces => "faces",
        ValueKind.Error => "an error",
        ValueKind.List => "a list",
        ValueKind.Group => "a group",
        ValueKind.Plane => "a plane",
        ValueKind.Axis => "an axis",
        ValueKind.Any => "a value",
        ValueKind.Mesh => "a mesh",
        ValueKind.Surface => "a surface",
        ValueKind.File => "a file",
        ValueKind.Assembly => "an assembly",
        ValueKind.Placed => "a part of an assembly",
        ValueKind.Bill => "a bill of materials",
        ValueKind.JointFrame => "a joint's frame",
        ValueKind.Joint => "a joint",
        _ => "a " + kind.ToString().ToLowerInvariant(),
    };

    public static string Describe(Dimension dimension) => dimension switch
    {
        Values.Dimension.Length => "a length",
        Values.Dimension.Angle => "an angle",
        _ => "a plain number",
    };
}

/// <summary>
/// The two inputs an operation names (D1 of docs/format-4.md), said once for each operation so that a new one cannot
/// forget either: its <b>lead</b>, the input a new node fills from the node before it, and its <b>base</b>, the input
/// whose shape its result carries on, that is, the shape the result is a new version of. Continuing a chain, handing on
/// at a delete and (later) splicing all go by the base, never the lead: a Cut's tool comes from the node before, and
/// the chain runs through its target.
/// <para>
/// A node has a base only as it is set: a feature (an extrusion, a mirror) carries its target on only when it joins,
/// cuts or intersects, which <see cref="OrCarriesOn"/> says. An operation with neither says so, with <see cref="None"/>.
/// </para>
/// <para>
/// A base may be a selector's input (a fillet's edges, a shell's openings: D4): the shape carried on is then the one
/// the selection is of, the selector's <c>of</c>, and that one reference is what a chain, a delete and a splice read
/// and change.
/// </para>
/// </summary>
public sealed record Chain
{
    private Chain(string? lead, string? @base, string? combining) => (Lead, Base, Combining) = (lead, @base, combining);

    /// <summary>The lead's parameter name, or null: a source (a Box, a Sketch, a Number) works on nothing before it.</summary>
    public string? Lead { get; }

    /// <summary>The base's parameter name, or null where the result is a new shape, or no shape.</summary>
    public string? Base { get; }

    /// <summary>A parameter used only for some of a choice's options (a feature's target), which is the base while it
    /// is used, in place of <see cref="Base"/>.</summary>
    public string? Combining { get; }

    /// <summary>Neither a lead nor a base: a primitive, a sketch, a number, a group.</summary>
    public static Chain None { get; } = new(null, null, null);

    /// <summary>An operation whose new node is given the node before it as <paramref name="lead"/>, and whose result
    /// carries on the shape in <paramref name="carriesOn"/> (often the same input), or nothing (null).</summary>
    public static Chain Leads(string lead, string? carriesOn) => new(lead, carriesOn, null);

    /// <summary>The same, but carrying on <paramref name="target"/> while that parameter is used (its
    /// <see cref="Parameter.OnlyWhen"/>): a feature that joins, cuts or intersects is a new version of its target.</summary>
    public Chain OrCarriesOn(string target) => new(Lead, Base, target);

    /// <summary>Whether a kind of value is a shape, which a result can carry on: a solid, a sketch, a curve, a list
    /// (which a loop builds), or what an if or a loop is given. A number, a vector, a yes or no and a selection are
    /// values: a step that takes one is never put "in its place" for the nodes below.</summary>
    public static bool IsShape(ValueKind kind) => kind is ValueKind.Part or ValueKind.Sketch or ValueKind.Curve or ValueKind.Mesh or ValueKind.Surface or ValueKind.List or ValueKind.Group or ValueKind.Any;

    /// <summary>Whether a kind of value is a selection, which knows the shape it is of (D4): an operation whose base
    /// is one carries that shape on.</summary>
    public static bool IsSelection(ValueKind kind) => kind is ValueKind.Edges or ValueKind.Faces;
}

/// <summary>One of a choice's options (D15 of docs/format-4.md): a stable key, lower case and hyphenated, which the file
/// and the code compare, and the name shown. Shown by its name wherever a list shows it.</summary>
public sealed record ChoiceOption(string Key, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A parameter used only when another, a choice, has one of these options, by key; or, with
/// <see cref="Unless"/>, when it has none of them (a Hole's Fit, for any size but Custom, whose sizes are the document's
/// rows and so can't be listed). The other may be a number too, its options figures: an Extrude's Corners, unless its Taper
/// is 0 (<see cref="NotNought"/>).</summary>
public sealed record UsedWhen(string Choice, IReadOnlyList<string> Options)
{
    /// <summary>Used while a number isn't 0 (proposed, 22 December 2026).</summary>
    public static UsedWhen NotNought(string number) => new(number, ["0"]) { Unless = true };

    public bool Unless { get; init; }

    /// <summary>Used only while another input, which may be left out, is: <paramref name="input"/> is its name, and it needn't be
    /// a choice (a sweep's Corners, which have nothing to turn once it has Further sections).</summary>
    public static UsedWhen NotGiven(string input) => new(input, []) { Without = true };

    /// <summary>Whether it hangs from an input being left out (<see cref="NotGiven"/>), not from an option.</summary>
    public bool Without { get; private init; }

    /// <summary>Another choice that uses it as well, on its own: a loft's Try for longer, for a curvature end at its start or at
    /// its end. Null for most, which hang from one choice.</summary>
    public UsedWhen? Or { get; init; }

    /// <summary>Another choice that must use it too: a loft's Start is used by how it goes between sections, and only where the loft
    /// has ends. Null for most.</summary>
    public UsedWhen? And { get; init; }

    /// <summary>Every choice that may use it, this one first, each with what it needs besides (<see cref="All"/>).</summary>
    public IEnumerable<UsedWhen> Any => Or is { } or ? or.Any.Prepend(this) : [this];

    /// <summary>This choice, and every other that must use it too.</summary>
    public IEnumerable<UsedWhen> All => And is { } and ? and.All.Prepend(this) : [this];

    /// <summary>Every choice it hangs from, one way or another.</summary>
    public IEnumerable<UsedWhen> Every => Any.SelectMany(when => when.All);
}

/// <summary>
/// An operation (C11): a stable id and version, how it is shown, its typed parameters, how it evaluates and how it
/// is written as C#. Everything that lists operations (the toolbox, the inspector, files, export, help) reads these.
/// </summary>
public sealed class Operation
{
    /// <summary>The stable id, such as <c>part.box</c>; never reused for something else.</summary>
    public required string Id { get; init; }

    /// <summary>Raised when the meaning of the parameters changes, so older files can be migrated (C11, C13). Every
    /// operation is at 1 from format 4 (docs/format-4.md, D16), and the file writes a version only when it isn't.</summary>
    public int Version { get; init; } = 1;

    public required string DisplayName { get; init; }

    public required string Category { get; init; }

    /// <summary>The icon's name in the app's icon set (Lucide, C16).</summary>
    public string Icon { get; init; } = "";

    public string Documentation { get; init; } = "";

    /// <summary>The start of names made for its nodes, as in <c>box1</c> (C7), and of C# identifiers (C9).</summary>
    public required string NameStem { get; init; }

    // The parameters as given, and with the lead marked from the chain, worked out once both are set (an object's
    // properties are set in the order written, and either may come first).
    private readonly IReadOnlyList<Parameter> _given = [];
    private IReadOnlyList<Parameter>? _parameters;

    public required IReadOnlyList<Parameter> Parameters
    {
        get => _parameters ??= [.. _given.Select(p => p.Lead == (p.Name == Chain.Lead) ? p : p with { Lead = p.Name == Chain.Lead })];
        init => _given = value;
    }

    /// <summary>What a node of it makes, where that is fixed. Where the result's kind follows an input
    /// (<see cref="OutputFollows"/>), it is <see cref="ValueKind.Any"/>, and what a node makes is <see cref="Gives"/>'s to
    /// say: the registry checks, so nothing can read a fixed kind that isn't so.</summary>
    public required ValueKind Output { get; init; }

    /// <summary>
    /// The input whose kind the result has (D12 of docs/format-4.md), or null where <see cref="Output"/> is fixed: a Move
    /// of a sketch is a sketch, a Join of solids a solid. Stated once, here; the evaluator, the chain's rules
    /// (<c>Chains.Gives</c>, <see cref="Flow.ShapeOf"/>), the inspector's sources and the export's typing all read it,
    /// through <see cref="Makes"/> and <see cref="Gives"/>, and none works it out again.
    /// </summary>
    public string? OutputFollows { get; init; }

    /// <summary>Every kind a node of it can make: <see cref="Output"/>; or, where the result follows an input, each kind of
    /// shape that input takes (a list it may take, as a Join's tool, is never the result).</summary>
    public IReadOnlyList<ValueKind> Makes => OutputFollows is { } follows && Parameter(follows) is { } p
        ? [.. p.AlsoAccepts.Prepend(p.Kind).Where(k => k is ValueKind.Part or ValueKind.Sketch or ValueKind.Curve or ValueKind.Mesh or ValueKind.Surface).Distinct()]
        : [Output];

    /// <summary>
    /// What a node with these arguments makes, as far as can be told without running it: <see cref="Output"/>; or, where
    /// the result follows an input, the kind that input's argument gives (<paramref name="kindOf"/>), where it is one of
    /// <see cref="Makes"/>. <see cref="ValueKind.Any"/> where it can't be told: never a guess.
    /// </summary>
    public ValueKind Gives(IReadOnlyDictionary<string, Argument> arguments, Func<Argument, ValueKind> kindOf)
    {
        if (OutputFollows is not { } follows)
        {
            return Output;
        }

        // Joined to a target, cut from it or intersected with it, it is a solid whatever it was made from (a Mirror).
        if (Chain.Combining is { } combining && Parameter(combining) is { Kind: ValueKind.Part, OnlyWhen: { } when } target &&
            arguments.GetValueOrDefault(when.Choice) is Literal && Uses(target, arguments))
        {
            return ValueKind.Part;
        }

        var given = arguments.TryGetValue(follows, out var argument) ? kindOf(argument) : ValueKind.Any;
        return Makes.Contains(given) ? given
            : given == ValueKind.Mesh && Parameter(follows) is { MeshAsSolid: true } ? ValueKind.Part // taken as the solid it bounds
            : ValueKind.Any;
    }

    /// <summary>Its lead and its base (D1 of docs/format-4.md), or that it has none: required, so an operation can't be
    /// written without saying. The registry checks that the names are its parameters'.</summary>
    public required Chain Chain { get; init; }

    /// <summary>The lead: the input a new node fills from the node before it, if it has one.</summary>
    public Parameter? Lead => Chain.Lead is { } name ? Parameter(name) : null;

    /// <summary>
    /// The solid a new node is given besides its lead: the target it joins, cuts or intersects (C22), or a solid it always
    /// works on, filled from its sketch (a hole's). Not any other solid a choice reveals (the one an Extrude goes up to the
    /// next face of), which is the maker's to give.
    /// </summary>
    public Parameter? FilledTarget => Chain.Combining is { } combining ? Parameter(combining) : Parameters.FirstOrDefault(p => p.FilledFromSketch);

    /// <summary>
    /// The base of a node with these arguments: the input whose shape its result carries on, if it has one as it is
    /// set. A feature has one only while it joins, cuts or intersects (its target); a mirror or a pattern that makes a
    /// new solid carries on its shape.
    /// </summary>
    public Parameter? Base(IReadOnlyDictionary<string, Argument> arguments) =>
        Chain.Combining is { } combining && Parameter(combining) is { OnlyWhen: not null } target && Uses(target, arguments) ? target
        : Chain.Base is { } name ? Parameter(name) : null;

    /// <summary>
    /// Where the operation's result is its input shape (the parameter named) under one rigid move, mirror or uniform
    /// scale, and that transform for its inputs (null where they make it no such step: a mirror joined to its solid): so
    /// what was on the input is carried to the result exactly by the transform (C29: the face on the bed, followed). Null
    /// for an operation whose result is anything else.
    /// </summary>
    public (string Shape, Func<Inputs, RigidTransform?> Transform)? Rigid { get; init; }

    /// <summary>
    /// Whether its node hands nothing on, whatever it gives (a reference image: never part of the model), as a node off
    /// with nothing to hand on doesn't (<see cref="Graphs.HandingOn.HandsNothingOn"/>, the one rule): passed over as a
    /// block's result, the graph's, a group's shape or member and a list's item, and left out of the C#.
    /// </summary>
    public bool HandsNothingOn { get; init; }

    /// <summary>
    /// Whether its purpose is to copy (a mirror, a pattern): an item of a List made by one is a copy of the part it works on
    /// from the start, meant to stand beside it, so it is never warned of as that part again (<see cref="Graphs.PartAgain"/>).
    /// </summary>
    public bool Copies { get; init; }

    /// <summary>
    /// Whether it is left out of what a maker or an assistant is offered (<see cref="Registry.Offered"/>: the palette, the assistants' list, the guide), as it is no use yet by
    /// itself: a Joint frame, until there are joints. A file may hold one, and it runs, as any does.
    /// </summary>
    public bool NotOffered { get; init; }

    /// <summary>
    /// The inputs its rule takes something of that the maker sees but doesn't write (which end a curve of picked edges starts
    /// at, which of several meetings is the first): its nodes remember what was taken (<see cref="Graphs.Node.Taken"/>), and
    /// warn when an edit elsewhere changes it. An edit to one of these inputs themselves is a new choice, remembered afresh.
    /// Empty for an operation that takes nothing so.
    /// </summary>
    public IReadOnlyList<string> Takes { get; init; } = [];

    /// <summary>
    /// Of <see cref="Takes"/>, those whose choosing anew answers a warning that what was taken has changed; null for all of them. While a
    /// Joint frame warns that its part was turned under it, picking a face again answers that, and setting where its zero is from doesn't:
    /// it says nothing of the face.
    /// </summary>
    public IReadOnlyList<string>? Answers { get; init; }

    /// <summary>
    /// Works out the result from checked inputs. Pure: the same inputs give the same result (C12). Kerf's failures
    /// come back as <see cref="ErrorValue"/>s, through <see cref="Results"/>; an exception is caught by the evaluator.
    /// </summary>
    public required Func<Inputs, Value> Evaluate { get; init; }

    /// <summary>The operation as a C# expression over its inputs' expressions (C9).</summary>
    public required Func<ExportInputs, string> Export { get; init; }

    public Parameter? Parameter(string name) => Parameters.FirstOrDefault(p => p.Name == name);

    /// <summary>
    /// Whether a node with these arguments uses a parameter (see <see cref="Operations.Parameter.OnlyWhen"/>). Where the
    /// choice that decides it is driven (D15 of docs/format-4.md: a reference to a Choice node, a function's input), it is
    /// decided once that choice's value is known, which <paramref name="chosen"/> gives by the choice's name; until then
    /// the parameter <i>may</i> be used, so it is kept, shown and checked, and the export writes each case.
    /// </summary>
    public bool Uses(Parameter parameter, IReadOnlyDictionary<string, Argument> arguments, IReadOnlyDictionary<string, string>? chosen = null)
    {
        return parameter.OnlyWhen is not { } any || any.Any.Any(when => when.All.All(w => Uses(w, arguments, chosen)));
    }

    /// <summary>Whether one of the choices a parameter hangs from is as it must be for it to be used.</summary>
    public bool Meets(UsedWhen when, IReadOnlyDictionary<string, Argument> arguments) => Uses(when, arguments, null);

    private bool Uses(UsedWhen when, IReadOnlyDictionary<string, Argument> arguments, IReadOnlyDictionary<string, string>? chosen)
    {
        // A choice that isn't used decides nothing (proposed, 22 November 2026): a screw's Fit is used where its Size is,
        // and the Size only where the Hole's Kind takes a screw, so a threaded hole uses neither. (Registry refuses a
        // parameter used only when a choice is that the choice depends on, so this ends.)
        if (Parameter(when.Choice) is { } decider && !Uses(decider, arguments, chosen))
        {
            return false;
        }

        if (when.Without)
        {
            return !arguments.ContainsKey(when.Choice);
        }

        var choice = arguments.GetValueOrDefault(when.Choice) switch
        {
            Literal { Value: var given } => Deciding(given),
            null => Deciding(Parameter(when.Choice)?.Default),
            _ => chosen?.GetValueOrDefault(when.Choice),
        };
        return choice is null ? arguments.ContainsKey(when.Choice) : when.Unless != when.Options.Contains(choice);
    }

    /// <summary>What a value says to a <see cref="UsedWhen"/>: a choice's key, or a number's figure ("0", whichever its sign
    /// or unit); null for any other, which decides nothing.</summary>
    public static string? Deciding(Value? value) => value switch
    {
        ChoiceValue c => c.Choice,
        NumberValue n => n.Number == 0 ? "0" : n.Number.ToString("R", CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>When a parameter is used, for the maker: "Result is Join, Cut or Intersect".</summary>
    public string Describe(UsedWhen when) => string.Join(", or ", when.Any.Select(each => string.Join(" and ", each.All.Select(w =>
        w.Without ? $"{Parameter(w.Choice)?.DisplayName ?? w.Choice} is not given"
        : Parameter(w.Choice) is { } choice ? $"{choice.DisplayName} is{(w.Unless ? " not" : "")} {choice.ChoiceNames(w.Options)}"
        : $"{w.Choice} is{(w.Unless ? " not" : "")} {string.Join(" or ", w.Options)}"))));

    public override string ToString() => $"{Id} v{Version}";
}

/// <summary>An operation's checked inputs, by parameter name, with typed access.</summary>
public sealed class Inputs(IReadOnlyDictionary<string, Value> values)
{
    public Value this[string name] => values.TryGetValue(name, out var v) ? v : throw new KeyNotFoundException($"No input {name}.");

    /// <summary>Every input given, in the parameters' order: the places an error names are numbered against them (D17).</summary>
    public IEnumerable<KeyValuePair<string, Value>> All => values;

    /// <summary>Whether an input is given: an optional one left out, or one another choice makes unused, isn't.</summary>
    public bool Given(string name) => values.ContainsKey(name);

    public double Number(string name) => ((NumberValue)this[name]).Number;
    public string Text(string name) => ((TextValue)this[name]).Text;
    public string Choice(string name) => ((ChoiceValue)this[name]).Choice;
    public Part Part(string name) => ((PartValue)this[name]).Part;
    public Sketch Sketch(string name) => ((SketchValue)this[name]).Sketch;

    /// <summary>A solid, a sketch or a surface, for what works on any of them.</summary>
    public ModelShape Shape(string name) => this[name] switch
    {
        PartValue p => p.Part,
        SketchValue s => s.Sketch,
        SurfaceValue s => s.Shown,
        var v => throw new InvalidCastException($"{name} is {v.Kind}, not a shape."),
    };
    public CurveValue CurveOf(string name) => (CurveValue)this[name];
    public Frame3D Plane(string name) => ((PlaneValue)this[name]).Plane;
    public Axis3D Axis(string name) => ((AxisValue)this[name]).Axis;
    public VectorValue Vector(string name) => (VectorValue)this[name];
    public EdgesValue Edges(string name) => (EdgesValue)this[name];
    public FacesValue Faces(string name) => (FacesValue)this[name];
}

/// <summary>An operation's inputs as C# expressions, by parameter name, for export (C9).</summary>
public sealed class ExportInputs(IReadOnlyDictionary<string, string> expressions, IReadOnlyDictionary<string, Value>? literals = null,
                                 IReadOnlyDictionary<string, string>? shapes = null, IReadOnlyDictionary<string, ValueKind>? kinds = null)
{
    public string this[string name] => expressions.TryGetValue(name, out var e) ? e : throw new KeyNotFoundException($"No input {name}.");

    /// <summary>Whether an input is given: an optional one left out isn't (the export writes it as not given).</summary>
    public bool Given(string name) => expressions.ContainsKey(name);

    /// <summary>
    /// For an operation whose rule takes something (<see cref="Operation.Takes"/>), in a node that remembers what: the C# that
    /// checks what it takes as the code runs, given what it took, against what the node remembers. Null where the node holds no
    /// memory.
    /// </summary>
    public Func<string, string>? Remembers { get; init; }

    /// <summary>For a list given for an input, the C# that says the places from 1 of the items it was made without, as they are
    /// off (<see cref="ListValue.LeftOut"/>); null where no list of the program's is made without one.</summary>
    public Func<string, string?> LeftOut { get; init; } = _ => null;

    /// <summary>For a Joint frame, what the part it is taken from is called.</summary>
    public string? InPart { get; init; }

    /// <summary>For a Joint frame whose zero is from an edge or a face, by which rule that is picked (<see cref="Graphs.AssemblyShapes.FrameZero"/>).</summary>
    public string? ZeroPicked { get; init; }

    /// <summary>For a Part of an assembly that joints place, where they put it, as C#.</summary>
    public string? HeldAt { get; init; }

    /// <summary>For a Part of an assembly, what it is called there, and the colour the assembly gives it (<c>#rrggbb</c>) where it has none of its own.</summary>
    public (string Name, string Colour)? InAssembly { get; init; }

    /// <summary>The document's unit of length, which a bill of materials writes its figures in.</summary>
    public NumberUnit Length { get; init; } = NumberUnit.Millimetre;

    /// <summary>For a Part that places another assembly, the colours its shapes have in the assembly it goes in, in order, where they aren't those they
    /// have in their own: one shape has one colour in all of it (C36). Null where they are, or it isn't known.</summary>
    public IReadOnlyList<string>? InnerColours { get; init; }

    /// <summary>For a Part whose shape only the running code can tell from an assembly.</summary>
    public bool MayBeAssembly { get; init; }

    /// <summary>Whether the solid an input's selection is of is known, as C# (<see cref="Of"/>).</summary>
    public bool HasShape(string name) => shapes?.ContainsKey(name) == true;

    /// <summary>The solid a selection given for an input was selected of, as C# (D4 of docs/format-4.md): Kerf's Fillet
    /// takes the solid and its edges, and the graph's fillet takes only the edges, which know their solid.</summary>
    public string Of(string name) => shapes is not null && shapes.TryGetValue(name, out var e) ? e : throw new KeyNotFoundException($"No shape for the input {name}.");

    /// <summary>The same, or "null" where the input is no selection as far as the exporter can tell.</summary>
    public string OfOrNull(string name) => shapes?.GetValueOrDefault(name) ?? "null";

    /// <summary>An input given as a literal (or its default), as a value rather than C#; null if it comes from a node.</summary>
    public Value? Literal(string name) => literals?.GetValueOrDefault(name);

    /// <summary>What an input's C# is, as far as the exporter can tell: a solid, a sketch, a list; Any where it can't. A Join's tool
    /// that is a list is folded into its target, one at a time (D12).</summary>
    public ValueKind Kind(string name) => kinds?.GetValueOrDefault(name, ValueKind.Any) ?? ValueKind.Any;

    /// <summary>The plane of the sketch given for an input, as C#, where the export follows it as the graph carries it
    /// (D10: <c>SketchValue.Frame</c>); null where it can't, which the operation's export refuses, saying so.</summary>
    public string? Frame(string name) => _frames?.GetValueOrDefault(name);

    /// <summary>The same, for what can be asked as the code runs: the plane written, where the export follows it, else the one the
    /// sketch given has kept (<see cref="SketchPlanes"/>), a <c>Frame3D?</c>.</summary>
    public string FrameKept(string name) => Frame(name) ?? PlaneKept?.Invoke(name) ?? "null";

    /// <summary>The C# that asks a sketch given for its plane as the code runs.</summary>
    public Func<string, string>? PlaneKept { get; init; }

    private IReadOnlyDictionary<string, string>? _frames;

    /// <summary>The same inputs with the planes of the sketches given for them, by input.</summary>
    public ExportInputs WithFrames(IReadOnlyDictionary<string, string> planes)
    {
        _frames = planes;
        return this;
    }
}

/// <summary>Turns Kerf's results into values, and literals into C#.</summary>
public static class Results
{
    /// <summary>A result of Kerf's as a value: the solid, with Kerf's warnings as its own (D17), or the error, with every
    /// shape Kerf named.</summary>
    public static Value From(Result<Part> result) =>
        result.TryGetValue(out var part) ? new PartValue(part) { Warnings = Notice.Of(result.Diagnostics) } : ErrorValue.From(result);

    /// <summary>Text as a C# string literal: the one way the export writes one (<see cref="Export.CodeText.Literal"/>).</summary>
    public static string String(string text) => Export.CodeText.Literal(text);

    /// <summary>A number as a C# double literal that reads back to the same double.</summary>
    public static string CSharp(double x)
    {
        // What isn't a figure is written as C# names it, so the code compiles (a parameter given NaN).
        if (!double.IsFinite(x))
        {
            return double.IsNaN(x) ? "double.NaN" : x > 0 ? "double.PositiveInfinity" : "double.NegativeInfinity";
        }

        var s = x.ToString("R", CultureInfo.InvariantCulture);
        return s.Contains('.') || s.Contains('E') ? s : s + ".0";
    }
}
