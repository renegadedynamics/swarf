namespace Kerf.Swarf.Core.Values;

/// <summary>
/// Kerf's warnings about work that went ahead despite a problem (D17): kept on the value an operation gives (its error
/// too, if it failed after warning), not dropped. Kerf gives a warning on the result that carries it alone (from its
/// 0.10.0 offline.4, the one way to fail), and to a capture scope only what no result carries (a shorthand's, a mesh's);
/// so a node's value has both: the scope's, and those of results Swarf's code went on with, given here by
/// <see cref="Warned.Kept"/> (which the exported program shares, so one call serves both). Each keeps Kerf's code and shapes,
/// so <see cref="Explain"/> says it in Swarf's words, with Kerf's as the detail.
/// </summary>
public static class KerfWarnings
{
    // The scope a piece of work runs in, the stretches of it raised while Swarf only probed (tried a call and threw its
    // answer away), which aren't the node's, and the warnings of the results kept.
    private sealed class Scope(Kerf.Modeling.WarningScope kerf)
    {
        public Kerf.Modeling.WarningScope Kerf { get; } = kerf;
        public List<(int From, int To)> Probed { get; } = [];
        public List<Kerf.Diagnostic> Kept { get; } = [];
    }

    private static readonly AsyncLocal<Scope?> Current = new();

    /// <summary>Whether this flow is in a node's work, or other work that gathers Kerf's warnings to say
    /// (<see cref="Gathered{T}"/>), whose scope captures what Kerf raises.</summary>
    internal static bool InNode => Current.Value is not null;

    // Swarf's code gives the warnings of the Kerf results it goes on with to Warned.Kept, which passes them here: set
    // before the first scope is opened, as nothing is kept outside one.
    static KerfWarnings() => Warned.Relay = Keep;

    // The warnings of a result Kerf gave that the work goes on with, kept for the node's value; outside a node's work, or
    // within a probe (Warned.Trying keeps none), kept nowhere. Said once, however often they are given (With).
    private static void Keep(IEnumerable<Kerf.Diagnostic> warnings)
    {
        if (Current.Value is { } scope)
        {
            lock (scope.Kept)
            {
                scope.Kept.AddRange(warnings.Where(d => d.Severity == Kerf.Severity.Warning));
            }
        }
    }

    /// <summary>Runs <paramref name="work"/>, keeping the warnings Kerf raised in it on what it gives.</summary>
    public static Value Around(Func<Value> work)
    {
        // A node's work within another's (a sketch's solve in its node) gives its value outwards, and the outer scope's
        // warnings, raised in both, are the same warnings as the value's (With tells them by their words), so said once.
        var (value, warnings) = Gather(work);
        return With(value, warnings);
    }

    /// <summary>
    /// Runs <paramref name="work"/> as a node's work is run (<see cref="Around"/>), for work outside a node that must say
    /// what Kerf warned in it (Make editable): what it gives, and every warning Kerf raised in it or gave on a result it went
    /// on with (<see cref="Warned.Kept"/>), but a probe's, for the caller to say.
    /// </summary>
    public static (T Value, IReadOnlyList<Kerf.Diagnostic> Warnings) Gathered<T>(Func<T> work)
    {
        // Within a node's work (or other gathering), Kerf's scope there captures what the shorthands raise here too, and
        // the node would say them as well as this caller: twice. The caller's are given as nobody's else, so refused here.
        if (Current.Value is not null)
        {
            throw new InvalidOperationException("KerfWarnings.Gathered is for work outside a node's: within one, what Kerf raises is the node's, and would be said twice.");
        }

        return Gather(work);
    }

