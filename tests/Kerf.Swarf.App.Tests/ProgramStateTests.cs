using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The commands and questions for the sheet as a program (C8): rows in blocks, functions, parameters, cases.</summary>
public sealed class ProgramStateTests
{
    private static readonly Registry Registry = Registry.Default;

    private static AppState Add(AppState s, params string[] operations) =>
        operations.Aggregate(s, (st, op) => Commands.AddRow(st, Registry, op));

    /// <summary>A box, then a repeat whose body has a cylinder and a cut.</summary>
    private static (AppState State, Row Box, Row Loop) Loop()
    {
        var s = Add(AppState.Empty, "part.box", "flow.for");
        var box = s.Sheet.Rows[0];
        var loop = s.Sheet.Rows[1];
        s = Commands.AddInto(s, Registry, "part.cylinder", loop.Id, "body");
        s = Commands.AddInto(s, Registry, "op.cut", loop.Id, "body");
        return (s, box, s.Sheet[loop.Id]);
    }

    [Fact]
    public void A_flow_row_comes_with_its_blocks()
    {
        var s = Add(AppState.Empty, "part.box", "flow.while", "value.object");
        Assert.Equal(["condition", "body"], s.Sheet.Rows[1].Blocks.Select(b => b.Name));
        Assert.Equal(["properties"], s.Sheet.Rows[2].Blocks.Select(b => b.Name));
    }

    [Fact]
    public void Rows_are_added_into_blocks_and_after_the_selected_row_in_the_same_block()
    {
        var (s, _, loop) = Loop();
        var body = loop.Block("body")!.Rows;
        Assert.Equal(["part.cylinder", "op.cut"], body.Select(r => r.Operation));
        Assert.Equal(body[1].Id, s.Selected);
        Assert.Equal(2, s.Sheet.Rows.Count); // nothing was added at the top level

        // The cut's shape is the row above: in the body, the cylinder.
        Assert.IsType<Above>(body[1].Arguments["shape"]);

        s = Commands.Select(s, body[0].Id);
        s = Commands.AddRow(s, Registry, "op.move");
        Assert.Equal(["part.cylinder", "op.move", "op.cut"], s.Sheet[loop.Id].Block("body")!.Rows.Select(r => r.Operation));
    }

    [Fact]
    public void Deleting_and_moving_stay_within_the_block()
    {
        var (s, _, loop) = Loop();
        var body = loop.Block("body")!.Rows;
        s = Commands.MoveRow(s, body[1].Id, -1);
        Assert.Equal(["op.cut", "part.cylinder"], s.Sheet[loop.Id].Block("body")!.Rows.Select(r => r.Operation));
        Assert.Same(s, Commands.MoveRow(s, body[1].Id, -1)); // already first in its block

        s = Commands.DeleteRow(s, body[1].Id);
        Assert.Equal(body[0].Id, s.Selected); // the next in the block
        s = Commands.DeleteRow(s, body[0].Id);
        Assert.Equal(loop.Id, s.Selected); // the block is empty: its owner
        Assert.Empty(s.Sheet[loop.Id].Block("body")!.Rows);
    }

    [Fact]
    public void A_row_moves_into_the_block_above_and_out_again()
    {
        var (s, box, loop) = Loop();
        s = Commands.Select(s, loop.Id);
        s = Commands.AddRow(s, Registry, "op.move"); // after the loop, at the top level
        var moved = s.Selected!.Value;
        Assert.Same(s, Commands.MoveOut(s, moved)); // not in a block

        s = Commands.MoveIn(s, moved);
        Assert.Equal(["part.cylinder", "op.cut", "op.move"], s.Sheet[loop.Id].Block("body")!.Rows.Select(r => r.Operation));
        Assert.Equal(moved, s.Selected);
        Assert.Equal("row 2, body 3", Tree.Label(s.Sheet, moved));

        s = Commands.MoveOut(s, moved);
        Assert.Equal([box.Id, loop.Id, moved], s.Sheet.Rows.Select(r => r.Id));
        var onBox = Commands.Select(s, box.Id);
        Assert.Same(onBox, Commands.MoveIn(onBox, box.Id)); // nothing above it with blocks
        Assert.Equal(3, Commands.Undo(s).Sheet[loop.Id].Block("body")!.Rows.Count); // each move is one undo step
    }

