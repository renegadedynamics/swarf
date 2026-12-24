using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Exchange;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>An assembly as a part of another (C36; step 19 of docs/kerf-features.md) in the app: seen, listed, picked, joined, exploded, hidden and written. The
/// same inner part is in the view more than once throughout, which is what a node's id alone can't tell.</summary>
public sealed class SubAssemblyAppTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Node Plate = Assembled.Box("plate", 40, 20, 4), Door = Assembled.Box("door panel", 60, 6, 80), Post = Assembled.Box("post", 6, 60, 120);
    private static readonly Node Leaf = Assembled.Part("leaf", Plate), Flap = Assembled.Part("flap", Plate, Assembled.At(0, 0, 10));
    private static readonly Node Hinge = Assembled.Assembly("hinge", Leaf, Flap);
    private static readonly Node Frame = Assembled.Part("frame", Post, Assembled.At(-60, 0, 0));
    private static readonly Node Left = Assembled.Part("left", Hinge, Assembled.At(0, 60, 0)), Right = Assembled.Part("right", Hinge, Assembled.At(0, -60, 0));
    private static readonly Node Panel = Assembled.Part("panel", Door, Assembled.At(90, 0, 0));
    private static readonly Node Box = Assembled.Assembly("box", Frame, Left, Right, Panel);

    private static Graph Model => Graph.Of(Plate, Door, Post, Hinge, Box);

    private static string At(Node part, Node inner) => $"{part.Id.Value}/{inner.Id.Value}";

    private static Task<AppState> Start(NodeId? selected = null) => Assembled.Evaluated(Model, selected ?? Box.Id);

    private static async Task<AppState> Again(AppState s)
    {
        Assert.Null(s.Refusal);
        GraphFile.Read(GraphFile.Write(s.Graph));
        // With what each selector selected, as the app has it.
        var told = new System.Collections.Concurrent.ConcurrentDictionary<SelectorPlace, Value>();
        var results = await new Core.Evaluation.Evaluator().Evaluate(s.Graph, Token, onSelection: r => told[r.Place] = r.Value);
        return Commands.WithResults(s, s.Graph, results, evaluating: false, told);
    }

    private static AssemblyLeaf Named(AppState s, string name) => ((AssemblyValue)s.ResultOf(Box.Id)!).Every.Single(l => l.Part.Name == name);

    // A flat face of a part by which way it looks as it was drawn, picked where the assembly has it.
    private static ElementRef Face(AppState s, string name, Vector3 way)
    {
        var leaf = Named(s, name);
        var faces = ((PartValue)leaf.Part.Placed.Shape).Part.Faces();
        return new(leaf.Id, ElementKind.Face, faces.Select((f, i) => (N: f.NormalAt(), i)).First(f => f.N.X * way.X + f.N.Y * way.Y + f.N.Z * way.Z > 0.99).i);
    }

    [Fact]
    public async Task Every_shape_is_an_item_of_its_own_by_its_whole_name_and_a_click_goes_in_a_level_at_a_time()
    {
        var s = await Start();
        var shown = Shown.For(s)!;
        Assert.Equal([Frame.Id.Value, At(Left, Leaf), At(Left, Flap), At(Right, Leaf), At(Right, Flap), Panel.Id.Value], shown.Items.Select(i => i.Id));
        Assert.Equal([Frame.Id, Left.Id, Left.Id, Right.Id, Right.Id, Panel.Id], shown.Items.Select(i => i.Node!.Value));
        var bodies = Bodies.Of(s, shown).Bodies;
        Assert.Equal(["frame", "left.leaf", "left.flap", "right.leaf", "right.flap", "panel"], bodies.Select(b => b.Name));
        Assert.Equal([0, 1, 1, 1, 1, 2], bodies.Select(b => b.Colour));

        // The part that places the hinge: the hinge where it is, the rest ghosted, and each of its parts the next click's.
        s = s with { Selected = Left.Id };
        shown = Shown.For(s)!;
        Assert.Equal([At(Left, Leaf), At(Left, Flap)], shown.Items.Select(i => i.Id));
        Assert.Equal([Leaf.Id, Flap.Id], shown.Items.Select(i => i.Node!.Value));
        Assert.Equal(60, Boxes.Of(shown.Items[0].Shape).Box.Center.Y, 6);
        Assert.Equal([Frame.Id.Value, At(Right, Leaf), At(Right, Flap), Panel.Id.Value], shown.Context.Select(c => c.Id.Replace(Shown.ContextSuffix, "", StringComparison.Ordinal)));
        Assert.Equal(["left.leaf", "left.flap"], Bodies.Of(s, shown).Bodies.Select(b => b.Name));

        // And a part of the hinge, in the hinge as it was made.
        shown = Shown.For(s with { Selected = Flap.Id })!;
        Assert.Equal(0, Boxes.Of(shown.Shape).Box.Center.Y, 6);
    }

    [Fact]
    public async Task One_of_two_alike_is_hidden_and_only_that_one_is_left_out_of_a_file()
    {
        var s = await Start();
        var list = Bodies.Of(s, Shown.For(s));
        s = Bodies.Show(s, list.Bodies.Single(b => b.Name == "right.flap"), shown: false);
        Assert.Equal(["right.flap"], Bodies.Of(s, Shown.For(s)).Bodies.Where(b => b.Hidden).Select(b => b.Name));
        var file = Exports.Write(s, ShapeFormat.Step, cancellationToken: Token);
        Assert.Contains("right.flap is hidden", Assert.Single(file.Warnings, w => w.Code == "swarf.export-hidden-left-out").Message);
        Assert.Equal(["frame", "left", "right", "panel"], Read(file).Children.Select(c => c.Label));
        Assert.Equal([2, 1], Read(file).Children.OfType<Assembly>().Where(c => c.Label is "left" or "right").Select(c => c.Children.Count));

        // Both of its shapes hidden, it is left out whole, and never an empty assembly in the file.
        s = Bodies.Show(s, Bodies.Of(s, Shown.For(s)).Bodies.Single(b => b.Name == "right.leaf"), shown: false);
        Assert.Equal(["frame", "left", "panel"], Read(Exports.Write(s, ShapeFormat.Step, cancellationToken: Token)).Children.Select(c => c.Label));
    }

    private static Assembly Read(ShapeFile step) => Assert.IsType<Assembly>(Importers.ImportStep(new MemoryStream(step.Data), cancellationToken: Token).Value, exactMatch: false);

    private static (double, double, double) Middle(ModelShape shape)
    {
        var c = Boxes.Of(shape).Box.Center;
        return (Math.Round(c.X, 3), Math.Round(c.Y, 3), Math.Round(c.Z, 3));
    }

    // Each solid of what a file holds, where it is, by the names that lead to it; a place in Kerf's assembly is in its parent's.
    private static IEnumerable<(string Name, (double, double, double) At)> Solids(Assembly assembly, Placement within, string way = "")
    {
        foreach (var child in assembly.Children)
        {
            if (child is Assembly { Children.Count: > 0 } inner)
            {
                foreach (var found in Solids(inner, within * inner.Placement, $"{way}{child.Label}."))
                {
                    yield return found;
                }
            }
            else
            {
                yield return (way + child.Label, Middle(within * child));
            }
        }
    }

    [Fact]
    public async Task A_STEP_has_an_assembly_in_an_assembly_each_shape_written_once_and_all_of_it_where_it_stands()
    {
        // The left one turned, so a place taken in the wrong frame shows.
        var turned = Left.WithArgument("angle", Assembled.Deg(90)).WithArgument("axis", new Literal(AxisValue.Named("X")!));
        var s = await Assembled.Evaluated(Graph.Of(Plate, Door, Post, Hinge, Assembled.Assembly("box", Frame, turned, Right, Panel) with { Id = Box.Id }), Box.Id);
        var file = Exports.Write(s, ShapeFormat.Step, cancellationToken: Token);
        var back = Read(file);
        Assert.Equal(["frame", "left", "right", "panel"], back.Children.Select(c => c.Label));
        Assert.Equal(["frame", "left.plate", "left.plate", "right.plate", "right.plate", "panel"], Solids(back, Placement.Identity).Select(x => x.Name));
        Assert.Equal(((AssemblyValue)s.ResultOf(Box.Id)!).Every.Select(l => Middle(l.Part.Placed.Shown)), Solids(back, Placement.Identity).Select(x => x.At));
        Assert.Equal(3, Regex.Count(Encoding.ASCII.GetString(file.Data), "MANIFOLD_SOLID_BREP"));
        Assert.Equal(file.Data, Exports.Write(s, ShapeFormat.Step, cancellationToken: Token).Data);
    }

    [Fact]
    public async Task A_3MF_has_one_object_for_it_and_a_glTF_one_node_round_its_parts()
    {
        var s = await Start();
        using var zip = new ZipArchive(new MemoryStream(Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token).Data));
        var model = XDocument.Load(zip.Entries.Single(e => e.FullName.EndsWith(".model", StringComparison.Ordinal)).Open());
        XNamespace core = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02";
        var objects = model.Descendants(core + "object").ToDictionary(o => (string)o.Attribute("id")!);
        var built = model.Descendants(core + "item").Select(i => objects[(string)i.Attribute("objectid")!]).ToList();
        Assert.Equal(["frame", "left", "right", "panel"], built.Select(o => (string?)o.Attribute("name")));
        Assert.Equal(["left.leaf", "left.flap"], built[1].Descendants(core + "component").Select(c => (string?)objects[(string)c.Attribute("objectid")!].Attribute("name")));

        var node = Gltf.Read(new MemoryStream(Exports.Write(s, ShapeFormat.Gltf, cancellationToken: Token).Data), cancellationToken: Token).Value;
        while (node.Children.Count() == 1)
        {
            node = node.Children.Single();
        }

        Assert.Equal(["frame", "left", "right", "panel"], node.Children.Select(c => c.Name));
        Assert.Equal(["right.leaf", "right.flap"], node.Children[2].Children.Select(c => c.Name));

        // Every triangle once, in the formats with no structure.
        Assert.Equal(6 * 12, Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token).Triangles);
    }

    [Fact]
    public async Task A_part_is_joined_by_a_pick_on_a_part_inside_the_inner_one_which_moves_nothing_in_it()
    {
        var s = await Start();
        var before = GraphFile.Write(s.Graph);
        s = Commands.AddJoint(s with { Picked = new PickList([Face(s, "panel", -Vector3.UnitZ), Face(s, "left.flap", Vector3.UnitZ)]) }, Assembled.Registry, Joints.Rigid);
        Assert.Null(s.Refusal);
        Assert.Equal(before, GraphFile.Write(Commands.Undo(s).Graph));
        s = await Again(s);
        var joint = Assert.IsType<JointValue>(s.ResultOf(s.Selected!.Value));
        Assert.Equal(("panel", "left.flap"), (joint.Move.PartName, joint.Against.PartName));
        // On the flap's top: the hinge at Y 60, the flap 10 up and 4 thick.
        Assert.Equal((0, 60, 14), (Math.Round(Named(s, "panel").Part.Placed.Place.Frame.Origin.X, 6), Math.Round(Named(s, "panel").Part.Placed.Place.Frame.Origin.Y, 6), Math.Round(Named(s, "panel").Part.Placed.Place.Frame.Origin.Z, 6)));
        Assert.Contains("panel to left.flap", NodeText.Describe(s.Graph, Assembled.Registry, s.SelectedNode!));

        // The inner part renamed, the frame's path is too; and the hinge changed inside, the panel follows.
        s = await Again(Commands.Rename(s, Flap.Id, "wing"));
        Assert.Equal("left.wing", Assert.IsType<JointValue>(s.ResultOf(s.Selected!.Value)).Against.PartName);
        s = await Again(Commands.SetArgument(s, Flap.Id, "offset", Literals.Vector(0, 0, 25), Assembled.Registry));
        Assert.Equal(29, Named(s, "panel").Part.Placed.Place.Frame.Origin.Z, 6);
    }

    [Fact]
    public async Task Joined_by_a_part_inside_it_the_inner_one_moves_whole_and_can_stay_where_it_is()
    {
        foreach (var asTheySit in new[] { false, true })
        {
            var s = await Start();
            var was = Named(s, "right.flap").Part.Placed.Place.Frame;
            s = Commands.AddJoint(s with { Picked = new PickList([Face(s, "right.leaf", Vector3.UnitX), Face(s, "frame", Vector3.UnitX)]) }, Assembled.Registry, Joints.Slider, asTheySit);
            s = await Again(s);
            var (leaf, flap) = (Named(s, "right.leaf").Part.Placed.Place, Named(s, "right.flap").Part.Placed.Place);
            Assert.Equal(10, (leaf.Inverted() * flap).Frame.Origin.Z, 6); // the hinge is as it was inside
            Assert.True(((PlacedValue)s.ResultOf(Right.Id)!).ByJoints);
            if (asTheySit)
            {
                Assert.True(was.Origin.DistanceTo(flap.Frame.Origin) < 1e-9);
            }
            else
            {
                Assert.True(was.Origin.DistanceTo(flap.Frame.Origin) > 1);
            }
        }
    }

    [Fact]
    public async Task Two_picks_in_one_inner_assembly_are_refused_by_name_and_an_unnamed_part_in_it_is_named()
    {
        var s = await Start();
        var refused = Commands.AddJoint(s with { Picked = new PickList([Face(s, "left.leaf", Vector3.UnitZ), Face(s, "left.flap", -Vector3.UnitZ)]) }, Assembled.Registry, Joints.Rigid);
        Assert.Contains("left.leaf and left.flap are both in left", refused.Refusal);
        Assert.Contains("select hinge", refused.Refusal);
        Assert.Same(s.Graph, refused.Graph);

        // The same two parts in two of one assembly are two things, and can be joined.
        var across = Commands.AddJoint(s with { Picked = new PickList([Face(s, "right.leaf", Vector3.UnitY), Face(s, "left.leaf", -Vector3.UnitY)]) }, Assembled.Registry, Joints.Rigid);
        Assert.Null(across.Refusal);

        var bare = Assembled.N(Flow.Part, ("shape", Assembled.Ref(Plate)), Assembled.At(0, 0, 10));
        var hinge = Assembled.Assembly("hinge", Leaf, bare) with { Id = Hinge.Id };
        s = await Assembled.Evaluated(Graph.Of(Plate, Door, Post, hinge, Box), Box.Id);
        s = await Again(Commands.AddJoint(s with { Picked = new PickList([Face(s, "panel", -Vector3.UnitZ), Face(s, "left.part 2", Vector3.UnitZ)]) }, Assembled.Registry, Joints.Rigid));
        Assert.NotNull(s.Graph[bare.Id].Name);
        Assert.Equal(14, Named(s, "panel").Part.Placed.Place.Frame.Origin.Z, 6);
    }

    [Fact]
    public async Task What_is_made_from_a_pick_on_a_part_inside_goes_on_that_parts_shape()
    {
        var s = await Start();
        s = s with { Picked = new PickList([Face(s, "left.flap", Vector3.UnitZ)]) };
        var picks = PicksPanel.Read(s).Picks!;
        Assert.Equal((Plate.Id, Flap.Id, At(Left, Flap)), (picks.Source, picks.On, picks.Item));
        // A place picked on it is on the plate as it was drawn, whichever of the two hinges it is picked on.
        Assert.True(Vector3.Distance(new Vector3(1, 2, 4), PartPicks.AsDrawn(s, At(Left, Flap), new Vector3(1, 62, 14))) < 1e-4f);
        Assert.True(Vector3.Distance(new Vector3(1, 2, 4), PartPicks.AsDrawn(s, At(Right, Flap), new Vector3(1, -58, 14))) < 1e-4f);
    }

    [Fact]
    public async Task A_frame_on_a_part_inside_is_picked_again_there_and_the_outer_one_copied_or_cut_down_says_what_it_should()
    {
        var s = await Start();
        s = await Again(Commands.AddJoint(s with { Picked = new PickList([Face(s, "panel", -Vector3.UnitZ), Face(s, "left.flap", Vector3.UnitZ)]) }, Assembled.Registry, Joints.Rigid));
        var frame = ((NodeReference)s.SelectedNode!.Arguments["against"]).Node;
        Assert.Null(Choose.CannotStart(s with { Selected = frame }, frame, "pick"));
        var choosing = Choose.Start(s with { Selected = frame }, Assembled.Registry, frame, "pick");
        Assert.Equal(Flap.Id, Choose.Source(choosing, choosing.Choosing!));
        Assert.Equal(Flap.Id.Value, Assert.Single(choosing.Picked).Item);
        Assert.Equal(Flap.Id, Shown.For(choosing)!.Node);

        // A copy of the whole outer assembly holds by its own parts.
        var copied = await Again(Commands.Duplicate(s, Assembled.Registry, Box.Id));
        Assert.Empty(copied.Results.Values.OfType<ErrorValue>());
        Assert.Equal(s.Graph.EveryNode().Count(n => n.Operation == Flow.Part) + 4, copied.Graph.EveryNode().Count(n => n.Operation == Flow.Part));

        // The flap taken away: the frame that was on it says so, and the joint, and nothing jumps to another.
        var without = await Assembled.Evaluated(Commands.DeleteNode(s, Flap.Id, Assembled.Registry).Graph, frame);
        Assert.Contains("flap", Assert.IsType<ErrorValue>(without.ResultOf(frame)).Message);
        Assert.IsType<ErrorValue>(without.ResultOf(Box.Id));
    }

    [Fact]
    public async Task Exploded_it_goes_out_whole_and_comes_apart_itself_where_it_is_selected()
    {
        var s = await Start();
        s = await Again(Commands.AddJoint(s with { Picked = new PickList([Face(s, "right.leaf", -Vector3.UnitX), Face(s, "frame", Vector3.UnitX)]) }, Assembled.Registry, Joints.Rigid));
        s = await Again(Commands.AddJoint(s with { Picked = new PickList([Face(s, "panel", -Vector3.UnitX), Face(s, "right.flap", Vector3.UnitX)]) }, Assembled.Registry, Joints.Rigid));
        var out_ = Out(s, Box.Id);
        Assert.Equal(Vector3.Zero, out_[Frame.Id.Value]);
        Assert.Equal(out_[At(Right, Leaf)], out_[At(Right, Flap)]);
        Assert.Equal(out_[At(Left, Leaf)], out_[At(Left, Flap)]);
        Assert.True(out_[At(Right, Flap)].X > 1 && out_[Panel.Id.Value].X > out_[At(Right, Flap)].X);

        out_ = Out(s, Hinge.Id);
        Assert.NotEqual(out_[Leaf.Id.Value], out_[Flap.Id.Value]);

        // The part that places it, selected: apart where it stands, along its own joints.
        s = await Again(Commands.AddJoint(s with { Selected = Hinge.Id, Picked = new PickList([InHinge(s, Flap, -Vector3.UnitZ), InHinge(s, Leaf, Vector3.UnitZ)]) }, Assembled.Registry, Joints.Rigid));
        var how = AssemblyExploded.Of(s, Right.Id)!;
        Assert.Equal((At(Right, Leaf), At(Right, Leaf)), (how.Still, how.Holds[At(Right, Flap)].By));
        Assert.True(how.Holds[At(Right, Flap)].Way.Z > 0.99f);
        var top = (Named(s, "right.leaf").Part.Placed.Place * Placement.Translation(0, 0, 4)).Frame.Origin;
        Assert.True(Vector3.Distance(how.Holds[At(Right, Flap)].At, new((float)top.X, (float)top.Y, (float)top.Z)) < 1e-3f);
    }

    private static ElementRef InHinge(AppState s, Node part, Vector3 way) =>
        new(part.Id.Value, ElementKind.Face, ((PartValue)((PlacedValue)s.ResultOf(part.Id)!).Shape).Part.Faces().Select((f, i) => (N: f.NormalAt(), i)).First(f => f.N.X * way.X + f.N.Y * way.Y + f.N.Z * way.Z > 0.99).i);

    private static IReadOnlyDictionary<string, Vector3> Out(AppState s, NodeId assembly)
    {
        var bodies = Shown.WholeOf(s, assembly)!.Items.Select(i => SceneItem.FromShape(i.Id, i.Shape.Shape)).ToList();
        return AssemblyExploded.Of(s, assembly) is { } how ? Exploding.Along(bodies, 1, how.Holds, how.Still, how.In) : Exploding.Offsets(bodies, 1);
    }

    [Fact]
    public async Task Its_row_says_what_is_an_assembly_and_it_goes_in_a_list_a_group_and_a_part_added_takes_it()
    {
        var s = await Start();
        Assert.Contains("4 parts, 2 of them assemblies", NodeText.Describe(s.Graph, Assembled.Registry, Box));
        Assert.Contains("6 parts", s.ResultOf(Box.Id)!.Summary);

        // Two new parts of an assembly made after the hinge take the plate, as a solid goes first, and then the hinge.
        var empty = Assembled.Assembly("outer");
        s = await Assembled.Evaluated(Graph.Of(Plate, Hinge, empty), empty.Id);
        s = Commands.AddNode(s, Assembled.Registry, Flow.Part);
        Assert.Equal(new NodeReference(Plate.Id), s.SelectedNode!.Arguments["shape"]);
        s = Commands.AddNode(s, Assembled.Registry, Flow.Part);
        Assert.Equal(new NodeReference(Hinge.Id), s.SelectedNode!.Arguments["shape"]);

        var group = Assembled.N(Flow.Group).WithName("sash").WithBlocks(Block.Of("nodes", Hinge));
        var outer = Assembled.Assembly("outer", Assembled.Part("one", group), Assembled.Part("two", group, Assembled.At(50, 0, 0)));
        s = await Assembled.Evaluated(Graph.Of(Plate, group, outer), outer.Id);
        Assert.Equal(["one.leaf", "one.flap", "two.leaf", "two.flap"], Bodies.Of(s, Shown.For(s)).Bodies.Select(b => b.Name));
    }

    // ----- Names, and what they lead to

    // Two parts read alike before: one with no name, and one named as it was shown. The other's shape is as tall, so only the joint tells which was picked.
    [Fact]
    public async Task The_part_picked_inside_is_the_one_joined_to_whatever_the_others_are_called()
    {
        var first = Assembled.N(Flow.Part, ("shape", Assembled.Ref(Plate)));
        var second = Assembled.Part("part 1", Plate, Assembled.At(0, 0, 40));
        var hinge = Assembled.Assembly("hinge", first, second) with { Id = Hinge.Id };
        foreach (var (part, top) in new[] { (first, 4.0), (second, 44.0) })
        {
            var s = await Assembled.Evaluated(Graph.Of(Plate, Door, Post, hinge, Box), Box.Id);
            var names = ((AssemblyValue)s.ResultOf(Box.Id)!).Every.Select(l => l.Part.Name).ToList();
            Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            var up = Shown.For(s)!.Items.Single(i => i.Id == At(Left, part));
            var face = ((PartValue)((AssemblyValue)s.ResultOf(Box.Id)!).Every.Single(l => l.Id == up.Id).Part.Placed.Shape).Part.Faces().Select((f, i) => (N: f.NormalAt(), i)).First(f => f.N.Z > 0.99).i;
            s = await Again(Commands.AddJoint(s with { Picked = new PickList([Face(s, "panel", -Vector3.UnitZ), new(up.Id, ElementKind.Face, face)]) }, Assembled.Registry, Joints.Rigid));
            Assert.Equal(top, Named(s, "panel").Part.Placed.Place.Frame.Origin.Z, 6);

            // And the one before it deleted, it is on the same part still.
            if (part == second)
            {
                s = await Again(Commands.DeleteNode(s, first.Id, Assembled.Registry));
                Assert.Equal(top, Named(s, "panel").Part.Placed.Place.Frame.Origin.Z, 6);
            }
        }
    }

    private static string Question(AppState s, NodeId node) => Deleting.Question(s.Graph, Assembled.Registry, Deleting.Plan(s.Graph, Assembled.Registry, node)!);

    [Fact]
    public async Task Deleting_what_an_outer_joint_or_the_inner_one_needs_names_what_loses_it()
    {
        // The panel on the left hinge's flap, and in the hinge the flap on its leaf, held by nothing else.
        var hung = Flap.WithArgument("placed-by", new Literal(new ChoiceValue("joints")));
        var s = await Assembled.Evaluated(Graph.Of(Plate, Door, Post, Assembled.Assembly("hinge", Leaf, Flap) with { Id = Hinge.Id }, Box), Hinge.Id);
        s = await Again(Commands.AddJoint(s with { Picked = new PickList([InHinge(s, Flap, -Vector3.UnitZ), InHinge(s, Leaf, Vector3.UnitZ)]) }, Assembled.Registry, Joints.Rigid));
        var inner = s.Selected!.Value;
        Assert.Equal(hung.Arguments["placed-by"], s.Graph[Flap.Id].Arguments.GetValueOrDefault("placed-by"));
        s = await Again(Commands.AddJoint(s with { Selected = Box.Id, Picked = new PickList([Face(s, "panel", -Vector3.UnitZ), Face(s, "left.flap", Vector3.UnitZ)]) }, Assembled.Registry, Joints.Rigid));
        var against = ((NodeReference)s.SelectedNode!.Arguments["against"]).Node;
        var frame = s.Graph[against].Name!;

        var plan = Deleting.Plan(s.Graph, Assembled.Registry, Flap.Id)!;
        Assert.True(plan.Asks);
        var asked = Question(s, Flap.Id);
        Assert.DoesNotContain("Nothing", asked);
        Assert.Contains(frame, asked);
        var after = Commands.DeleteNode(s, Flap.Id, Assembled.Registry);
        Assert.Contains(frame, Telling.Text(after.Graph, Assembled.Registry, after.Told!)!);

        // The hinge's own joint: nothing uses it, but its flap stands by it.
        plan = Deleting.Plan(s.Graph, Assembled.Registry, inner)!;
        Assert.True(plan.Asks);
        asked = Question(s, inner);
        Assert.Contains("flap will have no joint to hold it, so hinge can't be made until it has one", asked);
        var unheld = Commands.DeleteNode(s, inner, Assembled.Registry);
        Assert.Contains("flap has no joint to hold it", Telling.Text(unheld.Graph, Assembled.Registry, unheld.Told!)!);
        Assert.True(new Told { Unheld = [Flap.Id] }.Any); // said where the delete did nothing else too
        var without = await Assembled.Evaluated(Commands.DeleteNode(s, inner, Assembled.Registry).Graph, Box.Id);
        Assert.IsType<ErrorValue>(without.ResultOf(Hinge.Id));

        // Suppressing either asks nothing and claims nothing; what is off with it can be said, the outer frame among it.
        var off = Commands.Suppress(s, Flap.Id, true);
        Assert.DoesNotContain("Nothing", off.Told is { } said ? Telling.Text(off.Graph, Assembled.Registry, said) ?? "" : "");
        var evaluated = await Assembled.Evaluated(off.Graph, Box.Id);
        Assert.IsNotType<AssemblyValue>(evaluated.ResultOf(against));
    }

    [Fact]
    public async Task A_STEP_tells_the_whole_way_to_an_assembly_it_had_to_rename()
    {
        // Two bays, each with a hinge of its own called "hinge", which aren't the same thing.
        var other = Assembled.Assembly("other", Assembled.Part("leaf", Plate));
        var near = Assembled.Assembly("near bay", Assembled.Part("hinge", Hinge));
        var far = Assembled.Assembly("far bay", Assembled.Part("hinge", other));
        var whole = Assembled.Assembly("whole", Assembled.Part("near", near), Assembled.Part("far", far, Assembled.At(100, 0, 0)), Assembled.Part("further", far, Assembled.At(200, 0, 0)));
        var s = await Assembled.Evaluated(Graph.Of(Plate, Hinge, other, near, far, whole), whole.Id);
        var file = Exports.Write(s, ShapeFormat.Step, cancellationToken: Token);
        var said = Assert.Single(file.Warnings, n => n.Message.Contains("hinge 2", StringComparison.Ordinal)).Message;
        Assert.Contains("the assemblies far.hinge and further.hinge are written as hinge 2, as something else in the file has the name hinge", said, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_new_part_takes_the_nearest_solid_before_any_assembly()
    {
        var empty = Assembled.Assembly("outer");
        var s = await Assembled.Evaluated(Graph.Of(Post, Plate, Hinge, Door, Assembled.Assembly("spare"), empty), empty.Id);
        var took = new List<string?>();
        for (var k = 0; k < 5; k++)
        {
            s = Commands.AddNode(s, Assembled.Registry, Flow.Part);
            took.Add(s.Graph[((NodeReference)s.SelectedNode!.Arguments["shape"]).Node].Name);
        }

        Assert.Equal(["door panel", "plate", "post", "spare", "hinge"], took);
    }

    [Fact]
    public async Task Pasted_into_itself_an_assembly_never_holds_itself()
    {
        var s = await Start(Hinge.Id);
        var whole = Clip.Of(s.Graph, Hinge.Id)!;
        // The assembly itself, with one of its parts selected: beside it, or refused, but not in it.
        var (into, refused) = Commands.Paste(s with { Selected = Flap.Id }, Assembled.Registry, whole);
        Assert.True(refused is not null || into.Graph[Hinge.Id].Blocks[0].Nodes.Count == 2);

        // The part that places it, pasted in it: it can't see the hinge from there, so its shape is taken off and said, and nothing goes round.
        var (after, no) = Commands.Paste(s with { Selected = Hinge.Id }, Assembled.Registry, Clip.Of(s.Graph, Left.Id)!);
        Assert.Null(no);
        GraphFile.Read(GraphFile.Write(after.Graph));
        var pasted = after.Graph[after.Selected!.Value];
        Assert.Equal(Hinge.Id, after.Graph.Find(pasted.Id)!.Owners[^1].Owner.Id);
        Assert.False(pasted.Arguments.ContainsKey("shape"));
        Assert.Contains($"1 input is missing, as what it used can't be seen where it was pasted: {pasted.Name}", Telling.Text(after.Graph, Assembled.Registry, after.Told!)!);
        var evaluated = await Assembled.Evaluated(after.Graph, Box.Id);
        Assert.IsType<ErrorValue>(evaluated.ResultOf(Hinge.Id));
        Assert.IsType<ErrorValue>(evaluated.ResultOf(Box.Id));
    }

    // ----- The window

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60 * Machine.Slower);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
            Assert.True(DateTime.UtcNow < deadline, "The app didn't settle.");
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !view.Model.HandlePreview.IsCompleted);
    }

    [AvaloniaFact]
    public async Task Picks_on_a_part_inside_are_measured_where_it_stands_and_nothing_is_exploded_under_a_frames_mark()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        new Window { Width = 1440, Height = 900, Content = view }.Show();
        await view.OpenExampleAsync(Model, "Example");
        view.Store.Dispatch(s => Commands.Select(s, Box.Id));
        await Settle(view);
        view.Store.Dispatch(s => s with { Picked = new PickList([Face(s, "left.flap", Vector3.UnitZ), Face(s, "left.flap", -Vector3.UnitZ)]) });
        await Settle(view);
        await view.Model.Measures.Idle;
        var measured = view.Model.Measures.Current!;
        Assert.Null(measured.Problem);
        Assert.Contains("4 mm", measured.Headline);
        // Where the left hinge's flap stands in the whole, not where the hinge was made.
        Assert.All(measured.Mark!.Points, p => Assert.InRange(p.Y, 49.9f, 70.1f));
        Assert.NotEmpty(measured.Mark.Points);
        Assert.Null(view.Model.Measures.CurrentOf); // so there is nothing to pin

        view.Store.Dispatch(s => Commands.AddJoint(s with { Picked = new PickList([Face(s, "panel", -Vector3.UnitX), Face(s, "left.flap", Vector3.UnitX)]) }, view.Store.Registry, Joints.Revolute));
        await Settle(view);
        var joint = view.Store.State.SelectedNode!;
        var frame = ((NodeReference)joint.Arguments["against"]).Node;
        view.Store.Dispatch(s => Commands.Select(s, frame));
        await Settle(view);
        var shown = Shown.For(view.Store.State)!;
        view.Store.Dispatch(s => Commands.View(s, v => v with { Exploded = (shown.Node, 1f) }));
        await Settle(view);
        Assert.False(view.Model.GetVisualDescendants().OfType<Slider>().Single(c => c.Name == "Explode").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task Exported_as_CSharp_straight_after_a_change_it_waits_for_the_colours_the_model_shows()
    {
        var files = new FakeFiles();
        var view = new MainView(new AppStore(OnUi.Post()), files);
        new Window { Width = 1440, Height = 900, Content = view }.Show();
        await view.OpenExampleAsync(Model, "Example");
        await Settle(view);
        view.Store.Dispatch(s => Commands.SetArgument(s, Left.Id, "offset", Literals.Vector(0, 61, 0), view.Store.Registry));
        Assert.False(view.Store.Idle.IsCompleted);
        var exporting = view.ExportAsync();
        await Settle(view);
        await exporting;
        var straight = Encoding.UTF8.GetString(files.Exported!);
        await view.ExportAsync();
        Assert.Equal(Encoding.UTF8.GetString(files.Exported!), straight);
        Assert.DoesNotContain("Exported before the model was worked out", straight);
        Assert.Equal(Suppressing.CSharp(view.Store.State, "Model", view.Store.Registry), straight);

        // Written of a model not worked out, as a caller with no evaluator might, it says so in the program and beside it.
        var bare = AppState.Empty with { Graph = view.Store.State.Graph };
        Assert.Contains("// Exported before the model was worked out: the shapes in left and right have", Suppressing.CSharp(bare, "Model", view.Store.Registry));
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task In_the_window_it_is_jointed_focused_exploded_and_pictured(string theme)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        kept.Set("theme", theme);
        view.UsePreferences(kept);
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var window = new Window { Width = 1440, Height = 900, Content = view };
            window.Show();
            await view.OpenExampleAsync(Model, "Example");
            await Settle(view);
            foreach (var (moves, way, on, against) in new[] { ("left.leaf", -Vector3.UnitX, "frame", Vector3.UnitX), ("right.leaf", -Vector3.UnitX, "frame", Vector3.UnitX), ("panel", -Vector3.UnitX, "left.flap", Vector3.UnitX) })
            {
                view.Store.Dispatch(s => Commands.AddJoint(s with { Selected = Box.Id, Picked = new PickList([Face(s, moves, way), Face(s, on, against)]) }, view.Store.Registry, moves == "panel" ? Joints.Revolute : Joints.Rigid));
                Assert.Null(view.Store.State.Refusal);
                var joint = view.Store.State.Selected!.Value;
                if (moves != "panel")
                {
                    view.Store.Dispatch(s => Commands.SetArgument(s, joint, "offset", Literals.Vector(moves == "left.leaf" ? 40 : -40, 0, 0), view.Store.Registry));
                }

                await Settle(view);
            }

            view.Model.Session.Resize(1000, 800, 1);
            await Picture(window, view, theme, "joint");
            view.Store.Dispatch(s => Commands.Select(s, Box.Id));
            await Settle(view);
            Assert.Equal(6, view.Model.Session.Scene.Items.Count(i => i.Id.Contains(Frame.Id.Value, StringComparison.Ordinal) || i.Id.Contains(Panel.Id.Value, StringComparison.Ordinal) || i.Id.Contains('/')));
            await Picture(window, view, theme, "whole");
            view.Store.Dispatch(s => Commands.View(s, v => v with { Exploded = (Box.Id, 1f) }));
            await Picture(window, view, theme, "exploded");
            view.Store.Dispatch(s => Commands.View(s, v => v with { Exploded = null }));
            view.Store.Dispatch(s => Commands.Select(s, Left.Id));
            await Picture(window, view, theme, "inner-selected");
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    private static async Task Picture(Window window, MainView view, string theme, string what)
    {
        await Settle(view);
        view.Model.Session.FitAll(animate: false);
        await Settle(view);
        using var frame = window.CaptureRenderedFrame()!;
        var folder = Environment.GetEnvironmentVariable("SWARF_SUB_PICTURES") ?? Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        frame.Save(Path.Combine(folder, $"sub-assembly-{what}-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
