using System.Security.Cryptography;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>
/// A node's identity (C7): a short random string, never shown and never reused, so references survive renaming,
/// moving and inserting nodes.
/// </summary>
public readonly record struct NodeId(string Value)
{
    private const string Alphabet = "abcdefghijkmnpqrstuvwxyz23456789";

    public static NodeId New()
    {
        Span<byte> bytes = stackalloc byte[10];
        RandomNumberGenerator.Fill(bytes);
        Span<char> chars = stackalloc char[10];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[bytes[i] % Alphabet.Length];
        }

        return new NodeId(new string(chars));
    }

    public override string ToString() => Value;
}

/// <summary>
/// What a parameter is given (C7; D1 of docs/format-4.md): a literal, a reference to another node's result, a path from
/// one, an inline call, a selector, a loop's variable or a function's input; or <see cref="Missing"/>, an input whose
/// source was deleted. Every input that is another node's result is a
/// reference by that node's id. There is no "the node above": that is a default when a node is made (its lead is given
/// the node before it) and a way of showing a reference (the list's rail), and never part of the structure, so no
/// insert, delete or move changes what a node uses unless it changes the reference and says so.
/// </summary>
public abstract record Argument;

/// <summary>
/// A literal value: a number with its unit, a yes or no, text, a choice; in a sketch, a point where the maker drew
/// (D9 of docs/format-4.md: a vector is otherwise three numbers, an inline <c>value.vector</c>).
/// <para>
/// A number keeps the unit it was typed in (D8, C10): its <see cref="Value"/> is in millimetres or degrees, as everything
/// that computes with it wants, and <see cref="Unit"/> and <see cref="Typed"/> say how it was written, so <c>1 in</c> is
/// stored, shown and written back as <c>1 in</c>, never as 25.4 mm. A number made with neither is in millimetres or
/// degrees (its dimension's own unit), or plain.
/// </para>
/// </summary>
public sealed record Literal(Value Value) : Argument
{
    /// <summary>For a number typed in a unit other than its dimension's own (cm, m, in, ft): that unit; else null.</summary>
    public NumberUnit? Unit { get; private init; }

    /// <summary>For a number typed in <see cref="Unit"/>: the number as typed (1 for 1 in), so it is kept exactly.</summary>
    public double? Typed { get; private init; }

    /// <summary>A number as typed: <paramref name="typed"/> in <paramref name="unit"/>, or a plain number if the unit is null.</summary>
    public static Literal Number(double typed, NumberUnit? unit) =>
        unit is null ? new(new NumberValue(typed, Dimension.None))
        : unit == Values.NumberUnit.Natural(unit.Dimension) ? new(new NumberValue(typed, unit.Dimension))
        : new(new NumberValue(unit.ToValue(typed), unit.Dimension)) { Unit = unit, Typed = typed };

    /// <summary>For a number: the number and the unit it is written in (null for a plain number), as it was typed.</summary>
    public (double Number, NumberUnit? Unit) Written =>
        Value is NumberValue n ? (Typed ?? n.Number, Unit ?? Values.NumberUnit.Natural(n.Dimension)) : throw new InvalidOperationException("Not a number.");

    /// <summary>This number negated, in the unit it was typed in.</summary>
    public Literal Negated() => Number(-Written.Number, Written.Unit);

    // A record's text lists its properties, and Written throws for a literal that isn't a number: so a yes, a choice or
    // text printed (in a test's message, a debugger) would throw. It is left out; Unit and Typed say the same.
    protected override bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Value = ").Append(Value);
        if (Unit is not null)
        {
            builder.Append(", Unit = ").Append(Unit).Append(", Typed = ").Append(Typed?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return true;
    }
}

/// <summary>
/// Another node's result, by the node's id (shown by its name, so renaming is safe). From inside the blocks of an if, a
/// switch or a loop, a reference to that node means what its blocks work on (D3 of docs/format-4.md): its From, or in
/// a loop the running result.
/// </summary>
public sealed record NodeReference(NodeId Node) : Argument;

/// <summary>An inline call, such as an expression, a vector or a moved plane written into an argument (C7): an
/// operation with its arguments. A selector is not one: it is an argument of its own kind, <see cref="Selector"/>.</summary>
public sealed record Call(string Operation, int Version, ISchematiqDictionary<string, Argument> Arguments) : Argument;

/// <summary>
/// Several arguments where a parameter takes several things by reference, in order: a sketch's pattern or offset names
/// the geometry it copies so (C20, 22 November 2026, <c>{"list": [{"node": …}, {"path": …}]}</c> in the file). Each item
/// is a reference like any other, so everything that follows references (what uses what, a rename, a move, a delete,
/// a copy) reaches it through <c>Nested</c>, as it reaches a call's operands.
/// </summary>
public sealed record ArgumentList(ISchematiqList<Argument> Items) : Argument
{
    // By value: two lists are the same when they hold the same items in the same order.
    public bool Equals(ArgumentList? other) => other is not null && Items.SequenceEqual(other.Items);

