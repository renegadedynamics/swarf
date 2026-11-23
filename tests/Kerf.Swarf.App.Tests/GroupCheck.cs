using System.Security.Cryptography;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Tests;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a maker sees of a graph, compared before and after Group these (the independent review of 23 November 2026, kept):
/// every node's value and warning codes, the graph's result, the view, the STL, 3MF and STEP bytes and their notices, the
/// print checks, and the exported C# built; and Ungroup back to the file byte for byte. What is said is compared by its
/// codes, not its words: an unnamed node is called by its place, which grouping moves into the group ("node 2, nodes 1"
/// where it was "node 2"), as the directing session accepted (the review's N2 and N3; C15).
/// </summary>
internal static class GroupCheck
{
    public static readonly Registry R = Registry.Default;

    /// <summary>A graph opened, with its own results.</summary>
    public static async Task<AppState> Known(Graph g)
    {
        var s = Commands.Opened(g, "check.swarf");
        var r = await new Evaluator().Evaluate(g, TestContext.Current.CancellationToken);
        return s with { Results = r, ResultsOf = g };
    }

    public static string Export(AppState s, ShapeFormat f)
    {
        try
        {
            var file = Exports.Write(s, f);
            var data = file.Data;
            // A 3MF names its bodies, an unnamed node's by its place, which grouping moves (C15): compared without names.
            if (f == ShapeFormat.ThreeMf)
            {
                data = Unnamed(data);
            }

            if (f == ShapeFormat.Step)
            {
                // Drop the header's date line, if any.
                var text = System.Text.Encoding.UTF8.GetString(data);
                text = string.Join("\n", text.Replace("\r\n", "\n").Split('\n').Where(l => !l.StartsWith("FILE_NAME", StringComparison.Ordinal)));
                data = System.Text.Encoding.UTF8.GetBytes(text);
            }

            return Convert.ToHexString(SHA256.HashData(data))[..16] + " | " + string.Join(" / ", file.Warnings.Select(w => w.Code));
        }
        catch (ShapeExportException e)
        {
            return "refused " + e.Code;
        }
    }

    // A 3MF's model with every name attribute taken out.
    private static byte[] Unnamed(byte[] data)
    {
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(data), System.IO.Compression.ZipArchiveMode.Read);
        var text = new System.Text.StringBuilder();
        foreach (var entry in zip.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
        {
            using var reader = new StreamReader(entry.Open());
            text.Append(entry.FullName).Append('\n').Append(System.Text.RegularExpressions.Regex.Replace(reader.ReadToEnd(), " name=\"[^\"]*\"", ""));
        }

        return System.Text.Encoding.UTF8.GetBytes(text.ToString());
    }

    public static string Print(AppState s)
    {
        try
        {
            var report = PrintChecks.Run(s, State.Printer.Default);
            return string.Join(",", report.Findings.Select(f => f.Code)) + $" | {report.Items.Count} items, {report.LeftOut.Count} left out | " +
                   report.Orientation.Said + " " + report.Orientation.Doubt;
        }
        catch (Exception e) when (e is ShapeExportException or PrintCheckException)
        {
            return "refused: " + (e is ShapeExportException x ? x.Code : e.GetType().Name);
        }
    }

    public static string View(AppState s)
    {
        var shown = Shown.For(s);
        var pictures = ReferenceImages.Shown(s).Count;
        if (shown is null)
        {
            return $"nothing; {pictures} pictures";
        }

        return $"{string.Join(",", shown.Items.Select(i => i.Node?.Value ?? i.Id))}; {pictures} pictures; way up {PrintFace.Of(s).Said} {PrintFace.Of(s).Doubt}";
    }

    public static IEnumerable<string> Warnings(Value? v) => (OffValue.Shown(v)?.Warnings ?? []).Select(w => w.Code).Order(StringComparer.Ordinal);

    /// <summary>Every difference a maker could see between two graphs, the second grouped from the first: each node's
    /// value and warnings (but those holding the run), the graph's result, the view, STL, 3MF, STEP, the print checks.</summary>
    public static async Task<List<string>> Differences(Graph before, Graph after, IReadOnlySet<NodeId> skip, bool exports = true, bool print = true)
    {
        var a = await Known(before);
        var b = await Known(after);
        var out_ = new List<string>();
        foreach (var node in before.EveryNode().Where(n => !skip.Contains(n.Id)))
        {
            var x = a.Results.GetValueOrDefault(node.Id);
            var y = b.Results.GetValueOrDefault(node.Id);
            if (!ExportSweep.SameValue(x, y, out var why))
            {
                out_.Add($"{node.Name ?? node.Operation} changed: {why}");
            }

            if (!Warnings(x).SequenceEqual(Warnings(y)))
            {
                out_.Add($"{node.Name ?? node.Operation} warnings: [{string.Join(",", Warnings(x))}] then [{string.Join(",", Warnings(y))}]");
            }
        }

        if (!ExportSweep.SameValue(ExportSweep.Expected(before, a.Results), ExportSweep.Expected(after, b.Results), out var whyResult))
        {
            out_.Add("result changed: " + whyResult);
        }

        if (exports)
        {
            foreach (var f in new[] { ShapeFormat.Stl, ShapeFormat.ThreeMf, ShapeFormat.Step })
            {
                var (p, q) = (Export(a, f), Export(b, f));
                if (p != q)
                {
                    out_.Add($"{f}: {p}\n   then {q}");
                }
            }

            var (v, w) = (View(a), View(b));
            if (v != w)
            {
                out_.Add($"view: {v}\n   then {w}");
            }
        }

        if (print)
        {
            var (p, q) = (Print(a), Print(b));
            if (p != q)
            {
                out_.Add($"print: {p}\n   then {q}");
            }
        }

        return out_;
    }

