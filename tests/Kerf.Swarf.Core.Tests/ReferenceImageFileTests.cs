using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A reference image's file by the rules every imported file keeps (C28), on a real disk: read on opening only inside the
/// document's folder by its real path (a link out of it, or <c>..</c>, is asked about, not read); never another computer's
/// by any of its forms, judged by its text; a file that isn't a picture though named one, refused saying nothing of what it
/// holds; and one changed, or gone, after it was brought in, said.
/// </summary>
public sealed class ReferenceImageFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("swarf-picture-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    private static async Task<Value> Result(Graph graph, string folder)
    {
        var loaded = ImportFiles.Load(graph, folder, Token);
        var results = await new Evaluator { Caches = false }.Evaluate(loaded, Token);
        return results[loaded.Nodes[0].Id];
    }

    private static Graph Kept(string path, string folder) =>
        Graph.Of(Graphs.Node.Create(BuiltIn.ImportImageId, 1, [("file", new Literal(ImportFiles.ByPath(path, folder)))]));

    [Fact]
    public async Task A_picture_outside_the_documents_folder_by_dot_dot_or_by_a_link_is_asked_about_not_read()
    {
        var document = Folder("document");
        var outside = Path.Combine(Folder("outside"), "photo.png");
        await File.WriteAllBytesAsync(outside, ReferenceImageTests.PngHeader(40, 20), Token);
        var byDots = Kept(outside, document); // kept as ../outside/photo.png
        Assert.Equal("swarf.import-file-outside", Assert.IsType<ErrorValue>(await Result(byDots, document)).Code);

        var link = Path.Combine(document, "linked.png");
        try
        {
            File.CreateSymbolicLink(link, outside);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This machine won't make a symbolic link here (on Windows it takes developer mode or an administrator).");
        }

        var graph = Graph.Of(Graphs.Node.Create(BuiltIn.ImportImageId, 1, [("file", new Literal(new FileValue("linked.png", ImportFiles.Hash(ReferenceImageTests.PngHeader(40, 20)), 33) { Path = "linked.png" }))]));
        Assert.Equal("swarf.import-file-outside", Assert.IsType<ErrorValue>(await Result(graph, document)).Code);
    }

    [Theory]
    [InlineData(@"\\server\share\x.png")]
    [InlineData("//server/share/x.png")]
    [InlineData("smb://server/share/x.png")]
    [InlineData("file://server/share/x.png")]
    [InlineData(@"\\?\UNC\server\share\x.png")]
    public void A_picture_on_another_computer_is_refused_by_its_text_before_any_call_on_it(string path)
    {
        Assert.True(ImportFiles.IsNetworkOrDevice(path));
        var read = ImportFiles.ReadAt(path, Token);
        Assert.Null(read.Bytes);
        Assert.Contains("another computer or a device", read.Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\pictures\x.png")]
    [InlineData("C:/pictures/x.png")]
    [InlineData("D:relative.png")]
    [InlineData("c:x.png")]
    [InlineData("a:b.png")]
    [InlineData("Ω:x.png")]
    [InlineData("photo: front.png")]
    [InlineData("Component1:1.png")]
    [InlineData("pictures/x.png")]
    public void A_drive_letter_or_a_name_with_a_colon_is_this_computers_own(string path) =>
        // The second review: "photo: front.png" had been taken for an address.
        Assert.False(ImportFiles.IsNetworkOrDevice(path));

    [Theory]
    [InlineData("https:x.png")]
    [InlineData("http://example.com/x.png")]
    [InlineData("ftp:host/x.png")]
    [InlineData("custom+scheme://host/x.png")]
    [InlineData("CON:x.png")]
    [InlineData("com1:x.png")]
    public void An_address_or_a_device_by_its_text_is_never_a_file(string path) =>
        Assert.True(ImportFiles.IsNetworkOrDevice(path));

    [Fact]
    public async Task A_file_named_as_a_picture_that_isnt_one_is_refused_and_nothing_of_it_is_said()
    {
        var secret = System.Text.Encoding.UTF8.GetBytes("password = hunter2\nkey = 0123456789abcdef\n");
        var node = Graphs.Node.Create(BuiltIn.ImportImageId, 1, [("file", new Literal(ImportFiles.Embedded("photo.png", secret)))]);
        var results = await new Evaluator { Caches = false }.Evaluate(Graph.Of(node), Token);
        var refused = Assert.IsType<ErrorValue>(results[node.Id]);
        Assert.Equal("swarf.import-image-unreadable", refused.Code);
        Assert.DoesNotContain("hunter2", refused.Message + refused.Detail + refused.Try, StringComparison.Ordinal);
        Assert.DoesNotContain("password", refused.Message + refused.Detail + refused.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_picture_changed_after_it_was_brought_in_warns_and_one_gone_is_its_error()
    {
        var document = Folder("kept");
        var path = Path.Combine(document, "photo.png");
        await File.WriteAllBytesAsync(path, ReferenceImageTests.PngHeader(40, 20), Token);
        var graph = Kept(path, document);
        Assert.IsType<PictureValue>(await Result(graph, document));

        await File.WriteAllBytesAsync(path, ReferenceImageTests.PngHeader(80, 20), Token);
        var changed = Assert.IsType<PictureValue>(await Result(graph, document));
        Assert.Equal(80, changed.PixelWidth);
        Assert.Contains(changed.Warnings, w => w.Code == "swarf.import-file-changed");

        File.Delete(path);
        Assert.Equal("swarf.import-file-missing", Assert.IsType<ErrorValue>(await Result(graph, document)).Code);
    }
}
