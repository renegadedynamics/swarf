using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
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
/// The print checks in the app: run from the palette or the view's menu, off the UI thread; the finding listed with its
/// figures, heard as a count, drawn on the model with the bed under it, and framed when chosen; out of date and off the
/// model after an edit; Put on the bed offered for one flat face picked, the checks following; the figures kept on the
/// machine.
/// </summary>
public sealed class PrintPanelUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1280, Height = 860, Content = view };
        window.Show();
        return (window, view);
    }

    private static Task Settle(Window window, MainView view) => FocusKeysUiTests.Settle(window, view);

    private static Node Made(MainView view, string op, params (string, Argument)[] arguments) => Node.Create(op, view.Store.Registry.Find(op)!.Version, arguments);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A block 20 × 20 × 10 with a shelf 10 × 20 × 2 at its top sticking out 10 mm: one overhang, 200 mm².
    private static Graph Ledge(MainView view)
    {
        var block = Made(view, "part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(10))).WithName("block");
        var shelf = Made(view, "part.box", ("length", Mm(10)), ("width", Mm(20)), ("height", Mm(2))).WithName("shelf");
        var moved = Made(view, "op.move", ("shape", new NodeReference(shelf.Id)), ("by", Literals.Vector(15, 0, 8))).WithName("out");
        var joined = Made(view, "op.join", ("target", new NodeReference(block.Id)), ("tool", new NodeReference(moved.Id))).WithName("ledge");
        return Graph.Of(block, shelf, moved, joined);
    }

    // Runs the checks as the palette does, and waits for them off the UI thread.
    private static async Task Run(Window window, MainView view)
    {
        var running = view.Model.Print.OpenAndRunAsync();
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!running.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "The print checks didn't finish.");
        }

        await running;
        await Settle(window, view);
    }

    [AvaloniaFact]
    public async Task The_checks_list_an_overhang_draw_it_with_the_bed_and_are_heard_as_a_count()
    {
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Ledge(view), "ledge.swarf"));
        await Settle(window, view);
        string? heard = null;
        view.Model.Print.Heard += said => heard = said;
        // From the palette, and the view's own menu, the same command.
        Assert.Contains(view.PaletteCommands(), c => c.Key == "Print checks: will it print?");
        Assert.Contains(MainView.ViewOwnMenu.SelectMany(g => g), k => k == "Print checks: will it print?");

        await Run(window, view);
        var print = view.Model.Print;
        Assert.True(print.IsVisible);
        var report = Assert.IsType<PrintReport>(print.Report);
        var overhang = Assert.Single(report.Warnings);
        Assert.Equal("swarf.print-overhang", overhang.Code);
        Assert.Equal(200, overhang.Region!.Area, 4);
        Assert.Equal("Print checks: 1 overhang.", heard);
        var row = FocusKeysUiTests.Find<Button>(view, "PrintFinding0");
        Assert.StartsWith("Warning: An overhang of 200 mm²", AutomationProperties.GetName(row));
        // On the model: the overhang's tint, on the ledge's item, and the bed's plane.
        var tints = view.Model.Session.Tints;
        Assert.Equal(2, tints.Count);
        Assert.True(tints[0].Triangles.Length >= 18);
        Assert.Null(tints[1].Item);

        // Chosen: drawn stronger.
        print.Choose(0);
        Assert.Equal(0.8f, view.Model.Session.Tints[0].Alpha);

        // An edit: out of date, and off the model, as it may no longer be true.
        var ledge = view.Store.State.Graph.Nodes[3];
        view.Store.Dispatch(s => Commands.Select(s, ledge.Id));
        view.Store.Dispatch(s => Commands.Rename(s, ledge.Id, "ledged"));
        await Settle(window, view);
        Assert.True(print.Stale);
        Assert.Empty(view.Model.Session.Tints);
        Assert.Contains("out of date", FocusKeysUiTests.Find<TextBlock>(view, "PrintChecksSummary").Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Put_on_the_bed_is_offered_for_one_flat_face_and_the_checks_follow_it()
    {
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Ledge(view), "ledge.swarf"));
        await Settle(window, view);
        var s = view.Store.State;
        var end = GraphResult.Of(s)!.Id;
        var part = (Part)((PartValue)s.ResultOf(end)!).Part;
        // The block's −X side: its outward normal is −X.
        var side = part.Faces().Select((f, i) => (f, i)).First(x => x.f.IsPlanar is not null && Math.Abs(x.f.NormalAt().X + 1) < 1e-9).i;
        view.Store.Dispatch(st => Commands.Pick(st, new HashSet<ElementRef> { new(end.Value, ElementKind.Face, side) }));
        await Settle(window, view);
        var picks = PicksPanel.Read(view.Store.State).Picks!;
        var put = Assert.Single(PickActions.For(view.Store, picks, () => PicksPanel.Simplest(view.Store, picks)), a => a.Id == "bed");
        Assert.Equal("Put on the bed", put.Label);
        Assert.Null(put.Unavailable);
        put.Invoke(_ => { });
        await Settle(window, view);
        Assert.Equal((-1.0, 0.0, 0.0), view.Store.State.Graph.Settings.Print.Down);
        // The view's bed fit follows: it measures the part the way up it prints.
        Assert.Equal(-System.Numerics.Vector3.UnitX, view.Model.Session.Down);

        // On its −X side the shelf stands up from the bed: no overhang now, the part 20 tall across and 30 up.
        await Run(window, view);
        var report = view.Model.Print.Report!;
        Assert.DoesNotContain(report.Warnings, w => w.Check == PrintCheck.Overhangs);
        Assert.Equal(30, report.Size.Z, 2);
        // And back as drawn from the palette, one edit.
        var asDrawn = view.PaletteCommands().Single(c => c.Key == "Print as drawn, Z up");
        Assert.Null(asDrawn.Unavailable);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_figure_typed_is_kept_on_the_machine_and_the_checks_run_with_it()
    {
        var (window, view) = Open();
        var preferences = new MemoryPreferences();
        view.UsePreferences(preferences);
        view.Store.Dispatch(_ => Commands.Opened(Ledge(view), "ledge.swarf"));
        await Settle(window, view);
        await Run(window, view);
        var box = FocusKeysUiTests.Find<TextBox>(view, "PrintFigureOverhang");
        box.Text = "80";
        box.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (view.Model.Print.Running || view.Model.Print.Report?.Printer.Limits.Overhang != 80)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "The checks didn't run again.");
        }

        Assert.Equal("80", preferences.Get("print.overhang"));
        // A flat ledge faces down at 90°, past even 80°: still an overhang.
        Assert.Single(view.Model.Print.Report!.Warnings);
        window.Close();
    }
}