    public override int GetHashCode() => Items.Aggregate(17, HashCode.Combine);
}

/// <summary>
/// A selector (C14; D4 of docs/format-4.md): the rule that picks edges or faces of a shape, written into an argument.
/// It says what it selects, the shape it selects <b>of</b>, its steps, and what it selected when it was made. What it
/// gives when worked out is a <i>selection</i> (<see cref="Values.EdgesValue"/>, <see cref="Values.FacesValue"/>), which
/// knows that shape, so an operation that works on a selection needs no shape of its own and the two can't part.
/// <para>
/// This is the only form a selector has, here and in the file, and this constructor the only way to make one: the app,
/// the assistants' tools and the reader all go through it, so a selector can't be built in an older form.
/// </para>
/// <para>
/// <b>What a selector is owed.</b> A selector with a rule and nothing remembered is owed what it selects by the graph
/// it first appears in, or, where that graph can't pay it, by the first graph to settle with a good selection (D6). <see cref="Owed"/> is that debt's identity, so the app can
/// pay it to this selector wherever it has since gone, and to no other. It is kept by every change that keeps the
/// selector (<see cref="Following"/>: a reference followed to where an edit moved it, a copy) and made anew by every
/// change that makes another selector of it (the constructor, and <c>with</c> on its shape, its steps or what it
/// remembers), so a rule changed while the answer was on its way is never given the old rule's answer. It is not part
/// of what the selector is: two selectors that differ only in it are equal, and the file doesn't hold it.
/// </para>
/// </summary>
public sealed record Selector : Argument
{
    private readonly Argument _of;
    private readonly SelectorSteps? _steps;
    private readonly Expectation? _expect;
    private readonly CaseMap _cases;

    /// <param name="selects">Edges or faces.</param>
    /// <param name="of">The shape it selects of.</param>
    /// <param name="steps">Its rule; null where none is chosen yet.</param>
    /// <param name="expect">What it selected when it was made; null where that isn't recorded.</param>
    /// <param name="cases">Inside a loop's or a function's body, what it selected for each instance there, by way
    /// (C14); empty, or left out, anywhere else.</param>
    public Selector(Selects selects, Argument of, SelectorSteps? steps, Expectation? expect, CaseMap? cases = null) =>
        (Selects, _of, _steps, _expect, _cases) = (selects, of, steps, expect, cases ?? CaseMap.Empty);

    // The same selector with its references followed: its debt kept.
    private Selector(Selector original, Argument of, SelectorSteps? steps, Expectation? expect, CaseMap cases) : base(original) =>
        (Selects, _of, _steps, _expect, _cases, Owed) = (original.Selects, of, steps, expect, cases, original.Owed);

    /// <summary>Edges or faces.</summary>
    public Selects Selects { get; }

    /// <summary>The shape it selects of: a solid or a sketch, almost always a reference to a node (or what a block
    /// works on, a function's input, a path); or <see cref="Missing"/> once what it referred to was deleted, which is
    /// the node's error. Set with <c>with</c>, it is another shape <i>chosen</i> (the inspector's Of, the tools'
    /// <c>set</c>), and so another selector, owed anew. A reference <i>followed</i> to where an edit moved it (a step
    /// taking its shape's place, a splice giving its node another base) goes through <see cref="Following"/>, and is
    /// the same selector: it keeps its debt, so it is paid what the earlier shape selected and warns on the new one if
    /// that differs (D6).</summary>
    public Argument Of
    {
        get => _of;
        init => (_of, Owed) = (value, new Owed());
    }

    /// <summary>Its rule, step by step (D5); null where no rule is chosen yet (D7; <c>"steps": "unset"</c> in the
    /// file), which selects nothing and says so: never the same as a rule that selects everything.</summary>
    public SelectorSteps? Steps
    {
        get => _steps;
        init => (_steps, Owed) = (value, new Owed());
    }

    /// <summary>What it selected when it was made (D6); null where that isn't recorded (<c>"expect": "unset"</c>):
    /// it is then owed it (<see cref="Owed"/>), and warns once its graph has settled without it.</summary>
    public Expectation? Expect
    {
        get => _expect;
        init => (_expect, Owed) = (value, new Owed());
    }

    /// <summary>
    /// Inside a loop's or a function's body: what it selected for each instance of that body, by its way (C14, the
    /// owner's decision of 3 December 2026; <see cref="Ways"/>): each pass and each call is checked against its own.
    /// There, <see cref="Expect"/> is unset. Set with <c>with</c>, it is another memory chosen, and so another selector,
    /// owed anew; a fill goes through <see cref="PaidFor"/>, which keeps the debt.
    /// </summary>
    public CaseMap Cases
    {
        get => _cases;
        init => (_cases, Owed) = (value, new Owed());
    }

    /// <summary>The identity of what this selector is owed while it remembers nothing (see the type's summary).</summary>
    public Owed Owed { get; private init; } = new();

    /// <summary>Whether it has a rule and remembers nothing: it is owed what it selects.</summary>
    public bool IsOwed => _steps is not null && _expect is null;

    /// <summary>The kind of value it gives: edges or faces.</summary>
    public ValueKind Gives => Selects switch { Selects.Edges => ValueKind.Edges, Selects.Faces => ValueKind.Faces, _ => ValueKind.Any };

    /// <summary>
    /// What a node remembers of what its own rule took (<see cref="Node.Taken"/>): where a curve started and which way it ran, or
    /// which of several meetings was taken. A selector with no shape and no steps of its own, as the node's inputs and its rule
    /// say both: so it is owed, paid, kept for each pass and call, copied, undone and remembered anew by the very code that
    /// does so for a selection. A new one is owed.
    /// </summary>
    public static Selector OfPlaces(Expectation? expect = null, CaseMap? cases = null) => new(Selects.Places, Nowhere, SelectorSteps.Of([]), expect, cases);

    private static readonly Argument Nowhere = new Literal(new BooleanValue(false));

    /// <summary>Every argument written inside it: its shape, then each argument its steps hold.</summary>
    public IEnumerable<Argument> Arguments => [_of, .. _steps?.Arguments ?? []];

