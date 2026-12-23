using System.Text.RegularExpressions;
using Kerf.Swarf.Core.Values;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Every message Swarf's source writes a length into, read (owner, 23 December 2026: lengths in messages are in the
/// document's own unit): whatever stands before " mm" in a message carries its length (<see cref="InWords"/>), or it is
/// listed here with why it needn't. The list is the source's own, so a message no test makes is still held to it; the
/// messages the tests do make are checked as they are made (LengthsCarried.cs).
/// </summary>
public sealed partial class LengthsInSourceTests(ITestOutputHelper output)
{
    private static readonly string[] Projects = ["Core", "State", "App", "Assist", "Cli", "Chat", "Scene"];

    // What is written with "mm" and isn't a message, by its file and the figure's text: a drawing's text, which is in
    // millimetres as a file is; a parameter's documentation.
    private static readonly Dictionary<(string File, string Figure), string> NotMessages = new()
    {
        [("SketchNodes.Derived.cs", "(Math.Round(step, 3) + 0.0).ToString(\"0.###\", CultureInfo.InvariantCulture)")] = "a sketch's text",
        [("BuiltIn.Imports.cs", "UnscaledWidth")] = "a parameter's documentation",
        [("Boxes.cs", "Tolerance.ToString(\"G3\", System.Globalization.CultureInfo.InvariantCulture)")] = "what exported C# says; NotedAs is what the app shows",
        [("Boxes.cs", "length(Tolerance, Tolerance.ToString(\"G3\", System.Globalization.CultureInfo.InvariantCulture))")] = "written by whoever asks, InWords.Of in the app",
    };

    private static readonly Lazy<List<(string File, SyntaxNode Root)>> Sources = new(() =>
    {
        var root = Path.GetFullPath(Path.Combine(ExportSweep.Root(), "..", "..", "..")); // from tests/files/4
        return [.. Projects.SelectMany(p => Directory.EnumerateFiles(Path.Combine(root, "src", $"Kerf.Swarf.{p}"), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                        !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(f => (Path.GetFileName(f), CSharpSyntaxTree.ParseText(File.ReadAllText(f)).GetRoot()))];
    });

    /// <summary>A comment in a figure's format isn't one: "{x:G3/*&lt;*/}" writes "G3/*&lt;*/", not the figure. What is left out
    /// of exported code goes round the whole figure, with what is written instead between <c>/*=</c> and <c>=*/</c>.</summary>
    [Fact]
    public void NoFormatHasACommentInIt() =>
        Assert.Empty(Sources.Value.SelectMany(s => s.Root.DescendantNodes().OfType<InterpolationFormatClauseSyntax>().Where(f => f.ToString().Contains("/*", StringComparison.Ordinal))
            .Select(f => $"{s.File}: {f.Parent}")));

    [Fact]
    public void EveryFigureBeforeAUnitCarriesItsLength()
    {
        // What each name is declared as, anywhere: a method's body, a local's or a field's value, a deconstruction's.
        var declared = Sources.Value.SelectMany(s => s.Root.DescendantNodes().Select(n => (s.File, Said: Declares(n))).Where(d => d.Said.Name is not null))
            .ToLookup(d => d.Said.Name!, d => (d.File, d.Said.Value!));
        var found = new List<string>();
        var read = 0;
        foreach (var (file, root) in Sources.Value)
        {
            foreach (var message in root.DescendantNodes().OfType<InterpolatedStringExpressionSyntax>())
            {
                for (var i = 0; i + 1 < message.Contents.Count; i++)
                {
                    if (message.Contents[i] is not InterpolationSyntax figure || message.Contents[i + 1] is not InterpolatedStringTextSyntax after ||
                        !UnitAfter().IsMatch(after.TextToken.ValueText))
                    {
                        continue;
                    }

                    read++;
                    if (!NotMessages.ContainsKey((file, figure.Expression.ToString())) && !Carries(file, figure.Expression, declared, [], 0))
                    {
                        found.Add($"{file}:{figure.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {figure}");
                    }
                }
            }
        }

        output.WriteLine($"{read} figures read");
        Assert.True(read > 400, $"only {read} figures were found in the source, so the reading is broken");
        Assert.True(found.Count == 0, "A length is written in a message without its value (InWords.Figure), so it would read in millimetres in any document:\n" + string.Join('\n', found));
    }

    // Whether what writes a figure carries it: it says InWords itself, or asks something that does, by name, in its own
    // file first.
    private static bool Carries(string file, SyntaxNode written, ILookup<string, (string File, SyntaxNode Value)> declared, HashSet<string> asked, int deep)
    {
        var names = written.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Select(n => n.Identifier.ValueText).Distinct().ToList();
        if (names.Contains(nameof(InWords)) || names.Contains("Worded") || names.Contains("Carrying"))
        {
            return true;
        }

        if (deep > 4)
        {
            return false;
        }

        foreach (var name in names)
        {
            // The file's own first; asked again of that (a method that passes on to another file's of its name), the rest's.
            var here = declared[name].Where(d => d.File == file).ToList();
            var ask = here.Count > 0 && asked.Add($"{file}:{name}") ? here : asked.Add(name) ? [.. declared[name].Where(d => d.File != file)] : [];
            foreach (var (at, value) in ask)
            {
                if (Carries(at, value, declared, asked, deep + 1))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static (string? Name, SyntaxNode? Value) Declares(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax { ReturnType: var type } m when IsText(type) => (m.Identifier.ValueText, (SyntaxNode?)m.ExpressionBody ?? m.Body),
        LocalFunctionStatementSyntax { ReturnType: var type } m when IsText(type) => (m.Identifier.ValueText, (SyntaxNode?)m.ExpressionBody ?? m.Body),
        PropertyDeclarationSyntax { Type: var type } p when IsText(type) => (p.Identifier.ValueText, (SyntaxNode?)p.ExpressionBody ?? (SyntaxNode?)p.Initializer ?? p.AccessorList),
        VariableDeclaratorSyntax { Initializer: { } value } v => (v.Identifier.ValueText, value),
        _ => (null, null),
    };

    private static bool IsText(TypeSyntax type) => type.ToString() is var t && t.Contains("string", StringComparison.Ordinal);

    [GeneratedRegex(@"^\)? mm[²³]?(?!\w)")]
    private static partial Regex UnitAfter();
}
