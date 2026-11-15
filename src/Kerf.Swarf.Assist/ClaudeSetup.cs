using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kerf.Swarf.Assist;

/// <summary>
/// Setting up Claude's apps to use Swarf (C21): the command that starts Swarf's MCP server, Claude Desktop's settings file
/// with Swarf added to it (keeping everything else in it), and the command that adds Swarf to Claude Code. Swarf changes
/// Claude Desktop's settings only when the maker asks, and keeps a copy of the file as it was.
/// </summary>
public static class ClaudeSetup
{
    /// <summary>How to start <c>swarf mcp</c>: the swarf program in the cli folder beside Swarf (where the desktop app ships
    /// it; on Windows swarf.exe and Swarf.exe can't share a folder), or, without its program file, through dotnet.</summary>
    public static (string Command, string[] Arguments) McpCommand(string appFolder)
    {
        var folder = Path.Combine(appFolder, "cli");
        var program = Path.Combine(folder, OperatingSystem.IsWindows() ? "swarf.exe" : "swarf");
        if (File.Exists(program))
        {
            return (program, ["mcp"]);
        }

        var library = Path.Combine(folder, "swarf.dll");
        return File.Exists(library)
            ? ("dotnet", [library, "mcp"])
            : throw new AssistException($"The swarf command line isn't with Swarf (in {folder}), so there's nothing for Claude to start.");
    }

    /// <summary>Where Claude Desktop keeps its settings on this machine: the one that exists (the Microsoft Store's
    /// copy first, on Windows), or where it would be; null where Claude Desktop isn't made for the platform.</summary>
    public static string? DesktopConfigPath()
    {
        if (OperatingSystem.IsWindows())
        {
            var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
            var store = Directory.Exists(packages)
                ? Directory.EnumerateDirectories(packages, "Claude_*").Select(d => Path.Combine(d, "LocalCache", "Roaming", "Claude", "claude_desktop_config.json")).FirstOrDefault(File.Exists)
                : null;
            return store ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude", "claude_desktop_config.json");
        }

        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Claude", "claude_desktop_config.json");
        }

        return null;
    }

    /// <summary>Claude Desktop's settings with Swarf's MCP server added (or brought up to date), everything else kept.</summary>
    public static string WithSwarf(string? settings, string command, IReadOnlyList<string> arguments)
    {
        JsonObject root;
        try
        {
            root = string.IsNullOrWhiteSpace(settings) ? [] : JsonNode.Parse(settings) as JsonObject
                ?? throw new AssistException("Claude Desktop's settings aren't a JSON object, so Swarf won't change them.");
        }
        catch (JsonException e)
        {
            throw new AssistException($"Claude Desktop's settings can't be read ({e.Message}), so Swarf won't change them.");
        }

        if (root["mcpServers"] is not JsonObject servers)
        {
            servers = [];
            root["mcpServers"] = servers;
        }

        servers["swarf"] = new JsonObject
        {
            ["command"] = command,
            ["args"] = new JsonArray([.. arguments.Select(a => (JsonNode?)JsonValue.Create(a))]),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Adds Swarf to Claude Desktop's settings file, keeping a copy of it as it was beside it; says what it did.</summary>
    public static async Task<string> AddToClaudeDesktop(string path, string command, IReadOnlyList<string> arguments)
    {
        var existing = File.Exists(path) ? await File.ReadAllTextAsync(path).ConfigureAwait(false) : null;
        var updated = WithSwarf(existing, command, arguments);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (existing is not null)
        {
            await File.WriteAllTextAsync(path + ".before-swarf", existing).ConfigureAwait(false);
        }

        await File.WriteAllTextAsync(path, updated).ConfigureAwait(false);
        return $"Added Swarf to Claude Desktop's settings ({path}{(existing is null ? "" : "; the old file is beside it, ending .before-swarf")}). " +
               "Restart Claude Desktop, then ask Claude to work on the sheet open in Swarf.";
    }

    /// <summary>The command that adds Swarf to Claude Code, for the maker to run.</summary>
    public static string ClaudeCodeCommand(string command, IReadOnlyList<string> arguments) =>
        $"claude mcp add swarf -- {Quote(command)} {string.Join(' ', arguments.Select(Quote))}";

    private static string Quote(string s) => s.Contains(' ', StringComparison.Ordinal) ? $"\"{s}\"" : s;
}
