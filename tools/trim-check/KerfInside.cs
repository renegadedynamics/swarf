namespace Kerf.Testing.Inside;

/// <summary>Stands in for Kerf's own code, by its namespace, as the Core tests' Thrower does: what is thrown here is thrown
/// inside Kerf.</summary>
internal static class Thrower
{
    public static void Null() => throw new NullReferenceException("Thrown inside Kerf.");

    public static void Refusal() => throw new InvalidOperationException("Refused inside Kerf.");
}
