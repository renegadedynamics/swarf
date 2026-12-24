using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a new node works on where a part of an assembly, or a pick on one, says it (C33): that part's shape, or nothing at all with the reason
/// said; and where a new shape goes beside an assembly. Every operation there is, by every way a part's shape is made, so a new operation
/// can't come to work on another part's shape without a word.
/// </summary>
public sealed class AssemblyAddTests
{
    private static readonly Registry Registry = Registry.Default;

    // A function of a solid, one of a number, and one of nothing, called as any operation is.
    private static readonly Function Round = new("fn.round", "Round", [new FunctionInput("shape", ValueKind.Part)], SchematiqList.Create(
        Node.Create("op.move", 1, ("shape", new Input("shape")), ("by", Core.Operations.Literals.Vector(0, 0, 1)))));
    private static readonly Function Peg = new("fn.peg", "Peg", [new FunctionInput("size", ValueKind.Number, Dimension.Length)], SchematiqList.Create(
        Node.Create("part.box", 1, ("length", new Input("size")), ("width", Assembled.Mm(2)), ("height", Assembled.Mm(2)))));

    // The ways a part's shape is made: the nodes above the assembly, the part's Shape, and the nodes that may change (what makes it).
    private sealed record Made(Node[] Above, Argument Shape, NodeId[] Its, bool Item = false);

