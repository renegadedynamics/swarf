using System.Globalization;
using System.Text;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// Text from a document as the exported C# writes it (C9): the two only ways, so nothing a document holds (a node's name,
/// a file's name, a message, a table's key, a Text's text) can end a comment or a string and be read as code. A shared
/// <c>.swarf</c> is someone else's data, and the program made from it is built and run on the maker's machine.
/// </summary>
public static class CodeText
{
    /// <summary>
    /// Text made harmless inside a comment, a line one (<c>//</c>) or a block one (<c>/* */</c>): every line ending C#
    /// knows (CR, LF, U+0085, U+2028, U+2029) and every other control character a space, and <c>*/</c> broken, so the
    /// comment ends only where the export ends it.
    /// </summary>
    public static string Comment(string text)
    {
        var s = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            s.Append(char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c);
        }

        return s.ToString().Replace("*/", "* /", StringComparison.Ordinal);
    }

    /// <summary>
    /// Text as a C# string literal that is that text: quotes and backslashes escaped, every line ending and control
    /// character written as its escape (a literal may hold none of them as they are), so it can't be ended early.
    /// </summary>
    public static string Literal(string text)
    {
        var s = new StringBuilder(text.Length + 2).Append('"');
        foreach (var c in text)
        {
            s.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\0' => "\\0",
                _ when char.IsControl(c) || c is '\u2028' or '\u2029' => "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture),
                _ => c.ToString(),
            });
        }

        return s.Append('"').ToString();
    }
}
