using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// The maker's own table rows (D18 of docs/format-4.md), kept in Swarf's preferences under <see cref="Key"/> as a
/// document writes its tables: read and written here for every way into Swarf, the app, the command line and the
/// assistants' tools, so that on one machine the same edit copies the same figures whichever way it comes.
/// </summary>
public static class MakersRows
{
    /// <summary>The preference the rows are kept under.</summary>
    public const string Key = "tables";

    /// <summary>
    /// Swarf's folder of the user's application data, where the desktop app keeps its preferences (%LOCALAPPDATA%\Swarf on
    /// Windows, ~/.local/share/Swarf on Linux, ~/Library/Application Support/Swarf on a Mac); or the folder
    /// <c>SWARF_DATA</c> names, for tests and for a maker who keeps Swarf's data elsewhere.
    /// </summary>
    public static string UserFolder =>
        Environment.GetEnvironmentVariable("SWARF_DATA") is { Length: > 0 } folder
            ? folder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Swarf");

    /// <summary>The preferences the desktop app keeps, read afresh: what the command line and the tools read the maker's
    /// rows from.</summary>
    public static FilePreferences ForThisUser() => new(UserFolder);

    /// <summary>Swarf's table with the maker's own rows, read from the desktop app's preferences as they are now, and what
    /// couldn't be read, if anything: for the command line and the tools working on a file.</summary>
    public static (TableLibrary Library, string? Problem) ForThisUserRead()
    {
        var preferences = ForThisUser();
        var (library, problem) = Read(preferences);
        return (library, preferences.Problem ?? problem);
    }

    /// <summary>
    /// Swarf's table with the maker's own rows from these preferences, and why they couldn't be read, if they couldn't:
    /// then Swarf's rows alone, and the caller says so. Never some of them quietly.
    /// </summary>
    public static (TableLibrary Library, string? Problem) Read(IPreferences? preferences)
    {
        if (preferences?.Get(Key) is not { Length: > 0 } json)
        {
            return (TableLibrary.Swarf, null);
        }

        try
        {
            return (TableLibrary.Swarf.WithMakers(GraphFile.ReadTables(json)), null);
        }
        catch (GraphFileException e)
        {
            return (TableLibrary.Swarf, $"Your own table rows couldn't be read, so Swarf's alone are offered: {e.Message}");
        }
    }

    /// <summary>
    /// Keeps a row as one of the maker's own, offered to later documents in place of Swarf's of that key; its source made
    /// true of it where its figures aren't Swarf's (<see cref="Rows.Marked"/>). Written to the preferences; the library as
    /// it now is returned.
    /// </summary>
    public static TableLibrary Keep(IPreferences preferences, TableLibrary library, TableKind kind, TableRow row)
    {
        if (TableLibrary.Swarf.Row(kind, row.Key) is { } swarfs)
        {
            row = Rows.Marked(swarfs, row);
        }

        var mine = (library.Makers.FirstOrDefault(t => t.Kind == kind) ?? new Table(kind, SchematiqList.Empty<TableRow>())).With(row);
        return Written(preferences, library, [.. library.Makers.Where(t => t.Kind != kind), mine]);
    }

    /// <summary>
    /// Forgets one of the maker's own rows: later documents are offered Swarf's of that key again, or none. Documents that
    /// already hold the row keep it, since a document reads only its own rows. Written to the preferences; the library as
    /// it now is returned.
    /// </summary>
    public static TableLibrary Forget(IPreferences preferences, TableLibrary library, TableKind kind, string key)
    {
        var tables = library.Makers.Select(t => t.Kind == kind ? t.Without(key) : t).Where(t => t.Rows.Count > 0).ToList();
        return Written(preferences, library, tables);
    }

    private static TableLibrary Written(IPreferences preferences, TableLibrary library, IReadOnlyList<Table> tables)
    {
        preferences.Set(Key, GraphFile.WriteTables(tables));
        return library.WithMakers(tables);
    }
}
