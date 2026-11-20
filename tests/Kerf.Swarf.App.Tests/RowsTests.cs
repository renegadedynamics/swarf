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
        // M3, Swarf's own unedited and named by nothing now, goes with the same edit (D18): nothing is lost, as the
        // same row would be copied in again.
        Assert.Null(s.Graph.Row(TableKind.Screws, "M3"));

        // Undo takes back the edit, and with it brings M3 back.
        s = Commands.Undo(s);
        Assert.Null(s.Graph.Row(TableKind.Screws, "1/4-20"));
        Assert.Equal(Swarfs("M3"), s.Graph.Row(TableKind.Screws, "M3"));
    }

    [Fact]
    public void An_edited_row_stays_when_nothing_names_it_until_the_maker_removes_it()
    {
        var s = Commands.AddNode(Commands.AddNode(AppState.Empty, Registry, "part.box"), Registry, "op.hole");
        var hole = s.Selected!.Value;
        s = Commands.SetRow(s, TableKind.Screws, Swarfs("M3").With("clearance", new Literal(new NumberValue(3.6, Dimension.Length))));
        s = Commands.SetArgument(s, hole, "size", new Literal(new ChoiceValue("M4")));
        Assert.Equal(3.6, s.Graph.Row(TableKind.Screws, "M3")!.Number("clearance")); // the maker's work stays

        // A row something names can't be removed: its holes would fail. One nothing names can, as an edit.
        Assert.Same(s, Commands.RemoveRow(s, TableKind.Screws, "M4"));
        s = Commands.RemoveRow(s, TableKind.Screws, "M3");
        Assert.Null(s.Graph.Row(TableKind.Screws, "M3"));
        Assert.NotNull(Commands.Undo(s).Graph.Row(TableKind.Screws, "M3"));
    }

    [Fact]
    public void Deleting_the_last_hole_of_a_size_drops_its_unedited_row_and_undo_brings_it_back()
    {
        var s = Commands.AddNode(Commands.AddNode(AppState.Empty, Registry, "part.box"), Registry, "op.hole");
        s = Commands.DeleteNode(s, s.Selected!.Value, Registry);
        Assert.Empty(s.Graph.Tables);
        Assert.Equal(Swarfs("M3"), Commands.Undo(s).Graph.Row(TableKind.Screws, "M3"));
    }

    [Fact]
    public void A_new_Holes_first_size_suits_the_documents_unit()
    {
        var inches = Commands.SetLengthUnit(AppState.Empty, Core.Values.NumberUnit.Inch);
        var s = Commands.AddNode(Commands.AddNode(inches, Registry, "part.box"), Registry, "op.hole");
        Assert.Equal("#8-32", ((ChoiceValue)((Literal)s.Graph[s.Selected!.Value].Arguments["size"]).Value).Choice);
        Assert.Equal(Swarfs("#8-32"), s.Graph.Row(TableKind.Screws, "#8-32"));
        Assert.Null(s.Graph.Row(TableKind.Screws, "M3")); // an inch document holds no M3 it never asked for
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

    // ----- A size followed to where it is used (D18): through a call's input, and a Choice node feeding the call

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, Registry.Find(operation)?.Version ?? 1, arguments);

    private static Literal Size(string key) => new(new ChoiceValue(key));

    private static Literal Mm(double mm) => new(new NumberValue(mm, Dimension.Length));

    /// <summary>A plate, and a function drill(shape, size) whose body is a Hole into the shape at the middle of its top,
    /// sized by the input; and a call of it on the plate, with no size given yet. The document's table has no rows.</summary>
    private static (AppState State, NodeId Call, NodeId Hole) Drill(params Node[] first)
    {
        var hole = N("op.hole", ("at", Literals.Vector(0, 0, 5)), ("target", new Input("shape")), ("size", new Input("size")));
        var function = new Function("fn.drill", "drill", [new FunctionInput("shape", ValueKind.Part), new FunctionInput("size", ValueKind.Choice)], [hole]);
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        var call = N("fn.drill", ("shape", new NodeReference(plate.Id)));
        var graph = Graph.Of([.. first, plate, call]) with { Functions = [function] };
        return (Commands.Opened(graph, "drill.swarf"), call.Id, hole.Id);
    }

    [Fact]
    public void A_size_given_to_a_call_whose_input_reaches_a_Holes_size_copies_its_row_in()
    {
        var (s, call, hole) = Drill();
        s = Commands.SetArgument(s, call, "size", Size("M5"), Registry);
        Assert.Equal(Swarfs("M5"), s.Graph.Row(TableKind.Screws, "M5"));
        // Inside the function, the Hole's size is the size it has now: the call it is previewed with gives M5.
        Assert.Equal("M5", Rows.Now(s, Registry, hole, "size"));
        Assert.Same(TableKind.Screws, Rows.Reached(s.Graph, Registry, "fn.drill", "size")!.Table);
    }

    [Fact]
    public void A_Choice_node_feeding_the_call_copies_in_every_size_it_offers()
    {
        var screw = N(BuiltIn.ChoiceNode, ("value", new Literal(new ChoiceValue("M4") { Of = ["M4", "M6"] }))) with { Name = "screw" };
        var (s, call, hole) = Drill(screw);
        Assert.Empty(s.Graph.Tables);
        s = Commands.SetArgument(s, call, "size", new NodeReference(screw.Id), Registry);
        Assert.NotNull(s.Graph.Row(TableKind.Screws, "M4"));
        Assert.NotNull(s.Graph.Row(TableKind.Screws, "M6"));
        Assert.Equal("M4", Rows.Now(s, Registry, hole, "size"));
    }

    [Fact]
    public void A_Choice_node_given_a_size_the_document_hasnt_got_copies_it_in()
    {
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Commands.AddNode(s, Registry, BuiltIn.ChoiceNode);
        var screw = s.Selected!.Value;
        s = Commands.SetArgument(s, screw, "value", new Literal(new ChoiceValue("M3") { Of = ["M3", "M4"] }), Registry);
        s = Commands.AddNode(s, Registry, "op.hole");
        var hole = s.Selected!.Value;
        s = Commands.SetArgument(s, hole, "size", new NodeReference(screw), Registry);
        Assert.Null(s.Graph.Row(TableKind.Screws, "M8"));

        s = Commands.SetArgument(s, screw, "value", new Literal(new ChoiceValue("M8") { Of = ["M3", "M4", "M8"] }), Registry);
        Assert.Equal(Swarfs("M8"), s.Graph.Row(TableKind.Screws, "M8"));
        Assert.Equal("M8", Rows.Now(s, Registry, hole, "size"));
    }
}
