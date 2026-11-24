namespace Kerf.Swarf.Core.Values;

/// <summary>
/// Kerf's warnings about work that went ahead despite a problem, which reach a caller only through a capture scope (D17):
/// kept on the value an operation gives (its error too, if it failed after warning), not dropped. Each keeps Kerf's code
/// and shapes (<c>WarningScope.Diagnostics</c>, from Kerf 0.10.0: request 14), so <see cref="Explain"/> says it in
/// Swarf's words, with Kerf's as the detail.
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

        var from = scope.Kerf.Diagnostics.Count;
        try
        {
            return work();
        }
        finally
        {
            scope.Probed.Add((from, scope.Kerf.Diagnostics.Count));
        }
    }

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
