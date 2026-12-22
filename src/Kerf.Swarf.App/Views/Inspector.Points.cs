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

    /// <summary>
    /// A list of points written in (<see cref="Parameter.Item"/>, a polyline's Points): a row for each, in order, with its
    /// number as every message says it. Each is three boxes, as a vector is anywhere, or a node that gives a point; and is
    /// moved up or down, or taken out, by its own buttons. The button under them adds one.
    /// </summary>
    private StackPanel PointsEditor(Node node, Parameter p, ArgumentList points)
    {
        var panel = new StackPanel { Spacing = Tokens.SpaceS, Name = $"List.{p.Name}" };
        var nodes = Sources(node, ValueKind.Vector);
        void Change(Func<List<Argument>, bool> change) => _store.Dispatch(s => Commands.SetList(s, Registry, node.Id, p.Name, now =>
        {
            List<Argument> items = [.. now];
            return change(items) ? items : null;
        }));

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

                    Argument? made = chosen switch
                    {
                        { Node: { } root, Path: { Count: > 0 } steps } => new PathReference(new NodeReference(root), steps.ToSchematiqList()),
                        { Node: { } target } => new NodeReference(target),
                        _ => chosen.Make?.Invoke(),
                    };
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

            void Button(int column, string icon, string tip, string part, bool can, Func<List<Argument>, bool> change)
            {
                var button = Ui.IconButton(icon, tip, () => Change(change), $"{part}.{name}");
                button.IsEnabled = can;
                Grid.SetColumn(button, column);
                head.Children.Add(button);
            }

            // Each on the list as the state holds it when it is pressed, so one changed meanwhile isn't undone.
            bool Swap(List<Argument> items, int other)
            {
                if (at >= items.Count || other < 0 || other >= items.Count)
                {
                    return false;
                }

                (items[at], items[other]) = (items[other], items[at]);
                return true;
            }

            Button(2, Icons.ArrowUp, $"Move point {k + 1} up", "Up", k > 0, items => Swap(items, at - 1));
            Button(3, Icons.ArrowDown, $"Move point {k + 1} down", "Down", k < points.Items.Count - 1, items => Swap(items, at + 1));
            Button(4, Icons.X, $"Take point {k + 1} out", "Remove", true, items =>
            {
                if (at >= items.Count)
                {
                    return false;
                }

                items.RemoveAt(at);
                return true;
            });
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
