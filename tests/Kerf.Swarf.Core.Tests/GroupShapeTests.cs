using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>A group's shape (C8; owner, 18 November 2026): its last node that makes one, used wherever a shape goes,
/// while its names still reach inside.</summary>
public sealed class GroupShapeTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(params Node[] nodes) =>
        await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);

    private static Node Group(string name, params Node[] nodes) => Node("value.group").Named(name).WithBlocks(Block.Of("nodes", nodes));

    private static PathReference Path(Node root, string name) => new(Ref(root), SchematiqList.Create<PathStep>(new NameStep(name)));

    [Fact]
    public async Task A_group_is_its_last_shape_wherever_a_shape_goes_and_its_names_still_reach_inside()
    {
        // The lid: a smaller box cut from a box, then its wall, a number, which isn't its shape.
        var hole = Box(10, 10, 20).Named("hole");
        var lid = Group("lid", hole, Box(20, 20, 10), Node("op.cut", ("target", Up), ("tool", Ref(hole))), Node("value.number", ("value", Mm(2))).Named("wall"));
        var moved = Node("op.move", ("shape", Up), ("by", Vector(0, 0, 10)));
        var copy = Node("op.move", ("shape", Ref(lid)), ("by", Vector(50, 0, 0)));
        var wall = Node("value.number", ("value", Path(lid, "wall")));
        var results = await Run(lid, moved, copy, wall);

        var group = Assert.IsType<GroupValue>(results[lid.Id]);
        Assert.Equal(4000 - 1000, Assert.IsType<PartValue>(group.Shape).Part.Volume, 6);
        Assert.Equal(3000, Assert.IsType<PartValue>(results[moved.Id]).Part.Volume, 6);
        Assert.Equal(3000, Assert.IsType<PartValue>(results[copy.Id]).Part.Volume, 6);
        Assert.Equal(new NumberValue(2, Dimension.Length), results[wall.Id]); // its names still reach inside
        Assert.StartsWith("solid, 3000 mm³ (a group: hole, wall)", group.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_group_with_nothing_that_makes_a_shape_says_so_where_one_goes()
    {
        var inputs = Group("inputs", Node("value.number", ("value", Mm(40))).Named("width"));
        var moved = Node("op.move", ("shape", Ref(inputs)), ("by", Vector(0, 0, 1)));
        var results = await Run(inputs, moved);

        Assert.Null(Assert.IsType<GroupValue>(results[inputs.Id]).Shape); // no shape, and no warning on the group
        Assert.Contains("nothing in it that makes a shape", Assert.IsType<ErrorValue>(results[moved.Id]).Message);
    }

    [Fact]
    public async Task A_failed_shape_fails_the_group_rather_than_an_earlier_shape_standing_in()
    {
        var part = Group("part", Box(20, 20, 20), Node("op.cut", ("target", Up))); // no tool
        var after = Node("op.move", ("shape", Up), ("by", Vector(0, 0, 1)));
        var results = await Run(part, after);

        Assert.Contains("Its shape", Assert.IsType<ErrorValue>(results[part.Id]).Message);
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(results[after.Id]).Code);
    }

    [Fact]
    public async Task A_group_ending_in_a_group_or_a_list_has_its_shape()
    {
        var inner = Group("inner", Box(10, 10, 10));
        var outer = Group("outer", inner, Node("value.number", ("value", Mm(1))).Named("gap"));
        var row = Group("row", Node("value.list").WithBlocks(Block.Of("items", Box(10, 10, 10), Box(5, 5, 5))));
        var joined = Node("op.join", ("target", Ref(outer)), ("tool", Ref(row)));
        var results = await Run(outer, row, joined);

        Assert.IsType<PartValue>(Assert.IsType<GroupValue>(results[outer.Id]).Shape);
        Assert.IsType<ListValue>(Assert.IsType<GroupValue>(results[row.Id]).Shape);
        Assert.IsType<PartValue>(results[joined.Id]);
    }

    [Fact]
    public void A_group_with_the_old_Shows_setting_is_refused_naming_it()
    {
        // Format 4 reads strictly (docs/format-4.md, D16): the setting early 0.2 builds saved is no longer dropped
        // quietly, but named, since nothing in a file is skipped.
        var json = $$"""
            {
              "format": "swarf", "version": 4, "draft": {{Files.GraphFile.Draft}}, {{FileSettings.Json}}
              "nodes": [{ "id": "stk5r99fk2", "operation": "value.group",
                          "arguments": { "shows": { "choice": "all" } }, "blocks": [{ "name": "nodes", "nodes": [] }] }]
            }
            """;
        var e = Assert.Throws<Files.GraphFileException>(() => Files.GraphFile.Read(json));
        Assert.Equal("node 1, argument \"shows\": Group has no parameter \"shows\".", e.Message);
    }
}
