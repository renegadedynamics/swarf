using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// An Extrude and a Thicken added with nothing picked (D7 of docs/format-4.md, with F10's one Extrude, D12): after a
/// sketch they take the sketch, since no selection is involved; after a solid their faces are a selector with no rule,
/// the top faces offered first. With nothing chosen, one that carries a shape on (joined to its target) gives that
/// shape unchanged and says so, as a Fillet does; one with nothing to carry on is the error saying what to choose.
/// </summary>
public sealed class NothingChosenTests
{
    private static readonly Registry Registry = Registry.Default;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("op.extrude", "profile")]
    [InlineData("op.thicken", "faces")]
    public void After_a_sketch_it_takes_the_sketch(string operation, string lead)
    {
        var s = Commands.AddNode(AppState.Empty, Registry, Flow.Sketch);
        var sketch = s.Graph.Nodes[0];
        s = Commands.AddNode(s, Registry, operation);
        Assert.Equal(new NodeReference(sketch.Id), s.Graph.Nodes[^1].Arguments[lead]);
    }

    [Theory]
    [InlineData("op.extrude", "profile", "nothing is extruded")]
    [InlineData("op.thicken", "faces", "nothing is thickened")]
    public async Task After_a_solid_its_faces_have_no_rule_and_joined_it_gives_the_solid_unchanged(string operation, string lead, string said)
    {
        var s = Commands.AddNode(Commands.AddNode(AppState.Empty, Registry, "part.box"), Registry, operation);
        var (box, node) = (s.Graph.Nodes[0], s.Graph.Nodes[^1]);
        var selector = Assert.IsType<Selector>(node.Arguments[lead]);
        Assert.Equal(Selects.Faces, selector.Selects);
        Assert.Null(selector.Steps);
        Assert.Equal(new NodeReference(box.Id), selector.Of);
        Assert.Equal("top faces", Selectors.Describe(Selectors.Suggestions(Registry.Find(operation)!.Parameter(lead), Selects.Faces, selector.Of)[0], Selects.Faces));

        // A new solid: nothing to carry on, so the error that says what to choose.
        s = Commands.SetArgument(s, node.Id, "result", new Literal(new ChoiceValue("new")));
        var alone = Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(s.Graph, Token))[node.Id]);
        Assert.Contains("no faces are chosen yet", alone.Message);

        // Joined to the box: the box, unchanged, and said.
        s = Commands.SetArgument(Commands.SetArgument(s, node.Id, "result", new Literal(new ChoiceValue("join"))), node.Id, "target", new NodeReference(box.Id));
        var results = await new Evaluator().Evaluate(s.Graph, Token);
        var joined = Assert.IsType<PartValue>(results[node.Id]);
        Assert.Same(Assert.IsType<PartValue>(results[box.Id]).Part, joined.Part);
        var warning = Assert.Single(joined.Warnings);
        Assert.Equal(BuiltIn.NothingChosen, warning.Code);
        Assert.Equal($"No faces chosen yet: {said}.", warning.Message);
    }
}
