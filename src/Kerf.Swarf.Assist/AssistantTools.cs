using System.Globalization;
using System.Text;
using System.Text.Json;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist;

/// <summary>How a close check asked for came out (<see cref="AssistantTools.SureOf"/>).</summary>
public enum CheckedAs
{
    /// <summary>It answered, however sure the answer is.</summary>
    Answered,

    /// <summary>It found something wrong.</summary>
    Wrong,

    /// <summary>It gave no answer: given up, not able to look, or nothing worked out to look at.</summary>
    NotFinished,
}

/// <summary>
/// The assistant tools (C21, docs/assistants.md): reading a graph, editing it through the app's own commands, checking
/// it and drawing it, all as text an assistant reads. Every edit is one command (so one undo step), marks the nodes it
/// adds or changes as the assistant's, and either happens whole or not at all: a mistake in any argument changes
/// nothing and says why. Results are given loudly: every error and warning in words, naming the node.
/// </summary>
public sealed partial class AssistantTools(IWorkspace workspace)
{
    // Things worth saying about the last edit, said with its report: a node named so it could be referred to, a number
    // given no unit where one is usual.
    private readonly List<string> _notes = [];

    private Graph Graph => workspace.State.Graph;

    // What changed under each call or loop, as remember last said it to the assistant: what case "all" accepts (C14).
    private readonly Dictionary<NodeId, string> _changesSaid = [];

    // The unit the document's words are in.
    private NumberUnit Unit => Graph.Settings.Length;

    // Whether the document is in millimetres. The tools read a bare length as millimetres only there; in a document in
    // any other unit they refuse one, saying to write the unit, since an assistant reading "25.4 mm" and writing 25.4
    // back would otherwise get 645 mm (owner's ruling on #158).
    private bool InMillimetres => Mm(Graph);

    private static bool Mm(Graph graph) => graph.Settings.Length == NumberUnit.Millimetre;
    private Registry Registry => workspace.Registry;

    /// <summary>
    /// A tool call's work, with what the store said while it ran of what it did unasked (<see cref="IWorkspace.Noticed"/>:
    /// sketches given the snapshot they owed, D11) added to its reply, each as a NOTE in the store's own words: the
    /// assistant, like the maker, is told to look. The MCP server, the chat and the command line each run a call so.
    /// </summary>
    public static async Task<string> Noting(IWorkspace workspace, Func<Task<string>> work)
    {
        var notes = new List<string>();
        void Hear(string words)
        {
            lock (notes)
            {
                notes.Add(words);
            }
        }

        workspace.Noticed += Hear;
        try
        {
            var said = await work().ConfigureAwait(false);
            lock (notes)
            {
                return notes.Count == 0 ? said : $"{said.TrimEnd()}\n{string.Join("\n", notes.Select(n => "NOTE " + n))}";
            }
        }
        finally
        {
            workspace.Noticed -= Hear;
        }
    }

    // ----- Reading

    /// <summary>The whole graph: every node with its place, name, operation and result; then the functions; then how
    /// many errors and warnings there are.</summary>
    public async Task<string> Show(CancellationToken cancellationToken = default)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var s = workspace.State;
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Graph{(s.FileName is { } f ? $" {f}" : "")}: {Count(s.Graph.Nodes)} nodes{(s.Graph.Functions.Count switch { 0 => "", 1 => ", 1 function", var n => $", {n} functions" })}.");
        if (s.Graph.Nodes.Count == 0)
        {
            text.AppendLine("No nodes yet. Add one: `operations` lists what there is.");
        }

