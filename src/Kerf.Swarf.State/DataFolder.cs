namespace Kerf.Swarf.State;

/// <summary>
/// Swarf's folder of the user's application data, where the desktop app keeps its preferences (with the maker's own
/// table rows), recovery copies and fault log: %LOCALAPPDATA%\Swarf on Windows, ~/.local/share/Swarf on Linux,
/// ~/Library/Application Support/Swarf on a Mac; or the folder <c>SWARF_DATA</c> names, for a maker or a script that
/// keeps Swarf's data elsewhere.
/// </summary>
/// <remarks>
/// Read once, by each head as it starts (the desktop app, the command line), and handed to what needs it from there:
/// nothing below a head reads the environment for it. So a test names a folder of its own, made empty for it, and no two
/// tests share one through a variable of the whole process, nor touch the maker's own.
/// </remarks>
public static class DataFolder
{
    /// <summary>The variable that names the folder, outermost of all.</summary>
    public const string Variable = "SWARF_DATA";

    /// <summary>This user's folder, as the environment names it now.</summary>
    public static string ForThisUser() =>
        Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } folder
            ? folder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Swarf");
}
