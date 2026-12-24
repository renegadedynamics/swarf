using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App.Views;

/// <summary>One thing that can be done with what's picked in the view: its id, its words, and what it does, or why it
/// can't be done now. <paramref name="Toolbar"/> is its short label on the toolbar beside the picks, where it is offered
/// there.</summary>
public sealed record PickAction(string Id, string Label, string Icon, Action Run, string? Unavailable = null, string? Toolbar = null)
{
    /// <summary>For an action that may find there is nothing to do only once it is run: runs it, and gives what it has to say.</summary>
    public Func<string?>? Attempt { get; init; }

    /// <summary>Does it, or says why it can't, as a palette command does.</summary>
    public void Invoke(Action<string> say)
    {
        if (Unavailable is { } why)
        {
            say(why);
            return;
        }

        if (Attempt is not null)
        {
            if (Attempt() is { } said)
            {
                say(said);
            }

            return;
        }

        Run();
    }
}

/// <summary>
/// What can be done after a pick (C14; C15, proposed): declared once, here, and read by the picks' panel in the sidebar,
/// the toolbar beside the picks in the view and the view's menu, so all three always offer the same things, and an
/// action added here (Mirror about it, Plane between them) appears in each without any of them naming it.
/// </summary>
public static class PickActions
{
    /// <summary>
    /// The actions for <paramref name="picks"/>, in the order they're offered. <paramref name="rule"/> gives the rule to
    /// make the new node with when one is run (the panel's chosen suggestion; elsewhere the simplest, found then);
    /// <paramref name="clicked"/> where on the picked face the click was and how far it may snap (the model's length of
    /// <see cref="HoleSpot.SnapPixels"/> there), where known, for Hole here; <paramref name="holeMade"/> is told where a
    /// hole was put, so the app can say what it is held to and open its size.
    /// </summary>
    public static IReadOnlyList<PickAction> For(AppStore store, PicksPanel.Picks picks, Func<(SelectorSteps Steps, Expectation? Selected)> rule,
        (Vector3 At, double Reach)? clicked = null, Action<HoleSpot>? holeMade = null)
    {
        var registry = store.Registry;
        var actions = new List<PickAction>();
        // In sketch mode a node beside the sketch would take the selection from it: what adds one says so (C15).
        var sketching = store.State.Sketching is not null ? "In sketch mode only the sketch's own geometry is added: finish or leave the sketch first (Finish, or Esc until out)." : null;
        void Add(string operation) => store.Dispatch(s =>
        {
            var (steps, selected) = rule();
            return Commands.AddForSelection(s, registry, operation, picks.Of, steps, selected, picks.Source);
        });

        // A sketch's edges can't be filleted or chamfered as a solid's are (Round corners rounds a sketch).
        if (picks.Of == Selects.Edges && picks.Part is not Sketch)
        {
            actions.Add(new("fillet", "Fillet", "squircle", () => Add("op.fillet"), Toolbar: "Fillet"));
            actions.Add(new("chamfer", "Chamfer", "diamond", () => Add("op.chamfer"), Toolbar: "Chamfer"));
        }

        // A corner of a sketch, by the edges that meet there: named, for a loft to join at (step 12c of docs/kerf-features.md).
        if (picks.Of == Selects.Edges && picks.Part is Sketch section)
        {
            actions.Add(NameCorner(store, picks, section, rule, sketching));
        }

        if (picks.Of == Selects.Edges)
        {
            // A path to sweep a sketch along, which the new node then asks for (a solid's or a sketch's edges alike).
            actions.Add(new("sweep", "Sweep along", "route", () => Add("op.sweep")));
            // A point part-way along them, to put a hole, an axis or another point at.
            actions.Add(new("point", "Point along it", "circle-dot", () => Add("point.along")));
            // They as one curve, for what follows a curve.
            actions.Add(new("curve", "Curve from them", "route", () => Add("curve.of-edges")));
            // A surface across the loop they make.
            actions.Add(new("patch", "Patch across them", "layers", () => Add("op.patch")));
        }
        else if (picks.Of == Selects.Faces)
        {
            actions.Add(new("extrude", "Extrude", "arrow-up-from-line", () => Add("op.extrude"), Toolbar: "Extrude"));
            actions.Add(new("thicken", "Thicken", "layers-2", () => Add("op.thicken")));
            if (picks.OneFlatFace)
            {
                // A sketch on the face (D11): the face is its plane, and sketch mode opens on it, looking square at it.
                // Only a flat face: a curved one stands for no plane. The short way to it, beside the picks.
                actions.Add(new("sketch", "Sketch here", "pen-line", () =>
                {
                    var (steps, selected) = rule();
                    PicksPanel.SketchOn(store, picks, steps, selected);
                }, sketching, Toolbar: "Sketch here"));
                actions.Add(sketching is null ? HoleHere(store, picks, rule, clicked, holeMade) : HoleNotHere(sketching));
                // This face down on the printer's bed (the document's print orientation): the checks and exports follow.
                if (picks.Part is Part onBed && picks.Numbers is [var bedFace])
                {
                    actions.Add(new("bed", "Put on the bed", "arrow-down", () => store.Dispatch(st => PrintFace.PutOnBed(st, onBed, bedFace))));
                }

                // The solid mirrored about its own face, joined to it: half a part made whole about its flat side.
                actions.Add(new("mirror", "Mirror about it", "split", () => store.Dispatch(st =>
                {
                    var (steps, selected) = rule();
                    return Commands.MirrorAbout(st, registry, steps, selected, picks.Source);
                })));
            }

            else if (picks.Part is Part)
            {
                // Faces picked, but not one flat one: Hole here is there, saying what to pick.
                actions.Add(HoleNotHere(picks.Numbers.Length > 1
                    ? "One hole goes on one flat face: pick just the face where it goes. For several holes, draw points in a sketch on the face and add a Hole after it."
                    : "A hole goes into a flat face, and this one is curved: pick a flat face."));
            }

            if (picks.Numbers.Length == 2 && picks.Part is not Sketch)
            {
                // Two faces, the plane midway between them: what a part is made symmetric about.
                actions.Add(new("between", "Plane between them", "layers-2", () => Add("plane.between")));
            }

            if (picks.Part is Part)
            {
                // Placing needs a face on another part too: offered, saying what to pick next (beside Put on the bed, which
                // is one face and the way up it prints, never a move in the model).
                actions.AddRange(Placements(picks.Numbers.Length == 1
                    ? "Shift+click the face it goes against, on the other part: first a face of the part to move, then the face it goes on."
                    : $"These faces are all on {Name(store.State, picks.Source)}: a part is placed against another part. Pick one face on the part " +
                      "to move, then Shift+click one on the part it goes against."));
            }

            if (picks.Part is not Sketch)
            {
                // Shell: the picked faces left open; draft: them tilted (a solid's faces only).
                if (picks.Part is Part)
                {
                    actions.Add(new("move-faces", picks.Numbers.Length == 1 ? "Move this face" : "Move these faces", "move-right", () => Add("op.move-faces"), Toolbar: "Move"));
                }

                actions.Add(new("shell", "Shell, open here", "square-dashed", () => Add("op.shell"), Toolbar: "Shell"));
                actions.Add(new("draft", "Draft", "triangle-dashed", () => Add("op.draft")));
            }
        }

        if (picks.Of == Selects.Edges && picks.Part is Sketch && picks.Numbers.Length == 1)
        {
            // The one edge at the end of a sketch's shape, rounded right across.
            actions.Add(new("full-round", "Full round", "radius", () => Add("sketch.full-round")));
        }

        if (picks.Part is Part)
        {
            // What is picked drawn on a plane, as a sketch (Project): a gasket from a face, an outline to follow from edges.
            actions.Add(new("project", "Project to a sketch", "arrow-down", () => Add("sketch.project")));
        }

        actions.Add(new("selector", "Selector node", "mouse-pointer-click", () => Add(Selectors.NodeOperation(picks.Of)), Toolbar: "Selector"));

        // The selected node's own input of this kind, where it can reach the picked solid (C7): by name, or by a path into
        // the group or list that holds it; where it can't, offered all the same, saying why, never left out without a word.
        var s = store.State;
        if (s.SelectedNode is { } node && node.Id != picks.Source && registry.Find(node.Operation) is { } op)
        {
            var why = Commands.Reach(s.Graph, registry, node.Id, picks.Source).Why;
            var kind = picks.Of == Selects.Edges ? Core.Values.ValueKind.Edges : Core.Values.ValueKind.Faces;
            foreach (var p in op.Parameters.Where(p => p.Kind != Core.Values.ValueKind.Any && p.Accepts(kind)))
            {
                actions.Add(new($"use.{p.Name}", $"Use for {op.DisplayName}'s {p.DisplayName}", "pencil", () => store.Dispatch(st =>
                {
                    var (steps, selected) = rule();
                    return Commands.UseSelection(st, registry, node.Id, p.Name, picks.Of, steps, selected, picks.Source);
                }), why));
            }
        }

        if (picks.Of == Selects.Edges)
        {
            actions.Add(new("smooth-run", SmoothRuns.Name, "route", () => { }, Toolbar: "Smooth run") { Attempt = () => PicksPanel.TakeSmoothRun(store, picks) });
        }

        actions.Add(new("similar", "Select similar", "search", () => PicksPanel.SelectSimilar(store, picks), Toolbar: "Similar"));
        actions.Add(Clear(store));
        return Remembering(store, actions);
    }

