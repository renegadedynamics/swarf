using Schematiq.Collections;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using static Kerf.Swarf.App.Views.Editors;

namespace Kerf.Swarf.App.Views;

public sealed partial class Inspector
{
    // Plane and axis inputs whose maker chose "picked in the view" and hasn't picked yet: the editor waits for a pick with
    // a plain prompt, and the input keeps what it had, rather than being given a guess (the top faces, four top edges)
    // that is at once an error the maker didn't cause (D7 of docs/format-4.md). Each with the argument it had then: once
    // that changes, by a pick or anything else, it is no longer waiting.
    private readonly Dictionary<(NodeId Node, string Parameter), Argument?> _picking = [];

    /// <summary>
    /// A plane's or an axis's editor (D10 of docs/format-4.md): what is set, in words ("XY, 5 mm up", "the top face of
    /// plate", "the axis of the cylinder face of bore"); a list of where it can come from, as every input's list is (a
    /// standard plane or axis, a face or an edge by a selector, or a node that gives one); for a plane, its distance
    /// along its normal; and what it refuses, said under it. A face or an edge is picked in the view as any selection
    /// is, and given to the input from the picks panel ("Use for Mirror's Plane").
    /// </summary>
    private Control PlaneEditor(Node node, Parameter p, Argument? argument)
    {
        var plane = p.Kind == ValueKind.Plane;
        var (start, distance) = PlaneArguments.Split(argument ?? p.DefaultArgument);
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };

        // An axis taken from an edge or a face: what it is taken from is what is chosen here, and which way it points its own line.
        var from = plane ? start : AxisWays.Taken(start)?.From ?? start;
        var isSelector = from is Selector;
        var waiting = _picking.TryGetValue((node.Id, p.Name), out var had) && Literals.Same(had, argument) && !isSelector;
        if (!waiting)
        {
            _picking.Remove((node.Id, p.Name));
        }

        var said = PlaneArguments.Words(S.Graph, Registry, node.Id, argument, p, plane ? null : PlaneArguments.Derived(S, node.Id, start));
        var words = Ui.Text(waiting ? $"Nothing picked yet: {said} until one is" : said, Tokens.TextBody, weight: FontWeight.SemiBold);
        words.TextWrapping = TextWrapping.Wrap;
        words.Name = $"Words.{p.Name}";
        panel.Children.Add(words);

        // Where it comes from: a standard one, a picked face or edge, or a node that gives one (a work plane). A plane keeps
        // the distance it is moved by as the state the change is made to holds it, never as this editor was built with.
        // But a surface isn't moved by one: it cuts where it is, so choosing one lets the distance go.
        bool Surface(AppState s, Argument? from) => p.AlsoAccepts.Contains(ValueKind.Surface) && from is not null && Chains.Gives(s.Graph, Registry, node.Id, from) == ValueKind.Surface;
        Argument Keep(AppState s, Argument chosen) => plane && !Surface(s, chosen) ? PlaneArguments.Join(chosen, Now(s, node.Id, p.Name).Distance) : chosen;
        var sources = new List<Source>();
        // The sketch's own axes first, where the operation takes a sketch (a Revolve's: D10), by the names the messages
        // use: they follow the sketch onto any plane, and the vertical is the default.
        if (p.SketchAxesOf is not null)
        {
            foreach (var own in new[] { SketchFrame.Vertical, SketchFrame.Horizontal })
            {
                sources.Add(new Source(char.ToUpperInvariant(own.Words[0]) + own.Words[1..], () => own, null, null, own));
            }
        }

        var keys = plane ? PlaneValue.Standard.Select(s => s.Key) : AxisValue.Standard.Select(s => s.Key);
        foreach (var key in keys)
        {
            Value standard = plane ? PlaneValue.Named(key)! : AxisValue.Named(key)!;
            sources.Add(new Source(key, () => new Literal(standard), null, null, new Literal(standard)));
        }

        // One that may be left out (a Sweep's Keep facing) can be again once it is given.
        if (p.Optional && argument is not null)
        {
            sources.Add(new Source(NotGivenChoice, () => null, null));
        }

