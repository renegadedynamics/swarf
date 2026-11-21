using System.Runtime.CompilerServices;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Swarf's data folder for these tests: a new, empty one, so that nothing a test runs reads or writes the maker's own
/// preferences (the command line and the tools read the maker's own table rows from there, MakersRows).
/// </summary>
internal static class UserData
{
    public static string Folder { get; } = Directory.CreateTempSubdirectory("swarf-data-").FullName;

    [ModuleInitializer]
    internal static void Isolate() => Environment.SetEnvironmentVariable("SWARF_DATA", Folder);
}
