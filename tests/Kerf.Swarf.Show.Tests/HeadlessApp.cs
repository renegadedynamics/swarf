using Avalonia;
using Avalonia.Headless;
using Kerf.Swarf.Show.View;

[assembly: AvaloniaTestApplication(typeof(Kerf.Swarf.Show.Tests.HeadlessApp))]

namespace Kerf.Swarf.Show.Tests;

/// <summary>The VS Code viewer's app on Avalonia's headless platform: no window opens on the machine running the tests.</summary>
public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<ShowApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).UseSkia();
}
