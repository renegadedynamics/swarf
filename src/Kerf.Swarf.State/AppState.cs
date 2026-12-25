using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>One place in the history: a graph, and what the edit that made it said (<see cref="AppState.Told"/>), so
/// undoing or redoing it brings back the account that goes with that graph, never one of another.</summary>
public sealed record Step(Graph Graph, Told? Told)
{
    /// <summary>What selectors remember that was true of this graph, worked out, and was kept as it was by the edit after it: from here, and not
    /// from some graph before it, is counted what they weren't compared after (<see cref="Followings"/>). Null where there is none.</summary>
    public IReadOnlySet<Expectation>? True { get; init; }
}

/// <summary>Undo and redo: a history of graphs, each with what was said of it (C15), the latest last.</summary>
public sealed record History(ISchematiqList<Step> Undo, ISchematiqList<Step> Redo)
{
    public static History Empty { get; } = new(SchematiqList.Empty<Step>(), SchematiqList.Empty<Step>());
}

/// <summary>
/// The nodes selected (C15; phase 3's "several nodes selected at once"): a set of siblings, all in one block (or all
/// among the top nodes, or a function's), with one of them the <see cref="Primary"/>, which the view shows and the
/// inspector edits, and an <see cref="Anchor"/> that Shift extends from. Empty, or one node, or several; never a primary
/// outside the set. Made only by <see cref="Of(NodeId?)"/> and <see cref="Of(NodeId, NodeId?, IEnumerable{NodeId})"/>,
/// which keep it so; compared by what it holds.
/// </summary>
public sealed class NodeSelection : IEquatable<NodeSelection>
{
    public static NodeSelection None { get; } = new(null, null, new HashSet<NodeId>());

    private NodeSelection(NodeId? primary, NodeId? anchor, IReadOnlySet<NodeId> nodes) => (Primary, Anchor, Nodes) = (primary, anchor, nodes);

    /// <summary>The node the view shows and the inspector edits: the one last clicked; null with nothing selected.</summary>
    public NodeId? Primary { get; }

    /// <summary>Where Shift extends from: the node last clicked alone or with Ctrl. May have been taken out of the set
    /// with Ctrl; never null while anything is selected.</summary>
    public NodeId? Anchor { get; }

    /// <summary>Every node selected, the primary among them.</summary>
    public IReadOnlySet<NodeId> Nodes { get; }

    public int Count => Nodes.Count;

    /// <summary>Whether more than one node is selected.</summary>
    public bool Several => Nodes.Count > 1;

    public bool Contains(NodeId id) => Nodes.Contains(id);

    /// <summary>How many selected nodes a fold hid inside the one node now selected (C15: folding a block with selected
    /// nodes in it selects the node holding them): said once, and a delete of it right after is asked about, naming it and
    /// what it holds, as a maker may still mean only those. 0 for any other selection; any change of selection, or an
    /// edit, leaves it 0.</summary>
    public int Hid { get; private init; }

    /// <summary>One node selected because a fold hid the <paramref name="hid"/> selected inside it.</summary>
    public static NodeSelection Folded(NodeId owner, int hid) => hid <= 0 ? Of(owner) : new NodeSelection(owner, owner, new HashSet<NodeId> { owner }) { Hid = hid };

    /// <summary>One node selected, or none.</summary>
    public static NodeSelection Of(NodeId? id) => id is { } i ? new NodeSelection(i, i, new HashSet<NodeId> { i }) : None;

    /// <summary>Several selected, the primary among them (added if it wasn't); the anchor the primary where none is given.</summary>
    public static NodeSelection Of(NodeId primary, NodeId? anchor, IEnumerable<NodeId> nodes)
    {
        var set = new HashSet<NodeId>(nodes) { primary };
        return set.Count == 1 && (anchor is null || anchor == primary) ? Of(primary) : new NodeSelection(primary, anchor ?? primary, set);
    }

