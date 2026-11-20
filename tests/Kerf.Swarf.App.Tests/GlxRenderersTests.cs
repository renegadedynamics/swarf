using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The way back to Avalonia's own GLX blacklist on Linux (GlxRenderers): the variable is read.</summary>
public sealed class GlxRenderersTests
{
    private static Func<string, string?> With(string? value) => name => name == GlxRenderers.Variable ? value : null;

    [Fact]
    public void Swarf_lets_every_renderer_draw_unless_told_otherwise()
    {
        Assert.Equal("SWARF_AVALONIA_GLX_BLACKLIST", GlxRenderers.Variable);
        Assert.Empty(GlxRenderers.Blacklist(With(null))!);
        Assert.Empty(GlxRenderers.Blacklist(With(""))!);
        Assert.Empty(GlxRenderers.Blacklist(With("0"))!);
    }

    [Fact]
    public void The_variable_keeps_Avalonias_own_list()
    {
        Assert.Null(GlxRenderers.Blacklist(With("1")));
        Assert.Null(GlxRenderers.Blacklist(With("yes")));
        Assert.Equal(["llvmpipe", "SVGA3D"], GlxRenderers.AvaloniasBlacklist);
    }
}
