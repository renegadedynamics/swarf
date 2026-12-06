namespace Kerf.Testing.Inside;

/// <summary>Stands in for Kerf's own code in the tests of whose fault an exception is (FaultOfTests), by its namespace: what
/// is thrown here is thrown inside Kerf.</summary>
internal static class Thrower
{
    public static void Null() => throw new NullReferenceException("Thrown inside Kerf.");

    public static void OutOfRange() => throw new ArgumentOutOfRangeException("index", "Thrown inside Kerf.");

    public static void Refusal() => throw new InvalidOperationException("Refused inside Kerf.");

    // Argument exceptions Kerf doesn't mark, of no bug's kind: refusals by their frames alone.
    public static void Argument() => throw new ArgumentException("Refused inside Kerf.", "value");

    public static void ArgumentNull() => throw new ArgumentNullException("value", "Refused inside Kerf.");

    // The other bug kinds Kerf's own verdict names (Diagnostic.IsKernelBug), thrown as a fault inside Kerf would throw them.
    public static void Cast() => _ = (string)Boxed();

    public static void Index() => _ = Array.Empty<int>()[Zero()];

    public static void Divide() => _ = 1 / Zero();

    private static object Boxed() => 1;

    // Not a constant, so the compiler can't see the division or the index.
    private static int Zero() => Environment.ProcessorCount < 0 ? 1 : 0;
}
