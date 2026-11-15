using Avalonia;
using Avalonia.Browser;
using Kerf.Swarf.App;

namespace Kerf.Swarf.Browser;

internal static class Program
{
    private static Task Main() => AppBuilder.Configure<SwarfApp>()
        .WithInterFont()
        .StartBrowserAppAsync("out");
}
