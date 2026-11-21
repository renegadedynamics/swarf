using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Core.Graphs;

namespace Kerf.Swarf.App.Views;

public sealed partial class GraphPanel
{
    // Naming a node in place (owner, 18 November 2026): which node, what's typed so far and why it was refused, kept
    // here as the views are rebuilt while typing (results arriving, say).
    private NodeId? _naming;
    private string _namingText = "";
    private string? _namingError;
    private bool _rebuilding;
    private (NodeId Node, DateTime At, bool OnName)? _lastNamePress;

    // ----- Naming in place

    /// <summary>Starts naming a node in place, in its row: Enter or leaving the box keeps the name, Esc puts it back.</summary>
    public void EditName(NodeId id)
    {
        if (_store.State.Graph.Find(id) is not { } place)
        {
            return;
        }

        (_naming, _namingText, _namingError) = (id, place.Node.Name ?? "", null);
        Rebuild();
    }

    /// <summary>Whether a node is being named.</summary>
    public bool Naming => _naming is not null;

    private Control NameBox(Node node, string path)
    {
        var box = new TextBox
        {
            Text = _namingText, PlaceholderText = "name", Name = $"NameBox{path}", MinWidth = NameWidth - Tokens.SpaceS,
            Padding = new Thickness(4, 1), MinHeight = 0, VerticalAlignment = VerticalAlignment.Center,
        };
        box.TextChanged += (_, _) => _namingText = box.Text ?? "";
        box.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.CaretIndex = box.Text?.Length ?? 0;
        });
        box.KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Enter:
                    CommitName(node.Id);
                    e.Handled = true;
                    break;
                case Key.Escape:
                    (_naming, _namingError) = (null, null);
                    Rebuild();
                    e.Handled = true;
                    break;
            }
        };
        box.LostFocus += (_, _) =>
        {
            if (!_rebuilding && _naming == node.Id)
            {
                CommitName(node.Id);
            }
        };

        var panel = new StackPanel { Spacing = 2, Children = { box } };
        if (_namingError is { } error)
        {
            // Refused names say why in the row, and the box stays open to fix it (wrong must be loud).
            box.Token(TextBox.BorderBrushProperty, Tokens.Error);
            var why = Ui.Text(error, Tokens.TextSmall, Tokens.Error);
            why.TextWrapping = TextWrapping.Wrap;
            why.MaxWidth = 280;
            why.Name = $"NameError{path}";
            panel.Children.Add(why);
        }

        return panel;
    }

    private void CommitName(NodeId id)
    {
        var text = _namingText;
        if (Commands.CheckName(_store.State.Graph, id, text) is { } problem)
        {
            _namingError = problem;
            Rebuild();
            return;
        }

        (_naming, _namingError) = (null, null);
        _store.Dispatch(s => Commands.Rename(s, id, text));
        Rebuild(); // in case the name didn't change, so nothing else rebuilds
    }
}
