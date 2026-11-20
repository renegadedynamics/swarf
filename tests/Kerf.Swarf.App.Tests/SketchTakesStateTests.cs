using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a Sketch takes (D11 of docs/format-4.md, work item F11), as the app and the tools work with it: its origin, an
/// argument of its own that no walk of references counts, and a name nothing else in a sketch can have.
/// </summary>
public sealed class SketchTakesStateTests
{
    private static readonly Registry Registry = Registry.Default;

    [Fact]
    public void A_starter_held_to_its_origin_is_used_by_nothing_and_deleting_its_extrude_says_so()
    {
        // Every starter holds itself to its origin: that is no use of the sketch by itself.
        var s = Commands.AddStarter(AppState.Empty, Registry, "Rectangle");
        var sketch = s.Selected!.Value;
        Assert.Empty(new Dependencies(s.Graph).UsedBy(sketch));
        Assert.Contains(SketchNodes.NodesOf(s.Graph.Find(sketch)!.Node), n => n.Arguments.Values.Contains(SketchFrame.Origin));

        s = Commands.AddNode(s, Registry, "op.extrude");
        var extrude = s.Selected!.Value;
        s = Commands.AddNode(s, Registry, "part.box"); // so the sketch isn't left the graph's last node, its result
        var plan = Deleting.Plan(s.Graph, Registry, extrude)!;
        Assert.Equal([sketch], plan.Told.Unused);
    }

    [Fact]
    public void A_copy_of_a_sketch_carries_its_origin_as_it_is()
    {
        var s = Commands.AddStarter(AppState.Empty, Registry, "Circle");
        var copied = Commands.Duplicate(s, Registry, s.Selected!.Value);
        var copy = copied.Graph.Find(copied.Selected!.Value)!.Node;
        Assert.Contains(SketchNodes.NodesOf(copy), n => n.Arguments.Values.Contains(SketchFrame.Origin));
        Assert.Contains("coincident circle.center origin", SketchNodes.Text(copy).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_in_a_sketch_can_be_renamed_origin_and_a_sketch_given_one_otherwise_refuses_lines_without_throwing()
    {
        var s = Commands.AddStarter(AppState.Empty, Registry, "Rectangle");
        var sketch = s.Graph.Find(s.Selected!.Value)!.Node;
        var bottom = SketchNodes.NodesOf(sketch).Single(n => n.Name == "bottom");
        Assert.Contains("the sketch's own origin", Commands.CheckName(s.Graph, bottom.Id, "origin"), StringComparison.Ordinal);
        Assert.Same(s, Commands.Rename(s, bottom.Id, "origin"));

        // Outside a sketch, origin is a name like any other.
        var box = Commands.AddNode(AppState.Empty, Registry, "part.box");
        Assert.Null(Commands.CheckName(box.Graph, box.Selected!.Value, "origin"));

        // A sketch that has one all the same (made some other way): adding to it is refused as data, never thrown.
        var renamed = SketchNodes.With(sketch, bottom.Id, n => n.WithName("origin"));
        var (added, problem) = SketchNodes.Add(renamed, ["point p (1, 1)"]);
        Assert.Null(added);
        Assert.Contains("the sketch's own origin", problem, StringComparison.Ordinal);

        // So is one with two of one name.
        var top = SketchNodes.NodesOf(sketch).Single(n => n.Name == "top");
        var twice = SketchNodes.With(sketch, top.Id, n => n.WithName("bottom"));
        Assert.Contains("called bottom", SketchNodes.Add(twice, ["point p (1, 1)"]).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_with_a_point_called_origin_in_a_sketch_is_refused_saying_whose_name_it_is()
    {
        var s = Commands.AddStarter(AppState.Empty, Registry, "Rectangle");
        var text = GraphFile.Write(s.Graph).Replace("\"name\": \"bottom\"", "\"name\": \"origin\"", StringComparison.Ordinal);
        Assert.NotEqual(GraphFile.Write(s.Graph), text);
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(text));
        Assert.Contains("the sketch's own origin", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sketch_on_it_is_offered_for_one_flat_face_of_a_solid_and_nothing_else()
    {
        var box = new Kerf.Modeling.Box(40, 20, 10);
        var cylinder = new Kerf.Modeling.Cylinder(5, 10);
        var id = NodeId.New();
        int Flat(Kerf.Modeling.Part part) => Enumerable.Range(0, part.Faces().Count).First(i => Core.Operations.Planes.FrameOf(part.Faces()[i]) is not null);
        int Curved(Kerf.Modeling.Part part) => Enumerable.Range(0, part.Faces().Count).First(i => Core.Operations.Planes.FrameOf(part.Faces()[i]) is null);

        Assert.True(new Views.PicksPanel.Picks(id, box, Core.Selection.Selects.Faces, [Flat(box)]).OneFlatFace);
        Assert.True(new Views.PicksPanel.Picks(id, cylinder, Core.Selection.Selects.Faces, [Flat(cylinder)]).OneFlatFace);
        Assert.False(new Views.PicksPanel.Picks(id, cylinder, Core.Selection.Selects.Faces, [Curved(cylinder)]).OneFlatFace);
        Assert.False(new Views.PicksPanel.Picks(id, box, Core.Selection.Selects.Faces, [0, 1]).OneFlatFace);
        Assert.False(new Views.PicksPanel.Picks(id, box, Core.Selection.Selects.Edges, [0]).OneFlatFace);
    }
}
