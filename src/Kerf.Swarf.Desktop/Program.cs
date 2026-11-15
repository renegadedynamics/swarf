using Avalonia;
using Kerf.Swarf.App;

namespace Kerf.Swarf.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (OperatingSystem.IsWindows())
        {
            // Windows only: .swarf files registered with this Swarf when the user asks, from the palette.
            SwarfApp.Desktop = view => view.RegisterFileType = () =>
                OperatingSystem.IsWindows() ? FileType.Register() : throw new PlatformNotSupportedException();
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Also used by Avalonia's designer. Windows keeps Avalonia's default rendering, ANGLE (C4).
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SwarfApp>().UsePlatformDetect().WithInterFont().LogToTrace();
}
