using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Values;

/// <summary>What a number measures (C10). Swarf works in millimetres and degrees, as Kerf does.</summary>
public enum Dimension
{
    None,
    Length,
    Angle,
}

/// <summary>
/// A value: an argument or a node's result (C10). Immutable and typed. Shapes are Kerf's own immutable objects; an
/// error is a value too, carrying Kerf's diagnostics, so a failed node has a result like any other.
/// </summary>
public abstract record Value
{
    /// <summary>The value's type, for checking arguments and for the file.</summary>
    public abstract ValueKind Kind { get; }

    /// <summary>A short summary for the output column: type, size, count.</summary>
    public abstract string Summary { get; }

    /// <summary>The same for a message, its lengths carried (<see cref="InWords"/>).</summary>
    internal virtual string Worded => Summary;

    /// <summary>
    /// Why this result might not be what the user meant, though it isn't an error: a selector picking by number, or
    /// one that now selects something quite different (C14). Loud, not wrong: the graph shows them on the node. Not
    /// passed on: nodes using this value don't carry its warnings. Each is data, as an error is (D17).
    /// </summary>
    public IReadOnlyList<Notice> Warnings { get; init; } = [];

    /// <summary>
    /// Whether a node giving this hands nothing on (D2, D20): it is passed over as a block's result, the graph's result, a
    /// group's shape, a list's item as it is given to an input, and in the C#, as a delete would take it away. One rule,
    /// declared by the kind of value: a node off with nothing to hand on (<see cref="OffValue"/>), and a reference image
    /// (<see cref="PictureValue"/>), never part of the model. Naming such a node as an input stays what it is: the input
    /// is off with it, or refuses a picture as it refuses any value of the wrong kind.
    /// </summary>
    public virtual bool HandsNothingOn => false;

    /// <summary>What the rule of the operation that gave it took (<see cref="Operations.Operation.Takes"/>), for the evaluator to
    /// check against what its node remembers: it takes it off there, so no node's result carries it.</summary>
    public Selection.Expectation? Took { get; init; }
}

/// <summary>The kinds of value, which parameters are typed by.</summary>
public enum ValueKind
{
    Number,
    Boolean,
    Text,
    Choice,
    Vector,
    Part,

    /// <summary>Flat faces on a plane (C20: construction first), extruded or revolved into a solid.</summary>
    Sketch,

    /// <summary>Curves end to end, not a sketch: what Helix makes, a path to sweep along (C10).</summary>
    Curve,
    Edges,
    Faces,
    Error,

    /// <summary>What a node gives that is off: suppressed, or off with a suppressed node (<see cref="OffValue"/>).</summary>
    Off,
    List,
    Group,

    /// <summary>A plane (D10 of docs/format-4.md): an origin, an X direction and a normal, as Kerf's Plane. A standard
    /// plane, one moved along its normal, or a flat face's, by <see cref="Operations.Planes.FrameOf"/>.</summary>
    Plane,

    /// <summary>An axis (D10): a point and a direction, as Kerf's Axis. A standard one, a straight edge's, or a round
    /// face's.</summary>
    Axis,

    /// <summary>For parameters only: any value but an error (a list's item, a group's named node).</summary>
    Any,

    /// <summary>A file brought in (D19 of docs/format-4.md): an import node's <c>file</c>, by path or embedded
    /// (<see cref="FileValue"/>). Only ever written in, never a node's result.</summary>
    File,

    /// <summary>A mesh of triangles (an STL's, <see cref="MeshValue"/>): shown, measured and placed, never a solid.</summary>
    Mesh,

    /// <summary>A surface (<see cref="SurfaceValue"/>): faces joined edge to edge with no thickness, enclosing nothing.
    /// Shown, measured, thickened and split with; refused by name everywhere else.</summary>
    Surface,

    /// <summary>A reference image (<see cref="PictureValue"/>): a picture on a plane to draw over, never part of the model.</summary>
    Picture,

    /// <summary>An assembly (<see cref="AssemblyValue"/>): parts, each a shape in its place. Shown, exported and checked for fit;
    /// refused by name by everything that works on a solid.</summary>
    Assembly,

    /// <summary>One part of an assembly (<see cref="PlacedValue"/>), as its Part node gives it: it goes in its assembly only.</summary>
    Placed,

    /// <summary>An assembly's parts counted by kind (<see cref="BillValue"/>): read and written as CSV, never part of the model.</summary>
    Bill,

    /// <summary>A frame taken from a part of an assembly (<see cref="JointFrameValue"/>), for a joint to hold it by: it goes in its
    /// assembly only.</summary>
    JointFrame,

    /// <summary>A joint between two parts of an assembly (<see cref="JointValue"/>): it goes in its assembly only.</summary>
    Joint,
}

public sealed record NumberValue(double Number, Dimension Dimension) : Value
{
    public override ValueKind Kind => ValueKind.Number;

    public override string Summary => Dimension switch
    {
        Dimension.Length => $"{Format(Number)} mm",
        Dimension.Angle => $"{Format(Number)}°",
        _ => Format(Number),
    };

    internal override string Worded => Dimension == Dimension.Length ? $"{InWords.Figure(Number, Format(Number), 4)} mm" : Summary;

    /// <summary>A number as Swarf shows it: up to four decimal places, invariant culture.</summary>
    public static string Format(double x) => x.ToString("0.####", CultureInfo.InvariantCulture);
}

public sealed record BooleanValue(bool Boolean) : Value
{
    public override ValueKind Kind => ValueKind.Boolean;
    public override string Summary => Boolean ? "true" : "false";
}

public sealed record TextValue(string Text) : Value
{
    public override ValueKind Kind => ValueKind.Text;
    public override string Summary => Text;
}

/// <summary>One of a parameter's options (an axis, a side to keep), by its stable key: <c>z</c>, <c>to-depth</c>. The
/// parameter gives the name shown (<see cref="Operations.Parameter.Shown"/>), so a label can be reworded without
/// changing a file (D15 of docs/format-4.md).</summary>
public sealed record ChoiceValue(string Choice) : Value
{
    /// <summary>
    /// For a Choice node's value only (D15): the options it may hold, by key, in the order shown
    /// (<c>{"choice": "M3", "of": ["M3", "M4"]}</c>), so a parameter it drives can be checked against them before anything
    /// runs. Null everywhere else: a choice written into an operation's parameter takes that parameter's options.
    /// </summary>
    public IReadOnlyList<string>? Of { get; init; }

    /// <summary>
    /// For a choice that names a row of one of the document's tables (a Hole's Size, D18): that row, as the document
    /// holds it, put here by the evaluator so that the operation reads the document's own figures and the cache knows a
    /// changed row as a changed input. Never written to a file.
    /// </summary>
    public Graphs.TableRow? Row { get; init; }

    /// <summary>
    /// With <see cref="Row"/>, what looks wrong with it beside the document's other tables (<see cref="Graphs.TableKind.Doubts(Graphs.TableRow, IEnumerable{Graphs.Table})"/>),
    /// put here by the evaluator, which has the document's tables, for the node to say; part of what the choice is, so the
    /// cache knows a changed screw row as a changed input of a nut trap. Never written to a file.
    /// </summary>
    public IReadOnlyList<string> RowDoubts { get; init; } = [];

    public override ValueKind Kind => ValueKind.Choice;
    public override string Summary => Choice;

    // By what it is: the key, the options and the row, compared by content (a list compares by reference otherwise).
    public bool Equals(ChoiceValue? other) =>
        other is not null && Choice == other.Choice && (Of is null ? other.Of is null : other.Of is not null && Of.SequenceEqual(other.Of)) &&
        Equals(Row, other.Row) && RowDoubts.SequenceEqual(other.RowDoubts);

    public override int GetHashCode() => HashCode.Combine(Choice, Of?.Count, Row);
}

