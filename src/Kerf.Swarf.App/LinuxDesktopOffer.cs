using Kerf.Swarf.App.Views;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

/// <summary>
/// How Swarf, run as an AppImage, offers to put itself in the applications menu and to open .swarf files
/// (<see cref="LinuxDesktopEntry"/>). It writes into the maker's home, so it's asked, once, at the first run as an
/// AppImage; the answer is kept in the preferences (C23), and the palette adds or removes it whenever the maker likes.
/// Once added it's kept right: an AppImage that has moved is followed, and said. Shared by the desktop head and its tests.
/// </summary>
/// <param name="refresh">Tells the desktop the files changed (update-mime-database and the like), off the UI thread, as
/// it runs other programs; returns what couldn't
/// be done, for the maker to be told, or null.</param>
public sealed class LinuxDesktopOffer(MainView view, LinuxDesktopEntry entry, Func<Task<string?>> refresh)
{
    /// <summary>The preference: "added", "declined", or unset (not asked yet). "removed" when the maker took it out from
    /// the palette, or it went from outside Swarf.</summary>
    public const string Preference = "linux.applications-menu";

    public const string AddTitle = "Add Swarf to the applications menu", RemoveTitle = "Remove Swarf from the applications menu";

    /// <summary>The palette's two commands.</summary>
    public IEnumerable<PaletteItem> Commands() =>
    [
        new(AddTitle, "Linux", Icons.LayoutGrid, () => _ = AddAsync(), Description: "Puts Swarf in your desktop's applications menu, with its icon, and makes .swarf files open in it."),
        new(RemoveTitle, "Linux", Icons.LayoutGrid, () => _ = RemoveAsync(), Description: "Takes Swarf's menu entry, icons and .swarf file type out of your home folder again."),
    ];

    private string Where => Path.Combine(entry.DataHome, "applications");

    /// <summary>At start: asked the first time; kept right after.</summary>
    public async Task StartAsync()
    {
        var said = view.Preferences?.Get(Preference);
        if (said is "declined" or "removed")
        {
            return;
        }

        if (said == "added")
        {
            await KeepRightAsync();
            return;
        }

        // Asked only if it isn't there already: another copy of Swarf may have added it, and then it's kept right too.
        if (entry.Check(out _) != LinuxDesktopEntry.Standing.Absent)
        {
            view.Preferences?.Set(Preference, "added");
            await KeepRightAsync();
            return;
        }

        var yes = await view.AskAsync(
            $"Add Swarf to your applications menu, and open .swarf files with it? Swarf writes a menu entry, its icon and the .swarf file type in {entry.DataHome}, starting {entry.AppImage}. The palette's \"{RemoveTitle}\" takes them out again.",
            "Add to the menu", "No, thanks");
        if (yes)
        {
            await AddAsync();
        }
        else
        {
            view.Preferences?.Set(Preference, "declined");
            view.ShowMessage($"Swarf won't ask again. The palette's \"{AddTitle}\" does it whenever you like.", error: false);
        }
    }

    /// <summary>The preference that remembers the maker chose to keep the entry starting another copy: that copy's path.
    /// While the entry still starts it, this copy doesn't ask again; if it comes to start a third, it does.</summary>
    public const string KeptPreference = "linux.applications-menu.kept";

