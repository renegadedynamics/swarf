using System.Text;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Imports among several selected nodes (D2's "Several selected", C28): deleted, duplicated and pasted together, their
/// files carried as they are (the same value, never read again, an embedded file's bytes not copied); and an import added
/// with several selected lands as one node, selected alone.
/// </summary>
public sealed class ImportSeveralTests
{
    private static readonly Registry Registry = Registry.Default;

    private static FileValue Svg(string name, double size) => ImportFiles.Embedded(name, Encoding.UTF8.GetBytes(
        $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{size}mm\" height=\"{size}mm\" viewBox=\"0 0 {size} {size}\"><rect width=\"{size}\" height=\"{size}\"/></svg>"));

    // A document of two imports: one kept in the document, one kept by path and read as a head reads it.
    private static (AppState State, Node Logo, Node Plate) Two()
    {
        var bytes = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"5mm\" height=\"5mm\" viewBox=\"0 0 5 5\"><rect width=\"5\" height=\"5\"/></svg>");
        var hash = ImportFiles.Hash(bytes);
        var byPath = new FileValue("plate.svg", hash, bytes.Length) { Path = "plate.svg", Read = new FileRead(bytes, hash, null, "plate.svg") };
        var logo = Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(Svg("logo.svg", 10)))).WithName("logo");
        var plate = Node.Create(BuiltIn.ImportDrawingId, 1, ("file", new Literal(byPath))).WithName("plate");
        return (Commands.Opened(Graph.Of(logo, plate), "imports.swarf"), logo, plate);
    }

    private static FileValue FileOf(Node node) => Assert.IsType<FileValue>(((Literal)node.Arguments["file"]).Value);

    [Fact]
    public void Several_imports_duplicated_and_pasted_carry_their_files_as_they_are()
    {
        var (s, logo, plate) = Two();
        var ids = new[] { logo.Id, plate.Id };
        var after = Commands.Duplicate(Selecting.Nodes(s, ids), Registry, ids);
        Assert.Equal(4, after.Graph.Nodes.Count);
        var (copyOfLogo, copyOfPlate) = (after.Graph[after.SelectedInOrder[0]], after.Graph[after.SelectedInOrder[1]]);
        // The same values: the embedded bytes one array, the file read by path the same read, not read again.
        Assert.Same(FileOf(logo), FileOf(copyOfLogo));
        Assert.Same(FileOf(plate).Read, FileOf(copyOfPlate).Read);
        Assert.Single(after.History.Undo);

        var (pasted, refused) = Commands.Paste(Selecting.Nodes(s, ids), Registry, Clip.Of(s.Graph, ids)!);
        Assert.Null(refused);
        var copies = pasted.SelectedInOrder.Select(i => pasted.Graph[i]).ToList();
        Assert.Equal(2, copies.Count);
        Assert.True(FileOf(copies[0]).Embedded!.Value.Equals(FileOf(logo).Embedded!.Value), "the embedded bytes copied");
        Assert.Same(FileOf(plate).Read, FileOf(copies[1]).Read);
        Assert.Null(GraphFile.Problem(pasted.Graph, Registry));
    }

    [Fact]
    public void Several_imports_deleted_together_are_one_step_and_the_same_as_one_at_a_time()
    {
        var (s, logo, plate) = Two();
        var together = Commands.Delete(Selecting.Nodes(s, [logo.Id, plate.Id]), [logo.Id, plate.Id], Registry);
        Assert.Empty(together.Graph.Nodes);
        Assert.Single(together.History.Undo);
        var apart = Commands.DeleteNode(Commands.DeleteNode(s, plate.Id, Registry), logo.Id, Registry);
        Assert.Equal(apart.Graph.Nodes.Count, together.Graph.Nodes.Count);
    }

    [Fact]
    public void A_file_imported_with_several_selected_lands_as_one_node_selected_alone()
    {
        var (s, logo, plate) = Two();
        var after = Importing.Import(Selecting.Nodes(s, [logo.Id, plate.Id]), Registry, Svg("badge.svg", 3));
        Assert.Equal(3, after.Graph.Nodes.Count);
        var added = Assert.Single(after.SelectedInOrder);
        Assert.Equal("badge", after.Graph[added].Name);
        Assert.Equal(added, after.Selected);
        Assert.Equal(added, after.Graph.Nodes[^1].Id); // below the last of those selected
    }
}