/// <summary>A vector of lengths, in millimetres.</summary>
public sealed record VectorValue(double X, double Y, double Z) : Value
{
    public override ValueKind Kind => ValueKind.Vector;
    public override string Summary => $"({NumberValue.Format(X)}, {NumberValue.Format(Y)}, {NumberValue.Format(Z)}) mm";

    internal override string Worded =>
        $"({InWords.Figure(X, NumberValue.Format(X), 4)}, {InWords.Figure(Y, NumberValue.Format(Y), 4)}, {InWords.Figure(Z, NumberValue.Format(Z), 4)}) mm";

    public Vector3D ToVector() => new(X, Y, Z);
}

/// <summary>
/// A plane (D10 of docs/format-4.md): Kerf's own, so the frame Swarf works out is the one Kerf is given, always. Written
/// in as a literal only when it is one of the standard planes, by its key (<c>{"plane": "XY"}</c>); any other is a
/// result, of <c>plane.offset</c>, <c>plane.of-face</c> or a face given where a plane goes. Kerf's normals stand: XY's is
/// +Z, XZ's is −Y, YZ's is +X.
/// </summary>
public sealed record PlaneValue(Frame3D Plane) : Value
{
    /// <summary>The standard planes, by their keys, as Kerf has them.</summary>
    public static IReadOnlyList<(string Key, Frame3D Plane)> Standard { get; } = [("XY", Frame3D.XY), ("XZ", Frame3D.XZ), ("YZ", Frame3D.YZ)];

    /// <summary>The standard plane with this key (<c>XY</c>, <c>XZ</c>, <c>YZ</c>), as a literal holds it; null for
    /// any other key.</summary>
    public static PlaneValue? Named(string key) =>
        Standard.FirstOrDefault(s => s.Key == key) is { Key: not null, Plane: var plane } ? new PlaneValue(plane) { Key = key } : null;

    /// <summary>The standard plane's key, where this is one written in (a literal); null for a worked-out plane, which a
    /// file never holds.</summary>
    public string? Key { get; init; }

    public override ValueKind Kind => ValueKind.Plane;

    public override string Summary => Operations.Planes.Describe(Plane, NumberUnit.Millimetre);

    internal override string Worded => Operations.Planes.Describe(Plane);

    public bool Equals(PlaneValue? other) => other is not null && Key == other.Key && Plane.Equals(other.Plane);

    public override int GetHashCode() => HashCode.Combine(Key, Plane);
}

/// <summary>
/// An axis (D10 of docs/format-4.md): Kerf's own, a point and a direction. Written in as a literal only when it is one of
/// the standard axes through the origin, by its key (<c>{"axis": "Z"}</c>); any other is a result.
/// </summary>
public sealed record AxisValue(Axis3D Axis) : Value
{
    /// <summary>The standard axes, by their keys.</summary>
    public static IReadOnlyList<(string Key, Axis3D Axis)> Standard { get; } = [("X", Axis3D.XAxis), ("Y", Axis3D.YAxis), ("Z", Axis3D.ZAxis)];

    /// <summary>The standard axis with this key (<c>X</c>, <c>Y</c>, <c>Z</c>); null for any other.</summary>
    public static AxisValue? Named(string key) =>
        Standard.FirstOrDefault(s => s.Key == key) is { Key: not null } found ? new AxisValue(found.Axis) { Key = key } : null;

    /// <summary>The standard axis's key, where this is one written in; null for a worked-out axis.</summary>
    public string? Key { get; init; }

    /// <summary>Where this is one of a sketch's own axes, worked out from its plane (D10 of docs/format-4.md): what the
    /// inspector calls it, "the sketch's vertical", which a message about it says; null for any other axis.</summary>
    public string? Said { get; init; }

    public override ValueKind Kind => ValueKind.Axis;

    public override string Summary => Operations.Planes.Describe(Axis, NumberUnit.Millimetre);

    internal override string Worded => Operations.Planes.Describe(Axis);

    public bool Equals(AxisValue? other) => other is not null && Key == other.Key && Said == other.Said && Axis.Equals(other.Axis);

    public override int GetHashCode() => HashCode.Combine(Key, Said, Axis);
}

/// <summary>
/// A solid. Equality is by identity: two results are the same value only if they are the same Kerf object, which is
/// what the evaluator's cache needs (C12); <see cref="Part"/> itself compares geometry.
/// </summary>
/// <summary>
/// One thread a solid holds (<see cref="PartValue.Threads"/>): the node that cut it (filled in by the evaluator), its size as
/// a maker reads it (M5, or "a thread 6 mm across"), its hand now, which of the node's holes it is (0 for a Thread), and
/// where it is on the solid (<see cref="ThreadPlace"/>), so what a step leaves of it can be judged from the solid.
/// </summary>
public sealed record ThreadMark(string Node, string Size, bool LeftHanded, int Hole, ThreadPlace Place)
{
    /// <summary>The same thread carried by a transform: a rigid move, a mirror (which turns its hand) or a uniform scale.</summary>
    public ThreadMark Moved(Operations.RigidTransform t) => this with { Place = Place.Moved(t), LeftHanded = t.Mirrors ? !LeftHanded : LeftHanded };

    /// <summary>Whether two marks are one thread: of one size and hand, at one place.</summary>
    public bool IsSame(ThreadMark other) => Size == other.Size && LeftHanded == other.LeftHanded && Place.IsSame(other.Place);
}

/// <summary>
/// Where a thread is, in the frame of the solid that holds it (round 5 of the review, 23 November 2026: a record that
/// didn't know its place outlived its thread, cut or split away, and counted one thread twice where a part came in twice).
/// <para>
/// <see cref="Origin"/> is on the axis where the form's crest (the external thread's, at the major diameter) lies at the
/// angle <see cref="Across"/>; going round from <see cref="Across"/> towards <see cref="Axis"/> × <see cref="Across"/> by φ,
/// the crest lies φ / 2π pitches along <see cref="Axis"/> for a right-hand thread, against it for a left. The whole form
/// spans <see cref="From"/> to <see cref="To"/> along <see cref="Axis"/> from <see cref="Origin"/>. <see cref="Axis"/> points
/// out of the solid at the end the thread starts from, as a hole's frame does. Radii and pitch are as cut, with the
/// allowance. <see cref="Inside"/> for a hole's thread, else a bolt's. Kept for the advice a thread's place makes possible
/// (one finding per thread in the print checks, a later lane).
/// </para>
/// </summary>
public sealed record ThreadPlace((double X, double Y, double Z) Origin, (double X, double Y, double Z) Axis, (double X, double Y, double Z) Across,
                                 double From, double To, double Pitch, double Major, double Minor, bool Inside)
{
    /// <summary>The place carried by a transform; lengths scaled by its factor.</summary>
    public ThreadPlace Moved(Operations.RigidTransform t)
    {
        var f = t.Factor;
        return this with
        {
            Origin = t.Apply(Origin), Axis = t.Direction(Axis), Across = t.Direction(Across),
            From = From * f, To = To * f, Pitch = Pitch * f, Major = Major * f, Minor = Minor * f,
        };
    }

    /// <summary>Whether two places are one thread's: the same helix's line, pitch and radii, the same way out, and spans
    /// that meet (a part joined with itself, a list of a part and its own copy).</summary>
    public bool IsSame(ThreadPlace o)
    {
        const double near = 1e-6;
        static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        var d = (o.Origin.X - Origin.X, o.Origin.Y - Origin.Y, o.Origin.Z - Origin.Z);
        // The other's origin on this one's axis line, and the two lines one.
        var along = Dot(d, Axis);
        var off = (d.Item1 - along * Axis.X, d.Item2 - along * Axis.Y, d.Item3 - along * Axis.Z);
        return Inside == o.Inside && Dot(Axis, o.Axis) > 1 - 1e-9 && Math.Sqrt(Dot(off, off)) < near &&
               Math.Abs(Pitch - o.Pitch) < near && Math.Abs(Major - o.Major) < near && Math.Abs(Minor - o.Minor) < near &&
               along + o.From <= To + near && along + o.To >= From - near;
    }
}

