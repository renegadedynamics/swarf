using System.Reflection;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Kerf gives each shape's underlying data a 32-bit hash drawn at random. Up to 0.10.0-offline.10 it listed a shape's
/// sub-shapes (<c>Edges()</c>, <c>Faces()</c> and their kin) once each by that hash alone, so two different edges that drew
/// the same hash, about one pair in 2³¹, were listed as one: a kept file's edge count once came out 18, not 19, that way
/// (step-plate-filleted, node 2), differently each run. From offline.11 Kerf lists them by IsSame, the hash only narrowing
/// the search (its decision 11501). A collision can't be made to happen by chance in a test, so these give two sub-shapes
/// the same hash by hand, as chance would, and see that Kerf's listing and Swarf's evaluation still count every one.
/// </summary>
public sealed class ListingTests
{
    // Gives the second shape's underlying data the first's hash, as two drawn at random could have. Kerf's fields, found by
    // name (Shape._tShape and TShape._hash, both internal): if Kerf renames either, this fails here and says so, rather than
    // passing while it tests nothing.
    private static void SameHash(Shape first, Shape second)
    {
        var data = typeof(Shape).GetField("_tShape", BindingFlags.Instance | BindingFlags.NonPublic)
                   ?? throw new InvalidOperationException("Kerf's Shape._tShape is gone: find how a shape's hash is drawn now, and force a collision that way.");
        object a = data.GetValue(first)!, b = data.GetValue(second)!;
        Assert.NotSame(a, b);
        var hash = Field(a.GetType()) ?? throw new InvalidOperationException("Kerf's TShape._hash is gone: find how a shape's hash is drawn now, and force a collision that way.");
        hash.SetValue(b, hash.GetValue(a));
        // The collision really is made: else every test here would pass on a Kerf that still lists by hash alone.
        Assert.Equal(hash.GetValue(a), hash.GetValue(b));

        static FieldInfo? Field(Type? type) =>
            type is null ? null : type.GetField("_hash", BindingFlags.Instance | BindingFlags.NonPublic) ?? Field(type.BaseType);
    }

    // A 10 mm box two of whose edges, two of whose faces and two of whose vertices share a hash.
    private static Part Collided()
    {
        var box = global::Kerf.Construction.Primitives.Box(10, 10, 10).Value.Shape;
        var shape = (Shape)box;
        var edges = shape.AllEdges();
        SameHash(edges[0], edges[1]);
        var faces = shape.AllFaces();
        SameHash(faces[0], faces[1]);
        var vertices = shape.AllVertices();
        SameHash(vertices[0], vertices[1]);
        return new Part(box);
    }

    [Fact]
    public void Kerf_lists_every_edge_face_and_vertex_though_two_share_a_hash()
    {
        var part = Collided();
        var shape = (Shape)part.Solids()[0];
        Assert.Equal(12, shape.AllEdges().Length);
        Assert.Equal(12, part.Edges().Count);
        Assert.Equal(6, part.Faces().Count);
        Assert.Equal(8, part.Vertices().Count);
        Assert.Single(part.Solids());
        // Each edge listed is a different one, and every edge of the box is listed.
        var listed = part.Edges().ToList();
        Assert.All(shape.AllEdges(), e => Assert.Single(listed, l => l.AsShape().IsSame(e)));
    }

    [Fact]
    public async Task Swarf_evaluates_a_part_two_of_whose_edges_share_a_hash_with_every_edge_and_face()
    {
        var operation = new Operation
        {
            Id = "test.collided", DisplayName = "Collided", Category = "Test", NameStem = "collided",
            Parameters = [],
            Output = ValueKind.Part,
            Chain = Chain.None,
            Export = _ => "",
            Evaluate = _ => new PartValue(Collided()),
        };
        var collided = Node("test.collided");
        var rounded = Node("op.fillet", ("edges", new Selector(Selection.Selects.Edges, Ref(collided), Selection.SelectorSteps.Parse(""), null)), ("radius", Mm(1)));
        var values = await new Evaluator(new Registry(BuiltIn.All.Append(operation))).Evaluate(Graph.Of(collided, rounded), TestContext.Current.CancellationToken);

        var part = Assert.IsType<PartValue>(values[collided.Id]).Part;
        Assert.Equal(12, part.Edges().Count);
        Assert.Equal(6, part.Faces().Count);
        // Every edge rounded: the box's 6 faces, a face along each of its 12 edges and one at each of its 8 corners. With an
        // edge dropped from the listing, as offline.10 could, the fillet takes 11 edges and gives another shape.
        var filleted = Assert.IsType<PartValue>(values[rounded.Id]).Part;
        Assert.Equal(26, filleted.Faces().Count);
    }
}
