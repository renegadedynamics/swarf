using Avalonia.Controls;
using Avalonia.Layout;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Schematiq.Collections;
using static Kerf.Swarf.App.Views.Editors;

namespace Kerf.Swarf.App.Views;

public sealed partial class Inspector
{
    /// <summary>The source of a list of points that is written in the node itself, among those that give it one.</summary>
    private const string PointsHere = "Points written here";

    /// <summary>The same for a list of curves (a loft's rails).</summary>
    private const string CurvesHere = "Curves chosen here";

    private static string HereFor(Parameter p) => p.Item!.Kind == ValueKind.Vector ? PointsHere : CurvesHere;

    /// <summary>
    /// A list of points written in (<see cref="Parameter.Item"/>, a polyline's Points): a row for each, in order, with its
    /// number as every message says it. Each is three boxes, as a vector is anywhere, or a node that gives a point; and is
    /// moved up or down, or taken out, by its own buttons. The button under them adds one.
    /// </summary>
    private StackPanel PointsEditor(Node node, Parameter p, ArgumentList points)
    {
        var panel = new StackPanel { Spacing = Tokens.SpaceS, Name = $"List.{p.Name}" };
        var nodes = Sources(node, ValueKind.Vector);
        void Change(Func<List<Argument>, bool> change) => ChangeList(node, p, change);

        for (var k = 0; k < points.Items.Count; k++)
        {
            var (at, item) = (k, points.Items[k]);
            var name = $"{p.Name}.{k}";
            var row = new StackPanel { Spacing = 2 };
            var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), ColumnSpacing = Tokens.SpaceXs };
            var number = Ui.Text($"{k + 1}", Tokens.TextSmall, Tokens.Muted);
            (number.VerticalAlignment, number.MinWidth) = (VerticalAlignment.Center, 16);
            head.Children.Add(number);
            if (nodes.Count > 0 || !Literals.IsVector(item))
            {
                List<Source> options = [new Source("A value", () => Literals.IsVector(item) ? item : Literals.Vector(0, 0, 0), null), .. nodes];
                var current = Current(options, item);
                var combo = new ComboBox { ItemsSource = options, SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "Choose a point…", Name = $"Source.{name}" }
                    .Part($"point {k + 1} taken from");
                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.SelectedItem is not Source chosen || chosen == current)
                    {
                        return;
                    }