    // What the window is told when a pick's action that makes or edits has run (Repeat, D7), by the store it acts on: one
    // window's, never shared, as tests open several windows side by side.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AppStore, Action<string>> Ran = new();

    /// <summary>Tells <paramref name="ran"/> the command id each action that makes or edits stands for, as it runs from
    /// any way in (the picks' panel, the toolbar beside the picks, the view's menu), so Repeat can start it again.</summary>
    public static void WhenRun(AppStore store, Action<string> ran) => Ran.AddOrUpdate(store, ran);

    /// <summary>The palette command an action makes or edits by, which Repeat starts again: the operation it adds a node of
    /// (Hole here is the Hole's, Sketch here the Sketch's), or the placement; null for one that makes nothing (select
    /// similar, clear, use for an input) or has no palette command of its own (mirror about it, put on the bed).</summary>
    public static string? Repeats(string id) => id switch
    {
        "fillet" or "chamfer" or "sweep" or "extrude" or "thicken" or "shell" or "draft" or "hole" or "patch" or "move-faces" => "op." + id,
        "sketch" => Core.Operations.Flow.Sketch,
        "between" => "plane.between",
        "point" => "point.along",
        "curve" => "curve.of-edges",
        "place-on" => "place.on",
        "place-flush" => "place.flush",
        "place-axes" => "place.axes",
        _ when id.StartsWith("joint-", StringComparison.Ordinal) => Core.Operations.Flow.Joint,
        _ => null,
    };

