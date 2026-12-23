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

    [Fact]
    public void A_bug_in_Kerf_that_Swarfs_own_work_ended_at_is_said_as_Kerfs_never_as_a_fault_in_Swarfs_code()
    {
        // A catch around Kerf ends the work at a bug in Kerf as KerfFaulted (KerfFaults.Caught, C10): from the view's handles
        // or a search for selectors it reaches the net, which says it as Kerf's, still asking for a report; Swarf's own
        // faults are said as before. The review of kerf/offline-21 (M1) found Kerf's refusals said as Swarf's here.
        var kerfs = new SwarfFault(new Core.KerfFaulted("the shape's box", [], asked: true), FaultDuring.Elsewhere, DateTimeOffset.UnixEpoch);
        var ours = new SwarfFault(new InvalidOperationException(Seam), FaultDuring.Elsewhere, DateTimeOffset.UnixEpoch);
        Assert.True(kerfs.InKerf);
        Assert.False(ours.InKerf);
        foreach (var during in Enum.GetValues<FaultDuring>())
        {
            var said = FaultWords.Said(during, "in the log", kerfs: true);
            Assert.Contains("a fault in Kerf, the modelling library it is built on (a bug in Kerf)", said, StringComparison.Ordinal);
            Assert.DoesNotContain("its own code", said, StringComparison.Ordinal);
            Assert.Contains("Please report it", said, StringComparison.Ordinal);
            Assert.Contains("a fault in its own code", FaultWords.Said(during, "in the log"), StringComparison.Ordinal);
        }

        Assert.Contains("because of a fault in Kerf, the modelling library Swarf is built on (a bug in Kerf), not in the request", new SwarfFaultException(kerfs).Message, StringComparison.Ordinal);
        Assert.Contains("because of a fault in Swarf itself, not in the request", new SwarfFaultException(ours).Message, StringComparison.Ordinal);
    }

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

        public IPreferences? Makers => inner.Makers;

        public void Apply(Func<AppState, AppState> command) => inner.Apply(Throw);

        public Task Settle(CancellationToken cancellationToken = default) => inner.Settle(cancellationToken);
    }

    // ----- What the maker sees

    private (Window Window, MainView View, FileFaultLog Log) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()) { Strict = false }, new FakeFiles());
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
        var workspace = new StoreWorkspace(view.Store, action => view.Dispatcher.Invoke(action)); // called from the host's thread: the view's own dispatcher (OnUi)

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
        Ui.Catch = new Ui.Net(FaultNet.Catches, net.Say);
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
        using (new FaultNet(view).Install(unobserved: false))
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

    // ----- What the fix round made sure of

    [Fact]
    public void A_store_that_catches_faults_with_nothing_listening_throws_them_never_swallows_them()
    {
        // Not strict, as the app's and the command line's are, and nobody listening: forgetting to listen is loud.
        var store = new PumpedStore(strict: false);
        store.Dispatch(_ => Commands.New());
        var before = store.State;
        var thrown = Assert.Throws<InvalidOperationException>(() => store.Dispatch(Throw));
        Assert.Contains("nothing was listening for it", thrown.Message, StringComparison.Ordinal);
        Assert.Equal(Seam, thrown.InnerException?.Message);
        Assert.Same(before, store.State); // and still nothing changed
    }

    [Fact]
    public async Task A_change_made_from_a_handler_of_results_arriving_is_worded_as_the_change_it_is()
    {
        var store = new PumpedStore(strict: false);
        var faults = new List<SwarfFault>();
        store.Store.Faulted += faults.Add;
        store.Dispatch(_ => Commands.New());
        // A handler of the results that makes an edit of its own, and that edit throws: a change that didn't happen, not
        // something that went wrong working out what to show.
        var once = false;
        store.Store.Changed += (before, after) =>
        {
            if (ReferenceEquals(before.Graph, after.Graph) && after.Graph.Nodes.Count == 1 && !once)
            {
                once = true;
                store.Dispatch(Throw);
            }
        };

        store.Dispatch(WithABox);
        await store.Settle();

        Assert.Equal(FaultDuring.Command, Assert.Single(faults).During);
    }

    [Fact]
    public async Task A_fault_in_the_stores_work_while_an_assistants_call_settles_is_the_calls_reply()
    {
        var store = new PumpedStore(strict: false);
        var faults = new List<SwarfFault>();
        store.Store.Faulted += faults.Add; // the maker's banner
        store.Dispatch(_ => Commands.New());
        await store.Settle();
        // Results arriving for the call's edit meet a fault.
        store.Store.Changed += (before, after) =>
        {
            if (ReferenceEquals(before.Graph, after.Graph) && after.Graph.Nodes.Count == 1)
            {
                throw new InvalidOperationException(Seam);
            }
        };
        var workspace = new StoreWorkspace(store.Store, action => action());
        workspace.Apply(WithABox);

        var settling = workspace.Settle(TestContext.Current.CancellationToken);
        await store.Settle();

        // Before, Idle finished and the call replied with results still being worked out, only the maker told.
        var thrown = await Assert.ThrowsAsync<SwarfFaultException>(() => settling);
        Assert.Equal(FaultDuring.Results, thrown.Fault.During);
        Assert.Contains("while working out the graph's results", thrown.Message, StringComparison.Ordinal);
        Assert.Same(thrown.Fault, faults[0]); // and said to the maker, once
    }

    [Fact]
    public async Task A_node_the_maker_deleted_during_an_assistants_call_is_the_plain_answer_that_it_is_gone()
    {
        var store = new PumpedStore(strict: false);
        var faults = new List<SwarfFault>();
        store.Store.Faulted += faults.Add;
        store.Dispatch(_ => Commands.New());
        store.Dispatch(s => Commands.AddNode(s, Registry, "sketch.drawn"));
        await store.Settle();
        var sketch = store.State.Graph.Nodes[0].Id;
        // The maker deletes the sketch after the call found it and before its command runs on the UI thread, where the
        // command looks it up by its id.
        var workspace = new StoreWorkspace(store.Store, action =>
        {
            store.Dispatch(s => Commands.DeleteNode(s, sketch, Registry));
            action();
        });

        var refused = await Assert.ThrowsAsync<AssistException>(() => new AssistantTools(workspace).SketchRemove("1", "l1", TestContext.Current.CancellationToken));

        Assert.Contains("is no longer there", refused.Message, StringComparison.Ordinal);
        Assert.Empty(faults);
    }

    [AvaloniaFact]
    public void The_net_says_a_fault_once_the_throwing_codes_finally_blocks_have_run()
    {
        // A view's guard, put back by its finally: the net's handler (which flushes the recovery copy and builds the
        // banner) must see it put back, so it runs after the stack has unwound, not in the exception filter.
        var guarded = false;
        bool? guardedWhenSaid = null;
        bool? guardedWhenAsked = null;
        Ui.Catch = new Ui.Net(_ =>
        {
            guardedWhenAsked = guarded;
            return true;
        }, _ => guardedWhenSaid = guarded);
        try
        {
            Ui.Run(() =>
            {
                guarded = true;
                try
                {
                    throw new InvalidOperationException(Seam);
                }
                finally
                {
                    guarded = false;
                }
            });
        }
        finally
        {
            Ui.Catch = null;
        }

        Assert.True(guardedWhenAsked); // the filter is asked first, with the guard still up: so it only answers
        Assert.False(guardedWhenSaid);
    }

    [AvaloniaFact]
    public void A_net_that_fails_while_saying_a_fault_throws_both_on()
    {
        Ui.Catch = new Ui.Net(_ => true, _ => throw new ArgumentException("the net's own"));
        try
        {
            var thrown = Assert.Throws<AggregateException>(() => Ui.Run(() => throw new InvalidOperationException(Seam)));
            Assert.Contains(thrown.InnerExceptions, e => e.Message == Seam);
            Assert.Contains(thrown.InnerExceptions, e => e.Message == "the net's own");
        }
        finally
        {
            Ui.Catch = null;
        }
    }

    [AvaloniaFact]
    public void Swarfs_own_work_that_nothing_awaits_is_said_when_it_fails()
    {
        var (window, view, log) = Open();
        using (new FaultNet(view).Install(unobserved: false))
        {
            Ui.Observe(Task.FromException(Thrown()));
            Ui.Observe(Task.FromCanceled(new CancellationToken(canceled: true))); // cancellation isn't a fault
            Dispatcher.UIThread.RunJobs();
        }

        SaidAsAFault(view, log, "Swarf ran into a fault in its own code, so what you were doing may not have finished.");
        Assert.Equal(1, Entries(log));
        window.Close();
    }

    [AvaloniaFact]
    public void A_fault_already_said_to_the_maker_and_thrown_to_an_assistant_is_not_said_again()
    {
        var (window, view, log) = Open();
        view.Store.Dispatch(Throw); // said once, by the store
        Assert.Equal(1, File.ReadAllText(log.Path).Split(Seam).Length - 1);
        using (new FaultNet(view).Install(unobserved: false))
        {
            // The workspace throws it on for the call's reply; if it reaches the net, it has been said already.
            Dispatcher.UIThread.Post(() => throw new SwarfFaultException(new SwarfFault(new InvalidOperationException(Seam), FaultDuring.Command, DateTimeOffset.UtcNow)));
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(1, File.ReadAllText(log.Path).Split(Seam).Length - 1);
        Assert.Empty(view.Waiting);
        window.Close();
    }

    // The net's tests install it without the process's event for tasks' exceptions that nothing looked at
    // (Install(unobserved: false)), and hand it that event themselves. The real event comes when the collector finalises
    // a task, whenever that is, and from whichever test made it: a test that waited for it, or let it in, would depend on
    // when the collector ran.
    private static void Unobserved(FaultNet net, Exception exception)
    {
        net.Unobserved(null, new UnobservedTaskExceptionEventArgs(exception as AggregateException ?? new AggregateException(exception)));
        Dispatcher.UIThread.RunJobs();
    }

    // How many entries the log has.
    private static int Entries(FileFaultLog log) => File.Exists(log.Path) ? File.ReadAllText(log.Path).Split("\nDuring: ").Length - 1 : 0;

    private static bool BannerShown(MainView view) => view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Banner").IsVisible;

    [AvaloniaFact]
    public void A_tasks_exception_nothing_looked_at_is_written_to_the_log_and_not_shown()
    {
        var (window, view, log) = Open();
        Unobserved(new FaultNet(view), Thrown());

        var written = File.ReadAllText(log.Path);
        Assert.Equal(1, Entries(log));
        Assert.Contains($"{typeof(InvalidOperationException).FullName}: {Seam}", written, StringComparison.Ordinal);
        Assert.Contains("nothing looked at", written, StringComparison.Ordinal);
        // Not known to be Swarf's, nor what it interrupted: no banner at an unrelated moment.
        Assert.False(BannerShown(view));
        window.Close();
    }

    [AvaloniaFact]
    public void A_fault_said_from_posted_work_is_not_written_again_when_its_task_is_collected()
    {
        // As in the app: a throw in posted work is said at once, and Avalonia keeps the same exception in that work's own
        // task, which nothing looks at, so it arrives again, bare or wrapped, when that task is collected.
        var (window, view, log) = Open();
        var net = new FaultNet(view);
        var thrown = Thrown();
        using (net.Install(unobserved: false))
        {
            Dispatcher.UIThread.Post(() => throw thrown);
            Dispatcher.UIThread.RunJobs();
        }

        SaidAsAFault(view, log, "Swarf ran into a fault in its own code");
        Unobserved(net, thrown);
        Unobserved(net, new AggregateException(new AggregateException(thrown)));

        Assert.Equal(1, Entries(log));
        Assert.DoesNotContain("nothing looked at", File.ReadAllText(log.Path), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public void A_fault_written_when_its_task_was_collected_and_then_thrown_on_the_UI_thread_is_said_and_not_written_again()
    {
        var (window, view, log) = Open();
        var net = new FaultNet(view);
        var thrown = Thrown();
        Unobserved(net, thrown);
        Assert.False(BannerShown(view));

        using (net.Install(unobserved: false))
        {
            Dispatcher.UIThread.Post(() => throw thrown);
            Dispatcher.UIThread.RunJobs();
        }

        SaidAsAFault(view, log, "Swarf ran into a fault in its own code"); // pointing at the log, which has it
        Assert.Equal(1, Entries(log));
        window.Close();
    }

    [AvaloniaFact]
    public void A_fault_the_store_said_and_threw_to_an_assistant_is_not_written_again_when_that_call_is_collected()
    {
        var (window, view, log) = Open();
        SwarfFault? said = null;
        view.Store.Faulted += fault => said = fault;
        view.Store.Dispatch(Throw);
        Assert.Equal(1, Entries(log));

        Unobserved(new FaultNet(view), new SwarfFaultException(said!));

        Assert.Equal(1, Entries(log));
        window.Close();
    }

    [AvaloniaFact]
    public void Of_a_tasks_exceptions_nothing_looked_at_only_those_not_already_written_are()
    {
        var (window, view, log) = Open();
        var net = new FaultNet(view);
        var said = Thrown();
        using (net.Install(unobserved: false))
        {
            Dispatcher.UIThread.Post(() => throw said);
            Dispatcher.UIThread.RunJobs();
        }

        Unobserved(net, new AggregateException(said, new ArgumentException("another")));

        Assert.Equal(2, Entries(log));
        Assert.Equal(1, File.ReadAllText(log.Path).Split("nothing looked at").Length - 1);
        Assert.Contains("another", File.ReadAllText(log.Path), StringComparison.Ordinal);
        window.Close();
    }

    // An exception as thrown here, with where it was thrown.
    private static InvalidOperationException Thrown()
    {
        try
        {
            throw new InvalidOperationException(Seam);
        }
        catch (InvalidOperationException e)
        {
            return e;
        }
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
