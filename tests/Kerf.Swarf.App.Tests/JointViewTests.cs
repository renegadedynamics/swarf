using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>A joint in the view (C35): its axis, its nought, its value and its limits are drawn there, not only said to be, and its handles stop at its limits.</summary>
public sealed class JointViewTests
{
    private static readonly Node Plate = Assembled.Box("plate", 60, 30, 10);
    private static readonly Node Drill = Assembled.N("part.cylinder", ("diameter", Assembled.Mm(8)), ("height", Assembled.Mm(50)), ("align", new Literal(new ChoiceValue("centre")))).WithName("drill");
    private static readonly Node Bored = Assembled.N("op.cut", ("target", Assembled.Ref(Plate)), ("tool", Assembled.Ref(Drill))).WithName("bored");
    private static readonly Node Base = Assembled.Part("base", Bored), Lid = Assembled.Part("lid", Bored, Assembled.At(100, 0, 0));
    private static readonly Node Swing = Assembled.N("value.number", ("kind", new Literal(new ChoiceValue("angle"))), ("value", Assembled.Deg(20))).WithName("swing");
    private static readonly Node Box = Assembled.Assembly("box", Base, Lid);

    private static ElementRef Hole(AppState s, Node part) =>
        new(part.Id.Value, ElementKind.Face, ((PartValue)((PlacedValue)s.ResultOf(part.Id)!).Shape).Part.Faces().Select((f, i) => (f, i)).First(x => x.f.GeometryKind == GeometryKind.Cylinder).i);

    // The lid's hole joined to the base's, by a joint of a kind with these inputs, selected; and the whole in view.
    private static async Task<(Window Window, MainView View, NodeId Joint)> Joined(string type, params (string, Argument)[] inputs)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        await view.OpenExampleAsync(Graph.Of(Plate, Drill, Bored, Swing, Box), "Example");
        await Settle(view);
        view.Store.Dispatch(s => Commands.AddJoint(s with { Picked = new PickList([Hole(s, Lid), Hole(s, Base)]) }, view.Store.Registry, type));
        var joint = view.Store.State.Selected!.Value;
        foreach (var (input, argument) in inputs)
        {
            view.Store.Dispatch(s => Commands.SetArgument(s, joint, input, argument, view.Store.Registry));
        }

        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        await Settle(view);
        return (window, view, joint);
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

    private static string[] Drawn(MainView view, NodeId joint) =>
        [.. view.Model.Session.Scene.Items.Select(i => i.Id).Where(i => i.StartsWith(joint.Value + "/", StringComparison.Ordinal)).Select(i => i[(joint.Value.Length + 1)..]).Order()];

    private static string[] Notes(MainView view) => [.. view.Model.Session.Notes.Select(n => n.Text)];

    private static double Figure(MainView view, NodeId joint, string input) => ((NumberValue)((Literal)view.Store.State.Graph[joint].Arguments[input]).Value).Number;

