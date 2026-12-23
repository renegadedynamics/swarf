using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// An import's file in the inspector (D19 of docs/format-4.md): what it is, how it is kept, and whether it is there and
/// as brought in; with what can be done: take the new file where it changed, keep it in the document where it is kept by
/// path, and choose the file again.
/// </summary>
public sealed partial class Inspector
{
    /// <summary>Asks for a file to put in an import node's place (the app's file dialog); null where there is none.</summary>
    public Action<NodeId>? ChooseFile { get; set; }

    /// <summary>Reads a file outside the document's folder that the maker chooses to (C28: "Read it").</summary>
    public Action<NodeId>? ReadOutside { get; set; }

    /// <summary>Make editable (C28): the selected imported drawing made a sketch, by the palette's own command, so its
    /// reason is said where it can't be done now.</summary>
    public Action? MakeEditable { get; set; }

    private Control FileEditor(Node node, Parameter p)
    {
        var file = Importing.FileOf(node);
        var panel = new StackPanel { Spacing = Tokens.SpaceXs, Name = $"Edit.{p.Name}" };
        string said;
        string? warning = null;
        if (file is null)
        {
            said = "No file yet: Import… in the palette, or drop one on the window.";
        }
        else
        {
            var kept = file.IsEmbedded ? "kept in the document" : $"kept beside it, at {file.Path}";
            said = $"{file.Name}, {FileValue.Bytes(file.Size)}, {kept}.";
            if (file.Read is { Outside: not null, Problem: { } outside })
            {
                warning = outside + " Read it if you chose this file: Swarf then reads it for this document on this computer.";
            }
            else if (file.Read is { Problem: { } problem })
            {
                warning = $"It can't be read: {problem}";
            }
            else if (file.Changed)
            {
                warning = "It has changed since it was brought in: what is shown is the file as it is now.";
            }
        }

        var text = Ui.Text(said, Tokens.TextSmall);
        text.TextWrapping = TextWrapping.Wrap;
        text.Name = $"File.{p.Name}";
        panel.Children.Add(text);
        if (warning is not null)
        {
            var w = Ui.Text(warning, Tokens.TextSmall, Tokens.Warning);
            w.TextWrapping = TextWrapping.Wrap;
            w.Name = $"FileProblem.{p.Name}";
            panel.Children.Add(w);
        }

        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        if (file is { Read.Outside: not null } && ReadOutside is { } readIt)
        {
            var read = Ui.Button("Read it", () => readIt(node.Id), accent: true);
            read.Name = "ReadOutsideFile";
            read.Margin = new Avalonia.Thickness(0, 0, Tokens.SpaceXs, Tokens.SpaceXs);
            buttons.Children.Add(read);
        }

        if (file is { Changed: true })
        {
            var take = Ui.Button("Take the new file", () => _store.Dispatch(s => Importing.TakeNew(s, node.Id)), accent: true);
            take.Name = "TakeNewFile";
            take.Margin = new Avalonia.Thickness(0, 0, Tokens.SpaceXs, Tokens.SpaceXs);
            buttons.Children.Add(take);
        }

        if (file is { IsEmbedded: false, Content: not null })
        {
            var embed = Ui.Button("Keep it in the document", () => _store.Dispatch(s => Importing.Embed(s, node.Id)));
            embed.Name = "EmbedFile";
            embed.Margin = new Avalonia.Thickness(0, 0, Tokens.SpaceXs, Tokens.SpaceXs);
            buttons.Children.Add(embed);
        }

        // An imported drawing is made a sketch of its own geometry here too (the palette's and the node menu's Make editable).
        if (node.Operation == BuiltIn.ImportDrawingId && MakeEditable is { } editable)
        {
            var make = Ui.Button(Editable.Command, editable);
            make.Name = "MakeEditable";
            make.Explained(Editable.Description);
            make.Margin = new Avalonia.Thickness(0, 0, Tokens.SpaceXs, Tokens.SpaceXs);
            buttons.Children.Add(make);
        }

        if (ChooseFile is { } choose)
        {
            var again = Ui.Button("Choose file…", () => choose(node.Id));
            again.Name = "ChooseFile";
            again.Margin = new Avalonia.Thickness(0, 0, Tokens.SpaceXs, Tokens.SpaceXs);
            buttons.Children.Add(again);
        }

        if (buttons.Children.Count > 0)
        {
            panel.Children.Add(buttons);
        }

        return panel;
    }
}
