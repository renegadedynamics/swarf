using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Controls;
using Avalonia.Threading;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

/// <summary>
/// Where faults in Swarf's own code are written, for a maker to attach to a report (C23): in Swarf's own folder on the
/// desktop (<see cref="FileFaultLog"/>), the browser's console in the browser (<see cref="ConsoleFaultLog"/>). What is
/// written is when, Swarf's and Kerf's versions, the system, what Swarf was doing, and the exception as it was thrown:
/// nothing about the maker beyond what the exception itself carries.
/// </summary>
public interface IFaultLog
{
    /// <summary>Where the log is, in words for the maker: "in /Users/…/Swarf/faults.log".</summary>
    string Where { get; }

    /// <summary>Adds an entry. False if it couldn't be written (said with the fault, so the detail is copied instead).</summary>
    bool Write(string entry);

    /// <summary>Notes that this run is ending because of a fault, so the next run can say so.</summary>
    void MarkEnded();

    /// <summary>Whether the last run ended because of a fault; the note is taken, so it's said once.</summary>
    bool TakeEnded();

    /// <summary>The log as it is kept, each of its files by name with its whole text, the older first, for Report a
    /// problem to show in full and put in its zip. Empty where nothing has been written. Throws an
    /// <see cref="IOException"/> where it can't be read.</summary>
    IReadOnlyList<(string Name, string Text)> Read();
}

/// <summary>The desktop's log: <c>faults.log</c> beside the preferences, kept under a megabyte by moving it to
/// <c>faults.old.log</c> (replacing the one before) when it grows past that.</summary>
public sealed class FileFaultLog(string folder) : IFaultLog
{
    /// <summary>How large the log grows before it's moved aside: many faults' worth, and still small enough to attach.</summary>
    public const long Limit = 1024 * 1024;

    public string Path { get; } = System.IO.Path.Combine(folder, "faults.log");

    private string Ended => System.IO.Path.Combine(folder, "faults.ended");

    private string Old => System.IO.Path.Combine(folder, "faults.old.log");

    public string Where => $"in {Path}";

    public bool Write(string entry)
    {
        try
        {
            Directory.CreateDirectory(folder);
            if (File.Exists(Path) && new FileInfo(Path).Length > Limit)
            {
                File.Move(Path, Old, overwrite: true);
            }

            File.AppendAllText(Path, entry);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void MarkEnded()
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Ended, DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The log has the fault; only the next run's word about it is lost.
        }
    }

    public bool TakeEnded()
    {
        try
        {
            if (!File.Exists(Ended))
            {
                return false;
            }

            File.Delete(Ended);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true; // there, but it couldn't be taken: said this time, and perhaps again
        }
    }

    public IReadOnlyList<(string Name, string Text)> Read() =>
        [.. new[] { Old, Path }.Where(File.Exists).Select(p => (System.IO.Path.GetFileName(p), File.ReadAllText(p)))];
}

/// <summary>The browser's log: its console (standard error is the console there), which the developer tools show. A
/// page has no folder of its own to keep a file in, so what this run wrote is kept too, for Report a problem to put in
/// its zip; an earlier visit's is in no file to read.</summary>
public sealed class ConsoleFaultLog : IFaultLog
{
    // This run's entries; the view writes at most a hundred faults a run (MainView.FaultsLogged), so it stays small.
    private readonly StringBuilder _written = new();

    public string Where => "in the browser's console (its developer tools)";

    public bool Write(string entry)
    {
        Console.Error.Write(entry);
        lock (_written)
        {
            _written.Append(entry);
        }

        return true;
    }

    public IReadOnlyList<(string Name, string Text)> Read()
    {
        lock (_written)
        {
            return _written.Length == 0 ? [] : [("faults.log", _written.ToString())];
        }
    }

    public void MarkEnded()
    {
    }

    public bool TakeEnded() => false;
}