    [Fact]
    public void Moving_through_the_rows_goes_into_blocks()
    {
        var (s, box, loop) = Loop();
        s = Commands.Select(s, box.Id);
        var order = new List<RowId?> { s.Selected };
        for (var i = 0; i < 4; i++)
        {
            s = Commands.SelectBy(s, 1);
            order.Add(s.Selected);
        }

        var body = loop.Block("body")!.Rows;
        Assert.Equal([box.Id, loop.Id, body[0].Id, body[1].Id, body[1].Id], order);
    }

    [Fact]
    public void Rows_are_labelled_and_see_what_C7_says()
    {
        var (s, box, loop) = Loop();
        var cut = loop.Block("body")!.Rows[1];
        Assert.Equal("row 2", Tree.Label(s.Sheet, loop.Id));
        Assert.Equal("row 2, body 2", Tree.Label(s.Sheet, cut.Id));

        var visible = Tree.Visible(s.Sheet, cut.Id);
        Assert.Equal([(loop.Block("body")!.Rows[0].Id, false), (loop.Id, true), (box.Id, false)], visible.Select(v => (v.Row.Id, v.Owner)));
        Assert.Equal(box.Id, Tree.Above(s.Sheet, loop.Block("body")!.Rows[0].Id)); // a block's first row starts from above its owner
        Assert.Equal([loop.Id], Tree.Loops(s.Sheet, cut.Id).Select(r => r.Id));
    }

    [Fact]
    public void A_row_with_blocks_depends_on_their_last_rows_and_a_loop_variable_on_its_loop()
    {
        var (s, _, loop) = Loop();
        var cylinder = loop.Block("body")!.Rows[0];
        var cut = loop.Block("body")!.Rows[1];
        s = Commands.SetArgument(s, cylinder.Id, "height", new LoopVariable(loop.Id));
        var dependencies = new Dependencies(s.Sheet);
        Assert.Contains(cut.Id, dependencies.Uses(loop.Id));
        Assert.Contains(loop.Id, dependencies.Uses(cylinder.Id));
        Assert.Contains(cylinder.Id, dependencies.Uses(cut.Id));
    }

    [Fact]
    public void A_new_function_is_edited_and_its_rows_go_into_its_body()
    {
        var s = Add(AppState.Empty, "part.box");
        s = Commands.NewFunction(s, "Hole");
        var f = Assert.Single(s.Sheet.Functions);
        Assert.Equal("fn.hole", f.Id);
        Assert.Equal(f.Id, s.Editing);

        s = Add(s, "part.cylinder", "op.cut");
        Assert.Single(s.Sheet.Rows);
        Assert.Equal(["part.cylinder", "op.cut"], s.Sheet.Function(f.Id)!.Body.Select(r => r.Operation));
        Assert.Equal("Hole, row 2", Tree.Label(s.Sheet, s.Selected!.Value));

        // A second function of the same name gets its own id; undoing it stops editing it.
        var before = Commands.EditFunction(s, null);
        var again = Commands.NewFunction(before, "Hole");
        Assert.Equal("fn.hole2", again.Editing);
        Assert.Null(Commands.Undo(again).Editing);
    }

    [Fact]
    public void A_function_is_called_like_an_operation_with_its_inputs_defaults()
    {
        var s = Commands.NewFunction(AppState.Empty, "Plate");
        var f = s.Sheet.Function(s.Editing!)!;
        s = Commands.SetFunction(s, f with { Inputs = [new FunctionInput("size", ValueKind.Number, Dimension.Length, new NumberValue(20, Dimension.Length))] });
        s = Commands.EditFunction(s, null);
        s = Commands.AddRow(s, Registry, f.Id);
        var call = Assert.Single(s.Sheet.Rows);
        Assert.Equal(f.Id, call.Operation);
        Assert.Equal(new Literal(new NumberValue(20, Dimension.Length)), call.Arguments["size"]);
        Assert.Equal("Plate: 20 mm", RowText.Describe(s.Sheet, Registry, call));
    }

    [Fact]
    public void Only_top_level_numbers_matter_as_parameters_and_the_flag_is_one_undo_step()
    {
        var s = Add(AppState.Empty, "value.number");
        var id = s.Sheet.Rows[0].Id;
        s = Commands.SetParameter(s, id, true);
        Assert.True(s.Sheet[id].IsParameter);
        Assert.Same(s, Commands.SetParameter(s, id, true));
        Assert.False(Commands.Undo(s).Sheet[id].IsParameter);
    }

