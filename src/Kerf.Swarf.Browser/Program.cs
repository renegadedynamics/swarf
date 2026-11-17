using Avalonia;
using Avalonia.Browser;
using Kerf.Swarf.App;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Web;

namespace Kerf.Swarf.Browser;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        // The viewer draws on a canvas of its own here, through WebGL2 (C19, A2).
        await BrowserViewer.LoadAsync();
        ViewerControls.Create = session => new BrowserViewer(session);

        // ?scene=window: a scene for the guide's screenshots (DocScenes), run once the view exists. main.js passes the
        // page's address as the only argument.
        var query = args.Length > 0 && Uri.TryCreate(args[0], UriKind.Absolute, out var address) ? address.Query : "";
        if (Query(query, "scene") is { } scene)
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
            };
        }

        BrowserSession.UseDownloadsWhereNeeded();
        await AppBuilder.Configure<SwarfApp>().WithInterFont().StartBrowserAppAsync("out");
    }

    private static string? Query(string query, string name) =>
        query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .Where(pair => pair.Length == 2 && pair[0] == name)
            .Select(pair => Uri.UnescapeDataString(pair[1]))
            .FirstOrDefault();
}