    public bool Equals(NodeSelection? other) =>
        other is not null && (ReferenceEquals(this, other) || Primary == other.Primary && Anchor == other.Anchor && Hid == other.Hid && Nodes.SetEquals(other.Nodes));

    public override bool Equals(object? obj) => Equals(obj as NodeSelection);

    public override int GetHashCode() => HashCode.Combine(Primary, Anchor, Nodes.Count);

    public static bool operator ==(NodeSelection? a, NodeSelection? b) => a is null ? b is null : a.Equals(b);

    public static bool operator !=(NodeSelection? a, NodeSelection? b) => !(a == b);

    public override string ToString() => Primary is null ? "nothing selected" : $"{Count} selected, {Primary} primary";
}

/// <summary>An axis a section plane is square to.</summary>
public enum SectionAxis
{
    X,
    Y,
    Z,
}

/// <summary>
/// How the model is shown (C15: view options are part of the state, but not undone): the selection filter, a section
/// plane, hidden edges, the selected operation's operands, and faces peeled away.
/// </summary>
public sealed record ViewOptions
{
    public ElementKinds Filter { get; init; } = ElementKinds.All;

    /// <summary>The section plane's axis, or none; it keeps what is at or below <see cref="SectionAt"/> along it
    /// (above it if <see cref="SectionFlipped"/>).</summary>
    public SectionAxis? Section { get; init; }

    public float SectionAt { get; init; }
    public bool SectionFlipped { get; init; }

    /// <summary>A section box, square to the axes, or none: what's outside it is cut away. One or the other of it and
    /// the section plane (docs/picking-and-seeing.md).</summary>
    public (System.Numerics.Vector3 Min, System.Numerics.Vector3 Max)? SectionBox { get; init; }

    /// <summary>Whether the view is orthographic, as drawings are, rather than in perspective.</summary>
    public bool Orthographic { get; init; }

    /// <summary>Whether edges hidden behind faces are drawn dashed.</summary>
    public bool HiddenEdges { get; init; }

    /// <summary>Whether the selected Boolean's tool is shown ghosted (vision.md: the tool of a Cut in translucent red).</summary>
    public bool Operands { get; init; } = true;

    /// <summary>Whether sketch mode shows the model behind the sketch, ghosted (the roadmap's "Drawing in context", F11b):
    /// the solid the sketch is on and those its model edges are of, to see and to pick edges of.</summary>
    public bool ModelBehindSketch { get; init; } = true;

    /// <summary>Whether the rest of the model is shown, ghosted, behind the selected node when that isn't the graph's
    /// result (the roadmap's "Measure and context"; <see cref="Shown.Context"/>): Model in the view's bar, and G.</summary>
    public bool ModelBehind { get; init; } = true;

    /// <summary>Bodies hidden in the view (an eye each, <see cref="Bodies"/>): only the view's, never the model's, the
    /// file's or an export's; not saved and not undone. Each lasts while its body goes on being drawn and can be known
    /// again; otherwise it is let go of, and the body shown again.</summary>
    public IReadOnlyList<HiddenBody> HiddenBodies { get; init; } = [];

    /// <summary>Reference images hidden in the view (<see cref="ReferenceImages"/>), by their node: only the view's, as a
    /// body's eye is; not saved and not undone.</summary>
    public IReadOnlySet<NodeId> HiddenPictures { get; init; } = new HashSet<NodeId>();

    /// <summary>Faces peeled away (vision.md: peeling), by the shown node's id.</summary>
    public IReadOnlySet<ElementRef> Peeled { get; init; } = new HashSet<ElementRef>();

    /// <summary>Focus (docs/picking-and-seeing.md): the list or group whose shapes are shown round the selected one,
    /// ghosted, while the selected one is solid and picked on; null for none. Kept while the selection stays inside it.</summary>
    public NodeId? Focus { get; init; }

    /// <summary>An exploded view (docs/picking-and-seeing.md): the list or group whose shapes are drawn apart, and how
    /// far, from together (0) to apart (1); null for none. Only the view moves: the model, and what's exported, don't.
    /// Kept while the selection stays on or inside it.</summary>
    public (NodeId Of, float Amount)? Exploded { get; init; }
}