    private static List<PickAction> Remembering(AppStore store, IEnumerable<PickAction> actions) =>
        [.. actions.Select(a => Repeats(a.Id) is { } command && Ran.TryGetValue(store, out var ran) ? a with { Run = () => Landing(store, a.Run, () => ran(command)) } : a)];

    /// <summary>Runs <paramref name="run"/>, and then <paramref name="landed"/> only if the graph changed: a command that
    /// refused (said why, nothing made) is never what Repeat starts again, nor said to have been done.</summary>
    public static void Landing(AppStore store, Action run, Action landed)
    {
        var before = store.State.Graph;
        run();
        if (!ReferenceEquals(before, store.State.Graph))
        {
            landed();
        }
    }

    /// <summary>
    /// What two faces on two parts offer (<see cref="PicksPanel.Pair"/>): the first part put on the second's face (On it),
    /// level with it beside it (Flush with it), or with the two round faces' axes in line (Axes in line), each one Place
    /// against, one edit and one undo step, selected so its handles show; each unavailable, saying why, where the faces
    /// don't suit it. Named so a maker can tell them from Put on the bed, one face and the way up it prints.
    /// </summary>
    public static IReadOnlyList<PickAction> ForPair(AppStore store, PicksPanel.Pair pair)
    {
        var s = store.State;
        var (placed, against) = (Name(s, pair.Placed.Source), Name(s, pair.Against.Source));
        var why = s.Sketching is not null ? "In sketch mode only the sketch's own geometry is added: finish or leave the sketch first (Finish, or Esc until out)."
            : Commands.PlacementSpot(s.Graph, pair.Placed.Source, pair.Against.Source).Problem;
        static bool Flat(PicksPanel.Picks p) => p.OneFlatFace;
        static bool Round(PicksPanel.Picks p) => p.Part is Part solid && p.Numbers is [var n] && n >= 0 && n < solid.Faces().Count &&
                                                 solid.Faces()[n].GeometryKind is GeometryKind.Cylinder or GeometryKind.Cone;
        string? NotFlat() => Flat(pair.Placed) && Flat(pair.Against) ? null
            : $"The face on {(Flat(pair.Placed) ? against : placed)} is curved: this puts a flat face against a flat face. For a peg and a hole, Align axes.";
        string? NotRound() => Round(pair.Placed) && Round(pair.Against) ? null
            : $"The face on {(Round(pair.Placed) ? against : placed)} isn't round: Align axes puts two round faces' axes in line (a peg in a hole). For flat faces, Put on that face or Make flush.";
        void Place(string how) => store.Dispatch(st => Commands.AddPlacement(st, store.Registry, Pick(store, pair.Placed), Pick(store, pair.Against), how));
        return Remembering(store,
        [
            // Named from the picks, so every way in says which part moves: "Put lid on box".
            new("place-on", $"Put {placed} on {against}", "layers", () => Place("on"), why ?? NotFlat(), Toolbar: $"Put {placed} on {against}"),
            new("place-flush", $"Make {placed} flush with {against}", "scan-line", () => Place("flush"), why ?? NotFlat()),
            new("place-axes", $"Align {placed}'s axis with {against}'s", "circle-dot", () => Place("axes"), why ?? NotRound(), Toolbar: $"Align {placed}'s axis"),
            Clear(store),
        ]);
    }

