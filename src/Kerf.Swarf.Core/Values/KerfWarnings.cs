namespace Kerf.Swarf.Core.Values;

/// <summary>
/// Kerf's warnings about work that went ahead despite a problem, which reach a caller only through a capture scope (D17):
/// kept on the value an operation gives (its error too, if it failed after warning), not dropped. Kerf 0.8.0 gives a
/// scope's words but not its codes (<c>WarningScope.Raised</c> is internal), so each is Swarf's general warning,
/// <see cref="Explain.KerfWarning"/>, with Kerf's words as the detail.
/// </summary>
public static class KerfWarnings
{
    // The scope a piece of work runs in, and the stretches of it raised while Swarf only probed (tried a call and threw
    // its answer away), which aren't the node's.
    private sealed class Scope(Kerf.Modeling.WarningScope kerf)
    {
        public Kerf.Modeling.WarningScope Kerf { get; } = kerf;
        public List<(int From, int To)> Probed { get; } = [];
    }

    private static readonly AsyncLocal<Scope?> Current = new();

    /// <summary>Runs <paramref name="work"/>, keeping the warnings Kerf raised in it on what it gives.</summary>
    public static Value Around(Func<Value> work)
    {
        var outer = Current.Value;
        var scope = new Scope(Kerf.Modeling.Warnings.Capture());
        Current.Value = scope;
        Value value;
        IReadOnlyList<string> raised;
        try
        {
            value = work();
        }
        finally
        {
            raised = scope.Kerf.Messages;
            scope.Kerf.Dispose();
            Current.Value = outer;
        }

        return With(value, [.. raised.Where((_, i) => !scope.Probed.Any(p => i >= p.From && i < p.To))]);
    }

    /// <summary>
    /// A call Swarf makes only to find something out and then throws away (trying a selector's steps one at a time to
    /// name the one that fails): whatever Kerf warns in it isn't about the node's result, so it isn't kept.
    /// </summary>
    public static T Probe<T>(Func<T> work)
    {
        if (Current.Value is not { } scope)
        {
            return work();
        }

        var from = scope.Kerf.Messages.Count;
        try
        {
            return work();
        }
        finally
        {
            scope.Probed.Add((from, scope.Kerf.Messages.Count));
        }
    }

    /// <summary>
    /// The value with Kerf's raised warnings added: one that is already a warning of the value's (Kerf gives a result's
    /// warning both ways) is the same warning, not another; one raised several times is one warning, counted.
    /// </summary>
    public static Value With(Value value, IReadOnlyList<string> raised)
    {
        if (raised.Count == 0)
        {
            return value;
        }

        var already = value.Warnings.Select(w => w.Detail).OfType<string>().GroupBy(d => d, StringComparer.Ordinal)
                           .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var more = new List<(string Words, int Count)>();
        foreach (var words in raised)
        {
            if (already.TryGetValue(words, out var left) && left > 0)
            {
                already[words] = left - 1;
                continue;
            }

            var at = more.FindIndex(m => m.Words == words);
            if (at >= 0)
            {
                more[at] = (words, more[at].Count + 1);
            }
            else if (ErrorValue.Words(words) is not null)
            {
                more.Add((words, 1));
            }
        }

        return more.Count == 0 ? value : value with
        {
            Warnings = [.. value.Warnings, .. more.Select(m => new Notice(Explain.KerfWarning, Explain.GeneralWarning) { Detail = m.Words, Count = m.Count, Unexplained = true })],
        };
    }
}
