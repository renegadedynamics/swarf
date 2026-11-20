using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Chat;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The net under Swarf's own faults (C23): a command that throws changes nothing and is said, at the store's boundary,
/// however it was dispatched (from the interface, after a question, as results arrive, by an assistant's tool, from
/// another thread); what throws outside the store is said by the app's last line; each is written to the log, the
/// exception's words only in the detail; and the next command works. And the reverse: in the tests, whose stores are
/// strict, a throwing command still fails the test. Every throw here is a seam (a command made to throw), not a bug.
/// </summary>
public sealed class FaultNetTests : IDisposable
{
    private const string Seam = "a seam made to throw";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static readonly Registry Registry = Registry.Default;

    private static AppState Throw(AppState _) => throw new InvalidOperationException(Seam);

    private static AppState WithABox(AppState s) => Commands.AddNode(s, Registry, "part.box");

    // ----- The store's boundary

    [Fact]
    public async Task A_command_that_throws_leaves_the_same_state_makes_no_undo_step_and_is_raised()
    {
        var store = new PumpedStore(strict: false);
        var faults = new List<SwarfFault>();
        store.Store.Faulted += faults.Add;
        store.Dispatch(_ => Commands.New());
        store.Dispatch(WithABox);
        await store.Settle();
        var before = store.State;

        var fault = store.Dispatch(Throw);

        Assert.Same(before, store.State);
        Assert.Equal(before.History.Undo.Count, store.State.History.Undo.Count);
        Assert.NotNull(fault);
        Assert.Equal(FaultDuring.Command, fault.During);
        Assert.Same(fault, Assert.Single(faults));
        Assert.Contains(Seam, fault.Detail, StringComparison.Ordinal);
        Assert.Contains(nameof(InvalidOperationException), fault.Detail, StringComparison.Ordinal);

        // The next command works.
        Assert.Null(store.Dispatch(WithABox));
        Assert.Equal(2, store.State.Graph.Nodes.Count);
        await store.Settle();
    }

    [Fact]
    public void In_the_tests_a_command_that_throws_fails_the_test_as_it_always_did()
    {
        // Every store the tests make is strict (StrictStore), as is a PumpedStore unless told otherwise: the exception
        // itself comes out of Dispatch, not a fault said in its place.
        Assert.True(AppStore.StrictByDefault);
        var store = new AppStore(_ => { });
        Assert.True(store.Strict);
        var thrown = Assert.Throws<InvalidOperationException>(() => store.Dispatch(Throw));
        Assert.Equal(Seam, thrown.Message);
        Assert.Throws<InvalidOperationException>(() => new PumpedStore().Dispatch(Throw));
    }

    [Fact]
    public async Task A_fault_while_results_arrive_is_said_and_nothing_waits_for_ever()
    {
        var store = new PumpedStore(strict: false);
        var faults = new List<SwarfFault>();
        store.Store.Faulted += faults.Add;
        store.Dispatch(_ => Commands.New());
        // A seam in what reacts to the results: it throws the first time finished results arrive.
        var thrown = false;
        store.Store.Changed += (_, after) =>
        {
            if (!after.Evaluating && after.Graph.Nodes.Count > 0 && !thrown)
            {
                thrown = true;
                throw new InvalidOperationException(Seam);
            }
        };

        store.Dispatch(WithABox);
        await store.Settle(); // finishes: an assistant waiting on Idle isn't left waiting

        var fault = Assert.Single(faults);
        Assert.Equal(FaultDuring.Results, fault.During);
        Assert.True(store.Store.Idle.IsCompleted);
        Assert.Null(store.Dispatch(WithABox));
        await store.Settle();
        Assert.Equal(2, store.State.Graph.Nodes.Count);
    }

    [Fact]
    public async Task An_assistants_tool_call_that_meets_a_fault_replies_that_the_model_is_unchanged_with_the_detail()
    {
        var store = new PumpedStore(strict: false);
        store.Dispatch(_ => Commands.New());
        await store.Settle();
        var before = store.State;
        var workspace = new Seamed(new StoreWorkspace(store.Store, action => action()));

        var input = new Dictionary<string, JsonElement> { ["operation"] = JsonSerializer.SerializeToElement("Box") };
        var outcome = await ChatTools.Run(workspace, "add", input, TestContext.Current.CancellationToken);

        Assert.True(outcome.IsError);
        Assert.Contains("nothing was changed, and the model is as it was before it", outcome.Text, StringComparison.Ordinal);
        Assert.Contains("a fault in Swarf itself, not in the request", outcome.Text, StringComparison.Ordinal);
        Assert.Contains($"{typeof(InvalidOperationException).FullName}: {Seam}", outcome.Text, StringComparison.Ordinal);
        Assert.Same(before, store.State);
    }

