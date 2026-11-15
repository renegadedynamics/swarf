using Avalonia;
using Kerf.Swarf.App;

namespace Kerf.Swarf.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Also used by Avalonia's designer. Windows keeps Avalonia's default rendering, ANGLE (C4).
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SwarfApp>().UsePlatformDetect().WithInterFont().LogToTrace();
}
