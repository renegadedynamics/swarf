using System.Reflection;

namespace Kerf.Swarf.App;

/// <summary>
/// What this Swarf is (release-0.1.0.md, B1): its version, as the release's tag gave it, the commit it was built from, and
/// Kerf's version. The guide's "reporting a problem" page asks for these, so About shows them.
/// </summary>
public static class About
{
    /// <summary>Swarf's version and the commit, "0.1.0 (a1b2c3d)"; "0.1.0" where the build didn't record the commit.</summary>
    public static string Version => Describe(typeof(About).Assembly);

    /// <summary>Kerf's version, from the Kerf.Modeling package Swarf was built with.</summary>
    public static string KerfVersion => Describe(typeof(Kerf.Modeling.Part).Assembly);

    public const string Licence = "Apache 2.0";

    public const string Issues = "https://github.com/renegadedynamics/swarf/issues";

    /// <summary>An assembly's informational version, its commit (after a +) shortened to seven characters.</summary>
    public static string Describe(Assembly assembly)
    {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                            ?? assembly.GetName().Version?.ToString(3) ?? "unknown";
        var plus = informational.IndexOf('+', StringComparison.Ordinal);
        if (plus < 0)
        {
            return informational;
        }

        var commit = informational[(plus + 1)..];
        return $"{informational[..plus]} ({(commit.Length > 7 ? commit[..7] : commit)})";
    }

    /// <summary>The words About shows: what's needed to report a problem, in one line each.</summary>
    public static string Text => $"Swarf {Version}, on Kerf {KerfVersion}. Open source under {Licence}.";
}
