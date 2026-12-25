using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;
using Kerf.Geometry;
using Kerf.Topology;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The kept files (docs/format-4.md, D16; tests/files/README.md). tests/files/&lt;format&gt;/ holds graphs saved in that
/// format, each example and a graph for every operation as a new node makes it, each beside its recorded results: every
/// top-level node's kind and measures. Every build opens every one and must get the same model: the same kinds and counts
/// of solids, faces and edges exactly; volumes, areas and bounds to a part in a million (bounds to 1e-6 mm at least);
/// errors by their codes and causes, and warnings by their codes.
/// <para>
/// Until format 4 is released, the current format's files are written again from the build, never merged by hand: run
/// this test with <c>SWARF_REWRITE_CORPUS=1</c>. A file in the current format must also be written exactly as this build
/// writes it, so a change to the file that forgot the rewrite (and the draft, <see cref="GraphFile.Draft"/>) is caught.
/// </para>
/// </summary>
[Kerf.Swarf.Tests.RunsLong(71, "Every kept file opened and worked out in one case: 71 s, and 1 min 52 s in all on a loaded machine (25 December 2026).")]
public sealed class FileCompatibilityTests
{
    /// <summary>The switch that writes the current format's kept files again from this build.</summary>
    public const string RewriteSwitch = "SWARF_REWRITE_CORPUS";