    [Fact]
    public void Cases_are_added_before_the_default_and_removed()
    {
        var s = Add(AppState.Empty, "flow.switch");
        var id = s.Sheet.Rows[0].Id;
        s = Commands.AddCase(s, id, "round");
        s = Commands.AddCase(s, id, "square");
        Assert.Same(s, Commands.AddCase(s, id, "round"));
        Assert.Equal(["case round", "case square", "default"], s.Sheet[id].Blocks.Select(b => b.Name));
        s = Commands.RemoveBlock(s, id, "case round");
        Assert.Equal(["case square", "default"], s.Sheet[id].Blocks.Select(b => b.Name));
    }

    [Fact]
    public void A_reference_into_an_object_names_it_and_reads_as_a_path()
    {
        var s = Add(AppState.Empty, "value.object");
        var obj = s.Sheet.Rows[0].Id;
        s = Commands.AddInto(s, Registry, "value.number", obj, "properties");
        var length = s.Selected!.Value;
        s = Commands.Rename(s, length, "length");
        s = Commands.Select(s, obj);
        s = Commands.AddRow(s, Registry, "part.box");
        var box = s.Selected!.Value;
        s = Commands.Reference(s, Registry, box, "length", obj, [new PropertyStep("length")]);
        Assert.Equal("object1", s.Sheet[obj].Name);
        Assert.Equal("Box: object1.length × 10 mm × 10 mm", RowText.Describe(s.Sheet, Registry, s.Sheet[box]));

        // A row can't point at one it can't see: a row inside the object, from below it.
        Assert.Same(s, Commands.Reference(s, Registry, box, "width", length));
    }

    [Fact]
    public void A_name_cant_reach_into_objects_or_clash_with_a_function_body_row()
    {
        var s = Add(AppState.Empty, "part.box");
        Assert.NotNull(Commands.CheckName(s.Sheet, s.Sheet.Rows[0].Id, "a.b"));
        s = Commands.NewFunction(s, "Hole");
        s = Add(s, "part.cylinder");
        s = Commands.Rename(s, s.Selected!.Value, "pin");
        var message = Commands.CheckName(s.Sheet, s.Sheet.Rows[0].Id, "pin");
        Assert.Equal("Hole, row 1 is already called \"pin\".", message);
    }

    [Fact]
    public async Task The_store_previews_a_functions_body_with_its_inputs_defaults()
    {
        var pumped = new PumpedStore();
        pumped.Dispatch(s => Commands.NewFunction(s, "Peg"));
        var f = pumped.State.Sheet.Function(pumped.State.Editing!)!;
        pumped.Dispatch(s => Commands.SetFunction(s, f with
        {
            Inputs = [new FunctionInput("radius", ValueKind.Number, Dimension.Length, new NumberValue(2, Dimension.Length))],
        }));
        pumped.Dispatch(s => Commands.AddRow(s, Registry, "part.cylinder"));
        var cylinder = pumped.State.Selected!.Value;
        pumped.Dispatch(s => Commands.SetArgument(s, cylinder, "radius", new Input("radius")));
        await pumped.Settle();
        var part = Assert.IsType<PartValue>(pumped.State.ResultOf(cylinder)).Part;
        Assert.Equal(Math.PI * 4 * 10, part.Volume, 3);
    }

    [Fact]
    public void A_name_inside_an_object_is_qualified_by_the_object_for_the_picker()
    {
        // C7: names don't leak out of objects, so the inspector's picker shows a lid's body as lid.body beside the body
        // at the top, and the two can't be mistaken.
        var s = Add(AppState.Empty, "part.box", Flow.Object);
        var body = s.Sheet.Rows[0];
        var lid = s.Sheet.Rows[1];
        s = Commands.Rename(s, body.Id, "body");
        s = Commands.Rename(s, lid.Id, "lid");
        s = Commands.AddInto(s, Registry, "part.box", lid.Id, "properties");
        var inner = s.Sheet[lid.Id].Block("properties")!.Rows[0];
        s = Commands.Rename(s, inner.Id, "body");

        Assert.Equal("body", Tree.QualifiedName(s.Sheet, body.Id));
        Assert.Equal("lid.body", Tree.QualifiedName(s.Sheet, inner.Id));
        Assert.Equal("lid", Tree.QualifiedName(s.Sheet, lid.Id));
    }
}
