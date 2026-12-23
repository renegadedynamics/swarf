using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Xunit;
using Xunit.v3;

[assembly: Kerf.Swarf.Tests.SlowClasses]

namespace Kerf.Swarf.Tests;

/// <summary>
/// Warns of a test class whose cases take more than a minute in all and that isn't marked <see cref="RunsLongAttribute"/>
/// (C4, settled by the owner on 24 November 2026): xUnit's shuffled order can start such a class last, and it then runs
/// on alone at the end of the run, where a case of two minutes is taken for a hang. Each case's time is added to its
/// class's, and the case that takes its class past the minute carries the warning, naming the class and its time so far.
/// xUnit prints a case's warnings in the run's output ("Warnings: • … SWARF-SLOW …"), passed or not, where a lane reads
/// its run; written anywhere else at the end of the run (the test process's own output, a message xUnit shows only when
/// asked for its diagnostics), it isn't seen.
/// </summary>
/// <remarks>
/// It measures a class's own cases, which run one after another, not the run's wall time, so classes running beside it
/// don't count; and a run filtered to fewer cases only measures less, so a filter never adds a warning. A loaded machine
/// slows every case, so a class near the minute may be warned of in one run and not the next: hence a warning, which
/// says the time, and not a failure. A slow class is a risk to the run, not a wrong result, and a failure that came and
/// went with the machine's load would be the flaky kind the tests otherwise refuse.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class SlowClassesAttribute : BeforeAfterTestAttribute
{
    /// <summary>More than this in all, a class not marked is warned of.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    private static readonly ConcurrentDictionary<string, long> Started = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<Type, TimeSpan> Taken = new();
    private static readonly ConcurrentDictionary<Type, bool> Warned = new();

    public override void Before(MethodInfo methodUnderTest, IXunitTest test) => Started[test.UniqueID] = Stopwatch.GetTimestamp();

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (!Started.TryRemove(test.UniqueID, out var started) || test.TestMethod.TestClass.Class is not { } type ||
            type.IsDefined(typeof(RunsLongAttribute), inherit: false))
        {
            return;
        }

        var time = Stopwatch.GetElapsedTime(started);
        var taken = Taken.AddOrUpdate(type, time, (_, t) => t + time);
        if (taken > Limit && Warned.TryAdd(type, true))
        {
            TestContext.Current.AddWarning(Said(type, taken));
        }
    }

    /// <summary>The warning: the class, its time so far, and what to do.</summary>
    public static string Said(Type type, TimeSpan taken) =>
        $"SWARF-SLOW: {type.FullName}'s cases have taken {taken.TotalSeconds:F0} s so far, more than {Limit.TotalSeconds:F0} s, and it " +
        "isn't marked [RunsLong], so it may end a run alone and be taken for a hang: mark it, with its longest case and why, " +
        "or make it quicker (C4).";
}