/// <summary>
/// Where a nut trap's pocket is (the nut traps' first review, 23 November 2026), for the print checks' advice: the point on
/// its axis where the hole starts, the axis out of the part, the way to one of the pocket's corners square to it, the
/// pocket's width across flats and the bolt's hole's radius; the pocket's two ends as heights along the axis (0 at the
/// start, negative into the part); where the nut goes in, its bridging and the layers' heights (from and to, empty for
/// none), the trap's Layer height, and the nut in words ("M8 nut").
/// </summary>
public sealed record NutPlace((double X, double Y, double Z) Origin, (double X, double Y, double Z) Axis, (double X, double Y, double Z) Corner,
                              double Across, double Hole, double Top, double Bottom, string Entry, string Bridging, double LayersFrom, double LayersTo,
                              double Layer, string Nut)
{
    /// <summary>The nut's own width across its flats, without the allowance (Check fit knows the trap's nut by it).</summary>
    public double Flats { get; init; }

    /// <summary>The nut's own thickness (a thin nut's where the trap is for one).</summary>
    public double Thickness { get; init; }

    /// <summary>The same trap in a part put somewhere else (a part of an assembly).</summary>
    public NutPlace Moved(Operations.RigidTransform by) => this with { Origin = by.Apply(Origin), Axis = by.Direction(Axis), Corner = by.Direction(Corner) };
}

public sealed record PartValue(Part Part) : Value
{
    public override ValueKind Kind => ValueKind.Part;
    // The volume as Swarf shows every volume (Volumes): finer where Kerf's usual measure can be quietly off, and never measured
    // finely here, as the app reads a summary on its own thread: "volume: working…" until the evaluator has measured it.
    public override string Summary => InWords.Plain(Worded);

    internal override string Worded
    {
        get
        {
            var said = Operations.Volumes.Showing(Part, volume => volume.Said($"{InWords.Figure(volume.Value, NumberValue.Format(volume.Value), 4)} mm³"));
            return Imported is null ? $"solid, {said}" : $"solid, {(Part.Solids().Count is var n and not 1 ? $"{n} bodies, " : "")}{said}, from {Imported}";
        }
    }

    /// <summary>
    /// Where a solid was brought in from a file (an Import STEP node's): the file and the unit it was in, as the maker reads
    /// it ("motor.step, in inches, converted to mm"); null for any other. Said in its summary. Never part of what the value is.
    /// </summary>
    public string? Imported { get; init; }

    /// <summary>
    /// The names its file gives its solids (C17's bodies), in Kerf's order of them, null for one it doesn't name; empty
    /// where none is named or it wasn't imported. The view's list of bodies and a 3MF name each body so. Only the import
    /// node's own result carries them: a solid made from it is the maker's, named by its node. Never part of what the value is.
    /// </summary>
    public IReadOnlyList<string?> BodyNames { get; init; } = [];

    /// <summary>
    /// Why Kerf's record on this solid doesn't say what the node that gave it made, though it carries one (D5's made-by
    /// step, F14): it is the record of the shape the node was given (a move, a fillet with nothing chosen), or of the last
    /// of several steps (a cut with a list of tools). Null where the record answers for the node, or there is none.
    /// Never part of what the value is.
    /// </summary>
    public string? Unrecorded { get; init; }

    /// <summary>
    /// Where this solid is the result of a node whose result the nodes inside it made (a loop, an if, a switch, a
    /// function's call): that node, as a maker reads it, and what it is ("a Repeat"). Set where the result is produced, so
    /// it travels with the value (through a function's input, a list's item, a path) and the one judge of what a node
    /// made (F14) sees it wherever the value goes. Never part of what the value is.
    /// </summary>
    public (string Name, string Kind)? MadeInside { get; init; }

    /// <summary>
    /// The threads cut into this solid (proposed, 22 November 2026): a mark that travels with the value, as
    /// <see cref="Unrecorded"/> does, since the solid is only faces by then and can't say it holds a thread, or which way it
    /// turns. A threaded Hole and a Thread add theirs; every step carries its inputs' on (a move, a pattern, a join);
    /// Mirror, and Scale by a negative factor, turn the hand of what they mirror, and say so. A solid from a file has none:
    /// nothing is known, and nothing said. Never part of what the value is.
    /// </summary>
    public IReadOnlyList<ThreadMark> Threads { get; init; } = [];

    /// <summary>
    /// The nut traps a Hole cut into this solid, where each is (<see cref="NutPlace"/>), on the Hole's own result only: not
    /// carried by later steps. The print checks find them again on the part they check by looking for each pocket where it
    /// was, so advice about a trap's bridging is given only where the trap is still there as made. Never part of what the
    /// value is.
    /// </summary>
    public IReadOnlyList<NutPlace> NutTraps { get; init; } = [];

    /// <summary>
    /// What the node that made this solid found of it that a maker can act on (a sweep's turn, a loft's bulge), a line each,
    /// for the inspector and the assistants to say with the result: on that node's own result, and on that of a loop, a group or a function that
    /// hands the same solid on. Empty for most. Never part of what the value is.
    /// </summary>
    public IReadOnlyList<Figure> Figures
    {
        get => Loft?.Figures ?? field;
        init;
    } = [];

    /// <summary>
    /// What a loft did, wherever its <see cref="Figures"/> are said: which point of each section runs to which of
    /// the next, for the view to draw, and the figures. Null for any other. Never part of what the value is.
    /// </summary>
    public Operations.LoftFound? Loft { get; init; }

    /// <summary>
    /// For a pattern's result, where each copy of its Shape went beside the solid itself (each a rigid move of it), so what
    /// the shape holds is carried to each copy exactly, by the evaluator's one rule. Empty for any other. Never part of what
    /// the value is.
    /// </summary>
    public IReadOnlyList<Operations.RigidTransform> Copies { get; init; } = [];

    /// <summary>
    /// Whether this is a mesh taken as its solid where it was given to an input that takes one so (C28, the owner's ruling
    /// of 4 December 2026): the warnings it carries are then what Kerf found making it, which the node that took it says as
    /// its own. Never part of what the value is.
    /// </summary>
    public bool FromMesh { get; init; }

    public bool Equals(PartValue? other) => other is not null && ReferenceEquals(Part, other.Part);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Part);
}

/// <summary>
/// One line of what a node found of what it made (<see cref="PartValue.Figures"/>): what it is of, and its words, whose lengths
/// and angles are kept as numbers, so each place that says it says them in the document's unit.
/// </summary>
/// <param name="Name">What it is of ("Bulge").</param>
/// <param name="Said">Its words, with {0}, {1} where the numbers go.</param>
/// <param name="Numbers">The numbers.</param>
public sealed record Figure(string Name, string Said, params IReadOnlyList<NumberValue> Numbers)
{
    /// <summary>How sure Kerf is of a figure of its own (<see cref="Kerf.Figure.Basis"/>), said after the words wherever it is less than sure, so
    /// that the most that was measured is never read as the most there is. Null for what is Swarf's own, whose words say it.</summary>
    public FigureBasis? Basis { get; init; }


    /// <summary>Its words, each number in a document's unit, a length to about a hundredth of a millimetre or, where it is smaller than
    /// that shows, two figures (<see cref="Settings.ShowMeasured"/>).</summary>
    public string Text(Settings settings) => string.Format(CultureInfo.InvariantCulture, Said,
        [.. Numbers.Select(n => n.Dimension == Dimension.Length ? settings.ShowMeasured(n.Number) : settings.Show(n))]) + Basis switch
        {
            null or FigureBasis.Exact or FigureBasis.Proved => "",
            FigureBasis.Measured => ", as measured",
            FigureBasis.AtLeast => ", as measured, and may be more",
            _ => ", as an estimate",
        };
}

/// <summary>A sketch (C20): faces on a plane, as Kerf's Sketch. Equality by identity, as a solid's.</summary>
public sealed record SketchValue(Sketch Sketch) : Value
{
    public override ValueKind Kind => ValueKind.Sketch;