    private static readonly string Current = GraphFile.Version.ToString(CultureInfo.InvariantCulture);

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }

    [Fact]
    public async Task Every_kept_file_opens_and_gives_its_recorded_results()
    {
        var root = Root();
        if (Environment.GetEnvironmentVariable(RewriteSwitch) == "1")
        {
            await Rewrite(Path.Combine(root, Current));
        }

        Assert.True(Directory.Exists(Path.Combine(root, Current)), $"tests/files/{Current} is missing: run this test with {RewriteSwitch}=1 to write it.");
        var (count, failures) = await Check(root);
        Assert.True(count > 0, "No kept files were found.");
        Assert.True(failures.Count == 0,
            $"{failures.Count} of {count} kept files differ (if the change is meant, run this test with {RewriteSwitch}=1):\n{string.Join("\n", failures)}");
    }

    [Fact]
    public async Task Kerfs_words_are_never_the_message_in_any_kept_file()
    {
        // The rule (D17) at run time: every kept file (the examples, every operation, and the failures and warnings
        // kept in problems/) worked out, and every error and warning on every node, nested ones too. Kerf's words are
        // only ever the detail, and every one whose code is Kerf's (not swarf.*) keeps them.
        var problems = new List<string>();
        var files = Directory.EnumerateFiles(Path.Combine(Root(), Current), "*.swarf", SearchOption.AllDirectories).ToList();
        foreach (var path in files)
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            var values = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
            foreach (var (id, value) in values)
            {
                var said = new List<(string Code, string Message, string? Detail)>();
                if (value is ErrorValue e)
                {
                    said.Add((e.Code, e.Message, e.Detail));
                }

                said.AddRange(value.Warnings.Select(w => (w.Code, w.Message, w.Detail)));
                foreach (var (code, message, detail) in said)
                {
                    if (detail is not null && message.Contains(detail, StringComparison.Ordinal))
                    {
                        problems.Add($"{Path.GetFileName(path)}, {id}: Kerf's words in the message: {message}");
                    }

                    if (!code.StartsWith("swarf.", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(detail))
                    {
                        problems.Add($"{Path.GetFileName(path)}, {id}: {code} has no detail");
                    }
                }
            }
        }

        Assert.True(files.Count > 60, $"Only {files.Count} kept files.");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void The_kept_problems_record_causes_and_warnings_by_code()
    {
        // The kept results' checks have something to check (D17): a "not run" with its cause, and warnings by code.
        var folder = Path.Combine(Root(), Current, "problems");
        string Read(string name) => File.ReadAllText(Path.Combine(folder, name + ".results.json"));
        using var chain = JsonDocument.Parse(Read("fillet-and-what-waits"));
        Assert.Equal("2", chain.RootElement.GetProperty("2").GetProperty("cause").GetString());
        Assert.Equal(ErrorValue.NotRunCode, chain.RootElement.GetProperty("4").GetProperty("code").GetString());
        Assert.Equal("2", chain.RootElement.GetProperty("4").GetProperty("cause").GetString());
        using var apart = JsonDocument.Parse(Read("join-apart"));
        Assert.Equal("swarf.join-apart", apart.RootElement.GetProperty("4").GetProperty("warnings")[0].GetString());
        foreach (var name in new[] { "split-nothing", "split-into-one-piece" })
        {
            using var split = JsonDocument.Parse(Read(name));
            Assert.Equal(BuiltIn.SplitNothing, split.RootElement.GetProperty("2").GetProperty("warnings")[0].GetString());
        }
        using var font = JsonDocument.Parse(Read("font-not-installed"));
        Assert.Equal("font.substituted", font.RootElement.GetProperty("1").GetProperty("warnings")[0].GetString());
        using var call = JsonDocument.Parse(Read("failure-in-a-function"));
        Assert.Equal("2", call.RootElement.GetProperty("3").GetProperty("cause").GetString());
        using var loop = JsonDocument.Parse(Read("failure-in-a-loop"));
        Assert.Equal("inside", loop.RootElement.GetProperty("3").GetProperty("cause").GetString()); // the fillet in its body
        // Holes, tables and driven choices (D15, D18): a size with no row, a choice not among the Hole's, a number where a
        // choice goes, and Kerf 0.9.0's hole cutting behind its start, each by its code.
        using var noRow = JsonDocument.Parse(Read("hole-size-with-no-row"));
        Assert.Equal(BuiltIn.NoRow, noRow.RootElement.GetProperty("2").GetProperty("code").GetString());
        foreach (var name in new[] { "hole-kind-not-an-option", "hole-kind-not-a-choice" })
        {
            using var wrong = JsonDocument.Parse(Read(name));
            Assert.Equal("swarf.wrong-argument", wrong.RootElement.GetProperty("2").GetProperty("code").GetString());
        }

        using var behind = JsonDocument.Parse(Read("hole-cuts-behind-its-start"));
        Assert.Equal(BuiltIn.HoleCutsBehind, behind.RootElement.GetProperty("5").GetProperty("warnings")[0].GetString());
    }

    [Fact]
    public void Every_not_run_in_the_kept_results_names_its_cause()
    {
        // Wrong must be loud (D17): a node that didn't run always says which failure it waits on.
        foreach (var path in Directory.EnumerateFiles(Path.Combine(Root(), Current), "*.results.json", SearchOption.AllDirectories))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var node in document.RootElement.EnumerateObject())
            {
                if (node.Value.TryGetProperty("code", out var code) && code.GetString() == ErrorValue.NotRunCode)
                {
                    Assert.True(node.Value.GetProperty("cause").GetString() != "none", $"{Path.GetFileName(path)}, node {node.Name}: a not run with no cause.");
                }
            }
        }
    }

    [Fact]
    public void The_kept_files_are_at_this_builds_draft()
    {
        // A pull request that changes the format raises GraphFile.Draft and writes the kept files again; one that raises
        // it alone, or writes them alone, is caught here by name.
        var folder = Path.Combine(Root(), Current);
        foreach (var path in Directory.EnumerateFiles(folder, "*.swarf", SearchOption.AllDirectories))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var draft = document.RootElement.TryGetProperty("draft", out var d) ? d.GetInt32() : (int?)null;
            Assert.True(draft == GraphFile.Draft,
                $"{Path.GetRelativePath(folder, path)} is at draft {draft?.ToString(CultureInfo.InvariantCulture) ?? "none"}, the build at {GraphFile.Draft}: " +
                $"write the kept files again with {RewriteSwitch}=1.");
        }
    }

    [Fact]
    public async Task The_rewrite_keeps_each_kept_files_inputs_byte_for_byte_whatever_the_build_now_makes()
    {
        // A kept file's inputs are fixtures: written again, an import whose file the build now makes differently, in a
        // header or anywhere else, keeps the bytes it held, so only the draft and the results can change. A held file of a
        // new name is the build's own.
        var folder = Path.Combine(Path.GetTempPath(), "swarf-inputs-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "imports"));
            static Graph Drawing(string svg) => Graph.Of(Node.Create(BuiltIn.ImportDrawingId, 1,
                ("file", new Literal(Core.Imports.ImportFiles.Embedded("square.svg", Encoding.UTF8.GetBytes(svg))))));
            const string was = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10mm\" height=\"10mm\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\"/></svg>";
            const string now = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20mm\" height=\"20mm\" viewBox=\"0 0 20 20\"><rect width=\"20\" height=\"20\"/></svg>";
            var name = Path.Combine("imports", "square");
            await Save(folder, Held.In(folder), name, Drawing(was));
            var kept = Path.Combine(folder, name + ".swarf");
            var before = await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken);

            await Save(folder, Held.In(folder), name, Drawing(now));
            Assert.Equal(before, await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken));
            Assert.Equal(Encoding.UTF8.GetBytes(was), Inputs(folder)[("imports/square", "square.svg")]);

            await Save(folder, Held.In(folder), Path.Combine("imports", "other"), Drawing(now));
            Assert.Equal(Encoding.UTF8.GetBytes(now), Inputs(folder)[("imports/other", "square.svg")]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task The_rewrite_keeps_each_kept_files_table_rows_whatever_the_library_now_holds()
    {
        // A kept file's rows are fixtures: written again from a library whose M3 has changed, the kept file keeps the row it
        // held, while a row of a key it hadn't, and a new kept file's, are the build's own.
        var folder = Path.Combine(Path.GetTempPath(), "swarf-rows-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "holes"));
            static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
            var m3 = TableLibrary.Swarf.Row(TableKind.Screws, "M3")!;
            var m4 = TableLibrary.Swarf.Row(TableKind.Screws, "M4")!;
            var opened = m3.With("clearance", Mm(3.6)) with { Source = "a later library's" };
            Graph Plate(params TableRow[] rows)
            {
                var plate = Node.Create("part.box", 1, ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(5)));
                var hole = Node.Create("op.hole", Registry.Default.Find("op.hole")!.Version, ("at", Core.Operations.Literals.Vector(0, 0, 5)),
                    ("target", new NodeReference(plate.Id)), ("size", new Literal(new ChoiceValue("M3"))));
                return rows.Aggregate(Graph.Of(plate, hole), (g, r) => g.WithRow(TableKind.Screws, r));
            }

            var name = Path.Combine("holes", "plate");
            await Save(folder, Held.In(folder), name, Plate(m3));
            var file = Path.Combine(folder, name + ".swarf");
            var before = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);

            var held = Held.In(folder);
            await Save(folder, held, name, Plate(opened));
            Assert.Equal(before, await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
            Assert.Equal(new[] { "holes/plate: screws M3" }, held.RowsKept);

            await Save(folder, Held.In(folder), name, Plate(opened, m4));
            Assert.Equal(new[] { m3, m4 }, KeptRows(folder)["holes/plate"].Single().Rows);

            await Save(folder, Held.In(folder), Path.Combine("holes", "other"), Plate(opened));
            Assert.Equal(new[] { opened }, KeptRows(folder)["holes/other"].Single().Rows);

            // A row taken out of the library: refused, naming the kept file and the row, where the kept file holds none to
            // keep (never a null, nor a row written short); kept from the kept file where it does.
            var none = new TableLibrary([], []);
            var insert = Holes(none).Single(h => h.Name == "insert-m3").Graph;
            var insertName = Path.Combine("holes", "insert-m3");
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Save(folder, Held.In(folder), insertName, insert));
            Assert.Contains("holes/insert-m3 uses the insert size M3", refused.Message, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(folder, insertName + ".swarf")));
            Assert.Contains("a-makers-own-row", Holes(none).Select(h => h.Name));

            File.Copy(Path.Combine(Root(), Current, insertName + ".swarf"), Path.Combine(folder, insertName + ".swarf"));
            var keptInsert = KeptRows(folder)["holes/insert-m3"];
            await Save(folder, Held.In(folder), insertName, insert);
            Assert.True(keptInsert.SequenceEqual(KeptRows(folder)["holes/insert-m3"]), "The kept insert row wasn't kept when the library lost it.");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task The_rewrite_over_a_copy_of_the_kept_files_changes_no_held_input_or_table_row()
    {
        // The rewrite itself, over a copy of the real kept files in a folder of its own: every file a kept file holds (the
        // imports' STEP, STL, SVG, DXF and 3MF, which today's exporters would write differently) comes out byte for byte;
        // and with every row of Swarf's library changed, as a new table of figures changes it, every kept file's table
        // rows come out as they were. One rewrite checks both, as a rewrite of the whole corpus takes minutes.
        var library = new TableLibrary([.. TableLibrary.Swarf.Shipped.Select(t => t with
        {
            Rows = Schematiq.Collections.SchematiqList.ToSchematiqList(t.Rows.Select(r => t.Kind.Columns.Aggregate(r,
                (row, c) => row.With(c.Key, new Literal(new NumberValue(row.Number(c.Key) * 1.01, c.Dimension)))) with { Source = r.Source + "; changed by a test" })),
        })], []);
        var source = Path.Combine(Root(), Current);
        var root = Path.Combine(Path.GetTempPath(), "swarf-fixtures-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = Path.Combine(root, Current);
            foreach (var path in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var to = Path.Combine(folder, Path.GetRelativePath(source, path));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(path, to);
            }

            var held = Inputs(folder);
            Assert.NotEmpty(held);
            var rows = KeptRows(folder);
            Assert.Contains("holes/insert-m3", rows.Keys);
            var rowsKept = await Rewrite(folder, library: library);

            // Every kept file's rows as they were, no more and no fewer.
            var rowsAfter = KeptRows(folder);
            Assert.Equal(rows.Keys.Order(StringComparer.Ordinal), rowsAfter.Keys.Order(StringComparer.Ordinal));
            foreach (var (name, tables) in rows.OrderBy(r => r.Key, StringComparer.Ordinal))
            {
                Assert.True(tables.SequenceEqual(rowsAfter[name]), $"{name}'s table rows changed in the rewrite");
            }

            // And the changed library reached every one of them, so each was kept, not merely made again the same.
            var everyRow = rows.SelectMany(r => r.Value.SelectMany(t => t.Rows.Select(row => $"{r.Key}: {t.Kind.Key} {row.Key}"))).Order(StringComparer.Ordinal);
            Assert.Equal(everyRow, rowsKept.Distinct().Order(StringComparer.Ordinal));

            var after = Inputs(folder);
            foreach (var ((kept, file), bytes) in held.OrderBy(h => h.Key.Kept, StringComparer.Ordinal).ThenBy(h => h.Key.File, StringComparer.Ordinal))
            {
                Assert.True(after.TryGetValue((kept, file), out var now), $"{kept} no longer holds {file}");
                Assert.True(bytes.AsSpan().SequenceEqual(now), $"{kept}'s {file} changed in the rewrite");
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task The_rewrite_writes_files_that_pass_and_a_changed_result_is_caught()
    {
        // The switch's own work, into a folder of its own, so the kept files aren't touched: what it writes must pass,
        // and the same files with one recorded volume changed must not, naming the file and the node.
        var root = Path.Combine(Path.GetTempPath(), "swarf-kept-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = Path.Combine(root, Current);
            await Rewrite(folder, operations: false);
            var (count, failures) = await Check(root);
            Assert.Equal(9, count); // the examples alone: the five tutorials' and the four sample models
            Assert.Empty(failures);

            // Written again, the same graph gives the same file: ids are made from the file's name, not at random, so a
            // rewrite changes only what the build changed.
            var bracket = Path.Combine(folder, "bracket.swarf");
            var first = await File.ReadAllTextAsync(bracket, TestContext.Current.CancellationToken);
            await Rewrite(folder, operations: false);
            Assert.Equal(first, await File.ReadAllTextAsync(bracket, TestContext.Current.CancellationToken));

            var results = Path.ChangeExtension(bracket, ".results.json");
            var recorded = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(
                await File.ReadAllTextAsync(results, TestContext.Current.CancellationToken))!;
            var volume = recorded["1"]["volume"].GetDouble();
            var changed = (await File.ReadAllTextAsync(results, TestContext.Current.CancellationToken))
                .Replace(Number(volume), Number(volume * 1.001), StringComparison.Ordinal);
            await File.WriteAllTextAsync(results, changed, TestContext.Current.CancellationToken);
            var (_, caught) = await Check(root);
            Assert.Contains(caught, f => f.StartsWith($"{Current}/bracket.swarf, node 1: volume", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Every kept file under the root, opened and worked out: how many, and each difference found.</summary>
    private static async Task<(int Count, List<string> Failures)> Check(string root)
    {
        var failures = new List<string>();
        var files = Directory.EnumerateFiles(root, "*.swarf", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        foreach (var path in files)
        {
            var name = Path.GetRelativePath(root, path).Replace('\\', '/');
            var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
            Graph graph;
            try
            {
                graph = GraphFile.Read(text);
            }
            catch (GraphFileException e)
            {
                failures.Add($"{name}: doesn't open: {e.Message}");
                continue;
            }

            if (name.StartsWith(Current + "/", StringComparison.Ordinal) && Normalised(GraphFile.Write(graph)) != Normalised(text))
            {
                failures.Add($"{name}: this build writes it differently");
            }

            var expected = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(
                await File.ReadAllTextAsync(Path.ChangeExtension(path, ".results.json"), TestContext.Current.CancellationToken))!;
            var actual = await Results(graph);
            if (!expected.Keys.Order(StringComparer.Ordinal).SequenceEqual(actual.Keys.Order(StringComparer.Ordinal)))
            {
                failures.Add($"{name}: recorded {expected.Count} nodes, has {actual.Count}");
                continue;
            }

            foreach (var (node, want) in expected)
            {
                failures.AddRange(Differences(want, actual[node]).Select(d => $"{name}, node {node}: {d}"));
            }
        }

        return (files.Count, failures);
    }

    // Git may check a text file out with Windows line ends.
    private static string Normalised(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>Writes the kept files of the current format again from this build: each example, and (unless asked not
    /// to) a graph for every operation as a new node makes it. What was there goes first, so a file for an operation
    /// that's gone goes with it; but a kept file's inputs, the files it holds, and its table rows are fixed (<see cref="Held"/>).
    /// The rows are made from <paramref name="library"/>, Swarf's own unless a test gives another; what comes back names
    /// each row the rewrite kept that the build would now make differently.</summary>
    private static async Task<IReadOnlyList<string>> Rewrite(string folder, bool operations = true, TableLibrary? library = null)
    {
        var held = Held.In(folder);
        // Written beside the folder first, so a rewrite that stops part way leaves the kept files as they were, not half
        // written.
        var staging = Path.TrimEndingDirectorySeparator(folder) + "-rewriting";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }

        Directory.CreateDirectory(staging);
        try
        {
            await WriteAll(staging, held, operations, library ?? TableLibrary.Swarf);
        }
        catch
        {
            Directory.Delete(staging, recursive: true);
            throw;
        }

        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        Directory.Move(staging, folder);
        return held.RowsKept;
    }

    private static async Task WriteAll(string folder, Held held, bool operations, TableLibrary library)
    {
        var examples = new (string Name, Graph Graph)[]
        {
            ("bracket", Examples.Bracket()), ("sketched-link", Examples.SketchedLink()), ("constrained-link", Examples.ConstrainedLink()),
            ("hole-plate", Examples.HolePlate()), ("spacer", Examples.Spacer()),
            ("gridfinity-bin", Examples.GridfinityBin()), ("insert-mount", Examples.InsertMount()), ("lidded-box", Examples.LiddedBox()), ("hinged-box", Examples.HingedBox()),
        };
        foreach (var (name, graph) in examples)
        {
            // An example with holes carries the rows its holes name, copied from Swarf's own table as the palette opens
            // it; written here, they are the library's the rewrite is given, as every generator's are, so a kept file's
            // rows are kept by the rewrite (KeepRows) like any other's.
            var rowed = graph.Tables.SelectMany(t => t.Rows.Select(r => (t.Kind, r.Key)))
                .Aggregate(graph, (g, row) => g.WithRow(row.Kind, LibraryRow(library, row.Kind, row.Key)));
            await Save(folder, held, name, rowed);
        }

        if (!operations)
        {
            return;
        }

        // Failures and warnings kept as files (D17), so causes, warnings by code and Kerf's words are compared too.
        Directory.CreateDirectory(Path.Combine(folder, "problems"));
        foreach (var (name, graph) in Problems(library))
        {
            await Save(folder, held, Path.Combine("problems", name), graph);
        }

        Directory.CreateDirectory(Path.Combine(folder, "selectors"));
        foreach (var (name, graph) in Driven())
        {
            await Save(folder, held, Path.Combine("selectors", name), graph);
        }

        Directory.CreateDirectory(Path.Combine(folder, "forms"));
        foreach (var (name, graph) in Forms())
        {
            await Save(folder, held, Path.Combine("forms", name), graph);
        }

        // Imports (D19, C28): each kind of file, kept in the document, the file written by Swarf's own exporters of a known
        // shape, so its licence is Swarf's and its figures are known.
        Directory.CreateDirectory(Path.Combine(folder, "imports"));
        foreach (var (name, graph) in Imports())
        {
            await Save(folder, held, Path.Combine("imports", name), graph);
        }

        Directory.CreateDirectory(Path.Combine(folder, "holes"));
        foreach (var (name, graph) in Holes(library))
        {
            await Save(folder, held, Path.Combine("holes", name), graph);
        }

        // Each made whole and filled first, as the maker's was before switching a step off, then the steps suppressed:
        // what a selector downstream remembers is of the model with them on (D2, "Suppress").
        Directory.CreateDirectory(Path.Combine(folder, "suppressed"));
        foreach (var (name, graph, off) in Suppressed())
        {
            var filled = await Selectors.Filled(graph, new Evaluator(), TestContext.Current.CancellationToken);
            await Save(folder, held, Path.Combine("suppressed", name), off.Aggregate(filled, (g, id) => g.Replace(g[id] with { Suppressed = true })));
        }

        // The face on the bed (C29), the one setting of a document that names a node: as drawn, on the part's last step
        // after a turn, and picked on a step before the last one, so what follows it carries it (Group these, review B2).
        Directory.CreateDirectory(Path.Combine(folder, "print"));
        foreach (var (name, graph) in await Printed())
        {
            await Save(folder, held, Path.Combine("print", name), graph);
        }

        Directory.CreateDirectory(Path.Combine(folder, "operations"));
        var registry = Registry.Default;
        // A sketch's own nodes go only in a sketch, so have no graph of their own (docs/sketch-nodes.md).
        foreach (var op in registry.All.Where(o => !Core.Sketching.SketchNodes.InSketchOnly(o.Id) && o.Category != BuiltIn.ExpressionCategory)
                                       .OrderBy(o => o.Id, StringComparer.Ordinal))
        {
            // A new Hole or Thread copies its row in from the app's library, as the maker's does.
            var s = AppState.Empty with { Library = library };
            if (op.Parameters.FirstOrDefault(p => p.Lead)?.Kind switch
                {
                    ValueKind.Part or ValueKind.Faces or ValueKind.Edges => "part.box",
                    ValueKind.Sketch => "sketch.drawn",
                    ValueKind.Curve => "curve.helix",
                    _ => null,
                } is { } first)
            {
                s = Commands.AddNode(s, registry, first);
                if (first == "sketch.drawn")
                {
                    // Something to work on: a new sketch starts empty (D11), so it holds the 40 × 20 rectangle it once
                    // started as, and what works on a sketch is kept working on the same one.
                    s = s with { Graph = s.Graph.Replace(Core.Sketching.SketchNodes.WithText(s.Graph.Nodes[^1], Core.Sketching.Drawing.Rectangle).Sketch!) };
                }

                // With the first node's result shown, as a maker's view has it when they add the next: a new node may
                // start from the shape it works on (a split's plane through the middle of the solid).
                s = Commands.WithResults(s, s.Graph, await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken), evaluating: false);
            }

            if (op.Id == Flow.Part)
            {
                s = Commands.AddNode(s, registry, Flow.Assembly); // a part goes only in one, and is added with it selected
            }

            if (op.Id == BuiltIn.BillId)
            {
                // It counts an assembly's parts, so there is one, of a box.
                s = Commands.AddNode(Commands.AddNode(Commands.AddNode(s, registry, "part.box"), registry, Flow.Assembly), registry, Flow.Part);
            }

            if (op.Id == Flow.JointFrame)
            {
                // Of the first face of a part: a box, placed.
                s = Commands.AddNode(Commands.AddNode(Commands.AddNode(s, registry, "part.box"), registry, Flow.Assembly), registry, Flow.Part);
                s = Commands.WithResults(s, s.Graph, await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken), evaluating: false);
                s = s with { Picked = new HashSet<ElementRef> { new(s.Selected!.Value.Value, ElementKind.Face, 0) } };
            }

            if (op.Id == Flow.Joint)
            {
                // Between the first faces of two parts of one box, the second moved clear of the first.
                s = Commands.AddNode(Commands.AddNode(Commands.AddNode(s, registry, "part.box"), registry, Flow.Assembly), registry, Flow.Part);
                var (fixedPart, box) = (s.Selected!.Value, s.Graph.Nodes[^1].Id);
                s = Commands.AddNode(Commands.Select(s, box), registry, Flow.Part);
                var moves = s.Selected!.Value;
                s = Commands.SetArgument(s, moves, "offset", Literals.Vector(100, 0, 0));
                s = Commands.Select(Commands.WithResults(s, s.Graph, await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken), evaluating: false), box);
                s = s with { Picked = new PickList([new(moves.Value, ElementKind.Face, 0), new(fixedPart.Value, ElementKind.Face, 0)]) };
            }

            s = Commands.AddNode(s, registry, op.Id);
            Assert.True(s.Refusal is null, $"{op.Id}: {s.Refusal}"); // a refused add would keep a file without it
            await Save(folder, held, Path.Combine("operations", op.Id), s.Graph);
        }

        // A new node of these chooses no selection (D7), so its own file shows it doing nothing, or failing: kept beside
        // it, the same with a rule chosen, so that once the format is frozen the kept set still proves each works.
        foreach (var (id, graph) in WithARule())
        {
            await Save(folder, held, Path.Combine("operations", id + ".with-a-rule"), graph);
        }
    }

    /// <summary>Graphs with a face on the bed (C29): as drawn; after a turn, the face picked on the last step; and the face
    /// picked on a step before the last, which a later turn carries.</summary>
    public static async Task<IEnumerable<(string Name, Graph Graph)>> Printed()
    {
        static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Deg(double x) => new(new NumberValue(x, Dimension.Angle));
        var plate = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(6))).WithName("plate");
        var turned = N("op.rotate", ("shape", new NodeReference(plate.Id)), ("angle", Deg(90))).WithName("turned");
        var again = N("op.rotate", ("shape", new NodeReference(turned.Id)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", Deg(90))).WithName("again");

        // The face facing −Y on the turned plate, put on the bed with turned the graph's result.
        var two = Graph.Of(plate, turned);
        var s = Commands.WithResults(Commands.Opened(two, "print.swarf"), two, await new Evaluator().Evaluate(two, TestContext.Current.CancellationToken), evaluating: false);
        var printed = PrintFace.Printed(s)!.Value.Shape;
        var faces = printed.Faces();
        var index = Enumerable.Range(0, faces.Count).First(i => faces[i].TryGetPlane(out _) && faces[i].NormalAt().Y < -0.9);
        var put = PrintFace.PutOnBed(s, printed, index);
        if (put.Refusal is { } refused)
        {
            throw new InvalidOperationException(refused);
        }

        return
        [
            ("as-drawn", Graph.Of(plate, turned)),
            ("after-a-turn", put.Graph),
            ("picked-before-the-last", put.Graph with { Nodes = put.Graph.Nodes.Push(again) }),
        ];
    }

    /// <summary>The operations that work on a selection, each after a box with a rule chosen for it: the operation's own
    /// first suggestion where it has one (a Draft's sides), else the box's upright edges or its top face.</summary>
    public static IEnumerable<(string Id, Graph Graph)> WithARule()
    {
        var registry = Registry.Default;
        foreach (var id in SelectionOperations)
        {
            var s = Commands.AddNode(Commands.AddNode(AppState.Empty, registry, "part.box"), registry, id);
            var node = s.Graph.Nodes[^1];
            // The selection it is given: its lead (an Extrude's profile, a sketch or faces, D12), or its edges or faces.
            var parameter = registry.Find(id)!.Parameters.First(p => p.Lead || p.Kind is ValueKind.Edges or ValueKind.Faces);
            var rule = parameter.Suggestions?.FirstOrDefault() ?? SelectorSteps.Parse(parameter.Kind == ValueKind.Edges ? ".ParallelTo(Axis.Z)" : ".GroupBy(Axis.Z).Last()");
            yield return (id, Commands.SetSteps(s, node.Id, parameter.Name, rule).Graph);
        }
    }

    /// <summary>Each operation whose first input is a selection that a new node starts with nothing chosen for.</summary>
    public static readonly string[] SelectionOperations = ["op.chamfer", "op.draft", "op.extrude", "op.fillet", "op.move-faces", "op.shell", "op.thicken"];

    [Fact]
    public async Task Each_operation_on_a_selection_works_in_the_kept_set_with_a_rule_chosen()
    {
        // Each kept "with a rule" file, read back: its operation gives a solid, with no error and no warning, and not the
        // box as it was (a new node of these, nothing chosen, gives the box unchanged or an error).
        foreach (var id in SelectionOperations)
        {
            var path = Path.Combine(Root(), Current, "operations", id + ".with-a-rule.swarf");
            Assert.True(File.Exists(path), $"{path} is missing: write the kept files again with {RewriteSwitch}=1.");
            var graph = GraphFile.Read(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
            var (box, made) = (Assert.IsType<PartValue>(results[graph.Nodes[0].Id]), results[graph.Nodes[^1].Id]);
            var part = Assert.IsType<PartValue>(made);
            Assert.True(part.Warnings.Count == 0, $"{id}: {string.Join("; ", part.Warnings.Select(w => w.Message))}");
            // A draft about its sides' middle keeps the volume and widens the box; anything else changes the volume.
            var (before, after) = (box.Part.Bounds().Value, part.Part.Bounds().Value);
            Assert.True(Math.Abs(box.Part.Volume - part.Part.Volume) > 1 || Math.Abs(before.Size.X - after.Size.X) > 1e-3, $"{id}: the box unchanged");
        }
    }

    /// <summary>
    /// Graphs whose selectors take what a step is given from elsewhere (D5 of docs/format-4.md): which group, from a
    /// number node and from a loop's pass. They hold the file's form for an argument inside a step, which no example
    /// and no new node writes.
    /// </summary>
    public static IEnumerable<(string Name, Graph Graph)> Driven()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);
        static Node Box() => N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        static NodeReference Ref(Node n) => new(n.Id);
        static Selector Uprights(Argument of, Argument take) => new(Selects.Edges, of,
            SelectorSteps.Of([new ParallelStep(SelectorStep.Axis("Z")), GroupStep.AlongAxis(SelectorStep.Axis("X"), take)]), null);

        {
            // The upright edges at one end of a box, the end a Number says: the last group along X.
            var box = Box();
            var which = N("value.number", ("kind", new Literal(new ChoiceValue("number"))), ("value", new Literal(new NumberValue(-1, Dimension.None))));
            yield return ("group-by-a-number", Graph.Of(box, which, N("op.fillet", ("edges", Uprights(Ref(box), Ref(which))), ("radius", Mm(2)))));
        }

        {
            // Each pass of a loop rounds one end's upright edges of its running result: the first group along X on the
            // first pass (0), the last on the second (0 − 1, counted from the end).
            var box = Box();
            var loop = N("flow.repeat", ("count", new Literal(new NumberValue(2, Dimension.None))), ("from", Ref(box)));
            var take = new Call("math.subtract", 1, Node.Args(("a", new Literal(new NumberValue(0, Dimension.None))), ("b", new LoopVariable(loop.Id))));
            loop = loop.WithBlocks(Block.Of("body", N("op.fillet", ("edges", Uprights(Ref(loop), take)), ("radius", Mm(2)))));
            yield return ("group-by-a-loops-pass", Graph.Of(box, loop));
        }

        // Selections in functions and loops, each call and pass checked by the exported code as by Swarf (C9, C14): calls
        // within calls, a selection given to a call in a loop (the caller's, by its pass), and a loop selecting nothing.
        {
            var shapeIn = new Input("shape");
            var rounded = N("op.fillet", ("edges", new Selector(Selects.Edges, shapeIn, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1)));
            var round = new Function("fn.round", "Round", Schematiq.Collections.SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)),
                Schematiq.Collections.SchematiqList.Create(rounded));
            var inner = Node.Create("fn.round", 1, ("shape", shapeIn)).WithName("inner");
            var outer = new Function("fn.outer", "Outer", Schematiq.Collections.SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)),
                Schematiq.Collections.SchematiqList.Create(inner));
            var small = Box();
            var big = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10)));
            yield return ("calls-within-calls", Graph.Of(small, big, Node.Create("fn.outer", 1, ("shape", Ref(small))).WithName("first"),
                Node.Create("fn.outer", 1, ("shape", Ref(big))).WithName("second")) with { Functions = Schematiq.Collections.SchematiqList.Create(round, outer) });
        }

        {
            // Ease rounds its shape's uprights by a selector of its own, and chamfers the edges it is given; with the chamfer
            // off, it gives the rounded shape, a solid (the suppress sweep).
            var rounded = N("op.fillet", ("edges", new Selector(Selects.Edges, new Input("shape"), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1)));
            var eased = N("op.chamfer", ("edges", new Input("edges")), ("length", Mm(0.5)));
            var ease = new Function("fn.ease", "Ease", Schematiq.Collections.SchematiqList.Create(new FunctionInput("shape", ValueKind.Part), new FunctionInput("edges", ValueKind.Edges)),
                Schematiq.Collections.SchematiqList.Create(rounded, eased));
            var box = Box();
            var loop = N("flow.repeat", ("count", new Literal(new NumberValue(2, Dimension.None))), ("from", Ref(box))).WithName("again");
            var each = Node.Create("fn.ease", 1, ("shape", Ref(loop)), ("edges", new Selector(Selects.Edges, Ref(loop), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null))).WithName("each");
            yield return ("a-selection-given-to-a-call-in-a-loop", Graph.Of(box, loop.WithBlocks(Block.Of("body", each))) with { Functions = Schematiq.Collections.SchematiqList.Create(ease) });
        }

        {
            var box = Box();
            var loop = N("flow.repeat", ("count", new Literal(new NumberValue(1, Dimension.None))), ("from", Ref(box)));
            var hollow = N("op.shell", ("openings", new Selector(Selects.Faces, Ref(loop), SelectorSteps.Parse(".Where(GeomType.Cylinder)"), null)), ("thickness", Mm(1)));
            yield return ("a-loop-selecting-nothing", Graph.Of(box, loop.WithBlocks(Block.Of("body", hollow))));
        }

        // Swarf's own steps (D5; pull request F7), each in the file's form, and a step's axis from a node.
        {
            // The top's outer edges of a drilled plate, not the hole's rim: an "of" step, its faces a selector of their own.
            var plate = Box();
            var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre"))));
            var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore)));
            var top = new Selector(Selects.Faces, Ref(drilled), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
            var outer = new Selector(Selects.Edges, Ref(drilled), SelectorSteps.Of([new OfStep(top, EdgeLoop.Outer)]), null);
            yield return ("edges-round-a-face", Graph.Of(plate, bore, drilled, N("op.fillet", ("edges", outer), ("radius", Mm(2)))));
        }

        {
            // A box with rounded uprights; one straight top edge carried on round the whole rounded top: a chain.
            var box = Box();
            var round = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(box), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(3)));
            var chain = new Selector(Selects.Edges, Ref(round), SelectorSteps.Parse(".GroupBy(Axis.Z).Last().Where(GeomType.Line).GroupBy(Axis.X).Last().Chain()"), null);
            yield return ("chain", Graph.Of(box, round, N("op.chamfer", ("edges", chain), ("length", Mm(1)))));
        }

        {
            // The edge nearest a point: on the box's right end, 2 mm below its top edge, so that edge is plainly the
            // nearest. (At (15, 0, 5), the end's middle since boxes stand on the bed, its top and bottom edges were
            // equally near, and the file was the error of a tie, proving nothing of Near: the soak, 21 November 2026.
            // The tie is kept as a problem of its own, near-a-tie.)
            var box = Box();
            var near = new Selector(Selects.Edges, Ref(box), SelectorSteps.Of([new NearStep(Kerf.Swarf.Core.Operations.Literals.Vector(15, 0, 8), SelectorStep.Plain(1))]), null);
            yield return ("near", Graph.Of(box, N("op.fillet", ("edges", near), ("radius", Mm(2)))));
        }

        {
            // The edges parallel to an axis node, by reference (D5, D10).
            var box = Box();
            var pivot = N("axis.through", ("axis", new Literal(AxisValue.Named("Z")!)), ("point", Kerf.Swarf.Core.Operations.Literals.Vector(40, 0, 0)));
            var along = new Selector(Selects.Edges, Ref(box), SelectorSteps.Of([new ParallelStep(Ref(pivot))]), null);
            yield return ("axis-from-a-node", Graph.Of(box, pivot, N("op.fillet", ("edges", along), ("radius", Mm(2)))));
        }

        {
            // What a node made (D5; F14): the drilled plate's hole, its two rims rounded by what the cut made, narrowed to
            // circles. The node it names is the selector's own shape, by reference.
            var plate = Box();
            var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre"))));
            var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore)));
            var rims = new Selector(Selects.Edges, Ref(drilled), SelectorSteps.Of([new MadeByStep(Ref(drilled)), new TypeStep(GeometryKind.Circle)]), null);
            yield return ("made-by", Graph.Of(plate, bore, drilled, N("op.fillet", ("edges", rims), ("radius", Mm(1)))));
        }

        {
            // The same, the cut inside a group: the selector's shape is a path into the group, and so is the node the
            // step names, in the same form (F14).
            var plate = Box();
            var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre"))));
            var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).WithName("drilled");
            var feature = N("value.group").WithBlocks(Block.Of("nodes", drilled)).WithName("feature");
            PathReference Path() => new(Ref(feature), Schematiq.Collections.SchematiqList.ToSchematiqList(new PathStep[] { new NameStep("drilled") }));
            var rims = new Selector(Selects.Edges, Path(), SelectorSteps.Of([new MadeByStep(Path()), new TypeStep(GeometryKind.Circle)]), null);
            yield return ("made-by-a-path", Graph.Of(plate, bore, feature, N("op.fillet", ("edges", rims), ("radius", Mm(1)))));
        }
    }

    /// <summary>A FreeCAD document written by hand as FreeCAD lays one out: Document.xml, GuiDocument.xml and a BREP per shape.</summary>
    private static byte[] FreeCad(Kerf.Topology.Shape plate)
    {
        static byte[] Brep(Kerf.Topology.Shape shape)
        {
            using var stream = new MemoryStream();
            Kerf.Exchange.Brep.Write(shape, stream, new Kerf.Exchange.BrepWriteOptions());
            return stream.ToArray();
        }

        static string Property(string name, string type, string value) =>
            $"<Property name=\"{name}\" type=\"{type}\">{value}</Property>";
        static string Object(string name, string label, params string[] properties) =>
            $"<Object name=\"{name}\"><Properties Count=\"{properties.Length + 1}\" TransientCount=\"0\">{Property("Label", "App::PropertyString", $"<String value=\"{label}\"/>")}{string.Concat(properties)}</Properties></Object>";
        static string Shape(string file) => Property("Shape", "Part::PropertyPartShape", $"<Part file=\"{file}\"/>");
        static string Shown(string name, bool shown) =>
            $"<ViewProvider name=\"{name}\" expanded=\"0\"><Properties Count=\"1\" TransientCount=\"0\">{Property("Visibility", "App::PropertyBool", $"<Bool value=\"{(shown ? "true" : "false")}\"/>")}</Properties></ViewProvider>";

        var document = "<?xml version='1.0' encoding='utf-8'?>\n<Document SchemaVersion=\"4\" ProgramVersion=\"0.21.2R33771 (Git)\" FileVersion=\"1\">" +
                       "<Objects Count=\"4\" Dependencies=\"1\"><Object type=\"PartDesign::Body\" name=\"Body\" id=\"1\"/><Object type=\"App::Part\" name=\"Part\" id=\"2\"/>" +
                       "<Object type=\"Part::Cylinder\" name=\"Cylinder\" id=\"3\"/><Object type=\"Part::Box\" name=\"Box\" id=\"4\"/></Objects><ObjectData Count=\"4\">" +
                       Object("Body", "Plate", Shape("PartShape.brp")) +
                       Object("Part", "Pins", Property("Group", "App::PropertyLinkList", "<LinkList count=\"1\"><Link value=\"Cylinder\"/></LinkList>"),
                              Property("Placement", "App::PropertyPlacement", "<PropertyPlacement Px=\"40\" Py=\"0\" Pz=\"0\" Q0=\"0\" Q1=\"0\" Q2=\"0\" Q3=\"1\" A=\"0\" Ox=\"0\" Oy=\"0\" Oz=\"1\"/>")) +
                       Object("Cylinder", "Pin", Shape("PartShape1.brp")) +
                       Object("Box", "Spare", Shape("PartShape2.brp")) +
                       "</ObjectData></Document>\n";
        var gui = "<?xml version='1.0' encoding='utf-8'?>\n<GuiDocument SchemaVersion=\"1\"><ViewProviderData Count=\"4\">" +
                  Shown("Body", true) + Shown("Part", true) + Shown("Cylinder", true) + Shown("Box", false) + "</ViewProviderData></GuiDocument>\n";
        using var zipped = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(zipped, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in new[]
                     {
                         ("Document.xml", System.Text.Encoding.UTF8.GetBytes(document)), ("GuiDocument.xml", System.Text.Encoding.UTF8.GetBytes(gui)),
                         ("PartShape.brp", Brep(plate)), ("PartShape1.brp", Brep(global::Kerf.Construction.Primitives.Cylinder(3, 12).Value.Shape)),
                         ("PartShape2.brp", Brep(global::Kerf.Construction.Primitives.Box(5, 5, 5).Value.Shape)),
                     })
            {
                var entry = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Optimal);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var w = entry.Open();
                w.Write(bytes);
            }
        }

        return zipped.ToArray();
    }

    // A 10 mm box as a 3MF soup: each of its twelve triangles with three points of its own, the same bytes every time.
    private static byte[] SoupThreeMf()
    {
        (int, int, int)[] triangles = [(0, 2, 1), (0, 3, 2), (4, 5, 6), (4, 6, 7), (0, 1, 5), (0, 5, 4), (1, 2, 6), (1, 6, 5), (2, 3, 7), (2, 7, 6), (3, 0, 4), (3, 4, 7)];
        (int, int, int)[] corners = [(0, 0, 0), (10, 0, 0), (10, 10, 0), (0, 10, 0), (0, 0, 10), (10, 0, 10), (10, 10, 10), (0, 10, 10)];
        var vertices = string.Concat(triangles.SelectMany(t => new[] { corners[t.Item1], corners[t.Item2], corners[t.Item3] }).Select(c => $"<vertex x=\"{c.Item1}\" y=\"{c.Item2}\" z=\"{c.Item3}\"/>"));
        var faces = string.Concat(Enumerable.Range(0, 12).Select(i => $"<triangle v1=\"{3 * i}\" v2=\"{(3 * i) + 1}\" v3=\"{(3 * i) + 2}\"/>"));
        var model = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<model xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\" unit=\"millimeter\"><resources>" +
                    $"<object id=\"1\" type=\"model\" name=\"box\"><mesh><vertices>{vertices}</vertices><triangles>{faces}</triangles></mesh></object></resources><build><item objectid=\"1\"/></build></model>";
        (string Name, string Text)[] entries =
        [
            ("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"model\" ContentType=\"application/vnd.ms-package.3dmanufacturing-3dmodel+xml\"/></Types>"),
            ("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rel0\" Target=\"/3D/3dmodel.model\" Type=\"http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel\"/></Relationships>"),
            ("3D/3dmodel.model", model),
        ];
        using var stream = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in entries)
            {
                var entry = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Optimal);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Each merged operation in each of its forms (D12 of docs/format-4.md), a primitive in each Align (D13), and what a
    /// Sketch takes (D11): a plane, a face, its origin moved, nothing drawn; as no
    /// new node of the operation alone makes them: a Move, a Rotate and an Offset of a sketch; a Join, a Cut and an
    /// Intersect of two sketches and of a solid and a list of tools; an Extrude of faces, and one symmetric.
    /// </summary>
    public static IEnumerable<(string Name, Graph Graph)> Imports()
    {
        static Node N(string op, params (string, Argument)[] a) => Node.Create(op, 1, a);
        static Literal File(string name, byte[] bytes) => new(Core.Imports.ImportFiles.Embedded(name, bytes));
        var settings = ExportSettings.Default;
        // A 30 × 20 × 10 mm plate with a Ø6 hole through it, by Swarf's own STEP and STL export.
        var plate = (Kerf.Topology.Shape)(global::Kerf.Construction.Primitives.Box(30, 20, 10).Value.Shape - global::Kerf.Construction.Primitives.Cylinder(3, 10).Value.Shape.Moved(Placement.Translation(new Kerf.Geometry.Vector3D(15, 10, 0))));
        var step = Core.Export.ShapeExport.Write(new Part(plate), new NodeId("plate"), "plate", Core.Export.ShapeFormat.Step, settings).Data;
        var stl = Core.Export.ShapeExport.Write(new Part(global::Kerf.Construction.Primitives.Box(30, 20, 10).Value.Shape), new NodeId("box"), "box", Core.Export.ShapeFormat.Stl, settings).Data;
        // A slot with a hole, by Swarf's own SVG and DXF export.
        var slot = new SlotOverall(40, 10) - new Circle(2).Shape;
        var outline = Core.Export.Outlines.Of(slot, Frame3D.XY, "slot", settings);
        var svg = Core.Export.Outlines.Svg(outline);
        var dxf = Core.Export.Outlines.Dxf(outline, settings).Data;

        var imported = N(BuiltIn.ImportStepId, ("file", File("plate.step", step)));
        yield return ("step-plate-filleted", Graph.Of(imported,
            N("op.fillet", ("edges", new Selector(Selects.Edges, new NodeReference(imported.Id), SelectorSteps.Parse(".Where(GeomType.Circle)"), null)),
              ("radius", new Literal(new NumberValue(1, Dimension.Length))))));
        var mesh = N(BuiltIn.ImportMeshId, ("file", File("box.stl", stl)));
        yield return ("stl-box-made-a-solid", Graph.Of(mesh, N(BuiltIn.MeshSolidId, ("mesh", new NodeReference(mesh.Id)))));
        var drawing = N(BuiltIn.ImportDrawingId, ("file", File("slot.svg", svg)));
        yield return ("svg-slot-extruded", Graph.Of(drawing, N("op.extrude", ("profile", new NodeReference(drawing.Id)), ("distance", new Literal(new NumberValue(3, Dimension.Length))))));
        yield return ("dxf-slot", Graph.Of(N(BuiltIn.ImportDrawingId, ("file", File("slot.dxf", dxf)))));
        // The DXF slot made editable (C28): a sketch whose Faces from is Every closed path (draft 32), so its hole stays one,
        // extruded.
        var editable = Core.Imports.EditableDrawing.Of(N(BuiltIn.ImportDrawingId, ("file", File("slot.dxf", dxf)))).Made!.Sketch;
        yield return ("dxf-slot-made-editable", Graph.Of(editable, N("op.extrude", ("profile", new NodeReference(editable.Id)), ("distance", new Literal(new NumberValue(3, Dimension.Length))))));
        // The import's Faces from (D19), written: a filled 10 mm square inside a 20 mm cut line, every closed path taken
        // as a loop, so the square is a hole in the cut line's face (300 mm²; automatically, it would be the square alone).
        var engraved = System.Text.Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20mm\" height=\"20mm\" viewBox=\"0 0 20 20\"><rect width=\"20\" height=\"20\" fill=\"none\" stroke=\"red\"/><rect x=\"5\" y=\"5\" width=\"10\" height=\"10\"/></svg>");
        yield return ("svg-every-closed-path", Graph.Of(N(BuiltIn.ImportDrawingId, ("file", File("engraved.svg", engraved)), ("faces", new Literal(new ChoiceValue("paths"))))));

        // A FreeCAD document (C28), written by hand in FreeCAD's layout (no FreeCAD-saved file is to hand): a Body (the plate
        // with its hole, as its Tip stored it), a pin in an App::Part placed 40 mm along X, and a hidden block nothing uses,
        // which is left out and said.
        yield return ("freecad-body-and-placed-part", Graph.Of(N(BuiltIn.ImportFreeCadId, ("file", File("plate.FCStd", FreeCad(plate))))));

        // A 3MF of two named bodies by Swarf's own export, each made a solid: the mesh's bodies keep the file's names.
        var pair = new Part([(Kerf.Topology.Shape)global::Kerf.Construction.Primitives.Box(10, 10, 10).Value.Shape, (Kerf.Topology.Shape)global::Kerf.Construction.Primitives.Box(5, 5, 5).Value.Shape.Moved(Placement.Translation(new Kerf.Geometry.Vector3D(20, 0, 0)))]);
        var threeMf = Core.Export.ShapeExport.Write(new Core.Export.ExportTarget(new NodeId("pair"), "pair", pair, [new("base", pair.Solids()[0]), new("lid", pair.Solids()[1])]),
                                                     Core.Export.ShapeFormat.ThreeMf, settings).Data;
        var bodies = N(BuiltIn.ImportMeshId, ("file", File("pair.3mf", threeMf)));
        yield return ("3mf-two-bodies-made-solids", Graph.Of(bodies, N(BuiltIn.MeshSolidId, ("mesh", new NodeReference(bodies.Id)))));

        // The same plate as a BREP, which says no unit, its hole's edges filleted; and the pair as a glTF by Swarf's own export
        // (metres, Y up), its bodies' names kept, each made a solid.
        var brep = N(BuiltIn.ImportBrepId, ("file", File("plate.brep", Core.Export.ShapeExport.Write(new Part(plate), new NodeId("plate"), "plate", Core.Export.ShapeFormat.Brep, settings).Data)));
        yield return ("brep-plate-filleted", Graph.Of(brep,
            N("op.fillet", ("edges", new Selector(Selects.Edges, new NodeReference(brep.Id), SelectorSteps.Parse(".Where(GeomType.Circle)"), null)),
              ("radius", new Literal(new NumberValue(1, Dimension.Length))))));
        var glb = Core.Export.ShapeExport.Write(new Core.Export.ExportTarget(new NodeId("pair"), "pair", pair, [new("base", pair.Solids()[0]), new("lid", pair.Solids()[1])]),
                                                 Core.Export.ShapeFormat.Gltf, settings).Data;
        var scene = N(BuiltIn.ImportMeshId, ("file", File("pair.glb", glb)));
        yield return ("glb-two-bodies-made-solids", Graph.Of(scene, N(BuiltIn.MeshSolidId, ("mesh", new NodeReference(scene.Id)))));

        // A 3MF written as a soup (every triangle its own three points, as many programs write one), moved and turned, then
        // made a solid: its points at one place are one (C28), in the graph and the exported code alike.
        var soup = N(BuiltIn.ImportMeshId, ("file", File("soup.3mf", SoupThreeMf())));
        var soupMoved = N("op.move", ("shape", new NodeReference(soup.Id)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(3.3, -1.7, 0.1)));
        var soupTurned = N("op.rotate", ("shape", new NodeReference(soupMoved.Id)), ("angle", new Literal(new NumberValue(33, Dimension.Angle))));
        yield return ("3mf-soup-moved-made-solid", Graph.Of(soup, soupMoved, soupTurned, N(BuiltIn.MeshSolidId, ("mesh", new NodeReference(soupTurned.Id)))));

        // A reference image (a 40 × 20 pixel picture) scaled by two points 30 pixels apart said to be 15 mm, turned and moved
        // on XY, half seen through; and one not yet scaled, which says so.
        var picture = TestPictures.Png(40, 20, (x, y) => ((byte)(x * 6), (byte)(y * 12), 90, 255));
        static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
        static Literal Length(double x) => new(new NumberValue(x, Dimension.Length));
        yield return ("reference-image-scaled", Graph.Of(
            N(BuiltIn.ImportImageId, ("file", File("bracket photo.png", picture)), ("x", Length(5)), ("y", Length(-2)), ("turn", new Literal(new NumberValue(10, Dimension.Angle))),
              ("scale", new Literal(new ChoiceValue(BuiltIn.ScaleByPoints))), ("from-x", Plain(5)), ("from-y", Plain(10)), ("to-x", Plain(35)), ("to-y", Plain(10)),
              ("distance", Length(15)), ("opacity", Plain(0.4))),
            N(BuiltIn.ImportImageId, ("file", File("sketch.png", picture)))));
    }

    /// <summary>
    /// The file's form for a suppressed node (D2 of docs/format-4.md, "Suppress"), and what each kind of node gives when
    /// it is suppressed or off with one: a fillet handing its solid on; a sketch, with an extrusion joined to a plate that
    /// hands the plate on and one as a new solid that is off with it; a cut's tool; a number used in a box's size; the last
    /// node of the graph; a step in a group, in a branch and in a loop's body; and a function's body. Each with the nodes to
    /// suppress, once it is made and filled.
    /// </summary>
    public static IEnumerable<(string Name, Graph Graph, NodeId[] Off)> Suppressed()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Choice(string key) => new(new ChoiceValue(key));
        static NodeReference Ref(Node n) => new(n.Id);
        static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);
        static Node Plate() => N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(6))).WithName("plate");
        static Selector Top(Node of, Core.Selection.Selects selects) => Selectors.Make(selects, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(of));
        static Node Pin() => N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(20)), ("align", Choice("centre"))).WithName("pin");

        {
            var plate = Plate();
            var round = N("op.fillet", ("edges", Top(plate, Core.Selection.Selects.Edges)), ("radius", Mm(1))).WithName("round");
            var moved = N("op.move", ("shape", Ref(round)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 5)));
            yield return ("a-fillet", Graph.Of(plate, round, moved), [round.Id]);
        }

        {
            var plate = Plate();
            var boss = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(8)).WithArgument("plane", Top(plate, Core.Selection.Selects.Faces)).WithName("boss");
            var joined = N("op.extrude", ("profile", Ref(boss)), ("distance", Mm(4)), ("result", Choice("join")), ("target", Ref(plate))).WithName("raised");
            var alone = N("op.extrude", ("profile", Ref(boss)), ("distance", Mm(4))).WithName("peg");
            var moved = N("op.move", ("shape", Ref(alone)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(30, 0, 0)));
            yield return ("a-sketch-and-what-is-off-with-it", Graph.Of(plate, boss, joined, alone, moved), [boss.Id]);
        }

        {
            var plate = Plate();
            var pin = Pin();
            var cut = N("op.cut", ("target", Ref(plate)), ("tool", Ref(pin))).WithName("drilled");
            yield return ("a-cut-tool", Graph.Of(plate, pin, cut), [pin.Id]);
        }

        {
            var size = N("value.number", ("value", Mm(12))).WithName("size");
            var box = N("part.box", ("length", Ref(size)), ("width", Mm(10)), ("height", Mm(10)));
            yield return ("a-number", Graph.Of(size, box), [size.Id]);
        }

        {
            var plate = Plate();
            var pin = Pin();
            yield return ("the-last-node", Graph.Of(plate, pin), [pin.Id]);
        }

        {
            // In a group, its last shape suppressed: the group's shape is the step before; in a branch, its last node off:
            // the branch gives the one before.
            var body = Plate().WithName("body");
            var round = N("op.fillet", ("edges", Top(body, Core.Selection.Selects.Edges)), ("radius", Mm(1))).WithName("round");
            var group = N(Flow.Group).WithName("part").WithBlocks(Block.Of("nodes", body, round));
            var chamfer = N("op.move", ("shape", Ref(group)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 30, 0))).WithName("beside");
            var branch = N(Flow.If, ("condition", new Literal(new BooleanValue(true))), (Flow.From, Ref(chamfer)))
                .WithBlocks(Block.Of("then", N("op.move", ("shape", Ref(chamfer)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 10)))), Block.Of("else"));
            var moved = branch.Blocks[0].Nodes[0];
            yield return ("in-a-group-and-a-branch", Graph.Of(group, chamfer, branch), [round.Id, moved.Id]);
        }

        {
            // A step of a loop's body: each pass cuts a hole; the cut suppressed, the loop gives the plate it started from.
            var plate = Plate();
            var pin = Pin();
            var loop = N(Flow.Repeat, ("count", new Literal(new NumberValue(3, Dimension.None))), (Flow.From, Ref(plate))).WithName("holes");
            var placed = N("op.move", ("shape", Ref(pin)), ("by", new Call("value.vector", 1, Node.Args(
                ("x", new Call("math.multiply", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(10))))), ("y", Mm(0)), ("z", Mm(0))))));
            var cut = N("op.cut", ("target", Ref(loop)), ("tool", Ref(placed))).WithName("hole");
            yield return ("in-a-loop", Graph.Of(plate, pin, loop.WithBlocks(Block.Of("body", placed, cut))), [cut.Id]);
        }

        static Node Slab(double length) => N("part.box", ("length", Mm(length)), ("width", Mm(10)), ("height", Mm(10)));

        {
            // A list's first item suppressed: a path by place still reaches the item it reached, and a whole use of the
            // list (its count) is given it without the item.
            var (a, b, c) = (Slab(10).WithName("a"), Slab(20).WithName("b"), Slab(30).WithName("c"));
            var parts = N(Flow.List).WithName("parts").WithBlocks(Block.Of("items", a, b, c));
            var count = N("list.count", ("list", Ref(parts))).WithName("count");
            var moved = N("op.move", ("shape", new PathReference(Ref(parts), Schematiq.Collections.SchematiqList.Create<PathStep>(new IndexStep(1)))),
                ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 20)));
            yield return ("a-list-item-by-place", Graph.Of(parts, count, moved), [a.Id]);
        }

        {
            // A group's step suppressed: a path by name through the group to it is handed what it worked on; the group's
            // shape is what its last shape hands on.
            var body = Plate().WithName("body");
            var round = N("op.fillet", ("edges", Top(body, Core.Selection.Selects.Edges)), ("radius", Mm(1))).WithName("round");
            var group = N(Flow.Group).WithName("part").WithBlocks(Block.Of("nodes", body, round));
            var named = N("op.move", ("shape", new PathReference(Ref(group), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep("round")))),
                ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 50, 0))).WithName("named");
            var whole = N("op.move", ("shape", Ref(group)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, -50, 0))).WithName("whole");
            yield return ("a-group-member-by-name", Graph.Of(group, named, whole), [round.Id]);
        }

        {
            // A loop over a list with an item off: it runs as many passes as the list has items left, cutting them all.
            var plate = Plate();
            var pin = Pin();
            var items = new[] { -10.0, 0, 10 }.Select(x => N("op.move", ("shape", Ref(pin)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(x, 0, 0)))).ToArray();
            var pins = N(Flow.List).WithName("pins").WithBlocks(Block.Of("items", items));
            var count = N("list.count", ("list", Ref(pins))).WithName("count");
            var loop = N(Flow.Repeat, ("count", Ref(count)), (Flow.From, Ref(plate))).WithName("passes");
            var cut = N("op.cut", ("target", Ref(loop)), ("tool", Ref(pins))).WithName("drilled");
            yield return ("a-loop-over-a-list", Graph.Of(plate, pin, pins, count, loop.WithBlocks(Block.Of("body", cut))), [items[0].Id]);
        }

        {
            // A function whose every step is suppressed: a call of it is off with that step, and hands its first input on.
            var spare = N("part.sphere", ("diameter", Mm(8))).WithName("spare");
            var function = new Function("fn.spare", "Spare", Schematiq.Collections.SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)),
                Schematiq.Collections.SchematiqList.Create(spare));
            var plate = Plate();
            var call = Node.Create("fn.spare", 1, ("shape", Ref(plate))).WithName("called");
            var moved = N("op.move", ("shape", Ref(call)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 5)));
            yield return ("a-functions-result", Graph.Of(plate, call, moved) with { Functions = Schematiq.Collections.SchematiqList.Create(function) }, [spare.Id]);
        }
    }

    public static IEnumerable<(string Name, Graph Graph)> Forms()
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Choice(string key) => new(new ChoiceValue(key));
        static NodeReference Ref(Node n) => new(n.Id);
        static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);
        static Node Rectangle() => Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle); // 40 × 20 from the origin, as a new sketch was until F11
        static Node Circle() => Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(10));
        static Argument By(double x, double y, double z) => Kerf.Swarf.Core.Operations.Literals.Vector(x, y, z);

        {
            var sketch = Rectangle();
            yield return ("move-a-sketch", Graph.Of(sketch, N("op.move", ("shape", Ref(sketch)), ("by", By(10, 5, 0)))));
        }

        {
            var sketch = Rectangle();
            yield return ("rotate-a-sketch", Graph.Of(sketch, N("op.rotate", ("shape", Ref(sketch)), ("axis", new Literal(AxisValue.Named("Z")!)),
                                                                 ("angle", new Literal(new NumberValue(30, Dimension.Angle))))));
        }

        {
            var sketch = Rectangle();
            yield return ("offset-a-sketch", Graph.Of(sketch, N("op.offset", ("shape", Ref(sketch)), ("distance", Mm(-2)))));
        }

        {
            // The shapes made of a sketch's curves, on a plane of their own: a band with round corners and ends along an open
            // line, the scooped end of a rectangle, and a superellipse's hull with a disc beside it.
            var on = ("plane", (Argument)new Literal(PlaneValue.Named("XZ")!));
            var line = Core.Sketching.SketchNodes.Create("line a (0, 0) (30, 0)\nline b (30, 0) (30, 20)\nfix a\nfix b").WithArgument("plane", on.Item2);
            yield return ("line-to-shape-round", Graph.Of(line, N("sketch.line-to-shape", ("sketch", Ref(line)), ("width", Mm(4)), ("corners", Choice("round")), ("ends", Choice("round")))));
            var plate = Rectangle();
            var end = SelectorSteps.Parse(".GroupBy(Axis.X).Last()");
            yield return ("full-round-hollow", Graph.Of(plate, N("sketch.full-round", ("edge", new Selector(Selects.Edges, Ref(plate), end, null)), ("hollow", new Literal(new BooleanValue(true))))));
            var squircle = N("sketch.superellipse", ("width", Mm(30)), ("height", Mm(20)), on);
            var disc = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(8)).WithArgument("plane", on.Item2);
            var beside = N("op.move", ("shape", Ref(disc)), ("by", By(40, 0, 0)));
            var both = N("op.join", ("target", Ref(squircle)), ("tool", Ref(beside)));
            yield return ("hull-of-two-shapes", Graph.Of(squircle, disc, beside, both, N("sketch.hull", ("sketch", Ref(both)))));
        }

        {
            // A plate with a hole through it and a rod standing in the hole's place, leaning: cut through, and drawn on planes each
            // way Project can (the whole solid filled, its lines, a face's outline, picked edges filled).
            var plate = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(6)));
            var rod = N("part.cylinder", ("diameter", Mm(8)), ("height", Mm(30)), ("align", Choice("centre")));
            var lean = N("op.rotate", ("shape", Ref(rod)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", new Literal(new NumberValue(20, Dimension.Angle))));
            var cut = N("op.cut", ("target", Ref(plate)), ("tool", Ref(lean)));
            Literal On(string key) => new(PlaneValue.Named(key)!);
            var top = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
            yield return ("section-of-a-slanted-hole", Graph.Of(plate, rod, lean, cut, N("sketch.section", ("shape", Ref(cut)), ("plane", On("YZ")))));
            yield return ("project-a-solid", Graph.Of(plate, rod, lean, cut, N("sketch.project", ("shape", Ref(cut)), ("plane", On("XY")))));
            yield return ("project-lines", Graph.Of(plate, rod, lean, cut, N("sketch.project", ("shape", Ref(cut)), ("plane", On("XZ")), ("gives", Choice("lines")))));
            yield return ("project-faces", Graph.Of(plate, rod, lean, cut, N("sketch.project", ("of", Choice("faces")), ("faces", new Selector(Selects.Faces, Ref(cut), top, null)), ("plane", On("XY")))));
            yield return ("project-edges", Graph.Of(plate, rod, lean, cut, N("sketch.project", ("of", Choice("edges")), ("edges", new Selector(Selects.Edges, Ref(cut), top, null)), ("plane", On("XY")))));
        }

        {
            // A plate 60 × 20 with a hole of radius 3, patterned in a line 5 in all, 10 apart, every face extruded 4 (the plate
            // less five holes, and each hole's disc: 1200 · 4 mm³ in all; C20, 22 November 2026).
            var sketch = Core.Sketching.SketchNodes.Create(string.Join('\n',
                "line bottom (0, 0) (60, 0)", "line right (60, 0) (60, 20)", "line top (60, 20) (0, 20)", "line left (0, 20) (0, 0)",
                "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
                "fix bottom", "fix top", "fix left", "circle hole (10, 10) 3", "fix hole", "pattern-line row of hole count 5 spacing 10 mm"));
            yield return ("sketch-with-a-line-pattern-extruded", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(4)))));
        }

        {
            // A hole on a fixed line, its x free, held 10 from its own first copy, 10 apart: always true, so a freedom left and
            // the distance said to repeat (C20, request 36, draft 38; it was refused, copies following one way, before).
            var sketch = Core.Sketching.SketchNodes.Create(
                "line base (-50, 0) (100, 0)\nfix base\ncircle hole (5, 0) 2\nradius hole = 2 mm\non hole.center base\npattern-line row of hole count 2 spacing 10 mm\n" +
                "distance hole.center row[1]/hole.center = 10 mm");
            yield return ("sketch-with-a-copy-held-to-its-source", Graph.Of(sketch));
        }

        {
            // A plate 100 × 40 with a row of five holes of radius 3, the first 10 from the left, the last 10 from the right, its
            // spacing driven (draft 38): 20, set by the solve; the plate less five holes, extruded 4 (4000 − 45π) · 4 mm³ and the discs.
            var sketch = Core.Sketching.SketchNodes.Create(string.Join('\n',
                "line bottom (0, 0) (100, 0)", "line right (100, 0) (100, 40)", "line top (100, 40) (0, 40)", "line left (0, 40) (0, 0)",
                "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
                "fix bottom", "vertical left", "length left = 40 mm", "vertical right", "horizontal top", "circle hole (10, 20) 3", "radius hole = 3 mm", "distance hole.center bottom = 20 mm",
                "distance hole.center left = 10 mm", "pattern-line row of hole count 5 step 20 mm", "distance row[4]/hole.center right = 10 mm"));
            yield return ("sketch-with-a-row-dimensioned-from-both-edges", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(4)))));
        }

        {
            // A disc of radius 30 with six holes of radius 2 round its centre, 20 out, every face extruded 5.
            var sketch = Core.Sketching.SketchNodes.Create(string.Join('\n',
                "circle rim (0, 0) 30", "coincident rim.center origin", "radius rim = 30 mm", "circle hole (20, 0) 2", "fix hole",
                "pattern-circle ring of hole count 6"));
            yield return ("sketch-with-a-circle-pattern-extruded", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(5)))));
        }

        {
            // A 40 × 20 profile and its offset 2 outside, sharp: a wall of 44 · 24 − 800 = 256 mm², and the inner face, extruded 10.
            var sketch = Core.Sketching.SketchNodes.Create(string.Join('\n',
                "line bottom (0, 0) (40, 0)", "line right (40, 0) (40, 20)", "line top (40, 20) (0, 20)", "line left (0, 20) (0, 0)",
                "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
                "fix bottom", "fix top", "fix left", "offset wall of bottom right top left distance 2 mm outside"));
            yield return ("sketch-with-an-offset-extruded", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(10)))));
        }

        {
            // A 40 × 20 profile with a 0.71 mm chamfer, offset 2 inside: the chamfer drops out, the inner loop 36 × 16 = 576 mm².
            var sketch = Core.Sketching.SketchNodes.Create(string.Join('\n',
                "line bottom (0, 0) (39.29, 0)", "line cut (39.29, 0) (40, 0.71)", "line right (40, 0.71) (40, 20)", "line top (40, 20) (0, 20)", "line left (0, 20) (0, 0)",
                "fix bottom", "fix cut", "fix right", "fix top", "fix left", "offset wall of bottom cut right top left distance 2 mm inside"));
            yield return ("sketch-with-an-offset-past-a-chamfer", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(5)))));
        }

        {
            // An ellipse held by its radii, level, about the origin, extruded: π · 20 · 5 · 10 mm³ (C20, 22 November 2026).
            var sketch = Core.Sketching.SketchNodes.Create("""
                ellipse oval (1, 2) (22, 3) 4
                coincident oval.center origin
                horizontal oval
                major-radius oval = 20 mm
                minor-radius oval = 5 mm
                """);
            yield return ("sketch-with-an-ellipse-extruded", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(10)))));
        }

        {
            // A spline closed smoothly as the Spline tool closes it, each control point fixed, extruded.
            var sketch = Core.Sketching.SketchNodes.Create("""
                spline loop (10, 0) (10, 10) (-10, 10) (-10, -10) (10, -10) (10, 0)
                line loop_closing (10, -10) (10, 10) construction
                coincident loop_closing.start loop.p4
                coincident loop_closing.end loop.p1
                midpoint loop.start loop_closing
                coincident loop.end loop.start
                fix loop.p1
                fix loop.p2
                fix loop.p3
                fix loop.p4
                """);
            yield return ("sketch-with-a-spline-extruded", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(5)))));
        }

        foreach (var op in new[] { "op.join", "op.cut", "op.intersect" })
        {
            // A circle on the middle of the rectangle's right side, so each of the three has something to do.
            var target = Rectangle();
            var circle = Circle();
            var moved = N("op.move", ("shape", Ref(circle)), ("by", By(40, 10, 0)));
            yield return ($"{op[3..]}-two-sketches", Graph.Of(target, circle, moved, N(op, ("target", Ref(target)), ("tool", Ref(moved)))));
        }

        foreach (var op in new[] { "op.join", "op.cut", "op.intersect" })
        {
            // Two pins through a plate, as a list: what Union all and Cut all did, and an intersection with all of them.
            var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(6)));
            var pin = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(20)), ("align", Choice("centre")));
            var pins = N(Flow.List).WithBlocks(Block.Of("items", N("op.move", ("shape", Ref(pin)), ("by", By(-6, 0, 0))),
                                                                 N("op.move", ("shape", Ref(pin)), ("by", By(-4, 0, 0)))));
            yield return ($"{op[3..]}-a-list-of-tools", Graph.Of(plate, pin, pins, N(op, ("target", Ref(plate)), ("tool", Ref(pins)))));
        }

        {
            var box = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(box));
            yield return ("extrude-faces", Graph.Of(box, N("op.extrude", ("profile", top), ("distance", Mm(4)), ("result", Choice("join")), ("target", Ref(box)))));
        }

        {
            var sketch = Rectangle();
            yield return ("extrude-symmetric", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(10)), ("extent", Choice("symmetric")))));
        }

        // How far an Extrude goes and its taper (phase 3's feature depth): up to a slanted face, through a block, and a
        // tapered boss, symmetric.
        {
            var slab = N("part.box", ("length", Mm(60)), ("width", Mm(60)), ("height", Mm(4)));
            var tilted = N("op.rotate", ("shape", Ref(slab)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", new Literal(new NumberValue(20, Dimension.Angle))));
            var raised = N("op.move", ("shape", Ref(tilted)), ("by", By(20, 10, 30)));
            var sketch = Rectangle();
            yield return ("extrude-up-to-a-face", Graph.Of(slab, tilted, raised, sketch, N("op.extrude", ("profile", Ref(sketch)), ("extent", Choice("up-to-face")),
                ("face", Sel.Faces(Ref(raised), ".Near(20, 10, 20)")), ("result", Choice("new")))));
        }

        {
            var block = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10)));
            var sketch = Rectangle();
            yield return ("extrude-through", Graph.Of(block, sketch, N("op.extrude", ("profile", Ref(sketch)), ("extent", Choice("through")),
                ("result", Choice("cut")), ("target", Ref(block)))));
        }

        // A Chamfer of two lengths and of a length and an angle, and Scale of a solid and of a sketch (phase 3's feature depth).
        {
            var box = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
            Node Chamfer(string kind, (string, Argument) figure) => N("op.chamfer", ("edges", Sel.Edges(Ref(box), ".GroupBy(Axis.Z).Last()")),
                ("kind", Choice(kind)), ("length", Mm(1)), figure, ("face", Sel.Faces(Ref(box), ".GroupBy(Axis.Z).Last()")));
            yield return ("chamfer-two-lengths", Graph.Of(box, Chamfer("two-lengths", ("second", Mm(3)))));
            yield return ("chamfer-length-and-angle", Graph.Of(box, Chamfer("angle", ("angle", new Literal(new NumberValue(30, Dimension.Angle))))));
            // By a ball's radius (Kerf 0.13.0): its other inputs are for the other kinds.
            yield return ("chamfer-by-a-ball", Graph.Of(box, N("op.chamfer", ("edges", Sel.Edges(Ref(box), ".GroupBy(Axis.Z).Last()")), ("kind", Choice("ball")), ("radius", Mm(1.5)))));
            // The whole smooth run on from one edge picked: the rim of a plate with its uprights rounded.
            var eased = N("op.fillet", ("edges", Sel.Edges(Ref(box), ".ParallelTo(Axis.Z)")), ("radius", Mm(3)));
            yield return ("chamfer-a-smooth-run", Graph.Of(box, eased, N("op.chamfer", ("edges", Sel.Edges(Ref(eased), ".Near(0, -10, 10).Chain()")), ("length", Mm(1)))));
            // Faces moved into a solid: a hole's wall and the top, each by its own node.
            var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30)));
            var holed = N("op.cut", ("target", Ref(box)), ("tool", Ref(bore)));
            var wider = N("op.move-faces", ("faces", Sel.Faces(Ref(holed), ".Where(GeomType.Cylinder)")), ("distance", Mm(-1)));
            yield return ("move-a-holes-wall-and-the-top", Graph.Of(box, bore, holed, wider, N("op.move-faces", ("faces", Sel.Faces(Ref(wider), ".GroupBy(Axis.Z).Last()")), ("distance", Mm(2)))));
            yield return ("scale-a-solid", Graph.Of(box, N("op.scale", ("shape", Ref(box)), ("factor", new Literal(new NumberValue(1.5, Dimension.None))),
                ("about", By(-15, -10, 0)))));
            var sketch = Rectangle();
            yield return ("scale-a-sketch", Graph.Of(sketch, N("op.scale", ("shape", Ref(sketch)), ("factor", new Literal(new NumberValue(0.5, Dimension.None))))));
        }

        {
            var sketch = Rectangle();
            yield return ("extrude-tapered", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(10)), ("extent", Choice("symmetric")),
                ("taper", new Literal(new NumberValue(5, Dimension.Angle))))));
        }

        // A taper's corners rounded, and its hole leaning with the outside (docs/kerf-features.md, step 2): a funnel, square.
        {
            var outer = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20));
            var inner = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(8, 8));
            var ring = N("op.cut", ("target", Ref(outer)), ("tool", Ref(inner)));
            yield return ("extrude-tapered-rounded-holes-with-the-outside", Graph.Of(outer, inner, ring, N("op.extrude", ("profile", Ref(ring)), ("distance", Mm(5)),
                ("taper", new Literal(new NumberValue(-10, Dimension.Angle))), ("corners", Choice("rounded")), ("holes", Choice("with-outside")))));
        }

        // A Split along a curved face, and along the two faces of a step (docs/kerf-features.md, step 1).
        {
            var box = N("part.box", ("length", Mm(40)), ("width", Mm(40)), ("height", Mm(20)), ("align", Choice("centre")));
            var drum = N("part.cylinder", ("diameter", Mm(120)), ("height", Mm(100)), ("align", Choice("centre")));
            var lying = N("op.rotate", ("shape", Ref(drum)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", new Literal(new NumberValue(90, Dimension.Angle))));
            var under = N("op.move", ("shape", Ref(lying)), ("by", By(0, 0, -60)));
            yield return ("split-by-a-curved-face", Graph.Of(box, drum, lying, under, N("op.split", ("shape", Ref(box)),
                ("plane", Sel.Faces(Ref(under), ".Where(GeomType.Cylinder)")), ("keep", Choice("top")))));
            var blank = N("part.box", ("length", Mm(100)), ("width", Mm(100)), ("height", Mm(50)), ("align", Choice("centre")));
            var away = N("op.move", ("shape", Ref(blank)), ("by", By(50, 0, 25)));
            var step = N("op.cut", ("target", Ref(blank)), ("tool", Ref(away)));
            yield return ("split-by-joined-faces", Graph.Of(box, blank, away, step, N("op.split", ("shape", Ref(box)),
                ("plane", Sel.Faces(Ref(step), ".Near(0, 0, 0, 2)")), ("keep", Choice("both")))));
        }

        // A Shell's square corners, and a Thicken to one side (docs/kerf-features.md, step 3).
        {
            var box = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
            yield return ("shell-with-sharp-corners", Graph.Of(box, N("op.shell", ("openings", Sel.Faces(Ref(box), ".GroupBy(Axis.Z).Last()")),
                ("thickness", Mm(2)), ("side", Choice("outside")), ("corners", Choice("sharp")))));
            yield return ("thicken-to-one-side", Graph.Of(box, N("op.thicken", ("faces", Sel.Faces(Ref(box), ".Near(0, 0, 5, 2)")), ("thickness", Mm(2)),
                ("direction", Choice("one-side")), ("towards", new Literal(AxisValue.Named("Z")!)), ("result", Choice("new")))));
        }

        // Part of a turn of each round primitive, and a dome (docs/kerf-features.md, step 4).
        foreach (var op in new[] { "part.cylinder", "part.sphere", "part.cone", "part.torus" })
        {
            yield return ($"{op[5..]}-part-turn", Graph.Of(N(op, ("angle", new Literal(new NumberValue(120, Dimension.Angle))))));
        }

        yield return ("sphere-dome", Graph.Of(N("part.sphere", ("diameter", Mm(20)), ("from-latitude", new Literal(new NumberValue(0, Dimension.Angle))))));

        // An Extrude up to a solid's next and last face, and at a slant (docs/kerf-features.md, step 2).
        {
            var low = N("part.box", ("length", Mm(100)), ("width", Mm(80)), ("height", Mm(4)));
            var high = N("op.move", ("shape", Ref(low)), ("by", By(0, 0, 20)));
            var both = N("op.join", ("target", Ref(low)), ("tool", Ref(high)));
            var circle = Circle();
            var raised = N("op.move", ("shape", Ref(circle)), ("by", By(0, 0, 4)));
            yield return ("extrude-up-to-the-next-face", Graph.Of(low, high, both, circle, raised, N("op.extrude", ("profile", Ref(raised)), ("extent", Choice("up-to-next")),
                ("result", Choice("join")), ("target", Ref(both)))));
            yield return ("extrude-up-to-the-last-face", Graph.Of(low, high, both, circle, raised, N("op.extrude", ("profile", Ref(raised)), ("extent", Choice("up-to-last")),
                ("of", Ref(both)), ("result", Choice("new")))));
            var leaning = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(20)));
            var leant = N("op.rotate", ("shape", Ref(leaning)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", new Literal(new NumberValue(30, Dimension.Angle))));
            var sketch = Circle();
            yield return ("extrude-slanted", Graph.Of(leaning, leant, sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(10)), ("direction", Choice("slanted")),
                ("along", Sel.Pointing(Sel.Edges(Ref(leant), ".Near(5.866, 1, 8.16)"), "plus-z")))));
        }

        foreach (var op in new[] { "part.box", "part.cylinder", "part.sphere", "part.cone", "part.torus", "part.wedge" })
        {
            yield return ($"{op[5..]}-centred", Graph.Of(N(op, ("align", Choice("centre")))));
        }

        // What a Sketch takes (D11, F11): a sketch drawn on a face, by the face's frame, extruded onto it; a sketch on a
        // face's plane with its origin moved to the face's centre, a circle held to that origin; an empty sketch on a
        // standard plane moved along its normal; and Text on a face.
        {
            var plate = N("part.box", ("length", Mm(60)), ("width", Mm(30)), ("height", Mm(8)));
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(plate));
            var boss = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.RoundedRectangle(20, 12, 3)).WithArgument("plane", top);
            yield return ("sketch-on-a-face", Graph.Of(plate, boss, N("op.extrude", ("profile", Ref(boss)), ("distance", Mm(5)), ("result", Choice("join")), ("target", Ref(plate)))));
        }

        {
            // The plate's right half raised, so its top face's centre isn't over the model's origin: the circle, held to the
            // sketch's origin, stands at the face's centre.
            var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(8)));
            var moved = N("op.move", ("shape", Ref(plate)), ("by", By(25, 0, 0)));
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(moved));
            var centre = N("plane.of-face", ("face", top), ("origin", Choice("centre")));
            var hole = Core.Sketching.SketchNodes.Create("circle c (3, 2) 5\ncoincident c.center origin\ndiameter c = 10 mm").WithArgument("plane", Ref(centre));
            yield return ("sketch-with-its-origin-moved", Graph.Of(plate, moved, centre, hole,
                N("op.extrude", ("profile", Ref(hole)), ("distance", Mm(4)), ("result", Choice("cut")), ("target", Ref(moved)))));
        }

        yield return ("sketch-empty", Graph.Of(N(Flow.Sketch, ("plane", new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XZ")!)), ("distance", Mm(5))))))
            .WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes))));

        {
            var plate = N("part.box", ("length", Mm(60)), ("width", Mm(30)), ("height", Mm(8)));
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(plate));
            var words = N("sketch.text", ("text", new Literal(new TextValue("F11"))), ("size", Mm(8)), ("plane", top));
            yield return ("text-on-a-face", Graph.Of(plate, words, N("op.extrude", ("profile", Ref(words)), ("distance", Mm(1)), ("result", Choice("join")), ("target", Ref(plate)))));
        }

        {
            // A Text's other choices: under the inside of a circle, off its middle; and in a font the document holds.
            var ring = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(40)).WithArgument("plane", new Literal(PlaneValue.Named("XZ")!));
            yield return ("text-round-a-circle", Graph.Of(ring, N("sketch.text", ("text", new Literal(new TextValue("Swarf"))), ("size", Mm(6)), ("lies", Choice("path")),
                ("path", Ref(ring)), ("across", Choice("left")), ("sits", Choice("astride")), ("shift", Mm(3)), ("reverse", new Literal(new BooleanValue(true))))));
            yield return ("text-in-a-files-font", Graph.Of(N("sketch.text", ("text", new Literal(new TextValue("AI"))), ("source", Choice("file")),
                ("file", new Literal(Core.Imports.ImportFiles.Embedded("tiny.ttf", TinyFont.Bytes()))), ("face", new Literal(new TextValue("Swarf Tiny Regular"))))));
        }

        // Model edges (D11, F11b): a hole on the plate's top face held 10 mm in from its left and
        // front edges, cut through; and a ring on XY held concentric with a boss's top rim, a circle, extruded.
        {
            var plate = N("part.box", ("length", Mm(60)), ("width", Mm(30)), ("height", Mm(8)));
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(plate));
            var hole = Referring(N(Flow.Sketch, ("plane", top)), [("left", Ref(plate), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"),
                                                                  ("front", Ref(plate), ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()")],
                "circle hole (-18, -3) 3", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm", "diameter hole = 6 mm");
            yield return ("sketch-with-model-edges", Graph.Of(plate, hole,
                N("op.extrude", ("profile", Ref(hole)), ("distance", Mm(20)), ("extent", Choice("symmetric")), ("result", Choice("cut")), ("target", Ref(plate)))));
        }

        {
            var post = N("part.cylinder", ("diameter", Mm(12)), ("height", Mm(20)));
            var boss = N("op.move", ("shape", Ref(post)), ("by", By(5, 3, 0)));
            var ring = Referring(N(Flow.Sketch), [("rim", Ref(boss), ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()")],
                "circle ring (4, 4) 9", "concentric ring rim", "diameter ring = 20 mm");
            yield return ("sketch-with-a-circle-held-to-a-model-edge", Graph.Of(post, boss, ring, N("op.extrude", ("profile", Ref(ring)), ("distance", Mm(2)))));
        }

        // Patterns and mirrors about any plane or axis and along a path (22 November 2026): one of each new form.
        static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));
        static Selector Faces(Node of, string steps) => Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(steps), Ref(of));
        static Node Pin(double x, double y, double z, out Node box)
        {
            box = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(2)));
            return N("op.move", ("shape", Ref(box)), ("by", By(x, y, z)));
        }

        {
            // A 10 mm half block mirrored about its own right face: a block 20 long.
            var half = N("part.box", ("length", Mm(10)), ("width", Mm(20)), ("height", Mm(8)));
            var moved = N("op.move", ("shape", Ref(half)), ("by", By(5, 0, 0)));
            yield return ("mirror-about-a-face", Graph.Of(half, moved, N("op.mirror", ("shape", Ref(moved)), ("plane", Faces(moved, ".GroupBy(Axis.X).Last()")),
                ("result", Choice("join")), ("target", Ref(moved)))));
        }

        {
            // A boss on a plate mirrored under it, about the plane midway between the plate's top and bottom.
            var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(6)));
            var boss = Pin(0, 0, 6, out var box);
            var between = N("plane.between", ("faces", Faces(plate, ".ParallelTo(Axis.Z)")));
            yield return ("mirror-between-two-faces", Graph.Of(plate, box, boss, between,
                N("op.mirror", ("shape", Ref(boss)), ("plane", Ref(between)), ("result", Choice("join")), ("target", Ref(plate)))));
        }

        {
            // A block mirrored about a sketch's plane, the sketch moved 12 mm up.
            var block = N("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
            var sketch = Rectangle();
            var up = N("op.move", ("shape", Ref(sketch)), ("by", By(0, 0, 12)));
            var plane = N("plane.of-sketch", ("sketch", Ref(up)));
            yield return ("mirror-about-a-sketchs-plane", Graph.Of(block, sketch, up, plane, N("op.mirror", ("shape", Ref(block)), ("plane", Ref(plane)))));
        }

        {
            // Four pins round a bore's axis, the bore at (15, 0) through a plate.
            var plate = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(4)));
            var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(10)), ("align", Choice("centre")));
            var at = N("op.move", ("shape", Ref(bore)), ("by", By(15, 0, 0)));
            var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(at)));
            var pin = Pin(25, 0, 4, out var box);
            yield return ("pattern-round-a-bores-axis", Graph.Of(plate, bore, at, drilled, box, pin,
                N("op.pattern-circle", ("shape", Ref(pin)), ("count", Plain(4)), ("axis", Sel.Pointing(Faces(drilled, ".Where(GeomType.Cylinder)"), "plus-z")),
                    ("result", Choice("join")), ("target", Ref(drilled)))));
        }

        // Points taken from geometry (docs/kerf-features.md, step 10): part-way round a rim and in from an edge's
        // end, and where lines meet a face.
        {
            var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(6)));
            var post = N("part.cylinder", ("diameter", Mm(8)), ("height", Mm(30)));
            Selector Rim() => Sel.Edges(Ref(post), ".GroupBy(Axis.Z).Last()");
            yield return ("point-part-way-round-a-rim", Graph.Of(post, N("point.along", ("curve", Rim()), ("measured", Choice("part")), ("part", Plain(0.25)))));
            yield return ("point-a-distance-from-an-edges-other-end", Graph.Of(plate, N("point.along", ("curve", Sel.Edges(Ref(plate), ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()")),
                ("measured", Choice("distance")), ("distance", Mm(5)), ("reverse", new Literal(new BooleanValue(true))))));
            var line = N("curve.line", ("start", By(0, 0, -5)), ("end", By(10, 0, 15)));
            var top = Faces(plate, ".GroupBy(Axis.Z).Last()");
            yield return ("point-where-a-line-meets-a-face", Graph.Of(plate, line, N("point.meeting", ("curve", Ref(line)), ("face", top))));
            var across = N("curve.line", ("start", By(-30, 0, 15)), ("end", By(30, 0, 15)));
            yield return ("point-where-a-line-meets-a-face-again", Graph.Of(post, across, N("point.meeting", ("curve", Ref(across)), ("face", Faces(post, ".Where(GeomType.Cylinder)")),
                ("which", Choice("number")), ("number", Plain(2)))));
        }

        // Curves in space (docs/kerf-features.md, step 11), and a sweep along one: points as figures, an expression and a node.
        {
            var width = N("value.number", ("value", Mm(12))).WithName("width");
            var start = N("curve.line", ("start", By(0, 0, 0)), ("end", By(0, 0, 10)));
            var tip = N("point.along", ("curve", Ref(start)), ("measured", Choice("part")), ("part", Plain(1))).WithName("tip");
            Argument Points(params Argument[] items) => new ArgumentList([.. items]);
            var bent = N("curve.polyline", ("points", Points(By(0, 0, 0), Ref(tip), Kerf.Swarf.Core.Operations.Literals.Vector(Ref(width), Mm(0), Mm(20)))));
            var disc = Circle();
            yield return ("sweep-along-a-polyline", Graph.Of(width, start, tip, bent, disc, N("op.sweep", ("path", Ref(bent)), ("sketch", Ref(disc)), ("result", Choice("new")))));
            yield return ("polyline-closed", Graph.Of(N("curve.polyline", ("points", Points(By(0, 0, 0), By(30, 0, 0), By(30, 20, 5))), ("ends", Choice("closed")))));
            yield return ("spline-along-given-ways", Graph.Of(N("curve.spline", ("points", Points(By(0, 0, 0), By(20, 5, 10), By(30, 0, 30))), ("ends", Choice("both")),
                ("leaves", By(0, 0, 1)), ("arrives", By(1, 0, 0)))));
            yield return ("spline-closed", Graph.Of(N("curve.spline", ("points", Points(By(10, 0, 0), By(0, 10, 3), By(-10, 0, 0), By(0, -10, 3))), ("ends", Choice("closed")))));
            var block = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(6)));
            yield return ("curve-round-a-top", Graph.Of(block, N("curve.of-edges", ("edges", Sel.Edges(Ref(block), ".GroupBy(Axis.Z).Last()")), ("reverse", new Literal(new BooleanValue(true))))));
            // Started where the maker picked (22 December 2026): at a corner, by the edge that ends there, for copies; at a point on a circle, for text.
            var started = N("curve.of-edges", ("edges", Sel.Edges(Ref(block), ".GroupBy(Axis.Z).Last()")), ("start", Sel.Edges(Ref(block), ".ParallelTo(Axis.Z).GroupBy(Axis.X)[0].GroupBy(Axis.Y)[0]")));
            var stud = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(12)));
            yield return ("copies-from-a-picked-start", Graph.Of(block, started, stud, N("op.pattern-path", ("shape", Ref(stud)), ("path", Ref(started)), ("count", Plain(4)))));
            var ring = Circle();
            var quarter = N("point.along", ("curve", Ref(ring)), ("measured", Choice("part")), ("part", Plain(0.5)));
            var from = N("curve.of-edges", ("edges", Ref(ring)), ("start", Ref(quarter)));
            yield return ("text-from-a-picked-start", Graph.Of(ring, quarter, from, N("sketch.text", ("text", new Literal(new TextValue("I"))), ("size", Mm(2)), ("lies", Choice("path")), ("path", Ref(from)))));
            // In a loop, each pass remembers where the edge it was given starts.
            var again = N("flow.repeat", ("count", Plain(2)), ("from", Ref(block)));
            var corner = N("point.along", ("curve", Sel.Edges(Ref(again), ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()")), ("measured", Choice("part")), ("part", Plain(0.25)));
            yield return ("point-remembered-by-pass", Graph.Of(block, again.WithBlocks(Block.Of("body", corner, N("op.move", ("shape", Ref(again)), ("by", Ref(corner)))))));
        }

        // A sweep through sections, spaced along a bend and left where they are, one with a hole in each; and beside a rail,
        // sections and all (step 15, 22 December 2026).
        {
            static Node Round(double diameter) => Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(diameter));
            var path = N("curve.spline", ("points", new ArgumentList([By(0, 0, 0), By(20, 5, 10), By(30, 0, 40)])), ("ends", Choice("open")));
            var (wide, bore) = (Round(12), Round(6));
            var pipe = N("op.cut", ("target", Ref(wide)), ("tool", Ref(bore)));
            var (narrow, hole) = (Round(8), Round(4));
            var list = N("value.list").WithBlocks(Block.Of("items", N("op.cut", ("target", Ref(narrow)), ("tool", Ref(hole)))));
            yield return ("sweep-through-sections", Graph.Of(path, wide, bore, pipe, narrow, hole, list, N("op.sweep", ("path", Ref(path)), ("sketch", Ref(pipe)), ("sections", Ref(list)))));

            var straight = N("curve.line", ("start", By(0, 0, 0)), ("end", By(0, 0, 30)));
            var first = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(8, 4));
            Node Raised(double height) => N("sketch.place", ("sketch", Ref(first)), ("plane", new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", Mm(height))))));
            var placed = N("value.list").WithBlocks(Block.Of("items", Raised(10), Raised(30)));
            var beside = N("curve.helix", ("pitch", Mm(120)), ("height", Mm(30)), ("diameter", Mm(30)));
            yield return ("sweep-facing-a-rail", Graph.Of(straight, first, beside, N("op.sweep", ("path", Ref(straight)), ("sketch", Ref(first)), ("rail", Ref(beside)))));
            yield return ("sweep-through-sections-where-they-are", Graph.Of(straight, first, placed, N("op.sweep", ("path", Ref(straight)), ("sketch", Ref(first)), ("profile", Choice("where-it-is")), ("sections", Ref(placed)))));

            // Drawn in to one of them, and never past it: a stretch at a time.
            var disc = Round(8);
            var drawnIn = N("value.list").WithBlocks(Block.Of("items", Round(8), Round(8), Round(2), Round(8), Round(8)));
            yield return ("sweep-kept-between-its-sections", Graph.Of(straight, disc, drawnIn, N("op.sweep", ("path", Ref(straight)), ("sketch", Ref(disc)), ("sections", Ref(drawnIn)))));
        }

        // A loft's ends (step 12a, 22 December 2026): each way it leaves a section, a point at its end, and Don't bulge.
        {
            static Node At(Node sketch, double height) => N("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneAt(height)));
            static Node Through(params Node[] items) => N("value.list").WithBlocks(Block.Of("items", items));
            static Argument PlaneAt(double height) => height == 0 ? new Literal(PlaneValue.Named("XY")!)
                : new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", Mm(height))));
            static Node Tip(double x, double z) => N("value.vector", ("x", Mm(x)), ("y", Mm(0)), ("z", Mm(z)));
            static Node Round(double diameter) => Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(diameter));

            var box = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(10)));
            var square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20));
            var disc = Round(10);
            var through = Through(At(square, 10), At(disc, 30));
            yield return ("loft-carrying-on-a-boxs-sides", Graph.Of(box, square, disc, through, N("op.loft", ("sections", Ref(through)), ("start", Choice("tangent")),
                ("start-faces", Faces(box, ".GroupBy(Axis.Z)[1]")), ("start-weight", Plain(1.5)), ("result", Choice("join")), ("target", Ref(box)))));

            var ball = N("part.sphere", ("diameter", Mm(20)), ("align", Choice("centre")));
            var ring = Round(16);
            disc = Round(10);
            through = Through(At(ring, 6), At(disc, 20));
            yield return ("loft-carrying-on-a-balls-curvature", Graph.Of(ball, ring, disc, through, N("op.loft", ("sections", Ref(through)), ("start", Choice("curvature")),
                ("start-faces", Faces(ball, "")), ("try-for", Choice("2-minutes")), ("result", Choice("join")), ("target", Ref(ball)))));

            square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20));
            disc = Round(10);
            through = Through(At(square, 0), At(disc, 30));
            yield return ("loft-square-with-a-taper-and-along-a-direction", Graph.Of(square, disc, through, N("op.loft", ("sections", Ref(through)), ("start", Choice("square")),
                ("start-taper", new Literal(new NumberValue(10, Dimension.Angle))), ("end", Choice("along")), ("end-direction", new Literal(AxisValue.Named("Z")!)), ("end-weight", Plain(0.5)))));

            disc = Round(20);
            through = Through(At(disc, 0), Tip(3, 20));
            yield return ("loft-to-a-point", Graph.Of(disc, through, N("op.loft", ("sections", Ref(through)))));
            disc = Round(20);
            through = Through(Tip(0, -20), At(disc, 0));
            yield return ("loft-from-a-rounded-nose", Graph.Of(disc, through, N("op.loft", ("sections", Ref(through)), ("start", Choice("square")))));

            var (wide, narrow) = (Round(20), Round(6));
            through = Through(At(wide, 0), At(wide, 20), At(narrow, 24));
            yield return ("loft-that-doesnt-bulge", Graph.Of(wide, narrow, through, N("op.loft", ("sections", Ref(through)), ("between", Choice("no-bulge")))));

            // Joined at named points (step 12c): a corner named in its sketch, and one named by the edges that meet there on
            // a scaled sketch, which has lost the names of the one it was made of.
            var (low, high) = (Named(20, "a: name l0.start"), Named(30, "a: name l1.start"));
            var scaled = N("op.scale", ("shape", Ref(high)), ("factor", new Literal(new NumberValue(2, Dimension.None))));
            var corner = N("sketch.name-point", ("sketch", Ref(scaled)), ("name", new Literal(new TextValue("a"))),
                ("corner", new Selector(Core.Selection.Selects.Edges, Ref(scaled), Core.Selection.SelectorSteps.Parse(".Numbered(0, 1)"), null)));
            through = Through(At(low, 0), At(corner, 20));
            yield return ("loft-at-named-points", Graph.Of(low, high, scaled, corner, through, N("op.loft", ("sections", Ref(through)), ("joins", Choice("named")))));

            // Surfaces (step 13): thickened, split along, carried on from a solid's face, and beside a solid in a list.
            static Node Edge(double y, double z) => N("curve.line", ("start", Kerf.Swarf.Core.Operations.Literals.Vector(-30, y, z)), ("end", Kerf.Swarf.Core.Operations.Literals.Vector(30, y, z)));
            var arch = Core.Sketching.SketchNodes.Create("arc a (0, 0) (10, 0) (-10, 0)\nfix a");
            through = Through(At(arch, 0), At(arch, 20));
            var skin = N("op.surface-loft", ("sections", Ref(through))).WithName("skin");
            yield return ("surface-thickened", Graph.Of(arch, through, skin, N("op.thicken", ("faces", Ref(skin)), ("thickness", Mm(2)), ("direction", Choice("each-side")))));
            var turned = N("op.mirror", ("shape", Ref(skin)), ("plane", new Literal(PlaneValue.Named("YZ")!)), ("result", Choice("new"))).WithName("other");
            yield return ("surface-mirrored-and-thickened", Graph.Of(arch, through, skin, turned, N("op.thicken", ("faces", Ref(turned)), ("thickness", Mm(2)), ("direction", Choice("out")))));

            var slab = N("part.box", ("length", Mm(40)), ("width", Mm(40)), ("height", Mm(20)), ("align", Choice("centre")));
            through = Through(Edge(-30, -4), Edge(0, 5), Edge(30, -4));
            var wave = N("op.surface-loft", ("sections", Ref(through))).WithName("wave");
            yield return ("surface-splits-a-solid", Graph.Of(slab, through, wave, N("op.split", ("shape", Ref(slab)), ("plane", Ref(wave)), ("keep", Choice("both")))));

            box = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(10)));
            var rim = N("select.edges", ("select", Sel.Edges(Ref(box), ".GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()")));
            through = Through(rim, N("curve.line", ("start", Kerf.Swarf.Core.Operations.Literals.Vector(-10, 5, 30)), ("end", Kerf.Swarf.Core.Operations.Literals.Vector(10, 5, 30))));
            yield return ("surface-carrying-on-a-boxs-side", Graph.Of(box, through, N("op.surface-loft", ("sections", Ref(through)), ("start", Choice("tangent")),
                ("start-faces", Faces(box, ".GroupBy(Axis.Y).First()")))));

            through = Through(Edge(0, 0), N("value.vector", ("x", Mm(0)), ("y", Mm(0)), ("z", Mm(20))));
            yield return ("surface-to-a-point-beside-a-solid", Graph.Of(through, N("value.list").WithBlocks(Block.Of("items", N("part.box"),
                N("op.surface-loft", ("sections", Ref(through)), ("between", Choice("straight")))))));

            // Patch and Enclose (step 14): a dome through a point on a can, enclosed with its other faces; the other half of half a ball; and a cone run on.
            {
                static Node Pick(Node of, string steps) => N("select.faces", ("select", Faces(of, steps)));
                var can = N("part.cylinder", ("diameter", Mm(20)), ("height", Mm(20))).WithName("can");
                Argument Top(Node of) => Sel.Edges(Ref(of), ".GroupBy(Axis.Z).Last()");
                var points = new ArgumentList([Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 25)]);
                var closing = Through(N("op.patch", ("edges", Top(can)), ("points", points)), Pick(can, ".Where(GeomType.Cylinder)"), Pick(can, ".GroupBy(Axis.Z).First()"));
                yield return ("patch-through-a-point-enclosed", Graph.Of(can, closing, N("op.enclose", ("faces", Ref(closing)))));

                // A square lid domed too far for Kerf's own bound: made only as a Tolerance is given (step 29).
                var lidded = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20))).WithName("box");
                closing = Through(N("op.patch", ("edges", Top(lidded)), ("points", points), ("tolerance", Mm(0.005))), Pick(lidded, ".GroupBy(Axis.Z)[1]"), Pick(lidded, ".GroupBy(Axis.Z).First()"));
                yield return ("patch-given-a-tolerance", Graph.Of(lidded, closing, N("op.enclose", ("faces", Ref(closing)))));

                var cone = N("part.cone", ("diameter", Mm(20)), ("tip", Mm(10)), ("height", Mm(10))).WithName("cone");
                yield return ("patch-carrying-on-a-cone", Graph.Of(cone, N("op.patch", ("edges", Top(cone)), ("beside", Choice("tangent")), ("faces", Faces(cone, ".Where(GeomType.Cone)")), ("points",
                    new ArgumentList([Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 12)])), ("try-for", Choice("2-minutes")))));

                var cover = N("op.patch", ("edges", Top(can))).WithName("cover");
                var shut = Through(cover, Pick(can, ".Where(GeomType.Cylinder)"), Pick(can, ".GroupBy(Axis.Z).First()"));
                var post = N("part.box", ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(30)));
                yield return ("enclose-cut-from-a-solid", Graph.Of(can, post, shut, N("op.enclose", ("faces", Ref(shut)), ("result", Choice("cut")), ("target", Ref(post)))));
            }

            // Curves from faces and other curves (steps 24 to 27): a ball run on with its curvature; an opening of a sheet with a hole, patched; a bridge
            // part-way along an arc of edges, reaching further; a line laid on a can, chosen by a point; where a can meets a plate; and one from two views.
            {
                static Argument Vector(double x, double y, double z) => Kerf.Swarf.Core.Operations.Literals.Vector(x, y, z);
                static Node Straight(double x1, double y1, double z1, double x2, double y2, double z2) => N("curve.line", ("start", Vector(x1, y1, z1)), ("end", Vector(x2, y2, z2)));
                static Argument Number(double x) => new Literal(new NumberValue(x, Dimension.None));
                var globe = N("part.sphere", ("diameter", Mm(20)), ("to-latitude", new Literal(new NumberValue(0, Dimension.Angle)))).WithName("ball");
                yield return ("patch-with-curvature", Graph.Of(globe, N("op.patch", ("edges", Sel.Edges(Ref(globe), ".GroupBy(Axis.Z).Last()")), ("beside", Choice("curvature")), ("faces", Faces(globe, ".Where(GeomType.Sphere)")))));

                var can = N("part.cylinder", ("diameter", Mm(20)), ("height", Mm(40))).WithName("can");
                var plate = N("part.box", ("length", Mm(40)), ("width", Mm(40)), ("height", Mm(5))).WithName("plate");
                var bored = N("op.cut", ("target", Ref(plate)), ("tool", Ref(can))).WithName("bored");
                var opening = N("curve.opening", ("faces", Faces(bored, ".GroupBy(Axis.Z).Last()")), ("which", Choice("near")), ("near", Vector(10, 0, 5)));
                yield return ("opening-patched", Graph.Of(can, plate, bored, opening, N("op.patch", ("edges", Ref(opening)))));

                var lip = N("curve.of-edges", ("edges", Sel.Edges(Ref(can), ".GroupBy(Axis.Z).Last()"))).WithName("rim");
                var far = Straight(30, 0, 60, 40, 0, 60);
                yield return ("bridge-from-part-way-round-a-rim", Graph.Of(can, lip, far, N("curve.bridge", ("from", Ref(lip)), ("from-where", Choice("part")), ("from-part", Number(0.25)),
                    ("from-other-way", new Literal(new BooleanValue(true))), ("to", Ref(far)), ("to-where", Choice("start")), ("to-reach", Number(1.5)))));

                var line = Straight(-8, -20, 10, 8, -20, 20);
                yield return ("curve-on-a-can", Graph.Of(can, line, N("curve.on-faces", ("curve", Ref(line)), ("faces", Faces(can, ".Where(GeomType.Cylinder)")), ("direction", Vector(0, 1, 0)),
                    ("which", Choice("near")), ("near", Vector(0, -10, 15)), ("try-for", Choice("10-minutes")))));
                yield return ("where-a-can-meets-a-plate", Graph.Of(can, plate, N("curve.where-faces-meet", ("first", Faces(can, ".Where(GeomType.Cylinder)")), ("second", Faces(plate, ".GroupBy(Axis.Z).Last()")))));

                var (plan, elevation) = (N("curve.spline", ("points", new ArgumentList([Vector(0, 0, 0), Vector(20, 8, 0), Vector(40, 0, 0)]))), Straight(0, 0, 0, 40, 0, 10));
                yield return ("curve-from-a-plan-and-an-elevation", Graph.Of(plan, elevation, N("curve.from-views", ("first", Ref(plan)), ("second", Ref(elevation)))));
            }

            // What a loft follows (step 12b): rails given as nodes in a written list, a bend in a sketch as its centreline, both
            // together, and a ring.
            static Node Curve(params (double X, double Y, double Z)[] points) => N("curve.spline", ("points", new ArgumentList([.. points.Select(p =>
                (Argument)Kerf.Swarf.Core.Operations.Literals.Vector(p.X, p.Y, p.Z))])));
            square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20));
            var tower = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(30)));
            var bow = Curve((10, 10, 0), (14, 14, 15), (10, 10, 30));
            var side = N("curve.of-edges", ("edges", Sel.Edges(Ref(tower), ".ParallelTo(Axis.Z).GroupBy(Axis.X)[0].GroupBy(Axis.Y)[0]")));
            through = Through(At(square, 0), At(square, 30));
            yield return ("loft-along-rails", Graph.Of(square, tower, bow, side, through, N("op.loft", ("sections", Ref(through)), ("follow", Choice("rails")),
                ("rails", new ArgumentList([Ref(bow), Ref(side)])))));

            // To a point by a rail from the middle of a side, which Kerf left out until 0.13.0 (its draft 4 file was a problem until then).
            bow = Curve((10, 0, 0), (8, 0, 15), (0, 0, 30));
            through = Through(At(square, 0), N("value.vector", ("x", Mm(0)), ("y", Mm(0)), ("z", Mm(30))));
            yield return ("loft-to-a-point-by-a-rail", Graph.Of(square, bow, through, N("op.loft", ("sections", Ref(through)), ("follow", Choice("rails")),
                ("rails", new ArgumentList([Ref(bow)])))));

            disc = Round(12);
            var bend = Core.Sketching.SketchNodes.Create("arc r (40, 0) (40, 40) (0, 0)\nfix r");
            var path = N("sketch.place", ("sketch", Ref(bend)), ("plane", new Literal(PlaneValue.Named("XZ")!)));
            var pivot = new Call("axis.through", 1, Node.Args(("axis", new Literal(AxisValue.Named("Y")!)), ("point", Kerf.Swarf.Core.Operations.Literals.Vector(40, 0, 0))));
            var smaller = Round(8);
            through = Through(At(disc, 0), N("op.rotate", ("shape", Ref(smaller)), ("axis", pivot), ("angle", new Literal(new NumberValue(90, Dimension.Angle)))));
            yield return ("loft-round-a-bend", Graph.Of(disc, bend, path, smaller, through, N("op.loft", ("sections", Ref(through)), ("follow", Choice("centreline")), ("centreline", Ref(path)))));

            square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20));
            bow = Curve((10, 10, 0), (14, 14, 15), (10, 10, 30));
            var middle = N("curve.line", ("start", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 0)), ("end", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 30)));
            through = Through(At(square, 0), At(square, 30));
            yield return ("loft-along-a-rail-and-a-centreline", Graph.Of(square, bow, middle, through, N("op.loft", ("sections", Ref(through)), ("follow", Choice("both")),
                ("rails", new ArgumentList([Ref(bow)])), ("centreline", Ref(middle)))));

            disc = Round(10);
            var stood = N("sketch.place", ("sketch", Ref(disc)), ("plane", new Literal(PlaneValue.Named("XZ")!)));
            var outwards = N("op.move", ("shape", Ref(stood)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(40, 0, 0)));
            through = Through([.. Enumerable.Range(0, 6).Select(k => N("op.rotate", ("shape", Ref(outwards)), ("angle", new Literal(new NumberValue(60 * k, Dimension.Angle)))))]);
            yield return ("loft-in-a-ring", Graph.Of(disc, stood, outwards, through, N("op.loft", ("sections", Ref(through)), ("ends", Choice("ring")))));

            static Node Named(double width, string name) => Core.Sketching.SketchNodes.Create(string.Join('\n', $"line l0 (0, 0) ({width}, 0)",
                $"line l1 ({width}, 0) ({width}, 10)", $"line l2 ({width}, 10) (0, 10)", "line l3 (0, 10) (0, 0)", name));
        }

        {
            // A row up a face's normal, first to last 20 mm; and one along a slanted direction, an Axis along a direction.
            var block = N("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
            yield return ("pattern-along-a-faces-normal-first-to-last", Graph.Of(block, N("op.pattern-line", ("shape", Ref(block)), ("count", Plain(3)),
                ("direction", Sel.Pointing(Faces(block, ".GroupBy(Axis.Z).Last()"), "plus-z")), ("spacing", Mm(20)), ("spacing-is", Choice("whole")))));
            var pin = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(2)));
            var along = N("axis.along", ("point", By(0, 0, 0)), ("direction", By(3, 4, 0)));
            yield return ("pattern-along-an-axis-along-a-direction", Graph.Of(pin, along, N("op.pattern-line", ("shape", Ref(pin)), ("count", Plain(4)),
                ("direction", Ref(along)), ("spacing", Mm(5)))));
        }

        {
            // Pins along a line and a quarter arc, spread over the whole path, kept and turned; and a ring of them a spacing
            // apart round a circle, joined to a disc; and as many as fit along a helix.
            static Node Path() => Core.Sketching.SketchNodes.Create(string.Join('\n', "line a (0, 0) (20, 0)", "arc r (20, 10) (20, 0) (30, 10)", "fix a", "fix r"));
            foreach (var turn in new[] { false, true })
            {
                var path = Path();
                var bar = N("part.box", ("length", Mm(4)), ("width", Mm(2)), ("height", Mm(2)));
                yield return (turn ? "pattern-along-a-path-turned" : "pattern-along-a-path", Graph.Of(path, bar, N("op.pattern-path", ("shape", Ref(bar)),
                    ("path", Ref(path)), ("count", Plain(5)), ("turn", new Literal(new BooleanValue(turn))))));
            }

            var disc = N("part.cylinder", ("diameter", Mm(50)), ("height", Mm(4)));
            var circle = Core.Sketching.SketchNodes.Create("circle c (0, 0) 20\nfix c");
            var pin = Pin(20, 0, 4, out var box);
            yield return ("pattern-along-a-closed-path-joined", Graph.Of(disc, circle, box, pin, N("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(circle)),
                ("spacing-is", Choice("between")), ("count", Plain(6)), ("spacing", Mm(15)), ("result", Choice("join")), ("target", Ref(disc)))));

            // Along edges picked on a solid: the top loop of a plate, four pins from its point nearest the first, anticlockwise.
            var edged = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(4)));
            var peg = Pin(-10, -9, 4, out var block);
            var loop = Selectors.Make(Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(edged));
            yield return ("pattern-along-edges-of-a-solid", Graph.Of(edged, block, peg, N("op.pattern-path", ("shape", Ref(peg)), ("path", loop), ("count", Plain(4)))));

            var helix = N("curve.helix", ("pitch", Mm(5)), ("height", Mm(20)), ("diameter", Mm(16)));
            var bead = Pin(8, 0, 0, out var cube);
            yield return ("pattern-along-a-helix-as-many-as-fit", Graph.Of(helix, cube, bead, N("op.pattern-path", ("shape", Ref(bead)), ("path", Ref(helix)),
                ("spacing-is", Choice("fit")), ("spacing", Mm(12)))));
        }

        // Place against (the roadmap's phase 3): each pair, and the adjustments.
        {
            static Selector PlacedFaces(Node of, string steps) => Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(steps), new NodeReference(of.Id));
            static Node Place(Selector face, Selector against, params (string, Argument)[] more) => N(BuiltIn.PlaceAgainst, [("face", face), ("against", against), .. more]);

            // A lid 30 × 16 × 4 put on a box 40 × 20 × 10, centre on centre.
            var box = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
            var lid = N("part.box", ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4)));
            var away = N("op.move", ("shape", Ref(lid)), ("by", By(100, 50, 0)));
            yield return ("place-a-lid-on-a-box", Graph.Of(box, lid, away, Place(PlacedFaces(away, ".GroupBy(Axis.Z).First()"), PlacedFaces(box, ".GroupBy(Axis.Z).Last()"))));

            // The same, turned a quarter, slid, lifted and flipped back the right way by its top.
            box = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
            lid = N("part.box", ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4)));
            yield return ("place-turned-slid-and-lifted", Graph.Of(box, lid, Place(PlacedFaces(lid, ".GroupBy(Axis.Z).Last()"), PlacedFaces(box, ".GroupBy(Axis.Z).Last()"),
                ("turn", new Literal(new NumberValue(90, Dimension.Angle))), ("slide-x", Mm(3)), ("slide-y", Mm(-2)), ("gap", Mm(1)),
                ("flip", new Literal(new BooleanValue(false))))));

            // A cube's top made flush with a taller box's, beside it.
            var cube = N("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
            var tall = N("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(20)));
            var beside = N("op.move", ("shape", Ref(tall)), ("by", By(30, 0, 0)));
            yield return ("place-flush", Graph.Of(cube, tall, beside, Place(PlacedFaces(cube, ".GroupBy(Axis.Z).Last()"), PlacedFaces(beside, ".GroupBy(Axis.Z).Last()"),
                ("how", Choice("flush")))));

            // A peg 6 across put in a hole 8 across, its end level with the plate's top.
            var plate = N("part.box", ("length", Mm(40)), ("width", Mm(40)), ("height", Mm(10)));
            var drill = N("part.cylinder", ("diameter", Mm(8)), ("height", Mm(10)));
            var at = N("op.move", ("shape", Ref(drill)), ("by", By(5, 3, 0)));
            var holed = N("op.cut", ("target", Ref(plate)), ("tool", Ref(at)));
            var peg = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30)));
            var far = N("op.move", ("shape", Ref(peg)), ("by", By(100, 0, 0)));
            yield return ("place-a-peg-in-a-hole", Graph.Of(plate, drill, at, holed, peg, far, Place(PlacedFaces(far, ".Where(GeomType.Cylinder)"), PlacedFaces(holed, ".Where(GeomType.Cylinder)"),
                ("how", Choice("axes")), ("along", Mm(-10)), (BuiltIn.PlaceFacePoints, Choice("plus-z")), (BuiltIn.PlaceAgainstPoints, Choice("plus-z")))));

            // A lid placed in its List's place, as Put lid on box leaves it: the lid as drawn before the List.
            var listed = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("box");
            var cover = N("part.box", ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4))).WithName("lid");
            var parts = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", listed, cover));
            var inPlace = Commands.AddPlacement(AppState.Empty with { Graph = Graph.Of(parts) }, Registry.Default,
                new PlacedPick(cover.Id, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), null),
                new PlacedPick(listed.Id, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null), "on");
            // Then the List's two items joined, by place: the box and the placed lid, one solid. (A List itself as the model's
            // end can't be put on the bed: the print checks' own limit, said there; the joined part can.)
            var joinedParts = N("op.join", ("target", new PathReference(new NodeReference(parts.Id), [new IndexStep(0)])),
                ("tool", new PathReference(new NodeReference(parts.Id), [new IndexStep(1)])));
            yield return ("place-a-lid-in-a-list", inPlace.Graph.Append(joinedParts));

            // A bracket (a plate with a lug at +X) put on by its top onto a box's top tilted 0.001° about Y: turned over
            // about X, as onto a level top.
            var bracketPlate = N("part.box", ("length", Mm(10)), ("width", Mm(4)), ("height", Mm(2)));
            var lug = N("part.box", ("length", Mm(2)), ("width", Mm(4)), ("height", Mm(3)));
            var lugAt = N("op.move", ("shape", Ref(lug)), ("by", By(4, 0, 2)));
            var bracket = N("op.join", ("target", Ref(bracketPlate)), ("tool", Ref(lugAt)));
            var base0 = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
            var tilted = N("op.rotate", ("shape", Ref(base0)), ("axis", new Literal(AxisValue.Named("Y")!)), ("angle", new Literal(new NumberValue(0.001, Dimension.Angle))));
            yield return ("place-a-bracket-on-a-tilted-box", Graph.Of(bracketPlate, lug, lugAt, bracket, base0, tilted,
                Place(PlacedFaces(bracket, ".GroupBy(Axis.Z).Last()"), PlacedFaces(tilted, ".GroupBy(Axis.Z).Last()"))));
        }
    }

    /// <summary>A sketch (its node, with no block yet) holding model edges by these rules, then these lines of the text
    /// form (F11b).</summary>
    private static Node Referring(Node sketch, IEnumerable<(string Name, Argument Of, string Steps)> edges, params string[] lines)
    {
        sketch = sketch.WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes));
        foreach (var (name, of, steps) in edges)
        {
            sketch = Core.Sketching.ModelEdges.Add(sketch, Sel.Edges(of, steps), name).Sketch;
        }

        return Core.Sketching.SketchNodes.Add(sketch, lines).Sketch ?? throw new InvalidOperationException("The sketch's lines don't read.");
    }

    /// <summary>
    /// Holes, tables and driven choices (D15, D18 of docs/format-4.md): a hole in each kind sized by a row of the
    /// document's screw table and by numbers typed in, a tapping hole, holes at a list of points, a Choice node that is
    /// the graph's parameter driving a hole's kind and size, a document with a row of the maker's own, and one whose
    /// exports are made to settings of its own.
    /// </summary>
    public static IEnumerable<(string Name, Graph Graph)> Holes(TableLibrary? library = null)
    {
        // The library the rows are copied from: Swarf's own, or a changed one a test gives to show the rewrite keeps a kept
        // file's rows whatever the library now holds.
        var from = library ?? TableLibrary.Swarf;
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Choice(string key) => new(new ChoiceValue(key));
        static NodeReference Ref(Node n) => new(n.Id);
        static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);
        static Node Plate() => N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(8)));
        static Argument At(double x) => Kerf.Swarf.Core.Operations.Literals.Vector(x, 0, 8);
        Graph Rows(Graph graph, params string[] keys) =>
            keys.Aggregate(graph, (g, k) => g.WithRow(TableKind.Screws, LibraryRow(from, TableKind.Screws, k)));

        foreach (var (kind, size) in new[] { ("plain", "M4"), ("counterbored", "M5"), ("countersunk", "M3") })
        {
            var plate = Plate();
            yield return ($"{kind}-{size.ToLowerInvariant()}", Rows(Graph.Of(plate, N("op.hole", ("at", At(-10)), ("target", Ref(plate)), ("kind", Choice(kind)),
                                                                                       ("size", Choice(size)))), size));
        }

        foreach (var kind in new[] { "plain", "counterbored", "countersunk" })
        {
            var plate = Plate();
            yield return ($"{kind}-custom", Graph.Of(plate, N("op.hole", ("at", At(10)), ("target", Ref(plate)), ("kind", Choice(kind)), ("size", Choice("custom")),
                                                              ("diameter", Mm(5)), ("head", Mm(9)), ("bore", Mm(3)), ("extent", Choice("to-depth")), ("depth", Mm(6)))));
        }

        {
            var plate = Plate();
            yield return ("tapping-an-imperial-size", Rows(Graph.Of(plate, N("op.hole", ("at", At(0)), ("target", Ref(plate)), ("size", Choice("#8-32")),
                                                                                ("fit", Choice("tap")))), "#8-32"));
        }

        {
            var plate = Plate();
            var points = N(Flow.List).WithBlocks(Block.Of("items", N("value.vector", ("x", Mm(-12)), ("z", Mm(8))), N("value.vector", ("z", Mm(8))),
                                                                   N("value.vector", ("x", Mm(12)), ("z", Mm(8)))));
            yield return ("at-a-list-of-points", Rows(Graph.Of(plate, points, N("op.hole", ("at", Ref(points)), ("target", Ref(plate)))), "M3"));
        }

        {
            // The graph's parameters choose the finish and the screw (D15): countersunk M5 as written, the export a switch.
            var finish = N(BuiltIn.ChoiceNode, ("value", new Literal(new ChoiceValue("countersunk") { Of = ["plain", "countersunk"] }))).WithName("finish") with
            {
                IsParameter = true,
            };
            var screw = N(BuiltIn.ChoiceNode, ("value", new Literal(new ChoiceValue("M5") { Of = ["M3", "M5"] }))).WithName("screw") with { IsParameter = true };
            var plate = Plate();
            yield return ("driven-by-choice-nodes", Rows(Graph.Of(finish, screw, plate,
                N("op.hole", ("at", At(0)), ("target", Ref(plate)), ("kind", Ref(finish)), ("size", Ref(screw)))), "M3", "M5"));
        }

        {
            // The maker's printer prints tight: the document's M3 opened by a tenth, which every M3 hole reads.
            var plate = Plate();
            var opened = LibraryRow(from, TableKind.Screws, "M3").With("clearance", Mm(3.5)) with { Source = "ISO 273 medium, opened 0.1 mm for my printer" };
            yield return ("a-makers-own-row", Graph.Of(plate, N("op.hole", ("at", At(0)), ("target", Ref(plate)))).WithRow(TableKind.Screws, opened));
        }

        // Threads and inserts (proposed, 22 November 2026): a threaded hole through, one blind with a thread to a depth, a
        // custom left-hand one, a pocket for an insert, and a bolt threaded on its shank.
        Graph Threads(Graph graph, params string[] keys) =>
            keys.Aggregate(graph, (g, k) => g.WithRow(TableKind.Threads, LibraryRow(from, TableKind.Threads, k)));
        {
            var plate = Plate();
            yield return ("threaded-m5", Threads(Graph.Of(plate, N("op.hole", ("at", At(-10)), ("target", Ref(plate)), ("kind", Choice("threaded")),
                                                                      ("thread", Choice("M5")))), "M5"));
        }

        {
            var plate = Plate();
            yield return ("threaded-m4-blind", Threads(Graph.Of(plate, N("op.hole", ("at", At(10)), ("target", Ref(plate)), ("kind", Choice("threaded")),
                ("thread", Choice("M4")), ("extent", Choice("to-depth")), ("depth", Mm(6)), ("thread-extent", Choice("to-depth")), ("thread-depth", Mm(4)))), "M4"));
        }

        {
            var plate = Plate();
            yield return ("threaded-custom-left-hand", Graph.Of(plate, N("op.hole", ("at", At(0)), ("target", Ref(plate)), ("kind", Choice("threaded")),
                ("thread", Choice("custom")), ("major", Mm(6)), ("pitch", Mm(0.9)), ("allowance", Mm(0.3)), ("hand", Choice("left")),
                ("lead-in", new Literal(new BooleanValue(false))))));
        }

        {
            var plate = Plate();
            yield return ("insert-m3", Graph.Of(plate, N("op.hole", ("at", At(0)), ("target", Ref(plate)), ("kind", Choice("insert")), ("insert", Choice("M3")),
                ("extent", Choice("to-depth")), ("depth", Mm(6.7)))).WithRow(TableKind.Inserts, LibraryRow(from, TableKind.Inserts, "M3")));
        }

        // Nut traps (proposed, 23 November 2026): one from the face, one slid in from the side, a thin nut from the far side,
        // and one with stepped bridging; each with its nut's row.
        Graph Nuts(Graph graph) => graph.WithRow(TableKind.Nuts, LibraryRow(from, TableKind.Nuts, "M3"));
        {
            var plate = Plate();
            yield return ("nut-trap-m3", Nuts(Graph.Of(plate, N("op.hole", ("at", At(0)), ("target", Ref(plate)), ("kind", Choice("nut")), ("nut", Choice("M3"))))));
        }

        {
            var plate = Plate();
            yield return ("nut-trap-from-the-side", Nuts(Graph.Of(plate, N("op.hole", ("at", At(0)), ("target", Ref(plate)), ("kind", Choice("nut")), ("nut", Choice("M3")),
                ("entry", Choice("side")), ("slot-direction", new Literal(new NumberValue(90, Dimension.Angle))), ("slot-length", Mm(15)), ("nut-depth", Mm(1.5))))));
        }

        {
            var plate = Plate();
            yield return ("nut-trap-thin-from-the-far-side", Nuts(Graph.Of(plate, N("op.hole", ("at", At(0)), ("target", Ref(plate)), ("kind", Choice("nut")),
                ("nut", Choice("M3")), ("nut-kind", Choice("thin")), ("entry", Choice("far")), ("turn", new Literal(new NumberValue(30, Dimension.Angle)))))));
        }

        {
            var plate = Plate();
            yield return ("nut-trap-stepped-bridging", Nuts(Graph.Of(plate, N("op.hole", ("at", At(0)), ("target", Ref(plate)), ("kind", Choice("nut")),
                ("nut", Choice("M3")), ("bridging", Choice("stepped")), ("allowance", Mm(0.3))))));
        }

        {
            var head = N("part.cylinder", ("diameter", Mm(16)), ("height", Mm(5)));
            var shank = N("part.cylinder", ("diameter", Mm(8)), ("height", Mm(16)));
            var moved = N("op.move", ("shape", Ref(shank)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 5)));
            var bolt = N("op.join", ("target", Ref(head)), ("tool", Ref(moved)));
            var face = new Selector(Selects.Faces, Ref(bolt), SelectorSteps.Parse(".Where(GeomType.Cylinder).GroupBy(Axis.Z).Last()"), null);
            yield return ("thread-an-m8-bolt", Threads(Graph.Of(head, shank, moved, bolt, N("op.thread", ("face", face), ("thread", Choice("M8")))), "M8"));
        }

        // A document whose exports are made coarser than Swarf's start (D18).
        yield return ("export-settings", Graph.Of(Plate()) with
        {
            Settings = Settings.Default with { Export = new ExportSettings(Literal.Number(0.004, NumberUnit.Inch), new Literal(new NumberValue(10, Dimension.Angle))) },
        });
    }

    /// <summary>
    /// Graphs that fail or warn as makers' do (D17): a failure with what waits on it, solids that don't touch, a warning
    /// of Kerf's on a result that worked, a failure inside a loop and inside a function, and the failures makers hit.
    /// </summary>
    public static IEnumerable<(string Name, Graph Graph)> Problems(TableLibrary? library = null)
    {
        var from = library ?? TableLibrary.Swarf;
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Literal Deg(double x) => new(new NumberValue(x, Dimension.Angle));
        static Literal Text(string x) => new(new TextValue(x));
        static NodeReference Ref(Node n) => new(n.Id);
        static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);
        static Node Box() => N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(20)));
        static Argument By(double x) => Kerf.Swarf.Core.Operations.Literals.Vector(x, 0, 0);

        {
            var box = Box();
            var fillet = N("op.fillet", ("edges", Sel.Edges(Ref(box), "")), ("radius", Mm(20)));
            var moved = N("op.move", ("shape", Ref(fillet)), ("by", By(1)));
            var turned = N("op.rotate", ("shape", Ref(moved)), ("angle", Deg(90)));
            yield return ("fillet-and-what-waits", Graph.Of(box, fillet, moved, turned));
        }

        {
            var box = Box();
            var pin = N("part.cylinder", ("diameter", Mm(2)), ("height", Mm(5)));
            var far = N("op.move", ("shape", Ref(pin)), ("by", By(100)));
            yield return ("join-apart", Graph.Of(box, pin, far, N("op.join", ("target", Ref(box)), ("tool", Ref(far)))));
        }

        {
            // A List's item that is an earlier item's part again (C8, the owner's ruling of 24 November 2026): the lid, and
            // the lid moved, both in the List, warned of; and the same kept as a copy (draft 34), not warned of.
            static (Node Box, Node Lid, Node Moved) Parts()
            {
                var box = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName("box");
                var lid = N("part.box", ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4))).WithName("lid");
                return (box, lid, N("op.move", ("shape", Ref(lid)), ("by", By(50))).WithName("moved"));
            }

            static Node List(params Node[] items) => N(Flow.List).WithName("parts").WithBlocks(Block.Of("items", items));
            var (box, lid, moved) = Parts();
            yield return ("part-again-in-a-list", Graph.Of(List(box, lid, moved)));
            (box, lid, moved) = Parts();
            yield return ("part-kept-as-a-copy-in-a-list", Graph.Of(List(box, lid, moved with { CopyOf = lid.Id })));
        }

        {
            // A point as near two edges as each other, the middle of the box's right end: which is meant can't be told,
            // so the selector is an error, never one of them chosen.
            var box = Box();
            var tie = new Selector(Selects.Edges, Ref(box), SelectorSteps.Of([new NearStep(Kerf.Swarf.Core.Operations.Literals.Vector(20, 0, 10), SelectorStep.Plain(1))]), null);
            yield return ("near-a-tie", Graph.Of(box, N("op.fillet", ("edges", tie), ("radius", Mm(2)))));
        }

        // What a node made (F14), where it can't be said: never an empty or a guessed selection.
        {
            // Of a later step than the node named: Swarf can't yet follow what the cut made through the fillet.
            var plate = Box();
            var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre"))));
            var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore)));
            var rounded = N("op.fillet", ("edges", new Selector(Selects.Edges, Ref(drilled), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1)));
            var through = new Selector(Selects.Edges, Ref(rounded), SelectorSteps.Of([new MadeByStep(Ref(drilled))]), null);
            yield return ("made-by-a-step-before", Graph.Of(plate, bore, drilled, rounded, N("op.chamfer", ("edges", through), ("length", Mm(0.5)))));
        }

        {
            // A move gives back what it moved, whose record it carries: it made nothing of its own.
            var box = Box();
            var moved = N("op.move", ("shape", Ref(box)), ("by", By(5)));
            var made = new Selector(Selects.Edges, Ref(moved), SelectorSteps.Of([new MadeByStep(Ref(moved))]), null);
            yield return ("made-by-a-move", Graph.Of(box, moved, N("op.fillet", ("edges", made), ("radius", Mm(1)))));
        }

        {
            // A shell, which Kerf 0.9.0 kept no record of: its made-by was refused. Kerf 0.10.0-offline.5 keeps one (its
            // decision 32710), so the made-by step now answers (the inside's edges) and the fillet is built. A replacement
            // that shows the refusal waits on the owner.
            var box = Box();
            var hollow = N("op.shell", ("openings", new Selector(Selects.Faces, Ref(box), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null)), ("thickness", Mm(2)));
            var made = new Selector(Selects.Edges, Ref(hollow), SelectorSteps.Of([new MadeByStep(Ref(hollow))]), null);
            yield return ("made-by-a-shell", Graph.Of(box, hollow, N("op.fillet", ("edges", made), ("radius", Mm(0.5)))));
        }

        {
            // A join of a box wholly inside another, its middle 10 mm up: it made no faces.
            var box = Box();
            var small = N("part.box", ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4)), ("align", new Literal(new ChoiceValue("centre"))));
            var inside = N("op.move", ("shape", Ref(small)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 10)));
            var joined = N("op.join", ("target", Ref(box)), ("tool", Ref(inside)));
            var made = new Selector(Selects.Faces, Ref(joined), SelectorSteps.Of([new MadeByStep(Ref(joined))]), null);
            yield return ("made-by-nothing", Graph.Of(box, small, inside, joined, N("select.faces", ("select", made))));
        }

        yield return ("font-not-installed", Graph.Of(N("sketch.text", ("text", Text("Swarf")), ("size", Mm(10)), ("font", Text("No Such Font Anywhere")))));

        {
            var box = Box();
            // The loop's body rounds the loop's running result (the box, its From, on the first pass) too far.
            var loop = N("flow.repeat", ("count", new Literal(new NumberValue(2, Dimension.None))), ("from", Ref(box)));
            var round = N("op.fillet", ("edges", Sel.Edges(Ref(loop), "")), ("radius", Mm(50)));
            loop = loop.WithBlocks(Block.Of("body", round));
            yield return ("failure-in-a-loop", Graph.Of(box, loop, N("op.move", ("shape", Ref(loop)), ("by", By(1)))));
        }

        {
            var shape = new Input("shape");
            var round = N("op.fillet", ("edges", Sel.Edges(shape, "")), ("radius", Mm(50)));
            var function = new Function("fn.round", "Round", Schematiq.Collections.SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)),
                                        Schematiq.Collections.SchematiqList.Create(round));
            var box = Box();
            var call = Node.Create("fn.round", 1, ("shape", Ref(box)));
            yield return ("failure-in-a-function", Graph.Of(box, call, N("op.move", ("shape", Ref(call)), ("by", By(1)))) with
            {
                Functions = Schematiq.Collections.SchematiqList.Create(function),
            });
        }

        {
            var box = Box();
            yield return ("chamfer-too-large", Graph.Of(box, N("op.chamfer", ("edges", Sel.Edges(Ref(box), "")), ("length", Mm(20)))));
        }

        // A Chamfer's first face and Scale's factor, where they can't be used (phase 3's feature depth).
        {
            var box = Box();
            Node Chamfer(string edges, string faces) => N("op.chamfer", ("edges", Sel.Edges(Ref(box), edges)), ("kind", new Literal(new ChoiceValue("two-lengths"))),
                ("length", Mm(1)), ("second", Mm(3)), ("face", Sel.Faces(Ref(box), faces)));
            yield return ("chamfer-edge-off-its-face", Graph.Of(box, Chamfer("", ".GroupBy(Axis.Z).Last()")));
            yield return ("chamfer-two-first-faces", Graph.Of(box, Chamfer(".GroupBy(Axis.Z).Last()", ".GroupBy(Axis.X)[1]")));
            var drafted = N("op.draft", ("faces", Sel.Faces(Ref(box), ".GroupBy(Axis.Z)[1]")), ("angle", Deg(10)));
            yield return ("chamfer-angle-not-square", Graph.Of(box, drafted, N("op.chamfer", ("edges", Sel.Edges(Ref(drafted), ".GroupBy(Axis.Z).Last()")),
                ("kind", new Literal(new ChoiceValue("angle"))), ("length", Mm(1)), ("angle", Deg(30)), ("face", Sel.Faces(Ref(drafted), ".GroupBy(Axis.Z).Last()")))));
            static Node Scale(Node of, double factor) => N("op.scale", ("shape", Ref(of)), ("factor", new Literal(new NumberValue(factor, Dimension.None))));
            yield return ("scale-by-one", Graph.Of(box, Scale(box, 1)));
            yield return ("scale-by-zero", Graph.Of(box, Scale(box, 0)));
            yield return ("scale-by-a-negative-factor", Graph.Of(box, Scale(box, -1)));
        }

        // An Extrude's extents and taper, where they can't be made (phase 3's feature depth).
        {
            var small = N("part.box", ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4)));
            var raised = N("op.move", ("shape", Ref(small)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(20, 10, 30)));
            var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
            Node UpTo(Node to) => N("op.extrude", ("profile", Ref(sketch)), ("extent", new Literal(new ChoiceValue("up-to-face"))),
                ("face", Sel.Faces(Ref(to), ".GroupBy(Axis.Z).First()")), ("result", new Literal(new ChoiceValue("new"))));
            yield return ("extrude-up-to-a-face-too-small", Graph.Of(small, raised, sketch, UpTo(raised)));
            var aside = N("op.move", ("shape", Ref(small)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(200, 0, 30)));
            yield return ("extrude-up-to-a-face-missed", Graph.Of(small, aside, sketch, UpTo(aside)));
            yield return ("extrude-up-to-a-face-tapered", Graph.Of(small, raised, sketch, UpTo(raised).WithArgument("taper", Deg(5))));
        }

        {
            var box = Box();
            var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
            yield return ("extrude-through-a-join", Graph.Of(box, sketch, N("op.extrude", ("profile", Ref(sketch)), ("extent", new Literal(new ChoiceValue("through"))),
                ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(box)))));
            yield return ("extrude-taper-closes", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(30)), ("taper", Deg(30)))));
            // The hole closes, as it leans with the outside (step 2 of docs/kerf-features.md).
            var (around, hollow) = (Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20)), Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(8, 8)));
            var ring = N("op.cut", ("target", Ref(around)), ("tool", Ref(hollow)));
            yield return ("extrude-taper-closes-a-hole-with-the-outside", Graph.Of(around, hollow, ring, N("op.extrude", ("profile", Ref(ring)), ("distance", Mm(5)), ("taper", Deg(45)),
                ("holes", new Literal(new ChoiceValue("with-outside"))))));
            var middle = N("part.box", ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(20)), ("align", new Literal(new ChoiceValue("centre"))));
            yield return ("extrude-through-from-the-middle", Graph.Of(middle, sketch, N("op.extrude", ("profile", Ref(sketch)), ("extent", new Literal(new ChoiceValue("through"))),
                ("result", new Literal(new ChoiceValue("cut"))), ("target", Ref(middle)))));
            var away = N("op.move", ("shape", Ref(box)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(200, 0, 0)));
            yield return ("extrude-through-misses", Graph.Of(box, away, sketch, N("op.extrude", ("profile", Ref(sketch)), ("extent", new Literal(new ChoiceValue("through"))),
                ("result", new Literal(new ChoiceValue("cut"))), ("target", Ref(away)))));
            yield return ("extrude-through-faces-facing-different-ways", Graph.Of(box, N("op.extrude", ("profile", Sel.Faces(Ref(box), "")),
                ("extent", new Literal(new ChoiceValue("through"))), ("result", new Literal(new ChoiceValue("cut"))), ("target", Ref(box)))));
            var raised = N("op.move", ("shape", Ref(box)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 30)));
            yield return ("extrude-up-to-a-face-along-its-way", Graph.Of(box, raised, sketch, N("op.extrude", ("profile", Ref(sketch)), ("extent", new Literal(new ChoiceValue("up-to-face"))),
                ("face", Sel.Faces(Ref(raised), ".GroupBy(Axis.X).Last()")), ("result", new Literal(new ChoiceValue("new"))))));
        }

        {
            // Faces to split along that don't join (docs/kerf-features.md, step 1).
            var box = Box();
            var plate = N("part.box", ("length", Mm(100)), ("width", Mm(100)), ("height", Mm(2)));
            yield return ("split-by-faces-apart", Graph.Of(box, plate, N("op.split", ("shape", Ref(box)), ("plane", Sel.Faces(Ref(plate), ".Near(0, 0, 1, 2)")),
                ("keep", new Literal(new ChoiceValue("both"))))));
        }

        {
            // A face that lies along the way a Thicken to one side goes (docs/kerf-features.md, step 3).
            var box = Box();
            yield return ("thicken-with-no-side", Graph.Of(box, N("op.thicken", ("faces", Sel.Faces(Ref(box), ".GroupBy(Axis.X).Last()")), ("thickness", Mm(2)),
                ("direction", new Literal(new ChoiceValue("one-side"))), ("result", new Literal(new ChoiceValue("new"))))));
        }

        // A sphere with nothing between its latitudes (docs/kerf-features.md, step 4).
        yield return ("sphere-between-no-latitudes", Graph.Of(N("part.sphere", ("diameter", Mm(20)), ("from-latitude", Deg(45)), ("to-latitude", Deg(10)))));

        // What an Extrude up to the next face, and a slanted one, can't do (docs/kerf-features.md, step 2).
        {
            var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
            Literal Choice(string key) => new(new ChoiceValue(key));
            var box = Box();
            yield return ("extrude-up-to-next-of-nothing", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("extent", Choice("up-to-next")), ("result", Choice("new")))));
            yield return ("extrude-up-to-next-half-inside", Graph.Of(box, sketch, N("op.extrude", ("profile", Ref(sketch)), ("extent", Choice("up-to-next")), ("of", Ref(box)),
                ("result", Choice("new")))));
            yield return ("extrude-slanted-in-its-plane", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(10)), ("direction", Choice("slanted")),
                ("along", new Literal(AxisValue.Named("X")!)))));
            yield return ("extrude-slanted-and-tapered", Graph.Of(sketch, N("op.extrude", ("profile", Ref(sketch)), ("distance", Mm(10)), ("direction", Choice("slanted")),
                ("taper", Deg(5)))));
        }

        {
            var box = Box();
            yield return ("shell-too-thick", Graph.Of(box, N("op.shell", ("openings", Sel.Faces(Ref(box), ".GroupBy(Axis.Z).Last()")),
                                                             ("thickness", Mm(16)), ("side", new Literal(new ChoiceValue("inside"))))));
        }

        {
            var ball = N("part.sphere", ("diameter", Mm(10)));
            yield return ("draft-a-sphere", Graph.Of(ball, N("op.draft", ("faces", Sel.Faces(Ref(ball), "")), ("angle", Deg(5)))));
        }

        {
            var box = Box();
            yield return ("selector-by-radius", Graph.Of(box, N("select.edges", ("select", Sel.Edges(Ref(box), ".GroupBy(ShapeKey.Radius).Last()")))));
        }

        {
            var box = Box();
            var first = N("op.fillet", ("edges", Sel.Edges(Ref(box), ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()")), ("radius", Mm(8)));
            var second = N("op.fillet", ("edges", Sel.Edges(Ref(first), ".Where(GeomType.Line).ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()")), ("radius", Mm(6)));
            var third = N("op.fillet", ("edges", Sel.Edges(Ref(second), ".Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()")), ("radius", Mm(4)));
            yield return ("three-fillets-at-a-corner", Graph.Of(box, first, second, third));
        }

        {
            // An input whose source was deleted (D2; pull request F3b): the missing input in the file, its error by its
            // code, never the box's default length, and what waits on it.
            var box = N("part.box", ("length", new Missing("plate.length", "plate")), ("width", Mm(30)), ("height", Mm(20)));
            yield return ("input-missing", Graph.Of(box, N("op.move", ("shape", Ref(box)), ("by", By(1)))));
        }

        {
            // A selector with no rule yet (D7; pull request F5): the fillet gives its solid unchanged and warns, and what
            // follows works on that; where nothing carries the shape on (an extrusion), it is a missing input.
            var box = Box();
            var fillet = N("op.fillet", ("edges", Selectors.Make(Core.Selection.Selects.Edges, null, Ref(box))), ("radius", Mm(2)));
            var moved = N("op.move", ("shape", Ref(fillet)), ("by", By(1)));
            var raised = N("op.extrude", ("profile", Selectors.Make(Core.Selection.Selects.Faces, null, Ref(moved))), ("distance", Mm(2)));
            yield return ("selector-with-no-rule", Graph.Of(box, fillet, moved, raised));
        }

        {
            // A selector whose shape was deleted (D2, D4): its steps and what it selected kept, its shape a missing input,
            // which is the node's error by its code, and what waits on it.
            var remembered = Selectors.Picked(new Kerf.Modeling.Box(40, 30, 20), Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Z)"));
            var fillet = N("op.fillet", ("edges", Selectors.Make(Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Z)"),
                                                                 new Missing("plate", "plate"), remembered)), ("radius", Mm(2)));
            yield return ("selector-shape-deleted", Graph.Of(fillet, N("op.move", ("shape", Ref(fillet)), ("by", By(1)))));
        }

        {
            // A selection whose elements changed (D6; pull request F7): it remembers the box's four top edges, and its rule
            // now gives the four bottom ones. The same count and type, and a box round them the same size: only the
            // elements, the box's top edges still there and unselected, say so (swarf.selection-changed).
            var box = Box();
            var top = Selectors.Picked(Placement.At(new Kerf.Geometry.Point3D(0, 0, 10)) * (Kerf.Modeling.Part)new Kerf.Modeling.Box(40, 30, 20), Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"));
            var fillet = N("op.fillet", ("edges", Selectors.Make(Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).First()"),
                                                                 Ref(box), top)), ("radius", Mm(2)));
            yield return ("selection-elements-changed", Graph.Of(box, fillet));
        }

        {
            // Solids that don't overlap, intersected (D13): an error that says so, and what waits on it.
            var box = Box();
            var far = N("op.move", ("shape", Ref(box)), ("by", By(100)));
            var common = N("op.intersect", ("target", Ref(box)), ("tool", Ref(far)));
            yield return ("empty-intersection", Graph.Of(box, far, common, N("op.move", ("shape", Ref(common)), ("by", By(1)))));
        }

        {
            // The same of sketches, and of a feature's Intersect.
            var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
            var far = N("op.move", ("shape", Ref(sketch)), ("by", By(100)));
            yield return ("empty-intersection-of-sketches", Graph.Of(sketch, far, N("op.intersect", ("target", Ref(sketch)), ("tool", Ref(far)))));

            var box = Box();
            var away = N("op.move", ("shape", Ref(box)), ("by", By(100)));
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(box));
            yield return ("empty-intersection-of-an-extrusion", Graph.Of(box, away, N("op.extrude", ("profile", top), ("distance", Mm(4)),
                ("result", new Literal(new ChoiceValue("intersect"))), ("target", Ref(away)))));
        }

        // A sketch's model edges (D11, F11b) that can't be held, each its own error by its code and, where something is
        // held to it, the sketch's: an edge seen end-on (a point); a circle at an angle (an ellipse); one seen edge-on (a
        // line that is no circle); a rule that selects four edges; a rule that selects none (the edge gone), held to; the
        // shape deleted; one gone that nothing is held to, a warning that stops nothing; one whose rule now selects another
        // edge than it remembers, which still solves and warns once, at the model edge, carried by the sketch and the
        // part made from it (swarf.selection-changed); and a hole fixed where it was drawn inside an edge, which the edge,
        // followed from where it was stored to where it is, goes past (swarf.sketch-side-changed).
        {
            var box = Box();
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(box));
            yield return ("model-edge-end-on", Graph.Of(box, Referring(N(Flow.Sketch, ("plane", top)),
                [("corner", Ref(box), ".ParallelTo(Axis.Z).GroupBy(Axis.X).First().GroupBy(Axis.Y).First()")], "circle c (0, 0) 3", "on c.center corner")));
            yield return ("model-edge-to-four-edges", Graph.Of(box, Referring(N(Flow.Sketch, ("plane", top)), [("top", Ref(box), ".GroupBy(Axis.Z).Last()")], "circle c (0, 0) 3", "on c.center top")));
            yield return ("model-edge-gone", Graph.Of(box, Referring(N(Flow.Sketch, ("plane", top)), [("rim", Ref(box), ".Where(GeomType.Circle)")],
                "circle c (0, 0) 3", "concentric c rim")));

            var post = N("part.cylinder", ("diameter", Mm(12)), ("height", Mm(20)));
            var turned = N("op.rotate", ("shape", Ref(post)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", Deg(45)));
            yield return ("model-edge-ellipse", Graph.Of(post, turned, Referring(N(Flow.Sketch), [("rim", Ref(turned), ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()")],
                "circle c (0, 0) 3", "concentric c rim")));
            var upright = N("part.cylinder", ("diameter", Mm(12)), ("height", Mm(20)));
            yield return ("model-edge-edge-on", Graph.Of(upright, Referring(N(Flow.Sketch, ("plane", new Literal(PlaneValue.Named("XZ")!))),
                [("rim", Ref(upright), ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()")], "circle c (0, 0) 3", "concentric c rim")));
        }

        {
            // The plate's left top edge remembered, the selector's shape since deleted: a missing input, its steps and what
            // it remembers kept.
            var remembered = Selectors.Picked(Placement.At(new Kerf.Geometry.Point3D(0, 0, 10)) * (Kerf.Modeling.Part)new Kerf.Modeling.Box(40, 30, 20),
                Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"));
            var sketch = Core.Sketching.ModelEdges.Add(N(Flow.Sketch).WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes)),
                Selectors.Make(Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"),
                    new Missing("plate", "plate"), remembered), "left").Sketch;
            yield return ("model-edge-shape-deleted", Graph.Of(Core.Sketching.SketchNodes.Add(sketch, ["circle c (0, 0) 3", "distance c.center left = 10 mm"]).Sketch!));
        }

        {
            // It remembers the box's left top edge, and its rule now gives the left bottom one: another edge, said.
            var box = Box();
            var left = Selectors.Picked(Placement.At(new Kerf.Geometry.Point3D(0, 0, 10)) * (Kerf.Modeling.Part)new Kerf.Modeling.Box(40, 30, 20),
                Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"));
            var sketch = Core.Sketching.ModelEdges.Add(N(Flow.Sketch).WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes)),
                Selectors.Make(Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Y).GroupBy(Axis.Z).First().GroupBy(Axis.X).First()"),
                    Ref(box), left), "left").Sketch;
            var drawn = Core.Sketching.SketchNodes.Add(sketch, ["circle c (-10, 0) 3", "distance c.center left = 10 mm", "horizontal c.center origin", "radius c = 3 mm"]).Sketch!;
            yield return ("model-edge-changed", Graph.Of(box, drawn, N("op.extrude", ("profile", Ref(drawn)), ("distance", Mm(2)))));
        }

        {
            // A rim taken as a model edge that the box hasn't got, with nothing held to it: said on it and on the sketch,
            // which is worked out without it.
            var box = Box();
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(box));
            yield return ("model-edge-gone-held-to-nothing", Graph.Of(box, Referring(N(Flow.Sketch, ("plane", top)), [("rim", Ref(box), ".Where(GeomType.Circle)")],
                "circle c (0, 0) 3")));
        }

        {
            // A hole fixed where it was drawn, at (-30, 0), measured from the box's left top edge; the edge stored where
            // the sketch was last drawn, at x = -40 (the box 80 long then), so the hole was 10 mm inside it. The box is 40
            // long now, its left edge at x = -20: the hole, held by its fix, is 10 mm outside it, on its other side, and
            // nothing can put it back. Said on the sketch, never quietly shown.
            var box = Box();
            var top = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(box));
            var fixedHole = Referring(N(Flow.Sketch, ("plane", top)), [("left", Ref(box), ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()")],
                "circle hole (-30, 0) 3", "fix hole.center", "distance hole.center left", "radius hole = 3 mm");
            var left = Core.Sketching.SketchNodes.NodesOf(fixedHole).Single(n => n.Name == "left");
            fixedHole = Core.Sketching.SketchNodes.With(fixedHole, left.Id, n => n
                .WithArgument("start", new Literal(new VectorValue(-40, -15, 0))).WithArgument("end", new Literal(new VectorValue(-40, 15, 0))));
            yield return ("model-edge-side-lost", Graph.Of(box, fixedHole));
        }

        {
            // A Cut of a sketch from a solid (D12): two solids or two sketches, and which it was given is said.
            var box = Box();
            var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(10));
            yield return ("tool-of-the-other-kind", Graph.Of(box, sketch, N("op.cut", ("target", Ref(box)), ("tool", Ref(sketch)))));
        }

        {
            // A split at XY of a box standing on the bed, its bottom face (F10's review): the whole box back, keeping the
            // top or both, and a warning naming the plane, never the box shown as though it were split.
            var box = Box();
            var xy = new Literal(PlaneValue.Named("XY")!);
            yield return ("split-nothing", Graph.Of(box, N("op.split", ("shape", Ref(box)), ("plane", xy), ("keep", new Literal(new ChoiceValue("top"))))));
            yield return ("split-into-one-piece", Graph.Of(box, N("op.split", ("shape", Ref(box)), ("plane", xy), ("keep", new Literal(new ChoiceValue("both"))))));
        }

        {
            // A size the document's table hasn't a row for (D18): the Hole's error names it, and Swarf's row isn't read in its place.
            var plate = Box();
            yield return ("hole-size-with-no-row", Graph.Of(plate, N("op.hole", ("at", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 20)), ("target", Ref(plate)),
                                                                 ("size", new Literal(new ChoiceValue("M5"))))));
        }

        // A thread's refusals (proposed, 22 November 2026), each by its code: a thread size the document hasn't, an allowance
        // that takes the thread away, a thread deeper than its hole, one of fewer than three turns, and a thread on a flat face.
        {
            var plate = Box();
            static Node Tapped(Node target, params (string, Argument)[] more) =>
                N("op.hole", [("at", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 20)), ("target", Ref(target)), ("kind", new Literal(new ChoiceValue("threaded"))), .. more]);
            Graph WithM5(Graph g) => g.WithRow(TableKind.Threads, LibraryRow(from, TableKind.Threads, "M5"));
            yield return ("thread-size-with-no-row", Graph.Of(plate, Tapped(plate, ("thread", new Literal(new ChoiceValue("M5"))))));
            plate = Box();
            yield return ("thread-allowance-takes-the-thread", WithM5(Graph.Of(plate, Tapped(plate, ("thread", new Literal(new ChoiceValue("M5"))),
                ("allowance", new Literal(new NumberValue(1, Dimension.Length)))))));
            plate = Box();
            yield return ("thread-deeper-than-its-hole", WithM5(Graph.Of(plate, Tapped(plate, ("thread", new Literal(new ChoiceValue("M5"))),
                ("extent", new Literal(new ChoiceValue("to-depth"))), ("depth", new Literal(new NumberValue(6, Dimension.Length))),
                ("thread-extent", new Literal(new ChoiceValue("to-depth"))), ("thread-depth", new Literal(new NumberValue(9, Dimension.Length)))))));
            plate = Box();
            yield return ("thread-of-two-turns", WithM5(Graph.Of(plate, Tapped(plate, ("thread", new Literal(new ChoiceValue("M5"))),
                ("thread-extent", new Literal(new ChoiceValue("to-depth"))), ("thread-depth", new Literal(new NumberValue(1.6, Dimension.Length)))))));
            plate = Box();
            var top = new Selector(Selects.Faces, Ref(plate), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
            yield return ("thread-on-a-flat-face", WithM5(Graph.Of(plate, N("op.thread", ("face", top), ("thread", new Literal(new ChoiceValue("M5")))))));
        }

        foreach (var (name, kind, given) in new[]
                 {
                     // A choice that arrives not among the Hole's (D15), and a number where a choice goes: each through a
                     // function's input, as only a value known when it runs can be (the file refuses either written in).
                     ("hole-kind-not-an-option", ValueKind.Choice, (Argument)new Literal(new ChoiceValue("drilled"))),
                     ("hole-kind-not-a-choice", ValueKind.Number, new Literal(new NumberValue(2, Dimension.None))),
                 })
        {
            var hole = N("op.hole", ("at", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 20)), ("target", new Input("shape")), ("kind", new Input("kind")),
                         ("size", new Literal(new ChoiceValue("custom"))));
            var function = new Function("fn.drill", "Drill",
                Schematiq.Collections.SchematiqList.Create(new FunctionInput("shape", ValueKind.Part), new FunctionInput("kind", kind)),
                Schematiq.Collections.SchematiqList.Create(hole));
            var box = Box();
            yield return (name, Graph.Of(box, Node.Create("fn.drill", 1, ("shape", Ref(box)), ("kind", given))) with
            {
                Functions = Schematiq.Collections.SchematiqList.Create(function),
            });
        }

        {
            // Kerf 0.9.0's hole cuts both ways from its start: into the inside of one arm of a U, it cuts the other arm
            // too, and says so (swarf.hole-cuts-behind) until the next Kerf cuts one way.
            var outer = N("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(20)));
            var inner = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(20)));
            var raised = N("op.move", ("shape", Ref(inner)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 5)));
            var channel = N("op.cut", ("target", Ref(outer)), ("tool", Ref(raised)));
            yield return ("hole-cuts-behind-its-start", Graph.Of(outer, inner, raised, channel,
                N("op.hole", ("at", Kerf.Swarf.Core.Operations.Literals.Vector(-10, 0, 12)), ("target", Ref(channel)), ("size", new Literal(new ChoiceValue("custom"))),
                  ("diameter", Mm(3.4)))));
        }

        yield return ("sketch-in-conflict", Graph.Of(Core.Sketching.SketchNodes.Create("line a (0, 0) (10, 0)\nline b (10, 0) (10, 10)\nline c (10, 10) (0, 0)\nangle a b = 80°\nperpendicular a b")));

        // An ellipse whose major axis has no length (its end on its centre), which a file can hold: the sketch's error, in
        // Swarf's words (C20, 22 November 2026).
        yield return ("ellipse-without-an-axis", Graph.Of(Core.Sketching.SketchNodes.Create("ellipse oval (3, 4) (3, 4) 2")));

        // A sketch's patterns and offsets that can't be made (C20, 22 November 2026): each the node's error and the sketch's.
        yield return ("pattern-count-not-whole", Graph.Of(Core.Sketching.SketchNodes.Create("circle hole (10, 10) 3\nfix hole\npattern-line row of hole count 2.5 spacing 10 mm")));
        yield return ("pattern-on-itself", Graph.Of(Core.Sketching.SketchNodes.Create("circle hole (10, 10) 3\nfix hole\npattern-line row of hole count 3 spacing 0 mm")));
        yield return ("pattern-copy-gone", Graph.Of(Core.Sketching.SketchNodes.Create(
            "circle hole (10, 10) 3\nfix hole\npattern-line row of hole count 3 spacing 10 mm\npoint p (40, 10)\ncoincident p row[3]/hole.center")));
        yield return ("offset-collapses", Graph.Of(Core.Sketching.SketchNodes.Create(string.Join('\n',
            "line bottom (0, 0) (40, 0)", "line right (40, 0) (40, 20)", "line top (40, 20) (0, 20)", "line left (0, 20) (0, 0)",
            "coincident bottom.end right.start", "coincident right.end top.start", "coincident top.end left.start", "coincident left.end bottom.start",
            "fix bottom", "fix top", "fix left", "offset wall of bottom right top left distance 12 mm inside"))));
        // A copy in the solve (C20, request 36, draft 38): a ring's copy dimensioned where the ring's angle, a value the maker
        // sets, would have to move: a conflict in Swarf's words, naming the ring.
        yield return ("pattern-angle-held-by-a-copy", Graph.Of(Core.Sketching.SketchNodes.Create(
            "circle hole (10, 0) 1\nfix hole\npattern-circle ring of hole count 4\ndistance ring[1]/hole.center hole.center = 20 mm")));
        // An offset of a circle drawn wide enough, dimensioned smaller than its distance: past its centre as it solves.
        yield return ("offset-past-its-centre", Graph.Of(Core.Sketching.SketchNodes.Create("circle c (0, 0) 5\nfix c.center\nradius c = 2 mm\noffset in of c distance 3 mm inside")));
        yield return ("offset-of-an-ellipse", Graph.Of(Core.Sketching.SketchNodes.Create("ellipse oval (0, 0) (10, 0) 5\nfix oval\noffset wall of oval distance 1 mm outside")));
        yield return ("pattern-turned-about-its-own-centre", Graph.Of(Core.Sketching.SketchNodes.Create("circle hole (10, 10) 3\nfix hole\npattern-circle ring of hole count 4 about hole.center")));

        {
            // A spline of two control points, which a file can hold and the text form can't write: its node's error.
            var two = Node.Create("geometry.spline", 1, ("points", Core.Sketching.SketchNodes.Points([new VectorValue(0, 0, 0), new VectorValue(10, 5, 0)])));
            yield return ("spline-of-two-points", Graph.Of(Node.Create(Flow.Sketch, 1).WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes, [two]))));
        }

        // Patterns and mirrors about any plane or axis and along a path (22 November 2026): each refusal and warning.
        {
            static Literal Count(double n) => new(new NumberValue(n, Dimension.None));
            static Literal Choice(string key) => new(new ChoiceValue(key));
            static Selector Faces(Node of, string steps) => Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(steps), Ref(of));
            static Node Path() => Core.Sketching.SketchNodes.Create(string.Join('\n', "line a (0, 0) (20, 0)", "arc r (20, 10) (20, 0) (30, 10)", "fix a", "fix r"));
            static Node Pin() => N("part.box", ("length", Mm(1)), ("width", Mm(1)), ("height", Mm(1)));

            // A plane between a box's side and its front, a right angle apart; and between one face alone.
            var box = Box();
            yield return ("plane-between-faces-not-parallel", Graph.Of(box, N("plane.between", ("faces", Faces(box, ".Numbered(0, 2)")))));
            box = Box();
            yield return ("plane-between-one-face", Graph.Of(box, N("plane.between", ("faces", Faces(box, ".GroupBy(Axis.Z).Last()")))));

            // Points and curves in space (docs/kerf-features.md, steps 10 and 11): each refusal and warning.
            {
                static Argument Points(params (double X, double Y, double Z)[] points) => new ArgumentList([.. points.Select(p => (Argument)Kerf.Swarf.Core.Operations.Literals.Vector(p.X, p.Y, p.Z))]);
                static Argument At(double x, double y, double z) => Kerf.Swarf.Core.Operations.Literals.Vector(x, y, z);
                static Selector Edges(Node of, string steps) => Selectors.Make(Core.Selection.Selects.Edges, Core.Selection.SelectorSteps.Parse(steps), Ref(of));
                var block = Box();
                yield return ("curve-of-edges-apart", Graph.Of(block, N("curve.of-edges", ("edges", Edges(block, ".ParallelTo(Axis.Z)")))));
                yield return ("curve-start-off-the-curve", Graph.Of(block, N("curve.of-edges", ("edges", Edges(block, ".GroupBy(Axis.Z).Last()")), ("start", At(0, 0, 0)))));
                var side = Edges(block, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()");
                var half = N("point.along", ("curve", side));
                yield return ("curve-start-part-way-along-an-open-one", Graph.Of(block, half, N("curve.of-edges", ("edges", side), ("start", Ref(half)))));
                yield return ("point-past-an-edges-end", Graph.Of(block, N("point.along", ("curve", Edges(block, ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()")),
                    ("measured", Choice("distance")), ("distance", new Literal(new NumberValue(1000, Dimension.Length))))));
                var post = N("part.cylinder", ("diameter", new Literal(new NumberValue(8, Dimension.Length))), ("height", new Literal(new NumberValue(30, Dimension.Length))));
                Node Meets(Node line, string steps) => N("point.meeting", ("curve", Ref(line)), ("face", Faces(post, steps)));
                var through = N("curve.line", ("start", At(-20, 0, 15)), ("end", At(20, 0, 15)));
                yield return ("point-where-a-line-meets-a-face-twice", Graph.Of(post, through, Meets(through, ".Where(GeomType.Cylinder)")));
                yield return ("point-where-a-line-misses-a-face", Graph.Of(post, through, Meets(through, ".GroupBy(Axis.Z).Last()")));
                var touching = N("curve.line", ("start", At(-20, 4, 15)), ("end", At(20, 4, 15)));
                yield return ("point-where-a-line-touches-a-face", Graph.Of(post, touching, Meets(touching, ".Where(GeomType.Cylinder)")));
                var flush = N("curve.line", ("start", At(-20, 0, 30)), ("end", At(20, 0, 30)));
                yield return ("point-where-a-line-lies-in-a-face", Graph.Of(post, flush, Meets(flush, ".GroupBy(Axis.Z).Last()")));
                yield return ("polyline-of-one-point", Graph.Of(N("curve.polyline", ("points", Points((0, 0, 0))))));
                yield return ("polyline-with-a-point-twice", Graph.Of(N("curve.polyline", ("points", Points((0, 0, 0), (9, 0, 0), (9, 0, 0))))));
                yield return ("polyline-that-crosses-itself", Graph.Of(N("curve.polyline", ("points", Points((0, 0, 0), (20, 20, 0), (20, 0, 0), (0, 20, 0))))));
                yield return ("spline-that-sets-off-backwards", Graph.Of(N("curve.spline", ("points", Points((0, 0, 0), (10, 0, 0))), ("ends", Choice("leaves")), ("leaves", At(-1, 0, 0)))));

                // What a rule took is not what it took when the node was made: a rim that turned over, and a line made
                // shorter, so that it meets the post once and not twice. Each settled as made, then edited.
                static Graph Settled(Graph made) => Selectors.Filled(made, new Evaluator(), CancellationToken.None).GetAwaiter().GetResult();
                static Argument Degrees(double d) => new Literal(new NumberValue(d, Dimension.Angle));
                var lying = N("op.rotate", ("shape", Ref(post)), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", Degrees(89)));
                var rim = Settled(Graph.Of(post, lying, N("point.along", ("curve", Edges(lying, ".GroupBy(Axis.Y).Last()")), ("measured", Choice("part")),
                    ("part", new Literal(new NumberValue(0.25, Dimension.None))))));
                yield return ("point-on-a-rim-that-turned-over", rim.Replace(rim[lying.Id].WithArgument("angle", Degrees(91))));
                var last = Settled(Graph.Of(post, through, Meets(through, ".Where(GeomType.Cylinder)").WithArgument("which", Choice("last"))));
                yield return ("point-where-a-line-no-longer-meets-a-face-twice", last.Replace(last[through.Id].WithArgument("end", At(0, 0, 15))));
                yield return ("spline-along-no-direction", Graph.Of(N("curve.spline", ("points", Points((0, 0, 0), (10, 0, 0))), ("ends", Choice("arrives")), ("arrives", At(0, 0, 0)))));
            }

            // A loft's ends (step 12a): faces its section isn't beside, too heavy a weight, a point asked to carry on faces.
            {
                static Node At(Node sketch, double height) => N("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneAt(height)));
                static Node Through(params Node[] items) => N("value.list").WithBlocks(Block.Of("items", items));
                static Argument PlaneAt(double height) => height == 0 ? new Literal(PlaneValue.Named("XY")!)
                    : new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", Mm(height))));
                box = Box();
                var disc = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(10));
                var through = Through(At(disc, 10), At(disc, 30));
                yield return ("loft-off-its-faces", Graph.Of(box, disc, through, N("op.loft", ("sections", Ref(through)), ("start", Choice("tangent")),
                    ("start-faces", Faces(box, ".GroupBy(Axis.Z)[1]")))));

                var sheet = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20));
                through = Through(At(sheet, 0), At(sheet, 20));
                yield return ("loft-too-heavy-a-weight", Graph.Of(sheet, through, N("op.loft", ("sections", Ref(through)), ("start", Choice("square")),
                    ("start-taper", new Literal(new NumberValue(60, Dimension.Angle))), ("start-weight", Count(10)))));

                box = Box();
                disc = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(10));
                through = Through(At(disc, 0), N("value.vector", ("x", Mm(0)), ("y", Mm(0)), ("z", Mm(20))));
                yield return ("loft-carrying-on-at-a-point", Graph.Of(box, disc, through, N("op.loft", ("sections", Ref(through)), ("end", Choice("tangent")),
                    ("end-faces", Faces(box, ".GroupBy(Axis.Z)[1]")))));

                // At named points (step 12c), a name on one section and not on the other; and a name on a point that is no part
                // of its sketch.
                static Node Square(string more) => Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle + "\n" + more);
                var (named, plain) = (Square("a: name bottom.start"), Square(""));
                through = Through(At(named, 0), At(plain, 20));
                yield return ("loft-with-a-name-missing", Graph.Of(named, plain, through, N("op.loft", ("sections", Ref(through)), ("joins", new Literal(new ChoiceValue("named"))))));

                // What a loft follows (step 12b): a rail off its section, sections askew to a centreline, and a
                // ring of two.
                sheet = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20));
                through = Through(At(sheet, 0), At(sheet, 30));
                static Node Curve(params (double X, double Y, double Z)[] points) => N("curve.spline", ("points", new ArgumentList([.. points.Select(p =>
                    (Argument)Kerf.Swarf.Core.Operations.Literals.Vector(p.X, p.Y, p.Z))])));
                static Node Railed(Node through, Node rail) => N("op.loft", ("sections", Ref(through)), ("follow", new Literal(new ChoiceValue("rails"))), ("rails", new ArgumentList([Ref(rail)])));
                var rail = Curve((10.01, 0, 0), (14, 0, 15), (10, 0, 30));
                yield return ("loft-off-its-rail", Graph.Of(sheet, rail, through, Railed(through, rail)));
                var slanted = N("curve.line", ("start", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 0)), ("end", Kerf.Swarf.Core.Operations.Literals.Vector(10, 0, 30)));
                yield return ("loft-askew-to-its-centreline", Graph.Of(sheet, slanted, through, N("op.loft", ("sections", Ref(through)),
                    ("follow", new Literal(new ChoiceValue("centreline"))), ("centreline", Ref(slanted)))));
                yield return ("loft-in-a-ring-of-two", Graph.Of(sheet, through, N("op.loft", ("sections", Ref(through)), ("ends", new Literal(new ChoiceValue("ring"))))));
                yield return ("name-on-a-point-off-its-sketch", Graph.Of(Square("point mid (20, 10) construction\na: name mid")));
            }

            {
                // Surfaces (step 13): a Cut by one, one that closes on itself, one thickened to the outside of a corner, and one
                // that stops short of what it is to split.
                static Node Through(params Node[] items) => N("value.list").WithBlocks(Block.Of("items", items));
                static Node Bent(double z, params (double X, double Y)[] at) => N("curve.polyline",
                    ("points", new ArgumentList([.. at.Select(a => (Argument)Kerf.Swarf.Core.Operations.Literals.Vector(a.X, a.Y, z))])));
                static Node Tip(double z) => N("value.vector", ("x", Mm(0)), ("y", Mm(0)), ("z", Mm(z)));
                static Node Skin(Node through, string between = "smooth") => N("op.surface-loft", ("sections", Ref(through)), ("between", new Literal(new ChoiceValue(between))));
                box = Box();
                var through = Through(Bent(0, (0, 0), (10, 0)), Bent(20, (0, 0), (10, 0)));
                var skin = Skin(through);
                yield return ("surface-as-a-cuts-tool", Graph.Of(box, through, skin, N("op.cut", ("target", Ref(box)), ("tool", Ref(skin)))));
                yield return ("surface-too-short-to-split", Graph.Of(box, through, skin, N("op.split", ("shape", Ref(box)), ("plane", Ref(skin)))));

                var disc = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(10));
                through = Through(Tip(-10), N("sketch.place", ("sketch", Ref(disc)), ("plane", new Literal(PlaneValue.Named("XY")!))), Tip(10));
                yield return ("surface-closed-on-itself", Graph.Of(disc, through, Skin(through)));

                through = Through(Bent(0, (0, 0), (10, 0), (10, 10)), Bent(20, (0, 0), (10, 0), (10, 10)));
                skin = Skin(through, "straight");
                yield return ("surface-thickened-outside-a-corner", Graph.Of(through, skin, N("op.thicken", ("faces", Ref(skin)), ("thickness", Mm(1)), ("direction", new Literal(new ChoiceValue("each-side"))))));
            }

            {
                // Patch and Enclose (step 14): a loop with a corner turned in, which folds; one that isn't closed; and a lid 0.3 mm above its walls.
                static Node Loop(string ends, params (double X, double Y, double Z)[] at) => N("curve.polyline",
                    ("points", new ArgumentList([.. at.Select(a => (Argument)Kerf.Swarf.Core.Operations.Literals.Vector(a.X, a.Y, a.Z))])), ("ends", new Literal(new ChoiceValue(ends))));
                var loop = Loop("closed", (0, 0, 0), (20, 0, 0), (5, 5, 1), (0, 20, 0));
                yield return ("patch-that-folds", Graph.Of(loop, N("op.patch", ("edges", Ref(loop)))));
                loop = Loop("open", (0, 0, 0), (20, 0, 0), (20, 20, 0));
                yield return ("patch-of-an-open-loop", Graph.Of(loop, N("op.patch", ("edges", Ref(loop)))));

                box = Box();
                var lid = N("op.patch", ("edges", Sel.Edges(Ref(box), ".GroupBy(Axis.Z).Last()")));
                var parts = N("value.list").WithBlocks(Block.Of("items", N("op.move", ("shape", Ref(lid)), ("by", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 0.3))),
                    N("select.faces", ("select", Sel.Faces(Ref(box), ".GroupBy(Axis.Z).First()"))), N("select.faces", ("select", Sel.Faces(Ref(box), ".GroupBy(Axis.Z)[1]")))));
                yield return ("openings-of-four-walls", Graph.Of(box, N("curve.opening", ("faces", Sel.Faces(Ref(box), ".GroupBy(Axis.Z)[1]")))));
                yield return ("enclose-with-a-gap", Graph.Of(box, lid, parts, N("op.enclose", ("faces", Ref(parts)))));
            }

            // A sweep (step 15): sections out of order, one with no hole, a rail that meets the path, one that stops half-way and one that leans.
            {
                static Node Round(double diameter) => Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(diameter));
                static Node Line(double x, double top) => N("curve.line", ("start", Kerf.Swarf.Core.Operations.Literals.Vector(x, 0, 0)), ("end", Kerf.Swarf.Core.Operations.Literals.Vector(10, 0, top)));
                static Node Raised(Node sketch, double height) => N("sketch.place", ("sketch", Ref(sketch)),
                    ("plane", new Call("plane.offset", 1, Node.Args(("plane", new Literal(PlaneValue.Named("XY")!)), ("distance", Mm(height))))));
                var spine = N("curve.line", ("start", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 0)), ("end", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 30)));
                var disc = Round(8);
                Graph Through(string profile, params Node[] items)
                {
                    var list = N("value.list").WithBlocks(Block.Of("items", items));
                    return Graph.Of(spine, disc, list, N("op.sweep", ("path", Ref(spine)), ("sketch", Ref(disc)), ("profile", Choice(profile)), ("sections", Ref(list))));
                }

                yield return ("sweep-sections-out-of-order", Through("where-it-is", Raised(disc, 30), Raised(disc, 10)));
                var (bored, bore) = (disc, Round(4));
                var pipe = N("op.cut", ("target", Ref(bored)), ("tool", Ref(bore)));
                var solid = N("value.list").WithBlocks(Block.Of("items", Round(6)));
                yield return ("sweep-hole-in-one-section", Graph.Of(spine, bored, bore, pipe, solid, N("op.sweep", ("path", Ref(spine)), ("sketch", Ref(pipe)), ("sections", Ref(solid)))));
                foreach (var (name, rail) in new[] { ("sweep-rail-meets-the-path", Line(-10, 30)), ("sweep-rail-too-short", Line(10, 15)), ("sweep-rail-leaning", Line(10, 29)) })
                {
                    yield return (name, Graph.Of(spine, disc, rail, N("op.sweep", ("path", Ref(spine)), ("sketch", Ref(disc)), ("rail", Ref(rail)))));
                }
            }

            // An axis along no direction.
            yield return ("axis-along-no-direction", Graph.Of(N("axis.along", ("point", By(0)), ("direction", Kerf.Swarf.Core.Operations.Literals.Vector(0, 0, 0)))));

            // A plane of a join of two sketches on different planes, which lies on no one plane.
            var flat = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(10));
            var upright = N("sketch.place", ("sketch", Ref(flat)), ("plane", new Literal(PlaneValue.Named("XZ")!)));
            var both = N("op.join", ("target", Ref(flat)), ("tool", Ref(upright)));
            yield return ("plane-of-a-sketch-on-no-one-plane", Graph.Of(flat, upright, both, N("plane.of-sketch", ("sketch", Ref(both)))));

            // Along a path: a spacing the path is too short for, a closed path wrapped onto its start, turning at a
            // corner, a sketch of two shapes, copies that cross, a count of one.
            var path = Path();
            var pin = Pin();
            yield return ("path-too-short", Graph.Of(path, pin, N("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("spacing-is", Choice("between")),
                ("count", Count(4)), ("spacing", Mm(12)))));
            var circle = Core.Sketching.SketchNodes.Create("circle c (0, 0) 10\nfix c");
            pin = Pin();
            yield return ("path-wraps", Graph.Of(circle, pin, N("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(circle)), ("spacing-is", Choice("between")),
                ("count", Count(11)), ("spacing", Mm(6.3)))));
            var square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 20));
            pin = Pin();
            yield return ("path-corner-turned", Graph.Of(square, pin, N("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(square)), ("count", Count(4)),
                ("turn", new Literal(new BooleanValue(true))))));
            var two = Core.Sketching.SketchNodes.Create("circle c (0, 0) 10\nfix c\ncircle d (30, 0) 5\nfix d");
            pin = Pin();
            yield return ("path-of-two-shapes", Graph.Of(two, pin, N("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(two)), ("count", Count(3)))));
            path = Path();
            var bar = N("part.box", ("length", Mm(3)), ("width", Mm(1)), ("height", Mm(1)));
            yield return ("path-copies-cross", Graph.Of(path, bar, N("op.pattern-path", ("shape", Ref(bar)), ("path", Ref(path)), ("spacing-is", Choice("between")),
                ("count", Count(3)), ("spacing", Mm(1)))));
            // Edges that branch: a plate's two top edges and the upright edge at the corner they share.
            var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(4)));
            pin = Pin();
            var branching = Selectors.Make(Core.Selection.Selects.Edges,
                Core.Selection.SelectorSteps.Parse(".Near(-20, -10, 4, 3)"), Ref(plate));
            yield return ("path-of-edges-that-branch", Graph.Of(plate, pin, N("op.pattern-path", ("shape", Ref(pin)), ("path", branching), ("count", Count(3)))));
            path = Path();
            pin = Pin();
            yield return ("path-count-of-one", Graph.Of(path, pin, N("op.pattern-path", ("shape", Ref(pin)), ("path", Ref(path)), ("count", Count(1)))));
        }

        // Place against's refusals and warnings, each with its code.
        {
            static Selector PlacedFaces(Node of, string steps) => Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(steps), new NodeReference(of.Id));
            static Node Place(Selector face, Selector against, params (string, Argument)[] more) => N(BuiltIn.PlaceAgainst, [("face", face), ("against", against), .. more]);
            const string top = ".GroupBy(Axis.Z).Last()", bottom = ".GroupBy(Axis.Z).First()", side = ".Where(GeomType.Cylinder)";
            var box = Box();
            yield return ("place-against-itself", Graph.Of(box, Place(PlacedFaces(box, bottom), PlacedFaces(box, top))));
            box = Box();
            var peg = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30)));
            yield return ("place-a-curved-face-on", Graph.Of(box, peg, Place(PlacedFaces(peg, side), PlacedFaces(box, top))));
            box = Box();
            peg = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30)));
            yield return ("place-axes-of-flat-faces", Graph.Of(box, peg, Place(PlacedFaces(peg, top), PlacedFaces(box, top), ("how", new Literal(new ChoiceValue("axes"))))));
            box = Box();
            var lid = N("part.box", ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4)));
            var seated = Place(PlacedFaces(lid, bottom), PlacedFaces(box, top));
            yield return ("place-each-on-the-other", Graph.Of(box, lid, seated, Place(PlacedFaces(box, bottom), PlacedFaces(seated, top))));
            box = Box();
            lid = N("part.box", ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4)));
            yield return ("place-into-the-box", Graph.Of(box, lid, Place(PlacedFaces(lid, bottom), PlacedFaces(box, top), ("flip", new Literal(new BooleanValue(true))))));
            box = Box();
            lid = N("part.box", ("length", Mm(30)), ("width", Mm(16)), ("height", Mm(4)));
            yield return ("place-slid-off-the-face", Graph.Of(box, lid, Place(PlacedFaces(lid, bottom), PlacedFaces(box, top), ("slide-x", Mm(40)))));
        }
    }

    /// <summary>
    /// What the kept files already hold that a rewrite keeps, whatever the build would make now: each one's inputs
    /// (<see cref="Inputs"/>) and its table rows (<see cref="KeptRows"/>), by the kept file's name. <see cref="RowsKept"/>
    /// gathers, as the rewrite goes, each row it kept that the build would have written differently.
    /// </summary>
    private sealed record Held(IReadOnlyDictionary<(string Kept, string File), byte[]> Inputs, IReadOnlyDictionary<string, IReadOnlyList<Table>> Rows)
    {
        public List<string> RowsKept { get; } = [];

        public static Held In(string folder) => new(FileCompatibilityTests.Inputs(folder), KeptRows(folder));
    }

    private static async Task Save(string folder, Held held, string name, Graph graph)
    {
        var kept = name.Replace('\\', '/');
        graph = Fixtures(graph, held.Inputs, kept);
        graph = KeepRows(graph, held, kept);
        // As the app holds a graph: each selector with what it selected when made, which the store fills at the first
        // good result (D6). A selector whose shape fails, or with no rule, keeps none, and the file says "unset".
        graph = await Selectors.Filled(graph, new Evaluator(), TestContext.Current.CancellationToken);
        var path = Path.Combine(folder, name + ".swarf");
        var json = StableIds(GraphFile.Write(graph), graph, name);
        await File.WriteAllTextAsync(path, json);
        // Read back, as a maker's file is: the results are those of the file, not of the graph in memory.
        var results = await Results(GraphFile.Read(json));
        await File.WriteAllTextAsync(Path.ChangeExtension(path, ".results.json"), Write(results));
    }

    /// <summary>
    /// The files each kept file holds (an import's STEP, 3MF, SVG), by the kept file's name (its path in the folder, with
    /// forward slashes and no extension) and the held file's name, read from the JSON as it is, so a file of any draft
    /// gives them. A kept file's inputs are fixtures, kept byte for byte by every rewrite (<see cref="Fixtures"/>); a new
    /// kept file, or a held file of a new name, takes what the build makes.
    /// </summary>
    internal static Dictionary<(string Kept, string File), byte[]> Inputs(string folder)
    {
        var found = new Dictionary<(string Kept, string File), byte[]>();
        if (!Directory.Exists(folder))
        {
            return found;
        }

        foreach (var path in Directory.GetFiles(folder, "*.swarf", SearchOption.AllDirectories))
        {
            var kept = Path.ChangeExtension(Path.GetRelativePath(folder, path), null).Replace('\\', '/');
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            void Walk(JsonElement e)
            {
                if (e.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in e.EnumerateArray())
                    {
                        Walk(item);
                    }

                    return;
                }

                if (e.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                if (e.TryGetProperty("file", out var file) && file.ValueKind == JsonValueKind.Object && file.TryGetProperty("name", out var name) &&
                    (file.TryGetProperty("text", out var held) || file.TryGetProperty("base64", out held)))
                {
                    var lines = held.EnumerateArray().Select(l => l.GetString()!).ToList();
                    found[(kept, name.GetString()!)] = file.TryGetProperty("text", out _)
                        ? Encoding.UTF8.GetBytes(string.Concat(lines))
                        : Convert.FromBase64String(string.Concat(lines));
                }

                foreach (var property in e.EnumerateObject())
                {
                    Walk(property.Value);
                }
            }

            Walk(document.RootElement);
        }

        return found;
    }

    /// <summary>
    /// The table rows each kept file holds, by the kept file's name (as <see cref="Inputs"/> names it), read from the
    /// file's <c>"tables"</c> alone, so a file of an older draft gives them as long as its rows are still rows. A kept
    /// file's rows are fixtures as its inputs are: a generator copies a row from Swarf's library, and a change to that
    /// library (the CNC Kitchen insert table, 24 November 2026, rewrote <c>holes/insert-m3</c>'s) must not change what a
    /// kept file already tests. Rows this build can't read are said, never dropped.
    /// </summary>
    private static Dictionary<string, IReadOnlyList<Table>> KeptRows(string folder)
    {
        var found = new Dictionary<string, IReadOnlyList<Table>>(StringComparer.Ordinal);
        if (!Directory.Exists(folder))
        {
            return found;
        }

        foreach (var path in Directory.GetFiles(folder, "*.swarf", SearchOption.AllDirectories))
        {
            var kept = Path.ChangeExtension(Path.GetRelativePath(folder, path), null).Replace('\\', '/');
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (!document.RootElement.TryGetProperty("tables", out var tables))
            {
                continue;
            }

            try
            {
                found[kept] = GraphFile.ReadTables(tables.GetRawText());
            }
            catch (GraphFileException e)
            {
                throw new InvalidOperationException(
                    $"{kept}'s table rows can't be read by this build, so the rewrite can't keep them ({e.Message}). Delete that kept file and write the " +
                    "files again, so the new rows show in the diff.", e);
            }
        }

        return found;
    }

    /// <summary>
    /// The graph with each table row it has given the row its kept file already holds under that kind and key
    /// (<see cref="KeptRows"/>), whatever the library now holds; a row of a key the kept file hasn't, or a new kept file's,
    /// is the build's own. Changing a kept file's row on purpose is a new kept file, or the old one deleted first, as for
    /// an input. A row the library hasn't got (<see cref="LibraryRow"/>) that the kept file doesn't hold either is refused,
    /// naming the file and the row.
    /// </summary>
    private static Graph KeepRows(Graph graph, Held held, string kept)
    {
        var tables = held.Rows.GetValueOrDefault(kept) ?? [];
        foreach (var table in graph.Tables.ToList())
        {
            foreach (var row in table.Rows.ToList())
            {
                if (tables.FirstOrDefault(t => t.Kind == table.Kind)?.Row(row.Key) is { } was)
                {
                    if (!Equals(was, row))
                    {
                        held.RowsKept.Add($"{kept}: {table.Kind.Key} {row.Key}");
                    }

                    graph = graph.WithRow(table.Kind, was);
                }
                else if (row.Source == NotInTheLibrary || table.Kind.Columns.Any(c => !row.Values.ContainsKey(c.Key)))
                {
                    throw new InvalidOperationException(
                        $"{kept} uses the {table.Kind.RowName} {row.Key}, which isn't in Swarf's library (or lacks a figure), and the kept file holds no " +
                        $"{table.Kind.Name}'s row of it to keep: give the generator a row of its own, or a size the library has.");
                }
            }
        }

        return graph;
    }

    /// <summary>
    /// The library's row of a kind and key, as a generator copies it; or, where the library has none (the row taken out of
    /// Swarf's tables), a stand-in with no figures, which <see cref="KeepRows"/> gives the kept file's row, or refuses.
    /// </summary>
    private static TableRow LibraryRow(TableLibrary library, TableKind kind, string key) =>
        library.Row(kind, key) ?? new TableRow(key, new Dictionary<string, Literal>(), NotInTheLibrary);

    private const string NotInTheLibrary = "not in Swarf's library";

    /// <summary>
    /// The graph with each file it holds given the bytes its kept file already holds under that name (<see cref="Inputs"/>),
    /// whatever the build would make now. A kept file's inputs are fixtures: <see cref="Imports"/> (or whatever builds a
    /// graph's files) makes them only when the kept file is first written, its name not yet in the corpus, and they are
    /// never made again or compared with what the build would make, as Swarf's and Kerf's exporters drift (a STEP's header
    /// names Kerf's version; a 3MF's ids and order change) and a changed input would make the file test something else.
    /// Changing an input on purpose is a new kept file, or the old one deleted first, which shows in Git.
    /// </summary>
    private static Graph Fixtures(Graph graph, IReadOnlyDictionary<(string Kept, string File), byte[]> inputs, string kept)
    {
        foreach (var node in graph.AllNodes().ToList())
        {
            var changed = node;
            foreach (var (parameter, argument) in node.Arguments)
            {
                if (argument is Literal { Value: FileValue { Embedded: not null } file } && inputs.TryGetValue((kept, file.Name), out var held))
                {
                    changed = changed.WithArgument(parameter, new Literal(Core.Imports.ImportFiles.Embedded(file.Name, held)));
                }
            }

            if (!ReferenceEquals(changed, node))
            {
                graph = graph.Replace(changed);
            }
        }

        return graph;
    }

    /// <summary>
    /// The file with each node's random id replaced by one made from the file's name and the node's place, so writing the
    /// kept files again changes only what the build changed, not every id. Ids are ten letters from their own alphabet,
    /// quoted, so replacing them as text touches nothing else.
    /// </summary>
    private static string StableIds(string json, Graph graph, string name)
    {
        const string alphabet = "abcdefghijkmnpqrstuvwxyz23456789";
        var ids = new List<NodeId>();
        void Walk(IEnumerable<Node> nodes)
        {
            foreach (var node in nodes)
            {
                ids.Add(node.Id);
                foreach (var block in node.Blocks)
                {
                    Walk(block.Nodes);
                }
            }
        }

        Walk(graph.Nodes);
        foreach (var f in graph.Functions)
        {
            Walk(f.Body);
        }

        for (var i = 0; i < ids.Count; i++)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{name.Replace('\\', '/')}#{i}"));
            var stable = new string([.. hash.Take(10).Select(b => alphabet[b % alphabet.Length])]);
            // As a whole string, or a step of a way a selector remembers a pass or a call under (C14: "loop#2/call").
            json = System.Text.RegularExpressions.Regex.Replace(json, $"(?<=[\"/]){ids[i].Value}(?=[\"/#])", stable);
        }

        // Written again from what it reads: a selector's cases are in the order of their ways (C14), which new ids can
        // change (two calls' ways, found by calls-within-calls).
        return GraphFile.Write(GraphFile.Read(json));
    }

    /// <summary>Each top-level node's result, by its place from 1: its kind and its measures (D16).</summary>
    private static async Task<Dictionary<string, Dictionary<string, JsonElement>>> Results(Graph graph)
    {
        var values = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var results = new Dictionary<string, Dictionary<string, JsonElement>>(StringComparer.Ordinal);
        for (var i = 0; i < graph.Nodes.Count; i++)
        {
            var value = values[graph.Nodes[i].Id];
            var r = new Dictionary<string, object> { ["kind"] = value.Kind.ToString().ToLowerInvariant() };
            switch (value)
            {
                case PartValue p:
                    r["solids"] = p.Part.Solids().Count;
                    r["faces"] = p.Part.Faces().Count;
                    r["edges"] = p.Part.Edges().Count;
                    r["volume"] = p.Part.Volume;
                    r["area"] = p.Part.Area;
                    r["bounds"] = Bounds(p.Part);
                    break;
                case SketchValue k:
                    r["faces"] = k.Sketch.Faces().Count;
                    r["edges"] = k.Sketch.Edges().Count;
                    r["area"] = k.Sketch.Area;
                    r["bounds"] = Bounds(k.Sketch);
                    break;
                case NumberValue n:
                    r["number"] = n.Number;
                    r["dimension"] = n.Dimension.ToString().ToLowerInvariant();
                    break;
                case BooleanValue b:
                    r["boolean"] = b.Boolean;
                    break;
                case TextValue t:
                    r["text"] = t.Text;
                    break;
                case ChoiceValue c:
                    r["choice"] = c.Choice;
                    break;
                case VectorValue v:
                    r["vector"] = new[] { v.X, v.Y, v.Z };
                    break;
                case EdgesValue e:
                    r["count"] = e.Edges.Count;
                    break;
                case FacesValue f:
                    r["count"] = f.Faces.Count;
                    break;
                case CurveValue o:
                    r["count"] = o.Segments.Count;
                    break;
                case SurfaceValue f:
                    r["faces"] = f.Shown.Faces().Count;
                    r["edges"] = f.Shown.Edges().Count;
                    r["open"] = f.Boundary.Count;
                    r["area"] = f.Area;
                    r["bounds"] = Bounds(f.Shown);
                    break;
                case MeshValue m:
                    r["triangles"] = m.Health.Triangles;
                    r["bodies"] = m.Bodies.Select(b => b.Name).ToArray();
                    r["volume"] = m.Health.Volume ?? 0;
                    break;
                case PictureValue p:
                    // A reference image: its picture's pixels and its size on its plane, never a shape.
                    r["pixels"] = new[] { p.PixelWidth, p.PixelHeight };
                    r["size"] = new[] { p.Width, p.Height };
                    r["scaled"] = p.Scaled;
                    break;
                case AssemblyValue a:
                    // Each part by name, with how much there is of it and where it stands, so one put elsewhere is noticed.
                    r["count"] = a.Parts.Count;
                    r["parts"] = a.Parts.Select(p => p.Name).ToArray();
                    r["grounded"] = a.Parts.FirstOrDefault(p => p.Node == a.Grounded)?.Name ?? "";
                    r["volumes"] = a.Parts.Select(p => p.Placed.Placed is PartValue solid ? solid.Part.Volume : 0).ToArray();
                    r["bounds"] = a.Parts.SelectMany(p => p.Placed.Placed is PartValue solid && Bounds(solid.Part) is double[] box ? box : []).ToArray();
                    break;
                case BillValue b:
                    // What it is written as: each kind, how many, and its figures.
                    r["csv"] = b.Csv(NumberUnit.Millimetre);
                    break;
                case ListValue l:
                    r["count"] = l.Items.Count;
                    break;
                case GroupValue o:
                    r["count"] = o.Named.Count;
                    break;
                case OffValue o:
                    // Off (D2, "Suppress"): the suppressed node it is off because of, as a cause is, and what it hands on.
                    r["root"] = graph.Nodes.ToList().FindIndex(n => n.Id == o.Root) is var root and >= 0 ? (root + 1).ToString(CultureInfo.InvariantCulture) : "inside";
                    r["passed"] = o.Passed?.Kind.ToString().ToLowerInvariant() ?? "nothing";
                    if (o.Passed is PartValue passed)
                    {
                        r["volume"] = passed.Part.Volume;
                    }

                    break;
                case ErrorValue e:
                    r["code"] = e.Code;
                    // The node whose failure is the root (D17): by its place from 1 at the top level, or "inside" a
                    // block; a "not run" must always name one.
                    r["cause"] = e.Cause is { } cause ? graph.Nodes.ToList().FindIndex(n => n.Id == cause) is var at and >= 0
                        ? (at + 1).ToString(CultureInfo.InvariantCulture) : "inside" : "none";
                    break;
            }

            // Warnings by their codes, in order (D17).
            r["warnings"] = value.Warnings.Select(w => w.Code).ToArray();
            results[(i + 1).ToString(CultureInfo.InvariantCulture)] = r.ToDictionary(x => x.Key, x => JsonSerializer.SerializeToElement(x.Value));
        }

        return results;
    }

    // Read as Swarf reads it, through the box seam (C32): a box Kerf can't give, or gives only coarser than asked, is
    // recorded as unknown, never as Kerf's ±1e100 or its coarser figure.
    private static object Bounds(ModelShape shape)
    {
        if (shape.Faces().Count == 0 && shape.Edges().Count == 0)
        {
            return Array.Empty<double>(); // an empty shape has no bounds
        }

        return Boxes.Of(shape).TryGet(out var b) ? new[] { b.Minimum.X, b.Minimum.Y, b.Minimum.Z, b.Maximum.X, b.Maximum.Y, b.Maximum.Z } : "unknown";
    }

    private static string Write(Dictionary<string, Dictionary<string, JsonElement>> results) =>
        JsonSerializer.Serialize(results.OrderBy(r => int.Parse(r.Key, CultureInfo.InvariantCulture)).ToDictionary(r => r.Key, r => r.Value),
                                 new JsonSerializerOptions { WriteIndented = true }) + "\n";

    private static string Number(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>What differs between a node's recorded result and its result now, within D16's tolerances.</summary>
    private static IEnumerable<string> Differences(Dictionary<string, JsonElement> saved, Dictionary<string, JsonElement> now)
    {
        foreach (var key in saved.Keys.Union(now.Keys).Order(StringComparer.Ordinal))
        {
            if (!saved.TryGetValue(key, out var a) || !now.TryGetValue(key, out var b))
            {
                yield return $"{key}: recorded {(saved.ContainsKey(key) ? saved[key] : "nothing")}, now {(now.ContainsKey(key) ? now[key] : "nothing")}";
                continue;
            }

            var same = key switch
            {
                "volume" or "area" or "number" => Close(a.GetDouble(), b.GetDouble(), absolute: 0),
                "bounds" when a.ValueKind != JsonValueKind.Array || b.ValueKind != JsonValueKind.Array => a.GetRawText() == b.GetRawText(), // unknown
                "bounds" or "volumes" or "vector" or "pixels" or "size" => a.GetArrayLength() == b.GetArrayLength() &&
                                        a.EnumerateArray().Zip(b.EnumerateArray()).All(p => Close(p.First.GetDouble(), p.Second.GetDouble(), absolute: 1e-6)),
                "warnings" or "bodies" or "parts" => a.EnumerateArray().Select(w => w.GetString()).SequenceEqual(b.EnumerateArray().Select(w => w.GetString())), // by code, in order
                _ => a.GetRawText() == b.GetRawText(),
            };
            if (!same)
            {
                yield return $"{key}: recorded {a.GetRawText()}, now {b.GetRawText()}";
            }
        }
    }

    // A part in a million of the larger, or the absolute margin, whichever is more; a newer Kerf may differ in the last bits.
    private static bool Close(double x, double y, double absolute) =>
        Math.Abs(x - y) <= Math.Max(absolute, 1e-6 * Math.Max(1, Math.Max(Math.Abs(x), Math.Abs(y))));
}