        // Picking starts with nothing picked: the input waits for the maker's pick, given from the picks panel.
        var picking = new Source(plane ? "A face, picked in the view" : "An edge or a face, picked in the view", null, null);
        sources.Add(picking);
        sources.AddRange(Sources(node, p.Kind, [.. plane ? [ValueKind.Faces] : new[] { ValueKind.Edges, ValueKind.Faces }, .. p.AlsoAccepts]));
        var current = from switch
        {
            _ when isSelector || waiting => picking,
            Literal l => sources.FirstOrDefault(x => Equals(x.Is, l)),
            SketchFrame f => sources.FirstOrDefault(x => Equals(x.Is, f)),
            NodeReference r => sources.FirstOrDefault(x => x.Node == r.Node && x.Path is null),
            PathReference { Root: NodeReference r } path => sources.FirstOrDefault(x => x.Node == r.Node && x.Path is { } steps && steps.SequenceEqual(path.Steps)),
            _ => null,
        };
        var combo = new ComboBox
        {
            ItemsSource = sources, SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = plane ? "Choose a plane…" : "Choose an axis…", Name = $"Source.{p.Name}",
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not Source chosen || chosen == current)
            {
                return;
            }

            if (chosen == picking)
            {
                _picking[(node.Id, p.Name)] = argument;
                Avalonia.Threading.Dispatcher.UIThread.Post(BuildParameters);
                return;
            }

