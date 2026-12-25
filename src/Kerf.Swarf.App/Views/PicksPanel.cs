using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// What was picked in the view, and what to do with it (C14: selectors, not indices). It offers the selectors that
/// select exactly the picks, simplest first, each proved against the solid; the user chooses one, then an action:
/// fillet or chamfer edges, extrude faces, make a selector node, or use them for the selected node's input. Where no
/// selector fits, it picks by number, which the node warns about (the owner's last resort).
/// </summary>
public sealed class PicksPanel : UserControl
{
    private readonly AppStore _store;
    private readonly StackPanel _panel = new() { Spacing = Tokens.SpaceS };
    private IReadOnlySet<ElementRef>? _shownFor;
    private int _version;

    public PicksPanel(AppStore store)
    {
        _store = store;
        Content = new Border
        {
            Child = _panel, Padding = new Thickness(Tokens.SpaceM), CornerRadius = new CornerRadius(Tokens.RadiusM), BorderThickness = new Thickness(1),
        }.Token(Border.BackgroundProperty, Tokens.Background).Token(Border.BorderBrushProperty, Tokens.Border);
        store.Changed += (before, after) =>
        {
            if (!ReferenceEquals(before.Picked, after.Picked) || before.Selected != after.Selected || !ReferenceEquals(before.Results, after.Results) ||
                (before.Choosing is null) != (after.Choosing is null))
            {
                Update();
            }
        };
        Update();
    }

    /// <summary>The picks, made sense of: on which node's solid or sketch, edges or faces, and their numbers.</summary>
    public sealed record Picks(NodeId Source, ModelShape Part, Selects Of, int[] Numbers)
    {
        /// <summary>What was picked on, as the view shows it: the source, or the part of an assembly that places it, where what is made
        /// goes on the part's shape (<see cref="PartPicks"/>).</summary>
        public NodeId On { get; init; } = Source;

        /// <summary>What was picked on, by its id in the view: more than <see cref="On"/> for a part inside an assembly another part places (C36),
        /// which may be in the view more than once.</summary>
        public string Item { get; init; } = Source.Value;

        /// <summary>Whether the picks are one flat face of a solid: what a sketch can be drawn on (D11). A curved face
        /// stands for no plane, and a sketch's own regions are drawn already.</summary>
        public bool OneFlatFace =>
            Of == Selects.Faces && Part is Kerf.Modeling.Part solid && Numbers is [var n] && solid.Faces() is var faces && n >= 0 && n < faces.Count &&
            Core.Operations.Planes.FrameOf(faces[n]) is not null;
    }

    /// <summary>Two faces picked on two solids, in the order picked: the face of the part to move, then the face it goes
    /// against (a placement's, <see cref="PickActions.ForPair"/>).</summary>
    public sealed record Pair(Picks Placed, Picks Against);

    /// <summary>
    /// The picks as a placement's two faces, or why they can't be (faces on more than two solids, or more than one face
    /// on either); null for both where the picks are on one solid or sketch (<see cref="Read"/>'s), or are none.
    /// </summary>
    public static (Pair? Pair, string? Problem) ReadPair(AppState s)
    {
        var items = s.Picked.Select(p => p.Item).Distinct().ToList();
        if (items.Count < 2)
        {
            return (null, null);
        }

        if (s.Picked.Any(p => p.Kind != ElementKind.Face))
        {
            return (null, "Picks on two parts place one against the other by a face of each: pick only faces.");
        }

        if (items.Count > 2 || s.Picked.Count > 2)
        {
            return (null, $"{s.Picked.Count} faces are picked on {items.Count} parts: a part is placed by two, one on the part to move, then " +
                          "Shift+click one on the part it goes against.");
        }

        // In the order picked, where the view kept it; a set from elsewhere (an assistant's) by its own order.
        var order = PickList.Ordered(s.Picked) ?? [.. s.Picked];
        Picks? One(ElementRef pick) =>
            s.Graph.Find(new NodeId(pick.Item)) is not null && PartPicks.PartAt(s, pick.Item) is null && Shown.ShapeOf(s.ResultOf(new NodeId(pick.Item))) is Part solid
                ? new Picks(new NodeId(pick.Item), solid, Selects.Faces, [pick.Index])
                : null;
        return One(order[0]) is { } placed && One(order[1]) is { } against
            ? (new Pair(placed, against), null)
            : (null, "A part is placed against another by a face of each solid: one of the picks isn't on a solid in the graph.");
    }

