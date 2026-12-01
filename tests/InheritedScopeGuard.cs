using System.Runtime.CompilerServices;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.TestSupport;

/// <summary>
/// Makes a node's work begun inside a warning scope it would inherit (KerfWarnings.ForNode, which sets it aside in the app)
/// fail the test that did it: no path Swarf has does this, so one that does is a fault to see, not to set aside quietly.
/// Armed once, before any test, for every test of the assemblies that compile this (those that can see Core's
/// internals). A test of the setting aside itself expects it on its own flow (<see cref="Expecting"/>), and the case is
/// recorded there instead.
/// </summary>
internal static class InheritedScopeGuard
{
    /// <summary>Where a test that means to begin a node's work inside a scope records each time it does, on its flow and
    /// the flows it starts; null for every other test, which fails.</summary>
    internal static AsyncLocal<List<string>?> Expecting { get; } = new();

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

        // Thrown in the node's work, before its scope opens, so it reaches the evaluator's caller and fails the test.
        throw new InvalidOperationException($"{said} (in {Xunit.TestContext.Current.Test?.TestDisplayName ?? "no test"})");
    }
}
