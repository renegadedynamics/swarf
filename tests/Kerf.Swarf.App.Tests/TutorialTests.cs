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
}