/// <summary>What a fault is said as: the maker's words, and the log's entry.</summary>
public static class FaultWords
{
    /// <summary>
    /// The banner's words: what happened to what they were doing, that it's a fault in Swarf (or, where
    /// <paramref name="kerfs"/>, a bug in Kerf that Swarf's own work met: <see cref="SwarfFault.InKerf"/>, C10) and not
    /// theirs, what became of their model, and how to report it. Never the exception's own words, which are in the details
    /// and the log.
    /// </summary>
    /// <param name="log">Where the log is, or null if the fault couldn't be written there.</param>
    public static string Said(FaultDuring during, string? log, bool kept = false, bool kerfs = false)
    {
        var ran = kerfs ? "Swarf ran into a fault in Kerf, the modelling library it is built on (a bug in Kerf)" : "Swarf ran into a fault in its own code";
        var what = during switch
        {
            FaultDuring.Command => $"That didn't happen: {ran}. It isn't something you did, and your model is unchanged.",
            FaultDuring.AfterChange => $"{ran} just after a change. The change was made, but what's shown may not be " +
                                       "up to date: save your work, then undo and redo it to check. It isn't something you did.",
            FaultDuring.Results => $"{ran} while working out what to show. Your model is as you left it, but what's " +
                                   "shown may not be up to date: undo and redo your last change to work it out again. It isn't something you did.",
            _ => $"{ran}, so what you were doing may not have finished. It isn't something you did, and your " +
                 "model is as shown" + (kept ? ": a recovery copy of your unsaved changes was kept just now." : "."),
        };
        var report = log is null
            ? " Please report it: Report a problem, below, gathers what a report needs, but the details below couldn't be written to Swarf's log, " +
              "so copy them into the message too."
            : $" Please report it: Report a problem, below, gathers what a report needs (Swarf's log, which is {log}, the versions and your document) " +
              "and shows you it first.";
        return what + report;
    }

    /// <summary>Said at start when the last run ended because of a fault.</summary>
    public static string Ended(string log) =>
        "Swarf closed last time because of a fault in its own code. It isn't something you did. Any unsaved changes it could keep are " +
        $"offered as a recovery copy. Please report it: Report a problem, below, gathers what a report needs (Swarf's log, which is {log}, and the " +
        "versions) and shows you it first.";

    /// <summary>A log entry: when, which Swarf on which system, what it was doing, and the exception whole.</summary>
    public static string Entry(SwarfFault fault, string? note = null) => InWords.Shown( // an exception's own text may be a message as it was made
        $"{fault.At.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture)}  Swarf {About.Version}, on Kerf {About.KerfVersion}, " +
        $"{RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})\n" +
        $"During: {Doing(fault.During)}{(note is null ? "" : $"; {note}")}\n{fault.Detail}\n\n");

    private static string Doing(FaultDuring during) => during switch
    {
        FaultDuring.Command => "a command (nothing was changed)",
        FaultDuring.AfterChange => "just after a change (the change was made)",
        FaultDuring.Results => "the store's own work between commands (results, or what selectors remember)",
        _ => "something outside the store (a view, a timer or a task)",
    };
}

/// <summary>
/// The app's last line of defence, under the store's own boundary (C23): an exception from Swarf's code that nothing
/// caught, wherever it was thrown on the UI thread, is said as a fault, written to the log, and the recovery copy made
/// current, and the app carries on. Installed by <see cref="SwarfApp"/> in both heads, never in the tests, where an
/// exception must still fail the test that caused it.
/// <list type="bullet">
/// <item>Work posted to the UI thread (the store's results, timers, what follows an <c>await</c>): Avalonia's
/// <see cref="Dispatcher.UnhandledException"/>, marked handled. Without it Avalonia throws it on, out of the main loop,
/// and the app ends.</item>
/// <item>Input: Avalonia doesn't pass an exception from an input handler through the dispatcher's event (on a Mac it
/// stops the main loop with it, and the app ends), and gives no public way to wrap a window's input. So the app's own
/// ways in from input are guarded (<see cref="Ui.Run"/>): every button made by <see cref="Ui"/>, every text box's commit,
/// the window's keys and the palette's commands. What the commands they run change is the store's to guard.</item>
/// <item>Swarf's own tasks that nothing awaits (<c>Ui.Observe(SaveAsync())</c>): a fault in one is thrown on the UI
/// thread, and said as posted work's is. Any other task whose exception nobody looked at is met only when the collector
/// finalises it (<see cref="TaskScheduler.UnobservedTaskException"/>), long after, and may be a library's: it is
/// written to the log, not shown, and only if it isn't there already: posted work's fault, said at once, arrives here
/// too, as Avalonia keeps it in that work's own task.</item>
/// <item>Anything else, which ends the process (out of memory; a thread of Swarf's own): the recovery copy is made
/// current if that can be done safely there (on the UI thread), the fault is written, and the next run says so.</item>
/// </list>
/// </summary>
public sealed class FaultNet(MainView view)
{
    /// <summary>Says a fault caught by the last line, keeping the maker's work first. False for one that leaves nothing
    /// sound to carry on with, which is let go.</summary>
    public bool Caught(Exception exception)
    {
        if (!Catches(exception))
        {
            return false;
        }

        Say(exception);
        return true;
    }

