using Avalonia;
using Avalonia.Browser;
using Kerf.Swarf.App;
using Kerf.Swarf.Theme;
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
        var address = args.Length > 0 && Uri.TryCreate(args[0], UriKind.Absolute, out var page) ? page : null;
        var query = address?.Query ?? "";
        // The site carries the licence texts as plain files at its root, /basic/ included (tools/web/site.mjs): About
        // links to them there (C2).
        if (address is not null)
        {
            About.Site = new Uri(address, "/");
        }

        if (Query(query, "scene") is { } scene)
        {
            SwarfApp.Browser = view => Ui.Observe(DocScenes.Run(view, scene));
        }
        else
        {
            // Preferences in the page's storage, and the welcome on the first visit.
            SwarfApp.Browser = view =>
            {
                view.UsePreferences(new BrowserPreferences());
                BrowserSession.Start(view);
                // Which CAD program the maker is used to, once in each browser (D10), after the window is up; nothing waits
                // on it.
                Avalonia.Threading.Dispatcher.UIThread.Post(view.AskFirstRun, Avalonia.Threading.DispatcherPriority.Background);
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
