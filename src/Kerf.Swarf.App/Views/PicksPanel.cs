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
        /// <summary>Whether the picks are one flat face of a solid: what a sketch can be drawn on (D11). A curved face
        /// stands for no plane, and a sketch's own regions are drawn already.</summary>
        public bool OneFlatFace =>
            Of == Selects.Faces && Part is Kerf.Modeling.Part solid && Numbers is [var n] && solid.Faces() is var faces && n >= 0 && n < faces.Count &&
            Core.Operations.Planes.FrameOf(faces[n]) is not null;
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
        var shape = items.Count == 1 && s.Graph.Find(new NodeId(items[0])) is not null ? Shown.ShapeOf(s.ResultOf(new NodeId(items[0]))) : null;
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
        return (new Picks(new NodeId(items[0]), shape, of, [.. s.Picked.Select(p => p.Index).Order()]), null);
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
        if (picks is null)
        {
            if (problem is not null)
            {
                _panel.Children.Add(Wrapped(problem, Tokens.Muted));
            }

            return;
        }

        var what = picks.Of == Selects.Edges ? "edge" : "face";
        _panel.Children.Add(Ui.Text($"{picks.Numbers.Length} {what}{(picks.Numbers.Length == 1 ? "" : "s")} picked on {Tree.Label(s.Graph, picks.Source)}", Tokens.TextBody, weight: FontWeight.SemiBold));
        var choices = new StackPanel { Spacing = 2, Name = "Suggestions" };
        choices.Children.Add(Ui.Text("Finding selectors…", Tokens.TextSmall, Tokens.Muted));
        _panel.Children.Add(choices);
        var actions = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceXs, LineSpacing = Tokens.SpaceXs };
        _panel.Children.Add(actions);
        var version = ++_version;
        Ui.Observe(Suggest(picks, choices, actions, version));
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
        catch (Exception e) when (e is SelectorException or ArgumentException or InvalidOperationException)
        {
            found = [];
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (version != _version)
            {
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

        var registry = _store.Registry;
        // What the chosen rule selects of the picked shape now: what the new selector remembers (D6), so it is never made
        // without it.
        Expectation? Selected() => Selectors.Picked(picks.Part, picks.Of, chosen);
        void Add(string operation) =>
            _store.Dispatch(s => Commands.AddForSelection(s, registry, operation, picks.Of, chosen, Selected(), picks.Source));

        // A sketch's edges can't be filleted or chamfered as a solid's are (Round corners rounds a sketch).
        if (picks.Of == Selects.Edges && picks.Part is not Sketch)
        {
            actions.Children.Add(Action("Fillet", "squircle", () => Add("op.fillet")));
            actions.Children.Add(Action("Chamfer", "diamond", () => Add("op.chamfer")));
        }

        if (picks.Of == Selects.Edges)
        {
            // A path to sweep a sketch along, which the new node then asks for (a solid's or a sketch's edges alike).
            actions.Children.Add(Action("Sweep along", "route", () => Add("op.sweep")));
        }
        else if (picks.Of == Selects.Faces)
        {
            actions.Children.Add(Action("Extrude", "arrow-up-from-line", () => Add("op.extrude")));
            actions.Children.Add(Action("Thicken", "layers-2", () => Add("op.thicken")));
            if (picks.OneFlatFace)
            {
                // A sketch on the face (D11): the face is its plane, and sketch mode opens on it, looking square at it.
                // Only a flat face: a curved one stands for no plane.
                actions.Children.Add(Action("Sketch on it", "pen-line", () => SketchOn(_store, picks, chosen, Selected())));
            }

            if (picks.OneFlatFace)
            {
                // The solid mirrored about its own face, joined to it: half a part made whole about its flat side.
                actions.Children.Add(Action("Mirror about it", "split", () =>
                    _store.Dispatch(st => Commands.MirrorAbout(st, registry, chosen, Selected(), picks.Source))));
            }

            if (picks.Numbers.Length == 2 && picks.Part is not Sketch)
            {
                // Two faces, the plane midway between them: what a part is made symmetric about.
                actions.Children.Add(Action("Plane between them", "layers-2", () => Add("plane.between")));
            }

            if (picks.Part is not Sketch)
            {
                // Shell: the picked faces left open; draft: them tilted (a solid's faces only).
                actions.Children.Add(Action("Shell, open here", "square-dashed", () => Add("op.shell")));
                actions.Children.Add(Action("Draft", "triangle-dashed", () => Add("op.draft")));
            }
        }

        actions.Children.Add(Action("Selector node", "mouse-pointer-click", () => Add(Selectors.NodeOperation(picks.Of))));

        // The selected node's own input of this kind, if it is below the picked solid and so can use it (C7).
        var s = _store.State;
        if (s.SelectedNode is { } selected && registry.Find(selected.Operation) is { } op && Tree.Visible(s.Graph, selected.Id).Any(v => v.Node.Id == picks.Source && !v.Owner))
        {
            var kind = picks.Of == Selects.Edges ? Core.Values.ValueKind.Edges : Core.Values.ValueKind.Faces;
            foreach (var p in op.Parameters.Where(p => p.Kind != Core.Values.ValueKind.Any && p.Accepts(kind)))
            {
                actions.Children.Add(Action($"Use for {op.DisplayName}'s {p.DisplayName}", "pencil", () =>
                    _store.Dispatch(st => Commands.UseSelection(st, registry, selected.Id, p.Name, picks.Of, chosen, Selected(), picks.Source))));
            }
        }

        actions.Children.Add(Action("Select similar", "search", () => SelectSimilar(_store, picks)));
        actions.Children.Add(Action("Clear", "x", () => _store.Dispatch(st => Commands.Pick(st, new HashSet<ElementRef>()))));
    }

    /// <summary>
    /// Does one of the toolbar's actions with the simplest selector of the picks, or by number if none fits (which
    /// warns): "fillet", "chamfer", "extrude", "shell", "selector" or "similar". The panel offers the other selectors.
    /// </summary>
    public static void Act(AppStore store, Picks picks, string action)
    {
        if (action == "similar")
        {
            SelectSimilar(store, picks);
            return;
        }

        var found = Suggested(store.State, picks, 1);
        var steps = found.Count > 0 ? found[0] : SelectorSteps.Numbered(picks.Numbers);
        var operation = action switch
        {
            "fillet" => "op.fillet",
            "chamfer" => "op.chamfer",
            "extrude" => "op.extrude",
            "shell" => "op.shell",
            _ => Selectors.NodeOperation(picks.Of),
        };
        var selected = Selectors.Picked(picks.Part, picks.Of, steps);
        store.Dispatch(s => Commands.AddForSelection(s, store.Registry, operation, picks.Of, steps, selected, picks.Source));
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
        Selectors.MadeByFirst(s, picks.Source, picks.Part, picks.Of, picks.Numbers, SelectorSearch.Suggest(picks.Part, picks.Of, picks.Numbers, count: count));

    /// <summary>Picks everything like the picks (vision.md: select similar), so the suggestions cover them all.</summary>
    public static void SelectSimilar(AppStore store, Picks picks)
    {
        var similar = SelectorSearch.Similar(picks.Part, picks.Of, picks.Numbers);
        var kind = picks.Of == Selects.Edges ? ElementKind.Edge : ElementKind.Face;
        store.Dispatch(s => Commands.Pick(s, similar.Select(i => new ElementRef(picks.Source.Value, kind, i)).ToHashSet()));
    }

    private static Button Action(string text, string icon, Action run)
    {
        var button = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Children = { Icons.Create(icon, 14), Ui.Text(text) } },
            Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(Tokens.RadiusS), Name = $"Action.{text}",
        };
        // Under the app's last line of defence, as Ui.Button's are: "Sketch on it" searches the face's selectors before it
        // dispatches, and a fault there is said, not the end of the app.
        button.Click += (_, _) => Ui.Run(run);
        return button;
    }

    private static TextBlock Wrapped(string text, string colour)
    {
        var t = Ui.Text(text, Tokens.TextSmall, colour);
        t.TextWrapping = TextWrapping.Wrap;
        return t;
    }
}
