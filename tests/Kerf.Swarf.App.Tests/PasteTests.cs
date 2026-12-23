using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Cut, copy and paste (F4 of docs/format-4.md): a paste follows duplicate, and what it used that can't be seen
/// where it lands is taken away and said.</summary>
public sealed class PasteTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    [Fact]
    public void A_paste_is_a_copy_after_the_selected_node_that_nothing_uses_keeping_a_free_name()
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var fillet = Node.Create("op.fillet", 1, ("edges", Sel.Edges(new NodeReference(plate.Id), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1))).WithName("eased");
        var graph = Graph.Of(plate, fillet);
        var clip = Clip.Of(graph, fillet.Id)!;

        // Cut and pasted back, it keeps its name; pasted beside itself, it takes the next free number, as a duplicate.
        var cut = Commands.DeleteNode(AppState.Empty with { Graph = graph, Selected = fillet.Id }, fillet.Id, Registry);
        var (back, refused) = Commands.Paste(cut with { Selected = plate.Id }, Registry, clip);
        Assert.Null(refused);
        var pasted = back.Graph.Nodes[1];
        Assert.NotEqual(fillet.Id, pasted.Id);
        Assert.Equal("eased", pasted.Name);
        Assert.Equal(new NodeReference(plate.Id), Sel.Of(pasted));

        var (again, _) = Commands.Paste(AppState.Empty with { Graph = graph, Selected = fillet.Id }, Registry, clip);
        Assert.Equal(["plate", "eased", "eased2"], again.Graph.Nodes.Select(n => n.Name));
        Assert.Empty(References.Changed(graph, again.Graph)); // nothing uses it
        Assert.Single(again.History.Undo);
    }

    [Fact]
    public void Pasted_above_what_it_uses_the_input_is_taken_away_and_said()
    {
        var size = Node.Create("value.number", 1, ("value", Mm(8))).WithName("size");
        var plate = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(20)), ("height", new NodeReference(size.Id))).WithName("plate");
        var graph = Graph.Of(size, plate);
        var (after, _) = Commands.Paste(AppState.Empty with { Graph = graph, Selected = null }, Registry, Clip.Of(graph, plate.Id)!);
        var copy = after.Graph.Nodes[^1];
        Assert.Equal(new NodeReference(size.Id), copy.Arguments["height"]); // at the end it sees size: kept

        // A graph of its own (another document), with no size in it: the height is missing, and says why.
        var (elsewhere, refused) = Commands.Paste(AppState.Empty, Registry, Clip.Of(graph, plate.Id)!);
        Assert.Null(refused);
        var lone = elsewhere.Graph.Nodes[0];
        Assert.Equal(new Missing("size", "size", Missing.NotWherePasted), lone.Arguments["height"]);
        Assert.Equal("1 input is missing, as what it used can't be seen where it was pasted: plate's height.",
            Telling.Text(elsewhere.Graph, Registry, elsewhere.Told!));
        GraphFile.Read(GraphFile.Write(elsewhere.Graph)); // and it saves
    }

    [Fact]
    public void Every_node_of_the_program_graph_pastes_into_another_graph_and_saves()
    {
        // Between documents: each node of a graph with an if, a group, a loop, a list and a function, pasted into the
        // bracket. Each lands (a call of a function the bracket doesn't have brings the function with it, said), saves,
        // and says each input it took away.
        var program = EditSweepTests.Program();
        var bracket = AppState.Empty with { Graph = Examples.Bracket() };
        foreach (var node in program.Nodes)
        {
            var (after, refused) = Commands.Paste(bracket, Registry, Clip.Of(program, node.Id)!);
            Assert.Null(refused);
            if (node.Operation == "fn.hole")
            {
                Assert.True(Commands.SameFunction(program.Function("fn.hole")!, after.Graph.Function("fn.hole")!));
                Assert.Contains("The function Hole was brought with it.", Telling.Text(after.Graph, Registry, after.Told!), StringComparison.Ordinal);
            }

            GraphFile.Read(GraphFile.Write(after.Graph));
            var told = after.Told;
            foreach (var copy in after.Graph.Nodes.Skip(bracket.Graph.Nodes.Count).SelectMany(n => Deleting.Inside(n)))
            {
                foreach (var (name, argument) in after.Graph[copy].Arguments)
                {
                    if (argument is Missing { Gone: Missing.NotWherePasted })
                    {
                        Assert.Contains(told!.Missing, c => c.Node == copy && c.Parameter == name);
                    }
                }
            }
        }
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public async Task Ctrl_C_and_Ctrl_V_copy_and_paste_the_selected_node_and_Ctrl_X_cuts_it()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Avalonia.Controls.Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var plate = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var pin = Node.Create("part.cylinder", 1, ("diameter", Mm(4)), ("height", Mm(10))).WithName("pin");
        view.Store.Dispatch(s => s with { Graph = Graph.Of(plate, pin), Selected = plate.Id });
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var command = OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control;
        void Press(Avalonia.Input.Key key, Avalonia.Input.PhysicalKey physical)
        {
            Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, key, command, physical, null);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Press(Avalonia.Input.Key.C, Avalonia.Input.PhysicalKey.C);
        Press(Avalonia.Input.Key.V, Avalonia.Input.PhysicalKey.V);
        Assert.Equal(["plate", "plate2", "pin"], view.Store.State.Graph.Nodes.Select(n => n.Name));

        // Cut: nothing uses the pin, so it goes at once; pasted after the plate, it keeps its name.
        view.Store.Dispatch(s => Commands.Select(s, pin.Id));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Press(Avalonia.Input.Key.X, Avalonia.Input.PhysicalKey.X);
        await Task.Delay(10, TestContext.Current.CancellationToken);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(["plate", "plate2"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Press(Avalonia.Input.Key.V, Avalonia.Input.PhysicalKey.V);
        Assert.Equal(["plate", "pin", "plate2"], view.Store.State.Graph.Nodes.Select(n => n.Name));
        window.Close();
    }

    [Fact]
    public void A_pasted_call_means_the_function_it_called_brought_with_it_where_the_graph_has_none_or_another()
    {
        // The review of F4's find: function ids come from names, so the hole plate's call of its Hole, pasted into the
        // program graph, whose Hole has another body and no input "at", quietly called the program's.
        var holePlate = Examples.HolePlate();
        var call = holePlate.EveryNode().Single(n => n.Operation == "fn.hole");
        var theirs = holePlate.Function("fn.hole")!;
        var clip = Clip.Of(holePlate, call.Id)!;

        // Into a graph whose Hole is another function: the copy's is brought under a free name, and that is said.
        var program = EditSweepTests.Program();
        var (into, refused) = Commands.Paste(AppState.Empty with { Graph = program }, Registry, clip);
        Assert.Null(refused);
        var copy = into.Graph[into.Told!.Node!.Value];
        // Brought under an id of its own, never one made from its name (C14: a function's id is unique for the document's life).
        Assert.NotEqual("fn.hole", copy.Operation);
        Assert.StartsWith(Function.Prefix, copy.Operation, StringComparison.Ordinal);
        Assert.Equal(program.Function("fn.hole"), into.Graph.Function("fn.hole")); // the graph's own is untouched
        var brought = into.Graph.Function(copy.Operation)!;
        Assert.Equal("Hole2", brought.Name);
        Assert.Equal(theirs.Inputs, brought.Inputs);
        Assert.Equal(theirs.Body.Select(n => n.Operation), brought.Body.Select(n => n.Operation));
        Assert.Empty(brought.Body.Select(n => n.Id).Intersect(theirs.Body.Select(n => n.Id))); // its own ids
        Assert.Contains("This graph's Hole is another function, so the one it calls was brought with it as Hole2.",
            Telling.Text(into.Graph, Registry, into.Told), StringComparison.Ordinal);
        GraphFile.Read(GraphFile.Write(into.Graph));

        // Into a graph with no Hole: brought as it is, and said.
        var (bracket, _) = Commands.Paste(AppState.Empty with { Graph = Examples.Bracket() }, Registry, clip);
        Assert.Equal("fn.hole", bracket.Graph[bracket.Told!.Node!.Value].Operation);
        Assert.Equal(theirs.Inputs, bracket.Graph.Function("fn.hole")!.Inputs);
        Assert.Contains("The function Hole was brought with it.", Telling.Text(bracket.Graph, Registry, bracket.Told), StringComparison.Ordinal);

        // Into a graph whose Hole is the same (another hole plate, its nodes with other ids): that one is called, and
        // nothing is brought. Pasted within its own graph, likewise.
        var other = Examples.HolePlate();
        var (same, _) = Commands.Paste(AppState.Empty with { Graph = other }, Registry, clip);
        Assert.Equal("fn.hole", same.Graph[same.Told!.Node!.Value].Operation);
        Assert.Single(same.Graph.Functions);
        var (own, _) = Commands.Paste(AppState.Empty with { Graph = holePlate }, Registry, clip);
        Assert.Single(own.Graph.Functions);
    }

    [Fact]
    public void Pasted_out_of_the_if_it_was_in_its_reference_to_the_if_is_taken_away_not_turned_into_the_ifs_output()
    {
        // The review of F4's find: ease, inside the if eased, rounds what eased works on (the plate). Pasted after raised,
        // at the top, eased can still be seen, but there it means the if's output, so the copy would round something else
        // in silence. What a node that held the original meant can't be meant from outside it: taken away, and said.
        var program = EditSweepTests.Program();
        var eased = program.Nodes.Single(n => n.Name == "eased");
        var ease = eased.Blocks[0].Nodes[0];
        var raised = program.Nodes.Single(n => n.Name == "raised");
        var (after, refused) = Commands.Paste(AppState.Empty with { Graph = program, Selected = raised.Id }, Registry, Clip.Of(program, ease.Id)!);
        Assert.Null(refused);
        var copy = after.Graph[after.Told!.Node!.Value];
        Assert.Equal(raised.Id, after.Graph.Nodes[after.Graph.Find(copy.Id)!.Index - 1].Id);
        // Its edges were of what the if works on, which can't be seen out here: the selector keeps its rule, and its shape
        // is a missing input, saying so (D4: a selector always says what it selects of).
        Assert.IsType<Missing>(Sel.Of(copy));
        Assert.Equal(Sel.In(ease).Steps, Sel.In(copy).Steps);
        Assert.Contains(after.Told.Missing, c => c.Node == copy.Id && c.Parameter == "edges");
        Assert.Contains("missing, as what it used can't be seen where it was pasted", Telling.Text(after.Graph, Registry, after.Told), StringComparison.Ordinal);

        // Pasted beside the original, inside the same if, it means what it meant: kept.
        var (beside, _) = Commands.Paste(AppState.Empty with { Graph = program, Selected = ease.Id }, Registry, Clip.Of(program, ease.Id)!);
        var twin = beside.Graph[beside.Told!.Node!.Value];
        Assert.Equal(new NodeReference(eased.Id), Sel.Of(twin));
        Assert.Empty(beside.Told.Missing);
    }

    [Fact]
    public void Pasted_into_the_loop_it_used_its_reference_to_the_loop_is_taken_away_not_turned_into_the_running_result()
    {
        var program = EditSweepTests.Program();
        var bored = program.Nodes.Single(n => n.Name == "bored"); // uses the loop drilled's result
        var drilled = program.Nodes.Single(n => n.Name == "drilled");
        var pass = drilled.Blocks[0].Nodes[^1];
        var (after, _) = Commands.Paste(AppState.Empty with { Graph = program, Selected = pass.Id }, Registry, Clip.Of(program, bored.Id)!);
        var copy = after.Graph[drilled.Id].Blocks[0].Nodes[^1];
        Assert.NotEqual(new NodeReference(drilled.Id), copy.Arguments.GetValueOrDefault("shape"));
        Assert.Contains(after.Told!.Missing, c => c.Node == copy.Id && c.Parameter == "shape");
    }

    // ----- The rows pasted holes name (D18, as the review of F12 found)

    private static TableRow Swarfs(string key) => TableLibrary.Swarf.Row(TableKind.Screws, key)!;

    /// <summary>Document A: a plate and a Hole of M3 into its top, A's M3 opened to 3.6 mm (the maker's printer).</summary>
    private static (Graph Graph, Node Hole) DocumentA()
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("plate");
        var hole = Node.Create("op.hole", 1, ("at", Literals.Vector(0, 0, 5)), ("target", new NodeReference(plate.Id)), ("size", new Literal(new ChoiceValue("M3"))))
            .WithName("holes");
        var opened = Swarfs("M3").With("clearance", Mm(3.6)) with { Source = "edited; was " + Swarfs("M3").Source };
        return (Graph.Of(plate, hole).WithRow(TableKind.Screws, opened), hole);
    }

    [Fact]
    public void A_pasted_hole_brings_its_documents_row_where_this_document_has_none()
    {
        var (a, hole) = DocumentA();
        var (b, refused) = Commands.Paste(AppState.Empty, Registry, Clip.Of(a, hole.Id)!);
        Assert.Null(refused);
        // A's M3, as it was: 3.6 mm, not Swarf's 3.4.
        Assert.Equal(a.Row(TableKind.Screws, "M3"), b.Graph.Row(TableKind.Screws, "M3"));
        // And undone with the paste.
        Assert.Null(Commands.Undo(b).Graph.Row(TableKind.Screws, "M3"));
    }

    [Fact]
    public void A_pasted_hole_takes_this_documents_row_where_it_differs_and_says_so_with_a_way_to_keep_the_copied_figures()
    {
        var (a, hole) = DocumentA();
        var here = Graph.Empty.WithRow(TableKind.Screws, Swarfs("M3"));
        var (b, _) = Commands.Paste(AppState.Empty with { Graph = here }, Registry, Clip.Of(a, hole.Id)!);
        // The document's M3 stands: a size means one thing in a document.
        Assert.Equal(Swarfs("M3"), b.Graph.Row(TableKind.Screws, "M3"));
        var differs = Assert.Single(b.Told!.Rows);
        Assert.Equal("M3", differs.Key);
        Assert.Contains("The pasted M3 takes this document's M3, whose figures differ: its clearance hole is 3.4 mm here and 3.6 mm in the copy. " +
                        "A size means one thing in a document.", Telling.Text(b.Graph, Registry, b.Told!));

        // Kept: the pasted hole is given A's figures as typed sizes.
        var kept = Rows.KeepCopied(b, Registry, differs);
        var pasted = kept.Graph[differs.Holes.Single()];
        Assert.Equal("custom", ((ChoiceValue)((Literal)pasted.Arguments["size"]).Value).Choice);
        Assert.Equal(3.6, ((NumberValue)((Literal)pasted.Arguments["diameter"]).Value).Number);
        Assert.Equal(6.5, ((NumberValue)((Literal)pasted.Arguments["head"]).Value).Number);
        // This document's M3 is Swarf's own, unedited, and nothing here names it now: it goes with the same edit (D18).
        Assert.Null(kept.Graph.Row(TableKind.Screws, "M3"));
        Assert.Empty(kept.Told?.Rows ?? []);
        Assert.Equal(b.Graph, Commands.Undo(kept).Graph);
    }

    [Fact]
    public void A_pasted_hole_whose_row_is_the_same_here_says_nothing_of_it()
    {
        var (a, hole) = DocumentA();
        var (b, _) = Commands.Paste(AppState.Empty with { Graph = Graph.Empty.WithRow(TableKind.Screws, a.Row(TableKind.Screws, "M3")!) }, Registry, Clip.Of(a, hole.Id)!);
        Assert.Empty(b.Told?.Rows ?? []);
    }
}
