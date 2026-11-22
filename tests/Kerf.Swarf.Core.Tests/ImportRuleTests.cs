using System.Text;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a document may read (C28): only files inside its own folder, judged on the real path of the final target, each
/// an ordinary file of its own kind; one outside not read but offered; never a network path; nothing unparsed kept. On
/// real temporary folders with real links (and the Windows forms by their text, which is all that is judged).
/// </summary>
public sealed class ImportRuleTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("swarf-rule-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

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

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    private static string Write(string path, string text)
    {
        File.WriteAllText(path, text);
        return path;
    }

    private static readonly string Square = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"2mm\" height=\"2mm\" viewBox=\"0 0 2 2\"><rect width=\"2\" height=\"2\"/></svg>";

    /// <summary>A document in a folder naming files by path, opened (its files read by the opening rule), each node's result.</summary>
    private static async Task<List<Value>> Opened(string folder, Func<string, bool>? chosen, params string[] kept)
    {
        var nodes = kept.Select(k => Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(new FileValue(ImportFiles.NameOf(k), "sha256:" + new string('0', 64), 1) { Path = k })))).ToArray();
        var graph = ImportFiles.Load(GraphFile.Read(GraphFile.Write(Graph.Of(nodes))), folder, Token, chosen);
        var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
        return [.. graph.Nodes.Select(n => results[n.Id])];
    }

    [Fact]
    public void A_link_named_as_an_import_to_a_file_of_another_kind_is_never_read()
    {
        var docs = Folder("docs");
        var secret = Write(Path.Combine(_root, "id_rsa"), "PRIVATE KEY");
        var link = Path.Combine(docs, "secret.stl");
        Link(link, secret);
        var read = ImportFiles.ReadAt(link, Token);
        Assert.Null(read.Bytes);
        Assert.Contains("isn't a file of the same kind", read.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE", read.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Inside_the_folder_is_read_a_link_inside_to_inside_too_and_a_link_out_of_it_or_dot_dot_or_absolute_is_not()
    {
        var docs = Folder("docs");
        var parts = Directory.CreateDirectory(Path.Combine(docs, "parts")).FullName;
        var outside = Folder("elsewhere");
        Write(Path.Combine(parts, "a.svg"), Square);
        Link(Path.Combine(docs, "inner.svg"), Path.Combine(parts, "a.svg"));
        var far = Write(Path.Combine(outside, "far.svg"), Square);
        Link(Path.Combine(docs, "out.svg"), far);

        var results = await Opened(docs, null, "parts/a.svg", "inner.svg", "out.svg", "../elsewhere/far.svg", far.Replace('\\', '/'));
        Assert.IsType<SketchValue>(results[0]);
        Assert.IsType<SketchValue>(results[1]);
        foreach (var result in results.Skip(2))
        {
            var error = Assert.IsType<ErrorValue>(result);
            Assert.Equal("swarf.import-file-outside", error.Code);
            Assert.Contains("outside its folder; Swarf hasn't read it", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_file_outside_the_folder_the_maker_chose_is_read_and_the_choice_is_of_its_real_path()
    {
        var docs = Folder("docs");
        var far = Write(Path.Combine(Folder("library"), "part.svg"), Square);
        var real = ImportFiles.RealPath(far)!;
        var results = await Opened(docs, r => r == real, "../library/part.svg");
        Assert.IsType<SketchValue>(results[0]);
        // Chosen for another file only: this one isn't read.
        Assert.IsType<ErrorValue>((await Opened(docs, r => r == real + "x", "../library/part.svg"))[0]);
    }

    [Fact]
    public async Task A_document_that_has_never_been_saved_reads_nothing_kept_by_path_without_the_makers_choice()
    {
        var far = Write(Path.Combine(Folder("x"), "part.svg"), Square);
        var nodes = Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(new FileValue("part.svg", "sha256:" + new string('0', 64), 1) { Path = far.Replace('\\', '/') })));
        var graph = ImportFiles.Load(Graph.Of(nodes), null, Token);
        var error = Assert.IsType<ErrorValue>((await new Evaluator { Caches = false }.Evaluate(graph, Token))[nodes.Id]);
        Assert.Equal("swarf.import-file-outside", error.Code);
    }

    [Theory]
    [InlineData(@"\\host\share\x.svg")]
    [InlineData("//host/share/x.svg")]
    [InlineData(@"\\?\UNC\host\share\x.svg")]
    [InlineData(@"\\.\PhysicalDrive0\x.svg")]
    [InlineData(@"\\?\C:\x.svg")]
    [InlineData(@"\/host/x.svg")]
    public async Task A_network_or_device_path_is_refused_by_its_text_before_any_file_call(string path)
    {
        Assert.True(ImportFiles.IsNetworkOrDevice(path));
        Assert.Contains("another computer or a device", ImportFiles.ReadAt(path, Token).Problem, StringComparison.Ordinal);
        var result = (await Opened(_root, _ => true, path.Replace('\\', '/')))[0];
        Assert.Contains("another computer or a device", Assert.IsType<ErrorValue>(result).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("C:/parts/x.stl")]
    [InlineData("parts/x.stl")]
    [InlineData("/Users/maker/x.stl")]
    public void A_drive_letter_or_an_ordinary_path_is_not_a_network_path(string path) => Assert.False(ImportFiles.IsNetworkOrDevice(path));

    [Fact]
    public async Task Each_file_is_read_once_however_many_nodes_name_it_and_a_documents_files_are_bounded_together()
    {
        var docs = Folder("docs");
        Write(Path.Combine(docs, "a.svg"), Square);
        var kept = Enumerable.Repeat("a.svg", 30).Append("./a.svg").ToArray();
        var nodes = kept.Select(k => Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(new FileValue("a.svg", "sha256:" + new string('0', 64), 1) { Path = k })))).ToArray();
        var graph = ImportFiles.Load(Graph.Of(nodes), docs, Token);
        var reads = ImportFiles.Files(graph).Select(f => f.File.Read!).ToList();
        // One array of bytes, shared by every node.
        Assert.Single(reads.Select(r => r.Bytes!.Value).Distinct(new SameMemory()));
        Assert.True(ImportFiles.MaxDocumentBytes <= 512L * 1024 * 1024);
    }

    private sealed class SameMemory : IEqualityComparer<ReadOnlyMemory<byte>>
    {
        public bool Equals(ReadOnlyMemory<byte> x, ReadOnlyMemory<byte> y) =>
            System.Runtime.InteropServices.MemoryMarshal.TryGetArray(x, out var a) && System.Runtime.InteropServices.MemoryMarshal.TryGetArray(y, out var b) && ReferenceEquals(a.Array, b.Array);

        public int GetHashCode(ReadOnlyMemory<byte> obj) => 0;
    }

    [Fact]
    public void An_embedded_file_past_the_largest_a_document_keeps_is_refused_on_reading()
    {
        // A document saying its file is a byte past the largest kept (written by hand, or by another program): refused
        // before its content is even decoded.
        var file = ImportFiles.Embedded("big.stl", new byte[] { 1, 2, 3 });
        var text = GraphFile.Write(Graph.Of(Graphs.Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(file)))))
            .Replace("\"size\": 3", $"\"size\": {ImportFiles.MaxEmbedded + 1}", StringComparison.Ordinal);
        Assert.Contains("larger than the 32 MB", Assert.Throws<GraphFileException>(() => GraphFile.Read(text)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_changed_content_says_what_differs()
    {
        var file = ImportFiles.Embedded("a.svg", Encoding.UTF8.GetBytes(Square));
        var text = GraphFile.Write(Graph.Of(Graphs.Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(file))))).Replace("width=\\\"2\\\"", "width=\\\"3\\\"", StringComparison.Ordinal);
        var message = Assert.Throws<GraphFileException>(() => GraphFile.Read(text)).Message;
        Assert.Contains("its hash isn't the one it says", message, StringComparison.Ordinal);
        Assert.DoesNotContain("where it says", message, StringComparison.Ordinal);
    }

    [Fact]
    public void No_message_quotes_a_files_content()
    {
        // A DXF whose first line is the maker's secret: refused, and the secret is in no word of it.
        var dxf = Assert.Throws<ImportException>(() => DxfReader.Read(Encoding.UTF8.GetBytes("my secret text\n0\nSECTION\n"), cancellationToken: Token));
        Assert.DoesNotContain("secret", dxf.Message, StringComparison.Ordinal);
        var svg = Assert.Throws<ImportException>(() => SvgReader.Read(Encoding.UTF8.GetBytes("<notsvg>my secret</notsvg>"), Token));
        Assert.DoesNotContain("secret", svg.Message, StringComparison.Ordinal);
    }
}