    public override string Summary => InWords.Plain(Worded);

    internal override string Worded
    {
        get
        {
            var faces = Sketch.Faces().Count;
            var points = Operations.Holes.PointsOf(Sketch).Count;
            var open = Operations.Paths.LooseOf(Sketch).Count;
            if (faces == 0 && points == 0 && open == 0 && Sketch.Edges().Count == 0)
            {
                return "an empty sketch"; // nothing drawn yet (D11 of docs/format-4.md)
            }

            static string Open(int n) => n == 1 ? "1 open curve" : $"{n} open curves";
            var made = faces == 0 && open > 0
                ? $"sketch, {Open(open)}" // open curves alone: a path to sweep along (docs/sketch-nodes.md)
                : $"sketch, {(faces == 1 ? "1 face" : $"{faces} faces")}, {InWords.Figure(Sketch.Area, NumberValue.Format(Sketch.Area), 4)} mm²" + (open > 0 ? $", {Open(open)}" : "");
            return made + (points == 0 ? "" : points == 1 ? ", 1 point" : $", {points} points");
        }
    }

    /// <summary>A sketch's named nodes' values (its geometry, its named dimensions), reached from outside with a dot:
    /// <c>base.bottom.length</c>, <c>base.width</c> (docs/sketch-nodes.md).</summary>
    public IReadOnlyDictionary<string, Value> Parts { get; init; } = new Dictionary<string, Value>();

    /// <summary>The plane a Sketch or a Text was drawn on (D11 of docs/format-4.md), where its own XY is in the model: what
    /// sketch mode draws on and looks square at. Null for a sketch some other operation made.</summary>
    public Frame3D? Frame { get; init; }

    /// <summary>Why Kerf's record on this sketch doesn't say what its node made (<see cref="PartValue.Unrecorded"/>).</summary>
    public string? Unrecorded { get; init; }

    /// <summary>Where this sketch is the result of a node whose result the nodes inside it made (see
    /// <see cref="PartValue.MadeInside"/>).</summary>
    public (string Name, string Kind)? MadeInside { get; init; }

    /// <summary>The names on points that steps on the way to this sketch dropped and none has given it again: what a loft that
    /// joins at named points says it joins without (step 12c of docs/kerf-features.md).</summary>
    public IReadOnlyList<(string Step, IReadOnlyList<string> Names)> NamesGone { get; init; } = [];

    public bool Equals(SketchValue? other) => other is not null && ReferenceEquals(Sketch, other.Sketch);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Sketch);
}

/// <summary>
/// A curve (C10): its segments, each one Kerf curve, end to end in order, as Helix makes one: a path a Sweep follows.
/// Equality by identity.
/// </summary>
public sealed record CurveValue(System.Collections.Immutable.ImmutableList<Curve> Segments) : Value
{
    public override ValueKind Kind => ValueKind.Curve;

    public override string Summary => Segments.Count == 1 ? "curve, 1 segment" : $"curve, {Segments.Count} segments";

    /// <summary>Where it starts: a point is measured along it, and a sweep runs, from here.</summary>
    public Point3D Start => Segments[0].PositionAt(0);

    /// <summary>The plane of the sketch it was taken from, where it was (<see cref="SketchValue.Frame"/>): what text along it stands on.</summary>
    public Frame3D? Frame { get; init; }

    /// <summary>What the node that made it found: how near it is to where it should lie, and which of several it is. A line each, as a
    /// solid's (<see cref="PartValue.Figures"/>); on that node's own result only. Never part of what the value is.</summary>
    public IReadOnlyList<Figure> Figures { get; init; } = [];

    /// <summary>Whether it comes back to where it starts.</summary>
    public bool Closed => End.IsNear(Start, Operations.BuiltIn.ClosedTolerance);

    /// <summary>Its true length.</summary>
    public double Length => Segments.Sum(s => s.Length);

    /// <summary>Where it ends, and the next segment would start.</summary>
    public Point3D End => Segments[^1].PositionAt(1);

    /// <summary>The direction the curve ends in.</summary>
    public Vector3D Tangent => Segments[^1].TangentAt(1);

    public bool Equals(CurveValue? other) => other is not null && ReferenceEquals(Segments, other.Segments);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Segments);
}

/// <summary>
/// A selection (C14; D4 of docs/format-4.md): the edges or faces a selector gives, and the shape they were selected of.
/// A selection knows its shape, so an operation that works on one (a fillet, a shell) takes no shape besides, and the
/// two can't disagree.
/// </summary>
/// <param name="Of">The solid or sketch they are edges or faces of.</param>
public abstract record SelectionValue(ModelShape Of) : Value
{
    /// <summary>
    /// Whether the selector has no rule yet (D7; <c>"steps": "unset"</c>): nothing is selected because nothing was
    /// chosen, which is not a rule that selects nothing. An operation whose base is the selector's shape gives that
    /// shape unchanged, with a warning; anywhere else it is a missing input.
    /// </summary>
    public bool NoRule { get; init; }

    /// <summary>What the selection is now, in the form a selector remembers one (D6): what a selector that remembers
    /// nothing is given, what "Remember this selection" stores, and what a remembered one is compared with. Null for a
    /// selection with no rule.</summary>
    public Selection.Expectation? Now { get; init; }

    /// <summary>The plane of the sketch they were selected of (<see cref="SketchValue.Frame"/>, D10), so a sketch made of
    /// them can be on it too; null for a solid's, and for a sketch whose plane isn't known.</summary>
    public Kerf.Geometry.Frame3D? Frame { get; init; }

    /// <summary>The names lost on the way to the sketch they were selected of (<see cref="SketchValue.NamesGone"/>), so a sketch
    /// made of them (a Full round's) has them too.</summary>
    public IReadOnlyList<(string Step, IReadOnlyList<string> Names)> NamesGone { get; init; } = [];

    /// <summary>How many edges or faces.</summary>
    public abstract int Count { get; }
}

/// <summary>A selection of edges (C14), and the shape they were selected of. Equality by identity.</summary>
public sealed record EdgesValue(ShapeList<Edge> Edges, ModelShape Of) : SelectionValue(Of)
{
    public override ValueKind Kind => ValueKind.Edges;
    public override int Count => Edges.Count;
    public override string Summary => NoRule ? "no edges chosen yet" : Edges.Count == 1 ? "1 edge" : $"{Edges.Count} edges";
    public bool Equals(EdgesValue? other) => other is not null && ReferenceEquals(Edges, other.Edges) && ReferenceEquals(Of, other.Of);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Edges);
}

/// <summary>A selection of faces (C14), and the shape they were selected of. Equality by identity.</summary>
public sealed record FacesValue(ShapeList<Face> Faces, ModelShape Of) : SelectionValue(Of)
{
    public override ValueKind Kind => ValueKind.Faces;
    public override int Count => Faces.Count;
    public override string Summary => NoRule ? "no faces chosen yet" : Faces.Count == 1 ? "1 face" : $"{Faces.Count} faces";
    public bool Equals(FacesValue? other) => other is not null && ReferenceEquals(Faces, other.Faces) && ReferenceEquals(Of, other.Of);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Faces);
}

/// <summary>What a node's own rule took (<see cref="Graphs.Node.Taken"/>), told where a selection is so that it is paid,
/// remembered and said as one. Never a node's result.</summary>
public sealed record PlacesValue() : SelectionValue(NoShape)
{
    // It is of the node's inputs, not of one shape, and nothing asks it which.
    private static readonly ModelShape NoShape = new Kerf.Modeling.Part();

    public override ValueKind Kind => ValueKind.Any;
    public override int Count => Now?.Count ?? 0;
    public override string Summary => Now?.Among is { } among ? $"one of {among.Count}" : Now?.Types is ["meetings"] ? Count == 1 ? "1 meeting" : $"{Count} meetings" : Now?.Types is [Selection.Expectation.FrameKind] ? "a place and two ways" : "a start and a way";
}