                    var made = Given(chosen);
                    Change(items =>
                    {
                        if (made is null || at >= items.Count)
                        {
                            return false;
                        }

                        items[at] = made;
                        return true;
                    });
                };
                Grid.SetColumn(combo, 1);
                head.Children.Add(combo);
            }

            ItemButtons(head, node, p, at, points.Items.Count);
            row.Children.Add(head);
            if (Literals.IsVector(item))
            {
                row.Children.Add(VectorEditor(S.Graph, node.Id, item, make =>
                {
                    Change(items =>
                    {
                        if (at >= items.Count || make(items[at]) is not { } made)
                        {
                            return false;
                        }

                        items[at] = made;
                        return true;
                    });
                    return null;
                }, name, $"point {k + 1}"));
            }
            else if (item is Missing gone)
            {
                row.Children.Add(Ui.Text($"It was {gone.Was}, which was deleted. Choose another, or take it out.", Tokens.TextSmall, Tokens.Error).Note());
            }

            panel.Children.Add(row);
        }

        var add = Ui.Button("Add a point", () => Change(items =>
        {
            items.Add(NextPoint(items));
            return true;
        }));
        (add.Name, add.HorizontalAlignment) = ($"Add.{p.Name}", HorizontalAlignment.Left);
        panel.Children.Add(add);
        return panel;
    }

    // The list as the state holds it when a change is made, so one changed meanwhile isn't undone.
    private void ChangeList(Node node, Parameter p, Func<List<Argument>, bool> change) => _store.Dispatch(s => Commands.SetList(s, Registry, node.Id, p.Name, now =>
    {
        List<Argument> items = [.. now];
        return change(items) ? items : null;
    }));

    private static Argument? Given(Source chosen) => chosen switch
    {
        { Node: { } root, Path: { Count: > 0 } steps } => new PathReference(new NodeReference(root), steps.ToSchematiqList()),
        { Node: { } target } => new NodeReference(target),
        _ => chosen.Make?.Invoke(),
    };

    // An item's own buttons, at the end of its row: up, down, and out.
    private void ItemButtons(Grid head, Node node, Parameter p, int at, int count)
    {
        var (what, name) = (p.Item!.DisplayName.ToLowerInvariant(), $"{p.Name}.{at}");
        void Button(int column, string icon, string tip, string part, bool can, Func<List<Argument>, bool> change)
        {
            var button = Ui.IconButton(icon, tip, () => ChangeList(node, p, change), $"{part}.{name}");
            button.IsEnabled = can;
            Grid.SetColumn(button, column);
            head.Children.Add(button);
        }

        bool Swap(List<Argument> items, int other)
        {
            if (at >= items.Count || other < 0 || other >= items.Count)
            {
                return false;
            }

            (items[at], items[other]) = (items[other], items[at]);
            return true;
        }

        Button(2, Icons.ArrowUp, $"Move {what} {at + 1} up", "Up", at > 0, items => Swap(items, at - 1));
        Button(3, Icons.ArrowDown, $"Move {what} {at + 1} down", "Down", at < count - 1, items => Swap(items, at + 1));
        Button(4, Icons.X, $"Take {what} {at + 1} out", "Remove", true, items =>
        {
            if (at >= items.Count)
            {
                return false;
            }

            items.RemoveAt(at);
            return true;
        });
    }

    /// <summary>
    /// A list of curves chosen here (a loft's Rails): a row for each, numbered as every message says it, with the node it is
    /// taken from; and under them a box that adds another. A curve is always a node's result: edges picked for one are a Curve
    /// from edges, which remembers them, as an item of a list can't.
    /// </summary>
    private StackPanel CurvesEditor(Node node, Parameter p, ArgumentList curves)
    {
        var what = p.Item!.DisplayName.ToLowerInvariant();
        var panel = new StackPanel { Spacing = Tokens.SpaceS, Name = $"List.{p.Name}" };
        var nodes = Sources(node, p.Item.Kind, p.Item.AlsoAccepts);
        for (var k = 0; k < curves.Items.Count; k++)
        {
            var (at, item) = (k, curves.Items[k]);
            var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), ColumnSpacing = Tokens.SpaceXs };
            var number = Ui.Text($"{k + 1}", Tokens.TextSmall, Tokens.Muted);
            (number.VerticalAlignment, number.MinWidth) = (VerticalAlignment.Center, 16);
            head.Children.Add(number);
            var current = Current(nodes, item);
            var combo = new ComboBox { ItemsSource = nodes, SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = $"Choose a {what}…", Name = $"Source.{p.Name}.{k}" }
                .Part($"{what} {k + 1} taken from");
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is Source chosen && chosen != current && Given(chosen) is { } made)
                {
                    ChangeList(node, p, items =>
                    {
                        if (at >= items.Count)
                        {
                            return false;
                        }

                        items[at] = made;
                        return true;
                    });
                }
            };
            Grid.SetColumn(combo, 1);
            head.Children.Add(combo);
            ItemButtons(head, node, p, at, curves.Items.Count);
            var row = new StackPanel { Spacing = 2 };
            row.Children.Add(head);
            if (item is Missing gone)
            {
                row.Children.Add(Ui.Text($"It was {gone.Was}, which was deleted. Choose another, or take it out.", Tokens.TextSmall, Tokens.Error).Note());
            }

            panel.Children.Add(row);
        }

        if (nodes.Count == 0)
        {
            panel.Children.Add(Ui.Text($"Nothing above gives {p.Item.Wanted}. Add a curve above this node, then choose it here.", Tokens.TextSmall, Tokens.Muted).Note());
            return panel;
        }

        var add = new ComboBox { ItemsSource = nodes, HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = $"Add a {what}…", Name = $"Add.{p.Name}" }.Part($"another {what}");
        add.SelectionChanged += (_, _) =>
        {
            if (add.SelectedItem is Source chosen && Given(chosen) is { } made)
            {
                ChangeList(node, p, items =>
                {
                    items.Add(made);
                    return true;
                });
            }
        };
        panel.Children.Add(add);
        return panel;
    }

    // A new last point: as far again the way the last two go, where both are figures, so it is seen at once and is no point
    // already there; else a centimetre along X from the last that is a figure.
    private static Call NextPoint(List<Argument> items)
    {
        var last = items.TakeLast(2).Select(i => Literals.Value(i) as VectorValue).ToList();
        return last switch
        {
            [{ } a, { } b] when a != b => Literals.Vector(Handles.Exact((2 * b.X) - a.X), Handles.Exact((2 * b.Y) - a.Y), Handles.Exact((2 * b.Z) - a.Z)),
            [.., { } b] => Literals.Vector(b.X + 10, b.Y, b.Z),
            _ => Literals.Vector(10, 0, 0),
        };
    }
}
