using Avalonia;
using Avalonia.Browser;
using Kerf.Swarf.App;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Web;

namespace Kerf.Swarf.Browser;

internal static class Program
{
    private static async Task Main()
    {
        // The viewer draws on a canvas of its own here, through WebGL2 (C19, A2).
        await BrowserViewer.LoadAsync();
        ViewerControls.Create = session => new BrowserViewer(session);
        await AppBuilder.Configure<SwarfApp>().WithInterFont().StartBrowserAppAsync("out");
    }
}