    /// <summary>
    /// This selector with every argument written inside it put through a function: the same selector, its references
    /// followed to where an edit moved them (a step taking its shape's place, a copy's references to the copies, an
    /// input renamed, a deleted shape left missing). It keeps what it remembers and what it is owed. The same object
    /// if nothing changes. With <paramref name="takingPlace"/>, a node a step names for what it made is left alone
    /// (<see cref="SelectorStep.Maker"/>).
    /// </summary>
    public Selector Following(Func<Argument, Argument> map, bool takingPlace = false)
    {
        var of = map(_of);
        var steps = _steps?.With(map, takingPlace);
        return ReferenceEquals(of, _of) && ReferenceEquals(steps, _steps) ? this : new Selector(this, of, steps, _expect, _cases);
    }

    /// <summary>This selector given what it is owed: what it remembers set, and nothing else changed.</summary>
    public Selector Paid(Expectation expect) => new(this, _of, _steps, expect, _cases);

    /// <summary>This selector given what it is owed for instances of its body, by way: its cases set, nothing else
    /// changed, the debt kept (a fill, or what Remember stores there).</summary>
    public Selector PaidFor(IEnumerable<KeyValuePair<string, CaseEntry>> entries) =>
        _cases.WithMany(entries) is var cases && ReferenceEquals(cases, _cases) ? this : new(this, _of, _steps, _expect, cases);

    /// <summary>This selector with its cases rewritten (a way moved, a copy's ways, an instance gone), the debt kept; the
    /// same selector if nothing changes.</summary>
    public Selector WithCases(CaseMap cases) => ReferenceEquals(cases, _cases) ? this : new(this, _of, _steps, _expect, cases);

    /// <summary>This selector with what it remembers outside any body set or cleared, and its cases set, the debt kept:
    /// what a move into or out of a loop or a body makes of the same selector.</summary>
    public Selector Moved(Expectation? expect, CaseMap cases) =>
        Equals(expect, _expect) && ReferenceEquals(cases, _cases) ? this : new(this, _of, _steps, expect, cases);

    // What it is owed is not part of what it is.
    public bool Equals(Selector? other) =>
        other is not null && Selects == other.Selects && Operations.Literals.Same(_of, other._of) && Equals(_steps, other._steps) && Equals(_expect, other._expect) &&
        _cases.Equals(other._cases);

    public override int GetHashCode() => HashCode.Combine(Selects, _of is Call ? 0 : _of.GetHashCode(), _steps, _expect, _cases);

    protected override bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Selects = ").Append(Selects).Append(", Of = ").Append(_of).Append(", Steps = ").Append(_steps?.ToString() ?? "unset")
            .Append(", Expect = ").Append(_expect?.ToString() ?? "unset").Append(", Cases = ").Append(_cases);
        return true;
    }
}

/// <summary>The identity of what a selector that remembers nothing is owed (<see cref="Selector.Owed"/>): nothing but
/// itself. Two selectors hold the same one only when one came from the other by a change that kept it.</summary>
public sealed class Owed;

/// <summary>A for loop's variable, the pass number from 0 (C8), usable in the loop's block: by the loop node's id.</summary>
public sealed record LoopVariable(NodeId Loop) : Argument;

/// <summary>One of a function's inputs (C8), usable in the function's body: by name.</summary>
public sealed record Input(string Name) : Argument;

/// <summary>
/// A part of a sketch's own frame (D11 and D10 of docs/format-4.md). <b>Its origin</b>, the point (0, 0) on its plane,
/// which every sketch has and no node is, named from inside the sketch by its geometry, constraints and dimensions:
/// <c>{"sketch": "origin"}</c> in the file, <c>origin</c> in the sketch's text form. <b>Its own axes</b>, its vertical
/// (the plane's Y through its origin, <c>{"sketch": "y"}</c>) and its horizontal (the plane's X, <c>{"sketch": "x"}</c>),
/// named by an axis of an operation that takes a sketch (a Revolve's Axis, <see cref="Operations.Parameter.SketchAxesOf"/>):
/// the axes of the plane of the sketch that node takes, worked out when it runs, so they follow the sketch if its plane
/// changes. None is a reference to a node, so nothing that follows references (what uses what, a delete, a step taking
/// another's place, a copy) sees one: a sketch holding a circle to its origin doesn't use itself, and a copy carries it as
/// it is.
/// </summary>
public sealed record SketchFrame(string Part) : Argument
{
    /// <summary>What the origin is called, in the file and in the text form.</summary>
    public const string OriginName = "origin";

    /// <summary>What the sketch's vertical, its plane's Y, is called in the file.</summary>
    public const string VerticalName = "y";

    /// <summary>What the sketch's horizontal, its plane's X, is called in the file.</summary>
    public const string HorizontalName = "x";

    /// <summary>The sketch's origin.</summary>
    public static SketchFrame Origin { get; } = new(OriginName);

    /// <summary>The sketch's vertical: its plane's Y, through its origin.</summary>
    public static SketchFrame Vertical { get; } = new(VerticalName);

    /// <summary>The sketch's horizontal: its plane's X, through its origin.</summary>
    public static SketchFrame Horizontal { get; } = new(HorizontalName);

    /// <summary>The parts there are, in the file's spelling.</summary>
    public static IReadOnlyList<string> Parts { get; } = [OriginName, VerticalName, HorizontalName];

    /// <summary>Whether this is one of the sketch's own axes, not its origin.</summary>
    public bool IsAxis => Part is VerticalName or HorizontalName;

