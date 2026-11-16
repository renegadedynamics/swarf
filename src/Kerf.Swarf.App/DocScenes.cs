using Avalonia.Styling;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App;

/// <summary>
/// The user guide's screenshots (docs/user-guide.md: screenshots are made, not taken): each scene puts the app in a state
/// the guide shows, in the light theme. The browser build runs one when its address asks (?scene=window), and says when
/// it's ready; tools/web/guide-screens.mjs photographs it in headless Chrome, view and all.
/// </summary>
public static class DocScenes
{
    public const string Ready = "Swarf docs: ready";

    private static readonly Dictionary<string, Func<MainView, Task>> Scenes = new(StringComparer.Ordinal)
    {
        // Getting started: the window with an example open and a row selected.
        ["window"] = async v =>
        {
            await v.OpenExampleAsync();
            Select(v, "bracket");
        },
        // The welcome, as a first run shows it.
        ["welcome"] = v =>
        {
            v.ShowWelcome();
            return Task.CompletedTask;
        },
        // The palette, searching.
        ["palette"] = async v =>
        {
            await v.OpenExampleAsync();
            v.ShowPalette("fillet");
        },
    };

    public static IReadOnlyCollection<string> Names => Scenes.Keys;

    /// <summary>Runs a scene, waits until the sheet is evaluated and the view shows it, and says so on the console.</summary>
    public static async Task Run(MainView view, string name)
    {
        if (!Scenes.TryGetValue(name, out var scene))
        {
            Console.WriteLine($"Swarf docs: no scene \"{name}\"; there are {string.Join(", ", Scenes.Keys)}.");
            return;
        }

        MainView.SetTheme(ThemeVariant.Light);
        await scene(view);
        for (var i = 0; i < 3; i++)
        {
            await Task.WhenAll(view.Store.Idle, view.Model.Shown);
            await Task.Delay(200);
        }

        Console.WriteLine($"{Ready} {name}");
    }

    /// <summary>Selects the row of a name, as clicking it in the sheet does.</summary>
    private static void Select(MainView view, string name)
    {
        var row = view.Store.State.Sheet.Rows.FirstOrDefault(r => r.Name == name)
                  ?? throw new InvalidOperationException($"No row named {name} for the scene.");
        view.Store.Dispatch(s => Commands.Select(s, row.Id));
    }
}
