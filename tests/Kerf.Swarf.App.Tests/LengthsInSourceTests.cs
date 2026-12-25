using Kerf.Swarf.Core.Values;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using static Kerf.Swarf.App.Tests.MessageSource;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every message Swarf's source writes a length into, read (owner, 23 December 2026: lengths in messages are in the
/// document's own unit): each length carries its value (<see cref="InWords"/>), or is listed here with why it needn't. The
/// list is of the source as it stands, so a message no test makes is still held to it; the messages the tests do make are
/// checked as they are made and as they are shown (LengthsCarried.cs). It is here, not in Core's tests, as only these have
/// everything Swarf's projects are compiled with.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(60, "All of Swarf's source compiled and read with its types: 16 s alone, up to 60 s on a loaded machine (23 December 2026).")]
public sealed class LengthsInSourceTests(ITestOutputHelper output)
{
    private const string Drawing = "a sketch's text, in millimetres as a drawing is",
        Code = "C# or a file's own text, in millimetres",
        Typing = "what to type, as it is typed, whatever the document's unit",
        Standard = "a standard's own figure, as its table has it",
        Sample = "a sample's or the guide's own arguments, as they are typed",
        Direction = "a direction, no length",
        Written = "written by whoever shows it: InWords.Of from the app",
        Grid = "the ground grid's squares, a millimetre's in any document",
        WithUnit = "written with its unit by what it calls (Figure, Settings.Show)",
        Said = "taken from the state, a report or an exception said in the document's unit already (AppState.ResultOf, In)";

    /// <summary>What needn't carry its length: by rule, file and member (null for all of a file), and why.</summary>
    private static readonly (string Rule, string File, string? Member, string Why)[] Allowed =
    [
        (ALength, "Drawing.cs", "Rectangle", Drawing), (APlace, "Drawing.cs", null, Drawing),
        (AFigure, "SketchNodes.Derived.cs", "DerivedWords", Drawing), (APlace, "SketchNodes.cs", "Point", Drawing), (AFigure, "SketchNodes.cs", "PointWithUnits", Drawing),
        (AFigure, "Starters.cs", null, Drawing), (APlace, "Starters.cs", "P", Drawing), (APlace, "Commands.HoleHere.cs", "HoleLines", Drawing),
        (APlace, "SketchCommands.cs", "P", Drawing), (APlace, "NodeText.cs", "InSketch", Drawing), (AFigure, "SketchCommands.Fillet.cs", "Fillet", Drawing), (AFigure, "SketchCommands.Patterns.cs", "Placed", Drawing),
        (AFigure, "SketchCommands.Constraints.cs", "Dimension", Drawing), (AQuote, "Inspector.Planes.cs", "PlaneEditor", Said),
        (ADetail, "Problems.cs", "Of", Said), (ADetail, "Problems.cs", "Warned", Said),
        (AFigure, "Editors.cs", "Shown", Typing), (ALength, "Editors.cs", "Shown", Typing), (ALength, "Expressions.cs", null, Typing), (AFigure, "Expressions.cs", null, Typing),
        (ALength, "ArgumentText.cs", null, Typing), (AFigure, "ArgumentText.cs", "BareLengthRefused", Typing), (ALength, "McpTools.cs", null, Typing), (ALength, "ChatTools.cs", "Specs", Typing),
        (ALength, "Program.cs", "Usage", Typing), (ALength, "Program.cs", "Pairs", Typing), (ALength, "AssistantTools.cs", "Input", Typing), (ALength, "AssistantTools.cs", "StarterDrawing", Typing),
        (ALength, "GraphPanel.Header.cs", "VectorDefault", Typing),
        (ALength, "Tables.cs", "Threads", Standard), (ALength, "Tables.cs", "Nuts", Standard),
        (ALength, "Examples.Gridfinity.cs", null, Sample), (ALength, "Examples.Samples.cs", null, Sample), (ALength, "DocScenes.cs", null, Sample),
        (APlace, "CSharpExport.cs", null, Code), (AQuote, "CSharpExport.cs", "Warned", Code), (AFigure, "Outlines.cs", "Svg", Code), (AFigure, "Boxes.cs", "Noted", Code),
        (AFigure, "Boxes.cs", "NotedAs", Written), (AFigure, "PrinterBed.cs", null, Written),
        (APlace, "Planes.cs", "Direction", Direction), (APlace, "PrintFace.cs", "Describe", Direction), (APlace, "Pictures.cs", "Sided", Direction),
        (APlace, "KeptWays.cs", "Words", Direction), (APlace, "Selectors.cs", "Of", Direction), (APlace, "AssistantTools.cs", "D", Direction), (APlace, "Inspector.cs", "Along", Direction),
        (APlace, "BuiltIn.Imports.cs", "Picture", "a place on a picture, in its pixels"),
        (APlace, "Crossings.cs", "At", "each of its figures has its unit"), (APlace, "AssistantTools.Sketch.cs", "P", "the list's heading says the unit"),
        (ALength, "ModelView.cs", "ModelView", Grid), (ALength, "ModelView.cs", "SurroundingsCommands", Grid),
        (AFigure, "Value.cs", "Summary", "a value in millimetres; Worded carries it"), (AQuote, "Value.cs", "Summary", "a value in millimetres; Worded carries it"),
        (AQuote, "AssemblyValue.cs", "Summary", "a value in millimetres; Worded carries it"), (AFigure, "NumberUnit.cs", "Show", "what is taken out of a summary, for the same in the unit"),
        (ALimit, "Joints.cs", "Value", WithUnit), (ALimit, "AssistantTools.cs", "Limits", WithUnit), (APlace, "AssistantTools.cs", "Limits", WithUnit),
        (AQuote, "SketchMarks.cs", null, Said), (AQuote, "Problems.cs", null, Said), (AQuote, "PrintChecks.cs", "Text", Said), (AQuote, "FitChecks.cs", "Text", Said),
        .. Of(AQuote, "AssistantTools.cs", Said, "Result", "Detail", "Measured", "Check", "PrintCheck", "FitCheck", "Summary", "Import", "Selecting", "Remember", "Export"), (AQuote, "MainView.Imports.cs", null, Said), .. Of(AQuote, "MainView.Files.cs", Said, "WriteExportAsync", "SayExported"), (AQuote, "Announcements.cs", "Try", Said),
        (AQuote, "ModelView.cs", "DragFaces", Said), (AQuote, "ProblemsPanel.cs", "CheckAsync", Said), (AQuote, "GraphPanel.cs", "RowWords", Said), (AQuote, "FitPanel.cs", "Show", Said),
        (AQuote, "GraphPanel.Header.cs", "PreviewChoice", Said), .. Of(AQuote, "PrintPanel.cs", Said, "Show", "Finding"), (AQuote, "ChoosingBar.cs", "Show", Said), (AQuote, "Exports.cs", "Listed", Said),
    ];