/// <summary>
/// The whole app's state (C15): one immutable record. Commands (<see cref="Commands"/>) turn one into the next; views
/// show it and send commands. The camera and hover live in the viewer, not here, and aren't undone.
/// </summary>
public sealed record AppState
{
    public static AppState Empty { get; } = new();

    public Graph Graph { get; init; } = Graph.Empty;

    /// <summary>The nodes selected (C15; several at once, phase 3): one or more siblings, one of them the primary
    /// (<see cref="Selected"/>). Changed only through <see cref="Selecting"/> and the commands, which keep it consistent:
    /// every node in it is in the graph, at one level, and the primary is one of them.</summary>
    public NodeSelection Selection { get; init; } = NodeSelection.None;

    /// <summary>The primary selected node: the inspector shows it and the view shows the model as it stood there. With
    /// several selected, the one last clicked; every command that means "the selected node" means this one, and says
    /// so. Setting it selects that node alone (a click), so a command that sets it never leaves others selected beside
    /// a node they aren't with.</summary>
    public NodeId? Selected
    {
        get => Selection.Primary;
        init => Selection = NodeSelection.Of(value);
    }

    /// <summary>The nodes whose blocks the graph shows (C8, folding); every other node's are collapsed, so a graph opens
    /// collapsed. How the maker is looking, not the program: not saved, not undone. The selected node is always shown
    /// (<see cref="Commands.Reveal"/>).</summary>
    public IReadOnlySet<NodeId> Expanded { get; init; } = new HashSet<NodeId>();

    /// <summary>Sketch mode (C20, docs/constrained-sketches.md part 3): the sketch being drawn in the view,
    /// the tool, the clicks so far and the entities selected; null outside it.</summary>
    public SketchMode? Sketching { get; init; }

    /// <summary>Elements picked in the view, by the shown node's id (C17). Cleared when the graph changes.</summary>
    public IReadOnlySet<ElementRef> Picked { get; init; } = new HashSet<ElementRef>();

    /// <summary>The selected node's parameter whose inline selector the view shows (what it selects, on the solid it
    /// selects from), or null to show the node's result. Not undone; cleared when the node changes.</summary>
    public string? Inspecting { get; init; }

    /// <summary>Choosing in the view (D7 of docs/format-4.md): the selector the view is picking for, the rule the picks
    /// make so far and what else they could be; null when the view isn't. While it is, a click in the view is the
    /// choice's (<see cref="Choose"/>), and the rule the picks make is found as part of each pick. Not undone. Selecting
    /// another node, an edit to another node and redo or undo end it, keeping the rule shown.</summary>
    public Choosing? Choosing { get; init; }

    /// <summary>How the model is shown. Not undone.</summary>
    public ViewOptions View { get; init; } = new();

    /// <summary>The function whose body is being edited (C8), or null for the graph itself.</summary>
    public string? Editing { get; init; }

    /// <summary>What the function being edited is previewed with (C8): a call of it, <see cref="Tree.Defaults"/> for its
    /// inputs' defaults, or null for its first call (the defaults if it has none).</summary>
    public NodeId? PreviewWith { get; init; }

    /// <summary>The results of <see cref="ResultsOf"/>'s graph; nodes not in it are still being worked out.</summary>
    public IReadOnlyDictionary<NodeId, Value> Results { get; init; } = new Dictionary<NodeId, Value>();

    /// <summary>The graph <see cref="Results"/> belong to: results are never shown against a graph they weren't made from.</summary>
    public Graph ResultsOf { get; init; } = Graph.Empty;

    public bool Evaluating { get; init; }

    /// <summary>How many fine volumes have landed (Core.Operations.Volumes.Measured) since the app began: what shows a
    /// volume ("volume: working…" until it lands) is drawn again as this changes. Never part of the document.</summary>
    public long VolumesLanded { get; init; }

