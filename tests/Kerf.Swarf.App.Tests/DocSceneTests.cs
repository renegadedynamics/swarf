using Avalonia.Controls;
using Kerf.Modeling;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The guide's pictures of step-by-step pages show what the page's steps build: each scene here is run as the guide's
/// screenshot tool runs it, and its graph checked against the page, node for node, with the node the page has selected.
/// </summary>
public sealed class DocSceneTests
{
    private static async Task<MainView> Run(string scene)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var run = DocScenes.Run(view, scene);
        var deadline = DateTime.UtcNow.AddSeconds(120);
        while (!run.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, $"The scene {scene} didn't finish.");
        }

        await run;
        return view;
    }

    private static string[] Operations(Graph graph) => [.. graph.Nodes.Select(n => n.Operation)];

    [AvaloniaFact]
    public async Task Holes_for_screws_has_the_pages_five_nodes_the_hole_drilling_the_plate()
    {
        // make-holes-for-screws: a Box, a Faces node for its top, the points' Sketch, Place on the Faces node, a Hole.
        var view = await Run("plate-screw-holes");
        var s = view.Store.State;
        Assert.Equal(["part.box", "select.faces", "sketch.drawn", "sketch.place", "op.hole"], Operations(s.Graph));
        var (plate, faces, hole) = (s.Graph.Nodes[0], s.Graph.Nodes[1], s.Graph.Nodes[4]);
        Assert.Equal(new NodeReference(faces.Id), s.Graph.Nodes[3].Arguments["plane"]);
        Assert.Equal(new NodeReference(plate.Id), hole.Arguments["shape"]); // filled in by Swarf, as step 5 says
        Assert.Equal(hole.Id, s.Selected);
        var drilled = Assert.IsType<PartValue>(s.ResultOf(hole.Id)).Part.Volume;
        Assert.True(drilled < 60 * 30 * 8 - 4 * Math.PI * 2.75 * 2.75 * 8 + 1e-6, "Four counterbored holes go through the plate.");
    }

    [AvaloniaFact]
    public async Task A_constrained_sketch_pictures_the_new_sketchs_rectangle_in_sketch_mode()
    {
        // Steps 1 to 3: a Number, length 50, and a new Sketch, its 40 × 20 rectangle in sketch mode.
        var view = await Run("sketch-rectangle");
        var s = view.Store.State;
        Assert.Equal(["value.number", "sketch.drawn"], Operations(s.Graph));
        Assert.Equal("length", s.Graph.Nodes[0].Name);
        Assert.Equal(s.Graph.Nodes[1].Id, s.Sketching?.Node);
        Assert.Empty(s.ResultOf(s.Graph.Nodes[1].Id)!.Warnings);
    }

    [AvaloniaFact]
    public async Task A_constrained_sketch_pictures_the_rectangle_with_its_bottom_length_gone_one_degree_free()
    {
        // Step 4: the rectangle's bottom length deleted.
        var view = await Run("sketch-rectangle-free");
        var s = view.Store.State;
        Assert.Equal(s.Graph.Nodes[1].Id, s.Sketching?.Node);
        Assert.Contains(s.ResultOf(s.Graph.Nodes[1].Id)!.Warnings, w => w.Message.StartsWith("Not fully constrained: 1 degree of freedom", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task The_spacer_made_longer_has_length_selected_as_step_10_says()
    {
        var view = await Run("spacer-longer");
        var s = view.Store.State;
        var length = s.Graph.Nodes[0].Block("nodes")!.Nodes.Single(n => n.Name == "length");
        Assert.Equal(length.Id, s.Selected);
        Assert.Equal(14_680, Assert.IsType<PartValue>(s.ResultOf(s.Graph.Nodes[^1].Id)).Part.Volume, 0);
    }

    [AvaloniaFact]
    public async Task The_bracket_pictured_with_its_edges_picked_is_the_plate_before_fillet_is_clicked()
    {
        // a-bracket: the picture follows step 5, before step 6 adds the fillet.
        var view = await Run("bracket-corners-picked");
        var s = view.Store.State;
        Assert.Equal(["part.box"], Operations(s.Graph));
        Assert.Equal(4, s.Picked.Count);
    }
}
