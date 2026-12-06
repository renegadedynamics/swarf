namespace Kerf.Swarf.State;

/// <summary>Where in the store's work a fault in Swarf's own code was met: which says what it left changed.</summary>
public enum FaultDuring
{
    /// <summary>A command threw before anything was changed: the state is the same object it was, with no undo step.</summary>
    Command,

    /// <summary>A change was made, and something just after it threw (showing it, or settling what came of it): the change
    /// stands, but what's shown may not be up to date.</summary>
    AfterChange,

    /// <summary>The store's own work between commands threw: results arriving, or what a selector remembers being given
    /// to it. The maker's model is as they left it; what's shown may not be up to date.</summary>
    Results,

    /// <summary>Anything else in the app that threw in answer to the maker: a view's handler, a timer, a task. Reported by
    /// the app's last line of defence, not the store.</summary>
    Elsewhere,
}

/// <summary>
/// A fault in Swarf's own code, caught at a boundary (C23: a fault is said, never swallowed, and the maker's work is
/// kept): what was thrown, where in the store's work, and when.
/// </summary>
public sealed record SwarfFault(Exception Exception, FaultDuring During, DateTimeOffset At)
{
    /// <summary>The technical detail, for a report: the exception's type, its message, and where it came from (its stack,
    /// and any inner exception's). Never the words a maker reads as the message itself.</summary>
    public string Detail => Exception.ToString();

    /// <summary>Whether it is a bug in Kerf (C10): said as Kerf's, never as a fault in Swarf's own code, and reported all the
    /// same (<see cref="IsKerfs"/>).</summary>
    public bool InKerf => IsKerfs(Exception);

    /// <summary>
    /// Whether an exception that reached a boundary is a bug in Kerf: one Swarf's own work met and ended at
    /// (<see cref="Core.KerfFaulted"/>), or one no catch converted, by Kerf's marks or where it was thrown
    /// (<see cref="Core.KerfFaults.Threw(Exception)"/>: a box read with no catch of its own, say). An
    /// <see cref="AggregateException"/> holding one exception (a task's) is read by what it holds.
    /// </summary>
    public static bool IsKerfs(Exception exception)
    {
        while (exception is AggregateException { InnerExceptions.Count: 1 } one)
        {
            exception = one.InnerExceptions[0];
        }

        return exception is Core.KerfFaulted || Core.KerfFaults.Threw(exception) == Core.KerfThrew.Bug;
    }

    /// <summary>What may never be caught and carried on from: out of memory leaves nothing sound to carry on with.</summary>
    public static bool Fatal(Exception exception) => exception is OutOfMemoryException;
}

/// <summary>
/// Thrown to a caller that answers someone else (an assistant's tool call) when the command it ran, or the store's work
/// it waited on, met a fault in Swarf: in the app after the fault has been said to the maker, so its reply can say what
/// was and wasn't changed, with the detail. On a file there is no maker: the reply is all, and says what became of the file.
/// </summary>
/// <param name="fault">The fault.</param>
/// <param name="file">The file the call worked on, when it worked on one rather than the graph open in Swarf: the words
/// are then what is so of that file, which was not written.</param>
public sealed class SwarfFaultException(SwarfFault fault, string? file = null) : Exception(Words(fault, file), fault.Exception)
{
    public SwarfFault Fault { get; } = fault;

    /// <summary>The file the call worked on, which was left as it was; null for the graph open in Swarf.</summary>
    public string? File { get; } = file;

    // For an assistant, which reads the whole of it: what happened to the model (or the file) first, then the detail.
    private static string Words(SwarfFault fault, string? file)
    {
        var ours = fault.InKerf
            ? "because of a fault in Kerf, the modelling library Swarf is built on (a bug in Kerf), not in the request"
            : "because of a fault in Swarf itself, not in the request";
        var what = file is not null
            // Whatever the store had done in memory, nothing reached the file: that is what the assistant must know.
            ? $"Swarf failed, {ours}, so nothing was saved: {file} was not written, and is exactly as it was before this call."
            : fault.During switch
            {
                FaultDuring.Command => $"Swarf failed while making that change, {ours}: nothing was changed, and the model is as it was before it.",
                FaultDuring.AfterChange => $"Swarf failed just after making that change, {ours}: the change was made, but what Swarf shows of it may not be up to date.",
                _ => $"Swarf failed while working out the graph's results, {ours}: the model is as this call left it, but the results it would report may not be up to date.",
            };
        var where = fault.Exception.StackTrace?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return $"{what} Detail: {fault.Exception.GetType().FullName}: {fault.Exception.Message}{(where is null ? "" : $" ({where})")}";
    }
}
