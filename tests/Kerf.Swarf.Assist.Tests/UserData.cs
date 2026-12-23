using System.Runtime.CompilerServices;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// A guard, not a folder to use: nothing below a head reads <c>SWARF_DATA</c> (<see cref="State.DataFolder"/>), and every
/// test that needs Swarf's data folder names one of its own, made for it and removed after. This points the variable,
/// for the whole run, at a new empty folder all the same, so that if a test ever reached a head's own default, it would
/// still never read or write the maker's own preferences.
/// </summary>
internal static class UserData
{
    public static string Folder { get; } = Directory.CreateTempSubdirectory("swarf-data-").FullName;

    [ModuleInitializer]
    internal static void Isolate() => Environment.SetEnvironmentVariable(State.DataFolder.Variable, Folder);
}