    private static Made MadeAs(string how)
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        Node Off(Node n) => n with { Suppressed = true };
        Node Moved(Node of, string name) => Assembled.N("op.move", ("shape", Assembled.Ref(of)), ("by", Literals.Vector(0, 0, 1))).WithName(name);
        switch (how)
        {
            case "a node":
                return new([lid], Assembled.Ref(lid), [lid.Id]);
            case "a step switched off":
                var step = Off(Moved(lid, "raised"));
                return new([lid, step], Assembled.Ref(step), [lid.Id, step.Id]);
            case "a shape switched off":
                return new([Off(lid)], Assembled.Ref(lid), [lid.Id]);
            case "a failed step":
                var bad = Assembled.N("op.scale", ("shape", Assembled.Ref(lid)), ("factor", new Literal(new NumberValue(0, Dimension.None)))).WithName("bad");
                return new([lid, bad], Assembled.Ref(bad), [lid.Id, bad.Id]);
            case "a group":
                var group = Assembled.N(Flow.Group).WithName("design").WithBlocks(Block.Of("nodes", lid));
                return new([group], Assembled.Ref(group), [group.Id, lid.Id]);
            case "a path into a group":
                var inside = Assembled.N(Flow.Group).WithName("design").WithBlocks(Block.Of("nodes", lid));
                return new([inside], new PathReference(Assembled.Ref(inside), SchematiqList.Create<PathStep>(new NameStep("lid"))), [inside.Id, lid.Id]);
            case "an item of a list":
                var list = Assembled.N(Flow.List).WithName("lids").WithBlocks(Block.Of("items", Assembled.Box("spare", 5, 5, 5), lid));
                return new([list], new PathReference(Assembled.Ref(list), SchematiqList.Create<PathStep>(new IndexStep(1))), [list.Id, lid.Id], Item: true);
            case "a loop":
                var loop = Assembled.N(Flow.Repeat, ("from", Assembled.Ref(lid)), ("count", new Literal(new NumberValue(2, Dimension.None)))).WithName("grown");
                loop = loop.WithBlocks(Block.Of("body", Assembled.N("op.move", ("shape", Assembled.Ref(loop)), ("by", Literals.Vector(0, 0, 1)))));
                return new([lid, loop], Assembled.Ref(loop), [lid.Id, loop.Id, loop.Blocks[0].Nodes[0].Id]);
            case "a call":
                var call = Assembled.N(Round.Id, ("shape", Assembled.Ref(lid))).WithName("rounded");
                return new([lid, call], Assembled.Ref(call), [lid.Id, call.Id]);
            default:
                throw new ArgumentOutOfRangeException(nameof(how), how, null);
        }
    }

    public static TheoryData<string, string, string> Ways()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var how in new[] { "a node", "a step switched off", "a shape switched off", "a failed step", "a group", "a path into a group", "an item of a list", "a loop", "a call" })
        {
            foreach (var by in new[] { "selected", "a face picked", "an edge picked" })
            {
                foreach (var where in new[] { "the graph", "a group", "a function" })
                {
                    data.Add(how, by, where);
                }
            }
        }

        return data;
    }

    private static IEnumerable<string> Operations() =>
        Registry.All.Where(o => !SketchNodes.InSketchOnly(o.Id) && o.Category != BuiltIn.ExpressionCategory &&
                                o.Id != Flow.JointFrame) // of the part itself, never its shape (JointFrameStateTests)
            .Select(o => o.Id).Append(Round.Id).Append(Peg.Id);

    // Whether an operation is given a shape, or a selection of one, from the node before it.
    private static bool TakesShape(Graph graph, string id) =>
        Commands.OperationOf(graph, Registry, id) is { Lead: { } lead } && lead.Kind is not (ValueKind.Number or ValueKind.Vector or ValueKind.Plane or ValueKind.Axis or ValueKind.Text or ValueKind.Boolean or ValueKind.Choice);

    // A function being edited, its body's nodes as its preview gives them.
    private static async Task<AppState> Edited(Graph graph, string function, NodeId? select)
    {
        var results = await new Core.Evaluation.Evaluator().Preview(graph, graph.Function(function)!, TestContext.Current.CancellationToken);
        return Commands.WithResults(AppState.Empty with { Graph = graph, Editing = function, Selected = select }, graph, results, evaluating: false);
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task Whatever_is_added_from_a_part_works_on_its_shape_or_is_refused_and_no_other_part_changes(string how, string by, string where)
    {
        var made = MadeAs(how);
        var (pin, sketch) = (Assembled.Box("pin", 2, 2, 20), SketchNodes.Create(Starters.Rectangle(8, 8)).WithName("outline"));
        var p = Assembled.N(Flow.Part, ("shape", made.Shape), Assembled.At(50, 0, 0)).WithName("p");
        var q = Assembled.Part("q", pin);
        var box = Assembled.Assembly("box", p, q);
        // The other part's shape is nearest the assembly, with a sketch of its own: what a new node would be given if nothing said better.
        Node[] nodes = [.. made.Above, sketch, pin, box];
        var graph = where switch
        {
            "a group" => Graph.Of(Assembled.N(Flow.Group).WithName("whole").WithBlocks(Block.Of("nodes", nodes))) with { Functions = [Round, Peg] },
            "a function" => Graph.Of(Assembled.N("fn.whole")) with { Functions = [Round, Peg, new Function("fn.whole", "Whole", [], SchematiqList.Create(nodes))] },
            _ => Graph.Of(nodes) with { Functions = [Round, Peg] },
        };
        var picked = by != "selected";
        var s = where == "a function" ? await Edited(graph, "fn.whole", picked ? box.Id : p.Id) : await Assembled.Evaluated(graph, picked ? box.Id : p.Id);
        if (picked)
        {
            if (s.ResultOf(p.Id) is not PlacedValue)
            {
                return; // a part that isn't made can't be picked on
            }

            s = Commands.Pick(s, new HashSet<ElementRef> { new(p.Id.Value, by == "a face picked" ? ElementKind.Face : ElementKind.Edge, 0) });
        }

        var wrong = new List<string>();
        var added = 0;
        foreach (var id in Operations().Where(id => id is not (Flow.Part or Flow.Assembly or "value.number")))
        {
            var after = Commands.AddOn(s, Registry, id);
            var new1 = after.Graph.EveryNode().FirstOrDefault(n => graph.Find(n.Id) is null);
            if (new1 is null)
            {
                if (after.Refusal is not { Length: > 0 } said || !said.StartsWith("Nothing was added", StringComparison.Ordinal))
                {
                    wrong.Add($"{id}: not added, and said only \"{after.Refusal}\"");
                }
                else if (!TakesShape(graph, id) && id != Flow.Sketch)
                {
                    wrong.Add($"{id}: needs no shape, and was refused: {said}");
                }
                else if (id is "op.fillet" or "op.move" or "op.mirror" or "op.hole" or Flow.If or Flow.Repeat or "fn.round" &&
                         how is not ("a shape switched off" or "a failed step" or "an item of a list"))
                {
                    // One step makes the shape and these work on any solid, so a refusal is as wrong as another part's shape.
                    wrong.Add($"{id}: refused, though it can be added: {said}");
                }

                continue;
            }

            added++;
            // Nothing else is touched but what makes this part's shape, and what uses it.
            foreach (var was in graph.EveryNode().Where(n => !made.Its.Contains(n.Id) && n.Id != p.Id && n.Id != box.Id))
            {
                if (!was.Arguments.OrderBy(a => a.Key).Select(a => (a.Key, a.Value)).SequenceEqual(after.Graph[was.Id].Arguments.OrderBy(a => a.Key).Select(a => (a.Key, a.Value))))
                {
                    wrong.Add($"{id}: changed {was.Name}");
                }
            }

            var uses = Core.Graphs.Apart.Uses(new1.Arguments.Values).ToHashSet();
            if (id == Core.Operations.BuiltIn.BillId)
            {
                // Of the whole assembly the part is in, and after it.
                var bill = after.Graph.Find(new1.Id)!;
                if (!uses.SetEquals([box.Id]) || bill.Index == 0 || bill.Nodes[bill.Index - 1].Id != box.Id)
                {
                    wrong.Add($"{id}: not of the part's assembly, after it");
                }

                continue;
            }

            if (id == Flow.Joint)
            {
                // Between two parts, so it belongs with them, and asks for its frames.
                if (after.Graph.Find(new1.Id)!.Owners is not [.., var inside] || inside.Owner.Id != box.Id || uses.Count > 0)
                {
                    wrong.Add($"{id}: not in the assembly");
                }
            }
            else if (!TakesShape(graph, id))
            {
                var at = after.Graph.Find(new1.Id)!;
                if (at.Owners.Count != graph.Find(box.Id)!.Owners.Count || at.Index + 1 >= at.Nodes.Count || at.Nodes[at.Index + 1].Id != box.Id || uses.Count > 0)
                {
                    wrong.Add($"{id}: a shape of its own, not just above the assembly");
                }
            }
            else if (made.Item)
            {
                wrong.Add($"{id}: added to an item of a list");
            }
            else if (uses.Count == 0 || !uses.All(made.Its.Contains))
            {
                wrong.Add($"{id}: works on {string.Join(", ", uses.Select(u => graph.Find(u)?.Node.Name ?? u.Value))}");
            }
        }

        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong:\n{string.Join("\n", wrong)}");
        Assert.True(added > 20, $"only {added} were added at all");
    }

    [Fact]
    public async Task An_extrude_from_a_face_picked_on_a_part_is_of_its_shape_and_joined_to_it()
    {
        var (lid, pin) = (Assembled.Box("lid", 40, 30, 3), Assembled.Box("pin", 2, 2, 20));
        var (p, q) = (Assembled.Part("p", lid, Assembled.At(50, 0, 0)), Assembled.Part("q", pin));
        var box = Assembled.Assembly("box", p, q);
        var s = Commands.Pick(await Assembled.Evaluated(Graph.Of(lid, pin, box), box.Id), new HashSet<ElementRef> { new(p.Id.Value, ElementKind.Face, 0) });
        var after = Commands.AddOn(s, Registry, "op.extrude");
        var extrude = after.Graph[after.Selected!.Value];
        Assert.Equal(new NodeReference(lid.Id), extrude.Arguments["target"]);
        Assert.Equal(new NodeReference(extrude.Id), after.Graph[p.Id].Arguments["shape"]);
        Assert.Equal(new NodeReference(pin.Id), after.Graph[q.Id].Arguments["shape"]);
        // The face picked is the one it extrudes: the choice begun, with the pick on the shape itself.
        Assert.Equal(lid.Id.Value, Assert.Single(after.Picked).Item);
    }

    [Fact]
    public async Task A_part_of_an_assembly_a_function_makes_is_refused_as_that()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var p = Assembled.Part("p", lid);
        var made = new Function("fn.made", "Made", [], SchematiqList.Create(lid, Assembled.Assembly("inner", p)));
        var (pin, call) = (Assembled.Box("pin", 2, 2, 20), Assembled.N("fn.made").WithName("whole"));
        var s = await Assembled.Evaluated(Graph.Of(pin, call) with { Functions = [made] }, call.Id);
        var item = Shown.WholeOf(s, call.Id)!.Items.Single().Id;
        s = Commands.Pick(s, new HashSet<ElementRef> { new(item, ElementKind.Edge, 0) });
        foreach (var id in new[] { "op.fillet", "op.extrude", "op.move", Flow.Repeat, Flow.Sketch })
        {
            var after = Commands.AddOn(s, Registry, id);
            Assert.Same(s.Graph, after.Graph);
            Assert.Contains("p's shape is made by a loop, a list or a function", after.Refusal);
        }

        // A starter sketch is a sketch: refused as one, and said.
        Assert.Contains("p's shape is made by", Commands.AddStarter(s, Registry, "Rectangle").Refusal);
    }

    [Theory]
    [InlineData("a shape switched off", "suppressed")]
    [InlineData("a failed step", "isn't made")]
    [InlineData("an item of a list", "an item of a list, lids, and a step added there would be one more item")]
    public async Task Why_a_parts_shape_cant_be_worked_on_is_said_as_it_is(string how, string why)
    {
        var made = MadeAs(how);
        var p = Assembled.N(Flow.Part, ("shape", made.Shape)).WithName("p");
        var s = await Assembled.Evaluated(Graph.Of([.. made.Above, Assembled.Assembly("box", p)]), p.Id);
        var after = Commands.AddOn(s, Registry, "op.fillet");
        Assert.Same(s.Graph, after.Graph);
        Assert.StartsWith("Nothing was added: p", after.Refusal);
        Assert.Contains(why, after.Refusal);
        Assert.DoesNotContain("loop", after.Refusal);
    }

    [Fact]
    public async Task A_part_of_a_functions_own_input_is_refused_as_that()
    {
        var p = Assembled.N(Flow.Part, ("shape", new Input("size"))).WithName("p");
        var function = new Function("fn.whole", "Whole", [new FunctionInput("size", ValueKind.Part)], SchematiqList.Create(Assembled.Box("spare", 1, 1, 1), Assembled.Assembly("box", p)));
        var graph = Graph.Of(Assembled.Box("lid", 4, 3, 2)) with { Functions = [function] };
        var lid = (await Assembled.Evaluated(graph)).ResultOf(graph.Nodes[0].Id)!;
        var results = await new Core.Evaluation.Evaluator().Preview(graph, function, new Dictionary<string, Value> { ["size"] = lid }, TestContext.Current.CancellationToken);
        var s = Commands.WithResults(AppState.Empty with { Graph = graph, Editing = function.Id, Selected = p.Id }, graph, results, evaluating: false);
        Assert.IsType<PlacedValue>(s.ResultOf(p.Id));
        Assert.Contains("p's shape is the function's own input, size", Commands.AddOn(s, Registry, "op.fillet").Refusal);
    }

    [Fact]
    public async Task While_a_part_is_being_worked_out_it_is_said_so_and_not_that_it_isnt_made()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var p = Assembled.Part("p", lid);
        var graph = Graph.Of(lid, Assembled.Assembly("box", p));
        var before = await Assembled.Evaluated(graph, p.Id);
        // Nothing yet, and an edit whose graph has no results of its own yet.
        foreach (var s in new[] { AppState.Empty with { Graph = graph, Selected = p.Id }, Commands.SetArgument(before, lid.Id, "length", Assembled.Mm(50)) with { Selected = p.Id } })
        {
            var after = Commands.AddOn(s, Registry, "op.fillet");
            Assert.Same(s.Graph, after.Graph);
            Assert.Contains("p is still being worked out", after.Refusal);
        }
    }

    [Fact]
    public async Task With_what_a_function_makes_selected_a_step_is_refused_without_sending_to_its_parts()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var made = new Function("fn.made", "Made", [], SchematiqList.Create(lid, Assembled.Assembly("inner", Assembled.Part("p", lid))));
        var call = Assembled.N("fn.made").WithName("whole");
        var group = Assembled.N(Flow.Group).WithName("held").WithBlocks(Block.Of("nodes", call));
        foreach (var node in new[] { call, group })
        {
            var s = await Assembled.Evaluated(Graph.Of(node) with { Functions = [made] }, node.Id);
            var refusal = Commands.AddOn(s, Registry, "op.move").Refusal;
            Assert.Contains($"{node.Name} is an assembly a function makes", refusal);
            Assert.DoesNotContain("one of its parts", refusal);
        }
    }

    [Fact]
    public async Task Picks_on_two_parts_are_refused_for_one_step()
    {
        var (lid, pin) = (Assembled.Box("lid", 40, 30, 3), Assembled.Box("pin", 2, 2, 20));
        var (p, q) = (Assembled.Part("p", lid), Assembled.Part("q", pin));
        var box = Assembled.Assembly("box", p, q);
        var s = Commands.Pick(await Assembled.Evaluated(Graph.Of(lid, pin, box), box.Id),
            new HashSet<ElementRef> { new(p.Id.Value, ElementKind.Edge, 0), new(q.Id.Value, ElementKind.Edge, 0) });
        var after = Commands.AddOn(s, Registry, "op.fillet");
        Assert.Same(s.Graph, after.Graph);
        Assert.Contains("more than one part", after.Refusal);
    }

    // ----- Beside an assembly (ruled 23 December 2026)

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_the_assembly_or_nothing_selected_a_new_shape_goes_just_above_it_and_what_needs_a_shape_is_refused(bool selected)
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var box = Assembled.Assembly("box", Assembled.Part("p", lid));
        var graph = Graph.Of(lid, box) with { Functions = [Round, Peg] };
        var s = await Assembled.Evaluated(graph, selected ? box.Id : null);
        var wrong = new List<string>();
        foreach (var id in Operations().Where(id => id is not (Flow.Part or Flow.Assembly or Core.Operations.BuiltIn.BillId)))
        {
            var after = Commands.AddOn(s, Registry, id);
            if (id == Flow.Joint)
            {
                // Between two parts: into the assembly selected, and with none, refused with how to make one.
                if (selected ? after.Refusal is not null || after.Graph[box.Id].Blocks[0].Nodes.Count != 2 : after.Refusal?.Contains(Commands.PickTwoParts, StringComparison.Ordinal) != true)
                {
                    wrong.Add($"{id}: {after.Refusal ?? "added"}");
                }
            }
            else if (TakesShape(graph, id) && id != "value.is-error") // which asks it of anything, an assembly too
            {
                if (!ReferenceEquals(after.Graph, graph) || after.Refusal?.Contains("box is an assembly", StringComparison.Ordinal) != true)
                {
                    wrong.Add($"{id}: {after.Refusal ?? "added"}");
                }
            }
            else if (id != "value.is-error" && (after.Graph.Nodes.Count != 3 || after.Graph.Nodes[^1].Id != box.Id || (after.Told is { } told && Telling.Text(after.Graph, Registry, told) is { Length: > 0 }) || after.Refusal is not null))
            {
                wrong.Add($"{id}: {after.Refusal ?? string.Join(", ", after.Graph.Nodes.Select(n => n.Operation))} {(after.Told is { } said ? Telling.Text(after.Graph, Registry, said) : "")}");
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));

        // A bill is of the assembly itself, so it goes after it.
        var billed = Commands.AddOn(s, Registry, Core.Operations.BuiltIn.BillId).Graph;
        Assert.Equal([lid.Id, box.Id], billed.Nodes.Take(2).Select(n => n.Id));
        Assert.Equal(new NodeReference(box.Id), billed.Nodes[2].Arguments["assembly"]);

        // Placed by the next part added, and the assembly still the model.
        s = Commands.AddOn(Commands.Select(Commands.AddOn(s, Registry, "part.box"), box.Id), Registry, Flow.Part);
        Assert.Equal(s.Graph.Nodes[1].Id, ((NodeReference)s.Graph[s.Selected!.Value].Arguments["shape"]).Node);
    }

    [Fact]
    public async Task Of_several_assemblies_a_new_shape_goes_above_the_one_that_is_the_model_and_a_sketch_after_it_is_still_extruded()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var (first, last) = (Assembled.Assembly("first", Assembled.Part("p", lid)), Assembled.Assembly("last", Assembled.Part("r", lid)));
        var s = await Assembled.Evaluated(Graph.Of(lid, first, last));
        Assert.Equal([lid.Id, first.Id, null, last.Id], Commands.AddOn(s, Registry, "part.box").Graph.Nodes.Select(n => s.Graph.Find(n.Id) is null ? (NodeId?)null : n.Id));

        var sketch = SketchNodes.Create(Starters.Rectangle(8, 8));
        s = await Assembled.Evaluated(Graph.Of(lid, first, sketch));
        var after = Commands.AddOn(s, Registry, "op.extrude");
        Assert.Equal(new NodeReference(sketch.Id), after.Graph.Nodes[^1].Arguments["profile"]);

        // Lists stay as they are.
        var list = Assembled.N(Flow.List).WithBlocks(Block.Of("items", Assembled.Box("a", 1, 1, 1)));
        s = await Assembled.Evaluated(Graph.Of(lid, list));
        Assert.Equal("part.box", Commands.AddOn(s, Registry, "part.box").Graph.Nodes[^1].Operation);
    }

    [Fact]
    public async Task An_import_with_an_assembly_last_goes_above_it()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var box = Assembled.Assembly("box", Assembled.Part("p", lid));
        var s = Importing.Import(await Assembled.Evaluated(Graph.Of(lid, box)), Registry, new FileValue("bracket.step", new string('0', 64), 1) { Path = "bracket.step" });
        Assert.Equal([lid.Id, s.Selected!.Value, box.Id], s.Graph.Nodes.Select(n => n.Id));
    }

    [Fact]
    public async Task A_part_pasted_with_the_assembly_selected_goes_in_it()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var p = Assembled.Part("p", lid);
        var box = Assembled.Assembly("box", p);
        var s = await Assembled.Evaluated(Graph.Of(lid, box), p.Id);
        var clip = Clip.Of(s.Graph, p.Id)!;
        var (after, why) = Commands.Paste(Commands.Select(s, box.Id), Registry, clip);
        Assert.Null(why);
        Assert.Equal(["p", "p2"], after.Graph[box.Id].Blocks[0].Nodes.Select(n => n.Name));
        // With a number copied with it, both, as the assembly holds both, and the part still placed by the number that came with it.
        var gap = Assembled.N("value.number", ("value", Assembled.Mm(7))).WithName("gap");
        var placed = Assembled.Part("r", lid, ("offset", Literals.Vector(Assembled.Ref(gap), Assembled.Mm(0), Assembled.Mm(0))));
        var full = await Assembled.Evaluated(Graph.Of(lid, Assembled.Assembly("box", gap, placed)));
        full = full with { Selected = full.Graph.Nodes[1].Id };
        (after, why) = Commands.Paste(full, Registry, Clip.Of(full.Graph, [gap.Id, placed.Id])!);
        Assert.Null(why);
        var block = after.Graph.Nodes[1].Blocks[0].Nodes;
        Assert.Equal(["gap", "r", "gap2", "r2"], block.Select(n => n.Name));
        Assert.Contains(block[2].Id, Core.Graphs.Apart.Uses(block[3].Arguments.Values));
        // Anything else pasted there stays out of it.
        clip = Clip.Of(s.Graph, lid.Id)!;
        (after, why) = Commands.Paste(Commands.Select(s, box.Id), Registry, clip);
        Assert.Null(why);
        Assert.Single(after.Graph[box.Id].Blocks[0].Nodes);
        Assert.Equal(box.Id, after.Graph.Nodes[^1].Id);
    }

    [Fact]
    public async Task Put_on_the_bed_at_an_assembly_says_to_select_a_shape()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var box = Assembled.Assembly("box", Assembled.Part("p", lid));
        var s = await Assembled.Evaluated(Graph.Of(lid, box));
        var refusal = PrintFace.PutOnBed(s, Shown.ShapeOf(s.ResultOf(lid.Id))!, 0).Refusal;
        Assert.StartsWith("box is an assembly", refusal);
        Assert.Contains("assembly", refusal);
        Assert.Contains("Select a part's shape", refusal);
    }

    [Fact]
    public async Task A_group_holding_an_assembly_keeps_its_grounded_part_still_when_exploded()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var (p, q) = (Assembled.Part("p", lid), Assembled.Part("q", lid, [Assembled.At(0, 0, 9), Assembled.Grounded]));
        var box = Assembled.Assembly("box", p, q);
        var group = Assembled.N(Flow.Group).WithName("whole").WithBlocks(Block.Of("nodes", lid, box));
        var s = await Assembled.Evaluated(Graph.Of(group));
        var grounded = AssemblyExploded.Of(s, group.Id)?.Still;
        Assert.NotNull(grounded);
        Assert.Equal("q", Shown.WholeOf(s, group.Id)!.Items.Single(i => i.Id == grounded).Part!.Name);
    }

    [Fact]
    public void The_row_of_an_assembly_switched_off_says_what_it_holds_and_nothing_of_why_its_parts_are_off()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var box = Assembled.Assembly("box", Assembled.Part("a", lid), Assembled.Part("b", lid)) with { Suppressed = true };
        var row = NodeText.Describe(Graph.Of(lid, box), Registry, box);
        Assert.Contains("2 parts", row);
        Assert.DoesNotContain("nothing grounded", row);
        Assert.DoesNotContain("suppressed", row);
    }
}
