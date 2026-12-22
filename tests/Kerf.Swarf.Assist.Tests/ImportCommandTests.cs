using System.Text;
using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// <c>swarf import</c> and the assistants' <c>import</c> tool (D19 of docs/format-4.md): only the file named is read, by the
/// rules every import reads by; kept in the document or by its path relative to it; and the file's own files read from
/// beside it when it is opened again.
/// </summary>
public sealed class ImportCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-import-").FullName;

    private string Data => Path.Combine(_folder, "data");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name) => Path.Combine(_folder, name);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A link made on a real disk, or the test skipped where the platform won't make one (Windows without the
    /// right to).</summary>
    private static void Link(string path, string target)
    {
        try
        {
            System.IO.File.CreateSymbolicLink(path, target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This machine won't make a symbolic link here (on Windows it takes developer mode or an administrator).");
        }
    }

    private const string Square = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20mm\" height=\"10mm\" viewBox=\"0 0 20 10\"><rect width=\"20\" height=\"10\"/></svg>";

    [Fact]
    public async Task An_SVG_is_imported_kept_in_the_document_and_said()
    {
        var graph = File("logo.swarf");
        await Program.Run(["new", graph], Data);
        await System.IO.File.WriteAllTextAsync(File("logo.svg"), Square, Token);
        var said = await Program.Run(["import", graph, File("logo.svg")], Data);
        Assert.Contains("Imported logo.svg as logo (node 1), kept in the document", said, StringComparison.Ordinal);
        Assert.Contains("200 mm²", said, StringComparison.Ordinal);
        var file = Assert.IsType<FileValue>(((Core.Graphs.Literal)GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token)).Nodes[0].Arguments["file"]).Value);
        Assert.True(file.IsEmbedded);
    }

    [Fact]
    public async Task A_file_kept_by_path_is_relative_to_the_document_and_read_from_beside_it_when_opened_again()
    {
        var graph = File("plate.swarf");
        await Program.Run(["new", graph], Data);
        Directory.CreateDirectory(File("parts"));
        await System.IO.File.WriteAllTextAsync(Path.Combine(_folder, "parts", "plate.svg"), Square, Token);
        await Program.Run(["import", graph, Path.Combine(_folder, "parts", "plate.svg"), "--embed", "no"], Data);
        Assert.Contains("\"path\": \"parts/plate.svg\"", await System.IO.File.ReadAllTextAsync(graph, Token), StringComparison.Ordinal);
        var check = await Program.Run(["check", graph], Data);
        Assert.DoesNotContain("swarf.import-file", check, StringComparison.Ordinal);

        // Taken away: the node's error, said by check, with its code.
        System.IO.File.Delete(Path.Combine(_folder, "parts", "plate.svg"));
        Assert.Contains("swarf.import-file-missing", await Program.Run(["check", graph], Data), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_a_kind_of_file_Swarf_imports_is_read_and_a_file_can_t_be_set_as_text()
    {
        var graph = File("g.swarf");
        await Program.Run(["new", graph], Data);
        await System.IO.File.WriteAllTextAsync(File("notes.txt"), "secret", Token);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["import", graph, File("notes.txt")], Data));
        Assert.Contains("(swarf.import-wrong-kind)", refused.Message, StringComparison.Ordinal);
        var missing = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["import", graph, File("nowhere.stl")], Data));
        Assert.Contains("(swarf.import-file-unreadable)", missing.Message, StringComparison.Ordinal);
        Assert.Empty(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token)).Nodes);
    }

    [Fact]
    public async Task A_file_outside_the_documents_folder_is_read_only_with_read_outside_and_a_link_to_a_key_never()
    {
        var docs = Directory.CreateDirectory(File("docs")).FullName;
        var graph = Path.Combine(docs, "part.swarf");
        await Program.Run(["new", graph], Data);
        var library = Directory.CreateDirectory(File("library")).FullName;
        await System.IO.File.WriteAllTextAsync(Path.Combine(library, "part.svg"), Square, Token);
        await Program.Run(["import", graph, Path.Combine(library, "part.svg"), "--embed", "no"], Data);
        Assert.Contains("swarf.import-file-outside", await Program.Run(["check", graph], Data), StringComparison.Ordinal);
        Assert.DoesNotContain("swarf.import-file-outside", await Program.Run(["check", graph, "--read-outside", "yes"], Data), StringComparison.Ordinal);

        // Kept by path, the reply says what later commands need; not said how, it is kept in the document and said, so a
        // later command has it without asking.
        var other = Path.Combine(docs, "other.swarf");
        await Program.Run(["new", other], Data);
        Assert.Contains("--read-outside yes", await Program.Run(["import", other, Path.Combine(library, "part.svg"), "--embed", "no"], Data), StringComparison.Ordinal);
        System.IO.File.Delete(other);
        await Program.Run(["new", other], Data);
        Assert.Contains("outside the document's folder, so it is kept in the document", await Program.Run(["import", other, Path.Combine(library, "part.svg")], Data), StringComparison.Ordinal);
        Assert.DoesNotContain("swarf.import-file", await Program.Run(["check", other], Data), StringComparison.Ordinal);

        // A link named as an import, to a key: never read, by the command line or by a tool.
        var key = Path.Combine(_folder, "id_rsa");
        await System.IO.File.WriteAllTextAsync(key, "PRIVATE KEY", Token);
        var link = Path.Combine(docs, "secret.stl");
        Link(link, key);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["import", graph, link, "--embed", "yes"], Data));
        Assert.Contains("(swarf.import-file-unreadable)", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE", await System.IO.File.ReadAllTextAsync(graph, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_doesnt_parse_as_its_kind_is_never_added_or_kept()
    {
        var graph = File("g.swarf");
        await Program.Run(["new", graph], Data);
        await System.IO.File.WriteAllTextAsync(File("notes.svg"), "these are my notes, not a drawing", Token);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["import", graph, File("notes.svg"), "--embed", "yes"], Data));
        Assert.Contains("Nothing was imported", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("my notes", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("my notes", await System.IO.File.ReadAllTextAsync(graph, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_assistants_tool_imports_an_STL_and_reports_its_health()
    {
        var stl = new StringBuilder("solid t\n");
        double[][] v = [[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1]];
        foreach (var t in new[] { new[] { 0, 2, 1 }, new[] { 0, 1, 3 }, new[] { 0, 3, 2 }, new[] { 1, 2, 3 } })
        {
            stl.Append("facet normal 0 0 0\nouter loop\n");
            foreach (var c in t)
            {
                stl.Append(System.Globalization.CultureInfo.InvariantCulture, $"vertex {v[c][0]} {v[c][1]} {v[c][2]}\n");
            }

            stl.Append("endloop\nendfacet\n");
        }

        await System.IO.File.WriteAllTextAsync(File("tet.stl"), stl.Append("endsolid t\n").ToString(), Token);
        var tools = new AssistantTools(new FileWorkspace(Core.Graphs.Graph.Empty));
        var said = await tools.Import(File("tet.stl"), cancellationToken: Token);
        Assert.Contains("mesh, 4 triangles, 1 × 1 × 1 mm, closed, 0.167 mm³", said, StringComparison.Ordinal);
        Assert.Contains("swarf.mesh-unit-assumed", said, StringComparison.Ordinal);
    }

    // ----- An STL's unit where no one can be asked (C28, the owner's ruling of 2 December 2026)

    private string Tetrahedron(string name = "tet.stl")
    {
        var stl = new StringBuilder("solid t\n");
        double[][] v = [[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1]];
        foreach (var t in new[] { new[] { 0, 2, 1 }, new[] { 0, 1, 3 }, new[] { 0, 3, 2 }, new[] { 1, 2, 3 } })
        {
            stl.Append("facet normal 0 0 0\nouter loop\n");
            foreach (var c in t)
            {
                stl.Append(System.Globalization.CultureInfo.InvariantCulture, $"vertex {v[c][0]} {v[c][1]} {v[c][2]}\n");
            }

            stl.Append("endloop\nendfacet\n");
        }

        System.IO.File.WriteAllText(File(name), stl.Append("endsolid t\n").ToString());
        return File(name);
    }

    private static string? UnitIn(Core.Graphs.Graph graph) =>
        (graph.Nodes[^1].Arguments.GetValueOrDefault("unit") as Core.Graphs.Literal)?.Value is ChoiceValue c ? c.Choice : null;

    [Theory]
    [InlineData("in", "in", "25.4 × 25.4 × 25.4 mm")]
    [InlineData("Inches", "in", "25.4 × 25.4 × 25.4 mm")]
    [InlineData("cm", "cm", "10 × 10 × 10 mm")]
    [InlineData("mm", "mm", "1 × 1 × 1 mm")]
    [InlineData("m", "m", "1,000 × 1,000 × 1,000 mm")]
    public async Task Swarf_import_with_units_reads_an_STL_in_them_keeps_them_on_the_node_and_warns_of_none(string given, string key, string size)
    {
        var graph = File("tet.swarf");
        await Program.Run(["new", graph], Data);
        var said = await Program.Run(["import", graph, Tetrahedron(), "--units", given], Data);
        Assert.Contains(size, said, StringComparison.Ordinal);
        Assert.DoesNotContain("swarf.mesh-unit-assumed", said, StringComparison.Ordinal);
        Assert.Equal(key, UnitIn(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token))));
    }

    [Fact]
    public async Task Swarf_import_without_units_reads_millimetres_and_says_the_warning_with_its_code()
    {
        var graph = File("tet.swarf");
        await Program.Run(["new", graph], Data);
        var said = await Program.Run(["import", graph, Tetrahedron()], Data);
        Assert.Contains("WARNING STL has no unit; tet.stl is read as millimetres (1 × 1 × 1 mm). Give `units` to be sure. (swarf.mesh-unit-assumed)", said, StringComparison.Ordinal);
        Assert.Null(UnitIn(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token))));
        // And the warning stays on the node: check says it too.
        Assert.Contains("swarf.mesh-unit-assumed", await Program.Run(["check", graph], Data), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("feet", "swarf.mesh-unit-unknown")]
    [InlineData("inch", "swarf.mesh-unit-unknown")]
    public async Task A_unit_Swarf_doesnt_know_is_refused_naming_those_it_does_and_nothing_is_imported(string given, string code)
    {
        var graph = File("tet.swarf");
        await Program.Run(["new", graph], Data);
        var before = await System.IO.File.ReadAllTextAsync(graph, Token);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["import", graph, Tetrahedron(), "--units", given], Data));
        Assert.Contains(code, refused.Message, StringComparison.Ordinal);
        Assert.Contains("mm, cm, m or in", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing was imported", refused.Message, StringComparison.Ordinal);
        Assert.Equal(before, await System.IO.File.ReadAllTextAsync(graph, Token));
    }

    [Fact]
    public async Task Units_for_a_file_that_says_its_own_size_are_refused()
    {
        var graph = File("logo.swarf");
        await Program.Run(["new", graph], Data);
        await System.IO.File.WriteAllTextAsync(File("logo.svg"), Square, Token);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["import", graph, File("logo.svg"), "--units", "in"], Data));
        Assert.Contains("swarf.import-units-not-stl", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Swarfs_own_glb_and_BREP_come_back_by_the_command_line_with_what_is_said_of_them()
    {
        var graph = File("plate.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=40 mm", "width=20 mm", "height=5 mm", "--name", "plate"], Data);
        foreach (var format in new[] { "glb", "brep" })
        {
            await Program.Run(["export", graph, format, "--out", File($"plate.{format}")], Data);
        }

        var back = File("back.swarf");
        await Program.Run(["new", back], Data);
        var brep = await Program.Run(["import", back, File("plate.brep")], Data);
        Assert.Contains("NOTE BREP says no unit, so plate.brep is read as millimetres (40 × 20 × 5 mm).", brep, StringComparison.Ordinal);
        Assert.DoesNotContain("WARNING", brep, StringComparison.Ordinal);
        var glb = await Program.Run(["import", back, File("plate.glb")], Data);
        Assert.Contains("40 × 20 × 5 mm", glb, StringComparison.Ordinal);
        Assert.DoesNotContain("WARNING", glb, StringComparison.Ordinal);
        // A BREP's note of its unit and a glTF's of its colours ask nothing: never "not checked yet", which leads to a selection to remember.
        foreach (var said in new[] { await Program.Run(["show", back], Data), await Program.Run(["check", back], Data) })
        {
            Assert.Contains("NOTES 2: nothing wrong, said for you to know (", said, StringComparison.Ordinal);
            Assert.DoesNotContain("not checked yet", said, StringComparison.Ordinal);
            Assert.DoesNotContain("remember", said, StringComparison.Ordinal);
        }

        // Units are an STL's alone; a BREP isn't said to say its size, as it says none.
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["import", back, File("plate.brep"), "--units", "in"], Data));
        Assert.Contains("a BREP is always read as millimetres", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_assistants_tool_takes_units_and_keeps_an_STL_kept_by_path_in_them()
    {
        var workspace = new FileWorkspace(Core.Graphs.Graph.Empty);
        var said = await new AssistantTools(workspace).Import(Tetrahedron(), embed: false, units: "in", cancellationToken: Token);
        Assert.Contains("25.4 × 25.4 × 25.4 mm", said, StringComparison.Ordinal);
        Assert.DoesNotContain("swarf.mesh-unit-assumed", said, StringComparison.Ordinal);
        Assert.Equal("in", UnitIn(workspace.State.Graph));
    }

    [Fact]
    public async Task Unit_is_imports_other_name_for_units_and_given_both_is_refused()
    {
        var graph = File("tet.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["import", graph, Tetrahedron(), "--unit", "in"], Data);
        Assert.Equal("in", UnitIn(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(graph, Token))));
        var twice = await Assert.ThrowsAsync<UsageException>(() => Program.Run(["import", graph, Tetrahedron("b.stl"), "--unit", "in", "--units", "mm"], Data));
        Assert.Contains("Give --units once", twice.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("import", "--scale", "its options are --embed, --after, --name, --units, --read-outside")]
    [InlineData("show", "--units", "its options are --read-outside")]
    [InlineData("add", "--before", "its options are --after, --into, --name, --read-outside")]
    [InlineData("new", "--name", "it takes none")]
    public async Task An_option_a_command_doesnt_take_is_refused_naming_those_it_does_and_nothing_is_done(string command, string option, string said)
    {
        var graph = File("g.swarf");
        if (command != "new")
        {
            await Program.Run(["new", graph], Data);
        }

        var before = command == "new" ? null : await System.IO.File.ReadAllTextAsync(graph, Token);
        string[] args = command switch
        {
            "import" => [command, graph, Tetrahedron(), option, "in"],
            "add" => [command, graph, "Box", option, "x"],
            _ => [command, command == "new" ? File("fresh.swarf") : graph, option, "x"],
        };
        var refused = await Assert.ThrowsAsync<UsageException>(() => Program.Run(args, Data));
        Assert.Contains($"swarf {command} has no option {option}; {said}.", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing was done.", refused.Message, StringComparison.Ordinal);
        if (before is not null)
        {
            Assert.Equal(before, await System.IO.File.ReadAllTextAsync(graph, Token));
        }

        Assert.False(System.IO.File.Exists(File("fresh.swarf")));
    }
}
