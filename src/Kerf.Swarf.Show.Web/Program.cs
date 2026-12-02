using System.Runtime.InteropServices.JavaScript;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Styling;
using Avalonia.Threading;
using Kerf.Swarf.Show.View;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Web;

namespace Kerf.Swarf.Show.Web;

/// <summary>
/// The viewer head: starts <see cref="ShowView"/> on the page, and takes scenes and the theme from the page's script
/// (main.js), which has them from the extension's messages, a dropped file or the address. Scenes are bytes handed over
/// in one call: in a webview, .NET can't fetch from the webview's own addresses (spike B).
/// </summary>
internal static partial class Program
{
    private static ShowView? s_view;
    private static readonly List<byte[]> Waiting = [];

    private static async Task Main()
    {
        await BrowserViewer.LoadAsync();
        ViewerControls.Create = session => new BrowserViewer(session);
        ShowApp.Started = view =>
        {
            s_view = view;
            foreach (var scene in Waiting)
            {
                Show(scene);
            }

            Waiting.Clear();
            Steer();
            Ready();
        };
        await AppBuilder.Configure<ShowApp>().WithInterFont().StartBrowserAppAsync("out");
    }

    /// <summary>A scene from the page: shown, or kept until the view exists.</summary>
    [JSExport]
    internal static void Scene([JSMarshalAs<JSType.Array<JSType.Number>>] byte[] scene) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (s_view is null)
            {
                Waiting.Add(scene);
            }
            else
            {
                Show(scene);
            }
        });

    /// <summary>The page's theme (VS Code's, in the webview): dark or light.</summary>
    [JSExport]
    internal static void Theme(bool dark) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (Application.Current is { } app)
            {
                app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            }
        });

    /// <summary>A view command a VS Code key sent (the extension's keybindings, Keys 5): run, or what it couldn't do said to
    /// the extension, which shows it.</summary>
    [JSExport]
    internal static void View(string command) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (s_view?.Command(command) is { } said)
            {
                Problem(said);
            }
        });

    /// <summary>How the mouse moves the view, from VS Code's settings: a preset's key and whether scrolling is a trackpad's.
    /// One the viewer hasn't got is said to the extension, which shows it, and Swarf's own is used.</summary>
    [JSExport]
    internal static void Navigation(string preset, bool trackpad) =>
        Dispatcher.UIThread.Post(() =>
        {
            s_steering = (preset, trackpad);
            Steer();
        });

    // The settings last given, kept until the view exists.
    private static (string Preset, bool Trackpad)? s_steering;

    private static void Steer()
    {
        if (s_view is { } view && s_steering is { } s && view.Steer(s.Preset, s.Trackpad) is { } problem)
        {
            Problem(problem);
        }
    }

    private static void Show(byte[] scene)
    {
        if (s_view!.Load(scene) is { } problem)
        {
            Problem(problem); // to the page too, so the extension can say so where the maker is looking
            return;
        }

        // To the console too, so a headless run (tools/show-screenshots.mjs) knows the scene is in.
        Console.WriteLine($"Swarf viewer: showing {s_view.Bodies.Count} bodies");
    }

    [JSImport("globalThis.swarfShowReady")]
    private static partial void Ready();

    [JSImport("globalThis.swarfShowProblem")]
    private static partial void Problem(string message);
}
