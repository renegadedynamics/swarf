using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// The commands (C15): pure functions from one state to the next. Each change to the graph is one undo step. A command
/// that changes nothing returns the same state, so the store can tell. Nodes can be anywhere in the tree: in blocks
/// (C8), or in a function's body.
/// </summary>
public static partial class Commands
{
    /// <summary>How many graphs undo keeps.</summary>
    public const int UndoDepth = 500;

    // ----- Changing the graph

    /// <summary>
    /// Sets the document's length unit (D8 of docs/format-4.md): what a bare number typed into a length means from now
    /// on, and what lengths are shown in. An edit to the document, undone as any is. No number already in the graph
    /// changes, since each keeps the unit it was typed in, so the model doesn't change either.
    /// </summary>
    public static AppState SetLengthUnit(AppState s, NumberUnit unit) =>
        s.Graph.Settings.Length == unit || !NumberUnit.DocumentLengths.Contains(unit)
            ? s
            : Edit(s, s.Graph with { Settings = s.Graph.Settings with { Length = unit } }, s.Selected);

    /// <summary>
    /// Sets what the document's exports are made to (D18 of docs/format-4.md): an edit to the document, undone as any is,
    /// and never a side effect of exporting. A setting that can't be one (<see cref="ExportSettings.Problem"/>) changes
    /// nothing; the caller says why.
    /// </summary>
    public static AppState SetExport(AppState s, ExportSettings export) =>
        s.Graph.Settings.Export.Equals(export) || ExportSettings.Problem("tolerance", export.Tolerance) is not null ||
        ExportSettings.Problem("angle", export.Angle) is not null
            ? s
            // Set with nothing selected (the inspector shows them then), and left so: a setting isn't a node to select.
            : Edit(s, s.Graph with { Settings = s.Graph.Settings with { Export = export } }, s.Selected) with { Selection = s.Selection };

    /// <summary>
    /// Sets which way up the part prints, and whether exports turn it so (draft 27): an edit to the document, undone as
    /// any is. It changes no node and no result, only what the print checks measure against and what an export writes.
    /// </summary>
    public static AppState SetPrint(AppState s, PrintSettings print) =>
        s.Graph.Settings.Print.Equals(print)
            ? s
            : Edit(s, s.Graph with { Settings = s.Graph.Settings with { Print = print } }, s.Selected) with { Selection = s.Selection };


    /// <summary>
    /// Puts a row into the document's table (D18): one of the maker's own, or a row of the app's changed. An ordinary
    /// edit, undoable, and it changes every node that reads the row: one place to open every M3 hole by a tenth for a
    /// printer that prints tight.
    /// </summary>
    /// <remarks>A figure changed and the source left as it was makes the source say the row was edited, and from what
    /// (<see cref="Rows.Marked"/>), in the same step.</remarks>
    public static AppState SetRow(AppState s, TableKind kind, TableRow row)
    {
        if ((s.Graph.Row(kind, row.Key) ?? s.Library.Row(kind, row.Key)) is { } was)
        {
            row = Rows.Marked(was, row);
        }

        return Equals(s.Graph.Row(kind, row.Key), row) ? s : Edit(s, s.Graph.WithRow(kind, row), s.Selected);
    }

    /// <summary>Takes a row out of the document's table (D18): one nothing names, which the maker removes from the
    /// document's table; a row a node names is left, since its holes would fail. An edit, undoable.</summary>
    public static AppState RemoveRow(AppState s, TableKind kind, string key) =>
        s.Graph.Row(kind, key) is null || Rows.Named(s.Graph, Registry.Default).Contains((kind, key)) ? s : Edit(s, s.Graph.WithoutRow(kind, key), s.Selected);

    /// <summary>Copies the app's row of this key into the document's table, where the document hasn't one (a file that
    /// names a size it has no row for: D18's "Add M5 from Swarf's table"). Nothing if the app hasn't it either.</summary>
    public static AppState AddRow(AppState s, TableKind kind, string key) =>
        s.Graph.Row(kind, key) is null && s.Library.Row(kind, key) is { } row ? Edit(s, s.Graph.WithRow(kind, row), s.Selected) : s;

    /// <summary>
    /// What a command says, refusing, where a graph holds one id twice (<see cref="Graph.HeldTwice"/>), naming the node; null
    /// where it doesn't. No file can hold such a graph, so only a fault in Swarf can have made it: said as one, never as the
    /// maker's mistake.
    /// </summary>
    public static string? HeldTwice(Graph graph) => graph.HeldTwice() is { } id
        ? $"Swarf didn't make that change: the graph holds two nodes with one id ({Tree.Label(graph, id)}), which no file can hold, " +
          "so nothing that finds a node by its id can be trusted in it. This is a fault in Swarf, not something you did; please report it, and undo " +
          $"the last change. ({Core.Values.FaultCodes.HeldTwice})"
        : null;

    /// <summary>A new graph, one undo step later; the selection kept if its node survives. What the edit changed
    /// besides the node it was about (<see cref="Told"/>) replaces what was said before; an edit that says nothing
    /// leaves what was said, so an account on screen isn't lost to the next click (each of its changes says, when put
    /// back, whether it still applies).</summary>
    public static AppState Edit(AppState s, Graph graph, NodeId? select = null, Told? told = null)
    {
        if (ReferenceEquals(graph, s.Graph))
        {
            return s;
        }

        // A graph holding an id twice, before the edit or after it, can't be edited soundly: every table keyed by id, and
        // every question of where a node is, would answer for one of the two. It is Swarf's fault, never the maker's, as
        // no file can hold one: refused, saying so, rather than thrown or made.
        if ((HeldTwice(s.Graph) ?? HeldTwice(graph)) is { } twice)
        {
            return s with { Refusal = twice };
        }

        // A sketch's drawing and its model edges are stored of one moment (D11, C20): an edit that wrote positions into a
        // sketch any other way than through SketchCommands.Redrawn has its snapshot brought up to date under it, or, where
        // it can't be (the model above the sketch still being worked out), isn't made, saying why.
        var (inStep, refused) = SketchCommands.InStep(s, graph);
        if (inStep is null)
        {
            return s with { Refusal = refused };
        }

        graph = inStep;

        // A sketch the edit stored afresh against the model as it now is (it didn't follow its model edges there, so its
        // drawing is stored as it was beside them where they now are) is said, once, by this edit (D11, C20).
        if (SketchCommands.Afresh(s, graph) is { Count: > 0 } afresh)
        {
            told = (told ?? new Told()) with { Afresh = afresh };
        }

        // A maker's edit touches the nodes it changes: they lose the assistant's mark (C21). The assistant tools mark
        // the nodes they change after this, in the same undo step.
        graph = Marks.Touched(s.Graph, graph);

        // Every selector's memory where it belongs (C14, 3 December 2026): expect outside every loop and function, a case
        // for each pass and call inside one, each way leading where it is written; moved with what an edit moved, dropped
        // with what it took away, in this undo step (Cases.Kept: one pass, for every edit, present and to come).
        // The instances the maker sees, as last worked out (while a choice is made the results are a click behind, but the
        // instance seen is the same; each way is checked against the graph as it now stands).
        // Before any of that, an edge or a face the edit gives where an axis goes is written in with the way it runs (AxisWays), so
        // its selector is where it will stay.
        (graph, var owed) = AxisWays.Edited(s, graph, Registry.Default);
        var gave = Takings.Gave(s);
        // First, what each node remembers of its own rule (Takings): there, and afresh where its own inputs were chosen anew.
        graph = Takings.Kept(s.Graph, graph, Registry.Default, gave);
        graph = Cases.Kept(graph, shown: s.ShownInstances);
        told = Accounted(told, graph);

        // A size the edit names for the first time (a Hole given M5, a Choice node offering M3 or M4) is copied into the
        // document from the app's table, in the same step (D18), so the document holds every figure it reads.
        graph = Rows.CopiedIn(s.Graph, graph, s.Library, Registry.Default);
        // And an unedited row it leaves named by nothing goes, in the same step: undo brings it back (D18).
        graph = Rows.Dropped(s.Graph, graph, Registry.Default);

        // The exported method takes the graph's parameters as its arguments, in the graph's order (CSharpExport): an edit
        // that puts them in another order changes what the export means, so it is said (the review of F4: moving holes
        // above length turned Build(length, holes) into Build(holes, length) in silence).
        if (Reordered(s.Graph, graph) is { } order)
        {
            told = (told ?? new Told()) with { Parameters = order };
        }

        // Whatever the edit, a node it left with a result nothing uses is said, by name (D2, rule 4: the review of F5,
        // where a fillet of plate added after the hole was drilled gave the plate with no hole, and said nothing),
        // with the step of the edit's making that passed it over, where one did.
        if (Deleting.LeftUnused(s.Graph, graph, Registry.Default) is { Unused.Count: > 0 } left)
        {
            told = (told ?? new Told()) with { Unused = [.. told?.Unused ?? [], .. left.Unused.Except(told?.Unused ?? [])], Passing = left.By };
        }

        var editing = s.Editing is { } f && graph.Function(f) is null ? null : s.Editing;
        // Choosing in the view goes on through an edit of the same node's other inputs (its radius, typed beside the
        // picks), and ends with any other, keeping the rule shown (Choose.AfterEdit); the choice's own puts it back
        // (Choose.Rule).
        var choosing = Choose.AfterEdit(s, graph);
        // Last, what each selector remembers brought up to the graph before this edit (C14, Followings): it is no part of what the edit
        // did, so nothing above is told of it. An account names each selector as it then is, or its change couldn't be put back.
        graph = Followings.Kept(s, graph, gave, out var held);
        told = Accounted(told, graph);
        return s with
        {
            Graph = graph,
            WaysOwed = owed,
            History = new History(Pushed(s.History.Undo, new Step(s.Graph, s.Told) { True = held }), SchematiqList.Empty<Step>()),
            // The selection kept, what is gone dropped (Selecting.Kept); a command that selects another node selects it alone.
            Selection = select is null || select == s.Selected ? Kept(graph, s.Selection, editing) : NodeSelection.Of(Keep(graph, select, editing)),
            Picked = choosing is null ? new HashSet<ElementRef>() : s.Picked,
            Choosing = choosing,
            Editing = editing,
            // An edit that says nothing leaves what the last said, but never that a choice's picks were kept by number:
            // that is said once, by the step that kept them (Choose.Failed).
            Told = told ?? s.Told?.Inherited,
            // What sketch mode holds by Kerf's ids is checked against the sketch as the edit left it.
            Sketching = SketchCommands.Kept(s.Graph, graph, s.Sketching),
        };
    }

    /// <summary>The graph's parameters in their new order, where an edit put those it kept in another order; else null.</summary>
    private static IReadOnlyList<NodeId>? Reordered(Graph before, Graph after)
    {
        var was = before.Nodes.Where(n => n.IsParameter).Select(n => n.Id).ToList();
        var now = after.Nodes.Where(n => n.IsParameter).Select(n => n.Id).ToList();
        return was.Intersect(now).SequenceEqual(now.Intersect(was)) ? null : now;
    }

    /// <summary>The undo list with one more step, the oldest let go past <see cref="UndoDepth"/>.</summary>
    public static ISchematiqList<Step> Pushed(ISchematiqList<Step> undo, Step step)
    {
        undo = undo.Push(step);
        return undo.Count > UndoDepth ? undo.RemoveAt(0) : undo;
    }

    /// <summary>An operation by id: a built-in, or one of the graph's functions (C8).</summary>
    public static Operation? OperationOf(Graph graph, Registry registry, string id) =>
        id.StartsWith(Function.Prefix, StringComparison.Ordinal) && graph.Function(id) is { } f ? Functions.AsOperation(f) : registry.Find(id);

    /// <summary>
    /// A new node of an operation, filled in as a maker would expect (D2 of docs/format-4.md, rules 1 and 2). Its lead
    /// is a reference to the nearest thing above its place that gives what the lead takes, stored by id like any input
    /// (<see cref="Chains.Lead"/>): Numbers and selector nodes are stepped over, a block's first node is given what the
    /// block works on, and one in a function's body the function's first input. Where it needs edges or faces (a
    /// fillet's lead is its edges: D4), a selector of that solid's top ones, or the selection a selector node before it
    /// gives; a new selector node selects all of the nearest solid or sketch. Choosing none for the maker is a later
    /// step's (D7). A Join, Cut or Intersect takes its lead as its tool, and as its target the
    /// nearest solid above the tool that isn't on the tool's own chain (<see cref="Chains.Target"/>): the order makers
    /// build in, the body, then the tool, then Cut. The rest are the parameters' defaults; and a flow node's blocks.
    /// What nothing above fits is left missing, and the node says what it needs.
    /// </summary>
    private static Node NewNode(AppState s, Registry registry, Operation op, Spot spot, WorksOn? works = null)
    {
        var graph = s.Graph;
        // Where what it works on is said (a part's shape), that or nothing: never the next that fits.
        var lead = works?.On is not { } only ? Chains.Lead(graph, registry, op, spot) : WorksOn.Fits(op, only.Gives) ? only : null;
        var arguments = new List<(string Name, Argument Argument)>();
        // A closed shape is a profile, never a path (a Sweep after a sketch of faces): it fills the profile, and the lead is
        // left for the maker, saying what it needs.
        var profile = lead is { Gives: ValueKind.Sketch } && op.Parameters.FirstOrDefault(p => p.TakesClosedSketch && !p.Lead) is { } closed &&
                      ClosedOnly(s, lead.Node) ? closed : null;
        if (profile is not null)
        {
            arguments.Add((profile.Name, lead!.Reference));
            lead = null;
        }
        else if (lead is null && works?.On is { } shape)
        {
            if (WorksOn.GivenPicks(op, works.Picked))
            {
                // The edges or faces picked on it, for a lead that takes those and not the shape (a Sweep's path): the choice of them follows.
                profile = op.Lead!;
                arguments.Add((profile.Name, Selectors.Make(Selectors.Selecting(works.Picked!.Value), null, shape.Reference)));
            }
            else if (WorksOn.BaseBesideLead(op) is { } body && body.Accepts(shape.Gives))
            {
                profile = body;
                arguments.Add((body.Name, shape.Reference)); // a Hole's target, its place still to say
            }
        }

        foreach (var p in op.Parameters)
        {
            if (ReferenceEquals(p, profile))
            {
                continue;
            }

            // An option kept out of the way (an Extrude's Taper) is left out, and means its default; and a selection
            // another choice reveals (the face an Extrude goes up to) is left for the maker, since nothing chooses which
            // shape it is of, and the node says what it needs once it is used. So is one the node does without (where a curve
            // starts): a selector with nothing chosen would be an error in a node that needs none.
            if (p.Tucked || (p.Optional || p.OnlyWhen is not null) && Chain.IsSelection(p.Kind))
            {
                continue;
            }

            // A figure a choice reveals that the new node's own choice doesn't use (a Chamfer's Second length and Angle,
            // while it is Equal lengths) is left out too: written in, it would be a number in the file that does nothing.
            // Its default is given when the choice comes to use it. (A Hole writes its screw's figures as it always has; a
            // thread's or an insert's, which its Kind reveals, only when it is of that kind.)
            var given = arguments.ToDictionary(a => a.Name, a => a.Argument, StringComparer.Ordinal);
            if (p.OnlyWhen is not null && (op.Id != "op.hole" ? !op.Uses(p, given) : KindDecides(op, p) is { } decided && !op.Uses(decided, given)))
            {
                continue;
            }

            if (p.Table == TableKind.Screws && p.Default is ChoiceValue)
            {
                // A new Hole's first size suits the document's unit: an inch screw in an inch document (D18).
                arguments.Add((p.Name, new Literal(new ChoiceValue(Rows.FirstSize(graph.Settings)))));
            }
            else if (DefaultArgument(op, p, lead) is { } argument)
            {
                arguments.Add((p.Name, ThroughMiddle(s, p, lead) ?? argument));
            }
        }

        // A model edge (F11b), in a sketch: a selector of the solid the sketch is drawn on (or, on a plane, the nearest
        // solid above it, else the nearest node above it), with no rule (D7): nothing is chosen for the maker, and it says
        // so until an edge is picked or a rule chosen. Never of a node in the sketch, which has no edges of the model. With
        // nothing above the sketch at all there is nothing to take an edge of, and none is made (AddInto).
        if (op.Id == Core.Sketching.ModelEdges.Operation && spot.Owners is [.., (var sketch, _)] && sketch.Operation == Flow.Sketch &&
            (SketchCommands.Behind(s, sketch.Id).FirstOrDefault()?.Node ??
             (sketch.Arguments.GetValueOrDefault("plane") is Selector { Of: NodeReference on } ? on.Node : (NodeId?)null) ??
             Tree.Visible(s.Graph, sketch.Id).Where(v => !v.Owner).Select(v => (NodeId?)v.Node.Id).FirstOrDefault()) is { } solid)
        {
            arguments.RemoveAll(a => a.Name == Core.Sketching.ModelEdges.Of);
            arguments.Add((Core.Sketching.ModelEdges.Of, Selectors.Make(Core.Selection.Selects.Edges, null, new NodeReference(solid))));
        }

        // A part places a shape nothing places or works on yet, rather than whatever is nearest.
        if (op.Id == Flow.Part && PartsShape(graph, registry, op, spot) is { } unplaced)
        {
            arguments.RemoveAll(a => a.Name == op.Lead!.Name);
            arguments.Insert(0, (op.Lead!.Name, unplaced));
        }

        // A Boolean's target (rule 2): its lead is its tool, and its base the solid, or sketch, of the same kind that
        // the tool is joined to, cut from or intersected with.
        if (lead is not null && op.Chain is { Lead: { } tool, Base: { } @base, Combining: null } && tool != @base && op.Parameter(@base) is { } target &&
            target.Kind == op.Parameter(tool)?.Kind && Chains.Target(graph, registry, target, lead.Reference, spot) is { } found)
        {
            arguments.Add((target.Name, found));
        }

        var version = op.Id.StartsWith(Function.Prefix, StringComparison.Ordinal) ? 1 : op.Version;
        var node = Node.Create(op.Id, version, [.. arguments]);
        // A new sketch starts empty (D11 of docs/format-4.md): nothing is drawn for the maker, and sketch mode says what to
        // do first. (It started as a 40 × 20 rectangle, to delete.)
        return Flow.BlocksOf(op.Id) is { Count: > 0 } blocks ? node.WithBlocks([.. blocks.Select(b => Block.Of(b))]) : node;
    }