/// <summary>
/// What a node gives that is <b>off</b> (D2 of docs/format-4.md, "Suppress"): neither a result nor an error, the
/// evaluator's third outcome. A node is off when it is suppressed, or when it uses one that is off in a way a delete
/// wouldn't hand on (<see cref="Graphs.HandingOn"/>): it is then <b>off with</b> <see cref="Root"/>, the first
/// suppressed node up its chain. Off, it doesn't run; it hands on <see cref="Passed"/>, what its base gave, to the
/// uses a delete would hand it to, and where it has no base, nothing, and what needs it is off with it in turn. Never
/// an error and never a failure: it is the maker's deliberate act, said on the node and counted, not listed as a
/// problem.
/// </summary>
/// <param name="Root">The suppressed node this is off because of: the node itself, if it is suppressed.</param>
/// <param name="Passed">What it hands on (its base's value, which may itself be an error), or null for nothing.</param>
public sealed record OffValue(Graphs.NodeId Root, Value? Passed) : Value
{
    public override ValueKind Kind => ValueKind.Off;

    /// <summary>For a selector of a node that is off: what it selects of its shape all the same, compared with what it remembers, so that
    /// what it remembers goes along with each edit meanwhile (C14). Nothing uses it and nothing shows it. Null for a node, and for a
    /// selector whose shape isn't worked out.</summary>
    public Value? Would { get; init; }

    public override string Summary => Passed is { } passed ? $"off, passing on {passed.Summary}" : "off";

    internal override string Worded => Passed is { } passed ? $"off, passing on {passed.Worded}" : "off";

    public override bool HandsNothingOn => Passed is null;

    /// <summary>What a value is as the model shows it: what an off node hands on (null for nothing), or the value itself.</summary>
    public static Value? Shown(Value? value) => value is OffValue off ? off.Passed : value;
}

/// <summary>
/// A failure, as a value (C10, D17 of docs/format-4.md): a stable code, what failed in Swarf's words, what to try, where,
/// the kernel's own words kept as detail, and for a node that didn't run, the node whose failure is the root. A node
/// given an error doesn't run; its result is <see cref="NotRun"/>.
/// </summary>
/// <remarks>
/// The two-argument form is Swarf's own error, in Swarf's words. An error from Kerf comes through
/// <see cref="From(Diagnostic)"/> or <see cref="From{T}(Result{T})"/>, which keep Kerf's words as the detail and its
/// shapes as the places; <see cref="Values.Explain"/> then gives its message for the operation that failed.
/// </remarks>
public sealed record ErrorValue(string Code, string Message) : Value
{
    public const string NotRunCode = "swarf.not-run";

    // As given, its lengths carried (InWords).
    private readonly string _message = InWords.Checked(Message);
    private readonly string? _try, _detail;

    public override ValueKind Kind => ValueKind.Error;
    public override string Summary => Message;

    internal override string Worded => Carrying.Message;

    /// <summary>What failed, in Swarf's words, its lengths in millimetres: <see cref="In"/> gives them in a document's unit,
    /// and words made from these are made from <see cref="Carrying"/>.</summary>
    public string Message { get => InWords.Plain(_message); init => _message = InWords.Checked(value); }

    /// <summary>What to do about it, where Swarf knows; null where it doesn't.</summary>
    public string? Try { get => InWords.Plain(_try); init => _try = InWords.Checked(value); }

    /// <summary>The message and what to try as given, each length in them carried as a value (<see cref="InWords"/>): for
    /// words made from them, never to show.</summary>
    public (string Message, string? Try) Carrying => (_message, _try);

    /// <summary>The error with its words in a document's unit, and Kerf's said to be in millimetres where that isn't it.</summary>
    public ErrorValue In(NumberUnit unit) => unit == NumberUnit.Millimetre ? this : this with
    {
        Message = InWords.In(_message, unit), Try = InWords.In(_try, unit), Detail = InWords.Detail(_detail, unit),
        Where = [.. Where.Select(p => p.In(unit))], Warnings = [.. Warnings.Select(w => w.In(unit))],
    };

    /// <summary>The edges, faces and points it concerns: Kerf's own, carried through, wherever Kerf names them.</summary>
    public IReadOnlyList<Place> Where { get; init; } = [];

    /// <summary>The kernel's own words, shown under the message, never in its place; null for Swarf's own errors.</summary>
    public string? Detail { get => InWords.Plain(_detail); init => _detail = value; }

    /// <summary>The detail as given: whether it is Kerf's words, and its lengths where it isn't (<see cref="InWords.NotKerfs"/>).</summary>
    public string? CarryingDetail => _detail;

    /// <summary>
    /// The node whose failure is the root: on a node that failed itself, that node; on a "not run", the node at the
    /// start of the chain it waits on, so a list of problems can show one failure with what waits on it. The evaluator
    /// sets it as it gives the error to a node.
    /// </summary>
    public Graphs.NodeId? Cause { get; init; }

    /// <summary>Whether this is "Not run": an input failed, and the failure is <see cref="Cause"/>'s.</summary>
    public bool IsNotRun => Code == NotRunCode;

    /// <summary>The function (its id) in whose body this failed, the outermost where calls nest: a call's failure in its
    /// body, said "In …:", set by the evaluator; null for a failure that isn't from a body. Not part of what the maker sees
    /// (the message says it), so not of equality.</summary>
    public string? Within { get; init; }

    /// <summary>The input (the parameter's name) the error is about, where it is about one of the node's inputs: a plane or
    /// an axis given what can't stand for one. Not part of what the maker sees (the message names it), so not of equality.</summary>
    public string? Input { get; init; }

    /// <summary>Whether Kerf's words (the detail) number the edges among those the node was given, where
    /// <see cref="Where"/> numbers them in the solid: said where the detail is shown, so the two aren't confused.</summary>
    public bool DetailCountsGiven { get; init; }

    /// <summary>Every error code Kerf gave, the first first, for <see cref="Values.Explain"/> to read: a failed fillet's
    /// <c>modeling.fillet-failed</c> is followed by <c>fillet.too-large</c>, which says more.</summary>
    internal IReadOnlyList<string> KerfCodes { get; init; } = [];

    /// <summary>The numbers Kerf's errors carry by name (Kerf's <c>Diagnostic.Values</c>, Swarf's request 14), each with
    /// its error's code, in Kerf's order: a fillet's most that fits (<c>limit</c>), a shell's walls past which none can
    /// fit (<c>bound</c>), for <see cref="Values.Explain"/> to say as numbers, never read from Kerf's words.</summary>
    internal IReadOnlyList<(string Code, string Name, double Value)> KerfValues { get; init; } = [];

    /// <summary>Whether it was refused only because the time it was given ran out (a limit of
    /// Swarf's own, from <see cref="Refused.RanOutOfTime"/>: a loft's proof, a patch, an Extrude's overhangs on the way to the next face; Kerf has
    /// none from 0.13.0): it says how busy the computer was, not what the inputs give, so it is never remembered as their
    /// result (C12; <see cref="Evaluation.Evaluator.ForgetRanOut"/>).</summary>
    public bool RanOutOfTime { get; init; }

    /// <summary>Whether the message is still the general one <see cref="From(Diagnostic)"/> gives, waiting for
    /// <see cref="Values.Explain"/> to say it for the operation.</summary>
    internal bool Unexplained { get; init; }

    /// <summary>The result of a node whose input failed, naming the input, with the failure's root as its cause (or
    /// <paramref name="cause"/>, the node that failed, where the failure hasn't yet been given to one).</summary>
    public static ErrorValue NotRun(string input, ErrorValue? failure, Graphs.NodeId? cause = null) =>
        new(NotRunCode, $"Not run: {input} failed.") { Cause = failure?.Cause ?? cause };

    /// <summary>One of Kerf's diagnostics as an error: its code, its words as the detail, its shapes as the places. The
    /// message is general until <see cref="Values.Explain"/> says it for the operation.</summary>
    public static ErrorValue From(Diagnostic diagnostic) => From([diagnostic]);