    private static (T Value, IReadOnlyList<Kerf.Diagnostic> Warnings) Gather<T>(Func<T> work)
    {
        var outer = Current.Value;
        var scope = new Scope(Kerf.Modeling.Warnings.Capture());
        Current.Value = scope;
        T value;
        IReadOnlyList<Kerf.Diagnostic> raised;
        try
        {
            value = work();
        }
        finally
        {
            raised = scope.Kerf.Diagnostics;
            scope.Kerf.Dispose();
            Current.Value = outer;
        }

        List<Kerf.Diagnostic> kept;
        lock (scope.Kept)
        {
            kept = [.. scope.Kept];
        }

        return (value, [.. raised.Where((_, i) => !scope.Probed.Any(p => i >= p.From && i < p.To)), .. kept]);
    }

    /// <summary>
    /// A call Swarf makes only to find something out and then throws away (trying a selector's steps one at a time to
    /// name the one that fails): whatever Kerf warns in it isn't about the node's result, so it isn't kept.
    /// </summary>
    public static T Probe<T>(Func<T> work)
    {
        if (Current.Value is not { } scope)
        {
            return Warned.Trying(work);
        }

        var from = scope.Kerf.Diagnostics.Count;
        try
        {
            return Warned.Trying(work);
        }
        finally
        {
            scope.Probed.Add((from, scope.Kerf.Diagnostics.Count));
        }
    }

    // A probe is a trial (Warned.Trying), so synchronous only, for the same reason: what asynchronous work does after the
    // probe returns would be counted as the node's. Refused where it is written, as Warned.Trying refuses it.
    private const string NotAsync = "A probe keeps no warnings only while its work runs, on this thread: probe each synchronous step instead.";

    [Obsolete(NotAsync, error: true)]
    // Before the ValueTask overloads, as an async lambda could be either.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static Task Probe(Func<Task> work) => throw new NotSupportedException(NotAsync);

    [Obsolete(NotAsync, error: true)]
    // Before the ValueTask overloads, as an async lambda could be either.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static Task<T> Probe<T>(Func<Task<T>> work) => throw new NotSupportedException(NotAsync);

    [Obsolete(NotAsync, error: true)]
    public static ValueTask Probe(Func<ValueTask> work) => throw new NotSupportedException(NotAsync);

    [Obsolete(NotAsync, error: true)]
    public static ValueTask<T> Probe<T>(Func<ValueTask<T>> work) => throw new NotSupportedException(NotAsync);

    [Obsolete(NotAsync, error: true)]
    public static IAsyncEnumerable<T> Probe<T>(Func<IAsyncEnumerable<T>> work) => throw new NotSupportedException(NotAsync);

    /// <summary>
    /// The value with Kerf's raised warnings added: one that is already a warning of the value's (Kerf gives a result's
    /// warning both ways) is the same warning, not another; one raised several times is one warning, counted. The same is
    /// told by Kerf's words, not its code, as a sweep's result gives its warnings under <c>modeling.sweep-warning</c> and the
    /// scope under the kernel's own code (Kerf's <c>WarningScope.Diagnostics</c>).
    /// </summary>
    public static Value With(Value value, IReadOnlyList<Kerf.Diagnostic> raised)
    {
        if (raised.Count == 0)
        {
            return value;
        }

        var already = value.Warnings.Select(w => w.Detail).OfType<string>().GroupBy(d => d, StringComparer.Ordinal)
                           .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var more = new List<(Kerf.Diagnostic Warning, int Count)>();
        foreach (var warning in raised)
        {
            var words = warning.Message;
            if (words is not null && already.TryGetValue(words, out var left) && left > 0)
            {
                already[words] = left - 1;
                continue;
            }

            var at = more.FindIndex(m => m.Warning.Code == warning.Code && m.Warning.Message == words);
            if (at >= 0)
            {
                more[at] = (more[at].Warning, more[at].Count + 1);
            }
            else if (ErrorValue.Words(words) is not null)
            {
                more.Add((warning, 1));
            }
        }

        return more.Count == 0 ? value : value with
        {
            Warnings = [.. value.Warnings, .. more.Select(m => Notice.From(m.Warning) with { Count = m.Count })],
        };
    }
}