    /// <summary>
    /// What a pick on each of two parts of an assembly offers (C35): a joint between them, of each kind, and the same leaving the parts where
    /// they are. Two round things offer a hinge first; anything else, fixing one to the other. Each is one edit and one undo step.
    /// </summary>
    public static IReadOnlyList<PickAction> ForJoint(AppStore store, Commands.JointPicks picks)
    {
        var (first, said, why, _) = Commands.Mover(store.State, store.Registry, picks);
        _ = said; // which one moves is in every label
        var (moves, to) = first ? (Name(store.State, picks.First), Name(store.State, picks.Second)) : (Name(store.State, picks.Second), Name(store.State, picks.First));
        PickAction Make(string type, string verb, string icon, bool asTheySit = false, bool toolbar = false) =>
            new($"joint-{type}{(asTheySit ? "-as-it-is" : "")}", asTheySit ? $"{verb}, where they are" : verb, icon,
                () => store.Dispatch(s => Commands.AddJoint(s, store.Registry, type, asTheySit)), why, Toolbar: toolbar ? verb : null);
        PickAction[] round =
        [
            Make(Core.Operations.Joints.Revolute, $"Hinge {moves} to {to}", "rotate-3d", toolbar: true),
            Make(Core.Operations.Joints.Rigid, $"Fix {moves} to {to}", "squares-unite", toolbar: true),
        ];
        return Remembering(store,
        [
            .. picks.Round ? round : round.Reverse(),
            Make(Core.Operations.Joints.Slider, $"Slide {moves} on {to}", "arrow-right"),
            Make(Core.Operations.Joints.Cylindrical, "Turn and slide", "rotate-3d"),
            Make(Core.Operations.Joints.Planar, "Slide flat", "move"),
            Make(Core.Operations.Joints.Ball, "Ball", "circle-dot"),
            Make(Core.Operations.Joints.Revolute, "Hinge", "rotate-3d", asTheySit: true),
            Make(Core.Operations.Joints.Rigid, "Fix", "squares-unite", asTheySit: true),
            Make(Core.Operations.Joints.Slider, "Slide", "arrow-right", asTheySit: true),
            Clear(store),
        ]);
    }

    // The three placements, offered where the picks can't make one yet, each saying what to pick.
    private static IEnumerable<PickAction> Placements(string why) =>
    [
        new("place-on", "Put on that face", "layers", () => { }, why),
        new("place-flush", "Make flush", "scan-line", () => { }, why),
        new("place-axes", "Align axes", "circle-dot", () => { }, why),
    ];

