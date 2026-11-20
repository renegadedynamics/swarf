using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.App.Views;

public sealed partial class GraphPanel
{
    // ----- Runs: rows each working on the one before (owner, 18 November 2026; a picture of the references since D1). A
    // plain move takes the whole run again (owner, 20 November 2026), now without changing any reference.

    /// <summary>
    /// Shows a row's place in a run, rows each working on the one before (<see cref="Moves.Joined"/>): a rail in the
    /// gutter to the row above and below, and a cap where the run hangs from its block's start (a first node working on
    /// what the block starts from). While dragging, the run's rows also join into one outlined card. The rail is drawn from the references and stores nothing: put a node between two rows and the rail between
    /// them goes, while the lower row's input stays what it was, now named in its text.
    /// </summary>
    private void Join(Border view, Node node, int depth, bool up, bool down, bool anchored)
    {
        if (!(up || down || anchored))
        {
            return;
        }

        var x = depth * Indent + 8;
        var top = new Border { Width = 2, IsVisible = up || anchored };
        var bottom = new Border { Width = 2, IsVisible = down };
        Grid.SetRow(bottom, 1);
        var rail = new Grid
        {
            RowDefinitions = new RowDefinitions("*,*"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(x, -6, 0, -6),
            Name = "Rail" + view.Name?["Node".Length..], // for tests: Rail2 joins node 2
        };
        rail.Children.Add(top);
        rail.Children.Add(bottom);
        var parts = new List<Control> { top, bottom };
        var panel = (Panel)view.Child!;
        panel.Children.Insert(0, rail);
        if (anchored)
        {
            var cap = new Border { Width = 8, Height = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(x - 3, -6, 0, 0) };
            // From is the glossary's word for what a block starts from (F3a).
            ToolTip.SetTip(cap, "Works on From: what the node holding this block works on");
            cap.Name = "Anchor" + view.Name?["Node".Length..];
            panel.Children.Insert(0, cap);
            parts.Add(cap);
        }

        if (node.Blocks.Count == 0)
        {
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(x - 2, 0, 0, 0) };
            panel.Children.Insert(0, dot);
            parts.Add(dot);
        }

        foreach (var part in parts)
        {
            part.Token(Border.BackgroundProperty, Tokens.Border);
        }

        _rails.Add((node.Id, [.. parts]));
        Card(view, up, down, node.Id);
    }

    /// <summary>While dragging, joins a run's rows into one outlined card: no gap or rounding between them.</summary>
    private void Card(Border view, bool up, bool down, NodeId id)
    {
        if (_push is null || !(up || down))
        {
            return;
        }

        var r = Tokens.RadiusM;
        view.BorderThickness = new Thickness(1, up ? 0 : 1, 1, down ? 0 : 1);
        view.CornerRadius = new CornerRadius(up ? 0 : r, up ? 0 : r, down ? 0 : r, down ? 0 : r);
        view.Margin = new Thickness(view.Margin.Left, 0, view.Margin.Right, down ? -1 : 0);
        view.Token(Border.BorderBrushProperty, _wallRun.Contains(id) ? Tokens.Error : _dragRun.Contains(id) ? Tokens.Joined : Tokens.Border);
    }

    /// <summary>Which of a block's nodes to fold while dragging: the middle of each run longer than four, keeping its
    /// first and last, and the node held.</summary>
    private HashSet<int> Folded(Graph graph, IReadOnlyList<Node> nodes)
    {
        var folded = new HashSet<int>();
        if (_push is not { } p)
        {
            return folded;
        }

        for (var i = 0; i < nodes.Count;)
        {
            var j = i;
            while (j + 1 < nodes.Count && Moves.Joined(graph, nodes, j + 1, _store.Registry))
            {
                j++;
            }

            if (j - i + 1 > 4)
            {
                folded.UnionWith(Enumerable.Range(i + 1, j - i - 1).Where(k => nodes[k].Id != p.Node));
            }

            i = j + 1;
        }

        return folded;
    }

    /// <summary>The row standing for a folded stretch of a run.</summary>
    private Control MoreRow(NodeId first, int count, int depth)
    {
        var x = depth * Indent + 8;
        var rail = new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(x, -4, 0, -4) };
        rail.Token(Border.BackgroundProperty, _dragRun.Contains(first) ? Tokens.Joined : Tokens.Border);
        var text = Ui.Text($"⋯ {count} more, each working on the one before", Tokens.TextSmall, Tokens.Muted);
        text.Margin = new Thickness(depth * Indent + NumberWidth, 0, 0, 0);
        var row = new Border
        {
            Child = new Panel { Children = { rail, text } },
            Padding = new Thickness(Tokens.SpaceS, 3),
            Margin = new Thickness(Tokens.SpaceXs, 0),
            Name = "More",
        };
        if (_dragRun.Contains(first))
        {
            row.Token(Border.BackgroundProperty, Tokens.Selected);
            row.ZIndex = 10;
            _carried.Add(row);
        }

        Card(row, true, true, first);
        return row;
    }
}
