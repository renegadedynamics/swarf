using System.Text.RegularExpressions;
using Kerf.Modeling;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The guide's pictures of step-by-step pages show what the page's steps build. Each picture on a tutorial is found on its
/// page with the step it follows (GuidePage.Pictures), its scene is run as the guide's screenshot tool runs it, and what
/// it shows is checked against the tutorial followed to that step (Tutorials): node for node, with each node's name and
/// result, the node selected, sketch mode and what's picked. A how-to page's picture is checked against what its page
/// says, read from the page.
/// </summary>
public sealed partial class DocSceneTests
{
    private static readonly Registry Registry = Registry.Default;

    private static async Task<MainView> Run(string scene)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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

        Assert.Null(await run); // the scene's own failure, if it failed, rather than what is then missing
        return view;
    }

    public static TheoryData<string, string, string> TutorialPictures()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var path in Tutorials.Followed.Keys)
        {
            foreach (var (scene, after) in new GuidePage(path).Pictures())
            {
                data.Add(path, scene, after);
            }
        }

        return data;
    }

    /// <summary>A node's result as the comparison reads it: a solid's volume or a sketch's area to the cubic or square
    /// millimetre, otherwise what kind of value it is.</summary>
    private static string Result(Value? value) => value switch
    {
        PartValue p => $"solid {Math.Round(p.Part.Volume)}",
        SketchValue k => $"sketch {Math.Round(k.Sketch.Area)}",
        null => "nothing",
        _ => value.GetType().Name,
    };

    [AvaloniaTheory]
    [MemberData(nameof(TutorialPictures))]
    public async Task A_tutorials_picture_shows_what_its_steps_build(string path, string scene, string after)
    {
        var steps = await Tutorials.Followed[path](new GuidePage(path));
        Assert.True(steps.TryGetValue(after, out var expected), $"Following {path} keeps no state after {after}, which the picture {scene} follows.");
        var view = await Run(scene);
        var shown = view.Store.State;
        var where = $"The picture {scene}, after {(after == "example" ? "the example is opened" : $"step {after}")} of {path}";

        var (expectedNodes, shownNodes) = (Tree.AllNodes(expected.Graph), Tree.AllNodes(shown.Graph));
        Assert.True(expectedNodes.Select(n => n.Operation).SequenceEqual(shownNodes.Select(n => n.Operation)),
            $"{where} shows the nodes [{string.Join(", ", shownNodes.Select(n => n.Operation))}], not [{string.Join(", ", expectedNodes.Select(n => n.Operation))}].");
        Assert.True(expected.Graph.Nodes.Select(n => n.Name).SequenceEqual(shown.Graph.Nodes.Select(n => n.Name)),
            $"{where} names the nodes [{string.Join(", ", shown.Graph.Nodes.Select(n => n.Name))}], not [{string.Join(", ", expected.Graph.Nodes.Select(n => n.Name))}].");

        var results = await new Core.Evaluation.Evaluator().Evaluate(expected.Graph, TestContext.Current.CancellationToken);
        for (var i = 0; i < expected.Graph.Nodes.Count; i++)
        {
            var (want, got) = (Result(results.GetValueOrDefault(expected.Graph.Nodes[i].Id)), Result(shown.ResultOf(shown.Graph.Nodes[i].Id)));
            Assert.True(want == got, $"{where} shows node {i + 1} as {got}, not {want}.");
        }

        int? Place(IReadOnlyList<Node> nodes, NodeId? id) => id is { } x ? nodes.Select((n, i) => (n, i)).Single(p => p.n.Id == x).i + 1 : null;
        // The node selected, or the one holding it: after a node inside a sketch is deleted, the step leaves one of the
        // sketch's own selected, and the picture the sketch. A tutorial that opens an example selects nothing in
        // particular, so then the picture may show any node selected.
        int? Holding(AppState st) => st.Selected is { } id ? Place([.. st.Graph.Nodes], st.Graph.Nodes.Single(n => n.Id == id || Tree.AllNodes(Graph.Of(n)).Any(x => x.Id == id)).Id) : null;
        if (expected.Selected is not null)
        {
            Assert.True(Holding(expected) == Holding(shown), $"{where} has node {Holding(shown)} selected, not node {Holding(expected)}.");
        }

        Assert.True(Place(expectedNodes, expected.Sketching?.Node) == Place(shownNodes, shown.Sketching?.Node), $"{where} isn't in sketch mode as the step is.");
        Assert.True(expected.Picked.Count == shown.Picked.Count, $"{where} has {shown.Picked.Count} picked, not {expected.Picked.Count}.");
    }

    [AvaloniaFact]
    public async Task Holes_for_screws_pictures_the_pages_steps_the_hole_drilling_the_plate()
    {
        var page = new GuidePage("how-to/make-holes-for-screws");
        var view = await Run("plate-screw-holes");
        var s = view.Store.State;

        // The page's nodes, in its steps' order: each "Add a Box", "Add a Hole", and the node step 2 says Swarf adds (Sketch
        // here's), by their names in the palette. No Place and no Faces node: the sketch is drawn on the face itself.
        var steps = page.Markdown[page.Markdown.IndexOf("## Steps", StringComparison.Ordinal)..];
        steps = steps[..steps.IndexOf("\n## ", 1, StringComparison.Ordinal)];
        var named = Added().Matches(steps).Select(m => m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : m.Groups[2].Value).ToList();
        Assert.Equal(named, s.Graph.Nodes.Select(n => Registry[n.Operation].DisplayName));
        var (plate, points, hole) = (s.Graph.Nodes[0], s.Graph.Nodes[1], s.Graph.Nodes[2]);

        // "a 60 × 30 × 8 mm plate", from the box's own sizes.
        static string Size(Node n, string p) => Expressions.Number(Assert.IsType<Literal>(n.Arguments[p]));
        page.States($"a {Size(plate, "length")} × {Size(plate, "width")} × {Size(plate, "height")} plate".Replace(" mm × ", " × ", StringComparison.Ordinal));

        // "four holes", as many as the sketch has points.
        var count = SketchNodes.NodesOf(points).Count(n => n.Operation == "geometry.point");
        var word = count switch { 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", _ => count.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        page.States($"You'll drill {word} holes");

        // On the plate's top face, as Sketch here puts it, by a selector of the plate's faces.
        var plane = Assert.IsType<Selector>(points.Arguments["plane"]);
        Assert.Equal(new NodeReference(plate.Id), plane.Of);
        page.States("choose Sketch here beside it");
        page.States("Its At is the sketch, the node before it");
        Assert.Equal(new NodeReference(points.Id), hole.Arguments["at"]);
        Assert.Equal(new NodeReference(plate.Id), hole.Arguments["target"]);
        page.States("Swarf fills in its Target with plate");
        var op = Registry["op.hole"];
        page.States($"Set Kind to {op.Parameter("kind")!.Shown(Assert.IsType<Literal>(hole.Arguments["kind"]).Value)} and Size to {op.Parameter("size")!.Shown(Assert.IsType<Literal>(hole.Arguments["size"]).Value)}.");
        Assert.Equal(hole.Id, s.Selected);
        page.States("the Hole node selected");
        var drilled = Assert.IsType<PartValue>(s.ResultOf(hole.Id)).Part.Volume;
        var box = Assert.IsType<PartValue>(s.ResultOf(plate.Id)).Part.Volume;
        Assert.True(drilled < box - count * Math.PI * 2.75 * 2.75 * 8 + 1e-6, "The holes go right through the plate.");
    }

    [AvaloniaTheory]
    [InlineData("gridfinity-bin", "bin")]
    [InlineData("insert-mount", "mount")]
    [InlineData("lidded-box", "assembled")]
    public async Task An_examples_page_picture_shows_its_sample_opened_its_part_selected_with_nothing_to_fix(string scene, string last)
    {
        // The examples page shows each sample model as the palette opens it, and names its scene: the picture is of the
        // sample, whole, its last node selected, with no problem in the list under the view.
        var page = new GuidePage("about/examples");
        Assert.Contains($"generated/screens/{scene}.png", page.Markdown, StringComparison.Ordinal);
        var view = await Run(scene);
        var s = view.Store.State;
        var selected = s.Graph.Nodes[^1];
        Assert.Equal(last, selected.Name);
        Assert.Equal(selected.Id, s.Selected);
        Assert.Empty(Problems.Of(s).Items.Select(p => p.ToString()));
    }

    // "Add a **Box**", "Add **Place**", and "Swarf adds a Faces node".
    [GeneratedRegex(@"Add (?:an? )?\*\*([^*]+)\*\*|Swarf adds an? (\w+) node")]
    private static partial Regex Added();
}
