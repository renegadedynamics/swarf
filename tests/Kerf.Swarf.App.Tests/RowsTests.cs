using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The rows a document holds (D18 of docs/format-4.md): copied in from the app's table by the edit that first names
/// them, the maker's own before Swarf's; never by opening a file, never over a row the document has; and kept with
/// the document, undone with the edit that brought them.
/// </summary>
public sealed class RowsTests
{
    private static readonly Registry Registry = Registry.Default;

    private static TableRow Swarfs(string key) => TableLibrary.Swarf.Row(TableKind.Screws, key)!;

    [Fact]
    public void A_new_Hole_copies_its_default_size_in_and_a_size_chosen_copies_that_one()
    {
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Commands.AddNode(s, Registry, "op.hole");
        Assert.Equal(Swarfs("M3"), s.Graph.Row(TableKind.Screws, "M3"));

        s = Commands.SetArgument(s, s.Selected!.Value, "size", new Literal(new ChoiceValue("1/4-20")));
        Assert.Equal(Swarfs("1/4-20"), s.Graph.Row(TableKind.Screws, "1/4-20"));
        // M3, the document's already, stays: it may be the maker's, and a file means what it holds.
        Assert.NotNull(s.Graph.Row(TableKind.Screws, "M3"));

        s = Commands.Undo(s);
        Assert.Null(s.Graph.Row(TableKind.Screws, "1/4-20"));
    }

    [Fact]
    public void A_Choice_node_wired_to_a_size_copies_in_every_size_it_offers()
    {
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Commands.AddNode(s, Registry, BuiltIn.ChoiceNode);
        var screw = s.Selected!.Value;
        s = Commands.SetArgument(s, screw, "value", new Literal(new ChoiceValue("M4") { Of = ["M4", "M6"] }));
        Assert.Empty(s.Graph.Tables); // offering sizes names none until a size takes it
        s = Commands.AddNode(s, Registry, "op.hole");
        s = Commands.SetArgument(s, s.Selected!.Value, "size", new NodeReference(screw));
        Assert.NotNull(s.Graph.Row(TableKind.Screws, "M4"));
        Assert.NotNull(s.Graph.Row(TableKind.Screws, "M6"));
    }

    [Fact]
    public void The_makers_own_row_is_copied_in_before_Swarfs_and_a_documents_row_is_never_replaced()
    {
        var mine = Swarfs("M3").With("clearance", new Literal(new NumberValue(3.6, Dimension.Length))) with { Source = "mine" };
        var library = TableLibrary.Swarf.WithMakers([new Table(TableKind.Screws, Schematiq.Collections.SchematiqList.Create(mine))]);
        var s = Commands.AddNode(Commands.New(library), Registry, "part.box");
        s = Commands.AddNode(s, Registry, "op.hole");
        Assert.Equal(mine, s.Graph.Row(TableKind.Screws, "M3"));

        // Opened elsewhere, with Swarf's table alone: the document's own M3 is what it reads, and no edit replaces it.
        var opened = Commands.Opened(s.Graph, "plate.swarf");
        opened = Commands.AddNode(opened, Registry, "op.hole");
        Assert.Equal(mine, opened.Graph.Row(TableKind.Screws, "M3"));
    }

    [Fact]
    public void Opening_a_file_with_a_size_missing_copies_nothing_until_the_maker_adds_it()
    {
        var s = Commands.AddNode(Commands.AddNode(AppState.Empty, Registry, "part.box"), Registry, "op.hole");
        var missing = s.Graph.WithoutRow(TableKind.Screws, "M3");
        var opened = Commands.Opened(missing, "plate.swarf");
        Assert.Null(opened.Graph.Row(TableKind.Screws, "M3"));
        // Another edit, which names nothing new, leaves it missing: loud, until the maker chooses.
        var renamed = Commands.Rename(opened, opened.Graph.Nodes[0].Id, "plate");
        Assert.Null(renamed.Graph.Row(TableKind.Screws, "M3"));
        Assert.Equal(Swarfs("M3"), Commands.AddRow(renamed, TableKind.Screws, "M3").Graph.Row(TableKind.Screws, "M3"));
    }

    [Fact]
    public void An_edited_rows_source_says_it_was_edited_and_from_what_in_the_same_step()
    {
        var s = Commands.AddNode(Commands.AddNode(AppState.Empty, Registry, "part.box"), Registry, "op.hole");
        var swarfs = Swarfs("M3");
        s = Commands.SetRow(s, TableKind.Screws, swarfs.With("clearance", new Literal(new NumberValue(3.6, Dimension.Length))));
        Assert.Equal("edited; was " + swarfs.Source, s.Graph.Row(TableKind.Screws, "M3")!.Source);

        // Edited again, it still says what it was first: never "edited; was edited; was …".
        s = Commands.SetRow(s, TableKind.Screws, s.Graph.Row(TableKind.Screws, "M3")!.With("tap", new Literal(new NumberValue(2.6, Dimension.Length))));
        Assert.Equal("edited; was " + swarfs.Source, s.Graph.Row(TableKind.Screws, "M3")!.Source);

        // A source given anew is the maker's words, kept; and one undo takes back a figure and its source together.
        Assert.Equal("my printer", Commands.SetRow(s, TableKind.Screws, s.Graph.Row(TableKind.Screws, "M3")! with { Source = "my printer" })
                                           .Graph.Row(TableKind.Screws, "M3")!.Source);
        s = Commands.Undo(Commands.Undo(s));
        Assert.Equal(swarfs, s.Graph.Row(TableKind.Screws, "M3"));
    }
}
