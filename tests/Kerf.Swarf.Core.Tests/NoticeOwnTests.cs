using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A warning said after the name of where it came from keeps its own words (Notice.Own), so what was said is found again
/// by them, never by reading the message: the problems list matching a carried warning with the one raised, a previewed
/// call naming its reference case after the input's name.
/// </summary>
public sealed class NoticeOwnTests
{
    [Fact]
    public void A_warning_said_after_where_it_came_from_keeps_its_own_words_however_often()
    {
        var raised = new Notice("swarf.selection-changed", "This selector now selects 3 edges, where it selected 4.");
        Assert.Null(raised.Own);
        var once = raised.After("edge1");
        Assert.Equal("edge1: This selector now selects 3 edges, where it selected 4.", once.Message);
        Assert.Equal(raised.Message, once.Own);
        var twice = once.After("Edges");
        Assert.Equal("Edges: edge1: This selector now selects 3 edges, where it selected 4.", twice.Message);
        Assert.Equal(raised.Message, twice.Own);
        // Not part of what the maker sees, so not of equality.
        Assert.Equal(raised, raised with { Own = "other words" });
    }
}
