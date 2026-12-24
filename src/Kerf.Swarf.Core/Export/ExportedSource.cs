namespace Kerf.Swarf.Core.Export;

/// <summary>
/// The one way Swarf's own source is written into exported C# (C9), so the app and the exported code run the same code,
/// never two copies that could drift apart: a file compiled into Swarf and embedded in it, whose text between the lines
/// <c>// &lt;exported&gt;</c> and <c>// &lt;/exported&gt;</c> is written into the exported class, less any lines between
/// <c>// &lt;not-exported&gt;</c> and <c>// &lt;/not-exported&gt;</c> (what a test alone counts or switches, which a
/// maker's program has no use for), and less what lies between <c>/*&lt;*/</c> and <c>/*&gt;*/</c> within a line (how the
/// app carries a message's lengths, <see cref="Values.InWords"/>, which a program always says in millimetres), with what is
/// written in its place, where what is left wouldn't do (a figure with a format), between <c>/*=</c> and <c>=*/</c>. Between the markers only Kerf, System and LINQ are used, and every type is written as
/// the exported file's usings find it.
/// </summary>
public static partial class ExportedSource
{
    // What lies between /*<*/ and /*>*/ within a line: the app's own, left out of the exported text as the marked lines are.
    [System.Text.RegularExpressions.GeneratedRegex(@"/\*<\*/.*?/\*>\*/")]
    private static partial System.Text.RegularExpressions.Regex Hooked();

    // What lies between /*= and =*/ within a line: a comment in the app, written in the exported text. No comment can stand
    // in a format ("{x:0.###}"), so a figure with one can't have its carrying taken from round it.
    [System.Text.RegularExpressions.GeneratedRegex(@"/\*=(.*?)=\*/")]
    private static partial System.Text.RegularExpressions.Regex Instead();

    /// <summary>The marked lines of an embedded source, by its resource's name, with <c>\n</c> line endings, indented
    /// <paramref name="indent"/> spaces more than in the file; where <paramref name="uses"/> is given (the program's code),
    /// only the members it uses, and those they use, in the file's order (<see cref="Used"/>).</summary>
    public static string Members(string resource, int indent, string? uses = null)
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
        foreach (var whole in lines[(from + 1)..to])
        {
            var line = whole;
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
                        line = Instead().Replace(Hooked().Replace(whole, ""), "$1");
                        kept.Add(line.Length == 0 ? line : new string(' ', indent) + line);
                    }