        Nodes(text, s.Graph.Nodes, 1);
        foreach (var function in s.Graph.Functions)
        {
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"Function {function.Name} ({function.Id[Function.Prefix.Length..]}): inputs {Inputs(function)}");
            Nodes(text, function.Body, 1);
        }

        text.AppendLine();
        text.Append(Summary());
        return text.ToString();
    }

    private void Nodes(StringBuilder text, IReadOnlyList<Node> nodes, int depth)
    {
        foreach (var node in nodes)
        {
            text.Append(new string(' ', depth * 2)).AppendLine(Line(node));
            foreach (var block in node.Blocks)
            {
                // An empty branch gives what its if or switch is given (D3 of docs/format-4.md); with nothing given, an error.
                var empty = block.Nodes.Count > 0 ? ""
                    : node.Operation is not (Flow.If or Flow.Switch) ? " (empty)"
                    : node.Arguments.ContainsKey(Flow.From) ? " (empty: gives its From)" : " (empty, and it has no From to give)";
                text.Append(new string(' ', (depth + 1) * 2)).AppendLine(CultureInfo.InvariantCulture, $"{block.Name}:{empty}");
                Nodes(text, block.Nodes, depth + 2);
            }
        }
    }

    /// <summary>One node: its place, its name, what it does and what it gave.</summary>
    private string Line(Node node)
    {
        var flags = (node.IsParameter ? " [parameter]" : "") + (node.ByAssistant ? " [yours, not yet looked over]" : "") + (node.Copy ? PartAgain.MarkHolds(Graph, Registry, node.Id) ? " [kept as a copy]" : " [its copy mark has lapsed]" : "") +
                    (Suppressing.State(workspace.State, node.Id) is { } off ? $" [{off}]" : "");
        return $"{Addresses.Of(Graph, node.Id)}{(node.Name is { } n ? $" {n}" : "")}{flags}: {NodeText.Describe(Graph, Registry, node, nameBefore: true)} -> {Result(workspace.State.ResultOf(node.Id), node.Operation)}";
    }

    // A result as the graph's output column says it for a node of an operation (a sketch's line by its length, a
    // constraint as holding), else its summary; errors and warnings said loudly. Every length in the document's unit,
    // with it (owner's ruling on #158), so what an assistant reads is what it would write.
    private string Result(Value? value, string? operation = null) => value switch
    {
        null => "(not worked out yet)",
        // Off (D2, "Suppress"): never an error; what it hands on is its base's, said as such.
        OffValue { Passed: null } => "off, handing on nothing",
        OffValue { Passed: { } passed } => $"off, handing on {Result(passed, operation)}",
        ErrorValue { Code: "swarf.not-run" or "swarf.not-taken" } e => e.Message,
        ErrorValue e => $"ERROR {e.Message} ({e.Code})",
        { Warnings.Count: > 0 } v => Said(v, operation) + Warned([.. v.Warnings.Where(w => !w.Note)]) + Noted([.. v.Warnings.Where(w => w.Note)]),
        var v => Said(v, operation),
    };

    private static string Warned(List<Notice> warnings) =>
        warnings.Count == 0 ? "" : $"; {(warnings.Any(w => w.Grave) ? "WARNING, AS SERIOUS AS AN ERROR," : "WARNING")} {string.Join(" ", warnings)}";

    // A note is never said as a warning (C14), as `check` says it.
    private static string Noted(List<Notice> notes) => notes.Count == 0 ? "" : $"; NOTE {string.Join(" ", notes)}";

    private string Said(Value value, string? operation) =>
        operation is not null && Core.Sketching.SketchNodes.InSketchOnly(operation) ? NodeText.Output(value, operation, Graph.Settings) : Graph.Settings.Show(value);

    private static string Inputs(Function f) =>
        f.Inputs.Count == 0 ? "none" : string.Join(", ", f.Inputs.Select(i =>
            $"{i.Name} ({Parameter.Describe(i.Kind)}{(i.Dimension is { } d && i.Kind == ValueKind.Number ? $", {Parameter.Describe(d)}" : "")}{(i.Default is { } v ? $", default {Expressions.Write(Core.Graphs.Graph.Empty, null, v)}" : ", no default")})"));

    private static int Count(IEnumerable<Node> nodes) => nodes.Sum(r => 1 + r.Blocks.Sum(b => Count(b.Nodes)));

    /// <summary>The operations there are, by category, with their parameters; and the graph's functions. Filtered by
    /// words in their names, ids or categories, if given.</summary>
    public string Operations(string? filter = null)
    {
        var words = (filter ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // An operation merged into another (D12) is found by its old names too, as the palette finds it.
        static bool Matches(Operation op, string w) => op.Id.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                                                       op.DisplayName.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                                                       op.Category.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                                                       BuiltIn.OldNamesOf(op.Id).Any(n => n.Contains(w, StringComparison.OrdinalIgnoreCase));
        bool MatchesAll(Operation op) => words.All(w => Matches(op, w));
        var all = Registry.Offered.Where(o => !Core.Sketching.SketchNodes.InSketchOnly(o.Id) || words.Length > 0)
            .Concat(StarterOperations).Concat(Graph.Functions.Select(Functions.AsOperation)).ToList();
        var ops = all.Where(MatchesAll).ToList();
        if (ops.Count == 0 && words.Length > 1)
        {
            // "box fillet" is two searches: every operation matching any of the words.
            ops = [.. all.Where(op => words.Any(w => Matches(op, w)))];
        }

        if (ops.Count == 0)
        {
            return $"No operation matches \"{filter}\". Run `operations` with no words to see them all.";
        }

        var text = new StringBuilder();
        foreach (var group in ops.GroupBy(o => o.Category))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{group.Key}:");
            foreach (var op in group)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  {op.Id} ({op.DisplayName}): {op.Documentation}");
                foreach (var p in op.Parameters)
                {
                    text.AppendLine(CultureInfo.InvariantCulture, $"    {p.Name}: {ParameterLine(op, p)}");
                }
            }
        }

        return text.ToString();
    }

    private static string ParameterLine(Operation op, Parameter p)
    {
        var kind = p.Wanted;
        if (p.Kind == ValueKind.Number && p.Dimension is { } d)
        {
            kind = Parameter.Describe(d);
        }

        var parts = new List<string> { kind };
        // Edges or faces are given by a selector, which names the shape it selects of (D4 of docs/format-4.md).
        if (Chain.IsSelection(p.Kind))
        {
            var word = p.Kind == ValueKind.Edges ? "edges" : "faces";
            parts.Add(BuiltIn.IsSelectorNode(op.Id)
                ? $"a selector, which names the shape and then its steps: {word}(@plate: .GroupBy(Axis.Z).Last())"
                : $"a selector, which names the shape and then its steps, {word}(@plate: .GroupBy(Axis.Z).Last()), or a selector node by name (@{word}1)" +
                  (op.Chain.Base == p.Name ? "; the solid they are selected of is the one this works on" : ""));
        }

        if (p.Table is { } table)
        {
            // A screw size (D18): a row of the document's table, copied in from Swarf's when first given.
            parts.Add($"a {table.RowName}, a row of the document's {table.Name} ({string.Join(", ", TableLibrary.Swarf.Rows(table).Select(r => r.Key))} are " +
                      $"Swarf's, copied in when given), or {p.ChoiceNames()}");
        }
        else if (p.Choices is { Count: > 0 } choices)
        {
            parts.Add($"one of {string.Join(", ", choices.Select(o => o.Name))}");
        }
        else if (p.Kind == ValueKind.Choice)
        {
            parts.Add("the option it holds and the options it offers: M3 of M3, M4");
        }

        if (p.Kind == ValueKind.Choice && op.Id != BuiltIn.ChoiceNode)
        {
            parts.Add("or a Choice node by name (@screw), each of whose options it must have");
        }

        if (p.OnlyWhen is { } when)
        {
            parts.Add($"only when {string.Join(", or ", when.Any.Select(each => string.Join(" and ", each.All.Select(w => w.Without ? $"{w.Choice} isn't given" : $"{w.Choice} is{(w.Unless ? " not" : "")} {string.Join(", ", w.Options.Select(k => op.Parameter(w.Choice)?.Option(k)?.Name ?? k))}"))))}" +
                      (p == op.FilledTarget ? "; filled in with the solid the faces or sketch came from when Swarf can tell" : ""));
            if (p is { Optional: true, NotGiven: { } said })
            {
                parts.Add($"may be left out ({said})");
            }
        }
        else if (p.Default is { } value)
        {
            parts.Add($"default {p.Shown(value)}");
        }
        else if (p.DefaultFrame is { } frame)
        {
            // One of the sketch's own axes (D10): worked out from the sketch's plane when it runs, so it follows the sketch.
            parts.Add($"default {frame.Text} ({frame.Words}: its plane's {(frame.Part == Core.Graphs.SketchFrame.VerticalName ? "Y" : "X")} through its origin, " +
                      "on whatever plane the sketch is); sketch vertical and sketch horizontal follow the sketch, X, Y, Z and the rest stay put");
        }
        else if (p.Lead)
        {
            parts.Add(Chain.IsSelection(p.Kind)
                ? "a new node is given a selection of the nearest shape above it (the node before it, as a rule), unless you give another"
                : "a new node is given the nearest node above it that fits (the node before it, as a rule), unless you give another");
        }
        else if (p is { Optional: true, NotGiven: { } without })
        {
            parts.Add($"may be left out, or given \"default\" to take it away ({without})");
        }
        else if (Commands.Swappable(op) is var (_, target) && target == p.Name)
        {
            parts.Add("a new node is given the nearest above it that the tool wasn't made from, unless you give another");
        }
        else
        {
            parts.Add("needed");
        }

        if (p.Documentation.Length > 0)
        {
            parts.Add(p.Documentation);
        }

        return string.Join("; ", parts);
    }

    // Why an input isn't used, each choice that would use it: by its option, or, where that choice isn't used itself, why it
    // isn't (a Straight loft keeps the Start it had, and its Start taper goes unused for being Straight, not for its Start).
    private static IEnumerable<string> Unmet(Operation op, Parameter p, IReadOnlyDictionary<string, Argument> arguments) =>
        p.OnlyWhen!.Any.SelectMany(each => each.All.Where(w => each.And is null || !op.Meets(w, arguments))).SelectMany(w => op.Parameter(w.Choice) is { } choice && !op.Uses(choice, arguments) ? Unmet(op, choice, arguments)
            : w.Without ? [$"{w.Choice} is given"] : [$"{w.Choice} {(w.Unless ? "is" : "isn't")} {string.Join(", ", w.Options.Select(k => op.Parameter(w.Choice)?.Option(k)?.Name ?? k))}"]);

    /// <summary>One node in full: what it does, each parameter and what it's given, its result in detail, and the nodes
    /// it can refer to.</summary>
    public async Task<string> Describe(string node, CancellationToken cancellationToken = default)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var id = Addresses.Find(Graph, node);
        var r = Graph[id];
        var op = Commands.OperationOf(Graph, Registry, r.Operation);
        var text = new StringBuilder();
        // The document's unit first: every length below is in it, and a length written back needs its unit unless it's mm.
        text.AppendLine(CultureInfo.InvariantCulture, $"This document's lengths are in {Graph.Settings.Length.Name} ({Graph.Settings.Length.Key}).");
        text.AppendLine(Line(r));
        if (op is null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Swarf doesn't know the operation {r.Operation}.");
            return text.ToString();
        }

        text.AppendLine(CultureInfo.InvariantCulture, $"Operation {op.Id} ({op.DisplayName}): {op.Documentation}");
        foreach (var p in op.Parameters)
        {
            if (!op.Uses(p, r.Arguments))
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"  {p.Name}: not used, as {string.Join(" and ", Unmet(op, p, r.Arguments).Distinct(StringComparer.Ordinal))}");
                continue;
            }

            var given = r.Arguments.TryGetValue(p.Name, out var a)
                ? NodeText.Argument(Graph, Registry, id, a, p, nameBefore: true)
                : p.Default is { } d ? $"not given: its default, {p.Shown(d)}"
                : p.DefaultFrame is { } frame ? $"not given: its default, {frame.Text}"
                : p.Optional ? "not given" : "MISSING";
            // One of the sketch's own axes says where it is now, as the inspector does (D10), beside what it is given, so
            // what is given reads back as it is.
            var now = (a ?? p.DefaultFrame) is SketchFrame { IsAxis: true } own && PlaneArguments.Derived(workspace.State, id, own) is { } line
                ? $"now {Planes.Describe(line, Graph.Settings.Length)}; "
                : "";
            text.AppendLine(CultureInfo.InvariantCulture, $"  {p.Name} = {given}   ({now}{ParameterLine(op, p)})");
        }

        // Under the call's cancellation, as the solid's volume may be waited for (Volumes.Of).
        using (Kerf.Cancellation.Use(cancellationToken))
        {
            // The result is measured here, outside any node (its box, area and volume): taken, so what Kerf warned of in
            // measuring it, the volume's own kept with its figure among it, is said after it, each once, never dropped.
            var value = workspace.State.ResultOf(id);
            var taken = KerfWarnings.Taken(() => Detail(value));
            text.Append(taken.Value);
            if (Sure.Said(workspace.State, id) is { } sure)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  How sure: {sure}");
            }

            Measured(text, taken.Warnings, value);
        }
        // The nodes it is inside are among them where they say what their blocks work on (D3 of docs/format-4.md).
        var visible = Tree.Visible(Graph, id).Where(v => !v.Owner || Flow.TakesFrom(v.Node.Operation)).ToList();
        if (visible.Count > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"It can refer to: {string.Join(", ", visible.Select(v => $"@{Scopes.Write(Graph, id, v.Node.Id) ?? Addresses.Of(Graph, v.Node.Id)}{(!v.Owner ? "" : v.Node.Operation is Flow.If or Flow.Switch ? " (what it works on: its From)" : " (the loop's running result)")}"))}.");
        }

        return text.ToString();
    }

    private string Detail(Value? value)
    {
        var text = new StringBuilder();
        var settings = Graph.Settings;
        var key = settings.Length.Key;
        string L(double mm) => F(settings.Length.FromValue(mm));
        void Found(IReadOnlyList<Core.Values.Figure> figures)
        {
            foreach (var figure in figures)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  {figure.Name}: {figure.Text(settings)}.");
            }
        }

        switch (value)
        {
            case PartValue p:
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a solid, volume {(Core.Operations.Volumes.Of(p.Part) is var volume ? volume.Said(settings.Volume(volume.Value)) : "")}, area {(Core.Operations.Volumes.AreaOf(p.Part) is var area ? area.Said(settings.Area(area.Value)) : "")},");
                // Where it lies, through the box seam (C32): where Kerf can't bound it, said as unknown, never ±1e100 as fact.
                var where = Boxes.Of(p.Part) is var boxed && boxed.TryGet(out var b)
                    ? $"from ({L(b.Minimum.X)}, {L(b.Minimum.Y)}, {L(b.Minimum.Z)}) to ({L(b.Maximum.X)}, {L(b.Maximum.Y)}, {L(b.Maximum.Z)}) {key}"
                    : $"where it lies unknown ({InWords.In(boxed.Said, Unit)})";
                text.AppendLine(CultureInfo.InvariantCulture, $"  {where}, {p.Part.Faces().Count} faces, {p.Part.Edges().Count} edges.");
                Found(p.Figures);
                break;
            }

            case SketchValue k when Boxes.Of(k.Sketch).Known is { IsEmpty: true }:
                // Nothing drawn yet (D11): no bounds to give.
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: {k.Summary}, nothing drawn in it yet.");
                break;
            case SketchValue k:
            {
                // A sketch's faces are flat, which Kerf always bounds; were one not (C32), it is said, not given as a figure.
                var where = Boxes.Of(k.Sketch) is var boxed && boxed.TryGet(out var b)
                    ? $"from ({L(b.Minimum.X)}, {L(b.Minimum.Y)}, {L(b.Minimum.Z)}) to ({L(b.Maximum.X)}, {L(b.Maximum.Y)}, {L(b.Maximum.Z)}) {key}"
                    : $"where it lies unknown ({InWords.In(boxed.Said, Unit)})";
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a sketch of {k.Sketch.Faces().Count} faces, area {settings.Area(k.Sketch.Area)}, {where}.");
                break;
            }

            case SurfaceValue f:
            {
                var where = Boxes.Of(f.Shown) is var boxed && boxed.TryGet(out var b)
                    ? $"from ({L(b.Minimum.X)}, {L(b.Minimum.Y)}, {L(b.Minimum.Z)}) to ({L(b.Maximum.X)}, {L(b.Maximum.Y)}, {L(b.Maximum.Z)}) {key}"
                    : $"where it lies unknown ({InWords.In(boxed.Said, Unit)})";
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a surface, not a solid (no volume, no thickness), area {settings.Area(f.Area)} of one side, {f.Shown.Faces().Count} faces, {f.Shown.Edges().Count} edges, open boundary {L(f.Boundary.Sum(e => e.Length))} {key} long, {where}. Only Thicken, Split, Patch, Enclose, the curves on faces, Move, Rotate, Mirror and a STEP or BREP export take it.");
                Found(f.Figures);
                break;
            }

            case AssemblyValue a:
            {
                // Each part and where it is, as its file and the view have it: an assembly has no one volume or box that says it.
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: an {a.Summary}{(a.Grounded is { } still ? $"; {a.Parts.First(x => x.Node == still).Name} is grounded" : a.WhyNotGrounded is { } why ? $"; nothing is grounded, as {why}" : "")}.");
                foreach (var part in a.Parts)
                {
                    text.AppendLine(part.Placed.Inner is { } inner
                        ? $"  {part.Name}: {part.ShapeName ?? "an assembly"}, an {inner.Summary}, placed as one rigid thing, {Lies(part.Placed)}{(part.Placed.Colour is { } all ? $", all {all}" : "")}."
                        : $"  {part.Name}: {part.ShapeName ?? "a shape"}, {Lies(part.Placed)}, {part.Colour}{(part.Placed.Colour is null ? " (its shape's)" : " (its own)")}.");
                }

                Inside(a);

                if (a.LeftOut.Count > 0)
                {
                    text.AppendLine(CultureInfo.InvariantCulture, $"  Left out, as suppressed: {string.Join(", ", a.LeftOut)}.");
                }

                foreach (var joint in a.Joints)
                {
                    text.AppendLine(CultureInfo.InvariantCulture, $"  {joint.Name}: {Joined(joint.Joint)}");
                }

                if (a.Joints.Count > 0)
                {
                    text.AppendLine(a.Freedom == 0 ? "  Nothing is free to move." : $"  {char.ToUpperInvariant(AssemblyValue.Degrees(a.Freedom)[0])}{AssemblyValue.Degrees(a.Freedom)[1..]}: {a.FreeWords(settings.Show)}.");
                }

                Held(a);
                text.AppendLine(CultureInfo.InvariantCulture, $"  Parts that overlap: {a.ClashesSaid}{(a.Overlaps.Count == 0 ? "" : $": {string.Join("; ", a.Overlaps.Take(20).Select(p => a.Said(p, settings.Length)))}{(a.Overlaps.Count > 20 ? $"; and {a.Overlaps.Count - 20} more" : "")}")}. Gaps between them aren't measured here: fit_check does that.");
                text.AppendLine("  A STEP, a 3MF and a glTF export keep its parts; nothing that works on a solid takes it.");
                break;
            }

            case BillValue bill:
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a {bill.Summary}. As its CSV has it (export it as csv):");
                text.AppendLine(bill.Csv(settings.Length).Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd());
                break;

            case PlacedValue placed:
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a part of an assembly, {(placed.From is { } from ? $"{from} " : "")}{Lies(placed)}. To change {(placed.Inner is null ? "its shape" : "what is in it")}, change {placed.From ?? "the shape it places"}: every part of that shape has it.");
                if (placed.Placed is AssemblyValue within)
                {
                    foreach (var (_, part, _) in within.Every)
                    {
                        text.AppendLine(CultureInfo.InvariantCulture, $"  {part.Name}: {part.ShapeName ?? "a shape"}{Fills(part.Placed)}, {part.Colour}.");
                    }

                    Held(within);
                }

                break;

            case JointFrameValue frame:
            {
                var (part, there) = (frame.Frame, frame.Shown);
                string P(Kerf.Geometry.Point3D p) => $"({L(p.X)}, {L(p.Y)}, {L(p.Z)}) {settings.Length.Key}";
                static string D(Kerf.Geometry.Direction3D d) => $"({F(Math.Round(d.X, 6) + 0.0)}, {F(Math.Round(d.Y, 6) + 0.0)}, {F(Math.Round(d.Z, 6) + 0.0)})";
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a joint's frame on {frame.PartName}. In {frame.PartName} as that is drawn: at {P(part.Origin)}, pointing along {D(part.ZDirection)}, its X along {D(part.XDirection)}. " +
                                $"Where {frame.PartName} is: at {P(there.Origin)}, pointing along {D(there.ZDirection)}, its X along {D(there.XDirection)}.");
                break;
            }

            case JointValue joint:
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a {Joined(joint)}{(joint.Places is { } puts ? $" It puts {puts} in its place." : "")}");
                break;

            case CurveValue o:
            {
                var (start, end) = (o.Start, o.End);
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a curve of {o.Segments.Count} segment{(o.Segments.Count == 1 ? "" : "s")}, {L(o.Length)} {key} long, from ({L(start.X)}, {L(start.Y)}, {L(start.Z)}) to ({L(end.X)}, {L(end.Y)}, {L(end.Z)}) {key}; {(o.Closed ? "closed" : "open")}.");
                Found(o.Figures);
                break;
            }

            case var v:
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: {Result(v)}");
                if (v is ErrorValue e)
                {
                    Explained(text, e.Try, e.Where, e.Detail, e.DetailCountsGiven, all: true);
                    TryingAgain(text, e);
                }

                break;
        }

        foreach (var warning in value?.Warnings ?? [])
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{(warning.Note ? "NOTE" : warning.Grave ? "WARNING, AS SERIOUS AS AN ERROR," : "WARNING")} {NodeText.Counted(warning.Message, warning.Count)} ({warning.Code})");
            Explained(text, warning.Try, warning.Where, warning.Detail, false, all: true);
        }

        return text.ToString();

        // The parts of the assemblies in one, by their whole names, which is how a joint's frame out here reaches them (C36).
        void Inside(AssemblyValue a)
        {
            foreach (var leaf in a.Every.Where(l => l.Way.Count > 1))
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  {leaf.Part.Name}: {leaf.Part.ShapeName ?? "a shape"}{Fills(leaf.Part.Placed)}, {leaf.Part.Colour}.");
            }
        }

        void Held(AssemblyValue a)
        {
            if (a.HeldInside.Count > 0)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  Free inside the assemblies in it, and held here where it is shown: {a.HeldWords(settings.Show)}.");
            }
        }
    }

    // A joint, its values and what is free: "revolute joint, lid to base; Angle 30°."
    private string Joined(JointValue joint)
    {
        string Limits(JointFigure f) => (f.Least, f.Most) switch
        {
            (null, null) => "",
            ({ } least, null) => $" (at least {Of(least, f)})",
            (null, { } most) => $" (at most {Of(most, f)})",
            ({ } least, { } most) => $" ({Of(least, f)} to {Of(most, f)})",
        };
        string Of(double figure, JointFigure f) => Graph.Settings.Show((f with { Figure = figure }).Value);
        return string.Join("; ", new[] { $"{joint.Type} joint, {joint.Move.PartName} to {joint.Against.PartName}" }
            .Concat(joint.Figures.Select(f => $"{f.Name} {(f.Free ? $"free, shown at {Of(f.Figure, f)}" : Of(f.Figure, f))}{Limits(f)}"))) + ".";
    }

    // Where a placed part is: how it is put there, and the box it fills.
    private string Lies(PlacedValue placed)
    {
        var length = Graph.Settings.Length;
        string L(double mm) => F(length.FromValue(mm));
        var put = placed.ByJoints ? $"put by {placed.By ?? "its joints"} with its origin at ({L(placed.Place.Frame.Origin.X)}, {L(placed.Place.Frame.Origin.Y)}, {L(placed.Place.Frame.Origin.Z)}) {length.Key}"
            : placed.AsDrawn ? "where it was drawn"
            : (placed.Angle == 0 ? "" : $"turned {F(placed.Angle)}° about {Planes.Describe(placed.Axis.Axis, length)}, then ") + $"offset ({L(placed.Offset.X)}, {L(placed.Offset.Y)}, {L(placed.Offset.Z)}) {length.Key}";
        return put + Fills(placed);
    }

    // The box a placed part fills, after a comma.
    private string Fills(PlacedValue placed)
    {
        var length = Graph.Settings.Length;
        string L(double mm) => F(Math.Round(length.FromValue(mm), 6) + 0.0); // never "-0", which a turned part's box comes to by a hair
        return (placed.Placed is MeshValue mesh ? Between((mesh.Mesh.Box.Min, mesh.Mesh.Box.Max))
            : (placed.Placed is AssemblyValue assembly ? assembly.Box : Boxes.Of(placed.Shown)) is var boxed && boxed.TryGet(out var b) ? Between((b.Minimum, b.Maximum)) : $", where it lies unknown ({InWords.In(boxed.Said, Unit)})");

        string Between((Kerf.Geometry.Point3D Min, Kerf.Geometry.Point3D Max) box) =>
            $", from ({L(box.Min.X)}, {L(box.Min.Y)}, {L(box.Min.Z)}) to ({L(box.Max.X)}, {L(box.Max.Y)}, {L(box.Max.Z)}) {length.Key}";
    }

    // What Kerf warned in measuring a result outside its node (its volume's, kept with the figure; its box's or area's), as
    // WARNING lines: none already among the node's own warnings, each once, in Swarf's words with Kerf's code and words.
    private void Measured(StringBuilder text, IReadOnlyList<Kerf.Diagnostic> warnings, Value? value, string noun = "measurement of its result")
    {
        foreach (var said in KerfWarnings.Said(warnings, "measure", noun, already: value?.Warnings))
        {
            var warning = said.In(Unit);
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING {warning.Message} ({warning.Code})");
            Explained(text, warning.Try, warning.Where, warning.Detail, false, all: true);
        }
    }

    /// <summary>
    /// Under an error or warning, for an assistant to act on (D17): what to try, every place it concerns (or the first
    /// few), and Kerf's own words, marked as Kerf's.
    /// </summary>
    private static void Explained(StringBuilder text, string? tryThis, IReadOnlyList<Place> where, string? detail, bool countsGiven, bool all)
    {
        if (tryThis is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  Try: {tryThis}");
        }

        if (where.Count > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {NodeText.WhereLabel(where)}: {(all ? string.Join("; ", where.Select(p => p.Description)) : NodeText.Places(where))}.");
        }

        if (!string.IsNullOrWhiteSpace(detail))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {NodeText.DetailLabel(countsGiven)}: {detail}");
        }
    }

    // How to try the same again where the time ran out (C12), by what a reader of this reply can do: the app's Try again
    // is a button under the error, which neither an assistant nor the command line has.
    private void TryingAgain(StringBuilder text, Value? value)
    {
        if (value is ErrorValue { RanOutOfTime: true })
        {
            text.AppendLine(workspace.Afresh
                ? "  To try the same again: ask again, as a file is worked out afresh each time."
                : "  To try the same again: set one of its inputs in use to something else, then back (two edits); or ask the maker to choose Try again under the error, in the inspector.");
        }
    }

    private static string F(double x) => NumberValue.Format(Math.Round(x, 4));

    // ----- Checking

    /// <summary>
    /// Every problem in the graph (and its functions' previews), counted as the app's problems list counts them
    /// (Problems.Of): each failure once, at its root, naming the node, with its code, what to try, where and Kerf's own
    /// words (D17), and under it what waits on it: the nodes not run until it's fixed, and those (a loop, an if, a group, a
    /// function's call) that failed only because it did, with their own messages; then each warning, once for each warning
    /// as the list counts them. Or that there are none; then the graph's result.
    /// </summary>
    public async Task<string> Check(CancellationToken cancellationToken = default)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var text = new StringBuilder();
        var s = workspace.State;
        string Named(NodeId id) => s.Graph.Find(id) is { } found ? $"{Addresses.Of(Graph, id)}{(found.Node.Name is { } n ? $" ({n})" : "")}" : id.ToString();
        foreach (var problem in Problems.Of(s).Items)
        {
            // A note (C14: not checked yet; or a BREP's unit, say), never a warning or an error, and folded where there are several.
            if (problem.Kind == ProblemKind.Note)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"NOTE at {Named(problem.Node)}: {problem.Message} ({problem.Code})");
                continue;
            }

            if (problem.Kind == ProblemKind.Warning)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"{(problem.Grave ? "WARNING, AS SERIOUS AS AN ERROR," : "WARNING")} at {Named(problem.Node)}: {NodeText.Counted(problem.Message, problem.Count)} ({problem.Code})");
                Explained(text, problem.Try, problem.Where, problem.Detail, false, all: false);
                // A warning that travels with what is made from where it was raised (C24): said once, with what carries it.
                if (problem.Waiting.Count > 0)
                {
                    text.AppendLine(CultureInfo.InvariantCulture, $"  Carried by what is made with it: {string.Join(", ", problem.Waiting.Select(Named))}.");
                }

                continue;
            }

            text.AppendLine(CultureInfo.InvariantCulture, $"ERROR at {Named(problem.Node)}: {problem.Message} ({problem.Code})");
            Explained(text, problem.Try, problem.Where, problem.Detail, problem.DetailCountsGiven, all: false);
            TryingAgain(text, s.ResultOf(problem.Node));
            // What waits on it: reachable from here, and not counted again.
            var notRun = problem.Waiting.Where(id => s.ResultOf(id) is ErrorValue { IsNotRun: true }).ToList();
            var failedToo = problem.Waiting.Where(id => s.ResultOf(id) is ErrorValue { IsNotRun: false }).ToList();
            if (failedToo.Count > 0)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"  Failed only because of it: {string.Join("; ", failedToo.Select(id => $"{Named(id)}: {((ErrorValue)s.ResultOf(id)!).Message}"))}");
            }

            if (notRun.Count > 0)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  Not run until it's fixed: {string.Join(", ", notRun.Select(Named))}.");
            }
        }

        text.Append(Summary());
        // The model's volume, as the summary gives it (its end, as the view shows it and an export takes it), with what Kerf
        // warned in measuring it (kept with the figure, though no node need have said it: a Move after a shell): taken here,
        // outside any node, and said after it.
        if (ModelTaken.Of(s) is { } last && OffValue.Shown(s.ResultOf(last.Id)) is PartValue result)
        {
            using (Kerf.Cancellation.Use(cancellationToken))
            {
                Measured(text, KerfWarnings.Taken(() => Volumes.Of(result.Part)).Warnings, result,
                         ModelTaken.Said(s, last.Id) is null ? "volume of the graph's result" : "volume of the model");
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// The print checks (PrintChecks): whether what an export would write fits the printer's bed, its overhangs and its
    /// thin walls, the way up the document says it prints, against the maker's printer's figures (their preferences, as
    /// the app has them; Swarf's where there are none, said). Each finding with its code, figures and faces, what was left
    /// out and why, and what the checks don't cover. Given <paramref name="face"/> (a face of the model by number,
    /// from 0, as export's <c>--face</c> takes one; or <c>as-drawn</c>) or <paramref name="turnExports"/>, the document's
    /// print orientation is set first: one edit, undoable. The face is kept as a selector of the part, as a pick's is.
    /// </summary>
    public async Task<string> PrintCheck(string? face = null, string? turnExports = null, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        if (face is not null)
        {
            var t = face.Trim().ToLowerInvariant();
            if (t is "as-drawn" or "as drawn")
            {
                Edit(st => Commands.SetPrint(st, st.Graph.Settings.Print with { Face = null }));
            }
            else if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && PrintFace.Printed(workspace.State) is var (_, printed))
            {
                var put = PrintFace.PutOnBed(workspace.State, printed, number);
                if (put.Refusal is { } refused)
                {
                    throw new AssistException(InWords.In(refused, Unit));
                }

                Edit(_ => put);
            }
            else
            {
                throw new AssistException($"face is a face of the model by number, from 0, or as-drawn, not \"{face}\".");
            }

            await Settled(cancellationToken).ConfigureAwait(false);
        }

        if (turnExports is not null)
        {
            var turn = turnExports.Trim().ToLowerInvariant() switch
            {
                "yes" or "true" or "on" => true,
                "no" or "false" or "off" => false,
                _ => throw new AssistException($"turn-exports is yes or no, not \"{turnExports}\"."),
            };
            Edit(st => Commands.SetPrint(st, st.Graph.Settings.Print with { TurnExports = turn }));
            await Settled(cancellationToken).ConfigureAwait(false);
        }

        var s = OfTheGraph(workspace.State);
        try
        {
            var report = PrintChecks.Run(s, Printer.Load(workspace.Makers), cancellationToken: cancellationToken);
            return PrintChecks.Text(report.In(Unit), id => $"{Addresses.Of(Graph, id)}{(Graph.Find(id)?.Node.Name is { } n ? $" ({n})" : "")}");
        }
        catch (ShapeExportException e)
        {
            throw new AssistException($"{e.In(Unit).Said} ({e.Code})");
        }
        catch (PrintCheckException e)
        {
            throw new AssistException($"{e.Said} ({e.Code})");
        }
    }

    /// <summary>How long a close check may take before it is given up, and said to be.</summary>
    private static readonly TimeSpan LongestCheck = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How sure a node's figures are, once Kerf has checked its shapes closely (<see cref="CloseChecks"/>): what "How sure?" says in the app after Check
    /// closely. Given up after two minutes, and then said not to have finished, with what was known before.
    /// </summary>
    public async Task<string> HowSure(string node, CancellationToken cancellationToken = default) => (await SureOf(node, cancellationToken).ConfigureAwait(false)).Said;

    /// <summary>What <see cref="HowSure"/> says, and how the check came out, for a script to go by (<c>swarf how-sure</c>'s exit code).</summary>
    public async Task<(string Said, CheckedAs Came)> SureOf(string node, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        var id = Addresses.Find(Graph, node);
        var s = workspace.State;
        var name = Telling.Name(Graph, id);
        switch (OffValue.Shown(s.ResultOf(id)))
        {
            case ErrorValue:
                return ($"{name} has no figures to be sure of: it failed. check says why.", CheckedAs.NotFinished);
            case null when s.ResultOf(id) is not OffValue:
                return ($"{name} has no figures to be sure of yet: it isn't worked out.", CheckedAs.NotFinished);
        }

        var figured = Sure.Figured(s, id);
        if (figured.IsNothing)
        {
            return ($"{name} has no solid, sketch, surface or curve to check: it gives no shape.", CheckedAs.Answered);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LongestCheck);
        var unfinished = "";
        try
        {
            await Task.Run(() =>
            {
                foreach (var shape in figured.Shapes)
                {
                    CloseChecks.Check(shape, limit.Token);
                }
            }, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            unfinished = $"Not finished: the close check was given up after {LongestCheck.TotalMinutes:0} minutes, so this is what Kerf said as it made the shape. ";
        }

        var sure = Sure.Of(s, id)!;
        // A fault found counts before a check that didn't finish: what is wrong is known already.
        return ($"{name}: {unfinished}{Sure.Said(s, id)}",
                sure.Wrong.Count > 0 ? CheckedAs.Wrong : unfinished.Length > 0 || sure.Failed is not null ? CheckedAs.NotFinished : CheckedAs.Answered);
    }

    /// <summary>
    /// Check fit (FitChecks): whether the bodies of what an export would write (a list's items, a part of several solids)
    /// overlap, touch or come closer than the least gap the maker wants between parts printed together (their preference, as
    /// the app has it; Swarf's 0.2 mm where there is none, said). Each pair with its code and figures, from Kerf's exact
    /// solids: an overlap's volume and box, a gap's least distance and its two nearest points; a thread's or a nut trap's own
    /// fit said as such. <paramref name="bodies"/>, where given, names the bodies to check (by name or number from 1, comma
    /// between): two or more, the pairs among them; one, it with every other. <paramref name="gap"/>, where given, is the least
    /// gap for this check only. Reads only: nothing changes.
    /// </summary>
    public async Task<string> FitCheck(string? bodies = null, string? gap = null, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        var printer = Printer.Load(workspace.Makers);
        var (least, chosen) = (printer.Gap, printer.GapChosen);
        if (gap is not null)
        {
            var t = gap.Trim();
            var figure = t.TrimEnd([.. "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"]);
            // Millimetres where no unit is given, whatever the document's, as the tool says; or any unit of length, given.
            var typed = figure.Length == t.Length ? NumberUnit.Millimetre : NumberUnit.Typed(t[figure.Length..]);
            if (typed is not { Dimension: Dimension.Length } || !double.TryParse(figure.TrimEnd(), NumberStyles.Float, CultureInfo.InvariantCulture, out least))
            {
                throw new AssistException(Unit == NumberUnit.Millimetre ? InWords.Plain(InWords.Fixed($"gap is a length in millimetres from 0 to 5, such as 0.2 mm, not \"{gap}\"."))
                    : $"gap is a length with its unit, {InWords.In(InWords.Fixed($"from 0 to {Printer.MostGapSaid} mm, such as 0.2 mm"), Unit)}, not \"{gap}\".");
            }

            // Read, but outside the limits: said so, its figure and its limits in one unit, so it never seems to be the unit refused.
            if (Printer.GapProblem(least = typed.ToValue(least)) is { } outside)
            {
                throw new AssistException($"gap can't be \"{gap}\": {InWords.In(outside, Unit)}.");
            }

            chosen = true;
        }

        var only = bodies?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        try
        {
            var report = FitChecks.Run(OfTheGraph(workspace.State), least, only: only, cancellationToken: cancellationToken, gapChosen: chosen);
            var text = FitChecks.Text(report.In(Unit), id => $"{Addresses.Of(Graph, id)}{(Graph.Find(id)?.Node.Name is { } n ? $" ({n})" : "")}");
            // Of the solids the pairs were measured on, as the panel says it when asked.
            if (report.Pairs.Count > 0 && Sure.Said(workspace.State, report.Node) is { } sure)
            {
                text = $"{text.TrimEnd()}{Environment.NewLine}How sure the solids are that this was measured on: {sure}";
            }

            return printer.ProblemIn(Unit) is { } problem ? $"WARNING {problem} (swarf.print-preferences){Environment.NewLine}{text}" : text;
        }
        catch (ShapeExportException e)
        {
            throw new AssistException($"{e.In(Unit).Said} ({e.Code})");
        }
        catch (FitCheckException e)
        {
            throw new AssistException($"{e.Said} ({e.Code})");
        }
    }

    /// <summary>
    /// A state as the assistants' checks take it: of the graph alone, nothing selected or picked, as an export of theirs is
    /// (C27), so the print checks and Check fit take the model, its end as the view shows it, never the maker's selection
    /// (which, where the format can't take it, an export refuses: the owner's ruling of 6 December 2026). What the maker hid
    /// is kept: what is checked is what Swarf's own export would write.
    /// </summary>
    private static AppState OfTheGraph(AppState s) => s with { Selected = null, Picked = new HashSet<Scene.ElementRef>() };

    /// <summary>How many errors and warnings, counted as the problems list and check count them; the graph's result; and
    /// the nodes marked as an assistant's.</summary>
    private string Summary()
    {
        var problems = Problems.Of(workspace.State);
        var (errors, warnings) = (problems.Errors, problems.Warnings);
        var marked = Marks.Marked(Graph).Count;
        // The graph's result passes over the nodes that are off, as the model does (D2, "Suppress"). The model, as an export
        // takes it with nothing selected, is its end, as the view shows it: where that isn't the graph's result, it is said
        // too, which node it is, with its code (the owner's ruling of 6 December 2026, C17).
        var last = GraphResult.Of(workspace.State);
        var model = ModelTaken.Of(workspace.State);
        var taken = model is null ? null : ModelTaken.Said(workspace.State, model.Id);
        var result = (last is null ? "" : $" The graph's result ({Addresses.Of(Graph, last.Id)}) is {Result(workspace.State.ResultOf(last.Id))}.") +
                     (model is null || taken is null ? "" : $" The model ({Addresses.Of(Graph, model.Id)}) is {Result(workspace.State.ResultOf(model.Id))}. {taken.Message} ({taken.Code})");
        var grave = problems.Grave;
        var status = errors == 0 && warnings == 0 ? "No errors or warnings."
            : $"{errors} error{(errors == 1 ? "" : "s")}, {warnings} warning{(warnings == 1 ? "" : "s")}" +
              (grave == 0 ? "." : grave == warnings ? $" ({(grave == 1 ? "it is" : "each is")} as serious as an error)." : $" ({grave} as serious as an error).");
        // What is suppressed is never a problem, and always said: a model with steps off isn't the whole of it.
        var off = problems.Suppressed.Count == 0 ? ""
            : $" SUPPRESSED {string.Join(", ", problems.Suppressed.Select(id => $"{Addresses.Of(Graph, id)}{(Graph.Find(id)?.Node.Name is { } n ? $" ({n})" : "")}"))}" +
              (problems.OffWith.Count == 0 ? "." : $"; {problems.OffWith.Count} node{(problems.OffWith.Count == 1 ? " is" : "s are")} off with {(problems.Suppressed.Count == 1 ? "it" : "them")}: " +
                  $"{string.Join(", ", problems.OffWith.Select(id => Addresses.Of(Graph, id)))}.") +
              (problems.Suppressed.Count == 1 ? " The model is worked out without it; `suppress NODE off` switches it back on."
                  : " The model is worked out without them; `suppress NODE off` switches one back on.");
        // Notes, never counted as warnings. What was remembered as a call or a pass was made and not yet looked at (C14) is
        // looked at and remembered; any other (a BREP's unit, a glTF's colours) asks nothing, and check says it in full.
        string At(IEnumerable<Problem> those) => string.Join("; ", those.Select(p => p.Node).Distinct().Take(6).Select(id => $"{Addresses.Of(Graph, id)}{(Graph.Find(id)?.Node.Name is { } nn ? $" ({nn})" : "")}"));
        var noted = problems.Items.Where(p => p.Kind == ProblemKind.Note).ToList();
        var unchecked_ = noted.Where(p => (p.OwnCode ?? p.Code) == BuiltIn.SelectionNotChecked).ToList();
        var others = noted.Except(unchecked_).ToList();
        var notes = (unchecked_.Count == 0 ? "" : $" NOTES {unchecked_.Count}: not checked yet ({At(unchecked_)}); look, then `remember` there.") +
                    (others.Count == 0 ? "" : $" NOTES {others.Count}: nothing wrong, said for you to know ({At(others)}); `check` says {(others.Count == 1 ? "it" : "them")}.");
        return $"{status}{notes}{result}{off}{(marked > 0 ? $" {marked} node{(marked == 1 ? " is marked as yours until the maker looks it over." : "s are marked as yours until the maker looks them over.")}" : "")}\n";
    }

    // ----- Editing

    /// <summary>
    /// Adds a node of an operation (by id, such as part.box, or name, such as Box; or a function's name): after a node,
    /// into a block (<c>6.body</c>) or a function's body (<c>hole:</c>), or at the end of the graph. Arguments by
    /// parameter name, as text (<see cref="ArgumentText"/>); parameters not given are filled in as a maker's new node is
    /// (D2 of docs/format-4.md). With its inputs set, the node takes its base's place for everything below it, and the
    /// reply lists every input that now uses it.
    /// </summary>
    public async Task<string> Add(string operation, IReadOnlyDictionary<string, string>? arguments = null, string? after = null, string? into = null,
                                  string? name = null, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        // A starter sketch by its name (docs/sketch-nodes.md, part 3): a sketch holding the shape, its sizes from the arguments.
        string? drawing = null;
        if (Starter(operation) is { } starter)
        {
            drawing = StarterDrawing(Graph, starter, arguments);
            (operation, arguments) = (Flow.Sketch, null);
        }

        var op = FindOperation(operation);
        NodeId? added = null;
        var before = Graph;

        // A sketch's drawing, given whole in its text form, becomes its geometry and constraint nodes (docs/sketch-nodes.md).
        if (op.Id == Flow.Sketch && arguments?.FirstOrDefault(a => string.Equals(a.Key, "drawing", StringComparison.OrdinalIgnoreCase)) is { Key: not null } given)
        {
            drawing = given.Value.Trim() is ['"', .. var inside, '"'] ? inside : given.Value.Trim();
            arguments = arguments.Where(a => a.Key != given.Key).ToDictionary(a => a.Key, a => a.Value);
        }

        Edit(s =>
        {
            var notes = _notes.Count;
            try
            {
                return Made(s, atEnd: false);
            }
            catch (AssistException) when (into is null && after is null && s.Graph.Nodes is [.., var last] && last.Operation != Flow.Assembly)
            {
                // With no place said it goes above an assembly that is the model (WorksOn). Where it is to use something made after that, it goes at the end.
                _notes.RemoveRange(notes, _notes.Count - notes);
                try
                {
                    return Made(s, atEnd: true);
                }
                catch (AssistException)
                {
                    // Not for its place, then: what was wrong first is what is said.
                }

                throw;
            }
        });

        AppState Made(AppState s, bool atEnd)
        {
            AppState a;
            if (into is { } block)
            {
                if (block.EndsWith(':'))
                {
                    var function = Addresses.FunctionNamed(s.Graph, block.TrimEnd(':')) ??
                                   throw new AssistException($"There is no function \"{block.TrimEnd(':')}\".");
                    a = Commands.AddNode(s with { Editing = function.Id, Selected = null }, Registry, op.Id, settle: false, given: Given);
                }
                else
                {
                    var (owner, blockName) = Addresses.FindBlock(s.Graph, block);
                    a = Commands.AddInto(s, Registry, op.Id, owner, blockName, settle: false);
                }
            }
            else if (after is { } a1)
            {
                // After a node in a function's body, that body is what is being edited: the new node goes there, and is
                // the one selected afterwards (with the graph being edited, the selection would fall back to its last node).
                var at = Addresses.Find(s.Graph, a1);
                a = Commands.AddNode(s with { Selected = at, Editing = Tree.FunctionOf(s.Graph, at)?.Id }, Registry, op.Id, settle: false, given: Given, after: true);
            }
            else
            {
                a = Commands.AddNode(s with { Selected = atEnd ? s.Graph.Nodes[^1].Id : null, Editing = null }, Registry, op.Id, settle: false, given: Given, after: atEnd);
            }

            // Never on to another node where the add didn't happen (the net under every edit refused it, or there was
            // nowhere to put it): the call says why, and nothing is changed.
            if (ReferenceEquals(a.Graph, s.Graph) || a.Selected is not { } made || s.Graph.Find(made) is not null)
            {
                throw new AssistException(a.Refusal ?? $"Nothing was added: Swarf couldn't add {operation} there.");
            }

            added = made;
            if (drawing is not null)
            {
                a = SetDrawing(a, added.Value, drawing);
            }

            a = SetAll(a, added.Value, op, arguments);
            if (op.Id == Flow.Joint && !Given("ways"))
            {
                a = Commands.WaysAsPicked(a, added.Value); // as the app has it from two picks: two holes the same way, never one part turned over
            }

            // The target (or a hole's solid) follows the faces or sketch the assistant gave, not the ones a new node guessed.
            a = Commands.Retarget(a, Registry, added.Value, Given);
            if (name is not null)
            {
                a = Rename(a, added.Value, name);
            }

            // With its inputs as the assistant gave them, the node takes its base's place for everything below it (D2,
            // rule 3): last, so it is the base given that is followed, not the one a new node would have guessed.
            a = Commands.TakePlace(a, Registry, added.Value);
            return a with { Editing = s.Editing, Selection = s.Selection };
        }

        // A node named along the way, so that a row can name it (C7), is said: the new node's own guesses (a Cut's
        // target, two nodes up) and the nodes it took the place of name nodes as well as the references given.
        foreach (var node in Tree.AllNodes(Graph).Where(n => n.Id != added && n.Name is not null && before.Find(n.Id) is { Node.Name: null }))
        {
            if (!_notes.Any(note => note.Contains($" was named {node.Name},", StringComparison.Ordinal)))
            {
                var by = new Dependencies(Graph).Uses(added!.Value).Contains(node.Id) ? $"so {Addresses.Of(Graph, added.Value)} can refer to it" : "as a node that isn't next to it now uses it";
                _notes.Add($"Note: node {Addresses.Of(Graph, node.Id)} was named {node.Name}, {by}.");
            }
        }

        return await Report("Added", added!.Value, cancellationToken).ConfigureAwait(false);

        bool Given(string parameter) => arguments?.Keys.Any(k => string.Equals(k, parameter, StringComparison.OrdinalIgnoreCase)) == true;
    }

    /// <summary>
    /// Imports a file the caller names (D19 of docs/format-4.md), as the app's Import does: STEP and BREP as solids, STL, 3MF and glTF as a mesh,
    /// SVG or DXF as a sketch, by its kind; the node after <paramref name="after"/> or at the end, named after the file, one
    /// undo step. Only that file is read, by the rules every import reads by (<see cref="ImportFiles.ReadAt"/>: an ordinary
    /// file of a kind Swarf imports, within its size), and nothing it names is followed. Kept in the document up to
    /// <see cref="Importing.EmbedUpTo"/>, by path beyond, unless <paramref name="embed"/> says which. An STL's unit is
    /// <paramref name="units"/> where given (mm, cm, m or in, by key or name); no one can be asked here, so without it the
    /// mesh is read as millimetres and the reply says the warning (C28), never a guess from its size.
    /// </summary>
    public async Task<string> Import(string path, bool? embed = null, string? after = null, string? name = null, string? units = null,
                                     CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        var full = Path.GetFullPath(path);
        if (ImportFiles.OperationFor(full) is null)
        {
            throw new AssistException($"{full} isn't a kind of file Swarf imports ({ImportFiles.KindsSaid}); nothing was imported. (swarf.import-wrong-kind)");
        }

        // Refused before anything is read: a unit Swarf doesn't know, or one given for a file that says its own size.
        var unit = units is null ? null : MeshImport.UnitKey(units) ?? units;
        if (unit is not null && Importing.UnitsRefused(Path.GetFileName(full), unit) is { } wrongUnits)
        {
            throw new AssistException(wrongUnits);
        }

        var read = await Task.Run(() => ImportFiles.ReadAt(full, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (read.Bytes is not { } content)
        {
            throw new AssistException($"{read.Problem} Nothing was imported. (swarf.import-file-unreadable)");
        }

        // A file outside the document's folder isn't read when the document is opened again (C28): kept in the document
        // where the caller hasn't said, if it fits, so later commands have it; kept by path only where asked, and then the
        // reply says what later commands need.
        var outside = read.Real is { } real && workspace.Folder is { } folder && ImportFiles.RealPath(folder) is { } realFolder && !ImportFiles.IsInside(real, realFolder);
        string? keptNote = null;
        if (outside && embed is null && content.Length <= ImportFiles.MaxEmbedded)
        {
            embed = true;
            keptNote = "It is outside the document's folder, so it is kept in the document, which a later command reads without asking.";
        }
        else if (outside && embed is not true)
        {
            keptNote = "It is outside the document's folder: later commands read it only with --read-outside yes (the app asks once).";
        }

        FileValue file;
        try
        {
            file = Importing.Brought(Path.GetFileName(full), full, content.ToArray(), workspace.Folder, embed);
        }
        catch (ImportException e)
        {
            throw new AssistException($"{e.In(Unit).Said} Nothing was imported. ({e.Code})");
        }

        // A file that doesn't parse as its kind is never added, and nothing of it is kept (C28).
        if (await Task.Run(() => Importing.Unreadable(file, Registry, cancellationToken), cancellationToken).ConfigureAwait(false) is { } unread)
        {
            var problem = unread.In(Unit);
            throw new AssistException($"{problem.Message}{(problem.Try is { } t ? $" {t}" : "")} Nothing was imported. ({problem.Code})");
        }

        NodeId? added = null;
        Edit(s =>
        {
            var at = after is null ? null : (NodeId?)Addresses.Find(s.Graph, after);
            var a = Importing.Import(s with { Selected = at ?? (s.Graph.Nodes.Count > 0 ? s.Graph.Nodes[^1].Id : null), Editing = null }, Registry, file, unit);
            if (ReferenceEquals(a.Graph, s.Graph) || a.Selected is not { } made || s.Graph.Find(made) is not null)
            {
                throw new AssistException(a.Refusal ?? "Nothing was imported: Swarf couldn't add the node.");
            }

            added = made;
            if (name is not null)
            {
                a = Rename(a, made, name);
            }

            return a with { Editing = s.Editing, Selected = s.Selected };
        });

        var said = Importing.Said(file, Graph[added!.Value].Name is { } called ? $"{called} (node {Addresses.Of(Graph, added.Value)})" : $"node {Addresses.Of(Graph, added.Value)}") +
                   (keptNote is null ? "" : " " + keptNote);
        var report = await Report("Added", added.Value, cancellationToken).ConfigureAwait(false);
        // Every warning the import gives, with its code and what to try, as the export's notes are said: what was left
        // out, a unit assumed, a mesh's faults are each what the maker must hear.
        var result = workspace.State.ResultOf(added.Value);
        var warnings = result is ErrorValue failed
            ? $"\nERROR {failed.Message} ({failed.Code}){(failed.Try is { } et ? $"\n  Try: {et}" : "")}"
            : string.Concat((result?.Warnings ?? []).Select(w => $"\n{(w.Note ? "NOTE" : "WARNING")} {w.Message} ({w.Code}){(w.Try is { } t ? $"\n  Try: {t}" : "")}{(w.Detail is { } d ? $"\n  Kerf: {d}" : "")}"));
        return $"{said}\n{report.TrimEnd()}{warnings}";
    }

    /// <summary>Sets some of a node's arguments, as text; <c>default</c> (or nothing) takes the parameter's default.</summary>
    public async Task<string> Set(string node, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        var id = Addresses.Find(Graph, node);
        var op = Commands.OperationOf(Graph, Registry, Graph[id].Operation) ?? throw new AssistException($"Swarf doesn't know node {node}'s operation.");
        Edit(s => SetAll(s, id, op, arguments));
        return await Report("Changed", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Names a node (or clears its name, with nothing). Names are how nodes refer to each other.</summary>
    public async Task<string> Name(string node, string? name, CancellationToken cancellationToken = default)
    {
        var id = Addresses.Find(Graph, node);
        Edit(s => Rename(s, id, name), naming: id);
        return await Report("Named", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes a node, with its blocks, as the app does (D2 of docs/format-4.md) but without a question: its
    /// users are handed its base where it has one and the kind fits, and every other input that used it is left missing.
    /// The reply lists every input changed or left missing (Commands.DeleteNode).</summary>
    public async Task<string> Delete(string node, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        if (Several(node) is { } ids)
        {
            // Several at once (D2, "Several selected"): one step, what each hands on worked out for them all.
            var lines = string.Join(", ", ids.Select(i => Addresses.Of(Graph, i) + (Graph[i].Name is { } n ? $" ({n})" : "")));
            Edit(s => Commands.Delete(s, ids, Registry), mustChange: $"Nothing was deleted: Swarf couldn't delete {node}.");
            await workspace.Settle(cancellationToken).ConfigureAwait(false);
            return $"Deleted {ids.Count} nodes, in one step: {lines}\n{Changed()}{Summary()}";
        }

        var id = Addresses.Find(Graph, node);
        var said = Line(Graph[id]);
        Edit(s => Commands.DeleteNode(s, id, Registry));
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        return $"Deleted {said}\n{Changed()}{Summary()}";
    }

    /// <summary>Duplicates a node, with its blocks: a copy directly below it, its inner references pointing inside the
    /// copy and its references outwards kept (D2 of docs/format-4.md). Nothing uses the copy until an input is set to it.</summary>
    public async Task<string> Duplicate(string node, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        if (Several(node) is { } ids)
        {
            // Several at once: their copies together below the last, what they use of each other used among the copies.
            IReadOnlyList<NodeId> copies = [];
            Edit(s =>
            {
                var a = Commands.Duplicate(s with { Editing = Tree.FunctionOf(s.Graph, ids[0])?.Id }, Registry, ids);
                if (ReferenceEquals(a.Graph, s.Graph))
                {
                    throw new AssistException(a.Refusal ?? $"Nothing was duplicated: Swarf couldn't copy {node}.");
                }

                copies = a.SelectedInOrder;
                return a with { Editing = s.Editing, Selection = s.Selection };
            });
            var reports = new List<string>();
            foreach (var made in copies)
            {
                reports.Add(await Report("Duplicated, as", made, cancellationToken).ConfigureAwait(false));
            }

            return $"Duplicated {ids.Count} nodes together, in one step; what they used of each other, their copies use of each other.\n{string.Join("\n", reports)}";
        }

        var id = Addresses.Find(Graph, node);
        NodeId? copy = null;
        Edit(s =>
        {
            // In a function's body, that body is being edited, so the copy is the node selected afterwards.
            var a = Commands.Duplicate(s with { Editing = Tree.FunctionOf(s.Graph, id)?.Id }, Registry, id);
            if (ReferenceEquals(a.Graph, s.Graph))
            {
                throw new AssistException(a.Refusal ?? $"Nothing was duplicated: Swarf couldn't copy {node}.");
            }

            copy = a.Selected;
            return a with { Editing = s.Editing, Selection = s.Selection };
        });
        return await Report("Duplicated, as", copy!.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// What the last edit changed besides the node it was about (D19 of docs/format-4.md): every input that now uses
    /// something else, with what it was and is; every input left missing; what a block's owner now gives; and what
    /// nothing uses. Empty if it changed nothing else.
    /// </summary>
    private string Changed()
    {
        if (_said is not { } told)
        {
            return "";
        }

        var lines = new List<string>();
        string Named(NodeId id) => $"{Addresses.Of(Graph, id)}{(Graph.Find(id)?.Node.Name is { } n ? $" ({n})" : "")}";
        // As the app's messages word it: a reference to an if or a loop from inside it is what that means there.
        string Written(InputChange c, Argument? a) => a is null ? "nothing" : Telling.Argument(Graph, Registry, c.Node, a, nameBefore: true);
        var changes = told.Changes.Where(c => Graph.Find(c.Node) is not null).ToList();
        if (changes.Count > 0)
        {
            // After an add, what each was and is; after a delete, what each was is the node deleted, which has gone.
            lines.Add(told.Node is not null
                ? $"Now using something different ({Telling.Count(changes.Count, "input")}): " +
                  $"{string.Join("; ", changes.Select(c => $"{Named(c.Node)}'s {c.Parameter} was {Written(c, c.Was)}, is {Written(c, c.Now)}"))}. Set back any you meant to keep."
                : $"Now using something different ({Telling.Count(changes.Count, "input")}), in place of {told.Deleted}: " +
                  $"{string.Join("; ", changes.Select(c => $"{Named(c.Node)}'s {c.Parameter} is {Written(c, c.Now)}"))}.");
        }

        var missing = told.Missing.Where(c => Graph.Find(c.Node) is not null).ToList();
        if (missing.Count > 0)
        {
            // What each was: as its missing input keeps it, or, where the input was taken away whole, the node deleted.
            string Was(InputChange c) => c.Now switch
            {
                Missing gone => $"was {gone.Was}",
                null => $"was {told.Deleted}",
                var now => $"is now {Written(c, now)}",
            };
            lines.Add($"Left missing ({Telling.Count(missing.Count, "input")}): " +
                      $"{string.Join("; ", missing.Select(c => $"{Named(c.Node)}'s {c.Parameter} {Was(c)}"))}. Each says what it needs: set it to something else.");
        }

        foreach (var owner in told.Owners)
        {
            if (Telling.Owner(Graph, owner, now: true) is { } said)
            {
                lines.Add(char.ToUpperInvariant(said[0]) + said[1..] + ".");
            }
        }

        // As the app says it: what the call left with a result nothing uses, and where a step just added is why.
        if (Telling.Unused(Graph, Registry, told, Named) is { } unused)
        {
            lines.Add(unused);
        }

        if (Telling.Parameters(Graph, told) is { } order)
        {
            lines.Add(order);
        }

        // As the app says it: a sketch this call stored afresh against the model as it now is.
        if (Telling.Afresh(Graph, told) is { } afresh)
        {
            lines.Add(afresh);
        }

        // As the app says it: after a rename, what still says the old name where it couldn't be followed and rewritten.
        if (Telling.Unfollowed(Graph, Registry, told) is { } unfollowed)
        {
            lines.Add(unfollowed);
        }

        return string.Concat(lines.Select(l => l + "\n"));
    }

    /// <summary>
    /// Moves a node, plainly (F4 of docs/format-4.md): up or down in its block, in (into the block shown above it) or out
    /// (after its block's owner). It never changes an input: what the node uses comes up with it and what uses it goes
    /// down with it, and the reply lists them. It moves the one node named, not the whole run it is in as the app's
    /// Alt+arrows and drag do (owner, 20 November 2026): an assistant names nodes, not what the list draws, and nothing
    /// moves for it that it didn't ask for or isn't told of. A move that would change what a node uses
    /// is refused, saying why; to change an input, set it. Where the move changes what a block's owner gives (a branch's
    /// last node, a list's items, a group's shape), the reply says so.
    /// </summary>
    public async Task<string> Move(string node, string how, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        // Several named, side by side in one block: moved together, as they are (D2, "Several selected"), in one step.
        var several = Several(node);
        if (several is { } named && !Moves.SideBySide(Graph, named))
        {
            throw new AssistException($"Those {named.Count} nodes aren't side by side in one block, so they can't be moved as one: move them one at a time, or name nodes side by side.");
        }

        var id = several is { } all ? all[^1] : Addresses.Find(Graph, node);
        IReadOnlyList<NodeId>? held = several;
        IReadOnlyList<NodeId> carried = [];
        var before = Graph;
        Edit(s =>
        {
            var outcome = how.ToLowerInvariant() switch
            {
                "up" => Moves.Step(s, id, -1, MoveMode.Carry, held),
                "down" => Moves.Step(s, id, 1, MoveMode.Carry, held),
                "in" => Moves.In(s, id, MoveMode.Carry, held),
                "out" => Moves.Out(s, id, MoveMode.Carry, held),
                _ => throw new AssistException($"Move up, down, in or out; not \"{how}\"."),
            };
            if (outcome.Refused is { } refused)
            {
                // Shift is the app's; an assistant changes an input by setting it. Copy and paste are the app's too: an
                // assistant duplicates.
                var shift = refused.IndexOf(" Hold Shift", StringComparison.Ordinal);
                var instead = refused.IndexOf(Moves.Instead, StringComparison.Ordinal);
                throw new AssistException(
                    shift >= 0 ? refused[..shift] + " A move never changes an input: to change one, set it."
                    : instead >= 0 ? refused[..instead] + " To have one inside, duplicate it and move the copy in; or first set what uses it to something else."
                    : refused);
            }

            carried = outcome.Carried;
            return outcome.State;
        }, mustChange: $"Node {node} can't move {how} from where it is.");

        string Called(NodeId c) => $"{Addresses.Of(Graph, c)}{(Graph.Find(c)?.Node.Name is { } n ? $" ({n})" : "")}";
        if (several is { } moved)
        {
            // Several: how many, and which, then what came along with them, never one of them as if it were all.
            await workspace.Settle(cancellationToken).ConfigureAwait(false);
            var along = carried.Where(c => !moved.Contains(c)).ToList();
            return $"Moved {moved.Count} nodes {how.ToLowerInvariant()}, together, in one step: {string.Join(", ", moved.Select(Called))}.\n" +
                   $"No input changed.{(along.Count > 0 ? $" Moved with them: {string.Join(", ", along.Select(Called))}." : "")}\n{Summary()}";
        }

        // What moved with it, beside it: what it uses (up) or what uses it (down), and what passed the other way.
        var with = carried.Count > 0 ? carried : Moved(before, Graph, id);
        var report = await Report("Moved", id, cancellationToken).ConfigureAwait(false);
        var lines = $"No input changed.{(with.Count > 0 ? $" Moved with it: {string.Join(", ", with.Select(c => $"{Addresses.Of(Graph, c)}{(Graph.Find(c)?.Node.Name is { } n ? $" ({n})" : "")}"))}." : "")}";
        var first = report.IndexOf('\n', StringComparison.Ordinal);
        return first < 0 ? $"{report}\n{lines}" : $"{report[..(first + 1)]}{lines}\n{report[(first + 1)..]}";
    }

    // The nodes beside a node in its block that kept their order relative to it but moved with it: within a block, a
    // carried step moves what it needs (or what needs it) along.
    private static IReadOnlyList<NodeId> Moved(Graph before, Graph after, NodeId id)
    {
        if (before.Find(id) is not { } was || after.Find(id) is not { } now || was.Nodes.Count != now.Nodes.Count)
        {
            return [];
        }

        var by = Math.Sign(now.Index - was.Index);
        var old = was.Nodes.Select((n, i) => (n.Id, i)).ToDictionary(e => e.Id, e => e.i);
        return [.. now.Nodes.Select((n, i) => (n.Id, i))
            .Where(e => e.Id != id && old.TryGetValue(e.Id, out var k) && k != e.i && Math.Sign(e.i - k) == by)
            .Select(e => e.Id)];
    }

    /// <summary>
    /// Suppresses a node, or switches it back on (D2 of docs/format-4.md, "Suppress"): the model is then worked out without
    /// it, as a delete would leave it, every value it has kept. What a delete would leave with nothing is off with it,
    /// and the reply says which. A sketch's own geometry, constraints and dimensions can't be: suppress the sketch.
    /// </summary>
    public async Task<string> Suppress(string node, bool on, CancellationToken cancellationToken = default)
    {
        if (Several(node) is { } ids)
        {
            // Several at once, one step: refused whole, saying why, where any can't be; said where all are so already.
            Edit(s => Commands.Suppress(s, ids, on));
            await workspace.Settle(cancellationToken).ConfigureAwait(false);
            var reports = new List<string>();
            foreach (var each in ids)
            {
                reports.Add(await Report(on ? "Suppressed:" : "Switched back on:", each, cancellationToken).ConfigureAwait(false));
            }

            return $"{(on ? "Suppressed" : "Switched back on")} {ids.Count} nodes, in one step.\n{string.Join("\n", reports)}";
        }

        var id = Addresses.Find(Graph, node);
        if (HandingOn.WhyNot(Graph, id) is { } why)
        {
            throw new AssistException(why);
        }

        if (Graph[id].Suppressed == on)
        {
            return await Report(on ? "Already suppressed:" : "Already on:", id, cancellationToken).ConfigureAwait(false);
        }

        Edit(s => Commands.Suppress(s, id, on));
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var with = Suppressing.OffWith(Graph).Where(n => workspace.State.ResultOf(n) is OffValue o && o.Root == id).ToList();
        var said = on
            ? with.Count == 0 ? "Suppressed:" : $"Suppressed, and {with.Count} node{(with.Count == 1 ? " is" : "s are")} off with it ({string.Join(", ", with.Select(n => Addresses.Of(Graph, n)))}):"
            : "Switched back on:";
        return await Report(said, id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Edits a part in place (C8, the owner's ruling of 24 November 2026): a List's item that works on an earlier item's
    /// part (<c>swarf.part-again</c>) takes that part's slot and name, so the List holds the part once, as changed; the part
    /// as first given moves out just before the List, and every reference keeps reaching what it reached. One step.
    /// </summary>
    public async Task<string> EditInPlace(string node, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        var id = Addresses.Find(Graph, node);
        Edit(s => Commands.EditInPlace(s, Registry, id));
        var said = _said?.Said ?? "Edited in place.";
        return await Report($"{said}\nNow:", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps a List's item that works on an earlier item's part as a copy (on true), so it isn't warned of
    /// (<c>swarf.part-again</c>), or stops keeping it so (on false). Changes nothing the model makes. One step.
    /// </summary>
    public async Task<string> KeepAsCopy(string node, bool on, CancellationToken cancellationToken = default)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        var id = Addresses.Find(Graph, node);
        Edit(s => Commands.KeepAsCopy(s, Registry, id, on));
        return await Report(on ? "Kept as a copy:" : "No longer kept as a copy:", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Several nodes named at once, by names or places separated by commas ("a, b, c"; "3, 4, 5"), in their block's order;
    /// null where one node is named (a name with a comma in it is one node, where the graph has it). Siblings only, as the
    /// app selects them: refused, saying why, where they aren't, or one is named twice.
    /// </summary>
    private IReadOnlyList<NodeId>? Several(string node)
    {
        if (!node.Contains(',', StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            Addresses.Find(Graph, node);
            return null; // a node of that very name
        }
        catch (AssistException)
        {
        }

        var ids = node.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => Addresses.Find(Graph, n)).ToList();
        if (ids.Distinct().Count() != ids.Count)
        {
            throw new AssistException("A node is named twice there: name each once.");
        }

        if (ids.Select(i => State.Selecting.LevelOf(Graph, i)).Distinct().Count() > 1)
        {
            throw new AssistException("Those nodes aren't in one block: several are deleted, duplicated, suppressed or moved together only as siblings, side by side in one block (or all at the top), as the app selects them.");
        }

        var place = Graph.Find(ids[0])!;
        var set = ids.ToHashSet();
        return ids.Count == 1 ? null : [.. place.Nodes.Select(n => n.Id).Where(set.Contains)];
    }

    /// <summary>Makes a top-level number or choice one of the graph's parameters (or not): exported as an argument of the C#.</summary>
    public async Task<string> MakeParameter(string node, bool on, CancellationToken cancellationToken = default)
    {
        var id = Addresses.Find(Graph, node);
        if (Graph[id].Operation is not ("value.number" or BuiltIn.ChoiceNode) || Graph.Find(id) is not { Owners.Count: 0, Function: null })
        {
            throw new AssistException("Only a Number or a Choice node at the top of the graph can be a parameter.");
        }

        Edit(s => Commands.SetParameter(s, id, on));
        return await Report(on ? "Made a parameter:" : "No longer a parameter:", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The document's settings (D8, D18 of docs/format-4.md): its length unit, and what its exports are made to; given
    /// a tolerance or an angle, they are set first, as one edit the maker can undo. An export from any of Swarf's ways
    /// (the app, the command line, an assistant) is made to these.
    /// </summary>
    public string Settings(string? tolerance = null, string? angle = null)
    {
        if (tolerance is not null || angle is not null)
        {
            var export = Graph.Settings.Export;
            Literal Read(string name, string text, Dimension dimension)
            {
                var parsed = Expressions.Parse(Graph, null, text, dimension, ArgumentText.BareLengths(Graph));
                return parsed.Argument is Literal typed && ExportSettings.Problem(name, typed) is null
                    ? typed
                    : throw new AssistException($"{name}: \"{text}\" can't be it: {(parsed.Argument is Literal l ? InWords.In(ExportSettings.Problem(name, l), Unit) : parsed.Problem ?? "write a number with its unit")}.");
            }

            if (tolerance is not null)
            {
                export = export with { Tolerance = Read("tolerance", tolerance, Dimension.Length) };
            }

            if (angle is not null)
            {
                export = export with { Angle = Read("angle", angle, Dimension.Angle) };
            }

            Edit(s => Commands.SetExport(s, export));
        }

        var e = Graph.Settings.Export;
        return $"Lengths in {Graph.Settings.Length.Name}. Mesh exports (STL, 3MF and glTF) are made to a tolerance of {Expressions.Number(e.Tolerance)} " +
               $"(no facet further off the true surface) and an angle of {Expressions.Number(e.Angle)} between facets along a curve.";
    }

    /// <summary>
    /// The document's screw table (D18): every row it holds, with each figure and where it comes from, and the rows
    /// Swarf's table has that it hasn't. Given a size and figures, the document's row of that size is set: a row of
    /// Swarf's (or the maker's) copied in first where the document hasn't one, and changed by the figures given; a new
    /// size needs every figure and where they come from. One edit, undoable; every hole of the size changes.
    /// </summary>
    /// <param name="size">A size, the row's key; null to list the table.</param>
    /// <param name="figures">Figures to set, by column.</param>
    /// <param name="source">Where the figures come from, for a new size or anew.</param>
    /// <param name="mine">"keep" to keep the document's row of the size as one of the maker's own, offered to later
    /// documents in place of Swarf's; "forget" to forget one of the maker's own (documents holding it keep it).</param>
    /// <param name="table">Which table: screws (the default), threads, inserts or nuts.</param>
    public string Table(string? size = null, IReadOnlyDictionary<string, string>? figures = null, string? source = null, string? mine = null, string? table = null)
    {
        var kind = table is null ? TableKind.Screws
            : TableKind.Find(table.Trim().ToLowerInvariant()) ?? throw new AssistException(
                $"\"{table}\" isn't one of Swarf's tables; they are {string.Join(", ", TableKind.All.Select(k => k.Key))}.");
        string? kept = null;
        var notes = new List<string>();
        if (mine is not null && size is null)
        {
            throw new AssistException("Give the size to keep as your own, or to forget.");
        }

        if (size is not null && (figures is { Count: > 0 } || source is not null || mine is null || Graph.Row(kind, size) is null && mine == "keep"))
        {
            if (TableKind.KeyProblem(size) is { } bad)
            {
                throw new AssistException($"\"{size}\" can't be a {kind.RowName}: {bad}.");
            }

            var library = workspace.State.Library;
            var row = Graph.Row(kind, size) ?? library.Row(kind, size);
            var values = new Dictionary<string, Literal>(row?.Values ?? new Dictionary<string, Literal>(), StringComparer.Ordinal);
            foreach (var (name, text) in figures ?? new Dictionary<string, string>())
            {
                var column = kind.Column(name.ToLowerInvariant()) ?? throw new AssistException(
                    $"The {kind.Name} has no column \"{name}\"; its columns are {string.Join(", ", kind.Columns.Select(c => c.Key))}.");
                var parsed = Expressions.Parse(Graph, null, text, column.Dimension, ArgumentText.BareLengths(Graph));
                values[column.Key] = parsed.Argument is Literal { Value: NumberValue n } typed && n.Dimension == column.Dimension && n.Number > 0
                    ? typed
                    : throw new AssistException($"{column.Key}: \"{text}\" isn't {Parameter.Describe(column.Dimension)} more than nothing{(parsed.Problem is { } p ? $": {p}" : "")}.");
            }

            if (kind.Columns.FirstOrDefault(c => !values.ContainsKey(c.Key)) is { } missing)
            {
                throw new AssistException($"{size} isn't a row of the document's {kind.Name} or of Swarf's, so every figure is needed: {missing.Key} isn't given " +
                                          $"(columns: {string.Join(", ", kind.Columns.Select(c => c.Key))}).");
            }

            var made = new TableRow(size, values, source ?? row?.Source ?? throw new AssistException($"Say where {size}'s figures come from, as source."));
            Edit(s => Commands.SetRow(s, kind, made), rows: true);
            notes.AddRange(_notes);
        }

        // The maker's own rows are the app's, kept in Swarf's preferences on this machine, never in a document.
        if (mine is not null)
        {
            var preferences = workspace.Makers ?? throw new AssistException(OperatingSystem.IsBrowser()
                ? "Your own rows are kept by Swarf on a computer; in the browser, keep or forget them in the inspector."
                : "Your own rows are kept in Swarf's preferences, and there are none here to keep them in.");
            var library = workspace.State.Library;
            switch (mine.ToLowerInvariant())
            {
                case "keep":
                    library = MakersRows.Keep(preferences, library, kind, Graph.Row(kind, size!)!);
                    kept = $"Kept {size} as your own row: a new hole of that size in a later document takes it in place of Swarf's.";
                    break;
                case "forget" when library.IsMakers(kind, size!):
                    library = MakersRows.Forget(preferences, library, kind, size!);
                    kept = $"Forgot your own {size}: a later document is offered {(library.Row(kind, size!) is null ? "no row of that size" : "Swarf's")}. " +
                           $"Documents that hold your {size} already, this one too, keep it.";
                    break;
                case "forget":
                    throw new AssistException($"{size} isn't one of your own rows.");
                default:
                    throw new AssistException($"mine is keep or forget; not \"{mine}\".");
            }

            // Written, or the call fails saying so: a row the reply said was kept must be there next time. (In the app the
            // banner says it too; on the command line there is nothing else to.)
            if (preferences.Unsaved is { } unsaved)
            {
                throw new AssistException($"Your own rows weren't changed: {unsaved}, so {size} wasn't {(mine.Equals("keep", StringComparison.OrdinalIgnoreCase) ? "kept" : "forgotten")}.");
            }

            workspace.Apply(s => s with { Library = library });
        }

        var lines = new List<string>();
        var held = Graph.Table(kind)?.Rows ?? [];
        lines.Add(held.Count == 0 ? $"This document's {kind.Name} has no rows." : $"This document's {kind.Name}:");
        foreach (var r in held)
        {
            lines.Add($"  {r.Key}: {string.Join(", ", kind.Columns.Select(c => $"{c.Key} {Expressions.Number(r.Values[c.Key])}"))}. From {r.Source}.");
            // A slip the figures give away (34 typed for 3.4), said with the row: every hole of the size drills to it.
            lines.AddRange(kind.Doubts(r, Graph.Tables).Select(d => $"  Warning: {InWords.In(d, Unit)}"));
        }

        var app = workspace.State.Library;
        var more = app.Rows(kind).Where(r => held.All(h => h.Key != r.Key)).Select(r => app.IsMakers(kind, r.Key) ? $"{r.Key} (your own)" : r.Key).ToList();
        if (more.Count > 0)
        {
            lines.Add($"Swarf's table also has {string.Join(", ", more)}: a Hole given one copies it in.");
        }

        if (kept is not null)
        {
            lines.Insert(0, kept);
        }

        lines.InsertRange(0, notes);
        return string.Join('\n', lines);
    }

    /// <summary>Adds a case to a switch node, before its default.</summary>
    public async Task<string> AddCase(string node, string key, CancellationToken cancellationToken = default)
    {
        var id = Addresses.Find(Graph, node);
        Edit(s => Commands.AddCase(s, id, key), mustChange: $"Node {node} isn't a switch, or already has the case \"{key}\".");
        return await Report("Added a case to", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Makes a function with inputs written <c>name:kind=default</c> (kinds: solid, sketch, length, angle, number, vector,
    /// yes-or-no, text, list, group, surface), such as <c>shape:solid</c> and <c>radius:length=3</c>. Its nodes are added with
    /// <c>into "name:"</c>; it is called like an operation, by its name.
    /// </summary>
    public string NewFunction(string name, IEnumerable<string> inputs)
    {
        var parsed = inputs.Select(t => Input(Graph, t)).ToList();
        // Inputs are used by name, so each needs one of its own (Commands.SetFunction refuses others, and so would a file).
        if (parsed.FirstOrDefault(i => i.Name.Length == 0) is not null)
        {
            throw new AssistException("Each input needs a name, as name:kind.");
        }

        if (parsed.GroupBy(i => i.Name, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new AssistException($"Two inputs are called \"{twice.Key}\"; each needs a name of its own.");
        }

        string? id = null;
        Edit(s =>
        {
            var a = Commands.NewFunction(s, name);
            id = a.Editing!;
            var f = a.Graph.Function(id)!;
            a = Commands.SetFunction(a, f with { Inputs = Schematiq.Collections.SchematiqList.Create(parsed.ToArray()) });
            return a with { Editing = s.Editing, Selection = s.Selection };
        });
        return $"Made the function {name} ({id![Function.Prefix.Length..]}) with inputs {Inputs(Graph.Function(id)!)}. Add its nodes with into \"{id[Function.Prefix.Length..]}:\".";
    }

    private static FunctionInput Input(Graph graph, string text)
    {
        var (head, def) = text.Split('=', 2) is [var h, var d] ? (h, d.Trim()) : (text, null);
        var (name, kindText) = head.Split(':', 2) is [var n, var k] ? (n.Trim(), k.Trim().ToLowerInvariant()) : (head.Trim(), "length");
        (ValueKind Kind, Dimension? Dimension) kind = kindText switch
        {
            "solid" => (ValueKind.Part, null),
            "sketch" => (ValueKind.Sketch, null),
            "length" => (ValueKind.Number, Dimension.Length),
            "angle" => (ValueKind.Number, Dimension.Angle),
            "number" => (ValueKind.Number, Dimension.None),
            "vector" or "point" => (ValueKind.Vector, null),
            "yes-or-no" or "boolean" => (ValueKind.Boolean, null),
            "text" => (ValueKind.Text, null),
            "list" => (ValueKind.List, null),
            "group" => (ValueKind.Group, null),
            "surface" => (ValueKind.Surface, null),
            _ => throw new AssistException($"\"{kindText}\" isn't a kind of input; the kinds are solid, sketch, length, angle, number, vector, yes-or-no, text, list, group, surface."),
        };
        Argument? value = null;
        if (def is not null)
        {
            // Any argument that refers to nothing (D9 of docs/format-4.md): a number with its unit, a vector.
            var probe = new Parameter(name, name, kind.Kind) { Dimension = kind.Dimension };
            value = ArgumentText.Parse(graph, probe, def) is { Argument: { } given } && Literals.RefersToNothing(given) ? given
                : throw new AssistException($"The default of {name} must be written in, such as 3 mm or (0, 0, 5); not \"{def}\".");
        }

        return new FunctionInput(name, kind.Kind, kind.Dimension, value);
    }

    // Sets arguments within one command: all or nothing.
    private AppState SetAll(AppState s, NodeId id, Operation op, IReadOnlyDictionary<string, string>? arguments)
    {
        // A Number's kind first, as its value is read as that kind; and where only a value is given, a kind its value
        // says (a unit, or what a sum or a name measures), so value=30° makes an angle. A bare number says nothing, and
        // is of the kind the node already holds, a length unless it's said.
        var ordered = (arguments ?? new Dictionary<string, string>()).OrderBy(a => a.Key.Equals("kind", StringComparison.OrdinalIgnoreCase) ? 0
            // Which way an edge or a face points, after the edge or the face: a new one is given a way of its own, unless the call says one.
            : op.Parameters.Any(p => BuiltIn.WayBeside(op.Id, p.Name) is { } way && a.Key.Equals(way, StringComparison.OrdinalIgnoreCase)) ? 2 : 1).ToList();
        if (op.Id == "value.number" && !ordered.Any(a => a.Key.Equals("kind", StringComparison.OrdinalIgnoreCase)) &&
            ordered.FirstOrDefault(a => a.Key.Equals("value", StringComparison.OrdinalIgnoreCase)) is { Value: { } valueText } &&
            KindTold(s.Graph, id, valueText) is { } told)
        {
            s = Commands.SetArgument(s, id, "kind", new Literal(new ChoiceValue(BuiltIn.NumberKindOf(told))));
        }

        foreach (var (parameter, text) in ordered)
        {
            var p = op.Parameters.FirstOrDefault(x => string.Equals(x.Name, parameter, StringComparison.OrdinalIgnoreCase))
                    ?? throw new AssistException(NoParameter(op, parameter));
            // A selector written again with the shape and steps it has is the selector it was, and keeps what it
            // remembers (Commands.SetArgument): to accept a changed selection an assistant says so, with `remember`.
            var given = ArgumentText.Parse(s.Graph, p, text, id, s.Library);

            if (given.Target is { } target)
            {
                var unnamed = s.Graph[target].Name is null;
                var before = s;
                s = AxisWays.GivenAgain(Commands.Reference(s, Registry, id, p.Name, target, given.Path, pickedAnew: true), id, p.Name);
                if (ReferenceEquals(before, s) && !Equals(s.Graph[id].Arguments.GetValueOrDefault(p.Name), Expected(target, given.Path)))
                {
                    // What a node can see is C7's rule.
                    throw new AssistException($"Node {Addresses.Of(s.Graph, id)} can't refer to {text}: a node can use only nodes before it, in its block or the blocks around it.");
                }

                if (unnamed && s.Graph[target].Name is { } named)
                {
                    _notes.Add($"Note: node {Addresses.Of(s.Graph, target)} was named {named}, so {Addresses.Of(s.Graph, id)} can refer to it.");
                }
            }
            else
            {
                // One of a sketch's geometry is written with its drawing and model edges of one moment, or not at all, said.
                if (SketchCommands.ArgumentRefused(s, id, p.Name, given.Argument) is { } refused)
                {
                    throw new AssistException(InWords.In(refused, Unit));
                }

                // A node an item of a list refers to is named, as any reference's is.
                s = given.Argument is ArgumentList list ? Commands.SetList(s, Registry, id, p.Name, _ => list.Items) : AxisWays.GivenAgain(Commands.SetArgument(s, id, p.Name, given.Argument, pickedAnew: true), id, p.Name);
            }
        }

        return s;
    }

    // What the tools say of a parameter an operation hasn't got. A Fillet, a Chamfer, a Shell and a Draft have no shape
    // of their own (D4 of docs/format-4.md): they work on the solid their selection is of, so a shape given to one is
    // refused saying where the solid goes, never dropped.
    private static string NoParameter(Operation op, string parameter)
    {
        var parameters = $"its parameters are {string.Join(", ", op.Parameters.Select(x => x.Name))}";
        if (parameter.Equals("shape", StringComparison.OrdinalIgnoreCase) && op.Chain.Base is { } name && op.Parameter(name) is { } selection &&
            Chain.IsSelection(selection.Kind))
        {
            var word = selection.Kind == ValueKind.Edges ? "edges" : "faces";
            return $"{op.DisplayName} has no shape of its own: it works on the solid its {selection.DisplayName.ToLowerInvariant()} are selected of, " +
                   $"which is the step before unless you say otherwise: {selection.Name}={word}(above: .GroupBy(Axis.Z).Last()), or leave {selection.Name} out. " +
                   $"Naming an earlier solid ({word}(@plate: …)) works on that one, and leaves every step after it out of the result; {parameters}.";
        }

        // A name renamed in format 4's drafts says what it is now (F10's review): text written for a Cone's old bottom, a
        // radius, must never be taken as the diameter it now is.
        return BuiltIn.RenamedParameter(op.Id, parameter) is { } renamed
            ? $"{op.DisplayName} has no parameter \"{parameter}\". {renamed} {char.ToUpperInvariant(parameters[0])}{parameters[1..]}."
            : $"{op.DisplayName} has no parameter \"{parameter}\"; {parameters}.";
    }

    // What a Number's value says it is, without a kind to go by: a number's unit, or what a sum or a name measures; null
    // for a bare number, or what can't be told.
    private static Dimension? KindTold(Graph graph, NodeId id, string text)
    {
        var t = text.Trim().TrimStart('@');
        if (Core.Sketching.Drawing.Typed(t) is var (_, unit))
        {
            return unit?.Dimension;
        }

        return Expressions.KindOf(graph, id, t);
    }

    private static Argument Expected(NodeId target, IReadOnlyList<PathStep>? path) =>
        path is { Count: > 0 } ? new PathReference(new NodeReference(target), Schematiq.Collections.SchematiqList.Create(path.ToArray())) : new NodeReference(target);

    private static AppState Rename(AppState s, NodeId id, string? name)
    {
        if (Commands.CheckName(s.Graph, id, name) is { } problem)
        {
            throw new AssistException(problem);
        }

        return Commands.Rename(s, id, name);
    }

    // The starter sketches as the operations list shows them (docs/sketch-nodes.md, part 3): added by name, their sizes as
    // arguments, each a named dimension in the sketch afterwards.
    private static readonly Operation[] StarterOperations =
    [
        .. Core.Sketching.Starters.Kinds.Select(kind => new Operation
        {
            Id = kind.ToLowerInvariant().Replace(' ', '-'), DisplayName = kind, Category = "Starter sketches", NameStem = "sketch",
            Documentation = $"A sketch node holding a {kind.ToLowerInvariant()}, fully constrained and centred, its sizes named dimensions in it " +
                            "(change them with set, or drive them from a number: @inputs.width). Add it by this name.",
            Parameters = [.. (kind switch
            {
                "Rectangle" => new[] { ("width", 40.0), ("height", 20.0) },
                "Circle" => [("diameter", 20.0)],
                "Polygon" => [("sides", 6.0), ("radius", 20.0)],
                "Slot" => [("centres", 40.0), ("radius", 8.0)],
                "Trapezoid" => [("width", 40.0), ("topWidth", 24.0), ("height", 20.0)],
                _ => [("width", 40.0), ("height", 20.0), ("radius", 4.0)],
            }).Select(size => new Parameter(size.Item1, size.Item1, ValueKind.Number)
            {
                Dimension = size.Item1 == "sides" ? Dimension.None : Dimension.Length,
                Default = new NumberValue(size.Item2, size.Item1 == "sides" ? Dimension.None : Dimension.Length),
                Documentation = size.Item1 == "sides" ? "How many sides, 3 or more." : "In millimetres.",
            })],
            Output = ValueKind.Sketch,
            Chain = Chain.None,
            Evaluate = _ => new ErrorValue("swarf.internal", "A starter is added as a sketch."),
            Export = _ => throw new InvalidOperationException("A starter is added as a sketch."),
        }),
    ];

    // A starter's name, as the palette has it, however it's written: "Rounded rectangle", "rounded-rectangle".
    private static string? Starter(string text)
    {
        static string Plain(string t) => new([.. t.Where(char.IsLetter).Select(char.ToLowerInvariant)]);
        return Core.Sketching.Starters.Kinds.FirstOrDefault(k => Plain(k) == Plain(text));
    }

    // A starter's drawing, at the sizes given (millimetres; a polygon's number of sides), or its usual ones.
    private static string StarterDrawing(Graph graph, string kind, IReadOnlyDictionary<string, string>? arguments)
    {
        string[] sizes = kind switch
        {
            "Rectangle" => ["width", "height"],
            "Circle" => ["diameter"],
            "Polygon" => ["sides", "radius"],
            "Slot" => ["centres", "radius"],
            "Trapezoid" => ["width", "topWidth", "height"],
            _ => ["width", "height", "radius"],
        };
        var given = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, text) in arguments ?? new Dictionary<string, string>())
        {
            if (!sizes.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                throw new AssistException($"A {kind.ToLowerInvariant()} starter takes {string.Join(", ", sizes)}, not {name}. Its sizes are named dimensions " +
                                          "in it afterwards, to change or to drive from a number (@inputs.width).");
            }

            // A size in any length unit, held in millimetres as the starters draw; a count of sides plain. A bare size is
            // millimetres only in a document in them (owner's ruling on #158).
            var plain = name.Equals("sides", StringComparison.OrdinalIgnoreCase);
            if (Core.Sketching.Drawing.Typed(text) is not ({ } x and > 0, var unit) || plain && unit is not null || !plain && unit is { Dimension: not Dimension.Length })
            {
                throw new AssistException($"{name} takes {(plain ? "a whole number, 3 or more" : "a size more than 0, such as 40 mm")}; not \"{text}\".");
            }

            if (!plain && unit is null && !ArgumentText.BareLengths(graph))
            {
                throw new AssistException($"{name}: {ArgumentText.BareLengthRefused(graph, text.Trim())}");
            }

            given[name] = unit?.ToValue(x) ?? x;
        }

        double Of(string name, double usual) => given.TryGetValue(name, out var x) ? x : usual;
        var sides = (int)Of("sides", 6);
        if (sides != Of("sides", 6) || sides < 3)
        {
            throw new AssistException("A polygon's sides are a whole number, 3 or more.");
        }

        return kind switch
        {
            "Rectangle" => Core.Sketching.Starters.Rectangle(Of("width", 40), Of("height", 20)),
            "Circle" => Core.Sketching.Starters.Circle(Of("diameter", 20)),
            "Polygon" => Core.Sketching.Starters.Polygon(sides, Of("radius", 20)),
            "Slot" => Core.Sketching.Starters.Slot(Of("centres", 40), Of("radius", 8)),
            "Trapezoid" => Core.Sketching.Starters.Trapezoid(Of("width", 40), Of("topWidth", 24), Of("height", 20)),
            _ => Core.Sketching.Starters.RoundedRectangle(Of("width", 40), Of("height", 20), Of("radius", 4)),
        };
    }

    private Operation FindOperation(string text)
    {
        var t = text.Trim();
        var all = Registry.All.Where(o => o.Category != BuiltIn.ExpressionCategory).Concat(Graph.Functions.Select(Functions.AsOperation)).ToList();
        // A function named so comes before a built-in of that name, as when a function's id was made from its name (its
        // id no longer is, C14: a function is found by its name).
        var byId = all.FirstOrDefault(o => string.Equals(o.Id, t, StringComparison.OrdinalIgnoreCase) ||
                                           string.Equals(o.Id, Function.Prefix + t, StringComparison.OrdinalIgnoreCase)) ??
                   (Addresses.FunctionNamed(Graph, t) is { } named ? Functions.AsOperation(named) : null);
        if (byId is not null)
        {
            return byId;
        }

        var byName = all.Where(o => string.Equals(o.DisplayName, t, StringComparison.OrdinalIgnoreCase)).ToList();
        return byName.Count switch
        {
            1 => byName[0],
            // An operation that went with D12, by its old id or name, names the one that does its work now and its form.
            0 => throw new AssistException(BuiltIn.Gone(t, Registry.Find) ??
                                           $"There is no operation \"{text}\". `operations` lists them; or give part of a name to `operations` to search."),
            _ => throw new AssistException($"\"{text}\" could be {string.Join(" or ", byName.Select(o => o.Id))}: give the id."),
        };
    }

    // One command, one undo step: the nodes it changes are marked as the assistant's (C21). A mistake anywhere throws
    // before anything changes; so does a call that would leave a graph Swarf can't save (the review of F3b), with the
    // check's own words, so no call can leave a graph that saving would then refuse.
    private void Edit(Func<AppState, AppState> command, string? mustChange = null, bool rows = false, NodeId? naming = null)
    {
        var changed = false;
        _notes.Clear();
        _said = null;
        // A mistake in the request is the tools' answer, not a fault in Swarf: taken out of the command before the store
        // sees it (which would say it to the maker as a fault), and thrown here once nothing has changed.
        AssistException? refused = null;
        // The graph the call found its nodes in. In the app the maker edits too, and the command runs later, on the UI
        // thread: a node they deleted meanwhile is the plain answer that it's gone, not a fault in Swarf.
        var found = Graph;
        workspace.Apply(s =>
        {
            AppState a;
            try
            {
                a = command(s);
            }
            catch (AssistException e)
            {
                refused = e;
                return s;
            }
            catch (KeyNotFoundException) when (!ReferenceEquals(found, s.Graph) && Gone(found, s.Graph))
            {
                refused = new AssistException("Nothing was changed: a node this call works on is no longer there. It was deleted in Swarf while the " +
                                              "call was being made. Look at the graph again (show), and make the change to what is there now.");
                return s;
            }

            changed = !ReferenceEquals(a.Graph, s.Graph);
            if (!changed)
            {
                // A command that refused, saying why: that is the call's answer, and nothing is changed.
                if (a.Refusal is { } refusal)
                {
                    refused = new AssistException(refusal);
                    return s;
                }

                return a;
            }

            // A call is several commands, and one of them refused, saying why: the call does nothing, and says so, rather
            // than leave what the others did.
            if (a.Refusal is { } partly)
            {
                refused = new AssistException(partly);
                return s;
            }

            // The way of an edge or a face given for an axis (AxisWays) is known by the graph the call found, which is worked out, and by
            // none of those its commands make on the way: so it is written in here, for the call as a whole.
            a = a with { Graph = AxisWays.Filled(s, a.Graph, Registry) };

            // A call is several commands: a new Hole is made with its default size, then given the one asked for. A row
            // copied in on the way that nothing names at the end isn't the call's (D18); one the table tool set is.
            if (!rows)
            {
                a = a with { Graph = Rows.Unnamed(s.Graph, a.Graph, Registry) };
            }

            // A row copied in from the maker's own rows, not Swarf's, is said: its figures are theirs (D18).
            foreach (var table in a.Graph.Tables)
            {
                foreach (var row in table.Rows.Where(r => s.Graph.Row(table.Kind, r.Key) is null && s.Library.IsMakers(table.Kind, r.Key) &&
                                                          Equals(s.Library.Row(table.Kind, r.Key), r)))
                {
                    _notes.Add($"Note: {row.Key} was copied in from your own rows (kept in Swarf's preferences), not from Swarf's table: {row.Source}.");
                }
            }

            // A graph that couldn't be saved before the call (built so in code) may still be edited round what is wrong.
            if (GraphFile.Problem(a.Graph, Registry) is { } fault && GraphFile.Fault(s.Graph, Registry) is null)
            {
                refused = new AssistException(fault.IsLimit ? $"Nothing was changed: {fault.Message}" : $"Nothing was changed: that would leave a graph Swarf couldn't save. {fault.Message}");
                return s;
            }

            // What this call said, if anything: an account left from an earlier edit isn't this call's to report. A call
            // is several commands, and the last to say something would hide what an earlier one left unused: so what the
            // whole call left with a result nothing uses is worked out here, across it (D2, rule 4).
            var told = ReferenceEquals(a.Told, s.Told) ? null : a.Told;
            // Of what the commands said was left unused, only a node the call made is the call's (a new node nothing
            // uses); what a command left unused halfway (the node a new fillet led from before its edges were set) isn't.
            var left = Deleting.LeftUnused(s.Graph, a.Graph, Registry);
            var unused = (told?.Unused ?? []).Where(id => s.Graph.Find(id) is null).Union(left.Unused).ToList();
            if (unused.Count > 0 || told?.Unused.Count > 0)
            {
                told = (told ?? new Told()) with { Unused = unused, Passing = left.By };
                told = told.Any ? told : null;
                a = a with { Told = told ?? s.Told };
            }

            (_said, _before) = (told, s.Graph);

            // The commands inside a call each push an undo step; the call is one, back to the graph before it.
            var step = a.History.Undo.Count > s.History.Undo.Count && a.History.Undo[s.History.Undo.Count] is var first && ReferenceEquals(first.Graph, s.Graph) ? first : new Step(s.Graph, s.Told);
            return a with
            {
                Graph = Marks.ByAssistant(s.Graph, a.Graph, naming is { } n ? [n] : null),
                History = new History(Commands.Pushed(s.History.Undo, step), Schematiq.Collections.SchematiqList.Empty<Step>()),
            };
        });
        if (refused is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(refused);
        }

        if (!changed && mustChange is not null)
        {
            throw new AssistException(mustChange);
        }
    }

    // Whether a node of one graph is missing from another: one deleted since.
    private static bool Gone(Graph was, Graph now) => was.EveryNode().Any(n => now.Find(n.Id) is null);

    // What the last call said (Commands' Told), or null if it said nothing; and the graph before that call.
    private Told? _said;
    private Graph? _before;

    /// <summary>
    /// Before any edit, the graph as it stands is worked out, and with it what each selector that remembers nothing is
    /// owed (D6 of docs/format-4.md): so the edit is made to a graph whose selectors remember what they selected
    /// before it, and a selection the edit changes warns in the reply. (The store holds to this whatever is
    /// dispatched when; settling first makes the reply say it.)
    /// </summary>
    private Task Settled(CancellationToken cancellationToken) => workspace.Settle(cancellationToken);

    private async Task<string> Report(string did, NodeId id, CancellationToken cancellationToken)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var notes = string.Concat(_notes.Select(n => n + "\n"));
        return $"{did} {Line(Graph[id])}\n{notes}{Selecting(id)}{Changed()}{Summary()}";
    }

    // What each selector the call gave a node selects now (D6): one that is new, or has another shape or other steps
    // than it had. One the call left as it was isn't said again. Where the selector it replaced remembered something
    // else, that is said too ("where it remembered 4"): else an assistant giving a rule that differs only in how it
    // is written would accept a changed selection without being told.
    private string Selecting(NodeId id)
    {
        if (Graph.Find(id)?.Node is not { } node)
        {
            return "";
        }

        var was = _before?.Find(id)?.Node is { } old ? SelectorPlace.In(old).ToDictionary(found => found.Path, found => found.Selector, StringComparer.Ordinal) : [];
        var lines = new StringBuilder();
        foreach (var (path, selector) in SelectorPlace.In(node))
        {
            var before = was.GetValueOrDefault(path);
            if (selector.Selects == Core.Selection.Selects.Places)
            {
                continue; // what its own rule took: said in the node's own words
            }

            if (before is not null && before.Selects == selector.Selects && Equals(before.Of, selector.Of) && Equals(before.Steps, selector.Steps))
            {
                continue;
            }

            if (workspace.State.SelectionAt(new SelectorPlace(id, path)) is SelectionValue { NoRule: false } selection)
            {
                var what = selector.Selects == Core.Selection.Selects.Edges ? "edges" : "faces";
                var replaced = before?.Expect is { } remembered && (selector.Expect ?? selection.Now) is { } now && !Equals(remembered, now)
                    ? $", where it remembered {Remembered(remembered, now, what, Unit)}"
                    : "";
                lines.AppendLine(CultureInfo.InvariantCulture, $"{path} selects {selection.Summary}{(selector.Expect is null ? "" : ", and remembers them")}{replaced}.");
            }
        }

        return lines.ToString();
    }

    /// <summary>
    /// Remembers anew what a node's selectors select now (D6 of docs/format-4.md): the tools' "Remember this
    /// selection". The one way an assistant accepts a changed selection, so it can't be done by accident while
    /// setting something else. With a parameter, that input's selector; with none, every selector the node holds
    /// that selects something other than it remembers. The reply says what changed for each: "remembered anew: 5
    /// edges where it remembered 4".
    /// </summary>
    public async Task<string> Remember(string node, string? parameter = null, CancellationToken cancellationToken = default, string? @case = null)
    {
        await Settled(cancellationToken).ConfigureAwait(false);
        var id = Addresses.Find(Graph, node);
        var held = SelectorPlace.In(Graph[id]).ToList();
        // A call's or a loop's own node: every instance under it remembered (C14), as Remember on that node in the app.
        if (held.Count == 0 && (Graph.Function(Graph[id].Operation) is not null || Ways.IsLoop(Graph[id].Operation)))
        {
            // As the app does (the code review's MUST 1): what changed is said first, and accepted only when asked again
            // with case "all", and only what was said: where it has changed since (an edit between, the maker's or the
            // model's), it is refused again, saying what changed now (the re-review of 3 December 2026).
            var summary = Commands.RememberingUnder(workspace.State, id);
            var words = summary.Words(Graph);
            var all = string.Equals(@case, "all", StringComparison.OrdinalIgnoreCase);
            var shown = _changesSaid.TryGetValue(id, out var before) ? before : null;
            if (summary.Changed.Count > 0 && (!all || shown != words))
            {
                _changesSaid[id] = words;
                throw new AssistException($"Not remembered: {words} Look at each (check prints them), then call remember on {node} with case \"all\" " +
                                          $"to accept them all{(all ? ", now that you have seen these" : "")}, or remember each where it is right.");
            }

            IReadOnlyList<Commands.Remembering> under = [];
            string? moved = null;
            Edit(s =>
            {
                // What changed, checked again where the edit is made: another edit may have come between.
                if (Commands.RememberingUnder(s, id).Words(s.Graph) is var now && now != words)
                {
                    moved = now;
                    return s;
                }

                var (after, did) = Commands.RememberUnder(s, id);
                under = did;
                return after;
            });
            if (moved is not null)
            {
                _changesSaid[id] = moved;
                throw new AssistException($"Not remembered: what changed is not what was said, as the model changed meanwhile. Now: {moved} " +
                                          $"Look again, then call remember on {node} with case \"all\".");
            }

            _changesSaid.Remove(id);
            await workspace.Settle(cancellationToken).ConfigureAwait(false);
            var anew = under.Count(d => d.Now is not null);
            var changedSaid = summary.Changed.Count == 0 ? "" : $" Accepted as changed: {string.Join("; ", summary.Changed.Select(c => $"{Ways.Named(Graph, c.Way)}: {c.Said}"))}.";
            return $"{Line(Graph[id])}\nremembered anew under it: {anew} of {under.Count} selections, each pass and call its own.{changedSaid}\n{Summary()}";
        }

        if (held.Count == 0)
        {
            throw new AssistException($"Node {node} holds no selector to remember.");
        }

        if (parameter is not null)
        {
            held = [.. held.Where(found => found.Path.Split('/')[0].Equals(parameter, StringComparison.OrdinalIgnoreCase))];
            if (held.Count == 0)
            {
                throw new AssistException($"Node {node}'s {parameter} isn't a selector; its selectors are {string.Join(", ", SelectorPlace.In(Graph[id]).Select(found => found.Path))}.");
            }
        }

        // Every place remembered at once, by one command run on the state as it is when it runs (in the app, on the
        // UI thread, after anything the maker did meanwhile): one undo step, and the reply says what that command did.
        var places = held.Select(found => new SelectorPlace(id, found.Path)).ToList();
        // Inside a loop or a function, each pass and call remembers its own (C14): which, said by the case named; with none
        // named where there is more than one, refused, saying which warn, so nothing is remembered for an instance unseen.
        if (@case is not null && Ways.Container(Graph, id) is null)
        {
            throw new AssistException($"Node {node} isn't inside a loop or a function, so it remembers one selection, not one for each pass or call: " +
                                      "leave case out.");
        }

        if (Ways.Container(Graph, id) is not null)
        {
            var reached = workspace.State.Selections.Keys.Where(k => k.Node == id && k.Way is not null).Select(k => k.Way!).Distinct(StringComparer.Ordinal)
                .OrderBy(w => w, Core.Selection.CaseMap.WayOrder.Instance).ToList();
            if (@case is null && reached.Count > 1)
            {
                var warning = reached.Where(w => places.Any(p => workspace.State.SelectionAt(p with { Way = w }) is { } v &&
                                                                  v.Warnings.Any(n => n.Code is BuiltIn.SelectionChanged or BuiltIn.SelectionNotChecked))).ToList();
                throw new AssistException($"Node {node} is inside a loop or a function, where each pass and call remembers its own ({reached.Count} here). " +
                                          $"Name the case: {(warning.Count == 0 ? "none of them warns" : "these say something: " + string.Join("; ", warning.Take(12).Select(w => Ways.Named(Graph, w))))}. " +
                                          "A case is a call or a loop by name (every pass or call through it), \"defaults\", or a way as check prints it.");
            }

            if (@case is not null)
            {
                var ways = Cased(id, @case, reached);
                places = [.. places.SelectMany(p => ways.Select(w => p with { Way = w }))];
            }
        }

        IReadOnlyList<Commands.Remembering> done = [];
        Edit(s =>
        {
            var (after, did) = Commands.Remember(s, places);
            done = did;
            return after;
        });

        if (done.All(d => d.Now is null))
        {
            (_said, _before) = (null, null);
            _notes.Clear();
        }

        var said = new List<string>();
        foreach (var (place, selector, selection, remembered) in done)
        {
            var path = place.Path;
            var what = (selector ?? held.First(found => found.Path == path).Selector).Selects == Core.Selection.Selects.Edges ? "edges" : "faces";
            var (why, from) = (done.First(d => d.Place == place).Why, done.First(d => d.Place == place).From);
            // Inside a loop or a function, the instance remembered (C14): said.
            var whence = from is null ? "" : $" {from}";
            var before = done.First(d => d.Place == place) is { From: not null } inside ? inside.WasCase : selector?.Expect;
            said.Add((selector, selection, remembered) switch
            {
                _ when why is not null => $"{path}: not remembered: {why}",
                (null, _, _) => $"{path}: not remembered: the selector there is gone (the graph changed meanwhile).",
                (_, PlacesValue { Now: { } took }, { }) => $"{path}: remembered anew{whence}: {Selectors.Took(took, Unit)}{(before is null ? "" : $", where it remembered {Selectors.Took(before, Unit)}")}.",
                (_, PlacesValue { Now: { } took }, null) => $"{path}: nothing to remember anew: it remembers exactly what it takes{whence}, {Selectors.Took(took, Unit)}.",
                (_, SelectionValue { NoRule: false, Now: { } now }, { }) => $"{path}: remembered anew{whence}: {Counted(now.Count, what)} where it remembered {Remembered(before, now, what, Unit)}.",
                (_, SelectionValue { NoRule: false, Now: { } now }, null) => $"{path}: nothing to remember anew: it remembers exactly what it selects{whence}, {Counted(now.Count, what)}.",
                (_, SelectionValue, _) => $"{path}: nothing is chosen yet ({what}(…: unset)), so there is nothing to remember.",
                (_, ErrorValue error, _) => $"{path}: not remembered: it selects nothing that can be: {error.Message}",
                _ => $"{path}: not remembered: what it selects isn't worked out (nothing reaches it, or the model is still being worked out after a change).",
            });
        }

        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        return $"{Line(Graph[id])}\n{string.Concat(said.Select(line => line + "\n"))}{Summary()}";

        static string Counted(int count, string what) => count == 1 ? $"1 {what[..^1]}" : $"{count} {what}";
    }

    // The ways a case names, of those reached for a node: a way as written, "defaults", or a call or a loop by name or
    // place (every way through it).
    private List<string> Cased(NodeId node, string named, IReadOnlyList<string> reached)
    {
        if (reached.Contains(named, StringComparer.Ordinal))
        {
            return [named];
        }

        if (named.Equals("defaults", StringComparison.OrdinalIgnoreCase))
        {
            var defaults = reached.Where(w => w.StartsWith(Function.Prefix, StringComparison.Ordinal) && !w.Contains('/', StringComparison.Ordinal)).ToList();
            return defaults.Count > 0 ? defaults : throw new AssistException("Its function's defaults aren't worked out: preview it with its defaults first.");
        }

        var through = Addresses.Find(Graph, named);
        var ways = reached.Where(w => Ways.Through(w, through)).ToList();
        return ways.Count > 0 ? ways : throw new AssistException($"No pass or call through {named} reaches node {Graph[node].Name ?? node.Value}.");
    }

    // What a selector remembered, beside what it selects now: the count where that differs ("5 edges where it
    // remembered 4"), else whatever else does, in the words the warning used; or that it was only a little moved.
    private static string Remembered(Core.Selection.Expectation? was, Core.Selection.Expectation now, string what, NumberUnit unit) =>
        (was is null ? "nothing"
            : was.Count != now.Count ? was.Count.ToString(CultureInfo.InvariantCulture)
            : was.Changes(now, what) is { Count: > 0 } changes ? InWords.In($"the same number, {string.Join(", ", changes)}", unit)
            : "the same, a little differently placed");

    // ----- Seeing

    /// <summary>A PNG of a node's result (the graph's result if none is named), from a view; a selector node's
    /// selected faces marked on the shape it selects from.</summary>
    public async Task<Drawing> Picture(string? node = null, string view = "iso", int width = 800, int height = 600, CancellationToken cancellationToken = default)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var s = workspace.State;
        if (s.Graph.Nodes.Count == 0 && node is null)
        {
            throw new AssistException("There's nothing to draw: the graph has no nodes.");
        }

        var id = node is null ? GraphResult.Of(s)!.Id : Addresses.Find(s.Graph, node); // the graph's result
        var shown = Shown.For(s with { Selected = id, Editing = s.Graph.Find(id)?.Function?.Id, Inspecting = null })
                    ?? throw new AssistException($"Node {Addresses.Of(s.Graph, id)} has nothing to draw: {Result(s.ResultOf(id))}.");
        if (shown.Node != id && shown.Faces.Count == 0 && shown.Edges.Count == 0)
        {
            throw new AssistException($"Node {Addresses.Of(s.Graph, id)} has nothing to draw: {Result(s.ResultOf(id))}.");
        }

        return Pictures.Draw(shown.Shape, view, width, height, shown.Faces, Unit);
    }

    // ----- Exporting

    /// <summary>The formats <see cref="Export"/> takes, by the words a command or a call gives.</summary>
    public static ShapeFormat? Format(string format) => format.ToLowerInvariant() switch
    {
        "stl" => ShapeFormat.Stl,
        "3mf" => ShapeFormat.ThreeMf,
        "gltf" or "glb" => ShapeFormat.Gltf,
        "step" or "stp" => ShapeFormat.Step,
        "brep" or "brp" => ShapeFormat.Brep,
        "svg" => ShapeFormat.Svg,
        "dxf" => ShapeFormat.Dxf,
        "csv" => ShapeFormat.Csv,
        _ => null,
    };

    /// <summary>
    /// Writes a node's result (the model if none is named: its end, as the view shows it, <see cref="ModelTaken"/>, said
    /// where it isn't the last node) as STL, 3MF, glTF, STEP, BREP, SVG or DXF to a path, by the same rules as the app's export
    /// (<see cref="Exports"/>): the document's export settings, each body named, every note said with its code. Of the
    /// graph alone, never of the maker's view (what is selected, picked or hidden there), so the
    /// command line and an assistant write the same bytes for the same file; the reply names every body written, and says
    /// so where the maker has hidden some of them in Swarf's view. <paramref name="face"/> is a face of the node's result,
    /// by number, for SVG and DXF; without it they take a sketch. The path must end with the format's extension, and a
    /// file already there is written over only if it is a file of that format; the file appears whole or not at all.
    /// </summary>
    public async Task<string> Export(string format, string path, string? node = null, int? face = null, CancellationToken cancellationToken = default, string? proof = null)
    {
        var kind = Format(format) ?? throw new AssistException($"Export as stl, 3mf, gltf, step, brep, svg, dxf or csv (a bill of materials); not \"{format}\". (swarf.export-unknown-format)");
        var asked = proof?.Trim().ToLowerInvariant() switch
        {
            null or "" => Proof.NotAsked,
            "say" => Proof.Said,
            "require" => Proof.Required,
            _ => throw new AssistException($"proof is say (write it, and say whether it is proved) or require (write it only if it is proved), not \"{proof}\". Nothing was written."),
        };
        var full = Path.GetFullPath(path);
        string[] extensions = kind switch
        {
            ShapeFormat.Step => [".step", ".stp"],
            ShapeFormat.Brep => [".brep", ".brp"],
            _ => [$".{ShapeExport.Extension(kind)}"],
        };
        if (!extensions.Contains(Path.GetExtension(full), StringComparer.OrdinalIgnoreCase))
        {
            throw new AssistException($"{full} doesn't end with {string.Join(" or ", extensions)}, so it isn't a {ShapeExport.TypeName(kind)}'s name; nothing was written. (swarf.export-wrong-extension)");
        }

        if (Directory.Exists(full) || (File.Exists(full) && !IsSwarfs(full, kind)))
        {
            throw new AssistException($"{full} is already there and isn't a {ShapeExport.TypeName(kind)} Swarf wrote (a slicer's project, say), so it wasn't written over; nothing was written. Choose another path. (swarf.export-would-overwrite)");
        }

        if (File.Exists(full) && ReadOnly(full))
        {
            throw new AssistException($"{full} is read-only, so it wasn't written over; nothing was written. Make it writable, or choose another path. (swarf.export-would-overwrite)");
        }

        if (face is < 0)
        {
            throw new AssistException($"There is no face {face}: faces are numbered from 0. (swarf.export-no-such-face)");
        }

        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var maker = workspace.State;
        var s = maker with { Selected = null, Picked = new HashSet<Scene.ElementRef>(), View = new ViewOptions() };
        NodeId? id;
        try
        {
            id = node is null ? null : Addresses.Find(s.Graph, node);
        }
        catch (AssistException e)
        {
            throw new AssistException($"{e.Message} Nothing was written. (swarf.export-no-such-node)");
        }

        ShapeFile file;
        try
        {
            file = await Task.Run(() => Exports.Write(s, kind, id, face: face, cancellationToken: cancellationToken, proof: asked), cancellationToken).ConfigureAwait(false);
        }
        catch (ShapeExportException refused)
        {
            var e = refused.In(Unit);
            throw new AssistException($"{e.Message}{(e.Try is { } t ? $" {t}" : "")} ({e.Code}){(e.Detail is { } d ? $"\nKerf: {d}" : "")}");
        }

        try
        {
            await WholeFiles.WriteAsync(full, file.Data, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new AssistException($"{full} couldn't be written: the system refused it. Nothing was written. (swarf.export-not-written)");
        }

        var culture = CultureInfo.InvariantCulture;
        var size = ShapeExport.IsMesh(kind)
            ? $"{(file.Bodies == 1 ? "" : $"{file.Bodies} bodies, ")}{file.Triangles.ToString("N0", culture)} triangles, {file.Data.Length.ToString("N0", culture)} bytes, to {InWords.In(BodyMeshes.Tolerance(s.Graph.Settings.Export), Unit)}"
            : $"{file.Data.Length.ToString("N0", culture)} bytes";
        var bodies = file.BodyNames.Count == 0 ? "" : $"\nBodies written: {string.Join(", ", file.BodyNames.Select(n => n ?? "one with no name of its own"))}.";
        // What the maker hid in Swarf's view isn't the graph's: written all the same, and said, as the app would leave it out
        // (Exports.Hidden: the bodies hidden of the node written, as the view draws it selected).
        var hidden = kind == ShapeFormat.Csv ? [] : Exports.Hidden(maker with { Selected = null }, kind, file.Node).Select(b => b.Name).ToList();
        var hiddenNote = hidden.Count == 0 || ShapeExport.IsOutline(kind) ? ""
            : $"\nIt holds every body of the graph, the {(hidden.Count == 1 ? "body" : $"{hidden.Count} bodies")} the maker has hidden in Swarf's view included ({string.Join(", ", hidden)}): Swarf's own export would leave {(hidden.Count == 1 ? "it" : "them")} out.";
        return $"Wrote node {Addresses.Of(s.Graph, file.Node)}'s result as {ShapeExport.TypeName(kind)} to {full} ({size}).{bodies}{hiddenNote}" +
               string.Concat(file.Noted.Select(n => $"\nNOTE {n.Message} ({n.Code}){(n.Try is { } t ? $"\n  Try: {t}" : "")}")) +
               string.Concat(file.Warnings.Select(w => $"\n{(w.Grave ? "WARNING, AS SERIOUS AS AN ERROR:" : "WARNING")} {w.Message} ({w.Code}){(w.Try is { } t ? $"\n  Try: {t}" : "")}{(w.Detail is { } d ? $"\n  Kerf: {d}" : "")}")) +
               string.Concat(file.Remarks.Select(r => $"\nNOTE {r}"));
    }

    /// <summary>
    /// Whether a file already there is one Swarf wrote, of the format, by Swarf's mark in it (<see cref="ShapeExport.Mark"/>):
    /// a 3MF's Application metadata, a binary STL's header, a glTF's generator, a comment at a STEP's, an SVG's or a DXF's start, the line before a BREP's. Anything else
    /// (a slicer's project 3MF, an STL from elsewhere, an ASCII STL, which Swarf never writes) can't be told for one of
    /// Swarf's, so it is never written over.
    /// </summary>
    internal static bool IsSwarfs(string path, ShapeFormat format)
    {
        try
        {
            if (format == ShapeFormat.ThreeMf)
            {
                using var zip = new System.IO.Compression.ZipArchive(File.OpenRead(path));
                if (zip.GetEntry("3D/3dmodel.model") is not { Length: < 1_000_000_000 } model)
                {
                    return false;
                }

                using var reader = new StreamReader(model.Open());
                var start = new char[2048];
                var read = reader.ReadBlock(start, 0, start.Length);
                return new string(start, 0, read).Contains($"<metadata name=\"Application\">{ShapeExport.Mark}</metadata>", StringComparison.Ordinal);
            }

            if (format == ShapeFormat.Gltf)
            {
                return GlbGenerator(path) == ShapeExport.Mark;
            }

            var head = new byte[512];
            int count;
            using (var stream = File.OpenRead(path))
            {
                count = stream.Read(head, 0, head.Length);
            }

            var text = Encoding.ASCII.GetString(head, 0, count);
            return format switch
            {
                ShapeFormat.Stl => text.StartsWith(ShapeExport.StlHeader, StringComparison.Ordinal),
                ShapeFormat.Step => text.StartsWith("ISO-10303-21;", StringComparison.Ordinal) && text.Contains(ShapeExport.StepMark, StringComparison.Ordinal),
                ShapeFormat.Brep => text.StartsWith(ShapeExport.BrepMark + "\n", StringComparison.Ordinal),
                ShapeFormat.Svg => text.Contains(ShapeExport.SvgMark, StringComparison.Ordinal),
                // A CSV holds no mark, as a spreadsheet would show it: told by the heading, in either of a document's units.
                ShapeFormat.Csv => NumberUnit.DocumentLengths.Any(u => Encoding.UTF8.GetString(head, 0, count).TrimStart('\uFEFF').StartsWith(Bills.Heading(u.Key) + "\r\n", StringComparison.Ordinal)),
                ShapeFormat.Dxf => text.Replace("\r", "", StringComparison.Ordinal).StartsWith("999\n" + ShapeExport.Mark + "\n", StringComparison.Ordinal),
                _ => false,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>The program a .glb says made it (its asset's generator), or null where the file isn't a .glb that says one.
    /// Its JSON is read whole, as the generator may stand anywhere in it, and never past what an export of Swarf's holds.</summary>
    private static string? GlbGenerator(string path)
    {
        using var stream = File.OpenRead(path);
        var head = new byte[20];
        if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length || !head.AsSpan(0, 4).SequenceEqual("glTF"u8) ||
            !head.AsSpan(16, 4).SequenceEqual("JSON"u8))
        {
            return null;
        }

        var length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(12));
        if (length > 64_000_000 || length > stream.Length - head.Length)
        {
            return null;
        }

        var json = new byte[length];
        stream.ReadExactly(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("asset", out var asset) && asset.ValueKind == JsonValueKind.Object &&
                   asset.TryGetProperty("generator", out var generator) && generator.ValueKind == JsonValueKind.String ? generator.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Whether a file is read-only to this user: marked so, or, on a Mac and Linux, with no write for its owner.</summary>
    internal static bool ReadOnly(string path) =>
        new FileInfo(path).IsReadOnly || (!OperatingSystem.IsWindows() && !File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserWrite));
}
