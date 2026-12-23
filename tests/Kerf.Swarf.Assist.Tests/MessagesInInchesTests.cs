using System.Globalization;
using System.Text.RegularExpressions;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Every length and place a message gives is in the document's own unit (owner, 23 December 2026). Swept, never sampled:
/// each operation's kept file with each length of each of its nodes given in turn as nothing, less than nothing, tiny, large
/// and huge, so the operations refuse and warn as they can; every message is then read in millimetres and in inches, and the
/// inch one must say the same words with every figure the same length.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(100, "Every operation's file with each of its lengths given five ways (23 December 2026).")]
public sealed partial class MessagesInInchesTests(ITestOutputHelper output)
{
    private const int Slices = 12;

    private static readonly double[] Given = [0, -1, 0.0137, 77, 1e5];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<int> EverySlice() => [.. Enumerable.Range(0, Slices)];

    [Theory]
    [MemberData(nameof(EverySlice))]
    public async Task EveryMessageOfEveryOperationSaysTheSameLengthsInInches(int slice)
    {
        var (said, codes) = (0, new SortedSet<string>(StringComparer.Ordinal));
        var wrong = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root(), "operations"), "*.swarf").Order(StringComparer.Ordinal).Where((_, i) => i % Slices == slice))
        {
            var text = await File.ReadAllTextAsync(file, Token);
            // A thread's cut takes seconds each: only what refuses it, or makes it another size, is given.
            var given = text.Contains("\"op.thread\"", StringComparison.Ordinal) || text.Contains("\"threaded\"", StringComparison.Ordinal) ? Given[..2] : Given;
            var graph = GraphFile.Read(text);
            var evaluator = new Evaluator();
            foreach (var (label, changed) in Changed(graph, given).Prepend(("as kept", graph)))
            {
                var results = await evaluator.Evaluate(changed, Token);
                foreach (var (node, value) in results)
                {
                    foreach (var (code, carried) in Words(value))
                    {
                        var words = Typed().Replace(carried, "(typed)"); // what to type reads as it is typed, in any document
                        said++;
                        codes.Add(code);
                        if (Unlike(InWords.In(words, NumberUnit.Millimetre), InWords.In(words, NumberUnit.Inch)) is { } why)
                        {
                            wrong.Add($"{Path.GetFileName(file)}, {label}, node {node} ({code}): {why}");
                        }
                    }
                }
            }
        }

        output.WriteLine($"{said} messages of {codes.Count} codes: {string.Join(", ", codes)}");
        Assert.True(wrong.Count == 0, string.Join('\n', wrong.Distinct().Take(40)));
        Assert.True(said > 0, "nothing was said, so nothing was read");
    }

    [Theory]
    [MemberData(nameof(EverySlice))]
    public async Task EveryKeptProblemIsToldAnAssistantInInchesAsInMillimetres(int slice)
    {
        var wrong = new List<string>();
        var read = 0;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root(), "problems"), "*.swarf").Order(StringComparer.Ordinal).Where((_, i) => i % Slices == slice))
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(file, Token));
            var evaluator = new Evaluator(); // shared, so the model is worked out once for both
            AssistantTools In(NumberUnit unit) => new(new FileWorkspace(graph with { Settings = graph.Settings with { Length = unit } }, Path.GetFileName(file), evaluator: evaluator));
            var (mm, inch) = (In(NumberUnit.Millimetre), In(NumberUnit.Inch));
            foreach (var (what, ask) in new (string, Func<AssistantTools, Task<string>>)[]
                     {
                         ("check", t => t.Check(Token)), ("print check", t => t.PrintCheck(cancellationToken: Token)), ("fit check", t => t.FitCheck(cancellationToken: Token)),
                     })
            {
                read++;
                var (a, b) = (await Told(ask, mm), await Told(ask, inch));
                if (Unlike(a, b.Replace(InWords.InMillimetres, "", StringComparison.Ordinal), kerfs: true) is { } why)
                {
                    wrong.Add($"{Path.GetFileName(file)}, {what}: {why}");
                }
            }

            // Its C# is in millimetres whatever the document's unit: the same to the letter, warnings in its header and all.
            var results = await evaluator.Evaluate(graph, Token);
            var (codeMm, codeInch) = (Code(graph, NumberUnit.Millimetre, results), Code(graph, NumberUnit.Inch, results));
            if (codeMm != codeInch)
            {
                wrong.Add($"{Path.GetFileName(file)}: its C# isn't the same in a document in inches");
            }

            foreach (var node in graph.Nodes)
            {
                var said = await Told(t => t.Describe(node.Id.ToString(), Token), inch);
                if (said.Any(c => c is >= '\uFDD0' and <= '\uFDEF'))
                {
                    wrong.Add($"{Path.GetFileName(file)}, describing {node.Id}: a mark is left in \"{said}\"");
                }
            }
        }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong.Take(40)));
        Assert.True(read > 0);
    }

    private static string Code(Graph graph, NumberUnit unit, IReadOnlyDictionary<NodeId, Value> results)
    {
        try
        {
            return CSharpExport.Export(graph with { Settings = graph.Settings with { Length = unit } }, results: results);
        }
        catch (ExportException e)
        {
            return InWords.Plain(e.Message);
        }
    }

    private static async Task<string> Told(Func<AssistantTools, Task<string>> ask, AssistantTools tools)
    {
        try
        {
            return await ask(tools);
        }
        catch (AssistException e)
        {
            return e.Message;
        }
    }

    // A graph with each of its top level's lengths given each way in turn.
    private static IEnumerable<(string Label, Graph Graph)> Changed(Graph graph, double[] given)
    {
        foreach (var node in graph.Nodes)
        {
            foreach (var (name, argument) in node.Arguments)
            {
                if (argument is not Literal { Value: NumberValue { Dimension: Dimension.Length } })
                {
                    continue;
                }

                foreach (var x in given)
                {
                    yield return ($"{node.Operation}'s {name} {x.ToString(CultureInfo.InvariantCulture)}", graph.Replace(node.WithArgument(name, new Literal(new NumberValue(x, Dimension.Length)))));
                }
            }
        }
    }

    // Every message of a value, as it carries its lengths.
    private static IEnumerable<(string Code, string Words)> Words(Value value)
    {
        if (value is ErrorValue e)
        {
            yield return (e.Code, e.Carrying.Message);
            if (e.Carrying.Try is { } what)
            {
                yield return (e.Code, what);
            }

            foreach (var place in e.Where)
            {
                yield return (e.Code, place.Carrying);
            }
        }

        foreach (var notice in value.Warnings)
        {
            yield return (notice.Code, notice.Carrying.Message);
            if (notice.Carrying.Try is { } what)
            {
                yield return (notice.Code, what);
            }

            foreach (var place in notice.Where)
            {
                yield return (notice.Code, place.Carrying);
            }
        }
    }

    /// <summary>Why an inch message isn't its millimetre one in inches; null where it is: no mark left in either, no figure
    /// left in millimetres, the same words between the figures, and each figure the same length, as near as both round.</summary>
    /// <remarks>Where <paramref name="kerfs"/>, a line of Kerf's own words is as Kerf said it, so is left out.</remarks>
    internal static string? Unlike(string mm, string inch, bool kerfs = false)
    {
        if (kerfs)
        {
            (mm, inch) = (Kerfs().Replace(mm, "Kerf: "), Kerfs().Replace(inch, "Kerf: "));
        }

        if ((mm + inch).Any(c => c is >= '\uFDD0' and <= '\uFDEF'))
        {
            return $"a mark is left in \"{mm}\" or \"{inch}\"";
        }

        if (!Blank(mm, "mm").Equals(Blank(inch, "in"), StringComparison.Ordinal))
        {
            return $"\"{inch}\" isn't \"{mm}\" in inches";
        }

        // A plain figure beside a length shares its unit or has none, so each is either the same or 25.4 (squared, cubed) times it.
        var (a, b) = (Figures().Matches(mm), Figures().Matches(inch));
        for (var i = 0; i < a.Count; i++)
        {
            var (x, y) = (Number(a[i]), Number(b[i]));
            if (a[i].Value != b[i].Value && !Enumerable.Range(1, 3).Any(p => Math.Abs(x - y * Math.Pow(25.4, p)) <= (Step(a[i]) + Step(b[i]) * Math.Pow(25.4, p)) * 1.01))
            {
                return $"{b[i].Value} isn't {a[i].Value} in inches: \"{inch}\", \"{mm}\"";
            }
        }

        // Each figure before a unit was a length, so was changed, but for nothing, which is nothing in any unit.
        var units = Lengths().Matches(mm);
        return units.Count > 0 && mm == inch && units.Any(u => u.Groups["figure"].Value.TrimStart('-') != "0") ? $"\"{mm}\" reads the same in inches" : null;
    }

    private static string Blank(string words, string unit) => Figures().Replace(Regex.Replace(words, $@"(?<=[\d)]) {unit}(?=[²³]|\b)", " u"), "#");

    private static double Number(Match m) => double.Parse(m.Value, CultureInfo.InvariantCulture);

    private static double Step(Match m) => m.Value.IndexOf('.') is >= 0 and var at ? Math.Pow(10, at + 1 - m.Value.Length) : 1;

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Path.Combine(dir.FullName, "tests", "files", "4") is var at && Directory.Exists(at))
            {
                return at;
            }
        }

        throw new DirectoryNotFoundException("No tests/files/4 folder above the tests.");
    }

    [GeneratedRegex(@"Kerf: .*")]
    private static partial Regex Kerfs();

    // A figure marked as typed (InWords.AsTyped), its mark's last figure 5.
    [GeneratedRegex("\uFDD0[^\uFDD0-\uFDD2]*\uFDD1[^\uFDD0-\uFDD2]*5\uFDD2")]
    private static partial Regex Typed();

    [GeneratedRegex(@"-?\d+(?:\.\d+)?")]
    private static partial Regex Figures();

    [GeneratedRegex(@"(?<figure>-?\d+(?:\.\d+)?)\)? mm")]
    private static partial Regex Lengths();
}