    /// <summary>
    /// The shape a new part places: the nearest above the assembly that no part of it places yet and no step works on (a box a
    /// fillet rounds is not the finished box), a solid or a mesh before another assembly (C36), which is as likely to have nothing to do with this one;
    /// with none, the last part's own again, as the next of several alike. Null where
    /// neither is there, and the nearest stands.
    /// </summary>
    private static Argument? PartsShape(Graph graph, Registry registry, Operation part, Spot spot)
    {
        var placed = spot.Nodes.Where(n => n.Operation == Flow.Part).Select(n => n.Arguments.GetValueOrDefault("shape")).OfType<Argument>().ToList();
        var used = new HashSet<NodeId>(graph.EveryNode().Where(n => n.Operation != Flow.Part).SelectMany(n => Core.Graphs.Apart.Uses(n.Arguments.Values)));
        used.UnionWith(Core.Graphs.Apart.Uses(placed));
        var free = Chains.Above(graph, registry, spot).Where(c => c.Gives is ValueKind.Part or ValueKind.Mesh or ValueKind.Assembly && c.Node is { } node && !used.Contains(node)).ToList();
        return (free.Find(c => c.Gives != ValueKind.Assembly) ?? free.FirstOrDefault())?.Reference ?? placed.LastOrDefault();
    }

    // Whether a node gives a sketch of faces and no open curves: read from a Sketch's own nodes (where its curves join, as
    // its result is made, so known before it is worked out), else from its result as shown. Unknown is no.
    private static bool ClosedOnly(AppState s, NodeId? node)
    {
        if (node is not { } id)
        {
            return false;
        }

        if (s.Graph.Find(id)?.Node is { Operation: Flow.Sketch } sketch)
        {
            return Core.Sketching.SketchInput.Of(sketch).Input is { } input && input.Profile.Count > 0 && input.Loose.Count == 0;
        }

        return s.ResultOf(id) is SketchValue { Sketch: var made } && made.Faces().Count > 0 && Core.Operations.Paths.LooseOf(made).Count == 0;
    }

    /// <summary>
    /// A plane that starts through the middle of the solid the new node works on (<see cref="Parameter.StartsThroughMiddle"/>:
    /// a split's), moved along its normal from the parameter's default to there, as an ordinary plane argument the maker
    /// sees and can change (XY + 5 mm). Worked out from the lead's result as it is shown; null where that isn't known
    /// yet, and the default stands (the split then says if its plane misses the solid).
    /// </summary>
    private static Argument? ThroughMiddle(AppState s, Parameter p, Chains.Candidate? lead)
    {
        if (!p.StartsThroughMiddle || p.Default is not PlaneValue { Key: not null } plane || lead?.Node is not { } node ||
            s.ResultOf(node) is not PartValue { Part: var part } || BuiltIn.ThroughMiddle(plane.Plane, part) is not { } along)
        {
            return null;
        }

        // To a hundredth of a millimetre: a figure a maker reads at a glance, and well inside any part's middle.
        return PlaneArguments.Join(new Literal(plane), new Literal(new NumberValue(Math.Round(along, 2), Dimension.Length)));
    }

    // Of a Hole's parameter, the one its Kind reveals that it depends on (itself, or the choice it hangs from: a thread's
    // Pitch hangs from its Thread), or null for one the Kind doesn't decide (a screw's figures from its Size, the Depth).
    private static Parameter? KindDecides(Operation op, Parameter p)
    {
        for (var at = p; at?.OnlyWhen is { } when; at = op.Parameter(when.Choice))
        {
            if (when.Choice == "kind")
            {
                return at;
            }
        }

        return null;
    }

    private static Argument? DefaultArgument(Operation op, Parameter p, Chains.Candidate? lead)
    {
        switch (p.Kind)
        {
            // Edges or faces: a selection the lead gives, or a selector of the solid it gives with no rule (D7 of
            // docs/format-4.md): nothing is chosen for the maker. A Fillet, a Chamfer, a Shell or a Draft gives its solid
            // unchanged and says so until edges or faces are picked or a rule chosen; the inspector offers rules, each
            // with what it would select (Selectors.Suggestions).
            // A lead that also takes what the lead gives (a Thicken after a sketch) takes it as it is: no selection is
            // involved, so nothing is chosen for the maker.
            case ValueKind.Edges or ValueKind.Faces when lead is not null && !(p.Lead && (lead.Gives == p.Kind || p.AlsoAccepts.Contains(lead.Gives))):
                return Selectors.Make(Selectors.Selecting(p.Kind), null, lead.Reference);
            // A lead that takes faces besides (an Extrude's profile, D12), given a solid: a selector of its faces with no
            // rule either (D7); the top faces are offered first among the rules (Selectors.Suggestions).
            case var _ when p.Lead && lead is not null && Chains.SelectsFaces(p, lead.Gives):
                return Selectors.Make(Core.Selection.Selects.Faces, null, lead.Reference);
            case var _ when p.Lead:
                return lead?.Reference ?? (p.Default is { } value ? Literals.Of(value) : null);
            // One of the sketch's own axes (a Revolve's Axis: the sketch's vertical, D10) is written as it is, so the file
            // says what it means and the axis follows the sketch wherever its plane goes.
            case var _ when p.DefaultFrame is { } frame:
                return frame;
            default:
                return p.Default is { } d ? Literals.Of(d) : null;
        }
    }

    /// <summary>Adds a node of an operation after the selected node, in the same block (or at the end of what is being
    /// edited), and selects it. What it changes besides is in <see cref="AppState.Told"/> (D2), to be said.</summary>
    /// <param name="s">The state.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="operation">The operation's id.</param>
    /// <param name="settle">Whether the node takes its base's place for everything below it now. An assistant sets
    /// its arguments first, and then calls <see cref="TakePlace"/>.</param>
    /// <param name="stem">What a name made for the node starts with, in place of its operation's.</param>
    /// <param name="given">Which inputs the caller sets itself after the add (an assistant), by name.</param>
    /// <param name="after">Whether the caller asked for it after the selected node in words (an assistant), which an assembly too then has it after.</param>
    public static AppState AddNode(AppState s, Registry registry, string operation, bool settle = true, string? stem = null, Func<string, bool>? given = null, bool after = false)
    {
        var op = OperationOf(s.Graph, registry, operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        if (op.Id == Flow.Part)
        {
            // A part goes in the assembly selected, or beside the part selected.
            if (AssemblyHere(s) is not { } assembly)
            {
                return s with { Refusal = NoAssembly };
            }

            if (assembly.Node.Id == s.Selected)
            {
                return AddInto(s, registry, operation, assembly.Node.Id, Flow.BlocksOf(Flow.Assembly)[0], settle, stem);
            }
        }

        if (op.Id == Flow.JointFrame)
        {
            return AddFrame(s, registry, op, settle, stem);
        }

        if (op.Id == Flow.Joint)
        {
            return AddJointNode(s, registry, op, settle, stem);
        }

        // What it works on, where a part or an assembly has a say in it.
        var works = WorksOn.For(s, registry, op, given, after);
        if (works.Refusal is { } refused)
        {
            return s with { Refusal = refused };
        }

        s = works.State;
        if (works.Above is { } above)
        {
            var before = NewNode(s, registry, op, Spot.Above(above));
            var put = Added(s, registry, s.Graph.InsertBefore(above.Node.Id, before), before, settle, stem);
            // Where it went is what a maker means by it, and that no part places it yet is the next step, not something to be told.
            return put.Told is { } told && (told with { Unused = [.. told.Unused.Where(id => id != before.Id)] }) is var rest ? put with { Told = rest.Any ? rest : null } : put;
        }

        // With several selected, below the last of them (Below).
        if (Below(s) is { } place)
        {
            var node = NewNode(s, registry, op, Spot.AfterNode(place), works);
            return Added(s, registry, s.Graph.InsertAfter(place.Node.Id, node), node, settle, stem);
        }

        var nodes = Tree.Nodes(s);
        var added = NewNode(s, registry, op, new Spot(nodes, nodes.Count - 1, [], Tree.Editing(s)));
        var graph = s.Editing is { } f ? s.Graph.InsertIntoFunction(f, nodes.Count, added) : s.Graph.Append(added);
        return Added(s, registry, graph, added, settle, stem);
    }

    /// <summary>Adds a node of an operation as the palette does (<see cref="AddNode"/>), and begins choosing its edges or faces where it needs them, the
    /// picks made before it kept where they are on what it works on (<see cref="WorksOn"/>).</summary>
    public static AppState AddOn(AppState s, Registry registry, string operation, Choose.Search? search = null) =>
        OperationOf(s.Graph, registry, operation) is { } op && WorksOn.For(s, registry, op) is { Refusal: null } on
            ? Choose.Added(on.State, AddNode(s, registry, operation), registry, search)
            : AddNode(s, registry, operation);

    /// <summary>Why a part can't be added: there is no assembly there to put it in.</summary>
    public const string NoAssembly = "Nothing was added: a part goes in an assembly. Select an assembly, or add one first.";

    /// <summary>The assembly a new node would go in or beside: the one selected, or the one the selected part (or number) is in; null where
    /// there is neither.</summary>
    public static NodePlace? AssemblyHere(AppState s) =>
        Below(s) is not { } at ? null
        : at.Node.Operation == Flow.Assembly ? at
        : at.Owners is [.., var (owner, _)] && owner.Operation == Flow.Assembly ? s.Graph.Find(owner.Id) : null;

    // A graph with a new node in it, finished, as one undo step: its target filled in where its faces or sketch lead
    // back to a solid (C22); a list's items still reached by the references that reached them; the node in its base's
    // place for everything below (rule 3); and any node named that now needs a name (D1).
    private static AppState Added(AppState s, Registry registry, Graph graph, Node node, bool settle, string? stem)
    {
        // A selector the new node holds remembers nothing yet: it is owed what it selects by this graph, whose own
        // evaluation pays it (Selectors, D6). Nothing is worked out here.
        graph = WithTarget(graph, registry, node.Id, keepResult: false);
        // A node put into a list moves the items after it down one: a reference to one of them by its place is written
        // again to reach the item it reached, as a move writes it.
        if (graph.Find(node.Id) is { Owners: [.., var (owner, _)] } && owner.Operation == Flow.List)
        {
            graph = References.Rewrite(s.Graph, graph).Graph;
        }

        Told? told = null;
        if (settle)
        {
            (graph, told) = Settled(graph, registry, node.Id, copy: false, stem);
        }

        return ExpandNew(Edit(s, PartNamed(Names.OnDemand(graph, registry), node.Id), node.Id, told), node);
    }

    // A new part is called after the shape it places (lid, then lid2), since a part's name is what an exported file and every message
    // about it use.
    private static Graph PartNamed(Graph graph, NodeId id)
    {
        if (graph.Find(id)?.Node is not { Operation: Flow.Part, Name: null } part || AssemblyShapes.Of(graph, part).Name is not { } shape)
        {
            return graph;
        }

        var name = shape[(shape.LastIndexOf('.') + 1)..];
        name = name.IndexOf('[', StringComparison.Ordinal) is > 0 and var item ? name[..item] : name; // an item of a list: bolts[2] is one of the bolts
        if (name.AsSpan().IndexOfAny("[]/") >= 0 || name.Length == 0)
        {
            return graph;
        }

        var taken = graph.NameNeighbours(id).Select(n => n.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        return graph.Replace(part.WithName(taken.Contains(name) ? NextFree(name, taken) : name));
    }

    // A part that places a shape inside a group by its name (design.lid) places what a new step makes of it there. A path from outside is
    // otherwise left as it is (Chains.TakePlace), but a part shows that shape and is what the maker clicked, so left alone it would go on
    // showing the shape as it was.
    private static (Graph Graph, IReadOnlyList<InputChange> Changes) PartsFollow(Graph graph, Registry registry, NodeId id, IReadOnlyList<InputChange> changes, string? stem)
    {
        if (HandingOn.BaseOf(graph, registry, graph[id]) is not (_, NodeReference { Node: var taken }))
        {
            return (graph, changes);
        }

        var followed = changes.ToList();
        foreach (var part in graph.EveryNode().Where(n => n.Operation == Flow.Part).ToList())
        {
            if (part.Arguments.GetValueOrDefault("shape") is PathReference { Steps: [.., NameStep] } path && HandingOn.Resolve(graph, path) is { Left.Count: 0 } reached && reached.Target == taken)
            {
                graph = graph.EnsureNamed(id, stem ?? OperationOf(graph, registry, graph[id].Operation)?.NameStem ?? "node");
                var now = path with { Steps = path.Steps.Take(path.Steps.Count - 1).Append(new NameStep(graph[id].Name!)).ToSchematiqList() };
                graph = graph.Replace(part.WithArgument("shape", now));
                followed.Add(new InputChange(part.Id, "shape", path, now));
            }
        }

        return (graph, followed);
    }

    // A node just added, in its place: what below it now uses it (rule 3), what its block's owner now gives, and
    // whether nothing uses it; and the node named, where that is said, since a message names it (D1: names on demand).
    private static (Graph Graph, Told? Told) Settled(Graph graph, Registry registry, NodeId id, bool copy, string? stem = null)
    {
        var (placed, changes) = copy ? (graph, []) : Chains.TakePlace(graph, registry, id);
        if (!copy)
        {
            (placed, changes) = PartsFollow(placed, registry, id, changes, stem);
        }

        var told = new Told
        {
            Node = id, Copy = copy, Changes = changes, Owner = Chains.Decides(placed, registry, id),
            Unused = changes.Count == 0 && Deleting.Unused(placed, registry, id) ? [id] : [],
        };
        if (!told.Any)
        {
            return (placed, null);
        }

        var node = placed[id];
        return (placed.EnsureNamed(id, stem ?? OperationOf(placed, registry, node.Operation)?.NameStem ?? "node"), told);
    }

    /// <summary>
    /// Puts a node, already in the graph with its inputs set, in its base's place for everything below it (D2, rule 3),
    /// and says what that changed: for the assistant's tools, which add a node and then set what it is given. The same
    /// undo step as the edits before it, when they are one call.
    /// </summary>
    public static AppState TakePlace(AppState s, Registry registry, NodeId id)
    {
        if (s.Graph.Find(id) is null)
        {
            return s;
        }

        var (graph, told) = Settled(s.Graph, registry, id, copy: false);
        graph = Names.OnDemand(graph, registry);
        return ReferenceEquals(graph, s.Graph) ? (told is null ? s : s with { Told = told }) : Edit(s, graph, s.Selected, told);
    }

    /// <summary>
    /// Puts back an input that an added step took over (D2, rule 4: "each can be put back from the message"): the
    /// inputs of one node that the account on screen changed are given what they had. Only while each is still as the
    /// account left it: one changed since (by hand, or by a later edit) is left alone, and <see cref="Applies"/> says so.
    /// One undo step; the rest of what was said stays said, and marked.
    /// </summary>
    /// <param name="s">The state.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="node">The node whose input is put back.</param>
    /// <param name="parameters">The inputs to put back.</param>
    public static AppState PutBack(AppState s, Registry registry, NodeId node, IReadOnlyCollection<string> parameters)
    {
        if (s.Told is not { } told || s.Graph.Find(node) is not { } place)
        {
            return s;
        }

        var back = told.Changes.Concat(told.Restored).Where(c => c.Node == node && parameters.Contains(c.Parameter) && Applies(s.Graph, c)).ToList();
        if (back.Count == 0)
        {
            return s;
        }

        var changed = place.Node;
        foreach (var change in back)
        {
            changed = change.Was is null ? changed with { Arguments = changed.Arguments.Remove(change.Parameter) } : changed.WithArgument(change.Parameter, change.Was);
        }

        var graph = Names.OnDemand(s.Graph.Replace(changed), registry);
        var left = told with { Changes = [.. told.Changes.Except(back)], Restored = [.. told.Restored.Except(back)] };
        // With nothing using it any more, that is the news.
        left = left with { Unused = left.Node is { } added && left.Changes.Count == 0 && Deleting.Unused(graph, registry, added) ? [added] : left.Unused };
        var edited = Edit(s, graph, s.Selected, left);
        return left.Any ? edited : edited with { Told = null };
    }

    // An account is worked out before Cases.Kept puts each selector's memory where it belongs (its expect moved into a
    // case on entering a block, a case back into expect on leaving one, a copy's cases given it): a change it names
    // whose selector is now the same but for what it remembers names it as it now is, or the account would say an input
    // is what it isn't, and putting the change back would be refused as given something else since.
    private static Told? Accounted(Told? told, Graph graph)
    {
        if (told is null)
        {
            return null;
        }

        InputChange Now(InputChange change) =>
            graph.Find(change.Node)?.Node.Arguments.GetValueOrDefault(change.Parameter) is { } now && !Equals(now, change.Now) &&
            Selectors.SameButRemembered(now, change.Now)
                ? change with { Now = now }
                : change;

        IReadOnlyList<InputChange> All(IReadOnlyList<InputChange> changes) =>
            changes.Select(Now).ToList() is var mapped && mapped.SequenceEqual(changes) ? changes : mapped;

        return told with { Changes = All(told.Changes), Missing = All(told.Missing), Restored = All(told.Restored) };
    }

    /// <summary>Whether a change an account names is still as the account left it, so putting it back undoes just that
    /// change: false once the input has been given something else since.</summary>
    public static bool Applies(Graph graph, InputChange change) =>
        graph.Find(change.Node) is { } place && Selectors.SameButFilled(place.Node.Arguments.GetValueOrDefault(change.Parameter), change.Now);

    /// <summary>
    /// Swaps a Join's, a Cut's or an Intersect's target and tool (D2, rule 2; D13): for when the new node's guess, the
    /// node before as the tool, was the other way round. Its base is its target, so what took the old target's place
    /// below it (rule 3) goes back to the old target, where it is still as the add left it, and the new target's place
    /// is taken instead. Said, as the add was, each change able to be put back.
    /// </summary>
    public static AppState Swap(AppState s, Registry registry, NodeId id)
    {
        if (s.Graph.Find(id) is not { } place || Swappable(OperationOf(s.Graph, registry, place.Node.Operation)) is not var (tool, target))
        {
            return s;
        }

        var node = place.Node;
        var (wasTool, wasTarget) = (node.Arguments.GetValueOrDefault(tool), node.Arguments.GetValueOrDefault(target));
        if (Equals(wasTool, wasTarget))
        {
            return s;
        }

        var arguments = node.Arguments.Remove(tool).Remove(target);
        arguments = wasTarget is null ? arguments : arguments.SetItem(tool, wasTarget);
        arguments = wasTool is null ? arguments : arguments.SetItem(target, wasTool);
        var graph = s.Graph.Replace(node with { Arguments = arguments });

        // What the add re-pointed from the old target, found in its account: the one on screen, or the one kept with the
        // graph it made, further back in the history. Only what is still as the add left it goes back.
        var restored = new List<InputChange>();
        if (AddedAccount(s, id) is { } added)
        {
            foreach (var change in added.Changes.Where(c => c.Node != id && Applies(graph, c)))
            {
                var user = graph[change.Node];
                graph = graph.Replace(change.Was is null ? user with { Arguments = user.Arguments.Remove(change.Parameter) } : user.WithArgument(change.Parameter, change.Was));
                restored.Add(change with { Was = change.Now, Now = change.Was });
            }
        }

        var (placed, changes) = Chains.TakePlace(graph, registry, id);
        var told = new Told { Node = id, Changes = changes, Restored = restored };
        if (told.Any)
        {
            placed = placed.EnsureNamed(id, OperationOf(placed, registry, node.Operation)?.NameStem ?? "node");
        }

        var edited = Edit(s, Names.OnDemand(placed, registry), s.Selected, told.Any ? told : null);
        return told.Any ? edited : edited with { Told = null };
    }

    // The latest account of what took another's place for a node (its add, or a swap since), if it changed anything:
    // the one on screen, or one kept in the history.
    private static Told? AddedAccount(AppState s, NodeId id)
    {
        if (s.Told is { Node: { } now, Copy: false } told && now == id)
        {
            return told;
        }

        for (var i = s.History.Undo.Count - 1; i >= 0; i--)
        {
            if (s.History.Undo[i].Told is { Node: { } node, Copy: false } kept && node == id)
            {
                return kept;
            }
        }

        return null;
    }

    /// <summary>The two inputs Swap exchanges, for an operation that has them: a lead and a base of the same kind that
    /// are different inputs (a Boolean's tool and target), or null.</summary>
    public static (string Tool, string Target)? Swappable(Operation? operation) =>
        operation?.Chain is { Lead: { } tool, Base: { } target, Combining: null } && tool != target &&
        operation.Parameter(tool)?.Kind == operation.Parameter(target)?.Kind ? (tool, target) : null;

    /// <summary>
    /// Adds a starter sketch (docs/sketch-nodes.md, part 3): a sketch node holding a rectangle, circle, polygon (of so many
    /// sides), slot or rounded rectangle, fully constrained, its sizes named dimensions; where a node would be added (after
    /// the selected node, or at the end of a block), selected. One undo step.
    /// <para>
    /// With a sketch open in sketch mode, the shape is drawn into that sketch instead (<see cref="SketchCommands.Starter"/>),
    /// on its plane: a newcomer told to choose a starter while drawing on a face means it to be there, not on the bed in a
    /// sketch of its own. With one flat face picked, the app makes the starter's sketch on that face
    /// (<see cref="AddStarterOn"/>).
    /// </para>
    /// </summary>
    public static AppState AddStarter(AppState s, Registry registry, string kind, int sides = 6, (NodeId Owner, string Block)? into = null)
    {
        if (s.Sketching is { } open && s.Graph.Find(open.Node) is not null)
        {
            return SketchCommands.Starter(s, kind, sides);
        }

        var stem = StemOf(kind);
        return Starting(s, into is { } b ? AddInto(s, registry, Flow.Sketch, b.Owner, b.Block, stem: stem) : AddNode(s, registry, Flow.Sketch, stem: stem), kind, sides);
    }

    /// <summary>A starter sketch on one picked face (D11 of docs/format-4.md): the face, by its selector, is the sketch's
    /// plane, and the shape is centred on the sketch's origin, the model's origin dropped onto the face. One undo step.</summary>
    public static AppState AddStarterOn(AppState s, Registry registry, string kind, int sides, SelectorSteps steps, Expectation? expect, NodeId source) =>
        Starting(s, AddForSelection(s, registry, Flow.Sketch, Selects.Faces, steps, expect, source), kind, sides);

    // What a starter's sketch is named for: its shape's last word (rectangle1, slot2).
    private static string StemOf(string kind) => kind.Split(' ')[^1].ToLowerInvariant();

    // A new sketch just added (selected in `added`) given a starter's drawing, and named for its shape.
    private static AppState Starting(AppState s, AppState added, string kind, int sides)
    {
        if (ReferenceEquals(added.Graph, s.Graph))
        {
            return added; // refused, and why is said
        }

        if (added.Selected is not { } id || added.Graph.Find(id)?.Node is not { Operation: Flow.Sketch } node)
        {
            return s;
        }

        var empty = node.WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes));
        var starter = Core.Sketching.SketchNodes.WithText(empty, Core.Sketching.Starters.Of(kind, sides)).Sketch!;
        var named = added.Graph.Replace(starter).EnsureNamed(id, StemOf(kind));
        return added with { Graph = named };
    }

