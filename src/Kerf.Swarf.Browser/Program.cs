using Avalonia;
using Avalonia.Browser;
using Kerf.Swarf.App;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Web;

namespace Kerf.Swarf.Browser;

internal static partial class Program
{
    [System.Runtime.InteropServices.JavaScript.JSImport("globalThis.performance.now")]
    private static partial double Now();

    private static async Task Main(string[] args)
    {
        // The viewer draws on a canvas of its own here, through WebGL2 (C19, A2).
        await BrowserViewer.LoadAsync();
        ViewerControls.Create = session => new BrowserViewer(session);

        // ?scene=window: a scene for the guide's screenshots (DocScenes), run once the view exists. main.js passes the
        // page's address as the only argument.
        var query = args.Length > 0 && Uri.TryCreate(args[0], UriKind.Absolute, out var address) ? address.Query : "";
        if (Query(query, "bench") is { } bench)
        {
            // The AOT spike (docs/spikes/browser-aot.md): the workload, in the running app, its lines on the console.
            SwarfApp.Browser = view => view.Loaded += (_, _) => _ = Bench(int.Parse(bench, System.Globalization.CultureInfo.InvariantCulture));
        }
        else if (Query(query, "scene") is { } scene)
        {
            SwarfApp.Browser = view => _ = DocScenes.Run(view, scene);
        }
        else
        {
            // Preferences in the page's storage, and the welcome on the first visit.
            SwarfApp.Browser = view =>
            {
                view.UsePreferences(new BrowserPreferences());
                BrowserSession.Start(view);
                // The AOT spike: the app is usable once its view has drawn a frame; the time since navigation.
                view.Loaded += (_, _) => Avalonia.Controls.TopLevel.GetTopLevel(view)?.RequestAnimationFrame(_ =>
                    Console.WriteLine($"swarf-ready {Now():F0}"));
            };
        }

        BrowserSession.UseDownloadsWhereNeeded();
        await AppBuilder.Configure<SwarfApp>().WithInterFont().StartBrowserAppAsync("out");
    }

    private static async Task Bench(int warmRuns)
    {
        try
        {
            Console.WriteLine($"bench-start {Now():F0}");
            await Kerf.Swarf.Spikes.Aot.AotBench.Run(() => Kerf.Swarf.Spikes.Aot.AotBench.Embedded(typeof(Program).Assembly),
                Console.WriteLine, warmRuns);
        }
        catch (Exception e)
        {
            Console.WriteLine("bench-failed " + e);
        }
    }

    private static string? Query(string query, string name) =>
        query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .Where(pair => pair.Length == 2 && pair[0] == name)
            .Select(pair => Uri.UnescapeDataString(pair[1]))
            .FirstOrDefault();
}