    private static IEnumerable<(string, string, string?, string)> Of(string rule, string file, string why, params string[] members) => members.Select(m => (rule, file, (string?)m, why));

    private static readonly string[] Projects = ["Core", "Scene", "State", "Assist", "Chat", "Cli", "Viewer", "Theme", "App", "Desktop"];

    private static readonly Lazy<List<(string Project, List<(string File, string Text)> Files)>> Sources = new(() =>
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Swarf.slnx")))
        {
            root = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar))!;
        }

        string Of(string project, string file = "") => Path.Combine(root, "src", $"Kerf.Swarf.{project}", file);
        var made = new[] { "obj", "bin" }.Select(d => $"{Path.DirectorySeparatorChar}{d}{Path.DirectorySeparatorChar}").ToArray();
        return [.. Projects.Select(p => (p, Directory.EnumerateFiles(Of(p), "*.cs", SearchOption.AllDirectories).Where(f => !made.Any(f.Contains))
            .Concat(p == "Core" ? [Of("Scene", "Boxes.cs")] : []).Select(f => (f, File.ReadAllText(f))).ToList()))];
    });

    [Fact]
    public void EveryLengthInAMessageCarriesItsValue()
    {
        var source = new MessageSource(Sources.Value.Select(p => (p.Project, p.Files.AsEnumerable())));
        var found = source.Wrong();
        output.WriteLine($"{source.Read} figures read, {found.Count} listed");
        Assert.True(source.Read > 500, $"only {source.Read} figures were found in the source, so the reading is broken");
        static bool Is((string Rule, string File, string? Member, string Why) a, Found f) => a.Rule == f.Rule && a.File == f.File && (a.Member is null || a.Member == f.Member);
        var wrong = found.Where(f => !Allowed.Any(a => Is(a, f))).ToList();
        Assert.True(wrong.Count == 0, "A length in a message that isn't carried (InWords), so it would read in millimetres in any document:\n" + string.Join('\n', wrong));
        var gone = Allowed.Where(a => !found.Any(f => Is(a, f))).Select(a => $"{a.Rule}, {a.File}, {a.Member}").ToList();
        Assert.True(gone.Count == 0, "Listed, and no longer in the source:\n" + string.Join('\n', gone));
    }

    /// <summary>A comment in a figure's format isn't one: "{x:G3/*&lt;*/}" writes "G3/*&lt;*/", not the figure. What is left out
    /// of exported code goes round the whole figure, with what is written instead between <c>/*=</c> and <c>=*/</c>.</summary>
    [Fact]
    public void NoFormatHasACommentInIt() =>
        Assert.Empty(Sources.Value.SelectMany(p => p.Files).SelectMany(s => CSharpSyntaxTree.ParseText(s.Text).GetRoot().DescendantNodes().OfType<InterpolationFormatClauseSyntax>()
            .Where(f => f.ToString().Contains("/*", StringComparison.Ordinal)).Select(f => $"{Path.GetFileName(s.File)}: {f.Parent}")));

    // The guard itself, on each way a message can be written wrong, and right. Another file has a helper of each name that
    // carries, which the first guard took for these (the review of 23 December 2026).
    private static List<Found> Read(string method) => new MessageSource([("Core", [("Messages.cs", $$"""
        namespace Kerf.Swarf.Core.Values;
        public static class InWords
        {
            public static string Figure(double mm, string text, int? places = null, bool? up = null) => text;
            public static string Length(double mm, string text) => text;
            public static string Alone(string text, int power = 1) => text;
            public static string Fixed(string words) => words;
            public static string AsTyped(string words) => words;
        }
        public sealed record Error(string Code, string Message) { public (string Message, string? Try) Carrying => (Message, null); public string? Try => null; public string? Detail { get; init; } public string? CarryingDetail => Detail; }
        public static class Elsewhere
        {
            static string F(double x) => InWords.Figure(x, x.ToString());
            static string Say(double x) => InWords.Figure(x, x.ToString());
            static string Use(double x) => $"{F(x)} mm and {Say(x)} mm";
        }
        public static class Subject
        {
            const string Kept = "0.01 mm will do", Loose = "0.02 mm will do";
            static string C(double x) => InWords.Figure(x, x.ToString("0.###"));
            static string F(double x) => x.ToString("0.###");
            static (string A, string B) Two(double a, double b) => (C(a), C(b));
            static (string A, string B) Bare(double a, double b) => (F(a), F(b));
            static string Tried => InWords.Fixed(Kept);
            static string Try(double x, double y, Error e, string name, double[] ps)
            {
                {{method}}
            }
        }
        """)])]).Wrong();

    [Theory]
    [InlineData(AFigure, "return $\"It is {x:0.###} mm.\";")]
    [InlineData(AFigure, "return $\"It is {x}mm.\";")]
    [InlineData(AFigure, "return $\"It is {x} millimetres.\";")]
    [InlineData(AFigure, "return $\"It is {x} mm² of {name}.\";")]
    [InlineData(AFigure, "return $\"It is {x} mm³.\";")]
    [InlineData(AFigure, "return $\"It is {x}\\u00A0mm.\";")]
    [InlineData(AFigure, "return \"It is \" + x + \" mm\";")]
    [InlineData(AFigure, "return \"It is \" + x + \" mm² of it\";")]
    [InlineData(AFigure, "return x.ToString(\"0.##\") + \" mm³\";")]
    [InlineData(AFigure, "return string.Format(\"It is {0} mm\", x);")]
    [InlineData(AFigure, "return string.Format(\"It is {0:0.##}\\u00A0mm³\", x);")]
    [InlineData(AFigure, "return new System.Text.StringBuilder().Append(x).Append(\" mm\").ToString();")]
    [InlineData(AFigure, "return $\"It is {F(x)} mm.\";")]
    [InlineData(AFigure, "var said = F(x); return $\"It is {said} mm.\";")]
    [InlineData(AFigure, "string Say(double v) => v.ToString(); return $\"It is {Say(x)} mm.\";")]
    [InlineData(AFigure, "return $\"It is {F(x)} × {C(y)} mm.\";")]
    [InlineData(AFigure, "return $\"It is {(x > 1 ? C(x) : F(x))} mm.\";")]
    [InlineData(AFigure, "var (a, b) = Bare(x, y); return $\"It is {a} mm.\";")]
    [InlineData(AFigure, "return $\"It is {Bare(x, y).B} mm.\";")]
    [InlineData(AFigure, "return $\"It is {F(x) + InWords.Alone(\"\")} mm.\";")]
    [InlineData(ALength, "return \"Move it 0.01 mm.\";")]
    [InlineData(ALength, "return \"Move it 0.01mm.\";")]
    [InlineData(ALength, "return \"Move it a hundredth of a millimetre.\";")]
    [InlineData(ALength, "return $\"Move {name} 0.01\\u00A0mm.\";")]
    [InlineData(ALength, "return Loose;")]
    [InlineData(APlace, "return $\"It is at ({F(x)}, {F(y)}).\";")]
    [InlineData(APlace, "return $\"It is at ({x:0.##}, {y:0.##}, {x:0.##}), there.\";")]
    [InlineData(AQuote, "return $\"It failed: {e.Message}\";")]
    [InlineData(AQuote, "return $\"It failed: {(e.Try is { } t ? t : e.Message)}\";")]
    [InlineData(AQuote, "return \"It failed: \" + e.Message;")]
    [InlineData(AQuote, "return e.Message + \" Try again.\";")]
    [InlineData(AQuote, "return string.Concat(\"It failed: \", e.Message);")]
    [InlineData(AQuote, "return string.Format(\"It failed: {0}\", e.Message);")]
    [InlineData(AQuote, "var m = e.Message; return $\"It failed: {m}\";")]
    [InlineData(AQuote, "var m = e.Try ?? e.Message; return \"It failed: \" + m;")]
    [InlineData(AFigure, "const string unit = \" mm\"; return \"It is \" + F(x) + unit;")]
    [InlineData(AFigure, "const string unit = \"mm\"; return $\"It is {F(x)} {unit}.\";")]
    [InlineData(AFigure, "return $\"It is {F(x)} {(x > 1 ? \"mm\" : \"mm²\")}.\";")]
    [InlineData(AFigure, "return string.Concat(\"It is \", F(x), \" mm\");")]
    [InlineData(APlace, "return \"It is at (\" + F(x) + \", \" + F(y) + \")\";")]
    [InlineData(ALimit, "return $\"Give at least {F(x)}.\";")]
    [InlineData(ALimit, "return $\"Give {name} no more than {x:0.##}, or less.\";")]
    [InlineData(ADetail, "_ = new Error(\"a\", \"b\") { Detail = e.Detail }; return \"\";")]
    [InlineData(ADetail, "_ = e with { Detail = e.Detail ?? name }; return \"\";")]
    public void TheGuardFindsAMessageWrittenWrong(string rule, string method) =>
        Assert.Contains(rule, Read(method).Where(f => f.Member is "Try" or "Say" or "Loose" or "Kept").Select(f => f.Rule));

    [Theory]
    [InlineData("return $\"It is {C(x)} mm.\";")]
    [InlineData("return $\"It is {InWords.Figure(x, F(x))} mm.\";")]
    [InlineData("return $\"It is {C(x)} × {C(y)} mm³.\";")]
    [InlineData("return $\"{name}, {C(x)} mm wide.\";")]
    [InlineData("return \"It is \" + C(x) + \" mm\";")]
    [InlineData("var said = x > 1 ? C(x) : C(y); return $\"It is {said} mm.\";")]
    [InlineData("var (a, b) = Two(x, y); return $\"It is {a} mm, not {b} mm.\";")]
    [InlineData("return $\"It is {Two(x, y).B} mm.\";")]
    [InlineData("return new System.Text.StringBuilder().Append(C(x)).Append(\" mm\").ToString();")]
    [InlineData("return InWords.Fixed(\"Move it 0.01 mm.\");")]
    [InlineData("return Tried;")]
    [InlineData("return InWords.AsTyped(\"40 mm\");")]
    [InlineData("return $\"It is at ({C(x)}, {C(y)}) mm.\";")]
    [InlineData("return InWords.Alone($\"({C(x)}, {C(y)})\");")]
    [InlineData("return $\"It failed: {e.Carrying.Message}\";")]
    [InlineData("return $\"It turns {F(x)}° and has {name}.\";")]
    [InlineData("return $\"{ps.Length}, {name} mm\";")]
    [InlineData("return $\"({ps.Length}, {name.Length}) of them\";")]
    [InlineData("return \"(\" + ps.Length + \", \" + name.Length + \") of them\";")]
    [InlineData("const string unit = \"mm\"; return $\"It is {C(x)} {unit}.\";")]
    [InlineData("return string.Concat(\"It is \", C(x), \" mm\");")]
    [InlineData("return \"It is at (\" + C(x) + \", \" + C(y) + \") mm\";")]
    [InlineData("return \"It failed: \" + e.Carrying.Message;")]
    [InlineData("var m = e.Message; return m.Length > 3 ? \"long\" : \"short\";")]
    [InlineData("return $\"Give at least {ps.Length}, or at least {C(x)} mm, at least {F(x)}° or at least {InWords.Length(x, F(x))}.\";")]
    [InlineData("_ = new Error(\"a\", \"b\") { Detail = e.CarryingDetail }; return \"\";")]
    public void TheGuardPassesAMessageWrittenRight(string method) =>
        Assert.DoesNotContain(Read(method), f => f.Member != "Loose");
}