    [AvaloniaTheory]
    [InlineData("revolute", "angle", new[] { "0°", "axis", "least -30°", "most 90°" })]
    [InlineData("slider", "along", new[] { "0 mm", "least -30 mm", "most 90 mm" })]
    public async Task Its_axis_its_nought_its_value_and_its_limits_are_in_the_view(string type, string input, string[] said)
    {
        Argument Of(double x) => input == "angle" ? Assembled.Deg(x) : Assembled.Mm(x);
        var (window, view, joint) = await Joined(type, (input, Of(40)), (input + "-least", Of(-30)), (input + "-most", Of(90)));
        Assert.Equal(["guide-axis", "guide-limit", "guide-value", "guide-zero"], Drawn(view, joint));
        Assert.All(said.Append("+"), t => Assert.Contains(t, Notes(view)));
        // Without limits, none are drawn; and with the lid selected, nothing of the joint is.
        view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(s, joint, input + "-least", null, view.Store.Registry), joint, input + "-most", null, view.Store.Registry));
        await Settle(view);
        Assert.Equal(["guide-axis", "guide-value", "guide-zero"], Drawn(view, joint));
        view.Store.Dispatch(s => Commands.Select(s, Lid.Id));
        await Settle(view);
        Assert.Empty(Drawn(view, joint));
        Assert.DoesNotContain("+", Notes(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_balls_marks_say_how_far_it_may_tilt_and_a_ring_seen_edge_on_is_said()
    {
        var (window, view, joint) = await Joined("ball", ("turn-x", Assembled.Deg(35)), ("turn-y", Assembled.Deg(20)), ("turn-z", Assembled.Deg(35)), ("tilt-most", Assembled.Deg(45)));
        Assert.Equal(["guide-axis", "guide-limit", "guide-value", "guide-zero"], Drawn(view, joint));
        Assert.Contains("tilt at most 45°", Notes(view));
        var session = view.Model.Session;
        foreach (var (handle, name) in view.Model.NodeHandles.Zip(["Turn X 35°", "Turn Y 20°", "Turn Z 35°"]))
        {
            // Either its ring can be pressed, and says which it is, or a label says it is there and why it can't.
            var grip = session.Grips.Single(g => g.Id == handle.Id);
            Assert.True(session.GripLegible(grip) ? grip.Label == name : Notes(view).Contains(name + ", edge on"), $"{name}: {grip.Label}; {string.Join(" | ", Notes(view))}");
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task A_value_worked_out_has_no_handle_and_its_label_says_it()
    {
        var (window, view, _) = await Joined("revolute", ("angle", new Call("math.multiply", 1, Node.Args(("a", Assembled.Ref(Swing)), ("b", new Literal(new NumberValue(2, Dimension.None)))))));
        Assert.DoesNotContain(view.Model.NodeHandles, h => h.Unavailable is null);
        Assert.Contains("40°", Notes(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_size_said_is_the_parts_and_none_of_the_marks()
    {
        var (window, view, _) = await Joined("slider", ("along", Assembled.Mm(0)), ("along-most", Assembled.Mm(500)));
        // The view is fitted with its limits in it, 500 mm up; the size is of the two plates, one in the other's place.
        Assert.True(view.Model.Session.Scene.Bounds.Max.Z > 500);
        Assert.Contains("60 × 30 × 10 mm", view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ViewStatus").Text);
        window.Close();
    }

    // Dragged well past, in one jump as a quick mouse has it: the limit, not an error; and the handle is still there.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_drag_past_a_limit_gives_the_limit_and_keeps_the_handle(bool exact)
    {
        var (window, view, joint) = await Joined("slider", ("along", Assembled.Mm(20)), ("along-least", Assembled.Mm(-5)), ("along-most", Assembled.Mm(40)));
        var session = view.Model.Session;
        (double X, double Y) At(double z) => session.Camera.Project(new System.Numerics.Vector3(0, 0, (float)z), session.Width, session.Height) is { } p ? (p.X, p.Y) : default;
        foreach (var (by, limit) in new[] { (400.0, 40.0), (-400.0, -5.0) })
        {
            var grip = Assert.Single(session.Grips);
            var handle = Assert.Single(view.Model.NodeHandles);
            var tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
            var (up, foot) = (At(100), At(0));
            var way = Math.Sign(up.Y - foot.Y);
            var press = Enumerable.Range(1, 60).Select(k => (tip.X, Y: tip.Y + way * k)).First(p => session.GripAt(p.X, p.Y) == handle.Id);
            session.PointerDown(press.X, press.Y, PointerButton.Left);
            session.PointerMove(press.X, press.Y + Math.Sign(by) * way * 300, exact ? Modifiers.Alt : Modifiers.None);
            await Settle(view);
            Assert.IsNotType<ErrorValue>(view.Store.State.ResultOf(joint));
            session.PointerUp(press.X, press.Y + Math.Sign(by) * way * 300, PointerButton.Left, exact ? Modifiers.Alt : Modifiers.None);
            await Settle(view);
            Assert.Equal(limit, Figure(view, joint, "along"));
            Assert.IsType<JointValue>(view.Store.State.ResultOf(joint));
            Assert.Single(view.Model.NodeHandles);
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task An_arrow_key_stops_at_a_limit_and_a_figure_typed_past_it_is_the_error_which_isnt_laid_on_Kerf()
    {
        var (window, view, joint) = await Joined("slider", ("along", Assembled.Mm(38.5)), ("along-most", Assembled.Mm(40)));
        var session = view.Model.Session;
        var grip = Assert.Single(session.Grips);
        var tip = session.Camera.Project(grip.Tip, session.Width, session.Height)!.Value;
        var press = Enumerable.Range(-60, 121).Select(k => (tip.X, Y: tip.Y + k)).First(p => session.GripAt(p.X, p.Y) == grip.Id);
        session.PointerDown(press.X, press.Y, PointerButton.Left);
        session.PointerUp(press.X, press.Y, PointerButton.Left, Modifiers.None);
        await Settle(view);
        Assert.NotNull(view.Model.ActiveHandle);
        for (var i = 0; i < 4; i++)
        {
            window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.None, null);
            await Settle(view);
        }

        Assert.Equal(40, Figure(view, joint, "along"));
        Assert.Single(view.Model.NodeHandles);

        view.Store.Dispatch(s => Commands.SetArgument(s, joint, "along", Assembled.Mm(41), view.Store.Registry));
        await Settle(view);
        Assert.Equal(Joints.PastLimit, Assert.IsType<ErrorValue>(view.Store.State.ResultOf(joint)).Code);
        Assert.Equal("Nothing is marked, as this isn't at one place", Assert.Single(session.Legend).Text);
        window.Close();
    }
}
