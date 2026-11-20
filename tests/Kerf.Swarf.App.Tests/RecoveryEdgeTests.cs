using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Kerf.Swarf.Core.Files;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Files on a disk, for tests that follow a document's path: opening by path sets it, Forget clears it, and a
/// save can change the graph and the path while its "dialog" is open.</summary>
internal sealed class DiskFiles : IDocumentFiles
{
    public string? CurrentPath { get; set; }

    /// <summary>Opening by path finds nothing (a file the system won't give).</summary>
    public bool Refuse { get; set; }

    /// <summary>Runs while the save "dialog" is open; returns the path saved to.</summary>
    public Func<string?, string>? Saving { get; set; }

    public Task<(string Name, byte[] Data)?> OpenAsync() =>
        Task.FromResult<(string, byte[])?>(CurrentPath is { } p ? (Path.GetFileName(p), File.ReadAllBytes(p)) : null);

    public Task<(string Name, byte[] Data)?> OpenPathAsync(string path)
    {
        if (Refuse || !File.Exists(path))
        {
            return Task.FromResult<(string, byte[])?>(null);
        }

        CurrentPath = path;
        return Task.FromResult<(string, byte[])?>((Path.GetFileName(path), File.ReadAllBytes(path)));
    }

    public Task<string?> SaveAsync(byte[] data, string suggestedName, bool ask)
    {
        var path = Saving?.Invoke(CurrentPath) ?? CurrentPath ?? throw new InvalidOperationException("Nowhere to save.");
        File.WriteAllBytes(path, data);
        CurrentPath = path;
        return Task.FromResult<string?>(Path.GetFileName(path));
    }

    public Task<string?> ExportAsync(byte[] data, string suggestedName, string typeName, string extension) => Task.FromResult<string?>(null);

    public void Forget() => CurrentPath = null;
}

