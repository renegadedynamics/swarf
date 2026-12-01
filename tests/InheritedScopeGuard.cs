using System.Runtime.CompilerServices;
using Kerf.Swarf.Core.Values;

[assembly: Xunit.AssemblyFixture(typeof(Kerf.Swarf.TestSupport.InheritedScopeCheck))]

namespace Kerf.Swarf.TestSupport;

/// <summary>
/// Makes a node's work begun inside a warning scope it would inherit (KerfWarnings.ForNode, which sets it aside in the app)
/// fail: no path Swarf has does this, so one that does is a fault to see, not to set aside quietly. Armed once, before any
/// test, for every test of the assemblies that compile this (those that can see Core's internals). Each time is recorded,
/// with the test, and thrown (<see cref="InheritedScopeException"/>), so it fails the test where nothing catches it; and
/// where something does (a store's evaluation turns any failure into an error on the nodes), the record fails the run at
/// its end (<see cref="InheritedScopeCheck"/>). A test of the setting aside itself expects it on its own flow
/// (<see cref="Expecting"/>), and it is recorded there instead.
/// </summary>
internal static class InheritedScopeGuard
{
    /// <summary>Where a test that means to begin a node's work inside a scope records each time it does, on its flow and
    /// the flows it starts; null for every other test, which fails.</summary>
    internal static AsyncLocal<List<string>?> Expecting { get; } = new();

    /// <summary>Every time a test began a node's work inside a scope it didn't expect, with the test: none, or the run
    /// fails.</summary>
    internal static System.Collections.Concurrent.ConcurrentDictionary<long, string> Violations { get; } = new();

    private static long s_count;

#pragma warning disable CA2255 // Set once, before any test runs, for the whole test assembly: what module initialisers are for.
    [ModuleInitializer]
    internal static void Arm() => KerfWarnings.Inherited = Told;
#pragma warning restore CA2255

    private static void Told(string said)
    {
        if (Expecting.Value is { } expected)
        {
            lock (expected)
            {
                expected.Add(said);
            }

            return;
        }

        var where = $"{said} (in {Xunit.TestContext.Current.Test?.TestDisplayName ?? "no test"})";
        Violations[Interlocked.Increment(ref s_count)] = where;
        // Thrown in the node's work, before its scope opens, so it reaches the evaluator's caller and fails the test.
        throw new InheritedScopeException(where);
    }
}

/// <summary>Fails the run, at its end, if any test began a node's work inside a scope it didn't expect, though something
/// caught what the guard threw.</summary>
internal sealed class InheritedScopeCheck : IDisposable
{
    public void Dispose()
    {
        if (!InheritedScopeGuard.Violations.IsEmpty)
        {
            throw new InvalidOperationException("A node's work began inside a warning scope it would have inherited: " +
                                                string.Join("; ", InheritedScopeGuard.Violations.OrderBy(v => v.Key).Select(v => v.Value)));
        }
    }
}
