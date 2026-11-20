namespace Kerf.Swarf.App;

/// <summary>
/// Whether Windows' .swarf file type is still Swarf's, from what the registry holds, so that an update registers it
/// again only where it is (C23). Installing Swarf registers .swarf, as installing it implies; but Velopack runs the same
/// hook after every update, and registering unconditionally there took the file type back from whatever the maker had
/// since pointed it at. Plain strings in, a verdict out, so it's tested on every platform; the registry is read in the
/// desktop head (FileType).
/// </summary>
public static class FileTypeClaim
{
    public enum Standing
    {
        /// <summary>Nothing claims .swarf, or Swarf's claim has lost its command: registering puts back Swarf's own.</summary>
        Missing,

        /// <summary>.swarf opens with this Swarf.</summary>
        Ours,

        /// <summary>.swarf is another program's, or another copy of Swarf's, or the maker chose another in Open with.</summary>
        Elsewhere,
    }

    /// <summary>The command Swarf registers for opening a .swarf with <paramref name="program"/>.</summary>
    public static string OpenCommand(string program) => $"\"{program}\" \"%1\"";

    /// <param name="extensionProgId">HKCU\Software\Classes\.swarf's default value: the program id .swarf belongs to.</param>
    /// <param name="openCommand">HKCU\Software\Classes\Swarf.Graph\shell\open\command's default value.</param>
    /// <param name="userChoiceProgId">Explorer's FileExts\.swarf\UserChoice ProgId: the maker's own choice in Open with,
    /// which wins over the classes.</param>
    /// <param name="program">This Swarf's program.</param>
    /// <param name="progId">Swarf's program id (Swarf.Graph).</param>
    public static Standing Judge(string? extensionProgId, string? openCommand, string? userChoiceProgId, string program, string progId)
    {
        if (!string.IsNullOrEmpty(userChoiceProgId) && !string.Equals(userChoiceProgId, progId, StringComparison.OrdinalIgnoreCase))
        {
            return Standing.Elsewhere;
        }

        if (string.IsNullOrEmpty(extensionProgId))
        {
            return Standing.Missing;
        }

        if (!string.Equals(extensionProgId, progId, StringComparison.OrdinalIgnoreCase))
        {
            return Standing.Elsewhere;
        }

        if (string.IsNullOrEmpty(openCommand))
        {
            return Standing.Missing;
        }

        // Windows' paths are compared without case, as Windows does.
        return string.Equals(openCommand, OpenCommand(program), StringComparison.OrdinalIgnoreCase) ? Standing.Ours : Standing.Elsewhere;
    }
}