    /// <summary>Adds a node of an operation at the end of one of a node's blocks, and selects it.</summary>
    public static AppState AddInto(AppState s, Registry registry, string operation, NodeId owner, string block, bool settle = true, string? stem = null)
    {
        var op = OperationOf(s.Graph, registry, operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        if (s.Graph.Find(owner) is not { } place)
        {
            return s with { Refusal = "Nothing was added: the node it was to go into is no longer in the graph." };
        }

        if (Flow.Misplaced(op, place.Node.Operation) is { } misplaced)
        {
            return s with { Refusal = $"Nothing was added: {misplaced}." };
        }

        // What is above the new node: the block's nodes; then, from an empty block or one with nothing that fits, what
        // the block works on (an if, a switch or a loop: D3), or the nodes before the owner (a group, a list).
        var nodes = place.Node.Block(block)?.Nodes ?? SchematiqList.Empty<Node>();
        var node = NewNode(s, registry, op, new Spot(nodes, nodes.Count - 1, [.. place.Owners, (place.Node, block)], place.Function));
        // A model edge is always of a shape (its "of" is a selector, D11): with nothing above the sketch, there is none.
        if (op.Id == Core.Sketching.ModelEdges.Operation && !node.Arguments.ContainsKey(Core.Sketching.ModelEdges.Of))
        {
            return s with
            {
                Refusal = "No model edge was added: a model edge is an edge of a shape made before the sketch, and there is none above it. Make the " +
                          "part first, then pick its edge in sketch mode with Model edge.",
            };
        }

        return Added(s, registry, s.Graph.InsertInto(owner, block, nodes.Count, node), node, settle, stem);
    }

    /// <summary>
    /// Deletes a node, with its blocks (D2 of docs/format-4.md). Plain references to it become its base, where it has
    /// one and the kind fits: deleting a Fillet leaves the next step working on what the Fillet worked on. Every other
    /// use (a path into it, a use its base doesn't fit, any use of a node with no base) is taken away, and that input
    /// says what it needs: where a default would otherwise stand in unseen, as an explicit <see cref="Missing"/> input.
    /// A reference to a node that isn't there is never left in the graph. What it changed is in
    /// <see cref="AppState.Told"/>.
    /// <para>
    /// The app asks first when something uses the node, or the node decides what its block's owner gives
    /// (<see cref="Deleting.Plan"/>, <see cref="Deleting.Question"/>); an assistant's delete does the same without a
    /// question, and its reply lists every input changed or left missing.
    /// </para>
    /// </summary>
    public static AppState DeleteNode(AppState s, NodeId id, Registry? registry = null)
    {
        registry ??= Registry.Default;
        if (s.Graph.Find(id) is not { } place || Deleting.Plan(s.Graph, registry, id) is not { } plan)
        {
            return s;
        }

        // The next node in the same block, or the one before, or the block's owner.
        NodeId? next = place.Index + 1 < place.Nodes.Count ? place.Nodes[place.Index + 1].Id
            : place.Index > 0 ? place.Nodes[place.Index - 1].Id
            : place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : null;
        var graph = Names.OnDemand(plan.After, registry);
        return Edit(s, graph, next, plan.Told.Any ? plan.Told : null) with { Selected = next };
    }

    /// <summary>
    /// Duplicates a node, with its blocks (D2 of docs/format-4.md): a copy directly below the original, selected.
    /// Nothing takes the copy: it's a branch until the maker uses it. Every node in it has a new id; whatever referred
    /// to a node inside the original refers, in the copy, to that node's copy (references and paths, a block's
    /// references to its owner, a loop's variable, a sketch's constraints and dimensions, a selector's shape), and
    /// whatever referred outside still does. Each selector keeps its steps and what it selected when made. A named node's copy is named with the next free number (<c>holes2</c>);
    /// inside it, a group's and a sketch's nodes keep their names, which belong to the group or sketch, and the named
    /// nodes of an if's branches or a loop's body, which share the names around them, each take their next free
    /// number. A parameter's copy is a parameter; the assistant's marks aren't copied.
    /// </summary>
    public static AppState Duplicate(AppState s, Registry registry, NodeId id)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        var taken = s.Graph.NameNeighbours(id).Select(n => n.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (copy, ids) = CopyOf(place.Node, name => NextFree(name, taken), taken);
        var graph = s.Graph.InsertAfter(id, copy);
        // What the copied calls and loops remembered, given to the copies as it was (C14): a copy doesn't nag.
        graph = Cases.Kept(graph, ids, s.Graph);
        if (place.Owners.Count > 0 && place.Owners[^1].Owner.Operation == Flow.List)
        {
            graph = References.Rewrite(s.Graph, graph).Graph; // the items after it are one further down
            graph = KeptAsCopies(graph, registry, new Dictionary<NodeId, NodeId> { [copy.Id] = id });
        }

        (graph, var unheld) = Unheld(graph, registry, [copy]);
        var (settled, told) = Settled(graph, registry, copy.Id, copy: true);
        told = unheld is null ? told : (told ?? new Told { Node = copy.Id, Copy = true }) with { Said = unheld };
        return ExpandNew(Edit(s, Names.OnDemand(settled, registry), copy.Id, told), copy);
    }

    /// <summary>
    /// A node's copy, with its blocks (duplicate and paste, D2 of docs/format-4.md): every node a new id; whatever referred
    /// to a node inside the original refers, in the copy, to that node's copy (references and paths, a block's references
    /// to its owner, a loop's variable, a sketch's constraints and dimensions, a selector's shape); whatever referred
    /// outside still does. A name that lives among those round the copy is given by <paramref name="rename"/>; inside a
    /// group or a sketch of the copy, names are their own and kept. The assistant's marks aren't copied.
    /// </summary>
    /// <returns>The copy, and each old id with its new one.</returns>
    private static (Node Copy, IReadOnlyDictionary<NodeId, NodeId> Ids) CopyOf(Node original, Func<string, string> rename, HashSet<string> taken)
    {
        var ids = Deleting.Inside(original).ToDictionary(old => old, _ => NodeId.New());
        return (Copied(original, ids, name =>
        {
            name = rename(name);
            taken.Add(name);
            return name;
        }), ids);
    }

    /// <summary>A function's body copied, every node a new id from <paramref name="next"/> and every reference inside it
    /// following; names are the body's own, and kept.</summary>
    private static ISchematiqList<Node> CopiedBody(IReadOnlyList<Node> body, Func<NodeId> next)
    {
        var ids = body.SelectMany(Deleting.Inside).ToDictionary(old => old, _ => next());
        return body.Select(n => Copied(n, ids, null)).ToSchematiqList();
    }

    /// <summary>A node copied with the ids given, whatever referred inside the copy following them; a name among those
    /// round it is given by <paramref name="rename"/> (none: kept), and names inside a group or a sketch are kept.</summary>
    private static Node Copied(Node node, IReadOnlyDictionary<NodeId, NodeId> ids, Func<string, string>? rename)
    {
        var inner = rename is null || Flow.ScopesNames(node.Operation) ? null : rename;
        return node with
        {
            Id = ids[node.Id], Name = node.Name is { } name && rename is not null ? rename(name) : node.Name, ByAssistant = false,
            // A copy mark naming a node copied with it names that one's copy, as a reference does.
            CopyOf = node.CopyOf is { } of && ids.TryGetValue(of, out var copiedOf) ? copiedOf : node.CopyOf,
            Arguments = node.Arguments.ToSchematiqDictionary(a => a.Key, a => Mapped(a.Value), StringComparer.Ordinal),
            Blocks = node.Blocks.Select(b => b with { Nodes = b.Nodes.Select(n => Copied(n, ids, inner)).ToSchematiqList() }).ToSchematiqList(),
        };

        Argument Mapped(Argument argument) => argument switch
        {
            NodeReference r when ids.TryGetValue(r.Node, out var now) => new NodeReference(now),
            LoopVariable v when ids.TryGetValue(v.Loop, out var now) => new LoopVariable(now),
            PathReference p => p with { Root = Mapped(p.Root) },
            Call or Selector or ArgumentList => Nested.With(argument, Mapped),
            _ => argument,
        };
    }

    /// <summary>A node, and every node inside it, calling the functions <paramref name="calls"/> maps to in place of
    /// those it called.</summary>
    private static Node Calling(Node node, IReadOnlyDictionary<string, string> calls) => node with
    {
        Operation = calls.GetValueOrDefault(node.Operation, node.Operation),
        Blocks = node.Blocks.Select(b => b with { Nodes = b.Nodes.Select(n => Calling(n, calls)).ToSchematiqList() }).ToSchematiqList(),
    };

    /// <summary>Whether two functions are the same function: the same inputs, and bodies the same but for their nodes'
    /// ids (two documents made from the same example have the same function, each with ids of its own).</summary>
    public static bool SameFunction(Function a, Function b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        // Each written as a file would write it, its nodes numbered in order, and the two compared as text.
        static string Written(Function f)
        {
            var k = 0;
            // What its selectors remember for each call and pass is memory, not what the function is (C14): left out.
            var body = CopiedBody(f.Body, () => new NodeId($"n{k++}")).Select(Cases.Forgotten).ToSchematiqList();
            return GraphFile.Write(Graph.Of() with { Functions = [new Function(Function.Prefix + "f", "f", f.Inputs, body)] });
        }

        return Written(a) == Written(b);
    }

    /// <summary>
    /// Pastes a node copied or cut (<see cref="Clip"/>; F4 of docs/format-4.md): as duplicate makes a copy, after the
    /// selected node in its block (or at the end of what is being edited), selected. Nothing takes it: it's a branch
    /// until the maker uses it. A name free where it lands is kept (a cut node pasted keeps its name); one taken there
    /// takes its next free number. A reference out of the pasted nodes that can't be seen where they land (a node below,
    /// inside another's block, or in another document; a loop's count outside that loop; a function's input outside that
    /// function) is taken away, and that is said: where a default would stand in unseen, or the input may be left out, as a
    /// missing input saying why. A call means the function it called (function ids come from names, so another graph's
    /// function of the same name may be another function): where this graph has none of that name, the function comes
    /// with the call; where it has the same one, that is called; where it has another, the copy's comes too, under a
    /// free name, and that is said. Refused, saying why, where it can't go: a sketch's geometry outside a sketch, or
    /// anything but those and numbers into one.
    /// </summary>
    /// <returns>The state, and why it was refused (the state unchanged), or null.</returns>
    public static (AppState State, string? Refused) Paste(AppState s, Registry registry, Clip clip)
    {
        // The functions it calls, and those they call, as they were where it was copied from.
        var calls = new Dictionary<string, string>(StringComparer.Ordinal);
        var brought = new List<Function>();
        var broughtSaid = new List<BroughtFunction>();
        // The clip's nodes by id, once, each the first of its id in the tree's order (as a walk finds it): looked for one by
        // one, a group of n nodes pasted would be walked about n times over.
        var copied = new Dictionary<NodeId, Node>();
        foreach (var n in Tree.Flatten(clip.Nodes))
        {
            copied.TryAdd(n.Id, n);
        }

        foreach (var called in Tree.Flatten(clip.Nodes).Select(n => n.Operation).Distinct())
        {
            if (called.StartsWith(Function.Prefix, StringComparison.Ordinal) && Bring(called) is null)
            {
                return (s, $"It can't be pasted here: it calls the function {clip.From.Function(called)?.Name ?? called}, which this graph doesn't have.");
            }
        }

        // Where it goes: after the selected node (with several selected, the last of them), or at the end of the graph or
        // the function being edited. Several copied land together, in their order.
        var nodes = Tree.Nodes(s);
        var after = Below(s);
        // Beside an assembly, as anything added: parts go in the one selected, with the numbers copied with them, and shapes just above it, where its parts can place them.
        var assembly = WorksOn.Beside(s, registry);
        var held = assembly?.Node.Block(Flow.BlocksOf(Flow.Assembly)[0])?.Nodes;
        var into = held is not null && assembly!.Node.Id == after?.Node.Id && clip.Nodes.Any(n => n.Operation is Flow.Part or Flow.JointFrame or Flow.Joint) &&
                   clip.Nodes.All(n => OperationOf(clip.From, registry, n.Operation) is { } op && Flow.Misplaced(op, Flow.Assembly) is null);
        var neighbour = into ? held!.Count > 0 ? held[^1].Id : null : after?.Node.Id ?? (nodes.Count > 0 ? nodes[^1].Id : (NodeId?)null);
        var taken = neighbour is { } at ? s.Graph.NameNeighbours(at).Select(x => x.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var free = new FreeNames(taken);
        var (copies, ids) = CopiesOf(clip.Nodes, name => taken.Contains(name) ? (clip.Nodes.Count > 1 ? free.Next(name) : NextFree(name, taken)) : name, taken);
        copies = [.. copies.Select(c => Calling(c, calls))];
        var copy = copies[^1];
        var graph = s.Graph;
        foreach (var function in brought)
        {
            graph = graph.WithFunction(function);
        }

        graph = into ? copies.Aggregate(graph, (g, c) => g.InsertInto(assembly!.Node.Id, Flow.BlocksOf(Flow.Assembly)[0], g[assembly!.Node.Id].Blocks[0].Nodes.Count, c))
            : assembly is not null && (after is null || after.Node.Id == assembly.Node.Id) && !clip.Nodes.Any(n => n.Operation is Flow.Part or Flow.JointFrame or Flow.Joint or Flow.Assembly)
                ? copies.Aggregate(graph, (g, c) => g.InsertBefore(assembly.Node.Id, c))
            : after is not null ? graph.InsertAllAfter(after.Node.Id, copies)
            : s.Editing is { } f ? copies.Aggregate(graph, (g, c) => g.InsertIntoFunction(f, g.Function(f)!.Body.Count, c)) : copies.Aggregate(graph, (g, c) => g.Append(c));
        if (Moves.BlockProblem(graph, registry) is { } misplaced)
        {
            return (s, $"It can't be pasted here: {misplaced}.");
        }

        if (after is { Owners: [.., var (owner, _)] } && owner.Operation == Flow.List)
        {
            graph = References.Rewrite(s.Graph, graph).Graph; // the items after it are one further down
        }

        // A path out of the pasted nodes says the names of the graph it was copied from: a node it reached there and
        // renamed since is reached by the name it has now, as a rename rewrites every path that names it (C7).
        foreach (var pasted in ids.Values)
        {
            var node = graph[pasted];
            var arguments = node.Arguments;
            foreach (var (parameter, argument) in node.Arguments)
            {
                if (AsNow(argument) is var now && !ReferenceEquals(now, argument))
                {
                    arguments = arguments.SetItem(parameter, now);
                }
            }

            if (!ReferenceEquals(arguments, node.Arguments))
            {
                graph = graph.Replace(node with { Arguments = arguments });
            }
        }

        // What the pasted nodes use from outside them, written again from where they are now (inside the group it reached
        // into, plate, not parts.plate); and where it can't be seen from there, taken away.
        graph = References.Rewrite(graph, graph).Graph;

        // What the pasted nodes use from outside them, where it can't be seen from where they are now: taken away. A
        // reference to a node that holds the user means something else from inside it than from outside (from inside, a
        // loop or an if means what its block works on, and a group nothing), so a reference to a node that held the
        // original but doesn't hold the copy, or holds the copy but didn't hold the original, can't mean what it meant:
        // taken away too, never left to mean something else (the review of F4: ease, pasted out of the if it rounded
        // inside, would have rounded the if's output).
        var inside = ids.Values.ToHashSet();
        var back = ids.ToDictionary(e => e.Value, e => e.Key);
        var missing = new List<InputChange>();
        // What each pasted node can see, asked of one table made once for the graph (C7's walk, without listing it for
        // every node: a group of n nodes pasted would list about n² nodes seen). Only arguments change below, never where
        // a node stands, so the one table answers for the graph as it is changed.
        var sight = new Tree.Sight(graph);
        foreach (var id in inside)
        {
            var node = graph[id];
            var function = Tree.FunctionOf(graph, id);
            var operation = OperationOf(graph, registry, node.Operation);
            var arguments = node.Arguments;
            foreach (var (name, argument) in node.Arguments)
            {
                if (Seen(argument))
                {
                    continue;
                }

                var parameter = operation?.Parameter(name);
                var original = copied[back[id]];
                var was = original.Arguments.GetValueOrDefault(name) ?? argument;
                // A selector keeps its steps and what it selected (D4), as at a delete: whatever it referred to that
                // can't be seen here (its shape, a number a step takes) becomes the missing input that says why; and a
                // selector inside its steps (an "of" step's faces, D5) is kept so too, its own shape left missing.
                Selector Keep(Selector selector, Argument? copiedFrom) => selector.Following(inner =>
                {
                    if (Seen(inner))
                    {
                        return inner;
                    }

                    // What it was, as the graph it was copied from wrote it: the copy's contents are in the original's
                    // order.
                    var at = selector.Arguments.Select((content, i) => ReferenceEquals(content, inner) ? i : -1).Max();
                    var before = copiedFrom is Selector source && at >= 0 && source.Arguments.ElementAtOrDefault(at) is { } content ? content : inner;
                    return inner is Selector nested
                        ? Keep(nested, before)
                        : new Missing(NodeText.Argument(clip.From, registry, original.Id, before), What(before), Missing.NotWherePasted);
                });

                // A list written in item by item (a polyline's points) keeps every item that can be seen here, and leaves in
                // the place of each that can't the missing input that says what it was, as a delete does.
                ArgumentList Items(ArgumentList list) => new(list.Items.Select((item, k) =>
                {
                    var before = was is ArgumentList { Items: var had } && k < had.Count ? had[k] : item;
                    return Seen(item) ? item : new Missing(NodeText.Argument(clip.From, registry, original.Id, before), What(before), Missing.NotWherePasted);
                }).ToSchematiqList());

                // The edge or the face an axis is taken from is kept as one written straight in is, with its way.
                Argument? now = argument is Selector selector
                    ? Keep(selector, was)
                    : AxisWays.Taken(argument) is (Selector picked, _) && argument is Call axis
                    ? axis with { Arguments = axis.Arguments.SetItem(BuiltIn.AxisFrom(axis.Operation)!, Keep(picked, AxisWays.Taken(was)?.From)) }
                    : argument is ArgumentList written
                    ? Items(written)
                    : Deleting.Keeps(node, parameter)
                        ? new Missing(NodeText.Argument(clip.From, registry, original.Id, was, parameter), What(was), Missing.NotWherePasted)
                        : null;
                arguments = now is null ? arguments.Remove(name) : arguments.SetItem(name, now);
                missing.Add(new InputChange(id, name, argument, now));
            }

            if (!ReferenceEquals(arguments, node.Arguments))
            {
                graph = graph.Replace(node with { Arguments = arguments });
            }

            // Whether everything an argument refers to outside the pasted nodes can be seen from this one.
            bool Seen(Argument argument) => argument switch
            {
                NodeReference r => inside.Contains(r.Node) || sight.Sees(id, r.Node, owners: true) && References.Holds(graph, r.Node, id) == Held(r.Node),
                PathReference p => Seen(p.Root),
                LoopVariable v => inside.Contains(v.Loop) || References.Holds(graph, v.Loop, id),
                Input i => function?.Inputs.Any(x => x.Name == i.Name) == true,
                Call or Selector or ArgumentList => Nested.In(argument).All(Seen), // a call's own arguments, a selector's shape and what its steps take
                _ => true,
            };

            // Whether a node held this one's original where it was copied from.
            bool Held(NodeId owner) => References.Holds(clip.From, owner, back[id]);
        }

        // The rows the pasted nodes name come with them, as they were where they were copied (D18); where this document
        // has the size with other figures, its own stands, and that is said.
        (graph, var differ) = Rows.Brought(graph, registry, [.. inside, .. brought.SelectMany(f => Tree.Flatten(f.Body)).Select(n => n.Id)], clip.From);
        // A copy pasted into a List is as much a copy as Duplicate's, so kept as one where it is an earlier item's part
        // again; what was cut is the node moved, and is said as any item is.
        if (!clip.Cut)
        {
            graph = KeptAsCopies(graph, registry, clip.Nodes.ToDictionary(o => ids[o.Id], o => o.Id));
        }

        // What the copied calls and loops remembered, given to the copies (C14): from where it was copied, so a cut pasted is
        // a move. From another document, no body or loop here holds the same nodes, so nothing is given.
        graph = Cases.Kept(graph, ids, clip.From);
        var (settled, told) = copies.Count == 1 ? Settled(graph, registry, copy.Id, copy: true) : SettledCopies(graph, registry, copies);
        if (missing.Count > 0 || broughtSaid.Count > 0 || differ.Count > 0)
        {
            told = (told ?? new Told { Node = copy.Id, Copy = true }) with { Pasted = true, Missing = missing, Functions = broughtSaid, Rows = differ };
        }

        return (Selected(Edit(s, Followings.Pasted(s.Graph, Names.OnDemand(settled, registry), ids), copy.Id, told), copies), null);

        // What a call of a function in the clip's graph calls here: the same function, brought if this graph hasn't it,
        // or brought under a free name if this graph's of that name is another; null if the clip's graph hasn't it either.
        string? Bring(string id)
        {
            if (calls.TryGetValue(id, out var known))
            {
                return known;
            }

            var source = clip.From.Function(id);
            var here = s.Graph.Function(id);
            if (source is null)
            {
                return here is null ? null : calls[id] = id;
            }

            calls[id] = id; // what it calls is settled first, and a function can't call itself round again
            foreach (var inner in Tree.Flatten(source.Body).Select(n => n.Operation).Distinct())
            {
                if (inner.StartsWith(Function.Prefix, StringComparison.Ordinal) && Bring(inner) is null)
                {
                    return null;
                }
            }

            var meant = source with { Body = source.Body.Select(n => Calling(n, calls)).ToSchematiqList() };
            if (here is not null && SameFunction(here, meant))
            {
                return id;
            }

            // Brought, with ids of its own, as a copy's nodes have: the same document may hold the original's.
            var (bringing, name) = (id, source.Name);
            for (var n = 2; here is not null && (s.Graph.Function(bringing) is not null || brought.Any(b => b.Id == bringing) ||
                                                s.Graph.Functions.Any(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase))); n++)
            {
                name = source.Name + n.ToString(CultureInfo.InvariantCulture);
                bringing = NewFunctionId(s.Graph);
            }

            calls[id] = bringing;
            brought.Add(meant with { Id = bringing, Name = name, Body = CopiedBody(meant.Body, NodeId.New) });
            broughtSaid.Add(new BroughtFunction(bringing, here?.Name));
            return bringing;
        }

        // An argument of a pasted node with its paths' names as they are here now.
        Argument AsNow(Argument argument) => argument switch
        {
            PathReference path => References.NamedAsNow(clip.From, graph, path),
            Call or Selector or ArgumentList => Nested.With(argument, AsNow),
            _ => argument,
        };

        // What a reference that was taken away named, as the clip's graph called it.
        string What(Argument argument)
        {
            // A selector names its shape: the one thing it refers to.
            argument = argument is Selector selector ? selector.Of : argument;
            var target = argument switch
            {
                NodeReference r => r.Node,
                PathReference { Root: NodeReference r } => r.Node,
                LoopVariable v => v.Loop,
                _ => (NodeId?)null,
            };
            return target is { } t ? clip.From.Find(t)?.Node.Name ?? Tree.Label(clip.From, t)
                : argument is Input i ? $"the input {i.Name}" : "what it used";
        }
    }

    // A name's next free number: plate, plate2, plate3; fillet1, fillet2.
    private static string NextFree(string name, HashSet<string> taken)
    {
        var digits = name.Length;
        while (digits > 0 && char.IsAsciiDigit(name[digits - 1]))
        {
            digits--;
        }

        var stem = digits == 0 ? name : name[..digits];
        var n = digits < name.Length && digits > 0 && int.TryParse(name[digits..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number + 1 : 2;
        while (taken.Contains($"{stem}{n.ToString(CultureInfo.InvariantCulture)}"))
        {
            n++;
        }

        return $"{stem}{n.ToString(CultureInfo.InvariantCulture)}";
    }
    // Moving a node, within a block or into and out of one, is Moves': no move leaves the graph invalid, and
    // references are written again to keep working.

    /// <summary>Why a node can't have a name, or null if it can. Names are optional, not blank, and unique where they
    /// live: in the node's object, or in the graph (C7, scoped names).</summary>
    public static string? CheckName(Graph graph, NodeId id, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            // No name: but a node reached by its name from outside its group or sketch keeps one, since a path can name a
            // node only by its name, and taking it away would leave that path nothing to say (C7).
            return References.ByName(graph, id) is [var (user, _, path), ..] && graph.Find(id)?.Node.Name is { } was
                ? $"\"{was}\" can't be taken away: {Telling.Name(graph, user)} reaches this node by its name, as " +
                  $"{NodeText.Argument(graph, Registry.Default, user, path)}. Give it another name instead, or choose {Telling.Name(graph, user)}'s input again first."
                : null;
        }

        var clash = graph.NameNeighbours(id).FirstOrDefault(r => r.Id != id && string.Equals(r.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (clash is not null)
        {
            var label = Tree.Label(graph, clash.Id);
            return $"{char.ToUpperInvariant(label[0])}{label[1..]} is already called \"{clash.Name}\".";
        }

        // A unit's word after a number is its unit (D8), so a node called in could never be used as 2 in would read.
        if (name.Trim().ToLowerInvariant() is "mm" or "cm" or "m" or "in" or "ft" or "deg" or "degrees")
        {
            return $"\"{name.Trim()}\" can't be a name: it's a unit, and 2 {name.Trim()} is read as a number in it.";
        }

        if (Scopes.Reserved(name.Trim()))
        {
            return $"\"{name.Trim()}\" can't be a name: references start from it, to reach out of a group.";
        }

        // Inside a sketch, origin is the sketch's own origin (D11): its constraints name it so, and a point of the maker's
        // by that name would be two things by one name.
        if (string.Equals(name.Trim(), Core.Sketching.SketchNodes.Origin, StringComparison.OrdinalIgnoreCase) &&
            graph.Find(id) is { Owners: [.., var (owner, _)] } && owner.Operation == Flow.Sketch)
        {
            return $"\"{name.Trim()}\" can't be a name in a sketch: it's the sketch's own origin, the point (0, 0) on its plane, which its constraints hold things to.";
        }

        // Inside a sketch, an unnamed point, line, circle or arc goes by a name its text form gives it (circle_…), which its
        // constraints use: a node given that name would be two things by one name.
        if (graph.Find(id) is { Owners: [.., var (sketch, _)] } && sketch.Operation == Flow.Sketch &&
            Core.Sketching.SketchNodes.Names(sketch).FirstOrDefault(n => n.Key != id && string.Equals(n.Value, name.Trim(), StringComparison.OrdinalIgnoreCase)) is
                { Value: { } taken })
        {
            return $"\"{name.Trim()}\" can't be a name here: it's the name another of the sketch's points, lines, circles or arcs goes by in its drawing ({taken}).";
        }

        // A / or a closing bracket names a pattern's copy or an offset's curve in a sketch (row[2]/hole, C20), so no name has one.
        return name.Contains('.') || name.Contains('[') || name.Contains(']') || name.Contains('/')
            ? $"\"{name.Trim()}\" can't be a name: a dot, a / or a bracket reaches into a group, a list or a sketch's pattern (row[2]/hole)."
            : null;
    }

    public static AppState Rename(AppState s, NodeId id, string? name)
    {
        // A name that can't be changes nothing here: what asks for a rename (the graph's box, the assistants' tools) says why
        // from CheckName, which gives the words for every rule, a / or a bracket included.
        if (s.Graph.Find(id) is not { } place || CheckName(s.Graph, id, name) is not null)
        {
            return s;
        }

        var trimmed = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (place.Node.Name == trimmed)
        {
            return s;
        }

        // References to the node are by id and don't change; a path that reaches it by its name, into its group or its
        // sketch, is written again with the new one, in this one step (C7). What may name it where Swarf can't follow is
        // said (Told.Unfollowed).
        var (graph, _, unfollowed) = References.Renaming(s.Graph, id, trimmed);
        var told = unfollowed.Count > 0 && place.Node.Name is { } was ? new Told { Renamed = (id, was), Unfollowed = unfollowed } : null;
        return Edit(s, graph, told: told);
    }

    /// <summary>Sets one of a node's arguments (null removes it, so the parameter's default or a "missing" error shows).
    /// Given the registry, choosing to join, cut or intersect fills in a missing target as a new node would, in the same
    /// step.</summary>
    /// <param name="pickedAnew">Whether this gives an edge or a face afresh, as a pick does: the way kept beside it
    /// (<see cref="BuiltIn.WayBeside"/>) was the old one's, and is said anew of what is given now.</param>
    public static AppState SetArgument(AppState s, NodeId id, string parameter, Argument? argument, Registry? registry = null, bool pickedAnew = false)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        var node = place.Node;
        var current = node.Arguments.TryGetValue(parameter, out var a) ? a : null;
        // A selector given again with the shape and the steps it has is the selector it was: it keeps what it remembers
        // (and what it is owed). So setting an input as it reads, to change something else beside it, never accepts a
        // changed selection by accident; remembering anew is its own act (Remember).
        argument = argument is null ? null : Selectors.Keeping(current, argument);
        if (Equals(current, argument))
        {
            return s;
        }

        // One of a sketch's geometry (the inspector, the assistants' set): written through the one way a sketch is written,
        // so its drawing and its model edges are stored of one moment (D11); a model edge's stored place is never typed.
        // Refused, the graph is left as it is, and why is said (AppState.Refusal).
        if (place.Owners is [.., (var owner, Core.Sketching.SketchNodes.Nodes)] && owner.Operation == Flow.Sketch && Core.Sketching.SketchNodes.IsGeometry(node))
        {
            if (SketchCommands.ArgumentRefused(s, id, parameter, argument) is { } refused)
            {
                return s with { Refusal = refused };
            }

            // A line pattern's spacing (C20, draft 38): emptied, it is driven, and its step is stored from the spacing as it
            // is now, so nothing moves; given, the stored step goes, as nothing starts from it.
            double? step = null;
            if (parameter == "spacing" && Core.Sketching.SketchNodes.KindOf(node.Operation) == Core.Sketching.SketchNodes.PatternLine && argument is null &&
                node.Name is { } rule && SketchView.Of(s, owner.Id)?.Solution is { } now)
            {
                step = Core.Sketching.SketchDerived.StepOf(now, rule);
            }

            var (sketch, problem) = SketchCommands.Redrawn(s, owner.Id, (k, _) => Core.Sketching.SketchNodes.With(k, id, n =>
            {
                var changed = argument is null ? n with { Arguments = n.Arguments.Remove(parameter) } : n.WithArgument(parameter, argument);
                return parameter == "spacing" && Core.Sketching.SketchNodes.KindOf(n.Operation) == Core.Sketching.SketchNodes.PatternLine
                    ? Core.Sketching.SketchNodes.WithStep(changed, argument is null ? step : null) : changed;
            }));
            return sketch is null ? s with { Refusal = problem } : Edit(s, s.Graph.Replace(sketch));
        }

        var changed = argument is null
            ? node with { Arguments = node.Arguments.Remove(parameter) }
            : Given(node, parameter, argument, pickedAnew);
        var graph = s.Graph.Replace(changed);
        // A node the new input refers to is named if the row must name it (D1 of docs/format-4.md), in this step.
        return Edit(s, Names.OnDemand(registry is null ? graph : WithTarget(graph, registry, id, keepResult: true), registry ?? Registry.Default));
    }

    // A node given an argument; the way kept beside an edge or a face let go where another is given in its place.
    private static Node Given(Node node, string parameter, Argument argument, bool pickedAnew) =>
        (pickedAnew && BuiltIn.WayBeside(node.Operation, parameter) is not null && !Selectors.SameButRemembered(argument, node.Arguments.GetValueOrDefault(parameter))
            ? AxisWays.PickedAnew(node, parameter) : node).WithArgument(parameter, argument);

    // ----- Joining, cutting or intersecting (Extrude and Revolve: owner, 16 November 2026)

    /// <summary>
    /// Gives a node that can join, cut or intersect, and has no target, the solid its faces or sketch came from: through
    /// selectors (inline or nodes of their own) and sketches placed on faces. A new node (keepResult false) is then set to
    /// join, as most extrusions and revolutions are; with no such solid it stays a new solid, for the maker to choose.
    /// Never a guess: if the faces or sketch don't lead back to a solid, nothing is filled in.
    /// </summary>
    private static Graph WithTarget(Graph graph, Registry registry, NodeId id, bool keepResult)
    {
        var node = graph[id];
        // A target used only when combining (C22), or a solid that's always used, filled from the sketch (a hole node's).
        var target = OperationOf(graph, registry, node.Operation)?.FilledTarget;
        if (target is null || node.Arguments.ContainsKey(target.Name))
        {
            return graph;
        }

        // The faces or sketch it is made from; for a copy of a solid (mirror, pattern), the solid itself: joined to its copies.
        var from = (node.Arguments.GetValueOrDefault("profile") is { } profile and not Literal ? profile : null) ?? node.Arguments.GetValueOrDefault("faces") ?? node.Arguments.GetValueOrDefault("sketch") ?? node.Arguments.GetValueOrDefault("at") ?? node.Arguments.GetValueOrDefault("shape");
        // A surface mirrored is a surface on its own: there is nothing to join it to, not even the solid its curves came from.
        if (from is not null && OperationOf(graph, registry, node.Operation)?.OutputFollows is not null && Gives.Of(graph, registry, id, from) == ValueKind.Surface)
        {
            return graph;
        }

        // The solid may be an if, a switch or a loop the node is in: a reference to it means what its block works on, so
        // the target follows a later change of From and, in a loop, is each pass's running result.
        if (from is null || SolidBehind(graph, registry, id, from, 0) is not { } solid ||
            !Tree.Visible(graph, id).Any(v => v.Node.Id == solid && (!v.Owner || Flow.TakesFrom(v.Node.Operation))))
        {
            return graph;
        }

        var (named, argument) = SolidFrom(graph, registry, solid, id);
        var changed = named[id].WithArgument(target.Name, argument);
        if (!keepResult && target.OnlyWhen is { } when)
        {
            changed = changed.WithArgument(when.Choice, new Literal(new ChoiceValue(when.Options[0])));
        }

        return named.Replace(changed);
    }

    /// <summary>
    /// For the assistant's tools, after it has set a new node's arguments (<paramref name="given"/> says which, by name):
    /// the target worked out again from the faces or sketch it gave, unless it gave a target; and joining, unless it said
    /// what to do. A target given with no result joins. A hole node's solid is worked out again the same way.
    /// <para>
    /// A Join, Cut or Intersect given its tool and no target takes as its target the nearest solid above it that isn't
    /// on that tool's chain (D2, rule 2), not the one the new node guessed for the node before as its tool. Given a
    /// target and no tool, it keeps the node before as its tool, unless that is the target itself: a solid cut from
    /// itself is never what was meant, so the tool is left missing, and the node says so.
    /// </para>
    /// </summary>
    public static AppState Retarget(AppState s, Registry registry, NodeId id, Func<string, bool> given)
    {
        if (s.Graph.Find(id) is { } boolean && OperationOf(s.Graph, registry, boolean.Node.Operation) is { } operation && Swappable(operation) is var (tool, onto))
        {
            var arguments = boolean.Node.Arguments;
            if (given(tool) && !given(onto))
            {
                var found = arguments.TryGetValue(tool, out var with) ? Chains.Target(s.Graph, registry, operation.Parameter(onto)!, with, Spot.Above(boolean)) : null;
                arguments = found is null ? arguments.Remove(onto) : arguments.SetItem(onto, found);
            }
            else if (given(onto) && !given(tool) && Equals(arguments.GetValueOrDefault(tool), arguments.GetValueOrDefault(onto)))
            {
                arguments = arguments.Remove(tool);
            }

            return arguments.SequenceEqual(boolean.Node.Arguments) ? s : Edit(s, Names.OnDemand(s.Graph.Replace(boolean.Node with { Arguments = arguments }), registry));
        }

        if (s.Graph.Find(id) is not { } place || OperationOf(s.Graph, registry, place.Node.Operation)?.FilledTarget is not { } target)
        {
            return s;
        }

        var node = place.Node;
        var targetGiven = given(target.Name);
        var resultGiven = target.OnlyWhen is not { } when || given(when.Choice);
        if (!targetGiven)
        {
            node = node with { Arguments = node.Arguments.Remove(target.Name) };
        }

        if (!resultGiven && target.OnlyWhen is { } choice)
        {
            node = node with { Arguments = node.Arguments.Remove(choice.Choice) };
            if (targetGiven)
            {
                node = node.WithArgument(choice.Choice, new Literal(new ChoiceValue(choice.Options[0])));
            }
        }

        var graph = s.Graph.Replace(node);
        graph = targetGiven ? graph : WithTarget(graph, registry, id, keepResult: resultGiven);
        return graph.Equals(s.Graph) ? s : Edit(s, graph);
    }

    /// <summary>
    /// The node whose solid an argument of node <paramref name="at"/> comes from, if it comes from one, as a reference
    /// from <paramref name="at"/> names it. That is an if, a switch or a loop holding <paramref name="at"/> where the
    /// argument refers to it and it works on a solid: it means its From, or a loop's running result, and the node its
    /// From names would be only the first pass's solid (D3 of docs/format-4.md).
    /// </summary>
    private static NodeId? SolidBehind(Graph graph, Registry registry, NodeId at, Argument argument, int depth)
    {
        if (depth > 20)
        {
            return null; // a chain this long isn't one a maker built on purpose
        }

        return argument switch
        {
            // A selection is of its selector's shape (D4): the one reference there is to follow.
            Selector selector => SolidBehind(graph, registry, at, selector.Of, depth + 1),
            // A plane made of a face (D10): the solid behind the face.
            Call c when PlaneArguments.Through(c.Operation, c.Arguments) is { } input && c.Arguments.TryGetValue(input, out var face) => SolidBehind(graph, registry, at, face, depth + 1),
            NodeReference r when graph.Find(r.Node) is { } place && Flow.TakesFrom(place.Node.Operation) && References.Holds(graph, r.Node, at) => Owner(r.Node),
            NodeReference r when graph.Find(r.Node) is not null => SolidOf(r.Node),
            _ => null,
        };

        // An owner's From is followed only to learn what it works on (Tree.Meant): a solid, and the owner is the answer;
        // faces or a sketch, and the solid behind them, outside the owner, is. With no From, nothing is known.
        NodeId? Owner(NodeId owner)
        {
            if (Tree.Meant(graph, at, owner) is not { } meant || SolidOf(meant) is not { } solid)
            {
                return null;
            }

            return IsSolid(meant) ? owner : solid;
        }

        // What a node makes, as its operation states it (Operation.Gives): a Move of a sketch is no solid.
        ValueKind Gives(Node node) =>
            OperationOf(graph, registry, node.Operation)?.Gives(node.Arguments, argument => Chains.Gives(graph, registry, node.Id, argument)) ?? ValueKind.Any;

        bool IsSolid(NodeId source) =>
            graph.Find(source)?.Node is { } node && (Gives(node) == ValueKind.Part || node.Operation == Flow.Group);

        NodeId? SolidOf(NodeId source)
        {
            if (graph.Find(source)?.Node is not { } node)
            {
                return null; // a reference to a node that isn't in the graph: its node says so
            }

            if (Gives(node) == ValueKind.Part)
            {
                return source;
            }

            if (node.Operation == Flow.Group)
            {
                // A group's solid is its shape's (Flow.ShapeOf).
                return Flow.ShapeOf(node, registry.Find) is { } made ? SolidOf(made.Id) : null;
            }

            // A named selection: the shape its selector selects of.
            if (Selectors.In(node, null) is { } named)
            {
                return SolidBehind(graph, registry, source, named.Of, depth + 1);
            }

            // A sketch placed on a face, a plane made of one, a work plane: the solid behind the face (D10).
            return PlaneArguments.Through(node.Operation, node.Arguments) is { } input && node.Arguments.TryGetValue(input, out var face) ? SolidBehind(graph, registry, source, face, depth + 1) : null;
        }
    }

    /// <summary>Points an argument at another node it can see, naming that node first if it has no name (C7: a reference
    /// shows the name), in one undo step.</summary>
    public static AppState Reference(AppState s, Registry registry, NodeId id, string parameter, NodeId target, IReadOnlyList<PathStep>? path = null, bool pickedAnew = false)
    {
        if (s.Graph.Find(id) is null || s.Graph.Find(target) is null || !Tree.Visible(s.Graph, id).Any(v => v.Node.Id == target))
        {
            return s;
        }

        // The target is named if the node's row will have to name it (Names.OnDemand): always for a path into it, and
        // for a plain reference unless it is the node before, in an input the rail shows.
        Argument reference = path is { Count: > 0 } ? new PathReference(new NodeReference(target), path.ToSchematiqList()) : new NodeReference(target);
        var node = Given(s.Graph[id], parameter, reference, pickedAnew);
        return Edit(s, Names.OnDemand(s.Graph.Replace(node), registry));
    }

    /// <summary>A list written in item by item (<see cref="Parameter.Item"/>, a polyline's points) changed: given the list as
    /// the state holds it (none, where the input is something else now), the list it is to be. A node an item refers to is
    /// named, as any reference's is (C7), in the one undo step.</summary>
    public static AppState SetList(AppState s, Registry registry, NodeId id, string parameter, Func<IReadOnlyList<Argument>, IReadOnlyList<Argument>?> change)
    {
        if (s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        var held = place.Node.Arguments.GetValueOrDefault(parameter) as ArgumentList;
        if (change(held?.Items ?? (IReadOnlyList<Argument>)[]) is not { } items || held is not null && Literals.Same(held, new ArgumentList(items.ToSchematiqList())) ||
            items.SelectMany(i => Nested.All([i])).OfType<NodeReference>().Any(r => !Tree.Visible(s.Graph, id).Any(v => v.Node.Id == r.Node)))
        {
            return s;
        }

        return Edit(s, Names.OnDemand(s.Graph.Replace(place.Node.WithArgument(parameter, new ArgumentList(items.ToSchematiqList()))), registry));
    }

    // ----- Parameters, cases and functions (C8)

    /// <summary>
    /// Suppresses a node, or switches it back on (D2 of docs/format-4.md, "Suppress"): an ordinary edit, one undo step,
    /// which changes nothing but the node's switch, so switching it back on gives the graph it was. The model is then
    /// worked out without it, as a delete would leave it (<see cref="Suppressing"/>). A sketch's own geometry,
    /// constraints and dimensions can't be: refused, saying why, as the whole sketch can be.
    /// </summary>
    public static AppState Suppress(AppState s, NodeId id, bool suppressed)
    {
        if (HandingOn.WhyNot(s.Graph, id) is { } why)
        {
            return s with { Refusal = why };
        }

        // Already so: nothing to do, and that is said (a palette entry pressed twice), never done in silence.
        var place = s.Graph.Find(id)!;
        if (place.Node.Suppressed == suppressed)
        {
            return s with { Refusal = $"{Telling.Name(s.Graph, id)} is already {(suppressed ? "suppressed" : "on")}." };
        }

        return Edit(s, s.Graph.Replace(place.Node with { Suppressed = suppressed }));
    }

    /// <summary>Marks a number node as one of the graph's parameters, or not.</summary>
    public static AppState SetParameter(AppState s, NodeId id, bool parameter) =>
        s.Graph.Find(id) is { } place && place.Node.IsParameter != parameter ? Edit(s, s.Graph.Replace(place.Node with { IsParameter = parameter })) : s;

    /// <summary>Adds a case to a switch, before its default; nothing if the case is there already. Said (D2, as the
    /// review of F3b found): for that value the switch now gives what the new, empty case gives, its From, where it gave
    /// its default (unless that was empty too, and nothing changes).</summary>
    public static AppState AddCase(AppState s, NodeId id, string key)
    {
        if (s.Graph.Find(id) is not { } place || string.IsNullOrWhiteSpace(key) || place.Node.Block(Flow.CasePrefix + key.Trim()) is not null)
        {
            return s;
        }

        var node = place.Node;
        var cases = node.Blocks.Where(b => b.Name != Flow.Default).Append(Block.Of(Flow.CasePrefix + key.Trim()));
        var blocks = node.Block(Flow.Default) is { } d ? cases.Append(d) : cases;
        var graph = s.Graph.Replace(node with { Blocks = blocks.ToSchematiqList() });
        if (!Deleting.Differs(node, Block.Of(Flow.CasePrefix + key.Trim())))
        {
            return Edit(s, graph); // beside an empty default, an empty case gives what the default gave: nothing to say
        }

        return Edit(s, graph.EnsureNamed(id, "switch"), s.Selected, new Told { Case = new CaseChange(id, key.Trim(), Added: true) });
    }

    /// <summary>Removes one of a node's blocks (a switch's case), with its nodes, as one delete (D2): an input anywhere
    /// that used one of them is handed on or left missing as a delete does it, so nothing is left referring to a node
    /// that isn't there; and what that changed, with what the switch now gives for that case's value, is said
    /// (<see cref="Deleting.PlanCase"/>). The app asks first.</summary>
    public static AppState RemoveBlock(AppState s, NodeId id, string block, Registry? registry = null)
    {
        if (Deleting.PlanCase(s.Graph, registry ?? Registry.Default, id, block) is not { } plan)
        {
            return s;
        }

        return Edit(s, Names.OnDemand(plan.After, registry ?? Registry.Default), s.Selected, plan.Told);
    }

    /// <summary>A new function (C8), with one input, a solid, and no nodes yet; editing it starts.</summary>
    public static AppState NewFunction(AppState s, string name)
    {
        var id = NewFunctionId(s.Graph);

        var function = new Function(id, name, SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Empty<Node>());
        return Edit(s, s.Graph.WithFunction(function)) with { Editing = id, Selected = null };
    }

    /// <summary>
    /// A function's id, unique for the document's life as a node's is (C14, the second review of 3 December 2026): never
    /// made from its name, so a function deleted and another made with the same name can't take up what the first's
    /// calls and passes remembered (a selector's ways start with a function's id where its defaults are previewed).
    /// </summary>
    public static string NewFunctionId(Graph graph)
    {
        string id;
        do
        {
            id = Function.Prefix + NodeId.New().Value;
        }
        while (graph.Function(id) is not null);

        return id;
    }

    /// <summary>
    /// Shows one instance of a loop's or a function's body (C14, the code review's MUST 1): a pass ("pass 3 of 5"), a call,
    /// or a call in a pass, by its way; null for each loop's last pass. Not an edit: the view, worked out again. A call's
    /// way previews its function with that call.
    /// </summary>
    public static AppState Show(AppState s, string? way)
    {
        if (s.Showing == way)
        {
            return s;
        }

        var call = way is null ? null : Ways.Segments(way)[^1] is var last && Ways.AsPass(last) is null && s.Graph.Find(new NodeId(last)) is { Node: var n } &&
                   s.Graph.Function(n.Operation) is not null ? n.Id : (NodeId?)null;
        return s with { Showing = way, PreviewWith = call ?? s.PreviewWith, Choosing = null, Picked = new HashSet<ElementRef>() };
    }

    /// <summary>The pass after, or before, the one shown of the loop a node is in (or is), within those it ran; the same
    /// state at either end. What the inspector's Show pass buttons and the palette's do.</summary>
    public static AppState ShowPass(AppState s, NodeId node, int by)
    {
        var loop = s.Graph.Find(node) is { } place && Ways.IsLoop(place.Node.Operation) ? node
            : Ways.Container(s.Graph, node) is { } c && s.Graph.Find(new NodeId(c)) is { Node: var l } && Ways.IsLoop(l.Operation) ? l.Id : (NodeId?)null;
        if (loop is not { } id || !s.Passes.TryGetValue(id, out var count) || count == 0)
        {
            return s;
        }

        var shown = ShownPass(s, id) ?? count - 1;
        var next = Math.Clamp(shown + by, 0, count - 1);
        if (next == shown)
        {
            return s;
        }

        var around = s.ShownWay(id) is { } outer ? outer + "/" : "";
        return Show(s, $"{around}{Ways.Pass(null, id, next)}");
    }

    /// <summary>The pass of a loop shown: the one chosen, else the last it ran; null where it isn't worked out.</summary>
    public static int? ShownPass(AppState s, NodeId loop) =>
        s.ShownInstances.TryGetValue(loop.Value, out var way) && Ways.Segments(way)[^1] is var last && Ways.AsPass(last) is { } p ? p.Pass : null;

    /// <summary>Edits a function's body (or the graph again, with null), previewed with its first call.</summary>
    public static AppState EditFunction(AppState s, string? id) =>
        s.Editing == id || (id is not null && s.Graph.Function(id) is null)
            ? s
            : s with { Editing = id, Selected = null, Picked = new HashSet<ElementRef>(), Choosing = null, PreviewWith = null };

    /// <summary>Previews the function being edited with a call's inputs, or with <see cref="Tree.Defaults"/>. Choosing in
    /// the view ends, keeping the rule shown, as an edit elsewhere ends it: the shape it picks on is the preview's, and
    /// another preview shows another (D7). The picks go with it, as they were on that shape.</summary>
    public static AppState PreviewWith(AppState s, NodeId? choice) =>
        s.PreviewWith == choice ? s : s with { PreviewWith = choice, Choosing = null, Picked = new HashSet<ElementRef>() };

    /// <summary>
    /// Renames a function, or changes its inputs. Inputs' names are how calls give them and the body uses them, so they
    /// must be there and unique (a file with two alike is refused), and calls follow: a renamed input (one whose place
    /// is kept) is renamed in every call and in the body, and a removed one's argument leaves its calls, since a call
    /// giving an input its function hasn't got is refused on opening too. A body's use of a removed input becomes a
    /// missing input (<see cref="Missing"/>), saying what it was: a reference to an input that isn't there is never
    /// left in the graph (D2 of docs/format-4.md), and a file holding one is refused. What a removal changed is said
    /// (<see cref="AppState.Told"/>); the app asks first where a call gives the input (<see cref="PlanFunction"/>).
    /// </summary>
    public static AppState SetFunction(AppState s, Function function, Registry? registry = null)
    {
        if (PlanFunction(s.Graph, registry ?? Registry.Default, function) is not { } plan)
        {
            return s;
        }

        return Edit(s, plan.After, s.Selected, plan.Told.Any ? plan.Told : null);
    }

    /// <summary>
    /// What changing a function to <paramref name="function"/> would do (<see cref="SetFunction"/>), worked out first so
    /// the maker can be asked: the graph afterwards, and, where inputs are removed, every use in the body left missing
    /// and every call that gave one, which no longer does. Asked first only where a call gave a removed input: the
    /// maker chose what that call is given. Null if the change can't be made or changes nothing.
    /// </summary>
    public static Deletion? PlanFunction(Graph graph, Registry registry, Function function)
    {
        if (graph.Function(function.Id) is not { } old || old == function ||
            function.Inputs.Any(i => string.IsNullOrWhiteSpace(i.Name)) ||
            function.Inputs.Select(i => i.Name).Distinct(StringComparer.Ordinal).Count() != function.Inputs.Count)
        {
            return null;
        }

        var renamed = old.Inputs.Count == function.Inputs.Count
            ? old.Inputs.Zip(function.Inputs).Where(p => p.First.Name != p.Second.Name).ToDictionary(p => p.First.Name, p => p.Second.Name, StringComparer.Ordinal)
            : [];
        var kept = function.Inputs.Select(i => i.Name).ToHashSet(StringComparer.Ordinal);
        var removed = old.Inputs.Select(i => i.Name).Where(n => !renamed.ContainsKey(n) && !kept.Contains(n)).ToList();
        var body = renamed.Count == 0 ? function.Body : WithInputsRenamed(function.Body, renamed);
        var after = graph.WithFunction(function with { Body = body });
        var missing = new List<InputChange>();
        after = after.WithFunction(function with { Body = WithoutInputs(after, body, kept, missing) });
        var given = false;
        foreach (var call in Tree.AllNodes(after).Where(n => n.Operation == function.Id).ToList())
        {
            var arguments = call.Arguments
                .Select(a => (Name: renamed.GetValueOrDefault(a.Key, a.Key), Argument: a.Value))
                .Where(a => kept.Contains(a.Name))
                .ToSchematiqDictionary(a => a.Name, a => a.Argument, StringComparer.Ordinal);
            foreach (var (name, argument) in call.Arguments.Where(a => removed.Contains(a.Key)))
            {
                // The call gave it: the maker chose what it is given, and that choice goes.
                missing.Add(new InputChange(call.Id, name, argument, null));
                given = true;
            }

            if (!arguments.SequenceEqual(call.Arguments))
            {
                after = after.Replace(call with { Arguments = arguments });
            }
        }

        var what = removed.Count == 1 ? $"{function.Name}'s input {removed[0]}" : $"{function.Name}'s inputs {Telling.Listed(removed).Replace(" or ", " and ", StringComparison.Ordinal)}";
        var told = new Told { Deleted = removed.Count == 0 ? null : what, Gone = "removed", Missing = missing };
        return new Deletion(null, what, after, told) { Asks = given, Verb = "Remove" };
    }

    // A function's body with every use of an input it no longer has taken away, as a delete takes a use away (D2): an
    // input with no default is left out, and its node says what it needs; one a default would stand in for unseen, or
    // a sketch's dimension that would measure where it drove (Deleting.Keeps), becomes a missing input, saying what it
    // was. An expression goes whole, a vector's number alone, and a selector keeps its steps and what it selected, what
    // it took from the input (its shape, a number a step takes) becoming a missing input. Each
    // input taken away is added to <paramref name="changes"/>.
    private static ISchematiqList<Node> WithoutInputs(Graph graph, ISchematiqList<Node> nodes, HashSet<string> kept, List<InputChange> changes)
    {
        bool Uses(Argument a) => a switch
        {
            Input i => !kept.Contains(i.Name),
            PathReference p => Uses(p.Root),
            Call or Selector or ArgumentList => Nested.In(a).Any(Uses),
            _ => false,
        };

        string Removed(Argument a) => a switch
        {
            Input i => i.Name,
            PathReference p => Removed(p.Root),
            Call or Selector or ArgumentList => Nested.In(a).Where(Uses).Select(Removed).First(),
            _ => "",
        };

        Selector Kept(Selector selector) => selector.Following(inner =>
            inner is Selector nested ? Kept(nested)
            : Uses(inner) ? new Missing(NodeText.Argument(graph, Registry.Default, null, inner), $"the input {Removed(inner)}")
            : inner);

        ISchematiqDictionary<string, Argument> Without(Node node, Operation? operation, ISchematiqDictionary<string, Argument> arguments, bool top)
        {
            var result = arguments;
            foreach (var (name, a) in arguments)
            {
                if (!Uses(a))
                {
                    continue;
                }

                Argument? now;
                if (a is Selector selector)
                {
                    // What it took from the input (its shape, a number a step takes) is never left out (D4, D5): it
                    // says what it was, and that the input went. Anything else it refers to stays. A selector inside its
                    // steps (an "of" step's faces) is kept so too, at any depth: never replaced whole by a missing input,
                    // which no file can hold where a selector goes.
                    now = Kept(selector);
                }
                else if (a is Call call && HandingOn.HandsInto(call))
                {
                    now = call with { Arguments = Without(node, Registry.Default.Find(call.Operation), call.Arguments, top: false) };
                }
                else if (top ? !Deleting.Keeps(node, operation?.Parameter(name)) : operation?.Parameter(name) is null or { HasDefault: false, Optional: false })
                {
                    now = null;
                }
                else
                {
                    now = new Missing(NodeText.Argument(graph, Registry.Default, null, a), $"the input {Removed(a)}");
                }

                result = now is null ? result.Remove(name) : result.SetItem(name, now);
                if (top)
                {
                    changes.Add(new InputChange(node.Id, name, a, now));
                }
            }

            return result;
        }

        return nodes.Select(n => n with
        {
            Arguments = Without(n, OperationOf(graph, Registry.Default, n.Operation), n.Arguments, top: true),
            Blocks = n.Blocks.Select(b => b with { Nodes = WithoutInputs(graph, b.Nodes, kept, changes) }).ToSchematiqList(),
        }).ToSchematiqList();
    }

    private static ISchematiqList<Node> WithInputsRenamed(ISchematiqList<Node> nodes, IReadOnlyDictionary<string, string> renamed)
    {
        Argument Renamed(Argument a) => a switch
        {
            Input i when renamed.TryGetValue(i.Name, out var name) => new Input(name),
            PathReference p => p with { Root = Renamed(p.Root) },
            Call or Selector or ArgumentList => Nested.With(a, Renamed),
            _ => a,
        };

        return nodes.Select(n => n with
        {
            Arguments = n.Arguments.ToSchematiqDictionary(x => x.Key, x => Renamed(x.Value), StringComparer.Ordinal),
            Blocks = n.Blocks.Select(b => b with { Nodes = WithInputsRenamed(b.Nodes, renamed) }).ToSchematiqList(),
        }).ToSchematiqList();
    }

    /// <summary>
    /// The graph as it now is on disk, changed outside Swarf (by the swarf command line, say), taken in as one undo
    /// step and counted as saved. Not a maker's edit: the assistant's marks in it stay (C21).
    /// </summary>
    public static AppState Reloaded(AppState s, Graph graph)
    {
        var editing = s.Editing is { } f && graph.Function(f) is null ? null : s.Editing;
        return s with
        {
            Graph = graph,
            Saved = graph,
            History = new History(Pushed(s.History.Undo, new Step(s.Graph, s.Told)), SchematiqList.Empty<Step>()),
            Selection = Kept(graph, s.Selection, editing),
            Picked = new HashSet<ElementRef>(),
            Choosing = null,
            Editing = editing,
            Told = null,
            Sketching = SketchCommands.Kept(s.Graph, graph, s.Sketching),
        };
    }

    /// <summary>Accepts an assistant's node as it is: its mark goes (C21).</summary>
    public static AppState Accept(AppState s, NodeId id) =>
        s.Graph.Find(id) is { Node.ByAssistant: true } ? Edit(s, Marks.Set(s.Graph, [id], byAssistant: false)) : s;

    /// <summary>Accepts every node an assistant added or changed.</summary>
    public static AppState AcceptAll(AppState s) =>
        Marks.Marked(s.Graph) is { Count: > 0 } marked ? Edit(s, Marks.Set(s.Graph, marked, byAssistant: false)) : s;

    // ----- Undo and redo

    // Each brings back the graph with what was said of it: undoing an add that re-pointed inputs shows the account of
    // the graph before it (or none), and redoing it says again what it changed, so what is on screen always matches the
    // graph shown.

    public static AppState Undo(AppState s)
    {
        if (!s.CanUndo)
        {
            return s;
        }

        var previous = s.History.Undo[^1];
        var editing = s.Editing is { } f && previous.Graph.Function(f) is null ? null : s.Editing;
        return s with
        {
            Graph = previous.Graph,
            History = new History(s.History.Undo.RemoveAt(s.History.Undo.Count - 1), s.History.Redo.Push(new Step(s.Graph, s.Told))),
            Selection = Kept(previous.Graph, s.Selection, editing),
            Picked = new HashSet<ElementRef>(),
            Choosing = null,
            Editing = editing,
            Told = previous.Told,
            Sketching = SketchCommands.Kept(s.Graph, previous.Graph, s.Sketching),
        };
    }

    public static AppState Redo(AppState s)
    {
        if (!s.CanRedo)
        {
            return s;
        }

        var next = s.History.Redo[^1];
        var editing = s.Editing is { } f && next.Graph.Function(f) is null ? null : s.Editing;
        return s with
        {
            Graph = next.Graph,
            History = new History(s.History.Undo.Push(new Step(s.Graph, s.Told)), s.History.Redo.RemoveAt(s.History.Redo.Count - 1)),
            Selection = Kept(next.Graph, s.Selection, editing),
            Picked = new HashSet<ElementRef>(),
            Choosing = null,
            Editing = editing,
            Told = next.Told,
            Sketching = SketchCommands.Kept(s.Graph, next.Graph, s.Sketching),
        };
    }

    // ----- Selection

    // Selecting a node outside the sketch leaves sketch mode; the sketch, or one of its nodes, keeps it (selected in the
    // view too).
    // With several selected, selecting the primary selects it alone, as a plain click on it does.
    public static AppState Select(AppState s, NodeId? id) =>
        (s.Selected == id && !s.Selection.Several) || (id is { } i && s.Graph.Find(i) is null)
            ? s
            // Selecting another node leaves choosing in the view, keeping the rule shown (D7).
            : s with
            {
                Selected = id, Picked = new HashSet<ElementRef>(), Inspecting = null, Sketching = SketchCommands.Selected(s, id),
                Choosing = null,
                View = s.View with
                {
                    Focus = s.View.Focus is { } focus && !Inside(s.Graph, id, focus) ? null : s.View.Focus,
                    Exploded = s.View.Exploded is { } e && id != e.Of && !Inside(s.Graph, id, e.Of) ? null : s.View.Exploded,
                },
            };

    /// <summary>Focuses (docs/picking-and-seeing.md) on the selected node's shape among the others of a list or group
    /// shown round it, ghosted; or, given null, shows them all again.</summary>
    public static AppState Focus(AppState s, NodeId? among) => among is null ? Unfocus(s) : View(s, v => v with { Focus = among });

    /// <summary>Leaves focus: the list or group it was among is selected again, so every shape in it shows, solid.</summary>
    public static AppState Unfocus(AppState s) => s.View.Focus is { } among ? Select(View(s, v => v with { Focus = null }), among) : s;

    /// <summary>Shows what one of the selected node's inline selectors selects (null: the node's result again).</summary>
    public static AppState Inspect(AppState s, string? parameter) =>
        s.Inspecting == parameter
            ? s
            : s with { Inspecting = parameter, Picked = new HashSet<ElementRef>(), Choosing = null };

    /// <summary>Selects the node a number of places away from the selected one, in reading order, the nodes of expanded
    /// blocks included (the first or last if none is selected).</summary>
    public static AppState SelectBy(AppState s, int by)
    {
        var flat = Tree.Showing(s);
        if (flat.Count == 0)
        {
            return s;
        }

        var at = s.SelectedNode is { } r ? flat.ToList().FindIndex(x => x.Id == r.Id) : -1;
        var index = at >= 0 ? at + by : by > 0 ? 0 : flat.Count - 1;
        return Select(s, flat[Math.Clamp(index, 0, flat.Count - 1)].Id);
    }

    public static AppState Pick(AppState s, IReadOnlySet<ElementRef> picked) => s with { Picked = picked };

    // ----- Folding (C8): which nodes' blocks the graph shows

    /// <summary>Expands the nodes that hold the selected node, so it's never hidden in a collapsed block, however it was
    /// selected (a pick, an error, the node picker, an assistant, undo). The store does this after every command.</summary>
    public static AppState Reveal(AppState s)
    {
        if (s.Selected is not { } id || s.Graph.Find(id) is not { Owners.Count: > 0 } place ||
            place.Owners.All(o => s.Expanded.Contains(o.Owner.Id)))
        {
            return s;
        }

        var expanded = new HashSet<NodeId>(s.Expanded);
        expanded.UnionWith(place.Owners.Select(o => o.Owner.Id));
        return s with { Expanded = expanded };
    }

    /// <summary>Shows or hides a node's blocks. Collapsing the node that holds the selected node selects it instead, so the
    /// selection stays in sight.</summary>
    public static AppState Expand(AppState s, NodeId id, bool expanded)
    {
        if (s.Expanded.Contains(id) == expanded || s.Graph.Find(id) is not { Node.Blocks.Count: > 0 })
        {
            return s;
        }

        var set = new HashSet<NodeId>(s.Expanded);
        if (expanded)
        {
            set.Add(id);
            return s with { Expanded = set };
        }

        set.Remove(id);
        var folded = s with { Expanded = set };
        return Hidden(s, id) is var hid && hid > 0 ? Select(folded, id) with { Selection = NodeSelection.Folded(id, hid) } : folded;
    }

    public static AppState Toggle(AppState s, NodeId id) => Expand(s, id, !s.Expanded.Contains(id));

    /// <summary>Every node's blocks shown, in what's being edited (the graph, or a function).</summary>
    public static AppState ExpandAll(AppState s)
    {
        var set = new HashSet<NodeId>(s.Expanded);
        set.UnionWith(Tree.Flat(s).Where(r => r.Blocks.Count > 0).Select(r => r.Id));
        return set.Count == s.Expanded.Count ? s : s with { Expanded = set };
    }

    /// <summary>Every node collapsed; a selected node inside a block gives way to the outermost node holding it.</summary>
    public static AppState CollapseAll(AppState s)
    {
        var folded = s.Expanded.Count == 0 ? s : s with { Expanded = new HashSet<NodeId>() };
        return s.Selected is { } id && s.Graph.Find(id) is { Owners.Count: > 0 } place
            ? Select(folded, place.Owners[0].Owner.Id) with { Selection = NodeSelection.Folded(place.Owners[0].Owner.Id, Hidden(s, place.Owners[0].Owner.Id)) }
            : folded;
    }

    // How many selected nodes are inside a node's blocks, which folding it hides (C15).
    private static int Hidden(AppState s, NodeId owner) => s.Selection.Nodes.Count(n => Inside(s.Graph, n, owner));

    /// <summary>The Left key in the graph, as in a tree: collapses the selected node if it's expanded, or else selects
    /// the node holding it.</summary>
    public static AppState CollapseOrUp(AppState s)
    {
        if (s.Selected is not { } id || s.Graph.Find(id) is not { } place)
        {
            return s;
        }

        return s.Expanded.Contains(id) && place.Node.Blocks.Count > 0 ? Expand(s, id, false)
            : place.Owners.Count > 0 ? Select(s, place.Owners[^1].Owner.Id)
            : s;
    }

    /// <summary>Whether a node is inside another's blocks, at any depth.</summary>
    private static bool Inside(Graph graph, NodeId? node, NodeId owner) =>
        node is { } r && graph.Find(r) is { } place && place.Owners.Any(o => o.Owner.Id == owner);

    /// <summary>A node just added with blocks to fill starts expanded.</summary>
    // A new node with blocks opens, to fill; a sketch doesn't, as it's filled by drawing in the view (docs/sketch-nodes.md).
    private static AppState ExpandNew(AppState s, Node node) =>
        node.Blocks.Count > 0 && node.Operation != Flow.Sketch && !s.Expanded.Contains(node.Id) ? s with { Expanded = new HashSet<NodeId>(s.Expanded) { node.Id } } : s;

    // ----- Selectors from picks (C14)

    /// <summary>The argument for a solid, seen from a node: a reference to its node, which is named first (C7) unless
    /// it is the node before, which a row doesn't need to name (D1 of docs/format-4.md).</summary>
    private static (Graph Graph, Argument Argument) SolidFrom(Graph graph, Registry registry, NodeId source, NodeId node)
    {
        if (Tree.Before(graph, node) == source)
        {
            return (graph, new NodeReference(source));
        }

        var named = graph.EnsureNamed(source, OperationOf(graph, registry, graph[source].Operation)?.NameStem ?? "node");
        return (named, new NodeReference(source));
    }

    /// <summary>
    /// Adds a node of an operation that works on a selection (a fillet, a chamfer, an extrusion, or a selector node
    /// itself) straight after the node whose solid the picks were made on, selecting with these steps. It works on that
    /// node's solid, by reference. Where the new node carries that solid on (a fillet, a chamfer, an extrusion that
    /// joins), it takes the solid's place for everything below it, as any added step does (D2 of docs/format-4.md, rule
    /// 3), and that is said (<see cref="AppState.Told"/>); a selector node, which has no base, changes nothing.
    /// </summary>
    /// <param name="s">The state.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="operation">The operation of the node to add.</param>
    /// <param name="of">Edges or faces.</param>
    /// <param name="steps">The rule that selects the picks.</param>
    /// <param name="expect">What the rule selects now, where the caller has worked it out on the picks' solid; null
    /// where it hasn't, and the selector is then owed it, paid by the graph the node is added in, from that graph's own
    /// evaluation (D6). Nothing is worked out here.</param>
    /// <param name="source">The node whose solid the picks were made on.</param>
    public static AppState AddForSelection(AppState s, Registry registry, string operation, Selects of, SelectorSteps steps, Expectation? expect, NodeId source)
    {
        var op = registry.Find(operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        if (s.Graph.Find(source) is null)
        {
            return s;
        }

        // Picked inside a loop or a function: what the rule selects is remembered for the instance shown, the one picked on
        // (C14; Cases.Kept puts it there).
        // A suggestion's faces (an "of" step) are of the picks' solid, which is this node's.
        var selector = Selectors.Make(of, steps.Bound(new NodeReference(source)), new NodeReference(source), expect);
        Node node;
        if (BuiltIn.IsSelectorNode(operation))
        {
            node = Node.Create(op.Id, op.Version, ("select", selector));
        }
        else if (op.Id == Flow.Sketch && of == Selects.Faces)
        {
            // A sketch on the face picked (D11 of docs/format-4.md): the face is its plane, by the face's frame, and it
            // starts empty. A sketch has no base, so nothing below changes (D2 rule 5).
            node = Node.Create(op.Id, op.Version, ("plane", selector)).WithBlocks([.. Flow.BlocksOf(op.Id).Select(b => Block.Of(b))]);
        }
        else
        {
            var arguments = new List<(string, Argument)>();
            foreach (var p in op.Parameters)
            {
                // Its own kind or one it also takes: a sweep's path is a curve or edges. Not a plane or an axis a face or an
                // edge would stand for (D10): a draft's neutral plane isn't the faces it tilts. Nor a corner of the curve the
                // picks are (where it starts).
                if (p.CornerOf is not null)
                {
                    continue;
                }

                if (p.Kind != ValueKind.Any && (of == Selects.Edges ? ValueKind.Edges : ValueKind.Faces) is var kind && (p.Kind == kind || p.AlsoAccepts.Contains(kind)))
                {
                    arguments.Add((p.Name, selector));
                }
                else if (p.DefaultFrame is { } frame)
                {
                    arguments.Add((p.Name, frame)); // a Revolve's Axis: the sketch's vertical, written in as every new one's is (D10)
                }
                else if (p.Default is { } d)
                {
                    arguments.Add((p.Name, Literals.Of(d)));
                }
            }

            // An input the picks fill that only a choice brings into use (a Project's faces, while it draws the whole solid):
            // the choice is made too, or the picks would be written in and do nothing. Where an input always in use takes
            // them as well, that is the one they were meant for, and the choice stays as it starts.
            var filled = op.Parameters.Where(p => arguments.Any(a => a.Item1 == p.Name && ReferenceEquals(a.Item2, selector))).ToList();
            if (filled.Count > 0 && filled.All(p => p.OnlyWhen is not null) && filled[0].OnlyWhen is { Unless: false, Options: [var option, ..] } when)
            {
                arguments.RemoveAll(a => a.Item1 == when.Choice);
                arguments.Add((when.Choice, new Literal(new ChoiceValue(option))));
            }

            node = Node.Create(op.Id, op.Version, [.. arguments]);
        }

        return Added(s, registry, s.Graph.InsertAfter(source, node), node, settle: true, stem: null);
    }

    /// <summary>
    /// A Mirror of the solid the picks were made on, about the flat face picked: added after that solid's node as any
    /// new Mirror is (joined to the solid it mirrors), its Plane the face's selector, so half a part is made whole about
    /// its own side in one step, and the mirror follows the face as the part changes.
    /// </summary>
    public static AppState MirrorAbout(AppState s, Registry registry, SelectorSteps steps, Expectation? expect, NodeId source)
    {
        if (s.Graph.Find(source) is null)
        {
            return s;
        }

        // Made as Add makes a Mirror below the solid (its shape, joined to it), then given the face, in one undo step.
        var selected = Select(s, source);
        if (Below(selected) is not { } place || OperationOf(selected.Graph, registry, "op.mirror") is not { } op)
        {
            return s;
        }

        var face = Selectors.Make(Selects.Faces, steps.Bound(new NodeReference(source)), new NodeReference(source), expect);
        var node = NewNode(selected, registry, op, Spot.AfterNode(place)).WithArgument("plane", face);
        return Added(selected, registry, selected.Graph.InsertAfter(place.Node.Id, node), node, settle: true, stem: null);
    }

    /// <summary>A Name a point after the sketch its corner's edges were picked on, taking the sketch's place below as any
    /// step on it does.</summary>
    public static AppState AddNamedCorner(AppState s, Registry registry, NodeId source, SelectorSteps steps, Expectation? expect, string name)
    {
        var selected = Select(s, source);
        if (Below(selected) is not { } place || OperationOf(selected.Graph, registry, "sketch.name-point") is not { } op)
        {
            return s;
        }

        var corner = Selectors.Make(Selects.Edges, steps.Bound(new NodeReference(source)), new NodeReference(source), expect);
        var node = NewNode(selected, registry, op, Spot.AfterNode(place)).WithArgument("corner", corner).WithArgument("name", new Literal(new TextValue(name)));
        return Added(selected, registry, selected.Graph.InsertAfter(place.Node.Id, node), node, settle: true, stem: null);
    }

    /// <summary>Uses a selection for one of a node's parameters: a selector of the solid the picks were made on, holding
    /// what it selects now (<paramref name="expect"/>), or, where the caller gives none, owed it and paid by the graph
    /// this makes, from that graph's own evaluation (D6). Nothing is worked out here.</summary>
    public static AppState UseSelection(AppState s, Registry registry, NodeId node, string parameter, Selects of, SelectorSteps steps, Expectation? expect, NodeId source)
    {
        if (s.Graph.Find(node) is null || s.Graph.Find(source) is null)
        {
            return s with { Refusal = Gone };
        }

        // A node uses a solid it can see (C7) by name, and one inside a group or a list by a path into it (the roadmap's
        // known faults: a pick on a solid inside a group was ignored without a word); where nothing can reach it, said.
        var (graph, shape, why) = Reach(s.Graph, registry, node, source);
        if (shape is null)
        {
            return s with { Refusal = why };
        }


        // A plane moved along its normal keeps its distance when its face is picked again (D10). An axis doesn't keep its way: it is
        // said anew of what is picked now.
        var selector = Selectors.Make(of, steps.Bound(shape), shape, expect);
        var picking = AxisWays.PickedAnew(graph[node], parameter);
        var changed = picking.WithArgument(parameter, PlaneArguments.WithSelector(picking.Arguments.GetValueOrDefault(parameter), selector));
        return Edit(s, Names.OnDemand(graph.Replace(changed), registry));
    }

    /// <summary>
    /// How a node reaches a solid picked on, to select of it: by reference where it can see it (C7); by a path through the
    /// groups and lists that hold it where it can't (<c>parts.plate</c>, <c>kit[2]</c>), each node the path steps to by
    /// name named first where it has none (the graph given back holds the names, to be used in the same edit); or nothing,
    /// with why in words for the maker, where no path can reach it: inside an if, a switch, a loop or a function the node
    /// isn't in, or below it.
    /// </summary>
    public static (Graph Graph, Argument? Shape, string? Why) Reach(Graph graph, Registry registry, NodeId node, NodeId source)
    {
        // Picks or a selection kept from a graph an edit has since changed (the picked solid deleted while its rules were
        // being found): refused in words, never a fault.
        if (graph.Find(node) is null || graph.Find(source) is null)
        {
            return (graph, null, Gone);
        }

        if (Tree.Visible(graph, node).Any(v => v.Node.Id == source && !v.Owner))
        {
            return (graph, new NodeReference(source), null);
        }

        // A group's node is reached by its name: those on the way out that have none are named, as a path needs them.
        var named = graph;
        for (var at = named.Find(source); at is { Owners.Count: > 0 } && !Tree.Visible(named, node).Any(v => v.Node.Id == at.Node.Id && !v.Owner);)
        {
            var owner = at.Owners[^1].Owner;
            if (owner.Operation == Flow.Group && at.Node.Name is null)
            {
                named = named.EnsureNamed(at.Node.Id, OperationOf(named, registry, at.Node.Operation)?.NameStem ?? "node");
            }

            if (owner.Operation is not (Flow.Group or Flow.List))
            {
                break;
            }

            at = named.Find(owner.Id);
        }

        if (References.Express(named, node, source, []) is { } path)
        {
            return (named, path, null);
        }

        // Why, of the two there are: inside a block no path reaches into (an if, a switch, a loop, a function's body), or after
        // the node, or inside a group or a list that is.
        var (user, picked) = (Called(graph, registry, node), Called(graph, registry, source));
        var closed = graph.Find(source)!.Owners.Select(o => o.Owner).LastOrDefault(o => o.Operation is not (Flow.Group or Flow.List));
        return (graph, null, closed is not null
            ? $"{user} can't use what is picked on {picked}: it is inside {Called(graph, registry, closed.Id)}, whose blocks nothing outside can reach into. " +
              $"Pick it on a solid {user} can see, or use what {Called(graph, registry, closed.Id)} gives."
            : $"{user} can't use what is picked on {picked}: it comes after {user}, and a node uses only what comes before it. Move {user} below it " +
              "(Alt+Down), or pick on a solid that comes before it.");
    }

    /// <summary>What a pick, or the node it is for, says once an edit has taken it out of the model.</summary>
    public const string Gone = "What was picked is no longer in the model: pick again.";

    // A node as a refusal names it: its name, else what it is and, inside a block, whose: "the Box in parts", never its
    // place among a block's nodes ("node 3, nodes 1"), which reads as nothing a maker sees.
    private static string Called(Graph graph, Registry registry, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return "a node no longer in the model";
        }

        if (place.Node.Name is { } name)
        {
            return name;
        }

        var what = OperationOf(graph, registry, place.Node.Operation)?.DisplayName ?? "node";
        return place.Owners is [.., (var owner, _)] ? $"the {what} in {Called(graph, registry, owner.Id)}" : $"{what} ({Tree.Label(graph, id)})";
    }

    /// <summary>
    /// Gives a selector (a selector node's own, with <paramref name="parameter"/> null, or one written into an input,
    /// directly or as a plane moved along its normal) another rule. It is then another selector: it remembers what
    /// the caller says the rule selects (<paramref name="expect"/>: picks know), or nothing, and is owed it by the
    /// graph this makes (D6). The rule it already has changes nothing, and keeps what it remembers. No rule (null
    /// steps) is a selector that selects nothing yet and says so (D7), and remembers nothing.
    /// </summary>
    public static AppState SetSteps(AppState s, NodeId node, string? parameter, SelectorSteps? steps, Expectation? expect = null)
    {
        if (s.Graph.Find(node) is not { } place || Selectors.In(place.Node, parameter) is not { } selector || Equals(steps, selector.Steps))
        {
            return s;
        }

        var updated = Selectors.Make(selector.Selects, steps, selector.Of, expect);
        return Edit(s, s.Graph.Replace(Selectors.With(place.Node, parameter, updated)!));
    }

    /// <summary>
    /// "Remember this selection": a selector (see <see cref="SetSteps"/> for which) is given what it selects now as what
    /// it selected when made, so it warns only if that changes again. A deliberate act, the maker's or an assistant's,
    /// and an edit like any other; nothing else ever accepts a selection that changed (one that didn't is brought along by each edit,
    /// <see cref="Followings"/>). What it selects now is what
    /// the graph's own evaluation said it gave (<see cref="Selectors.Selection"/>): in a loop's body, the last pass's.
    /// Nothing changes where that isn't known or isn't a selection (<see cref="CanRemember"/> says which, and why).
    /// </summary>
    public static AppState Remember(AppState s, NodeId node, string? parameter) =>
        s.Graph.Find(node) is { } place && Selectors.PlaceOf(place.Node, parameter) is { } at
            // With any selector written inside its steps (an "of" step's faces, D5): their warnings are said on it, and
            // the one button that answers them remembers them all, in one step.
            ? Remember(s, [.. SelectorPlace.In(place.Node).Select(found => new SelectorPlace(node, found.Path)).Where(p => p.IsIn(at))]).State
            : s;

    /// <summary>The same, for the selector written at a place: any selector a node holds, however deep in its
    /// arguments.</summary>
    public static AppState Remember(AppState s, SelectorPlace at) => Remember(s, [at]).State;

    /// <summary>
    /// The same for several places at once: every one remembered from the one state given, in one replacement of the
    /// graph, as one undo step. (Remembered one after another, each edit would leave the next reading results that are
    /// another graph's, and so remembering nothing.) With what was done at each place, so that what is said of it is
    /// what happened.
    /// </summary>
    public static (AppState State, IReadOnlyList<Remembering> Done) Remember(AppState s, IReadOnlyList<SelectorPlace> places)
    {
        var graph = s.Graph;
        var done = new List<Remembering>();
        places = WithFrames(s, places);
        // Nothing is known of what is there now while the last change is being worked out: said, and never passed over.
        var pending = !ReferenceEquals(s.ResultsOf, s.Graph);
        // Inside a loop or a function, each instance's case, by node and way, set in one map per selector (C14): a
        // thousand passes remembered at once build one map, not a thousand.
        var cases = new Dictionary<SelectorPlace, List<KeyValuePair<string, CaseEntry>>>();
        foreach (var at in places)
        {
            var selector = s.Graph.Find(at.Node) is { } place ? SelectorPlace.In(place.Node).FirstOrDefault(found => found.Path == at.Path).Selector : null;
            var (selection, way, why) = selector is null ? (null, null, null) : Remembered(s, at);
            var from = way is null ? null : Ways.Named(s.Graph, way);
            if (pending && selection is null)
            {
                why ??= StillWorking;
            }

            if (selector is not null && why is not null)
            {
                done.Add(new Remembering(at, selector, null, null) { Why = why, From = from });
                continue;
            }

            if (selector is not null && selection is SelectionValue { NoRule: false, Now: { } now } &&
                (way is null ? !Equals(now, selector.Expect) : selector.Cases[way] is not { AsMade: false } entry || !Equals(entry.Expect, now)))
            {
                if (way is null)
                {
                    graph = graph.Replace(SelectorPlace.With(graph[at.Node], at.Path, remembered => remembered with { Expect = now }));
                }
                else
                {
                    (cases.TryGetValue(at.Written, out var list) ? list : cases[at.Written] = []).Add(new(way, new CaseEntry(now)));
                }

                done.Add(new Remembering(at with { Way = way }, selector, selection, now) { From = from, WasCase = way is null ? null : selector.Cases[way]?.Expect });
            }
            else
            {
                done.Add(new Remembering(at with { Way = way }, selector, selection, null) { From = from });
            }
        }

        foreach (var (at, entries) in cases)
        {
            // Remembering anew replaces what it remembered there (the deliberate act, C14 rule 5): a new map, another memory.
            graph = graph.Replace(SelectorPlace.With(graph[at.Node], at.Path, remembered => remembered with { Cases = remembered.Cases.WithMany(entries) }));
        }

        return (!ReferenceEquals(graph, s.Graph) ? Edit(s, graph) : pending && done.Any(d => d.Why == StillWorking) ? s with { Refusal = $"Nothing was remembered: {StillWorking}" } : s, done);
    }

    private const string StillWorking = "the model is still being worked out after the last change. Try again once it is.";

    // A joint's frame and what it is picked by are remembered as one: a warning of the pick is written down as the frame's (Takings), so the
    // frame remembered alone would be warned of again at the next edit. The pick remembered alone answers the frame only where the frame has
    // nothing more to say, since looking at the pick doesn't say the part wasn't turned.
    private static IReadOnlyList<SelectorPlace> WithFrames(AppState s, IReadOnlyList<SelectorPlace> places)
    {
        const string pick = "pick";
        var more = new List<SelectorPlace>();
        foreach (var at in places)
        {
            if (s.Graph.Find(at.Node) is not { Node: { Operation: Flow.JointFrame, Taken: { } taken } node })
            {
                continue;
            }

            if (at.Path == SelectorPlace.Taken)
            {
                more.AddRange(SelectorPlace.In(node).Select(found => at with { Path = found.Path }).Where(p => p.IsIn(at with { Path = pick })));
            }
            else if (Remembered(s, at).Way is var way && at.IsIn(at with { Path = pick }) &&
                     (way is null ? taken.Expect : taken.Cases[way]?.Expect)?.Framed?.Doubt?.StartsWith(Core.Selection.FrameMemory.PickDoubted, StringComparison.Ordinal) == true)
            {
                more.Add(at with { Path = SelectorPlace.Taken });
            }
        }

        return more.Count == 0 ? places : [.. places.Concat(more).Distinct()];
    }

    /// <summary>
    /// Remember this selection for every instance under a call or a loop (C14): every pass of a loop, every call's body,
    /// and every call and pass within them, as the graph's own run gave them, in one undo step. What the problems list's
    /// "Remember all" and Remember on a call's or a loop's own node do, once the maker has looked.
    /// </summary>
    public static (AppState State, IReadOnlyList<Remembering> Done) RememberUnder(AppState s, NodeId instance)
    {
        var places = ReferenceEquals(s.ResultsOf, s.Graph)
            ? s.Selections.Keys.Where(k => k.Way is { } way && Ways.Through(way, instance)).OrderBy(k => k.Way, CaseMap.WayOrder.Instance).ToList()
            : [];
        return places.Count == 0 ? (s, []) : Remember(s, places);
    }

    /// <summary>
    /// What remembering every instance under a call or a loop would do, before it is done (C14, the code review's MUST 1):
    /// how many instances, and those whose selection changed, each said ("pass 2 of again: Edges: This selector now selects
    /// 5 edges …"), so a maker who remembers them all knows what is accepted. Where none changed, it can be done at once;
    /// where any did, it is asked first.
    /// </summary>
    public sealed record RememberingAll(int Instances, IReadOnlyList<(string Way, string Said)> Changed)
    {
        /// <summary>What the confirmation says: "3 of 12 changed: …".</summary>
        public string Words(Graph graph) => Changed.Count == 0
            ? $"Every one of the {Instances} selects what it remembers, or isn't checked yet."
            : $"{Changed.Count} of {Instances} changed: " + string.Join("; ", Changed.Take(6).Select(c => $"{Ways.Named(graph, c.Way)}: {c.Said}")) +
              (Changed.Count > 6 ? $"; and {Changed.Count - 6} more" : "") + ". Remembering them all accepts these too.";
    }

    /// <summary>What <see cref="RememberUnder"/> would do there, said before it is done.</summary>
    public static RememberingAll RememberingUnder(AppState s, NodeId instance)
    {
        var under = ReferenceEquals(s.ResultsOf, s.Graph)
            ? s.Selections.Where(k => k.Key.Way is { } way && Ways.Through(way, instance)).ToList()
            : [];
        var changed = under.Where(k => k.Value.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged && !w.IsCarried))
            .Select(k => (k.Key.Way!, InWords.In(k.Value, s.Graph.Settings.Length).Warnings.First(w => w.Code == BuiltIn.SelectionChanged).Message))
            .OrderBy(c => c.Item1, CaseMap.WayOrder.Instance).ToList();
        return new RememberingAll(under.Count, changed);
    }

    /// <summary>What remembering a place anew did: the selector there before, what it selected (null where that isn't
    /// worked out, or there was no selector), and what it remembers now, or null where nothing was remembered (it
    /// remembered that already, has no rule, or selects nothing that can be).</summary>
    public sealed record Remembering(SelectorPlace Place, Selector? Was, Value? Selection, Expectation? Now)
    {
        /// <summary>Why nothing was remembered there, where that isn't plain from the rest.</summary>
        public string? Why { get; init; }

        /// <summary>Inside a loop or a function, the instance remembered, in words ("as big calls it", "in pass 3 of
        /// again"); null outside them.</summary>
        public string? From { get; init; }

        /// <summary>Inside a loop or a function, what that instance remembered before; null where it had nothing, or
        /// outside them (see <see cref="Was"/>'s expect).</summary>
        public Expectation? WasCase { get; init; }
    }

    // What remembering a place stores (D6; C14, 3 December 2026): what it selects, as the graph's own evaluation said, for
    // the instance given, or, given none, the instance shown there (a loop's last pass, the call previewed).
    private static (Value? Selection, string? Way, string? Why) Remembered(AppState s, SelectorPlace at)
    {
        if (at.Way is { } given)
        {
            return (s.SelectionAt(at), given, null);
        }

        if (Ways.Container(s.Graph, at.Node) is null)
        {
            return (s.SelectionAt(at), null, null);
        }

        return s.ShownWay(at) is { } way ? (s.SelectionAt(at with { Way = way }), way, null) : (null, null, null);
    }

    /// <summary>Inside a loop or a function, the instance <i>Remember this selection</i> remembers, as said beside it
    /// ("as big calls it", "in pass 3 of again"); null outside them.</summary>
    public static string? RememberedFrom(AppState s, NodeId node, string? parameter) =>
        s.Graph.Find(node) is { } place && Selectors.PlaceOf(place.Node, parameter) is { } at && Remembered(s, at).Way is { } way ? Ways.Named(s.Graph, way) : null;

    /// <summary>
    /// Why a selector can't be remembered anew just now, as the inspector says it beside the button; null when it can
    /// (or when it already remembers exactly what it selects, and there is nothing to do).
    /// </summary>
    public static string? CanRemember(AppState s, NodeId node, string? parameter)
    {
        if (s.Graph.Find(node) is not { } place || Selectors.In(place.Node, parameter) is not { } selector)
        {
            return "There is no selector here.";
        }

        if (selector.Steps is null)
        {
            return "Nothing is chosen yet, so there is nothing to remember.";
        }

        if (Selectors.PlaceOf(place.Node, parameter) is not { } at)
        {
            return "There is no selector here.";
        }

        var (selection, _, why) = Remembered(s, at);
        return why ?? selection switch
        {
            null => "Wait for the model to be worked out.",
            SelectionValue { NoRule: false, Now: not null } => null,
            _ => "It selects nothing that can be remembered: see the node's message.",
        };
    }

    /// <summary>
    /// Gives a selector (see <see cref="SetSteps"/> for which) another shape to select of: a node the selector's own
    /// node can see, by reference, named first if the row must name it. It is then another selector, owed what its
    /// rule selects of the new shape by the graph this makes. The shape it already has changes nothing. A node it
    /// can't see changes nothing (C7).
    /// </summary>
    public static AppState SelectOf(AppState s, Registry registry, NodeId node, string? parameter, NodeId shape)
    {
        if (s.Graph.Find(node) is not { } place || Selectors.In(place.Node, parameter) is not { } selector ||
            !Tree.Visible(s.Graph, node).Any(v => v.Node.Id == shape) || Equals(selector.Of, new NodeReference(shape)))
        {
            return s;
        }

        var updated = Selectors.OfAnother(selector, new NodeReference(shape));
        return Edit(s, Names.OnDemand(s.Graph.Replace(Selectors.With(place.Node, parameter, updated)!), registry));
    }

    // ----- How the model is shown (not undone)

    public static AppState View(AppState s, Func<ViewOptions, ViewOptions> change)
    {
        var view = change(s.View);
        return view == s.View ? s : s with { View = view };
    }

    /// <summary>Peels a face away, so what is behind it shows.</summary>
    public static AppState Peel(AppState s, ElementRef face) =>
        face.Kind != ElementKind.Face || s.View.Peeled.Contains(face) ? s : View(s, v => v with { Peeled = new HashSet<ElementRef>(v.Peeled) { face } });

    /// <summary>Isolates faces: peels away every other face of their solid (which has <paramref name="faceCount"/>).</summary>
    public static AppState Isolate(AppState s, IReadOnlyCollection<ElementRef> faces, int faceCount)
    {
        var kept = faces.Where(f => f.Kind == ElementKind.Face).ToList();
        if (kept.Count == 0 || kept.Select(f => f.Item).Distinct().Count() != 1)
        {
            return s;
        }

        var item = kept[0].Item;
        var peeled = Enumerable.Range(0, faceCount).Select(i => new ElementRef(item, ElementKind.Face, i)).Except(kept).ToHashSet();
        return View(s, v => v with { Peeled = peeled });
    }

    /// <summary>Shows everything again: every face peeled away, every body and reference image hidden, and the shapes
    /// ghosted round a focused one.</summary>
    public static AppState ShowAll(AppState s) =>
        s.View.Peeled.Count == 0 && s.View.Focus is null && s.View.HiddenBodies.Count == 0 && s.View.HiddenPictures.Count == 0
            ? s
            : Unfocus(View(s, v => v with { Peeled = new HashSet<ElementRef>(), HiddenBodies = [], HiddenPictures = new HashSet<NodeId>() }));

    // ----- Files

    /// <summary>A new, empty graph. Undo doesn't reach back into another document. The app's tables
    /// (<paramref name="library"/>) are kept: they are the app's, not the document's.</summary>
    public static AppState New(TableLibrary? library = null) => AppState.Empty with { Document = new object(), Library = library ?? TableLibrary.Swarf };

    /// <summary>A graph opened, with its nodes expanded as they were when it was last looked at (<see cref="Folding"/>);
    /// collapsed otherwise. The app's tables (<paramref name="library"/>) are kept. **Nothing is selected** (the owner's
    /// ruling of 7 December 2026, C15): the view shows the last node, as it did with the last node selected, the model's
    /// end ghosted behind a sketch drawn last; and an export takes the model (C27), where a sketch selected last refused.</summary>
    public static AppState Opened(Graph graph, string fileName, IReadOnlySet<NodeId>? expanded = null, TableLibrary? library = null)
    {
        // A file always says what each node remembers of its rule; a graph built in code may not, and is owed it.
        graph = Takings.Kept(null, graph, Registry.Default);
        return AppState.Empty with
        {
            Library = library ?? TableLibrary.Swarf,
            Document = new object(),
            Graph = graph,
            Saved = graph,
            FileName = fileName,
            Expanded = expanded ?? new HashSet<NodeId>(),
        };
    }

    public static AppState Saved(AppState s, string fileName) => s with { Saved = s.Graph, FileName = fileName };

    // ----- Results, from the store's evaluation

    /// <summary>Results for a graph; ignored if the graph has changed since (a newer evaluation is on its way). A choice
    /// in the view is told what they answer for the shape it picks on (<see cref="Choose.Answer"/>).</summary>
    /// <param name="s">The state.</param>
    /// <param name="graph">The graph the results are of.</param>
    /// <param name="results">Each node's result so far.</param>
    /// <param name="evaluating">Whether more are still to come.</param>
    /// <param name="selections">What each selector gave so far (<see cref="AppState.Selections"/>); null keeps what
    /// there was for this graph.</param>
    /// <param name="stale">Whether they are still, in part, those of before a change being worked out (<see cref="AppState.Stale"/>).</param>
    public static AppState WithResults(AppState s, Graph graph, IReadOnlyDictionary<NodeId, Value> results, bool evaluating,
                                       IReadOnlyDictionary<SelectorPlace, Value>? selections = null, bool stale = false,
                                       IReadOnlyDictionary<string, string>? shown = null, IReadOnlyDictionary<NodeId, int>? passes = null) =>
        ReferenceEquals(graph, s.Graph)
            ? Choose.Answer(SketchCommands.KeepingFrame(s with
            {
                // Settled only by an evaluation that finished of this graph, whose results are all its own (not stale).
                Results = results, ResultsOf = graph, Evaluating = evaluating, Stale = stale, Settled = evaluating || stale ? s.Settled : (graph, results),
                Selections = selections ?? (ReferenceEquals(s.ResultsOf, graph) ? s.Selections : new Dictionary<SelectorPlace, Value>()),
                // The instance of each block the maker sees stays what it was until a run says otherwise: a choice's clicks
                // edit the graph faster than it is worked out, and each must be remembered for the instance seen.
                ShownInstances = shown is null || shown.Count == 0 ? s.ShownInstances : Overlaid(s.ShownInstances, shown),
                Passes = passes ?? (ReferenceEquals(s.ResultsOf, graph) ? s.Passes : new Dictionary<NodeId, int>()),
            })) // sketch mode keeps its plane as the results show it, for while the next ones are worked out
            : s;

    // One map over another: what the newer says, and the rest of the older.
    private static IReadOnlyDictionary<string, string> Overlaid(IReadOnlyDictionary<string, string> older, IReadOnlyDictionary<string, string> newer)
    {
        var merged = new Dictionary<string, string>(older, StringComparer.Ordinal);
        foreach (var (key, value) in newer)
        {
            merged[key] = value;
        }

        return merged;
    }

    // The selection through a change of graph: Selecting.Kept, falling back where nothing of it is left as one node's
    // always did (Keep).
    private static NodeSelection Kept(Graph graph, NodeSelection selection, string? editing) =>
        Selecting.Kept(graph, selection, editing, () => Keep(graph, null, editing));

    private static NodeId? Keep(Graph graph, NodeId? id, string? editing)
    {
        if (id is { } i && graph.Find(i) is { } place && place.Function?.Id == editing)
        {
            return i;
        }

        var nodes = editing is { } f && graph.Function(f) is { } fn ? fn.Body : graph.Nodes;
        return nodes.Count > 0 ? nodes[^1].Id : null;
    }
}

/// <summary>
/// A node copied or cut, for pasting (F4 of docs/format-4.md): the node with its blocks as it was, and the graph it came
/// from, which names what its references reached. It is kept by the app, not the document, so it can be pasted into
/// another graph opened since.
/// </summary>
public sealed record Clip(Node Node, Graph From)
{
    /// <summary>Every node copied, in their order (several selected copied at once, side by side in one block): the one
    /// node, where one was copied. A paste puts them in together, references among them kept among the copies.</summary>
    public IReadOnlyList<Node> Nodes { get; init; } = [Node];

    /// <summary>Whether it was cut, not copied: pasted, it is the node moved, not a copy of it, so a paste of it into a List
    /// isn't kept as a copy (C8's "The same part twice in a List") and is warned of where it is the part again.</summary>
    public bool Cut { get; init; }

    /// <summary>A node of a graph, copied; null if it isn't there.</summary>
    public static Clip? Of(Graph graph, NodeId id) => graph.Find(id) is { } place ? new Clip(place.Node, graph) : null;

    /// <summary>Several nodes of the graph a state shows, copied together, their frames and selectors remembering what they do now
    /// (<see cref="Takings.Followed"/>): the part may be changed before they are pasted.</summary>
    public static Clip? Of(AppState s, IReadOnlyList<NodeId> ids) => Of(Takings.Followed(s, Registry.Default), ids);

    /// <summary>Several nodes of a graph, copied together, in the order given (their block's); one copied alone where one
    /// is given; null if any isn't there.</summary>
    public static Clip? Of(Graph graph, IReadOnlyList<NodeId> ids)
    {
        if (ids.Count == 0 || ids.Any(i => graph.Find(i) is null))
        {
            return null;
        }

        var nodes = ids.Select(i => graph[i]).ToList();
        return new Clip(nodes[^1], graph) { Nodes = nodes };
    }
}
