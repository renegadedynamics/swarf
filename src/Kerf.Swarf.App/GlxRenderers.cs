namespace Kerf.Swarf.App;

/// <summary>
/// Which OpenGL renderers the desktop head lets Avalonia use on Linux (X11's GLX). Avalonia 12.1.6 refuses two by default
/// (X11PlatformOptions.GlxRendererBlacklist) and draws the window in software instead, which can't host Swarf's view:
/// llvmpipe, Mesa's software OpenGL, because getting it "usually means that something in the system is horribly
/// misconfigured and sometimes attempts to use GLX might cause a segfault"; and SVGA3D, VMware's virtual GPU, for
/// "various glitches like parts of the UI not being rendered". Swarf's view can't draw at all without OpenGL, so Swarf
/// empties the list, deliberately: a chance of drawing, with those risks, beats a view certain to be blank.
///
/// For a machine where that goes wrong (Swarf crashes at start, or parts of the window aren't drawn), one environment
/// variable puts Avalonia's list back: then Swarf opens, drawn in software, and says the view has no OpenGL. The guide's
/// troubleshooting page names it.
/// </summary>
public static class GlxRenderers
{
    public const string Variable = "SWARF_AVALONIA_GLX_BLACKLIST";

    /// <summary>Avalonia 12.1.6's own list, as it refuses them by default: named here for what Swarf says.</summary>
    public static readonly IReadOnlyList<string> AvaloniasBlacklist = ["llvmpipe", "SVGA3D"];

    /// <summary>The list for Avalonia to refuse: empty (Swarf's choice), or null to keep Avalonia's own, when the variable
    /// is set to anything but empty or 0.</summary>
    public static IList<string>? Blacklist(Func<string, string?> environment) =>
        KeepsAvalonias(environment) ? null : [];

    public static bool KeepsAvalonias(Func<string, string?> environment) =>
        environment(Variable) is { Length: > 0 } value && value != "0";
}
