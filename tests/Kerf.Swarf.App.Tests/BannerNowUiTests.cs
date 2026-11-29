using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using static Kerf.Swarf.App.Tests.FocusKeysUiTests;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// An export's outcome is never hidden behind a message waiting to be dismissed (the review of phase 3): behind an error
/// waiting, a successful export's message, its warnings and its Cancel while it ran all queued unseen, so a warning about
/// what was just written to disk waited behind something unrelated. Now the outcome of an action just taken is shown at
/// once, the waiting message kept behind it, never over a question, which keeps its place; one banner at a time.
/// </summary>
public sealed class BannerNowUiTests
{
    private static Node N(string op, params (string, Argument)[] arguments) => Node.Create(op, 1, arguments);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A plate, its top rounded by a suppressed fillet, the fillet selected: exported as STL, it warns that a step is off.
    private static async Task<(Window Window, MainView View)> Suppressed(Core.Evaluation.Evaluator? evaluator = null)
    {
        var view = new MainView(new AppStore(OnUi.Post(), evaluator: evaluator), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var plate = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20))).WithName("plate");
        var round = N("op.fillet", ("edges", Selectors.Make(Core.Selection.Selects.Edges, Selectors.Top, new NodeReference(plate.Id))), ("radius", Mm(1))).WithName("round")
            with { Suppressed = true };
        view.Store.Dispatch(s => Commands.Select(Commands.Edit(s, Graph.Of(plate, round)), round.Id));
        await Settle(window, view);
        return (window, view);
    }

    private const string Unrelated = "Something unrelated went wrong, as a test says.";

    [AvaloniaFact]
    public async Task An_exports_warning_is_seen_and_heard_once_at_once_and_the_error_waiting_is_kept()
    {
        var (window, view) = await Suppressed();
        view.ShowMessage(Unrelated);
        await Settle(window, view);
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);

        await view.ExportShapeAsync(ShapeFormat.Stl);
        await Settle(window, view);
        Assert.Contains("(swarf.suppressed)", Banners(view), StringComparison.Ordinal);
        Assert.DoesNotContain(Unrelated, Banners(view), StringComparison.Ordinal);
        Assert.Equal([Unrelated], view.Waiting);
        Assert.Single(heard, w => w.Contains("(swarf.suppressed)", StringComparison.Ordinal));

        // Dismissed, the error that waited comes back, never dealt with by the export.
        Find<Button>(view, "BannerDismiss").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(window, view);
        Assert.Equal(Unrelated, Banners(view));
        Assert.Single(heard, w => w.Contains("(swarf.suppressed)", StringComparison.Ordinal));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_running_exports_Cancel_is_reachable_with_an_error_waiting()
    {
        var (window, view) = await Suppressed();
        view.ShowMessage(Unrelated);
        await Settle(window, view);

        // Begun, not yet done: its Cancel shows at once, the error waiting behind it.
        var export = view.ExportShapeAsync(ShapeFormat.Stl);
        var cancel = Find<Button>(view, "ExportCancel");
        Assert.True(cancel.IsEffectivelyEnabled);
        Assert.Contains(Unrelated, view.Waiting);
        await export;
        await Settle(window, view);
        Assert.Contains(Unrelated, view.Waiting);
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_export_begun_while_the_model_is_worked_out_shows_its_Cancel_at_once_and_Cancel_ends_the_wait()
    {
        // An export waits for the results it is of. It once showed nothing while it waited, so with an error shown the
        // maker saw no sign of the export and had no Cancel until the model was worked out (and a test that looked for
        // Cancel at once failed whenever the store hadn't settled). The evaluator's work is held behind a gate the test
        // opens, so the model stays being worked out for as long as the test looks.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetResult();
        Core.Evaluation.Scheduler held = async (work, token) =>
        {
            await Volatile.Read(ref gate).Task.WaitAsync(token).ConfigureAwait(false);
            return await Task.Run(work, token).ConfigureAwait(false);
        };
        var (window, view) = await Suppressed(new Core.Evaluation.Evaluator(scheduler: held));
        view.ShowMessage(Unrelated);
        await Settle(window, view);
        Volatile.Write(ref gate, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        var plate = Tree.AllNodes(view.Store.State.Graph).Single(n => n.Name == "plate").Id;
        view.Store.Dispatch(s => Commands.SetArgument(s, plate, "height", Mm(25)));
        Dispatcher.UIThread.RunJobs();
        Assert.False(view.Store.Idle.IsCompleted);

        var export = view.ExportShapeAsync(ShapeFormat.Stl);
        Dispatcher.UIThread.RunJobs();
        Assert.False(export.IsCompleted);
        Assert.Contains("Exporting as STL", Banners(view), StringComparison.Ordinal);
        Assert.Contains(Unrelated, view.Waiting);
        Find<Button>(view, "ExportCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await export;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("The export was cancelled; nothing was written.", Banners(view));
        Assert.Null(((FakeFiles)view.Files).Exported);
        Assert.False(view.Store.Idle.IsCompleted); // the model is still being worked out: the wait, not the work, ended

        gate.SetResult();
        await Settle(window, view);
        Assert.Contains(Unrelated, view.Waiting);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Esc_answers_what_it_answered_before()
    {
        // With the focus in the banner, Esc dismisses the message shown: the export's, then the error that waited.
        var (window, view) = await Suppressed();
        view.ShowMessage(Unrelated);
        await view.ExportShapeAsync(ShapeFormat.Stl);
        await Settle(window, view);
        Find<Button>(view, "BannerDismiss").Focus();
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.Equal(Unrelated, Banners(view));
        Find<Button>(view, "BannerDismiss").Focus();
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.Equal("", Banners(view));
        window.Close();

        // A question about the document keeps its place over an export begun meanwhile, and Esc answers it Cancel from
        // anywhere, as before; the export's outcome then shows.
        var (other, asking, _) = await Open();
        var block = Tree.AllNodes(asking.Store.State.Graph).Single(n => n.Name == "block").Id;
        var asked = asking.AskThenApplyAsync(s => Deleting.Plan(s.Graph, asking.Store.Registry, block), s => Commands.DeleteNode(s, block, asking.Store.Registry));
        await Settle(other, asking);
        Assert.StartsWith("Delete block?", Banners(asking), StringComparison.Ordinal);
        var export = asking.ExportShapeAsync(ShapeFormat.Stl);
        await Settle(other, asking);
        Assert.StartsWith("Delete block?", Banners(asking), StringComparison.Ordinal);
        await Press(other, asking, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.True(asked.IsCompleted);
        Assert.NotNull(asking.Store.State.Graph.Find(block));
        await export;
        await Settle(other, asking);
        Assert.DoesNotContain("Delete block?", Banners(asking), StringComparison.Ordinal);
        other.Close();
    }

    [AvaloniaFact]
    public async Task A_keys_reason_is_said_at_once_before_an_error_waiting_and_waits_behind_a_question()
    {
        // Nothing selected, an error waiting: Ctrl+D can't duplicate, and says so at once, the error kept behind it and the
        // focus where it was.
        var (window, view) = await Suppressed();
        view.Store.Dispatch(s => Commands.Select(s, null));
        view.ShowMessage(Unrelated);
        view.Graph.Focus();
        await Settle(window, view);
        var why = view.PaletteCommands().First(i => i.Title == "Duplicate the node").Unavailable!;
        await Press(window, view, Key.D, RawInputModifiers.Control, PhysicalKey.D);
        Assert.Contains(why, Banners(view), StringComparison.Ordinal);
        Assert.Equal([Unrelated], view.Waiting);
        Assert.Same(view.Graph, Focused(window));

        // A question about the document keeps its place: the reason waits behind it, and Esc still answers it Cancel.
        Find<Button>(view, "BannerDismiss").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Find<Button>(view, "BannerDismiss").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Settle(window, view);
        var plate = Tree.AllNodes(view.Store.State.Graph).Single(n => n.Name == "plate").Id;
        var asked = view.AskThenApplyAsync(s => Deleting.Plan(s.Graph, view.Store.Registry, plate), s => Commands.DeleteNode(s, plate, view.Store.Registry));
        await Settle(window, view);
        Assert.StartsWith("Delete plate?", Banners(view), StringComparison.Ordinal);
        view.Graph.Focus();
        await Press(window, view, Key.D, RawInputModifiers.Control, PhysicalKey.D);
        Assert.StartsWith("Delete plate?", Banners(view), StringComparison.Ordinal);
        Assert.Contains(view.Waiting, w => w.Contains(why, StringComparison.Ordinal));
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        Assert.True(asked.IsCompleted);
        Assert.NotNull(view.Store.State.Graph.Find(plate));
        Assert.Contains(why, Banners(view), StringComparison.Ordinal);
        window.Close();
    }
}