    /// <summary>
    /// As the assistants' text writes it and reads it back: <c>origin</c>, <c>sketch vertical</c>,
    /// <c>sketch horizontal</c>.
    /// </summary>
    public string Text => Part switch
    {
        VerticalName => "sketch vertical",
        HorizontalName => "sketch horizontal",
        _ => Part,
    };

    /// <summary>In the inspector's words, for a list and a message: "the sketch's vertical", "the sketch's horizontal",
    /// "the sketch's origin".</summary>
    public string Words => Part switch
    {
        VerticalName => "the sketch's vertical",
        HorizontalName => "the sketch's horizontal",
        _ => "the sketch's origin",
    };

    /// <summary>As a sketch's own constraints and dimensions name it, in the sketch's text form (draft 37): <c>origin</c>,
    /// <c>x-axis</c>, <c>y-axis</c>.</summary>
    public string InSketch => Part switch
    {
        VerticalName => "y-axis",
        HorizontalName => "x-axis",
        _ => OriginName,
    };

    /// <summary>In the words a sketch's own constraints and dimensions are said in: "the sketch's X axis", "the sketch's Y
    /// axis", "the sketch's origin".</summary>
    public string InSketchWords => Part switch
    {
        VerticalName => "the sketch's Y axis",
        HorizontalName => "the sketch's X axis",
        _ => "the sketch's origin",
    };
}

/// <summary>
/// An input whose source has gone (D2 of docs/format-4.md): the node, or the function's input, that it used was deleted,
/// and nothing could be handed to it in its place. It keeps what the input was, as the maker read it
/// (<c>plate.length</c>), and what was deleted, and it always works out to its node's own error, "Length needs a length:
/// plate was deleted", never to the parameter's default: an input that quietly fell back to 10 mm would be a result
/// shown as right. With it, no edit leaves a reference to something that isn't there, so a file holding one is refused
/// (C13).
/// </summary>
/// <param name="Was">What the input was, as its row wrote it: <c>plate.length</c>, <c>width + 0.5 mm</c>.</param>
/// <param name="Deleted">What was deleted, as a message names it: <c>plate</c>, <c>the input radius</c>.</param>
/// <param name="Gone">What became of it, as the message says: "was deleted"; or, for a node pasted where what its input
/// used can't be seen (F4 of docs/format-4.md), "can't be seen where this was pasted". Written to the file only when it
/// isn't "was deleted".</param>
public sealed record Missing(string Was, string Deleted, string Gone = Missing.WasDeleted) : Argument
{
    /// <summary>What became of an input's source when a delete took it.</summary>
    public const string WasDeleted = "was deleted";

    /// <summary>What became of it when a paste couldn't bring it (F4).</summary>
    public const string NotWherePasted = "can't be seen where this was pasted";
}

/// <summary>A step into a group or a list (C8): a name, or an item by index from 0.</summary>
public abstract record PathStep;

public sealed record NameStep(string Name) : PathStep
{
    public override string ToString() => "." + Name;
}

public sealed record IndexStep(int Position) : PathStep
{
    public override string ToString() => $"[{Position}]";
}

/// <summary>
/// A value inside a group or list (C8): a root (a node, an input) and steps into it, written
/// <c>bracket.width</c> or <c>holes[4]</c>, nested as deep as groups nest: <c>bracket.holes[4].radius</c>.
/// </summary>
public sealed record PathReference(Argument Root, ISchematiqList<PathStep> Steps) : Argument
{
    // By value: two paths are the same when they start at the same place and take the same steps (moves compare them).
    public bool Equals(PathReference? other) => other is not null && Root.Equals(other.Root) && Steps.SequenceEqual(other.Steps);

    public override int GetHashCode() => Steps.Aggregate(Root.GetHashCode(), HashCode.Combine);
}

/// <summary>A node's child block (C7, C8): "then", "else", "body", "condition", or a switch's case.</summary>
public sealed record Block(string Name, ISchematiqList<Node> Nodes)
{
    public static Block Of(string name, params Node[] nodes) => new(name, SchematiqList.Create(nodes));
}

/// <summary>
/// A node (C7): an id, an optional name, an operation and its arguments by parameter name; for control flow, child
/// blocks of nodes (C8); and whether it is one of the graph's parameters, shown together for quick changes and exported
/// as the build method's parameters (C8).
/// </summary>
public sealed record Node(NodeId Id, string? Name, string Operation, int Version, ISchematiqDictionary<string, Argument> Arguments)
{
    public ISchematiqList<Block> Blocks { get; init; } = SchematiqList.Empty<Block>();

    public bool IsParameter { get; init; }

    /// <summary>Added or changed by an assistant, and not yet touched by the maker (C21): marked in the graph so the maker
    /// can see what to look over. Saved with the graph; not part of what the node computes, nor of its C#.</summary>
    public bool ByAssistant { get; init; }

    /// <summary>
    /// Suppressed by the maker: kept, with all its values, but left out of the model as if it were deleted, until it is
    /// switched back on (D2 of docs/format-4.md, "Suppress"). What uses it is handed what a delete would hand it
    /// (<see cref="HandingOn"/>), and what a delete would leave with nothing is off with it: worked out when the model
    /// runs, never stored. Only a step of the model can be suppressed, never a sketch's own geometry, constraints or
    /// dimensions (<see cref="HandingOn.CanSuppress"/>). Saved with the graph as <c>"suppressed": true</c>.
    /// </summary>
    public bool Suppressed { get; init; }

