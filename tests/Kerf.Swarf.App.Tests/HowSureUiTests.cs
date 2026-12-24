using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// "How sure?" in the app (step 28): the same few quiet words whatever the answer, nothing worked out until it is asked, the close check off the UI
/// thread and stoppable, and an export that asks what to do where the model can't be proved.
/// </summary>
public sealed class HowSureUiTests
{
    private static (Window Window, MainView View, FakeFiles Files) Open()
    {
        var files = new FakeFiles();
        var view = new MainView(new AppStore(OnUi.Post()), files);
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1280, Height = 900, Content = view };
        window.Show();
        return (window, view, files);
    }

    private static Node Made(string op, string name, params (string, Argument)[] arguments) =>
        Node.Create(op, Registry.Default.Find(op)!.Version, arguments).WithName(name);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // plate, a box; drilled, a hole cut through it.
    private static Graph Drilled()
    {
        var plate = Made("part.box", "plate", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5)));
        var drill = Made("part.cylinder", "drill", ("diameter", Mm(6)), ("height", Mm(30)));
        return Graph.Of(plate, drill, Made("op.cut", "drilled", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(drill.Id))));
    }

    private static async Task<Node> Show(Window window, MainView view, string name)
    {
        view.Store.Dispatch(_ => Commands.Opened(Drilled(), "drilled.swarf"));
        await FocusKeysUiTests.Settle(window, view);
        var node = view.Store.State.Graph.Nodes.Single(n => n.Name == name);
        view.Store.Dispatch(s => Commands.Select(s, node.Id));
        await FocusKeysUiTests.Settle(window, view);
        return node;
    }

    private static T Find<T>(Visual root, string name) where T : Control => FocusKeysUiTests.Find<T>(root, name);

    private static bool Showing(Visual root, string name) => root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    private static async Task Click(Window window, MainView view, string name)
    {
        Find<Button>(view, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await FocusKeysUiTests.Settle(window, view);
    }

    private static async Task Until(Window window, MainView view, Func<bool> done, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30 * Machine.Slower);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < deadline, $"Waited too long for {what}.");
            await FocusKeysUiTests.Settle(window, view);
        }
    }

    [AvaloniaFact]
    public async Task The_inspector_only_asks_until_it_is_opened_and_then_checks_closely_when_told_to()
    {
        var (window, view, _) = Open();
        var node = await Show(window, view, "drilled");
        var ask = Find<Button>(view, "Property.howSure");
        Assert.Equal(Sure.Question, Assert.IsType<TextBlock>(ask.Content).Text);
        Assert.False(Showing(view, "Property.howSure.said")); // no class beside the figure: it asks nothing of the maker
        Assert.All(Sure.Shapes(view.Store.State.ResultOf(node.Id)), s => Assert.Null(CloseChecks.Found(s))); // and nothing worked out

        await Click(window, view, "Property.howSure");
        Assert.StartsWith("Measured, not proved: Kerf measured the shape closely as it was made, in drilled,", Find<TextBlock>(view, "Property.howSure.said").Text, StringComparison.Ordinal);
        Assert.Equal(HowSure.AddedUp, Find<TextBlock>(view, "Property.howSure.more").Text);

        await Click(window, view, "Property.howSure.check");
        await Until(window, view, () => Find<TextBlock>(view, "Property.howSure.said").Text!.StartsWith("Proved:", StringComparison.Ordinal), "the close check");
        Assert.False(Showing(view, "Property.howSure.check")); // nothing more to ask of it

        // It stays open from node to node, and an exact shape offers no check.
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes.Single(n => n.Name == "plate").Id));
        await FocusKeysUiTests.Settle(window, view);
        Assert.StartsWith("Exact:", Find<TextBlock>(view, "Property.howSure.said").Text, StringComparison.Ordinal);
        Assert.False(Showing(view, "Property.howSure.check"));
        await Click(window, view, "Property.howSure");
        Assert.False(Showing(view, "Property.howSure.said"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task What_a_check_found_wrong_is_said_though_nobody_asked()
    {
        var (window, view, _) = Open();
        var node = await Show(window, view, "drilled");
        var shape = Assert.Single(Sure.Shapes(view.Store.State.ResultOf(node.Id)));
        CloseChecks.Keep(shape, new Checked(shape.Assurance,
            [Diagnostic.Warning(ModelingDiagnostics.AssuranceUnderstated, "Kerf's words.").WithValue("stated", 0.001).WithValue("found", 0.5)]));
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes.Single(n => n.Name == "plate").Id));
        await FocusKeysUiTests.Settle(window, view);
        Assert.False(Showing(view, "Property.howSure.wrong"));
        view.Store.Dispatch(s => Commands.Select(s, node.Id));
        await FocusKeysUiTests.Settle(window, view);
        Assert.Contains("0.5 mm from where it should be", Find<TextBlock>(view, "Property.howSure.wrong").Text, StringComparison.Ordinal);
        Assert.False(Showing(view, "Property.howSure.said"));
        window.Close();
    }

    private static async Task Measured(Window window, MainView view, Node node)
    {
        // The plate's two long upright faces: the distance between them.
        var part = ((PartValue)view.Store.State.ResultOf(node.Id)!).Part;
        int Facing(double y) => Enumerable.Range(0, part.Faces().Count).First(i => part.Faces()[i].NormalAt().Y * y > 0.99);
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { new(node.Id.Value, ElementKind.Face, Facing(1)), new(node.Id.Value, ElementKind.Face, Facing(-1)) }));
        await Until(window, view, () => view.Model.Measures.Current is { Pending: false }, "the measurement");
    }

    [AvaloniaFact]
    public async Task Measure_and_check_fit_ask_the_same_question_of_what_they_measured()
    {
        var (window, view, _) = Open();
        var node = await Show(window, view, "drilled");
        // The hole's wall and a long edge of the top: nothing but the nearest distance is between them.
        var part = ((PartValue)view.Store.State.ResultOf(node.Id)!).Part;
        var wall = Enumerable.Range(0, part.Faces().Count).First(i => Math.Abs(part.Faces()[i].Area - (Math.PI * 6 * 5)) < 1e-3);
        var edge = Enumerable.Range(0, part.Edges().Count).First(i => Math.Abs(part.Edges()[i].Length - 40) < 1e-6);
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { new(node.Id.Value, ElementKind.Face, wall), new(node.Id.Value, ElementKind.Edge, edge) }));
        await Until(window, view, () => view.Model.Measures.Current is { Pending: false }, "the measurement");
        await Click(window, view, "Measure.howSure");
        Assert.StartsWith("Measured, not proved:", Find<TextBlock>(view, "Measure.howSure.said").Text, StringComparison.Ordinal);
        Assert.Contains("The nearest distance is proved on this shape", Find<TextBlock>(view, "Measure.howSure.more").Text, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_export_with_proof_asks_first_and_writes_a_proved_file_with_a_note()
    {
        var (window, view, files) = Open();
        await Show(window, view, "drilled");
        Assert.Contains(view.PaletteCommands(), c => c.Title.StartsWith("Export with proof", StringComparison.Ordinal));
        view.ExportWithProof();
        await FocusKeysUiTests.Settle(window, view);
        Assert.Null(files.Exported);
        Find<RadioButton>(view, "ExportProof.Stl").IsChecked = true;
        await Click(window, view, "ExportProof.only");
        await Until(window, view, () => files.Exported is not null && FocusKeysUiTests.Banners(view).Contains("drilled.stl", StringComparison.Ordinal), "the export");
        Assert.Contains("Proved: Kerf has shown", FocusKeysUiTests.Banners(view), StringComparison.Ordinal);
        Assert.False(Showing(view, "ExportProof.only")); // the question is dealt with

        view.ExportWithProof();
        await FocusKeysUiTests.Settle(window, view);
        await Click(window, view, "ExportProof.cancel");
        Assert.False(Showing(view, "ExportProof.only"));
        window.Close();
    }

    // Pictures, in both themes, for looking at.
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var (window, view, _) = Open();
        window.Height = 1500; // the inspector whole, below what is measured
        try
        {
            var node = await Show(window, view, "drilled");
            Find<Button>(view, "Property.howSure").BringIntoView();
            await FocusKeysUiTests.Settle(window, view);
            Save(window, $"sure-closed-{theme}.png");
            await Click(window, view, "Property.howSure");
            Find<Button>(view, "Property.howSure.check").BringIntoView();
            await FocusKeysUiTests.Settle(window, view);
            Save(window, $"sure-open-{theme}.png");
            await Click(window, view, "Property.howSure.check");
            await Until(window, view, () => Find<TextBlock>(view, "Property.howSure.said").Text!.StartsWith("Proved:", StringComparison.Ordinal), "the close check");
            Save(window, $"sure-proved-{theme}.png");
            await Measured(window, view, node);
            await Click(window, view, "Measure.howSure");
            Save(window, $"sure-measure-{theme}.png");
            view.ExportWithProof();
            await FocusKeysUiTests.Settle(window, view);
            Save(window, $"sure-export-{theme}.png");
        }
        finally
        {
            window.Close();
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    private static void Save(Window window, string name)
    {
        window.UpdateLayout();
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(Path.Combine(folder, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