    /// <summary>The exported C# of both built, each against the graph's own result before grouping.</summary>
    public static List<string> Code(Graph before, Graph after, IReadOnlyDictionary<NodeId, Value> results)
    {
        var problems = new List<string>();
        string? x = null, y = null;
        try
        {
            x = CSharpExport.Export(before);
        }
        catch (ExportException e)
        {
            problems.Add("before not exported: " + e.Code);
        }

        try
        {
            y = CSharpExport.Export(after);
        }
        catch (ExportException e)
        {
            problems.Add("after not exported: " + e.Code + " " + e.Message);
        }

        // Refused before and after with the same code: the same answer.
        if (x is null && y is null && problems.Count == 2 && problems[1].StartsWith("after not exported: " + problems[0]["before not exported: ".Length..] + " ", StringComparison.Ordinal))
        {
            return [];
        }

        if (x is null || y is null)
        {
            return problems;
        }

        var built = ExportSweep.Build([x, y]);
        var expected = ExportSweep.Expected(before, results);
        var warned = ExportSweep.Warned(results);
        var okBefore = ExportSweep.Same(expected, built[0], out var why0, warned);
        var okAfter = ExportSweep.Same(expected, built[1], out var why1, warned);
        if (okBefore && !okAfter)
        {
            problems.Add("C# after differs: " + why1);
        }
        else if (!okBefore)
        {
            problems.Add("(C# before already differs: " + why0 + "; after " + (okAfter ? "agrees" : why1) + ")");
        }

        return problems;
    }

    /// <summary>Group these with results known, every check, Ungroup back; the grouped plan returned.</summary>
    public static async Task<(Grouped Plan, List<string> Problems)> Check(Graph graph, IReadOnlyList<NodeId> ids, bool exports = true, bool print = true)
    {
        var s = await Known(graph);
        var plan = Grouping.These(graph, R, ids, s.Results);
        var problems = new List<string>();
        if (plan.Refused is { } refused)
        {
            problems.Add("refused: " + refused);
            return (plan, problems);
        }

        var after = plan.Graph!;
        var text = GraphFile.Write(after);
        try
        {
            if (GraphFile.Write(GraphFile.Read(text)) != text)
            {
                problems.Add("doesn't read back");
            }
        }
        catch (GraphFileException e)
        {
            problems.Add("grouped file refused on reading: " + e.Message);
        }

        var holders = graph.Find(ids[0])!.Owners.Select(o => o.Owner.Id).ToHashSet();
        problems.AddRange(await Differences(graph, after, holders, exports, print));
        problems.AddRange(Code(graph, after, s.Results));

        // With this graph's results not known (the app straight after opening or an edit), it is never planned: it waits
        // for them (Grouping.RunAsync), so no plan is made from another graph's results, or from none.
        if (Grouping.These(graph, R, ids, null) is not { Waiting: true })
        {
            problems.Add("planned with this graph's results not known");
        }

        var expected = graph;
        foreach (var (id, _) in plan.Named)
        {
            expected = expected.Replace(expected[id].WithName(after[id].Name));
        }

        var back = Grouping.Ungroup(after, R, plan.Group!.Value);
        if (back.Refused is { } notBack)
        {
            problems.Add("ungroup refused: " + notBack);
        }
        else if (GraphFile.Write(back.Graph!) != GraphFile.Write(expected))
        {
            problems.Add("ungroup not byte for byte");
        }

        return (plan, problems);
    }

    public static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    public static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));

    public static Node Box(string? name, double length = 20, double width = 10, double height = 5) =>
        Node.Create("part.box", 1, ("length", Mm(length)), ("width", Mm(width)), ("height", Mm(height))).WithName(name);

    public static Node Move(string? name, Argument of, double x = 1, double y = 0, double z = 0) =>
        Node.Create("op.move", 1, ("shape", of), ("by", Literals.Vector(x, y, z))).WithName(name);

    public static NodeReference Ref(Node n) => new(n.Id);

    public static PathReference Path(Node root, params PathStep[] steps) => new(Ref(root), Schematiq.Collections.SchematiqList.Create(steps));
}