    /// <summary>A failed result of Kerf's as an error: the first error's code and words, and every error's shapes (a
    /// fillet too large names its edges on the errors after the first); where Kerf met a bug of its own, the notice's and
    /// the bug's words after the first's, and their shapes left out (<see cref="KerfFaults"/>).</summary>
    public static ErrorValue From<T>(Result<T> result) => From([.. result.Diagnostics]);

    /// <summary>Kerf's diagnostics of a failure (a failed result's, or a <see cref="ModelingException"/>'s) as an error.</summary>
    public static ErrorValue From(IReadOnlyList<Diagnostic> diagnostics)
    {
        var errors = diagnostics.Where(d => d.IsError).ToList();
        var first = errors.Count > 0 ? errors[0] : diagnostics[0];
        // Where Kerf met a bug of its own (KerfFaults), its failure is the size asked's own, then the notice of the step
        // that met the bug, then the bug's entries (Kerf's decision 12304). The first stays the failure: its code, its
        // words first, and the places of the entries before the bug's, as the notice names a corner that was only being
        // tried. The notice's and the bug's words follow in the detail, in Kerf's order, each once, as every place that
        // shows an error shows the detail (the inspector, the problems list, the assistants, the command line). Without a
        // bug the detail is the first's words alone, as the entries after it say it again in finer grain, and their
        // places and values are carried.
        var own = errors.TakeWhile((d, i) => i == 0 || !KerfFaults.IsBug(d.Code.Value)).ToList();
        var bug = errors.Skip(own.Count).Where(d => KerfFaults.IsBug(d.Code.Value)).Select(d => Words(d.Message)).OfType<string>();
        return new ErrorValue(first.Code.Value, Values.Explain.General)
        {
            Detail = Words(string.Join(' ', new[] { Words(first.Message) }.OfType<string>().Concat(bug))),
            Where = Place.Of(own.SelectMany(d => d.Shapes)),
            KerfCodes = [.. errors.Select(d => d.Code.Value).Distinct(StringComparer.Ordinal)],
            KerfValues = [.. errors.SelectMany(d => d.Values.Select(v => (d.Code.Value, v.Name, v.Value)))],
            Unexplained = true,
            Warnings = Notice.Of(diagnostics), // Kerf's warnings before it failed, kept on the error
        };
    }

    /// <summary>Kerf's words as a detail: none, rather than an empty "Kerf:" line, where Kerf said nothing.</summary>
    internal static string? Words(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>
    /// Swarf's refusal as its node's error: its code, words, what to try and Kerf's words beneath. Where a search or
    /// judgement behind it met a fault in Kerf (<see cref="Refused.Diagnostics"/>, <see cref="KerfFaults"/>), the bug is said
    /// after the refusal, as <see cref="Values.Explain"/> says Kerf's own: the notice's and the fault's words follow the
    /// refusal's detail, and what to try ends by asking for a report. Every refusal becomes an error here, so none drops it.
    /// </summary>
    public static ErrorValue Of(Refused refused)
    {
        var error = new ErrorValue(refused.Code, refused.Carrying.Said) { Try = refused.Carrying.Try.Length > 0 ? refused.Carrying.Try : null, Detail = refused.Detail, RanOutOfTime = refused.RanOutOfTime };
        var bug = refused.Diagnostics.Where(d => d.IsError && KerfFaults.IsBug(d.Code.Value)).ToList();
        if (bug.Count == 0)
        {
            return error;
        }

        // With no notice, the refusal rests on a result that met the fault itself, which the rule never lets a search make
        // one from; said all the same, as the refusal may then not be the cause.
        var notice = bug.Any(d => KerfFaults.IsNotice(d.Code.Value));
        return error with
        {
            Message = $"{refused.Carrying.Said} {(notice ? Values.Explain.Interrupted : Values.Explain.Beneath)}",
            Try = error.Carrying.Try is { } t ? $"{t} {Values.Explain.ReportAfter}" : Values.Explain.Report,
            Detail = Words(string.Join(' ', new[] { Words(refused.Detail) }.Concat(bug.Select(d => Words(d.Message))).OfType<string>())),
            KerfCodes = [refused.Code, .. bug.Select(d => d.Code.Value).Distinct(StringComparer.Ordinal)],
        };
    }

    /// <summary>A fault in Kerf that ended Swarf's own work with no refusal of the figure asked (<see cref="KerfFaulted"/>):
    /// Kerf's diagnostics as they are, where the figure asked met it, or Swarf's notice and the fault, for
    /// <see cref="Values.Explain"/> to say.</summary>
    public static ErrorValue Of(KerfFaulted fault) => From(fault.Composed([]));

    // Equal over what the maker sees (D17): the code, the words, what to try, where (by place, not by Kerf's shape
    // objects), the detail, the cause and the warnings. So an error worked out again is the same value, and a cache keyed
    // by it (Is error's) still finds it.
    public bool Equals(ErrorValue? other) =>
        other is not null && Code == other.Code && Carrying == other.Carrying && Detail == other.Detail &&
        Cause == other.Cause && DetailCountsGiven == other.DetailCountsGiven && Where.SequenceEqual(other.Where) &&
        Warnings.SequenceEqual(other.Warnings);

    public override int GetHashCode() => HashCode.Combine(Code, Message, Try, Detail, Cause, Where.Count, Warnings.Count);
}

/// <summary>
/// A warning (D17): a stable code, in Swarf's words what may not be what was meant, what to try, where, and the
/// kernel's own words as the detail where the warning is Kerf's.
/// </summary>
public sealed record Notice(string Code, string Message)
{
    // As given, their lengths carried (InWords).
    private readonly string _message = InWords.Checked(Message);
    private readonly string? _try, _detail, _carriedAs, _carriedTry, _own;

    /// <summary>What may not be what was meant, in Swarf's words, its lengths in millimetres: <see cref="In"/> gives them in
    /// a document's unit, and words made from these are made from <see cref="Carrying"/>.</summary>
    public string Message { get => InWords.Plain(_message); init => _message = InWords.Checked(value); }

    /// <summary>What to do about it, where Swarf knows.</summary>
    public string? Try { get => InWords.Plain(_try); init => _try = InWords.Checked(value); }

    /// <summary>The message and what to try as given, each length in them carried as a value (<see cref="InWords"/>): for
    /// words made from them, never to show.</summary>
    public (string Message, string? Try) Carrying => (_message, _try);

    /// <summary>The warning with its words in a document's unit, and Kerf's said to be in millimetres where that isn't it.</summary>
    public Notice In(NumberUnit unit) => unit == NumberUnit.Millimetre ? this : this with
    {
        Message = InWords.In(_message, unit), Try = InWords.In(_try, unit), Detail = InWords.Detail(_detail, unit),
        Own = InWords.In(_own, unit), CarriedAs = InWords.In(_carriedAs, unit), CarriedTry = InWords.In(_carriedTry, unit),
        Where = [.. Where.Select(p => p.In(unit))],
    };

    /// <summary>
    /// Whether it is as serious as an error, though the node keeps its result (the owner's ruling of 1 December 2026, C10): a
    /// check made after the node built met a bug in Kerf, so what it checks isn't known (<see cref="Unchecked"/>). Every
    /// place that shows a warning shows such a one as an error is shown: the graph's row, the problems list, the inspector,
    /// an export's notes, Check fit, the assistants and the command line.
    /// </summary>
    public bool Grave { get; init; }

    /// <summary>The edges, faces, points or sketch entities it concerns.</summary>
    public IReadOnlyList<Place> Where { get; init; } = [];

    /// <summary>The kernel's own words, where the warning is Kerf's.</summary>
    public string? Detail { get => InWords.Plain(_detail); init => _detail = value; }

    /// <summary>The detail as given: whether it is Kerf's words, and its lengths where it isn't (<see cref="InWords.NotKerfs"/>).</summary>
    public string? CarryingDetail => _detail;

    /// <summary>How many times it was raised: a warning Kerf repeats is one notice, counted, not several.</summary>
    public int Count { get; init; } = 1;