    /// <summary>How many lofts' reports have landed (Core.Operations.LoftFound.Landed) since the app began, as
    /// <see cref="VolumesLanded"/> counts volumes: what shows one draws it again. Never part of the document.</summary>
    public long LoftsLanded { get; init; }

    /// <summary>How many close checks of a shape have landed or been stopped (Core.Operations.CloseChecks.Landed) since the app began, as
    /// <see cref="VolumesLanded"/> counts volumes: what says how sure a figure is says it again. Never part of the document.</summary>
    public long ChecksLanded { get; init; }

    /// <summary>The results of the last evaluation that finished, and the graph they are of: kept while the next is worked
    /// out, so that what a later edit leaves unchanged (a sketch's model edges, while nothing above the sketch has changed) is
    /// still known (<see cref="SketchCommands.Known"/>). Never shown as a node's result: <see cref="ResultOf"/> is only ever
    /// of <see cref="Graph"/>. Not undone.</summary>
    public (Graph Graph, IReadOnlyDictionary<NodeId, Value> Results)? Settled { get; init; }

    /// <summary>Why the command just run made no change where it refused one, in words for the maker: the store says it
    /// (<see cref="AppStore.Refused"/>) and drops it, and an assistant's tool replies with it. Never kept in a state.</summary>
    public string? Refusal { get => InWords.In(_refusal, Graph.Settings); init => _refusal = InWords.Checked(value); }

    private readonly string? _refusal;

    /// <summary>Whether <see cref="Results"/> and <see cref="Selections"/> are still, in part, those of before a change
    /// the store is working out without clearing them (another call previewed, another function edited): shown
    /// meanwhile, as they were, but never taken as the shape a choice in the view picks on (<see cref="Choose.Part"/>).
    /// False once that change is worked out, and after an edit, whose results start afresh.</summary>
    public bool Stale { get; init; }

    /// <summary>What the last edit that changed something besides its own node changed (D2 of docs/format-4.md): the
    /// inputs that now use an added step, what a delete handed on or left missing, what a block's owner now gives. Said
    /// to the maker, its rows marked, and each change able to be put back while that input is as it left it. It stays
    /// until another edit that says something replaces it, or undo or redo goes to a graph with another account (or
    /// none): an edit that says nothing, a selection or a change of view leaves it. Dismissing it hides it in the app,
    /// and changes nothing here.</summary>
    public Told? Told { get; init; }

    public History History { get; init; } = History.Empty;

    /// <summary>Which document this is: made afresh when one is opened or a new one started, and kept by every edit,
    /// undo and redo within it. What the view keeps for one document (pinned measurements) is let go when it changes,
    /// so it's never shown against another, or against the same file opened again and numbered afresh.</summary>
    public object Document { get; init; } = new();

    /// <summary>
    /// The app's tables (D18 of docs/format-4.md): Swarf's own and the maker's own rows, which an edit that first names a
    /// row copies it from into the document (<see cref="Rows.CopiedIn"/>). The app's, not the document's: kept from one
    /// document to the next, never saved with one, and not undone.
    /// </summary>
    public TableLibrary Library { get; init; } = TableLibrary.Swarf;

    /// <summary>The open file's name, or null for a new graph.</summary>
    public string? FileName { get; init; }

    /// <summary>The graph as last opened or saved.</summary>
    public Graph Saved { get; init; } = Graph.Empty;

    /// <summary>Whether there are changes since the last save. A fill isn't one: it replaces the saved graph with the
    /// filled one wherever it replaces the shown one (<see cref="Selectors.Filled(AppState, Func{Graph, SelectorPlace, Selector, Core.Selection.Expectation?})"/>).</summary>
    public bool Dirty => !ReferenceEquals(Graph, Saved);

    public bool CanUndo => History.Undo.Count > 0;
    public bool CanRedo => History.Redo.Count > 0;

    /// <summary>The selected node, if it is in the graph: the primary, with several selected.</summary>
    public Node? SelectedNode => Selected is { } id ? Graph.Find(id)?.Node : null;

