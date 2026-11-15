using System.Globalization;
using System.Text;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Export;

/// <summary>A sheet that can't be exported, saying which row and why.</summary>
public sealed class ExportException(string message) : Exception(message);

/// <summary>
/// Exports a sheet as readable C# over Kerf.Modeling (C9): one row is one statement (<c>var topEdges = …;</c>), named
/// as the row is, and the sheet one static method returning the last row's result. It compiles and gives the sheet's
/// result; the tests check both. One-way: importing C# isn't a goal.
/// </summary>
public static class CSharpExport
{
    public static string Export(Sheet sheet, string className = "Model", Registry? registry = null)
    {
        registry ??= Registry.Default;
        if (sheet.Rows.Count == 0)
        {
            throw new ExportException("An empty sheet has nothing to export.");
        }

        var identifiers = Identifiers(sheet, registry);
        var body = new StringBuilder();
        string? lastType = null;
        for (var i = 0; i < sheet.Rows.Count; i++)
        {
            var row = sheet.Rows[i];
            var operation = registry.Find(row.Operation) ?? throw new ExportException($"Row {i + 1}: there is no operation \"{row.Operation}\".");
            var expression = Expression(operation, row.Arguments, i, sheet, identifiers, registry, $"Row {i + 1}");
            lastType = TypeOf(operation.Output);
            body.Append("        ").Append(lastType).Append(' ').Append(identifiers[row.Id]).Append(" = ").Append(expression).AppendLine(";");
        }

        var code = new StringBuilder();
        code.AppendLine("// Exported from a Swarf sheet: one statement a row, in the sheet's order.");
        code.AppendLine("using System.Linq;");
        code.AppendLine("using Kerf;");
        code.AppendLine("using Kerf.Geometry;");
        code.AppendLine("using Kerf.Modeling;");
        code.AppendLine("using Kerf.Topology;");
        code.AppendLine("using static Kerf.Modeling.Operations;");
        code.AppendLine();
        code.Append("public static class ").AppendLine(Identifier(className, "Model", pascal: true));
        code.AppendLine("{");
        code.Append("    public static ").Append(lastType).AppendLine(" Build()");
        code.AppendLine("    {");
        code.Append(body);
        code.Append("        return ").Append(identifiers[sheet.Rows[^1].Id]).AppendLine(";");
        code.AppendLine("    }");
        code.AppendLine("}");
        return code.ToString();
    }

    private static string Expression(Operation operation, IReadOnlyDictionary<string, Argument> arguments, int index, Sheet sheet,
                                     Dictionary<RowId, string> identifiers, Registry registry, string where)
    {
        if (arguments.Keys.FirstOrDefault(k => operation.Parameter(k) is null) is { } unknown)
        {
            throw new ExportException($"{where}: {operation.DisplayName} has no parameter \"{unknown}\".");
        }

        var expressions = new Dictionary<string, string>(StringComparer.Ordinal);
        var literals = new Dictionary<string, Value>(StringComparer.Ordinal);
        foreach (var parameter in operation.Parameters)
        {
            // A default is written out, so the code says everything the sheet means.
            var argument = arguments.GetValueOrDefault(parameter.Name) ??
                           (parameter.Default is { } d ? new Literal(d) : throw new ExportException($"{where}: {operation.DisplayName} needs {parameter.DisplayName}."));
            if (argument is Literal literal)
            {
                literals[parameter.Name] = literal.Value;
            }

            expressions[parameter.Name] = argument switch
            {
                Literal l => Literal(l.Value, where),
                Above when index == 0 => throw new ExportException($"{where}: {parameter.DisplayName} takes the row above, but this is the first row."),
                Above => identifiers[sheet.Rows[index - 1].Id],
                RowReference r => Reference(r, index, sheet, identifiers, where),
                Call c => Expression(registry.Find(c.Operation) ?? throw new ExportException($"{where}: there is no operation \"{c.Operation}\"."),
                                     c.Arguments, index, sheet, identifiers, registry, where),
                _ => throw new ExportException($"{where}: an argument of an unknown kind."),
            };
        }

        return operation.Export(new ExportInputs(expressions, literals));
    }

