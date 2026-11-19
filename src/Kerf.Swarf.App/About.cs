using System.Reflection;

namespace Kerf.Swarf.App;

/// <summary>
/// What this Swarf is (release-0.1.0.md, B1): its version, as the release's tag gave it, the commit it was built from, and
/// Kerf's version. The guide's "reporting a problem" page asks for these, so About shows them. It also offers the exact
/// source the program was built from, and the licences (C2): the browser ships compiled ahead of time, Kerf.Kernel's code
/// inside the one runtime binary, so a changed Kerf goes in by rebuilding Swarf from that source.
/// </summary>
/// <remarks>
/// The commit is the SDK's: with the repository's .git there, every build appends the HEAD commit to the informational
/// version ("0.2.0+&lt;sha&gt;", SourceLink's SourceRevisionId); it records HEAD, not whether the tree had changes. A
/// build from source without .git (an archive) records none, and About says so rather than linking to nothing.
/// </remarks>
public sealed record AboutInfo(string SwarfVersion, string? Commit, string KerfVersion)
{
    public const string Repository = "https://github.com/renegadedynamics/swarf";

    public const string KerfRepository = "https://github.com/renegadedynamics/kerf";

    public const string Licence = "Apache 2.0";

    public const string Issues = Repository + "/issues";

    /// <summary>From the two informational versions: Swarf's ("0.2.0+&lt;sha&gt;" or "0.2.0") and Kerf.Modeling's.</summary>
    public static AboutInfo From(string swarf, string kerf)
    {
        var plus = swarf.IndexOf('+', StringComparison.Ordinal);
        var commit = plus < 0 ? null : swarf[(plus + 1)..];
        return new AboutInfo(plus < 0 ? swarf : swarf[..plus], string.IsNullOrWhiteSpace(commit) ? null : commit, Plain(kerf));
    }

    /// <summary>Swarf's version and the commit, "0.1.0 (a1b2c3d)"; "0.1.0" where the build didn't record the commit.</summary>
    public string Version => Commit is null ? SwarfVersion : $"{SwarfVersion} ({Short})";

    private string Short => Commit!.Length > 7 ? Commit[..7] : Commit;

    /// <summary>The words About shows first: what's needed to report a problem, in one line.</summary>
    public string Text => $"Swarf {Version}, on Kerf {KerfVersion}. Open source under {Licence}.";

    /// <summary>The licence line: Kerf.Kernel's terms, and that Swarf can be rebuilt with a changed Kerf.</summary>
    public string KernelText =>
        "Kerf.Kernel, Kerf's port of Open CASCADE, is under the LGPL 2.1 with the Open CASCADE exception. Swarf can be " +
        "rebuilt with a changed Kerf from this source.";

    /// <summary>Said where a link to the exact source would be, when the build didn't record its commit.</summary>
    public string? NoCommitText => Commit is null
        ? "This build didn't record the commit it was built from, so it can't link to its exact source."
        : null;

    /// <summary>The exact source of this Swarf: the repository at its commit; null where the build didn't record one.</summary>
    public Uri? Source => Commit is null ? null : new Uri($"{Repository}/tree/{Commit}");

    /// <summary>
    /// Kerf's source, at the tag of the version Swarf was built with; null where that version isn't a release of
    /// Kerf's (it has a label after a hyphen, as a Kerf someone changed and packed for themselves does: "0.8.0-local.1"),
    /// since Kerf's repository has no tag for it and a link there would lead nowhere.
    /// </summary>
    public Uri? KerfSource => KerfIsARelease ? new Uri($"{KerfRepository}/tree/v{KerfVersion}") : null;

    private bool KerfIsARelease => !KerfVersion.Contains('-', StringComparison.Ordinal);

    /// <summary>Said where the link to Kerf's source would be, when this build's Kerf isn't one Kerf released.</summary>
    public string? ChangedKerfText => KerfIsARelease
        ? null
        : $"This build uses a Kerf that isn't one of Kerf's releases ({KerfVersion}), so it can't link to that Kerf's " +
          "source: whoever built it has it.";

    /// <summary>The README's steps for rebuilding Swarf with a changed Kerf, as they were at this commit.</summary>
    public Uri Rebuilding => new($"{Repository}/blob/{Commit ?? "main"}/README.md#building-with-a-changed-kerf");

    /// <summary>
    /// The licence texts (Swarf's licence and NOTICE, the LGPL 2.1 and the Open CASCADE exception), by the names they
    /// have in the repository and on the web app's site. From the site where the program is served (<see cref="OnSite"/>:
    /// the web app carries them as plain files beside it); from GitHub at this commit otherwise.
    /// </summary>
    public IReadOnlyList<(string Name, Uri Address)> Licences =>
    [
        ("Swarf's licence", File("LICENSE", "LICENSE.txt")),
        ("NOTICE", File("NOTICE", "NOTICE.txt")),
        ("LGPL 2.1", File("licences/LGPL-2.1.txt", "licences/LGPL-2.1.txt")),
        ("Open CASCADE exception", File("licences/OCCT_LGPL_EXCEPTION.txt", "licences/OCCT_LGPL_EXCEPTION.txt")),
    ];

    private Uri File(string inRepository, string onSite) => SiteRoot is { } site
        ? new Uri(site, onSite)
        : new Uri($"{Repository}/blob/{Commit ?? "main"}/{inRepository}");

    /// <summary>Where the licence files are served (the web app's site root); null on the desktop.</summary>
    private Uri? SiteRoot { get; init; }

    /// <summary>The same, with the licence files taken from a site's root.</summary>
    public AboutInfo OnSite(Uri? root) => this with { SiteRoot = root };

    private static string Plain(string informational)
    {
        var plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? informational : informational[..plus];
    }
}

/// <summary>This build's <see cref="AboutInfo"/>.</summary>
public static class About
{
    /// <summary>Where the web app's site is (its root, where the licence files are); set by the browser head.</summary>
    public static Uri? Site { get; set; }

    public static AboutInfo Current => AboutInfo.From(Informational(typeof(About).Assembly), Informational(typeof(Kerf.Modeling.Part).Assembly)).OnSite(Site);

    /// <summary>Swarf's version and the commit, "0.1.0 (a1b2c3d)".</summary>
    public static string Version => Current.Version;

    /// <summary>Kerf's version, from the Kerf.Modeling package Swarf was built with.</summary>
    public static string KerfVersion => Current.KerfVersion;

    public const string Licence = AboutInfo.Licence;

    public const string Issues = AboutInfo.Issues;

    /// <summary>The words About shows first.</summary>
    public static string Text => Current.Text;

    private static string Informational(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? assembly.GetName().Version?.ToString(3) ?? "unknown";
}
