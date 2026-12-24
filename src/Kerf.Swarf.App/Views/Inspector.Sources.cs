using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using static Kerf.Swarf.App.Views.Editors;

namespace Kerf.Swarf.App.Views;

public sealed partial class Inspector
{
    /// <summary>Where an input comes from: a value typed here, an inline selector, a node it can see (C7), a named node
    /// or item of a group or list it can see, what the if or loop it is in works on, a loop's variable, or a function's
    /// input (C8). Nodes are offered only if their operation gives the right kind of result. The input is always named
    /// (D1 of docs/format-4.md): the node before is one of the nodes, marked with an arrow, not a source of its own.</summary>
    private sealed record Source(string Label, Func<Argument?>? Make, NodeId? Node, IReadOnlyList<PathStep>? Path = null, Argument? Is = null)
    {
        public override string ToString() => Label;
    }

    private bool Gives(Node r, ValueKind kind, IReadOnlyList<ValueKind>? also = null) =>
        // What the node makes, as its operation states it (Operation.Gives: a Move of a sketch is a sketch).
        kind == ValueKind.Any || Commands.OperationOf(S.Graph, Registry, r.Operation)?.Gives(r.Arguments, a => Chains.Gives(S.Graph, Registry, r.Id, a)) is { } output &&
        (output == kind || output == ValueKind.Any || also?.Contains(output) == true ||
         // A group with a shape gives it where a shape goes (Flow.ShapeOf).
         r.Operation == Flow.Group && Flow.ShapeOf(r, Registry.Find) is { } made && Gives(made, kind, also));

    /// <summary>What can feed a parameter of a kind (and any it also accepts: a selector takes a solid or a sketch), seen
    /// from a node.</summary>
    private List<Source> Sources(Node node, ValueKind kind, IReadOnlyList<ValueKind>? also = null)
    {
        var sources = new List<Source>();
        var before = Tree.Before(S.Graph, node.Id);
        foreach (var (r, owner) in Tree.Visible(S.Graph, node.Id))
        {
            // Named nodes as a reference from here writes them (parent.body where the group's own body hides it), with
            // their place, so two bodies can't be mistaken. The node before has an arrow: it is what a new node works on.
            var written = Scopes.Write(S.Graph, node.Id, r.Id);
            var name = (r.Id == before ? BeforeMark : "") + (written ?? NodeText.Describe(S.Graph, Registry, r));
            var where = Tree.Label(S.Graph, r.Id);
            if (owner)
            {
                // Inside a block, its owner means what the block works on (D3): a loop's running result, or what an if
                // or a switch is given, its From. A group or a list gives its nodes nothing.
                if (Flow.TakesFrom(r.Operation) && Gives(r, kind, also))
                {
                    var means = r.Operation is Flow.If or Flow.Switch ? "what it works on" : "its running result";
                    sources.Add(new Source($"{name}: {means} ({where})", null, r.Id));
                }

                continue;
            }

            // A part that places an assembly has no face or edge of its own: those of the parts in it are offered, by the way to each (C36).
            var inner = kind == ValueKind.Placed ? AssemblyShapes.Inner(S.Graph, r) : null;
            if (inner is not null)
            {
                Paths(inner, written ?? where, [], kind, also, sources, r.Id);
            }
            else if (Gives(r, kind, also))
            {
                sources.Add(new Source($"{name} ({where})", null, r.Id));
            }

            if (r.Operation is Flow.Group or Flow.List)
            {
                Paths(r, written ?? where, [], kind, also, sources, r.Id);
            }
        }

        if (kind is ValueKind.Number or ValueKind.Any)
        {
            foreach (var loop in Tree.Loops(S.Graph, node.Id))
            {
                var variable = new LoopVariable(loop.Id);
                sources.Add(new Source($"Pass of {loop.Name ?? Tree.Label(S.Graph, loop.Id)}, from 0", () => variable, null, null, variable));
            }
        }

        if (Tree.FunctionOf(S.Graph, node.Id) is { } function)
        {
            foreach (var input in function.Inputs.Where(i => kind == ValueKind.Any || i.Kind == kind || also?.Contains(i.Kind) == true))
            {
                var argument = new Input(input.Name);
                sources.Add(new Source($"Input {input.Name}", () => argument, null, null, argument));
            }
        }

        return sources;
    }

    /// <summary>The named nodes of a group node and the items of a list node, as deep as they go (C8), that give a kind.</summary>
    private void Paths(Node structure, string text, IReadOnlyList<PathStep> path, ValueKind kind, IReadOnlyList<ValueKind>? also, List<Source> into, NodeId root)
    {
        var nodes = structure.Blocks.SelectMany(b => b.Nodes).ToList();
        for (var i = 0; i < nodes.Count; i++)
        {
            var r = nodes[i];
            PathStep step = structure.Operation is Flow.Group or Flow.Assembly ? new NameStep(r.Name ?? "") : new IndexStep(i);
            if (step is NameStep { Name: "" })
            {
                continue; // an unnamed node in a group isn't one of its named nodes
            }

            var deeper = path.Append(step).ToList();
            var label = text + step;
            if (kind == ValueKind.Placed && AssemblyShapes.Inner(S.Graph, r) is { } inner)
            {
                Paths(inner, label, deeper, kind, also, into, root);
                continue;
            }

            if (Gives(r, kind, also))
            {
                into.Add(new Source(label, null, root, deeper));
            }

            if (r.Operation is Flow.Group or Flow.List)
            {
                Paths(r, label, deeper, kind, also, into, root);
            }
        }
    }

