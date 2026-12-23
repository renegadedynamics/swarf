namespace Kerf.Swarf; // the namespace every test project's is in, so it needs no using

/// <summary>
/// How much longer a time limit is where the tests run. GitHub's machines are slower than a maker's and busy with other
/// tests, so its first full run (22 December 2026) failed on time limits alone, by up to half as much again. Only time is given this
/// room, and only there: everywhere else a limit is the one measured. A stand-in that must outlast a limit is made longer with it.
/// </summary>
internal static class Machine
{
    public static readonly int Slower = Environment.GetEnvironmentVariable("CI") == "true" ? 3 : 1;
}
