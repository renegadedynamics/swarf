using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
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
        Assert.Equal(16, view.Model.Session.Joins!.Points.Count); // eight lines, each between two sections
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
}