    /// <summary>
    /// Kept as a copy: an item of a List that is an earlier item's part again (moved, filleted, cut), meant to stand
    /// beside what it is a copy <b>of</b>, the node named here (<see cref="PartAgain"/>; C8, the owner's ruling of 24
    /// November 2026). Keep both names the part it was answered for; Duplicate and Paste name the original copied. The
    /// mark counts only while that is still so (<see cref="PartAgain"/>'s rule): it lapses, and the item is warned of
    /// again, once what it names is no longer an item of the same List or the item's base is another part. Changes
    /// nothing the node computes, nor its C#. Saved with the graph as <c>"copy": "id"</c>.
    /// </summary>
    public NodeId? CopyOf { get; init; }

    /// <summary>Whether it carries a copy mark (<see cref="CopyOf"/>), counting or lapsed.</summary>
    public bool Copy => CopyOf is not null;

    /// <summary>
    /// For an operation whose rule chooses something an edit may change unseen (<see cref="Operations.Operation.Takes"/>): what
    /// it took when the node was made, so that it can say when that changes. Where a curve of picked edges starts and which way
    /// it runs, and which of several places a curve meets a face (step 11 of docs/kerf-features.md). Null for any other
    /// operation, and in a graph built without it, which then says nothing. It is no input: the maker doesn't set it, and
    /// nothing it holds refers to anything. A selector of its own (<see cref="Selector.OfPlaces"/>), found with the
    /// others by <see cref="SelectorPlace.In"/>, at <see cref="SelectorPlace.Taken"/>.
    /// </summary>
    public Selector? Taken { get; init; }

    public static Node Create(string operation, int version, params (string Name, Argument Argument)[] arguments) =>
        new(NodeId.New(), null, operation, version, Args(arguments));

    public static ISchematiqDictionary<string, Argument> Args(params (string Name, Argument Argument)[] arguments) =>
        arguments.ToSchematiqDictionary(a => a.Name, a => a.Argument, StringComparer.Ordinal);

    public Node WithName(string? name) => this with { Name = name };

    public Node WithArgument(string parameter, Argument argument) => this with { Arguments = Arguments.SetItem(parameter, argument) };

    public Node WithBlocks(params Block[] blocks) => this with { Blocks = SchematiqList.Create(blocks) };

    public Block? Block(string name) => Blocks.FirstOrDefault(b => b.Name == name);

    /// <summary>This node with one block's nodes replaced (the block added if it isn't there).</summary>
    public Node WithBlock(string name, ISchematiqList<Node> nodes)
    {
        for (var i = 0; i < Blocks.Count; i++)
        {
            if (Blocks[i].Name == name)
            {
                return this with { Blocks = Blocks.SetItem(i, Blocks[i] with { Nodes = nodes }) };
            }
        }

        return this with { Blocks = Blocks.Push(new Block(name, nodes)) };
    }
}

/// <summary>
/// One of a function's inputs (C8): its name and kind, for numbers its unit, and what it is when not given. A default is
/// any argument that refers to nothing outside itself (D9 of docs/format-4.md): a number, an expression of numbers, an
/// inline vector, so a Vector input can have one.
/// </summary>
public sealed record FunctionInput(string Name, ValueKind Kind, Dimension? Dimension = null, Argument? Default = null)
{
    /// <summary>The default's value, worked out (<see cref="Operations.Literals"/>); null if there is none.</summary>
    public Value? DefaultValue => Default is null ? null : Operations.Literals.Value(Default);
}

/// <summary>
/// A function (C8): a block with named inputs and one output, its body's last node. It appears in the toolbox as an
/// operation, called by its <see cref="Id"/>, and is exported as a C# method.
/// </summary>
public sealed record Function(string Id, string Name, ISchematiqList<FunctionInput> Inputs, ISchematiqList<Node> Body)
{
    /// <summary>The operation id of user functions starts with this, so they never clash with built-ins.</summary>
    public const string Prefix = "fn.";
}

/// <summary>Where a node sits: the nodes it is among, its index there, the nodes that hold that block, outermost first
/// (empty at the top level), and the function whose body it is in, if any.</summary>
public sealed record NodePlace(ISchematiqList<Node> Nodes, int Index, IReadOnlyList<(Node Owner, string Block)> Owners)
{
    public Node Node => Nodes[Index];

    public Function? Function { get; init; }
}

/// <summary>
/// The model (C7): an ordered list of nodes, top to bottom, the source of truth, with nodes nested in blocks (C8) and
/// the graph's functions. Immutable: every edit makes a new graph, which is what undo keeps (C15). Finding, replacing,
/// removing and naming nodes work wherever in the tree a node is.
/// </summary>
public sealed record Graph(ISchematiqList<Node> Nodes)
{
    public static Graph Empty { get; } = new(SchematiqList.Empty<Node>());

    public ISchematiqList<Function> Functions { get; init; } = SchematiqList.Empty<Function>();

    /// <summary>The document's settings: its length unit (D8 of docs/format-4.md), and what an export of it needs (D18).</summary>
    public Settings Settings { get; init; } = Settings.Default;

    /// <summary>
    /// The document's own tables (D18 of docs/format-4.md): the rows it uses, copied in from the app's table when first
    /// chosen, or the maker's own. What an operation reads a size from, and nothing else: so the file means the same
    /// whatever later Swarf ships, and one edit to a row changes every hole that uses it.
    /// </summary>
    public ISchematiqList<Table> Tables { get; init; } = SchematiqList.Empty<Table>();

    /// <summary>The document's table of a kind, or null if it has none.</summary>
    public Table? Table(TableKind kind) => Tables.FirstOrDefault(t => t.Kind == kind);