/// <summary>The paths where autosave and recovery could still lose work or hide a failure (the review of #155).</summary>
public sealed class RecoveryEdgeTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-tests", Guid.NewGuid().ToString("N"));
    private readonly List<FileRecoveryStore> _stores = [];

    public void Dispose()
    {
        foreach (var store in _stores)
        {
            store.Dispose();
        }

        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string RecoveryFolder => Path.Combine(_folder, "recovery");

    private FileRecoveryStore Run()
    {
        var store = new FileRecoveryStore(RecoveryFolder);
        _stores.Add(store);
        return store;
    }

    private static (Window Window, MainView View) Open(IDocumentFiles files)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static bool Has(Visual root, string name) => root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void AddBox(MainView view) => view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));

    private static string Banner(MainView view) => Find<Border>(view, "Banner").IsVisible ? Find<TextBlock>(view, "BannerText").Text ?? "" : "";

    private static void Hide(MainView view) => Find<Border>(view, "Banner").IsVisible = false;

    private string[] Copies() => Directory.Exists(RecoveryFolder) ? Directory.GetFiles(RecoveryFolder, "*.swarf-recovery") : [];

    private string Write(string name, byte[] data)
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static byte[] Bracket() => Encoding.UTF8.GetBytes(GraphFile.Write(Examples.Bracket()));

    // ----- 1. Told once, but not hidden

    [AvaloniaFact]
    public void A_failure_is_told_again_after_the_graph_was_clean_and_a_different_failure_is_told()
    {
        string? refuse = "the node box1 can't be written";
        var (_, view) = Open(new DiskFiles());
        view.UseRecovery(Run(), new ManualTimer(), g => refuse is { } why ? throw new GraphFileException(why) : GraphFile.Write(g));
        AddBox(view);
        view.FlushRecovery(); // the first write of a new graph fails: told, and there's no copy (no key)
        Assert.Contains("the node box1 can't be written", Banner(view));
        Hide(view);

        view.Store.Dispatch(Commands.Undo); // clean again
        AddBox(view);
        view.FlushRecovery();
        Assert.Contains("the node box1 can't be written", Banner(view)); // a new run of failures: told
        Hide(view);

        refuse = "the node box2 can't be written";
        AddBox(view);
        view.FlushRecovery();
        Assert.Contains("the node box2 can't be written", Banner(view)); // a different reason: told
        Hide(view);

        AddBox(view);
        view.FlushRecovery();
        Assert.Equal("", Banner(view)); // the same again: not
    }

    // ----- 5. Two runs' preferences

    [Fact]
    public void Two_runs_preferences_are_merged_not_overwritten()
    {
        Directory.CreateDirectory(_folder);
        var first = new FilePreferences(_folder);
        var second = new FilePreferences(_folder); // started at the same time: the same snapshot
        first.Set("recent", "[\"/a.swarf\"]");
        first.Set("window", "0,0,800,600,normal");
        second.Set("theme", "dark");

        var next = new FilePreferences(_folder);
        Assert.Equal("[\"/a.swarf\"]", next.Get("recent"));
        Assert.Equal("0,0,800,600,normal", next.Get("window"));
        Assert.Equal("dark", next.Get("theme"));
    }

    // ----- 6. Lock files

    [Fact]
    public async Task A_lock_file_is_never_deleted_and_one_bad_file_doesnt_stop_the_scan()
    {
        var first = Run();
        var key = first.Claim("untitled");
        first.Write(key, "one");
        first.Remove(key);
        Assert.True(File.Exists(Path.Combine(RecoveryFolder, "untitled.lock")));

        // A copy whose lock can't even be opened (here, a folder in its place) is reported, and the others are offered.
        var crashed = Run();
        crashed.Write(crashed.Claim("bad"), new RecoveryCopy("{}", null, null, null, null).ToJson());
        crashed.Write(crashed.Claim("good"), new RecoveryCopy("{}", null, null, null, null).ToJson());
        crashed.Dispose();
        File.Delete(Path.Combine(RecoveryFolder, "bad.lock"));
        Directory.CreateDirectory(Path.Combine(RecoveryFolder, "bad.lock"));
        var scan = await Run().TakeLeftAsync();
        Assert.Contains(scan.Left, e => e.Key == "good" && e.Problem is null);
        Assert.Contains(scan.Left, e => e.Key == "bad" && e.Problem is not null);
    }

    [AvaloniaFact]
    public void Copies_in_use_by_another_Swarf_are_said_not_hidden()
    {
        var running = Run();
        running.Write(running.Claim("untitled"), new RecoveryCopy(GraphFile.Write(Examples.Bracket()), null, null, DateTimeOffset.Now, null).ToJson());
        running.Write(running.Claim("untitled"), new RecoveryCopy(GraphFile.Write(Examples.Bracket()), null, null, DateTimeOffset.Now, null).ToJson());
        var (_, view) = Open(new DiskFiles());
        view.UseRecovery(Run(), new ManualTimer());
        Assert.Contains("2 kept copies are in use by another Swarf", Banner(view));
    }

    // ----- 7. Restoring never points at a third file, and says what it couldn't do

    [AvaloniaFact]
    public async Task A_restore_whose_file_cant_be_opened_has_no_path_not_the_last_documents()
    {
        var other = Write("other.swarf", Bracket());
        var original = Write("bracket.swarf", Bracket());
        var crashed = Run();
        crashed.Write(crashed.Claim(RecoveryCopy.BaseKey(original)),
            new RecoveryCopy(GraphFile.Write(Examples.Spacer()), "bracket.swarf", original, DateTimeOffset.Now, RecoveryCopy.Fingerprint(Bracket())).ToJson());
        crashed.Dispose();

        var files = new DiskFiles { CurrentPath = other };
        var (_, view) = Open(files);
        await view.OpenAsync(); // another document open, with its path
        files.Refuse = true;
        view.UseRecovery(Run(), new ManualTimer());
        Click(Find<Button>(view, "RecoveryRestore"));
        Dispatcher.UIThread.RunJobs(); // the restore's work, all queued on the UI thread
        Assert.Null(files.CurrentPath);
        Assert.Contains("bracket.swarf couldn't be opened", Banner(view));
        Assert.True(view.Store.State.Dirty);
    }

    [AvaloniaFact]
    public async Task A_restore_over_a_file_that_cant_be_read_says_so_and_wont_save_over_it()
    {
        var original = Write("bracket.swarf", Encoding.UTF8.GetBytes("{ not a graph"));
        var crashed = Run();
        crashed.Write(crashed.Claim(RecoveryCopy.BaseKey(original)),
            new RecoveryCopy(GraphFile.Write(Examples.Spacer()), "bracket.swarf", original, DateTimeOffset.Now, null).ToJson());
        crashed.Dispose();

        var files = new DiskFiles();
        var (_, view) = Open(files);
        view.UseRecovery(Run(), new ManualTimer());
        Click(Find<Button>(view, "RecoveryRestore"));
        Dispatcher.UIThread.RunJobs(); // the restore's work, all queued on the UI thread
        Assert.Null(files.CurrentPath); // Save asks where: the unreadable file isn't written over unasked
        Assert.Contains("can't be read", Banner(view));
        Assert.Equal("{ not a graph", File.ReadAllText(original));
    }

    // ----- 8. Save as… while the graph changes

    [AvaloniaFact]
    public async Task Save_as_while_the_graph_changes_moves_the_copy_to_the_new_file()
    {
        var old = Write("old.swarf", Bracket());
        var files = new DiskFiles { CurrentPath = old };
        var (_, view) = Open(files);
        view.UseRecovery(Run(), new ManualTimer());
        await view.OpenAsync();
        AddBox(view);
        view.FlushRecovery();
        Assert.Equal(old, RecoveryCopy.FromJson(File.ReadAllText(Assert.Single(Copies()))).Path);

        var moved = Path.Combine(_folder, "new.swarf");
        files.Saving = _ =>
        {
            AddBox(view); // changed while the dialog is open, and kept: still unsaved after
            view.FlushRecovery();
            return moved;
        };
        await view.SaveAsync(true);
        Assert.True(view.Store.State.Dirty);
        view.FlushRecovery();
        var copy = RecoveryCopy.FromJson(File.ReadAllText(Assert.Single(Copies())));
        Assert.Equal(moved, copy.Path);
        Assert.Equal("new.swarf", copy.FileName);
    }

    // ----- 9. A byte-order mark isn't a change

    [AvaloniaFact]
    public async Task A_file_with_a_byte_order_mark_isnt_said_to_have_changed()
    {
        var path = Write("bom.swarf", [0xEF, 0xBB, 0xBF, .. Bracket()]);
        var files = new DiskFiles { CurrentPath = path };
        var (_, before) = Open(files);
        var crashed = Run();
        before.UseRecovery(crashed, new ManualTimer());
        await before.OpenAsync();
        Assert.Equal(Examples.Bracket().Nodes.Count, before.Store.State.Graph.Nodes.Count); // it opened
        AddBox(before);
        before.FlushRecovery();
        Assert.Equal(path, RecoveryCopy.FromJson(File.ReadAllText(Assert.Single(Copies()))).Path);
        crashed.Dispose();

        var (_, view) = Open(new DiskFiles());
        view.UseRecovery(Run(), new ManualTimer());
        Assert.True(Has(view, "RecoveryText"));
        Assert.False(Has(view, "RecoveryNote"));
    }

    // ----- 10. Leftovers, and folders without locks

    [Fact]
    public async Task Temporary_files_left_by_a_run_thats_gone_are_removed_and_a_live_ones_kept()
    {
        Directory.CreateDirectory(RecoveryFolder);
        var gone = Path.Combine(RecoveryFolder, "untitled.swarf-recovery.2147483000.tmp"); // no such process
        var mine = Path.Combine(RecoveryFolder, $"bracket.swarf-recovery.{Environment.ProcessId}.tmp");
        File.WriteAllText(gone, "half");
        File.WriteAllText(mine, "being written");
        await Run().TakeLeftAsync();
        Assert.False(File.Exists(gone));
        Assert.True(File.Exists(mine));
    }

    [AvaloniaFact]
    public async Task A_folder_where_files_cant_be_locked_is_said()
    {
        Directory.CreateDirectory(RecoveryFolder);
        var here = Run();
        here.LocksWorkHere = false;
        var (_, view) = Open(new DiskFiles());
        view.UseRecovery(here, new ManualTimer());
        Assert.Contains("can't lock files", Banner(view));

        // Here, they can: nothing to say.
        var real = Run();
        await real.TakeLeftAsync();
        Assert.Null(real.Caveat);
    }

    // ----- 12. A real kill between writing a copy and moving it into place

    private const string ChildFolder = "SWARF_TEST_KILL_FOLDER";

    /// <summary>Not a test on its own: the child process <see cref="A_run_killed_between_writing_and_moving_leaves_the_copy_before"/>
    /// starts, which writes a copy, then a second, and waits to be killed before moving the second into place.</summary>
    [Fact]
    public void Child_writes_and_waits_to_be_killed()
    {
        var folder = Environment.GetEnvironmentVariable(ChildFolder);
        Assert.SkipWhen(folder is null, "Only run as the child of A_run_killed_between_writing_and_moving_leaves_the_copy_before.");
        var store = new FileRecoveryStore(Path.Combine(folder!, "recovery"));
        var key = store.Claim("untitled");
        store.Write(key, "first");
        store.BeforeMove = () =>
        {
            File.WriteAllText(Path.Combine(folder!, "ready"), "");
            // Killed here, at once, by the test that started it. Not waiting for ever, so a test that stopped before
            // killing it (a failure, a cancelled run) can't leave it behind for good; ending this way moves nothing.
            Thread.Sleep(TimeSpan.FromMinutes(5));
            throw new TimeoutException("Never killed: the test that started this one must have stopped.");
        };
        store.Write(key, "second");
    }

    [Fact]
    public async Task A_run_killed_between_writing_and_moving_leaves_the_copy_before()
    {
        Directory.CreateDirectory(_folder);
        var dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
        var start = new System.Diagnostics.ProcessStartInfo(dotnet)
        {
            ArgumentList = { typeof(RecoveryEdgeTests).Assembly.Location, "-method", $"{typeof(RecoveryEdgeTests).FullName}.{nameof(Child_writes_and_waits_to_be_killed)}" },
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        start.Environment[ChildFolder] = _folder;
        using var child = new System.Diagnostics.Process { StartInfo = start };
        // Read as it comes, never at the end: a child whose output filled the pipe would block, and reading to the end
        // of a child that's still running never finishes.
        var said = new StringBuilder();
        void Said(object _, System.Diagnostics.DataReceivedEventArgs e)
        {
            lock (said)
            {
                said.AppendLine(e.Data);
            }
        }

        child.OutputDataReceived += Said;
        child.ErrorDataReceived += Said;
        child.Start();
        child.BeginOutputReadLine();
        child.BeginErrorReadLine();
        try
        {
            // The child says when it's between the write and the move; the time limit is only so that a child that
            // never gets there fails the test rather than hanging it (starting a test host takes seconds, not minutes).
            var ready = Path.Combine(_folder, "ready");
            var waiting = System.Diagnostics.Stopwatch.StartNew();
            while (!File.Exists(ready))
            {
                if (child.HasExited || waiting.Elapsed > TimeSpan.FromSeconds(90))
                {
                    string output;
                    lock (said)
                    {
                        output = said.ToString();
                    }

                    throw new Xunit.Sdk.XunitException($"The child didn't get to the move: {output}");
                }

                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            // Killed whatever happened above, so this test never leaves a process behind.
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
            }

            await child.WaitForExitAsync(TestContext.Current.CancellationToken);
        }

        // The copy is the first, whole; the second's temporary file is left, and goes as the next run starts, which
        // offers the first (the system let go of the killed run's lock).
        Assert.Equal("first", File.ReadAllText(Path.Combine(RecoveryFolder, "untitled.swarf-recovery")));
        Assert.Single(Directory.GetFiles(RecoveryFolder, "*.tmp"));
        var scan = await Run().TakeLeftAsync();
        Assert.Equal("first", Assert.Single(scan.Left).Content);
        Assert.Empty(Directory.GetFiles(RecoveryFolder, "*.tmp"));
    }
}
