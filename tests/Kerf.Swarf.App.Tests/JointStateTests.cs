using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Joints in the app (C35): made from a pick on each of two parts and a choice, said in rows and in the inspector, seen in the view
/// and dragged there.</summary>
public sealed class JointStateTests
{
    private static readonly Node Plate = Assembled.Box("plate", 60, 30, 10);
    private static readonly Node Drill = Assembled.N("part.cylinder", ("diameter", Assembled.Mm(8)), ("height", Assembled.Mm(50)), ("align", new Literal(new ChoiceValue("centre")))).WithName("drill");
    private static readonly Node Bored = Assembled.N("op.cut", ("target", Assembled.Ref(Plate)), ("tool", Assembled.Ref(Drill))).WithName("bored");
    private static readonly Node Base = Assembled.Part("base", Bored), Lid = Assembled.N(Flow.Part, ("shape", Assembled.Ref(Bored)), Assembled.At(100, 0, 0)).WithName("lid"), Third = Assembled.N(Flow.Part, ("shape", Assembled.Ref(Bored)), Assembled.At(0, 100, 0)).WithName("third");
    private static readonly Node Box = Assembled.Assembly("box", Base, Lid, Third);

    private static Func<Face, bool> Up => f => f.GeometryKind == GeometryKind.Plane && f.NormalAt().Z > 0.5;

    private static Func<Face, bool> Down => f => f.GeometryKind == GeometryKind.Plane && f.NormalAt().Z < -0.5;

    private static Func<Face, bool> Hole => f => f.GeometryKind == GeometryKind.Cylinder;

    private static ElementRef On(AppState s, Node part, Func<Face, bool> which) =>
        new(part.Id.Value, ElementKind.Face, ((PartValue)((PlacedValue)s.ResultOf(part.Id)!).Shape).Part.Faces().Select((f, i) => (f, i)).First(x => which(x.f)).i);

    private static async Task<AppState> Picked(AppState s, Node first, Func<Face, bool> one, Node second, Func<Face, bool> other) =>
        await Task.FromResult(s with { Picked = new PickList([On(s, first, one), On(s, second, other)]) });

    private static Task<AppState> Start() => Assembled.Evaluated(Graph.Of(Plate, Drill, Bored, Box), Box.Id);

