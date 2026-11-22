namespace Kerf.Swarf.Core.Export;

/// <summary>
/// The one way Swarf's own source is written into exported C# (C9), so the app and the exported code run the same code,
/// never two copies that could drift apart: a file compiled into Swarf and embedded in it, whose text between the lines
/// <c>// &lt;exported&gt;</c> and <c>// &lt;/exported&gt;</c> is written into the exported class, less any lines between
/// <c>// &lt;not-exported&gt;</c> and <c>// &lt;/not-exported&gt;</c> (what a test alone counts or switches, which a
/// maker's program has no use for). Between the markers only Kerf, System and LINQ are used, and every type is written as
/// the exported file's usings find it.
/// </summary>
public static class ExportedSource
{
    /// <summary>The marked lines of an embedded source, by its resource's name, with <c>\n</c> line endings, indented
    /// <paramref name="indent"/> spaces more than in the file.</summary>
    public static string Members(string resource, int indent)
    {
        using var stream = typeof(ExportedSource).Assembly.GetManifestResourceStream(resource)
                           ?? throw new InvalidOperationException($"Swarf's own {resource} isn't embedded in it.");
        using var reader = new StreamReader(stream);
        // Read whatever line endings the file was checked out with (Windows writes \r\n), and written with \n.
        var lines = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var from = Array.FindIndex(lines, l => l.Trim() == "// <exported>");
        var to = Array.FindIndex(lines, l => l.Trim() == "// </exported>");
        if (from < 0 || to < from)
        {
            throw new InvalidOperationException($"Swarf's own {resource} has no exported part.");
        }

        var kept = new List<string>();
        var hooked = false;
        foreach (var line in lines[(from + 1)..to])
        {
            switch (line.Trim())
            {
                case "// <not-exported>":
                    hooked = true;
                    break;
                case "// </not-exported>":
                    hooked = false;
                    break;
                default:
                    if (!hooked)
                    {
                        kept.Add(line.Length == 0 ? line : new string(' ', indent) + line);
                    }

                    break;
            }
        }

        return string.Join('\n', kept).TrimEnd();
    }

    /// <summary>The marked lines of an embedded source as a nested class of the exported class, named
    /// <paramref name="name"/>, under its summary.</summary>
    public static string Nested(string resource, string name, string summary) =>
        $"\n    /// <summary>{summary}</summary>\n    private static class {name}\n    {{\n{Members(resource, 4)}\n    }}\n";
}
