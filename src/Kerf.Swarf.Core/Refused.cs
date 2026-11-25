// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9) wherever that code can refuse or warn: so a refusal in the app and in the exported code is
// one type, with one code and the same words, and the exported code keeps what Swarf would warn of where its caller can
// read it (ExportedSource writes it).
namespace Kerf.Swarf.Core;

// <exported>
/// <summary>What Swarf refuses, thrown where its node would fail (C9): the code Swarf shows, what is wrong, and what to
/// try, as the node says them.</summary>
public sealed class Refused(string code, string said, string tryThis = "") : System.Exception(code + ": " + said)
{
    public string Code { get; } = code;

    public string Said { get; } = said;

    public string Try { get; } = tryThis;

    /// <summary>Kerf's own words, where Kerf refused it: shown under Swarf's, never in their place.</summary>
    public string? Detail { get; init; }

    /// <summary>The refusal, where a value of <typeparamref name="T"/> is wanted: thrown where the node fails, so the code
    /// goes no further, as the graph doesn't.</summary>
    public static T Throw<T>(string code, string said, string tryThis = "") => throw new Refused(code, said, tryThis);
}

/// <summary>Something Swarf would warn of: its code and its words, as Swarf shows them. The code goes on, as Swarf does.</summary>
public sealed record Warning(string Code, string Said);

/// <summary>
/// What Swarf would warn of, kept as the exported code runs (C9): exported code has no banner, so each warning its
/// checks meet is kept here, in the order met, for whoever ran it to read (<c>Model.Warned.Said</c>). Build begins
/// afresh; a warning met outside a Build (Swarf's own run of the same code) is kept nowhere.
/// </summary>
public static class Warned
{
    [System.ThreadStatic]
    private static System.Collections.Generic.List<Warning>? s_said;

    // How deep in a trial this thread's work is: its own, so a trial on one thread doesn't hide another's warnings (a
    // trial runs on the thread that asks it).
    [System.ThreadStatic]
    private static int s_trialDepth;

    /// <summary>What was warned of in the last Build on this thread, in order.</summary>
    public static System.Collections.Generic.IReadOnlyList<Warning> Said => s_said ?? [];

    /// <summary>Begins afresh, as Build does first.</summary>
    public static void Begin() => s_said = [];

    /// <summary>Keeps a warning, within a Build.</summary>
    public static void Add(string code, string said) => s_said?.Add(new Warning(code, said));

    /// <summary>
    /// Where Kerf's warnings on a result the code goes on with are passed besides: in Swarf, to the node whose work this
    /// is (set once as Swarf starts); in the exported code, nowhere further.
    /// </summary>
    public static System.Action<System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic>>? Relay { get; set; }

    /// <summary>
    /// A result of Kerf's whose warnings are kept, as it is: Kerf gives a warning on its result alone (Kerf 0.10.0), so
    /// code that goes on with the result keeps them here, under Kerf's code and words, as Swarf would show them, and in
    /// Swarf on the node's value. A failure's are the caller's to say with it; within <see cref="Trying"/>, none are kept.
    /// </summary>
    public static global::Kerf.Result<T> Kept<T>(global::Kerf.Result<T> result)
    {
        var warnings = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(result.Diagnostics, d => d.Severity == global::Kerf.Severity.Warning));
        if (result.IsSuccess && warnings.Count > 0 && s_trialDepth == 0)
        {
            foreach (var w in warnings)
            {
                Add(w.Code.Value, w.Message);
            }

            Relay?.Invoke(warnings);
        }

        return result;
    }

    /// <summary>
    /// Work tried only to find something out, its answer used but what it built thrown away (a figure to advise, confirmed
    /// by building it): what Kerf warns in it isn't about what the code goes on to give, so <see cref="Kept"/> keeps none.
    /// The work must be done, all of it, on this thread before it returns: see the overloads below.
    /// </summary>
    public static T Trying<T>(System.Func<T> work)
    {
        // The trial is marked by a count on this thread alone, as the exported code may not carry what would follow work
        // to other threads, so only synchronous work is in it: whatever a task's continuation, another thread or a lazy
        // sequence does after this returns is outside the trial, and what Kerf warns in it would be kept as the node's.
        // Swarf's own build refuses work that returns a task, at compile time (the overloads below, which exported code,
        // compiled in Swarf first, has no need of); these catch, in a debug build, what slips past them as an object, and
        // work that leaves this thread.
        var thread = System.Environment.CurrentManagedThreadId;
        s_trialDepth++;
        try
        {
            var answer = work();
            System.Diagnostics.Debug.Assert(!Unfinished(answer), "Warned.Trying was given work that finishes after it returns, so its warnings would be kept.");
            return answer;
        }
        finally
        {
            System.Diagnostics.Debug.Assert(System.Environment.CurrentManagedThreadId == thread, "Warned.Trying's work moved to another thread, outside the trial.");
            s_trialDepth--;
        }
    }

    // <not-exported>
    // Asynchronous work can't be tried: it goes on after Trying has returned and its count has fallen, so Kerf's warnings in
    // the rest of it would be kept. Refused where it is written, not found later as a warning that should not be there.
    private const string NotAsync = "Warned.Trying keeps no warnings only while its work runs, on this thread: try each synchronous step instead.";

    [System.Obsolete(NotAsync, error: true)]
    // Before the ValueTask overloads, as an async lambda could be either.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static System.Threading.Tasks.Task Trying(System.Func<System.Threading.Tasks.Task> work) => throw new System.NotSupportedException(NotAsync);

    [System.Obsolete(NotAsync, error: true)]
    // Before the ValueTask overloads, as an async lambda could be either.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static System.Threading.Tasks.Task<T> Trying<T>(System.Func<System.Threading.Tasks.Task<T>> work) => throw new System.NotSupportedException(NotAsync);

    [System.Obsolete(NotAsync, error: true)]
    public static System.Threading.Tasks.ValueTask Trying(System.Func<System.Threading.Tasks.ValueTask> work) => throw new System.NotSupportedException(NotAsync);

    [System.Obsolete(NotAsync, error: true)]
    public static System.Threading.Tasks.ValueTask<T> Trying<T>(System.Func<System.Threading.Tasks.ValueTask<T>> work) => throw new System.NotSupportedException(NotAsync);

    [System.Obsolete(NotAsync, error: true)]
    public static System.Collections.Generic.IAsyncEnumerable<T> Trying<T>(System.Func<System.Collections.Generic.IAsyncEnumerable<T>> work) =>
        throw new System.NotSupportedException(NotAsync);
    // </not-exported>

    // What would go on after Trying returns: a task, a value task or an asynchronous sequence, given back as some wider type.
    private static bool Unfinished(object? answer) =>
        answer is System.Threading.Tasks.Task or System.Threading.Tasks.ValueTask ||
        (answer?.GetType() is { } type &&
         (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(System.Threading.Tasks.ValueTask<>) ||
          System.Linq.Enumerable.Any(type.GetInterfaces(), i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(System.Collections.Generic.IAsyncEnumerable<>))));
}
// </exported>