            _picking.Remove((node.Id, p.Name));
            if (chosen.Label == NotGivenChoice)
            {
                _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, null, _store.Registry));
                return;
            }

            Argument made = chosen.Node is { } target
                ? chosen.Path is { Count: > 0 } path ? new PathReference(new NodeReference(target), path.ToSchematiqList()) : new NodeReference(target)
                : chosen.Make!()!;
            _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, Keep(s, made), _store.Registry));
        };
        panel.Children.Add(combo);

        // A face's or an edge's selector, edited as any selector written into an input is: its shape, its steps, what it selects.
        if (from is Selector selector)
        {
            panel.Children.Add(SelectorEditor(node, p.Name, selector));
        }

        if (!plane && !waiting && AxisWays.Offered(S, node, p.Name) is var (way, turns))
        {
            panel.Children.Add(WayButton(node, p, way, turns));
        }

        if (plane && !(distance is null && Surface(S, start)))
        {
            panel.Children.Add(DistanceEditor(node, p, start, distance));
        }

        var operation = Commands.OperationOf(S.Graph, Registry, node.Operation);
        var use = $"Use for {operation?.DisplayName}'s {p.DisplayName}";
        // A node that makes a sketch (a Sketch, a Text, a Place) shows only its sketch while it is selected, so no face of
        // the solid can be picked then: the hint says the way that works, with the solid selected, in the words on screen.
        var onlyItsSketch = plane && operation?.Output == ValueKind.Sketch;
        // A node uses only what is above it: with no solid above, the Faces node made from one would be below, out of
        // this list, so the hint says to move the sketch first.
        var solidAbove = Tree.Visible(S.Graph, node.Id).Any(v => !v.Owner && Gives(v.Node, ValueKind.Part));
        const string route = "select the solid, click the face in the view and choose Selector node, then choose that node here. " +
                             "Or, with the solid selected, click the face and choose Sketch here, for a new sketch there.";
        var hint = Ui.Text(onlyItsSketch
            ? solidAbove
                ? "To draw it on a face: " + route
                : "To draw it on a face, the solid must come before it: move the sketch below the solid (Move the node down, Alt+Down). " +
                  "Then " + route
            : waiting
            ? p.TakesFaces ? $"Pick a flat face, for its whole plane, or a curved face or several that join, to cut along them, in the view, then {use}."
            : plane ? $"Pick a flat face in the view, then {use}." : $"Pick a straight edge, or a round face (its axis) or a flat face (its normal), in the view, then {use}."
            : p.TakesFaces ? $"Or pick a flat face, for its whole plane, or a curved face or several that join, to cut along them, in the view, then {use}."
            : plane ? $"Or pick one flat face in the view, then {use}."
            : $"Or pick one straight edge, a hole's or a cylinder's round face, or a flat face (its normal), in the view, then {use}.",
            Tokens.TextSmall, waiting ? Tokens.Text : Tokens.Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Name = $"Hint.{p.Name}";
        panel.Children.Add(hint);

        // What it refuses: a curved face for a plane, a curved edge for an axis, several faces. The node's own error says
        // it; it is said here too, under the input it is about.
        var refused = Editors.Problem($"Refused.{p.Name}");
        if (S.ResultOf(node.Id) is ErrorValue error &&
            (error.Code is "swarf.not-a-plane" or "swarf.not-an-axis" or KeptWays.BadAxis && error.Input == p.Name ||
             error.Code == BuiltIn.NoSketchPlane && p.SketchAxesOf is not null))
        {
            Say(refused, error.Message + (error.Try is { } tryThis ? $" {tryThis}" : ""));
        }

        panel.Children.Add(refused);
        return panel;
    }

    // Turns round an axis taken from an edge or a face, or, where nothing says which way it points or that can't be told any more,
    // points it the way it would be if it were picked now.
    private Button WayButton(Node node, Parameter p, string way, bool turns)
    {
        var button = new Button
        {
            Name = $"Way.{p.Name}", Padding = new Avalonia.Thickness(8, 4), CornerRadius = new Avalonia.CornerRadius(Tokens.RadiusS), HorizontalAlignment = HorizontalAlignment.Left,
            Content = Ui.Text(turns ? "Turn it round" : $"Point it towards {KeptWays.Named(way)}"),
        };
        ToolTip.SetTip(button, $"Points the axis towards {KeptWays.Named(way)}. It keeps that way when the model changes.");
        Named(button, $"{p.DisplayName}: point it towards {KeptWays.Named(way)}");
        button.Click += (_, _) => Ui.Run(() => _store.Dispatch(s => AxisWays.Point(s, node.Id, p.Name, way)));
        return button;
    }

    // A plane or an axis input as a state holds it: what it starts from, and the distance a plane is moved by.
    private static (Argument? Base, Argument? Distance) Now(AppState s, NodeId node, string parameter) =>
        PlaneArguments.Split(s.Graph.Find(node)?.Node.Arguments.GetValueOrDefault(parameter));

    /// <summary>A plane's distance along its normal: a length, a name or an expression, as a number's box takes it; nought
    /// leaves the plane as it starts.</summary>
    private Control DistanceEditor(Node node, Parameter p, Argument? start, Argument? distance)
    {
        var shown = distance is null ? "0" : Expressions.Write(S.Graph, node.Id, distance);
        var box = new TextBox
        {
            Text = shown, Name = $"Edit.{p.Name}.distance", MinWidth = 80, PlaceholderText = "0: on the plane itself",
            InnerLeftContent = Ui.Text("along its normal", Tokens.TextSmall, Tokens.Muted).Also(t => t.Margin = new Avalonia.Thickness(Tokens.SpaceS, 0, Tokens.SpaceXs, 0)),
        }.Part("distance along its normal");
        var problem = Editors.About(Editors.Problem($"Problem.{p.Name}.distance"), box);
        Ui.OnCommit(box, () =>
        {
            if ((box.Text ?? "") == shown || start is null)
            {
                return;
            }

            var parsed = Expressions.ParseField(S.Graph, node.Id, box.Text ?? "", Dimension.Length);
            if (parsed.Argument is not { } typed)
            {
                Say(problem, $"\"{box.Text}\" can't be read: {parsed.Problem} The distance is still {shown}.");
                return;
            }

            Say(problem, null);
            if (distance is null || !Literals.Same(typed, distance))
            {
                // Moved from what the plane starts from as the state the change is made to holds it (its default where
                // none is written): a face chosen in the view since this box was built is kept, never written back over
                // by the one it showed then.
                _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, PlaneArguments.Join(Now(s, node.Id, p.Name).Base ?? start, typed), _store.Registry));
            }
        });
        return new StackPanel { Spacing = 2, Children = { box, problem } };
    }
}
