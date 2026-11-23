using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Text from a document written into the exported C# (C9) is never code: a string holding every line ending C# knows,
/// a comment's end, a quote and an interpolation's brace, put in every place the export writes a document's text (a
/// node's name, a suppressed node's, a picture's and a mesh's file name, the warnings it gives, a Text's text and font, a
/// Choice node's key), gives a program of the same shape, statement for statement, as the same document with plain
/// strings. Before (the review of 23 November 2026), a picture's file name holding U+2028 ended its comment and what
/// followed was code.
/// </summary>
public sealed class ExportTextTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Hostile = "a\u2028System.Console.WriteLine(\"P\");\u2029int qzq = 1;\u0085*/ static void Qzq() { } /* \"); class Zqz { } // {x}\r\n#error no\n";

    private static async Task<string> Code(string text)
    {
        var box = Box(10, 10, 10).Named("plate");
        var off = Box(5, 5, 5) with { Name = text + " spare", Suppressed = true };
        var picture = Node(BuiltIn.ImportImageId, ("file", new Literal(ImportFiles.Embedded(text + ".png", ReferenceImageTests.PngHeader(10, 10)))));
        var mesh = Node(BuiltIn.ImportMeshId, ("file", new Literal(ImportFiles.Embedded(text + ".stl", ImportTests.BoxStl()))));
        var words = Node("sketch.text", ("text", new Literal(new TextValue(text))), ("font", new Literal(new TextValue(text))));
        var choice = Node(BuiltIn.ChoiceNode, ("value", new Literal(new ChoiceValue(text) { Of = [text, "b"] })));
        var graph = Graph.Of(off, mesh, words, picture, choice, box);
        graph = graph.Replace(graph[picture.Id] with { Name = text });
        var results = await new Evaluator().Evaluate(graph, Token);
        return CSharpExport.Export(graph, results: results);
    }

    // The program's shape: its syntax nodes' kinds in order, and its directives; what a string or a comment holds is no node.
    private static IReadOnlyList<SyntaxKind> Shape(string code)
    {
        var root = CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);
        var directives = root.DescendantTrivia().Where(t => t.IsDirective).Select(t => t.Kind());
        return [.. root.DescendantNodes().Select(n => n.Kind()), .. directives];
    }

    [Fact]
    public async Task A_documents_text_in_every_place_the_export_writes_it_is_never_code()
    {
        var plain = await Code("ok");
        var hostile = await Code(Hostile);
        Assert.Equal(Shape(plain), Shape(hostile));
        var tree = CSharpSyntaxTree.ParseText(hostile, cancellationToken: Token);
        Assert.DoesNotContain(tree.GetRoot(Token).DescendantTokens(), t => t.ValueText is "Qzq" or "Zqz" or "qzq"); // words no program of Swarf's uses
        Assert.DoesNotContain(tree.GetDiagnostics(Token), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void A_comment_and_a_literal_hold_any_text_as_text()
    {
        Assert.Equal("a b c d e* /", CodeText.Comment("a\u2028b\u2029c\u0085d\re*/"));
        var literal = CodeText.Literal(Hostile);
        var parsed = SyntaxFactory.ParseExpression(literal);
        Assert.Equal(SyntaxKind.StringLiteralExpression, parsed.Kind());
        Assert.Equal(Hostile, ((Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax)parsed).Token.ValueText);
        Assert.Equal(literal, Results.String(Hostile));
    }
}
