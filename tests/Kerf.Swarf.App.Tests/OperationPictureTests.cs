using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Docs;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The pictures on the guide's reference pages (tools/Kerf.Swarf.Docs). Join, Cut and Intersect had none: their recipe
/// set "shape", which had been renamed target, so the node failed and the page was written without a picture, and
/// without a word. Each recipe must make its picture, and one that doesn't now stops the guide's build.
/// </summary>
public sealed class OperationPictureTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47];

    [Theory]
    [InlineData("op.join")]
    [InlineData("op.cut")]
    [InlineData("op.intersect")]
    [InlineData("sketch.union")]
    [InlineData("sketch.cut")]
    [InlineData("sketch.intersect")]
    public async Task A_boolean_has_a_picture_of_a_new_node_as_it_is_added(string operation)
    {
        // The body, the tool, then the node with nothing set: a new Cut's own target and tool make the picture.
        var picture = await OperationPictures.Draw(Registry.Default, Registry.Default[operation]);
        Assert.NotNull(picture);
        Assert.Equal(Png, picture[..4]);
    }

    [Fact]
    public async Task Every_recipe_makes_its_picture()
    {
        Assert.Contains("op.cut", OperationPictures.RecipeIds);
        foreach (var id in OperationPictures.RecipeIds)
        {
            // A recipe that makes an error throws, naming it: never a page quietly left without its picture.
            Assert.NotNull(await OperationPictures.Draw(Registry.Default, Registry.Default[id]));
        }
    }
}