                    break;
            }
        }

        if (uses is not null)
        {
            kept = Used(kept, uses);
        }

        return string.Join('\n', kept).TrimEnd();
    }

    /// <summary>Of helpers written as text (members of the exported class), only those <paramref name="uses"/> uses, and
    /// those they use (<see cref="Used"/>).</summary>
    public static string Only(string text, string uses) =>
        string.Join('\n', Used([.. text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')], uses)).TrimEnd() + "\n";

    /// <summary>The names of the members of helpers written as text (members of a class, at its indent).</summary>
    public static IReadOnlyList<string> Names(string text) =>
        [.. Members([.. text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')]).Select(m => m.Name).OfType<string>().Distinct(StringComparer.Ordinal)];

    /// <summary>The marked lines of an embedded source as a nested class of the exported class, named
    /// <paramref name="name"/>, under its summary; only what <paramref name="uses"/> uses, where given. One that others are built on, or
    /// that is built on another (<paramref name="on"/>), isn't static: a static class can't be either.</summary>
    public static string Nested(string resource, string name, string summary, string? uses = null, bool builtOn = false, string? on = null) =>
        $"\n    /// <summary>{summary}</summary>\n    private {(builtOn || on is not null ? "abstract" : "static")} class {name}{(on is null ? "" : $" : {on}")}\n    {{\n{Members(resource, 4, uses)}\n    }}\n";

    /// <summary>
    /// The members of a class's lines that a program uses (C9: a program carries only what it uses): a member is kept where
    /// its name is a word of the program's code, or of a member kept, until nothing more is; each in the file's order,
    /// with its comments. A member is a declaration at the class's own indent with every line below it to the next (its
    /// body, deeper, and its closing brace); overloads share a name, so are kept together. Comments aren't read for names,
    /// so a member named only in prose isn't kept; a name that happens to be a word of the code keeps its member, which is
    /// only a member too many.
    /// </summary>
    private static List<string> Used(List<string> lines, string uses)
    {
        var members = Members(lines);
        var words = Words(uses);
        var keep = new bool[members.Count];
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 0; i < members.Count; i++)
            {
                if (!keep[i] && members[i].Name is { } name && words.Contains(name))
                {
                    keep[i] = changed = true;
                    words.UnionWith(Words(string.Join('\n', members[i].Lines)));
                }
            }
        }

        return [.. members.Where((_, i) => keep[i]).SelectMany(m => m.Lines)];
    }

    // A class's lines as its members: each declaration at the class's own indent, with its comments before it and every
    // line below it to the next.
    private static List<(string? Name, List<string> Lines)> Members(List<string> lines)
    {
        var at = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
        var members = new List<(string? Name, List<string> Lines)>();
        var pending = new List<string>();
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            var indent = line.Length - line.TrimStart().Length;
            if (trimmed.Length > 0 && indent == at && trimmed[0] is not ('{' or '}' or ')' or ']'))
            {
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed[0] == '[')
                {
                    pending.Add(line);
                    continue;
                }

                members.Add((NameOf(trimmed), [.. pending, line]));
                pending.Clear();
                continue;
            }

            if (members.Count == 0 || pending.Count > 0)
            {
                pending.Add(line);
            }
            else
            {
                members[^1].Lines.Add(line);
            }
        }

        return members;
    }

    // A declaration's name: a type's after its keyword (both keywords of a record struct); else the last word before its
    // parameters, its value or its body.
    private static string? NameOf(string declaration)
    {
        var type = System.Text.RegularExpressions.Regex.Match(declaration, @"\b(?:class|record(?:\s+(?:struct|class))?|struct|enum|interface)\s+(\w+)");
        if (type.Success)
        {
            return type.Groups[1].Value;
        }

        // Generic arguments, and the tuples among them, first: a name is the word just before its parameters' bracket, unless
        // a value comes first (a field: Probing = new()).
        var plain = declaration;
        for (var nested = 0; nested < 4; nested++)
        {
            plain = System.Text.RegularExpressions.Regex.Replace(plain, "<[^<>]*>", "");
        }

        var value = plain.IndexOf(" =", StringComparison.Ordinal);
        var call = System.Text.RegularExpressions.Regex.Match(plain, @"(\w+)\(");
        if (call.Success && (value < 0 || call.Index < value))
        {
            return call.Groups[1].Value;
        }

        var end = new[] { value, plain.IndexOf(" {", StringComparison.Ordinal), plain.IndexOf(';') }.Where(i => i > 0).DefaultIfEmpty(plain.Length).Min();
        return System.Text.RegularExpressions.Regex.Match(plain[..end], @"(\w+)\s*$") is { Success: true } m ? m.Groups[1].Value : null;
    }

    // The words of code: its comments and its plain strings left out (a message naming "Join" isn't a call of it); an
    // interpolated string's words are kept, as what it holds is code.
    private static HashSet<string> Words(string code)
    {
        var bare = System.Text.RegularExpressions.Regex.Replace(code, "//[^\n]*", "");
        bare = System.Text.RegularExpressions.Regex.Replace(bare, @"(?<![\$\w@])""(?:[^""\\\n]|\\.)*""", "\"\"");
        return [.. System.Text.RegularExpressions.Regex.Matches(bare, @"[A-Za-z_]\w*").Select(m => m.Value)];
    }
}