    /// <summary>The choice that takes away an input which may be left out.</summary>
    private const string NotGivenChoice = "Not given";

    /// <summary>What marks the node before in the lists of what an input can use.</summary>
    public const string BeforeMark = "↑ ";

    private Source? Current(List<Source> sources, Argument? argument) => argument switch
    {
        Literal => sources.FirstOrDefault(x => x.Label == "A value"),
        ArgumentList => sources.FirstOrDefault(x => x.Label is PointsHere or CurvesHere),
        // A vector written in is a value, three numbers (D9).
        Call c when Literals.IsVector(c) => sources.FirstOrDefault(x => x.Label == "A value"),
        Selector => sources.FirstOrDefault(x => x.Label == "A selector"),
        NodeReference r => sources.FirstOrDefault(x => x.Node == r.Node && x.Path is null),
        PathReference { Root: NodeReference r } p => sources.FirstOrDefault(x => x.Node == r.Node && x.Path is { } path && path.SequenceEqual(p.Steps)),
        LoopVariable or Input => sources.FirstOrDefault(x => Equals(x.Is, argument)),
        _ => null,
    };

    private Control SourcedEditor(Node node, Parameter p, Argument? argument)
    {
        var sources = new List<Source>();
        // What an if or a loop works on is another node's result, never a value typed in.
        var literal = p.Kind is ValueKind.Number or ValueKind.Vector or ValueKind.Boolean or ValueKind.Any && !p.Optional;
        // Edges or faces, or an input that takes them besides its own kind: an Extrude's profile (D12), a sweep's path, the
        // curve a point is along.
        var selector = p.Kind is ValueKind.Edges or ValueKind.Faces || p.Kind == ValueKind.Curve && p.AlsoAccepts.Contains(ValueKind.Edges) || p.Kind == ValueKind.Sketch && p.AlsoAccepts.Contains(ValueKind.Faces);
        if (literal)
        {
            sources.Add(new Source("A value", () => Literals.Of(p.Default ?? p.Kind switch
            {
                ValueKind.Vector => new VectorValue(0, 0, 0),
                ValueKind.Boolean => new BooleanValue(true),
                ValueKind.Any => new TextValue(""),
                _ => new NumberValue(0, p.Dimension ?? Dimension.None),
            }), null));
        }

        if (p.Item is not null)
        {
            // Nothing given yet is a list with none in it, shown as one to add to; the node says what it needs.
            sources.Add(new Source(HereFor(p), () => argument as ArgumentList ?? (p.Default is { } points ? Literals.Of(points) : new ArgumentList([])), null));
            argument ??= p.Default is null ? new ArgumentList([]) : null;
        }

        // A selector written here (D4): made by Selectors.New, the one way the app makes one, of the nearest shape above
        // that this input can work on (a solid for a Fillet, a Chamfer, a Shell or a Draft; a solid or a sketch else). Offered only where there is such a shape, or the input holds a selector already: with nothing to
        // select of there is no selector to make, and the input says what it needs instead.
        if (selector && (argument is Selector || Selectors.New(S, Registry, node.Id, p) is not null))
        {
            sources.Add(new Source("A selector", () => Selectors.New(_store.State, Registry, node.Id, p) ?? argument, null));
        }

        // What may be left out can be again once it is given (a Sweep's Rail, a curve's Start); a number is by emptying its box.
        var leaving = p.Optional && p.Kind != ValueKind.Number && argument is not null ? new Source(NotGivenChoice, () => null, null) : null;
        if (leaving is not null)
        {
            sources.Add(leaving);
        }

        sources.AddRange(Sources(node, p.Kind, p.AlsoAccepts));
        var current = Current(sources, argument);
        var panel = new StackPanel { Spacing = Tokens.SpaceXs };
        // An input that is another node's result is always named here (D1 of docs/format-4.md), even where there is
        // nothing else to choose; a value typed in needs no list when a value is all it can be.
        if (sources.Count > 1 || current is null || current.Node is not null)
        {
            var combo = new ComboBox
            {
                ItemsSource = sources, SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch,
                PlaceholderText = $"Choose {Describe(p.Kind)}…", Name = $"Source.{p.Name}",
            }.Part("taken from");
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is Source chosen && chosen != current)
                {
                    _store.Dispatch(s => chosen.Node is { } target
                        ? Commands.Reference(s, Registry, node.Id, p.Name, target, chosen.Path, pickedAnew: true)
                        : Commands.SetArgument(s, node.Id, p.Name, chosen.Make!(), pickedAnew: true));
                }
            };
            panel.Children.Add(combo);
        }

        void Set(Value v) => _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, new Literal(v)));
        // One of a sketch's geometry may not be storable now beside its model edges (D11): why is said under the box, and
        // nothing is changed.
        string? SetTo(Argument a)
        {
            if (SketchCommands.ArgumentRefused(_store.State, node.Id, p.Name, a) is { } refused)
            {
                return refused;
            }

            _store.Dispatch(s => Commands.SetArgument(s, node.Id, p.Name, a, _store.Registry));
            return null;
        }
        switch (argument)
        {
            case ArgumentList points when p.Item is not null:
                panel.Children.Add(p.Item.Kind == ValueKind.Vector ? PointsEditor(node, p, points) : CurvesEditor(node, p, points));
                break;
            case Literal { Value: NumberValue } n:
                panel.Children.Add(NumberEditor(S.Graph, node.Id, p, n, SetTo, $"Edit.{p.Name}"));
                break;
            case Literal { Value: VectorValue }:
            case Call vector when Literals.IsVector(vector):
                // Made from the input as the state the change is made to holds it: only what was typed is written. One of a
                // sketch's geometry that can't be stored now beside its model edges (D11) is refused, saying why, as SetTo does.
                panel.Children.Add(VectorEditor(S.Graph, node.Id, argument, make =>
                {
                    if (make(_store.State.Graph.Find(node.Id)?.Node.Arguments.GetValueOrDefault(p.Name)) is { } now &&
                        SketchCommands.ArgumentRefused(_store.State, node.Id, p.Name, now) is { } refused)
                    {
                        return refused;
                    }

                    _store.Dispatch(s =>
                        make(s.Graph.Find(node.Id)?.Node.Arguments.GetValueOrDefault(p.Name)) is { } made ? Commands.SetArgument(s, node.Id, p.Name, made, _store.Registry) : s);
                    return null;
                }, p.Name));
                break;
            case Literal { Value: BooleanValue b }:
            {
                var check = new CheckBox { IsChecked = b.Boolean, Content = Ui.Text(b.Boolean ? "Yes" : "No"), Name = $"Edit.{p.Name}" };
                check.IsCheckedChanged += (_, _) => Set(new BooleanValue(check.IsChecked == true));
                panel.Children.Add(check);
                break;
            }

            case Literal { Value: TextValue or ChoiceValue } l when p.Kind == ValueKind.Any:
            {
                // A switch's value: typed as text, which matches a case by name (C8).
                var box = new TextBox { Text = Flow.CaseKey(l.Value), Name = $"Edit.{p.Name}" };
                Ui.OnCommit(box, () =>
                {
                    var text = box.Text ?? "";
                    Value typed = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x)
                        ? new NumberValue(x, Dimension.None) : new TextValue(text);
                    Set(typed);
                });
                panel.Children.Add(box);
                break;
            }

            case Selector written:
                panel.Children.Add(SelectorEditor(node, p.Name, written));
                break;
            // A named selection (an Edges or a Faces node) given to a Fillet, a Chamfer, a Shell or a Draft: the solid it
            // works on is the one that node selects of (D4), which isn't this node's to change. Said here, with where
            // to change it, since nothing in this node's own inputs would otherwise say which solid it is.
            case NodeReference or PathReference
                when Chain.IsSelection(p.Kind) && Commands.OperationOf(S.Graph, Registry, node.Operation)?.Base(node.Arguments)?.Name == p.Name &&
                     References.Resolve(S.Graph, argument) is { Left.Count: 0 } reached && S.Graph.Find(reached.Target)?.Node is { } named &&
                     Selectors.In(named, null) is { } its:
            {
                var selection = named.Name ?? Tree.Label(S.Graph, named.Id);
                var note = Ui.Text($"It works on the solid {selection} selects of: {NodeText.Argument(S.Graph, Registry, named.Id, its.Of)}. " +
                                   $"To work on another solid, change {selection}'s Of.", Tokens.TextSmall, Tokens.Muted);
                note.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
                note.Name = $"Via.{p.Name}";
                panel.Children.Add(note);
                break;
            }
            case null when p.Optional && p.Kind == ValueKind.Number:
                // A number that may be left out and typed later (a reference image's Distance): its box, empty.
                panel.Children.Add(MissingNumberEditor(S.Graph, node.Id, p, SetTo, $"Edit.{p.Name}"));
                break;
            case null when p.Optional:
                panel.Children.Add(Ui.Text(p.NotGiven is null ? "Not given." : $"{char.ToUpperInvariant(p.NotGiven[0])}{p.NotGiven[1..]}.", Tokens.TextSmall, Tokens.Muted).Note().Also(t => t.Name = $"Default.{p.Name}"));
                break;
            case null when !p.HasDefault:
                panel.Children.Add(Ui.Text($"Needs {Describe(p.Kind)}.", Tokens.TextSmall, Tokens.Error).Note());
                break;
            case null:
                panel.Children.Add(Ui.Text($"Not given: its default, {(p.DefaultFrame is { } frame ? frame.Words : S.Graph.Settings.Show(p.Default!))}, is used.", Tokens.TextSmall, Tokens.Muted).Note().Also(t => t.Name = $"Default.{p.Name}"));
                break;
        }

        return panel;
    }
}