    private static string Reference(RowReference r, int index, Sheet sheet, Dictionary<RowId, string> identifiers, string where)
    {
        var target = sheet.IndexOf(r.Row);
        return target >= 0 && target < index
            ? identifiers[r.Row]
            : throw new ExportException($"{where}: refers to a row that isn't above it.");
    }

    // Choices are written bare (the operation turns "Z" into Axis.Z); the rest as C# literals.
    private static string Literal(Value value, string where) => value switch
    {
        NumberValue n => Results.CSharp(n.Number),
        BooleanValue b => b.Boolean ? "true" : "false",
        TextValue t => StringLiteral(t.Text),
        ChoiceValue c => c.Choice,
        VectorValue v => $"new Vector3D({Results.CSharp(v.X)}, {Results.CSharp(v.Y)}, {Results.CSharp(v.Z)})",
        _ => throw new ExportException($"{where}: a {value.Kind} can't be written as a literal."),
    };

    private static string TypeOf(ValueKind kind) => kind switch
    {
        ValueKind.Number => "double",
        ValueKind.Boolean => "bool",
        ValueKind.Text => "string",
        ValueKind.Vector => "Vector3D",
        ValueKind.Part => "Part",
        ValueKind.Edges => "ShapeList<Edge>",
        ValueKind.Faces => "ShapeList<Face>",
        _ => "var",
    };

    // Every row's identifier: its name made a C# identifier, or its operation's stem and a number; all different.
    private static Dictionary<RowId, string> Identifiers(Sheet sheet, Registry registry)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var result = new Dictionary<RowId, string>();
        foreach (var row in sheet.Rows.Where(r => r.Name is not null))
        {
            result[row.Id] = Unique(Identifier(row.Name!, "row"), taken, numberFirst: false);
        }

        foreach (var row in sheet.Rows.Where(r => r.Name is null))
        {
            var stem = registry.Find(row.Operation)?.NameStem ?? "row";
            result[row.Id] = Unique(Identifier(stem, "row"), taken, numberFirst: true);
        }

        return result;
    }

    private static string Unique(string stem, HashSet<string> taken, bool numberFirst)
    {
        var candidate = numberFirst ? stem + "1" : stem;
        for (var n = numberFirst ? 2 : 2; !taken.Add(candidate); n++)
        {
            candidate = stem + n.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    /// <summary>
    /// A name as a C# identifier: words joined in camel case (<c>top edges</c> → <c>topEdges</c>), or Pascal case for a
    /// type (<c>Top edges</c> → <c>TopEdges</c>); keywords escaped.
    /// </summary>
    public static string Identifier(string name, string fallback, bool pascal = false)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var c in name)
        {
            if (char.IsLetterOrDigit(c) || c == '_')
            {
                word.Append(c);
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        if (words.Count == 0)
        {
            return fallback;
        }

        var first = pascal ? char.ToUpperInvariant(words[0][0]) : char.ToLowerInvariant(words[0][0]);
        var id = new StringBuilder(first + words[0][1..]);
        foreach (var w in words.Skip(1))
        {
            id.Append(char.ToUpperInvariant(w[0])).Append(w[1..]);
        }

        var s = id.ToString();
        if (char.IsDigit(s[0]))
        {
            s = "_" + s;
        }

        return Keywords.Contains(s) ? "@" + s : s;
    }

    // C#'s reserved keywords, and var (a row named "var" would read badly), which take an @ as identifiers.
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
        "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
        "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof",
        "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint",
        "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while", "var",
    };

    /// <summary>Text as a C# string literal.</summary>
    private static string StringLiteral(string text)
    {
        var s = new StringBuilder("\"");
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
                _ when char.IsControl(c) => "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture),
                _ => c.ToString(),
            });
        }

        return s.Append('"').ToString();
    }
}
