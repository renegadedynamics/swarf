using System.Reflection;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

[assembly: TestCollectionOrderer(typeof(Kerf.Swarf.Tests.LongFirst))]

namespace Kerf.Swarf.Tests;

/// <summary>
/// A test class whose cases are slow, most of them Kerf's work on threads (Booleans and offsets of their helical faces,
/// a minute or more apiece): started before the rest, by <see cref="LongFirst"/>, the one with the longest case first.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class RunsLongAttribute(int longest, string why) : Attribute
{
    /// <summary>Its longest case, in seconds, as measured in a whole run on a loaded machine.</summary>
    public int Longest => longest;

    /// <summary>What is slow.</summary>
    public string Why => why;
}

/// <summary>
/// Starts the test classes marked <see cref="RunsLongAttribute"/> first, the one with the longest case first, and the
/// rest after them in xUnit's own (shuffled) order. The runner's hang limit (two minutes) is of silence: no test starting or ending. A class of slow
/// cases started last runs on alone at the end of the run, and one case of two minutes or more is then taken for a hang,
/// the run aborted and its process left behind (24 November 2026). Started first, the slow cases run while the rest keep
/// reporting, and the run's end is the quick ones'.
/// </summary>
internal sealed class LongFirst : ITestCollectionOrderer
{
    private const string Prefix = "Test collection for ";

    public IReadOnlyCollection<TTestCollection> OrderTestCollections<TTestCollection>(IReadOnlyCollection<TTestCollection> testCollections)
        where TTestCollection : ITestCollection
    {
        var shuffled = DefaultTestCollectionOrderer.Instance.OrderTestCollections(testCollections);
        return [.. shuffled.Where(c => Longest(c) > 0).OrderByDescending(Longest), .. shuffled.Where(c => Longest(c) == 0)];
    }

    // A class's own collection is named after it (xUnit's default, one collection a class: "Test collection for
    // Namespace.Class (id: …)"): its longest case's seconds, or 0 where it isn't marked.
    private static int Longest<TTestCollection>(TTestCollection collection)
        where TTestCollection : ITestCollection
    {
        var name = collection.TestCollectionDisplayName;
        if (!name.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return 0;
        }

        name = name[Prefix.Length..];
        var id = name.IndexOf(" (id: ", StringComparison.Ordinal);
        return typeof(LongFirst).Assembly.GetType(id < 0 ? name : name[..id])?.GetCustomAttribute<RunsLongAttribute>(inherit: false)?.Longest ?? 0;
    }
}
