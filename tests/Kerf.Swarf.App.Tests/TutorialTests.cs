using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Each tutorial in the guide, followed step by step from its page (Tutorials, GuidePage): every area, volume, node
/// number and degree of freedom the page states is reached, in order, from what Swarf works out, and none is reached
/// that the page doesn't state; each claim in prose that is checked is named by its sentence, which must still be on
/// the page. So a change to the page or to the code that makes them disagree fails here. The pages round to the cubic
/// millimetre, as the node's result shows it. TutorialDefaultsTests checks the operands each Join and Cut is given.
/// </summary>
public sealed class TutorialTests
{
    public static TheoryData<string> Pages() => [.. Tutorials.Followed.Keys];

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task A_tutorial_followed_step_by_step_reaches_what_its_page_states(string path)
    {
        var page = new GuidePage(path);
        await Tutorials.Followed[path](page);
        page.Done();
    }

    /// <summary>Every tutorial page is followed, or left out by name with the reason, so a new one can't go unchecked.</summary>
    [Fact]
    public void Every_tutorial_is_followed_or_left_out_by_name_with_the_reason()
    {
        var pages = Directory.GetFiles(Path.Combine(GuidePage.Root, "site", "src", "content", "docs", "tutorials"), "*.md")
            .Select(f => "tutorials/" + Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(pages);
        foreach (var page in pages)
        {
            Assert.True(Tutorials.Followed.ContainsKey(page) ^ Tutorials.LeftOut.ContainsKey(page),
                $"The tutorial {page} must be either followed (Tutorials.Followed) or left out with the reason (Tutorials.LeftOut).");
        }

        foreach (var named in Tutorials.Followed.Keys.Concat(Tutorials.LeftOut.Keys))
        {
            Assert.True(pages.Contains(named), $"{named} is named in Tutorials, but the guide has no such page.");
        }

        Assert.All(Tutorials.LeftOut.Values, reason => Assert.False(string.IsNullOrWhiteSpace(reason)));
    }
}