    // Worked out again, with the node selected kept.
    private static async Task<AppState> Again(AppState s)
    {
        Assert.Null(s.Refusal);
        GraphFile.Read(GraphFile.Write(s.Graph));
        return Commands.WithResults(s, s.Graph, await new Core.Evaluation.Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken), evaluating: false);
    }

    private static PlacedValue At(AppState s, Node part) => Assert.IsType<PlacedValue>(s.ResultOf(part.Id));

    private static string Choice(Node node, string input) => node.Arguments.GetValueOrDefault(input) is Literal { Value: ChoiceValue c } ? c.Choice : "";

    [Fact]
    public async Task Two_picks_and_a_choice_make_a_hinge_that_works()
    {
        var before = await Start();
        var s = await Again(Commands.AddJoint(await Picked(before, Lid, Hole, Base, Hole), Assembled.Registry, Joints.Revolute));
        var joint = s.SelectedNode!;
        Assert.Equal(("hinge", Flow.Joint), (joint.Name, joint.Operation));
        Assert.Equal("joints", Choice(s.Graph[Lid.Id], "placed-by"));
        Assert.True(s.Graph[Lid.Id].Arguments.ContainsKey("offset")); // kept, unused
        Assert.Contains("hinge now places lid. Its own Offset and Angle are kept, and not used.", s.Told!.Said);
        // The axes run the same way, so the lid is where the base is, the way up it was; free, and said.
        Assert.Equal(0, At(s, Lid).Place.Frame.Origin.X, 9);
        Assert.Equal(1, At(s, Lid).Place.Frame.ZDirection.Z, 9);
        Assert.Equal("Joint: revolute, lid to base · angle free", NodeText.Describe(s.Graph, Assembled.Registry, joint));
        Assert.Contains("1 joint, 1 degree of freedom", s.ResultOf(Box.Id)!.Summary);
        Assert.EndsWith("by hinge", NodeText.Describe(s.Graph, Assembled.Registry, s.Graph[Lid.Id]));
        // One undo step.
        Assert.Equal(GraphFile.Write(before.Graph), GraphFile.Write(Commands.Undo(s).Graph));
    }

    [Fact]
    public async Task Two_faces_meet_facing_each_other()
    {
        var s = await Again(Commands.AddJoint(await Picked(await Start(), Lid, Down, Base, Up), Assembled.Registry, Joints.Rigid));
        Assert.Equal("fix", s.SelectedNode!.Name);
        Assert.Equal(10, At(s, Lid).Place.Frame.Origin.Z, 9);
        Assert.Equal(1, At(s, Lid).Place.Frame.ZDirection.Z, 9);
        Assert.Equal(0, ((AssemblyValue)s.ResultOf(Box.Id)!).Freedom);
    }

    [Fact]
    public async Task What_stays_still_never_moves_and_what_is_held_moves_no_more_and_it_is_said()
    {
        // The base picked first, though it is what stays still: the lid moves.
        var s = Commands.AddJoint(await Picked(await Start(), Base, Hole, Lid, Hole), Assembled.Registry, Joints.Revolute);
        Assert.Contains("lid moves, as base is the part that stays still.", s.Told!.Said);
        Assert.Equal("", Choice(s.Graph[Base.Id], "placed-by"));
        s = await Again(s);
        // The lid, held already, to the third: the third moves, or a loop would be made.
        s = Commands.AddJoint(await Picked(s, Lid, Up, Third, Down), Assembled.Registry, Joints.Slider);
        Assert.Contains("third moves, as lid is held to base, which stays still.", s.Told!.Said);
        s = await Again(s);
        Assert.Equal(10, At(s, Third).Place.Frame.Origin.Z, 9);
        // And round again: nothing is left to move.
        var refused = Commands.AddJoint(await Picked(s, Third, Hole, Base, Hole), Assembled.Registry, Joints.Revolute);
        Assert.Contains("would close a loop", refused.Refusal);
        Assert.Same(s.Graph, refused.Graph);
    }

    [Theory]
    [InlineData("rigid")]
    [InlineData("revolute")]
    [InlineData("slider")]
    [InlineData("cylindrical")]
    [InlineData("planar")]
    public async Task Joined_where_they_are_the_parts_stay_there(string type)
    {
        // The lid turned over, turned round and moved along: only what each kind can hold.
        var across = type is "rigid" or "planar" or "slider" ? 7 : 0;
        var lid = Assembled.N(Flow.Part, ("shape", Assembled.Ref(Bored)), Assembled.At(across, 0, 33), ("angle", Assembled.Deg(35))).WithName("lid");
        var start = await Assembled.Evaluated(Graph.Of(Plate, Drill, Bored, Assembled.Assembly("box", Base, lid, Third)));
        var s = await Again(Commands.AddJoint(await Picked(start, lid, Hole, Base, Hole), Assembled.Registry, type, asTheySit: true));
        var (was, now) = (At(start, lid).Place.Frame, At(s, lid).Place.Frame);
        Assert.Equal(was.Origin.X, now.Origin.X, 9);
        Assert.Equal(was.Origin.Z, now.Origin.Z, 9);
        Assert.Equal(was.XDirection.X, now.XDirection.X, 9);
        Assert.Equal(was.XDirection.Y, now.XDirection.Y, 9);
        Assert.Equal(0, s.Graph.EveryNode().Count(n => n.Operation == Flow.Joint) - 1);
    }

    [Fact]
    public async Task What_a_kind_cant_hold_where_they_are_is_refused_with_its_size()
    {
        var s = Commands.AddJoint(await Picked(await Start(), Lid, Hole, Base, Hole), Assembled.Registry, Joints.Revolute, asTheySit: true);
        Assert.Equal("Nothing was added: A hinge has one axis, and these two are 100 mm apart. Move one part so that they meet, or choose Fix or Slide.", s.Refusal);
        // In the unit of the document.
        var inches = await Start();
        inches = await Again(inches with { Graph = inches.Graph with { Settings = inches.Graph.Settings with { Length = NumberUnit.Inch } } });
        inches = await Picked(inches, Lid, Hole, Base, Hole);
        Assert.Matches(@"these two are 3\.937\d* in apart", Commands.AddJoint(inches, Assembled.Registry, Joints.Revolute, asTheySit: true).Refusal);
        Assert.DoesNotContain(s.Graph.EveryNode(), n => n.Operation is Flow.Joint or Flow.JointFrame);
    }

    [Fact]
    public async Task A_handle_drags_a_free_value_where_it_is_shown_and_a_given_one_as_it_is()
    {
        var s = await Again(Commands.AddJoint(await Picked(await Start(), Lid, Hole, Base, Hole), Assembled.Registry, Joints.Cylindrical));
        var handles = Handles.For(s, Assembled.Registry);
        Assert.Equal(["along-shown", "angle-shown"], handles.Select(h => h.Parameter.Name));
        Assert.All(handles, h => Assert.Null(h.Unavailable));
        s = await Again(Commands.SetArgument(s, s.Selected!.Value, "angle", Assembled.Deg(40)));
        var angle = Assert.Single(Handles.For(s, Assembled.Registry), h => h.Angle);
        Assert.Equal(("angle", 40.0), (angle.Parameter.Name, angle.Value));
        // Its knob is where the lid's X is.
        var (knob, x) = (angle.Grip.At(40), At(s, Lid).Place.Frame.XDirection);
        Assert.Equal(x.X, (knob.X - angle.Grip.From.X) / angle.Grip.Radius, 9);
        Assert.Equal(x.Y, (knob.Y - angle.Grip.From.Y) / angle.Grip.Radius, 9);
        // Limits are places to snap to.
        s = await Again(Commands.SetArgument(s, s.Selected!.Value, "angle-most", Assembled.Deg(90)));
        Assert.Equal([90.0], Handles.For(s, Assembled.Registry).Single(h => h.Angle).Grip.Snaps.Select(n => n.Value));
    }

    [Fact]
    public async Task Selected_it_shows_its_two_parts_and_marks_itself_with_the_rest_ghosted()
    {
        var s = await Again(Commands.AddJoint(await Picked(await Start(), Lid, Hole, Base, Hole), Assembled.Registry, Joints.Revolute));
        s = await Again(Commands.SetArgument(s, s.Selected!.Value, "angle", Assembled.Deg(-75)));
        var shown = Shown.For(s)!;
        Assert.Equal([Base.Id.Value, Lid.Id.Value], shown.Items.Select(i => i.Id));
        Assert.Equal([Third.Id.Value + Shown.ContextSuffix], shown.Context.Select(i => i.Id));
        // Its marks are drawn at the size of its handles, and are none of what is shown (JointViewTests has them in the view).
        Assert.NotEmpty(Guides.Joint(s, s.Selected!.Value)!.Marks);
        Assert.Null(Guides.Mark(s, s.Selected!.Value, shown.Shape));
    }

    [Fact]
    public async Task The_part_that_stays_still_never_moves_what_is_held_to_the_other_comes_with_it()
    {
        // The lid is held to the third, which was fixed; then the base, which stays still, is picked before the lid.
        var s = await Again(Commands.AddJoint(await Picked(await Start(), Lid, Down, Third, Up), Assembled.Registry, Joints.Rigid));
        s = await Again(Commands.AddJoint(await Picked(s, Base, Hole, Lid, Hole), Assembled.Registry, Joints.Revolute));
        Assert.EndsWith("lid moves, as base is the part that stays still. third, which lid is held to, comes with it, and is placed by joints from now on too.", s.Told!.Said);
        Assert.Equal("", Choice(s.Graph[Base.Id], "placed-by"));
        Assert.Equal("joints", Choice(s.Graph[Third.Id], "placed-by"));
        Assert.IsType<AssemblyValue>(s.ResultOf(Box.Id));
        Assert.Equal((0.0, 0.0), (At(s, Base).Place.Frame.Origin.X, At(s, Base).Place.Frame.Origin.Y));
        // The lid went to the base's hole, and the third is under it as it was.
        Assert.Equal((0.0, 0.0), (Math.Round(At(s, Lid).Place.Frame.Origin.X, 9), Math.Round(At(s, Lid).Place.Frame.Origin.Y, 9)));
        Assert.Equal(-10, At(s, Third).Place.Frame.Origin.Z - At(s, Lid).Place.Frame.Origin.Z, 9);
    }

    [Fact]
    public async Task A_second_hinge_on_one_lid_is_refused_saying_one_is_enough()
    {
        var s = await Again(Commands.AddJoint(await Picked(await Start(), Lid, Hole, Base, Hole), Assembled.Registry, Joints.Revolute));
        var refused = Commands.AddJoint(await Picked(s, Lid, Hole, Base, Hole), Assembled.Registry, Joints.Revolute).Refusal;
        Assert.Contains("lid and base are joined already, by hinge. One joint is enough to hold a part, even where there are two hinges on one line", refused);
    }

    [Fact]
    public async Task A_part_its_own_Angle_turned_over_is_said_to_be_turned_back_and_where_they_are_keeps_it()
    {
        var over = Assembled.N(Flow.Part, [("shape", Assembled.Ref(Bored)), Assembled.At(0, 0, 40), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", Assembled.Deg(180))]).WithName("lid");
        var start = await Assembled.Evaluated(Graph.Of(Plate, Drill, Bored, Assembled.Assembly("box", Base, over)));
        var picked = await Picked(start, over, Hole, Base, Hole);
        var met = Commands.AddJoint(picked, Assembled.Registry, Joints.Revolute);
        Assert.Contains("Joining turned it 180° from how its own Angle had it", met.Told!.Said);
        Assert.Contains("\"where they are\"", met.Told!.Said);
        Assert.Equal(1, At(await Again(met), over).Place.Frame.ZDirection.Z, 9);
        var kept = Commands.AddJoint(picked, Assembled.Registry, Joints.Revolute, asTheySit: true);
        Assert.DoesNotContain("turned", kept.Told!.Said);
        Assert.Equal(-1, At(await Again(kept), over).Place.Frame.ZDirection.Z, 9);
        // Nothing is said of a part never turned.
        Assert.DoesNotContain("turned", Commands.AddJoint(await Picked(await Start(), Lid, Hole, Base, Hole), Assembled.Registry, Joints.Revolute).Told!.Said);
    }

    [Fact]
    public async Task A_copy_of_a_part_that_joints_place_is_placed_by_itself_and_it_is_said()
    {
        var s = await Again(Commands.AddJoint(await Picked(await Start(), Lid, Hole, Base, Hole), Assembled.Registry, Joints.Revolute));
        s = Commands.Duplicate(s, Assembled.Registry, Lid.Id);
        Assert.Contains("No joint holds it yet, so it is placed by its own Offset and Angle.", s.Told!.Said);
        s = await Again(s);
        Assert.IsType<AssemblyValue>(s.ResultOf(Box.Id));
        Assert.Equal(100, At(s, s.SelectedNode!).Place.Frame.Origin.X, 9);
    }

    [Fact]
    public async Task A_kind_or_a_place_from_elsewhere_isnt_said_as_if_it_were_known()
    {
        var s = await Again(Commands.AddJoint(await Picked(await Start(), Lid, Hole, Base, Hole), Assembled.Registry, Joints.Revolute));
        var how = Assembled.N("value.choice").WithName("how");
        var graph = s.Graph with { Nodes = s.Graph.Nodes.Insert(0, how) };
        var joint = graph[s.Selected!.Value].WithArgument("type", Assembled.Ref(how));
        var lid = graph[Lid.Id].WithArgument("placed-by", Assembled.Ref(how));
        graph = graph.Replace(joint).Replace(lid);
        Assert.StartsWith("Joint: kind as how says, lid to base", NodeText.Describe(graph, Assembled.Registry, joint));
        Assert.EndsWith("placed as how says", NodeText.Describe(graph, Assembled.Registry, lid));
    }

    // Shift+clicked in the view, and joined from the panel's own actions and the palette's command.
    [AvaloniaFact]
    public async Task The_picks_panel_and_the_palette_make_one()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            await view.OpenExampleAsync(Graph.Of(Plate, Drill, Bored, Box), "Example");
            await Settle(view);
            view.Store.Dispatch(s => Commands.Select(s, Box.Id));
            await Settle(view);
            view.Model.Session.Resize(1000, 800, 1);
            view.Model.Session.FitAll(animate: false);

            // Seen from above: the top of each part, away from its hole.
            Click(view, new Point3D(120, 8, 10), Viewer.Modifiers.Shift);
            Click(view, new Point3D(20, 8, 10), Viewer.Modifiers.Shift);
            Assert.Equal([Lid.Id.Value, Base.Id.Value], view.Store.State.Picked.Select(p => p.Item));
            Assert.Equal(Box.Id, view.Store.State.Selected); // the picks are on the assembly, which stays what is shown
            var fix = PickActions.ForJoint(view.Store, Commands.ReadJoint(view.Store.State).Picks!);
            Assert.Equal("Fix lid to base", fix[0].Label); // two flat faces are fixed first
            Assert.Equal("rigid", Choice(Commands.AddNode(view.Store.State, view.Store.Registry, Flow.Joint).SelectedNode!, "type"));

            // Two round holes offer a hinge first.
            view.Store.Dispatch(s => s with { Picked = new PickList([On(s, Lid, Hole), On(s, Base, Hole)]) });
            var actions = PickActions.ForJoint(view.Store, Commands.ReadJoint(view.Store.State).Picks!);
            Assert.Equal("Hinge lid to base", actions[0].Label);
            Assert.All(actions, a => Assert.Null(a.Unavailable));
            actions[0].Invoke(_ => { });
            Assert.Equal("revolute", Choice(view.Store.State.SelectedNode!, "type"));
            await Settle(view);
            Assert.Equal(0, At(view.Store.State, Lid).Place.Frame.Origin.X, 9);

            // A plain click there still selects the part, as it did.
            view.Store.Dispatch(s => Commands.Select(s, Box.Id));
            await Settle(view);
            view.Model.Session.FitAll(animate: false);
            Click(view, new Point3D(20, 108, 10), Viewer.Modifiers.None);
            Assert.Equal(Third.Id, view.Store.State.Selected);
        }
        finally
        {
            window.Close();
        }
    }

    private static void Click(MainView view, Point3D point, Viewer.Modifiers modifiers)
    {
        var session = view.Model.Session;
        var at = session.Camera.Project(new System.Numerics.Vector3((float)point.X, (float)point.Y, (float)point.Z), session.Width, session.Height)!.Value;
        session.PointerMove(at.X, at.Y, modifiers);
        session.PointerDown(at.X, at.Y, Viewer.PointerButton.Left, modifiers);
        session.PointerUp(at.X, at.Y, Viewer.PointerButton.Left, modifiers);
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60 * Machine.Slower);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            Assert.True(DateTime.UtcNow < deadline, "The app didn't settle.");
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !view.Model.HandlePreview.IsCompleted);
    }

    [Fact]
    public async Task Picks_that_make_no_joint_say_why()
    {
        var s = await Start();
        Assert.Equal((null, null), Commands.ReadJoint(s));
        var three = s with { Picked = new PickList([On(s, Lid, Hole), On(s, Base, Hole), On(s, Third, Hole)]) };
        Assert.Contains("3 things are picked", Commands.ReadJoint(three).Problem);
        Assert.Contains("Shift+click", Commands.AddJoint(s, Assembled.Registry, Joints.Rigid).Refusal);
        // With nothing picked, the palette's joint goes in the assembly, and asks.
        var empty = await Again(Commands.AddNode(s, Assembled.Registry, Flow.Joint));
        Assert.Equal("swarf.missing-argument", Assert.IsType<ErrorValue>(empty.ResultOf(empty.Selected!.Value)).Code);
        Assert.Contains("a joint is between two parts of an assembly", Commands.AddNode(Commands.Select(s, Plate.Id), Assembled.Registry, Flow.Joint).Refusal);
    }
}