    /// <summary>Whether the net catches an exception: all but those that leave nothing sound to carry on with. Only an
    /// answer, with nothing done, as it's asked in an exception filter (<see cref="Ui.Run"/>).</summary>
    public static bool Catches(Exception exception) => !SwarfFault.Fatal(exception);

    /// <summary>Says a fault the net caught, keeping the maker's work first.</summary>
    public void Say(Exception exception)
    {
        // The store's state is the last good one (it only changes through its own boundary), so the copy is sound.
        view.FlushRecovery();
        if (exception is SwarfFaultException)
        {
            // Thrown to an assistant's call after the store had said it (C21): said once, not again in other words.
            return;
        }

        view.SayFault(new SwarfFault(exception, FaultDuring.Elsewhere, DateTimeOffset.UtcNow), kept: view.Store.State.Dirty && view.RecoveryCurrent);
    }

    /// <summary>Puts the net in place for the process; disposed, it's taken away (for the tests that try it).</summary>
    public IDisposable Install() => Install(unobserved: true);

    /// <summary>Puts the net in place; without <paramref name="unobserved"/>, not for tasks' exceptions that nothing looked
    /// at. Those are met when the collector finalises a task, whenever that is, from whichever test made it: the tests
    /// leave that event alone and hand the net one (<see cref="Unobserved"/>), so nothing they check depends on when the
    /// collector runs.</summary>
    internal IDisposable Install(bool unobserved)
    {
        void Posted(object? sender, DispatcherUnhandledExceptionEventArgs e) => e.Handled = Caught(e.Exception);
        void Ending(object? sender, UnhandledExceptionEventArgs e) => End(e.ExceptionObject as Exception);
        Dispatcher.UIThread.UnhandledException += Posted;
        Ui.Catch = new Ui.Net(Catches, Say);
        if (unobserved)
        {
            TaskScheduler.UnobservedTaskException += Unobserved;
        }

        AppDomain.CurrentDomain.UnhandledException += Ending;
        return new Undo(() =>
        {
            Dispatcher.UIThread.UnhandledException -= Posted;
            Ui.Catch = null;
            TaskScheduler.UnobservedTaskException -= Unobserved;
            AppDomain.CurrentDomain.UnhandledException -= Ending;
        });
    }

    /// <summary>
    /// A task's exception that nothing looked at. Met only when the collector finalises the task, minutes later or never,
    /// and it may be any library's (the assistants' pipe, the HTTP client): not known to be Swarf's, nor what it
    /// interrupted. So it is written to the log, and not shown, which would be a false alarm at an unrelated moment.
    /// Swarf's own tasks are observed where they start (Ui.Observe), and their faults said there; one already said (as
    /// posted work's always is, since Avalonia keeps it in that work's own task too) isn't written again.
    /// </summary>
    internal void Unobserved(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        var exception = e.Exception;
        view.Dispatcher.Post(() => view.LogUnobserved(exception)); // on the finaliser's thread: the view's own dispatcher
    }

    /// <summary>The process is ending with an exception: what can be kept is, the fault is written, and the next run is
    /// told. Nothing here may throw: it's the last thing that runs.</summary>
    internal void End(Exception? exception)
    {
        var kept = false;
        try
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                // Only on the UI thread, which the recovery copy is written on: from another it could meet a write already
                // under way.
                view.FlushRecovery();
                kept = view.Store.State.Dirty && view.RecoveryCurrent;
            }
        }
#pragma warning disable CA1031 // The process is ending: a failure to keep the copy mustn't stop the fault being written.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        var fault = new SwarfFault(exception ?? new InvalidOperationException("An unknown fault ended Swarf."), FaultDuring.Elsewhere, DateTimeOffset.UtcNow);
        view.FaultLog.Write(FaultWords.Entry(fault, kept ? "Swarf ended; the recovery copy was made current" : "Swarf ended"));
        view.FaultLog.MarkEnded();
        Console.Error.WriteLine($"Swarf is closing because of a fault in its own code. {(kept ? "Your unsaved changes were kept as a recovery copy, offered when Swarf next starts. " : "")}" +
                                $"The details are {view.FaultLog.Where}.");
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
