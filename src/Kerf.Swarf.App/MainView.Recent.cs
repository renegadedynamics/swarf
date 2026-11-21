using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- Recent files: on the welcome panel and in the palette

    /// <summary>The files last opened or saved; null where files have no paths (the browser) or there are no
    /// preferences (most tests).</summary>
    public RecentFiles? Recent { get; private set; }

    /// <summary>How many recent files the welcome lists; the palette has them all.</summary>
    private const int RecentOnWelcome = 5;

    /// <summary>The open file, opened or saved: first among the recent files.</summary>
    private void RememberRecent()
    {
        if (Recent is { } recent && Files.CurrentPath is { } path)
        {
            recent.Add(path);
            if (_welcome.IsVisible)
            {
                ShowWelcome(); // shown as it is now
            }
        }
    }

    /// <summary>"Open recent: bracket.swarf", its folder beside it to tell two of one name apart; one that's gone is
    /// marked missing.</summary>
    private PaletteItem[] RecentCommands() => Recent is not { } recent ? [] :
    [
        .. recent.All.Select(path => new PaletteItem($"Open recent: {Path.GetFileName(path)}",
            File.Exists(path) ? RecentFiles.Folder(path) : $"missing, was in {RecentFiles.Folder(path)}",
            Icons.FolderOpen, () => Ui.Observe(OpenRecentAsync(path)),
            Description: File.Exists(path) ? path : $"There's no longer a file at {path}: choose it to take it off the list.")),
    ];

    /// <summary>Opens a recent file, asking first if there are unsaved changes; one that's no longer there says so, and
    /// offers to take it off the list.</summary>
    public async Task OpenRecentAsync(string path)
    {
        if (!File.Exists(path))
        {
            if (await AskAsync($"{Path.GetFileName(path)} is no longer in {RecentFiles.Folder(path)}: it may have been moved, renamed or " +
                               "deleted. Take it off the recent files?", "Take it off"))
            {
                ForgetRecent(path);
            }

            return;
        }

        await OpenFromSystemAsync(path);
    }

    private void ForgetRecent(string path)
    {
        Recent?.Remove(path);
        if (_welcome.IsVisible)
        {
            ShowWelcome();
        }
    }

    /// <summary>The welcome's list of recent files, or null if there are none.</summary>
    private Control? RecentSection()
    {
        if (Recent?.All is not { Count: > 0 } paths)
        {
            return null;
        }

        var list = new StackPanel { Spacing = 2, Name = "WelcomeRecent" };
        list.Children.Add(Ui.Label("Recent files").Also(l => l.Margin = new Thickness(0, Tokens.SpaceS, 0, 0)));
        foreach (var path in paths.Take(RecentOnWelcome))
        {
            var there = File.Exists(path);
            var name = Ui.Text(Path.GetFileName(path), colour: there ? Tokens.Text : Tokens.Muted);
            var folder = Ui.Text(there ? RecentFiles.Folder(path) : $"missing, was in {RecentFiles.Folder(path)}", Tokens.TextSmall, there ? Tokens.Muted : Tokens.Warning);
            folder.TextTrimming = TextTrimming.PathSegmentEllipsis;
            var open = new Button
            {
                Content = new StackPanel { Children = { name, folder } },
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Name = $"Recent.{Path.GetFileName(path)}",
            };
            ToolTip.SetTip(open, path);
            open.Click += (_, _) => Ui.Observe(OpenRecentAsync(path));
            var row = new DockPanel();
            if (!there)
            {
                var remove = Ui.IconButton(Icons.X, "Take it off the list", () => ForgetRecent(path), $"RecentRemove.{Path.GetFileName(path)}");
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
            }

            row.Children.Add(open);
            list.Children.Add(row);
        }

        if (paths.Count > RecentOnWelcome)
        {
            list.Children.Add(Ui.Text($"{paths.Count - RecentOnWelcome} more in the palette: type \"recent\".", Tokens.TextSmall, Tokens.Muted));
        }

        return list;
    }
}