    /// <summary>Whether the message is still the general one, waiting for <see cref="Values.Explain"/>.</summary>
    internal bool Unexplained { get; init; }

    /// <summary>The numbers Kerf's warning carries by name (Kerf's <c>Diagnostic.Values</c>), in Kerf's order: a taper's
    /// largest and mean distance from the taper's sides, for <see cref="Values.Explain"/> to say as numbers, never read from
    /// Kerf's words. Not part of what the maker sees (the message says them), so not of equality.</summary>
    internal IReadOnlyList<(string Name, double Value)> KerfValues { get; init; } = [];

    /// <summary>
    /// The node a warning was raised at, where it travels with what is made from that node (C24): a model edge's changed
    /// selection or its ends changing places, said on the sketch and on what is made from the sketch, since what they
    /// make may be wrong. The evaluator carries such a warning on to every node given a value that carries it, and the
    /// problems list says it once, at this node, with the nodes carrying it under it. Null for a warning that stays where
    /// it is, as almost all do. Part of equality: two warnings in the same words raised at different nodes (two like
    /// patterns joined, each faulted) are two, each named where it was raised (the review of kerf/offline-14).
    /// </summary>
    public Graphs.NodeId? RaisedAt { get; init; }

    /// <summary>
    /// The instance it was raised in, where <see cref="RaisedAt"/> is inside a loop's or a function's body (C14, 3 December
    /// 2026): its way without passes (<see cref="Graphs.Ways.WithoutPasses"/>), so two calls' warnings at one body node are
    /// two, and one call's passes raise one. Null outside them. Part of equality.
    /// </summary>
    public string? RaisedIn { get; init; }

    /// <summary>The input a raised warning was put after ("Edges"), so two raised at one step stay two whatever their
    /// words; null where it wasn't. Not shown.</summary>
    public string? RaisedInput { get; init; }

    /// <summary>The instance it speaks of, passes and all (a way, <see cref="Graphs.Ways"/>): where a maker is taken to see
    /// it, and what Remember there remembers. For a note folded on a call's or a loop's node, null, and
    /// <see cref="Instances"/> lists them. Not part of equality: one call's passes raise one warning, said of the first.</summary>
    public string? Way { get; init; }

    /// <summary>For a note folded on a call's or a loop's own node, the instances it speaks of, in way order.</summary>
    public IReadOnlyList<string> Instances { get; init; } = [];

    /// <summary>
    /// Whether it is a note, not a warning (C14, 3 December 2026): something to look at that is not known to be wrong, as
    /// a selection remembered as its call or pass was made and not yet looked at (<c>swarf.selection-not-checked</c>). Said
    /// quieter than a warning, never counted as one, never travelling, and never in place of a warning. Only Swarf's codes
    /// in <see cref="Notes"/>, and Kerf's infos (<see cref="Severity.Info"/>, from Kerf 0.12.0), may be notes.
    /// </summary>
    public bool Note { get; init; }

    /// <summary>Swarf's own codes that may be notes; Kerf's infos are notes whatever their code.</summary>
    public static IReadOnlySet<string> Notes { get; } = new HashSet<string>(StringComparer.Ordinal) 
    {
        "swarf.selection-not-checked", "swarf.mesh-faces-merged", Imports.BrepImport.UnitAssumed, Imports.GltfReader.LooksLeftOut,
        Operations.BuiltIn.TaperRoundsNothing, Operations.BuiltIn.TaperNoHoles, Operations.Bills.LeftOut, Operations.Bills.Alike,
    };

    /// <summary>
    /// The words a step made from where it was raised says it in, where they aren't the same as at that step (C24, 2 December
    /// 2026): a changed selection, said where it changed in the selector's words, is said on each step made from it as "Made
    /// from fillet, whose selection changed: …", so a step carrying it never reads as at fault itself. Null where it is
    /// carried in its own words (a model edge's, a grave one's). Not part of equality: <see cref="Carried"/> gives the form.
    /// </summary>
    public string? CarriedAs { get => InWords.Plain(_carriedAs); init => _carriedAs = InWords.Checked(value); }

    /// <summary>What to try, said with <see cref="CarriedAs"/> on a step carrying it.</summary>
    public string? CarriedTry { get => InWords.Plain(_carriedTry); init => _carriedTry = InWords.Checked(value); }

    /// <summary>The code it is carried under, said with <see cref="CarriedAs"/>, so a carrier isn't taken for the step
    /// whose selection changed (<c>swarf.made-from-changed-selection</c>: an assistant remembers at the source, never here).</summary>
    public string? CarriedCode { get; init; }

    /// <summary>The code as first said, where a carried form says it under another (<see cref="CarriedCode"/>); null where the
    /// code is still its own. Matched with <see cref="Own"/> to find where it was raised.</summary>
    public string? OwnCode { get; init; }

    /// <summary>
    /// The warning as a step made from where it was raised carries it (<see cref="CarriedAs"/>): in those words, keeping
    /// its own (<see cref="Own"/>, so the problems list folds it under where it was raised), without its marks, which are of
    /// that step's shape. As it is where it has no such words, or is already so.
    /// </summary>
    public Notice Carried() =>
        _carriedAs is { } words && _message != words
            ? this with { Message = words, Try = _carriedTry, Where = [], Own = _own ?? _message, Code = CarriedCode ?? Code, OwnCode = OwnCode ?? Code }
            : this;

    /// <summary>Whether this is a carried form (<see cref="Carried"/>), not the warning where it was raised.</summary>
    public bool IsCarried => _carriedAs is { } words && _message == words;

    /// <summary>
    /// The words as first said, where the message has since been put after the name of where it came from (an input's
    /// "Edges: …", a model edge's "edge1: …"), so what was said can be found again without reading the message; null where
    /// the message is still its own. Not part of what the maker sees, so not of equality: two changed selections at one
    /// step are carried in words that say which (C24), so they stay two.
    /// </summary>
    public string? Own { get => InWords.Plain(_own); init => _own = InWords.Checked(value); }

    /// <summary>Its message, how many times where more than once, where, and Kerf's words after it, where it has them:
    /// "Kerf warns about this volume. Kerf: …", as a line of text says a warning outside a node (Measure, Check fit, the
    /// print checks).</summary>
    public string Text =>
        $"{Message}{(Count > 1 ? $" ({Count} times)" : "")}" +
        (Where.Count == 0 ? "" : $" Where: {(Where.Count <= 4 ? string.Join("; ", Where.Select(p => p.Description)) : $"{string.Join("; ", Where.Take(3).Select(p => p.Description))}; and {Where.Count - 3} more")}.") +
        (Detail is { } detail ? $" Kerf: {detail}" : "");

    /// <summary><see cref="Text"/> with its code after it, as a surface's line of text says it.</summary>
    public string Line => $"{Text} ({Code})";

    /// <summary>The same warning's message put after <paramref name="where"/>, keeping its own words.</summary>
    public Notice After(string where) => this with { Message = $"{where}: {_message}", Own = _own ?? _message };

    // Equal over what the maker sees, as an error is.
    public bool Equals(Notice? other) =>
        other is not null && Code == other.Code && Carrying == other.Carrying && Detail == other.Detail &&
        Count == other.Count && Grave == other.Grave && Note == other.Note && RaisedAt == other.RaisedAt && RaisedIn == other.RaisedIn && Where.SequenceEqual(other.Where);

    public override int GetHashCode() => HashCode.Combine(Code, Message, Try, Detail, Count, Where.Count);

    /// <summary>One of Kerf's warnings: its code, its words as the detail, its shapes as the places.</summary>
    public static Notice From(Diagnostic diagnostic) => new(diagnostic.Code.Value, Values.Explain.GeneralWarning)
    {
        Detail = ErrorValue.Words(diagnostic.Message),
        Where = Place.Of(diagnostic.Shapes),
        KerfValues = Values.Explain.ValuesOf(diagnostic),
        Unexplained = true,
        // Kerf's info (its decision 3371, the owner's request of 15 December 2026): worth knowing, needing no attention, as
        // a Boolean Kerf made again and checked sound; a note, never a warning.
        Note = diagnostic.Severity == Severity.Info,
    };

