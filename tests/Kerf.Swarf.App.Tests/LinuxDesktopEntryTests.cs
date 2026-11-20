using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Swarf in a Linux desktop's applications menu (LinuxDesktopEntry, LinuxDesktopOffer): the files are written under a
/// temporary folder standing in for the maker's data folder, never the real one, on whatever platform runs the tests.
/// </summary>
public sealed class LinuxDesktopEntryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "swarf-tests", "linux-desktop " + Guid.NewGuid().ToString("N"));

    public LinuxDesktopEntryTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string DataHome => Path.Combine(_folder, "home", ".local", "share");

    /// <summary>A stand-in AppImage at a path of the test's choosing.</summary>
    private string AppImage(string relative)
    {
        var path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "not really an AppImage");
        return path;
    }

    private static readonly byte[] Icon = [1, 2, 3], DocumentIcon = [4, 5, 6];

    private static string Key(string desktopEntry, string key) =>
        desktopEntry.Split('\n').Single(l => l.StartsWith(key + "=", StringComparison.Ordinal))[(key.Length + 1)..];

    [Fact]
    public void The_data_folder_follows_the_XDG_rules()
    {
        Assert.Equal(Path.Combine("/home/me", ".local", "share"), LinuxDesktopEntry.DataHomeFrom(_ => null, "/home/me"));
        Assert.Equal(Path.Combine("/home/me", ".local", "share"), LinuxDesktopEntry.DataHomeFrom(_ => "", "/home/me"));
        // A relative XDG_DATA_HOME is to be ignored, by the standard.
        Assert.Equal(Path.Combine("/home/me", ".local", "share"), LinuxDesktopEntry.DataHomeFrom(_ => "data", "/home/me"));
        var absolute = Path.Combine(_folder, "elsewhere");
        Assert.Equal(absolute, LinuxDesktopEntry.DataHomeFrom(v => v == "XDG_DATA_HOME" ? absolute : null, "/home/me"));
    }

    [Fact]
    public void First_registration_into_an_empty_home_writes_the_entry_the_icons_and_the_type()
    {
        var appImage = AppImage("Applications/Swarf.AppImage");
        var entry = new LinuxDesktopEntry(DataHome, appImage);
        Assert.False(Directory.Exists(DataHome)); // a home with nothing in it: every folder is made
        Assert.Equal(LinuxDesktopEntry.Standing.Absent, entry.Check(out var points));
        Assert.Null(points);

        var written = entry.Write(Icon, DocumentIcon);

        Assert.Equal(4, written.Count);
        Assert.All(written, f => Assert.True(File.Exists(f), f));
        Assert.Equal(Path.Combine(DataHome, "applications", "uk.co.renegadedynamics.swarf.desktop"), entry.DesktopFile);
        Assert.Equal(Icon, File.ReadAllBytes(Path.Combine(DataHome, "icons", "hicolor", "256x256", "apps", "uk.co.renegadedynamics.swarf.png")));
        Assert.Equal(DocumentIcon, File.ReadAllBytes(Path.Combine(DataHome, "icons", "hicolor", "256x256", "mimetypes", "application-x-swarf.png")));
        var mime = File.ReadAllText(Path.Combine(DataHome, "mime", "packages", "uk.co.renegadedynamics.swarf.xml"));
        Assert.Contains("<mime-type type=\"application/x-swarf\">", mime, StringComparison.Ordinal);
        Assert.Contains("<glob pattern=\"*.swarf\"/>", mime, StringComparison.Ordinal);

        var desktop = File.ReadAllText(entry.DesktopFile);
        Assert.StartsWith("[Desktop Entry]\n", desktop, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", desktop, StringComparison.Ordinal);
        // (A backslash, which only Windows' temporary paths have, is four in Exec's quotes and two in a plain string.)
        Assert.Equal($"\"{appImage.Replace("\\", "\\\\\\\\", StringComparison.Ordinal)}\" %f", Key(desktop, "Exec"));
        Assert.Equal(appImage.Replace("\\", "\\\\", StringComparison.Ordinal), Key(desktop, "TryExec"));
        Assert.Equal("application/x-swarf;", Key(desktop, "MimeType"));
        Assert.Equal("uk.co.renegadedynamics.swarf", Key(desktop, "Icon"));
        Assert.Empty(Directory.GetFiles(DataHome, "*.swarf-writing", SearchOption.AllDirectories)); // nothing half-written left

        Assert.Equal(LinuxDesktopEntry.Standing.Current, entry.Check(out points));
        Assert.Equal(appImage, points);
    }

    [Fact]
    public void A_moved_AppImage_is_noticed_and_written_again()
    {
        var before = AppImage("Downloads/Swarf.AppImage");
        new LinuxDesktopEntry(DataHome, before).Write(Icon, DocumentIcon);

        // Moved: the path the entry names has gone.
        File.Delete(before);
        var after = AppImage("Applications/Swarf.AppImage");
        var entry = new LinuxDesktopEntry(DataHome, after);
        Assert.Equal(LinuxDesktopEntry.Standing.Moved, entry.Check(out var points));
        Assert.Equal(before, points);

        entry.Write(Icon, DocumentIcon);
        Assert.Equal(LinuxDesktopEntry.Standing.Current, entry.Check(out points));
        Assert.Equal(after, points);
        Assert.Single(Directory.GetFiles(Path.Combine(DataHome, "applications"))); // replaced, not added beside
    }

    [Fact]
    public void An_entry_starting_a_copy_that_is_still_there_is_that_copys()
    {
        var other = AppImage("Downloads/Swarf.AppImage");
        new LinuxDesktopEntry(DataHome, other).Write(Icon, DocumentIcon);

        var entry = new LinuxDesktopEntry(DataHome, AppImage("Applications/Swarf.AppImage"));
        Assert.Equal(LinuxDesktopEntry.Standing.OtherCopy, entry.Check(out var points));
        Assert.Equal(other, points);
    }

    [Fact]
    public void This_copys_entry_with_a_file_missing_is_incomplete_not_elsewhere()
    {
        var entry = new LinuxDesktopEntry(DataHome, AppImage("Swarf.AppImage"));
        entry.Write(Icon, DocumentIcon);
        File.Delete(entry.IconFile);

        Assert.Equal(LinuxDesktopEntry.Standing.Incomplete, entry.Check(out var points));
        Assert.Equal(entry.AppImage, points);
        Assert.Equal([entry.IconFile], entry.Missing());
    }

    [Fact]
    public void Removal_takes_out_only_Swarfs_files()
    {
        var entry = new LinuxDesktopEntry(DataHome, AppImage("Swarf.AppImage"));
        entry.Write(Icon, DocumentIcon);
        var others = Path.Combine(DataHome, "applications", "someone-else.desktop");
        File.WriteAllText(others, "[Desktop Entry]\n");

        var removed = entry.Remove();

        Assert.Equal(4, removed.Count);
        Assert.All(entry.Files, f => Assert.False(File.Exists(f), f));
        Assert.True(File.Exists(others));
        Assert.Equal(LinuxDesktopEntry.Standing.Absent, entry.Check(out _));
        Assert.Empty(entry.Remove()); // again: nothing there, nothing to do, no error
    }

    [Fact]
    public void Removal_from_a_home_with_nothing_in_it_does_nothing()
    {
        var entry = new LinuxDesktopEntry(Path.Combine(_folder, "nobody", ".local", "share"), AppImage("Swarf.AppImage"));
        Assert.Empty(entry.Remove());
        Assert.Equal(LinuxDesktopEntry.Standing.Absent, entry.Check(out _));
    }

    [Fact]
    public void Paths_with_spaces_and_the_characters_Exec_treats_specially_stay_one_argument()
    {
        // Windows' file names can't hold a double quote; the entry is only ever written on Linux, but tested everywhere.
        var appImage = AppImage(OperatingSystem.IsWindows() ? "My Apps/100% $HOME `x`/Swarf.AppImage" : "My Apps/100% \"CAD\" $HOME `x`/Swarf.AppImage");
        var entry = new LinuxDesktopEntry(Path.Combine(_folder, "data home"), appImage);
        entry.Write(Icon, DocumentIcon);
        var desktop = File.ReadAllText(entry.DesktopFile);

        // Quoted; ", ` and $ escaped inside the quotes (the backslash then doubled by the string's own escaping); % doubled.
        var expected = "\"" + appImage.Replace("\\", "\\\\\\\\", StringComparison.Ordinal).Replace("%", "%%", StringComparison.Ordinal).Replace("\"", "\\\\\"", StringComparison.Ordinal)
            .Replace("$", "\\\\$", StringComparison.Ordinal).Replace("`", "\\\\`", StringComparison.Ordinal) + "\" %f";
        Assert.Equal(expected, Key(desktop, "Exec"));
        Assert.Equal(LinuxDesktopEntry.Standing.Current, entry.Check(out var points));
        Assert.Equal(appImage, points);
    }

    [Fact]
    public void A_backslash_is_written_four_times_inside_Execs_quotes()
    {
        Assert.Equal("\"/a\\\\\\\\b\"", LinuxDesktopEntry.ExecArgument("/a\\b"));
        Assert.Throws<ArgumentException>(() => LinuxDesktopEntry.DesktopEntry("/a\nb"));
    }

    [Fact]
    public void Swarf_carries_both_icons()
    {
        var (icon, document) = LinuxDesktopEntry.CarriedIcons();
        byte[] png = [0x89, (byte)'P', (byte)'N', (byte)'G'];
        Assert.Equal(png, icon[..4]);
        Assert.Equal(png, document[..4]);
    }

    // ----- The offer, in the window (headless)

    private static T Find<T>(MainView view, string name) where T : Control =>
        view.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static string Banner(MainView view) => Find<TextBlock>(view, "BannerText").Text ?? "";

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private (MainView View, MemoryPreferences Preferences, Window Window) Open()
    {
        var view = new MainView();
        var preferences = new MemoryPreferences();
        preferences.Set("welcome-seen", "yes");
        view.UsePreferences(preferences);
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        return (view, preferences, window);
    }

    [AvaloniaFact]
    public async Task The_first_run_asks_and_adding_writes_the_files_and_remembers()
    {
        var (view, preferences, window) = Open();
        var entry = new LinuxDesktopEntry(DataHome, AppImage("Swarf.AppImage"));
        var refreshed = 0;
        var offer = new LinuxDesktopOffer(view, entry, () => { refreshed++; return Task.FromResult<string?>(null); });

        var asking = offer.StartAsync();
        Assert.StartsWith("Add Swarf to your applications menu, and open .swarf files with it?", Banner(view), StringComparison.Ordinal);
        Assert.False(File.Exists(entry.DesktopFile)); // nothing until the maker says yes
        Click(Find<Button>(view, "BannerYes"));
        await asking;

        Assert.Equal(LinuxDesktopEntry.Standing.Current, entry.Check(out _));
        Assert.Equal("added", preferences.Get(LinuxDesktopOffer.Preference));
        Assert.Equal(1, refreshed);
        Assert.StartsWith("Swarf is in your applications menu", Banner(view), StringComparison.Ordinal);

        // The next run asks nothing and changes nothing.
        var (again, _, other) = Open();
        await new LinuxDesktopOffer(again, entry, () => Task.FromResult<string?>(null)).StartAsync();
        Assert.DoesNotContain(again.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "BannerText" && t.IsEffectivelyVisible);
        window.Close();
        other.Close();
    }

    [AvaloniaFact]
    public async Task Saying_no_is_remembered_and_the_palette_still_adds_it()
    {
        var (view, preferences, window) = Open();
        var entry = new LinuxDesktopEntry(DataHome, AppImage("Swarf.AppImage"));
        var offer = new LinuxDesktopOffer(view, entry, () => Task.FromResult<string?>(null));

        var asking = offer.StartAsync();
        Click(Find<Button>(view, "BannerNo"));
        await asking;
        Assert.Equal("declined", preferences.Get(LinuxDesktopOffer.Preference));
        Assert.Contains(LinuxDesktopOffer.AddTitle, Banner(view), StringComparison.Ordinal);
        Assert.False(Directory.Exists(DataHome));

        // Declined: not asked again.
        await offer.StartAsync();
        Assert.False(Directory.Exists(DataHome));

        offer.Commands().Single(c => c.Title == LinuxDesktopOffer.AddTitle).Run();
        Assert.Equal(LinuxDesktopEntry.Standing.Current, entry.Check(out _));
        offer.Commands().Single(c => c.Title == LinuxDesktopOffer.RemoveTitle).Run();
        Assert.Equal(LinuxDesktopEntry.Standing.Absent, entry.Check(out _));
        Assert.Equal("removed", preferences.Get(LinuxDesktopOffer.Preference));
        Assert.StartsWith("Swarf's menu entry, icons and .swarf file type are removed (4 files", Banner(view), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Once_added_a_moved_AppImage_is_followed_and_said()
    {
        var (view, preferences, window) = Open();
        var before = AppImage("Downloads/Swarf.AppImage");
        new LinuxDesktopEntry(DataHome, before).Write(Icon, DocumentIcon);
        preferences.Set(LinuxDesktopOffer.Preference, "added");
        File.Delete(before); // moved: it isn't there any more

        var after = AppImage("Apps with spaces/Swarf.AppImage");
        var entry = new LinuxDesktopEntry(DataHome, after);
        await new LinuxDesktopOffer(view, entry, () => Task.FromResult<string?>("update-mime-database failed, so your desktop may not know .swarf files yet.")).StartAsync();

        Assert.Equal(LinuxDesktopEntry.Standing.Current, entry.Check(out _));
        Assert.Equal($"Swarf's menu entry and .swarf files now start this Swarf, at {after}: the AppImage they started, {before}, is no longer there. But update-mime-database failed, so your desktop may not know .swarf files yet.", Banner(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Once_added_an_entry_removed_from_outside_is_left_removed_and_said()
    {
        var (view, preferences, window) = Open();
        preferences.Set(LinuxDesktopOffer.Preference, "added");
        var entry = new LinuxDesktopEntry(DataHome, AppImage("Swarf.AppImage"));

        await new LinuxDesktopOffer(view, entry, () => Task.FromResult<string?>(null)).StartAsync();

        Assert.Equal(LinuxDesktopEntry.Standing.Absent, entry.Check(out _));
        Assert.Equal("removed", preferences.Get(LinuxDesktopOffer.Preference));
        Assert.StartsWith("Swarf's applications-menu entry has gone", Banner(view), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_entry_another_copy_still_owns_is_asked_about_and_no_is_remembered()
    {
        var (view, preferences, window) = Open();
        var other = AppImage("other/Swarf.AppImage");
        new LinuxDesktopEntry(DataHome, other).Write(Icon, DocumentIcon);
        var entry = new LinuxDesktopEntry(DataHome, AppImage("this/Swarf.AppImage"));
        var offer = new LinuxDesktopOffer(view, entry, () => Task.FromResult<string?>(null));

        // Found there already (the other copy added it): kept, but this copy asks before taking it.
        var asking = offer.StartAsync();
        Assert.Equal($"Swarf's menu entry starts the copy at {other}. Start this one instead, at {entry.AppImage}?", Banner(view));
        Assert.Equal(LinuxDesktopEntry.Standing.OtherCopy, entry.Check(out _)); // nothing changed while it's asked
        Click(Find<Button>(view, "BannerNo"));
        await asking;

        Assert.Equal("added", preferences.Get(LinuxDesktopOffer.Preference));
        Assert.Equal(LinuxDesktopEntry.Standing.OtherCopy, entry.Check(out var points));
        Assert.Equal(other, points);
        Assert.StartsWith($"Swarf's menu entry still starts the copy at {other}.", Banner(view), StringComparison.Ordinal);

        // The next start asks nothing while the entry still starts that copy.
        var (again, _, second) = Open();
        again.UsePreferences(preferences);
        await new LinuxDesktopOffer(again, entry, () => Task.FromResult<string?>(null)).StartAsync();
        Assert.DoesNotContain(again.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "BannerText" && t.IsEffectivelyVisible);
        Assert.Equal(LinuxDesktopEntry.Standing.OtherCopy, entry.Check(out _));
        window.Close();
        second.Close();
    }

    [AvaloniaFact]
    public async Task One_copys_no_leaves_a_third_copy_still_asked()
    {
        // The preferences are shared by every copy: copy B's "keep that one" is B's, and copy C is asked for itself.
        var (view, preferences, window) = Open();
        var a = AppImage("a/Swarf.AppImage");
        new LinuxDesktopEntry(DataHome, a).Write(Icon, DocumentIcon);
        var b = new LinuxDesktopEntry(DataHome, AppImage("b/Swarf.AppImage"));
        var asking = new LinuxDesktopOffer(view, b, () => Task.FromResult<string?>(null)).StartAsync();
        Click(Find<Button>(view, "BannerNo"));
        await asking;

        var (third, _, thirdWindow) = Open();
        third.UsePreferences(preferences);
        var c = new LinuxDesktopEntry(DataHome, AppImage("c/Swarf.AppImage"));
        var cAsks = new LinuxDesktopOffer(third, c, () => Task.FromResult<string?>(null)).StartAsync();
        Assert.Equal($"Swarf's menu entry starts the copy at {a}. Start this one instead, at {c.AppImage}?", Banner(third));
        Click(Find<Button>(third, "BannerNo"));
        await cAsks;

        // Both answers kept, each for its own copy: neither asks again while the entry starts A.
        foreach (var copy in new[] { b, c })
        {
            var (again, _, againWindow) = Open();
            again.UsePreferences(preferences);
            await new LinuxDesktopOffer(again, copy, () => Task.FromResult<string?>(null)).StartAsync();
            Assert.DoesNotContain(again.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "BannerText" && t.IsEffectivelyVisible);
            againWindow.Close();
        }

        window.Close();
        thirdWindow.Close();
    }

    [AvaloniaFact]
    public async Task An_entry_another_copy_owns_is_taken_only_on_yes()
    {
        var (view, preferences, window) = Open();
        var other = AppImage("other/Swarf.AppImage");
        new LinuxDesktopEntry(DataHome, other).Write(Icon, DocumentIcon);
        preferences.Set(LinuxDesktopOffer.Preference, "added");
        var entry = new LinuxDesktopEntry(DataHome, AppImage("this/Swarf.AppImage"));

        var asking = new LinuxDesktopOffer(view, entry, () => Task.FromResult<string?>(null)).StartAsync();
        Click(Find<Button>(view, "BannerYes"));
        await asking;

        Assert.Equal(LinuxDesktopEntry.Standing.Current, entry.Check(out _));
        Assert.Equal($"Swarf's menu entry and .swarf files now start this Swarf, at {entry.AppImage}, instead of the copy at {other}.", Banner(view));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_missing_icon_is_put_back_and_said_as_that()
    {
        var (view, preferences, window) = Open();
        preferences.Set(LinuxDesktopOffer.Preference, "added");
        var entry = new LinuxDesktopEntry(DataHome, AppImage("Swarf.AppImage"));
        entry.Write(Icon, DocumentIcon);
        File.Delete(entry.IconFile);

        await new LinuxDesktopOffer(view, entry, () => Task.FromResult<string?>(null)).StartAsync();

        Assert.Equal(LinuxDesktopEntry.Standing.Current, entry.Check(out _));
        Assert.Equal("Swarf's menu entry was missing uk.co.renegadedynamics.swarf.png, so Swarf has put it back.", Banner(view));
        Assert.DoesNotContain(entry.AppImage, Banner(view), StringComparison.Ordinal);
        window.Close();
    }
}
