namespace Kerf.Testing.Inside;

/// <summary>Stands in for Kerf's own code in the tests of whose fault an exception is (FaultOfTests), by its namespace: what
/// is thrown here is thrown inside Kerf.</summary>
internal static class Thrower
{
    public static void Null() => throw new NullReferenceException("Thrown inside Kerf.");

    public static void OutOfRange() => throw new ArgumentOutOfRangeException("index", "Thrown inside Kerf.");

    public static void Refusal() => throw new InvalidOperationException("Refused inside Kerf.");
}