    /// <summary>The document's row of a kind and key, or null.</summary>
    public TableRow? Row(TableKind kind, string key) => Table(kind)?.Row(key);

    /// <summary>The graph with a row put into its table of that kind (replacing the row of the same key), the table made
    /// if it has none; tables are kept in the order Swarf knows them, so the file doesn't change with the order of edits.</summary>
    public Graph WithRow(TableKind kind, TableRow row)
    {
        var table = (Table(kind) ?? new Table(kind, SchematiqList.Empty<TableRow>())).With(row);
        return this with
        {
            Tables = Tables.Where(t => t.Kind != kind).Append(table).OrderBy(t => TableKind.All.ToList().IndexOf(t.Kind)).ToSchematiqList(),
        };
    }

    /// <summary>The graph with the row of this key taken out of its table of that kind (the table too, once empty).</summary>
    public Graph WithoutRow(TableKind kind, string key) => Table(kind) is not { } table ? this
        : table.Without(key) is { Rows.Count: 0 } ? this with { Tables = Tables.Where(t => t.Kind != kind).ToSchematiqList() }
        : this with { Tables = Tables.Select(t => t.Kind == kind ? t.Without(key) : t).ToSchematiqList() };

    public static Graph Of(params Node[] nodes) => new(SchematiqList.Create(nodes));

    /// <summary>A top-level node's index, or −1 (for a node in a block, or none; see <see cref="Find"/>).</summary>
    public int IndexOf(NodeId id)
    {
        for (var i = 0; i < Nodes.Count; i++)
        {
            if (Nodes[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Whether a node is anywhere in the graph's nodes, not in a function's body. <see cref="Find"/> is what to ask of a node a
    /// maker may be working on, as a function may be open.</summary>
    public bool Contains(NodeId id) => Find(id) is { Function: null };

    /// <summary>Where a node is: in the graph's tree, or in a function's body; or null. Where an id is in the graph more
    /// than once (a file can't hold that, but a graph being built can), the first in the tree's order, each node before
    /// its blocks' nodes, then each function's body in turn.</summary>
    public NodePlace? Find(NodeId id)
    {
        Work.Add(WorkKind.Finds);
        var recent = s_recent ??= new Recent[LookupsKept];
        var clock = ++s_clock;

        // This graph among those asked of lately on this thread (by the object itself, never by its value).
        var oldest = 0;
        for (var k = 0; k < recent.Length; k++)
        {
            ref var entry = ref recent[k];
            if (ReferenceEquals(entry.Graph, this))
            {
                entry.Used = clock;
                // Asked once before, a walk was as quick as building the lookup; asked again (as every edit's graphs
                // are, many times), it is built, and every later question is answered from it.
                return (entry.Places ??= Index()).GetValueOrDefault(id);
            }

            if (entry.Used < recent[oldest].Used)
            {
                oldest = k;
            }
        }

        // Not among them: the one asked of longest ago makes way, and this is walked.
        recent[oldest] = new Recent { Graph = this, Used = clock };
        return Search(id);
    }

    /// <summary>
    /// How many graphs' lookups each thread keeps (<see cref="Find"/>): those of the graphs asked of most lately. An
    /// edit asks of a few graphs (the one before, the one after, a few made on the way) many times each; one asked of
    /// again after the others have taken its place builds its lookup again, in time in proportion to its size. Kept
    /// for every graph, the undo history's graphs held about 150 MB of lookups at 1,600 nodes.
    /// </summary>
    public const int LookupsKept = 8;

    // The graphs asked of most lately on this thread, and their lookups: where each node is, by id, for one graph. A
    // lookup can't go stale: a graph never changes once made (its properties are set only as it is made), and every
    // edit, a `with` included, makes another graph object, never equal by reference to this one. Kept by thread, so no
    // thread waits on another, nor takes another's place.
    [ThreadStatic]
    private static Recent[]? s_recent;

    [ThreadStatic]
    private static long s_clock;

    private struct Recent
    {
        public Graph? Graph;
        public Dictionary<NodeId, NodePlace>? Places;
        public long Used;
    }


    // Where a node is, found by walking: the tree, then each function's body.
    private NodePlace? Search(NodeId id)
    {
        if (Find(Nodes, id, []) is { } place)
        {
            return place;
        }

        foreach (var f in Functions)
        {
            if (Find(f.Body, id, []) is { } inFunction)
            {
                return inFunction with { Function = f };
            }
        }

        return null;
    }

    // Every node's place, in the order Search finds them, so that where an id is held twice the first found is kept, as
    // a walk would find it. The nodes of one block share one list of owners.
    private Dictionary<NodeId, NodePlace> Index()
    {
        var places = new Dictionary<NodeId, NodePlace>();
        Add(Nodes, [], null);
        foreach (var f in Functions)
        {
            Add(f.Body, [], f);
        }

        Work.Add(WorkKind.Lookups);
        Work.Add(WorkKind.Walked, places.Count);
        return places;

        void Add(ISchematiqList<Node> nodes, (Node, string)[] owners, Function? function)
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                places.TryAdd(nodes[i].Id, new NodePlace(nodes, i, owners) { Function = function });
                foreach (var block in nodes[i].Blocks)
                {
                    Add(block.Nodes, [.. owners, (nodes[i], block.Name)], function);
                }
            }
        }
    }

    private static NodePlace? Find(ISchematiqList<Node> nodes, NodeId id, List<(Node, string)> owners)
    {
        var walked = 0;
        var found = Find(nodes, id, owners, ref walked);
        Work.Add(WorkKind.Walked, walked);
        return found;
    }

    private static NodePlace? Find(ISchematiqList<Node> nodes, NodeId id, List<(Node, string)> owners, ref int walked)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            walked++;
            if (nodes[i].Id == id)
            {
                return new NodePlace(nodes, i, [.. owners]);
            }

            foreach (var block in nodes[i].Blocks)
            {
                owners.Add((nodes[i], block.Name));
                if (Find(block.Nodes, id, owners, ref walked) is { } found)
                {
                    return found;
                }

                owners.RemoveAt(owners.Count - 1);
            }
        }

        return null;
    }

