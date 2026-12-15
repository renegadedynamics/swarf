using System.Reflection;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The kernel's own argument errors, told by their types' names (<see cref="KerfMarks.Argument"/>, and Boxes' own copy):
/// asking a type for its interfaces is reflection the trimmed browser build refuses (IL2075, found by the trim check on
/// 14 December 2026), so Swarf names Kerf's three types instead. These tests hold the names to Kerf's, so a type renamed,
/// added or removed in Kerf fails here, not quietly in whose fault an error is said to be.
/// </summary>
public sealed class KernelArgumentErrorTests
{
    private static readonly string[] Named =
    [
        "Kerf.Engine.Foundation.KernelArgumentException",
        "Kerf.Engine.Foundation.KernelArgumentNullException",
        "Kerf.Engine.Foundation.KernelArgumentOutOfRangeException",
    ];

    private static Exception Caught(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            return e;
        }

        throw new InvalidOperationException("Nothing was thrown.");
    }

    [Fact]
    public void The_names_Swarf_tells_them_by_are_Kerfs_argument_errors_all_and_only()
    {
        // Kerf's own marker, read by reflection here, where nothing is trimmed: every ArgumentException in the kernel's
        // foundation that carries it.
        var foundation = Caught(() => _ = new Kerf.Color(2, 0, 0)).GetType().Assembly;
        var marker = foundation.GetType("Kerf.Engine.Foundation.IKernelArgumentError", throwOnError: true)!;
        var kerfs = foundation.GetTypes()
            .Where(t => typeof(ArgumentException).IsAssignableFrom(t) && marker.IsAssignableFrom(t) && !t.IsAbstract)
            .Select(t => t.FullName!).Order(StringComparer.Ordinal);
        Assert.Equal(Named, kerfs);

        // And each, made, is told as one: by Swarf's reading and by Boxes' copy of it.
        foreach (var type in Named.Select(n => foundation.GetType(n, throwOnError: true)!))
        {
            var made = (Exception)type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(c => c.GetParameters().All(p => p.ParameterType == typeof(string)))
                .OrderBy(c => c.GetParameters().Length)
                .Select(c => c.Invoke(c.GetParameters().Select(_ => (object?)"a test's").ToArray()))
                .First();
            Assert.True(KerfMarks.Argument(made), type.Name);
        }
    }

    [Fact]
    public void A_refused_argument_is_Kerfs_refusal_and_one_of_a_bugs_kind_Kerfs_bug_and_NETs_own_neither()
    {
        // A direction of no length: the kernel's argument error, a refusal of what it was asked, by Swarf and by Boxes.
        var noLength = Caught(() => _ = new Kerf.Geometry.Direction3D(0, 0, 0));
        Assert.True(KerfMarks.Argument(noLength));
        Assert.True(KerfMarks.Refusal(noLength));
        Assert.False(KerfMarks.Bug(noLength));
        Assert.True(Boxes.Refuses(noLength));

        // A colour's component out of range: the kernel's argument error of a bug's kind.
        var colour = Caught(() => _ = new Kerf.Color(2, 0, 0));
        Assert.True(KerfMarks.Argument(colour));
        Assert.True(KerfMarks.Bug(colour));
        Assert.False(KerfMarks.Refusal(colour));
        Assert.False(Boxes.Refuses(colour));

        // .NET's own, which isn't the kernel's, whoever threw it.
        var plain = new ArgumentException("Not Kerf's.");
        Assert.False(KerfMarks.Argument(plain));
        Assert.False(Boxes.Refuses(plain));
    }
}
