using Kerf.Swarf.App.Views;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

/// <summary>
/// How Swarf, run as an AppImage, offers to put itself in the applications menu and to open .swarf files
/// (<see cref="LinuxDesktopEntry"/>). It writes into the maker's home, so it's asked, once, at the first run as an
/// AppImage; the answer is kept in the preferences (C23), and the palette adds or removes it whenever the maker likes.
/// Once added it's kept right: an AppImage that has moved is followed, and said. Shared by the desktop head and its tests.
/// </summary>
/// <param name="refresh">Tells the desktop the files changed (update-mime-database and the like); returns what couldn't
/// be done, for the maker to be told, or null.</param>
public sealed class LinuxDesktopOffer(MainView view, LinuxDesktopEntry entry, Func<string?> refresh)
{
    /// <summary>The preference: "added", "declined", or unset (not asked yet). "removed" when the maker took it out from
    /// the palette, or it went from outside Swarf.</summary>
    public const string Preference = "linux.applications-menu";

    public const string AddTitle = "Add Swarf to the applications menu", RemoveTitle = "Remove Swarf from the applications menu";

    /// <summary>The palette's two commands.</summary>
    public IEnumerable<PaletteItem> Commands() =>
    [
        new(AddTitle, "Linux", Icons.LayoutGrid, () => Add(), Description: "Puts Swarf in your desktop's applications menu, with its icon, and makes .swarf files open in it."),
        new(RemoveTitle, "Linux", Icons.LayoutGrid, () => Remove(), Description: "Takes Swarf's menu entry, icons and .swarf file type out of your home folder again."),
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
            KeepRight();
            return;
        }

        // Asked only if it isn't there already: another copy of Swarf may have added it, and then it's kept right too.
        if (entry.Check(out _) != LinuxDesktopEntry.Standing.Absent)
        {
            view.Preferences?.Set(Preference, "added");
            KeepRight();
            return;
        }

        var yes = await view.AskAsync(
            $"Add Swarf to your applications menu, and open .swarf files with it? Swarf writes a menu entry, its icon and the .swarf file type in {entry.DataHome}, starting {entry.AppImage}. The palette's \"{RemoveTitle}\" takes them out again.",
            "Add to the menu", "No, thanks");
        if (yes)
        {
            Add();
        }
        else
        {
            view.Preferences?.Set(Preference, "declined");
            view.ShowMessage($"Swarf won't ask again. The palette's \"{AddTitle}\" does it whenever you like.", error: false);
        }
    }

    private void KeepRight()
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
            case LinuxDesktopEntry.Standing.Elsewhere:
                if (Write() is { } failed)
                {
                    view.ShowMessage($"Swarf's menu entry starts {points ?? "another copy"}, and couldn't be moved to this one ({entry.AppImage}): {failed}", error: false, warning: true);
                }
                else
                {
                    var warning = refresh();
                    view.ShowMessage($"Swarf's menu entry and .swarf files now start this Swarf, at {entry.AppImage} (they started {points ?? "another copy"}).{(warning is null ? "" : " But " + warning)}",
                        error: false, warning: warning is not null);
                }

                return;
        }
    }

    /// <summary>Adds the menu entry, the icons and the file type, and says so (or why it couldn't).</summary>
    public void Add()
    {
        if (Write() is { } failed)
        {
            view.ShowMessage($"Swarf couldn't be added to the applications menu: {failed}");
            return;
        }

        view.Preferences?.Set(Preference, "added");
        var warning = refresh();
        view.ShowMessage(warning is null
            ? $"Swarf is in your applications menu, and .swarf files open with it, starting {entry.AppImage}. If you move the AppImage, start it once from its new place and Swarf follows."
            : $"Swarf's menu entry is written ({Where}), but {warning}", error: false, warning: warning is not null);
    }

    /// <summary>Removes them, and says so.</summary>
    public void Remove()
    {
        try
        {
            var removed = entry.Remove();
            view.Preferences?.Set(Preference, "removed");
            var warning = refresh();
            view.ShowMessage(removed.Count == 0
                ? "Swarf wasn't in the applications menu, so there was nothing to remove."
                : $"Swarf's menu entry, icons and .swarf file type are removed ({removed.Count} files, from {entry.DataHome}).{(warning is null ? "" : " But " + warning)}",
                error: false, warning: warning is not null);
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
