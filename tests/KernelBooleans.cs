using Kerf.Booleans;
using Kerf.Topology;

namespace Kerf.Swarf; // the namespace every test project's is in, so the operators are in scope there without a using

/// <summary>
/// Booleans on Kerf's kernel shapes as operators, for building the tests' fixtures. Kerf 0.11 took them off its kernel
/// shapes (its unit ERR: a kernel shape can't carry a warning), leaving the kernel's <see cref="BooleanOperations"/>, which
/// return a result. A fixture that fails, or warns, isn't the fixture the test meant, so either throws here.
/// </summary>
internal static class KernelBooleans
{
    extension(Shape)
    {
        public static Shape operator +(Shape a, Shape b) => Made(BooleanOperations.Fuse([a], [b]), "fusing");

        public static Shape operator -(Shape a, Shape b) => Made(BooleanOperations.Cut([a], [b]), "cutting");

        public static Shape operator -(Shape a, System.Collections.Generic.IEnumerable<Shape> b) =>
            Made(BooleanOperations.Cut([a], [.. b]), "cutting");
    }

    extension(Solid)
    {
        public static Shape operator +(Solid a, Solid b) => Made(BooleanOperations.Fuse([a], [b]), "fusing");

        public static Shape operator -(Solid a, Solid b) => Made(BooleanOperations.Cut([a], [b]), "cutting");
    }

    private static Shape Made(Result<ShapeWithHistory<Shape>> made, string what)
    {
        if (!made.TryGetValue(out var value))
        {
            throw new System.InvalidOperationException($"A test's fixture failed {what}: {made.Error}");
        }

        if (made.Diagnostics.Count(d => d.Severity == Severity.Warning) is > 0 and var n)
        {
            throw new System.InvalidOperationException($"A test's fixture warned {n} time(s) {what}: {string.Join("; ", made.Diagnostics)}");
        }

        return value.Shape;
    }
}
