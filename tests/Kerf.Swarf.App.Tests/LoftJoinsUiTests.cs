using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a loft did, in the inspector, and its joins in the view (step 12d of docs/kerf-features.md): for the selected loft alone, on
/// its own shape, in both themes; and gone wherever the lines would be of another shape than the one drawn.
/// </summary>
public sealed class LoftJoinsUiTests
{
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
        // A loft's report lands after its solid, worked out off this thread.
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || Words(view).Contains("working…"));
    }

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Choice(string c) => new(new ChoiceValue(c));

    private static Argument Ref(Node node) => new NodeReference(node.Id);

    private static Node Of(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static Node At(Node sketch, double height) => Of("sketch.place", ("sketch", Ref(sketch)),
        ("plane", new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", Mm(height))))));

    // Squares 20 mm, 30 mm and 20 mm across, at 0, 15 and 40 mm; then the loft moved 100 mm along X.
    private static async Task<(Window Window, MainView View, Node Loft, Node Moved)> Open(int corners = 4)
    {
        string Corner(double across, int k)
        {
            var (sin, cos) = Math.SinCos(2 * Math.PI * (k % corners) / corners);
            return FormattableString.Invariant($"({across / 2 * cos:0.######}, {across / 2 * sin:0.######})");
        }

        Node Shape(double across) => Core.Sketching.SketchNodes.Create(corners == 4 ? Core.Sketching.Starters.Rectangle(across, across)
            : string.Join('\n', Enumerable.Range(0, corners).Select(k => $"line l{k} {Corner(across, k)} {Corner(across, k + 1)}")));
        var (small, big) = (Shape(20), Shape(30));
        var list = Of("value.list").WithBlocks(Block.Of("items", At(small, 0), At(big, 15), At(small, 40)));
        var loft = Of("op.loft", ("sections", Ref(list)), ("result", Choice("new"))) with { Name = "vase" };
        var moved = Of("op.move", ("shape", Ref(loft)), ("by", Core.Operations.Literals.Vector(100, 0, 0)));
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(s => s with { Graph = new Graph([small, big, list, loft, moved]) });
        await Settle(view);
        return (window, view, loft, moved);
    }

    private static async Task<JoinLines?> Select(MainView view, NodeId? node)
    {
        view.Store.Dispatch(s => Commands.Select(s, node));
        await Settle(view);
        return view.Model.Session.Joins;
    }

    private static List<string> Words(MainView view) => [.. view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")];

    [AvaloniaFact]
    public async Task The_selected_loft_shows_its_joins_and_no_other_step_does()
    {
        var (window, view, loft, moved) = await Open();
        var joins = await Select(view, loft.Id);
        Assert.NotNull(joins);
        Assert.Equal(12, joins.Points.Count); // four lines, each through three sections
        foreach (var (x, z) in new[] { (10f, 0f), (15f, 15f), (10f, 40f) })
        {
            Assert.Contains(joins.Points, p => Vector3.Distance(p, new Vector3(x, x, z)) < 1e-4f);
        }

        Assert.Contains(view.Model.Session.Legend, l => l.Text == "Which point of each section is joined to which of the next");
        var words = Words(view);
        Assert.Contains("Bulge", words);
        Assert.Contains("none", words); // its twist
        Assert.Contains(words, w => w.StartsWith("leaves the first section at up to about ", StringComparison.Ordinal));

        // Moved, the solid is elsewhere: the loft's lines aren't drawn beside it.
        Assert.Null(await Select(view, moved.Id));
        Assert.DoesNotContain(view.Model.Session.Legend, l => l.Text.Contains("joined", StringComparison.Ordinal));
        Assert.DoesNotContain("Bulge", Words(view));
        Assert.Null(await Select(view, null));
        Assert.NotNull(await Select(view, loft.Id));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_loft_that_is_off_failed_or_still_being_worked_out_shows_none()
    {
        var (window, view, loft, _) = await Open();
        Assert.NotNull(await Select(view, loft.Id));
        view.Store.Dispatch(s => s with { Graph = s.Graph.Replace(s.Graph.Find(loft.Id)!.Node with { Suppressed = true }) });
        await Settle(view);
        Assert.Null(view.Model.Session.Joins);

        view.Store.Dispatch(s => s with { Graph = s.Graph.Replace(loft.WithArgument("ends", Choice("ring")).WithArgument("between", Choice("no-bulge"))) });
        await Settle(view);
        Assert.IsType<ErrorValue>(view.Store.State.ResultOf(loft.Id));
        Assert.Null(view.Model.Session.Joins);

        view.Store.Dispatch(s => s with { Graph = s.Graph.Replace(loft.WithArgument("between", Choice("straight"))) });
        await Settle(view);
        Assert.Equal(12, view.Model.Session.Joins!.Points.Count); // four lines still, each through all three
        window.Close();
    }

    [AvaloniaFact]
    public async Task Each_theme_has_its_own_colour_and_too_many_lines_are_said_not_drawn()
    {
        try
        {
            var (window, view, loft, _) = await Open();
            Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
            var light = (await Select(view, loft.Id))!.Colour;
            Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
            await Settle(view);
            Assert.NotEqual(light, view.Model.Session.Joins!.Colour);
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                Application.Current!.RequestedThemeVariant = theme;
                await Settle(view);
                view.GetVisualDescendants().OfType<TextBlock>().First(b => b.Text == "At the end").BringIntoView();
                await Settle(view);
                using var frame = window.CaptureRenderedFrame()!;
                frame.Save(Path.Combine(folder, $"loft-figures-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            window.Close();
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }

        var (many, crowded, cog, _) = await Open(ModelView.MostJoins + 1);
        Assert.Null(await Select(crowded, cog.Id));
        Assert.Contains(crowded.Model.Session.Legend, l => l.Text == $"The {ModelView.MostJoins + 1} lines its sections are joined along are too many to draw");
        many.Close();
    }

    // ----- What the review of 23 December 2026 asked for

    private static Node Sketched(double across) => Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(across, across));

    private static Node List(params Node[] items) => Of("value.list").WithBlocks(Block.Of("items", items));

    private static Node Lofted(Node list, params (string, Argument)[] more) => Of("op.loft", [("sections", Ref(list)), ("result", Choice("new")), .. more]);

    private static async Task<(Window Window, MainView View)> Opened(Graph graph, Core.Evaluation.Evaluator? evaluator = null, TimeSpan? wait = null)
    {
        var view = new MainView((wait is { } within ? new AppStore(OnUi.Post(), evaluator: evaluator) { OneThreadsWait = within } : new AppStore(OnUi.Post(), evaluator: evaluator)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(s => s with { Graph = graph });
        await Settle(view);
        return (window, view);
    }

    // Every place drawn lies on an edge of the shape drawn, where it is drawn.
    private static void OnItsShape(MainView view, NodeId node, Vector3 by)
    {
        var shape = State.Shown.ShapeOf(view.Store.State.ResultOf(node))!;
        Assert.All(view.Model.Session.Joins!.Points, p => Assert.True(
            shape.Edges().Min(e => ((Kerf.Topology.Shape)e).DistanceTo(new Kerf.Geometry.Point3D(p.X - by.X, p.Y - by.Y, p.Z - by.Z))) < 1e-3, $"{p}, moved {by}"));
    }

    [AvaloniaFact]
    public async Task In_an_exploded_view_the_joins_go_with_their_body_and_hidden_they_go()
    {
        var (a, b) = (Sketched(20), Sketched(30));
        var (low, high) = (List(At(a, 0), At(b, 20)), List(At(b, 50), At(a, 70)));
        var (one, two) = (Lofted(low), Lofted(high));
        var both = List(one, two);
        var (window, view) = await Opened(new Graph([a, b, low, high, both]));
        view.Store.Dispatch(s => Commands.Focus(Commands.Select(s, two.Id), both.Id));
        await Settle(view);
        foreach (var apart in new[] { 0f, 0.4f, 1f })
        {
            view.Store.Dispatch(s => Commands.View(s, v => v with { Exploded = apart > 0 ? (both.Id, apart) : null }));
            await Settle(view);
            if (view.Model.Session.Joins is not null) // drawn or not, never beside its body
            {
                OnItsShape(view, two.Id, view.Model.Session.Scene.OffsetOf(two.Id.Value));
            }
        }

        view.Store.Dispatch(s => Commands.View(s, v => v with { Exploded = null }));
        Assert.NotNull(await Select(view, one.Id));
        OnItsShape(view, one.Id, view.Model.Session.Scene.OffsetOf(one.Id.Value));

        // Its body hidden, its lines would hang in the air.
        var body = Assert.Single(Bodies.Of(view.Store.State, Shown.For(view.Store.State)).Bodies);
        view.Store.Dispatch(s => Commands.View(s, v => v with { HiddenBodies = [body.Key] }));
        await Settle(view);
        Assert.Null(view.Model.Session.Joins);
        Assert.Contains("Bulge", Words(view)); // what it did is as true as ever
        view.Store.Dispatch(s => Commands.View(s, v => v with { HiddenBodies = [] }));
        await Settle(view);
        Assert.NotNull(view.Model.Session.Joins);
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_a_loop_and_from_a_function_the_joins_are_the_shown_passes_and_the_calls_own()
    {
        var (a, b, box) = (Sketched(20), Sketched(30), Of("part.box", ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))));
        var loop = Of("flow.repeat", ("count", new Literal(new NumberValue(3, Dimension.None))), ("from", Ref(box)));
        var list = List(At(a, 0), At(b, 20));
        var moved = Of("op.move", ("shape", Ref(loop)), ("by", Core.Operations.Literals.Vector(60, 0, 0)));
        var loft = Of("op.loft", ("sections", Ref(list)), ("result", Choice("join")), ("target", Ref(moved)));
        loop = loop.WithBlocks(Block.Of("body", list, moved, loft));
        var (window, view) = await Opened(new Graph([a, b, box, loop]));
        Assert.NotNull(await Select(view, loft.Id));
        OnItsShape(view, loft.Id, default);
        view.Store.Dispatch(s => Commands.ShowPass(s, loop.Id, -2));
        await Settle(view);
        Assert.Equal(8, view.Model.Session.Joins!.Points.Count);
        OnItsShape(view, loft.Id, default);
        window.Close();

        var (small, big) = (Sketched(20), Sketched(30));
        var tall = Of("sketch.place", ("sketch", Ref(big)), ("plane", new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", new Input("tall"))))));
        var through = List(At(small, 0), tall);
        var cup = new Function("fn.cup", "Cup", [new FunctionInput("tall", ValueKind.Number, Dimension.Length)], [small, big, through, Lofted(through)]);
        var (low, high) = (Of("fn.cup", ("tall", Mm(20))), Of("fn.cup", ("tall", Mm(55))));
        (window, view) = await Opened(Graph.Of(low, high) with { Functions = [cup] });
        foreach (var (call, top) in new[] { (low, 20f), (high, 55f) })
        {
            Assert.Equal(top, (await Select(view, call.Id))!.Points.Max(p => p.Z), 1e-3f);
            Assert.Contains("Bulge", Words(view));
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task In_inches_a_rails_nearness_isnt_said_as_nought()
    {
        var square = Sketched(20);
        var list = List(At(square, 0), At(square, 30));
        var rail = Of("curve.spline", ("points", new ArgumentList([Core.Operations.Literals.Vector(10, 10, 0), Core.Operations.Literals.Vector(16, 16, 15), Core.Operations.Literals.Vector(10, 10, 30)])));
        var rails = List(rail);
        var loft = Lofted(list, ("follow", Choice("rails")), ("rails", Ref(rails)));
        var (window, view) = await Opened(new Graph([square, list, rails, loft]));
        view.Store.Dispatch(s => Commands.SetLengthUnit(s, NumberUnit.Inch));
        await Select(view, loft.Id);
        Assert.Contains("its sides run along the rail, within less than 0.000001 in, as measured", Words(view));
        Assert.Contains(Words(view), w => w.StartsWith("about 0.33", StringComparison.Ordinal) && w.Contains(" in past its sections", StringComparison.Ordinal)); // 8.49 mm
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_big_lofts_report_is_never_waited_for_and_what_lands_late_changes_nothing()
    {
        // Ninety corners through twelve sections: 9 s on this thread, once.
        var (even, odd) = (Cog(100), Cog(112));
        var list = List([.. Enumerable.Range(0, 12).Select(k => At(k % 2 == 0 ? even : odd, 20 * k))]);
        var loft = Lofted(list);
        var box = Of("part.box", ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5)));
        var (window, view) = await Opened(new Graph([even, odd, list, loft, box]));
        await Select(view, box.Id);
        var report = Assert.IsType<PartValue>(view.Store.State.ResultOf(loft.Id)).Loft!;
        Assert.False(report.Ready); // nobody has asked

        // Chosen, and left again at once: what lands is of nothing shown.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        view.Store.Dispatch(s => Commands.Select(s, loft.Id));
        Dispatcher.UIThread.RunJobs();
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3) * Machine.Slower, $"the window stood still for {clock.Elapsed}"); // about 0.1 s
        Assert.False(report.Ready && view.Model.Session.Joins is null, "it was worked out here");
        view.Store.Dispatch(s => Commands.Select(s, box.Id));
        var deadline = DateTime.UtcNow.AddSeconds(60 * Machine.Slower);
        while (!report.Ready)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "it never landed");
        }

        await Settle(view);
        Assert.Null(view.Model.Session.Joins);
        Assert.DoesNotContain("Bulge", Words(view));

        Assert.Equal(90 * 12, (await Select(view, loft.Id))!.Points.Count);
        Assert.Contains("Bulge", Words(view));
        window.Close();

        static Node Cog(double across) => Core.Sketching.SketchNodes.Create(string.Join('\n', Enumerable.Range(0, 90).Select(k => $"line l{k} {Corner(across, k)} {Corner(across, k + 1)}")));
        static string Corner(double across, int k)
        {
            var (sin, cos) = Math.SinCos(2 * Math.PI * (k % 90) / 90);
            return FormattableString.Invariant($"({across / 2 * cos:0.######}, {across / 2 * sin:0.######})");
        }
    }

    [AvaloniaFact]
    public async Task Until_it_lands_it_is_said_to_be_working()
    {
        var (window, view, loft, _) = await Open();
        var report = Assert.IsType<PartValue>(view.Store.State.ResultOf(loft.Id)).Loft!;
        Assert.Equal(LoftReading.Working, view.Store.Read(report));
        view.Store.Dispatch(s => Commands.Select(s, loft.Id));
        // Landed or not by now, the state hears of it only on this thread: until then it is one or the other, whole.
        Assert.True(Words(view).Contains("working…") || Words(view).Contains("Bulge"));
        await Settle(view);
        Assert.Contains("Bulge", Words(view));
        Assert.Equal(LoftReading.Ready, view.Store.Read(report));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_one_thread_a_loft_is_given_up_once_its_time_is_up_and_said_to_be_too_big(bool time)
    {
        var evaluator = new Core.Evaluation.Evaluator(scheduler: Core.Evaluation.Evaluator.OneThread);
        var (a, b) = (Sketched(20), Sketched(30));
        var list = List(At(a, 0), At(b, 20));
        var loft = Lofted(list);
        // Four sides, given no time at all or plenty: it is the time that decides, never how many there are.
        var (window, view) = await Opened(new Graph([a, b, list, loft]), evaluator, time ? TimeSpan.FromMinutes(1) : TimeSpan.Zero);
        Assert.Equal(time, await Select(view, loft.Id) is not null);
        Assert.Equal(time, Words(view).Contains("Bulge"));
        Assert.Equal(!time, Words(view).Contains("this loft is too big to work out in the browser: the desktop app says it"));
        Assert.Equal(!time, view.Model.Session.Legend.Any(l => l.Text.StartsWith("This loft is too big to work out here", StringComparison.Ordinal)));
        window.Close();
    }
}