    /// <summary>Every node selected, in their block's order: what a command on all of them works through.</summary>
    public IReadOnlyList<NodeId> SelectedInOrder => Selecting.InOrder(this);

    /// <summary>A node's result, its failure's and its warnings' words in the document's unit (<see cref="InWords"/>), or null
    /// while it is still being worked out.</summary>
    public Value? ResultOf(NodeId id) =>
        ReferenceEquals(ResultsOf, Graph) && Results.TryGetValue(id, out var v) ? InWords.In(v, Graph.Settings.Length) : null;

    /// <summary>
    /// What each selector gave where it is written (<see cref="Core.Evaluation.SelectorResult"/>), for the same graph
    /// as <see cref="Results"/>: its selection on the shape it is of, or the error it is. For a selector in a loop's
    /// body, the last pass's. Filled as the evaluation goes; one not here yet is still being worked out.
    /// </summary>
    public IReadOnlyDictionary<SelectorPlace, Value> Selections { get; init; } = new Dictionary<SelectorPlace, Value>();

    /// <summary>
    /// The inputs an edit gave an edge or a face for an axis before it was known which way that ran (an edge of a function's
    /// input, of a shape still being worked out), each with what it was given: the way is written in when it is known
    /// (<see cref="AxisWays.Known"/>). Not saved: a file that says no way is refused, as nothing tells it from one written by hand.
    /// </summary>
    public IReadOnlyDictionary<(NodeId Node, string Input), Argument> WaysOwed { get; init; } = new Dictionary<(NodeId, string), Argument>();

    /// <summary>What the selector written at a place gave, or null while it isn't worked out, or the results are
    /// another graph's.</summary>
    public Value? SelectionAt(SelectorPlace place) =>
        ReferenceEquals(ResultsOf, Graph) && Selections.TryGetValue(place, out var v) ? InWords.In(v, Graph.Settings.Length) : null;

    /// <summary>
    /// For each loop and function body (by the loop's id, or the function's), the instance of it the maker sees (C14): a
    /// loop's last pass, the call a function is previewed with, each within the instance shown round it; for the same graph
    /// as <see cref="Selections"/>. What Remember stores there, and what picking there remembers.
    /// </summary>
    public IReadOnlyDictionary<string, string> ShownInstances { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// The instance the maker chose to see (a way: a pass of a loop, a call, a call in a pass; C14, the code review's MUST
    /// 1), or null to see each loop's last pass and each function's preview as chosen with <see cref="PreviewWith"/>. Not
    /// undone, as a view isn't; one no longer reached shows the last pass, or the preview's own choice.
    /// </summary>
    public string? Showing { get; init; }

    /// <summary>How many passes each loop the maker sees ran, by the loop's id, for the same graph as <see cref="Results"/>:
    /// what choosing a pass chooses among.</summary>
    public IReadOnlyDictionary<NodeId, int> Passes { get; init; } = new Dictionary<NodeId, int>();

    /// <summary>The instance shown where a node is written, or null outside any loop or function, or while it isn't worked
    /// out.</summary>
    public string? ShownWay(NodeId node) =>
        Ways.Container(Graph, node) is { } container && ShownInstances.TryGetValue(container, out var way) && Ways.Problem(Graph, way, node) is null ? way : null;

    /// <summary>The same, for the selector written at a place.</summary>
    public string? ShownWay(SelectorPlace place) => ShownWay(place.Node);

    /// <summary>
    /// How many times a command has changed the graph in this session (the store counts). A fill, which gives a
    /// selector what it was owed, changes the graph's object and not this: so "has the document been edited since?"
    /// (a drag about to be dropped, a save whose dialogue was open) asks this, never whether the graph is the same
    /// object.
    /// </summary>
    public long Edits { get; init; }

    /// <summary>The title for the window: the file's name, marked when there are unsaved changes.</summary>
    public string Title => $"{(Dirty ? "• " : "")}{FileName ?? "Untitled"} – Swarf";
}