    /// <summary>Every node in the graph's tree, each before its blocks' nodes (not functions' bodies).</summary>
    public IEnumerable<Node> AllNodes() => All(Nodes);

    private static IEnumerable<Node> All(IEnumerable<Node> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var inner in node.Blocks.SelectMany(b => All(b.Nodes)))
            {
                yield return inner;
            }
        }
    }

    public Node this[NodeId id] => Find(id)?.Node ?? throw new KeyNotFoundException($"No node {id}.");

    public Graph Append(Node node) => this with { Nodes = Nodes.Push(node) };

    public Graph Insert(int index, Node node) => this with { Nodes = Nodes.Insert(index, node) };

    /// <summary>Inserts a node just after another, in the same block.</summary>
    public Graph InsertAfter(NodeId after, Node node) =>
        Edit(after, (nodes, i) => nodes.Insert(i + 1, node)) ?? throw new KeyNotFoundException($"No node {after}.");

    /// <summary>Inserts a node just before another, in the same block.</summary>
    public Graph InsertBefore(NodeId before, Node node) =>
        Edit(before, (nodes, i) => nodes.Insert(i, node)) ?? throw new KeyNotFoundException($"No node {before}.");

    /// <summary>Inserts nodes just after another, in the same block, in their order: in one edit of the block, so many
    /// put in at once (a paste of several, a duplicate of several) cost what the block does.</summary>
    public Graph InsertAllAfter(NodeId after, IReadOnlyList<Node> nodes) =>
        nodes.Count == 1 ? InsertAfter(after, nodes[0])
        : Edit(after, (list, i) => SchematiqList.Create([.. list.Take(i + 1), .. nodes, .. list.Skip(i + 1)])) ?? throw new KeyNotFoundException($"No node {after}.");

    /// <summary>Inserts a node into one of a node's blocks, at an index there.</summary>
    public Graph InsertInto(NodeId owner, string block, int index, Node node)
    {
        var o = this[owner];
        var nodes = o.Block(block)?.Nodes ?? SchematiqList.Empty<Node>();
        return Replace(o.WithBlock(block, nodes.Insert(Math.Clamp(index, 0, nodes.Count), node)));
    }

    /// <summary>Replaces a node, wherever it is, by one with the same id.</summary>
    public Graph Replace(Node node) =>
        Edit(node.Id, (nodes, i) => nodes.SetItem(i, node)) ?? throw new KeyNotFoundException($"No node {node.Id}.");

    /// <summary>Removes a node, with its blocks, wherever it is.</summary>
    public Graph Remove(NodeId id) =>
        Edit(id, (nodes, i) => nodes.RemoveAt(i)) ?? throw new KeyNotFoundException($"No node {id}.");

    /// <summary>Removes several nodes, with their blocks, wherever they are: those of one block in one edit of that
    /// block, so taking a whole block's nodes out costs what the block does, not its square (several selected deleted
    /// at once).</summary>
    public Graph RemoveAll(IReadOnlyCollection<NodeId> ids)
    {
        var left = new HashSet<NodeId>(ids);
        var graph = this;
        while (left.Count > 0)
        {
            var first = left.First();
            if (graph.Find(first) is not { } at)
            {
                // Inside one removed already, or never there: nothing more to remove.
                left.Remove(first);
                continue;
            }

            var here = at.Nodes.Where(n => left.Contains(n.Id)).Select(n => n.Id).ToHashSet();
            graph = graph.Edit(first, (nodes, _) => SchematiqList.Create(nodes.Where(n => !here.Contains(n.Id)).ToArray()))!;
            left.ExceptWith(here);
        }

        return graph;
    }

    /// <summary>Replaces several nodes, each by one with the same id, wherever they are: those of one block in one edit of
    /// that block, as <see cref="RemoveAll"/> takes them out, so changing a whole block's nodes (several suppressed at
    /// once) costs what the block does, not its square.</summary>
    public Graph ReplaceAll(IReadOnlyCollection<Node> nodes)
    {
        var left = nodes.ToDictionary(n => n.Id);
        var graph = this;
        while (left.Count > 0)
        {
            var first = left.Keys.First();
            var at = graph.Find(first) ?? throw new KeyNotFoundException($"No node {first}.");
            var here = at.Nodes.Where(n => left.ContainsKey(n.Id)).Select(n => n.Id).ToHashSet();
            graph = graph.Edit(first, (list, _) => SchematiqList.Create(list.Select(n => here.Contains(n.Id) ? left[n.Id] : n).ToArray()))!;
            foreach (var id in here)
            {
                left.Remove(id);
            }
        }

        return graph;
    }

    /// <summary>Moves a node up or down among the nodes of its own block.</summary>
    public Graph Move(NodeId id, int by) => Edit(id, (nodes, i) =>
    {
        var to = Math.Clamp(i + by, 0, nodes.Count - 1);
        return to == i ? nodes : nodes.RemoveAt(i).Insert(to, nodes[i]);
    }) ?? throw new KeyNotFoundException($"No node {id}.");

    /// <summary>The nodes of the block a node is in, put in a new order: the same nodes, every one, in that order.</summary>
    public Graph Arrange(NodeId inBlock, IReadOnlyList<NodeId> order) => Edit(inBlock, (nodes, _) =>
    {
        if (order.Count != nodes.Count || !order.ToHashSet().SetEquals(nodes.Select(n => n.Id)))
        {
            throw new ArgumentException("A new order must hold the block's nodes, each once.", nameof(order));
        }

        var byId = nodes.ToDictionary(n => n.Id);
        return SchematiqList.Create(order.Select(id => byId[id]).ToArray());
    }) ?? throw new KeyNotFoundException($"No node {inBlock}.");

    // Applies a change to the list of nodes a node is in, wherever that is (functions' bodies too), and rebuilds the
    // tree above it.
    private Graph? Edit(NodeId id, Func<ISchematiqList<Node>, int, ISchematiqList<Node>> change)
    {
        if (Edit(Nodes, id, change) is { } nodes)
        {
            return this with { Nodes = nodes };
        }

        for (var i = 0; i < Functions.Count; i++)
        {
            if (Edit(Functions[i].Body, id, change) is { } body)
            {
                return this with { Functions = Functions.SetItem(i, Functions[i] with { Body = body }) };
            }
        }

        return null;
    }

    /// <summary>Inserts a node into a function's body, at an index there.</summary>
    public Graph InsertIntoFunction(string function, int index, Node node)
    {
        var f = Function(function) ?? throw new KeyNotFoundException($"No function {function}.");
        return WithFunction(f with { Body = f.Body.Insert(Math.Clamp(index, 0, f.Body.Count), node) });
    }

    private static ISchematiqList<Node>? Edit(ISchematiqList<Node> nodes, NodeId id, Func<ISchematiqList<Node>, int, ISchematiqList<Node>> change)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].Id == id)
            {
                return change(nodes, i);
            }
        }

        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            for (var b = 0; b < node.Blocks.Count; b++)
            {
                if (Edit(node.Blocks[b].Nodes, id, change) is { } changed)
                {
                    return nodes.SetItem(i, node with { Blocks = node.Blocks.SetItem(b, node.Blocks[b] with { Nodes = changed }) });
                }
            }
        }

        return null;
    }

    /// <summary>The node a name refers to, if any, anywhere in the tree (names are unique where visible, C7).</summary>
    public Node? Named(string name) => AllNodes().FirstOrDefault(r => r.Name == name);

    /// <summary>
    /// Where a node's name lives (C7, scoped names: owner, 16 November 2026): its innermost enclosing object, or null for
    /// the graph. Names are unique where they live, so a base and a lid can each have a node called body; a name
    /// doesn't reach out of its group unless qualified by the group's name (<c>lid.body</c>). The blocks of ifs,
    /// loops and functions share the names around them.
    /// </summary>
    public NodeId? NameScope(NodeId id) =>
        Find(id) is { } place ? place.Owners.LastOrDefault(o => Operations.Flow.ScopesNames(o.Owner.Operation)).Owner?.Id : null;

    /// <summary>Every node in the graph and its functions' bodies.</summary>
    public IEnumerable<Node> EveryNode() => AllNodes().Concat(Functions.SelectMany(f => All(f.Body)));

    /// <summary>
    /// The first id the graph holds more than once (in its tree or its functions' bodies, in <see cref="EveryNode"/>'s
    /// order), or null. No file can hold one (reading refuses it), but code can build such a graph, and a fault could:
    /// <see cref="Find"/> then always answers with one of the two, so a command that waits for a node to move, or keys a
    /// table by id, would never finish or would throw. The commands ask this first and refuse, saying so. Worked out once
    /// for each graph.
    /// </summary>
    public NodeId? HeldTwice() => HeldTwiceOf.GetValue(this, static g =>
    {
        var seen = new HashSet<NodeId>();
        foreach (var node in g.EveryNode())
        {
            if (!seen.Add(node.Id))
            {
                return new Twice(node.Id);
            }
        }

        return new Twice(null);
    }).Id;

    private sealed record Twice(NodeId? Id);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, Twice> HeldTwiceOf = new();

    /// <summary>The nodes whose names live where a node's does (see <see cref="NameScope"/>), the node included.</summary>
    public IEnumerable<Node> NameNeighbours(NodeId id)
    {
        var scope = NameScope(id);
        return EveryNode().Where(r => NameScope(r.Id) == scope);
    }

    /// <summary>
    /// Gives an unnamed node a name so another node can refer to it by name (C7): its operation's short name and the
    /// first free number, <c>box1</c>, <c>box2</c>. A node that already has a name keeps it.
    /// </summary>
    public Graph EnsureNamed(NodeId id, string stem)
    {
        var node = this[id];
        if (node.Name is not null)
        {
            return this;
        }

        var taken = NameNeighbours(id).Select(r => r.Name).Where(n => n is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var n = 1;
        while (taken.Contains($"{stem}{n}"))
        {
            n++;
        }

        return Replace(node.WithName($"{stem}{n}"));
    }

    public Function? Function(string id) => Functions.FirstOrDefault(f => f.Id == id);

    public Graph WithFunction(Function function)
    {
        for (var i = 0; i < Functions.Count; i++)
        {
            if (Functions[i].Id == function.Id)
            {
                return this with { Functions = Functions.SetItem(i, function) };
            }
        }

        return this with { Functions = Functions.Push(function) };
    }
}