    /// <summary>The picks as a selection, or why they can't be one.</summary>
    public static (Picks? Picks, string? Problem) Read(AppState s)
    {
        if (s.Picked.Count == 0)
        {
            return (null, null);
        }

        var items = s.Picked.Select(p => p.Item).Distinct().ToList();
        // A solid's or a sketch's (C20: a sketch's regions are picked to extrude them); a curve has no faces.
        // A part inside an assembly another part places is picked on as its own node, wherever it is shown (C36).
        var on = PartPicks.Direct(s, items[0]) ?? new NodeId(items[0]);
        var shape = items.Count == 1 && s.Graph.Find(on) is not null ? Shown.ShapeOf(s.ResultOf(on)) : null;
        if (shape is not null && Core.Values.SurfaceValue.IsSurface(shape))
        {
            return (null, "The picks are on a surface: they can be measured, but nothing is made from a surface's edges or faces. Thicken it, and pick on the solid.");
        }

        var source = on;
        if (shape is not null && PartPicks.IsPart(s, on))
        {
            if (PartPicks.Shape(s, on) is not { } made)
            {
                return (null, PartPicks.Problem(s, on));
            }

            (source, shape) = made;
        }

        if (shape is not (Part or Sketch))
        {
            return (null, "The picks aren't all on one solid or sketch in the graph.");
        }

        var kinds = s.Picked.Select(p => p.Kind).Distinct().ToList();
        if (kinds is not [ElementKind.Edge] and not [ElementKind.Face])
        {
            return (null, kinds.Contains(ElementKind.Vertex)
                ? "No selector selects vertices: pick edges or faces."
                : "Pick only edges or only faces: a selector selects one kind.");
        }

        var of = kinds[0] == ElementKind.Edge ? Selects.Edges : Selects.Faces;
        return (new Picks(source, shape, of, [.. s.Picked.Select(p => p.Index).Order()]) { On = on, Item = items[0] }, null);
    }

    private void Update()
    {
        var s = _store.State;
        // While the view chooses for a selector, the picks are that selector's, and its bar above the view shows them.
        IsVisible = s.Picked.Count > 0 && s.Choosing is null;
        if (!IsVisible || (ReferenceEquals(_shownFor, s.Picked) && _panel.Children.Count > 0))
        {
            return;
        }

        _shownFor = s.Picked;
        _panel.Children.Clear();
        var (picks, problem) = Read(s);
        if (picks is null && ReadPair(s) is { Pair: { } pair })
        {
            // Two faces on two parts: what places one against the other, from the one place it is declared (PickActions).
            var (placed, against) = (Tree.Label(s.Graph, pair.Placed.Source), Tree.Label(s.Graph, pair.Against.Source));
            _panel.Children.Add(Ui.Text($"A face on {placed}, then a face on {against}", Tokens.TextBody, weight: FontWeight.SemiBold));
            _panel.Children.Add(Wrapped($"{placed}, picked first, is the part that moves: put on the face, flush beside it, or with their axes in line.", Tokens.Muted));
            var placing = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, LineSpacing = Tokens.SpaceXs };
            foreach (var action in PickActions.ForPair(_store, pair))
            {
                placing.Children.Add(Action(action, Say));
            }

            _panel.Children.Add(placing);
            return;
        }