    private async Task KeepRightAsync()
    {
        switch (entry.Check(out var points))
        {
            case LinuxDesktopEntry.Standing.Current:
                return;
            case LinuxDesktopEntry.Standing.Absent:
                // Gone from outside Swarf: left so, and said, rather than written back unasked.
                view.Preferences?.Set(Preference, "removed");
                view.ShowMessage($"Swarf's applications-menu entry has gone from {Where}, so Swarf has left it so. The palette's \"{AddTitle}\" puts it back.", error: false, warning: true);
                return;
            case LinuxDesktopEntry.Standing.Incomplete:
                // The entry is this copy's: only files of its own are missing, so they're put back, and said as that.
                var missing = entry.Missing().Select(Path.GetFileName);
                await RewriteAsync($"Swarf's menu entry was missing {string.Join(", ", missing)}, so Swarf has put {(entry.Missing().Count == 1 ? "it" : "them")} back.",
                    "Swarf's menu entry is missing files, and they couldn't be put back");
                return;
            case LinuxDesktopEntry.Standing.Moved:
                // The AppImage it started is gone: nothing else owns the entry, so this copy takes it, and says so.
                await RewriteAsync(points is null
                        ? $"Swarf's menu entry and .swarf files now start this Swarf, at {entry.AppImage} (the entry named no AppImage)."
                        : $"Swarf's menu entry and .swarf files now start this Swarf, at {entry.AppImage}: the AppImage they started, {points}, is no longer there.",
                    $"Swarf's menu entry starts {points ?? "no AppImage"}, which is no longer there, and couldn't be moved to this one ({entry.AppImage})");
                return;
            case LinuxDesktopEntry.Standing.OtherCopy:
                // Another copy is still there and owns the entry: asked, never taken. "No" is remembered for as long as
                // the entry starts that copy.
                if (view.Preferences?.Get(KeptPreference) == points)
                {
                    return;
                }

                if (await view.AskAsync($"Swarf's menu entry starts the copy at {points}. Start this one instead, at {entry.AppImage}?", "Start this one", "Keep that one"))
                {
                    view.Preferences?.Set(KeptPreference, "");
                    await RewriteAsync($"Swarf's menu entry and .swarf files now start this Swarf, at {entry.AppImage}, instead of the copy at {points}.",
                        $"Swarf's menu entry still starts {points}: it couldn't be moved to this one ({entry.AppImage})");
                }
                else
                {
                    view.Preferences?.Set(KeptPreference, points!);
                    view.ShowMessage($"Swarf's menu entry still starts the copy at {points}. This copy won't ask again while it does; the palette's \"{AddTitle}\" points it here whenever you like.", error: false);
                }

                return;
        }
    }

    /// <summary>Writes the files again, then says <paramref name="done"/>, or <paramref name="failed"/> and why.</summary>
    private async Task RewriteAsync(string done, string failed)
    {
        if (Write() is { } problem)
        {
            view.ShowMessage($"{failed}: {problem}", error: false, warning: true, waits: true);
            return;
        }

        var warning = await refresh();
        view.ShowMessage($"{done}{(warning is null ? "" : " But " + warning)}", error: false, warning: warning is not null, waits: warning is not null);
    }

    /// <summary>Adds the menu entry, the icons and the file type, and says so (or why it couldn't).</summary>
    public async Task AddAsync()
    {
        if (Write() is { } failed)
        {
            view.ShowMessage($"Swarf couldn't be added to the applications menu: {failed}");
            return;
        }

        view.Preferences?.Set(Preference, "added");
        view.Preferences?.Set(KeptPreference, "");
        var warning = await refresh();
        view.ShowMessage(warning is null
            ? $"Swarf is in your applications menu, and .swarf files open with it, starting {entry.AppImage}. If you move the AppImage, start it once from its new place and Swarf follows."
            : $"Swarf's menu entry is written ({Where}), but {warning}", error: false, warning: warning is not null, waits: warning is not null);
    }

    /// <summary>Removes them, and says so.</summary>
    public async Task RemoveAsync()
    {
        try
        {
            var removed = entry.Remove();
            view.Preferences?.Set(Preference, "removed");
            var warning = await refresh();
            view.ShowMessage(removed.Count == 0
                ? "Swarf wasn't in the applications menu, so there was nothing to remove."
                : $"Swarf's menu entry, icons and .swarf file type are removed ({removed.Count} files, from {entry.DataHome}).{(warning is null ? "" : " But " + warning)}",
                error: false, warning: warning is not null, waits: warning is not null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            view.ShowMessage($"Swarf's menu entry couldn't be removed: {e.Message}");
        }
    }

    private string? Write()
    {
        try
        {
            var (icon, document) = LinuxDesktopEntry.CarriedIcons();
            entry.Write(icon, document);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return e.Message;
        }
    }
}