    // A node by the name the maker gave it, its place only where it has none.
    private static string Name(AppState s, NodeId id) => Handles.Called(s.Graph, id);

    // One face of a pair as a placement holds it: the simplest rule for it, with what it selects now.
    private static PlacedPick Pick(AppStore store, PicksPanel.Picks picks)
    {
        var (steps, selected) = PicksPanel.Simplest(store, picks);
        return new PlacedPick(picks.Source, steps, selected, picks.Numbers is [var number] ? number : null);
    }

    // Name this corner: where the picked edges meet, or why they aren't a corner.
    private static PickAction NameCorner(AppStore store, PicksPanel.Picks picks, Sketch sketch, Func<(SelectorSteps Steps, Expectation? Selected)> rule, string? sketching)
    {
        const string id = "name-corner", label = "Name this corner", icon = "circle-dot";
        var edges = sketch.Edges();
        var picked = picks.Numbers.Where(n => n >= 0 && n < edges.Count).Select(n => edges[n]).ToList();
        var (corner, why) = Core.Sketching.PointNames.CornerOf(picked);
        if (corner is not { } at)
        {
            return new(id, label, icon, () => { }, sketching ?? why);
        }

        return new(id, label, icon, () => store.Dispatch(st =>
        {
            var (steps, selected) = rule();
            return SketchCommands.NameCorner(st, store.Registry, picks.Source, at, picked, steps, selected);
        }), sketching, Toolbar: "Name corner");
    }

    /// <summary>Lets go of the picks.</summary>
    public static PickAction Clear(AppStore store) => new("clear", "Clear", "x", () => store.Dispatch(st => Commands.Pick(st, new HashSet<ElementRef>())));

    /// <summary>Hole here, for a pick of vertices (or anything but one flat face of a solid): never left out where a maker
    /// would look for it, and saying what to pick.</summary>
    public static PickAction HoleNotHere(string why) => new("hole", "Hole here", "circle-dot", () => { }, Unavailable: why);

    /// <summary>What a pick no rule can take offers (a mesh's triangles, vertices, edges and faces together): the
    /// actions a maker would look for there, each disabled with <paramref name="why"/>.</summary>
    public static IReadOnlyList<PickAction> NotTaken(string why) =>
    [
        new("fillet", "Fillet", "squircle", () => { }, why), new("chamfer", "Chamfer", "diamond", () => { }, why),
        new("extrude", "Extrude", "arrow-up-from-line", () => { }, why), HoleNotHere(why),
    ];

    /// <summary>What Hole here says for picks that aren't one flat face of a solid.</summary>
    public const string HoleNeedsAFace = "A hole goes into a flat face: click the face where it goes, then Hole here. For holes at several points, " +
                                         "draw them as points in a sketch on the face and add a Hole after it.";

    // Hole here: at the click on the one flat face picked, snapped as Commands.HoleSpotOn says, its words saying where.
    private static PickAction HoleHere(AppStore store, PicksPanel.Picks picks, Func<(SelectorSteps Steps, Expectation? Selected)> rule,
        (Vector3 At, double Reach)? clicked, Action<HoleSpot>? holeMade)
    {
        if (picks.Part is not Part solid || picks.Numbers is not [var face])
        {
            return HoleNotHere(HoleNeedsAFace);
        }

        // Where a pick of the face came without a click (a box, an assistant's), the face's centre is the click.
        var centre = solid.Faces()[face].Center();
        var (at, reach) = clicked ?? (new Vector3((float)centre.X, (float)centre.Y, (float)centre.Z), 1e-6);
        if (Commands.HoleSpotOn(solid, face, at, reach) is not { } spot)
        {
            return HoleNotHere(HoleNeedsAFace);
        }

        if (clicked is null && spot.Snap == HoleSnap.Clicked)
        {
            return HoleNotHere("Click the face where the hole goes: its centre isn't on the face (it is in a hole, or outside an odd shape), so there's nowhere to put it without a click.");
        }

        return new("hole", $"Hole here, {spot.Where}", "circle-dot", () =>
        {
            var (steps, selected) = rule();
            store.Dispatch(s => Commands.AddHoleHere(s, store.Registry, picks.Source, solid, face, steps, selected, spot));
            holeMade?.Invoke(spot);
        });
    }
}