    /// <summary>
    /// A check made after the node built that met a bug in Kerf (<see cref="KerfFaulted"/>): the node keeps its result, and
    /// this says, as seriously as an error (<see cref="Grave"/>), what isn't known and why, under Swarf's notice's code, with
    /// Swarf's notice of the step and the fault's own words beneath, in Kerf's order (the owner's ruling of 1 December 2026).
    /// </summary>
    public static Notice Unchecked(KerfFaulted fault, string noun, string unknown) => Unchecked(fault, fault.Unknown(noun, unknown));

    /// <summary>The same, in words of the check's own: where something was established before the fault (a pattern's
    /// joined volume showing its copies overlap), it is said as known, and only what the fault left open as unknown.</summary>
    public static Notice Unchecked(KerfFaulted fault, string said) =>
        new(KerfFaults.Interrupted, said) { Grave = true, Try = KerfFaulted.UnknownTry, Detail = ErrorValue.Words(string.Join(' ', fault.Composed([]).Select(d => d.Message))) };

    /// <summary>The warnings and infos among Kerf's diagnostics, the infos as notes.</summary>
    public static IReadOnlyList<Notice> Of(IEnumerable<Diagnostic> diagnostics) =>
        [.. diagnostics.Where(KerfWarnings.Said).Select(From)];

    public override string ToString() => Message;
}

/// <summary>Where a <see cref="Place"/> came from.</summary>
public enum PlaceSource
{
    /// <summary>Kerf named it as what failed.</summary>
    Named,

    /// <summary>Kerf named nothing; it is what the node was given (a fillet's edges), not known to be at fault.</summary>
    Given,

    /// <summary>An element a selector selects now that is unlike what it selected when made (D6): where it is.</summary>
    NowSelected,

    /// <summary>Where an element a selector selected when made was then (D6), beside where the selection is now: a point
    /// in millimetres, which may be on no shape now.</summary>
    WasSelected,

    /// <summary>An element of the shape now that a change fitting more than one reading could make of one a selector
    /// selected when made (D6): one of those it can't tell between, selected or not.</summary>
    Candidate,
}

/// <summary>
/// A place a problem concerns (D17): an edge, a face, a point or a sketch's entity, described so a maker or an assistant
/// can find it ("edge 7, a 12 mm line at (0, 5, 10)"), with Kerf's own shape kept so the view can draw it.
/// </summary>
/// <param name="Description">The place in words.</param>
public sealed record Place(string Description)
{
    // As given, its lengths carried (InWords).
    private readonly string _description = InWords.Checked(Description);

    /// <summary>The place in words, its lengths in millimetres (<see cref="In"/> gives them in a document's unit).</summary>
    public string Description { get => InWords.Plain(_description); init => _description = InWords.Checked(value); }

    /// <summary>The words as given, each length in them carried as a value (<see cref="InWords"/>): for words made from them.</summary>
    public string Carrying => _description;

    /// <summary>The place in words in a document's unit.</summary>
    public Place In(NumberUnit unit) => unit == NumberUnit.Millimetre ? this : this with { Description = InWords.In(_description, unit) };

    /// <summary>Kerf's own shape, where Kerf named one; null for a sketch's entity.</summary>
    public Shape? Shape { get; init; }

    /// <summary>What it is: <c>edge</c>, <c>face</c>, <c>vertex</c>, <c>shape</c> or <c>sketch</c> (a sketch's entity, by
    /// its name).</summary>
    public string Kind { get; init; } = "shape";

    /// <summary>Its number among an input's edges or faces, numbered from 0 as Kerf and a numbered selector number
    /// them; null where it isn't one of an input's.</summary>
    public int? Number { get; init; }

    /// <summary>Roughly where it is: its centre.</summary>
    public Point3D? At { get; init; }

    /// <summary>Where it came from: named by Kerf as at fault, or only given to the node (where Kerf named nothing).
    /// The view must never draw a given place as the one that failed.</summary>
    public PlaceSource Source { get; init; } = PlaceSource.Named;

    /// <summary>The input it was numbered in, where the operation has more than one shape input (a Boolean's
    /// <c>tool</c>); null where there's only one, or it isn't an input's.</summary>
    public string? Input { get; init; }

    public override string ToString() => Description;

    // Equal over what the maker sees (D17), not Kerf's shape object, which is a new one each time it's worked out.
    public bool Equals(Place? other) =>
        other is not null && _description == other._description && Kind == other.Kind && Number == other.Number &&
        Source == other.Source && Input == other.Input;

    public override int GetHashCode() => HashCode.Combine(Description, Kind, Number, Source, Input);

    /// <summary>Kerf's shapes as places, each once, described but not yet numbered: <see cref="Values.Explain"/>
    /// numbers them against the operation's inputs.</summary>
    public static IReadOnlyList<Place> Of(IEnumerable<Shape> shapes)
    {
        var places = new List<Place>();
        foreach (var shape in shapes)
        {
            if (!places.Any(p => p.Shape is { } s && s.IsSame(shape)))
            {
                places.Add(Values.Explain.Describe(shape, null));
            }
        }

        return places;
    }
}

/// <summary>
/// A list (C8): an immutable sequence of values, grown functionally (push gives a new list), as a loop builds one.
/// Equal to another with equal items in the same order.
/// </summary>
public sealed record ListValue(ISchematiqList<Value> Items) : Value
{
    public static ListValue Empty { get; } = new(SchematiqList.Empty<Value>());

    /// <summary>The places, counted from 1 in the list as it was made, of the items that were off and so aren't in it as an
    /// input takes it: what makes another thing without one says so (a Loft's sections and rails).</summary>
    public ISchematiqList<int> LeftOut { get; init; } = SchematiqList.Empty<int>();

    public override ValueKind Kind => ValueKind.List;
    public override string Summary => Items.Count switch { 0 => "an empty list", 1 => "a list of 1", var n => $"a list of {n}" };

    public bool Equals(ListValue? other) => other is not null && Items.SequenceEqual(other.Items) && LeftOut.SequenceEqual(other.LeftOut);

    public override int GetHashCode() => Items.Aggregate(Items.Count, (h, v) => HashCode.Combine(h, v));
}

/// <summary>
/// A group (C8): an immutable dictionary of named values, its named nodes' results (or a sketch geometry's named
/// values: <c>bottom.length</c>), so a loop or function can give a structured result. A group's also carries its
/// shape, its last node that makes one (Flow.ShapeOf), used wherever a shape goes. Equal to another with the same names, equal values and the same shape.
/// </summary>
public sealed record GroupValue(ISchematiqDictionary<string, Value> Named) : Value
{
    public static GroupValue Empty { get; } = new(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal));

    public override ValueKind Kind => ValueKind.Group;

    /// <summary>The group's shape (a solid, a sketch, a list of them), or null if nothing in it makes one.</summary>
    public Value? Shape { get; init; }

    public override string Summary => InWords.Plain(Worded);

    internal override string Worded
    {
        get
        {
            var names = Named.Count == 0 ? "" : string.Join(", ", Named.Keys.Order(StringComparer.Ordinal));
            return Shape is { } shape
                ? names == "" ? $"{shape.Worded} (a group)" : $"{shape.Worded} (a group: {names})"
                : names == "" ? "an empty group" : $"a group: {names}";
        }
    }

    public bool Equals(GroupValue? other) =>
        other is not null && Equals(Shape, other.Shape) && Named.Count == other.Named.Count &&
        Named.All(p => other.Named.TryGetValue(p.Key, out var v) && Equals(p.Value, v));

    public override int GetHashCode() =>
        Named.Keys.Order(StringComparer.Ordinal).Aggregate(HashCode.Combine(Named.Count, Shape), (h, k) => HashCode.Combine(h, k, Named[k]));
}
