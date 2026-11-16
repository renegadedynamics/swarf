using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.App;

/// <summary>
/// Where things are in the user guide (docs/user-guide.md), the guide's address and each page's path under it. The guide's
/// generator (tools/Kerf.Swarf.Docs) writes the pages at these paths and the app opens them, so the two can't disagree.
/// </summary>
public static class Guide
{
    /// <summary>The published guide, on GitHub Pages; the desktop app serves its own copy under the same path.</summary>
    public const string Site = "https://renegadedynamics.github.io/swarf/";

    /// <summary>An operation's reference page, relative to the guide: reference/operations/features/op-fillet/.</summary>
    public static string OperationPage(Operation op) => $"reference/operations/{Slug(op.Category)}/{Slug(op.Id)}/";

    /// <summary>Lower case, with anything but letters and digits as single hyphens: "op.extrude-sketch" → "op-extrude-sketch".</summary>
    public static string Slug(string text)
    {
        var chars = text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        return string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
    }
}