        var (joint, noJoint) = picks is null ? Commands.ReadJoint(s) : default;
        if (joint is not null)
        {
            var (first, said, stuck, _) = Commands.Mover(s, _store.Registry, joint);
            var (moves, to) = first ? (joint.First, joint.Second) : (joint.Second, joint.First);
            _panel.Children.Add(Ui.Text($"Join {Telling.Name(s.Graph, moves)} to {Telling.Name(s.Graph, to)}", Tokens.TextBody, weight: FontWeight.SemiBold));
            _panel.Children.Add(Wrapped(stuck ?? (said ?? $"{Telling.Name(s.Graph, moves)}, picked first, is the part that moves.") + " It goes to where the two picks meet; choose one that says \"where they are\" to keep it where it is.", Tokens.Muted));
            var joining = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, LineSpacing = Tokens.SpaceXs };
            foreach (var action in PickActions.ForJoint(_store, joint))
            {
                joining.Children.Add(Action(action, Say));
            }

            _panel.Children.Add(joining);
            return;
        }

        if (picks is null)
        {
            problem = noJoint ?? problem ?? ReadPair(s).Problem;
            if (problem is not null)
            {
                _panel.Children.Add(Wrapped(problem, Tokens.Muted));
            }

            return;
        }

        var what = picks.Of == Selects.Edges ? "edge" : "face";
        _panel.Children.Add(Ui.Text($"{picks.Numbers.Length} {what}{(picks.Numbers.Length == 1 ? "" : "s")} picked on {PartPicks.Called(s, picks.Item)}", Tokens.TextBody, weight: FontWeight.SemiBold));
        if (picks.On != picks.Source)
        {
            _panel.Children.Add(Wrapped(OnShape(s, picks), Tokens.Muted));
        }

        var choices = new StackPanel { Spacing = 2, Name = "Suggestions" };
        choices.Children.Add(Ui.Text("Finding selectors…", Tokens.TextSmall, Tokens.Muted));
        _panel.Children.Add(choices);
        var actions = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, LineSpacing = Tokens.SpaceXs };
        _panel.Children.Add(actions);
        var version = ++_version;
        Ui.Observe(Suggest(picks, choices, actions, version));
    }

    /// <summary>What a feature made from picks on a part of an assembly changes: the part's shape, and so every other part of it.</summary>
    internal static string OnShape(AppState s, Picks picks)
    {
        var others = s.Graph.EveryNode().Where(n => n.Operation == Core.Operations.Flow.Part && n.Id != picks.On && PartPicks.Shape(s, n.Id)?.Node == picks.Source)
                            .Select(n => Telling.Name(s.Graph, n.Id)).ToList();
        return $"What is made goes on its shape, {Telling.Name(s.Graph, picks.Source)}" + (others.Count == 0 ? "." : $", so it changes {Core.Values.AssemblyValue.Listed(others)} too.");
    }

    /// <summary>Works out the suggestions off the UI thread (the search applies selectors to the solid), then shows
    /// them, unless the picks have changed meanwhile.</summary>
    private async Task Suggest(Picks picks, StackPanel choices, WrapPanel actions, int version)
    {
        IReadOnlyList<SelectorSteps> found;
        try
        {
            var state = _store.State;
            found = await Task.Run(() => Suggested(state, picks, 5));
        }
        catch (Exception e) when (Core.KerfFaults.Catches(e, asWas: e is SelectorException or ArgumentException or InvalidOperationException, out var threw))
        {
            // Kerf refusing the search offers no rule, the picks still offered by number; a bug in Kerf is said as Kerf's
            // (C10), never passed over as no rule.
            Core.KerfFaults.Caught(e, threw, "a search for selectors for the picks");
            found = [];
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (version != _version)
            {
                return;
            }

            // The picked solid taken out of the model while its rules were being found (deleted, say): what the panel shows
            // is worked out afresh from the state as it is, which says so, never offered against a node that has gone.
            if (_store.State.Graph.Find(picks.Source) is null)
            {
                _shownFor = null;
                Update();
                return;
            }

            Show(picks, found, choices, actions);
        });
    }

    private void Show(Picks picks, IReadOnlyList<SelectorSteps> found, StackPanel choices, WrapPanel actions)
    {
        choices.Children.Clear();
        var options = found.Count > 0 ? found : [SelectorSteps.Numbered(picks.Numbers)];
        if (found.Count == 0)
        {
            choices.Children.Add(Wrapped("No selector selects exactly these. They can be picked by number, which the node will warn about: " +
                                         "after a change above, the numbers can mean other edges or faces.", Tokens.Warning));
        }

        var chosen = options[0];
        var buttons = new List<RadioButton>();
        foreach (var option in options)
        {
            var radio = new RadioButton
            {
                Content = Selectors.Describe(option.Bound(new NodeReference(picks.Source)), picks.Of, _store.State.Graph), GroupName = $"picks{_version}", IsChecked = option == chosen,
                FontSize = Tokens.TextBody, Name = $"Suggestion{buttons.Count + 1}",
            };
            ToolTip.SetTip(radio, option.CSharp("shape", picks.Of, _ => "…")); // the C# it writes: a pick's steps are all written in
            radio.IsCheckedChanged += (_, _) =>
            {
                if (radio.IsChecked == true)
                {
                    chosen = option;
                }
            };
            buttons.Add(radio);
            choices.Children.Add(radio);
        }

        // What the chosen rule selects of the picked shape now: what the new selector remembers (D6), so it is never made
        // without it.
        Expectation? Selected() => Selectors.Picked(picks.Part, picks.Of, chosen);
        // What can be done with them, from the one place it is declared (PickActions), with the rule chosen above.
        foreach (var action in PickActions.For(_store, picks, () => (chosen, Selected()), ClickedAt?.Invoke(picks), HoleMade))
        {
            actions.Children.Add(Action(action, Say));
        }
    }

    /// <summary>Where on the one face picked the click was, and how far a hole may snap from it (ModelView.ClickedAt).</summary>
    public Func<Picks, (System.Numerics.Vector3 At, double Reach)?>? ClickedAt { get; set; }

    /// <summary>Told where Hole here put a hole, to say what it is held to and open its size.</summary>
    public Action<HoleSpot>? HoleMade { get; set; }

    /// <summary>Says why an action can't be done now.</summary>
    public Action<string> Say { get; set; } = _ => { };

    /// <summary>Does one of the pick's actions (PickActions) by its id ("fillet", "chamfer", "extrude", "shell", "selector",
    /// "similar", …) with the simplest rule for the picks, as the toolbar beside them does.</summary>
    public static void Act(AppStore store, Picks picks, string action) =>
        PickActions.For(store, picks, () => Simplest(store, picks)).FirstOrDefault(a => a.Id == action)?.Invoke(_ => { });

    /// <summary>The simplest rule for the picks, or their numbers if none fits (which warns), with what it selects now:
    /// what the toolbar beside the picks and the view's menu make a node with. The panel offers the other rules.</summary>
    public static (SelectorSteps Steps, Expectation? Selected) Simplest(AppStore store, Picks picks)
    {
        var found = Suggested(store.State, picks, 1);
        var steps = found.Count > 0 ? found[0] : SelectorSteps.Numbered(picks.Numbers);
        return (steps, Selectors.Picked(picks.Part, picks.Of, steps));
    }

    /// <summary>
    /// A new Sketch on one picked face (D11 of docs/format-4.md): the face, by a selector of it, is the sketch's plane;
    /// the sketch starts empty, and sketch mode opens on it. With no steps given, the simplest selector of the face, or
    /// by number if none fits (which warns).
    /// </summary>
    public static void SketchOn(AppStore store, Picks picks, SelectorSteps? steps = null, Expectation? selected = null)
    {
        if (steps is null)
        {
            var found = Suggested(store.State, picks, 1);
            steps = found.Count > 0 ? found[0] : SelectorSteps.Numbered(picks.Numbers);
            selected = Selectors.Picked(picks.Part, picks.Of, steps);
        }

        store.Dispatch(s =>
        {
            var added = Commands.AddForSelection(s, store.Registry, Core.Operations.Flow.Sketch, picks.Of, steps, selected, picks.Source);
            return added.Selected is { } id && !ReferenceEquals(added, s) ? SketchCommands.Enter(added, id) : added;
        });
    }

    /// <summary>A starter sketch on one picked face (D11 of docs/format-4.md): the face, by the simplest selector of it,
    /// is the sketch's plane, and the shape is centred on the sketch's origin, the model's origin dropped onto the face.</summary>
    public static void StarterOn(AppStore store, Picks picks, string kind, int sides)
    {
        var found = Suggested(store.State, picks, 1);
        var steps = found.Count > 0 ? found[0] : SelectorSteps.Numbered(picks.Numbers);
        var selected = Selectors.Picked(picks.Part, picks.Of, steps);
        store.Dispatch(s => Commands.AddStarterOn(s, store.Registry, kind, sides, steps, selected, picks.Source));
    }

    // The rules for the picks, simplest first: what the node's own operation made first, where they are exactly that
    // (F14), then the search's.
    private static IReadOnlyList<SelectorSteps> Suggested(AppState s, Picks picks, int count) =>
        SmoothRuns.First(s.Picked, picks.Part, picks.Of, picks.Numbers,
            Selectors.MadeByFirst(s, picks.Source, picks.Part, picks.Of, picks.Numbers, SelectorSearch.Suggest(picks.Part, picks.Of, picks.Numbers, count: count)));

    /// <summary>Takes the edges picked on to the whole of their smooth run (<see cref="SmoothRuns"/>), so what is made of them follows the run; and gives
    /// what there is to say: where it stops short, or that nothing carries on.</summary>
    public static string? TakeSmoothRun(AppStore store, Picks picks)
    {
        var found = SmoothRuns.Of(picks.Part, picks.Numbers, (store.State.Picked as PickList)?.Rule);
        if (found.Edges.Length > picks.Numbers.Length)
        {
            store.Dispatch(s => Commands.Pick(s, new PickList(found.Edges.Select(n => new ElementRef(picks.Item, ElementKind.Edge, n))) { Rule = found.Rule }));
        }

        return found.Said;
    }

    /// <summary>Picks everything like the picks (vision.md: select similar), so the suggestions cover them all.</summary>
    public static void SelectSimilar(AppStore store, Picks picks)
    {
        var similar = SelectorSearch.Similar(picks.Part, picks.Of, picks.Numbers);
        var kind = picks.Of == Selects.Edges ? ElementKind.Edge : ElementKind.Face;
        store.Dispatch(s => Commands.Pick(s, similar.Select(i => new ElementRef(picks.Item, kind, i)).ToHashSet()));
    }

    private static Button Action(PickAction action, Action<string> say)
    {
        var button = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Children = { Icons.Create(action.Icon, 14), Ui.Text(action.Label) } },
            Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(Tokens.RadiusS), Name = $"Action.{action.Label}",
        };
        if (action.Unavailable is { } why)
        {
            // Shown, never left out where it would be looked for, and saying why when pressed (C26: its help is why).
            button.Opacity = 0.6;
            Avalonia.Automation.AutomationProperties.SetHelpText(button, why);
            ToolTip.SetTip(button, why);
        }

        // Under the app's last line of defence, as Ui.Button's are: "Sketch here" searches the face's selectors before it
        // dispatches, and a fault there is said, not the end of the app.
        button.Click += (_, _) => Ui.Run(() => action.Invoke(say));
        return button;
    }

    private static TextBlock Wrapped(string text, string colour)
    {
        var t = Ui.Text(text, Tokens.TextSmall, colour);
        t.TextWrapping = TextWrapping.Wrap;
        return t;
    }
}