    [Fact]
    public async Task A_mistake_in_an_assistants_request_is_its_answer_not_a_fault()
    {
        var store = new PumpedStore(strict: false);
        var faults = new List<SwarfFault>();
        store.Store.Faulted += faults.Add;
        store.Dispatch(_ => Commands.New());
        store.Dispatch(WithABox);
        await store.Settle();
        var tools = new AssistantTools(new StoreWorkspace(store.Store, action => action()));

        // A parameter the box hasn't is refused inside the tool's command, as it always was.
        var before = store.State;
        await Assert.ThrowsAsync<AssistException>(() => tools.Set("1", new Dictionary<string, string> { ["colour"] = "3" }, TestContext.Current.CancellationToken));
        Assert.Same(before.Graph, store.State.Graph);
        Assert.Empty(faults);
    }

    /// <summary>A workspace whose every command is made to throw, inside the store's boundary.</summary>
    private sealed class Seamed(IWorkspace inner) : IWorkspace
    {
        public Registry Registry => inner.Registry;

        public AppState State => inner.State;

        public void Apply(Func<AppState, AppState> command) => inner.Apply(Throw);

        public Task Settle(CancellationToken cancellationToken = default) => inner.Settle(cancellationToken);
    }

    // ----- What the maker sees

    private (Window Window, MainView View, FileFaultLog Log) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)) { Strict = false }, new FakeFiles());
        var log = new FileFaultLog(_folder);
        view.UseFaultLog(log);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view, log);
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            Assert.True(DateTime.UtcNow < deadline, "The app didn't settle.");
        }
        while (!view.Store.Idle.IsCompleted);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static string Banner(MainView view) => Find<TextBlock>(view, "BannerText").Text ?? "";

    // What every fault says, wherever it was met: a fault in Swarf, not the maker's, how to report it, and where the
    // log is; the exception's own words only in the details, folded away.
    private static void SaidAsAFault(MainView view, FileFaultLog log, string what)
    {
        var said = Banner(view);
        Assert.StartsWith(what, said, StringComparison.Ordinal);
        Assert.Contains("It isn't something you did", said, StringComparison.Ordinal);
        Assert.Contains($"Swarf's log, which is in {log.Path}", said, StringComparison.Ordinal);
        Assert.DoesNotContain(Seam, said, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(InvalidOperationException), said, StringComparison.Ordinal);
        var details = Find<Expander>(view, "FaultDetails");
        Assert.False(details.IsExpanded); // folded away, until the maker opens it
        var detail = Assert.IsType<StackPanel>(details.Content).Children.OfType<SelectableTextBlock>().Single(t => t.Name == "FaultDetail");
        Assert.Contains(Seam, detail.Text, StringComparison.Ordinal);
        var written = File.ReadAllText(log.Path);
        Assert.Contains($"{typeof(InvalidOperationException).FullName}: {Seam}", written, StringComparison.Ordinal);
        Assert.Contains(nameof(FaultNetTests), written, StringComparison.Ordinal); // where it came from
    }

    [AvaloniaFact]
    public async Task A_command_that_throws_is_said_in_the_banner_where_it_waits_and_written_to_the_log()
    {
        var (window, view, log) = Open();
        view.Store.Dispatch(WithABox);
        await Settle(view);
        var before = view.Store.State;

        view.Store.Dispatch(Throw);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(before, view.Store.State);
        SaidAsAFault(view, log, "That didn't happen: Swarf ran into a fault in its own code.");
        Assert.Contains("your model is unchanged", Banner(view), StringComparison.Ordinal);

        // It waits: a passing notice said after it waits behind it, and doesn't replace it.
        view.ShowMessage("Copied box1.", error: false);
        Assert.StartsWith("That didn't happen", Banner(view), StringComparison.Ordinal);
        Assert.Single(view.Waiting);

        // The next command works.
        view.Store.Dispatch(WithABox);
        await Settle(view);
        Assert.Equal(2, view.Store.State.Graph.Nodes.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_edit_applied_after_its_question_that_throws_changes_nothing_and_is_said()
    {
        var (window, view, log) = Open();
        view.UsePreferences(new MemoryPreferences());
        await DocScenes.Failure(view, "failure-named"); // block, then round, which uses it
        await Settle(view);
        var block = view.Store.State.Graph.Nodes[0].Id;
        var before = view.Store.State;

        var applying = view.AskThenApplyAsync(s => Deleting.Plan(s.Graph, Registry, block), Throw);
        Dispatcher.UIThread.RunJobs();
        Find<Button>(view, "BannerYes").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await applying;
        Dispatcher.UIThread.RunJobs();

        Assert.Same(before, view.Store.State);
        SaidAsAFault(view, log, "That didn't happen");
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_assistants_call_from_another_thread_is_answered_and_said_to_the_maker()
    {
        var (window, view, log) = Open();
        await Settle(view);
        var before = view.Store.State;
        var workspace = new StoreWorkspace(view.Store, action => Dispatcher.UIThread.Invoke(action));

        var call = Task.Run(() => workspace.Apply(Throw), TestContext.Current.CancellationToken);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!call.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "The call never came back.");
        }

        var thrown = await Assert.ThrowsAsync<SwarfFaultException>(() => call);
        Assert.Equal(FaultDuring.Command, thrown.Fault.During);
        Assert.Same(before, view.Store.State);
        SaidAsAFault(view, log, "That didn't happen");
        window.Close();
    }

    // ----- The last line, outside the store

    [AvaloniaFact]
    public void A_throw_in_a_buttons_handler_outside_any_command_is_said_and_the_app_carries_on()
    {
        var (window, view, log) = Open();
        var net = new FaultNet(view);
        var clicks = 0;
        var button = Ui.Button("Seam", () =>
        {
            clicks++;
            throw new InvalidOperationException(Seam);
        });
        Ui.Catch = net.Caught;
        try
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); // and again: it carries on
        }
        finally
        {
            Ui.Catch = null;
        }

        Assert.Equal(2, clicks);
        SaidAsAFault(view, log, "Swarf ran into a fault in its own code, so what you were doing may not have finished.");
        Assert.Empty(view.Waiting); // the same fault twice is one message, written twice
        Assert.Equal(2, File.ReadAllText(log.Path).Split(Seam).Length - 1);

        // Without the net (the tests), it fails what caused it.
        Assert.Throws<InvalidOperationException>(() => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        window.Close();
    }

    [AvaloniaFact]
    public void A_throw_in_work_posted_to_the_UI_thread_is_said_and_the_app_carries_on()
    {
        var (window, view, log) = Open();
        using (new FaultNet(view).Install())
        {
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException(Seam));
            Dispatcher.UIThread.RunJobs();
        }

        SaidAsAFault(view, log, "Swarf ran into a fault in its own code");
        window.Close();
    }

    [AvaloniaFact]
    public void Out_of_memory_is_not_carried_on_from()
    {
        var (window, view, _) = Open();
        Assert.False(new FaultNet(view).Caught(new OutOfMemoryException()));
        window.Close();
    }

    [AvaloniaFact]
    public void A_run_that_ends_by_a_fault_writes_it_and_the_next_run_says_so()
    {
        var (window, view, log) = Open();
        new FaultNet(view).End(new InvalidOperationException(Seam));
        Assert.Contains(Seam, File.ReadAllText(log.Path), StringComparison.Ordinal);
        Assert.Contains("Swarf ended", File.ReadAllText(log.Path), StringComparison.Ordinal);
        window.Close();

        var (next, after, _) = Open();
        Assert.StartsWith("Swarf closed last time because of a fault in its own code.", Banner(after), StringComparison.Ordinal);
        Assert.Contains(log.Path, Banner(after), StringComparison.Ordinal);
        next.Close();
        var (third, again, _) = Open();
        Assert.False(again.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Banner").IsVisible); // said once
        third.Close();
    }

    [Fact]
    public void The_log_is_kept_under_its_limit_by_moving_the_old_one_aside()
    {
        var log = new FileFaultLog(_folder);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(log.Path, new string('x', (int)FileFaultLog.Limit + 1));
        Assert.True(log.Write("new\n"));
        Assert.Equal("new\n", File.ReadAllText(log.Path));
        Assert.True(File.Exists(Path.Combine(_folder, "faults.old.log")));
    }
}
